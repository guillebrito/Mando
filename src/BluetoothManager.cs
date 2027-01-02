using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Foundation;

namespace Mando
{
    public static class BluetoothManager
    {
        // ============================================================
        // Win32 / BluetoothAPIs.dll
        // ============================================================
        private const uint GENERIC_READ = 0x80000000;
        private const uint IOCTL_BTH_DISCONNECT_DEVICE = 0x0041000C;

        [StructLayout(LayoutKind.Sequential)]
        private struct BLUETOOTH_FIND_RADIO_PARAMS
        {
            public int dwSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            public int dwSize;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnUnknown;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fIssueInquiry;
            public byte cTimeoutMultiplier;
            public IntPtr hRadio;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEMTIME
        {
            public ushort wYear;
            public ushort wMonth;
            public ushort wDayOfWeek;
            public ushort wDay;
            public ushort wHour;
            public ushort wMinute;
            public ushort wSecond;
            public ushort wMilliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BLUETOOTH_DEVICE_INFO
        {
            public int dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
            public SYSTEMTIME stLastSeen;
            public SYSTEMTIME stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
        }

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS pbtfrp, out IntPtr phRadio);

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindNextRadio(IntPtr hFind, out IntPtr phRadio);

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindRadioClose(IntPtr hFind);

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp, ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO pbtdi);

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindDeviceClose(IntPtr hFind);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice,
            uint dwIoControlCode,
            ref ulong lpInBuffer,
            uint nInBufferSize,
            IntPtr lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        // ============================================================
        // SetupAPI (DEVPKEY_Bluetooth_Battery / HID DualShock 4)
        // ============================================================
        private const uint DIGCF_PRESENT = 0x00000002;
        private const uint DIGCF_ALLCLASSES = 0x00000004;
        private const uint DIGCF_DEVICEINTERFACE = 0x00000010;
        private const uint DEVPROP_TYPE_BYTE = 0x00000003;
        private const uint DEVPROP_TYPE_UINT32 = 0x00000007;
        private const uint DEVPROP_TYPE_STRING = 0x00000012;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        private const int ERROR_IO_PENDING = 997;
        private const uint WAIT_OBJECT_0 = 0;

        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public uint cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public uint Size;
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

        [StructLayout(LayoutKind.Sequential)]
        private struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        private static readonly DEVPROPKEY DEVPKEY_Bluetooth_Battery = new DEVPROPKEY
        {
            fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),
            pid = 2
        };

        private static readonly DEVPROPKEY DEVPKEY_Device_Parent = new DEVPROPKEY
        {
            fmtid = new Guid("4340A6C5-93FA-4706-972C-7B648008A5A7"),
            pid = 8
        };

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(
            IntPtr ClassGuid,
            [MarshalAs(UnmanagedType.LPWStr)] string Enumerator,
            IntPtr hwndParent,
            uint Flags);

