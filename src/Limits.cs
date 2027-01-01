using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Semaphore
{
    // Claude's usage limits: the 5-hour window and the week, in percent, as /usage shows them.
    //
    // Claude Code gives these figures to no hook, and its status line (which gets them) does not run in VS Code. What it
    // does is keep the last figures it fetched (on /usage, or at the limit) in ~/.claude.json. Those exact figures are
    // the anchors. Between them the program counts what the transcripts say was used since, weighted per model by
    // what the anchors so far showed, and adds it on top: an estimate, marked with "≈". Each new /usage corrects it.
    // The program never asks Anthropic for anything and never touches the sign-in of Claude Code.

    // An exact figure from Claude Code, with what the transcripts showed was used in each window up to that moment.
    sealed class UsageAnchor
    {
        public long AtMs { get; set; }
        public double? Five { get; set; }
        public long FiveResetMs { get; set; }
        public double? Week { get; set; }
        public long WeekResetMs { get; set; }
        public Dictionary<string, double> FiveCost { get; set; }
        public Dictionary<string, double> WeekCost { get; set; }
        // Which way of counting the use these costs were made with (see UsageMath.CostVersion).
        public int CostVersion { get; set; }
        // The plan the figure was taken on (Claude Code's "organizationType", such as claude_pro): a limit of another
        // plan has another size, so only figures of the current plan teach the weights.
        public string Plan { get; set; }
        // The account the figure belongs to (Claude Code notes it with the figures since 2.1.33x); null for figures
        // saved before. The percentage of one account says nothing of the window of another; the weights, which
        // depend only on the plan, are shared.
        public string Account { get; set; }

        [ScriptIgnore] public DateTime At { get { return Ms(AtMs); } }
        [ScriptIgnore] public DateTime FiveReset { get { return Ms(FiveResetMs); } }
        [ScriptIgnore] public DateTime WeekReset { get { return Ms(WeekResetMs); } }

        internal static DateTime Ms(long ms) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms); }
        internal static long ToMs(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
    }

    // One limit as it stands now.
    sealed class LimitView
    {
        public bool Known;          // a percentage can be given
        public double Percent;
        public bool Exact;          // the figure is Claude Code's own, nothing was used since
        public bool NotStarted;     // the 5-hour window begins with the next message
        public DateTime Reset;      // UTC; MinValue when unknown
        public bool ResetApprox;
        public double ExactPercent; // the last exact figure in this window, and when it was taken
        public DateTime ExactAt;
        public bool HasExact;
        public bool NewModel;       // a noticeable part of the use since is by a model with few exact figures: its weight is a guess
    }

    sealed class LimitsSnapshot
    {
        public LimitView Five, Week;
        public bool AnyAnchor;
        // ~/.claude.json was read and names no plan: a sign-in by API key (or Bedrock, Vertex), which has no 5-hour
        // or weekly limit of a subscription.
        public bool NoSubscription;
        // How far the estimate was off at the last exact figures, as a share of what it had added since the figure
        // before (smoothed): what the background /usage sets its threshold by (see UsageRefresh.Rise).
        public double FiveMiss = UsageRefresh.UsualMiss, WeekMiss = UsageRefresh.UsualMiss;
        // The use of today (the local day) and of the last 30 days, in tokens and at API prices.
        public Spend Today = new Spend(), Month = new Spend();
        // Percent of the weekly limit per unit of cost, per model, as the exact figures taught them; null without them.
        public UsageMath.Weights WeekWeights, FiveWeights;
    }

    sealed class Spend
    {
        public long Tokens;
        public double Usd;
        // Models used with no API price known: their tokens are counted, their cost is not.
        public List<string> Unpriced = new List<string>();
    }

    // The arithmetic, apart from files, so that it can be tested.
    static class UsageMath
    {
        // Tokens weighted as the official figures showed them to count: writing to the cache a little dearer than plain
        // input, the reply dearest, and reading the cache very cheap (a fortieth). With the reads at a tenth, as they
        // are priced, the percent per unit drifted by a tenth over one long session, whose use is mostly reads of a
        // large context; at a fortieth, every exact figure of two 5-hour windows and two weeks agreed to about 3%.
        internal static double Cost(long input, long cacheWrite, long cacheRead, long output)
        {
            return input + 1.25 * cacheWrite + 0.025 * cacheRead + 5.0 * output;
        }

        // Raised when Cost changes: the use stored with older figures is counted again.
        internal const int CostVersion = 3;

        internal sealed class Sample
        {
            public Dictionary<string, double> Cost;
            public double Percent;
            public DateTime At;
        }

        internal sealed class Weights
        {
            public double Common;
            public Dictionary<string, double> ByModel = new Dictionary<string, double>();
            // How much the anchors say of each model: about 1 for an anchor made by that model alone, the square of its
            // share for a mixed one (a tenth of the use of a window says a hundredth), older anchors less.
            public Dictionary<string, double> Evidence = new Dictionary<string, double>();

            // A model with figures of its own has its own weight; a new one of a known family (claude-opus-6 after
            // claude-opus-5-5) takes the weight of that family until it has figures; any other the common one.
            public double For(string model)
            {
                double w;
                if (model == null) return Common;
                if (ByModel.TryGetValue(model, out w)) return w;
                return OfFamily(model);
            }

            // The weight of the other models of its family, those with more evidence counting more; the common one
            // when there are none.
            internal double OfFamily(string model)
            {
                string family = Family(model);
                if (family == null) return Common;
                double all = 0, sum = 0, e;
                var kin = ByModel.Keys.Where(k => k != model && Family(k) == family && Evidence.TryGetValue(k, out e) && e > 0).ToList();
                foreach (string k in kin) all += Evidence[k];
                foreach (string k in kin) sum += Evidence[k] / all * ByModel[k];
                return kin.Count > 0 ? sum : Common;
            }
        }

        // "claude-opus-5-5" -> "claude-opus": the name without its version numbers and dates.
        internal static string Family(string model)
        {
            if (string.IsNullOrEmpty(model)) return null;
            var parts = model.Split('-').TakeWhile(p => p.Length > 0 && !char.IsDigit(p[0])).ToList();
            return parts.Count >= 2 ? string.Join("-", parts) : null;
        }

        // Below this evidence the weight of a model rests mostly on its family, not on its own figures.
        internal const double Enough = 0.2;
        // The strength of the constant pull towards the family's weight, in the same measure as the evidence. Stronger
        // for the week: a new model is a small part of it for days, and all the anchors of a week carry the same error
        // of the main model's weight, so many of them say hardly more than one (with the pull of the 5 hours the weight
        // of Opus 5.6 went down with every anchor, to a third of its family's).
        internal const double FivePull = 0.05, WeekPull = 1;

        // Whether models with few figures of their own added a noticeable part (a point or more) to the estimate: a new
        // model at work. A few calls of a rarely used one (Haiku for small tasks) are no reason to ask for /usage.
        internal static bool FewFigures(Weights w, Dictionary<string, double> since)
        {
            double e;
            return since.Where(kv => !w.Evidence.TryGetValue(kv.Key, out e) || e < Enough).Sum(kv => w.For(kv.Key) * kv.Value) >= 1;
        }

        // Percent per unit of cost, one figure per model, fitted to the anchors (newer ones count more). A model with
        // little evidence stays near its family's figure (the common one without a family); a model never seen gets that.
        // Null without anchors.
        internal static Weights Fit(IList<Sample> samples, DateTime now, double pull = FivePull)
        {
            var use = samples.Where(s => s.Cost != null && s.Percent >= 1 && s.Cost.Values.Sum() > 0).ToList();
            if (use.Count == 0) return null;
            int n = use.Count;
            var r = new double[n];
            var total = new double[n];
            for (int a = 0; a < n; a++)
            {
                double age = Math.Max(0, (now - use[a].At).TotalDays);
                r[a] = Math.Pow(0.5, age / 14.0) / Math.Pow(Math.Max(use[a].Percent, 5), 2);
                total[a] = use[a].Cost.Values.Sum();
            }
            double num = 0, den = 0;
            for (int a = 0; a < n; a++) { num += r[a] * use[a].Percent * total[a]; den += r[a] * total[a] * total[a]; }
            var w = new Weights { Common = num / den };
            var models = use.SelectMany(s => s.Cost.Keys).Distinct().ToList();
            foreach (string m in models)
            {
                w.ByModel[m] = w.Common;
                double e = 0, x;
                for (int a = 0; a < n; a++) if (use[a].Cost.TryGetValue(m, out x) && x > 0) e += r[a] * x * x;
                w.Evidence[m] = e * w.Common * w.Common;
            }
            // A pull towards the family's figure, in two parts. One is measured by the model's own share of the figures:
            // measured by all of them, a model used less (Sonnet next to Opus) kept nearly the common weight however
            // clearly its own figures showed it counts for less. The other is the same for every model, so it matters
            // only while there is little evidence: without it one anchor with a small part of a new model gave that model
            // whatever the rounding of the others left over (Opus 5.6 came out at a fifth of Opus 5.5, and the estimate
            // stood still while the limit went up).
            for (int pass = 0; pass < 40; pass++)
            {
                foreach (string m in models)
                {
                    double nm = 0, dm = 0;
                    for (int a = 0; a < n; a++)
                    {
                        double x;
                        if (!use[a].Cost.TryGetValue(m, out x) || x <= 0) continue;
                        double others = 0;
                        foreach (var kv in use[a].Cost) if (kv.Key != m) others += w.For(kv.Key) * kv.Value;
                        nm += r[a] * x * (use[a].Percent - others);
                        dm += r[a] * x * x;
                    }
                    if (dm <= 0) continue;
                    double lambda = 0.05 * dm + pull / (w.Common * w.Common);
                    double v = (nm + lambda * w.OfFamily(m)) / (dm + lambda);
                    w.ByModel[m] = Math.Max(w.Common / 5, Math.Min(w.Common * 5, v));
                }
            }
            return w;
        }

        // Where a window really began. Anthropic sometimes resets the limits early without moving the reset time: an
        // exact figure then falls well below the one before it in the same window, and the use before the fall is no
        // longer part of the window. The start moves to the figure before the fall (the last fall up to "upTo").
        internal static DateTime WindowStart(IEnumerable<KeyValuePair<DateTime, double>> figures, DateTime start, DateTime upTo)
        {
            double last = -1;
            DateTime lastAt = DateTime.MinValue;
            foreach (var f in figures.Where(f => f.Key >= start && f.Key <= upTo).OrderBy(f => f.Key))
            {
                if (last >= 0 && f.Value < last - 5) start = lastAt;
                last = f.Value;
                lastAt = f.Key;
            }
            return start;
        }

        internal static double Apply(Weights w, Dictionary<string, double> cost)
        {
            double p = 0;
            foreach (var kv in cost) p += w.For(kv.Key) * kv.Value;
            return p;
        }
    }

    sealed class UsageTracker
    {
        // A month of transcripts, for the use at API prices; the limits need only the last week of it.
        const int KeepDays = 31;
        readonly object gate = new object();
        readonly Dictionary<string, UsageStep> entries = new Dictionary<string, UsageStep>();
        readonly Dictionary<string, UsageCompaction> compactions = new Dictionary<string, UsageCompaction>();
        readonly Dictionary<string, long> offsets = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        List<UsageAnchor> anchors = new List<UsageAnchor>();
        DateTime claudeJsonWritten;
        bool scanned;
        Timer timer;
        volatile LimitsSnapshot snapshot = new LimitsSnapshot { Five = new LimitView(), Week = new LimitView() };

        public LimitsSnapshot Snapshot { get { return snapshot; } }
        // A new exact figure arrived (on the timer thread).
        public event Action AnchorAdded;

        static string AnchorsPath { get { return Path.Combine(AppPaths.DataDir, "usage-limits.json"); } }
        static string ClaudeJson { get { return ClaudeHome.JsonPath; } }

        public void Start()
        {
            LoadAnchors();
            LoadContextLimits();
            timer = new Timer(_ => Update(), null, 1000, 30000);
        }

        public void Stop()
        {
            if (timer != null) timer.Dispose();
        }

        int busy;
        bool spendLogged;

        void Update()
        {
            // The first pass reads days of transcripts and can outlast the timer period.
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                ScanTranscripts();
                RecountOld();
                ReadClaudeJson();
                LimitsSnapshot s = Compute(DateTime.UtcNow);
                snapshot = s;
                // The finished windows are kept now and then, whether or not the statistics are ever opened.
                if (DateTime.UtcNow - historyAt > TimeSpan.FromMinutes(10) && s.AnyAnchor && !s.NoSubscription) History();
                if (!spendLogged)
                {
                    spendLogged = true;
                    Log.Write(string.Format(CultureInfo.InvariantCulture, "Use at API prices: today {0:0.0}M tokens ${1:0.00}, 30 days {2:0.0}M tokens ${3:0.00}{4}",
                        s.Today.Tokens / 1e6, s.Today.Usd, s.Month.Tokens / 1e6, s.Month.Usd,
                        s.Month.Unpriced.Count > 0 ? ", no price for " + string.Join(", ", s.Month.Unpriced) : ""));
                    UsageReport r = Report(DateTime.UtcNow.AddDays(-30), DateTime.UtcNow);
                    Func<UsageAmount, string> share = a => string.Format(CultureInfo.InvariantCulture, "{0:0}%/{1}",
                        100 * a.Usd / Math.Max(r.Total.Usd, 1e-9),
                        // A part with no use at all (no cold start yet, say) has no share of the limit either.
                        a.Weeks.HasValue && r.Total.Weeks > 0 ? (100 * a.Weeks.Value / r.Total.Weeks.Value).ToString("0", CultureInfo.InvariantCulture) + "%" : "-");
                    Log.Write(string.Format(CultureInfo.InvariantCulture,
                        "Use of 30 days ($/limit): {0} steps, {1:0.00} weeks of the limit; reading {2}, writing {3}, replies {4}; large context {5}, cold starts {6} ({7}), compactions {8}, sessions {9}",
                        r.Total.Count, r.Total.Weeks ?? 0, share(r.Reading), share(r.Writing), share(r.Replies), share(r.LargeContext),
                        share(r.ColdStarts), r.ColdStarts.Count, r.Compactions, r.Sessions.Count));
                }
            }
            catch (Exception ex) { Log.Write("Usage limits: " + ex.Message); }
            finally { Interlocked.Exchange(ref busy, 0); }
        }

        // ---- the transcripts: what each reply used ----

        static readonly Regex ModelRx = new Regex("\"message\":\\{\"model\":\"([^\"]+)\",\"id\":\"([^\"]+)\"", RegexOptions.Compiled);
        static readonly Regex NumRx = new Regex("\"(input_tokens|cache_creation_input_tokens|cache_read_input_tokens|output_tokens|ephemeral_5m_input_tokens|ephemeral_1h_input_tokens|web_search_requests)\":(\\d+)", RegexOptions.Compiled);
        static readonly Regex TimeRx = new Regex("\"timestamp\":\"([^\"]+)\"", RegexOptions.Compiled);
        static readonly Regex RequestRx = new Regex("\"requestId\":\"([^\"]+)\"", RegexOptions.Compiled);

        void ScanTranscripts()
        {
            string root = Path.Combine(SessionRegistry.ClaudeDir, "projects");
            if (!Directory.Exists(root)) { scanned = true; return; }
            DateTime since = DateTime.UtcNow.AddDays(-KeepDays);
            foreach (string path in Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories))
            {
                try
                {
                    var info = new FileInfo(path);
                    if (info.LastWriteTimeUtc < since) continue;
                    long from;
                    offsets.TryGetValue(path, out from);
                    if (info.Length < from) from = 0;
                    if (info.Length == from) continue;
                    currentPath = path;
                    SetSession(path);
                    offsets[path] = ReadFrom(path, from);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            lock (gate)
            {
                foreach (string key in entries.Where(kv => kv.Value.At < since).Select(kv => kv.Key).ToList()) entries.Remove(key);
                foreach (string key in compactions.Where(kv => kv.Value.At < since).Select(kv => kv.Key).ToList()) compactions.Remove(key);
            }
            SaveContextLimits();
            scanned = true;
        }

        // Reads whole lines from the offset on and returns where the next read starts (a line still being written
        // is left for the next time).
        long ReadFrom(string path, long from)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.Seek(from, SeekOrigin.Begin);
                var buffer = new MemoryStream();
                long lineStart = from;
                int b;
                var chunk = new byte[1 << 16];
                int read;
                long pos = from;
                while ((read = fs.Read(chunk, 0, chunk.Length)) > 0)
                {
                    for (int i = 0; i < read; i++)
                    {
                        b = chunk[i];
                        pos++;
                        if (b == '\n')
                        {
                            Line(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
                            buffer.SetLength(0);
                            lineStart = pos;
                        }
                        else buffer.WriteByte((byte)b);
                    }
                }
                return lineStart;
            }
        }

        void Line(string line)
        {
            NoteCompaction(line);
            if (line.IndexOf("\"usage\"", StringComparison.Ordinal) < 0 || line.IndexOf("\"role\":\"assistant\"", StringComparison.Ordinal) < 0) return;
            Match model = ModelRx.Match(line);
            if (!model.Success) return;
            if (currentPath != null && !model.Groups[1].Value.StartsWith("<", StringComparison.Ordinal)
                && line.IndexOf("\"isSidechain\":true", StringComparison.Ordinal) < 0)
                lastModel[currentPath] = model.Groups[1].Value;
            // The usage and the time come after the reply text, so the last match of each is the real one.
            long input = 0, write = 0, readCache = 0, output = 0, searches = 0;
            long? write5m = null, write1h = null;
            foreach (Match m in NumRx.Matches(line))
            {
                long v = long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                switch (m.Groups[1].Value)
                {
                    case "input_tokens": input = v; break;
                    case "cache_creation_input_tokens": write = v; break;
                    case "cache_read_input_tokens": readCache = v; break;
                    case "ephemeral_5m_input_tokens": write5m = v; break;
                    case "ephemeral_1h_input_tokens": write1h = v; break;
                    case "web_search_requests": searches = v; break;
                    default: output = v; break;
                }
            }
            // Writes for an hour cost more than for 5 minutes; without the split they count as 5-minute ones.
            if (!write5m.HasValue && !write1h.HasValue) write5m = write;
            MatchCollection times = TimeRx.Matches(line);
            if (times.Count == 0) return;
            DateTime at;
            if (!DateTime.TryParse(times[times.Count - 1].Groups[1].Value, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out at)) return;
            MatchCollection req = RequestRx.Matches(line);
            // A reply is written in several lines with the same message id; the last one counts.
            string key = model.Groups[2].Value + "|" + (req.Count > 0 ? req[req.Count - 1].Groups[1].Value : "");
            // Like the usage, the speed is the last one in the line: the reply text before it may quote the words.
            int speed = line.LastIndexOf("\"speed\":\"", StringComparison.Ordinal);
            bool fast = speed >= 0 && string.CompareOrdinal(line, speed + 9, "fast\"", 0, 5) == 0;
            var e = new UsageStep
            {
                At = at, Model = model.Groups[1].Value, Session = currentSession, Path = currentSessionPath,
                Sidechain = currentSide || line.IndexOf("\"isSidechain\":true", StringComparison.Ordinal) >= 0,
                Input = input, Write5m = write5m ?? 0, Write1h = write1h ?? 0, Read = readCache, Output = output, Searches = searches, Fast = fast,
            };
            lock (gate) entries[key] = e;
        }

        // ---- the context window: where Claude Code compacts on its own, per model ----

        // The size of the context at which each model was last compacted automatically: the point to measure "how
        // full" against. Learnt from the transcripts (Claude Code notes it in each compaction), kept between runs.
        readonly Dictionary<string, long> contextLimits = new Dictionary<string, long>();
        readonly Dictionary<string, string> lastModel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string currentPath;
        bool contextChanged;
        static readonly Regex PreTokensRx = new Regex("\"preTokens\":(\\d+)", RegexOptions.Compiled);

        static string ContextPath { get { return Path.Combine(AppPaths.DataDir, "context-limits.json"); } }
        const string ContextVersionKey = "_version";
        const long ContextVersion = 2;

        // The context size at which this model gets compacted, or 0 when no automatic compaction of it was seen.
        public long ContextLimit(string model)
        {
            long v;
            lock (gate) return model != null && contextLimits.TryGetValue(model, out v) ? v : 0;
        }

        // Which session the file being read belongs to: a session's own transcript is <id>.jsonl, a subagent's is
        // <id>/subagents/<agent>.jsonl and counts with that session.
        string currentSession, currentSessionPath;
        bool currentSide;

        void SetSession(string path)
        {
            string dir = Path.GetDirectoryName(path);
            currentSide = string.Equals(Path.GetFileName(dir), "subagents", StringComparison.OrdinalIgnoreCase);
            if (currentSide)
            {
                string sessionDir = Path.GetDirectoryName(dir);
                currentSession = Path.GetFileName(sessionDir);
                currentSessionPath = Path.Combine(Path.GetDirectoryName(sessionDir), currentSession + ".jsonl");
            }
            else
            {
                currentSession = Path.GetFileNameWithoutExtension(path);
                currentSessionPath = path;
            }
        }

        void NoteCompaction(string line)
        {
            if (line.IndexOf("\"compact_boundary\"", StringComparison.Ordinal) >= 0 && currentSession != null)
            {
                Match t = TimeRx.Match(line);
                DateTime at;
                if (t.Success && DateTime.TryParse(t.Groups[1].Value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out at))
                    lock (gate) compactions[currentSession + "|" + t.Groups[1].Value] = new UsageCompaction { At = at, Session = currentSession };
            }
            if (line.IndexOf("\"compactMetadata\"", StringComparison.Ordinal) < 0 || line.IndexOf("\"trigger\":\"auto\"", StringComparison.Ordinal) < 0) return;
            // A summary prepared in the background notes the size at which the preparation started, well below the
            // point where Claude Code compacts; only a compaction made at that point tells the limit.
            if (line.IndexOf("\"precomputed\":true", StringComparison.Ordinal) >= 0) return;
            Match m = PreTokensRx.Match(line);
            string model;
            if (!m.Success || currentPath == null || !lastModel.TryGetValue(currentPath, out model)) return;
            long tokens = long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            lock (gate)
            {
                long old;
                if (contextLimits.TryGetValue(model, out old) && old == tokens) return;
                contextLimits[model] = tokens;
            }
            contextChanged = true;
        }

        void LoadContextLimits()
        {
            try
            {
                if (!File.Exists(ContextPath)) return;
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, long>>(File.ReadAllText(ContextPath, Encoding.UTF8));
                // A file without the version may hold a limit taken from a background summary; the first pass
                // learns the limits again from the transcripts.
                long v;
                if (d == null || !d.TryGetValue(ContextVersionKey, out v) || v < ContextVersion) { contextChanged = true; return; }
                lock (gate) foreach (var kv in d) if (kv.Key != ContextVersionKey) contextLimits[kv.Key] = kv.Value;
            }
            catch (Exception ex) { Log.Write("context-limits.json could not be read: " + ex.Message); }
        }

        void SaveContextLimits()
        {
            if (!contextChanged || AppPaths.Disabled) return;
            contextChanged = false;
            try
            {
                string json;
                var d = new Dictionary<string, long> { { ContextVersionKey, ContextVersion } };
                lock (gate) foreach (var kv in contextLimits) d[kv.Key] = kv.Value;
                json = new JavaScriptSerializer().Serialize(d);
                File.WriteAllText(ContextPath, json, new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("context-limits.json could not be written: " + ex.Message); }
        }

        Dictionary<string, double> CostByModel(DateTime from, DateTime to)
        {
            var d = new Dictionary<string, double>();
            lock (gate)
                foreach (UsageStep e in entries.Values)
                    if (e.At >= from && e.At < to)
                    {
                        double v;
                        d.TryGetValue(e.Model, out v);
                        d[e.Model] = v + e.Cost;
                    }
            return d;
        }

        DateTime FirstUseAfter(DateTime t)
        {
            DateTime first = DateTime.MaxValue;
            lock (gate)
                foreach (UsageStep e in entries.Values)
                    if (e.At >= t && e.At < first) first = e.At;
            return first;
        }

        // ---- the exact figures ----

        void ReadClaudeJson()
        {
            string path = ClaudeJson;
            if (!scanned || !File.Exists(path)) return;
            DateTime written = File.GetLastWriteTimeUtc(path);
            if (written == claudeJsonWritten) return;
            claudeJsonWritten = written;
            string text;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8))
                text = r.ReadToEnd();
            string plan = ParsePlan(text);
            currentPlan = plan;
            currentAccount = ParseAccount(text);
            noSubscription = NoSubscriptionIn(text);
            if (plan != null) AssignPlan(plan);
            UsageAnchor a = ParseCache(text);
            if (a == null) return;
            a.Plan = plan;
            lock (gate) if (anchors.Any(x => x.AtMs == a.AtMs)) return;
            // Before the new figure replaces it: how far the estimate shown until now was from it.
            LimitsSnapshot shown = snapshot;
            double five0 = fiveMiss, week0 = weekMiss;
            if (a.Five.HasValue) fiveMiss = UsageRefresh.Learn(fiveMiss, shown.Five, a.Five.Value, a.FiveReset);
            if (a.Week.HasValue) weekMiss = UsageRefresh.Learn(weekMiss, shown.Week, a.Week.Value, a.WeekReset);
            if (fiveMiss != five0 || weekMiss != week0)
                Log.Write(string.Format(CultureInfo.InvariantCulture,
                    "Usage limits: the estimate was {0:0.0}/{1:0.0} against {2}/{3}; misses {4:0.00}/{5:0.00}, /usage after a rise of {6:0.0}/{7:0.0} points",
                    shown.Five.Percent, shown.Week.Percent, a.Five, a.Week, fiveMiss, weekMiss,
                    UsageRefresh.Rise(UsageRefresh.FiveRise, UsageRefresh.NearFiveRise, fiveMiss),
                    UsageRefresh.Rise(UsageRefresh.WeekRise, UsageRefresh.NearWeekRise, weekMiss)));
            Recount(a);
            lock (gate)
            {
                // /usage run in the background often repeats the figures of the last one: the newer replaces it (the
                // estimate starts from the latest exact time), so the history is not filled with copies.
                UsageAnchor last = anchors.OrderBy(x => x.AtMs).LastOrDefault();
                if (last != null && SameFigures(last, a)) anchors.Remove(last);
                anchors.Add(a);
                DateTime old = DateTime.UtcNow.AddDays(-90);
                anchors = anchors.Where(x => x.At >= old).OrderBy(x => x.AtMs).ToList();
                if (anchors.Count > MaxAnchors) anchors.RemoveRange(0, anchors.Count - MaxAnchors);
            }
            SaveAnchors();
            Log.Write("Usage limits: exact figures from Claude Code, 5 hours " + Fmt(a.Five) + "%, week " + Fmt(a.Week) + "%");
            var h = AnchorAdded;
            if (h != null) h();
        }

        static string Fmt(double? v) { return v.HasValue ? v.Value.ToString("0", CultureInfo.InvariantCulture) : "?"; }

        volatile string currentPlan, currentAccount;
        // Learnt anew after each start: the first exact figures set them.
        double fiveMiss = UsageRefresh.UsualMiss, weekMiss = UsageRefresh.UsualMiss;
        volatile bool noSubscription;

        static readonly Regex PlanRx =new Regex("\"organizationType\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        // The plan of the signed-in account as Claude Code keeps it in ~/.claude.json, or null.
        internal const int MaxAnchors = 1000;

        // No plan named, no subscription billed and no figures of /usage ever kept: a sign-in without a subscription.
        // Any one of them is enough to count as a subscription, so that a version of Claude Code that stops writing one
        // does not hide the limits of someone who has them. The plan and the billing come with the account's profile,
        // which Claude Code does not fetch while its non-essential traffic is switched off; the billing kind stays from
        // the sign-in.
        static readonly Regex BillingRx = new Regex("\"billingType\"\\s*:\\s*\"([^\"]*subscription[^\"]*)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        internal static bool NoSubscriptionIn(string claudeJson)
        {
            return ParsePlan(claudeJson) == null && !BillingRx.IsMatch(claudeJson)
                && claudeJson.IndexOf("\"cachedUsageUtilization\"", StringComparison.Ordinal) < 0;
        }

        // The account signed in to Claude Code (its "oauthAccount"), or null.
        static readonly Regex AccountRx = new Regex("\"accountUuid\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        internal static string ParseAccount(string claudeJson)
        {
            int key = claudeJson.IndexOf("\"oauthAccount\"", StringComparison.Ordinal);
            if (key < 0) return null;
            int start = claudeJson.IndexOf('{', key);
            if (start < 0) return null;
            int end = MatchingBrace(claudeJson, start);
            if (end < 0) return null;
            Match m = AccountRx.Match(claudeJson, start, end - start + 1);
            return m.Success ? m.Groups[1].Value : null;
        }

        // For the settings page: false when ~/.claude.json exists and names no plan (a sign-in without a subscription),
        // true otherwise, also when it cannot be read.
        internal static bool HasSubscription()
        {
            try
            {
                if (!File.Exists(ClaudeJson)) return true;
                using (var fs = new FileStream(ClaudeJson, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs, Encoding.UTF8))
                    return !NoSubscriptionIn(r.ReadToEnd());
            }
            catch (Exception) { return true; }
        }

        // The same percentages in the same windows (a reset within half an hour is the same one).
        internal static bool SameFigures(UsageAnchor x, UsageAnchor y)
        {
            return x.Plan == y.Plan && x.Account == y.Account && x.Five == y.Five && x.Week == y.Week
                && (!x.Five.HasValue || Math.Abs((x.FiveReset - y.FiveReset).TotalMinutes) < 30)
                && (!x.Week.HasValue || Math.Abs((x.WeekReset - y.WeekReset).TotalMinutes) < 30);
        }

        // The figures of an account: those noted with it, and those saved before accounts were noted (from a window long
        // gone by now, or of this account). All of them when the account is not known.
        internal static List<UsageAnchor> OfAccount(List<UsageAnchor> list, string account)
        {
            if (account == null) return list;
            return list.Where(x => x.Account == null || x.Account == account).ToList();
        }

        internal static string ParsePlan(string text)
        {
            Match m = PlanRx.Match(text);
            return m.Success ? m.Groups[1].Value : null;
        }

        // Figures saved before the plan was noted were taken on the plan of that time, which is the current one
        // unless it changed in between; a change would show as figures that do not fit, and they age out.
        void AssignPlan(string plan)
        {
            bool changed = false;
            lock (gate)
                foreach (UsageAnchor x in anchors)
                    if (x.Plan == null) { x.Plan = plan; changed = true; }
            if (changed) SaveAnchors();
        }

        // The use in each window up to the figure, counted the current way; a window that began before the transcripts
        // still kept here cannot be counted, and that figure then only gives the percentage, not the weights.
        void Recount(UsageAnchor a)
        {
            DateTime kept = DateTime.UtcNow.AddDays(-KeepDays);
            List<UsageAnchor> all;
            lock (gate) all = anchors.Where(x => x.AtMs != a.AtMs).Concat(new[] { a }).ToList();
            DateTime five = a.Five.HasValue ? Start(all, a.FiveReset.AddHours(-5), a.FiveReset, true, a.At) : a.FiveReset.AddHours(-5);
            DateTime week = a.Week.HasValue ? Start(all, a.WeekReset.AddDays(-7), a.WeekReset, false, a.At) : a.WeekReset.AddDays(-7);
            a.FiveCost = a.Five.HasValue && a.FiveReset > a.At && five >= kept ? CostByModel(five, a.At) : null;
            a.WeekCost = a.Week.HasValue && a.WeekReset > a.At && week >= kept ? CostByModel(week, a.At) : null;
            a.CostVersion = UsageMath.CostVersion;
        }

        // The start of the window that ends at "reset", moved past an early reset seen in the figures up to "upTo".
        static DateTime Start(IEnumerable<UsageAnchor> list, DateTime start, DateTime reset, bool five, DateTime upTo)
        {
            return UsageMath.WindowStart(list
                .Where(x => five ? x.Five.HasValue && Math.Abs((x.FiveReset - reset).TotalMinutes) < 30
                                 : x.Week.HasValue && Math.Abs((x.WeekReset - reset).TotalMinutes) < 30)
                .Select(x => new KeyValuePair<DateTime, double>(x.At, five ? x.Five.Value : x.Week.Value)), start, upTo);
        }

        // Figures saved with an older way of counting are counted again, once, after the transcripts were read.
        void RecountOld()
        {
            List<UsageAnchor> old;
            lock (gate) old = anchors.Where(x => x.CostVersion < UsageMath.CostVersion).ToList();
            if (old.Count == 0) return;
            foreach (UsageAnchor a in old) Recount(a);
            SaveAnchors();
            Log.Write("Usage limits: " + old.Count + " saved figure(s) counted again the current way");
        }

        // The block "cachedUsageUtilization" of ~/.claude.json. Only that block is parsed: the file has keys that differ
        // only in letter case, which a parser of the whole file refuses.
        internal static UsageAnchor ParseCache(string text)
        {
            int key = text.IndexOf("\"cachedUsageUtilization\"", StringComparison.Ordinal);
            if (key < 0) return null;
            int start = text.IndexOf('{', key);
            if (start < 0) return null;
            int end = MatchingBrace(text, start);
            if (end < 0) return null;
            var d = Json.Parse(text.Substring(start, end - start + 1)) as IDictionary<string, object>;
            if (d == null) return null;
            object at;
            if (!d.TryGetValue("fetchedAtMs", out at) || at == null) return null;
            var u = d.ContainsKey("utilization") ? d["utilization"] as IDictionary<string, object> : null;
            if (u == null) return null;
            var a = new UsageAnchor { AtMs = Convert.ToInt64(at, CultureInfo.InvariantCulture) };
            object account;
            if (d.TryGetValue("accountUuid", out account)) a.Account = account as string;
            long reset;
            a.Five = Window(u, "five_hour", out reset);
            a.FiveResetMs = reset;
            a.Week = Window(u, "seven_day", out reset);
            a.WeekResetMs = reset;
            return a.Five.HasValue || a.Week.HasValue ? a : null;
        }

        static double? Window(IDictionary<string, object> u, string name, out long resetMs)
        {
            resetMs = 0;
            var w = u.ContainsKey(name) ? u[name] as IDictionary<string, object> : null;
            if (w == null || !w.ContainsKey("utilization") || w["utilization"] == null) return null;
            DateTimeOffset reset;
            if (w.ContainsKey("resets_at") && w["resets_at"] is string
                && DateTimeOffset.TryParse((string)w["resets_at"], CultureInfo.InvariantCulture, DateTimeStyles.None, out reset))
                resetMs = reset.ToUnixTimeMilliseconds();
            if (resetMs == 0) return null;
            return Convert.ToDouble(w["utilization"], CultureInfo.InvariantCulture);
        }

        static int MatchingBrace(string s, int open)
        {
            int depth = 0;
            bool inString = false;
            for (int i = open; i < s.Length; i++)
            {
                char c = s[i];
                if (inString)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inString = false;
                }
                else if (c == '"') inString = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) return i;
            }
            return -1;
        }

        void LoadAnchors()
        {
            try
            {
                if (!File.Exists(AnchorsPath)) return;
                var list = new JavaScriptSerializer().Deserialize<List<UsageAnchor>>(File.ReadAllText(AnchorsPath, Encoding.UTF8));
                if (list != null) lock (gate) anchors = list.OrderBy(x => x.AtMs).ToList();
            }
            catch (Exception ex) { Log.Write("usage-limits.json could not be read: " + ex.Message); }
        }

        void SaveAnchors()
        {
            if (AppPaths.Disabled) return;
            try
            {
                string json;
                lock (gate) json = new JavaScriptSerializer().Serialize(anchors);
                File.WriteAllText(AnchorsPath, json, new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("usage-limits.json could not be written: " + ex.Message); }
        }

        // ---- now ----

        LimitsSnapshot Compute(DateTime now)
        {
            List<UsageAnchor> list;
            lock (gate) list = anchors.ToList();
            var s = new LimitsSnapshot { AnyAnchor = list.Count > 0, NoSubscription = noSubscription, FiveMiss = fiveMiss, WeekMiss = weekMiss };
            UsageMath.Weights five, week;
            s.Five = View(list, now, true, out five);
            s.Week = View(list, now, false, out week);
            s.FiveWeights = five;
            s.WeekWeights = week;
            s.Today = SpendSince(DateTime.Today.ToUniversalTime());
            s.Month = SpendSince(now.AddDays(-30));
            return s;
        }

        // The statistics of a period (see UsageStats); the share of the limit only with a subscription.
        public UsageReport Report(DateTime fromUtc, DateTime toUtc)
        {
            LimitsSnapshot s = snapshot;
            List<UsageStep> steps;
            List<UsageCompaction> comps;
            lock (gate)
            {
                steps = entries.Values.ToList();
                comps = compactions.Values.ToList();
            }
            UsageReport r = UsageStats.Build(steps, comps, fromUtc, toUtc, s.NoSubscription ? null : s.WeekWeights);
            r.ApiKey = s.NoSubscription;
            return r;
        }

        // The history of the 5-hour windows and the weeks (see LimitHistory), with the finished ones kept in
        // limit-history.json for good: the transcripts and figures they come from do not stay.
        public LimitHistoryReport History()
        {
            LimitsSnapshot s = snapshot;
            List<UsageAnchor> list;
            List<UsageStep> steps;
            lock (gate)
            {
                list = anchors.ToList();
                steps = entries.Values.ToList();
            }
            DateTime now = DateTime.UtcNow;
            DateTime keptFrom = now.AddDays(-KeepDays);
            LimitHistoryReport r = LimitHistory.Build(list, steps, s.FiveWeights, s.WeekWeights, now, keptFrom);
            // Before the first reading of the transcripts the windows would look unused: nothing is kept from them.
            if (!scanned) return r;
            lock (historyGate)
            {
                LoadHistory();
                List<LimitWindow> fives, weeks;
                bool changed = LimitHistory.Merge(r.Fives, keptFives, now, keptFrom, out fives);
                changed |= LimitHistory.Merge(r.Weeks, keptWeeks, now, keptFrom, out weeks);
                r.Fives = fives;
                r.Weeks = weeks;
                if (changed) SaveHistory();
                historyAt = now;
            }
            return r;
        }

        readonly object historyGate = new object();
        List<LimitWindow> keptFives, keptWeeks;
        DateTime historyAt;

        static string HistoryPath { get { return Path.Combine(AppPaths.DataDir, "limit-history.json"); } }

        void LoadHistory()
        {
            if (keptFives != null) return;
            keptFives = new List<LimitWindow>();
            keptWeeks = new List<LimitWindow>();
            try
            {
                if (!File.Exists(HistoryPath)) return;
                var h = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<SavedLimitHistory>(File.ReadAllText(HistoryPath, Encoding.UTF8));
                if (h == null) return;
                if (h.Fives != null) keptFives = h.Fives.Select(LimitHistory.FromSaved).ToList();
                if (h.Weeks != null) keptWeeks = h.Weeks.Select(LimitHistory.FromSaved).ToList();
            }
            catch (Exception ex) { Log.Write("limit-history.json could not be read: " + ex.Message); }
        }

        void SaveHistory()
        {
            if (AppPaths.Disabled) return;
            try
            {
                var h = new SavedLimitHistory
                {
                    Fives = keptFives.OrderBy(w => w.Start).Select(w => LimitHistory.ToSaved(w, false)).ToList(),
                    Weeks = keptWeeks.OrderBy(w => w.Start).Select(w => LimitHistory.ToSaved(w, true)).ToList(),
                };
                string json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(h);
                // Written next to the file and moved over it, so that a crash halfway leaves the old history.
                string temp = HistoryPath + ".tmp";
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                if (File.Exists(HistoryPath)) File.Replace(temp, HistoryPath, null);
                else File.Move(temp, HistoryPath);
            }
            catch (Exception ex) { Log.Write("limit-history.json could not be written: " + ex.Message); }
        }

        // The models used in the last 30 days, for the table of prices.
        public List<string> SeenModels()
        {
            DateTime from = DateTime.UtcNow.AddDays(-30);
            lock (gate)
                return entries.Values.Where(e => e.At >= from && !e.Model.StartsWith("<", StringComparison.Ordinal))
                    .Select(e => e.Model).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Transcripts were read at all: the statistics have something to show.
        public bool AnyUse { get { lock (gate) return entries.Count > 0; } }

        Spend SpendSince(DateTime from)
        {
            var s = new Spend();
            lock (gate)
                foreach (UsageStep e in entries.Values)
                {
                    if (e.At < from) continue;
                    s.Tokens += e.Tokens;
                    if (e.Usd.HasValue) s.Usd += e.Usd.Value;
                    else if (!s.Unpriced.Contains(e.Model)) s.Unpriced.Add(e.Model);
                }
            return s;
        }

        LimitView View(List<UsageAnchor> list, DateTime now, bool five, out UsageMath.Weights w)
        {
            w = null;
            var v = new LimitView { Reset = DateTime.MinValue };
            // The window is counted from figures of the account signed in now; figures of another one (Claude Code
            // signed in with another account) stay only for the weights.
            List<UsageAnchor> own = OfAccount(list, currentAccount);
            UsageAnchor a = own.Where(x => five ? x.Five.HasValue : x.Week.HasValue).OrderByDescending(x => x.AtMs).FirstOrDefault();
            if (a == null) return v;
            // The plan changed since the last exact figure: its limits have another size, nothing is known until /usage.
            string plan = currentPlan;
            if (plan != null && a.Plan != null && plan != a.Plan) return v;
            // Only figures of the current plan: another plan's limit has another size.
            w = UsageMath.Fit(list
                .Where(x => a.Plan == null || x.Plan == a.Plan)
                .Where(x => five ? x.Five.HasValue && x.FiveCost != null : x.Week.HasValue && x.WeekCost != null)
                .Select(x => new UsageMath.Sample { Cost = five ? x.FiveCost : x.WeekCost, Percent = five ? x.Five.Value : x.Week.Value, At = x.At })
                .ToList(), now, five ? UsageMath.FivePull : UsageMath.WeekPull);

            DateTime reset = five ? a.FiveReset : a.WeekReset, start;
            double basePercent = 0;
            DateTime from;
            if (five)
            {
                if (now < reset)
                {
                    start = Start(own, reset.AddHours(-5), reset, true, now);
                }
                else
                {
                    // A new window opens with the first message after the last one closed and lasts five hours.
                    DateTime t = reset;
                    while (true)
                    {
                        DateTime first = FirstUseAfter(t);
                        if (first == DateTime.MaxValue) { v.Known = true; v.NotStarted = true; v.Percent = 0; return v; }
                        if (first.AddHours(5) > now) { start = first; reset = first.AddHours(5); v.ResetApprox = true; break; }
                        t = first.AddHours(5);
                    }
                }
            }
            else
            {
                while (reset <= now) reset = reset.AddDays(7);
                start = Start(own, reset.AddDays(-7), reset, false, now);
            }
            v.Reset = reset;
            if (a.At >= start && a.At < reset)
            {
                basePercent = five ? a.Five.Value : a.Week.Value;
                from = a.At;
                v.HasExact = true;
                v.ExactPercent = basePercent;
                v.ExactAt = a.At;
            }
            else from = start;

            Dictionary<string, double> since = CostByModel(from, now);
            if (since.Count == 0 || since.Values.Sum() <= 0)
            {
                v.Known = true;
                v.Percent = basePercent;
                v.Exact = v.HasExact;
                return v;
            }
            if (w == null) return v;   // used since, but nothing to weigh it by yet
            v.NewModel = UsageMath.FewFigures(w, since);
            v.Known = true;
            v.Percent = Math.Min(100, basePercent + UsageMath.Apply(w, since));
            return v;
        }
    }
}
