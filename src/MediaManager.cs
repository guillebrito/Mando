using System;
using System.Globalization;
using System.Text;
using System.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;


namespace PCMonitor
{
    // ==================== WINDOWS SMTC MEDIA MANAGER ====================
    static class MediaManager
    {
        private static readonly object LockObj = new object();
        private static readonly object ManagerLock = new object();
        private static GlobalSystemMediaTransportControlsSessionManager Manager;
        private static string Title = "";
        private static string Artist = "";
        private static string SourceName = "";
        private static bool Playing = false;
        private static bool HasSession = false;
        private static double PositionSec = 0;
        private static double DurationSec = 0;
        private static DateTime LastTimelineUtc = DateTime.UtcNow;
        private static double LastRawSmtcPos = -1;
        private static DateTime LastSmtcUpdatedUtc = DateTime.MinValue;
        private static DateTime SeekHoldUntilUtc = DateTime.MinValue;
        private static double SeekHoldRawPos = -1;
        private static DateTime SeekHoldSmtcUpdatedUtc = DateTime.MinValue;
        private static string LastTrackKey = "";
        private static int CoverVersion = 0;
        private static byte[] CoverBytes = null;
        private static string CoverMime = "image/jpeg";

        private static bool TryGetValidUpdatedUtc(GlobalSystemMediaTransportControlsSessionTimelineProperties tl, DateTime nowUtc, out DateTime updatedUtc)
        {
            updatedUtc = DateTime.MinValue;
            if (tl == null) return false;
            try
            {
                DateTimeOffset dto = tl.LastUpdatedTime;
                if (dto.Year > 2000)
                {
                    DateTime utc = dto.UtcDateTime;
                    double ageSec = (nowUtc - utc).TotalSeconds;
                    if (ageSec >= -5.0 && ageSec <= 86400.0)
                    {
                        updatedUtc = utc;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static double ClampPosition(double pos, double dur)
        {
            if (double.IsNaN(pos) || double.IsInfinity(pos) || pos < 0) pos = 0;
            if (dur > 0 && pos > dur) pos = dur;
            return pos;
        }

        private static T AwaitOp<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            if (op == null) return default(T);
            object sync = new object();
            bool done = false;
            bool disposed = false;
            ManualResetEvent ev = new ManualResetEvent(false);
            op.Completed = delegate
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
                    signaled = done || op.Status != Windows.Foundation.AsyncStatus.Started;
                }
                if (!signaled)
                {
                    signaled = ev.WaitOne(2000);
                }
                if (!signaled && op.Status == Windows.Foundation.AsyncStatus.Started)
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
                if (op.Status == Windows.Foundation.AsyncStatus.Completed) return op.GetResults();
                return default(T);
            }
            finally
            {
                try { if (op.Status != Windows.Foundation.AsyncStatus.Started) op.Close(); } catch { }
            }
        }

        private static uint AwaitLoad(DataReaderLoadOperation op)
        {
            if (op == null) return 0;
            object sync = new object();
            bool done = false;
            bool disposed = false;
            ManualResetEvent ev = new ManualResetEvent(false);
            op.Completed = delegate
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
                    signaled = done || op.Status != Windows.Foundation.AsyncStatus.Started;
                }
                if (!signaled)
                {
                    signaled = ev.WaitOne(2000);
                }
                if (!signaled && op.Status == Windows.Foundation.AsyncStatus.Started)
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
                if (op.Status == Windows.Foundation.AsyncStatus.Completed) return op.GetResults();
                return 0;
            }
            finally
            {
                try { if (op.Status != Windows.Foundation.AsyncStatus.Started) op.Close(); } catch { }
            }
        }

