using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Playback;

namespace Mando
{
    // ==================== ON-DEMAND LOCAL PC / BT VOICE (WINMM + WHISPER.CPP + LAZY VOSK FALLBACK + SMTC PROXY) ====================
    internal static class PcVoiceOnDemand
    {
        private const int SAMPLE_RATE = 16000;
        private const int BITS_PER_SAMPLE = 16;
        private const int CHANNELS = 1;
        private const int CHUNK_MS = 100;
        private const int CHUNK_BYTES = (SAMPLE_RATE * (BITS_PER_SAMPLE / 8) * CHANNELS * CHUNK_MS) / 1000; // 3200 bytes
        private const int BUFFER_COUNT = 6;

        private const int BT_WARMUP_MS = 350;
        private const int CHIME_ECHO_SKIP_MS = 120;
        private const int PREROLL_MS = 300;
        private const int PREROLL_CHUNKS = PREROLL_MS / CHUNK_MS; // 3 chunks
        private const int SILENCE_AFTER_SPEECH_MS = 1100;
        private const int NO_SPEECH_TIMEOUT_MS = 4800;
        private const int MAX_CAPTURE_MS = 8000;
        private const int WHISPER_TIMEOUT_MS = 15000;
        private const int SMTC_CHECK_INTERVAL_MS = 4000;
        private const int BT_BUTTON_DEBOUNCE_MS = 600;
        private const string WHISPER_MODEL_LABEL = "ggml-small-q5_1";
        private const string WHISPER_MODEL_FILE = "ggml-small-q5_1.bin";
        private const string DEFAULT_WHISPER_PROMPT = "Prende el aire en 24, apaga la tele, subi el volumen, baja el volumen, pausa, segui, silencia, abri Stremio, Discord, Steam, Chrome, Spotify, YouTube, eFootball, Antigravity, WhatsApp, suspender, reiniciar, apagar la PC.";

        internal sealed class VoiceTranscriptionResult
        {
            public bool Ok;
            public string Text;
            public List<string> Candidates;
            public string Engine;
            public string Error;
            public long ElapsedMs;

            public VoiceTranscriptionResult()
            {
                Text = "";
                Candidates = new List<string>();
                Engine = "none";
                Error = "";
                ElapsedMs = 0;
            }
        }

        internal interface IVoiceTranscriber
        {
            string EngineName { get; }
            bool IsAvailable();
            VoiceTranscriptionResult TranscribeWav(byte[] wavBytes, string promptHint);
        }

        private sealed class WhisperLocalTranscriber : IVoiceTranscriber
        {
            public string EngineName
            {
                get { return "whisper"; }
            }

            private static void GetPaths(out string cliPath, out string modelPath)
            {
                string baseDir = Program.BaseDir;
                if (string.IsNullOrEmpty(baseDir)) baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string whisperDir = Path.Combine(baseDir, @"voice-local\whisper");
                cliPath = Path.Combine(whisperDir, "whisper-cli.exe");
                modelPath = Path.Combine(whisperDir, WHISPER_MODEL_FILE);
            }

            public bool IsAvailable()
            {
                try
                {
                    string cliPath;
                    string modelPath;
                    GetPaths(out cliPath, out modelPath);
                    if (!File.Exists(cliPath) || !File.Exists(modelPath)) return false;
                    FileInfo fi = new FileInfo(modelPath);
                    return fi.Length > 1048576;
                }
                catch
                {
                    return false;
                }
            }

            public VoiceTranscriptionResult TranscribeWav(byte[] wavBytes, string promptHint)
            {
                VoiceTranscriptionResult res = new VoiceTranscriptionResult();
                res.Engine = EngineName;
                Stopwatch sw = Stopwatch.StartNew();

                string cliPath;
                string modelPath;
                GetPaths(out cliPath, out modelPath);
                if (!File.Exists(cliPath) || !File.Exists(modelPath))
                {
                    sw.Stop();
                    res.ElapsedMs = sw.ElapsedMilliseconds;
                    res.Error = "Whisper local no está instalado";
                    return res;
                }

                string tmpWav = Path.Combine(Path.GetTempPath(), "mando_voice_" + Guid.NewGuid().ToString("N") + ".wav");
                Process proc = null;
                try
                {
                    File.WriteAllBytes(tmpWav, wavBytes);

                    int threads = Math.Min(6, Math.Max(2, Environment.ProcessorCount / 2));
                    string prompt = SanitizeWhisperPromptAscii(string.IsNullOrEmpty(promptHint) ? DEFAULT_WHISPER_PROMPT : promptHint);
                    string args = "-m \"" + modelPath + "\" -f \"" + tmpWav + "\" -l es --no-timestamps -t " +
                                  threads.ToString(CultureInfo.InvariantCulture) +
                                  " -bo 2 -bs 2 --prompt \"" + prompt + "\"";

                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = cliPath;
                    psi.Arguments = args;
                    psi.WorkingDirectory = Path.GetDirectoryName(cliPath);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                    psi.StandardOutputEncoding = Encoding.UTF8;
                    psi.StandardErrorEncoding = Encoding.UTF8;

                    StringBuilder stdoutSb = new StringBuilder();
                    StringBuilder stderrSb = new StringBuilder();
                    object ioLock = new object();

                    proc = new Process();
                    proc.StartInfo = psi;
                    proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        lock (ioLock)
                        {
                            if (stdoutSb.Length > 0) stdoutSb.Append(' ');
                            stdoutSb.Append(e.Data);
                        }
                    };
                    proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        lock (ioLock)
                        {
                            if (stderrSb.Length < 4096)
                            {
                                if (stderrSb.Length > 0) stderrSb.Append(' ');
                                stderrSb.Append(e.Data);
                            }
                        }
                    };

                    if (!proc.Start())
                    {
                        sw.Stop();
                        res.ElapsedMs = sw.ElapsedMilliseconds;
                        res.Error = "No se pudo iniciar whisper-cli.exe";
                        return res;
                    }
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    bool exited = proc.WaitForExit(WHISPER_TIMEOUT_MS);
                    if (!exited)
                    {
                        try { proc.Kill(); } catch { }
                        sw.Stop();
                        res.ElapsedMs = sw.ElapsedMilliseconds;
                        res.Error = "Tiempo agotado transcribiendo voz";
                        return res;
                    }
                    // Ensure async stdout/stderr callbacks finish draining.
                    proc.WaitForExit();

                    string rawOut;
                    string rawErr;
                    lock (ioLock)
                    {
                        rawOut = stdoutSb.ToString();
                        rawErr = stderrSb.ToString();
                    }

                    if (proc.ExitCode != 0)
                    {
                        AppLogger.LogError("WhisperLocalTranscriber", new Exception("ExitCode=" + proc.ExitCode + " stderr=" + rawErr));
                        sw.Stop();
                        res.ElapsedMs = sw.ElapsedMilliseconds;
                        res.Error = "Error ejecutando Whisper local";
                        return res;
                    }

                    string cleaned = CleanWhisperTranscript(rawOut);
                    sw.Stop();
                    res.ElapsedMs = sw.ElapsedMilliseconds;

                    if (string.IsNullOrEmpty(cleaned))
                    {
                        res.Ok = false;
                        res.Error = "No se detectó voz";
                        return res;
                    }

