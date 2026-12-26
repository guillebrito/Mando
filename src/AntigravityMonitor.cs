using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PCMonitor
{
    static class AntigravityMonitor
    {
        private const int CacheTtlMs = 700;
        private const int ScanWindowMinutes = 5;
        private const int TailBytes = 16384;
        private const int MaxBees = 8;

        private static readonly object CacheLock = new object();
        private static string CachedLiveJson = "";
        private static DateTime CachedLiveUtc = DateTime.MinValue;

        private class AgentInfo
        {
            public string Id = "";
            public string Name = "";
            public string Role = "worker";
            public string Action = "thinking";
            public string Label = "Pensando...";
            public string Model = "Gemini";
            public DateTime LastActivityUtc = DateTime.MinValue;
            public bool IsPrimary = false;
            public string GroupId = "";
            public string GroupTitle = "";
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
            return "{\"active\":false,\"mode\":\"idle\",\"title\":\"\",\"count\":0,\"updatedAtMs\":" +
                   UnixTime.NowMs().ToString(CultureInfo.InvariantCulture) + ",\"agents\":[]}";
        }

        private static string BuildDemoQueenJson()
        {
            List<AgentInfo> list = new List<AgentInfo>();
            AgentInfo q = new AgentInfo();
            q.Id = "demo-queen";
            q.Name = "Abejita Reina";
            q.Role = "queen";
            q.Action = "coding";
            q.Label = "Editando hive.js";
            q.Model = "Gemini";
            q.IsPrimary = true;
            list.Add(q);
            return SerializePayload("queen", "Colmena Antigravity", list);
        }

        private static string BuildDemoSwarmJson()
        {
            List<AgentInfo> list = new List<AgentInfo>();

            AgentInfo q = new AgentInfo();
            q.Id = "demo-coordinator";
            q.Name = "Abejita Reina";
            q.Role = "queen";
            q.Action = "coordinating";
            q.Label = "Coordinando enjambre";
            q.Model = "Gemini";
            q.IsPrimary = true;
            list.Add(q);

            AgentInfo w1 = new AgentInfo();
            w1.Id = "demo-worker-code";
            w1.Name = "hive-logic";
            w1.Role = "worker";
            w1.Action = "coding";
            w1.Label = "Editando hive.js";
            w1.Model = "Gemini";
            list.Add(w1);

            AgentInfo w2 = new AgentInfo();
            w2.Id = "demo-worker-read";
            w2.Name = "ag-backend";
            w2.Role = "worker";
            w2.Action = "reading";
            w2.Label = "Leyendo Telemetry.cs";
            w2.Model = "Gemini";
            list.Add(w2);

            AgentInfo w3 = new AgentInfo();
            w3.Id = "demo-worker-term";
            w3.Name = "verifier";
            w3.Role = "worker";
            w3.Action = "terminal";
            w3.Label = "Compilando PCMonitor.exe";
            w3.Model = "Gemini";
            list.Add(w3);

            return SerializePayload("swarm", "Colmena Antigravity", list);
        }

        private static string SerializePayload(string mode, string title, List<AgentInfo> agents)
        {
            if (agents == null || agents.Count == 0)
            {
                return BuildIdleJson();
            }
            StringBuilder sb = new StringBuilder(512);
            sb.Append("{");
            sb.Append("\"active\":true,");
            sb.Append("\"mode\":\"").Append(Program.Esc(mode)).Append("\",");
            sb.Append("\"title\":\"").Append(Program.Esc(title ?? "Antigravity")).Append("\",");
            sb.Append("\"count\":").Append(agents.Count.ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"updatedAtMs\":").Append(UnixTime.NowMs().ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"agents\":[");
            for (int i = 0; i < agents.Count; i++)
            {
                AgentInfo a = agents[i];
                if (i > 0) sb.Append(",");
                sb.Append("{");
                sb.Append("\"id\":\"").Append(Program.Esc(a.Id)).Append("\",");
                sb.Append("\"name\":\"").Append(Program.Esc(a.Name)).Append("\",");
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
                    }
                }
                knownSwarmMemberIds.Add(convId);

                if (!membersFresh) continue;

                string swarmTitle = JsonMini.ExtractString(json, "title");
                if (string.IsNullOrEmpty(swarmTitle)) swarmTitle = "Colmena Antigravity";
                groupTitles[convId] = swarmTitle;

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
                        coordCandidate.Role = "queen";
                        coordCandidate.Model = !string.IsNullOrEmpty(coordTs.Model) ? coordTs.Model : coordModel;
                        coordCandidate.Action = coordTs.Exists ? coordTs.Action : "coordinating";
                        coordCandidate.Label = coordTs.Exists ? coordTs.Label : "Coordinando enjambre";
                        coordCandidate.LastActivityUtc = coordTs.LastWriteUtc > membersWriteUtc ? coordTs.LastWriteUtc : membersWriteUtc;
                        coordCandidate.IsPrimary = true;
                        coordCandidate.GroupId = convId;
                        coordCandidate.GroupTitle = swarmTitle;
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
                    wi.Role = "worker";
                    wi.Model = !string.IsNullOrEmpty(wTs.Model) ? wTs.Model : FormatModelName(mem.Model);
                    wi.Action = wTs.Exists ? wTs.Action : "thinking";
                    wi.Label = wTs.Exists ? wTs.Label : "Pensando...";
                    wi.LastActivityUtc = wTs.Exists ? wTs.LastWriteUtc : membersWriteUtc;
                    wi.IsPrimary = false;
                    wi.GroupId = convId;
                    wi.GroupTitle = swarmTitle;
                    wi.IsSwarm = true;
                    swarmActiveWorkers.Add(wi);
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

                    AgentInfo si = new AgentInfo();
                    si.Id = subId;
                    si.Name = CleanDisplayName(subName);
                    si.Role = "worker";
                    si.Model = !string.IsNullOrEmpty(sTs.Model) ? sTs.Model : FormatModelName(subModel);
                    si.Action = sTs.Exists ? sTs.Action : "thinking";
                    si.Label = sTs.Exists ? sTs.Label : "Pensando...";
                    si.LastActivityUtc = sTs.Exists ? sTs.LastWriteUtc : sfWrite;
                    si.GroupId = convId;
                    si.GroupTitle = "Colmena Antigravity";
                    si.IsSwarm = false;
                    allActive.Add(si);
                    knownSwarmMemberIds.Add(subId);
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

                AgentInfo ai = new AgentInfo();
                ai.Id = convId;
                ai.Name = "Abejita Reina";
                ai.Role = "queen";
                ai.Model = !string.IsNullOrEmpty(ts.Model) ? ts.Model : "Gemini";
                ai.Action = ts.Action;
                ai.Label = ts.Label;
                ai.LastActivityUtc = ts.LastWriteUtc;
                ai.IsPrimary = true;
                ai.GroupId = convId;
                ai.GroupTitle = "Antigravity";
                ai.IsSwarm = false;
                allActive.Add(ai);
            }

            if (allActive.Count == 0)
            {
                return BuildIdleJson();
            }

            // Pick best group if multiple swarms/sessions are active:
            // Prefer largest active swarm, otherwise most recently active agent(s).
            List<AgentInfo> selected = SelectPrimaryGroup(allActive);
            if (selected.Count == 0) return BuildIdleJson();

            if (selected.Count == 1)
            {
                AgentInfo solo = selected[0];
                solo.Role = "queen";
                solo.Name = "Abejita Reina";
                string title = !string.IsNullOrEmpty(solo.GroupTitle) ? solo.GroupTitle : "Antigravity";
                return SerializePayload("queen", title, selected);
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
            }

            return SerializePayload("swarm", swarmOutTitle, selected);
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
                else if (string.Equals(lineType, "USER_INPUT", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(lineType, "SYSTEM_MESSAGE", StringComparison.OrdinalIgnoreCase))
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
                else if (string.Equals(lineType, "GENERIC", StringComparison.OrdinalIgnoreCase))
                {
                    seenAnyGeneric = true;
                }
            }

            st.Model = !string.IsNullOrEmpty(latestModel) ? latestModel : "Gemini";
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
            else if (fileAgeSec > (lastToolIsPendingRunCommand ? 120.0 : 50.0))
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
                if (focusAction.Length > 0 && focusAction != "thinking")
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
            if (s.Contains("edit") || s.Contains("write") || s.Contains("crea") || s.Contains("escrib") || s.Contains("implement") || s.Contains("agreg"))
                return "coding";
            if (s.Contains("read") || s.Contains("lee") || s.Contains("leyend") || s.Contains("busc") || s.Contains("inspec") || s.Contains("revis") || s.Contains("explor"))
                return "reading";
            if (s.Contains("compil") || s.Contains("build") || s.Contains("run") || s.Contains("verif") || s.Contains("test") || s.Contains("git") || s.Contains("ejecut") || s.Contains("adb"))
                return "terminal";
            if (s.Contains("web") || s.Contains("internet"))
                return "searching";
            if (s.Contains("swarm") || s.Contains("enjam") || s.Contains("coordin"))
                return "coordinating";
            return "thinking";
        }

        private static void MapToolToAction(string toolName, string argsObj, out string action, out string label)
        {
            action = "thinking";
            label = "Pensando...";

            if (toolName == "edit_file")
            {
                string p = CleanArgString(JsonMini.ExtractString(argsObj, "Path"));
                string baseName = GetSafeBaseName(p);
                action = "coding";
                label = baseName.Length > 0 ? ("Editando " + baseName) : "Editando archivo";
            }
            else if (toolName == "write_file")
            {
                string p = CleanArgString(JsonMini.ExtractString(argsObj, "Path"));
                string baseName = GetSafeBaseName(p);
                action = "coding";
                label = baseName.Length > 0 ? ("Creando " + baseName) : "Creando archivo";
            }
            else if (toolName == "read_file")
            {
                string p = CleanArgString(JsonMini.ExtractString(argsObj, "Path"));
                string baseName = GetSafeBaseName(p);
                action = "reading";
                label = baseName.Length > 0 ? ("Leyendo " + baseName) : "Leyendo archivo";
            }
            else if (toolName == "find_by_name" || toolName == "grep_search")
            {
                action = "reading";
                label = "Buscando en código";
            }
            else if (toolName == "read_board")
            {
                action = "reading";
                label = "Leyendo tablero";
            }
            else if (toolName == "run_command")
            {
                string summary = CleanArgString(JsonMini.ExtractString(argsObj, "toolSummary"));
                action = "terminal";
                label = summary.Length > 0 ? summary : "Ejecutando comando";
            }
            else if (toolName == "search_web")
            {
                action = "searching";
                label = "Buscando en la web";
            }
            else if (toolName == "swarm" || toolName == "post_message" || toolName == "invoke_subagent")
            {
                action = "coordinating";
                label = "Coordinando enjambre";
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
