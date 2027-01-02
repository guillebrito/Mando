using System;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Mando
{
    // ==================== PHONE-AS-PC-MICROPHONE (WINMM -> VB-CABLE) ====================
    static class PhoneMicManager
    {
        private const int CALLBACK_NULL = 0;
        private const ushort WAVE_FORMAT_PCM = 1;
        private const int MMSYSERR_NOERROR = 0;
        private const int WAVERR_STILLPLAYING = 33;
        private const uint WHDR_DONE = 0x00000001;
        private const int BufferCount = 6;
        private const int MaxQueuedBuffers = 4; // ~80 ms hard ceiling; typical USB latency stays ~20-40 ms

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WAVEOUTCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
            public uint dwSupport;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern uint waveOutGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int waveOutGetDevCapsW(UIntPtr uDeviceID, out WAVEOUTCAPS pwoc, uint cbwoc);

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(
            out IntPtr phwo,
            uint uDeviceID,
            ref WAVEFORMATEX pwfx,
            IntPtr dwCallback,
            IntPtr dwInstance,
            uint fdwOpen);

        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr hwo);

        private static readonly object MicLock = new object();
        private static readonly object StreamStartLock = new object();
        private static long StreamSeq = 0;
        private static volatile bool IsActive = false;
        private static volatile bool IsStreaming = false;
        private static volatile int CurrentSampleRate = 48000;
        private static volatile string ActiveDeviceName = "Mi A1";
        private static double SmoothedLevel = 0.0;
        private static readonly object CableCacheLock = new object();
        private static bool CachedCableInstalled = false;
        private static DateTime CachedCableCheckUtc = DateTime.MinValue;
        private const double CableCacheTtlSeconds = 15.0;

        public static bool IsActiveOrStreaming
        {
            get { return IsActive || IsStreaming; }
        }

        public static string GetDisplayName()
        {
            string n = ActiveDeviceName;
            return string.IsNullOrEmpty(n) ? "Mic Celular" : n;
        }

        private static string SanitizeDeviceName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Mi A1";
            string s = raw.Trim();
            if (s.Length == 0) return "Mi A1";
            if (s.Length > 40) s = s.Substring(0, 40).Trim();
            return s;
        }
        private static TcpClient ActiveClient = null;
        private static NetworkStream ActiveStream = null;
        private static Thread ActiveThread = null;

        private static readonly int HdrSize = Marshal.SizeOf(typeof(WAVEHDR));
        private static readonly int HdrFlagsOffset = Marshal.OffsetOf(typeof(WAVEHDR), "dwFlags").ToInt32();

        private static int FindCableInputWaveOutDeviceId()
        {
            uint count = 0;
            try { count = waveOutGetNumDevs(); }
            catch { return -1; }

            uint capsSize = (uint)Marshal.SizeOf(typeof(WAVEOUTCAPS));
            for (uint i = 0; i < count; i++)
            {
                WAVEOUTCAPS caps;
                try
                {
                    if (waveOutGetDevCapsW(new UIntPtr(i), out caps, capsSize) == MMSYSERR_NOERROR)
                    {
                        if (!string.IsNullOrEmpty(caps.szPname) &&
                            caps.szPname.IndexOf("CABLE Input", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            caps.szPname.IndexOf("16ch", StringComparison.OrdinalIgnoreCase) < 0 &&
                            caps.szPname.IndexOf("16 Ch", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            return (int)i;
                        }
                    }
                }
                catch { }
            }
            return -1;
        }

        private static int ClampSampleRate(string rateStr)
        {
            int rate = 48000;
            if (!string.IsNullOrEmpty(rateStr))
            {
                int parsed;
                if (int.TryParse(rateStr.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                {
                    if (parsed >= 8000 && parsed <= 96000) rate = parsed;
                }
            }
            return rate;
        }

        private static void WriteRawHttpResponse(NetworkStream stream, string status, string contentType, string extraHeaders, string body)
        {
            if (stream == null) return;
            try
            {
                string hdr = "HTTP/1.1 " + status + "\r\n" +
                             "Content-Type: " + contentType + "\r\n" +
                             (string.IsNullOrEmpty(extraHeaders) ? "" : extraHeaders) +
                             "Connection: close\r\n\r\n";
                byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
                stream.Write(hdrBytes, 0, hdrBytes.Length);
                if (!string.IsNullOrEmpty(body))
                {
                    byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
                    stream.Write(bodyBytes, 0, bodyBytes.Length);
                }
                stream.Flush();
            }
            catch { }
        }

        private static void SendUnavailable(NetworkStream stream, string errorMessage)
        {
            string msg = string.IsNullOrEmpty(errorMessage) ? "VB-Cable no instalado" : errorMessage;
            string json = "{\"ok\":false,\"error\":\"" + Program.Esc(msg) + "\"}";
            WriteRawHttpResponse(stream, "503 Service Unavailable", "application/json; charset=utf-8", "", json);
        }

        private static bool CheckCableInstalledCached(bool forceRefresh)
        {
            DateTime now = DateTime.UtcNow;
            if (!forceRefresh)
            {
                lock (CableCacheLock)
                {
                    if (CachedCableCheckUtc != DateTime.MinValue &&
                        (now - CachedCableCheckUtc).TotalSeconds < CableCacheTtlSeconds)
                    {
                        return CachedCableInstalled;
                    }
                }
            }

            int waveOutId = FindCableInputWaveOutDeviceId();
            string cableOutputId = AudioManager.FindVirtualCableCaptureDeviceId();
            bool installed = (waveOutId >= 0) && !string.IsNullOrEmpty(cableOutputId);
            lock (CableCacheLock)
            {
                CachedCableInstalled = installed;
                CachedCableCheckUtc = DateTime.UtcNow;
            }
            return installed;
        }

        public static string GetStatusJson()
        {
            bool cableInstalled = CheckCableInstalledCached(false);
            string cableOutputName = cableInstalled ? GetDisplayName() : "";

            bool active;
            bool streaming;
            int sampleRate;
            double level;
            lock (MicLock)
            {
                active = IsActive;
                streaming = IsStreaming;
                sampleRate = CurrentSampleRate;
                level = SmoothedLevel;
            }
            if (level < 0.0) level = 0.0;
            if (level > 1.0) level = 1.0;

            StringBuilder sb = new StringBuilder(160);
            sb.Append("{\"active\":").Append(active ? "true" : "false");
            sb.Append(",\"streaming\":").Append(streaming ? "true" : "false");
            sb.Append(",\"cableInstalled\":").Append(cableInstalled ? "true" : "false");
            sb.Append(",\"cableOutputName\":\"").Append(Program.Esc(cableOutputName)).Append("\"");
            sb.Append(",\"sampleRate\":").Append(sampleRate.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"level\":").Append(level.ToString("F2", CultureInfo.InvariantCulture));
            sb.Append("}");
            return sb.ToString();
        }

        public static void StopActiveStream()
        {
            TcpClient oldClient = null;
            NetworkStream oldStream = null;
            Thread oldThread = null;

            lock (MicLock)
            {
                StreamSeq++;
                oldClient = ActiveClient;
                oldStream = ActiveStream;
                oldThread = ActiveThread;
                ActiveClient = null;
                ActiveStream = null;
                IsActive = false;
                IsStreaming = false;
                SmoothedLevel = 0.0;
            }

            try { if (oldStream != null) oldStream.Dispose(); } catch { }
            try { if (oldClient != null) oldClient.Close(); } catch { }

            if (oldThread != null && oldThread != Thread.CurrentThread)
            {
                try { oldThread.Join(1800); } catch { }
            }
        }

        public static void HandleStream(TcpClient client, NetworkStream stream, string rateParam, string deviceNameParam)
        {
            if (!string.IsNullOrEmpty(deviceNameParam))
            {
                ActiveDeviceName = SanitizeDeviceName(deviceNameParam);
            }
            int sampleRate = ClampSampleRate(rateParam);
            ushort channels = 1;
            ushort bitsPerSample = 16;
            ushort blockAlign = (ushort)(channels * (bitsPerSample / 8));
            int samplesPerFrame = sampleRate / 50;
            if (samplesPerFrame < 160) samplesPerFrame = 160;
            int frameBytes = samplesPerFrame * blockAlign;

            long mySeq;
            lock (StreamStartLock)
            {
                // Stop any existing stream and wait for it to restore the original microphone before saving the new baseline
                StopActiveStream();

                lock (MicLock)
                {
                    if (!Program.Running)
                    {
                        SendUnavailable(stream, "Servidor deteniéndose");
                        return;
                    }
                    mySeq = ++StreamSeq;
                    ActiveClient = client;
                    ActiveStream = stream;
                    ActiveThread = Thread.CurrentThread;
                    IsActive = true;
                    IsStreaming = false;
                    CurrentSampleRate = sampleRate;
                    SmoothedLevel = 0.0;
                }
            }

            string localPrevCaptureId = "";
            bool localDidSwitch = false;
            IntPtr hWaveOut = IntPtr.Zero;
            IntPtr[] hdrPtrs = new IntPtr[BufferCount];
            IntPtr[] dataPtrs = new IntPtr[BufferCount];
            bool[] prepared = new bool[BufferCount];
            bool[] inFlight = new bool[BufferCount];

            try
            {
                lock (CableCacheLock) { CachedCableCheckUtc = DateTime.MinValue; }
                int deviceId = FindCableInputWaveOutDeviceId();
                if (deviceId < 0)
                {
                    SendUnavailable(stream, "VB-Cable no instalado");
                    return;
                }

                WAVEFORMATEX wfx = new WAVEFORMATEX();
                wfx.wFormatTag = WAVE_FORMAT_PCM;
                wfx.nChannels = channels;
                wfx.nSamplesPerSec = (uint)sampleRate;
                wfx.wBitsPerSample = bitsPerSample;
                wfx.nBlockAlign = blockAlign;
                wfx.nAvgBytesPerSec = (uint)(sampleRate * blockAlign);
                wfx.cbSize = 0;

                int openRes = waveOutOpen(out hWaveOut, (uint)deviceId, ref wfx, IntPtr.Zero, IntPtr.Zero, CALLBACK_NULL);
                if (openRes != MMSYSERR_NOERROR || hWaveOut == IntPtr.Zero)
                {
                    hWaveOut = IntPtr.Zero;
                    AppLogger.LogError("PhoneMicManager.waveOutOpen", new Exception("MMRESULT=" + openRes + " rate=" + sampleRate));
                    SendUnavailable(stream, "No se pudo abrir VB-Cable (error " + openRes + ")");
                    return;
                }

                for (int i = 0; i < BufferCount; i++)
                {
                    dataPtrs[i] = Marshal.AllocHGlobal(frameBytes);
                    hdrPtrs[i] = Marshal.AllocHGlobal(HdrSize);

                    WAVEHDR hdr = new WAVEHDR();
                    hdr.lpData = dataPtrs[i];
                    hdr.dwBufferLength = (uint)frameBytes;
                    hdr.dwBytesRecorded = 0;
                    hdr.dwUser = IntPtr.Zero;
                    hdr.dwFlags = 0;
                    hdr.dwLoops = 0;
                    hdr.lpNext = IntPtr.Zero;
                    hdr.reserved = IntPtr.Zero;
                    Marshal.StructureToPtr(hdr, hdrPtrs[i], false);

                    int prepRes = waveOutPrepareHeader(hWaveOut, hdrPtrs[i], (uint)HdrSize);
                    if (prepRes != MMSYSERR_NOERROR)
                    {
                        throw new Exception("waveOutPrepareHeader failed: MMRESULT=" + prepRes);
                    }
                    prepared[i] = true;
                }

                // Bail out before sending 200 OK if another stream superseded us or StopActiveStream was called
                lock (MicLock)
                {
                    if (!Program.Running || StreamSeq != mySeq) return;
                }

                try { client.ReceiveTimeout = 6000; } catch { }
                WriteRawHttpResponse(stream, "200 OK", "application/octet-stream", "X-PhoneMic: ready\r\n", null);

                // Save previous default capture device and switch to CABLE Output
                string cableOutputId = AudioManager.FindVirtualCableCaptureDeviceId();
                if (!string.IsNullOrEmpty(cableOutputId))
                {
                    string prevCaptureId = AudioManager.GetDefaultCaptureDeviceId();
                    if (!string.Equals(prevCaptureId, cableOutputId, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(prevCaptureId))
                        {
                            localPrevCaptureId = prevCaptureId;
                            localDidSwitch = true;
                        }
                        AudioManager.SelectCaptureDevice(cableOutputId);
                    }
                }

                lock (MicLock)
                {
                    if (StreamSeq != mySeq) return;
                    IsStreaming = true;
                }
                Program.InvalidateStatsCache();

                byte[] pcmBuf = new byte[frameBytes];
                int nextSlot = 0;
                double localSmoothed = 0.0;

                while (Program.Running)
                {
                    lock (MicLock)
                    {
                        if (StreamSeq != mySeq) break;
                    }

                    int offset = 0;
                    while (offset < frameBytes)
                    {
                        int n;
                        try
                        {
                            n = stream.Read(pcmBuf, offset, frameBytes - offset);
                        }
                        catch
                        {
                            n = 0;
                        }
                        if (n <= 0)
                        {
                            offset = -1;
                            break;
                        }
                        offset += n;
                    }
                    if (offset < 0) break;

                    // Compute smoothed RMS level in [0.0, 1.0]
                    double sumSq = 0.0;
                    int sampleCount = frameBytes / 2;
                    for (int s = 0; s < frameBytes; s += 2)
                    {
                        short sample = (short)(pcmBuf[s] | (pcmBuf[s + 1] << 8));
                        double norm = sample / 32768.0;
                        sumSq += norm * norm;
                    }
                    double rms = Math.Sqrt(sumSq / sampleCount);
                    double scaled = rms * 2.5;
                    if (scaled > 1.0) scaled = 1.0;
                    localSmoothed = localSmoothed * 0.65 + scaled * 0.35;
                    lock (MicLock)
                    {
                        if (StreamSeq == mySeq) SmoothedLevel = localSmoothed;
                    }

                    // Reclaim completed waveOut buffers and count active queued frames
                    int inFlightCount = 0;
                    for (int i = 0; i < BufferCount; i++)
                    {
                        if (inFlight[i])
                        {
                            uint flags = unchecked((uint)Marshal.ReadInt32(hdrPtrs[i], HdrFlagsOffset));
                            if ((flags & WHDR_DONE) != 0)
                            {
                                inFlight[i] = false;
                            }
                            else
                            {
                                inFlightCount++;
                            }
                        }
                    }

                    // Prevent latency drift if packets burst or device stalls
                    if (inFlightCount >= MaxQueuedBuffers)
                    {
                        continue;
                    }

                    int chosen = -1;
                    for (int i = 0; i < BufferCount; i++)
                    {
                        int idx = (nextSlot + i) % BufferCount;
                        if (!inFlight[idx])
                        {
                            chosen = idx;
                            nextSlot = (idx + 1) % BufferCount;
                            break;
                        }
                    }
                    if (chosen < 0)
                    {
                        continue;
                    }

                    Marshal.Copy(pcmBuf, 0, dataPtrs[chosen], frameBytes);
                    int writeRes = waveOutWrite(hWaveOut, hdrPtrs[chosen], (uint)HdrSize);
                    if (writeRes == MMSYSERR_NOERROR)
                    {
                        inFlight[chosen] = true;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PhoneMicManager.HandleStream", ex);
            }
            finally
            {
                if (hWaveOut != IntPtr.Zero)
                {
                    try { waveOutReset(hWaveOut); } catch { }
                    for (int i = 0; i < BufferCount; i++)
                    {
                        if (prepared[i] && hdrPtrs[i] != IntPtr.Zero)
                        {
                            try
                            {
                                int unp = waveOutUnprepareHeader(hWaveOut, hdrPtrs[i], (uint)HdrSize);
                                int retries = 0;
                                while (unp == WAVERR_STILLPLAYING && retries < 20)
                                {
                                    Thread.Sleep(5);
                                    unp = waveOutUnprepareHeader(hWaveOut, hdrPtrs[i], (uint)HdrSize);
                                    retries++;
                                }
                            }
                            catch { }
                        }
                    }
                    try { waveOutClose(hWaveOut); } catch { }
                }

                for (int i = 0; i < BufferCount; i++)
                {
                    if (hdrPtrs[i] != IntPtr.Zero)
                    {
                        try { Marshal.FreeHGlobal(hdrPtrs[i]); } catch { }
                        hdrPtrs[i] = IntPtr.Zero;
                    }
                    if (dataPtrs[i] != IntPtr.Zero)
                    {
                        try { Marshal.FreeHGlobal(dataPtrs[i]); } catch { }
                        dataPtrs[i] = IntPtr.Zero;
                    }
                }

                bool shouldRestore = false;
                lock (MicLock)
                {
                    if (ActiveThread == Thread.CurrentThread)
                    {
                        ActiveThread = null;
                    }
                    if (StreamSeq == mySeq)
                    {
                        ActiveClient = null;
                        ActiveStream = null;
                        IsActive = false;
                        IsStreaming = false;
                        SmoothedLevel = 0.0;
                    }
                    if (localDidSwitch && !string.IsNullOrEmpty(localPrevCaptureId) && ActiveThread == null)
                    {
                        shouldRestore = true;
                    }
                }

                if (shouldRestore)
                {
                    try { AudioManager.SelectCaptureDevice(localPrevCaptureId); } catch { }
                }
                Program.InvalidateStatsCache();
            }
        }
    }
}
