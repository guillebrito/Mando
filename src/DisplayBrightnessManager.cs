using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    static class DisplayBrightnessManager
    {
        public class ScreenStatusSnapshot
        {
            public string Key = "";
            public string DeviceName = "";
            public string FriendlyName = "";
            public bool Primary = false;
            public bool Enabled = true;
            public double CurveScale = 1.0;
            public int MaxDimPct = 65;
            public double CurrentDimPct = 0.0;
            public double TargetDimPct = 0.0;
            public double PendingDimPct = 0.0;
            public bool HasPending = false;
            public bool Ramping = false;
            public bool GameBlocked = false;
            public bool OverlayVisible = false;
            public int Alpha = 0;
            public Rectangle Bounds = Rectangle.Empty;
        }

        public class ManagerStatusSnapshot
        {
            public bool Enabled = true;
            public bool IgnoreGamesPrimary = true;
            public string TransitionSpeed = "fast";
            public bool HasLux = false;
            public double Lux = 0.0;
            public DateTime LastLuxUtc = DateTime.MinValue;
            public bool GameOverridePrimary = false;
            public string RunningGameName = "";
            public bool UiBound = false;
            public bool TimerEnabled = false;
            public List<ScreenStatusSnapshot> Screens = new List<ScreenStatusSnapshot>();
        }

        private class ScreenOverlayState
        {
            public string Key = "";
            public string DeviceName = "";
            public string FriendlyName = "";
            public bool Primary = false;
            public Rectangle Bounds = Rectangle.Empty;

            public bool Enabled = true;
            public double CurveScale = 1.0;
            public int MaxDimPct = 65;

            public double CurrentDimPct = 0.0;
            public double StartDimPct = 0.0;
            public double TargetDimPct = 0.0;
            public DateTime RampStartUtc = DateTime.MinValue;
            public double RampDurationMs = 0.0;
            public bool Ramping = false;

            public bool HasPending = false;
            public double PendingDimPct = 0.0;
            public DateTime PendingSinceUtc = DateTime.MinValue;
            public bool PendingIsDimming = false;

            public bool GameBlocked = false;

            public int LastAlpha = 0;
            public ScreenDimOverlayForm Overlay = null;
        }

        private class ScreenDimOverlayForm : Form
        {
            private const int WS_EX_LAYERED = 0x00080000;
            private const int WS_EX_TRANSPARENT = 0x00000020;
            private const int WS_EX_TOPMOST = 0x00000008;
            private const int WS_EX_TOOLWINDOW = 0x00000080;
            private const int WS_EX_NOACTIVATE = 0x08000000;

            private const int WM_NCHITTEST = 0x0084;
            private const int HTTRANSPARENT = -1;
            private const int WM_MOUSEACTIVATE = 0x0021;
            private const int MA_NOACTIVATE = 3;

            private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
            private const uint SWP_NOACTIVATE = 0x0010;
            private const uint SWP_SHOWWINDOW = 0x0040;
            private const uint SWP_NOOWNERZORDER = 0x0200;

            private const int SW_HIDE = 0;
            private const int SW_SHOWNOACTIVATE = 4;
            private const uint LWA_ALPHA = 2;

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

            private Rectangle LastAppliedBounds = Rectangle.Empty;
            private bool IsShown = false;
            private int _currentAlpha = 0;

            public bool IsOverlayVisible
            {
                get { return IsShown && !this.IsDisposed && this.IsHandleCreated; }
            }

            public int CurrentAlpha
            {
                get { return _currentAlpha; }
            }

            public ScreenDimOverlayForm()
            {
                this.FormBorderStyle = FormBorderStyle.None;
                this.ShowInTaskbar = false;
                this.StartPosition = FormStartPosition.Manual;
                this.TopMost = true;
                this.BackColor = Color.Black;
                this.TabStop = false;
                this.CausesValidation = false;
            }

            protected override bool ShowWithoutActivation
            {
                get { return true; }
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                    return cp;
                }
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.FillRectangle(Brushes.Black, e.ClipRectangle);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_NCHITTEST)
                {
                    m.Result = new IntPtr(HTTRANSPARENT);
                    return;
                }
                if (m.Msg == WM_MOUSEACTIVATE)
                {
                    m.Result = new IntPtr(MA_NOACTIVATE);
                    return;
                }
                base.WndProc(ref m);
            }

            public void ApplyAlphaAndBounds(int alpha, Rectangle bounds)
            {
                if (this.IsDisposed) return;
                if (alpha < 0) alpha = 0;
                if (alpha > 217) alpha = 217; // cap ~85%

                if (alpha == 0)
                {
                    _currentAlpha = 0;
                    if (IsShown || (this.IsHandleCreated && this.Visible))
                    {
                        try { SetLayeredWindowAttributes(this.Handle, 0, 0, LWA_ALPHA); } catch { }
                        try { ShowWindow(this.Handle, SW_HIDE); } catch { }
                    }
                    IsShown = false;
                    return;
                }

                bool boundsChanged = (bounds != LastAppliedBounds);
                if (!this.IsHandleCreated)
                {
                    this.Bounds = bounds;
                    LastAppliedBounds = bounds;
                    IntPtr unused = this.Handle;
                    if (unused == IntPtr.Zero) return;
                }

                try { SetLayeredWindowAttributes(this.Handle, 0, (byte)alpha, LWA_ALPHA); } catch { }

                if (!IsShown)
                {
                    LastAppliedBounds = bounds;
                    try { ShowWindow(this.Handle, SW_SHOWNOACTIVATE); } catch { }
                    try
                    {
                        SetWindowPos(this.Handle, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
                    }
                    catch { }
                    IsShown = true;
                }
                else if (boundsChanged)
                {
                    LastAppliedBounds = bounds;
                    try
                    {
                        SetWindowPos(this.Handle, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
                    }
                    catch { }
                }

                _currentAlpha = alpha;
            }
        }

        private class ResolvedMonitorMeta
        {
            public string Key = "";
            public string FriendlyName = "";
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        private const double BrightRoomLux = 250.0;
        private const int RampTimerIntervalMs = 33;
        private const int PendingTimerIntervalMs = 250;
        private const double DeadbandPct = 0.75;

        public static void GetTransitionTimings(string speed, out double brightenDelaySec, out double dimDelaySec, out double rampMinMs, out double rampMaxMs)
        {
            string norm = AppConfig.NormalizePcBrightTransitionSpeed(speed);
            if (norm == "slow")
            {
                brightenDelaySec = 10.0;
                dimDelaySec = 28.0;
                rampMinMs = 20000.0;
                rampMaxMs = 40000.0;
            }
            else if (norm == "medium")
            {
                brightenDelaySec = 6.0;
                dimDelaySec = 18.0;
                rampMinMs = 10000.0;
                rampMaxMs = 20000.0;
            }
            else
            {
                // "fast": previous default speed
                brightenDelaySec = 4.0;
                dimDelaySec = 12.0;
                rampMinMs = 4000.0;
                rampMaxMs = 9000.0;
            }
        }

        public static void NotifyTransitionSpeedChanged()
        {
            if (ShuttingDown || !Initialized) return;
            DateTime now = DateTime.UtcNow;
            lock (StateLock)
            {
                for (int i = 0; i < ScreenStates.Count; i++)
                {
                    ScreenOverlayState st = ScreenStates[i];
                    if (st == null || !st.Ramping) continue;
                    double oldDur = st.RampDurationMs > 1.0 ? st.RampDurationMs : 1.0;
                    double t = (now - st.RampStartUtc).TotalMilliseconds / oldDur;
                    if (t < 0.0) t = 0.0;
                    if (t > 1.0) t = 1.0;
                    double newDur = ComputeRampDurationMs(st.StartDimPct, st.TargetDimPct);
                    st.RampDurationMs = newDur;
                    st.RampStartUtc = now.AddMilliseconds(-t * newDur);
                }
            }
        }

        private static readonly object StateLock = new object();
        private static readonly List<ScreenOverlayState> ScreenStates = new List<ScreenOverlayState>();
        private static Control MarshalControl = null;
        private static System.Windows.Forms.Timer AnimTimer = null;
        private static volatile bool Initialized = false;
        private static volatile bool ShuttingDown = false;
        private static bool DisplayEventsHooked = false;

        private static bool HasPhoneLux = false;
        private static double LastPhoneLux = 0.0;
        private static DateTime LastPhoneLuxUtc = DateTime.MinValue;

        private static bool GameOverridePrimary = false;
        private static string ActiveNonSwgohGameName = "";

        private static readonly object TitleCacheLock = new object();
        private static Dictionary<string, string> GameTitleCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static DateTime LastTitleRefreshUtc = DateTime.MinValue;

        private static bool IsOnUiThread()
        {
            Control mc = MarshalControl;
            return mc != null && !mc.IsDisposed && mc.IsHandleCreated && !mc.InvokeRequired;
        }

        public static void InitializeOnUiThread()
        {
            if (Initialized) return;
            ShuttingDown = false;

            if (MarshalControl == null || MarshalControl.IsDisposed)
            {
                MarshalControl = new Control();
                MarshalControl.CreateControl();
                IntPtr h = MarshalControl.Handle;
                if (h == IntPtr.Zero)
                {
                    AppLogger.LogError("DisplayBrightnessManager.Init", new InvalidOperationException("Failed to create MarshalControl handle."));
                    return;
                }
            }
            else if (!MarshalControl.IsHandleCreated)
            {
                IntPtr h = MarshalControl.Handle;
                if (h == IntPtr.Zero) return;
            }

            Initialized = true;

            if (!DisplayEventsHooked)
            {
                try
                {
                    SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
                    DisplayEventsHooked = true;
                }
                catch { }
            }

            if (AnimTimer == null && IsOnUiThread())
            {
                AnimTimer = new System.Windows.Forms.Timer();
                AnimTimer.Interval = RampTimerIntervalMs;
                AnimTimer.Tick += OnAnimTimerTick;
            }

            SyncScreensOnUiThread(true);
            RecalculateTargetsOnUiThread(true, 450.0);
        }

        public static void Shutdown()
        {
            if (ShuttingDown && !Initialized) return;
            ShuttingDown = true;
            Initialized = false;

            if (DisplayEventsHooked)
            {
                try { SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
                DisplayEventsHooked = false;
            }

            Control mc = MarshalControl;
            if (mc != null && !mc.IsDisposed && mc.IsHandleCreated && mc.InvokeRequired)
            {
                try
                {
                    mc.Invoke((MethodInvoker)delegate { CleanupUiResources(); });
                    return;
                }
                catch { }
            }
            CleanupUiResources();
        }

        private static void CleanupUiResources()
        {
            if (AnimTimer != null)
            {
                try { AnimTimer.Stop(); } catch { }
                try { AnimTimer.Dispose(); } catch { }
                AnimTimer = null;
            }

            lock (StateLock)
            {
                for (int i = 0; i < ScreenStates.Count; i++)
                {
                    ScreenOverlayState st = ScreenStates[i];
                    if (st != null && st.Overlay != null)
                    {
                        try { st.Overlay.ApplyAlphaAndBounds(0, Rectangle.Empty); } catch { }
                        try { st.Overlay.Close(); } catch { }
                        try { st.Overlay.Dispose(); } catch { }
                        st.Overlay = null;
                    }
                }
                ScreenStates.Clear();
            }

            Control mc = MarshalControl;
            MarshalControl = null;
            if (mc != null && !mc.IsDisposed)
            {
                try { mc.Dispose(); } catch { }
            }
        }

        private static void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (ShuttingDown || !Initialized) return;
            PostToUi(delegate
            {
                if (ShuttingDown || !Initialized) return;
                SyncScreensOnUiThread(true);
                RecalculateTargetsOnUiThread(true, 400.0);
            });
        }

        private static void PostToUi(Action action)
        {
            if (action == null || ShuttingDown) return;
            Control mc = MarshalControl;
            if (mc == null || mc.IsDisposed || !mc.IsHandleCreated)
            {
                return;
            }
            if (!mc.InvokeRequired)
            {
                action();
                return;
            }
            try
            {
                mc.BeginInvoke((MethodInvoker)delegate
                {
                    if (!ShuttingDown && Initialized)
                    {
                        try { action(); } catch (Exception ex) { AppLogger.LogError("DisplayBrightnessManager.UI", ex); }
                    }
                });
            }
            catch { }
        }

        public static void ForceApplyNow(bool reEnumerateHardware)
        {
            if (ShuttingDown || !Initialized) return;
            Control mc = MarshalControl;
            if (mc == null || mc.IsDisposed || !mc.IsHandleCreated) return;
            if (!mc.InvokeRequired)
            {
                ForceApplyNowOnUiThread(reEnumerateHardware);
                return;
            }
            try
            {
                mc.Invoke((MethodInvoker)delegate
                {
                    if (ShuttingDown || !Initialized) return;
                    ForceApplyNowOnUiThread(reEnumerateHardware);
                });
            }
            catch (Exception ex)
            {
                AppLogger.LogError("DisplayBrightnessManager.ForceApplyNow", ex);
            }
        }

        private static void ForceApplyNowOnUiThread(bool reEnumerateHardware)
        {
            if (ShuttingDown || !Initialized) return;
            SyncScreensOnUiThread(reEnumerateHardware);

            bool globalEnabled = AppConfig.PcAutoBrightEnabled;
            bool ignoreGamesPrimary = AppConfig.PcAutoBrightIgnoreGamesPrimary;

            List<KeyValuePair<ScreenOverlayState, int>> updates = new List<KeyValuePair<ScreenOverlayState, int>>();

            lock (StateLock)
            {
                bool hasLux = HasPhoneLux;
                double lux = LastPhoneLux;
                bool gameOverride = GameOverridePrimary;

                for (int i = 0; i < ScreenStates.Count; i++)
                {
                    ScreenOverlayState st = ScreenStates[i];
                    if (st == null) continue;

                    bool blockedByGame = (st.Primary && ignoreGamesPrimary && gameOverride);
                    st.GameBlocked = blockedByGame;

                    double desired;
                    if (!globalEnabled || !st.Enabled || blockedByGame || !hasLux)
                    {
                        desired = 0.0;
                    }
                    else
                    {
                        desired = ComputeRawTargetDimPct(lux, st.CurveScale, st.MaxDimPct);
                    }

                    st.HasPending = false;
                    st.PendingDimPct = desired;
                    st.Ramping = false;
                    st.CurrentDimPct = desired;
                    st.StartDimPct = desired;
                    st.TargetDimPct = desired;

                    int alpha = ComputeAlphaFromDimPct(desired);
                    st.LastAlpha = alpha;
                    updates.Add(new KeyValuePair<ScreenOverlayState, int>(st, alpha));
                }
            }

            for (int i = 0; i < updates.Count; i++)
            {
                ScreenOverlayState st = updates[i].Key;
                int alpha = updates[i].Value;
                if (st != null && st.Overlay != null && !st.Overlay.IsDisposed)
                {
                    st.Overlay.ApplyAlphaAndBounds(alpha, st.Bounds);
                }
            }

            UpdateTimerStateOnUiThread(false, false);
        }

        public static void RefreshFromConfig()
        {
            if (ShuttingDown || !Initialized) return;
            PostToUi(delegate
            {
                if (ShuttingDown || !Initialized) return;
                SyncScreensOnUiThread(false);
                RecalculateTargetsOnUiThread(true, 320.0);
            });
        }

        public static void ReceivePhoneLux(double lux)
        {
            if (double.IsNaN(lux) || double.IsInfinity(lux)) return;
            if (lux < 0.0) lux = 0.0;
            if (lux > 100000.0) lux = 100000.0;

            lock (StateLock)
            {
                HasPhoneLux = true;
                LastPhoneLux = lux;
                LastPhoneLuxUtc = DateTime.UtcNow;
            }

            if (ShuttingDown || !Initialized) return;
            PostToUi(delegate
            {
                if (ShuttingDown || !Initialized) return;
                RecalculateTargetsOnUiThread(false, 0.0);
            });
        }

        public static void UpdateRunningGames(List<GameLauncherManager.RunningGameInfo> runningGames)
        {
            bool hasNonSwgoh = false;
            string foundName = "";

            if (runningGames != null && runningGames.Count > 0)
            {
                for (int i = 0; i < runningGames.Count; i++)
                {
                    GameLauncherManager.RunningGameInfo info = runningGames[i];
                    if (info == null) continue;
                    string id = info.Id ?? "";
                    if (IsSwgohText(id)) continue;

                    string title = ResolveGameTitle(id);
                    if (IsSwgohText(title)) continue;

                    hasNonSwgoh = true;
                    foundName = !string.IsNullOrEmpty(title) ? title : id;
                    break;
                }
            }

            bool changed = false;
            lock (StateLock)
            {
                if (GameOverridePrimary != hasNonSwgoh || !string.Equals(ActiveNonSwgohGameName, foundName, StringComparison.Ordinal))
                {
                    changed = (GameOverridePrimary != hasNonSwgoh);
                    GameOverridePrimary = hasNonSwgoh;
                    ActiveNonSwgohGameName = foundName;
                }
            }

            if (changed && !ShuttingDown && Initialized)
            {
                PostToUi(delegate
                {
                    if (ShuttingDown || !Initialized) return;
                    RecalculateTargetsOnUiThread(true, hasNonSwgoh ? 1000.0 : 2500.0);
                });
            }
        }

        private static bool IsSwgohText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string lower = text.ToLowerInvariant();
            if (lower.IndexOf("swgoh", StringComparison.Ordinal) >= 0) return true;
            if (lower.IndexOf("star wars galaxy of heroes", StringComparison.Ordinal) >= 0) return true;
            if (lower.IndexOf("galaxy of heroes", StringComparison.Ordinal) >= 0) return true;
            if (lower.IndexOf("galaxyofheroes", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static string ResolveGameTitle(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            bool needRefresh = false;
            lock (TitleCacheLock)
            {
                string cached;
                if (GameTitleCache.TryGetValue(id, out cached))
                {
                    return cached ?? "";
                }
                if ((DateTime.UtcNow - LastTitleRefreshUtc).TotalSeconds >= 30.0)
                {
                    LastTitleRefreshUtc = DateTime.UtcNow;
                    needRefresh = true;
                }
            }
            if (needRefresh)
            {
                try
                {
                    string json = GameLauncherManager.GetLibraryJson();
                    List<string> objs = JsonMini.ExtractArrayObjects(json, "games");
                    Dictionary<string, string> next = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < objs.Count; i++)
                    {
                        string gid = JsonMini.ExtractString(objs[i], "id");
                        string title = JsonMini.ExtractString(objs[i], "title");
                        if (!string.IsNullOrEmpty(gid))
                        {
                            next[gid] = title ?? "";
                        }
                    }
                    lock (TitleCacheLock)
                    {
                        GameTitleCache = next;
                        string found;
                        if (GameTitleCache.TryGetValue(id, out found)) return found ?? "";
                    }
                }
                catch { }
            }
            return "";
        }

        private static Dictionary<string, string> QueryWmiMonitorNames()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, UserFriendlyName FROM WmiMonitorID"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        try
                        {
                            string inst = obj["InstanceName"] as string;
                            ushort[] nameChars = obj["UserFriendlyName"] as ushort[];
                            if (string.IsNullOrEmpty(inst) || nameChars == null || nameChars.Length == 0) continue;
                            StringBuilder sb = new StringBuilder();
                            for (int i = 0; i < nameChars.Length; i++)
                            {
                                if (nameChars[i] == 0) break;
                                sb.Append((char)nameChars[i]);
                            }
                            string friendly = sb.ToString().Trim();
                            if (friendly.Length == 0) continue;

                            // InstanceName is typically "DISPLAY\\PHLC083\\4&2d..._0"
                            string[] parts = inst.Split('\\');
                            if (parts.Length >= 2)
                            {
                                string hwCode = parts[1].Trim();
                                if (!string.IsNullOrEmpty(hwCode) && !map.ContainsKey(hwCode))
                                {
                                    map[hwCode] = friendly;
                                }
                                if (parts.Length >= 3)
                                {
                                    string uid = parts[2];
                                    int und = uid.LastIndexOf('_');
                                    if (und > 0) uid = uid.Substring(0, und);
                                    string fullKey = hwCode + "\\" + uid;
                                    if (!map.ContainsKey(fullKey))
                                    {
                                        map[fullKey] = friendly;
                                    }
                                }
                            }
                        }
                        finally
                        {
                            try { obj.Dispose(); } catch { }
                        }
                    }
                }
            }
            catch { }
            return map;
        }

        private static ResolvedMonitorMeta ResolveScreenMeta(Screen screen, Dictionary<string, string> wmiMap)
        {
            ResolvedMonitorMeta meta = new ResolvedMonitorMeta();
            string devName = screen != null ? (screen.DeviceName ?? "") : "";
            meta.Key = devName;
            meta.FriendlyName = devName;

            try
            {
                DISPLAY_DEVICE dd = new DISPLAY_DEVICE();
                dd.cb = Marshal.SizeOf(dd);
                if (!string.IsNullOrEmpty(devName) && EnumDisplayDevices(devName, 0, ref dd, 0))
                {
                    string devId = dd.DeviceID ?? "";
                    // Typical: "MONITOR\\PHLC083\\{4d36e96e-...}\\0001" or "DISPLAY\\PHLC083\\..."
                    string[] parts = devId.Split('\\');
                    if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[1]))
                    {
                        string hwCode = parts[1].Trim();
                        meta.Key = hwCode;
                        string friendly;
                        if (wmiMap != null && wmiMap.TryGetValue(hwCode, out friendly) && !string.IsNullOrEmpty(friendly))
                        {
                            meta.FriendlyName = friendly;
                            return meta;
                        }
                        if (!string.IsNullOrEmpty(dd.DeviceString) &&
                            !string.Equals(dd.DeviceString, "Generic PnP Monitor", StringComparison.OrdinalIgnoreCase))
                        {
                            meta.FriendlyName = dd.DeviceString.Trim();
                            return meta;
                        }
                        meta.FriendlyName = hwCode;
                        return meta;
                    }
                    if (!string.IsNullOrEmpty(dd.DeviceString) &&
                        !string.Equals(dd.DeviceString, "Generic PnP Monitor", StringComparison.OrdinalIgnoreCase))
                    {
                        meta.FriendlyName = dd.DeviceString.Trim();
                    }
                }
            }
            catch { }
            return meta;
        }

        private static void SyncScreensOnUiThread(bool reEnumerateHardware)
        {
            if (ShuttingDown) return;
            Screen[] screens = null;
            try { screens = Screen.AllScreens; } catch { }
            if (screens == null) screens = new Screen[0];

            Dictionary<string, string> wmiMap = null;
            if (reEnumerateHardware)
            {
                wmiMap = QueryWmiMonitorNames();
            }

            List<ScreenOverlayState> nextStates = new List<ScreenOverlayState>();
            HashSet<string> usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<ScreenOverlayState> oldCopy;
            lock (StateLock)
            {
                oldCopy = new List<ScreenOverlayState>(ScreenStates);
            }

            for (int i = 0; i < screens.Length; i++)
            {
                Screen scr = screens[i];
                if (scr == null) continue;

                string devName = scr.DeviceName ?? ("DISPLAY" + (i + 1));
                ScreenOverlayState existing = null;
                for (int j = 0; j < oldCopy.Count; j++)
                {
                    if (oldCopy[j] != null && string.Equals(oldCopy[j].DeviceName, devName, StringComparison.OrdinalIgnoreCase))
                    {
                        existing = oldCopy[j];
                        oldCopy[j] = null;
                        break;
                    }
                }

                string key;
                string friendly;
                if (reEnumerateHardware || existing == null)
                {
                    ResolvedMonitorMeta meta = ResolveScreenMeta(scr, wmiMap);
                    key = string.IsNullOrEmpty(meta.Key) ? devName : meta.Key;
                    friendly = string.IsNullOrEmpty(meta.FriendlyName) ? devName : meta.FriendlyName;
                    if (usedKeys.Contains(key))
                    {
                        key = key + "|" + devName;
                    }
                }
                else
                {
                    key = existing.Key;
                    friendly = existing.FriendlyName;
                    if (usedKeys.Contains(key))
                    {
                        key = key + "|" + devName;
                    }
                }
                usedKeys.Add(key);

                AppConfig.PcDisplayBrightConfig cfg = AppConfig.FindOrCreatePcDisplayConfig(key, friendly);

                ScreenOverlayState st = existing ?? new ScreenOverlayState();
                st.Key = key;
                st.DeviceName = devName;
                st.FriendlyName = friendly;
                st.Primary = scr.Primary;
                st.Bounds = scr.Bounds;
                st.Enabled = cfg.Enabled;
                st.CurveScale = AppConfig.PcDisplayBrightConfig.ClampCurveScale(cfg.CurveScale);
                st.MaxDimPct = AppConfig.PcDisplayBrightConfig.ClampMaxDimPct(cfg.MaxDimPct);

                if (st.Overlay == null || st.Overlay.IsDisposed)
                {
                    st.Overlay = new ScreenDimOverlayForm();
                    st.LastAlpha = 0;
                }
                else if (st.LastAlpha > 0)
                {
                    st.Overlay.ApplyAlphaAndBounds(st.LastAlpha, st.Bounds);
                }

                nextStates.Add(st);
            }

            // Dispose removed monitors' overlays
            for (int j = 0; j < oldCopy.Count; j++)
            {
                ScreenOverlayState removed = oldCopy[j];
                if (removed != null && removed.Overlay != null)
                {
                    try { removed.Overlay.Hide(); } catch { }
                    try { removed.Overlay.Close(); } catch { }
                    try { removed.Overlay.Dispose(); } catch { }
                    removed.Overlay = null;
                }
            }

            lock (StateLock)
            {
                ScreenStates.Clear();
                ScreenStates.AddRange(nextStates);
            }
        }

        private static double ComputeRawTargetDimPct(double lux, double curveScale, int maxDimPct)
        {
            if (lux >= BrightRoomLux) return 0.0;
            if (lux < 0.0) lux = 0.0;
            double norm = Math.Log(1.0 + lux) / Math.Log(1.0 + BrightRoomLux);
            if (norm < 0.0) norm = 0.0;
            if (norm > 1.0) norm = 1.0;
            double darkness = 1.0 - norm;
            double scaled = darkness * AppConfig.PcDisplayBrightConfig.ClampCurveScale(curveScale);
            if (scaled > 1.0) scaled = 1.0;
            if (scaled < 0.0) scaled = 0.0;
            double dim = scaled * AppConfig.PcDisplayBrightConfig.ClampMaxDimPct(maxDimPct);
            if (dim < 0.5) dim = 0.0;
            return Math.Round(dim, 2);
        }

        private static int ComputeAlphaFromDimPct(double dimPct)
        {
            if (dimPct <= 0.01) return 0;
            int alpha = (int)Math.Round(dimPct / 100.0 * 255.0);
            if (alpha < 0) alpha = 0;
            if (alpha > 217) alpha = 217;
            return alpha;
        }

        private static double ComputeRampDurationMs(double fromPct, double toPct)
        {
            double delta = Math.Abs(toPct - fromPct);
            double frac = delta / 65.0;
            if (frac < 0.0) frac = 0.0;
            if (frac > 1.0) frac = 1.0;
            double unusedB;
            double unusedD;
            double rampMinMs;
            double rampMaxMs;
            GetTransitionTimings(AppConfig.PcAutoBrightTransitionSpeed, out unusedB, out unusedD, out rampMinMs, out rampMaxMs);
            return rampMinMs + (rampMaxMs - rampMinMs) * frac;
        }

        private static void RecalculateTargetsOnUiThread(bool immediateBypassHysteresis, double overrideDurationMs)
        {
            bool globalEnabled = AppConfig.PcAutoBrightEnabled;
            bool ignoreGamesPrimary = AppConfig.PcAutoBrightIgnoreGamesPrimary;

            bool hasLux;
            double lux;
            bool gameOverride;
            DateTime now = DateTime.UtcNow;
            bool needTimer = false;
            bool anyRamping = false;

            lock (StateLock)
            {
                hasLux = HasPhoneLux;
                lux = LastPhoneLux;
                gameOverride = GameOverridePrimary;

                for (int i = 0; i < ScreenStates.Count; i++)
                {
                    ScreenOverlayState st = ScreenStates[i];
                    if (st == null) continue;

                    bool blockedByGame = (st.Primary && ignoreGamesPrimary && gameOverride);
                    st.GameBlocked = blockedByGame;

                    double desired;
                    if (!globalEnabled || !st.Enabled || blockedByGame || !hasLux)
                    {
                        desired = 0.0;
                    }
                    else
                    {
                        desired = ComputeRawTargetDimPct(lux, st.CurveScale, st.MaxDimPct);
                    }

                    if (immediateBypassHysteresis)
                    {
                        st.HasPending = false;
                        if (Math.Abs(desired - st.TargetDimPct) >= 0.1 || (!st.Ramping && Math.Abs(desired - st.CurrentDimPct) >= 0.1))
                        {
                            st.StartDimPct = st.CurrentDimPct;
                            st.TargetDimPct = desired;
                            st.RampStartUtc = now;
                            st.RampDurationMs = overrideDurationMs > 0.0 ? overrideDurationMs : ComputeRampDurationMs(st.StartDimPct, st.TargetDimPct);
                            st.Ramping = true;
                        }
                    }
                    else
                    {
                        bool forceZero = (desired == 0.0 && st.TargetDimPct > 0.0);
                        if (!forceZero && Math.Abs(desired - st.TargetDimPct) < DeadbandPct)
                        {
                            st.HasPending = false;
                        }
                        else if (!st.HasPending || Math.Abs(desired - st.PendingDimPct) >= DeadbandPct || (desired == 0.0 && st.PendingDimPct > 0.0))
                        {
                            st.HasPending = true;
                            st.PendingDimPct = desired;
                            st.PendingSinceUtc = now;
                            st.PendingIsDimming = (desired > st.TargetDimPct);
                        }
                    }

                    if (st.Ramping)
                    {
                        anyRamping = true;
                        needTimer = true;
                    }
                    else if (st.HasPending)
                    {
                        needTimer = true;
                    }
                }
            }

            UpdateTimerStateOnUiThread(needTimer, anyRamping);
        }

        private static void OnAnimTimerTick(object sender, EventArgs e)
        {
            if (ShuttingDown || !Initialized)
            {
                if (AnimTimer != null)
                {
                    try { AnimTimer.Stop(); } catch { }
                }
                return;
            }

            DateTime now = DateTime.UtcNow;
            bool needTimer = false;
            bool anyRamping = false;
            List<KeyValuePair<ScreenOverlayState, int>> updates = new List<KeyValuePair<ScreenOverlayState, int>>();

            double brightenDelaySec;
            double dimDelaySec;
            double unusedMin;
            double unusedMax;
            GetTransitionTimings(AppConfig.PcAutoBrightTransitionSpeed, out brightenDelaySec, out dimDelaySec, out unusedMin, out unusedMax);

            lock (StateLock)
            {
                for (int i = 0; i < ScreenStates.Count; i++)
                {
                    ScreenOverlayState st = ScreenStates[i];
                    if (st == null) continue;

                    if (st.HasPending)
                    {
                        double delaySec = st.PendingIsDimming ? dimDelaySec : brightenDelaySec;
                        double waitedSec = (now - st.PendingSinceUtc).TotalSeconds;
                        if (waitedSec >= delaySec)
                        {
                            st.HasPending = false;
                            if (Math.Abs(st.PendingDimPct - st.CurrentDimPct) >= 0.1 || Math.Abs(st.PendingDimPct - st.TargetDimPct) >= 0.1)
                            {
                                st.StartDimPct = st.CurrentDimPct;
                                st.TargetDimPct = st.PendingDimPct;
                                st.RampStartUtc = now;
                                st.RampDurationMs = ComputeRampDurationMs(st.StartDimPct, st.TargetDimPct);
                                st.Ramping = true;
                            }
                        }
                        else
                        {
                            needTimer = true;
                        }
                    }

                    if (st.Ramping)
                    {
                        double elapsedMs = (now - st.RampStartUtc).TotalMilliseconds;
                        double dur = st.RampDurationMs > 1.0 ? st.RampDurationMs : 1.0;
                        double t = elapsedMs / dur;
                        if (t >= 1.0)
                        {
                            st.CurrentDimPct = st.TargetDimPct;
                            st.Ramping = false;
                        }
                        else
                        {
                            if (t < 0.0) t = 0.0;
                            double smooth = t * t * (3.0 - 2.0 * t);
                            st.CurrentDimPct = st.StartDimPct + (st.TargetDimPct - st.StartDimPct) * smooth;
                            anyRamping = true;
                            needTimer = true;
                        }

                        int alpha = ComputeAlphaFromDimPct(st.CurrentDimPct);
                        if (alpha != st.LastAlpha)
                        {
                            st.LastAlpha = alpha;
                            updates.Add(new KeyValuePair<ScreenOverlayState, int>(st, alpha));
                        }
                    }
                }
            }

            for (int i = 0; i < updates.Count; i++)
            {
                ScreenOverlayState st = updates[i].Key;
                int alpha = updates[i].Value;
                if (st != null && st.Overlay != null && !st.Overlay.IsDisposed)
                {
                    st.Overlay.ApplyAlphaAndBounds(alpha, st.Bounds);
                }
            }

            UpdateTimerStateOnUiThread(needTimer, anyRamping);
        }

        private static void UpdateTimerStateOnUiThread(bool needTimer, bool anyRamping)
        {
            if (ShuttingDown || !Initialized) return;
            if (!IsOnUiThread())
            {
                PostToUi(delegate { UpdateTimerStateOnUiThread(needTimer, anyRamping); });
                return;
            }
            if (AnimTimer == null)
            {
                AnimTimer = new System.Windows.Forms.Timer();
                AnimTimer.Interval = RampTimerIntervalMs;
                AnimTimer.Tick += OnAnimTimerTick;
            }
            if (!needTimer)
            {
                if (AnimTimer.Enabled)
                {
                    try { AnimTimer.Stop(); } catch { }
                }
                return;
            }
            int targetInterval = anyRamping ? RampTimerIntervalMs : PendingTimerIntervalMs;
            if (AnimTimer.Interval != targetInterval)
            {
                AnimTimer.Interval = targetInterval;
            }
            if (!AnimTimer.Enabled)
            {
                try { AnimTimer.Start(); } catch { }
            }
        }

        public static ManagerStatusSnapshot GetStatusSnapshot()
        {
            ManagerStatusSnapshot snap = new ManagerStatusSnapshot();
            snap.Enabled = AppConfig.PcAutoBrightEnabled;
            snap.IgnoreGamesPrimary = AppConfig.PcAutoBrightIgnoreGamesPrimary;
            snap.TransitionSpeed = AppConfig.NormalizePcBrightTransitionSpeed(AppConfig.PcAutoBrightTransitionSpeed);

            Control mc = MarshalControl;
            snap.UiBound = (mc != null && !mc.IsDisposed && mc.IsHandleCreated);
            System.Windows.Forms.Timer t = AnimTimer;
            try { snap.TimerEnabled = (t != null && t.Enabled); } catch { snap.TimerEnabled = false; }

            lock (StateLock)
            {
                snap.HasLux = HasPhoneLux;
                snap.Lux = LastPhoneLux;
                snap.LastLuxUtc = LastPhoneLuxUtc;
                snap.GameOverridePrimary = GameOverridePrimary;
                snap.RunningGameName = ActiveNonSwgohGameName ?? "";

                for (int i = 0; i < ScreenStates.Count; i++)
                {
                    ScreenOverlayState st = ScreenStates[i];
                    if (st == null) continue;
                    ScreenStatusSnapshot s = new ScreenStatusSnapshot();
                    s.Key = st.Key;
                    s.DeviceName = st.DeviceName;
                    s.FriendlyName = st.FriendlyName;
                    s.Primary = st.Primary;
                    s.Enabled = st.Enabled;
                    s.CurveScale = st.CurveScale;
                    s.MaxDimPct = st.MaxDimPct;
                    s.CurrentDimPct = Math.Round(st.CurrentDimPct, 1);
                    s.TargetDimPct = Math.Round(st.TargetDimPct, 1);
                    s.PendingDimPct = Math.Round(st.PendingDimPct, 1);
                    s.HasPending = st.HasPending;
                    s.Ramping = st.Ramping;
                    s.GameBlocked = st.GameBlocked;
                    s.Bounds = st.Bounds;
                    ScreenDimOverlayForm ov = st.Overlay;
                    if (ov != null && !ov.IsDisposed)
                    {
                        try
                        {
                            s.OverlayVisible = ov.IsOverlayVisible;
                            s.Alpha = ov.CurrentAlpha;
                        }
                        catch
                        {
                            s.OverlayVisible = false;
                            s.Alpha = st.LastAlpha;
                        }
                    }
                    else
                    {
                        s.OverlayVisible = false;
                        s.Alpha = 0;
                    }
                    snap.Screens.Add(s);
                }
            }
            return snap;
        }

        public static string GetStatusJson()
        {
            ManagerStatusSnapshot snap = GetStatusSnapshot();
            double ageSec = snap.HasLux ? Math.Max(0.0, (DateTime.UtcNow - snap.LastLuxUtc).TotalSeconds) : -1.0;
            string iso = snap.HasLux ? snap.LastLuxUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) : "";
            double brightenDelaySec;
            double dimDelaySec;
            double rampMinMs;
            double rampMaxMs;
            GetTransitionTimings(snap.TransitionSpeed, out brightenDelaySec, out dimDelaySec, out rampMinMs, out rampMaxMs);

            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,");
            sb.Append("\"enabled\":").Append(snap.Enabled ? "true" : "false").Append(",");
            sb.Append("\"ignoreGamesPrimary\":").Append(snap.IgnoreGamesPrimary ? "true" : "false").Append(",");
            sb.Append("\"transitionSpeed\":\"").Append(Program.Esc(snap.TransitionSpeed)).Append("\",");
            sb.Append("\"brightenDelaySec\":").Append(brightenDelaySec.ToString("0.#", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"dimDelaySec\":").Append(dimDelaySec.ToString("0.#", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"rampMinSec\":").Append((rampMinMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"rampMaxSec\":").Append((rampMaxMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"hasLux\":").Append(snap.HasLux ? "true" : "false").Append(",");
            sb.Append("\"lux\":").Append(snap.Lux.ToString("F1", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"lastLuxUtc\":\"").Append(Program.Esc(iso)).Append("\",");
            sb.Append("\"lastLuxAgeSec\":").Append(ageSec.ToString("F1", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"gameOverridePrimary\":").Append(snap.GameOverridePrimary ? "true" : "false").Append(",");
            sb.Append("\"runningGameName\":\"").Append(Program.Esc(snap.RunningGameName)).Append("\",");
            sb.Append("\"uiBound\":").Append(snap.UiBound ? "true" : "false").Append(",");
            sb.Append("\"timerEnabled\":").Append(snap.TimerEnabled ? "true" : "false").Append(",");
            sb.Append("\"screens\":[");
            for (int i = 0; i < snap.Screens.Count; i++)
            {
                if (i > 0) sb.Append(",");
                ScreenStatusSnapshot s = snap.Screens[i];
                sb.Append("{");
                sb.Append("\"key\":\"").Append(Program.Esc(s.Key)).Append("\",");
                sb.Append("\"deviceName\":\"").Append(Program.Esc(s.DeviceName)).Append("\",");
                sb.Append("\"friendlyName\":\"").Append(Program.Esc(s.FriendlyName)).Append("\",");
                sb.Append("\"primary\":").Append(s.Primary ? "true" : "false").Append(",");
                sb.Append("\"enabled\":").Append(s.Enabled ? "true" : "false").Append(",");
                sb.Append("\"curveScale\":").Append(s.CurveScale.ToString("F2", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"maxDimPct\":").Append(s.MaxDimPct).Append(",");
                sb.Append("\"currentDimPct\":").Append(s.CurrentDimPct.ToString("F1", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"targetDimPct\":").Append(s.TargetDimPct.ToString("F1", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"pendingDimPct\":").Append(s.PendingDimPct.ToString("F1", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"hasPending\":").Append(s.HasPending ? "true" : "false").Append(",");
                sb.Append("\"ramping\":").Append(s.Ramping ? "true" : "false").Append(",");
                sb.Append("\"gameBlocked\":").Append(s.GameBlocked ? "true" : "false").Append(",");
                sb.Append("\"overlayVisible\":").Append(s.OverlayVisible ? "true" : "false").Append(",");
                sb.Append("\"alpha\":").Append(s.Alpha).Append(",");
                sb.Append("\"bounds\":{\"x\":").Append(s.Bounds.X)
                  .Append(",\"y\":").Append(s.Bounds.Y)
                  .Append(",\"w\":").Append(s.Bounds.Width)
                  .Append(",\"h\":").Append(s.Bounds.Height).Append("}");
                sb.Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
        }
    }
}