                    List<string> candidates = BuildWhisperCandidates(cleaned);
                    res.Ok = candidates.Count > 0;
                    if (res.Ok)
                    {
                        res.Text = candidates[0];
                        res.Candidates = candidates;
                    }
                    else
                    {
                        res.Error = "No se detectó voz";
                    }
                    return res;
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("WhisperLocalTranscriber.TranscribeWav", ex);
                    sw.Stop();
                    res.ElapsedMs = sw.ElapsedMilliseconds;
                    res.Error = "Error transcribiendo con Whisper";
                    return res;
                }
                finally
                {
                    if (proc != null)
                    {
                        try { proc.Dispose(); } catch { }
                    }
                    try
                    {
                        if (File.Exists(tmpWav)) File.Delete(tmpWav);
                    }
                    catch { }
                }
            }
        }

        private sealed class VoskFallbackTranscriber : IVoiceTranscriber
        {
            public string EngineName
            {
                get { return "vosk"; }
            }

            public bool IsAvailable()
            {
                try
                {
                    string baseDir = Program.BaseDir;
                    if (string.IsNullOrEmpty(baseDir)) baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string dllPath = Path.Combine(baseDir, @"voice-local\vosk\libvosk.dll");
                    string modelDir = Path.Combine(baseDir, @"voice-local\model-es");
                    return File.Exists(dllPath) && Directory.Exists(modelDir);
                }
                catch
                {
                    return false;
                }
            }

            public VoiceTranscriptionResult TranscribeWav(byte[] wavBytes, string promptHint)
            {
                VoiceTranscriptionResult res = new VoiceTranscriptionResult();
                res.Engine = EngineName;
                Stopwatch sw = Stopwatch.StartNew();
                IntPtr rec = IntPtr.Zero;
                try
                {
                    string loadErr;
                    if (!EnsureVoskLoaded(out loadErr))
                    {
                        sw.Stop();
                        res.ElapsedMs = sw.ElapsedMilliseconds;
                        res.Error = loadErr;
                        return res;
                    }

                    int pcmOffset;
                    int pcmLen;
                    ExtractPcmRange(wavBytes, out pcmOffset, out pcmLen);
                    if (pcmLen < 2)
                    {
                        sw.Stop();
                        res.ElapsedMs = sw.ElapsedMilliseconds;
                        res.Error = "Audio vacío";
                        return res;
                    }

                    List<List<string>> finalizedSegments = new List<List<string>>();
                    lock (VoskLock)
                    {
                        if (VoskModelHandle == IntPtr.Zero)
                        {
                            sw.Stop();
                            res.ElapsedMs = sw.ElapsedMilliseconds;
                            res.Error = "Modelo Vosk no disponible";
                            return res;
                        }
                        rec = FnRecNew(VoskModelHandle, (float)SAMPLE_RATE);
                        if (rec == IntPtr.Zero)
                        {
                            sw.Stop();
                            res.ElapsedMs = sw.ElapsedMilliseconds;
                            res.Error = "No se pudo iniciar el reconocedor";
                            return res;
                        }
                        FnRecSetMaxAlt(rec, 3);

                        int pos = 0;
                        byte[] chunkBuf = new byte[CHUNK_BYTES];
                        while (pos < pcmLen)
                        {
                            int take = Math.Min(CHUNK_BYTES, pcmLen - pos);
                            byte[] useBuf = chunkBuf;
                            if (take != chunkBuf.Length)
                            {
                                useBuf = new byte[take];
                            }
                            Buffer.BlockCopy(wavBytes, pcmOffset + pos, useBuf, 0, take);
                            pos += take;

                            int isFinal = FnRecAccept(rec, useBuf, take);
                            if (isFinal != 0)
                            {
                                string segJson = PtrToUtf8String(FnRecResult(rec));
                                List<string> segAlts = ParseVoskAlternatives(segJson);
                                if (segAlts.Count > 0) finalizedSegments.Add(segAlts);
                            }
                        }

                        string finalJson = PtrToUtf8String(FnRecFinal(rec));
                        List<string> finalAlts = ParseVoskAlternatives(finalJson);
                        if (finalAlts.Count > 0) finalizedSegments.Add(finalAlts);
                    }

                    List<string> candidates = BuildTopCandidates(finalizedSegments, 3);
                    sw.Stop();
                    res.ElapsedMs = sw.ElapsedMilliseconds;
                    if (candidates.Count > 0)
                    {
                        res.Ok = true;
                        res.Text = candidates[0];
                        res.Candidates = candidates;
                    }
                    else
                    {
                        res.Error = "No se detectó voz";
                    }
                    return res;
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("VoskFallbackTranscriber.TranscribeWav", ex);
                    sw.Stop();
                    res.ElapsedMs = sw.ElapsedMilliseconds;
                    res.Error = "Error transcribiendo con Vosk";
                    return res;
                }
                finally
                {
                    if (rec != IntPtr.Zero && FnRecFree != null)
                    {
                        try { FnRecFree(rec); } catch { }
                    }
                }
            }
        }

        private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008;
        private const uint WAVE_MAPPER = unchecked((uint)-1);
        private const ushort WAVE_FORMAT_PCM = 1;
        private const uint CALLBACK_EVENT = 0x00050000;
        private const int MMSYSERR_NOERROR = 0;
        private const uint WHDR_DONE = 0x00000001;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WAVEINCAPSW
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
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

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectoryW(string lpPathName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryExW(string lpFileName, IntPtr hFile, uint dwFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern uint waveInGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int waveInGetDevCapsW(UIntPtr uDeviceID, out WAVEINCAPSW pwic, uint cbwic);

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(
            out IntPtr phwi,
            uint uDeviceID,
            ref WAVEFORMATEX pwfx,
            IntPtr dwCallback,
            IntPtr dwInstance,
            uint fdwOpen);

        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInStop(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr hwi);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void VoskSetLogLevelFn(int logLevel);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr VoskModelNewFn(IntPtr modelPathUtf8);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void VoskModelFreeFn(IntPtr model);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr VoskRecognizerNewFn(IntPtr model, float sampleRate);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void VoskRecognizerSetMaxAlternativesFn(IntPtr recognizer, int maxAlternatives);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void VoskRecognizerFreeFn(IntPtr recognizer);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int VoskRecognizerAcceptWaveformFn(IntPtr recognizer, byte[] data, int length);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr VoskRecognizerPartialResultFn(IntPtr recognizer);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr VoskRecognizerResultFn(IntPtr recognizer);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr VoskRecognizerFinalResultFn(IntPtr recognizer);

        private static readonly object LifecycleLock = new object();
        private static readonly object CaptureLock = new object();
        private static readonly object VoskLock = new object();
        private static readonly object WhisperLock = new object();
        private static readonly object ChimeLock = new object();
        private static readonly object DebounceLock = new object();

        private static readonly IVoiceTranscriber WhisperTranscriber = new WhisperLocalTranscriber();
        private static readonly IVoiceTranscriber VoskTranscriber = new VoskFallbackTranscriber();

        private static volatile bool Started = false;
        private static volatile bool ShuttingDown = false;
        private static volatile bool Capturing = false;
        private static volatile bool MicOpen = false;
        private static volatile bool VoskLoaded = false;
        private static volatile bool SmtcProxyActive = false;
        private static volatile string StatusText = "En espera";

        private static ManualResetEvent CancelEvent = null;
        private static volatile bool CancelRequested = false;
        private static long LastBtButtonMs = 0;

        // Lazy Vosk handles & delegates
        private static IntPtr VoskLibHandle = IntPtr.Zero;
        private static IntPtr VoskModelHandle = IntPtr.Zero;
        private static VoskSetLogLevelFn FnSetLogLevel = null;
        private static VoskModelNewFn FnModelNew = null;
        private static VoskModelFreeFn FnModelFree = null;
        private static VoskRecognizerNewFn FnRecNew = null;
        private static VoskRecognizerSetMaxAlternativesFn FnRecSetMaxAlt = null;
        private static VoskRecognizerFreeFn FnRecFree = null;
        private static VoskRecognizerAcceptWaveformFn FnRecAccept = null;
        private static VoskRecognizerPartialResultFn FnRecPartial = null;
        private static VoskRecognizerResultFn FnRecResult = null;
        private static VoskRecognizerFinalResultFn FnRecFinal = null;

        // Soft chime player
        private static SoundPlayer ChimePlayer = null;
        private static MemoryStream ChimeStream = null;

        // SMTC proxy STA host
        private static Thread SmtcThread = null;
        private static SmtcHiddenForm SmtcForm = null;
        private static MediaPlayer ProxyPlayer = null;
        private static SystemMediaTransportControls ProxySmtc = null;
        private static System.Windows.Forms.Timer SmtcTimer = null;

        private sealed class SmtcHiddenForm : Form
        {
            public SmtcHiddenForm()
            {
                this.Text = "Mando SMTC";
                this.ShowInTaskbar = false;
                this.FormBorderStyle = FormBorderStyle.None;
                this.StartPosition = FormStartPosition.Manual;
                this.Location = new System.Drawing.Point(-32000, -32000);
                this.Size = new System.Drawing.Size(1, 1);
                this.Opacity = 0;
            }

            protected override void SetVisibleCore(bool value)
            {
                if (!this.IsHandleCreated)
                {
                    this.CreateHandle();
                }
                base.SetVisibleCore(false);
            }
        }

        private static readonly Dictionary<string, int> EsUnits = BuildEsUnits();
        private static readonly Dictionary<string, int> EsTens = BuildEsTens();
        private static readonly Regex RxCompoundTen = new Regex(
            @"\b(treinta|cuarenta|cincuenta|sesenta|setenta|ochenta|noventa)\s+y\s+(uno|un|dos|tres|cuatro|cinco|seis|siete|ocho|nueve)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex RxCompoundTwenty = new Regex(
            @"\bveinte\s+y\s+(uno|un|dos|tres|cuatro|cinco|seis|siete|ocho|nueve)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex RxTens = new Regex(
            @"\b(treinta|cuarenta|cincuenta|sesenta|setenta|ochenta|noventa)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex RxUnits = new Regex(
            @"\b(cero|uno|dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez|once|doce|trece|catorce|quince|dieciseis|diecisiete|dieciocho|diecinueve|veinte|veintiuno|veintiun|veintidos|veintitres|veinticuatro|veinticinco|veintiseis|veintisiete|veintiocho|veintinueve)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex RxHundred = new Regex(
            @"\b(cien|ciento)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex RxBracketMarkers = new Regex(
            @"\[[^\]]*\]",
            RegexOptions.Compiled);
        private static readonly Regex RxParenMarkers = new Regex(
            @"\([^)]*\)",
            RegexOptions.Compiled);
        private static readonly Regex RxMultiSpace = new Regex(
            @"\s+",
            RegexOptions.Compiled);
        private static readonly Regex RxHasDigit = new Regex(
            @"\d",
            RegexOptions.Compiled);

        private static Dictionary<string, int> BuildEsUnits()
        {
            Dictionary<string, int> d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            d["cero"] = 0;
            d["uno"] = 1;
            d["un"] = 1;
            d["dos"] = 2;
            d["tres"] = 3;
            d["cuatro"] = 4;
            d["cinco"] = 5;
            d["seis"] = 6;
            d["siete"] = 7;
            d["ocho"] = 8;
            d["nueve"] = 9;
            d["diez"] = 10;
            d["once"] = 11;
            d["doce"] = 12;
            d["trece"] = 13;
            d["catorce"] = 14;
            d["quince"] = 15;
            d["dieciseis"] = 16;
            d["diecisiete"] = 17;
            d["dieciocho"] = 18;
            d["diecinueve"] = 19;
            d["veinte"] = 20;
            d["veintiuno"] = 21;
            d["veintiun"] = 21;
            d["veintidos"] = 22;
            d["veintitres"] = 23;
            d["veinticuatro"] = 24;
            d["veinticinco"] = 25;
            d["veintiseis"] = 26;
            d["veintisiete"] = 27;
            d["veintiocho"] = 28;
            d["veintinueve"] = 29;
            return d;
        }

        private static Dictionary<string, int> BuildEsTens()
        {
            Dictionary<string, int> d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            d["treinta"] = 30;
            d["cuarenta"] = 40;
            d["cincuenta"] = 50;
            d["sesenta"] = 60;
            d["setenta"] = 70;
            d["ochenta"] = 80;
            d["noventa"] = 90;
            return d;
        }

        public static bool IsSmtcProxyActive
        {
            get { return SmtcProxyActive; }
        }

        public static void Start()
        {
            lock (LifecycleLock)
            {
                if (Started) return;
                Started = true;
                ShuttingDown = false;
                StatusText = "En espera";

                SmtcThread = new Thread(RunSmtcProxyLoop);
                SmtcThread.Name = "PcVoiceSmtcProxy";
                SmtcThread.IsBackground = true;
                SmtcThread.SetApartmentState(ApartmentState.STA);
                SmtcThread.Start();
            }
        }

        public static void Shutdown()
        {
            SmtcHiddenForm formToClose = null;
            Thread threadToJoin = null;
            lock (LifecycleLock)
            {
                if (ShuttingDown) return;
                ShuttingDown = true;
                Started = false;
                formToClose = SmtcForm;
                threadToJoin = SmtcThread;
                SmtcThread = null;
            }

            CancelActiveCapture();

            if (formToClose != null)
            {
                try
                {
                    if (formToClose.IsHandleCreated && !formToClose.IsDisposed)
                    {
                        formToClose.BeginInvoke((MethodInvoker)delegate
                        {
                            try { DisposeSmtcProxyOnSta(); } catch { }
                            try { formToClose.Close(); } catch { }
                            try { Application.ExitThread(); } catch { }
                        });
                    }
                }
                catch { }
            }

            if (threadToJoin != null)
            {
                try { threadToJoin.Join(1200); } catch { }
            }

            lock (ChimeLock)
            {
                try { if (ChimePlayer != null) ChimePlayer.Dispose(); } catch { }
                try { if (ChimeStream != null) ChimeStream.Dispose(); } catch { }
                ChimePlayer = null;
                ChimeStream = null;
            }

            lock (VoskLock)
            {
                if (!Capturing && VoskModelHandle != IntPtr.Zero && FnModelFree != null)
                {
                    try { FnModelFree(VoskModelHandle); } catch { }
                    VoskModelHandle = IntPtr.Zero;
                    VoskLoaded = false;
                }
            }
        }

        public static void NotifyConfigChanged()
        {
            SmtcHiddenForm f;
            lock (LifecycleLock) { f = SmtcForm; }
            if (f != null && !f.IsDisposed && f.IsHandleCreated)
            {
                try
                {
                    f.BeginInvoke((MethodInvoker)delegate
                    {
                        try { SyncSmtcProxyStateOnSta(); } catch { }
                    });
                }
                catch { }
            }
        }

        public static void TriggerDefaultMic()
        {
            StartCaptureInternal(false, "pc_mic");
        }

        public static void TriggerBluetoothMic()
        {
            StartCaptureInternal(true, "bt_mic");
        }

        public static void CancelActiveCapture()
        {
            ManualResetEvent ev;
            lock (CaptureLock)
            {
                if (!Capturing) return;
                CancelRequested = true;
                ev = CancelEvent;
            }
            if (ev != null)
            {
                try { ev.Set(); } catch { }
            }
        }

        public static string BuildStatusJson()
        {
            bool whisperReady = WhisperTranscriber.IsAvailable();
            bool voskReady = !whisperReady && VoskTranscriber.IsAvailable();
            string engine = whisperReady ? "whisper" : (voskReady ? "vosk" : "none");

            StringBuilder sb = new StringBuilder();
            sb.Append("{");
            sb.Append("\"enabled\":true,");
            sb.Append("\"btButtonEnabled\":").Append(AppConfig.VoiceBtButtonEnabled ? "true" : "false").Append(",");
            sb.Append("\"smtcProxyActive\":").Append(SmtcProxyActive ? "true" : "false").Append(",");
            sb.Append("\"micOpen\":").Append(MicOpen ? "true" : "false").Append(",");
            sb.Append("\"capturing\":").Append(Capturing ? "true" : "false").Append(",");
            sb.Append("\"voskLoaded\":").Append(VoskLoaded ? "true" : "false").Append(",");
            sb.Append("\"engine\":\"").Append(engine).Append("\",");
            sb.Append("\"whisperReady\":").Append(whisperReady ? "true" : "false").Append(",");
            sb.Append("\"model\":\"").Append(WHISPER_MODEL_LABEL).Append("\",");
            sb.Append("\"btWarmupMs\":").Append(BT_WARMUP_MS).Append(",");
            sb.Append("\"status\":\"").Append(Program.Esc(StatusText ?? "En espera")).Append("\"");
            sb.Append("}");
            return sb.ToString();
        }

        public static VoiceTranscriptionResult TranscribeExternalAudio(byte[] wavOrPcmBytes, string source)
        {
            if (wavOrPcmBytes == null || wavOrPcmBytes.Length < 100)
            {
                VoiceTranscriptionResult bad = new VoiceTranscriptionResult();
                bad.Ok = false;
                bad.Engine = "none";
                bad.Error = "Audio vacío o demasiado corto";
                return bad;
            }

            byte[] wavBytes = IsRiffWave(wavOrPcmBytes) ? wavOrPcmBytes : WrapPcmAsWav(wavOrPcmBytes);

            if (WhisperTranscriber.IsAvailable())
            {
                lock (WhisperLock)
                {
                    return WhisperTranscriber.TranscribeWav(wavBytes, DEFAULT_WHISPER_PROMPT);
                }
            }

            if (VoskTranscriber.IsAvailable())
            {
                return VoskTranscriber.TranscribeWav(wavBytes, DEFAULT_WHISPER_PROMPT);
            }

            VoiceTranscriptionResult missing = new VoiceTranscriptionResult();
            missing.Ok = false;
            missing.Engine = "none";
            missing.Error = "Motor de transcripción no disponible";
            return missing;
        }

        private static bool IsRiffWave(byte[] bytes)
        {
            return bytes != null && bytes.Length >= 12 &&
                   bytes[0] == (byte)'R' && bytes[1] == (byte)'I' &&
                   bytes[2] == (byte)'F' && bytes[3] == (byte)'F';
        }

        private static byte[] WrapPcmAsWav(byte[] pcmBytes)
        {
            int dataBytes = pcmBytes != null ? pcmBytes.Length : 0;
            byte[] wav = new byte[44 + dataBytes];
            using (MemoryStream ms = new MemoryStream(wav))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)WAVE_FORMAT_PCM);
                bw.Write((short)CHANNELS);
                bw.Write(SAMPLE_RATE);
                bw.Write(SAMPLE_RATE * CHANNELS * (BITS_PER_SAMPLE / 8));
                bw.Write((short)(CHANNELS * (BITS_PER_SAMPLE / 8)));
                bw.Write((short)BITS_PER_SAMPLE);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);
                if (dataBytes > 0) bw.Write(pcmBytes, 0, dataBytes);
            }
            return wav;
        }

        private static void ExtractPcmRange(byte[] wavBytes, out int offset, out int length)
        {
            offset = 0;
            length = wavBytes != null ? wavBytes.Length : 0;
            if (!IsRiffWave(wavBytes) || wavBytes.Length <= 44) return;

            // Scan RIFF chunks for "data" payload; fallback to offset 44.
            int pos = 12;
            while (pos + 8 <= wavBytes.Length)
            {
                int chunkSize = BitConverter.ToInt32(wavBytes, pos + 4);
                if (chunkSize < 0) break;
                if (wavBytes[pos] == (byte)'d' && wavBytes[pos + 1] == (byte)'a' &&
                    wavBytes[pos + 2] == (byte)'t' && wavBytes[pos + 3] == (byte)'a')
                {
                    offset = pos + 8;
                    int avail = wavBytes.Length - offset;
                    length = Math.Min(chunkSize, avail);
                    if (length <= 0) length = avail;
                    return;
                }
                int next = pos + 8 + chunkSize + (chunkSize & 1);
                if (next <= pos) break;
                pos = next;
            }
            offset = 44;
            length = wavBytes.Length - 44;
        }

        private static string SanitizeWhisperPromptAscii(string prompt)
        {
            if (string.IsNullOrEmpty(prompt)) return "";
            string stripped = StripDiacritics(prompt);
            StringBuilder sb = new StringBuilder(stripped.Length);
            for (int i = 0; i < stripped.Length; i++)
            {
                char c = stripped[i];
                if (c == '"' || c < 0x20 || c > 0x7E)
                {
                    sb.Append(' ');
                }
                else
                {
                    sb.Append(c);
                }
            }
            return RxMultiSpace.Replace(sb.ToString(), " ").Trim();
        }

        private static string CleanWhisperTranscript(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = RxBracketMarkers.Replace(raw, " ");
            s = RxParenMarkers.Replace(s, " ");
            s = s.Replace("♪", " ").Replace("🎵", " ").Replace('\u1D07', 'e');
            s = RxMultiSpace.Replace(s, " ").Trim();
            s = s.Trim('"', '\'', '“', '”', '‘', '’', ' ', '\t', '\r', '\n');
            while (s.Length > 0)
            {
                char last = s[s.Length - 1];
                if (last == '.' || last == '?' || last == '!' || last == '…' || last == ',' || last == ';')
                {
                    s = s.Substring(0, s.Length - 1).TrimEnd();
                }
                else
                {
                    break;
                }
            }
            if (s.StartsWith("¿") || s.StartsWith("¡"))
            {
                s = s.Substring(1).TrimStart();
            }
            if (string.IsNullOrEmpty(s)) return "";

            string norm = StripDiacritics(s).ToLowerInvariant();
            norm = RxMultiSpace.Replace(norm, " ").Trim();
            if (norm == "gracias" ||
                norm == "muchas gracias" ||
                norm == "gracias por ver" ||
                norm == "gracias por ver el video" ||
                norm == "gracias por ver este video" ||
                norm == "subtitulos" ||
                norm == "suscribete" ||
                norm == "amara.org" ||
                norm.Contains("amara.org") ||
                norm.Contains("subtitulos por") ||
                norm.Contains("subtitulos realizados") ||
                norm.Contains("suscribete al canal"))
            {
                return "";
            }
            return s;
        }

        private static List<string> BuildWhisperCandidates(string cleanText)
        {
            List<string> candidates = new List<string>();
            if (string.IsNullOrEmpty(cleanText)) return candidates;

            string normClean = StripDiacritics(cleanText).ToLowerInvariant().Trim();
            string digits = ConvertSpanishNumbersToDigits(cleanText);
            bool convertedNumbers = (!string.IsNullOrEmpty(digits) &&
                                     !string.Equals(normClean, digits, StringComparison.OrdinalIgnoreCase) &&
                                     RxHasDigit.IsMatch(digits));

            if (convertedNumbers)
            {
                candidates.Add(digits);
                if (!ContainsIgnoreCase(candidates, cleanText)) candidates.Add(cleanText);
            }
            else
            {
                candidates.Add(cleanText);
                if (!string.IsNullOrEmpty(digits) && !ContainsIgnoreCase(candidates, digits))
                {
                    candidates.Add(digits);
                }
            }
            return candidates;
        }

        // ==================== SMTC PROXY (STA THREAD) ====================
        private static void RunSmtcProxyLoop()
        {
            SmtcHiddenForm form = null;
            System.Windows.Forms.Timer timer = null;
            try
            {
                form = new SmtcHiddenForm();
                // Force handle creation before assigning so NotifyConfigChanged/Shutdown can BeginInvoke immediately.
                IntPtr h = form.Handle;
                if (h == IntPtr.Zero) return;

                lock (LifecycleLock)
                {
                    if (ShuttingDown)
                    {
                        form.Dispose();
                        return;
                    }
                    SmtcForm = form;
                }

                timer = new System.Windows.Forms.Timer();
                timer.Interval = SMTC_CHECK_INTERVAL_MS;
                timer.Tick += delegate
                {
                    if (ShuttingDown)
                    {
                        try { timer.Stop(); } catch { }
                        try { DisposeSmtcProxyOnSta(); } catch { }
                        try { Application.ExitThread(); } catch { }
                        return;
                    }
                    SyncSmtcProxyStateOnSta();
                };
                SmtcTimer = timer;

                SyncSmtcProxyStateOnSta();
                timer.Start();
                Application.Run(form);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PcVoiceOnDemand.RunSmtcProxyLoop", ex);
            }
            finally
            {
                try
                {
                    if (timer != null)
                    {
                        timer.Stop();
                        timer.Dispose();
                    }
                }
                catch { }
                SmtcTimer = null;
                DisposeSmtcProxyOnSta();
                lock (LifecycleLock)
                {
                    if (SmtcForm == form) SmtcForm = null;
                }
                try { if (form != null && !form.IsDisposed) form.Dispose(); } catch { }
            }
        }

        private static void SyncSmtcProxyStateOnSta()
        {
            try
            {
                bool btMicPresent = HasBluetoothHandsFreeMic();
                bool wantActive = !ShuttingDown && AppConfig.VoiceBtButtonEnabled && btMicPresent;
                if (wantActive && ProxyPlayer == null)
                {
                    MediaPlayer mp = new MediaPlayer();
                    mp.CommandManager.IsEnabled = false;
                    SystemMediaTransportControls smtc = mp.SystemMediaTransportControls;
                    smtc.IsEnabled = true;
                    smtc.IsPlayEnabled = true;
                    smtc.IsPauseEnabled = true;
                    smtc.IsNextEnabled = true;
                    smtc.IsPreviousEnabled = true;
                    smtc.PlaybackStatus = MediaPlaybackStatus.Playing;
                    smtc.DisplayUpdater.Type = MediaPlaybackType.Music;
                    smtc.DisplayUpdater.MusicProperties.Title = "Mando";
                    smtc.DisplayUpdater.MusicProperties.Artist = "Control por voz";
                    smtc.DisplayUpdater.Update();
                    smtc.ButtonPressed += OnSmtcButtonPressed;

                    ProxyPlayer = mp;
                    ProxySmtc = smtc;
                    SmtcProxyActive = true;
                    if (!Capturing) StatusText = "En espera · Auriculares BT listos";
                }
                else if (!wantActive && ProxyPlayer != null)
                {
                    DisposeSmtcProxyOnSta();
                    if (!Capturing)
                    {
                        StatusText = AppConfig.VoiceBtButtonEnabled ? "En espera · Sin auriculares BT" : "En espera";
                    }
                }
                else if (!Capturing && ProxyPlayer == null)
                {
                    StatusText = AppConfig.VoiceBtButtonEnabled
                        ? (btMicPresent ? "En espera · Auriculares BT listos" : "En espera · Sin auriculares BT")
                        : "En espera";
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PcVoiceOnDemand.SyncSmtcProxyStateOnSta", ex);
                DisposeSmtcProxyOnSta();
            }
        }

        private static void DisposeSmtcProxyOnSta()
        {
            SmtcProxyActive = false;
            SystemMediaTransportControls smtc = ProxySmtc;
            MediaPlayer mp = ProxyPlayer;
            ProxySmtc = null;
            ProxyPlayer = null;
            if (smtc != null)
            {
                try { smtc.ButtonPressed -= OnSmtcButtonPressed; } catch { }
                try { smtc.IsEnabled = false; } catch { }
            }
            if (mp != null)
            {
                try { mp.Dispose(); } catch { }
            }
        }

        private static void OnSmtcButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            try
            {
                if (args == null) return;
                SystemMediaTransportControlsButton btn = args.Button;
                if (btn == SystemMediaTransportControlsButton.Previous)
                {
                    // Left triple tap on Redmi Buds 6 Play: intercept and open BT mic on demand.
                    long nowMs = UnixTime.NowMs();
                    lock (DebounceLock)
                    {
                        if (nowMs - LastBtButtonMs < BT_BUTTON_DEBOUNCE_MS) return;
                        LastBtButtonMs = nowMs;
                    }
                    TriggerBluetoothMic();
                    return;
                }
                if (btn == SystemMediaTransportControlsButton.Play || btn == SystemMediaTransportControlsButton.Pause)
                {
                    ThreadPool.QueueUserWorkItem(delegate { MediaManager.SendMediaCommand("playpause"); });
                    return;
                }
                if (btn == SystemMediaTransportControlsButton.Next)
                {
                    ThreadPool.QueueUserWorkItem(delegate { MediaManager.SendMediaCommand("next"); });
                    return;
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PcVoiceOnDemand.OnSmtcButtonPressed", ex);
            }
        }

        // ==================== BLUETOOTH WAVEIN DETECTION ====================
        private static bool IsBluetoothHandsFreeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string low = name.ToLowerInvariant();
            return low.Contains("auriculares") ||
                   low.Contains("headset") ||
                   low.Contains("hands-free") ||
                   low.Contains("buds") ||
                   low.Contains("redmi") ||
                   low.Contains("bluetooth") ||
                   low.Contains("bth");
        }

        private static int ScoreBluetoothHandsFreeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            string low = name.ToLowerInvariant();
            int score = 0;
            if (low.Contains("hands-free")) score += 40;
            if (low.Contains("buds")) score += 30;
            if (low.Contains("redmi")) score += 30;
            if (low.Contains("auriculares")) score += 20;
            if (low.Contains("headset")) score += 20;
            if (low.Contains("bluetooth")) score += 15;
            if (low.Contains("bth")) score += 15;
            return score;
        }

        private static bool TryFindBluetoothWaveInDevice(out uint deviceId, out string deviceName)
        {
            deviceId = WAVE_MAPPER;
            deviceName = "";
            int bestScore = 0;
            try
            {
                uint count = waveInGetNumDevs();
                uint capsSize = (uint)Marshal.SizeOf(typeof(WAVEINCAPSW));
                for (uint i = 0; i < count; i++)
                {
                    WAVEINCAPSW caps;
                    if (waveInGetDevCapsW(new UIntPtr(i), out caps, capsSize) != MMSYSERR_NOERROR) continue;
                    string nm = caps.szPname ?? "";
                    if (!IsBluetoothHandsFreeName(nm)) continue;
                    int score = ScoreBluetoothHandsFreeName(nm);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        deviceId = i;
                        deviceName = nm;
                    }
                }
            }
            catch { }
            return bestScore > 0;
        }

        private static bool HasBluetoothHandsFreeMic()
        {
            uint id;
            string name;
            return TryFindBluetoothWaveInDevice(out id, out name);
        }

        // ==================== LAZY VOSK LOADER ====================
        private static T LoadProc<T>(IntPtr lib, string name) where T : class
        {
            IntPtr ptr = GetProcAddress(lib, name);
            if (ptr == IntPtr.Zero) throw new InvalidOperationException("No se encontró exportación Vosk: " + name);
            return Marshal.GetDelegateForFunctionPointer(ptr, typeof(T)) as T;
        }

        private static IntPtr StringToUtf8HGlobal(string s)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(s ?? "");
            IntPtr ptr = Marshal.AllocHGlobal(bytes.Length + 1);
            if (bytes.Length > 0) Marshal.Copy(bytes, 0, ptr, bytes.Length);
            Marshal.WriteByte(ptr, bytes.Length, 0);
            return ptr;
        }

        private static string PtrToUtf8String(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return "";
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return "";
            byte[] bytes = new byte[len];
            Marshal.Copy(ptr, bytes, 0, len);
            return Encoding.UTF8.GetString(bytes);
        }

        private static bool EnsureVoskLoaded(out string error)
        {
            error = "";
            lock (VoskLock)
            {
                if (VoskLoaded && VoskModelHandle != IntPtr.Zero) return true;
                try
                {
                    string baseDir = Program.BaseDir;
                    if (string.IsNullOrEmpty(baseDir)) baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string voskDir = Path.Combine(baseDir, @"voice-local\vosk");
                    string dllPath = Path.Combine(voskDir, "libvosk.dll");
                    string modelDir = Path.Combine(baseDir, @"voice-local\model-es");

                    if (!File.Exists(dllPath))
                    {
                        error = "No se encontró libvosk.dll en voice-local\\vosk";
                        return false;
                    }
                    if (!Directory.Exists(modelDir))
                    {
                        error = "No se encontró el modelo en voice-local\\model-es";
                        return false;
                    }

                    if (VoskLibHandle == IntPtr.Zero)
                    {
                        SetDllDirectoryW(voskDir);
                        IntPtr lib = LoadLibraryExW(dllPath, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
                        if (lib == IntPtr.Zero)
                        {
                            int winErr = Marshal.GetLastWin32Error();
                            error = "Error cargando libvosk.dll (Win32 " + winErr + ")";
                            return false;
                        }
                        VoskLibHandle = lib;
                        FnSetLogLevel = LoadProc<VoskSetLogLevelFn>(lib, "vosk_set_log_level");
                        FnModelNew = LoadProc<VoskModelNewFn>(lib, "vosk_model_new");
                        FnModelFree = LoadProc<VoskModelFreeFn>(lib, "vosk_model_free");
                        FnRecNew = LoadProc<VoskRecognizerNewFn>(lib, "vosk_recognizer_new");
                        FnRecSetMaxAlt = LoadProc<VoskRecognizerSetMaxAlternativesFn>(lib, "vosk_recognizer_set_max_alternatives");
                        FnRecFree = LoadProc<VoskRecognizerFreeFn>(lib, "vosk_recognizer_free");
                        FnRecAccept = LoadProc<VoskRecognizerAcceptWaveformFn>(lib, "vosk_recognizer_accept_waveform");
                        FnRecPartial = LoadProc<VoskRecognizerPartialResultFn>(lib, "vosk_recognizer_partial_result");
                        FnRecResult = LoadProc<VoskRecognizerResultFn>(lib, "vosk_recognizer_result");
                        FnRecFinal = LoadProc<VoskRecognizerFinalResultFn>(lib, "vosk_recognizer_final_result");
                    }

                    FnSetLogLevel(-1);

                    IntPtr pathPtr = StringToUtf8HGlobal(modelDir);
                    try
                    {
                        IntPtr model = FnModelNew(pathPtr);
                        if (model == IntPtr.Zero)
                        {
                            error = "Vosk no pudo cargar el modelo español";
                            return false;
                        }
                        VoskModelHandle = model;
                        VoskLoaded = true;
                        return true;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pathPtr);
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("PcVoiceOnDemand.EnsureVoskLoaded", ex);
                    error = "Error iniciando Vosk: " + ex.Message;
                    return false;
                }
            }
        }

        // ==================== SOFT CHIME (E5 -> A5, 110 ms) ====================
        private static byte[] BuildChimeWavBytes()
        {
            const int sr = 22050;
            const int totalSamples = (sr * 110) / 1000; // 2425 samples (110 ms)
            const int splitSample = totalSamples / 2;
            const int dataBytes = totalSamples * 2;
            byte[] wav = new byte[44 + dataBytes];

            using (MemoryStream ms = new MemoryStream(wav))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // mono
                bw.Write(sr);
                bw.Write(sr * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);

                for (int i = 0; i < totalSamples; i++)
                {
                    bool firstTone = (i < splitSample);
                    double freq = firstTone ? 659.25 : 880.0; // E5 -> A5
                    int localIdx = firstTone ? i : (i - splitSample);
                    int localLen = firstTone ? splitSample : (totalSamples - splitSample);
                    double t = (double)i / (double)sr;

                    double env = 1.0;
                    int fadeIn = (sr * 8) / 1000;
                    int fadeOut = (sr * 18) / 1000;
                    if (localIdx < fadeIn) env = (double)localIdx / (double)fadeIn;
                    else if (localIdx > localLen - fadeOut) env = (double)(localLen - localIdx) / (double)fadeOut;
                    if (env < 0.0) env = 0.0;
                    if (env > 1.0) env = 1.0;

                    double s = Math.Sin(2.0 * Math.PI * freq * t) * 0.20 * env;
                    short pcm = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, (int)Math.Round(s * 32767.0)));
                    bw.Write(pcm);
                }
            }
            return wav;
        }

        private static void PlayChimeAsync()
        {
            try
            {
                lock (ChimeLock)
                {
                    if (ChimePlayer == null)
                    {
                        byte[] wav = BuildChimeWavBytes();
                        ChimeStream = new MemoryStream(wav, false);
                        ChimePlayer = new SoundPlayer(ChimeStream);
                        ChimePlayer.Load();
                    }
                    ChimePlayer.Play();
                }
            }
            catch { }
        }

        // ==================== CAPTURE PIPELINE ====================
        private static void StartCaptureInternal(bool preferBt, string source)
        {
            if (ShuttingDown) return;

            ManualResetEvent cancelEv;
            lock (CaptureLock)
            {
                if (Capturing)
                {
                    // Re-trigger acts as quick cancel to return BT audio to A2DP immediately.
                    CancelRequested = true;
                    if (CancelEvent != null)
                    {
                        try { CancelEvent.Set(); } catch { }
                    }
                    return;
                }
                Capturing = true;
                CancelRequested = false;
                cancelEv = new ManualResetEvent(false);
                CancelEvent = cancelEv;
            }

            Thread t = new Thread(delegate()
            {
                RunCaptureWorker(preferBt, source, cancelEv);
            });
            t.Name = "PcVoiceCapture";
            t.IsBackground = true;
            t.Start();
        }

        private static void RunCaptureWorker(bool preferBt, string source, ManualResetEvent cancelEv)
        {
            IntPtr hWaveIn = IntPtr.Zero;
            IntPtr[] dataPtrs = new IntPtr[BUFFER_COUNT];
            IntPtr[] hdrPtrs = new IntPtr[BUFFER_COUNT];
            bool[] hdrPrepared = new bool[BUFFER_COUNT];
            AutoResetEvent waveEvent = null;
            bool emittedTerminal = false;
            bool pausedMedia = false;

            try
            {
                // Pause active media playback BEFORE opening hWaveIn (idempotent, only if actually playing).
                pausedMedia = MediaManager.PauseIfPlaying();
                StatusText = source == "bt_mic" ? "Escuchando · Auriculares BT" : "Escuchando · Micrófono PC";
                Program.QueuePcVoiceEvent("listening", "", null, source, pausedMedia);

                if (!WhisperTranscriber.IsAvailable() && !VoskTranscriber.IsAvailable())
                {
                    if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                    string errNoEngine = "Motor de transcripción no disponible";
                    StatusText = errNoEngine;
                    Program.QueuePcVoiceEvent("error", errNoEngine, null, source, false);
                    emittedTerminal = true;
                    return;
                }

                if (CancelRequested || ShuttingDown)
                {
                    if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                    Program.QueuePcVoiceEvent("idle", "", null, source, false);
                    emittedTerminal = true;
                    return;
                }

                uint devId = WAVE_MAPPER;
                if (preferBt)
                {
                    uint btId;
                    string btName;
                    if (TryFindBluetoothWaveInDevice(out btId, out btName))
                    {
                        devId = btId;
                    }
                }

                waveEvent = new AutoResetEvent(false);
                WAVEFORMATEX wfx = new WAVEFORMATEX();
                wfx.wFormatTag = WAVE_FORMAT_PCM;
                wfx.nChannels = CHANNELS;
                wfx.nSamplesPerSec = SAMPLE_RATE;
                wfx.wBitsPerSample = BITS_PER_SAMPLE;
                wfx.nBlockAlign = (ushort)(CHANNELS * (BITS_PER_SAMPLE / 8));
                wfx.nAvgBytesPerSec = (uint)(SAMPLE_RATE * wfx.nBlockAlign);
                wfx.cbSize = 0;

                int openRes = waveInOpen(
                    out hWaveIn,
                    devId,
                    ref wfx,
                    waveEvent.SafeWaitHandle.DangerousGetHandle(),
                    IntPtr.Zero,
                    CALLBACK_EVENT);
                if (openRes != MMSYSERR_NOERROR && devId != WAVE_MAPPER)
                {
                    // Fallback to Windows default microphone if BT HFP failed to open.
                    openRes = waveInOpen(
                        out hWaveIn,
                        WAVE_MAPPER,
                        ref wfx,
                        waveEvent.SafeWaitHandle.DangerousGetHandle(),
                        IntPtr.Zero,
                        CALLBACK_EVENT);
                }
                if (openRes != MMSYSERR_NOERROR || hWaveIn == IntPtr.Zero)
                {
                    if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                    StatusText = "No se pudo abrir el micrófono";
                    Program.QueuePcVoiceEvent("error", "No se pudo abrir el micrófono", null, source, false);
                    emittedTerminal = true;
                    return;
                }

                MicOpen = true;
                uint hdrSize = (uint)Marshal.SizeOf(typeof(WAVEHDR));
                for (int i = 0; i < BUFFER_COUNT; i++)
                {
                    dataPtrs[i] = Marshal.AllocHGlobal(CHUNK_BYTES);
                    hdrPtrs[i] = Marshal.AllocHGlobal((int)hdrSize);
                    WAVEHDR hdr = new WAVEHDR();
                    hdr.lpData = dataPtrs[i];
                    hdr.dwBufferLength = CHUNK_BYTES;
                    hdr.dwBytesRecorded = 0;
                    hdr.dwUser = IntPtr.Zero;
                    hdr.dwFlags = 0;
                    hdr.dwLoops = 0;
                    hdr.lpNext = IntPtr.Zero;
                    hdr.reserved = IntPtr.Zero;
                    Marshal.StructureToPtr(hdr, hdrPtrs[i], false);

                    if (waveInPrepareHeader(hWaveIn, hdrPtrs[i], hdrSize) == MMSYSERR_NOERROR)
                    {
                        hdrPrepared[i] = true;
                        waveInAddBuffer(hWaveIn, hdrPtrs[i], hdrSize);
                    }
                }

                if (waveInStart(hWaveIn) != MMSYSERR_NOERROR)
                {
                    if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                    StatusText = "Error iniciando captura de voz";
                    Program.QueuePcVoiceEvent("error", "Error iniciando captura de voz", null, source, false);
                    emittedTerminal = true;
                    return;
                }

                WaitHandle[] waitHandles = new WaitHandle[] { cancelEv, waveEvent };

                // BT HFP 350 ms warm-up: drain and discard initial buffers so Windows finishes A2DP -> HFP switch cleanly.
                if (preferBt)
                {
                    DateTime warmupStartUtc = DateTime.UtcNow;
                    while (!CancelRequested && !ShuttingDown &&
                           (DateTime.UtcNow - warmupStartUtc).TotalMilliseconds < BT_WARMUP_MS)
                    {
                        int wRes = WaitHandle.WaitAny(waitHandles, 50);
                        if (wRes == 0 || CancelRequested || ShuttingDown) break;
                        for (int i = 0; i < BUFFER_COUNT; i++)
                        {
                            if (!hdrPrepared[i]) continue;
                            WAVEHDR hdr = (WAVEHDR)Marshal.PtrToStructure(hdrPtrs[i], typeof(WAVEHDR));
                            if ((hdr.dwFlags & WHDR_DONE) == 0) continue;

                            hdr.dwBytesRecorded = 0;
                            hdr.dwFlags = hdr.dwFlags & ~WHDR_DONE;
                            Marshal.StructureToPtr(hdr, hdrPtrs[i], false);
                            waveInAddBuffer(hWaveIn, hdrPtrs[i], hdrSize);
                        }
                    }
                }

                if (CancelRequested || ShuttingDown)
                {
                    CloseWaveInResources(ref hWaveIn, dataPtrs, hdrPtrs, hdrPrepared, ref waveEvent);
                    if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                    Program.QueuePcVoiceEvent("idle", "", null, source, false);
                    emittedTerminal = true;
                    return;
                }

                // Play soft chime AFTER BT warm-up and ignore initial chime echo before speech detection triggers.
                PlayChimeAsync();

                byte[] pcmBuf = new byte[CHUNK_BYTES];
                DateTime startUtc = DateTime.UtcNow;
                DateTime lastSpeechUtc = DateTime.MinValue;
                bool hasSpeech = false;
                double noiseFloor = 220.0;
                int chunksProcessed = 0;
                Queue<byte[]> preRoll = new Queue<byte[]>(PREROLL_CHUNKS + 1);
                byte[] speechBytes = null;

                using (MemoryStream speechStream = new MemoryStream(SAMPLE_RATE * 2 * 4))
                {
                    while (!CancelRequested && !ShuttingDown)
                    {
                        double elapsedMs = (DateTime.UtcNow - startUtc).TotalMilliseconds;
                        if (elapsedMs >= MAX_CAPTURE_MS) break;
                        if (hasSpeech && lastSpeechUtc != DateTime.MinValue && (DateTime.UtcNow - lastSpeechUtc).TotalMilliseconds >= SILENCE_AFTER_SPEECH_MS) break;
                        if (!hasSpeech && elapsedMs >= NO_SPEECH_TIMEOUT_MS) break;

                        int waitRes = WaitHandle.WaitAny(waitHandles, 100);
                        if (waitRes == 0 || CancelRequested || ShuttingDown) break;

                        for (int i = 0; i < BUFFER_COUNT; i++)
                        {
                            if (!hdrPrepared[i]) continue;
                            WAVEHDR hdr = (WAVEHDR)Marshal.PtrToStructure(hdrPtrs[i], typeof(WAVEHDR));
                            if ((hdr.dwFlags & WHDR_DONE) == 0) continue;

                            int recorded = (int)hdr.dwBytesRecorded;
                            if (recorded > 0 && recorded <= CHUNK_BYTES)
                            {
                                Marshal.Copy(hdr.lpData, pcmBuf, 0, recorded);
                                chunksProcessed++;

                                double chunkElapsedMs = (DateTime.UtcNow - startUtc).TotalMilliseconds;
                                bool inChimeEchoSkip = (!hasSpeech && chunkElapsedMs < CHIME_ECHO_SKIP_MS);

                                double rms = ComputePcm16Rms(pcmBuf, recorded);
                                if (!hasSpeech && !inChimeEchoSkip)
                                {
                                    if (chunksProcessed <= 4 || rms < noiseFloor * 1.8)
                                    {
                                        noiseFloor = noiseFloor * 0.78 + rms * 0.22;
                                        if (noiseFloor < 80.0) noiseFloor = 80.0;
                                        if (noiseFloor > 1800.0) noiseFloor = 1800.0;
                                    }
                                }
                                double speechThreshold = Math.Max(noiseFloor * 2.6, 360.0);
                                bool energySpeech = !inChimeEchoSkip && (rms >= speechThreshold);

                                if (hasSpeech)
                                {
                                    speechStream.Write(pcmBuf, 0, recorded);
                                    if (energySpeech)
                                    {
                                        lastSpeechUtc = DateTime.UtcNow;
                                    }
                                }
                                else if (energySpeech)
                                {
                                    hasSpeech = true;
                                    lastSpeechUtc = DateTime.UtcNow;
                                    while (preRoll.Count > 0)
                                    {
                                        byte[] pr = preRoll.Dequeue();
                                        speechStream.Write(pr, 0, pr.Length);
                                    }
                                    speechStream.Write(pcmBuf, 0, recorded);
                                }
                                else
                                {
                                    byte[] copy = new byte[recorded];
                                    Buffer.BlockCopy(pcmBuf, 0, copy, 0, recorded);
                                    preRoll.Enqueue(copy);
                                    while (preRoll.Count > PREROLL_CHUNKS) preRoll.Dequeue();
                                }
                            }

                            // Preserve WHDR_PREPARED when requeuing buffer.
                            hdr.dwBytesRecorded = 0;
                            hdr.dwFlags = hdr.dwFlags & ~WHDR_DONE;
                            Marshal.StructureToPtr(hdr, hdrPtrs[i], false);
                            waveInAddBuffer(hWaveIn, hdrPtrs[i], hdrSize);
                        }
                    }

                    if (hasSpeech && speechStream.Length >= 100)
                    {
                        speechBytes = speechStream.ToArray();
                    }
                }

                // Close waveIn IMMEDIATELY BEFORE running whisper-cli.exe so BT earbuds return to A2DP HD stereo right away.
                CloseWaveInResources(ref hWaveIn, dataPtrs, hdrPtrs, hdrPrepared, ref waveEvent);

                if (CancelRequested || ShuttingDown)
                {
                    if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                    Program.QueuePcVoiceEvent("idle", "", null, source, false);
                    emittedTerminal = true;
                    return;
                }

                if (!hasSpeech || speechBytes == null || speechBytes.Length < 100)
                {
                    if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                    StatusText = "No se detectó voz";
                    Program.QueuePcVoiceEvent("error", "No se detectó voz", null, source, false);
                    emittedTerminal = true;
                    return;
                }

                StatusText = "Transcribiendo...";
                Program.QueuePcVoiceEvent("partial", "Transcribiendo...", null, source, pausedMedia);

                byte[] wavBytes = WrapPcmAsWav(speechBytes);
                VoiceTranscriptionResult tr = TranscribeExternalAudio(wavBytes, source);
                if (tr != null && tr.Ok && !string.IsNullOrEmpty(tr.Text))
                {
                    StatusText = "Último: " + tr.Text;
                    Program.QueuePcVoiceEvent("result", tr.Text, tr.Candidates, source, pausedMedia);
                }
                else
                {
                    if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                    string errMsg = (tr != null && !string.IsNullOrEmpty(tr.Error)) ? tr.Error : "No se detectó voz";
                    StatusText = errMsg;
                    Program.QueuePcVoiceEvent("error", errMsg, null, source, false);
                }
                emittedTerminal = true;
            }
            catch (Exception ex)
            {
                AppLogger.LogError("PcVoiceOnDemand.RunCaptureWorker", ex);
                CloseWaveInResources(ref hWaveIn, dataPtrs, hdrPtrs, hdrPrepared, ref waveEvent);
                if (pausedMedia) { MediaManager.ResumeIfPaused(); pausedMedia = false; }
                if (!emittedTerminal)
                {
                    StatusText = "Error de captura de voz";
                    Program.QueuePcVoiceEvent("error", "Error de captura de voz", null, source, false);
                }
            }
            finally
            {
                CloseWaveInResources(ref hWaveIn, dataPtrs, hdrPtrs, hdrPrepared, ref waveEvent);

                lock (CaptureLock)
                {
                    if (CancelEvent == cancelEv) CancelEvent = null;
                    CancelRequested = false;
                    Capturing = false;
                }
                try { cancelEv.Dispose(); } catch { }

                if (ShuttingDown)
                {
                    lock (VoskLock)
                    {
                        if (VoskModelHandle != IntPtr.Zero && FnModelFree != null)
                        {
                            try { FnModelFree(VoskModelHandle); } catch { }
                            VoskModelHandle = IntPtr.Zero;
                            VoskLoaded = false;
                        }
                    }
                }
            }
        }

        private static void CloseWaveInResources(
            ref IntPtr hWaveIn,
            IntPtr[] dataPtrs,
            IntPtr[] hdrPtrs,
            bool[] hdrPrepared,
            ref AutoResetEvent waveEvent)
        {
            uint hdrSize = (uint)Marshal.SizeOf(typeof(WAVEHDR));
            if (hWaveIn != IntPtr.Zero)
            {
                try { waveInStop(hWaveIn); } catch { }
                try { waveInReset(hWaveIn); } catch { }
                for (int i = 0; i < BUFFER_COUNT; i++)
                {
                    if (hdrPrepared[i] && hdrPtrs[i] != IntPtr.Zero)
                    {
                        try { waveInUnprepareHeader(hWaveIn, hdrPtrs[i], hdrSize); } catch { }
                        hdrPrepared[i] = false;
                    }
                }
                try { waveInClose(hWaveIn); } catch { }
                hWaveIn = IntPtr.Zero;
            }
            MicOpen = false;

            for (int i = 0; i < BUFFER_COUNT; i++)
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
                hdrPrepared[i] = false;
            }

            if (waveEvent != null)
            {
                try { waveEvent.Dispose(); } catch { }
                waveEvent = null;
            }
        }

        private static double ComputePcm16Rms(byte[] buffer, int byteCount)
        {
            int samples = byteCount / 2;
            if (samples <= 0) return 0.0;
            double sumSq = 0.0;
            for (int i = 0; i < samples; i++)
            {
                int idx = i * 2;
                short s = (short)(buffer[idx] | (buffer[idx + 1] << 8));
                double d = (double)s;
                sumSq += d * d;
            }
            return Math.Sqrt(sumSq / (double)samples);
        }

        private static List<string> ParseVoskAlternatives(string json)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrEmpty(json)) return results;

            List<string> alts = JsonMini.ExtractArrayObjects(json, "alternatives");
            for (int i = 0; i < alts.Count; i++)
            {
                string txt = JsonMini.ExtractString(alts[i], "text");
                if (!string.IsNullOrEmpty(txt))
                {
                    string clean = txt.Trim();
                    if (clean.Length > 0 && !ContainsIgnoreCase(results, clean))
                    {
                        results.Add(clean);
                    }
                }
            }

            if (results.Count == 0)
            {
                string single = JsonMini.ExtractString(json, "text");
                if (!string.IsNullOrEmpty(single))
                {
                    string clean = single.Trim();
                    if (clean.Length > 0) results.Add(clean);
                }
            }

            return results;
        }

        private static string BuildPartialPreview(List<List<string>> finalizedSegments, string currentPartial)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < finalizedSegments.Count; i++)
            {
                if (finalizedSegments[i].Count == 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(finalizedSegments[i][0]);
            }
            if (!string.IsNullOrEmpty(currentPartial))
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(currentPartial);
            }
            return ConvertSpanishNumbersToDigits(sb.ToString());
        }

        private static List<string> BuildTopCandidates(List<List<string>> segments, int maxCount)
        {
            List<string> output = new List<string>();
            if (segments == null || segments.Count == 0) return output;

            List<string> combined = new List<string>();
            combined.Add("");
            for (int s = 0; s < segments.Count; s++)
            {
                List<string> segAlts = segments[s];
                if (segAlts == null || segAlts.Count == 0) continue;
                List<string> next = new List<string>();
                for (int c = 0; c < combined.Count && next.Count < 9; c++)
                {
                    for (int a = 0; a < segAlts.Count && next.Count < 9; a++)
                    {
                        string part = segAlts[a];
                        if (string.IsNullOrEmpty(part)) continue;
                        string merged = combined[c].Length > 0 ? (combined[c] + " " + part) : part;
                        if (!ContainsIgnoreCase(next, merged)) next.Add(merged);
                    }
                }
                if (next.Count > 0) combined = next;
            }

            for (int i = 0; i < combined.Count && output.Count < maxCount; i++)
            {
                string converted = ConvertSpanishNumbersToDigits(combined[i]);
                if (!string.IsNullOrEmpty(converted) && !ContainsIgnoreCase(output, converted))
                {
                    output.Add(converted);
                }
            }
            return output;
        }

        private static bool ContainsIgnoreCase(List<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // ==================== SPANISH SPOKEN NUMBERS (0..100 -> DIGITS) ====================
        private static string StripDiacritics(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            string norm = input.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(norm.Length);
            for (int i = 0; i < norm.Length; i++)
            {
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(norm[i]);
                if (cat != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(norm[i]);
                }
            }
            return sb.ToString();
        }

        internal static string ConvertSpanishNumbersToDigits(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string outStr = StripDiacritics(text.Trim().ToLowerInvariant());

            outStr = RxHundred.Replace(outStr, "100");
            outStr = RxCompoundTwenty.Replace(outStr, delegate(Match m)
            {
                string u = m.Groups[1].Value;
                int uv = 0;
                if (!EsUnits.TryGetValue(u, out uv)) return m.Value;
                return (20 + uv).ToString(CultureInfo.InvariantCulture);
            });
            outStr = RxCompoundTen.Replace(outStr, delegate(Match m)
            {
                string t = m.Groups[1].Value;
                string u = m.Groups[2].Value;
                int tv = 0;
                int uv = 0;
                if (!EsTens.TryGetValue(t, out tv) || !EsUnits.TryGetValue(u, out uv)) return m.Value;
                return (tv + uv).ToString(CultureInfo.InvariantCulture);
            });
            outStr = RxTens.Replace(outStr, delegate(Match m)
            {
                int tv = 0;
                if (!EsTens.TryGetValue(m.Groups[1].Value, out tv)) return m.Value;
                return tv.ToString(CultureInfo.InvariantCulture);
            });
            outStr = RxUnits.Replace(outStr, delegate(Match m)
            {
                int uv = 0;
                if (!EsUnits.TryGetValue(m.Groups[1].Value, out uv)) return m.Value;
                return uv.ToString(CultureInfo.InvariantCulture);
            });

            return outStr.Trim();
        }
    }
}
