using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PCMonitor
{
    static class AntigravityMonitor
    {
        private const int CacheTtlMs = 300;
        private const int ScanWindowMinutes = 5;
        private const int TailBytes = 16384;
        private const int MaxBees = 8;

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, TranscriptCacheEntry> TranscriptCache = new Dictionary<string, TranscriptCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, AnnotationFileCacheEntry> AnnotationFileCache = new Dictionary<string, AnnotationFileCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, SwarmMembersFileCacheEntry> SwarmMembersFileCache = new Dictionary<string, SwarmMembersFileCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static string CachedLiveJson = "";
        private static DateTime CachedLiveUtc = DateTime.MinValue;
        private static DateTime LastCachePruneUtc = DateTime.MinValue;
        private static string RemoteDemoMode = "";
        private static LiveSummary LastLiveSummary = CreateEmptyLiveSummary();
        private static DateTime LastLiveSummaryUtc = DateTime.MinValue;

        public class LiveSummary
        {
            public bool Active;
            public string Mode;
            public string Project;
            public int Count;
            public string TokensLabel;
            public bool QuotaLow;
            public int QuotaPct;
            public string QuotaResetsLocal;
            public string RemoteDemoMode;
        }

        private static LiveSummary CreateEmptyLiveSummary()
        {
            LiveSummary s = new LiveSummary();
            s.Active = false;
            s.Mode = "idle";
            s.Project = "";
            s.Count = 0;
            s.TokensLabel = "0";
            s.QuotaLow = false;
            s.QuotaPct = 100;
            s.QuotaResetsLocal = "";
            s.RemoteDemoMode = "";
            return s;
        }

        private static LiveSummary CloneLiveSummary(LiveSummary src, string remoteDemoMode)
        {
            LiveSummary copy = CreateEmptyLiveSummary();
            if (src != null)
            {
                copy.Active = src.Active;
                copy.Mode = src.Mode ?? "idle";
                copy.Project = src.Project ?? "";
                copy.Count = src.Count;
                copy.TokensLabel = src.TokensLabel ?? "0";
                copy.QuotaLow = src.QuotaLow;
                copy.QuotaPct = src.QuotaPct;
                copy.QuotaResetsLocal = src.QuotaResetsLocal ?? "";
            }
            copy.RemoteDemoMode = remoteDemoMode ?? "";
            return copy;
        }

        private static string NormalizeDemoMode(string mode)
        {
            string dm = (mode ?? "").Trim().ToLowerInvariant();
            if (dm == "queen" || dm == "swarm" || dm == "states" || dm == "flowers") return dm;
            return "";
        }

        private static string GetQueenDisplayName()
        {
            return AppConfig.NormalizeQueenName(AppConfig.AntigravityQueenName);
        }

        public static void SetRemoteDemoMode(string mode)
        {
            lock (CacheLock)
            {
                RemoteDemoMode = NormalizeDemoMode(mode);
                CachedLiveJson = "";
                CachedLiveUtc = DateTime.MinValue;
            }
        }

        public static string GetRemoteDemoMode()
        {
            lock (CacheLock)
            {
                return RemoteDemoMode;
            }
        }

        public static LiveSummary GetLiveSummary()
        {
            try
            {
                lock (CacheLock)
                {
                    DateTime now = DateTime.UtcNow;
                    if (!AppConfig.AntigravityBeesEnabled)
                    {
                        LastLiveSummary = CreateEmptyLiveSummary();
                        LastLiveSummaryUtc = now;
                    }
                    else if (LastLiveSummaryUtc == DateTime.MinValue || (now - LastLiveSummaryUtc).TotalMilliseconds >= 1500)
                    {
                        string fresh;
                        try
                        {
                            fresh = ScanLiveAgentsJson();
                        }
                        catch
                        {
                            fresh = BuildIdleJson(true);
                        }
                        CachedLiveJson = fresh;
                        CachedLiveUtc = now;
                    }
                    return CloneLiveSummary(LastLiveSummary, RemoteDemoMode);
                }
            }
            catch
            {
                return CreateEmptyLiveSummary();
            }
        }

        private const int TokenReadChunkBytes = 65536;
        private const int CachePruneIntervalSeconds = 60;
        private const int CacheEntryMaxAgeMinutes = 30;

        private class AnnotationFileCacheEntry
        {
            public DateTime LastWriteUtc = DateTime.MinValue;
            public long Length = -1;
            public string Title = "";
            public List<string> SideQuestionIds = new List<string>();
        }

        private class SwarmMembersFileCacheEntry
        {
            public DateTime LastWriteUtc = DateTime.MinValue;
            public long Length = -1;
            public string Title = "";
            public List<SwarmMemberEntry> Members = new List<SwarmMemberEntry>();
        }

        private class TranscriptCacheEntry
        {
            public long LastOffset = 0;
            public long InputTokens = 0;
            public long CacheReadTokens = 0;
            public long OutputTokens = 0;
            public long LastStepInput = 0;
            public long LastStepCacheRead = 0;
            public long LastStepOutput = 0;
            public int PlannerSteps = 0;
            public long RoundInputTokens = 0;
            public long RoundOutputTokens = 0;
            public long RoundCacheReadTokens = 0;
            public int RoundSteps = 0;
            public DateTime RoundStartedUtc = DateTime.MinValue;
            public DateTime LastStepUtc = DateTime.MinValue;
            public bool HasQuota = false;
            public int QuotaPct = 100;
            public string QuotaModel = "";
            public string QuotaResetsAt = "";
            public DateTime QuotaResetsAtUtc = DateTime.MinValue;
            public DateTime QuotaSeenUtc = DateTime.MinValue;
            public DateTime LastTouchedUtc = DateTime.MinValue;
        }

        private class TokenSummary
        {
            public long Input = 0;
            public long Output = 0;
            public long Cache = 0;
            public long Total { get { return Input + Output + Cache; } }
            public long Context = 0;
            public long RoundInput = 0;
            public long RoundOutput = 0;
            public long RoundCache = 0;
            public long RoundTotal { get { return RoundInput + RoundOutput; } }
            public int Steps = 0;
            public int RoundSteps = 0;
            public int RoundElapsedSec = 0;
            public int CacheHitPct
            {
                get
                {
                    long denom = Cache + Input;
                    return denom > 0 ? (int)Math.Round(100.0 * Cache / denom) : 0;
                }
            }
        }

        private class QuotaSummary
        {
            public bool Low = false;
            public int Pct = 100;
            public string Model = "";
            public string ResetsAt = "";
            public string ResetsLocal = "";
        }

        private class AgentInfo
        {
            public string Id = "";
            public string Name = "";
            public string RawName = "";
            public string Role = "worker";
            public string Action = "thinking";
            public string Label = "Pensando...";
            public string Model = "Gemini";
            public DateTime LastActivityUtc = DateTime.MinValue;
            public bool IsPrimary = false;
            public string GroupId = "";
            public string GroupTitle = "";
            public string Project = "";
            public bool IsSwarm = false;
            public bool IsAutomation = false;
            public bool IsSideQuestion = false;
        }

        private class SwarmMemberEntry
        {
            public string Name = "";
            public string ConversationId = "";
            public string Role = "worker";
            public string Phase = "";
            public string WakeMode = "";
            public bool Killed = false;
            public string Model = "";
        }

        private class TranscriptState
        {
            public bool Exists = false;
            public bool IsActive = false;
            public bool WaitingOnSwarm = false;
            public bool HasRunningBgTask = false;
            public string Action = "thinking";
            public string Label = "Pensando...";
            public string Model = "";
            public string Project = "";
            public DateTime LastWriteUtc = DateTime.MinValue;
            public string LastLineType = "";
            public bool LastPlannerHasContentNoTools = false;
            public bool HasAnyToolCall = false;
            public bool HasError = false;
            public string ErrorLabel = "";
        }

        public static void InvalidateCache()
        {
            lock (CacheLock)
            {
                CachedLiveJson = "";
                CachedLiveUtc = DateTime.MinValue;
                LastLiveSummaryUtc = DateTime.MinValue;
            }
        }

        public static string GetAgentsJson(string demoMode)
        {
            string dm = NormalizeDemoMode(demoMode);
            if (string.IsNullOrEmpty(dm))
            {
                string remote = GetRemoteDemoMode();
                if (!string.IsNullOrEmpty(remote)) dm = remote;
            }
            if (dm == "queen")
            {
                return BuildDemoQueenJson();
            }
            if (dm == "swarm")
            {
                return BuildDemoSwarmJson();
            }
            if (dm == "states")
            {
                return BuildDemoStatesJson();
            }
            if (dm == "flowers")
            {
                return BuildDemoFlowersJson();
            }
            if (!AppConfig.AntigravityBeesEnabled)
            {
                lock (CacheLock)
                {
                    return BuildIdleJson(true);
                }
            }

            lock (CacheLock)
            {
                DateTime now = DateTime.UtcNow;
                if (CachedLiveJson.Length > 0 && (now - CachedLiveUtc).TotalMilliseconds < CacheTtlMs)
                {
                    return CachedLiveJson;
                }

                string fresh;
                try
                {
                    fresh = ScanLiveAgentsJson();
                }
                catch
                {
                    fresh = BuildIdleJson(true);
                }
                CachedLiveJson = fresh;
                CachedLiveUtc = now;
                return fresh;
            }
        }

        private static string BuildConfigJson()
        {
            string queen = GetQueenDisplayName();
            string speed = AppConfig.NormalizeFlightSpeed(AppConfig.AntigravityFlightSpeed);
            int quotaPct = AppConfig.ClampQuotaAlertPct(AppConfig.AntigravityQuotaAlertPct);
            int maxInactive = AppConfig.ClampMaxInactiveFlowers(AppConfig.AntigravityMaxInactiveFlowers);
            return "\"config\":{\"enabled\":" + (AppConfig.AntigravityBeesEnabled ? "true" : "false") +
                   ",\"queenName\":\"" + Program.Esc(queen) + "\"" +
                   ",\"showTokens\":" + (AppConfig.AntigravityShowTokens ? "true" : "false") +
                   ",\"quotaAlertEnabled\":" + (AppConfig.AntigravityQuotaAlertEnabled ? "true" : "false") +
                   ",\"quotaAlertPct\":" + quotaPct.ToString(CultureInfo.InvariantCulture) +
                   ",\"maxInactiveFlowers\":" + maxInactive.ToString(CultureInfo.InvariantCulture) +
                   ",\"flightSpeed\":\"" + Program.Esc(speed) + "\"" +
                   ",\"showTaskLabels\":" + (AppConfig.AntigravityShowTaskLabels ? "true" : "false") + "}";
        }

        private static string BuildIdleJson(bool updateSummary)
        {
            return BuildIdleJson(updateSummary, false);
        }

        private static string BuildIdleJson(bool updateSummary, bool keepHiveOpen)
        {
            if (updateSummary)
            {
                LastLiveSummary = CreateEmptyLiveSummary();
                LastLiveSummaryUtc = DateTime.UtcNow;
            }
            return "{\"active\":false,\"keepHiveOpen\":" + (keepHiveOpen ? "true" : "false") +
                   ",\"mode\":\"idle\",\"title\":\"\",\"project\":\"\",\"count\":0,\"updatedAtMs\":" +
                   UnixTime.NowMs().ToString(CultureInfo.InvariantCulture) +
                   ",\"tokens\":{\"total\":0,\"input\":0,\"output\":0,\"cache\":0,\"label\":\"0\",\"context\":0,\"contextLabel\":\"\",\"roundInput\":0,\"roundOutput\":0,\"roundTotal\":0,\"roundLabel\":\"0\",\"cacheHitPct\":0,\"steps\":0,\"roundSteps\":0,\"roundElapsedSec\":0,\"contextAlert\":\"none\",\"suggestNewChat\":false,\"contextAdvice\":\"Ventana saludable\"}" +
                   ",\"quota\":{\"low\":false,\"pct\":100,\"model\":\"\",\"resetsAt\":\"\",\"resetsLocal\":\"\"}" +
                   "," + BuildConfigJson() +
                   ",\"agents\":[]}";
        }

        private static void EvaluateContextHealth(long context, int steps, out string alert, out bool suggestNewChat, out string advice)
        {
            bool isCritical = (context >= 550000L) || (context >= 450000L && steps >= 500);
            bool isWarn = !isCritical && (context >= 300000L && context < 550000L);
            suggestNewChat = (context >= 550000L) || (context >= 300000L && steps >= 350);

            if (isCritical)
            {
                alert = "critical";
                advice = suggestNewChat
                    ? "Muy lleno: te conviene crear una nueva conversación (o /compact ya)"
                    : "Muy necesario usar /compact ahora";
            }
            else if (isWarn)
            {
                alert = "warn";
                advice = suggestNewChat
                    ? "Conviene /compact o abrir una nueva conversación"
                    : "Conviene usar /compact pronto";
            }
            else
            {
                alert = "none";
                advice = "Ventana saludable";
            }
        }

        private static AgentInfo MakeDemoAgent(string id, string name, string rawName, string role, string action, string label, string project, bool isPrimary)
        {
            AgentInfo a = new AgentInfo();
            a.Id = id;
            a.Name = name;
            a.RawName = rawName;
            a.Role = role;
            a.Action = action;
            a.Label = label;
            a.Model = "Gemini";
            a.Project = project;
            a.IsPrimary = isPrimary;
            return a;
        }

        private static string BuildDemoQueenJson()
        {
            List<AgentInfo> list = new List<AgentInfo>();
            list.Add(MakeDemoAgent("demo-queen", GetQueenDisplayName(), "coordinator", "queen", "design", "Editando styles.css", "PCMonitor", true));
            TokenSummary demoTokens = new TokenSummary();
            demoTokens.Input = 12400;
            demoTokens.Output = 3800;
            demoTokens.Cache = 48200;
            demoTokens.Context = 94200;
            demoTokens.RoundInput = 6100;
            demoTokens.RoundOutput = 1900;
            demoTokens.RoundCache = 24000;
            demoTokens.Steps = 14;
            demoTokens.RoundSteps = 3;
            demoTokens.RoundElapsedSec = 28;
            return SerializePayload("queen", "Colmena Antigravity", list, demoTokens, new QuotaSummary(), false);
        }

        private static string BuildDemoSwarmJson()
        {
            List<AgentInfo> list = new List<AgentInfo>();
            list.Add(MakeDemoAgent("demo-coordinator", GetQueenDisplayName(), "coordinator", "queen", "waiting", "Esperando obreras...", "PCMonitor", true));
            list.Add(MakeDemoAgent("demo-worker-design", "hive-dynamic-ui", "hive-dynamic-ui", "worker", "design", "Editando styles.css", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-worker-backend", "hive-roles-backend", "hive-roles-backend", "worker", "backend", "Editando AntigravityMonitor.cs", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-worker-android", "android-bridge", "android-bridge", "worker", "android", "Editando MainActivity.java", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-worker-verify", "verifier-round", "verifier-round", "worker", "verifying", "Verificando endpoints", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-worker-thinking", "thinking-scout", "thinking-scout", "worker", "thinking", "Pensando...", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-worker-secret", "secret-ops", "secret-ops", "worker", "secret", "Tarea secreta", "PCMonitor", false));

            TokenSummary demoTokens = new TokenSummary();
            demoTokens.Input = 48200;
            demoTokens.Output = 15400;
            demoTokens.Cache = 256400;
            demoTokens.Context = 184600;
            demoTokens.RoundInput = 19800;
            demoTokens.RoundOutput = 6200;
            demoTokens.RoundCache = 142000;
            demoTokens.Steps = 42;
            demoTokens.RoundSteps = 8;
            demoTokens.RoundElapsedSec = 84;
            return SerializePayload("swarm", "Colmena Antigravity", list, demoTokens, new QuotaSummary(), false);
        }

        private static string BuildDemoStatesJson()
        {
            List<AgentInfo> list = new List<AgentInfo>();
            list.Add(MakeDemoAgent("demo-states-queen", GetQueenDisplayName(), "coordinator", "queen", "waiting", "Esperando obreras...", "PCMonitor", true));
            list.Add(MakeDemoAgent("demo-states-error", "worker-error", "worker-error", "worker", "error", "Error / trabada", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-states-thinking", "worker-thinking", "worker-thinking", "worker", "thinking", "Pensando...", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-states-secret", "worker-secret", "worker-secret", "worker", "secret", "Tarea secreta", "PCMonitor", false));

            TokenSummary demoTokens = new TokenSummary();
            demoTokens.Input = 29100;
            demoTokens.Output = 8400;
            demoTokens.Cache = 142500;
            demoTokens.Context = 398000;
            demoTokens.RoundInput = 14200;
            demoTokens.RoundOutput = 4100;
            demoTokens.RoundCache = 98000;
            demoTokens.Steps = 27;
            demoTokens.RoundSteps = 5;
            demoTokens.RoundElapsedSec = 62;
            return SerializePayload("swarm", "Estados de Colmena", list, demoTokens, new QuotaSummary(), false);
        }

        private static string BuildDemoFlowersJson()
        {
            List<AgentInfo> list = new List<AgentInfo>();
            list.Add(MakeDemoAgent("demo-flowers-queen", GetQueenDisplayName(), "coordinator", "queen", "coordinating", "Coordinando enjambre", "PCMonitor", true));
            list.Add(MakeDemoAgent("demo-fl-design", "flor-design", "flor-design", "worker", "design", "Editando styles.css", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-backend", "flor-backend", "flor-backend", "worker", "backend", "Editando AntigravityMonitor.cs", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-frontend", "flor-frontend", "flor-frontend", "worker", "frontend", "Editando hive.js", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-android", "flor-android", "flor-android", "worker", "android", "Editando MainActivity.java", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-research", "flor-research", "flor-research", "worker", "research", "Leyendo código", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-building", "flor-building", "flor-building", "worker", "building", "Compilando proyecto", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-verifying", "flor-verifying", "flor-verifying", "worker", "verifying", "Verificando endpoints", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-docs", "flor-docs", "flor-docs", "worker", "docs", "Editando README.md", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-planning", "flor-planning", "flor-planning", "worker", "planning", "Planificando", "PCMonitor", false));
            list.Add(MakeDemoAgent("demo-fl-secret", "flor-secret", "flor-secret", "worker", "secret", "Tarea secreta", "PCMonitor", false));

            TokenSummary demoTokens = new TokenSummary();
            demoTokens.Input = 84500;
            demoTokens.Output = 22300;
            demoTokens.Cache = 412000;
            demoTokens.Context = 248000;
            demoTokens.RoundInput = 38200;
            demoTokens.RoundOutput = 7100;
            demoTokens.RoundCache = 210000;
            demoTokens.Steps = 64;
            demoTokens.RoundSteps = 11;
            demoTokens.RoundElapsedSec = 116;
            return SerializePayload("swarm", "Todas las flores", list, demoTokens, new QuotaSummary(), false);
        }

        private static string SerializePayload(string mode, string title, List<AgentInfo> agents, TokenSummary tokens, QuotaSummary quota, bool updateSummary)
        {
            return SerializePayload(mode, title, agents, tokens, quota, updateSummary, false);
        }

        private static string SerializePayload(string mode, string title, List<AgentInfo> agents, TokenSummary tokens, QuotaSummary quota, bool updateSummary, bool keepHiveOpen)
        {
            if (agents == null || agents.Count == 0)
            {
                return BuildIdleJson(updateSummary, keepHiveOpen);
            }
            if (tokens == null) tokens = new TokenSummary();
            if (quota == null) quota = new QuotaSummary();
            string topProject = "";
            for (int i = 0; i < agents.Count; i++)
            {
                if ((agents[i].IsPrimary || string.Equals(agents[i].Role, "queen", StringComparison.OrdinalIgnoreCase)) &&
                    !string.IsNullOrEmpty(agents[i].Project))
                {
                    topProject = agents[i].Project;
                    break;
                }
            }
            if (string.IsNullOrEmpty(topProject))
            {
                for (int i = 0; i < agents.Count; i++)
                {
                    if (!string.IsNullOrEmpty(agents[i].Project))
                    {
                        topProject = agents[i].Project;
                        break;
                    }
                }
            }

            long totalTokens = tokens.Total;
            string contextLabel = tokens.Context > 0 ? (FormatCompactTokens(tokens.Context) + " ctx") : "";
            string roundLabel = FormatCompactTokens(tokens.RoundTotal);
            string primaryLabel = contextLabel.Length > 0 ? contextLabel : roundLabel;

            string contextAlert;
            bool suggestNewChat;
            string contextAdvice;
            EvaluateContextHealth(tokens.Context, tokens.Steps, out contextAlert, out suggestNewChat, out contextAdvice);

            if (updateSummary)
            {
                LiveSummary s = new LiveSummary();
                s.Active = true;
                s.Mode = mode ?? "queen";
                s.Project = topProject ?? "";
                s.Count = agents.Count;
                s.TokensLabel = primaryLabel ?? "0";
                s.QuotaLow = quota.Low;
                s.QuotaPct = quota.Pct;
                s.QuotaResetsLocal = quota.ResetsLocal ?? "";
                s.RemoteDemoMode = "";
                LastLiveSummary = s;
                LastLiveSummaryUtc = DateTime.UtcNow;
            }

            StringBuilder sb = new StringBuilder(1120);
            sb.Append("{");
            sb.Append("\"active\":true,");
            sb.Append("\"keepHiveOpen\":").Append(keepHiveOpen ? "true" : "false").Append(",");
            sb.Append("\"mode\":\"").Append(Program.Esc(mode)).Append("\",");
            sb.Append("\"title\":\"").Append(Program.Esc(title ?? "Antigravity")).Append("\",");
            sb.Append("\"project\":\"").Append(Program.Esc(topProject ?? "")).Append("\",");
            sb.Append("\"count\":").Append(agents.Count.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"updatedAtMs\":").Append(UnixTime.NowMs().ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"tokens\":{");
            sb.Append("\"total\":").Append(totalTokens.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"input\":").Append(tokens.Input.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"output\":").Append(tokens.Output.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"cache\":").Append(tokens.Cache.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"label\":\"").Append(Program.Esc(primaryLabel)).Append("\",");
            sb.Append("\"context\":").Append(tokens.Context.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"contextLabel\":\"").Append(Program.Esc(contextLabel)).Append("\",");
            sb.Append("\"roundInput\":").Append(tokens.RoundInput.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"roundOutput\":").Append(tokens.RoundOutput.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"roundTotal\":").Append(tokens.RoundTotal.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"roundLabel\":\"").Append(Program.Esc(roundLabel)).Append("\",");
            sb.Append("\"cacheHitPct\":").Append(tokens.CacheHitPct.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"steps\":").Append(tokens.Steps.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"roundSteps\":").Append(tokens.RoundSteps.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"roundElapsedSec\":").Append(tokens.RoundElapsedSec.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"contextAlert\":\"").Append(Program.Esc(contextAlert)).Append("\",");
            sb.Append("\"suggestNewChat\":").Append(suggestNewChat ? "true" : "false").Append(",");
            sb.Append("\"contextAdvice\":\"").Append(Program.Esc(contextAdvice)).Append("\"");
            sb.Append("},");
            sb.Append("\"quota\":{");
            sb.Append("\"low\":").Append(quota.Low ? "true" : "false").Append(",");
            sb.Append("\"pct\":").Append(quota.Pct.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"model\":\"").Append(Program.Esc(quota.Model ?? "")).Append("\",");
            sb.Append("\"resetsAt\":\"").Append(Program.Esc(quota.ResetsAt ?? "")).Append("\",");
            sb.Append("\"resetsLocal\":\"").Append(Program.Esc(quota.ResetsLocal ?? "")).Append("\"");
            sb.Append("},");
            sb.Append(BuildConfigJson()).Append(",");
            sb.Append("\"agents\":[");
            for (int i = 0; i < agents.Count; i++)
            {
                AgentInfo a = agents[i];
                if (i > 0) sb.Append(",");
                string rawNameOut = !string.IsNullOrEmpty(a.RawName)
                    ? a.RawName
                    : (string.Equals(a.Role, "queen", StringComparison.OrdinalIgnoreCase) ? "coordinator" : a.Name);
                sb.Append("{");
                sb.Append("\"id\":\"").Append(Program.Esc(a.Id)).Append("\",");
                sb.Append("\"name\":\"").Append(Program.Esc(a.Name)).Append("\",");
                sb.Append("\"rawName\":\"").Append(Program.Esc(rawNameOut)).Append("\",");
                sb.Append("\"role\":\"").Append(Program.Esc(a.Role)).Append("\",");
                sb.Append("\"action\":\"").Append(Program.Esc(a.Action)).Append("\",");
                sb.Append("\"label\":\"").Append(Program.Esc(a.Label)).Append("\",");
                sb.Append("\"model\":\"").Append(Program.Esc(a.Model)).Append("\"");
                sb.Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static string ScanLiveAgentsJson()
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(userProfile)) return BuildIdleJson(true);
            string geminiDir = Path.Combine(userProfile, ".gemini");
            string agDir = Path.Combine(geminiDir, "antigravity");
            string brainDir = Path.Combine(agDir, "brain");
            if (!Directory.Exists(brainDir)) return BuildIdleJson(true);

            DateTime nowUtc = DateTime.UtcNow;
            PruneTranscriptCache(nowUtc);
            DateTime scanCutoff = nowUtc.AddMinutes(-ScanWindowMinutes);

            string[] dirs;
            try
            {
                dirs = Directory.GetDirectories(brainDir);
            }
            catch
            {
                return BuildIdleJson(true);
            }

            Dictionary<string, string> convTitles;
            HashSet<string> sideQuestionIds;
            LoadAnnotationsMetadata(Path.Combine(agDir, "annotations"), out convTitles, out sideQuestionIds);

            string queenDisplayName = GetQueenDisplayName();
            HashSet<string> knownSwarmMemberIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<AgentInfo> allActive = new List<AgentInfo>();
            Dictionary<string, string> groupTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, HashSet<string>> groupConvIds = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            bool keepHiveOpen = false;

            // Pass 1: Swarms (.system_generated\swarm\members.json)
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                string convId = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(convId)) continue;

                string membersPath = Path.Combine(Path.Combine(Path.Combine(dir, ".system_generated"), "swarm"), "members.json");
                FileInfo membersInfo;
                try
                {
                    membersInfo = new FileInfo(membersPath);
                    if (!membersInfo.Exists) continue;
                }
                catch { continue; }

                DateTime membersWriteUtc = membersInfo.LastWriteTimeUtc;
                long membersLen = membersInfo.Length;
                bool membersFresh = (membersWriteUtc >= scanCutoff);
                bool membersRecent45 = ((nowUtc - membersWriteUtc).TotalSeconds <= 45.0);
                bool membersRecent90 = ((nowUtc - membersWriteUtc).TotalSeconds <= 90.0);

                SwarmMembersFileCacheEntry cachedSwarm;
                if (!SwarmMembersFileCache.TryGetValue(membersPath, out cachedSwarm) ||
                    cachedSwarm.LastWriteUtc != membersWriteUtc ||
                    cachedSwarm.Length != membersLen)
                {
                    string json;
                    try { json = ReadFileShared(membersPath, 131072); }
                    catch { continue; }
                    if (string.IsNullOrEmpty(json)) continue;

                    List<SwarmMemberEntry> parsedMembers = ParseSwarmMembers(json);
                    string parsedTitle = JsonMini.ExtractString(json, "title");
                    cachedSwarm = new SwarmMembersFileCacheEntry();
                    cachedSwarm.LastWriteUtc = membersWriteUtc;
                    cachedSwarm.Length = membersLen;
                    cachedSwarm.Title = parsedTitle ?? "";
                    cachedSwarm.Members = parsedMembers;
                    SwarmMembersFileCache[membersPath] = cachedSwarm;
                }

                List<SwarmMemberEntry> members = cachedSwarm.Members;
                if (members == null || members.Count == 0) continue;

                for (int m = 0; m < members.Count; m++)
                {
                    if (!string.IsNullOrEmpty(members[m].ConversationId))
                    {
                        bool isCoordMember = string.Equals(members[m].Role, "coordinator", StringComparison.OrdinalIgnoreCase) ||
                                             string.Equals(members[m].Name, "coordinator", StringComparison.OrdinalIgnoreCase);
                        if (membersFresh || !isCoordMember)
                        {
                            knownSwarmMemberIds.Add(members[m].ConversationId);
                        }
                        AddGroupConvId(groupConvIds, convId, members[m].ConversationId);
                    }
                }
                if (membersFresh)
                {
                    knownSwarmMemberIds.Add(convId);
                }
                AddGroupConvId(groupConvIds, convId, convId);

                if (!membersFresh) continue;

                string swarmTitle = !string.IsNullOrEmpty(cachedSwarm.Title) ? cachedSwarm.Title : "Colmena Antigravity";
                groupTitles[convId] = swarmTitle;
                string swarmProjectFromUris = DetectProjectFromSubagentsDir(brainDir, convId);
                string swarmWorkerProjectFallback = "";

                List<AgentInfo> swarmActiveWorkers = new List<AgentInfo>();
                AgentInfo coordCandidate = null;
                TranscriptState coordTs = null;
                bool coordKilled = true;
                bool coordPhaseRunning = false;
                bool coordPhaseError = false;
                string coordModel = "Gemini";
                DateTime latestWorkerWriteUtc = DateTime.MinValue;
                bool hasLivingNonMonitorWorker = false;

                for (int m = 0; m < members.Count; m++)
                {
                    SwarmMemberEntry mem = members[m];
                    if (string.IsNullOrEmpty(mem.ConversationId)) continue;

                    bool isCoord = string.Equals(mem.Role, "coordinator", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(mem.Name, "coordinator", StringComparison.OrdinalIgnoreCase);

                    string phaseUpper = (mem.Phase ?? "").ToUpperInvariant();
                    bool memPhaseError = phaseUpper.Contains("ERROR") || phaseUpper.Contains("FAILED");

                    if (isCoord)
                    {
                        coordKilled = mem.Killed;
                        coordPhaseRunning = string.Equals(mem.Phase, "RUNNING", StringComparison.OrdinalIgnoreCase);
                        coordPhaseError = memPhaseError && membersRecent90;
                        if (!string.IsNullOrEmpty(mem.Model)) coordModel = FormatModelName(mem.Model);

                        string cTransPath = GetTranscriptPath(brainDir, mem.ConversationId);
                        bool cHasRecentTask = HasRecentRunningTask(brainDir, mem.ConversationId, nowUtc);
                        coordTs = AnalyzeTranscriptTail(cTransPath, nowUtc, false, cHasRecentTask);
                        if (coordTs.HasRunningBgTask) keepHiveOpen = true;

                        coordCandidate = new AgentInfo();
                        coordCandidate.Id = mem.ConversationId;
                        coordCandidate.Name = queenDisplayName;
                        coordCandidate.RawName = "coordinator";
                        coordCandidate.Role = "queen";
                        coordCandidate.Model = !string.IsNullOrEmpty(coordTs.Model) ? coordTs.Model : coordModel;
                        if (coordTs.HasError)
                        {
                            coordCandidate.Action = "error";
                            coordCandidate.Label = coordTs.ErrorLabel;
                        }
                        else if (coordPhaseError)
                        {
                            coordCandidate.Action = "error";
                            coordCandidate.Label = "Error / trabada";
                        }
                        else
                        {
                            coordCandidate.Action = coordTs.Exists ? coordTs.Action : "coordinating";
                            coordCandidate.Label = coordTs.Exists ? coordTs.Label : "Coordinando enjambre";
                        }
                        coordCandidate.LastActivityUtc = coordTs.LastWriteUtc > membersWriteUtc ? coordTs.LastWriteUtc : membersWriteUtc;
                        coordCandidate.IsPrimary = true;
                        coordCandidate.GroupId = convId;
                        coordCandidate.GroupTitle = swarmTitle;
                        coordCandidate.Project = !string.IsNullOrEmpty(swarmProjectFromUris) ? swarmProjectFromUris : coordTs.Project;
                        coordCandidate.IsSwarm = true;
                        continue;
                    }

                    if (mem.Killed) continue;
                    bool isMonitor = string.Equals(mem.Name, "monitor", StringComparison.OrdinalIgnoreCase);
                    if (!isMonitor)
                    {
                        hasLivingNonMonitorWorker = true;
                        try
                        {
                            string wtPath = GetTranscriptPath(brainDir, mem.ConversationId);
                            if (File.Exists(wtPath))
                            {
                                DateTime wt = File.GetLastWriteTimeUtc(wtPath);
                                if (wt > latestWorkerWriteUtc) latestWorkerWriteUtc = wt;
                            }
                        }
                        catch { }
                    }
                    if (memPhaseError && !isMonitor && membersRecent90)
                    {
                        string eTransPath = GetTranscriptPath(brainDir, mem.ConversationId);
                        bool eHasRecentTask = HasRecentRunningTask(brainDir, mem.ConversationId, nowUtc);
                        TranscriptState eTs = AnalyzeTranscriptTail(eTransPath, nowUtc, false, eHasRecentTask);
                        if (eTs.HasRunningBgTask) keepHiveOpen = true;
                        AgentInfo ei = new AgentInfo();
                        ei.Id = mem.ConversationId;
                        ei.Name = CleanDisplayName(mem.Name);
                        ei.RawName = mem.Name ?? "";
                        ei.Role = "worker";
                        ei.Model = !string.IsNullOrEmpty(eTs.Model) ? eTs.Model : FormatModelName(mem.Model);
                        ei.Action = "error";
                        ei.Label = eTs.HasError && !string.IsNullOrEmpty(eTs.ErrorLabel) ? eTs.ErrorLabel : "Error / trabada";
                        ei.LastActivityUtc = eTs.Exists && eTs.LastWriteUtc > membersWriteUtc ? eTs.LastWriteUtc : membersWriteUtc;
                        ei.IsPrimary = false;
                        ei.GroupId = convId;
                        ei.GroupTitle = swarmTitle;
                        ei.Project = !string.IsNullOrEmpty(swarmProjectFromUris) ? swarmProjectFromUris : eTs.Project;
                        if (string.IsNullOrEmpty(swarmWorkerProjectFallback) && !string.IsNullOrEmpty(eTs.Project))
                        {
                            swarmWorkerProjectFallback = eTs.Project;
                        }
                        ei.IsSwarm = true;
                        swarmActiveWorkers.Add(ei);
                        continue;
                    }

                    if (!string.Equals(mem.Phase, "RUNNING", StringComparison.OrdinalIgnoreCase)) continue;

                    if (string.Equals(mem.WakeMode, "waiting", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(mem.WakeMode, "mentions", StringComparison.OrdinalIgnoreCase)) continue;

                    string wTransPath = GetTranscriptPath(brainDir, mem.ConversationId);
                    bool allowMembersKeepAlive = membersRecent45;
                    bool wHasRecentTask = HasRecentRunningTask(brainDir, mem.ConversationId, nowUtc);
                    TranscriptState wTs = AnalyzeTranscriptTail(wTransPath, nowUtc, false, wHasRecentTask);
                    if (wTs.HasRunningBgTask) keepHiveOpen = true;

                    if (wTs.WaitingOnSwarm && !wTs.HasRunningBgTask) continue;
                    if (wTs.Exists && !wTs.IsActive) continue;
                    if (!wTs.Exists && !allowMembersKeepAlive) continue;

                    AgentInfo wi = new AgentInfo();
                    wi.Id = mem.ConversationId;
                    wi.Name = CleanDisplayName(mem.Name);
                    wi.RawName = mem.Name ?? "";
                    wi.Role = "worker";
                    wi.Model = !string.IsNullOrEmpty(wTs.Model) ? wTs.Model : FormatModelName(mem.Model);
                    wi.Action = wTs.Exists ? wTs.Action : "thinking";
                    wi.Label = wTs.Exists ? wTs.Label : "Pensando...";
                    wi.LastActivityUtc = wTs.Exists ? wTs.LastWriteUtc : membersWriteUtc;
                    wi.IsPrimary = false;
                    wi.GroupId = convId;
                    wi.GroupTitle = swarmTitle;
                    wi.Project = !string.IsNullOrEmpty(swarmProjectFromUris) ? swarmProjectFromUris : wTs.Project;
                    if (string.IsNullOrEmpty(swarmWorkerProjectFallback) && !string.IsNullOrEmpty(wTs.Project))
                    {
                        swarmWorkerProjectFallback = wTs.Project;
                    }
                    wi.IsSwarm = true;
                    swarmActiveWorkers.Add(wi);
                }

                string resolvedSwarmProject = swarmProjectFromUris;
                if (string.IsNullOrEmpty(resolvedSwarmProject) && coordCandidate != null && !string.IsNullOrEmpty(coordCandidate.Project))
                {
                    resolvedSwarmProject = coordCandidate.Project;
                }
                if (string.IsNullOrEmpty(resolvedSwarmProject) && !string.IsNullOrEmpty(swarmWorkerProjectFallback))
                {
                    resolvedSwarmProject = swarmWorkerProjectFallback;
                }
                if (string.IsNullOrEmpty(resolvedSwarmProject))
                {
                    resolvedSwarmProject = FallbackProjectName(swarmTitle);
                }
                if (coordCandidate != null && string.IsNullOrEmpty(coordCandidate.Project))
                {
                    coordCandidate.Project = resolvedSwarmProject;
                }
                for (int wp = 0; wp < swarmActiveWorkers.Count; wp++)
                {
                    if (string.IsNullOrEmpty(swarmActiveWorkers[wp].Project))
                    {
                        swarmActiveWorkers[wp].Project = resolvedSwarmProject;
                    }
                }

                bool coordRecent45 = (coordTs != null && coordTs.Exists && (nowUtc - coordTs.LastWriteUtc).TotalSeconds <= 45.0);
                bool latestWorkerRecent45 = (latestWorkerWriteUtc > DateTime.MinValue && (nowUtc - latestWorkerWriteUtc).TotalSeconds <= 45.0);
                bool swarmStillAlive = hasLivingNonMonitorWorker && (membersRecent45 || latestWorkerRecent45 || coordRecent45);
                if (swarmStillAlive)
                {
                    keepHiveOpen = true;
                }

                if (swarmActiveWorkers.Count > 0)
                {
                    if (coordCandidate != null && !coordKilled)
                    {
                        if (!coordTs.HasError && !coordPhaseError &&
                            (!coordTs.Exists || coordTs.WaitingOnSwarm || !coordTs.IsActive))
                        {
                            coordCandidate.Action = "waiting";
                            coordCandidate.Label = "Esperando obreras...";
                        }
                        allActive.Add(coordCandidate);
                    }
                    for (int w = 0; w < swarmActiveWorkers.Count; w++)
                    {
                        allActive.Add(swarmActiveWorkers[w]);
                    }
                }
                else if (coordCandidate != null && !coordKilled &&
                         ((coordPhaseRunning && coordTs != null && coordTs.Exists && (coordTs.IsActive || coordTs.HasRunningBgTask) && !coordTs.WaitingOnSwarm) ||
                          (coordTs != null && coordTs.HasRunningBgTask) ||
                          coordPhaseError ||
                          (coordTs != null && coordTs.HasError)))
                {
                    allActive.Add(coordCandidate);
                }
                else if (coordCandidate != null && !coordKilled && swarmStillAlive)
                {
                    coordCandidate.Action = "waiting";
                    coordCandidate.Label = "Esperando obreras...";
                    if (latestWorkerWriteUtc > coordCandidate.LastActivityUtc)
                    {
                        coordCandidate.LastActivityUtc = latestWorkerWriteUtc;
                    }
                    allActive.Add(coordCandidate);
                }
                else if (coordCandidate != null && !coordKilled && coordPhaseRunning && coordTs != null && coordTs.WaitingOnSwarm &&
                         ((nowUtc - membersWriteUtc).TotalSeconds <= 15.0 ||
                          (latestWorkerWriteUtc > DateTime.MinValue && (nowUtc - latestWorkerWriteUtc).TotalSeconds <= 12.0)))
                {
                    coordCandidate.Action = "waiting";
                    coordCandidate.Label = "Esperando obreras...";
                    allActive.Add(coordCandidate);
                }
            }

            // Pass 2: Non-swarm alive subagents (.system_generated\subagents\*.json)
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                string convId = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(convId)) continue;

                string subDir = Path.Combine(Path.Combine(dir, ".system_generated"), "subagents");
                if (!Directory.Exists(subDir)) continue;

                string[] subFiles;
                try { subFiles = Directory.GetFiles(subDir, "*.json"); }
                catch { continue; }

                for (int s = 0; s < subFiles.Length; s++)
                {
                    string sf = subFiles[s];
                    DateTime sfWrite;
                    try { sfWrite = File.GetLastWriteTimeUtc(sf); }
                    catch { continue; }
                    if (sfWrite < scanCutoff) continue;

                    string json;
                    try { json = ReadFileShared(sf, 32768); }
                    catch { continue; }
                    if (string.IsNullOrEmpty(json)) continue;

                    string state = JsonMini.ExtractString(json, "state");
                    if (!string.Equals(state, "SUBAGENT_STATE_ALIVE", StringComparison.OrdinalIgnoreCase)) continue;

                    string subId = JsonMini.ExtractString(json, "conversation_id");
                    if (string.IsNullOrEmpty(subId)) subId = JsonMini.ExtractString(json, "id");
                    if (string.IsNullOrEmpty(subId)) subId = Path.GetFileNameWithoutExtension(sf);
                    if (string.IsNullOrEmpty(subId)) continue;
                    if (knownSwarmMemberIds.Contains(subId) || ContainsAgentId(allActive, subId)) continue;

                    string subName = JsonMini.ExtractString(json, "name");
                    if (string.IsNullOrEmpty(subName)) subName = JsonMini.ExtractString(json, "role");
                    if (string.IsNullOrEmpty(subName)) subName = "subagente";
                    string subModel = JsonMini.ExtractString(json, "model");

                    string sTransPath = GetTranscriptPath(brainDir, subId);
                    bool sHasRecentTask = HasRecentRunningTask(brainDir, subId, nowUtc);
                    TranscriptState sTs = AnalyzeTranscriptTail(sTransPath, nowUtc, false, sHasRecentTask);
                    if (sTs.HasRunningBgTask) keepHiveOpen = true;
                    if (sTs.Exists && (!sTs.IsActive || (sTs.WaitingOnSwarm && !sTs.HasRunningBgTask))) continue;

                    string subProject = ExtractProjectFromWorkspaceUris(json);
                    if (string.IsNullOrEmpty(subProject)) subProject = DetectProjectFromSubagentsDir(brainDir, convId);
                    if (string.IsNullOrEmpty(subProject)) subProject = sTs.Project;
                    if (string.IsNullOrEmpty(subProject)) subProject = FallbackProjectName("Colmena Antigravity");

                    AgentInfo si = new AgentInfo();
                    si.Id = subId;
                    si.Name = CleanDisplayName(subName);
                    si.RawName = subName.Trim();
                    si.Role = "worker";
                    si.Model = !string.IsNullOrEmpty(sTs.Model) ? sTs.Model : FormatModelName(subModel);
                    si.Action = sTs.Exists ? sTs.Action : "thinking";
                    si.Label = sTs.Exists ? sTs.Label : "Pensando...";
                    si.LastActivityUtc = sTs.Exists ? sTs.LastWriteUtc : sfWrite;
                    si.GroupId = convId;
                    si.GroupTitle = "Colmena Antigravity";
                    si.Project = subProject;
                    si.IsSwarm = false;
                    allActive.Add(si);
                    knownSwarmMemberIds.Add(subId);
                    AddGroupConvId(groupConvIds, convId, subId);
                }
            }

            // Pass 3: Standalone conversations
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                string convId = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(convId)) continue;
                if (knownSwarmMemberIds.Contains(convId) || ContainsAgentId(allActive, convId)) continue;

                string transPath = GetTranscriptPath(brainDir, convId);
                if (!File.Exists(transPath)) continue;

                DateTime tWrite;
                try { tWrite = File.GetLastWriteTimeUtc(transPath); }
                catch { continue; }
                bool cHasRecentTask = HasRecentRunningTask(brainDir, convId, nowUtc);
                if (tWrite < scanCutoff && !cHasRecentTask) continue;

                TranscriptState ts = AnalyzeTranscriptTail(transPath, nowUtc, false, cHasRecentTask);
                if (ts.HasRunningBgTask) keepHiveOpen = true;
                if (!ts.Exists || !ts.IsActive || (ts.WaitingOnSwarm && !ts.HasRunningBgTask)) continue;

                string soloTitle;
                convTitles.TryGetValue(convId, out soloTitle);
                string resolvedTitle = !string.IsNullOrEmpty(soloTitle) ? soloTitle : "Antigravity";
                string soloProject = DetectProjectFromSubagentsDir(brainDir, convId);
                if (string.IsNullOrEmpty(soloProject)) soloProject = ts.Project;
                if (string.IsNullOrEmpty(soloProject)) soloProject = FallbackProjectName(resolvedTitle);

                bool isSideQuestion = sideQuestionIds.Contains(convId);

                AgentInfo ai = new AgentInfo();
                ai.Id = convId;
                ai.Name = queenDisplayName;
                ai.RawName = "coordinator";
                ai.Role = "queen";
                ai.Model = !string.IsNullOrEmpty(ts.Model) ? ts.Model : "Gemini";
                ai.Action = ts.Action;
                ai.Label = ts.Label;
                ai.LastActivityUtc = ts.LastWriteUtc;
                ai.IsPrimary = true;
                ai.GroupId = convId;
                ai.GroupTitle = resolvedTitle;
                ai.Project = soloProject;
                ai.IsSwarm = false;
                ai.IsSideQuestion = isSideQuestion;
                allActive.Add(ai);
            }

            // Pass 4: Sidecar Automations (~/.gemini/config/sidecars/*/sidecar.json + ~/.gemini/antigravity/sidecar_data/<id>/)
            ScanSidecarAutomations(geminiDir, agDir, nowUtc, allActive);

            // Pass 5: Fresh starting conversations (~/.gemini/antigravity/conversations/*.db-wal)
            ScanStartingWalConversations(agDir, brainDir, nowUtc, knownSwarmMemberIds, sideQuestionIds, convTitles, allActive);

            if (allActive.Count == 0)
            {
                return BuildIdleJson(true, keepHiveOpen);
            }

            keepHiveOpen = true;
            EnsureQueensForActiveGroups(brainDir, allActive, nowUtc);

            // Pick best group if multiple swarms/sessions are active:
            // Prefer non-side-question groups and largest active swarm, otherwise most recently active agent(s).
            List<AgentInfo> primarySelected = SelectPrimaryGroup(allActive);
            if (primarySelected.Count == 0) return BuildIdleJson(true, keepHiveOpen);

            // Aggregate tokens & quota strictly from the primary group before merging concurrent automations/standalones.
            TokenSummary tokenSummary;
            QuotaSummary quotaSummary;
            AggregateGroupTokensAndQuota(brainDir, primarySelected, groupConvIds, nowUtc, out tokenSummary, out quotaSummary);

            string primaryGroupId = "";
            string primaryGroupTitle = "Antigravity";
            string primaryProject = "";
            for (int i = 0; i < primarySelected.Count; i++)
            {
                AgentInfo pa = primarySelected[i];
                if (pa.IsPrimary || string.Equals(pa.Role, "queen", StringComparison.OrdinalIgnoreCase))
                {
                    primaryGroupId = !string.IsNullOrEmpty(pa.GroupId) ? pa.GroupId : pa.Id;
                    if (!string.IsNullOrEmpty(pa.GroupTitle)) primaryGroupTitle = pa.GroupTitle;
                    if (!string.IsNullOrEmpty(pa.Project)) primaryProject = pa.Project;
                    break;
                }
            }
            if (string.IsNullOrEmpty(primaryGroupId))
            {
                primaryGroupId = !string.IsNullOrEmpty(primarySelected[0].GroupId) ? primarySelected[0].GroupId : primarySelected[0].Id;
                if (!string.IsNullOrEmpty(primarySelected[0].GroupTitle)) primaryGroupTitle = primarySelected[0].GroupTitle;
                if (!string.IsNullOrEmpty(primarySelected[0].Project)) primaryProject = primarySelected[0].Project;
            }

            // Copy primary list and merge any other genuinely active automation or standalone conversation (<= 25 s)
            List<AgentInfo> selected = new List<AgentInfo>(primarySelected);
            List<AgentInfo> mergedExtras = new List<AgentInfo>();
            for (int i = 0; i < allActive.Count; i++)
            {
                AgentInfo cand = allActive[i];
                string gid = string.IsNullOrEmpty(cand.GroupId) ? cand.Id : cand.GroupId;
                if (string.Equals(gid, primaryGroupId, StringComparison.OrdinalIgnoreCase)) continue;
                if (cand.IsSwarm || cand.IsSideQuestion) continue;
                if (ContainsAgentId(selected, cand.Id)) continue;
                if ((nowUtc - cand.LastActivityUtc).TotalSeconds > 25.0) continue;

                AgentInfo merged = CloneAgentAsWorker(cand);
                selected.Add(merged);
                mergedExtras.Add(merged);
            }

            if (selected.Count == 1)
            {
                AgentInfo solo = selected[0];
                solo.Role = "queen";
                solo.Name = queenDisplayName;
                solo.RawName = "coordinator";
                string title = !string.IsNullOrEmpty(solo.GroupTitle) ? solo.GroupTitle : "Antigravity";
                return SerializePayload("queen", title, selected, tokenSummary, quotaSummary, true, keepHiveOpen);
            }

            // 2+ active -> swarm mode, primary queen first, cap at MaxBees while keeping merged automations visible
            selected.Sort(CompareAgentsQueenFirst);
            if (selected.Count > MaxBees)
            {
                List<AgentInfo> capped = new List<AgentInfo>(MaxBees);
                // Always keep primary queen first
                capped.Add(selected[0]);
                // Prioritize merged automations/standalones so launching an automation always shows up
                for (int i = 1; i < selected.Count && capped.Count < MaxBees; i++)
                {
                    if (mergedExtras.Contains(selected[i]))
                    {
                        capped.Add(selected[i]);
                    }
                }
                for (int i = 1; i < selected.Count && capped.Count < MaxBees; i++)
                {
                    if (!capped.Contains(selected[i]))
                    {
                        capped.Add(selected[i]);
                    }
                }
                selected = capped;
            }

            string swarmOutTitle = !string.IsNullOrEmpty(primaryGroupTitle) ? primaryGroupTitle : "Colmena Antigravity";
            for (int i = 0; i < selected.Count; i++)
            {
                if (i == 0)
                {
                    selected[i].Role = "queen";
                    selected[i].Name = queenDisplayName;
                    selected[i].RawName = "coordinator";
                    if (!string.IsNullOrEmpty(primaryProject))
                    {
                        selected[i].Project = primaryProject;
                    }
                }
                else
                {
                    selected[i].Role = "worker";
                }
            }

            return SerializePayload("swarm", swarmOutTitle, selected, tokenSummary, quotaSummary, true, keepHiveOpen);
        }

        private static void EnsureQueensForActiveGroups(string brainDir, List<AgentInfo> allActive, DateTime nowUtc)
        {
            if (allActive == null || allActive.Count == 0) return;

            Dictionary<string, bool> groupHasQueen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, AgentInfo> groupSampleWorker = new Dictionary<string, AgentInfo>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, DateTime> groupLatestUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            List<string> groupOrder = new List<string>();

            for (int i = 0; i < allActive.Count; i++)
            {
                AgentInfo a = allActive[i];
                string gid = string.IsNullOrEmpty(a.GroupId) ? a.Id : a.GroupId;
                if (string.IsNullOrEmpty(gid)) continue;

                if (!groupHasQueen.ContainsKey(gid))
                {
                    groupHasQueen[gid] = false;
                    groupOrder.Add(gid);
                    groupLatestUtc[gid] = DateTime.MinValue;
                }

                bool isQueen = a.IsPrimary || string.Equals(a.Role, "queen", StringComparison.OrdinalIgnoreCase);
                if (isQueen)
                {
                    groupHasQueen[gid] = true;
                }
                else
                {
                    if (!groupSampleWorker.ContainsKey(gid))
                    {
                        groupSampleWorker[gid] = a;
                    }
                    if (a.LastActivityUtc > groupLatestUtc[gid])
                    {
                        groupLatestUtc[gid] = a.LastActivityUtc;
                    }
                }
            }

            for (int g = 0; g < groupOrder.Count; g++)
            {
                string gid = groupOrder[g];
                if (groupHasQueen[gid]) continue;
                AgentInfo sample;
                if (!groupSampleWorker.TryGetValue(gid, out sample) || sample == null) continue;

                string model = "Gemini";
                string project = sample.Project ?? "";
                string transPath = GetTranscriptPath(brainDir, gid);
                if (!string.IsNullOrEmpty(transPath) && File.Exists(transPath))
                {
                    bool hasRecentTask = HasRecentRunningTask(brainDir, gid, nowUtc);
                    TranscriptState pTs = AnalyzeTranscriptTail(transPath, nowUtc, false, hasRecentTask);
                    if (!string.IsNullOrEmpty(pTs.Model)) model = pTs.Model;
                    if (string.IsNullOrEmpty(project) && !string.IsNullOrEmpty(pTs.Project)) project = pTs.Project;
                }
                if (string.IsNullOrEmpty(project)) project = FallbackProjectName(sample.GroupTitle);

                string qId = ContainsAgentId(allActive, gid) ? (gid + "-queen") : gid;
                AgentInfo queen = new AgentInfo();
                queen.Id = qId;
                queen.Name = GetQueenDisplayName();
                queen.RawName = "coordinator";
                queen.Role = "queen";
                queen.Action = "waiting";
                queen.Label = sample.IsSwarm ? "Esperando obreras..." : "Esperando agente...";
                queen.Model = model;
                queen.LastActivityUtc = groupLatestUtc[gid] > DateTime.MinValue ? groupLatestUtc[gid] : nowUtc;
                queen.IsPrimary = true;
                queen.GroupId = gid;
                queen.GroupTitle = !string.IsNullOrEmpty(sample.GroupTitle) ? sample.GroupTitle : "Colmena Antigravity";
                queen.Project = project;
                queen.IsSwarm = sample.IsSwarm;
                allActive.Add(queen);
            }
        }

        private static void AddGroupConvId(Dictionary<string, HashSet<string>> groupConvIds, string groupId, string convId)
        {
            if (string.IsNullOrEmpty(groupId) || string.IsNullOrEmpty(convId)) return;
            HashSet<string> set;
            if (!groupConvIds.TryGetValue(groupId, out set))
            {
                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                groupConvIds[groupId] = set;
            }
            set.Add(convId);
        }

        private static void AggregateGroupTokensAndQuota(
            string brainDir,
            List<AgentInfo> selected,
            Dictionary<string, HashSet<string>> groupConvIds,
            DateTime nowUtc,
            out TokenSummary tokens,
            out QuotaSummary quota)
        {
            tokens = new TokenSummary();
            quota = new QuotaSummary();
            if (selected == null || selected.Count == 0) return;

            HashSet<string> convIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < selected.Count; i++)
            {
                AgentInfo a = selected[i];
                if (!string.IsNullOrEmpty(a.Id)) convIds.Add(a.Id);
                string gid = string.IsNullOrEmpty(a.GroupId) ? a.Id : a.GroupId;
                HashSet<string> members;
                if (!string.IsNullOrEmpty(gid) && groupConvIds.TryGetValue(gid, out members))
                {
                    foreach (string mid in members)
                    {
                        if (!string.IsNullOrEmpty(mid)) convIds.Add(mid);
                    }
                }
            }

            string primaryConvId = "";
            for (int i = 0; i < selected.Count; i++)
            {
                AgentInfo a = selected[i];
                if (a.IsPrimary || string.Equals(a.Role, "queen", StringComparison.OrdinalIgnoreCase))
                {
                    primaryConvId = !string.IsNullOrEmpty(a.GroupId) ? a.GroupId : a.Id;
                    break;
                }
            }
            if (string.IsNullOrEmpty(primaryConvId))
            {
                AgentInfo first = selected[0];
                primaryConvId = !string.IsNullOrEmpty(first.GroupId) ? first.GroupId : first.Id;
            }
            if (!string.IsNullOrEmpty(primaryConvId))
            {
                convIds.Add(primaryConvId);
            }

            DateTime roundStartUtc = DateTime.MinValue;
            if (!string.IsNullOrEmpty(primaryConvId))
            {
                string pPath = GetTranscriptPath(brainDir, primaryConvId);
                TranscriptCacheEntry pEntry = UpdateTranscriptCache(pPath, nowUtc);
                if (pEntry != null)
                {
                    tokens.Context = pEntry.LastStepInput + pEntry.LastStepCacheRead;
                    roundStartUtc = pEntry.RoundStartedUtc;
                    tokens.RoundInput = pEntry.RoundInputTokens;
                    tokens.RoundOutput = pEntry.RoundOutputTokens;
                    tokens.RoundCache = pEntry.RoundCacheReadTokens;
                    tokens.RoundSteps = pEntry.RoundSteps;
                    if (roundStartUtc > DateTime.MinValue)
                    {
                        tokens.RoundElapsedSec = (int)Math.Max(0.0, Math.Round((nowUtc - roundStartUtc).TotalSeconds));
                    }
                }
            }

            bool hasLatestQuota = false;
            DateTime latestQuotaSeenUtc = DateTime.MinValue;
            int latestQuotaPct = 100;
            string latestQuotaModel = "";
            string latestQuotaResetsAt = "";
            DateTime latestQuotaResetsUtc = DateTime.MinValue;

            foreach (string cid in convIds)
            {
                string transPath = GetTranscriptPath(brainDir, cid);
                TranscriptCacheEntry entry = UpdateTranscriptCache(transPath, nowUtc);
                if (entry == null) continue;

                tokens.Input += entry.InputTokens;
                tokens.Cache += entry.CacheReadTokens;
                tokens.Output += entry.OutputTokens;
                tokens.Steps += entry.PlannerSteps;

                if (!string.Equals(cid, primaryConvId, StringComparison.OrdinalIgnoreCase) &&
                    roundStartUtc > DateTime.MinValue && entry.LastStepUtc >= roundStartUtc)
                {
                    tokens.RoundInput += entry.RoundInputTokens;
                    tokens.RoundOutput += entry.RoundOutputTokens;
                    tokens.RoundCache += entry.RoundCacheReadTokens;
                    tokens.RoundSteps += entry.RoundSteps;
                }

                if (entry.HasQuota && (!hasLatestQuota || entry.QuotaSeenUtc >= latestQuotaSeenUtc))
                {
                    hasLatestQuota = true;
                    latestQuotaSeenUtc = entry.QuotaSeenUtc;
                    latestQuotaPct = entry.QuotaPct;
                    latestQuotaModel = entry.QuotaModel;
                    latestQuotaResetsAt = entry.QuotaResetsAt;
                    latestQuotaResetsUtc = entry.QuotaResetsAtUtc;
                }
            }

            if (hasLatestQuota && latestQuotaResetsUtc > nowUtc)
            {
                int threshold = AppConfig.ClampQuotaAlertPct(AppConfig.AntigravityQuotaAlertPct);
                quota.Low = AppConfig.AntigravityQuotaAlertEnabled && latestQuotaPct <= threshold;
                quota.Pct = latestQuotaPct;
                quota.Model = latestQuotaModel ?? "";
                quota.ResetsAt = latestQuotaResetsAt ?? "";
                quota.ResetsLocal = latestQuotaResetsUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
            }
        }

        private static TranscriptCacheEntry UpdateTranscriptCache(string path, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (!File.Exists(path))
            {
                TranscriptCache.Remove(path);
                return null;
            }

            TranscriptCacheEntry entry;
            if (!TranscriptCache.TryGetValue(path, out entry))
            {
                entry = new TranscriptCacheEntry();
                TranscriptCache[path] = entry;
            }
            entry.LastTouchedUtc = nowUtc;

            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long len = fs.Length;
                    if (len < entry.LastOffset)
                    {
                        entry.LastOffset = 0;
                        entry.InputTokens = 0;
                        entry.CacheReadTokens = 0;
                        entry.OutputTokens = 0;
                        entry.LastStepInput = 0;
                        entry.LastStepCacheRead = 0;
                        entry.LastStepOutput = 0;
                        entry.PlannerSteps = 0;
                        entry.RoundInputTokens = 0;
                        entry.RoundOutputTokens = 0;
                        entry.RoundCacheReadTokens = 0;
                        entry.RoundSteps = 0;
                        entry.RoundStartedUtc = DateTime.MinValue;
                        entry.LastStepUtc = DateTime.MinValue;
                        entry.HasQuota = false;
                        entry.QuotaPct = 100;
                        entry.QuotaModel = "";
                        entry.QuotaResetsAt = "";
                        entry.QuotaResetsAtUtc = DateTime.MinValue;
                        entry.QuotaSeenUtc = DateTime.MinValue;
                    }

                    if (len == entry.LastOffset)
                    {
                        return entry;
                    }

                    fs.Seek(entry.LastOffset, SeekOrigin.Begin);
                    byte[] buf = new byte[TokenReadChunkBytes];
                    using (MemoryStream lineBuf = new MemoryStream(4096))
                    {
                        while (true)
                        {
                            int read = fs.Read(buf, 0, buf.Length);
                            if (read <= 0) break;

                            int segStart = 0;
                            for (int i = 0; i < read; i++)
                            {
                                if (buf[i] == (byte)'\n')
                                {
                                    int segLen = i - segStart;
                                    int prevBufLen = (int)lineBuf.Length;
                                    string line;
                                    if (prevBufLen > 0)
                                    {
                                        if (segLen > 0) lineBuf.Write(buf, segStart, segLen);
                                        line = Encoding.UTF8.GetString(lineBuf.GetBuffer(), 0, (int)lineBuf.Length);
                                        lineBuf.SetLength(0);
                                    }
                                    else
                                    {
                                        line = segLen > 0 ? Encoding.UTF8.GetString(buf, segStart, segLen) : "";
                                    }
                                    entry.LastOffset += prevBufLen + segLen + 1;
                                    segStart = i + 1;

                                    if (line.Length > 0)
                                    {
                                        ProcessTranscriptLine(entry, line, nowUtc);
                                    }
                                }
                            }

                            if (segStart < read)
                            {
                                lineBuf.Write(buf, segStart, read - segStart);
                            }
                        }
                    }
                    // Trailing bytes without '\n' are intentionally not added to LastOffset
                    // so they will be re-read once the line finishes writing.
                }
            }
            catch
            {
                return entry;
            }

            return entry;
        }

        private static void ProcessTranscriptLine(TranscriptCacheEntry entry, string rawLine, DateTime nowUtc)
        {
            string line = rawLine.Trim();
            if (line.Length < 2 || line[0] != '{' || line[line.Length - 1] != '}') return;

            bool maybePlanner = line.IndexOf("\"PLANNER_RESPONSE\"", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                (line.IndexOf("\"input_tokens\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 line.IndexOf("\"output_tokens\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 line.IndexOf("\"cache_read_tokens\"", StringComparison.OrdinalIgnoreCase) >= 0);

            bool maybeUserInput = line.IndexOf("\"USER_INPUT\"", StringComparison.OrdinalIgnoreCase) >= 0;

            bool maybeQuota = line.IndexOf("\"SYSTEM_MESSAGE\"", StringComparison.OrdinalIgnoreCase) >= 0 &&
                              line.IndexOf("[quota] model ", StringComparison.OrdinalIgnoreCase) >= 0;

            if (!maybePlanner && !maybeUserInput && !maybeQuota) return;

            string lineType = JsonMini.ExtractString(line, "type") ?? "";
            if (maybeUserInput && string.Equals(lineType, "USER_INPUT", StringComparison.OrdinalIgnoreCase))
            {
                entry.RoundInputTokens = 0;
                entry.RoundOutputTokens = 0;
                entry.RoundCacheReadTokens = 0;
                entry.RoundSteps = 0;
                string createdRaw = JsonMini.ExtractString(line, "created_at");
                DateTime parsedUtc;
                if (!string.IsNullOrEmpty(createdRaw) &&
                    DateTime.TryParse(createdRaw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsedUtc))
                {
                    entry.RoundStartedUtc = parsedUtc;
                }
                else
                {
                    entry.RoundStartedUtc = nowUtc;
                }
            }
            else if (maybePlanner && string.Equals(lineType, "PLANNER_RESPONSE", StringComparison.OrdinalIgnoreCase))
            {
                long inp = ExtractTopLevelJsonLong(line, "input_tokens");
                long cache = ExtractTopLevelJsonLong(line, "cache_read_tokens");
                long outp = ExtractTopLevelJsonLong(line, "output_tokens");
                if (inp > 0) entry.InputTokens += inp;
                if (cache > 0) entry.CacheReadTokens += cache;
                if (outp > 0) entry.OutputTokens += outp;
                entry.PlannerSteps++;

                if (inp > 0 || cache > 0 || outp > 0)
                {
                    entry.LastStepInput = inp > 0 ? inp : 0;
                    entry.LastStepCacheRead = cache > 0 ? cache : 0;
                    entry.LastStepOutput = outp > 0 ? outp : 0;
                }
                if (inp > 0) entry.RoundInputTokens += inp;
                if (outp > 0) entry.RoundOutputTokens += outp;
                if (cache > 0) entry.RoundCacheReadTokens += cache;
                entry.RoundSteps++;

                string createdRaw = JsonMini.ExtractString(line, "created_at");
                DateTime parsedUtc;
                if (!string.IsNullOrEmpty(createdRaw) &&
                    DateTime.TryParse(createdRaw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsedUtc))
                {
                    entry.LastStepUtc = parsedUtc;
                }
                else
                {
                    entry.LastStepUtc = nowUtc;
                }
                if (entry.RoundStartedUtc == DateTime.MinValue)
                {
                    entry.RoundStartedUtc = entry.LastStepUtc;
                }
            }
            else if (maybeQuota && string.Equals(lineType, "SYSTEM_MESSAGE", StringComparison.OrdinalIgnoreCase))
            {
                string content = JsonMini.ExtractString(line, "content");
                string model;
                int pct;
                string resetsAtIso;
                DateTime resetsAtUtc;
                DateTime seenUtc;
                if (TryParseQuotaWarning(content, line, nowUtc, out model, out pct, out resetsAtIso, out resetsAtUtc, out seenUtc))
                {
                    if (!entry.HasQuota || seenUtc >= entry.QuotaSeenUtc)
                    {
                        entry.HasQuota = true;
                        entry.QuotaModel = model;
                        entry.QuotaPct = pct;
                        entry.QuotaResetsAt = resetsAtIso;
                        entry.QuotaResetsAtUtc = resetsAtUtc;
                        entry.QuotaSeenUtc = seenUtc;
                    }
                }
            }
        }

        private static bool TryParseQuotaWarning(
            string content,
            string line,
            DateTime nowUtc,
            out string model,
            out int pct,
            out string resetsAtIso,
            out DateTime resetsAtUtc,
            out DateTime seenUtc)
        {
            model = "";
            pct = 100;
            resetsAtIso = "";
            resetsAtUtc = DateTime.MinValue;
            seenUtc = nowUtc;

            if (string.IsNullOrEmpty(content)) return false;

            string[] lines = content.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            bool afterSystemTag = false;
            const string prefix = "[quota] model ";
            const string marker = " is low on quota (";
            const string resetMarker = "resets at ";

            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0) continue;
                if (string.Equals(t, "<SYSTEM_MESSAGE>", StringComparison.OrdinalIgnoreCase))
                {
                    afterSystemTag = true;
                    continue;
                }

                if (afterSystemTag && t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    int markerIdx = t.IndexOf(marker, prefix.Length, StringComparison.OrdinalIgnoreCase);
                    if (markerIdx <= prefix.Length)
                    {
                        afterSystemTag = false;
                        continue;
                    }
                    string parsedModel = t.Substring(prefix.Length, markerIdx - prefix.Length).Trim();
                    int pctStart = markerIdx + marker.Length;
                    int pctEnd = t.IndexOf('%', pctStart);
                    if (pctEnd <= pctStart)
                    {
                        afterSystemTag = false;
                        continue;
                    }
                    int parsedPct;
                    if (!int.TryParse(t.Substring(pctStart, pctEnd - pctStart).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedPct))
                    {
                        afterSystemTag = false;
                        continue;
                    }
                    if (parsedPct < 0) parsedPct = 0;
                    if (parsedPct > 100) parsedPct = 100;

                    int resetIdx = t.IndexOf(resetMarker, pctEnd, StringComparison.OrdinalIgnoreCase);
                    if (resetIdx < 0)
                    {
                        afterSystemTag = false;
                        continue;
                    }
                    int resetStart = resetIdx + resetMarker.Length;
                    int resetEnd = resetStart;
                    while (resetEnd < t.Length)
                    {
                        char c = t[resetEnd];
                        if (c == ')' || c == ' ' || c == '\t' || c == ',') break;
                        resetEnd++;
                    }
                    if (resetEnd <= resetStart)
                    {
                        afterSystemTag = false;
                        continue;
                    }
                    string parsedIso = t.Substring(resetStart, resetEnd - resetStart).Trim();
                    DateTimeOffset dto;
                    if (!DateTimeOffset.TryParse(parsedIso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dto))
                    {
                        afterSystemTag = false;
                        continue;
                    }

                    string createdAtStr = JsonMini.ExtractString(line, "created_at");
                    DateTimeOffset createdDto;
                    if (!string.IsNullOrEmpty(createdAtStr) &&
                        DateTimeOffset.TryParse(createdAtStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out createdDto))
                    {
                        seenUtc = createdDto.UtcDateTime;
                    }

                    model = parsedModel;
                    pct = parsedPct;
                    resetsAtIso = parsedIso;
                    resetsAtUtc = dto.UtcDateTime;
                    return true;
                }

                afterSystemTag = false;
            }
            return false;
        }

        private static void PruneTranscriptCache(DateTime nowUtc)
        {
            if ((nowUtc - LastCachePruneUtc).TotalSeconds < CachePruneIntervalSeconds) return;
            LastCachePruneUtc = nowUtc;

            if (TranscriptCache.Count > 0)
            {
                List<string> staleKeys = null;
                foreach (KeyValuePair<string, TranscriptCacheEntry> kv in TranscriptCache)
                {
                    if ((nowUtc - kv.Value.LastTouchedUtc).TotalMinutes > CacheEntryMaxAgeMinutes)
                    {
                        if (staleKeys == null) staleKeys = new List<string>();
                        staleKeys.Add(kv.Key);
                    }
                }
                if (staleKeys != null)
                {
                    for (int i = 0; i < staleKeys.Count; i++)
                    {
                        TranscriptCache.Remove(staleKeys[i]);
                    }
                }
            }

            if (SwarmMembersFileCache.Count > 64)
            {
                List<string> missingSwarms = null;
                foreach (string key in SwarmMembersFileCache.Keys)
                {
                    if (!File.Exists(key))
                    {
                        if (missingSwarms == null) missingSwarms = new List<string>();
                        missingSwarms.Add(key);
                    }
                }
                if (missingSwarms != null)
                {
                    for (int i = 0; i < missingSwarms.Count; i++)
                    {
                        SwarmMembersFileCache.Remove(missingSwarms[i]);
                    }
                }
            }
        }

        private static string FormatCompactTokens(long total)
        {
            if (total <= 0) return "0";
            if (total < 1000) return total.ToString(CultureInfo.InvariantCulture);
            if (total < 1000000)
            {
                long k = (long)Math.Round(total / 1000.0);
                if (k >= 1000) return "1.0M";
                return k.ToString(CultureInfo.InvariantCulture) + "k";
            }
            double m = total / 1000000.0;
            return m.ToString("0.0", CultureInfo.InvariantCulture) + "M";
        }

        private static long ExtractTopLevelJsonLong(string jsonObj, string key)
        {
            if (string.IsNullOrEmpty(jsonObj) || string.IsNullOrEmpty(key)) return 0;
            int len = jsonObj.Length;
            int idx = 0;
            while (idx < len && char.IsWhiteSpace(jsonObj[idx])) idx++;
            if (idx >= len || jsonObj[idx] != '{') return 0;
            idx++;

            while (idx < len)
            {
                while (idx < len && (char.IsWhiteSpace(jsonObj[idx]) || jsonObj[idx] == ',')) idx++;
                if (idx >= len || jsonObj[idx] == '}') break;
                if (jsonObj[idx] != '"') break;

                int endKeyQuote;
                string k = JsonMini.DecodeStringAt(jsonObj, idx, out endKeyQuote);
                if (endKeyQuote < 0) break;
                idx = endKeyQuote + 1;

                while (idx < len && char.IsWhiteSpace(jsonObj[idx])) idx++;
                if (idx >= len || jsonObj[idx] != ':') break;
                idx++;
                while (idx < len && char.IsWhiteSpace(jsonObj[idx])) idx++;
                if (idx >= len) break;

                if (string.Equals(k, key, StringComparison.Ordinal))
                {
                    int start = idx;
                    if (jsonObj[idx] == '-') idx++;
                    while (idx < len && jsonObj[idx] >= '0' && jsonObj[idx] <= '9') idx++;
                    if (idx == start || (idx == start + 1 && jsonObj[start] == '-')) return 0;
                    long val;
                    if (long.TryParse(jsonObj.Substring(start, idx - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                    {
                        return val;
                    }
                    return 0;
                }

                char vc = jsonObj[idx];
                if (vc == '"')
                {
                    int endValQ;
                    JsonMini.DecodeStringAt(jsonObj, idx, out endValQ);
                    if (endValQ < 0) break;
                    idx = endValQ + 1;
                }
                else if (vc == '{')
                {
                    int endObj = JsonMini.FindBalancedEnd(jsonObj, idx, '{', '}');
                    if (endObj < 0) break;
                    idx = endObj + 1;
                }
                else if (vc == '[')
                {
                    int endArr = JsonMini.FindBalancedEnd(jsonObj, idx, '[', ']');
                    if (endArr < 0) break;
                    idx = endArr + 1;
                }
                else
                {
                    while (idx < len && jsonObj[idx] != ',' && jsonObj[idx] != '}') idx++;
                }
            }
            return 0;
        }

        private static AgentInfo CloneAgentAsWorker(AgentInfo src)
        {
            AgentInfo copy = new AgentInfo();
            copy.Id = src.Id;
            copy.Model = src.Model;
            copy.Action = src.Action;
            copy.Label = src.Label;
            copy.LastActivityUtc = src.LastActivityUtc;
            copy.IsPrimary = false;
            copy.Role = "worker";
            copy.GroupId = src.GroupId;
            copy.GroupTitle = src.GroupTitle;
            copy.Project = src.Project;
            copy.IsSwarm = false;
            copy.IsAutomation = src.IsAutomation;
            copy.IsSideQuestion = src.IsSideQuestion;

            if (src.IsAutomation)
            {
                copy.Name = !string.IsNullOrEmpty(src.Name) ? src.Name : CleanDisplayName(!string.IsNullOrEmpty(src.GroupTitle) ? src.GroupTitle : "Automatización");
                copy.RawName = !string.IsNullOrEmpty(src.RawName) ? src.RawName : "automation";
            }
            else
            {
                string workerTitle = (!string.IsNullOrEmpty(src.GroupTitle) &&
                                      !string.Equals(src.GroupTitle, "Antigravity", StringComparison.OrdinalIgnoreCase))
                    ? src.GroupTitle
                    : "Sesión activa";
                copy.Name = CleanDisplayName(workerTitle);
                string shortId = (!string.IsNullOrEmpty(src.Id) && src.Id.Length > 8) ? src.Id.Substring(0, 8) : (src.Id ?? "");
                copy.RawName = shortId.Length > 0 ? ("session-" + shortId) : "session";
            }
            return copy;
        }

        private static bool HasRecentRunningTask(string brainDir, string convId, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(brainDir) || string.IsNullOrEmpty(convId)) return false;
            string tasksDir = Path.Combine(Path.Combine(Path.Combine(brainDir, convId), ".system_generated"), "tasks");
            if (!Directory.Exists(tasksDir)) return false;
            try
            {
                string[] files = Directory.GetFiles(tasksDir);
                for (int i = 0; i < files.Length; i++)
                {
                    DateTime wt = File.GetLastWriteTimeUtc(files[i]);
                    if ((nowUtc - wt).TotalSeconds <= 25.0) return true;
                }
            }
            catch { }
            return false;
        }

        private static void LoadAnnotationsMetadata(string annotationsDir, out Dictionary<string, string> convTitles, out HashSet<string> sideQuestionIds)
        {
            convTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            sideQuestionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(annotationsDir) || !Directory.Exists(annotationsDir)) return;

            string[] files;
            try { files = Directory.GetFiles(annotationsDir, "*.pbtxt"); }
            catch { return; }

            HashSet<string> seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                seenFiles.Add(f);
                string convId = Path.GetFileNameWithoutExtension(f);
                if (string.IsNullOrEmpty(convId)) continue;

                FileInfo fi;
                try
                {
                    fi = new FileInfo(f);
                    if (!fi.Exists) continue;
                }
                catch { continue; }

                DateTime writeUtc = fi.LastWriteTimeUtc;
                long fLen = fi.Length;

                AnnotationFileCacheEntry cached;
                if (!AnnotationFileCache.TryGetValue(f, out cached) ||
                    cached.LastWriteUtc != writeUtc ||
                    cached.Length != fLen)
                {
                    string content;
                    try { content = ReadFileShared(f, 65536); }
                    catch { continue; }

                    cached = new AnnotationFileCacheEntry();
                    cached.LastWriteUtc = writeUtc;
                    cached.Length = fLen;
                    if (!string.IsNullOrEmpty(content))
                    {
                        string title = ExtractPbtxtString(content, "title");
                        cached.Title = !string.IsNullOrEmpty(title) ? CleanAnnotationTitle(title) : "";
                        cached.SideQuestionIds = ExtractAllPbtxtStrings(content, "side_question_cascade_ids");
                    }
                    AnnotationFileCache[f] = cached;
                }

                if (!string.IsNullOrEmpty(cached.Title))
                {
                    convTitles[convId] = cached.Title;
                }
                for (int s = 0; s < cached.SideQuestionIds.Count; s++)
                {
                    if (!string.IsNullOrEmpty(cached.SideQuestionIds[s]))
                    {
                        sideQuestionIds.Add(cached.SideQuestionIds[s]);
                    }
                }
            }

            if (AnnotationFileCache.Count > seenFiles.Count)
            {
                List<string> stale = new List<string>();
                foreach (string key in AnnotationFileCache.Keys)
                {
                    if (!seenFiles.Contains(key)) stale.Add(key);
                }
                for (int i = 0; i < stale.Count; i++)
                {
                    AnnotationFileCache.Remove(stale[i]);
                }
            }
        }

        private static string CleanAnnotationTitle(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            if (s.Length > 48) s = s.Substring(0, 45).TrimEnd() + "...";
            return s;
        }

        private static string ExtractPbtxtString(string content, string fieldName)
        {
            List<string> all = ExtractAllPbtxtStrings(content, fieldName);
            return all.Count > 0 ? all[0] : "";
        }

        private static List<string> ExtractAllPbtxtStrings(string content, string fieldName)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrEmpty(content) || string.IsNullOrEmpty(fieldName)) return results;

            int len = content.Length;
            int flen = fieldName.Length;
            int pos = 0;
            while (pos <= len - flen - 2)
            {
                int found = content.IndexOf(fieldName, pos, StringComparison.Ordinal);
                if (found < 0) break;
                pos = found + flen;

                if (found > 0)
                {
                    char prev = content[found - 1];
                    if (prev != ' ' && prev != '\t' && prev != '\n' && prev != '\r' && prev != '{' && prev != ';')
                    {
                        continue;
                    }
                }

                int p = pos;
                while (p < len && (content[p] == ' ' || content[p] == '\t')) p++;
                if (p >= len || content[p] != ':') continue;
                p++;
                while (p < len && (content[p] == ' ' || content[p] == '\t')) p++;
                if (p >= len || content[p] != '"') continue;

                int endQ;
                string decoded = JsonMini.DecodeStringAt(content, p, out endQ);
                if (endQ >= 0)
                {
                    if (!string.IsNullOrEmpty(decoded)) results.Add(decoded);
                    pos = endQ + 1;
                }
            }
            return results;
        }

        private static void ScanSidecarAutomations(string geminiDir, string agDir, DateTime nowUtc, List<AgentInfo> allActive)
        {
            string sidecarsDir = Path.Combine(Path.Combine(geminiDir, "config"), "sidecars");
            string sidecarDataRoot = Path.Combine(agDir, "sidecar_data");
            if (!Directory.Exists(sidecarsDir) || !Directory.Exists(sidecarDataRoot)) return;

            string[] dirs;
            try { dirs = Directory.GetDirectories(sidecarsDir); }
            catch { return; }

            for (int i = 0; i < dirs.Length; i++)
            {
                string sDir = dirs[i];
                string sidecarId = Path.GetFileName(sDir);
                if (string.IsNullOrEmpty(sidecarId)) continue;
                if (string.Equals(sidecarId, "swarm_board", StringComparison.OrdinalIgnoreCase)) continue;

                string jsonPath = Path.Combine(sDir, "sidecar.json");
                if (!File.Exists(jsonPath)) continue;

                string json;
                try { json = ReadFileShared(jsonPath, 32768); }
                catch { continue; }

                string displayName = JsonMini.ExtractString(json, "display_name");
                if (string.IsNullOrEmpty(displayName)) displayName = sidecarId;

                string dataDir = Path.Combine(sidecarDataRoot, sidecarId);
                DateTime latestUtc;
                if (!HasRecentFileInDirectory(dataDir, nowUtc, 20.0, 0, out latestUtc)) continue;

                string agentId = "sidecar-" + sidecarId;
                if (ContainsAgentId(allActive, agentId)) continue;

                AgentInfo ai = new AgentInfo();
                ai.Id = agentId;
                ai.Name = CleanDisplayName(displayName);
                ai.RawName = sidecarId;
                ai.Role = "worker";
                ai.Action = "secret";
                ai.Label = "Automatización en curso";
                ai.Model = "Gemini";
                ai.LastActivityUtc = latestUtc;
                ai.IsPrimary = false;
                ai.GroupId = agentId;
                ai.GroupTitle = displayName;
                ai.Project = CleanProjectName(displayName);
                ai.IsSwarm = false;
                ai.IsAutomation = true;
                allActive.Add(ai);
            }
        }

        private static bool HasRecentFileInDirectory(string dir, DateTime nowUtc, double maxAgeSec, int depth, out DateTime latestUtc)
        {
            latestUtc = DateTime.MinValue;
            if (depth > 4 || string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;

            bool found = false;
            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    DateTime wt = File.GetLastWriteTimeUtc(files[i]);
                    if ((nowUtc - wt).TotalSeconds <= maxAgeSec && wt > latestUtc)
                    {
                        latestUtc = wt;
                        found = true;
                    }
                }
            }
            catch { }

            try
            {
                string[] subDirs = Directory.GetDirectories(dir);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    DateTime subLatest;
                    if (HasRecentFileInDirectory(subDirs[i], nowUtc, maxAgeSec, depth + 1, out subLatest) && subLatest > latestUtc)
                    {
                        latestUtc = subLatest;
                        found = true;
                    }
                }
            }
            catch { }

            return found;
        }

        private static void ScanStartingWalConversations(
            string agDir,
            string brainDir,
            DateTime nowUtc,
            HashSet<string> knownSwarmMemberIds,
            HashSet<string> sideQuestionIds,
            Dictionary<string, string> convTitles,
            List<AgentInfo> allActive)
        {
            string convsDir = Path.Combine(agDir, "conversations");
            if (!Directory.Exists(convsDir)) return;

            string[] walFiles;
            try { walFiles = Directory.GetFiles(convsDir, "*.db-wal"); }
            catch { return; }

            const string suffix = ".db-wal";
            for (int i = 0; i < walFiles.Length; i++)
            {
                string wf = walFiles[i];
                FileInfo fi;
                try
                {
                    fi = new FileInfo(wf);
                    if (!fi.Exists || fi.Length <= 0) continue;
                }
                catch { continue; }

                DateTime writeUtc = fi.LastWriteTimeUtc;
                if ((nowUtc - writeUtc).TotalSeconds > 12.0) continue;

                string fileName = fi.Name;
                if (fileName.Length <= suffix.Length || !fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                string convId = fileName.Substring(0, fileName.Length - suffix.Length);
                if (string.IsNullOrEmpty(convId)) continue;

                if (knownSwarmMemberIds.Contains(convId)) continue;
                if (ContainsAgentId(allActive, convId)) continue;
                if (sideQuestionIds.Contains(convId)) continue;

                string transPath = GetTranscriptPath(brainDir, convId);
                if (File.Exists(transPath)) continue;

                string title;
                convTitles.TryGetValue(convId, out title);
                string displayTitle = !string.IsNullOrEmpty(title) ? title : "Automatización";

                AgentInfo ai = new AgentInfo();
                ai.Id = convId;
                ai.Name = CleanDisplayName(displayTitle);
                ai.RawName = convId;
                ai.Role = "worker";
                ai.Action = "thinking";
                ai.Label = "Iniciando automatización...";
                ai.Model = "Gemini";
                ai.LastActivityUtc = writeUtc;
                ai.IsPrimary = false;
                ai.GroupId = convId;
                ai.GroupTitle = displayTitle;
                ai.Project = CleanProjectName(displayTitle);
                ai.IsSwarm = false;
                ai.IsAutomation = true;
                allActive.Add(ai);
            }
        }

        private static List<AgentInfo> SelectPrimaryGroup(List<AgentInfo> allActive)
        {
            Dictionary<string, List<AgentInfo>> byGroup = new Dictionary<string, List<AgentInfo>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < allActive.Count; i++)
            {
                AgentInfo a = allActive[i];
                string gid = string.IsNullOrEmpty(a.GroupId) ? a.Id : a.GroupId;
                List<AgentInfo> list;
                if (!byGroup.TryGetValue(gid, out list))
                {
                    list = new List<AgentInfo>();
                    byGroup[gid] = list;
                }
                list.Add(a);
            }

            List<AgentInfo> best = null;
            int bestScore = -1;
            DateTime bestTime = DateTime.MinValue;

            foreach (KeyValuePair<string, List<AgentInfo>> kv in byGroup)
            {
                List<AgentInfo> g = kv.Value;
                DateTime latest = DateTime.MinValue;
                bool isSwarm = false;
                bool hasNonSideQuestion = false;
                for (int i = 0; i < g.Count; i++)
                {
                    if (g[i].LastActivityUtc > latest) latest = g[i].LastActivityUtc;
                    if (g[i].IsSwarm) isSwarm = true;
                    if (!g[i].IsSideQuestion) hasNonSideQuestion = true;
                }
                int score = g.Count * 10 + (isSwarm ? 5 : 0) + (hasNonSideQuestion ? 100 : 0);
                if (best == null || score > bestScore || (score == bestScore && latest > bestTime))
                {
                    best = g;
                    bestScore = score;
                    bestTime = latest;
                }
            }
            return best ?? new List<AgentInfo>();
        }

        private static int CompareAgentsQueenFirst(AgentInfo a, AgentInfo b)
        {
            if (a.IsPrimary != b.IsPrimary) return a.IsPrimary ? -1 : 1;
            int c = b.LastActivityUtc.CompareTo(a.LastActivityUtc);
            if (c != 0) return c;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        private static bool ContainsAgentId(List<AgentInfo> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string GetTranscriptPath(string brainDir, string convId)
        {
            return Path.Combine(Path.Combine(Path.Combine(Path.Combine(brainDir, convId), ".system_generated"), "logs"), "transcript.jsonl");
        }

        private static string ReadFileShared(string path, int maxBytes)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                int toRead = (int)(len < maxBytes ? len : maxBytes);
                if (toRead <= 0) return "";
                byte[] buf = new byte[toRead];
                int read = 0;
                while (read < toRead)
                {
                    int r = fs.Read(buf, read, toRead - read);
                    if (r <= 0) break;
                    read += r;
                }
                return Encoding.UTF8.GetString(buf, 0, read);
            }
        }

        private static string ReadTailShared(string path, int maxBytes, out bool truncatedStart)
        {
            truncatedStart = false;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                if (len <= 0) return "";
                int toRead = (int)(len < maxBytes ? len : maxBytes);
                if (len > toRead)
                {
                    fs.Seek(-toRead, SeekOrigin.End);
                    truncatedStart = true;
                }
                byte[] buf = new byte[toRead];
                int read = 0;
                while (read < toRead)
                {
                    int r = fs.Read(buf, read, toRead - read);
                    if (r <= 0) break;
                    read += r;
                }
                return Encoding.UTF8.GetString(buf, 0, read);
            }
        }

        private static List<SwarmMemberEntry> ParseSwarmMembers(string json)
        {
            List<SwarmMemberEntry> result = new List<SwarmMemberEntry>();
            string membersObj = JsonMini.ExtractObject(json, "members");
            if (string.IsNullOrEmpty(membersObj))
            {
                // Fallback if members were an array in another version
                List<string> arrObjs = JsonMini.ExtractArrayObjects(json, "members");
                for (int i = 0; i < arrObjs.Count; i++)
                {
                    SwarmMemberEntry entry = ParseSingleMember(arrObjs[i], null);
                    if (entry != null) result.Add(entry);
                }
                return result;
            }

            // Parse object entries: "name": { ... }
            int len = membersObj.Length;
            int idx = 0;
            while (idx < len && membersObj[idx] != '{') idx++;
            if (idx >= len) return result;
            idx++;

            while (idx < len)
            {
                while (idx < len && (char.IsWhiteSpace(membersObj[idx]) || membersObj[idx] == ',')) idx++;
                if (idx >= len || membersObj[idx] == '}') break;
                if (membersObj[idx] != '"') break;

                int endKeyQuote;
                string keyName = JsonMini.DecodeStringAt(membersObj, idx, out endKeyQuote);
                if (endKeyQuote < 0) break;
                idx = endKeyQuote + 1;

                while (idx < len && char.IsWhiteSpace(membersObj[idx])) idx++;
                if (idx >= len || membersObj[idx] != ':') break;
                idx++;
                while (idx < len && char.IsWhiteSpace(membersObj[idx])) idx++;
                if (idx >= len) break;

                if (membersObj[idx] == '{')
                {
                    int endObj = JsonMini.FindBalancedEnd(membersObj, idx, '{', '}');
                    if (endObj < 0) break;
                    string objStr = membersObj.Substring(idx, endObj - idx + 1);
                    SwarmMemberEntry entry = ParseSingleMember(objStr, keyName);
                    if (entry != null) result.Add(entry);
                    idx = endObj + 1;
                }
                else
                {
                    break;
                }
            }
            return result;
        }

        private static SwarmMemberEntry ParseSingleMember(string obj, string fallbackName)
        {
            if (string.IsNullOrEmpty(obj)) return null;
            SwarmMemberEntry e = new SwarmMemberEntry();
            string name = JsonMini.ExtractString(obj, "name");
            e.Name = !string.IsNullOrEmpty(name) ? name : (fallbackName ?? "");
            e.ConversationId = JsonMini.ExtractString(obj, "conversation_id") ?? "";
            e.Role = JsonMini.ExtractString(obj, "role") ?? "worker";
            e.Phase = JsonMini.ExtractString(obj, "phase") ?? "";
            e.WakeMode = JsonMini.ExtractString(obj, "wake_mode") ?? "";
            e.Killed = JsonMini.ExtractBool(obj, "killed", false);
            e.Model = JsonMini.ExtractString(obj, "model") ?? "";
            if (string.IsNullOrEmpty(e.ConversationId)) return null;
            return e;
        }

        private static TranscriptState AnalyzeTranscriptTail(string path, DateTime nowUtc, bool allowRecentSwarmRunning, bool hasRecentRunningTask)
        {
            TranscriptState st = new TranscriptState();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                if (hasRecentRunningTask)
                {
                    st.HasRunningBgTask = true;
                    st.IsActive = true;
                    st.Action = "waiting";
                    st.Label = "Esperando tarea...";
                }
                return st;
            }

            DateTime lastWriteUtc;
            try { lastWriteUtc = File.GetLastWriteTimeUtc(path); }
            catch
            {
                if (hasRecentRunningTask)
                {
                    st.HasRunningBgTask = true;
                    st.IsActive = true;
                    st.Action = "waiting";
                    st.Label = "Esperando tarea...";
                }
                return st;
            }

            st.Exists = true;
            st.LastWriteUtc = lastWriteUtc;
            double fileAgeSec = (nowUtc - lastWriteUtc).TotalSeconds;
            if (fileAgeSec < 0) fileAgeSec = 0;

            bool truncated;
            string tail;
            try
            {
                tail = ReadTailShared(path, TailBytes, out truncated);
            }
            catch
            {
                st.HasRunningBgTask = hasRecentRunningTask;
                st.IsActive = (fileAgeSec <= 30.0) || allowRecentSwarmRunning || hasRecentRunningTask;
                if (hasRecentRunningTask)
                {
                    st.Action = "waiting";
                    st.Label = "Esperando tarea...";
                }
                return st;
            }

            if (string.IsNullOrEmpty(tail))
            {
                st.HasRunningBgTask = hasRecentRunningTask;
                st.IsActive = allowRecentSwarmRunning || hasRecentRunningTask;
                if (hasRecentRunningTask)
                {
                    st.Action = "waiting";
                    st.Label = "Esperando tarea...";
                }
                return st;
            }

            if (truncated)
            {
                int firstNl = tail.IndexOf('\n');
                if (firstNl >= 0 && firstNl + 1 < tail.Length)
                {
                    tail = tail.Substring(firstNl + 1);
                }
                else
                {
                    tail = "";
                }
            }

            string[] lines = tail.Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0)
            {
                st.HasRunningBgTask = hasRecentRunningTask;
                st.IsActive = allowRecentSwarmRunning || hasRecentRunningTask;
                if (hasRecentRunningTask)
                {
                    st.Action = "waiting";
                    st.Label = "Esperando tarea...";
                }
                return st;
            }

            string latestModel = "";
            string lastLineType = "";
            bool seenMostRecentPlanner = false;
            bool seenNewInputAfterPlanner = false;
            bool seenAnyGeneric = false;
            bool lastPlannerHasContentNoTools = false;
            bool lastActionFound = false;
            bool lastToolWasSwarmWait = false;
            bool lastToolIsPendingRunCommand = false;
            bool hasRunningBgTask = false;
            bool seenTaskFinishedNoId = false;
            HashSet<string> finishedTaskIds = null;
            bool hasError = false;
            string errorLabel = "";
            string bestAction = "thinking";
            string bestLabel = "Pensando...";
            bool hasAnyToolCall = false;

            int scanned = 0;
            for (int i = lines.Length - 1; i >= 0 && scanned < 14; i--)
            {
                string line = lines[i].Trim();
                if (line.Length < 2 || line[0] != '{' || line[line.Length - 1] != '}') continue;
                scanned++;

                string lineType = JsonMini.ExtractString(line, "type") ?? "";
                if (lastLineType.Length == 0 && lineType.Length > 0)
                {
                    lastLineType = lineType;
                }

                if (latestModel.Length == 0 && string.Equals(lineType, "PLANNER_RESPONSE", StringComparison.OrdinalIgnoreCase))
                {
                    string m = JsonMini.ExtractString(line, "model");
                    if (!string.IsNullOrEmpty(m)) latestModel = FormatModelName(m);
                }

                if (string.Equals(lineType, "PLANNER_RESPONSE", StringComparison.OrdinalIgnoreCase))
                {
                    List<string> tcs = JsonMini.ExtractArrayObjects(line, "tool_calls");
                    if (tcs.Count > 0)
                    {
                        hasAnyToolCall = true;
                        bool isWaitOnly;
                        bool lastToolIsSwarmWait;
                        bool hasRunCommand;
                        string act;
                        string lbl;
                        ExtractActionFromToolCalls(tcs, out act, out lbl, out isWaitOnly, out lastToolIsSwarmWait, out hasRunCommand);
                        if (!seenMostRecentPlanner)
                        {
                            seenMostRecentPlanner = true;
                            if (!seenNewInputAfterPlanner)
                            {
                                if (isWaitOnly || lastToolIsSwarmWait)
                                {
                                    lastToolWasSwarmWait = true;
                                }
                                else if (hasRunCommand && !seenAnyGeneric)
                                {
                                    lastToolIsPendingRunCommand = true;
                                }
                            }
                        }
                        if (!lastActionFound)
                        {
                            bestAction = act;
                            bestLabel = lbl;
                            lastActionFound = true;
                        }
                    }
                    else
                    {
                        string content = JsonMini.ExtractString(line, "content");
                        if (!string.IsNullOrEmpty(content))
                        {
                            if (!seenMostRecentPlanner)
                            {
                                seenMostRecentPlanner = true;
                                if (!seenNewInputAfterPlanner && !seenAnyGeneric)
                                {
                                    lastPlannerHasContentNoTools = true;
                                }
                            }
                            if (!lastActionFound)
                            {
                                lastActionFound = true;
                            }
                        }
                    }
                }
                else if (string.Equals(lineType, "USER_INPUT", StringComparison.OrdinalIgnoreCase))
                {
                    if (!seenMostRecentPlanner)
                    {
                        seenNewInputAfterPlanner = true;
                    }
                    if (!lastActionFound)
                    {
                        bestAction = "thinking";
                        bestLabel = "Pensando...";
                        lastActionFound = true;
                    }
                }
                else if (string.Equals(lineType, "SYSTEM_MESSAGE", StringComparison.OrdinalIgnoreCase))
                {
                    string sysContent = JsonMini.ExtractString(line, "content") ?? "";
                    string finishedTid;
                    bool isTaskFinished = IsTaskFinishedSystemMessage(sysContent, out finishedTid);
                    if (isTaskFinished)
                    {
                        if (!string.IsNullOrEmpty(finishedTid))
                        {
                            if (finishedTaskIds == null) finishedTaskIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            finishedTaskIds.Add(finishedTid);
                        }
                        else
                        {
                            seenTaskFinishedNoId = true;
                        }
                    }

                    if (!seenMostRecentPlanner && !hasError && fileAgeSec <= 90.0)
                    {
                        string detectedErr;
                        if (TryDetectSystemError(sysContent, out detectedErr))
                        {
                            hasError = true;
                            errorLabel = detectedErr;
                            if (!lastActionFound)
                            {
                                bestAction = "error";
                                bestLabel = detectedErr;
                                lastActionFound = true;
                            }
                        }
                    }

                    // Treat non-passive, non-finished SYSTEM_MESSAGE at the start of a turn/automation as active input.
                    // Ignore passive notifications ([quota], [board]) and finished messages so they do not wake resting agents.
                    if (!IsPassiveSystemMessage(sysContent) && !isTaskFinished)
                    {
                        bool isActiveSystemPrompt = (sysContent.IndexOf("[Message] timestamp=", StringComparison.Ordinal) >= 0) ||
                                                    (!seenMostRecentPlanner && fileAgeSec <= 90.0);
                        if (isActiveSystemPrompt)
                        {
                            if (!seenMostRecentPlanner)
                            {
                                seenNewInputAfterPlanner = true;
                            }
                            if (!lastActionFound)
                            {
                                bestAction = "thinking";
                                bestLabel = "Pensando...";
                                lastActionFound = true;
                            }
                        }
                    }
                }
                else if (string.Equals(lineType, "GENERIC", StringComparison.OrdinalIgnoreCase))
                {
                    seenAnyGeneric = true;
                    if (scanned <= 8 && !hasRunningBgTask && !seenTaskFinishedNoId)
                    {
                        string genStatus = JsonMini.ExtractString(line, "status") ?? "";
                        if (string.Equals(genStatus, "RUNNING", StringComparison.OrdinalIgnoreCase))
                        {
                            string genContent = JsonMini.ExtractString(line, "content") ?? "";
                            string startedTid = ExtractRunningTaskId(genContent);
                            if (startedTid.Length == 0 || finishedTaskIds == null || !finishedTaskIds.Contains(startedTid))
                            {
                                hasRunningBgTask = true;
                            }
                        }
                    }
                    if (!seenMostRecentPlanner && !hasError && fileAgeSec <= 45.0)
                    {
                        string genErr;
                        if (TryDetectGenericError(line, out genErr))
                        {
                            hasError = true;
                            errorLabel = genErr;
                            if (!lastActionFound)
                            {
                                bestAction = "error";
                                bestLabel = genErr;
                                lastActionFound = true;
                            }
                        }
                    }
                }
            }

            if (!hasError && lastToolIsPendingRunCommand && !hasRunningBgTask && !hasRecentRunningTask && fileAgeSec > 55.0 && fileAgeSec <= 90.0)
            {
                hasError = true;
                errorLabel = "Comando trabado";
            }

            bool activeBgTask = (hasRunningBgTask && fileAgeSec <= 180.0) || hasRecentRunningTask;

            st.Model = !string.IsNullOrEmpty(latestModel) ? latestModel : "Gemini";
            st.Project = DetectProjectFromTranscriptTail(tail);
            st.LastLineType = lastLineType;
            st.LastPlannerHasContentNoTools = lastPlannerHasContentNoTools;
            st.HasAnyToolCall = hasAnyToolCall;
            st.HasRunningBgTask = activeBgTask;

            if (hasError && fileAgeSec <= 90.0)
            {
                st.HasError = true;
                st.ErrorLabel = TrimLabel(errorLabel.Length > 0 ? errorLabel : "Error / trabada");
                st.WaitingOnSwarm = false;
                st.Action = "error";
                st.Label = st.ErrorLabel;
                st.IsActive = true;
                return st;
            }

            st.WaitingOnSwarm = lastToolWasSwarmWait;
            st.Action = bestAction;
            st.Label = TrimLabel(bestLabel);

            if (activeBgTask)
            {
                st.IsActive = true;
                if (string.IsNullOrEmpty(st.Action) || st.Action == "thinking" || st.Action == "coordinating")
                {
                    st.Action = "waiting";
                }
                st.Label = "Esperando tarea...";
            }
            else if (lastToolWasSwarmWait)
            {
                st.IsActive = false;
            }
            else if (lastPlannerHasContentNoTools)
            {
                st.IsActive = false;
            }
            else
            {
                double maxIdleSec = 35.0;
                if (seenNewInputAfterPlanner || seenAnyGeneric || !seenMostRecentPlanner)
                {
                    maxIdleSec = 150.0;
                }
                else if (lastToolIsPendingRunCommand)
                {
                    maxIdleSec = 120.0;
                }
                st.IsActive = (fileAgeSec <= maxIdleSec);
            }

            return st;
        }

        private static bool IsPassiveSystemMessage(string content)
        {
            if (string.IsNullOrEmpty(content)) return true;
            if (content.IndexOf("[quota]", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (content.IndexOf("[board]", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static bool IsTaskFinishedSystemMessage(string content, out string finishedTaskId)
        {
            finishedTaskId = "";
            if (string.IsNullOrEmpty(content)) return false;
            bool isFinished = (content.IndexOf("finished with result", StringComparison.OrdinalIgnoreCase) >= 0);
            int tidIdx = content.IndexOf("Task id ", StringComparison.OrdinalIgnoreCase);
            if (!isFinished && tidIdx >= 0 && content.IndexOf("finished", tidIdx, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                isFinished = true;
            }
            if (isFinished && tidIdx >= 0)
            {
                int q1 = content.IndexOf('"', tidIdx + 8);
                if (q1 >= 0 && q1 - (tidIdx + 8) <= 4)
                {
                    int q2 = content.IndexOf('"', q1 + 1);
                    if (q2 > q1 + 1)
                    {
                        finishedTaskId = content.Substring(q1 + 1, q2 - q1 - 1).Trim();
                    }
                }
            }
            return isFinished;
        }

        private static string ExtractRunningTaskId(string content)
        {
            if (string.IsNullOrEmpty(content)) return "";
            const string marker = "task id:";
            int idx = content.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            int start = idx + marker.Length;
            while (start < content.Length && (content[start] == ' ' || content[start] == '\t' || content[start] == '"')) start++;
            int end = start;
            while (end < content.Length)
            {
                char c = content[end];
                if (c == '\r' || c == '\n' || c == ' ' || c == '\t' || c == '"' || c == ')') break;
                end++;
            }
            if (end <= start) return "";
            return content.Substring(start, end - start).Trim();
        }

        private static bool TryDetectSystemError(string content, out string errorLabel)
        {
            errorLabel = "";
            if (string.IsNullOrEmpty(content)) return false;
            string lower = content.ToLowerInvariant();
            if (lower.Contains("resource_exhausted") || lower.Contains("code 429") || lower.Contains("quota exhausted"))
            {
                errorLabel = "Cuota agotada";
                return true;
            }
            if (lower.Contains("[stall]"))
            {
                errorLabel = "Error / trabada";
                return true;
            }
            if (lower.Contains("fatal error"))
            {
                errorLabel = "Error fatal";
                return true;
            }
            if (lower.Contains("encountered an error") && !lower.Contains("the subagent "))
            {
                errorLabel = "Error / trabada";
                return true;
            }
            return false;
        }

        private static bool TryDetectGenericError(string line, out string errorLabel)
        {
            errorLabel = "";
            if (string.IsNullOrEmpty(line)) return false;

            if (JsonMini.ExtractBool(line, "is_error", false))
            {
                errorLabel = "Error en herramienta";
                return true;
            }

            string content = JsonMini.ExtractString(line, "content");
            if (!string.IsNullOrEmpty(content) && HasNonZeroCommandExit(content))
            {
                errorLabel = "Error de comando";
                return true;
            }
            return false;
        }

        private static bool HasNonZeroCommandExit(string content)
        {
            const string marker = "Command exited with code ";
            int idx = 0;
            while (idx <= content.Length - marker.Length)
            {
                int found = content.IndexOf(marker, idx, StringComparison.Ordinal);
                if (found < 0) return false;
                bool startOfLine = (found == 0 || content[found - 1] == '\n' || content[found - 1] == '\r');
                int numStart = found + marker.Length;
                if (startOfLine && numStart < content.Length)
                {
                    int p = numStart;
                    if (content[p] == '-') p++;
                    int digitStart = p;
                    while (p < content.Length && content[p] >= '0' && content[p] <= '9') p++;
                    if (p > digitStart)
                    {
                        bool endOk = (p >= content.Length || content[p] == '\r' || content[p] == '\n' || content[p] == '.' || content[p] == ':' || content[p] == ' ');
                        if (endOk)
                        {
                            int code;
                            if (int.TryParse(content.Substring(numStart, p - numStart), NumberStyles.Integer, CultureInfo.InvariantCulture, out code))
                            {
                                if (code != 0) return true;
                            }
                        }
                    }
                }
                idx = found + marker.Length;
            }
            return false;
        }

        private static void ExtractActionFromToolCalls(List<string> toolCalls, out string action, out string label, out bool isWaitOnly, out bool lastToolIsSwarmWait, out bool hasRunCommand)
        {
            action = "thinking";
            label = "Pensando...";
            isWaitOnly = false;
            lastToolIsSwarmWait = false;
            hasRunCommand = false;

            if (toolCalls == null || toolCalls.Count == 0) return;

            string focusText = "";
            string focusAction = "";
            string pairedAction = "";
            string pairedLabel = "";
            string lastToolName = "";
            int nonWaitCount = 0;
            int waitCount = 0;

            for (int i = 0; i < toolCalls.Count; i++)
            {
                string tc = toolCalls[i];
                string toolName = (JsonMini.ExtractString(tc, "name") ?? "").Trim().ToLowerInvariant();
                string argsObj = JsonMini.ExtractObject(tc, "args");
                if (toolName.Length > 0) lastToolName = toolName;
                if (toolName == "run_command") hasRunCommand = true;

                if (toolName == "swarm_wait")
                {
                    waitCount++;
                    continue;
                }
                nonWaitCount++;

                if (toolName == "update_focus")
                {
                    string rawFocus = CleanArgString(JsonMini.ExtractString(argsObj, "focus"));
                    if (!string.IsNullOrEmpty(rawFocus))
                    {
                        focusText = rawFocus;
                        focusAction = InferActionFromFocus(rawFocus);
                    }
                    continue;
                }

                string ta;
                string tl;
                MapToolToAction(toolName, argsObj, out ta, out tl);
                if (!string.IsNullOrEmpty(ta))
                {
                    pairedAction = ta;
                    pairedLabel = tl;
                }
            }

            lastToolIsSwarmWait = (lastToolName == "swarm_wait");

            if (nonWaitCount == 0 && waitCount > 0)
            {
                isWaitOnly = true;
                action = "coordinating";
                label = "Esperando tablero";
                return;
            }

            if (focusText.Length > 0)
            {
                label = TrimLabel(focusText);
                if (focusAction.Length > 0)
                {
                    action = focusAction;
                }
                else if (pairedAction.Length > 0)
                {
                    action = pairedAction;
                }
                else
                {
                    action = "secret";
                }
                return;
            }

            if (pairedAction.Length > 0)
            {
                action = pairedAction;
                label = TrimLabel(pairedLabel);
            }
        }

        private static string InferActionFromFocus(string focus)
        {
            string s = (focus ?? "").ToLowerInvariant();
            if (s.Length == 0) return "";
            if (s.Contains("swarm") || s.Contains("enjam") || s.Contains("coordin") || s.Contains("subagent") || s.Contains("tablero"))
                return "coordinating";
            if (s.Contains("compil") || s.Contains("build") || s.Contains("csc.exe") || s.Contains("gradle") || s.Contains("assemble"))
                return "building";
            if (s.Contains("verif") || s.Contains("test") || s.Contains("comprob") || s.Contains("valid") || s.Contains("check") ||
                s.Contains("logcat") || s.Contains("pidof") || s.Contains("probando") || s.Contains("pruebas"))
                return "verifying";
            if (s.Contains("readme") || s.Contains("document") || s.Contains("gemini.md") || s.Contains(".md") ||
                s.Contains("commit") || s.Contains("push") || ContainsWord(s, "git") || ContainsWord(s, "docs"))
                return "docs";
            if (s.Contains("read") || s.Contains("lee") || s.Contains("leyend") || s.Contains("busc") || s.Contains("inspec") ||
                s.Contains("revis") || s.Contains("explor") || s.Contains("investig") || s.Contains("grep") ||
                s.Contains("search") || s.Contains("find") || s.Contains("web") || s.Contains("internet"))
                return "research";
            if (s.Contains("android") || s.Contains("apk") || ContainsWord(s, "adb") || s.Contains(".java") ||
                s.Contains(".gradle") || s.Contains("xiaomi") || s.Contains("webview"))
                return "android";
            if (s.Contains("diseñ") || s.Contains("disen") || s.Contains("design") || s.Contains("estilo") || s.Contains("style") ||
                s.Contains(".css") || ContainsWord(s, "css") || s.Contains(".html") || ContainsWord(s, "html") ||
                s.Contains(".xml") || s.Contains(".svg") || s.Contains("layout") || s.Contains("theme") || s.Contains("tema") ||
                s.Contains("icono") || s.Contains("icon") || s.Contains("color") || s.Contains("pixel") ||
                s.Contains("statusform") || s.Contains("interfaz") || s.Contains("winforms"))
                return "design";
            if (s.Contains("frontend") || s.Contains("hive.js") || s.Contains("voice.js") || s.Contains("modals.js") ||
                s.Contains("core.js") || s.Contains("futbol.js") || s.Contains(".js") || s.Contains("javascript") ||
                s.Contains("animaci") || s.Contains("canvas") || s.Contains("lógica ui") || s.Contains("logica ui"))
                return "frontend";
            if (s.Contains("backend") || s.Contains("server") || s.Contains("servidor") || ContainsWord(s, "api") ||
                s.Contains("endpoint") || s.Contains("manager") || s.Contains("telemetry") || s.Contains("antigravitymonitor") ||
                s.Contains(".cs") || s.Contains("c#") || s.Contains("json") || s.Contains("serializ") || s.Contains("clasific"))
                return "backend";
            if (s.Contains("plan") || s.Contains("arquitect") || s.Contains("estrateg"))
                return "planning";
            if (s.Contains("pens") || s.Contains("think"))
                return "thinking";
            return "";
        }

        private static bool ContainsWord(string lower, string word)
        {
            if (string.IsNullOrEmpty(lower) || string.IsNullOrEmpty(word)) return false;
            int idx = 0;
            while (idx <= lower.Length - word.Length)
            {
                int found = lower.IndexOf(word, idx, StringComparison.Ordinal);
                if (found < 0) return false;
                bool startOk = (found == 0) || !IsAsciiWordChar(lower[found - 1]);
                int endIdx = found + word.Length;
                bool endOk = (endIdx >= lower.Length) || !IsAsciiWordChar(lower[endIdx]);
                if (startOk && endOk) return true;
                idx = found + 1;
            }
            return false;
        }

        private static bool IsAsciiWordChar(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
        }

        private static bool IsGitCommand(string lowerCmd)
        {
            if (string.IsNullOrEmpty(lowerCmd)) return false;
            string t = lowerCmd.Trim();
            return t == "git" ||
                   t.StartsWith("git ", StringComparison.Ordinal) ||
                   t.Contains("; git ") ||
                   t.Contains("&& git ") ||
                   t.Contains("| git ") ||
                   t.Contains("git.exe");
        }

        private static string ClassifyPathRole(string path)
        {
            if (string.IsNullOrEmpty(path)) return "secret";
            string p = path.Replace('/', '\\').Trim().ToLowerInvariant();
            string baseName = GetSafeBaseName(p).ToLowerInvariant();

            if (baseName == "readme.md" || baseName == "gemini.md" || p.EndsWith(".md"))
                return "docs";

            if (baseName == "styles.css" || baseName == "index.html" || baseName == "themeandcontrols.cs" ||
                baseName.StartsWith("statusform") || p.Contains("\\src\\ui\\") && p.EndsWith(".cs") ||
                p.EndsWith(".css") || p.EndsWith(".html") || p.EndsWith(".xml") || p.EndsWith(".svg"))
                return "design";

            if ((p.Contains("\\ui\\") || p.StartsWith("ui\\")) && p.EndsWith(".js"))
                return "frontend";

            if (p.EndsWith(".js") && !p.Contains("\\android\\"))
                return "frontend";

            if (p.Contains("\\android\\") || p.StartsWith("android\\") ||
                p.EndsWith(".java") || p.EndsWith(".gradle") || p.EndsWith(".kt"))
                return "android";

            if (baseName == "build.ps1")
                return "building";

            if (p.EndsWith(".cs"))
                return "backend";

            return "secret";
        }

        private static string ClassifyCommandRole(string cmdLine, string summary)
        {
            string cmd = (cmdLine ?? "").Trim().ToLowerInvariant();
            string sum = (summary ?? "").Trim().ToLowerInvariant();

            if (IsGitCommand(cmd))
                return "docs";

            if (cmd.Contains("build.ps1") || cmd.Contains("csc.exe") || cmd.Contains("gradle") ||
                cmd.Contains("assembledebug") || sum.Contains("compil"))
                return "building";

            if (cmd.Contains("select-string") || cmd.Contains("get-content") || cmd.Contains("get-childitem"))
                return "research";

            if (cmd.Contains("node --check") || cmd.Contains("invoke-restmethod") || cmd.Contains("invoke-webrequest") ||
                cmd.Contains("pidof") || cmd.Contains("logcat") || cmd.Contains("test") ||
                cmd.Contains("verif") || sum.Contains("test") || sum.Contains("verif"))
                return "verifying";

            if (cmd.Contains("adb ") || cmd.Contains("adb.exe") || cmd.Contains("android\\") ||
                cmd.Contains("android/") || cmd.Contains(".java") || cmd.Contains(".gradle"))
                return "android";

            if (cmd.Contains("readme.md") || cmd.Contains("gemini.md") || cmd.Contains(".md"))
                return "docs";

            return "verifying";
        }

        private static string DefaultCommandLabel(string role)
        {
            if (role == "building") return "Compilando proyecto";
            if (role == "android") return "Ejecutando ADB";
            if (role == "research") return "Inspeccionando archivos";
            if (role == "docs") return "Revisando Docs / Git";
            return "Verificando comando";
        }

        private static void MapToolToAction(string toolName, string argsObj, out string action, out string label)
        {
            action = "thinking";
            label = "Pensando...";

            if (toolName == "edit_file")
            {
                string p = CleanArgString(JsonMini.ExtractString(argsObj, "Path"));
                string baseName = GetSafeBaseName(p);
                action = ClassifyPathRole(p);
                label = baseName.Length > 0 ? ("Editando " + baseName) : "Editando archivo";
            }
            else if (toolName == "write_file")
            {
                string p = CleanArgString(JsonMini.ExtractString(argsObj, "Path"));
                string baseName = GetSafeBaseName(p);
                action = ClassifyPathRole(p);
                label = baseName.Length > 0 ? ("Creando " + baseName) : "Creando archivo";
            }
            else if (toolName == "read_file")
            {
                string p = CleanArgString(JsonMini.ExtractString(argsObj, "Path"));
                string baseName = GetSafeBaseName(p);
                action = "research";
                label = baseName.Length > 0 ? ("Leyendo " + baseName) : "Leyendo archivo";
            }
            else if (toolName == "find_by_name" || toolName == "grep_search")
            {
                action = "research";
                label = "Buscando en código";
            }
            else if (toolName == "read_board")
            {
                action = "research";
                label = "Leyendo tablero";
            }
            else if (toolName == "run_command")
            {
                string cmdLine = CleanArgString(JsonMini.ExtractString(argsObj, "CommandLine"));
                string summary = CleanArgString(JsonMini.ExtractString(argsObj, "toolSummary"));
                action = ClassifyCommandRole(cmdLine, summary);
                label = summary.Length > 0 ? summary : DefaultCommandLabel(action);
            }
            else if (toolName == "search_web")
            {
                action = "research";
                label = "Buscando en la web";
            }
            else if (toolName == "swarm" || toolName == "post_message" || toolName == "invoke_subagent")
            {
                action = "coordinating";
                label = "Coordinando enjambre";
            }
            else if (toolName == "exit_plan_mode" || toolName == "update_steps" || toolName == "ask_question")
            {
                action = "planning";
                label = "Planificando";
            }
            else if (toolName == "schedule" || toolName == "wait" || toolName == "swarm_wait")
            {
                action = "waiting";
                label = "Esperando agente...";
            }
            else if (!string.IsNullOrEmpty(toolName))
            {
                action = "secret";
                string cleanedTool = toolName.Replace('_', ' ').Replace('-', ' ').Trim();
                if (cleanedTool.Length == 0 || cleanedTool.Length > 26)
                {
                    label = "Tarea secreta";
                }
                else
                {
                    label = "Usando " + cleanedTool;
                }
            }
            else
            {
                action = "thinking";
                label = "Pensando...";
            }
        }

        private static string GetSafeBaseName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try
            {
                string cleaned = path.Replace('/', '\\').TrimEnd('\\');
                int last = cleaned.LastIndexOf('\\');
                return last >= 0 && last + 1 < cleaned.Length ? cleaned.Substring(last + 1) : cleaned;
            }
            catch
            {
                return "";
            }
        }

        private static string CleanArgString(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
            {
                s = s.Substring(1, s.Length - 2);
                s = s.Replace("\\\\", "\\").Replace("\\\"", "\"").Replace("\\n", " ").Replace("\\r", " ");
            }
            return s.Trim();
        }

        private static string CleanDisplayName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Obrera";
            string s = raw.Trim();
            if (s.Length > 22) s = s.Substring(0, 22);
            return s;
        }

        private static string FormatModelName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Gemini";
            string l = raw.Trim().ToLowerInvariant();
            if (l.Contains("gemini")) return "Gemini";
            if (l.Contains("claude")) return "Claude";
            if (l.Contains("gpt")) return "GPT";
            string s = raw.Trim();
            if (s.Length > 18) s = s.Substring(0, 18);
            return s;
        }

        private static string DetectProjectFromSubagentsDir(string brainDir, string convId)
        {
            if (string.IsNullOrEmpty(brainDir) || string.IsNullOrEmpty(convId)) return "";
            string subDir = Path.Combine(Path.Combine(Path.Combine(brainDir, convId), ".system_generated"), "subagents");
            if (!Directory.Exists(subDir)) return "";

            string[] files;
            try { files = Directory.GetFiles(subDir, "*.json"); }
            catch { return ""; }

            string best = "";
            DateTime bestTime = DateTime.MinValue;
            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                DateTime wt = DateTime.MinValue;
                try { wt = File.GetLastWriteTimeUtc(f); }
                catch { continue; }
                if (best.Length > 0 && wt < bestTime) continue;

                string json;
                try { json = ReadFileShared(f, 32768); }
                catch { continue; }
                string p = ExtractProjectFromWorkspaceUris(json);
                if (!string.IsNullOrEmpty(p))
                {
                    best = p;
                    bestTime = wt;
                }
            }
            return best;
        }

        private static string ExtractProjectFromWorkspaceUris(string json)
        {
            if (string.IsNullOrEmpty(json)) return "";
            string arr = JsonMini.ExtractArray(json, "workspaceUris");
            if (string.IsNullOrEmpty(arr))
            {
                int keyIdx = json.IndexOf("\"workspaceUris\"", StringComparison.OrdinalIgnoreCase);
                if (keyIdx < 0) return "";
                int openBracket = json.IndexOf('[', keyIdx);
                if (openBracket < 0) return "";
                int closeBracket = JsonMini.FindBalancedEnd(json, openBracket, '[', ']');
                if (closeBracket <= openBracket) return "";
                arr = json.Substring(openBracket, closeBracket - openBracket + 1);
            }

            int p = 1;
            while (p < arr.Length)
            {
                while (p < arr.Length && (char.IsWhiteSpace(arr[p]) || arr[p] == ',')) p++;
                if (p >= arr.Length || arr[p] == ']') break;
                if (arr[p] != '"') break;
                int endQ;
                string uri = JsonMini.DecodeStringAt(arr, p, out endQ);
                if (endQ < 0) break;
                p = endQ + 1;
                string folder = ExtractLastFolderFromUri(uri);
                if (!string.IsNullOrEmpty(folder)) return folder;
            }
            return "";
        }

        private static string ExtractLastFolderFromUri(string rawUri)
        {
            if (string.IsNullOrEmpty(rawUri)) return "";
            string s = rawUri;
            try { s = Uri.UnescapeDataString(s); }
            catch { }

            int queryIdx = s.IndexOf('?');
            if (queryIdx >= 0) s = s.Substring(0, queryIdx);
            int hashIdx = s.IndexOf('#');
            if (hashIdx >= 0) s = s.Substring(0, hashIdx);

            if (s.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(8);
            }
            else if (s.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(7);
            }

            s = s.Replace('/', '\\').TrimEnd('\\', ' ');
            if (s.Length == 0) return "";

            string[] parts = s.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                string seg = parts[i].Trim();
                if (seg.Length == 0) continue;
                if (seg.Length == 2 && seg[1] == ':') continue;
                return CleanProjectName(seg);
            }
            return "";
        }

        private static string DetectProjectFromTranscriptTail(string tail)
        {
            if (string.IsNullOrEmpty(tail)) return "";
            string normalized = tail.Replace("\\\\", "\\").Replace("\\/", "/");
            int len = normalized.Length;
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> lastPos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            int i = 0;
            while (i + 3 < len)
            {
                char ch = normalized[i];
                bool isDrive = ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z')) &&
                               normalized[i + 1] == ':' &&
                               (normalized[i + 2] == '\\' || normalized[i + 2] == '/');
                if (!isDrive)
                {
                    i++;
                    continue;
                }
                if (i > 0)
                {
                    char prev = normalized[i - 1];
                    if ((prev >= 'A' && prev <= 'Z') || (prev >= 'a' && prev <= 'z') || (prev >= '0' && prev <= '9') || prev == '_')
                    {
                        i++;
                        continue;
                    }
                }

                int end = i + 3;
                while (end < len)
                {
                    char ec = normalized[end];
                    if (ec == '"' || ec == '\'' || ec == '\r' || ec == '\n' || ec == '\t' ||
                        ec == '<' || ec == '>' || ec == '|' || ec == ';' || ec == ',' ||
                        ec == ')' || ec == ']' || ec == '}' || ec == '*')
                    {
                        break;
                    }
                    end++;
                }

                string candidatePath = normalized.Substring(i, end - i).TrimEnd(' ', '.', '/', '\\');
                string proj = ExtractProjectFromLocalPath(candidatePath);
                if (!string.IsNullOrEmpty(proj))
                {
                    int c = 0;
                    counts.TryGetValue(proj, out c);
                    counts[proj] = c + 1;
                    lastPos[proj] = i;
                }
                i = end;
            }

            string best = "";
            int bestCount = 0;
            int bestPos = -1;
            foreach (KeyValuePair<string, int> kv in counts)
            {
                int pos = lastPos[kv.Key];
                if (kv.Value > bestCount || (kv.Value == bestCount && pos > bestPos))
                {
                    best = kv.Key;
                    bestCount = kv.Value;
                    bestPos = pos;
                }
            }
            return best;
        }

        private static string ExtractProjectFromLocalPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 4) return "";
            string p = path.Replace('/', '\\');
            string lower = p.ToLowerInvariant();
            if (lower.Contains("\\.gemini\\") ||
                lower.Contains("\\windows\\") ||
                lower.Contains("\\program files") ||
                lower.Contains("\\programdata\\") ||
                lower.Contains("\\appdata\\") ||
                lower.Contains("\\system32\\") ||
                lower.Contains("\\$recycle.bin") ||
                lower.Contains("\\node_modules\\") ||
                lower.EndsWith("\\.gemini") ||
                lower.EndsWith("\\windows") ||
                lower.EndsWith("\\appdata"))
            {
                return "";
            }

            string afterDrive = p.Substring(3).Trim('\\');
            if (afterDrive.Length == 0) return "";
            string[] parts = afterDrive.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "";

            string first = parts[0].Trim();
            string firstLower = first.ToLowerInvariant();
            if (firstLower == "windows" || firstLower == "program files" || firstLower == "program files (x86)" ||
                firstLower == "programdata" || firstLower == "temp" || firstLower == "tmp" ||
                firstLower == "perflogs" || firstLower == "$recycle.bin" || firstLower == "system volume information")
            {
                return "";
            }

            string seg = "";
            if (firstLower == "users")
            {
                if (parts.Length < 3) return "";
                string userSub = parts[2].Trim();
                string userSubLower = userSub.ToLowerInvariant();
                if (userSubLower.StartsWith(".") || userSubLower == "appdata" || userSubLower == "temp") return "";
                if (userSubLower == "desktop" || userSubLower == "documents" || userSubLower == "downloads" ||
                    userSubLower == "source" || userSubLower == "repos" || userSubLower == "projects" || userSubLower == "dev")
                {
                    if (parts.Length >= 4)
                    {
                        seg = parts[3].Trim();
                    }
                    else
                    {
                        return "";
                    }
                }
                else
                {
                    seg = userSub;
                }
            }
            else
            {
                // Require either a subpath under the folder or no file extension so root files aren't misread as projects
                if (parts.Length == 1 && first.IndexOf('.') >= 0) return "";
                seg = first;
            }

            if (string.IsNullOrEmpty(seg)) return "";
            // Ignore obvious spaces/prose tails like "PCMonitor and then..."
            int spaceIdx = seg.IndexOf(" --", StringComparison.Ordinal);
            if (spaceIdx > 0) seg = seg.Substring(0, spaceIdx).Trim();
            string segLower = seg.ToLowerInvariant();
            if (segLower == "temp" || segLower == "tmp" || segLower == "repos" || segLower == "src" ||
                segLower == "ui" || segLower == "android" || segLower == "build" || segLower.StartsWith("."))
            {
                return "";
            }
            if (parts.Length == 1 && seg.Contains(" ")) return "";
            return CleanProjectName(seg);
        }

        private static string FallbackProjectName(string groupTitle)
        {
            if (string.IsNullOrEmpty(groupTitle)) return "Antigravity";
            string t = groupTitle.Trim();
            if (t.Length == 0) return "Antigravity";
            if (string.Equals(t, "Colmena Antigravity", StringComparison.OrdinalIgnoreCase)) return "Antigravity";
            return CleanProjectName(t);
        }

        private static string CleanProjectName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            s = s.Trim('"', '\'', '\\', '/', '.', ',', ';', ':');
            if (s.Length == 0) return "";
            if (s.Length > 24) s = s.Substring(0, 24).TrimEnd();
            return s;
        }

        private static string TrimLabel(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Pensando...";
            StringBuilder sb = new StringBuilder(s.Length);
            bool lastSpace = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\r' || c == '\n' || c == '\t' || c == ' ')
                {
                    if (!lastSpace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        lastSpace = true;
                    }
                }
                else
                {
                    sb.Append(c);
                    lastSpace = false;
                }
            }
            string clean = sb.ToString().Trim();
            if (clean.Length == 0) return "Pensando...";
            if (clean.Length > 44) clean = clean.Substring(0, 41).TrimEnd() + "...";
            return clean;
        }
    }
}