        public static void Init()
        {
            lock (ManagerLock)
            {
                if (Manager != null) return;
                try
                {
                    Manager = AwaitOp(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                }
                catch { }
            }
        }

        private static GlobalSystemMediaTransportControlsSession PickSession()
        {
            GlobalSystemMediaTransportControlsSessionManager mgr;
            lock (ManagerLock)
            {
                if (Manager == null)
                {
                    try
                    {
                        Manager = AwaitOp(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                    }
                    catch { }
                }
                mgr = Manager;
            }
            if (mgr == null) return null;
            try
            {
                GlobalSystemMediaTransportControlsSession cur = mgr.GetCurrentSession();
                if (cur != null) return cur;
                var sessions = mgr.GetSessions();
                if (sessions != null && sessions.Count > 0) return sessions[0];
            }
            catch
            {
                lock (ManagerLock)
                {
                    if (Manager == mgr) Manager = null;
                }
            }
            return null;
        }

        private static string FriendlySource(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return "REPRODUCTOR";
            string low = appId.ToLowerInvariant();
            if (low.Contains("youtube") || low.Contains("music.youtube") || low.Contains("cinhimbnkkaeohfgghhklpknlkffjgod")) return "YOUTUBE MUSIC";
            if (low.Contains("spotify")) return "SPOTIFY";
            if (low.Contains("chrome")) return "CHROME / YT MUSIC";
            if (low.Contains("msedge") || low.Contains("edge")) return "EDGE / YT MUSIC";
            if (low.Contains("firefox")) return "FIREFOX";
            if (low.Contains("vlc")) return "VLC";
            return "MEDIA";
        }

        public static void Refresh()
        {
            try
            {
                GlobalSystemMediaTransportControlsSession session = PickSession();
                if (session == null)
                {
                    lock (LockObj)
                    {
                        HasSession = false;
                        Playing = false;
                        LastRawSmtcPos = -1;
                        LastSmtcUpdatedUtc = DateTime.MinValue;
                        SeekHoldUntilUtc = DateTime.MinValue;
                        SeekHoldRawPos = -1;
                        SeekHoldSmtcUpdatedUtc = DateTime.MinValue;
                    }
                    return;
                }

                var pb = session.GetPlaybackInfo();
                bool isPlaying = (pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
                string src = FriendlySource(session.SourceAppUserModelId);

                var props = AwaitOp(session.TryGetMediaPropertiesAsync());
                if (props == null) return;
                string title = props.Title != null ? props.Title.Trim() : "";
                string artist = props.Artist != null ? props.Artist.Trim() : "";

                var tl = session.GetTimelineProperties();
                DateTime sampleUtc = DateTime.UtcNow;
                double rawPos = 0, durSec = 0;
                DateTime updatedUtc = DateTime.MinValue;
                bool hasValidUpdatedAt = false;
                if (tl != null)
                {
                    rawPos = tl.Position.TotalSeconds;
                    durSec = tl.EndTime.TotalSeconds;
                    if (double.IsNaN(durSec) || double.IsInfinity(durSec) || durSec < 0) durSec = 0;
                    if (double.IsNaN(rawPos) || double.IsInfinity(rawPos) || rawPos < 0) rawPos = 0;
                    hasValidUpdatedAt = TryGetValidUpdatedUtc(tl, sampleUtc, out updatedUtc);
                }

                string trackKey = title + "|" + artist;
                string prevTrackKey;
                lock (LockObj) { prevTrackKey = LastTrackKey; }
                bool trackChanged = (trackKey != prevTrackKey);
                byte[] newCover = null;
                string newMime = "image/jpeg";

                if (trackChanged && props != null && props.Thumbnail != null)
                {
                    try
                    {
                        using (IRandomAccessStreamWithContentType thumbStream = AwaitOp(props.Thumbnail.OpenReadAsync()))
                        {
                            if (thumbStream != null && thumbStream.Size > 0 && thumbStream.Size < 5000000)
                            {
                                if (!string.IsNullOrEmpty(thumbStream.ContentType)) newMime = thumbStream.ContentType;
                                uint sz = (uint)thumbStream.Size;
                                using (DataReader reader = new DataReader(thumbStream.GetInputStreamAt(0)))
                                {
                                    uint loaded = AwaitLoad(reader.LoadAsync(sz));
                                    if (loaded > 0)
                                    {
                                        byte[] bytes = new byte[loaded];
                                        reader.ReadBytes(bytes);
                                        newCover = bytes;
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }

                lock (LockObj)
                {
                    DateTime nowUtc = DateTime.UtcNow;
                    bool wasPlaying = Playing;
                    bool playStateChanged = (wasPlaying != isPlaying);

                    double curEst = PositionSec;
                    if (wasPlaying && DurationSec > 0)
                    {
                        double estDt = (nowUtc - LastTimelineUtc).TotalSeconds;
                        if (estDt > 0) curEst += estDt;
                    }
                    curEst = ClampPosition(curEst, durSec > 0 ? durSec : DurationSec);

                    HasSession = !string.IsNullOrEmpty(title);
                    Title = title;
                    Artist = artist;
                    SourceName = src;
                    Playing = isPlaying;
                    DurationSec = durSec;

                    if (trackChanged)
                    {
                        LastTrackKey = trackKey;
                        CoverBytes = newCover;
                        CoverMime = newMime;
                        CoverVersion++;
                        SeekHoldUntilUtc = DateTime.MinValue;
                        SeekHoldRawPos = -1;
                        SeekHoldSmtcUpdatedUtc = DateTime.MinValue;
                        LastRawSmtcPos = -1;
                        LastSmtcUpdatedUtc = DateTime.MinValue;
                    }

                    if (tl != null)
                    {
                        bool inSeekHold = (!trackChanged && nowUtc < SeekHoldUntilUtc);
                        bool smtcStaleAfterSeek = false;
                        if (inSeekHold)
                        {
                            bool rawUnchanged = (SeekHoldRawPos >= 0 && Math.Abs(rawPos - SeekHoldRawPos) <= 0.35);
                            bool tsUnchanged = (!hasValidUpdatedAt || SeekHoldSmtcUpdatedUtc == DateTime.MinValue || updatedUtc <= SeekHoldSmtcUpdatedUtc);
                            if (rawUnchanged && tsUnchanged)
                            {
                                smtcStaleAfterSeek = true;
                            }
                            else if (SeekHoldRawPos < 0 && tsUnchanged && Math.Abs(rawPos - curEst) > 1.5)
                            {
                                smtcStaleAfterSeek = true;
                            }
                        }

                        if (smtcStaleAfterSeek)
                        {
                            if (playStateChanged)
                            {
                                PositionSec = curEst;
                                LastTimelineUtc = nowUtc;
                            }
                            else if (durSec > 0 && PositionSec > durSec)
                            {
                                PositionSec = durSec;
                            }
                        }
                        else
                        {
                            if (inSeekHold || SeekHoldUntilUtc != DateTime.MinValue)
                            {
                                SeekHoldUntilUtc = DateTime.MinValue;
                                SeekHoldRawPos = -1;
                                SeekHoldSmtcUpdatedUtc = DateTime.MinValue;
                            }

                            if (hasValidUpdatedAt)
                            {
                                bool smtcTsAdvanced = (LastSmtcUpdatedUtc == DateTime.MinValue || updatedUtc > LastSmtcUpdatedUtc);
                                bool rawChanged = (LastRawSmtcPos < 0 || Math.Abs(rawPos - LastRawSmtcPos) > 0.25);

                                if (isPlaying)
                                {
                                    if (!trackChanged && playStateChanged && !smtcTsAdvanced && !rawChanged)
                                    {
                                        // Resumed from pause before browser bumped LastUpdatedTime; avoid jumping forward by pause duration
                                        PositionSec = (curEst > 0 ? curEst : ClampPosition(rawPos, durSec));
                                        LastTimelineUtc = nowUtc;
                                    }
                                    else
                                    {
                                        double livePos = rawPos;
                                        if (durSec > 0)
                                        {
                                            double elapsed = (nowUtc - updatedUtc).TotalSeconds;
                                            if (elapsed > 0) livePos += elapsed;
                                        }
                                        livePos = ClampPosition(livePos, durSec);

                                        if (!trackChanged && !playStateChanged && LastRawSmtcPos >= 0 && livePos < curEst && (curEst - livePos) < 1.0)
                                        {
                                            // Avoid minor spurious backward jitter while actively playing
                                            PositionSec = curEst;
                                            LastTimelineUtc = nowUtc;
                                        }
                                        else
                                        {
                                            PositionSec = livePos;
                                            LastTimelineUtc = nowUtc;
                                        }
                                    }
                                }
                                else
                                {
                                    if (!trackChanged && playStateChanged && !smtcTsAdvanced && !rawChanged)
                                    {
                                        // Just paused before browser flushed final SMTC position
                                        PositionSec = curEst;
                                        LastTimelineUtc = nowUtc;
                                    }
                                    else if (trackChanged || smtcTsAdvanced || rawChanged || PositionSec <= 0)
                                    {
                                        PositionSec = ClampPosition(rawPos, durSec);
                                        LastTimelineUtc = nowUtc;
                                    }
                                }

                                LastRawSmtcPos = rawPos;
                                LastSmtcUpdatedUtc = updatedUtc;
                            }
                            else
                            {
                                // Browser did not supply a valid LastUpdatedTime: only re-anchor when rawPos actually moves
                                bool rawChanged = (LastRawSmtcPos < 0 || Math.Abs(rawPos - LastRawSmtcPos) > 0.25);
                                if (trackChanged)
                                {
                                    PositionSec = ClampPosition(rawPos, durSec);
                                    LastTimelineUtc = nowUtc;
                                }
                                else if (!isPlaying)
                                {
                                    if (playStateChanged && !rawChanged)
                                    {
                                        PositionSec = curEst;
                                        LastTimelineUtc = nowUtc;
                                    }
                                    else if (rawChanged)
                                    {
                                        PositionSec = ClampPosition(rawPos, durSec);
                                        LastTimelineUtc = nowUtc;
                                    }
                                }
                                else
                                {
                                    if (playStateChanged)
                                    {
                                        PositionSec = rawChanged ? ClampPosition(rawPos, durSec) : curEst;
                                        LastTimelineUtc = nowUtc;
                                    }
                                    else if (rawChanged)
                                    {
                                        double clampedRaw = ClampPosition(rawPos, durSec);
                                        if (clampedRaw < curEst && (curEst - clampedRaw) < 0.8)
                                        {
                                            PositionSec = curEst;
                                        }
                                        else
                                        {
                                            PositionSec = clampedRaw;
                                        }
                                        LastTimelineUtc = nowUtc;
                                    }
                                    // Else: rawPos is unchanged stale SMTC value -> keep local UTC stopwatch running smoothly
                                }

                                LastRawSmtcPos = rawPos;
                                LastSmtcUpdatedUtc = DateTime.MinValue;
                            }
                        }
                    }
                    else if (trackChanged)
                    {
                        PositionSec = 0;
                        LastTimelineUtc = nowUtc;
                    }
                }
            }
            catch { }
        }

        public static bool IsPlaying()
        {
            lock (LockObj)
            {
                if (!HasSession) return true;
                return Playing;
            }
        }

        public static bool Control(string cmd)
        {
            try
            {
                GlobalSystemMediaTransportControlsSession session = PickSession();
                if (session == null) return false;
                if (cmd == "playpause") return AwaitOp(session.TryTogglePlayPauseAsync());
                if (cmd == "next") return AwaitOp(session.TrySkipNextAsync());
                if (cmd == "prev") return AwaitOp(session.TrySkipPreviousAsync());
            }
            catch { }
            return false;
        }

        public static bool SeekBy(double deltaSec)
        {
            try
            {
                GlobalSystemMediaTransportControlsSession session = PickSession();
                if (session == null) return false;
                GlobalSystemMediaTransportControlsSessionTimelineProperties tl = session.GetTimelineProperties();
                DateTime nowBefore = DateTime.UtcNow;
                double preRawPos = tl != null ? tl.Position.TotalSeconds : -1;
                DateTime preUpdatedUtc = DateTime.MinValue;
                TryGetValidUpdatedUtc(tl, nowBefore, out preUpdatedUtc);
                double cur = preRawPos >= 0 ? preRawPos : 0;
                double end = tl != null ? tl.EndTime.TotalSeconds : 0;
                lock (LockObj)
                {
                    if (HasSession && DurationSec > 0)
                    {
                        double est = PositionSec;
                        if (Playing)
                        {
                            double dt = (DateTime.UtcNow - LastTimelineUtc).TotalSeconds;
                            if (dt > 0) est += dt;
                        }
                        if (est >= 0) cur = est;
                        if (end <= 0) end = DurationSec;
                    }
                }
                double target = cur + deltaSec;
                if (target < 0) target = 0;
                if (end > 0 && target > end) target = end;
                long ticks = (long)(target * 10000000.0);
                bool ok = AwaitOp(session.TryChangePlaybackPositionAsync(ticks));
                if (ok)
                {
                    lock (LockObj)
                    {
                        DateTime nowUtc = DateTime.UtcNow;
                        PositionSec = target;
                        LastTimelineUtc = nowUtc;
                        SeekHoldUntilUtc = nowUtc.AddSeconds(1.8);
                        SeekHoldRawPos = preRawPos;
                        SeekHoldSmtcUpdatedUtc = preUpdatedUtc;
                    }
                }
                return ok;
            }
            catch { }
            return false;
        }

        public static bool SeekTo(double posSec)
        {
            try
            {
                GlobalSystemMediaTransportControlsSession session = PickSession();
                if (session == null) return false;
                GlobalSystemMediaTransportControlsSessionTimelineProperties tl = session.GetTimelineProperties();
                DateTime nowBefore = DateTime.UtcNow;
                double preRawPos = tl != null ? tl.Position.TotalSeconds : -1;
                DateTime preUpdatedUtc = DateTime.MinValue;
                TryGetValidUpdatedUtc(tl, nowBefore, out preUpdatedUtc);
                double end = tl != null ? tl.EndTime.TotalSeconds : 0;
                lock (LockObj)
                {
                    if (end <= 0 && DurationSec > 0) end = DurationSec;
                }
                double target = posSec;
                if (target < 0) target = 0;
                if (end > 0 && target > end) target = end;
                long ticks = (long)(target * 10000000.0);
                bool ok = AwaitOp(session.TryChangePlaybackPositionAsync(ticks));
                if (ok)
                {
                    lock (LockObj)
                    {
                        DateTime nowUtc = DateTime.UtcNow;
                        PositionSec = target;
                        LastTimelineUtc = nowUtc;
                        SeekHoldUntilUtc = nowUtc.AddSeconds(1.8);
                        SeekHoldRawPos = preRawPos;
                        SeekHoldSmtcUpdatedUtc = preUpdatedUtc;
                    }
                }
                return ok;
            }
            catch { }
            return false;
        }

        public static byte[] GetCoverBytes(out string mime)
        {
            lock (LockObj)
            {
                mime = CoverMime;
                return CoverBytes;
            }
        }

        public static string BuildJson()
        {
            lock (LockObj)
            {
                double dur = DurationSec;
                if (double.IsNaN(dur) || double.IsInfinity(dur) || dur < 0) dur = 0;
                double pos = PositionSec;
                if (Playing && dur > 0)
                {
                    double dt = (DateTime.UtcNow - LastTimelineUtc).TotalSeconds;
                    if (dt > 0) pos += dt;
                }
                pos = ClampPosition(pos, dur);
                double durRounded = Math.Round(dur, 1);

                StringBuilder sb = new StringBuilder();
                sb.Append("{");
                sb.Append("\"active\":").Append(HasSession ? "true" : "false").Append(",");
                sb.Append("\"playing\":").Append(Playing ? "true" : "false").Append(",");
                sb.Append("\"title\":\"").Append(Program.Esc(Title)).Append("\",");
                sb.Append("\"artist\":\"").Append(Program.Esc(Artist)).Append("\",");
                sb.Append("\"source\":\"").Append(Program.Esc(SourceName)).Append("\",");
                sb.Append("\"position\":").Append(pos.ToString("F2", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"duration\":").Append(durRounded.ToString("0.#", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"hasCover\":").Append((CoverBytes != null && CoverBytes.Length > 0) ? "true" : "false").Append(",");
                sb.Append("\"coverVersion\":").Append(CoverVersion);
                sb.Append("}");
                return sb.ToString();
            }
        }
    }
}
