using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace Mando
{
    static class AppConfig
    {
        public static int Port = 8080;
        public static string SteamPath = @"C:\Program Files (x86)\Steam\steam.exe";
        public static string StremioPath = @"C:\Users\Guiie\AppData\Local\Programs\LNV\Stremio-4\stremio.exe";
        public static string SwgohPath = @"E:\Program Files\EA Games\SWGoH\SWGoH.exe";
        public static string StremioAudioDevice = "Altavoces 2.1";
        public static int IdleTimeoutSeconds = 20;

        // Customization & USB Fixed-IP settings
        public static bool WeatherAuto = true;
        public static string WeatherCity = "Tucumán";
        public static string WeatherLat = "-26.816";
        public static string WeatherLon = "-65.2154";
        public static string FavoriteTeams = "Boca Juniors,San Martín de Tucumán,Argentina";
        public static bool AutoUsbAdb = true;
        public static string AdbPath = @"C:\Android\Sdk\platform-tools\adb.exe";
        public static int DisconnectSleepSeconds = 20;
        public static bool DemoMode = false;

        // Explicit special rules (user-requested defaults, all configurable/removable)
        // Regla especial pedida: cambiar salida a Altavoces 2.1 al abrir Stremio y restaurar al cerrar
        public static bool StremioAutoAudio = true;
        // Regla especial pedida: abrir Stremio en monitor 2 y presionar F para pantalla completa
        public static bool StremioMonitor2Fullscreen = true;
        // Regla especial pedida: ocultar ventana de EA Desktop al cerrar SWGoH
        public static bool SwgohHideEaApp = true;
        // Antigravity Bees live visualizer en el celular
        public static bool AntigravityBeesEnabled = true;
        public static string AntigravityQueenName = "Abejita Reina";
        public static bool AntigravityShowTokens = true;
        public static bool AntigravityQuotaAlertEnabled = true;
        public static int AntigravityQuotaAlertPct = 20;
        public static int AntigravityMaxInactiveFlowers = 2;
        public static string AntigravityFlightSpeed = "normal";
        public static bool AntigravityShowTaskLabels = true;

        public static int ClampQuotaAlertPct(int v)
        {
            if (v < 5) return 5;
            if (v > 50) return 50;
            return v;
        }

        public static int ClampMaxInactiveFlowers(int v)
        {
            if (v < 0) return 0;
            if (v > 5) return 5;
            return v;
        }

        public static string NormalizeFlightSpeed(string s)
        {
            if (string.IsNullOrEmpty(s)) return "normal";
            string v = s.Trim().ToLowerInvariant();
            if (v == "slow" || v == "fast") return v;
            return "normal";
        }

        public static string NormalizeQueenName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Abejita Reina";
            string v = s.Trim();
            if (v.Length == 0) return "Abejita Reina";
            if (v.Length > 24) v = v.Substring(0, 24).TrimEnd();
            return v.Length == 0 ? "Abejita Reina" : v;
        }

        // 15-feature round preferences & hardware alerts
        public static bool AutoStadiumFavorites = false;
        public static bool FavAutoAlerts = true;
        public static bool FavAlertGoals = true;
        public static bool FavAlertKickoff = true;
        public static bool FavAlertRedCards = true;
        public static bool FavAlertYellowCards = true;
        public static bool FavFinalOverlay = true;
        public static bool FavChampionOverlay = true;
        public static bool FavGoalJumpScreen = true;
        public static bool FavAlertVibration = true;
        public static bool HwAlertsEnabled = true;
        public static int CpuTempAlertC = 85;
        public static int GpuTempAlertC = 85;
        public static int DiskLowAlertGB = 15;
        public static bool PhoneBattTempAlertsEnabled = true;
        public static int PhoneBattTempWarnC = 40;
        public static int PhoneBattTempCritC = 45;

        public static int ClampPhoneBattWarnC(int v)
        {
            if (v < 35) return 35;
            if (v > 55) return 55;
            return v;
        }

        public static int ClampPhoneBattCritC(int v, int warnC)
        {
            int minC = Math.Max(40, warnC + 2);
            if (v < minC) return minC;
            if (v > 60) return 60;
            return v;
        }

        // Voice commands triggers (Phase 1A + PC/BT on-demand)
        public static bool VoiceProximityEnabled = true;
        public static bool VoiceHotkeyEnabled = true;
        public static bool VoiceBtButtonEnabled = true;
        public static bool VoiceGamepadEnabled = true;
        public static bool VoiceWhisperKeepLoaded = true;
        public static string VoiceWhisperDir = "";

        // PlayStation gamepad touchpad horizontal swipe -> switch Mando Hub screens
        public static bool GamepadTouchpadNavEnabled = true;

        // Desktop StatusForm window geometry & last tab persistence
        public static int WindowX = -1;
        public static int WindowY = -1;
        public static int WindowWidth = 1020;
        public static int WindowHeight = 680;
        public static bool WindowMaximized = false;
        public static int LastActiveTab = 0;

        // PC auto-brightness (per-screen click-through dimmer overlays driven by phone lux sensor)
        public static bool PcAutoBrightEnabled = true;
        public static bool PcAutoBrightIgnoreGamesPrimary = true;
        public static string PcAutoBrightTransitionSpeed = "fast";

        public static string NormalizePcBrightTransitionSpeed(string s)
        {
            if (string.IsNullOrEmpty(s)) return "fast";
            string v = s.Trim().ToLowerInvariant();
            if (v == "slow" || v == "medium" || v == "fast") return v;
            return "fast";
        }

        public class PcDisplayBrightConfig
        {
            public string Key;
            public string FriendlyName;
            public bool Enabled;
            public double CurveScale; // 0.25 .. 1.50 (default 1.0)
            public int MaxDimPct;     // 15 .. 75 (default 65)

            public PcDisplayBrightConfig()
            {
                Key = "";
                FriendlyName = "";
                Enabled = true;
                CurveScale = 1.0;
                MaxDimPct = 65;
            }

            public PcDisplayBrightConfig(string key, string friendlyName, bool enabled, double curveScale, int maxDimPct)
            {
                Key = key ?? "";
                FriendlyName = friendlyName ?? "";
                Enabled = enabled;
                CurveScale = ClampCurveScale(curveScale);
                MaxDimPct = ClampMaxDimPct(maxDimPct);
            }

            public static double ClampCurveScale(double v)
            {
                if (double.IsNaN(v) || double.IsInfinity(v)) return 1.0;
                if (v < 0.25) return 0.25;
                if (v > 1.50) return 1.50;
                return Math.Round(v, 2);
            }

            public static int ClampMaxDimPct(int v)
            {
                if (v < 15) return 15;
                if (v > 75) return 75;
                return v;
            }

            public PcDisplayBrightConfig Clone()
            {
                return new PcDisplayBrightConfig(Key, FriendlyName, Enabled, CurveScale, MaxDimPct);
            }
        }

        private static readonly object DisplayConfigsLock = new object();
        public static List<PcDisplayBrightConfig> PcDisplayConfigs = new List<PcDisplayBrightConfig>();

        public static List<PcDisplayBrightConfig> GetPcDisplayConfigsSnapshot()
        {
            lock (DisplayConfigsLock)
            {
                List<PcDisplayBrightConfig> copy = new List<PcDisplayBrightConfig>(PcDisplayConfigs.Count);
                for (int i = 0; i < PcDisplayConfigs.Count; i++)
                {
                    if (PcDisplayConfigs[i] != null) copy.Add(PcDisplayConfigs[i].Clone());
                }
                return copy;
            }
        }

        public static void SetPcDisplayConfigs(List<PcDisplayBrightConfig> list)
        {
            lock (DisplayConfigsLock)
            {
                List<PcDisplayBrightConfig> copy = new List<PcDisplayBrightConfig>();
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] != null && !string.IsNullOrEmpty(list[i].Key))
                        {
                            copy.Add(list[i].Clone());
                        }
                    }
                }
                PcDisplayConfigs = copy;
            }
        }

        public static PcDisplayBrightConfig FindOrCreatePcDisplayConfig(string key, string friendlyName)
        {
            string safeKey = key ?? "";
            string safeName = friendlyName ?? "";
            lock (DisplayConfigsLock)
            {
                for (int i = 0; i < PcDisplayConfigs.Count; i++)
                {
                    PcDisplayBrightConfig c = PcDisplayConfigs[i];
                    if (c != null && string.Equals(c.Key, safeKey, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(safeName)) c.FriendlyName = safeName;
                        return c.Clone();
                    }
                }
                PcDisplayBrightConfig created = new PcDisplayBrightConfig(safeKey, safeName, true, 1.0, 65);
                if (!string.IsNullOrEmpty(safeKey))
                {
                    PcDisplayConfigs.Add(created.Clone());
                }
                return created;
            }
        }

        public static void UpsertPcDisplayConfig(PcDisplayBrightConfig cfg)
        {
            if (cfg == null || string.IsNullOrEmpty(cfg.Key)) return;
            lock (DisplayConfigsLock)
            {
                for (int i = 0; i < PcDisplayConfigs.Count; i++)
                {
                    PcDisplayBrightConfig c = PcDisplayConfigs[i];
                    if (c != null && string.Equals(c.Key, cfg.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        c.FriendlyName = cfg.FriendlyName ?? c.FriendlyName ?? "";
                        c.Enabled = cfg.Enabled;
                        c.CurveScale = PcDisplayBrightConfig.ClampCurveScale(cfg.CurveScale);
                        c.MaxDimPct = PcDisplayBrightConfig.ClampMaxDimPct(cfg.MaxDimPct);
                        return;
                    }
                }
                PcDisplayConfigs.Add(cfg.Clone());
            }
        }

        private static List<PcDisplayBrightConfig> ExtractPcDisplayConfigs(string json)
        {
            List<string> objs = JsonMini.ExtractArrayObjects(json, "pcDisplayConfigs");
            if (objs.Count == 0) return new List<PcDisplayBrightConfig>();
            List<PcDisplayBrightConfig> list = new List<PcDisplayBrightConfig>();
            for (int i = 0; i < objs.Count; i++)
            {
                string obj = objs[i];
                string key = ExtractJsonString(obj, "key");
                if (string.IsNullOrEmpty(key)) continue;
                string name = ExtractJsonString(obj, "friendlyName") ?? key;
                bool enabled = ExtractJsonBool(obj, "enabled", true);
                double curve = ExtractJsonDouble(obj, "curveScale", 1.0);
                int maxDim = ExtractJsonInt(obj, "maxDimPct", 65);
                list.Add(new PcDisplayBrightConfig(key.Trim(), name.Trim(), enabled, curve, maxDim));
            }
            return list;
        }

        // Mobile Stream Deck icon & text size preset: "small" | "medium" | "large"
        public static string DeckIconSize = "medium";

        public static string SanitizeDeckIconSize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "medium";
            string s = raw.Trim().ToLowerInvariant();
            if (s == "small" || s == "large") return s;
            return "medium";
        }

        public class CustomButtonConfig
        {
            public string Id;
            public string Label;
            public string Kind;     // "builtin" | "app" | "url" | "free" | "macro"
            public string Target;
            public bool Enabled;
            public string Icon;
            public string Monitor;  // "auto" | "primary" | "secondary"
            public string Color;    // Optional "#RRGGBB" tint
            public bool CollapsedOnly;

            public CustomButtonConfig()
            {
                Id = "";
                Label = "";
                Kind = "builtin";
                Target = "";
                Enabled = true;
                Icon = "";
                Monitor = "auto";
                Color = "";
                CollapsedOnly = false;
            }

            public CustomButtonConfig(string id, string label, string kind, string target, bool enabled, string icon, string monitor)
                : this(id, label, kind, target, enabled, icon, monitor, "", false)
            {
            }

            public CustomButtonConfig(string id, string label, string kind, string target, bool enabled, string icon, string monitor, string color)
                : this(id, label, kind, target, enabled, icon, monitor, color, false)
            {
            }

            public CustomButtonConfig(string id, string label, string kind, string target, bool enabled, string icon, string monitor, string color, bool collapsedOnly)
            {
                Id = id ?? "";
                Label = label ?? "";
                Kind = string.IsNullOrEmpty(kind) ? "builtin" : kind;
                Target = target ?? "";
                Enabled = enabled;
                Icon = icon ?? "";
                Monitor = string.IsNullOrEmpty(monitor) ? "auto" : monitor;
                Color = color ?? "";
                CollapsedOnly = collapsedOnly;
            }

            public CustomButtonConfig Clone()
            {
                return new CustomButtonConfig(Id, Label, Kind, Target, Enabled, Icon, Monitor, Color, CollapsedOnly);
            }
        }

        private static readonly object ButtonsLock = new object();
        private static readonly object SaveLock = new object();
        private static readonly object ClientConfigCacheLock = new object();
        private static string CachedClientConfigJson = null;
        private static long ClientConfigGen = 0;
        public static List<CustomButtonConfig> CustomButtons = CreateDefaultButtons();

        public static void InvalidateClientConfigCache()
        {
            lock (ClientConfigCacheLock)
            {
                ClientConfigGen++;
                CachedClientConfigJson = null;
            }
        }

        private static string LastBaseDir = "";

        private static List<CustomButtonConfig> CreateDefaultButtons()
        {
            List<CustomButtonConfig> list = new List<CustomButtonConfig>();
            // Fila 1: Entretenimiento & Pantalla
            list.Add(new CustomButtonConfig("games", "Juegos", "builtin", "", true, "games", "auto", "", false));
            list.Add(new CustomButtonConfig("stremio", "Stremio", "builtin", "", true, "stremio", "primary", "", false));
            list.Add(new CustomButtonConfig("ytmusic", "YT Music", "builtin", "", true, "ytmusic", "auto", "", false));
            list.Add(new CustomButtonConfig("screenshot", "Captura", "builtin", "", true, "screenshot", "auto", "", false));
            list.Add(new CustomButtonConfig("pip", "Vista Cine", "builtin", "", true, "pip", "auto", "", true));
            list.Add(new CustomButtonConfig("phone_dim", "Modo Noche", "builtin", "", true, "phone_dim", "auto", "", true));
            // Fila 2: Comunicación, Audio & Captura
            list.Add(new CustomButtonConfig("discord", "Discord", "builtin", "", true, "discord", "auto", "", false));
            list.Add(new CustomButtonConfig("mutemic", "Mute Mic", "builtin", "", true, "mutemic", "auto", "", false));
            list.Add(new CustomButtonConfig("audiohub", "Audio", "builtin", "", true, "audiohub", "auto", "", false));
            list.Add(new CustomButtonConfig("clipboard", "Portapapeles", "builtin", "", true, "clipboard", "auto", "", false));
            list.Add(new CustomButtonConfig("switchaudio", "Cambiar Audio", "builtin", "", true, "switchaudio", "auto", "", true));
            list.Add(new CustomButtonConfig("snip", "Recorte", "builtin", "", true, "snip", "auto", "", true));
            // Fila 3: Sistema, Celular & Energía
            list.Add(new CustomButtonConfig("phone_usbtether", "USB Internet", "builtin", "", true, "phone_usbtether", "auto", "", false));
            list.Add(new CustomButtonConfig("settings", "Ajustes Win", "builtin", "", true, "settings", "auto", "", false));
            list.Add(new CustomButtonConfig("taskmgr", "Tareas", "builtin", "", true, "taskmgr", "auto", "", false));
            list.Add(new CustomButtonConfig("power", "Energía", "builtin", "", true, "power", "auto", "", false));
            list.Add(new CustomButtonConfig("desktop", "Escritorio", "builtin", "", true, "desktop", "auto", "", true));
            list.Add(new CustomButtonConfig("phone_flashlight", "Linterna", "builtin", "", true, "phone_flashlight", "auto", "", true));
            return list;
        }

        public static void ResetDefaultButtons()
        {
            lock (ButtonsLock)
            {
                CustomButtons = CreateDefaultButtons();
            }
            InvalidateClientConfigCache();
        }

        public static List<CustomButtonConfig> GetCustomButtonsSnapshot()
        {
            lock (ButtonsLock)
            {
                List<CustomButtonConfig> copy = new List<CustomButtonConfig>(CustomButtons.Count);
                for (int i = 0; i < CustomButtons.Count; i++)
                {
                    if (CustomButtons[i] != null) copy.Add(CustomButtons[i].Clone());
                }
                return copy;
            }
        }

        public static void SetCustomButtons(List<CustomButtonConfig> list)
        {
            lock (ButtonsLock)
            {
                List<CustomButtonConfig> copy = new List<CustomButtonConfig>();
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] != null) copy.Add(list[i].Clone());
                    }
                }
                CustomButtons = copy;
            }
            InvalidateClientConfigCache();
        }

        public static CustomButtonConfig FindCustomButton(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (ButtonsLock)
            {
                for (int i = 0; i < CustomButtons.Count; i++)
                {
                    CustomButtonConfig b = CustomButtons[i];
                    if (b != null && string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        return b.Clone();
                    }
                }
            }
            return null;
        }

        private static string SanitizeKind(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return "builtin";
            string k = kind.Trim().ToLowerInvariant();
            if (k == "app" || k == "url" || k == "builtin" || k == "free" || k == "macro") return k;
            return "builtin";
        }

        private static string SanitizeMonitor(string mon)
        {
            if (string.IsNullOrEmpty(mon)) return "auto";
            string m = mon.Trim().ToLowerInvariant();
            if (m == "primary" || m == "secondary" || m == "auto") return m;
            return "auto";
        }

        private static List<CustomButtonConfig> ExtractCustomButtons(string json)
        {
            List<string> objs = JsonMini.ExtractArrayObjects(json, "customButtons");
            if (objs.Count == 0) return null;

            List<CustomButtonConfig> list = new List<CustomButtonConfig>();
            for (int i = 0; i < objs.Count; i++)
            {
                string obj = objs[i];

                string id = ExtractJsonString(obj, "id");
                if (string.IsNullOrEmpty(id)) continue;
                string label = ExtractJsonString(obj, "label") ?? id;
                string kind = SanitizeKind(ExtractJsonString(obj, "kind"));
                string target = ExtractJsonString(obj, "target") ?? "";
                bool enabled = ExtractJsonBool(obj, "enabled", true);
                string icon = ExtractJsonString(obj, "icon") ?? id;
                string monitor = SanitizeMonitor(ExtractJsonString(obj, "monitor"));
                string color = ExtractJsonString(obj, "color") ?? "";
                bool collapsedOnly = ExtractJsonBool(obj, "collapsedOnly", false);
                list.Add(new CustomButtonConfig(id.Trim(), label.Trim(), kind, target.Trim(), enabled, icon.Trim(), monitor, color.Trim(), collapsedOnly));
            }
            return list.Count > 0 ? list : null;
        }

        public static void Load(string baseDir)
        {
            LastBaseDir = baseDir ?? "";
            try
            {
                string path = Path.Combine(baseDir, "config.json");
                if (!File.Exists(path)) return;
                string json = File.ReadAllText(path, Encoding.UTF8);

                int p = ExtractJsonInt(json, "port", Port);
                if (p > 0 && p < 65536) Port = p;

                string s;
                s = ExtractJsonString(json, "steamPath");
                if (!string.IsNullOrEmpty(s)) SteamPath = s;

                s = ExtractJsonString(json, "stremioPath");
                if (!string.IsNullOrEmpty(s)) StremioPath = s;

                s = ExtractJsonString(json, "swgohPath");
                if (!string.IsNullOrEmpty(s)) SwgohPath = s;

                s = ExtractJsonString(json, "stremioAudioDevice");
                if (!string.IsNullOrEmpty(s)) StremioAudioDevice = s;

                int idleSec = ExtractJsonInt(json, "idleTimeoutSeconds", IdleTimeoutSeconds);
                if (idleSec >= 5 && idleSec <= 600) IdleTimeoutSeconds = idleSec;

                WeatherAuto = ExtractJsonBool(json, "weatherAuto", WeatherAuto);

                s = ExtractJsonString(json, "weatherCity");
                if (!string.IsNullOrEmpty(s)) WeatherCity = s.Trim();

                s = ExtractJsonString(json, "weatherLat");
                if (!string.IsNullOrEmpty(s)) WeatherLat = s.Trim();

                s = ExtractJsonString(json, "weatherLon");
                if (!string.IsNullOrEmpty(s)) WeatherLon = s.Trim();

                s = ExtractJsonString(json, "favoriteTeams");
                if (s != null) FavoriteTeams = s.Trim();

                AutoUsbAdb = ExtractJsonBool(json, "autoUsbAdb", AutoUsbAdb);

                s = ExtractJsonString(json, "adbPath");
                if (!string.IsNullOrEmpty(s)) AdbPath = s.Trim();

                int dSleep = ExtractJsonInt(json, "disconnectSleepSeconds", DisconnectSleepSeconds);
                if (dSleep >= 5 && dSleep <= 300) DisconnectSleepSeconds = dSleep;

                DemoMode = ExtractJsonBool(json, "demoMode", DemoMode);

                string specialRulesObj = JsonMini.ExtractObject(json, "specialRules") ?? json;
                StremioAutoAudio = ExtractJsonBool(specialRulesObj, "stremioAutoAudio", StremioAutoAudio);
                StremioMonitor2Fullscreen = ExtractJsonBool(specialRulesObj, "stremioMonitor2Fullscreen", StremioMonitor2Fullscreen);
                SwgohHideEaApp = ExtractJsonBool(specialRulesObj, "swgohHideEaApp", SwgohHideEaApp);
                AntigravityBeesEnabled = ExtractJsonBool(json, "antigravityBeesEnabled", true);
                s = ExtractJsonString(json, "antigravityQueenName");
                if (s != null) AntigravityQueenName = NormalizeQueenName(s);
                AntigravityShowTokens = ExtractJsonBool(json, "antigravityShowTokens", true);
                AntigravityQuotaAlertEnabled = ExtractJsonBool(json, "antigravityQuotaAlertEnabled", true);
                AntigravityQuotaAlertPct = ClampQuotaAlertPct(ExtractJsonInt(json, "antigravityQuotaAlertPct", AntigravityQuotaAlertPct));
                AntigravityMaxInactiveFlowers = ClampMaxInactiveFlowers(ExtractJsonInt(json, "antigravityMaxInactiveFlowers", AntigravityMaxInactiveFlowers));
                s = ExtractJsonString(json, "antigravityFlightSpeed");
                if (s != null) AntigravityFlightSpeed = NormalizeFlightSpeed(s);
                AntigravityShowTaskLabels = ExtractJsonBool(json, "antigravityShowTaskLabels", true);

                string favRulesObj = JsonMini.ExtractObject(json, "favFootballRules") ?? json;
                AutoStadiumFavorites = ExtractJsonBool(json, "autoStadiumFavorites", AutoStadiumFavorites);
                FavAutoAlerts = ExtractJsonBool(favRulesObj, "favAutoAlerts", FavAutoAlerts);
                FavAlertGoals = ExtractJsonBool(favRulesObj, "favAlertGoals", FavAlertGoals);
                FavAlertKickoff = ExtractJsonBool(favRulesObj, "favAlertKickoff", FavAlertKickoff);
                FavAlertRedCards = ExtractJsonBool(favRulesObj, "favAlertRedCards", FavAlertRedCards);
                FavAlertYellowCards = ExtractJsonBool(favRulesObj, "favAlertYellowCards", FavAlertYellowCards);
                FavFinalOverlay = ExtractJsonBool(favRulesObj, "favFinalOverlay", FavFinalOverlay);
                FavChampionOverlay = ExtractJsonBool(favRulesObj, "favChampionOverlay", FavChampionOverlay);
                FavGoalJumpScreen = ExtractJsonBool(favRulesObj, "favGoalJumpScreen", FavGoalJumpScreen);
                FavAlertVibration = ExtractJsonBool(favRulesObj, "favAlertVibration", FavAlertVibration);
                HwAlertsEnabled = ExtractJsonBool(json, "hwAlertsEnabled", HwAlertsEnabled);
                int cAlert = ExtractJsonInt(json, "cpuTempAlertC", CpuTempAlertC);
                if (cAlert >= 50 && cAlert <= 110) CpuTempAlertC = cAlert;
                int gAlert = ExtractJsonInt(json, "gpuTempAlertC", GpuTempAlertC);
                if (gAlert >= 50 && gAlert <= 110) GpuTempAlertC = gAlert;
                int dAlert = ExtractJsonInt(json, "diskLowAlertGB", DiskLowAlertGB);
                if (dAlert >= 1 && dAlert <= 500) DiskLowAlertGB = dAlert;
                PhoneBattTempAlertsEnabled = ExtractJsonBool(json, "phoneBattTempAlertsEnabled", PhoneBattTempAlertsEnabled);
                PhoneBattTempWarnC = ClampPhoneBattWarnC(ExtractJsonInt(json, "phoneBattTempWarnC", PhoneBattTempWarnC));
                PhoneBattTempCritC = ClampPhoneBattCritC(ExtractJsonInt(json, "phoneBattTempCritC", PhoneBattTempCritC), PhoneBattTempWarnC);

                VoiceProximityEnabled = ExtractJsonBool(json, "voiceProximityEnabled", true);
                VoiceHotkeyEnabled = ExtractJsonBool(json, "voiceHotkeyEnabled", true);
                VoiceBtButtonEnabled = ExtractJsonBool(json, "voiceBtButtonEnabled", true);
                VoiceGamepadEnabled = ExtractJsonBool(json, "voiceGamepadEnabled", true);
                VoiceWhisperKeepLoaded = ExtractJsonBool(json, "voiceWhisperKeepLoaded", true);
                s = ExtractJsonString(json, "voiceWhisperDir");
                VoiceWhisperDir = (s != null) ? s.Trim() : "";
                GamepadTouchpadNavEnabled = ExtractJsonBool(json, "gamepadTouchpadNavEnabled", true);
                WindowX = ExtractJsonInt(json, "windowX", -1);
                WindowY = ExtractJsonInt(json, "windowY", -1);
                int wW = ExtractJsonInt(json, "windowWidth", 1020);
                WindowWidth = (wW >= 800 && wW <= 4096) ? wW : 1020;
                int wH = ExtractJsonInt(json, "windowHeight", 680);
                WindowHeight = (wH >= 520 && wH <= 2160) ? wH : 680;
                WindowMaximized = ExtractJsonBool(json, "windowMaximized", false);
                int lastTab = ExtractJsonInt(json, "lastActiveTab", 0);
                LastActiveTab = (lastTab >= 0 && lastTab <= 7) ? lastTab : 0;
                PcAutoBrightEnabled = ExtractJsonBool(json, "pcAutoBrightEnabled", true);
                PcAutoBrightIgnoreGamesPrimary = ExtractJsonBool(json, "pcAutoBrightIgnoreGamesPrimary", true);
                s = ExtractJsonString(json, "pcAutoBrightTransitionSpeed");
                if (s != null) PcAutoBrightTransitionSpeed = NormalizePcBrightTransitionSpeed(s);
                SetPcDisplayConfigs(ExtractPcDisplayConfigs(json));
                s = ExtractJsonString(json, "deckIconSize");
                if (!string.IsNullOrEmpty(s)) DeckIconSize = SanitizeDeckIconSize(s);

                List<CustomButtonConfig> parsedButtons = ExtractCustomButtons(json);
                if (parsedButtons != null && parsedButtons.Count > 0)
                {
                    lock (ButtonsLock) { CustomButtons = parsedButtons; }
                }
                else
                {
                    ResetDefaultButtons();
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("AppConfig.Load", ex);
            }
            finally
            {
                InvalidateClientConfigCache();
            }
        }

        public static bool Save(string baseDir)
        {
            if (string.IsNullOrEmpty(baseDir)) baseDir = LastBaseDir;
            if (string.IsNullOrEmpty(baseDir)) baseDir = AppDomain.CurrentDomain.BaseDirectory;
            bool ok = false;
            lock (SaveLock)
            {
                try
                {
                    string path = Path.Combine(baseDir, "config.json");
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("{");
                    sb.AppendLine("  \"port\": " + Port + ",");
                    sb.AppendLine("  \"steamPath\": \"" + Program.Esc(SteamPath) + "\",");
                    sb.AppendLine("  \"stremioPath\": \"" + Program.Esc(StremioPath) + "\",");
                    sb.AppendLine("  \"swgohPath\": \"" + Program.Esc(SwgohPath) + "\",");
                    sb.AppendLine("  \"stremioAudioDevice\": \"" + Program.Esc(StremioAudioDevice) + "\",");
                    sb.AppendLine("  \"idleTimeoutSeconds\": " + IdleTimeoutSeconds + ",");
                    sb.AppendLine("  \"weatherAuto\": " + (WeatherAuto ? "true" : "false") + ",");
                    sb.AppendLine("  \"weatherCity\": \"" + Program.Esc(WeatherCity) + "\",");
                    sb.AppendLine("  \"weatherLat\": \"" + Program.Esc(WeatherLat) + "\",");
                    sb.AppendLine("  \"weatherLon\": \"" + Program.Esc(WeatherLon) + "\",");
                    sb.AppendLine("  \"favoriteTeams\": \"" + Program.Esc(FavoriteTeams) + "\",");
                    sb.AppendLine("  \"autoUsbAdb\": " + (AutoUsbAdb ? "true" : "false") + ",");
                    sb.AppendLine("  \"adbPath\": \"" + Program.Esc(AdbPath) + "\",");
                    sb.AppendLine("  \"disconnectSleepSeconds\": " + DisconnectSleepSeconds + ",");
                    sb.AppendLine("  \"demoMode\": " + (DemoMode ? "true" : "false") + ",");
                    sb.AppendLine("  \"antigravityBeesEnabled\": " + (AntigravityBeesEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"antigravityQueenName\": \"" + Program.Esc(NormalizeQueenName(AntigravityQueenName)) + "\",");
                    sb.AppendLine("  \"antigravityShowTokens\": " + (AntigravityShowTokens ? "true" : "false") + ",");
                    sb.AppendLine("  \"antigravityQuotaAlertEnabled\": " + (AntigravityQuotaAlertEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"antigravityQuotaAlertPct\": " + ClampQuotaAlertPct(AntigravityQuotaAlertPct) + ",");
                    sb.AppendLine("  \"antigravityMaxInactiveFlowers\": " + ClampMaxInactiveFlowers(AntigravityMaxInactiveFlowers) + ",");
                    sb.AppendLine("  \"antigravityFlightSpeed\": \"" + Program.Esc(NormalizeFlightSpeed(AntigravityFlightSpeed)) + "\",");
                    sb.AppendLine("  \"antigravityShowTaskLabels\": " + (AntigravityShowTaskLabels ? "true" : "false") + ",");
                    sb.AppendLine("  \"autoStadiumFavorites\": " + (AutoStadiumFavorites ? "true" : "false") + ",");
                    sb.AppendLine("  \"alertTeams\": \"" + Program.Esc(FavoriteTeams) + "\",");
                    sb.AppendLine("  \"favFootballRules\": {");
                    sb.AppendLine("    \"favAutoAlerts\": " + (FavAutoAlerts ? "true" : "false") + ",");
                    sb.AppendLine("    \"favAlertGoals\": " + (FavAlertGoals ? "true" : "false") + ",");
                    sb.AppendLine("    \"favAlertKickoff\": " + (FavAlertKickoff ? "true" : "false") + ",");
                    sb.AppendLine("    \"favAlertRedCards\": " + (FavAlertRedCards ? "true" : "false") + ",");
                    sb.AppendLine("    \"favAlertYellowCards\": " + (FavAlertYellowCards ? "true" : "false") + ",");
                    sb.AppendLine("    \"favFinalOverlay\": " + (FavFinalOverlay ? "true" : "false") + ",");
                    sb.AppendLine("    \"favChampionOverlay\": " + (FavChampionOverlay ? "true" : "false") + ",");
                    sb.AppendLine("    \"favGoalJumpScreen\": " + (FavGoalJumpScreen ? "true" : "false") + ",");
                    sb.AppendLine("    \"favAlertVibration\": " + (FavAlertVibration ? "true" : "false"));
                    sb.AppendLine("  },");
                    sb.AppendLine("  \"hwAlertsEnabled\": " + (HwAlertsEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"cpuTempAlertC\": " + CpuTempAlertC + ",");
                    sb.AppendLine("  \"gpuTempAlertC\": " + GpuTempAlertC + ",");
                    sb.AppendLine("  \"diskLowAlertGB\": " + DiskLowAlertGB + ",");
                    int safeBattWarn = ClampPhoneBattWarnC(PhoneBattTempWarnC);
                    int safeBattCrit = ClampPhoneBattCritC(PhoneBattTempCritC, safeBattWarn);
                    sb.AppendLine("  \"phoneBattTempAlertsEnabled\": " + (PhoneBattTempAlertsEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"phoneBattTempWarnC\": " + safeBattWarn + ",");
                    sb.AppendLine("  \"phoneBattTempCritC\": " + safeBattCrit + ",");
                    sb.AppendLine("  \"voiceProximityEnabled\": " + (VoiceProximityEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"voiceHotkeyEnabled\": " + (VoiceHotkeyEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"voiceBtButtonEnabled\": " + (VoiceBtButtonEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"voiceGamepadEnabled\": " + (VoiceGamepadEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"voiceWhisperKeepLoaded\": " + (VoiceWhisperKeepLoaded ? "true" : "false") + ",");
                    sb.AppendLine("  \"voiceWhisperDir\": \"" + Program.Esc(VoiceWhisperDir ?? "") + "\",");
                    sb.AppendLine("  \"gamepadTouchpadNavEnabled\": " + (GamepadTouchpadNavEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"windowX\": " + WindowX + ",");
                    sb.AppendLine("  \"windowY\": " + WindowY + ",");
                    sb.AppendLine("  \"windowWidth\": " + Math.Max(800, WindowWidth) + ",");
                    sb.AppendLine("  \"windowHeight\": " + Math.Max(520, WindowHeight) + ",");
                    sb.AppendLine("  \"windowMaximized\": " + (WindowMaximized ? "true" : "false") + ",");
                    sb.AppendLine("  \"lastActiveTab\": " + ((LastActiveTab >= 0 && LastActiveTab <= 7) ? LastActiveTab : 0) + ",");
                    sb.AppendLine("  \"pcAutoBrightEnabled\": " + (PcAutoBrightEnabled ? "true" : "false") + ",");
                    sb.AppendLine("  \"pcAutoBrightIgnoreGamesPrimary\": " + (PcAutoBrightIgnoreGamesPrimary ? "true" : "false") + ",");
                    sb.AppendLine("  \"pcAutoBrightTransitionSpeed\": \"" + Program.Esc(NormalizePcBrightTransitionSpeed(PcAutoBrightTransitionSpeed)) + "\",");
                    sb.AppendLine("  \"pcDisplayConfigs\": [");
                    List<PcDisplayBrightConfig> dispCfgs = GetPcDisplayConfigsSnapshot();
                    for (int i = 0; i < dispCfgs.Count; i++)
                    {
                        PcDisplayBrightConfig dc = dispCfgs[i];
                        sb.Append("    {\"key\":\"").Append(Program.Esc(dc.Key))
                          .Append("\",\"friendlyName\":\"").Append(Program.Esc(dc.FriendlyName))
                          .Append("\",\"enabled\":").Append(dc.Enabled ? "true" : "false")
                          .Append(",\"curveScale\":").Append(PcDisplayBrightConfig.ClampCurveScale(dc.CurveScale).ToString("F2", CultureInfo.InvariantCulture))
                          .Append(",\"maxDimPct\":").Append(PcDisplayBrightConfig.ClampMaxDimPct(dc.MaxDimPct))
                          .Append("}");
                        if (i < dispCfgs.Count - 1) sb.Append(",");
                        sb.AppendLine();
                    }
                    sb.AppendLine("  ],");
                    sb.AppendLine("  \"deckIconSize\": \"" + Program.Esc(SanitizeDeckIconSize(DeckIconSize)) + "\",");
                    sb.AppendLine("  \"specialRules\": {");
                    sb.AppendLine("    \"stremioAutoAudio\": " + (StremioAutoAudio ? "true" : "false") + ",");
                    sb.AppendLine("    \"stremioMonitor2Fullscreen\": " + (StremioMonitor2Fullscreen ? "true" : "false") + ",");
                    sb.AppendLine("    \"swgohHideEaApp\": " + (SwgohHideEaApp ? "true" : "false"));
                    sb.AppendLine("  },");
                    sb.AppendLine("  \"customButtons\": [");
                    List<CustomButtonConfig> btns = GetCustomButtonsSnapshot();
                    if (btns.Count == 0)
                    {
                        btns = CreateDefaultButtons();
                    }
                    for (int i = 0; i < btns.Count; i++)
                    {
                        CustomButtonConfig b = btns[i];
                        sb.Append("    {\"id\":\"").Append(Program.Esc(b.Id))
                          .Append("\",\"label\":\"").Append(Program.Esc(b.Label))
                          .Append("\",\"kind\":\"").Append(Program.Esc(SanitizeKind(b.Kind)))
                          .Append("\",\"target\":\"").Append(Program.Esc(b.Target))
                          .Append("\",\"enabled\":").Append(b.Enabled ? "true" : "false")
                          .Append(",\"icon\":\"").Append(Program.Esc(b.Icon))
                          .Append("\",\"monitor\":\"").Append(Program.Esc(SanitizeMonitor(b.Monitor)))
                          .Append("\",\"color\":\"").Append(Program.Esc(b.Color ?? ""))
                          .Append("\",\"collapsedOnly\":").Append(b.CollapsedOnly ? "true" : "false")
                          .Append("}");
                        if (i < btns.Count - 1) sb.Append(",");
                        sb.AppendLine();
                    }
                    sb.AppendLine("  ]");
                    sb.AppendLine("}");
                    Program.WriteFileAtomically(path, sb.ToString());
                    ok = true;
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("AppConfig.Save", ex);
                    ok = false;
                }
            }
            if (ok)
            {
                InvalidateClientConfigCache();
                Program.InvalidateStatsCache();
            }
            return ok;
        }

        public static string[] SplitTeamsList(string rawText)
        {
            if (string.IsNullOrEmpty(rawText)) return new string[0];
            string[] raw = rawText.Split(new char[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> list = new List<string>();
            for (int i = 0; i < raw.Length; i++)
            {
                string t = raw[i].Trim();
                if (t.Length == 0) continue;
                bool exists = false;
                for (int j = 0; j < list.Count; j++)
                {
                    if (string.Equals(list[j], t, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                }
                if (!exists) list.Add(t);
            }
            return list.ToArray();
        }

        public static string[] GetFavoriteTeamsList()
        {
            return SplitTeamsList(FavoriteTeams);
        }

        public static string[] GetAlertTeamsList()
        {
            return FavAutoAlerts ? GetFavoriteTeamsList() : new string[0];
        }

        public static string BuildClientConfigJson()
        {
            long genAtStart;
            lock (ClientConfigCacheLock)
            {
                if (CachedClientConfigJson != null) return CachedClientConfigJson;
                genAtStart = ClientConfigGen;
            }

            string[] teams = GetFavoriteTeamsList();
            string[] alertTeams = GetAlertTeamsList();
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"weatherCity\":\"").Append(Program.Esc(WeatherCity)).Append("\",");
            sb.Append("\"weatherLat\":\"").Append(Program.Esc(WeatherLat)).Append("\",");
            sb.Append("\"weatherLon\":\"").Append(Program.Esc(WeatherLon)).Append("\",");
            sb.Append("\"weatherAuto\":").Append(WeatherAuto ? "true" : "false").Append(",");
            sb.Append("\"disconnectSleepSeconds\":").Append(DisconnectSleepSeconds).Append(",");
            sb.Append("\"autoStadiumFavorites\":").Append(AutoStadiumFavorites ? "true" : "false").Append(",");
            sb.Append("\"deckIconSize\":\"").Append(Program.Esc(SanitizeDeckIconSize(DeckIconSize))).Append("\",");
            sb.Append("\"favFootballRules\":{");
            sb.Append("\"autoAlerts\":").Append(FavAutoAlerts ? "true" : "false").Append(",");
            sb.Append("\"goals\":").Append(FavAlertGoals ? "true" : "false").Append(",");
            sb.Append("\"kickoff\":").Append(FavAlertKickoff ? "true" : "false").Append(",");
            sb.Append("\"redCards\":").Append(FavAlertRedCards ? "true" : "false").Append(",");
            sb.Append("\"yellowCards\":").Append(FavAlertYellowCards ? "true" : "false").Append(",");
            sb.Append("\"finalOverlay\":").Append(FavFinalOverlay ? "true" : "false").Append(",");
            sb.Append("\"championOverlay\":").Append(FavChampionOverlay ? "true" : "false").Append(",");
            sb.Append("\"goalJumpScreen\":").Append(FavGoalJumpScreen ? "true" : "false").Append(",");
            sb.Append("\"vibration\":").Append(FavAlertVibration ? "true" : "false").Append(",");
            sb.Append("\"autoStadium\":").Append(AutoStadiumFavorites ? "true" : "false");
            sb.Append("},");
            sb.Append("\"favoriteTeams\":[");
            for (int i = 0; i < teams.Length; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("\"").Append(Program.Esc(teams[i])).Append("\"");
            }
            sb.Append("],");
            sb.Append("\"alertTeams\":[");
            for (int i = 0; i < alertTeams.Length; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("\"").Append(Program.Esc(alertTeams[i])).Append("\"");
            }
            sb.Append("],");
            sb.Append("\"hwAlerts\":{");
            sb.Append("\"enabled\":").Append(HwAlertsEnabled ? "true" : "false").Append(",");
            sb.Append("\"cpuTempC\":").Append(CpuTempAlertC).Append(",");
            sb.Append("\"gpuTempC\":").Append(GpuTempAlertC).Append(",");
            sb.Append("\"diskLowGB\":").Append(DiskLowAlertGB);
            sb.Append("},");
            int cBattWarn = ClampPhoneBattWarnC(PhoneBattTempWarnC);
            int cBattCrit = ClampPhoneBattCritC(PhoneBattTempCritC, cBattWarn);
            sb.Append("\"phoneBattTempAlerts\":{");
            sb.Append("\"enabled\":").Append(PhoneBattTempAlertsEnabled ? "true" : "false").Append(",");
            sb.Append("\"warnC\":").Append(cBattWarn).Append(",");
            sb.Append("\"critC\":").Append(cBattCrit);
            sb.Append("},");
            sb.Append("\"voice\":{");
            sb.Append("\"proximity\":").Append(VoiceProximityEnabled ? "true" : "false").Append(",");
            sb.Append("\"hotkey\":").Append(VoiceHotkeyEnabled ? "true" : "false");
            sb.Append("},");
            sb.Append("\"demoMode\":").Append(DemoSimulator.Enabled ? "true" : "false").Append(",");
            sb.Append("\"antigravityBees\":").Append(AntigravityBeesEnabled ? "true" : "false").Append(",");
            sb.Append("\"specialRules\":{");
            sb.Append("\"stremioAutoAudio\":").Append(StremioAutoAudio ? "true" : "false").Append(",");
            sb.Append("\"stremioMonitor2Fullscreen\":").Append(StremioMonitor2Fullscreen ? "true" : "false").Append(",");
            sb.Append("\"swgohHideEaApp\":").Append(SwgohHideEaApp ? "true" : "false");
            sb.Append("},");
            sb.Append("\"customButtons\":[");
            List<CustomButtonConfig> btns = GetCustomButtonsSnapshot();
            for (int i = 0; i < btns.Count; i++)
            {
                if (i > 0) sb.Append(",");
                CustomButtonConfig b = btns[i];
                sb.Append("{\"id\":\"").Append(Program.Esc(b.Id))
                  .Append("\",\"label\":\"").Append(Program.Esc(b.Label))
                  .Append("\",\"kind\":\"").Append(Program.Esc(SanitizeKind(b.Kind)))
                  .Append("\",\"target\":\"").Append(Program.Esc(b.Target))
                  .Append("\",\"enabled\":").Append(b.Enabled ? "true" : "false")
                  .Append(",\"icon\":\"").Append(Program.Esc(b.Icon))
                  .Append("\",\"monitor\":\"").Append(Program.Esc(SanitizeMonitor(b.Monitor)))
                  .Append("\",\"color\":\"").Append(Program.Esc(b.Color ?? ""))
                  .Append("\",\"collapsedOnly\":").Append(b.CollapsedOnly ? "true" : "false")
                  .Append("}");
            }
            sb.Append("]}");
            string result = sb.ToString();
            lock (ClientConfigCacheLock)
            {
                if (ClientConfigGen == genAtStart)
                {
                    CachedClientConfigJson = result;
                }
            }
            return result;
        }

        public static string ExtractJsonString(string json, string key)
        {
            return JsonMini.ExtractString(json, key);
        }

        public static int ExtractJsonInt(string json, string key, int defaultValue)
        {
            return JsonMini.ExtractInt(json, key, defaultValue);
        }

        public static bool ExtractJsonBool(string json, string key, bool defaultValue)
        {
            return JsonMini.ExtractBool(json, key, defaultValue);
        }

        public static double ExtractJsonDouble(string json, string key, double defaultValue)
        {
            return JsonMini.ExtractDouble(json, key, defaultValue);
        }
    }

    static class AppLogger
    {
        private static readonly object LogLock = new object();
        private static readonly List<string> RecentErrors = new List<string>();
        private static string LogPath = "";
        private const long MaxLogBytes = 262144;
        private const int MaxMemoryErrors = 30;

        public static void Init(string baseDir)
        {
            lock (LogLock)
            {
                LogPath = Path.Combine(baseDir, "mando.log");
            }
        }

        public static void LogError(string context, Exception ex)
        {
            string msg = ex != null ? (ex.GetType().Name + ": " + ex.Message) : "Error desconocido";
            LogError(context, msg);
        }

        public static void LogError(string context, string message)
        {
            string entry = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " [" + (context ?? "app") + "] " + (message ?? "");
            lock (LogLock)
            {
                RecentErrors.Add(entry);
                while (RecentErrors.Count > MaxMemoryErrors) RecentErrors.RemoveAt(0);
                if (string.IsNullOrEmpty(LogPath)) return;
                try
                {
                    if (File.Exists(LogPath))
                    {
                        FileInfo fi = new FileInfo(LogPath);
                        if (fi.Length > MaxLogBytes)
                        {
                            string prev = File.ReadAllText(LogPath, Encoding.UTF8);
                            int cut = Math.Max(0, prev.Length - (int)(MaxLogBytes / 2));
                            File.WriteAllText(LogPath, prev.Substring(cut), Encoding.UTF8);
                        }
                    }
                    File.AppendAllText(LogPath, entry + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }

        public static string BuildDiagJson(double uptimeSec, bool clientActive, bool nvidiaRunning, long cacheHits, long cacheMisses, long processSnapshots, bool usbConnected, string usbSerial)
        {
            double wsMB = 0;
            double privMB = 0;
            int handles = 0;
            int threads = 0;
            try
            {
                using (Process cur = Process.GetCurrentProcess())
                {
                    wsMB = cur.WorkingSet64 / (1024.0 * 1024.0);
                    privMB = cur.PrivateMemorySize64 / (1024.0 * 1024.0);
                    handles = cur.HandleCount;
                    threads = cur.Threads.Count;
                }
            }
            catch { }

            StringBuilder sb = new StringBuilder();
            sb.Append("{");
            sb.Append("\"uptimeSec\":").Append(uptimeSec.ToString("F1", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"clientActive\":").Append(clientActive ? "true" : "false").Append(",");
            sb.Append("\"nvidiaRunning\":").Append(nvidiaRunning ? "true" : "false").Append(",");
            sb.Append("\"usbConnected\":").Append(usbConnected ? "true" : "false").Append(",");
            sb.Append("\"usbSerial\":\"").Append(Program.Esc(usbSerial ?? "")).Append("\",");
            sb.Append("\"statsCacheHits\":").Append(cacheHits).Append(",");
            sb.Append("\"statsCacheMisses\":").Append(cacheMisses).Append(",");
            sb.Append("\"processSnapshots\":").Append(processSnapshots).Append(",");
            sb.Append("\"workingSetMB\":").Append(wsMB.ToString("F2", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"privateMB\":").Append(privMB.ToString("F2", CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"handles\":").Append(handles).Append(",");
            sb.Append("\"threads\":").Append(threads).Append(",");
            sb.Append("\"recentErrors\":[");
            lock (LogLock)
            {
                for (int i = 0; i < RecentErrors.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append("\"").Append(Program.Esc(RecentErrors[i])).Append("\"");
                }
            }
            sb.Append("]}");
            return sb.ToString();
        }
    }
}
