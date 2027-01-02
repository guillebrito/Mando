using System;
using System.Globalization;
using System.Text;
using System.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;


namespace Mando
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
        private static double EffectivePlaybackRate = 1.0;
        private static double? LastReportedSmtcRate = null;
        private static DateTime RateChangeMinSmtcUtc = DateTime.MinValue;
        private static double RateAnchorPos = -1;
        private static DateTime RateAnchorSmtcUtc = DateTime.MinValue;
        private static DateTime RateAnchorWallUtc = DateTime.MinValue;
        private static double EmpiricalLastObservedRate = 0;
        private static int EmpiricalDisagreeStreak = 0;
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

        private const double MIN_PLAYBACK_RATE = 0.25;
        private const double MAX_PLAYBACK_RATE = 4.0;
        private static readonly double[] StandardPlaybackRates = new double[]
        {
            0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5, 2.75, 3.0, 3.5, 4.0
        };

        private static double ClampPlaybackRate(double rate)
        {
            if (double.IsNaN(rate) || double.IsInfinity(rate) || rate <= 0) return 1.0;
            if (rate < MIN_PLAYBACK_RATE) return MIN_PLAYBACK_RATE;
            if (rate > MAX_PLAYBACK_RATE) return MAX_PLAYBACK_RATE;
            return rate;
        }

        private static double SnapPlaybackRate(double rate)
        {
            rate = ClampPlaybackRate(rate);
            for (int i = 0; i < StandardPlaybackRates.Length; i++)
            {
                double std = StandardPlaybackRates[i];
                if (Math.Abs(rate - std) <= 0.08) return std;
            }
            return Math.Round(rate, 2);
        }

        private static void ResetRateEstimatorLocked()
        {
            RateAnchorPos = -1;
            RateAnchorSmtcUtc = DateTime.MinValue;
            RateAnchorWallUtc = DateTime.MinValue;
            EmpiricalLastObservedRate = 0;
            EmpiricalDisagreeStreak = 0;
        }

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
            if (op.Status == Windows.Foundation.AsyncStatus.Completed)
            {
                try { return op.GetResults(); }
                finally { try { op.Close(); } catch { } }
            }
            if (op.Status != Windows.Foundation.AsyncStatus.Started)
            {
                try { op.Close(); } catch { }
                return default(T);
            }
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
            if (op.Status == Windows.Foundation.AsyncStatus.Completed)
            {
                try { return op.GetResults(); }
                finally { try { op.Close(); } catch { } }
            }
            if (op.Status != Windows.Foundation.AsyncStatus.Started)
            {
                try { op.Close(); } catch { }
                return 0;
            }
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

        private static bool IsOwnSmtcProxySession(GlobalSystemMediaTransportControlsSession s)
        {
            if (s == null) return true;
            try
            {
                string appId = s.SourceAppUserModelId;
                if (!string.IsNullOrEmpty(appId) && appId.IndexOf("mando", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            catch { }
            return false;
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
                if (cur != null && !IsOwnSmtcProxySession(cur)) return cur;
                var sessions = mgr.GetSessions();
                if (sessions != null && sessions.Count > 0)
                {
                    GlobalSystemMediaTransportControlsSession firstValid = null;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        GlobalSystemMediaTransportControlsSession s = sessions[i];
                        if (IsOwnSmtcProxySession(s)) continue;
                        if (firstValid == null) firstValid = s;
                        try
                        {
                            var pb = s.GetPlaybackInfo();
                            if (pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                            {
                                return s;
                            }
                        }
                        catch { }
                    }
                    if (firstValid != null) return firstValid;
                }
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
                        EffectivePlaybackRate = 1.0;
                        LastReportedSmtcRate = null;
                        RateChangeMinSmtcUtc = DateTime.MinValue;
                        ResetRateEstimatorLocked();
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
                double? rawSmtcRate = null;
                if (pb != null)
                {
                    try
                    {
                        double? pbRate = pb.PlaybackRate;
                        if (pbRate.HasValue)
                        {
                            double rv = pbRate.Value;
                            if (!double.IsNaN(rv) && !double.IsInfinity(rv) && rv > 0)
                            {
                                rawSmtcRate = ClampPlaybackRate(rv);
                            }
                        }
                    }
                    catch { }
                }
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

                bool invalidateStats = false;
                lock (LockObj)
                {
                    DateTime nowUtc = DateTime.UtcNow;
                    bool wasPlaying = Playing;
                    bool playStateChanged = (wasPlaying != isPlaying);
                    double prevRate = EffectivePlaybackRate;
                    bool rateChanged = false;

                    double curEst = PositionSec;
                    if (wasPlaying && DurationSec > 0)
                    {
                        double estDt = (nowUtc - LastTimelineUtc).TotalSeconds;
                        if (estDt > 0) curEst += estDt * prevRate;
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
                        RateChangeMinSmtcUtc = DateTime.MinValue;
                        ResetRateEstimatorLocked();
                        LastReportedSmtcRate = rawSmtcRate;
                        double initRate = rawSmtcRate.HasValue ? SnapPlaybackRate(rawSmtcRate.Value) : 1.0;
                        if (Math.Abs(initRate - EffectivePlaybackRate) > 0.01)
                        {
                            EffectivePlaybackRate = initRate;
                            rateChanged = true;
                        }
                        else
                        {
                            EffectivePlaybackRate = initRate;
                        }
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
                            ResetRateEstimatorLocked();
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
                            bool clearedSeekHold = (inSeekHold || SeekHoldUntilUtc != DateTime.MinValue);
                            if (clearedSeekHold)
                            {
                                SeekHoldUntilUtc = DateTime.MinValue;
                                SeekHoldRawPos = -1;
                                SeekHoldSmtcUpdatedUtc = DateTime.MinValue;
                                ResetRateEstimatorLocked();
                            }

                            bool smtcTsAdvanced = hasValidUpdatedAt && (LastSmtcUpdatedUtc == DateTime.MinValue || updatedUtc > LastSmtcUpdatedUtc);
                            bool rawChanged = (LastRawSmtcPos < 0 || Math.Abs(rawPos - LastRawSmtcPos) > 0.25);

                            if (!trackChanged)
                            {
                                bool smtcRateChanged = false;
                                if (rawSmtcRate.HasValue)
                                {
                                    if (!LastReportedSmtcRate.HasValue || Math.Abs(rawSmtcRate.Value - LastReportedSmtcRate.Value) > 0.02)
                                    {
                                        smtcRateChanged = true;
                                    }
                                    LastReportedSmtcRate = rawSmtcRate;
                                }

                                if (smtcRateChanged && rawSmtcRate.HasValue)
                                {
                                    double snappedSmtc = SnapPlaybackRate(rawSmtcRate.Value);
                                    if (Math.Abs(snappedSmtc - EffectivePlaybackRate) > 0.01)
                                    {
                                        EffectivePlaybackRate = snappedSmtc;
                                        rateChanged = true;
                                        if (hasValidUpdatedAt && !smtcTsAdvanced && !rawChanged)
                                        {
                                            RateChangeMinSmtcUtc = updatedUtc;
                                        }
                                        else
                                        {
                                            RateChangeMinSmtcUtc = DateTime.MinValue;
                                        }
                                    }
                                    ResetRateEstimatorLocked();
                                }
                                else if (!isPlaying || playStateChanged)
                                {
                                    ResetRateEstimatorLocked();
                                }
                                else if (!clearedSeekHold)
                                {
                                    bool nearEnd = (durSec > 0 && rawPos >= durSec - 1.0);
                                    if (nearEnd)
                                    {
                                        ResetRateEstimatorLocked();
                                    }
                                    else if (RateAnchorPos < 0 || RateAnchorWallUtc == DateTime.MinValue)
                                    {
                                        RateAnchorPos = rawPos;
                                        RateAnchorSmtcUtc = hasValidUpdatedAt ? updatedUtc : DateTime.MinValue;
                                        RateAnchorWallUtc = sampleUtc;
                                    }
                                    else
                                    {
                                        bool canUseSmtcDelta = (hasValidUpdatedAt && RateAnchorSmtcUtc != DateTime.MinValue && updatedUtc > RateAnchorSmtcUtc);
                                        bool posMoved = (Math.Abs(rawPos - RateAnchorPos) > 0.25);
                                        if (canUseSmtcDelta || posMoved)
                                        {
                                            double dReal = canUseSmtcDelta
                                                ? (updatedUtc - RateAnchorSmtcUtc).TotalSeconds
                                                : (sampleUtc - RateAnchorWallUtc).TotalSeconds;
                                            double dPos = rawPos - RateAnchorPos;

                                            if (dPos < -0.5)
                                            {
                                                // Backward seek detected in player
                                                RateAnchorPos = rawPos;
                                                RateAnchorSmtcUtc = hasValidUpdatedAt ? updatedUtc : DateTime.MinValue;
                                                RateAnchorWallUtc = sampleUtc;
                                                EmpiricalDisagreeStreak = 0;
                                            }
                                            else if (dReal >= 0.8)
                                            {
                                                RateAnchorPos = rawPos;
                                                RateAnchorSmtcUtc = hasValidUpdatedAt ? updatedUtc : DateTime.MinValue;
                                                RateAnchorWallUtc = sampleUtc;

                                                if (dReal > 20.0 || dPos <= 0.05)
                                                {
                                                    EmpiricalDisagreeStreak = 0;
                                                }
                                                else
                                                {
                                                    double obsRate = dPos / dReal;
                                                    if (obsRate < 0.20 || obsRate > 4.5)
                                                    {
                                                        // Likely a manual seek or buffering stall
                                                        EmpiricalDisagreeStreak = 0;
                                                    }
                                                    else
                                                    {
                                                        double agreeTol = Math.Max(0.14, EffectivePlaybackRate * 0.12);
                                                        if (Math.Abs(obsRate - EffectivePlaybackRate) <= agreeTol)
                                                        {
                                                            EmpiricalDisagreeStreak = 0;
                                                            EmpiricalLastObservedRate = obsRate;
                                                        }
                                                        else
                                                        {
                                                            double pairTol = Math.Max(0.22, obsRate * 0.16);
                                                            if (EmpiricalDisagreeStreak > 0 && Math.Abs(obsRate - EmpiricalLastObservedRate) <= pairTol)
                                                            {
                                                                EmpiricalDisagreeStreak++;
                                                                EmpiricalLastObservedRate = 0.5 * EmpiricalLastObservedRate + 0.5 * obsRate;
                                                            }
                                                            else
                                                            {
                                                                EmpiricalDisagreeStreak = 1;
                                                                EmpiricalLastObservedRate = obsRate;
                                                            }

                                                            if (EmpiricalDisagreeStreak >= 2)
                                                            {
                                                                double snappedEmp = SnapPlaybackRate(EmpiricalLastObservedRate);
                                                                if (Math.Abs(snappedEmp - EffectivePlaybackRate) > 0.01)
                                                                {
                                                                    EffectivePlaybackRate = snappedEmp;
                                                                    rateChanged = true;
                                                                    RateChangeMinSmtcUtc = DateTime.MinValue;
                                                                }
                                                                EmpiricalDisagreeStreak = 0;
                                                            }
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }

                            if (hasValidUpdatedAt)
                            {
                                if (RateChangeMinSmtcUtc != DateTime.MinValue && updatedUtc > RateChangeMinSmtcUtc)
                                {
                                    RateChangeMinSmtcUtc = DateTime.MinValue;
                                }

                                if (isPlaying)
                                {
                                    if (!trackChanged && playStateChanged && !smtcTsAdvanced && !rawChanged)
                                    {
                                        // Resumed from pause before browser bumped LastUpdatedTime; avoid jumping forward by pause duration
                                        PositionSec = (curEst > 0 ? curEst : ClampPosition(rawPos, durSec));
                                        LastTimelineUtc = nowUtc;
                                    }
                                    else if (!trackChanged && RateChangeMinSmtcUtc != DateTime.MinValue && updatedUtc <= RateChangeMinSmtcUtc && !rawChanged)
                                    {
                                        // PlaybackRate changed before browser flushed a fresh LastUpdatedTime; advance smoothly from curEst at new rate
                                        PositionSec = curEst;
                                        LastTimelineUtc = nowUtc;
                                    }
                                    else
                                    {
                                        double livePos = rawPos;
                                        if (durSec > 0)
                                        {
                                            double elapsed = (nowUtc - updatedUtc).TotalSeconds;
                                            if (elapsed > 0) livePos += elapsed * EffectivePlaybackRate;
                                        }
                                        livePos = ClampPosition(livePos, durSec);

                                        double jitterTol = Math.Max(1.0, 1.0 * EffectivePlaybackRate);
                                        if (!trackChanged && !playStateChanged && !rateChanged && LastRawSmtcPos >= 0 && livePos < curEst && (curEst - livePos) < jitterTol)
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
                                    if (playStateChanged || (rateChanged && !rawChanged))
                                    {
                                        PositionSec = rawChanged ? ClampPosition(rawPos, durSec) : curEst;
                                        LastTimelineUtc = nowUtc;
                                    }
                                    else if (rawChanged)
                                    {
                                        double clampedRaw = ClampPosition(rawPos, durSec);
                                        double jitterTol = Math.Max(0.8, 0.8 * EffectivePlaybackRate);
                                        if (!rateChanged && clampedRaw < curEst && (curEst - clampedRaw) < jitterTol)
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

                    if (trackChanged || playStateChanged || rateChanged)
                    {
                        invalidateStats = true;
                    }
                }
                if (invalidateStats)
                {
                    Program.InvalidateStatsCache();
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

        public static bool SendMediaCommand(string cmd)
        {
            return Control(cmd);
        }

        public static bool PauseIfPlaying()
        {
            try
            {
                GlobalSystemMediaTransportControlsSession session = PickSession();
                if (session == null) return false;
                var pb = session.GetPlaybackInfo();
                if (pb == null || pb.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    return false;
                }
                bool ok = AwaitOp(session.TryPauseAsync());
                if (!ok)
                {
                    ok = AwaitOp(session.TryTogglePlayPauseAsync());
                }
                if (ok)
                {
                    lock (LockObj)
                    {
                        DateTime nowUtc = DateTime.UtcNow;
                        if (Playing && DurationSec > 0)
                        {
                            double dt = (nowUtc - LastTimelineUtc).TotalSeconds;
                            if (dt > 0) PositionSec = ClampPosition(PositionSec + dt * EffectivePlaybackRate, DurationSec);
                        }
                        Playing = false;
                        LastTimelineUtc = nowUtc;
                    }
                    Program.InvalidateStatsCache();
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool ResumeIfPaused()
        {
            try
            {
                GlobalSystemMediaTransportControlsSession session = PickSession();
                if (session == null) return false;
                var pb = session.GetPlaybackInfo();
                if (pb == null || pb.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                {
                    return false;
                }
                bool ok = AwaitOp(session.TryPlayAsync());
                if (!ok)
                {
                    ok = AwaitOp(session.TryTogglePlayPauseAsync());
                }
                if (ok)
                {
                    lock (LockObj)
                    {
                        Playing = true;
                        LastTimelineUtc = DateTime.UtcNow;
                    }
                    Program.InvalidateStatsCache();
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool Control(string cmd)
        {
            try
            {
                GlobalSystemMediaTransportControlsSession session = PickSession();
                if (session == null) return false;
                if (cmd == "playpause") return AwaitOp(session.TryTogglePlayPauseAsync());
                if (cmd == "pause") return AwaitOp(session.TryPauseAsync());
                if (cmd == "play") return AwaitOp(session.TryPlayAsync());
                if (cmd == "next") return AwaitOp(session.TrySkipNextAsync());
                if (cmd == "prev") return AwaitOp(session.TrySkipPreviousAsync());
            }
            catch { }
            return false;
        }

        public static bool SeekBy(double deltaSec)
        {
            return SeekInternal(true, deltaSec);
        }

        public static bool SeekTo(double posSec)
        {
            return SeekInternal(false, posSec);
        }

        private static bool SeekInternal(bool isRelative, double value)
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
                double target;
                if (isRelative)
                {
                    double cur = preRawPos >= 0 ? preRawPos : 0;
                    lock (LockObj)
                    {
                        if (HasSession && DurationSec > 0)
                        {
                            double est = PositionSec;
                            if (Playing)
                            {
                                double dt = (DateTime.UtcNow - LastTimelineUtc).TotalSeconds;
                                if (dt > 0) est += dt * EffectivePlaybackRate;
                            }
                            if (est >= 0) cur = est;
                            if (end <= 0) end = DurationSec;
                        }
                    }
                    target = cur + value;
                }
                else
                {
                    lock (LockObj)
                    {
                        if (end <= 0 && DurationSec > 0) end = DurationSec;
                    }
                    target = value;
                }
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
                        ResetRateEstimatorLocked();
                    }
                    Program.InvalidateStatsCache();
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
                double rate = ClampPlaybackRate(EffectivePlaybackRate);
                double pos = PositionSec;
                if (Playing && dur > 0)
                {
                    double dt = (DateTime.UtcNow - LastTimelineUtc).TotalSeconds;
                    if (dt > 0) pos += dt * rate;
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
                sb.Append("\"playbackRate\":").Append(rate.ToString("0.##", CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"hasCover\":").Append((CoverBytes != null && CoverBytes.Length > 0) ? "true" : "false").Append(",");
                sb.Append("\"coverVersion\":").Append(CoverVersion);
                sb.Append("}");
                return sb.ToString();
            }
        }
    }
}
