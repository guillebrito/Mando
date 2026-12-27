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
        private static string CachedLiveJson = "";
        private static DateTime CachedLiveUtc = DateTime.MinValue;
        private static DateTime LastCachePruneUtc = DateTime.MinValue;

        private const int TokenReadChunkBytes = 65536;
        private const int CachePruneIntervalSeconds = 60;
        private const int CacheEntryMaxAgeMinutes = 30;

        private class TranscriptCacheEntry
        {
            public long LastOffset = 0;
            public long InputTokens = 0;
            public long CacheReadTokens = 0;
            public long OutputTokens = 0;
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
            public string Action = "thinking";
            public string Label = "Pensando...";
            public string Model = "";
            public string Project = "";
            public DateTime LastWriteUtc = DateTime.MinValue;
            public string LastLineType = "";
            public bool LastPlannerHasContentNoTools = false;
            public bool HasAnyToolCall = false;
        }

        public static void InvalidateCache()
        {
            lock (CacheLock)
            {
                CachedLiveJson = "";
                CachedLiveUtc = DateTime.MinValue;
            }
        }

        public static string GetAgentsJson(string demoMode)
        {
            string dm = (demoMode ?? "").Trim().ToLowerInvariant();
            if (dm == "queen")
            {
                return BuildDemoQueenJson();
            }
            if (dm == "swarm")
            {
                return BuildDemoSwarmJson();
            }
            if (string.IsNullOrEmpty(dm) && !AppConfig.AntigravityBeesEnabled)
            {
                return BuildIdleJson();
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
                    fresh = BuildIdleJson();
                }
                CachedLiveJson = fresh;
                CachedLiveUtc = now;
                return fresh;
            }
        }

        private static string BuildIdleJson()
        {
            return "{\"active\":false,\"mode\":\"idle\",\"title\":\"\",\"project\":\"\",\"count\":0,\"updatedAtMs\":" +
                   UnixTime.NowMs().ToString(CultureInfo.InvariantCulture) +
                   ",\"tokens\":{\"total\":0,\"input\":0,\"output\":0,\"cache\":0,\"label\":\"0\"}" +
                   ",\"quota\":{\"low\":false,\"pct\":100,\"model\":\"\",\"resetsAt\":\"\",\"resetsLocal\":\"\"}" +
                   ",\"agents\":[]}";
        }

        private static string BuildDemoQueenJson()
        {
            List<AgentInfo> list = new List<AgentInfo>();
            AgentInfo q = new AgentInfo();
            q.Id = "demo-queen";
            q.Name = "Abejita Reina";
            q.RawName = "coordinator";
            q.Role = "queen";
            q.Action = "design";
            q.Label = "Editando styles.css";
            q.Model = "Gemini";
            q.Project = "PCMonitor";
            q.IsPrimary = true;
            list.Add(q);
            TokenSummary demoTokens = new TokenSummary();
            demoTokens.Input = 12400;
            demoTokens.Output = 3800;
            demoTokens.Cache = 48200;
            return SerializePayload("queen", "Colmena Antigravity", list, demoTokens, new QuotaSummary());
        }

        private static string BuildDemoSwarmJson()
        {
            List<AgentInfo> list = new List<AgentInfo>();

            AgentInfo q = new AgentInfo();
            q.Id = "demo-coordinator";
            q.Name = "Abejita Reina";
            q.RawName = "coordinator";
            q.Role = "queen";
            q.Action = "coordinating";
            q.Label = "Coordinando enjambre";
            q.Model = "Gemini";
            q.Project = "PCMonitor";
            q.IsPrimary = true;
            list.Add(q);

            AgentInfo w1 = new AgentInfo();
            w1.Id = "demo-worker-design";
            w1.Name = "hive-dynamic-ui";
            w1.RawName = "hive-dynamic-ui";
            w1.Role = "worker";
            w1.Action = "design";
            w1.Label = "Editando styles.css";
            w1.Model = "Gemini";
            w1.Project = "PCMonitor";
            list.Add(w1);

            AgentInfo w2 = new AgentInfo();
            w2.Id = "demo-worker-backend";
            w2.Name = "hive-roles-backend";
            w2.RawName = "hive-roles-backend";
            w2.Role = "worker";
            w2.Action = "backend";
            w2.Label = "Editando AntigravityMonitor.cs";
            w2.Model = "Gemini";
            w2.Project = "PCMonitor";
            list.Add(w2);

            AgentInfo w3 = new AgentInfo();
            w3.Id = "demo-worker-android";
            w3.Name = "android-bridge";
            w3.RawName = "android-bridge";
            w3.Role = "worker";
            w3.Action = "android";
            w3.Label = "Editando MainActivity.java";
            w3.Model = "Gemini";
            w3.Project = "PCMonitor";
            list.Add(w3);

            AgentInfo w4 = new AgentInfo();
            w4.Id = "demo-worker-verify";
            w4.Name = "verifier-round";
            w4.RawName = "verifier-round";
            w4.Role = "worker";
            w4.Action = "verifying";
            w4.Label = "Verificando endpoints";
            w4.Model = "Gemini";
            w4.Project = "PCMonitor";
            list.Add(w4);

            AgentInfo w5 = new AgentInfo();
            w5.Id = "demo-worker-thinking";
            w5.Name = "thinking-scout";
            w5.RawName = "thinking-scout";
            w5.Role = "worker";
            w5.Action = "thinking";
            w5.Label = "Pensando...";
            w5.Model = "Gemini";
            w5.Project = "PCMonitor";
            list.Add(w5);

            TokenSummary demoTokens = new TokenSummary();
            demoTokens.Input = 48200;
            demoTokens.Output = 15400;
            demoTokens.Cache = 256400;
            return SerializePayload("swarm", "Colmena Antigravity", list, demoTokens, new QuotaSummary());
        }

        private static string SerializePayload(string mode, string title, List<AgentInfo> agents, TokenSummary tokens, QuotaSummary quota)
        {
            if (agents == null || agents.Count == 0)
            {
                return BuildIdleJson();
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
            string tokenLabel = FormatCompactTokens(totalTokens);

            StringBuilder sb = new StringBuilder(640);
            sb.Append("{");
            sb.Append("\"active\":true,");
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
            sb.Append("\"label\":\"").Append(Program.Esc(tokenLabel)).Append("\"");
            sb.Append("},");
            sb.Append("\"quota\":{");
            sb.Append("\"low\":").Append(quota.Low ? "true" : "false").Append(",");
            sb.Append("\"pct\":").Append(quota.Pct.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"model\":\"").Append(Program.Esc(quota.Model ?? "")).Append("\",");
            sb.Append("\"resetsAt\":\"").Append(Program.Esc(quota.ResetsAt ?? "")).Append("\",");
            sb.Append("\"resetsLocal\":\"").Append(Program.Esc(quota.ResetsLocal ?? "")).Append("\"");
            sb.Append("},");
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
            if (string.IsNullOrEmpty(userProfile)) return BuildIdleJson();
            string brainDir = Path.Combine(Path.Combine(Path.Combine(userProfile, ".gemini"), "antigravity"), "brain");
            if (!Directory.Exists(brainDir)) return BuildIdleJson();

            DateTime nowUtc = DateTime.UtcNow;
            DateTime scanCutoff = nowUtc.AddMinutes(-ScanWindowMinutes);

            string[] dirs;
            try
            {
                dirs = Directory.GetDirectories(brainDir);
            }
            catch
            {
                return BuildIdleJson();
            }

            HashSet<string> knownSwarmMemberIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<AgentInfo> allActive = new List<AgentInfo>();
            Dictionary<string, string> groupTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, HashSet<string>> groupConvIds = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

            // Pass 1: Swarms (.system_generated\swarm\members.json)
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                string convId = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(convId)) continue;

                string membersPath = Path.Combine(Path.Combine(Path.Combine(dir, ".system_generated"), "swarm"), "members.json");
                if (!File.Exists(membersPath)) continue;

                DateTime membersWriteUtc;
                try { membersWriteUtc = File.GetLastWriteTimeUtc(membersPath); }
                catch { continue; }

                bool membersFresh = (membersWriteUtc >= scanCutoff);
                bool membersRecent45 = ((nowUtc - membersWriteUtc).TotalSeconds <= 45.0);

                string json;
                try { json = ReadFileShared(membersPath, 131072); }
                catch { continue; }
                if (string.IsNullOrEmpty(json)) continue;

                List<SwarmMemberEntry> members = ParseSwarmMembers(json);
                if (members.Count == 0) continue;

                for (int m = 0; m < members.Count; m++)
                {
                    if (!string.IsNullOrEmpty(members[m].ConversationId))
                    {
                        knownSwarmMemberIds.Add(members[m].ConversationId);
                        AddGroupConvId(groupConvIds, convId, members[m].ConversationId);
                    }
                }
                knownSwarmMemberIds.Add(convId);
                AddGroupConvId(groupConvIds, convId, convId);

                if (!membersFresh) continue;

                string swarmTitle = JsonMini.ExtractString(json, "title");
                if (string.IsNullOrEmpty(swarmTitle)) swarmTitle = "Colmena Antigravity";
                groupTitles[convId] = swarmTitle;
                string swarmProjectFromUris = DetectProjectFromSubagentsDir(brainDir, convId);
                string swarmWorkerProjectFallback = "";

                List<AgentInfo> swarmActiveWorkers = new List<AgentInfo>();
                AgentInfo coordCandidate = null;
                TranscriptState coordTs = null;
                bool coordKilled = true;
                bool coordPhaseRunning = false;
                string coordModel = "Gemini";

                for (int m = 0; m < members.Count; m++)
                {
                    SwarmMemberEntry mem = members[m];
                    if (string.IsNullOrEmpty(mem.ConversationId)) continue;

                    bool isCoord = string.Equals(mem.Role, "coordinator", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(mem.Name, "coordinator", StringComparison.OrdinalIgnoreCase);

                    if (isCoord)
                    {
                        coordKilled = mem.Killed;
                        coordPhaseRunning = string.Equals(mem.Phase, "RUNNING", StringComparison.OrdinalIgnoreCase);
                        if (!string.IsNullOrEmpty(mem.Model)) coordModel = FormatModelName(mem.Model);

                        string cTransPath = GetTranscriptPath(brainDir, mem.ConversationId);
                        coordTs = AnalyzeTranscriptTail(cTransPath, nowUtc, false);

                        coordCandidate = new AgentInfo();
                        coordCandidate.Id = mem.ConversationId;
                        coordCandidate.Name = "Abejita Reina";
                        coordCandidate.RawName = "coordinator";
                        coordCandidate.Role = "queen";
                        coordCandidate.Model = !string.IsNullOrEmpty(coordTs.Model) ? coordTs.Model : coordModel;
                        coordCandidate.Action = coordTs.Exists ? coordTs.Action : "coordinating";
                        coordCandidate.Label = coordTs.Exists ? coordTs.Label : "Coordinando enjambre";
                        coordCandidate.LastActivityUtc = coordTs.LastWriteUtc > membersWriteUtc ? coordTs.LastWriteUtc : membersWriteUtc;
                        coordCandidate.IsPrimary = true;
                        coordCandidate.GroupId = convId;
                        coordCandidate.GroupTitle = swarmTitle;
                        coordCandidate.Project = !string.IsNullOrEmpty(swarmProjectFromUris) ? swarmProjectFromUris : coordTs.Project;
                        coordCandidate.IsSwarm = true;
                        continue;
                    }

                    if (mem.Killed) continue;
                    if (!string.Equals(mem.Phase, "RUNNING", StringComparison.OrdinalIgnoreCase)) continue;

                    if (string.Equals(mem.WakeMode, "waiting", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(mem.WakeMode, "mentions", StringComparison.OrdinalIgnoreCase)) continue;

                    string wTransPath = GetTranscriptPath(brainDir, mem.ConversationId);
                    bool allowMembersKeepAlive = membersRecent45;
                    TranscriptState wTs = AnalyzeTranscriptTail(wTransPath, nowUtc, false);

                    if (wTs.WaitingOnSwarm) continue;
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

                if (swarmActiveWorkers.Count > 0)
                {
                    if (coordCandidate != null && !coordKilled)
                    {
                        if (!coordTs.Exists || coordTs.WaitingOnSwarm || !coordTs.IsActive)
                        {
                            coordCandidate.Action = "coordinating";
                            coordCandidate.Label = "Coordinando enjambre";
                        }
                        allActive.Add(coordCandidate);
                    }
                    for (int w = 0; w < swarmActiveWorkers.Count; w++)
                    {
                        allActive.Add(swarmActiveWorkers[w]);
                    }
                }
                else if (coordCandidate != null && !coordKilled && coordPhaseRunning && coordTs != null && coordTs.Exists && coordTs.IsActive && !coordTs.WaitingOnSwarm)
                {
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
                    TranscriptState sTs = AnalyzeTranscriptTail(sTransPath, nowUtc, false);
                    if (sTs.Exists && (!sTs.IsActive || sTs.WaitingOnSwarm)) continue;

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
                if (tWrite < scanCutoff) continue;

                TranscriptState ts = AnalyzeTranscriptTail(transPath, nowUtc, false);
                if (!ts.Exists || !ts.IsActive || ts.WaitingOnSwarm) continue;

                string soloProject = DetectProjectFromSubagentsDir(brainDir, convId);
                if (string.IsNullOrEmpty(soloProject)) soloProject = ts.Project;
                if (string.IsNullOrEmpty(soloProject)) soloProject = FallbackProjectName("Antigravity");

                AgentInfo ai = new AgentInfo();
                ai.Id = convId;
                ai.Name = "Abejita Reina";
                ai.RawName = "coordinator";
                ai.Role = "queen";
                ai.Model = !string.IsNullOrEmpty(ts.Model) ? ts.Model : "Gemini";
                ai.Action = ts.Action;
                ai.Label = ts.Label;
                ai.LastActivityUtc = ts.LastWriteUtc;
                ai.IsPrimary = true;
                ai.GroupId = convId;
                ai.GroupTitle = "Antigravity";
                ai.Project = soloProject;
                ai.IsSwarm = false;
                allActive.Add(ai);
            }

            if (allActive.Count == 0)
            {
                return BuildIdleJson();
            }

            EnsureQueensForActiveGroups(brainDir, allActive, nowUtc);

            // Pick best group if multiple swarms/sessions are active:
            // Prefer largest active swarm, otherwise most recently active agent(s).
            List<AgentInfo> selected = SelectPrimaryGroup(allActive);
            if (selected.Count == 0) return BuildIdleJson();

            TokenSummary tokenSummary;
            QuotaSummary quotaSummary;
            AggregateGroupTokensAndQuota(brainDir, selected, groupConvIds, nowUtc, out tokenSummary, out quotaSummary);
            PruneTranscriptCache(nowUtc);

            if (selected.Count == 1)
            {
                AgentInfo solo = selected[0];
                solo.Role = "queen";
                solo.Name = "Abejita Reina";
                solo.RawName = "coordinator";
                string title = !string.IsNullOrEmpty(solo.GroupTitle) ? solo.GroupTitle : "Antigravity";
                return SerializePayload("queen", title, selected, tokenSummary, quotaSummary);
            }

            // 2+ active -> swarm mode, queen first, cap at MaxBees
            selected.Sort(CompareAgentsQueenFirst);
            if (selected.Count > MaxBees)
            {
                selected = selected.GetRange(0, MaxBees);
            }

            bool hasQueen = false;
            string swarmOutTitle = "Colmena Antigravity";
            for (int i = 0; i < selected.Count; i++)
            {
                if (!string.IsNullOrEmpty(selected[i].GroupTitle) && swarmOutTitle == "Colmena Antigravity")
                {
                    swarmOutTitle = selected[i].GroupTitle;
                }
                if (i == 0)
                {
                    selected[i].Role = "queen";
                    selected[i].Name = "Abejita Reina";
                    selected[i].RawName = "coordinator";
                    hasQueen = true;
                }
                else
                {
                    selected[i].Role = "worker";
                }
            }
            if (!hasQueen && selected.Count > 0)
            {
                selected[0].Role = "queen";
                selected[0].Name = "Abejita Reina";
                selected[0].RawName = "coordinator";
            }

            return SerializePayload("swarm", swarmOutTitle, selected, tokenSummary, quotaSummary);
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
                    TranscriptState pTs = AnalyzeTranscriptTail(transPath, nowUtc, false);
                    if (!string.IsNullOrEmpty(pTs.Model)) model = pTs.Model;
                    if (string.IsNullOrEmpty(project) && !string.IsNullOrEmpty(pTs.Project)) project = pTs.Project;
                }
                if (string.IsNullOrEmpty(project)) project = FallbackProjectName(sample.GroupTitle);

                string qId = ContainsAgentId(allActive, gid) ? (gid + "-queen") : gid;
                AgentInfo queen = new AgentInfo();
                queen.Id = qId;
                queen.Name = "Abejita Reina";
                queen.RawName = "coordinator";
                queen.Role = "queen";
                queen.Action = "coordinating";
                queen.Label = "Coordinando enjambre";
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

            if (hasLatestQuota && latestQuotaPct <= 20 && latestQuotaResetsUtc > nowUtc)
            {
                quota.Low = true;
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
                    MemoryStream lineBuf = new MemoryStream(4096);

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
                                    byte[] all = lineBuf.ToArray();
                                    line = Encoding.UTF8.GetString(all, 0, all.Length);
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

            bool maybeQuota = line.IndexOf("\"SYSTEM_MESSAGE\"", StringComparison.OrdinalIgnoreCase) >= 0 &&
                              line.IndexOf("[quota] model ", StringComparison.OrdinalIgnoreCase) >= 0;

            if (!maybePlanner && !maybeQuota) return;

            string lineType = JsonMini.ExtractString(line, "type") ?? "";
            if (maybePlanner && string.Equals(lineType, "PLANNER_RESPONSE", StringComparison.OrdinalIgnoreCase))
            {
                long inp = ExtractTopLevelJsonLong(line, "input_tokens");
                long cache = ExtractTopLevelJsonLong(line, "cache_read_tokens");
                long outp = ExtractTopLevelJsonLong(line, "output_tokens");
                if (inp > 0) entry.InputTokens += inp;
                if (cache > 0) entry.CacheReadTokens += cache;
                if (outp > 0) entry.OutputTokens += outp;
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
            if (TranscriptCache.Count == 0) return;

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
                string k = DecodeJsonStringAt(jsonObj, idx, out endKeyQuote);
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
                    DecodeJsonStringAt(jsonObj, idx, out endValQ);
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
                for (int i = 0; i < g.Count; i++)
                {
                    if (g[i].LastActivityUtc > latest) latest = g[i].LastActivityUtc;
                    if (g[i].IsSwarm) isSwarm = true;
                }
                int score = g.Count * 10 + (isSwarm ? 5 : 0);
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
                string keyName = DecodeJsonStringAt(membersObj, idx, out endKeyQuote);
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

        private static TranscriptState AnalyzeTranscriptTail(string path, DateTime nowUtc, bool allowRecentSwarmRunning)
        {
            TranscriptState st = new TranscriptState();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return st;

            DateTime lastWriteUtc;
            try { lastWriteUtc = File.GetLastWriteTimeUtc(path); }
            catch { return st; }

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
                st.IsActive = (fileAgeSec <= 30.0) || allowRecentSwarmRunning;
                return st;
            }

            if (string.IsNullOrEmpty(tail))
            {
                st.IsActive = allowRecentSwarmRunning;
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
                st.IsActive = allowRecentSwarmRunning;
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
                    // Ignore passive system notifications ([quota], [board], etc.) so they do not
                    // wake/keep alive an agent after a text-only PLANNER_RESPONSE or swarm_wait.
                    string sysContent = JsonMini.ExtractString(line, "content") ?? "";
                    if (sysContent.IndexOf("[Message] timestamp=", StringComparison.Ordinal) >= 0)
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
                else if (string.Equals(lineType, "GENERIC", StringComparison.OrdinalIgnoreCase))
                {
                    seenAnyGeneric = true;
                }
            }

            st.Model = !string.IsNullOrEmpty(latestModel) ? latestModel : "Gemini";
            st.Project = DetectProjectFromTranscriptTail(tail);
            st.LastLineType = lastLineType;
            st.LastPlannerHasContentNoTools = lastPlannerHasContentNoTools;
            st.HasAnyToolCall = hasAnyToolCall;
            st.WaitingOnSwarm = lastToolWasSwarmWait;
            st.Action = bestAction;
            st.Label = TrimLabel(bestLabel);

            if (lastToolWasSwarmWait)
            {
                st.IsActive = false;
            }
            else if (lastPlannerHasContentNoTools)
            {
                st.IsActive = false;
            }
            else if (fileAgeSec > (lastToolIsPendingRunCommand ? 120.0 : 35.0))
            {
                st.IsActive = false;
            }
            else
            {
                st.IsActive = true;
            }

            return st;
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
                    action = "thinking";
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
            if (string.IsNullOrEmpty(path)) return "backend";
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

            return "backend";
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
                string uri = DecodeJsonStringAt(arr, p, out endQ);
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

        private static string DecodeJsonStringAt(string s, int quoteIdx, out int endQuoteIdx)
        {
            endQuoteIdx = -1;
            if (string.IsNullOrEmpty(s) || quoteIdx < 0 || quoteIdx >= s.Length || s[quoteIdx] != '"')
            {
                return null;
            }
            int p = quoteIdx + 1;
            StringBuilder sb = new StringBuilder();
            while (p < s.Length)
            {
                char ch = s[p++];
                if (ch == '"')
                {
                    endQuoteIdx = p - 1;
                    return sb.ToString();
                }
                if (ch == '\\' && p < s.Length)
                {
                    char esc = s[p++];
                    if (esc == '"' || esc == '\\' || esc == '/') sb.Append(esc);
                    else if (esc == 'n') sb.Append('\n');
                    else if (esc == 'r') sb.Append('\r');
                    else if (esc == 't') sb.Append('\t');
                    else if (esc == 'b') sb.Append('\b');
                    else if (esc == 'f') sb.Append('\f');
                    else if (esc == 'u' && p + 4 <= s.Length)
                    {
                        int code;
                        if (int.TryParse(s.Substring(p, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                        {
                            sb.Append((char)code);
                        }
                        p += 4;
                    }
                    else sb.Append(esc);
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return null;
        }
    }
}