        [DllImport("setupapi.dll", EntryPoint = "SetupDiGetClassDevsW", SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsByGuid(
            ref Guid ClassGuid,
            IntPtr Enumerator,
            IntPtr hwndParent,
            uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr DeviceInfoSet,
            IntPtr DeviceInfoData,
            ref Guid InterfaceClassGuid,
            uint MemberIndex,
            ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(
            IntPtr DeviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData,
            IntPtr DeviceInterfaceDetailData,
            uint DeviceInterfaceDetailDataSize,
            out uint RequiredSize,
            ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool HidD_GetAttributes(SafeFileHandle hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool HidD_GetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, uint reportBufferLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ReadFile(
            SafeFileHandle hFile,
            IntPtr lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetOverlappedResult(
            SafeFileHandle hFile,
            IntPtr lpOverlapped,
            out uint lpNumberOfBytesTransferred,
            [MarshalAs(UnmanagedType.Bool)] bool bWait);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CancelIoEx(SafeFileHandle hFile, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateEventW(
            IntPtr lpEventAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool bManualReset,
            [MarshalAs(UnmanagedType.Bool)] bool bInitialState,
            string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiEnumDeviceInfo(
            IntPtr DeviceInfoSet,
            uint MemberIndex,
            ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDeviceInstanceIdW(
            IntPtr DeviceInfoSet,
            ref SP_DEVINFO_DATA DeviceInfoData,
            StringBuilder DeviceInstanceId,
            int DeviceInstanceIdSize,
            out int RequiredSize);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDevicePropertyW(
            IntPtr DeviceInfoSet,
            ref SP_DEVINFO_DATA DeviceInfoData,
            ref DEVPROPKEY PropertyKey,
            out uint PropertyType,
            byte[] PropertyBuffer,
            uint PropertyBufferSize,
            out uint RequiredSize,
            uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        // ============================================================
        // Core Audio / DeviceTopology / IKsControl (KSPROPSETID_BtAudio)
        // ============================================================
        private const int eAll = 2;
        private const uint DEVICE_STATEMASK_ALL = 0x0000000F;
        private const int CLSCTX_ALL = 23;
        private const uint KSPROPERTY_ONESHOT_RECONNECT = 0;
        private const uint KSPROPERTY_ONESHOT_DISCONNECT = 1;
        private const uint KSPROPERTY_TYPE_GET = 0x00000001;

        private static readonly Guid KSPROPSETID_BtAudio = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");

        [StructLayout(LayoutKind.Sequential)]
        private struct KSPROPERTY
        {
            public Guid Set;
            public uint Id;
            public uint Flags;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint pcDevices);
            [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            [PreserveSig] int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            [PreserveSig] int GetState(out uint pdwState);
        }

        [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDeviceTopology
        {
            [PreserveSig] int GetConnectorCount(out uint pCount);
            [PreserveSig] int GetConnector(uint nIndex, out IConnector ppConnector);
            [PreserveSig] int GetSubunitCount(out uint pCount);
            [PreserveSig] int GetSubunit(uint nIndex, out IntPtr ppSubunit);
            [PreserveSig] int GetPartById(uint nId, out IntPtr ppPart);
            [PreserveSig] int GetDeviceId([MarshalAs(UnmanagedType.LPWStr)] out string ppwstrDeviceId);
        }

        [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IConnector
        {
            [PreserveSig] int GetType(out int pType);
            [PreserveSig] int GetDataFlow(out int pFlow);
            [PreserveSig] int ConnectTo(IConnector pConnectTo);
            [PreserveSig] int Disconnect();
            [PreserveSig] int IsConnected([MarshalAs(UnmanagedType.Bool)] out bool pbConnected);
            [PreserveSig] int GetConnectedTo(out IConnector ppConTo);
            [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string ppwstrConnectorId);
            [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string ppwstrDeviceId);
        }

        [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IKsControl
        {
            [PreserveSig] int KsProperty(ref KSPROPERTY Property, uint PropertyLength, IntPtr PropertyData, uint DataLength, out uint BytesReturned);
            [PreserveSig] int KsMethod(IntPtr Method, uint MethodLength, IntPtr MethodData, uint DataLength, out uint BytesReturned);
            [PreserveSig] int KsEvent(IntPtr Event, uint EventLength, IntPtr EventData, uint DataLength, out uint BytesReturned);
        }

        private class BtDeviceEntry
        {
            public string Address;
            public string Name;
            public uint ClassOfDevice;
            public bool Connected;
            public int? Battery;
            public bool Charging;
            public string Category;
            public string Kind;
        }

        // ============================================================
        // Helpers
        // ============================================================
        private static void ReleaseCom(object obj)
        {
            if (obj != null)
            {
                try { Marshal.ReleaseComObject(obj); } catch { }
            }
        }

        private static T AwaitOp<T>(IAsyncOperation<T> op, int timeoutMs)
        {
            if (op == null) return default(T);
            if (op.Status == AsyncStatus.Completed)
            {
                try { return op.GetResults(); }
                finally { try { op.Close(); } catch { } }
            }
            if (op.Status != AsyncStatus.Started)
            {
                try { op.Close(); } catch { }
                return default(T);
            }
            object sync = new object();
            bool done = false;
            bool disposed = false;
            ManualResetEvent ev = new ManualResetEvent(false);
            op.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
            {
                lock (sync)
                {
                    done = true;
                    if (!disposed)
                    {
                        try { ev.Set(); } catch { }
                    }
                }
            };
            bool signaled = false;
            try
            {
                lock (sync)
                {
                    signaled = done || op.Status != AsyncStatus.Started;
                }
                if (!signaled)
                {
                    signaled = ev.WaitOne(timeoutMs);
                }
                if (!signaled && op.Status == AsyncStatus.Started)
                {
                    try { op.Cancel(); } catch { }
                }
            }
            finally
            {
                lock (sync)
                {
                    disposed = true;
                    try { ev.Dispose(); } catch { }
                }
            }
            try
            {
                if (op.Status == AsyncStatus.Completed) return op.GetResults();
                return default(T);
            }
            finally
            {
                try { if (op.Status != AsyncStatus.Started) op.Close(); } catch { }
            }
        }

        private static string NormalizeMac(string addrHex)
        {
            if (string.IsNullOrEmpty(addrHex)) return "";
            StringBuilder sb = new StringBuilder(12);
            for (int i = 0; i < addrHex.Length; i++)
            {
                char c = addrHex[i];
                if (c == ':' || c == '-' || c == ' ') continue;
                bool isHex = (c >= '0' && c <= '9') ||
                             (c >= 'a' && c <= 'f') ||
                             (c >= 'A' && c <= 'F');
                if (!isHex) return "";
                sb.Append(char.ToUpperInvariant(c));
            }
            return sb.Length == 12 ? sb.ToString() : "";
        }

        private static string FormatMac(ulong addr)
        {
            return addr.ToString("X12", CultureInfo.InvariantCulture);
        }

        private static string CategorizeDevice(uint cod, string name)
        {
            uint major = (cod >> 8) & 0x1F;
            uint minorSubtype = (cod >> 2) & 0x0F;
            string n = (name ?? "").ToLowerInvariant();

            if (major == 5 && (minorSubtype == 1 || minorSubtype == 2 || minorSubtype == 3))
            {
                return "gamepad";
            }
            if (n.IndexOf("controller", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("gamepad", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("joystick", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("xbox", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("dualsense", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("dualshock", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("8bitdo", StringComparison.Ordinal) >= 0)
            {
                return "gamepad";
            }
            if (major == 4 ||
                n.IndexOf("headset", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("headphone", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("bohne", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("airpods", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("buds", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("earbud", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("speaker", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("soundbar", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("parlante", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("auricular", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("jbl", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("bose", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("beats", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("soundcore", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("sennheiser", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("marshall", StringComparison.Ordinal) >= 0)
            {
                return "audio";
            }
            if (major == 2 ||
                n.IndexOf("galaxy", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("iphone", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("pixel", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("redmi", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("xiaomi", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("phone", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("samsung", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("motorola", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("oneplus", StringComparison.Ordinal) >= 0)
            {
                return "phone";
            }
            if (major == 5 ||
                n.IndexOf("keyboard", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("mouse", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("teclado", StringComparison.Ordinal) >= 0 ||
                n.IndexOf("trackpad", StringComparison.Ordinal) >= 0)
            {
                return "input";
            }
            return "device";
        }

        private static List<IntPtr> OpenRadioHandles()
        {
            List<IntPtr> handles = new List<IntPtr>();
            BLUETOOTH_FIND_RADIO_PARAMS rParams = new BLUETOOTH_FIND_RADIO_PARAMS();
            rParams.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_FIND_RADIO_PARAMS));
            IntPtr hRadio = IntPtr.Zero;
            IntPtr hFind = IntPtr.Zero;
            try
            {
                hFind = BluetoothFindFirstRadio(ref rParams, out hRadio);
                if (hFind == IntPtr.Zero) return handles;
                do
                {
                    if (hRadio != IntPtr.Zero && hRadio != INVALID_HANDLE_VALUE)
                    {
                        handles.Add(hRadio);
                    }
                    hRadio = IntPtr.Zero;
                }
                while (BluetoothFindNextRadio(hFind, out hRadio));
            }
            catch { }
            finally
            {
                if (hFind != IntPtr.Zero)
                {
                    try { BluetoothFindRadioClose(hFind); } catch { }
                }
            }
            return handles;
        }

        private static void CloseRadioHandles(List<IntPtr> handles)
        {
            if (handles == null) return;
            for (int i = 0; i < handles.Count; i++)
            {
                try
                {
                    if (handles[i] != IntPtr.Zero && handles[i] != INVALID_HANDLE_VALUE)
                    {
                        CloseHandle(handles[i]);
                    }
                }
                catch { }
            }
        }

        private static Radio GetBluetoothRadio()
        {
            try
            {
                IReadOnlyList<Radio> radios = AwaitOp(Radio.GetRadiosAsync(), 4000);
                if (radios == null) return null;
                for (int i = 0; i < radios.Count; i++)
                {
                    Radio r = radios[i];
                    if (r != null && r.Kind == RadioKind.Bluetooth)
                    {
                        return r;
                    }
                }
            }
            catch { }
            return null;
        }

        private static readonly object RadioCacheLock = new object();
        private static bool CachedRadioOn = false;
        private static DateTime CachedRadioUtc = DateTime.MinValue;
        private const int RADIO_CACHE_TTL_MS = 8000;

        private static void UpdateCachedRadioOn(bool on)
        {
            bool turnedOff;
            lock (RadioCacheLock)
            {
                turnedOff = (CachedRadioUtc != DateTime.MinValue && CachedRadioOn && !on);
                CachedRadioOn = on;
                CachedRadioUtc = DateTime.UtcNow;
            }
            if (turnedOff)
            {
                // Radio transitioned ON -> OFF: force battery cache refresh so BT devices clear
                // while preserving any wired USB DualShock 4 battery readout.
                lock (BatteryCacheLock)
                {
                    CachedBatteriesUtc = DateTime.MinValue;
                    CachedBatteriesRadioOn = false;
                }
                RefreshConnectedBatteriesAsync();
            }
        }

        public static bool GetCachedRadioOn(bool forceRefresh)
        {
            if (!forceRefresh)
            {
                lock (RadioCacheLock)
                {
                    if ((DateTime.UtcNow - CachedRadioUtc).TotalMilliseconds < RADIO_CACHE_TTL_MS)
                    {
                        return CachedRadioOn;
                    }
                }
            }
            bool on = IsRadioOn();
            UpdateCachedRadioOn(on);
            return on;
        }

        private static bool IsRadioOn()
        {
            try
            {
                Radio r = GetBluetoothRadio();
                if (r != null) return r.State == RadioState.On;
            }
            catch { }

            // Fallback: check if BluetoothFindFirstRadio finds an active radio
            List<IntPtr> handles = OpenRadioHandles();
            bool hasHandle = handles.Count > 0;
            CloseRadioHandles(handles);
            return hasHandle;
        }

        private static Dictionary<string, BtDeviceEntry> EnumerateDevices()
        {
            Dictionary<string, BtDeviceEntry> map = new Dictionary<string, BtDeviceEntry>(StringComparer.OrdinalIgnoreCase);
            List<IntPtr> radios = OpenRadioHandles();
            try
            {
                List<IntPtr> targets = new List<IntPtr>();
                if (radios.Count > 0)
                {
                    targets.AddRange(radios);
                }
                else
                {
                    targets.Add(IntPtr.Zero);
                }

                for (int t = 0; t < targets.Count; t++)
                {
                    BLUETOOTH_DEVICE_SEARCH_PARAMS sp = new BLUETOOTH_DEVICE_SEARCH_PARAMS();
                    sp.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_SEARCH_PARAMS));
                    sp.fReturnAuthenticated = true;
                    sp.fReturnRemembered = true;
                    sp.fReturnUnknown = false;
                    sp.fReturnConnected = true;
                    sp.fIssueInquiry = false;
                    sp.cTimeoutMultiplier = 0;
                    sp.hRadio = targets[t];

                    BLUETOOTH_DEVICE_INFO info = new BLUETOOTH_DEVICE_INFO();
                    info.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));

                    IntPtr hFind = BluetoothFindFirstDevice(ref sp, ref info);
                    if (hFind == IntPtr.Zero) continue;
                    try
                    {
                        do
                        {
                            if (info.Address == 0) continue;
                            string mac = FormatMac(info.Address);
                            BtDeviceEntry existing;
                            if (map.TryGetValue(mac, out existing))
                            {
                                existing.Connected = existing.Connected || info.fConnected;
                                if (string.IsNullOrEmpty(existing.Name) && !string.IsNullOrEmpty(info.szName))
                                {
                                    existing.Name = info.szName.Trim();
                                }
                                if (existing.ClassOfDevice == 0 && info.ulClassofDevice != 0)
                                {
                                    existing.ClassOfDevice = info.ulClassofDevice;
                                }
                            }
                            else
                            {
                                BtDeviceEntry entry = new BtDeviceEntry();
                                entry.Address = mac;
                                entry.Name = (info.szName ?? "").Trim();
                                if (string.IsNullOrEmpty(entry.Name)) entry.Name = "Bluetooth " + mac.Substring(8);
                                entry.ClassOfDevice = info.ulClassofDevice;
                                entry.Connected = info.fConnected;
                                entry.Battery = null;
                                map[mac] = entry;
                            }
                            info.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));
                        }
                        while (BluetoothFindNextDevice(hFind, ref info));
                    }
                    finally
                    {
                        try { BluetoothFindDeviceClose(hFind); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.EnumerateDevices", ex);
            }
            finally
            {
                CloseRadioHandles(radios);
            }

            foreach (KeyValuePair<string, BtDeviceEntry> kv in map)
            {
                kv.Value.Category = CategorizeDevice(kv.Value.ClassOfDevice, kv.Value.Name);
            }
            return map;
        }

        private static void PopulateBatteries(Dictionary<string, BtDeviceEntry> devices)
        {
            PopulateBatteries(devices, false);
        }

        private static void PopulateBatteries(Dictionary<string, BtDeviceEntry> devices, bool includeUsbWired)
        {
            if (devices == null) return;
            if (!includeUsbWired && devices.Count == 0) return;

            if (devices.Count > 0)
            {
                IntPtr devInfoSet = IntPtr.Zero;
                try
                {
                    devInfoSet = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
                    if (devInfoSet == IntPtr.Zero || devInfoSet == INVALID_HANDLE_VALUE) return;

                    SP_DEVINFO_DATA data = new SP_DEVINFO_DATA();
                    data.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA));

                    StringBuilder idBuf = new StringBuilder(512);
                    byte[] propBuf = new byte[8];
                    DEVPROPKEY batKey = DEVPKEY_Bluetooth_Battery;

                    for (uint i = 0; SetupDiEnumDeviceInfo(devInfoSet, i, ref data); i++)
                    {
                        idBuf.Length = 0;
                        int reqChars;
                        if (!SetupDiGetDeviceInstanceIdW(devInfoSet, ref data, idBuf, idBuf.Capacity, out reqChars))
                        {
                            continue;
                        }
                        string instId = idBuf.ToString();
                        if (string.IsNullOrEmpty(instId)) continue;
                        if (!instId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)) continue;

                        string matchedMac = null;
                        foreach (string mac in devices.Keys)
                        {
                            if (instId.IndexOf(mac, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                matchedMac = mac;
                                break;
                            }
                        }
                        if (matchedMac == null) continue;

                        uint propType;
                        uint reqSize;
                        if (!SetupDiGetDevicePropertyW(devInfoSet, ref data, ref batKey, out propType, propBuf, (uint)propBuf.Length, out reqSize, 0))
                        {
                            continue;
                        }

                        int pct = -1;
                        if (propType == DEVPROP_TYPE_BYTE && reqSize >= 1)
                        {
                            pct = propBuf[0];
                        }
                        else if (propType == DEVPROP_TYPE_UINT32 && reqSize >= 4)
                        {
                            uint v = BitConverter.ToUInt32(propBuf, 0);
                            if (v <= 100) pct = (int)v;
                        }

                        if (pct >= 0 && pct <= 100)
                        {
                            devices[matchedMac].Battery = pct;
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("BluetoothManager.PopulateBatteries", ex);
                }
                finally
                {
                    if (devInfoSet != IntPtr.Zero && devInfoSet != INVALID_HANDLE_VALUE)
                    {
                        try { SetupDiDestroyDeviceInfoList(devInfoSet); } catch { }
                    }
                }
            }

            PopulateHidGamepadBatteries(devices, includeUsbWired);
        }

        private static bool ReadHidReportOverlapped(SafeFileHandle handle, int reportLen, int timeoutMs, out byte[] data, out int bytesRead)
        {
            data = null;
            bytesRead = 0;
            if (handle == null || handle.IsInvalid || handle.IsClosed || reportLen <= 0) return false;

            byte[] buf = new byte[reportLen];
            GCHandle pinned = new GCHandle();
            IntPtr hEvent = IntPtr.Zero;
            IntPtr ovPtr = IntPtr.Zero;
            bool ioPending = false;
            try
            {
                hEvent = CreateEventW(IntPtr.Zero, true, false, null);
                if (hEvent == IntPtr.Zero) return false;

                pinned = GCHandle.Alloc(buf, GCHandleType.Pinned);
                ovPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
                NativeOverlapped ov = new NativeOverlapped();
                ov.EventHandle = hEvent;
                Marshal.StructureToPtr(ov, ovPtr, false);

                uint read = 0;
                bool ok = ReadFile(handle, pinned.AddrOfPinnedObject(), (uint)reportLen, out read, ovPtr);
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != ERROR_IO_PENDING) return false;
                    ioPending = true;

                    uint wait = WaitForSingleObject(hEvent, (uint)(timeoutMs > 0 ? timeoutMs : 350));
                    if (wait == WAIT_OBJECT_0)
                    {
                        ok = GetOverlappedResult(handle, ovPtr, out read, false);
                        ioPending = false;
                    }
                    else
                    {
                        return false;
                    }
                }

                if (ok && read > 0)
                {
                    data = buf;
                    bytesRead = (int)read;
                    return true;
                }
            }
            catch { }
            finally
            {
                if (ioPending && ovPtr != IntPtr.Zero)
                {
                    try { CancelIoEx(handle, ovPtr); } catch { }
                    uint cancelRead = 0;
                    try { GetOverlappedResult(handle, ovPtr, out cancelRead, true); } catch { }
                }
                if (ovPtr != IntPtr.Zero)
                {
                    try { Marshal.FreeHGlobal(ovPtr); } catch { }
                }
                if (pinned.IsAllocated)
                {
                    try { pinned.Free(); } catch { }
                }
                if (hEvent != IntPtr.Zero)
                {
                    try { CloseHandle(hEvent); } catch { }
                }
            }
            return false;
        }

        private static bool TryParseDs4Report(byte[] buf, int len, out int pct, out bool charging)
        {
            pct = -1;
            charging = false;
            if (buf == null || len <= 0) return false;

            int statusByte;
            if (len >= 33 && buf[0] == 0x11)
            {
                // DualShock 4 Bluetooth extended input report
                statusByte = buf[32];
            }
            else if (len >= 31 && buf[0] == 0x01)
            {
                // DualShock 4 USB input report
                statusByte = buf[30];
            }
            else
            {
                return false;
            }

            int level = statusByte & 0x0F;
            charging = ((statusByte & 0x10) != 0) && (level <= 10);
            pct = (level >= 10) ? 100 : (level == 0 ? 5 : level * 10);
            return true;
        }

        private static bool TryReadDs4Battery(SafeFileHandle handle, HIDP_CAPS caps, out int pct, out bool charging)
        {
            pct = -1;
            charging = false;
            byte[] buf;
            int n;
            if (!ReadHidReportOverlapped(handle, caps.InputReportByteLength, 350, out buf, out n))
            {
                return false;
            }
            if (TryParseDs4Report(buf, n, out pct, out charging))
            {
                return true;
            }
            // Some DS4 units start in basic BT report 0x01 (short) until feature report 0x02 is read once.
            if (n > 0 && n < 31 && buf[0] == 0x01 && caps.FeatureReportByteLength >= 37)
            {
                try
                {
                    byte[] fbuf = new byte[caps.FeatureReportByteLength];
                    fbuf[0] = 0x02;
                    HidD_GetFeature(handle, fbuf, (uint)fbuf.Length);
                }
                catch { }
                if (ReadHidReportOverlapped(handle, caps.InputReportByteLength, 350, out buf, out n))
                {
                    return TryParseDs4Report(buf, n, out pct, out charging);
                }
            }
            return false;
        }

        private static void PopulateHidGamepadBatteries(Dictionary<string, BtDeviceEntry> devices)
        {
            PopulateHidGamepadBatteries(devices, false);
        }

        private static void PopulateHidGamepadBatteries(Dictionary<string, BtDeviceEntry> devices, bool includeUsbWired)
        {
            if (devices == null) return;
            if (!includeUsbWired && devices.Count == 0) return;

            bool anyMissing = false;
            BtDeviceEntry singleGamepadFallback = null;
            int missingGamepadCount = 0;
            foreach (KeyValuePair<string, BtDeviceEntry> kv in devices)
            {
                BtDeviceEntry d = kv.Value;
                if (d == null || !d.Connected || d.Battery.HasValue) continue;
                anyMissing = true;
                if (string.Equals(d.Category, "gamepad", StringComparison.OrdinalIgnoreCase))
                {
                    singleGamepadFallback = d;
                    missingGamepadCount++;
                }
            }
            if (!includeUsbWired && !anyMissing) return;
            if (missingGamepadCount != 1) singleGamepadFallback = null;

            IntPtr devInfoSet = IntPtr.Zero;
            IntPtr detailPtr = IntPtr.Zero;
            uint detailBufCap = 0;
            try
            {
                Guid hidGuid;
                HidD_GetHidGuid(out hidGuid);
                devInfoSet = SetupDiGetClassDevsByGuid(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
                if (devInfoSet == IntPtr.Zero || devInfoSet == INVALID_HANDLE_VALUE) return;

                SP_DEVICE_INTERFACE_DATA ifData = new SP_DEVICE_INTERFACE_DATA();
                ifData.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                DEVPROPKEY parentKey = DEVPKEY_Device_Parent;
                byte[] parentBuf = new byte[1024];
                int detailCbSize = IntPtr.Size == 8 ? 8 : 6;
                detailBufCap = 1024;
                detailPtr = Marshal.AllocHGlobal((int)detailBufCap);

                for (uint i = 0; SetupDiEnumDeviceInterfaces(devInfoSet, IntPtr.Zero, ref hidGuid, i, ref ifData); i++)
                {
                    SP_DEVINFO_DATA devData = new SP_DEVINFO_DATA();
                    devData.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA));

                    uint reqSize = 0;
                    SetupDiGetDeviceInterfaceDetailW(devInfoSet, ref ifData, IntPtr.Zero, 0, out reqSize, ref devData);
                    if (reqSize == 0 || reqSize > 4096) continue;

                    if (reqSize > detailBufCap)
                    {
                        Marshal.FreeHGlobal(detailPtr);
                        detailPtr = Marshal.AllocHGlobal((int)reqSize);
                        detailBufCap = reqSize;
                    }

                    Marshal.WriteInt32(detailPtr, detailCbSize);
                    devData.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA));
                    if (!SetupDiGetDeviceInterfaceDetailW(devInfoSet, ref ifData, detailPtr, reqSize, out reqSize, ref devData))
                    {
                        continue;
                    }
                    string path = Marshal.PtrToStringUni(new IntPtr(detailPtr.ToInt64() + 4));
                    if (string.IsNullOrEmpty(path)) continue;
                    // Fast pre-filter: Sony VID 0x054C always appears in USB/BT HID interface paths
                    if (path.IndexOf("054c", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    SafeFileHandle h = null;
                    try
                    {
                        h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                        if (h == null || h.IsInvalid) continue;

                        HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                        attr.Size = (uint)Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                        if (!HidD_GetAttributes(h, ref attr)) continue;

                        // DualShock 4 (Sony & compatible replicas)
                        bool isDs4 = (attr.VendorID == 0x054C) &&
                                     (attr.ProductID == 0x09CC || attr.ProductID == 0x05C4 || attr.ProductID == 0x0BA0);
                        if (!isDs4) continue;

                        IntPtr preparsed = IntPtr.Zero;
                        HIDP_CAPS caps = new HIDP_CAPS();
                        bool gotCaps = false;
                        if (HidD_GetPreparsedData(h, out preparsed) && preparsed != IntPtr.Zero)
                        {
                            try { gotCaps = (HidP_GetCaps(preparsed, out caps) >= 0); }
                            finally { HidD_FreePreparsedData(preparsed); }
                        }
                        if (!gotCaps || caps.UsagePage != 1 || (caps.Usage != 5 && caps.Usage != 4) || caps.InputReportByteLength <= 0)
                        {
                            continue;
                        }

                        string parentId = "";
                        uint propType = 0;
                        uint propSize = 0;
                        if (SetupDiGetDevicePropertyW(devInfoSet, ref devData, ref parentKey, out propType, parentBuf, (uint)parentBuf.Length, out propSize, 0) &&
                            propType == DEVPROP_TYPE_STRING && propSize >= 2)
                        {
                            int len = (int)Math.Min(propSize, (uint)parentBuf.Length);
                            parentId = Encoding.Unicode.GetString(parentBuf, 0, len).TrimEnd('\0');
                        }

                        bool isUsbParent = !string.IsNullOrEmpty(parentId) &&
                                           parentId.IndexOf("USB\\", StringComparison.OrdinalIgnoreCase) >= 0;

                        BtDeviceEntry matched = null;
                        if (!string.IsNullOrEmpty(parentId))
                        {
                            foreach (KeyValuePair<string, BtDeviceEntry> kv in devices)
                            {
                                BtDeviceEntry d = kv.Value;
                                if (d != null && d.Connected && parentId.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    matched = d;
                                    break;
                                }
                            }
                        }
                        if (matched == null && !isUsbParent && singleGamepadFallback != null && !singleGamepadFallback.Battery.HasValue)
                        {
                            matched = singleGamepadFallback;
                        }

                        if (matched == null)
                        {
                            if (includeUsbWired && isUsbParent)
                            {
                                int usbPct;
                                bool usbCharging;
                                if (TryReadDs4Battery(h, caps, out usbPct, out usbCharging))
                                {
                                    string usbKey = "USB_DS4_" + attr.ProductID.ToString("X4");
                                    if (!devices.ContainsKey(usbKey))
                                    {
                                        BtDeviceEntry usbEntry = new BtDeviceEntry();
                                        usbEntry.Address = usbKey;
                                        usbEntry.Name = "DualShock 4 (USB)";
                                        usbEntry.Connected = true;
                                        usbEntry.Battery = usbPct;
                                        usbEntry.Charging = usbCharging;
                                        usbEntry.Category = "gamepad";
                                        devices[usbKey] = usbEntry;
                                    }
                                }
                            }
                            continue;
                        }

                        if (!matched.Connected || matched.Battery.HasValue) continue;

                        int pct;
                        bool charging;
                        if (TryReadDs4Battery(h, caps, out pct, out charging))
                        {
                            matched.Battery = pct;
                            matched.Charging = charging;
                        }
                    }
                    catch { }
                    finally
                    {
                        if (h != null)
                        {
                            try { h.Dispose(); } catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.PopulateHidGamepadBatteries", ex);
            }
            finally
            {
                if (detailPtr != IntPtr.Zero)
                {
                    try { Marshal.FreeHGlobal(detailPtr); } catch { }
                }
                if (devInfoSet != IntPtr.Zero && devInfoSet != INVALID_HANDLE_VALUE)
                {
                    try { SetupDiDestroyDeviceInfoList(devInfoSet); } catch { }
                }
            }
        }

        private static bool IsDeviceConnected(string mac)
        {
            Dictionary<string, BtDeviceEntry> map = EnumerateDevices();
            BtDeviceEntry entry;
            if (map.TryGetValue(mac, out entry))
            {
                return entry.Connected;
            }
            return false;
        }

        private static bool TryKsAudioToggle(string mac, bool connect)
        {
            bool anySent = false;
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (enumerator.EnumAudioEndpoints(eAll, DEVICE_STATEMASK_ALL, out collection) < 0 || collection == null)
                {
                    return false;
                }
                uint count;
                if (collection.GetCount(out count) < 0) return false;

                Guid iidTopology = typeof(IDeviceTopology).GUID;
                Guid iidKsControl = typeof(IKsControl).GUID;

                for (uint i = 0; i < count; i++)
                {
                    IMMDevice endpoint = null;
                    object topoObj = null;
                    IDeviceTopology topo = null;
                    IConnector conn = null;
                    IMMDevice hwDev = null;
                    object ksObj = null;
                    IKsControl ks = null;
                    try
                    {
                        if (collection.Item(i, out endpoint) < 0 || endpoint == null) continue;
                        if (endpoint.Activate(ref iidTopology, CLSCTX_ALL, IntPtr.Zero, out topoObj) < 0 || topoObj == null) continue;
                        topo = (IDeviceTopology)topoObj;

                        uint connCount;
                        if (topo.GetConnectorCount(out connCount) < 0 || connCount == 0) continue;
                        if (topo.GetConnector(0, out conn) < 0 || conn == null) continue;

                        string hwDevId;
                        if (conn.GetDeviceIdConnectedTo(out hwDevId) < 0 || string.IsNullOrEmpty(hwDevId)) continue;
                        if (hwDevId.IndexOf(mac, StringComparison.OrdinalIgnoreCase) < 0) continue;

                        if (enumerator.GetDevice(hwDevId, out hwDev) < 0 || hwDev == null) continue;
                        if (hwDev.Activate(ref iidKsControl, CLSCTX_ALL, IntPtr.Zero, out ksObj) < 0 || ksObj == null) continue;
                        ks = (IKsControl)ksObj;

                        KSPROPERTY prop = new KSPROPERTY();
                        prop.Set = KSPROPSETID_BtAudio;
                        prop.Id = connect ? KSPROPERTY_ONESHOT_RECONNECT : KSPROPERTY_ONESHOT_DISCONNECT;
                        prop.Flags = KSPROPERTY_TYPE_GET;

                        uint bytesReturned;
                        int hr = ks.KsProperty(ref prop, (uint)Marshal.SizeOf(typeof(KSPROPERTY)), IntPtr.Zero, 0, out bytesReturned);
                        if (hr >= 0)
                        {
                            anySent = true;
                        }
                    }
                    catch { }
                    finally
                    {
                        ReleaseCom(ks);
                        ReleaseCom(hwDev);
                        ReleaseCom(conn);
                        ReleaseCom(topo);
                        ReleaseCom(endpoint);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.TryKsAudioToggle", ex);
            }
            finally
            {
                ReleaseCom(collection);
                ReleaseCom(enumerator);
            }
            return anySent;
        }

        private static bool TryIoctlDisconnect(ulong mac)
        {
            bool anyOk = false;
            List<IntPtr> radios = OpenRadioHandles();
            try
            {
                for (int i = 0; i < radios.Count; i++)
                {
                    try
                    {
                        ulong addr = mac;
                        uint bytesRet;
                        if (DeviceIoControl(radios[i], IOCTL_BTH_DISCONNECT_DEVICE, ref addr, 8, IntPtr.Zero, 0, out bytesRet, IntPtr.Zero))
                        {
                            anyOk = true;
                        }
                    }
                    catch { }
                }
            }
            finally
            {
                CloseRadioHandles(radios);
            }
            return anyOk;
        }

        private static bool TryWinRtConnect(ulong mac)
        {
            BluetoothDevice dev = null;
            try
            {
                dev = AwaitOp(BluetoothDevice.FromBluetoothAddressAsync(mac), 5000);
                if (dev == null) return false;
                RfcommDeviceServicesResult res = AwaitOp(dev.GetRfcommServicesAsync(BluetoothCacheMode.Uncached), 6000);
                return res != null;
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.TryWinRtConnect", ex);
                return false;
            }
            finally
            {
                if (dev != null)
                {
                    try { dev.Dispose(); } catch { }
                }
            }
        }

        // ============================================================
        // Public API
        // ============================================================
        private static readonly object BatteryCacheLock = new object();
        private static string CachedBatteriesJson = "[]";
        private static DateTime CachedBatteriesUtc = DateTime.MinValue;
        private static bool CachedBatteriesRadioOn = false;
        private static int BatteryRefreshInProgress = 0;
        private const int BATTERY_CACHE_TTL_MS = 15000;
        private const int RADIO_BG_STALE_MS = 10000;

        private static void InvalidateBatteryCache()
        {
            lock (BatteryCacheLock)
            {
                CachedBatteriesJson = "[]";
                CachedBatteriesUtc = DateTime.MinValue;
                CachedBatteriesRadioOn = false;
            }
            Program.InvalidateStatsCache();
        }

        private static string BuildConnectedBatteriesJsonFromMap(Dictionary<string, BtDeviceEntry> map)
        {
            if (map == null || map.Count == 0) return "[]";
            List<BtDeviceEntry> list = new List<BtDeviceEntry>();
            foreach (KeyValuePair<string, BtDeviceEntry> kv in map)
            {
                BtDeviceEntry d = kv.Value;
                if (d == null || !d.Connected || !d.Battery.HasValue) continue;
                int pct = d.Battery.Value;
                if (pct < 0 || pct > 100) continue;
                list.Add(d);
            }
            if (list.Count == 0) return "[]";

            list.Sort(delegate(BtDeviceEntry a, BtDeviceEntry b)
            {
                int cmp = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (cmp != 0) return cmp;
                return string.Compare(a.Address, b.Address, StringComparison.OrdinalIgnoreCase);
            });

            StringBuilder sb = new StringBuilder(256);
            sb.Append("[");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(",");
                BtDeviceEntry d = list[i];
                sb.Append("{\"mac\":\"");
                sb.Append(Program.Esc(d.Address));
                sb.Append("\",\"name\":\"");
                sb.Append(Program.Esc(d.Name));
                sb.Append("\",\"battery\":");
                sb.Append(d.Battery.Value);
                sb.Append(",\"charging\":");
                sb.Append(d.Charging ? "true" : "false");
                sb.Append(",\"category\":\"");
                sb.Append(Program.Esc(d.Category ?? "device"));
                sb.Append("\"}");
            }
            sb.Append("]");
            return sb.ToString();
        }

        private static void StoreBatteryCacheSnapshot(string json, bool radioOn)
        {
            string nextJson = string.IsNullOrEmpty(json) ? "[]" : json;
            bool changed = false;
            lock (BatteryCacheLock)
            {
                if (!string.Equals(CachedBatteriesJson, nextJson, StringComparison.Ordinal))
                {
                    changed = true;
                }
                CachedBatteriesJson = nextJson;
                CachedBatteriesUtc = DateTime.UtcNow;
                CachedBatteriesRadioOn = radioOn;
            }
            if (changed)
            {
                Program.InvalidateStatsCache();
            }
        }

        private static void RefreshConnectedBatteriesAsync()
        {
            if (Interlocked.CompareExchange(ref BatteryRefreshInProgress, 1, 0) != 0)
            {
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    bool radioOn = IsRadioOn();
                    lock (RadioCacheLock)
                    {
                        CachedRadioOn = radioOn;
                        CachedRadioUtc = DateTime.UtcNow;
                    }
                    string json = "[]";
                    try
                    {
                        Dictionary<string, BtDeviceEntry> connected = new Dictionary<string, BtDeviceEntry>(StringComparer.OrdinalIgnoreCase);
                        if (radioOn)
                        {
                            Dictionary<string, BtDeviceEntry> map = EnumerateDevices();
                            foreach (KeyValuePair<string, BtDeviceEntry> kv in map)
                            {
                                if (kv.Value != null && kv.Value.Connected)
                                {
                                    connected[kv.Key] = kv.Value;
                                }
                            }
                        }

                        PopulateBatteries(connected, true);
                        if (connected.Count > 0)
                        {
                            json = BuildConnectedBatteriesJsonFromMap(connected);
                        }
                    }
                    catch (Exception ex)
                    {
                        AppLogger.LogError("BluetoothManager.GetConnectedBatteriesJson", ex);
                        json = "[]";
                    }

                    StoreBatteryCacheSnapshot(json, radioOn);
                }
                finally
                {
                    Interlocked.Exchange(ref BatteryRefreshInProgress, 0);
                }
            });
        }

        public static string GetConnectedBatteriesJson()
        {
            // Non-blocking snapshot for /api/stats (never blocks HTTP thread on WinRT/SetupAPI)
            DateTime now = DateTime.UtcNow;
            bool radioOn;
            DateTime radioUtc;
            lock (RadioCacheLock)
            {
                radioOn = CachedRadioOn;
                radioUtc = CachedRadioUtc;
            }

            if (radioUtc == DateTime.MinValue)
            {
                RefreshConnectedBatteriesAsync();
                return "[]";
            }

            bool needRefresh = false;
            string currentJson;
            lock (BatteryCacheLock)
            {
                currentJson = CachedBatteriesJson;
                if (CachedBatteriesRadioOn != radioOn || (now - CachedBatteriesUtc).TotalMilliseconds >= BATTERY_CACHE_TTL_MS)
                {
                    needRefresh = true;
                }
                else if (!radioOn && (now - radioUtc).TotalMilliseconds >= RADIO_BG_STALE_MS)
                {
                    needRefresh = true;
                }
            }
            if (needRefresh)
            {
                RefreshConnectedBatteriesAsync();
            }
            return currentJson;
        }

        public static string GetDevicesJson()
        {
            try
            {
                bool radioOn = IsRadioOn();
                UpdateCachedRadioOn(radioOn);
                Program.SetBluetoothState(radioOn);
                Dictionary<string, BtDeviceEntry> map = EnumerateDevices();
                PopulateBatteries(map);

                Dictionary<string, BtDeviceEntry> statsMap = new Dictionary<string, BtDeviceEntry>(StringComparer.OrdinalIgnoreCase);
                if (radioOn)
                {
                    foreach (KeyValuePair<string, BtDeviceEntry> kv in map)
                    {
                        if (kv.Value != null && kv.Value.Connected)
                        {
                            statsMap[kv.Key] = kv.Value;
                        }
                    }
                }
                PopulateHidGamepadBatteries(statsMap, true);
                StoreBatteryCacheSnapshot(BuildConnectedBatteriesJsonFromMap(statsMap), radioOn);

                List<BtDeviceEntry> list = new List<BtDeviceEntry>(map.Values);
                list.Sort(delegate(BtDeviceEntry a, BtDeviceEntry b)
                {
                    if (a.Connected != b.Connected) return a.Connected ? -1 : 1;
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });

                StringBuilder sb = new StringBuilder(512);
                sb.Append("{\"ok\":true,\"radioOn\":");
                sb.Append(radioOn ? "true" : "false");
                sb.Append(",\"devices\":[");
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    BtDeviceEntry d = list[i];
                    sb.Append("{\"name\":\"");
                    sb.Append(Program.Esc(d.Name));
                    sb.Append("\",\"address\":\"");
                    sb.Append(Program.Esc(d.Address));
                    sb.Append("\",\"connected\":");
                    sb.Append(d.Connected ? "true" : "false");
                    sb.Append(",\"battery\":");
                    if (d.Battery.HasValue)
                    {
                        sb.Append(d.Battery.Value);
                    }
                    else
                    {
                        sb.Append("null");
                    }
                    sb.Append(",\"charging\":");
                    sb.Append(d.Charging ? "true" : "false");
                    sb.Append(",\"category\":\"");
                    sb.Append(Program.Esc(d.Category ?? "device"));
                    sb.Append("\"}");
                }
                sb.Append("]}");
                return sb.ToString();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.GetDevicesJson", ex);
                return "{\"ok\":false,\"radioOn\":false,\"devices\":[],\"message\":\"" + Program.Esc(ex.Message) + "\"}";
            }
        }

        public static string SetRadioJson(bool turnOn)
        {
            try
            {
                Radio r = GetBluetoothRadio();
                if (r == null)
                {
                    return "{\"ok\":false,\"message\":\"No se encontro adaptador Bluetooth\"}";
                }
                RadioState target = turnOn ? RadioState.On : RadioState.Off;
                RadioAccessStatus access = AwaitOp(r.SetStateAsync(target), 5000);
                if (access != RadioAccessStatus.Allowed)
                {
                    bool cur = IsRadioOn();
                    UpdateCachedRadioOn(cur);
                    Program.SetBluetoothState(cur);
                    return "{\"ok\":false,\"radioOn\":" + (cur ? "true" : "false") + ",\"message\":\"Permiso denegado (" + Program.Esc(access.ToString()) + ")\"}";
                }
                Thread.Sleep(300);
                bool nowOn = IsRadioOn();
                UpdateCachedRadioOn(nowOn);
                InvalidateBatteryCache();
                Program.SetBluetoothState(nowOn);
                string msg = nowOn ? "Bluetooth encendido" : "Bluetooth apagado";
                return "{\"ok\":true,\"radioOn\":" + (nowOn ? "true" : "false") + ",\"message\":\"" + Program.Esc(msg) + "\"}";
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.SetRadioJson", ex);
                return "{\"ok\":false,\"message\":\"" + Program.Esc(ex.Message) + "\"}";
            }
        }

        public static string ToggleDeviceJson(string addrHex, bool connect)
        {
            try
            {
                string mac = NormalizeMac(addrHex);
                if (string.IsNullOrEmpty(mac))
                {
                    return "{\"ok\":false,\"connected\":false,\"message\":\"Direccion Bluetooth invalida\"}";
                }
                ulong macVal;
                if (!ulong.TryParse(mac, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out macVal))
                {
                    return "{\"ok\":false,\"connected\":false,\"message\":\"Direccion Bluetooth invalida\"}";
                }

                bool triggered = false;
                if (connect)
                {
                    triggered = TryKsAudioToggle(mac, true);
                    if (!triggered)
                    {
                        triggered = TryWinRtConnect(macVal);
                    }
                }
                else
                {
                    bool ksOk = TryKsAudioToggle(mac, false);
                    bool ioctlOk = TryIoctlDisconnect(macVal);
                    triggered = ksOk || ioctlOk;
                }

                Thread.Sleep(450);
                bool nowConnected = IsDeviceConnected(mac);
                if (connect && !nowConnected && triggered)
                {
                    Thread.Sleep(550);
                    nowConnected = IsDeviceConnected(mac);
                }
                InvalidateBatteryCache();

                bool ok = (nowConnected == connect) || triggered;
                string msg;
                if (connect)
                {
                    msg = nowConnected ? "Dispositivo conectado" : (triggered ? "Conexion solicitada" : "No se pudo conectar el dispositivo");
                }
                else
                {
                    msg = !nowConnected ? "Dispositivo desconectado" : (triggered ? "Desconexion solicitada" : "No se pudo desconectar el dispositivo");
                }

                return "{\"ok\":" + (ok ? "true" : "false") +
                       ",\"connected\":" + (nowConnected ? "true" : "false") +
                       ",\"message\":\"" + Program.Esc(msg) + "\"}";
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.ToggleDeviceJson", ex);
                return "{\"ok\":false,\"connected\":false,\"message\":\"" + Program.Esc(ex.Message) + "\"}";
            }
        }

        private static readonly object DiscoverLock = new object();

        public static string DiscoverUnknownDevicesJson()
        {
            try
            {
                bool radioOn = IsRadioOn();
                UpdateCachedRadioOn(radioOn);
                Program.SetBluetoothState(radioOn);
                if (!radioOn)
                {
                    return "{\"ok\":false,\"radioOn\":false,\"devices\":[],\"message\":\"Bluetooth apagado en la PC\"}";
                }

                Dictionary<string, BtDeviceEntry> paired = EnumerateDevices();
                Dictionary<string, BtDeviceEntry> found = new Dictionary<string, BtDeviceEntry>(StringComparer.OrdinalIgnoreCase);
                object foundLock = new object();

                BluetoothLEAdvertisementWatcher bleWatcher = null;
                TypedEventHandler<BluetoothLEAdvertisementWatcher, BluetoothLEAdvertisementReceivedEventArgs> bleHandler = null;
                bool bleSubscribed = false;
                lock (DiscoverLock)
                {
                try
                {
                    try
                    {
                        bleWatcher = new BluetoothLEAdvertisementWatcher();
                        bleWatcher.ScanningMode = BluetoothLEScanningMode.Active;
                        bleHandler = delegate(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
                            {
                                try
                                {
                                    if (args == null || args.BluetoothAddress == 0) return;
                                    string localName = (args.Advertisement != null && args.Advertisement.LocalName != null)
                                        ? args.Advertisement.LocalName.Trim()
                                        : "";
                                    if (string.IsNullOrEmpty(localName)) return;
                                    string mac = FormatMac(args.BluetoothAddress);
                                    if (paired.ContainsKey(mac)) return;
                                    lock (foundLock)
                                    {
                                        BtDeviceEntry exEntry;
                                        if (found.TryGetValue(mac, out exEntry))
                                        {
                                            if (string.IsNullOrEmpty(exEntry.Name)) exEntry.Name = localName;
                                        }
                                        else
                                        {
                                            BtDeviceEntry ne = new BtDeviceEntry();
                                            ne.Address = mac;
                                            ne.Name = localName;
                                            ne.ClassOfDevice = 0;
                                            ne.Connected = false;
                                            ne.Kind = "ble";
                                            ne.Category = CategorizeDevice(0, localName);
                                            found[mac] = ne;
                                        }
                                    }
                                }
                                catch { }
                            };
                        bleWatcher.Received += bleHandler;
                        bleSubscribed = true;
                        bleWatcher.Start();
                    }
                    catch (Exception ex)
                    {
                        AppLogger.LogError("BluetoothManager.DiscoverBleStart", ex);
                    }

                    {
                        List<IntPtr> radios = OpenRadioHandles();
                        try
                        {
                            List<IntPtr> targets = new List<IntPtr>();
                            if (radios.Count > 0) targets.AddRange(radios);
                            else targets.Add(IntPtr.Zero);

                            for (int t = 0; t < targets.Count; t++)
                            {
                                BLUETOOTH_DEVICE_SEARCH_PARAMS sp = new BLUETOOTH_DEVICE_SEARCH_PARAMS();
                                sp.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_SEARCH_PARAMS));
                                sp.fReturnAuthenticated = false;
                                sp.fReturnRemembered = false;
                                sp.fReturnUnknown = true;
                                sp.fReturnConnected = false;
                                sp.fIssueInquiry = true;
                                sp.cTimeoutMultiplier = 3; // ~3.84s
                                sp.hRadio = targets[t];

                                BLUETOOTH_DEVICE_INFO info = new BLUETOOTH_DEVICE_INFO();
                                info.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));

                                IntPtr hFind = BluetoothFindFirstDevice(ref sp, ref info);
                                if (hFind == IntPtr.Zero) continue;
                                try
                                {
                                    do
                                    {
                                        if (info.Address == 0) continue;
                                        string mac = FormatMac(info.Address);
                                        if (paired.ContainsKey(mac))
                                        {
                                            info.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));
                                            continue;
                                        }
                                        string name = (info.szName ?? "").Trim();
                                        lock (foundLock)
                                        {
                                            BtDeviceEntry exEntry;
                                            if (found.TryGetValue(mac, out exEntry))
                                            {
                                                exEntry.Kind = "classic";
                                                if (info.ulClassofDevice != 0) exEntry.ClassOfDevice = info.ulClassofDevice;
                                                if (!string.IsNullOrEmpty(name)) exEntry.Name = name;
                                                exEntry.Category = CategorizeDevice(exEntry.ClassOfDevice, exEntry.Name);
                                            }
                                            else
                                            {
                                                BtDeviceEntry ne = new BtDeviceEntry();
                                                ne.Address = mac;
                                                ne.Name = name;
                                                ne.ClassOfDevice = info.ulClassofDevice;
                                                ne.Connected = false;
                                                ne.Kind = "classic";
                                                ne.Category = CategorizeDevice(ne.ClassOfDevice, ne.Name);
                                                found[mac] = ne;
                                            }
                                        }
                                        info.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO));
                                    }
                                    while (BluetoothFindNextDevice(hFind, ref info));
                                }
                                finally
                                {
                                    try { BluetoothFindDeviceClose(hFind); } catch { }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            AppLogger.LogError("BluetoothManager.DiscoverClassic", ex);
                        }
                        finally
                        {
                            CloseRadioHandles(radios);
                        }
                    }
                }
                finally
                {
                    if (bleWatcher != null)
                    {
                        try { bleWatcher.Stop(); } catch { }
                        if (bleSubscribed && bleHandler != null)
                        {
                            try { bleWatcher.Received -= bleHandler; } catch { }
                        }
                    }
                }
                }

                List<BtDeviceEntry> list;
                lock (foundLock)
                {
                    list = new List<BtDeviceEntry>(found.Values);
                }
                list.Sort(delegate(BtDeviceEntry a, BtDeviceEntry b)
                {
                    bool aHas = !string.IsNullOrEmpty(a.Name);
                    bool bHas = !string.IsNullOrEmpty(b.Name);
                    if (aHas != bHas) return aHas ? -1 : 1;
                    string na = aHas ? a.Name : a.Address;
                    string nb = bHas ? b.Name : b.Address;
                    return string.Compare(na, nb, StringComparison.OrdinalIgnoreCase);
                });

                StringBuilder sb = new StringBuilder(512);
                sb.Append("{\"ok\":true,\"radioOn\":true,\"devices\":[");
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    BtDeviceEntry d = list[i];
                    string dispName = !string.IsNullOrEmpty(d.Name)
                        ? d.Name
                        : ("Dispositivo " + d.Address.Substring(8));
                    sb.Append("{\"name\":\"").Append(Program.Esc(dispName))
                      .Append("\",\"address\":\"").Append(Program.Esc(d.Address))
                      .Append("\",\"category\":\"").Append(Program.Esc(d.Category ?? "device"))
                      .Append("\",\"kind\":\"").Append(Program.Esc(d.Kind ?? "classic"))
                      .Append("\"}");
                }
                sb.Append("]}");
                return sb.ToString();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.DiscoverUnknownDevicesJson", ex);
                return "{\"ok\":false,\"radioOn\":false,\"devices\":[],\"message\":\"" + Program.Esc(ex.Message) + "\"}";
            }
        }

        public static string PairDeviceJson(string addrHex, string kind)
        {
            BluetoothDevice classicDev = null;
            BluetoothLEDevice bleDev = null;
            try
            {
                string mac = NormalizeMac(addrHex);
                if (string.IsNullOrEmpty(mac))
                {
                    return "{\"ok\":false,\"paired\":false,\"connected\":false,\"message\":\"Direccion Bluetooth invalida\"}";
                }
                ulong macVal;
                if (!ulong.TryParse(mac, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out macVal))
                {
                    return "{\"ok\":false,\"paired\":false,\"connected\":false,\"message\":\"Direccion Bluetooth invalida\"}";
                }

                string k = (kind ?? "").Trim().ToLowerInvariant();
                DeviceInformation devInfo = null;
                if (k == "ble")
                {
                    bleDev = AwaitOp(BluetoothLEDevice.FromBluetoothAddressAsync(macVal), 5000);
                    if (bleDev != null) devInfo = bleDev.DeviceInformation;
                    if (devInfo == null)
                    {
                        classicDev = AwaitOp(BluetoothDevice.FromBluetoothAddressAsync(macVal), 5000);
                        if (classicDev != null) devInfo = classicDev.DeviceInformation;
                    }
                }
                else
                {
                    classicDev = AwaitOp(BluetoothDevice.FromBluetoothAddressAsync(macVal), 5000);
                    if (classicDev != null) devInfo = classicDev.DeviceInformation;
                    if (devInfo == null)
                    {
                        bleDev = AwaitOp(BluetoothLEDevice.FromBluetoothAddressAsync(macVal), 5000);
                        if (bleDev != null) devInfo = bleDev.DeviceInformation;
                    }
                }

                if (devInfo == null || devInfo.Pairing == null)
                {
                    return "{\"ok\":false,\"paired\":false,\"connected\":false,\"message\":\"No se encontro el dispositivo (abri Config PC)\"}";
                }

                bool paired = devInfo.Pairing.IsPaired;
                string statusText = "";
                if (!paired)
                {
                    DeviceInformationCustomPairing custom = devInfo.Pairing.Custom;
                    DevicePairingResult res = null;
                    if (custom != null)
                    {
                        TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> reqHandler =
                            delegate(DeviceInformationCustomPairing sender, DevicePairingRequestedEventArgs args)
                            {
                                try
                                {
                                    if (args.PairingKind == DevicePairingKinds.ConfirmOnly)
                                    {
                                        args.Accept();
                                    }
                                    else if (args.PairingKind == DevicePairingKinds.ProvidePin)
                                    {
                                        args.Accept("0000");
                                    }
                                }
                                catch { }
                            };
                        custom.PairingRequested += reqHandler;
                        try
                        {
                            res = AwaitOp(
                                custom.PairAsync(
                                    DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ProvidePin,
                                    DevicePairingProtectionLevel.Default),
                                15000);
                        }
                        finally
                        {
                            try { custom.PairingRequested -= reqHandler; } catch { }
                        }
                    }

                    if (res != null)
                    {
                        paired = (res.Status == DevicePairingResultStatus.Paired ||
                                  res.Status == DevicePairingResultStatus.AlreadyPaired);
                        statusText = res.Status.ToString();
                    }

                    if (!paired)
                    {
                        try
                        {
                            DevicePairingResult fb = AwaitOp(devInfo.Pairing.PairAsync(), 12000);
                            if (fb != null)
                            {
                                paired = (fb.Status == DevicePairingResultStatus.Paired ||
                                          fb.Status == DevicePairingResultStatus.AlreadyPaired);
                                statusText = fb.Status.ToString();
                            }
                        }
                        catch { }
                    }
                }

                if (!paired)
                {
                    string errMsg = "No se pudo vincular";
                    if (!string.IsNullOrEmpty(statusText)) errMsg += " (" + statusText + ")";
                    errMsg += " · abri Config PC para confirmar";
                    return "{\"ok\":false,\"paired\":false,\"connected\":false,\"message\":\"" + Program.Esc(errMsg) + "\"}";
                }

                Thread.Sleep(500);
                bool triggered = TryKsAudioToggle(mac, true);
                if (!triggered && classicDev != null)
                {
                    triggered = TryWinRtConnect(macVal);
                }
                Thread.Sleep(450);
                bool nowConnected = IsDeviceConnected(mac);
                InvalidateBatteryCache();
                string okMsg = nowConnected ? "Vinculado y conectado" : (triggered ? "Vinculado · conexion solicitada" : "Vinculado correctamente");
                return "{\"ok\":true,\"paired\":true,\"connected\":" + (nowConnected ? "true" : "false") +
                       ",\"message\":\"" + Program.Esc(okMsg) + "\"}";
            }
            catch (Exception ex)
            {
                AppLogger.LogError("BluetoothManager.PairDeviceJson", ex);
                return "{\"ok\":false,\"paired\":false,\"connected\":false,\"message\":\"" + Program.Esc(ex.Message + " · abri Config PC") + "\"}";
            }
            finally
            {
                if (classicDev != null) { try { classicDev.Dispose(); } catch { } }
                if (bleDev != null) { try { bleDev.Dispose(); } catch { } }
            }
        }
    }
}
