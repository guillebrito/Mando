using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Mando
{
    internal static class GamepadTouchpadWatcher
    {
        private const ushort VID_SONY = 0x054C;
        private const ushort PID_DS4_V1 = 0x05C4;
        private const ushort PID_DS4_V2 = 0x09CC;
        private const ushort PID_DS4_DONGLE = 0x0BA0;
        private const ushort PID_DUALSENSE = 0x0CE6;
        private const ushort PID_DUALSENSE_EDGE = 0x0DF2;

        private const uint DIGCF_PRESENT = 0x00000002;
        private const uint DIGCF_DEVICEINTERFACE = 0x00000010;

        private const uint GENERIC_READ = 0x80000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;

        private const int ERROR_IO_PENDING = 997;
        private const uint WAIT_OBJECT_0 = 0;
        private const uint WAIT_TIMEOUT = 258;

        private const int SWIPE_MIN_DX = 340;
        private const double SWIPE_HORIZ_RATIO = 1.6;
        private const long SWIPE_MIN_MS = 20;
        private const long SWIPE_MAX_MS = 900;
        private const long SWIPE_COOLDOWN_MS = 380;
        private const long VOICE_COMBO_COOLDOWN_MS = 650;

        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        private class DeviceInfo
        {
            public string Path;
            public ushort ProductId;
            public bool IsDualSense;
            public int InputReportLen;
            public int FeatureReportLen;
        }

        private class TouchGestureState
        {
            public bool Tracking;
            public int TrackId;
            public int StartX;
            public int StartY;
            public int LastX;
            public int LastY;
            public long StartMs;
            public bool Fired;
            public bool Cancelled;
            public long LastSwipeMs;
            public bool VoiceComboLatched;
            public long LastVoiceTriggerMs;

            public void Reset()
            {
                Tracking = false;
                TrackId = -1;
                StartX = 0;
                StartY = 0;
                LastX = 0;
                LastY = 0;
                StartMs = 0;
                Fired = false;
                Cancelled = false;
                VoiceComboLatched = false;
            }
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetAttributes(IntPtr hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(IntPtr hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetFeature(IntPtr hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr deviceInfoSet,
            IntPtr deviceInfoData,
            ref Guid interfaceClassGuid,
            uint memberIndex,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(
            IntPtr deviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
            IntPtr deviceInterfaceDetailData,
            uint deviceInterfaceDetailDataSize,
            out uint requiredSize,
            IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool ReadFile(
            IntPtr hFile,
            IntPtr lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool GetOverlappedResult(
            IntPtr hFile,
            IntPtr lpOverlapped,
            out uint lpNumberOfBytesTransferred,
            [MarshalAs(UnmanagedType.U1)] bool bWait);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool CancelIo(IntPtr hFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateEvent(
            IntPtr lpEventAttributes,
            [MarshalAs(UnmanagedType.U1)] bool bManualReset,
            [MarshalAs(UnmanagedType.U1)] bool bInitialState,
            string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool ResetEvent(IntPtr hEvent);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        private static bool IsWatcherNeeded()
        {
            return AppConfig.GamepadTouchpadNavEnabled || AppConfig.VoiceGamepadEnabled;
        }

        public static void RunLoop()
        {
            while (Program.Running)
            {
                try
                {
                    if (!IsWatcherNeeded())
                    {
                        if (Program.ShutdownEvent.WaitOne(1000)) break;
                        continue;
                    }

                    DeviceInfo dev = FindPlayStationGamepad();
                    if (dev == null)
                    {
                        SleepInterruptible(2500);
                        continue;
                    }

                    MonitorDevice(dev);
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("GamepadTouchpadWatcher.RunLoop", ex);
                    SleepInterruptible(2500);
                }
            }
        }

        private static void SleepInterruptible(int totalMs)
        {
            int elapsed = 0;
            while (elapsed < totalMs && Program.Running && IsWatcherNeeded())
            {
                int chunk = Math.Min(500, totalMs - elapsed);
                if (Program.ShutdownEvent.WaitOne(chunk)) break;
                elapsed += chunk;
            }
        }

        private static bool IsSupportedSonyPid(ushort pid, out bool isDualSense)
        {
            isDualSense = false;
            if (pid == PID_DS4_V1 || pid == PID_DS4_V2 || pid == PID_DS4_DONGLE)
            {
                return true;
            }
            if (pid == PID_DUALSENSE || pid == PID_DUALSENSE_EDGE)
            {
                isDualSense = true;
                return true;
            }
            return false;
        }

        private static DeviceInfo FindPlayStationGamepad()
        {
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);

            IntPtr devInfoSet = SetupDiGetClassDevs(ref hidGuid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (devInfoSet == IntPtr.Zero || devInfoSet == INVALID_HANDLE_VALUE)
            {
                return null;
            }

            IntPtr detailBuf = IntPtr.Zero;
            try
            {
                const uint detailBufSize = 1024;
                detailBuf = Marshal.AllocHGlobal((int)detailBufSize);
                int cbSizeDetail = IntPtr.Size == 8 ? 8 : 6;

                SP_DEVICE_INTERFACE_DATA ifData = new SP_DEVICE_INTERFACE_DATA();
                ifData.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));

                for (uint i = 0; SetupDiEnumDeviceInterfaces(devInfoSet, IntPtr.Zero, ref hidGuid, i, ref ifData); i++)
                {
                    Marshal.WriteInt32(detailBuf, cbSizeDetail);
                    uint reqSize = 0;
                    if (!SetupDiGetDeviceInterfaceDetailW(devInfoSet, ref ifData, detailBuf, detailBufSize, out reqSize, IntPtr.Zero))
                    {
                        continue;
                    }

                    string path = Marshal.PtrToStringUni(new IntPtr(detailBuf.ToInt64() + 4));
                    if (string.IsNullOrEmpty(path)) continue;
                    // Fast pre-filter: Sony VID 0x054C always appears in USB/BT HID interface paths
                    if (path.IndexOf("054c", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    IntPtr hQuery = CreateFile(
                        path,
                        0,
                        FILE_SHARE_READ | FILE_SHARE_WRITE,
                        IntPtr.Zero,
                        OPEN_EXISTING,
                        0,
                        IntPtr.Zero);
                    if (hQuery == IntPtr.Zero || hQuery == INVALID_HANDLE_VALUE)
                    {
                        continue;
                    }

                    try
                    {
                        HIDD_ATTRIBUTES attrs = new HIDD_ATTRIBUTES();
                        attrs.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                        if (!HidD_GetAttributes(hQuery, ref attrs)) continue;
                        if (attrs.VendorID != VID_SONY) continue;

                        bool isDualSense;
                        if (!IsSupportedSonyPid(attrs.ProductID, out isDualSense)) continue;

                        IntPtr preparsed = IntPtr.Zero;
                        if (!HidD_GetPreparsedData(hQuery, out preparsed) || preparsed == IntPtr.Zero) continue;
                        try
                        {
                            HIDP_CAPS caps;
                            if (HidP_GetCaps(preparsed, out caps) != 0x00110000) continue;
                            if (caps.UsagePage != 1 || (caps.Usage != 5 && caps.Usage != 4)) continue;
                            if (caps.InputReportByteLength < 32) continue;

                            DeviceInfo info = new DeviceInfo();
                            info.Path = path;
                            info.ProductId = attrs.ProductID;
                            info.IsDualSense = isDualSense;
                            info.InputReportLen = caps.InputReportByteLength;
                            info.FeatureReportLen = caps.FeatureReportByteLength;
                            return info;
                        }
                        finally
                        {
                            try { HidD_FreePreparsedData(preparsed); } catch { }
                        }
                    }
                    finally
                    {
                        try { CloseHandle(hQuery); } catch { }
                    }
                }
            }
            finally
            {
                if (detailBuf != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(detailBuf);
                }
                try { SetupDiDestroyDeviceInfoList(devInfoSet); } catch { }
            }

            return null;
        }

        private static void TryEnableDs4ExtendedReport(DeviceInfo dev)
        {
            if (dev.IsDualSense || dev.FeatureReportLen < 37) return;
            IntPtr hSync = CreateFile(
                dev.Path,
                0,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero);
            if (hSync == IntPtr.Zero || hSync == INVALID_HANDLE_VALUE) return;
            try
            {
                byte[] fbuf = new byte[Math.Max(64, dev.FeatureReportLen)];
                fbuf[0] = 0x02;
                HidD_GetFeature(hSync, fbuf, dev.FeatureReportLen);
            }
            catch { }
            finally
            {
                try { CloseHandle(hSync); } catch { }
            }
        }

        private static void MonitorDevice(DeviceInfo dev)
        {
            IntPtr hDevice = CreateFile(
                dev.Path,
                GENERIC_READ,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                FILE_FLAG_OVERLAPPED,
                IntPtr.Zero);

            if (hDevice == IntPtr.Zero || hDevice == INVALID_HANDLE_VALUE)
            {
                int err = Marshal.GetLastWin32Error();
                AppLogger.LogError("GamepadTouchpadWatcher.Open", "No se pudo abrir HID PID 0x" + dev.ProductId.ToString("X4") + " (err=" + err + ")");
                SleepInterruptible(2000);
                return;
            }

            IntPtr hEvent = CreateEvent(IntPtr.Zero, true, false, null);
            if (hEvent == IntPtr.Zero)
            {
                CloseHandle(hDevice);
                SleepInterruptible(1500);
                return;
            }

            byte[] buf = new byte[Math.Max(64, dev.InputReportLen)];
            GCHandle bufHandle = GCHandle.Alloc(buf, GCHandleType.Pinned);
            IntPtr ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            bool ioPending = false;
            bool triedFeature02 = false;
            bool disconnected = false;
            TouchGestureState gesture = new TouchGestureState();
            Stopwatch clock = Stopwatch.StartNew();

            try
            {
                while (Program.Running && IsWatcherNeeded())
                {
                    if (!ioPending)
                    {
                        ResetEvent(hEvent);
                        NativeOverlapped ov = new NativeOverlapped();
                        ov.EventHandle = hEvent;
                        Marshal.StructureToPtr(ov, ovPtr, false);

                        uint readNow = 0;
                        bool ok = ReadFile(hDevice, bufHandle.AddrOfPinnedObject(), (uint)buf.Length, out readNow, ovPtr);
                        if (ok)
                        {
                            if (readNow > 0)
                            {
                                ProcessReport(dev, buf, (int)readNow, clock.ElapsedMilliseconds, gesture, ref triedFeature02);
                            }
                            continue;
                        }

                        int err = Marshal.GetLastWin32Error();
                        if (err != ERROR_IO_PENDING)
                        {
                            disconnected = true;
                            break;
                        }
                        ioPending = true;
                    }

                    uint waitRes = WaitForSingleObject(hEvent, 500);
                    if (waitRes == WAIT_TIMEOUT)
                    {
                        continue;
                    }
                    if (waitRes != WAIT_OBJECT_0)
                    {
                        disconnected = true;
                        break;
                    }

                    uint bytesRead = 0;
                    bool got = GetOverlappedResult(hDevice, ovPtr, out bytesRead, false);
                    ioPending = false;
                    if (!got)
                    {
                        disconnected = true;
                        break;
                    }

                    if (bytesRead > 0)
                    {
                        ProcessReport(dev, buf, (int)bytesRead, clock.ElapsedMilliseconds, gesture, ref triedFeature02);
                    }
                }
            }
            finally
            {
                if (ioPending)
                {
                    try { CancelIo(hDevice); } catch { }
                    uint dummy = 0;
                    try { GetOverlappedResult(hDevice, ovPtr, out dummy, true); } catch { }
                }
                gesture.Reset();
                Marshal.FreeHGlobal(ovPtr);
                if (bufHandle.IsAllocated) bufHandle.Free();
                try { CloseHandle(hEvent); } catch { }
                try { CloseHandle(hDevice); } catch { }
            }

            if (disconnected)
            {
                SleepInterruptible(1000);
            }
        }

        private static void CheckVoiceCombo(bool sharePressed, bool clickPressed, long nowMs, TouchGestureState g)
        {
            if (!AppConfig.VoiceGamepadEnabled)
            {
                g.VoiceComboLatched = false;
                return;
            }

            bool comboDown = sharePressed && clickPressed;
            if (comboDown)
            {
                g.Cancelled = true;
                if (!g.VoiceComboLatched && (g.LastVoiceTriggerMs == 0 || (nowMs - g.LastVoiceTriggerMs) >= VOICE_COMBO_COOLDOWN_MS))
                {
                    g.VoiceComboLatched = true;
                    g.LastVoiceTriggerMs = nowMs;
                    PcVoiceOnDemand.TriggerGamepadVoice();
                }
            }
            else
            {
                g.VoiceComboLatched = false;
            }
        }

        private static void ProcessReport(DeviceInfo dev, byte[] buf, int len, long nowMs, TouchGestureState g, ref bool triedFeature02)
        {
            if (len <= 0) return;
            byte reportId = buf[0];

            if (!dev.IsDualSense)
            {
                if (reportId == 0x11 && len >= 44)
                {
                    bool sharePressed = (buf[8] & 0x10) != 0;
                    bool clickPressed = (buf[9] & 0x02) != 0;
                    CheckVoiceCombo(sharePressed, clickPressed, nowMs, g);
                    if (AppConfig.GamepadTouchpadNavEnabled)
                    {
                        int pktCount = buf[35];
                        if (pktCount < 1) pktCount = 1;
                        if (pktCount > 4) pktCount = 4;
                        for (int i = 0; i < pktCount; i++)
                        {
                            int p = 36 + i * 9;
                            if (p + 6 > len) break;
                            ProcessTouchPacket(buf[p + 1], buf[p + 2], buf[p + 3], buf[p + 4], buf[p + 5], clickPressed, nowMs, g);
                        }
                    }
                }
                else if (reportId == 0x01 && len >= 42)
                {
                    bool sharePressed = (buf[6] & 0x10) != 0;
                    bool clickPressed = (buf[7] & 0x02) != 0;
                    CheckVoiceCombo(sharePressed, clickPressed, nowMs, g);
                    if (AppConfig.GamepadTouchpadNavEnabled)
                    {
                        int pktCount = buf[33];
                        if (pktCount < 1) pktCount = 1;
                        if (pktCount > 4) pktCount = 4;
                        for (int i = 0; i < pktCount; i++)
                        {
                            int p = 34 + i * 9;
                            if (p + 6 > len) break;
                            ProcessTouchPacket(buf[p + 1], buf[p + 2], buf[p + 3], buf[p + 4], buf[p + 5], clickPressed, nowMs, g);
                        }
                    }
                }
                else if (reportId == 0x01 && len < 32)
                {
                    if (len >= 10)
                    {
                        bool sharePressed = (buf[6] & 0x10) != 0;
                        bool clickPressed = (buf[7] & 0x02) != 0;
                        CheckVoiceCombo(sharePressed, clickPressed, nowMs, g);
                    }
                    if (!triedFeature02)
                    {
                        triedFeature02 = true;
                        TryEnableDs4ExtendedReport(dev);
                    }
                }
            }
            else
            {
                if (reportId == 0x01 && len >= 42)
                {
                    bool sharePressed = (buf[9] & 0x10) != 0;
                    bool clickPressed = (buf[10] & 0x02) != 0;
                    CheckVoiceCombo(sharePressed, clickPressed, nowMs, g);
                    if (AppConfig.GamepadTouchpadNavEnabled)
                    {
                        ProcessTouchPacket(buf[33], buf[34], buf[35], buf[36], buf[37], clickPressed, nowMs, g);
                    }
                }
                else if (reportId == 0x31 && len >= 43)
                {
                    bool sharePressed = (buf[10] & 0x10) != 0;
                    bool clickPressed = (buf[11] & 0x02) != 0;
                    CheckVoiceCombo(sharePressed, clickPressed, nowMs, g);
                    if (AppConfig.GamepadTouchpadNavEnabled)
                    {
                        ProcessTouchPacket(buf[34], buf[35], buf[36], buf[37], buf[38], clickPressed, nowMs, g);
                    }
                }
            }
        }

        private static void ProcessTouchPacket(byte f0, byte xLo, byte xyMix, byte yHi, byte f1, bool clickPressed, long nowMs, TouchGestureState g)
        {
            bool f0Active = (f0 & 0x80) == 0;
            int f0Id = f0 & 0x7F;
            bool f1Active = (f1 & 0x80) == 0;
            int x = xLo | ((xyMix & 0x0F) << 8);
            int y = ((xyMix & 0xF0) >> 4) | (yHi << 4);

            if (f0Active)
            {
                if (!g.Tracking || f0Id != g.TrackId)
                {
                    g.Tracking = true;
                    g.TrackId = f0Id;
                    g.StartX = x;
                    g.StartY = y;
                    g.LastX = x;
                    g.LastY = y;
                    g.StartMs = nowMs;
                    g.Fired = false;
                    g.Cancelled = clickPressed || f1Active;
                    return;
                }

                if (clickPressed || f1Active)
                {
                    g.Cancelled = true;
                    return;
                }

                g.LastX = x;
                g.LastY = y;

                if (!g.Fired && !g.Cancelled)
                {
                    TryFireSwipe(nowMs, g);
                }
            }
            else if (g.Tracking)
            {
                if (!g.Fired && !g.Cancelled && !clickPressed)
                {
                    TryFireSwipe(nowMs, g);
                }
                g.Tracking = false;
                g.TrackId = -1;
            }
        }

        private static void TryFireSwipe(long nowMs, TouchGestureState g)
        {
            int dx = g.LastX - g.StartX;
            int dy = g.LastY - g.StartY;
            long dt = nowMs - g.StartMs;
            int absDx = Math.Abs(dx);
            int absDy = Math.Abs(dy);

            if (absDx < SWIPE_MIN_DX) return;
            if (absDx < (int)(absDy * SWIPE_HORIZ_RATIO)) return;
            if (dt < SWIPE_MIN_MS || dt > SWIPE_MAX_MS) return;
            if (g.LastSwipeMs > 0 && (nowMs - g.LastSwipeMs) < SWIPE_COOLDOWN_MS) return;

            g.Fired = true;
            g.LastSwipeMs = nowMs;

            // Natural direction matching phone touchscreen: swipe left -> next screen, swipe right -> previous screen
            int delta = dx < 0 ? 1 : -1;
            Program.QueueRemotePageStep(delta);
        }
    }
}
