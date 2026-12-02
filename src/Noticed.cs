// Hallow Doctor 1.4 - "What Windows noticed": errors and warnings from Windows' event logs, grouped and in plain words (read only).
//   Logs:    System and Application (errors + warnings), plus a few channels that are worth it when they exist:
//            Kernel-PnP/Configuration, DriverFrameworks-UserMode/Operational (also its "device unplugged" notes), WindowsUpdateClient/Operational.
//            Kernel-Power, Disk, storahci / stornvme, WHEA-Logger, Kernel-PnP, Service Control Manager, Application Error / Hang and
//            Windows Update write into System / Application, so they come with those.
//   Grouping: the same source + event id (+ the thing it's about - a service, an app, a disk) is one line with a count and the
//            first / last time; events the table doesn't know are grouped by source + id + their text with the numbers, GUIDs and
//            hex values taken out ("similar text").
//   Words:   a built-in offline table (LogWords) of ~150 common source / id pairs: a plain title, what it means, what you can do, a
//            link to Doctor's own pages, and "harmless - Windows logs this often" for the known noise (DistributedCOM 10016 ...).
//   Reading: off the UI thread, newest first, capped per log; a refresh reads only records newer than the last one seen (LogCache).
//   Privacy: messages can hold user names and paths - they're shown in this window only. status.json and the family pipe get counts.
//   Never:   clears, changes or exports a log by itself. Export is a plain-text summary you save yourself (Save as).
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowDoctor
{
    // ---------------------------------------------------------------- one event (what EventRecord gives us - made up in tests)
    public class LogEntry
    {
        public string Log = "System", Provider = "", Message; public int Id, Level = 2; public long RecordId; public DateTime Time;
        public readonly List<string> Values = new List<string>();
        public string Text { get { return !string.IsNullOrEmpty(Message) ? Message : string.Join(" ", Values); } }
    }

    // ---------------------------------------------------------------- where the events come from
    public class LogRead { public List<LogEntry> Entries = new List<LogEntry>(); public bool Capped, Missing; public string Error; }
    public interface ILogSource
    {
        bool IsFake { get; }
        // errors + warnings (and the few wanted notes, see LogWords.InQuery) of one log since `since`, with a record id above
        // `after`, newest first, at most `cap`
        LogRead Read(string channel, DateTime since, long after, int cap);
        long Newest(string channel);   // the log's newest record id (-1 = unknown) - a cleared log starts again lower
    }

    // the real logs, read only (EventLogReader). Never in test mode.
    public class RealLogSource : ILogSource
    {
        public RealLogSource() { if (Paths.TestMode) throw new InvalidOperationException("the real event logs aren't read in test mode"); }
        public bool IsFake { get { return false; } }
        public LogRead Read(string channel, DateTime since, long after, int cap)
        {
            var r = new LogRead();
            var t = since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            var xpath = "*[System[(" + LogWords.LevelQuery(channel) + ") and TimeCreated[@SystemTime>='" + t + "']" + (after > 0 ? " and EventRecordID > " + after : "") + "]]";
            try
            {
                var q = new EventLogQuery(channel, PathType.LogName, xpath) { ReverseDirection = true };
                using (var rd = new EventLogReader(q))
                {
                    while (true)
                    {
                        using (var rec = rd.ReadEvent())
                        {
                            if (rec == null) break;
                            if (r.Entries.Count >= cap) { r.Capped = true; break; }
                            try { r.Entries.Add(Entry(channel, rec)); } catch { }
                        }
                    }
                }
            }
            catch (EventLogNotFoundException) { r.Missing = true; }
            catch (Exception e) { r.Error = "Couldn't read the " + LogWords.LogName(channel) + " log: " + Crash.NoPaths(e.Message); }
            return r;
        }
        static LogEntry Entry(string channel, EventRecord rec)
        {
            var e = new LogEntry { Log = channel, Provider = rec.ProviderName ?? "", Id = rec.Id & 0xFFFF, Level = rec.Level.HasValue ? rec.Level.Value : 4, RecordId = rec.RecordId ?? 0, Time = rec.TimeCreated ?? DateTime.MinValue };
            try { e.Message = rec.FormatDescription(); } catch { }
            try { foreach (var p in rec.Properties) e.Values.Add(p.Value == null ? "" : Convert.ToString(p.Value, CultureInfo.InvariantCulture)); } catch { }
            return e;
        }
        public long Newest(string channel)
        {
            try
            {
                using (var s = new EventLogSession())
                {
                    var i = s.GetLogInformation(channel, PathType.LogName);
                    if (i.OldestRecordNumber.HasValue && i.RecordCount.HasValue) return i.OldestRecordNumber.Value + i.RecordCount.Value - 1;
                }
            }
            catch { }
            return -1;
        }
    }

    // made-up events (tests, test mode, --snap): the same query rules as the real reader
    public class FakeLogSource : ILogSource
    {
        public readonly List<LogEntry> All = new List<LogEntry>();
        public readonly List<string> Asked = new List<string>();   // "channel|after" - what was asked for (the incremental-read test)
        public bool IsFake { get { return true; } }
        public LogRead Read(string channel, DateTime since, long after, int cap)
        {
            lock (Asked) Asked.Add(channel + "|" + after);
            var r = new LogRead();
            var got = All.Where(e => e.Log == channel && e.Time >= since && e.RecordId > after && LogWords.InQuery(channel, e)).OrderByDescending(e => e.Time).ThenByDescending(e => e.RecordId).ToList();
            r.Entries = got.Take(cap).ToList(); r.Capped = got.Count > cap;
            if (!All.Any(e => e.Log == channel)) r.Missing = true;
            return r;
        }
        public long Newest(string channel) { var l = All.Where(e => e.Log == channel).ToList(); return l.Count == 0 ? -1 : l.Max(e => e.RecordId); }
        long next = 1;
        public LogEntry Add(string log, string provider, int id, int level, DateTime time, string message, params string[] values)
        {
            var e = new LogEntry { Log = log, Provider = provider, Id = id, Level = level, Time = time, Message = message, RecordId = next++ };
            e.Values.AddRange(values); All.Add(e); return e;
        }
    }

    // ---------------------------------------------------------------- reading incrementally: what was read stays, a refresh asks for newer records
    public class LogCache
    {
        readonly Dictionary<string, List<LogEntry>> have = new Dictionary<string, List<LogEntry>>();
        readonly Dictionary<string, long> last = new Dictionary<string, long>();
        readonly HashSet<string> cappedLogs = new HashSet<string>();
        int days;
        public bool Capped { get { return cappedLogs.Count > 0; } }
        public List<string> CappedLogs { get { return cappedLogs.ToList(); } }
        public int Logs;            // logs that exist and were read
        public string Error;
        public static int CapFor(string channel) { return channel == "System" || channel == "Application" ? 6000 : 1500; }
        public const int TotalCap = 20000;

        // full read when nothing was read yet or the range got longer; otherwise only records newer than the last one (per log)
        public List<LogEntry> Update(ILogSource src, int daysBack, DateTime now, Action<int> progress)
        {
            bool full = days == 0 || daysBack > days;
            var since = now.AddDays(-daysBack); var errs = new List<string>(); int total = 0; Logs = 0;
            if (full) cappedLogs.Clear();
            foreach (var ch in LogWords.Channels)
            {
                List<LogEntry> list; long after;
                if (full || !have.TryGetValue(ch, out list)) { list = new List<LogEntry>(); have[ch] = list; last[ch] = 0; }
                after = last[ch];
                if (after > 0) { var newest = src.Newest(ch); if (newest >= 0 && newest < after) { list.Clear(); after = 0; cappedLogs.Remove(ch); } }   // the log was cleared
                var r = src.Read(ch, since, after, CapFor(ch));
                if (r.Error != null) errs.Add(r.Error);
                if (r.Missing) { list.Clear(); continue; }
                Logs++;
                if (r.Capped && after > 0) { list.Clear(); r = src.Read(ch, since, 0, CapFor(ch)); }   // more new than fits: start this log over
                if (r.Capped) cappedLogs.Add(ch);
                list.AddRange(r.Entries);
                if (r.Entries.Count > 0) last[ch] = Math.Max(last[ch], r.Entries.Max(e => e.RecordId));
                list.RemoveAll(e => e.Time < since);
                if (list.Count > CapFor(ch)) { var keep = list.OrderByDescending(e => e.Time).Take(CapFor(ch)).ToList(); list.Clear(); list.AddRange(keep); cappedLogs.Add(ch); }
                total += list.Count; if (progress != null) progress(total);
            }
            days = daysBack;
            Error = errs.Count == 0 ? null : string.Join(" ", errs.Distinct());
            var all = have.Values.SelectMany(x => x).ToList();
            if (all.Count > TotalCap) { all = all.OrderByDescending(e => e.Time).Take(TotalCap).ToList(); cappedLogs.Add("all"); }
            return all;
        }
    }

    // ---------------------------------------------------------------- one line on the page: repeated events grouped
    public class LogGroup
    {
        public string Key, Log, Provider, Subject, Message; public int Id, Level, Count; public DateTime First, Last;
        public LogWord Word; public bool Known { get { return Word != null && !Word.Generic; } }
        public readonly List<DateTime> Times = new List<DateTime>();   // newest first (the first 500)
        public readonly List<string> Logs = new List<string>();
        public bool Noise { get { return Known && Word.Noise; } }
        // important: known and not noise, or any error / critical event
        public bool Important { get { return Known ? !Word.Noise : Level <= 2 && Level >= 1; } }
        public string Title { get { return LogWords.Fill(Count > 1 && Word.Many != null ? Word.Many : Word.Title, Subject); } }
        public string What { get { return LogWords.Fill(Word.What, Subject); } }
        public string Do { get { return LogWords.Fill(Word.Do, Subject); } }
        public string Source { get { return LogWords.Short(Provider) + " " + Id; } }
        public string LevelText { get { return Level == 1 ? "Critical" : Level == 2 ? "Error" : Level == 3 ? "Warning" : "Note"; } }
        // "40 times today", "12 times", "once"
        public string CountWords(DateTime now, int daysBack)
        {
            if (Count == 1) return "once";
            return Count.ToString("N0", CultureInfo.InvariantCulture) + " times" + (First >= now.Date ? " today" : daysBack <= 1 ? " in 24 hours" : "");
        }
        public string Sentence(DateTime now, int daysBack) { return Title + " (" + CountWords(now, daysBack) + ")"; }
        // every time, a line per day, newest first: "23 Mar 2026: 14:55, 14:38, ..." (at most `max` times)
        public List<string> TimesByDay(int max)
        {
            return Times.Take(max).GroupBy(t => t.Date).Select(d => Fmt.Date(d.Key) + ":  " + string.Join(", ", d.Select(t => Fmt.Time(t)))).ToList();
        }
    }

    public class LogWord
    {
        public string Provider; public int Id; public string Title, Many, What, Do, Page, Contains; public bool Noise, Wanted, Generic;
        public Func<LogEntry, string> Subject;
        public bool Matches(LogEntry e)
        {
            if (Id >= 0 && Id != e.Id) return false;
            if (!LogWords.ProviderIs(Provider, e.Provider)) return false;
            return Contains == null || e.Text.IndexOf(Contains, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public static class Noticed
    {
        // the "similar text" of an unknown event: numbers, GUIDs and hex values out, spaces squeezed, the first 160 characters
        public static string Shape(string text)
        {
            var s = (text ?? "").ToLowerInvariant();
            s = Regex.Replace(s, @"\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?", "{g}");
            s = Regex.Replace(s, @"0x[0-9a-f]+|\b[0-9a-f]{8,}\b", "#");
            s = Regex.Replace(s, @"\d+", "#");
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s.Length > 160 ? s.Substring(0, 160) : s;
        }

        // events -> groups, the most serious first (critical, error, warning), then what matters before noise, then how often
        public static List<LogGroup> Group(IEnumerable<LogEntry> events)
        {
            var groups = new Dictionary<string, LogGroup>();
            var seen = new HashSet<string>();
            foreach (var e in events.OrderByDescending(x => x.Time).ThenByDescending(x => x.RecordId))
            {
                var w = LogWords.Find(e);
                if (e.Level >= 4 || e.Level <= 0) { if (w == null || !w.Wanted) continue; }   // notes only when the table wants them (a USB device unplugged)
                string subject = null;
                if (w != null && w.Subject != null) { try { subject = LogWords.Clean(w.Subject(e)); } catch { } }
                var key = (e.Provider + "|" + e.Id + "|" + (subject ?? "") + "|" + (w != null ? "" : Shape(e.Text))).ToLowerInvariant();
                LogGroup g;
                // the same event can arrive from two logs (Windows Update writes to System and to its own log): counted once
                if (!seen.Add(e.Provider + "|" + e.Id + "|" + e.Time.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "|" + Shape(e.Text)))
                {
                    if (groups.TryGetValue(key, out g) && !g.Logs.Contains(e.Log)) g.Logs.Add(e.Log);
                    continue;
                }
                if (!groups.TryGetValue(key, out g))
                {
                    g = new LogGroup { Key = key, Log = e.Log, Provider = e.Provider, Id = e.Id, Level = e.Level, Subject = subject, Message = e.Text, Last = e.Time, First = e.Time, Word = w ?? LogWords.Unknown(e) };
                    groups[key] = g;
                }
                g.Count++;
                if (e.Time < g.First) g.First = e.Time;
                if (e.Level >= 1 && (g.Level < 1 || e.Level < g.Level)) g.Level = e.Level;
                if (g.Times.Count < 500) g.Times.Add(e.Time);
                if (!g.Logs.Contains(e.Log)) g.Logs.Add(e.Log);
            }
            return groups.Values.OrderBy(g => Rank(g.Level)).ThenBy(g => g.Noise).ThenByDescending(g => g.Important).ThenByDescending(g => g.Known).ThenByDescending(g => g.Count).ThenByDescending(g => g.Last).ToList();
        }
        static int Rank(int level) { return level >= 1 && level <= 3 ? level : 4; }

        // the page's filters: important only (or everything), and a search in titles, sources, names and messages
        public static List<LogGroup> Filter(IEnumerable<LogGroup> groups, bool importantOnly, string search)
        {
            var q = (search ?? "").Trim();
            return groups.Where(g => (!importantOnly || g.Important) && (q.Length == 0 || Hit(g, q))).ToList();
        }
        static bool Hit(LogGroup g, string q)
        {
            foreach (var part in q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = part;
                if (!new[] { g.Title, g.Provider, g.Id.ToString(CultureInfo.InvariantCulture), g.Subject, g.Message, g.What, g.LevelText, LogWords.LogName(g.Log) }.Any(s => s != null && s.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            }
            return true;
        }

        // the plain-text summary for "Export summary..." (saved only where you choose). Messages: their first line, scrubbed.
        public static string Export(List<LogGroup> groups, int daysBack, DateTime now, int events, ScrubContext ctx)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Hallow Doctor " + Program.Version + " - what Windows noticed");
            sb.AppendLine(RangeWords(daysBack) + ", read " + Fmt.When(now) + ". " + events.ToString("N0", CultureInfo.InvariantCulture) + " errors and warnings from Windows' event logs, grouped.");
            sb.AppendLine("Only the first line of each message is included; user folders, your user name and the PC's name are removed.");
            Action<string, List<LogGroup>, bool> part = (title, list, full) =>
            {
                if (list.Count == 0) return;
                sb.AppendLine().AppendLine(title + " (" + list.Count + ")");
                foreach (var g in list)
                {
                    sb.AppendLine("- " + g.Sentence(now, daysBack));
                    sb.AppendLine("  " + g.LevelText + " · " + LogWords.LogName(g.Log) + " · " + g.Source + " · " + (g.Count > 1 ? "first " + Fmt.When(g.First) + ", last " + Fmt.When(g.Last) : Fmt.When(g.Last)));
                    if (full && g.Known) { sb.AppendLine("  What it means: " + g.What); sb.AppendLine("  What you can do: " + g.Do); }
                    var line = FirstLine(g.Message); if (full && line.Length > 0) sb.AppendLine("  Message: " + line);
                }
            };
            part("WORTH A LOOK", groups.Where(g => g.Important).ToList(), true);
            part("OTHER WARNINGS", groups.Where(g => !g.Important && !g.Noise).ToList(), true);
            part("HARMLESS - WINDOWS LOGS THESE OFTEN", groups.Where(g => g.Noise).ToList(), false);
            if (groups.Count == 0) sb.AppendLine().AppendLine("Nothing - no errors or warnings in this period.");
            sb.AppendLine().AppendLine("Hallow Doctor only reads the event logs; nothing was cleared or changed.");
            return Report.Scrub(sb.ToString(), ctx);
        }
        public static string FirstLine(string s)
        {
            var t = (s ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0) ?? "";
            return t.Length > 200 ? t.Substring(0, 200) + "..." : t;
        }
        public static string RangeWords(int days) { return days <= 1 ? "The last 24 hours" : "The last " + days + " days"; }
    }

    // ---------------------------------------------------------------- the offline explanation table
    public static class LogWords
    {
        public static readonly string[] Channels = { "System", "Application", "Microsoft-Windows-Kernel-PnP/Configuration", "Microsoft-Windows-DriverFrameworks-UserMode/Operational", "Microsoft-Windows-WindowsUpdateClient/Operational" };
        public static string LogName(string channel)
        {
            if (channel == null) return "";
            var c = channel.StartsWith("Microsoft-Windows-") ? channel.Substring(18) : channel;
            var i = c.IndexOf('/'); return i > 0 ? c.Substring(0, i) : c;
        }
        // errors + warnings; plus the DriverFrameworks "surprise removal" notes (a USB device dropping off) - they're Information
        public static string LevelQuery(string channel)
        {
            var q = "Level=1 or Level=2 or Level=3";
            return channel == "Microsoft-Windows-DriverFrameworks-UserMode/Operational" ? q + " or EventID=2100" : q;
        }
        public static bool InQuery(string channel, LogEntry e)
        {
            if (e.Level >= 1 && e.Level <= 3) return true;
            return channel == "Microsoft-Windows-DriverFrameworks-UserMode/Operational" && e.Id == 2100;
        }
        public static string Short(string provider)
        {
            var p = provider ?? ""; return p.StartsWith("Microsoft-Windows-", StringComparison.OrdinalIgnoreCase) ? p.Substring(18) : p;
        }
        public static bool ProviderIs(string pattern, string provider)
        {
            if (string.IsNullOrEmpty(provider)) return false;
            if (pattern.StartsWith("~")) return Regex.IsMatch(provider, pattern.Substring(1), RegexOptions.IgnoreCase);
            return provider.Equals(pattern, StringComparison.OrdinalIgnoreCase) || provider.Equals("Microsoft-Windows-" + pattern, StringComparison.OrdinalIgnoreCase);
        }
        // "{s|a service}" = the subject, or the words after | when there's none
        public static string Fill(string text, string subject)
        {
            if (text == null) return "";
            var t = Regex.Replace(text, @"\{s\|([^}]*)\}", m => subject ?? m.Groups[1].Value);
            t = t.Replace("{s}", subject ?? "");
            if (subject != null && text.StartsWith("{s")) return t;   // a name stays as it's written ("photoeditor.exe keeps freezing")
            return t.Length > 0 ? char.ToUpperInvariant(t[0]) + t.Substring(1) : t;
        }
        public static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var t = Regex.Replace(s, @"\s+", " ").Trim().Trim('"', '\'', '.', ',');
            if (t.Length == 0 || Regex.IsMatch(t, @"^%+\d+$")) return null;
            return t.Length > 60 ? t.Substring(0, 57) + "..." : t;
        }

        public static readonly List<LogWord> All = new List<LogWord>();
        static readonly Dictionary<int, List<LogWord>> byId = new Dictionary<int, List<LogWord>>();
        static readonly List<LogWord> anyId = new List<LogWord>();

        public static LogWord Find(LogEntry e)
        {
            List<LogWord> l;
            if (byId.TryGetValue(e.Id, out l)) foreach (var w in l) if (w.Matches(e)) return w;
            foreach (var w in anyId) if (w.Matches(e)) return w;
            return null;
        }
        // not in the table: honest words and the raw message
        public static LogWord Unknown(LogEntry e)
        {
            var src = Short(e.Provider);
            return new LogWord { Provider = e.Provider, Id = e.Id, Generic = true,
                Title = (e.Level == 1 ? "A critical event" : e.Level <= 2 ? "An error" : "A warning") + " from " + (src.Length > 0 ? src : "Windows") + " (event " + e.Id + ")",
                What = "Hallow Doctor has no plain-words explanation for this one - the message below is what Windows wrote.",
                Do = "Once is usually nothing. If it repeats often, or always comes right before a crash or a freeze, search the web for \"" + src + " " + e.Id + "\"." };
        }

        // ---- the table
        const int N = 1, W = 2;   // N = harmless noise, W = wanted even though Windows files it as Information
        const string Crashes = "crashes", Health = "health", Drivers = "patterns", Dumps = "dumps";
        const string Noise = "Harmless - Windows logs this often, and it doesn't cause crashes or slowdowns.";
        static void A(string provider, int id, int flags, string page, string title, string many, string what, string todo) { A(provider, id, flags, page, title, many, what, todo, null, null); }
        static void A(string provider, int id, int flags, string page, string title, string many, string what, string todo, Func<LogEntry, string> subject) { A(provider, id, flags, page, title, many, what, todo, subject, null); }
        static void A(string provider, int id, int flags, string page, string title, string many, string what, string todo, Func<LogEntry, string> subject, string contains)
        {
            var w = new LogWord { Provider = provider, Id = id, Noise = (flags & N) != 0, Wanted = (flags & W) != 0, Page = page, Title = title, Many = many, What = what, Do = todo ?? Noise, Subject = subject, Contains = contains };
            All.Add(w);
            if (id < 0) anyId.Add(w); else { List<LogWord> l; if (!byId.TryGetValue(id, out l)) byId[id] = l = new List<LogWord>(); l.Add(w); }
        }
        static Func<LogEntry, string> V(int i) { return e => e.Values.Count > i ? e.Values[i] : null; }
        static Func<LogEntry, string> Rx(string pattern) { return e => { var m = Regex.Match(e.Text, pattern, RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value : null; }; }
        static Func<LogEntry, string> FileOf(Func<LogEntry, string> f) { return e => { var s = f(e); if (s == null) return null; s = s.Trim().Trim('"'); var i = s.LastIndexOfAny(new[] { '\\', '/' }); return i >= 0 ? s.Substring(i + 1) : s; }; }
        static readonly Func<LogEntry, string> Disk = e => { var m = Regex.Match(e.Text, @"Harddisk(\d+)", RegexOptions.IgnoreCase); return m.Success ? "Disk " + m.Groups[1].Value : null; };
        static readonly Func<LogEntry, string> Svc = V(0), Svc2 = V(1), App = FileOf(V(0));

        static LogWords()
        {
            // crashes and shutdowns
            A("Kernel-Power", 41, 0, Crashes, "Unexpected shutdown", "Unexpected shutdowns", "Windows started again without having shut down properly: a blue screen, a freeze that needed the power button, or a power cut.", "The Crashes page puts these on a timeline and says which ones were blue screens.");
            A("EventLog", 6008, 0, Crashes, "The previous shutdown was unexpected", "Shutdowns that were unexpected", "Windows writes this when it starts and finds it didn't shut down properly last time. It goes with \"Unexpected shutdown\".", "See the Crashes page for what happened around that time.");
            A("WER-SystemErrorReporting", 1001, 0, Crashes, "Windows recovered from a blue screen", "Windows recovered from blue screens", "A blue screen (a crash of Windows itself) happened and Windows started again.", "Open Crashes - copy and analyse the crash dump to see which driver was involved.");
            A("BugCheck", 1001, 0, Crashes, "Windows recovered from a blue screen", "Windows recovered from blue screens", "A blue screen (a crash of Windows itself) happened and Windows started again.", "Open Crashes - copy and analyse the crash dump to see which driver was involved.");
            A("volmgr", 46, 0, Crashes, "Crash dumps couldn't be set up", null, "Windows couldn't prepare to save a crash dump, so a blue screen may leave nothing to analyse.", "Keep a page file on the Windows drive (System > About > Advanced system settings > Performance > Advanced > Virtual memory) and some free space on it.");
            A("volmgr", 49, 0, Crashes, "The page file is too small for crash dumps", null, "A blue screen can only be saved if the page file on the Windows drive is big enough.", "Let Windows manage the page file size on the Windows drive (Virtual memory settings).");
            A("volmgr", 161, 0, Crashes, "A crash dump couldn't be written", null, "Windows crashed but couldn't save the dump - often too little free space or no page file.", "Free some space on the Windows drive and let Windows manage the page file.");
            A("Display", 4101, 0, Drivers, "The graphics driver stopped responding and recovered", null, "The screen froze for a moment (often black or flickering) and Windows restarted the graphics driver ({s|the display driver}) instead of crashing.", "Update or clean-reinstall the graphics driver, undo graphics card overclocks or undervolts, and check temperatures and the card's power cables.", V(0));
            A("nvlddmkm", 13, 0, Drivers, "The NVIDIA graphics driver reported an engine error", null, "The NVIDIA driver caught an error on the graphics card - often during games.", "Update or clean-reinstall the NVIDIA driver; undo overclocks; check temperatures and power cables. Repeats right before freezes or crashes matter most.");
            A("nvlddmkm", 14, 0, Drivers, "The NVIDIA graphics driver reported an error", null, "The NVIDIA driver logged an internal error on the graphics card.", "Update or clean-reinstall the NVIDIA driver; undo overclocks; check temperatures and power cables.");
            A("nvlddmkm", 153, 0, Drivers, "The NVIDIA graphics card stopped responding and was reset", null, "The graphics card hung and the driver reset it - you may have seen a black screen for a moment.", "Update or clean-reinstall the driver, undo overclocks or undervolts, check the card's power cables and temperatures.");
            A("nvlddmkm", -1, 0, Drivers, "The NVIDIA graphics driver reported a problem", null, "The NVIDIA graphics driver logged a problem.", "If it repeats or comes with freezes: update or clean-reinstall the NVIDIA driver and undo overclocks.");
            A("~^amdkmd", -1, 0, Drivers, "The AMD graphics driver reported a problem", null, "The AMD graphics driver logged a problem - often a short hang it recovered from.", "If it repeats or comes with freezes: update or clean-reinstall the AMD driver and undo overclocks or undervolts.");
            A("~^igfx", -1, 0, Drivers, "The Intel graphics driver reported a problem", null, "The Intel graphics driver logged a problem.", "If it repeats: update the Intel graphics driver (from the PC maker or Intel).");

            // disks and storage
            A("disk", 7, 0, Health, "{s|A disk} reported a bad block", "{s|A disk} reported bad blocks", "Part of the drive couldn't be read. One can be a fluke; more mean the drive is wearing out.", "Back up what matters now. The Health page shows the drive's health (and SATA SMART); \"chkdsk /scan\" checks the file system.", Disk);
            A("disk", 11, 0, Health, "{s|A disk} reported a controller error", "{s|A disk} keeps reporting controller errors", "Windows talked to the drive and got an error back - often a loose or bad cable, a failing port, or the drive itself.", "Re-seat or replace the SATA cable (or the drive in its slot), update the chipset / storage driver, and check the drive on the Health page.", Disk);
            A("disk", 15, 0, Health, "{s|A disk} wasn't ready in time", null, "The drive wasn't ready when Windows wanted it - common for drives waking up from sleep or USB drives.", "If it's an internal drive and it repeats: check its cable and the Health page.", Disk);
            A("disk", 51, 0, Health, "An error while reading or writing {s|a disk}", "Errors while reading or writing {s|a disk}", "A read or write to the drive (often for the page file) went wrong.", "Check the drive's cable and the Health page. On a USB drive it can mean it was unplugged too early.", Disk);
            A("disk", 52, 0, Health, "{s|A disk} is predicting its own failure", null, "The drive's own health check (SMART) says it's likely to fail soon.", "Back up now and plan to replace the drive. The Health page shows the details.", Disk);
            A("disk", 153, 0, Health, "{s|A disk} had to retry reading or writing", "{s|A disk} keeps retrying reads or writes", "The drive answered on the second try. A few are harmless; many in a short time point at a cable, port or a tired drive.", "If it repeats: replace the cable or move the drive to another port, and check the Health page.", Disk);
            A("disk", 154, 0, Health, "{s|A disk} failed a read or write (hardware error)", null, "The drive reported a hardware error while reading or writing.", "Back up what matters, check the Health page, and try another cable or port.", Disk);
            A("disk", 157, 0, Health, "{s|A disk} was removed without warning", null, "A drive disappeared - usually a USB drive or card reader that was unplugged. For an internal drive it means it dropped off.", "Harmless if you unplugged it. For an internal drive: check its power and data cables.", Disk);
            A("disk", 158, N, null, "Two disks have the same ID", null, "Two drives (often a clone and its original) carry the same disk ID; Windows handles it.", null);
            A("storahci", 129, 0, Health, "A SATA drive stopped responding and was reset", "A SATA drive keeps getting reset", "A drive didn't answer for a while, so Windows reset it. You may have noticed a short freeze.", "Check or replace the SATA cable, try another port, update the chipset / SATA driver, and check the drive on the Health page.");
            A("storahci", 11, 0, Health, "The SATA controller reported an error", null, "The SATA controller got an error from a drive.", "Check or replace the SATA cable and check the drive on the Health page.");
            A("stornvme", 11, 0, Health, "The NVMe drive's controller reported an error", null, "The NVMe drive returned an error to Windows.", "Update the drive's firmware (from its maker), check the Health page, and make sure the drive is seated well.");
            A("stornvme", 129, 0, Health, "An NVMe drive stopped responding and was reset", "An NVMe drive keeps getting reset", "The NVMe drive didn't answer for a while, so Windows reset it - often with a short freeze.", "Update the drive's firmware, check temperatures (NVMe drives throttle when hot), and check the Health page.");
            A("~^iaStor", 9, 0, Health, "A drive didn't respond in time (Intel storage driver)", null, "A drive behind Intel's storage driver didn't answer in time.", "Check cables, update the Intel storage driver, and check the drive on the Health page.");
            A("~^iaStor", 129, 0, Health, "A drive was reset (Intel storage driver)", null, "A drive behind Intel's storage driver stopped answering and was reset.", "Check cables, update the Intel storage driver, and check the drive on the Health page.");
            A("atapi", 11, 0, Health, "A drive controller reported an error", null, "The drive controller got an error - often a cable or an optical drive.", "Check the cable; if it's an old optical drive you don't use, it's harmless.");
            A("partmgr", 58, N, null, "Two disks have the same signature", null, "Usually a cloned drive or a backup disk. Windows gives one a new signature.", null);
            A("Ntfs", 55, 0, Health, "The file system on a drive is damaged", null, "Windows found broken file-system structures on a drive.", "Run \"chkdsk C: /f\" (for the drive named in the message) from an administrator Command Prompt and restart; back up first. Check the drive on the Health page.");
            A("Ntfs", 50, 0, Health, "Windows couldn't finish writing to a drive", null, "\"Delayed write failed\": data that was waiting to be written couldn't be saved. Common when a USB drive is pulled out early.", "Use \"Safely remove\" for USB drives. For an internal drive: check its cable and the Health page.");
            A("Ntfs", 98, 0, Health, "A drive needs to be checked for errors", null, "Windows noticed a file-system problem and wants to repair it.", "Run \"chkdsk /scan\" (or let Windows check it at the next restart).");
            A("Ntfs", 57, 0, Health, "Windows couldn't save a drive's change log", null, "Windows couldn't write the file system's own log - usually a USB drive pulled out without \"Safely remove\".", "Use \"Safely remove\"; if it's an internal drive, check it on the Health page.");
            A("Ntfs", 140, 0, Health, "Windows couldn't save a drive's change log", null, "Windows couldn't write the file system's own log - usually a USB drive pulled out without \"Safely remove\".", "Use \"Safely remove\"; if it's an internal drive, check it on the Health page.");
            A("Ntfs", 137, N, null, "A drive's transaction log couldn't start", null, "A rarely used file-system feature couldn't start on one drive.", null);
            A("volsnap", 25, 0, null, "Old restore points were deleted to make room", null, "Windows removed restore points or backup snapshots because there wasn't room for them to grow.", "Give System Protection more space (System Protection > Configure) if you rely on restore points.");
            A("volsnap", 36, 0, null, "Restore points were deleted: their space limit was reached", null, "Windows removed restore points or backup snapshots because they hit their space limit.", "Give System Protection more space if you rely on restore points.");
            A("VSS", 8193, 0, null, "Restore points / backups hit an error", null, "The Volume Shadow Copy service (used for restore points and backups) had an error.", "If restore points or backups fail, restart and try again; otherwise it's usually harmless.");
            A("VSS", 12289, 0, null, "Restore points / backups hit an error", null, "The Volume Shadow Copy service (used for restore points and backups) had an error.", "If restore points or backups fail, restart and try again; otherwise it's usually harmless.");
            A("VSS", 13, N, null, "A backup helper couldn't be started", null, "A component of the Volume Shadow Copy service couldn't start for a moment.", null);
            A("VSS", 8194, N, null, "A backup helper was refused access", null, "A Volume Shadow Copy component wasn't allowed to talk to another one. Very common and harmless.", null);
            A("ESENT", 455, N, null, "A Windows database couldn't open its log file", null, "A small Windows database (search index, Store, ...) couldn't open a log file; it rebuilds it.", null);
            A("ESENT", 489, N, null, "A Windows database couldn't open a file", null, "A small Windows database couldn't open one of its files; it tries again.", null);
            A("ESENT", 490, N, null, "A Windows database couldn't open a file", null, "A small Windows database couldn't open one of its files; it tries again.", null);
            A("Defrag", 257, N, null, "A drive couldn't be optimized", null, "The weekly drive optimization skipped a step that doesn't apply to that drive.", null);

            // hardware errors, heat and memory
            A("WHEA-Logger", 1, 0, Health, "A fatal hardware error", "Fatal hardware errors", "The hardware reported an error it couldn't fix - this usually ends in a blue screen (0x124).", "The Health page decodes which part reported it. Undo overclocks / undervolts and EXPO / XMP, update the BIOS, check temperatures.");
            A("WHEA-Logger", 17, 0, Health, "A PCI Express device corrected an error", "PCI Express devices corrected errors", "A device on PCI Express (graphics card, NVMe drive, Wi-Fi card ...) had a link error and fixed it.", "A few are harmless. Many: re-seat the card, try another slot, update the BIOS and chipset driver; the Health page names the device.");
            A("WHEA-Logger", 18, 0, Health, "The processor reported a fatal error", "The processor reported fatal errors", "The processor hit an error it couldn't fix - this usually ends in a blue screen.", "Undo CPU overclocks, PBO / Curve Optimizer or undervolts, update the BIOS, check CPU temperatures. The Health page says which core.");
            A("WHEA-Logger", 19, 0, Health, "The processor corrected an error", "The processor corrected errors", "The processor caught and fixed an error. A rare one is harmless; regular ones mean it's on the edge.", "Undo undervolts / Curve Optimizer or overclocks, update the BIOS. The Health page says which core.");
            A("WHEA-Logger", 20, 0, Health, "A fatal hardware error", "Fatal hardware errors", "The hardware reported an error it couldn't fix.", "Check the Health page, undo overclocks, update the BIOS, check temperatures.");
            A("WHEA-Logger", 41, 0, Health, "A hardware error was corrected", "Hardware errors were corrected", "A part of the PC caught and fixed an error.", "A rare one is harmless; many: undo overclocks, update the BIOS. The Health page has the details.");
            A("WHEA-Logger", 46, 0, Health, "Memory reported a fatal error", null, "The memory (RAM) reported an error it couldn't fix.", "Turn off EXPO / XMP for a test, run a memory test (Health page), re-seat the RAM.");
            A("WHEA-Logger", 47, 0, Health, "Memory corrected an error", "Memory corrected errors", "The memory (ECC) caught and fixed an error.", "If it repeats: run a memory test (Health page) and check RAM settings (EXPO / XMP).");
            A("Kernel-Processor-Power", 37, 0, Health, "The processor was slowed down by the firmware", null, "The BIOS limited the processor's speed - usually because of heat or power limits.", "Check CPU temperatures and cooling (dust, fans, paste) and the power plan.");
            A("Resource-Exhaustion-Detector", 2004, 0, Health, "Windows was running low on memory", null, "Programs used up almost all the memory and the page file; the message names the biggest ones.", "Close what you don't need, let Windows manage the page file, and look at the app named in the message - it may be leaking memory.");
            A("srv", 2019, 0, Drivers, "Windows ran out of kernel memory (non-paged pool)", null, "Kernel memory ran out - usually one driver keeps taking memory and never gives it back (a leak).", "Update network, VPN, antivirus and other driver-based software; restarting frees it for now.");
            A("srv", 2020, 0, Drivers, "Windows ran out of kernel memory (paged pool)", null, "Kernel memory ran out - usually one driver keeps taking memory and never gives it back (a leak).", "Update network, VPN, antivirus and other driver-based software; restarting frees it for now.");
            A("Kernel-Power", 137, N, null, "The firmware changed a memory setting during sleep", null, "A firmware detail logged when the PC wakes from hibernation or sleep.", null);

            // devices and drivers
            A("DriverFrameworks-UserMode", 2100, W, null, "A USB device disconnected", null, "A device (USB or similar) dropped off: unplugged, or it lost power or its connection for a moment. If you didn't unplug anything, it's usually a flaky cable, port, hub or the device's power.", "Try another port (on the back of the PC, not a hub) and another cable. If it keeps happening, turn off \"USB selective suspend\" in the power plan.", null, "(27, 23)");
            A("DriverFrameworks-UserMode", 10110, 0, Drivers, "A device's driver crashed and was restarted", null, "A driver that runs outside the kernel (common for USB devices, phones and sensors) crashed; Windows restarted it.", "If a device stops working now and then: update its software or driver, or try another USB port.");
            A("DriverFrameworks-UserMode", 10111, 0, Drivers, "A device went offline because its driver crashed", null, "A device stopped working because its driver crashed.", "Unplug and re-plug the device, update its driver or software; if it repeats, try another port or cable.");
            A("Kernel-PnP", 219, N, null, "A driver couldn't be loaded for a device", null, "Windows tried a driver for a device at startup and it didn't load. Very common and harmless - unless a device isn't working.", "Harmless unless a device isn't working - then update or reinstall that device's driver.");
            A("Kernel-PnP", 225, N, null, "An app kept a device from being removed", null, "An app was still using a device (often a USB drive) when Windows tried to remove or eject it.", null);
            A("Kernel-PnP", 411, 0, Drivers, "A device had a problem starting", null, "A device didn't start properly - its driver reported a problem.", "Look in Device Manager for a yellow mark; update or reinstall that device's driver.");
            A("Application Popup", 1060, 0, Drivers, "A driver was blocked from loading ({s|incompatible})", null, "Windows refused to load a driver because it's known to be incompatible or unsafe (often with Memory Integrity on).", "Update or remove the software that installed it. Hallow Doctor never removes drivers itself.", Rx(@"([A-Za-z0-9_\-]+\.sys)"));
            A("FilterManager", 3, 0, Drivers, "A file filter couldn't attach to a drive", null, "A file-system filter (antivirus, backup or sync software) couldn't attach to a drive.", "Usually harmless; if that software misbehaves, update or reinstall it.");
            A("Service Control Manager", 7026, 0, Drivers, "Drivers set to start with Windows didn't load", null, "These drivers are set to start with Windows but didn't load: {s|see the message}. Often leftovers from software that was removed.", "If they belong to software you removed it's harmless; otherwise update or reinstall that software.", V(0));

            // services
            A("Service Control Manager", 7000, 0, null, "The service {s|a service} failed to start", "The service {s|a service} keeps failing to start", "A background service couldn't start. Often it belongs to software that was removed or is broken.", "If you don't know the service, look up which app it belongs to; reinstall or update that app, or set the service to Manual in Services if you don't need it.", Svc);
            A("Service Control Manager", 7001, 0, null, "The service {s|a service} couldn't start: a service it needs didn't start", null, "This service depends on another one that didn't start.", "Look for the other service's error nearby - fixing that one fixes this one.", Svc);
            A("Service Control Manager", 7009, 0, null, "The service {s|a service} took too long to start", "The service {s|a service} keeps taking too long to start", "The service didn't start within 30 seconds - common on a busy or slow startup.", "Harmless once in a while. If it repeats: update the app it belongs to, or check the drive on the Health page.", Svc2);
            A("Service Control Manager", 7011, 0, null, "The service {s|a service} didn't respond in time", null, "The service was too slow to answer Windows - often when the PC is very busy.", "Harmless once in a while. If it repeats, update or reinstall the app it belongs to.", Svc2);
            A("Service Control Manager", 7022, 0, null, "The service {s|a service} hung while starting", null, "The service started but never said it was ready.", "Restart; if it repeats, update or reinstall the app it belongs to.", Svc);
            A("Service Control Manager", 7023, 0, null, "The service {s|a service} stopped with an error", "The service {s|a service} keeps stopping with an error", "The service ended with an error.", "Update or reinstall the app it belongs to; it's harmless if you don't use that app.", Svc);
            A("Service Control Manager", 7024, 0, null, "The service {s|a service} stopped with an error", "The service {s|a service} keeps stopping with an error", "The service ended with an error of its own.", "Update or reinstall the app it belongs to; it's harmless if you don't use that app.", Svc);
            A("Service Control Manager", 7030, N, null, "A service is marked as interactive", null, "An old-style service asked to show windows on the desktop, which Windows doesn't allow any more.", null, Svc);
            A("Service Control Manager", 7031, 0, null, "The service {s|a service} stopped unexpectedly", "The service {s|a service} keeps stopping unexpectedly", "The service crashed; Windows restarted it as it's told to.", "If it repeats, update or reinstall the app it belongs to.", Svc);
            A("Service Control Manager", 7032, 0, null, "Windows couldn't restart the service {s|a service}", null, "The service stopped and Windows' recovery action (restarting it) failed.", "Restart the PC; if it repeats, reinstall the app it belongs to.", Svc2);
            A("Service Control Manager", 7034, 0, null, "The service {s|a service} stopped unexpectedly", "The service {s|a service} keeps stopping unexpectedly", "The service crashed.", "If it repeats, update or reinstall the app it belongs to.", Svc);
            A("Service Control Manager", 7038, 0, null, "The service {s|a service} couldn't sign in", null, "The service runs as a user account whose password changed or is wrong.", "In Services, open it and update the account's password - or switch it back to Local System if that's what it used.", Svc);
            A("Service Control Manager", 7041, 0, null, "The service {s|a service} wasn't allowed to sign in", null, "The account the service runs as lacks the \"log on as a service\" right.", "Reinstall the app it belongs to, or set the service's account again in Services.", Svc);
            A("Service Control Manager", 7043, 0, null, "The service {s|a service} didn't shut down properly", null, "The service didn't stop in time when Windows was shutting down.", "Harmless once in a while; if shutdowns are slow, update the app it belongs to.", Svc);

            // apps
            A("Application Error", 1000, 0, Crashes, "{s|An app} crashed", "{s|An app} keeps crashing", "The app closed because of an error (\"stopped working\"). It only closes that program - it doesn't restart Windows.", "Update the app. If games crash together with blue screens, the Crashes page shows both (turn on app crashes in Settings).", App);
            A("Application Error", 1005, 0, null, "Windows couldn't open a file an app needed", null, "An app's file couldn't be read - a network drive that was gone, a file that was moved, or a disk problem.", "Reinstall the app if it keeps happening; check the drive on the Health page.");
            A("Application Hang", 1002, 0, null, "{s|An app} stopped responding", null, "The app froze and was closed (or you closed it).", "Update the app; if many apps freeze at once, check the drive on the Health page and the memory use.", App);
            A(".NET Runtime", 1026, 0, null, "{s|A .NET app} crashed with an unhandled error", null, "An app built on .NET closed because of an error in the app.", "Update or reinstall the app; repair the .NET runtime it uses if several .NET apps do this.", FileOf(Rx(@"Application:\s*([^\r\n]+)")));
            A(".NET Runtime", 1023, 0, null, "A .NET app hit an error inside .NET", null, "An app crashed inside the .NET runtime.", "Update Windows and the app; repair the .NET runtime if it repeats.");
            A("SideBySide", 33, 0, null, "{s|An app} couldn't start: a part it needs is missing", null, "The app needs a component (often a Microsoft Visual C++ runtime) that's missing or the wrong version.", "Install or repair the Microsoft Visual C++ Redistributables (both x64 and x86), or reinstall the app.", FileOf(Rx("for \"([^\"]+)\"")));
            A("SideBySide", 35, 0, null, "{s|An app} couldn't start: a part it needs is missing", null, "The app needs a component (often a Microsoft Visual C++ runtime) that's missing or the wrong version.", "Install or repair the Microsoft Visual C++ Redistributables, or reinstall the app.", FileOf(Rx("for \"([^\"]+)\"")));
            A("SideBySide", 59, 0, null, "{s|An app} couldn't start: a part it needs is missing", null, "The app needs a component (often a Microsoft Visual C++ runtime) that's missing or the wrong version.", "Install or repair the Microsoft Visual C++ Redistributables, or reinstall the app.", FileOf(Rx("for \"([^\"]+)\"")));
            A("SideBySide", 80, 0, null, "{s|An app}'s setup file is broken", null, "The app's manifest (a small file that says what it needs) couldn't be read.", "Reinstall the app.", FileOf(Rx("for \"([^\"]+)\"")));
            A("Application Popup", 26, 0, null, "Windows showed an error message", null, "Windows showed a pop-up error; the message has the text that was shown.", "Read the message below - it usually names the app or file involved.");
            A("Immersive-Shell", 5973, 0, null, "A Store app failed to open", null, "A Microsoft Store app couldn't start.", "Repair or reset the app (Settings > Apps > the app > Advanced options), or reinstall it.");
            A("AppModel-Runtime", 65, N, null, "A Store app note", null, "A detail logged by Store apps' runtime.", null);
            A("AppModel-Runtime", 69, N, null, "A Store app note", null, "A detail logged by Store apps' runtime.", null);
            A("RestartManager", 10010, N, null, "An app couldn't be restarted by an installer", null, "An installer wanted to close and reopen an app and couldn't.", null);

            // Windows Update and security
            A("WindowsUpdateClient", 20, 0, null, "Windows couldn't install {s|an update}", "Windows keeps failing to install {s|an update}", "An update failed to install; Windows usually tries again.", "Restart and try again in Settings > Windows Update. If the same one keeps failing, run the Windows Update troubleshooter.", Rx(@"error 0x[0-9A-Fa-f]+:\s*(.+?)\.?\s*$"));
            A("WindowsUpdateClient", 25, 0, null, "Windows Update couldn't check for updates", null, "Windows Update couldn't check for new updates - often no internet at that moment.", "Harmless once in a while; if it never works, run the Windows Update troubleshooter.");
            A("WindowsUpdateClient", 31, 0, null, "Windows Update couldn't download an update", null, "A download failed - often the connection dropped.", "Try again in Settings > Windows Update.");
            A("WindowsUpdateClient", 16, 0, null, "Windows Update couldn't reach the update service", null, "The update service couldn't be reached - often no internet at that moment.", "Harmless once in a while; check the connection if it keeps happening.");
            A("TPM-WMI", 1796, 0, Health, "A Secure Boot update failed", null, "Windows couldn't update the PC's Secure Boot settings - often the BIOS refused it.", "Update the BIOS, then let Windows Update try again.");
            A("TPM-WMI", 1801, 0, Health, "Secure Boot certificates need updating", null, "The PC's Secure Boot certificates are old and Windows wants to update them.", "Install Windows updates and a BIOS update from the board or PC maker.");
            A("User Profiles Service", 1511, 0, null, "You were signed in with a temporary profile", null, "Windows couldn't load your user profile and used a temporary one - files saved there can disappear.", "Restart; if it happens again, don't save work until it's fixed (search \"temporary profile\" for the fix).");
            A("User Profiles Service", 1515, 0, null, "Windows used a backup copy of your profile", null, "Your profile couldn't be loaded normally, so Windows used its backup.", "Restart; if it repeats, back up your files.");

            // network
            A("Tcpip", 4199, 0, null, "Another device on the network uses this PC's IP address", null, "Two devices on your network got the same address, which breaks the connection for one of them.", "Restart the router, or set the PC's network to get its address automatically.");
            A("Tcpip", 4227, 0, null, "The PC ran short of network ports", null, "An app opened so many connections that Windows had to wait for free ones.", "Usually one app (often a download or game launcher) - restart it, update it.");
            A("Tcpip", 4231, 0, null, "Network ports ran out", null, "An app opened so many connections that new ones failed.", "Restart the app that does a lot of networking, or restart the PC.");
            A("NDIS", 10317, 0, null, "A network adapter failed", null, "A network adapter's driver reported a failure (often when waking from sleep).", "Update the network adapter's driver; turn off \"Allow the computer to turn off this device to save power\" for it in Device Manager.");
            A("NDIS", 10400, 0, null, "A network adapter stopped responding and was reset", null, "The network adapter hung and Windows reset it - the connection dropped for a moment.", "Update the network adapter's driver; try another cable or port.");
            A("~^e[12]\\w*express$", 27, 0, null, "The wired network connection dropped", "The wired network connection keeps dropping", "The network cable link went down (Intel adapter).", "If you didn't unplug it: try another cable and another router port, and update the Intel network driver.");
            A("~^rt\\w*64", -1, 0, null, "The Realtek network driver reported a problem", null, "The Realtek wired network driver logged a problem.", "If the connection drops: update the Realtek driver and try another cable.");
            A("~^Netwtw", -1, 0, null, "The Intel Wi-Fi driver reported a problem", null, "The Intel Wi-Fi driver logged a problem - often a short disconnect.", "If Wi-Fi drops: update the Intel Wi-Fi driver and turn off its power saving in Device Manager.");
            A("BTHUSB", -1, 0, null, "The Bluetooth adapter reported a problem", null, "The Bluetooth adapter logged a problem.", "If Bluetooth devices drop: update the Bluetooth driver and turn off its power saving in Device Manager.");
            A("DNS-Client", 1014, N, null, "A name lookup timed out", null, "Looking up a web address took too long once - usually a moment without internet.", null);
            A("NetBT", 4321, N, null, "Another computer uses the same name", null, "Another device on the network uses this PC's old-style network name.", null);
            A("NetBT", 4311, N, null, "An old network component couldn't start", null, "An old-style network component (NetBIOS) couldn't start on one adapter.", null);
            A("Time-Service", 129, N, null, "The clock couldn't reach the time server", null, "Windows couldn't reach the internet time server - harmless when the PC is offline.", null);
            A("Time-Service", 134, N, null, "The clock couldn't reach the time server", null, "Windows couldn't reach the internet time server - harmless when the PC is offline.", null);
            A("Time-Service", 36, N, null, "The clock hasn't synced for a while", null, "Windows hasn't synced the clock with the internet for a day.", null);
            A("Time-Service", 24, N, null, "The time server didn't answer", null, "The internet time server didn't answer.", null);
            A("Schannel", 36887, N, null, "A secure connection was closed by the other side", null, "A web site or service ended an encrypted connection with an alert. Happens all the time.", null);
            A("Schannel", 36874, N, null, "A secure connection used an unsupported cipher", null, "Something tried to connect with encryption Windows doesn't allow.", null);
            A("Schannel", 36888, N, null, "A secure connection was ended with an alert", null, "An encrypted connection ended with an alert. Happens all the time.", null);
            A("Schannel", 36870, N, null, "A certificate's key couldn't be read", null, "A component couldn't read a certificate's private key; it usually tries another.", null);
            A("Schannel", 36882, N, null, "A certificate from a server wasn't trusted", null, "A server sent a certificate Windows didn't accept.", null);
            A("HttpEvent", 15016, N, null, "A web component couldn't start its sign-in support", null, "Windows' built-in web server couldn't set up Kerberos sign-in - only matters on company networks.", null);
            A("GroupPolicy", 1129, N, null, "Group Policy couldn't reach the domain", null, "Only matters on company PCs: the company network wasn't reachable.", null);
            A("GroupPolicy", 1055, N, null, "Group Policy couldn't find the computer's name", null, "Only matters on company PCs.", null);
            A("Dhcp-Client", 1001, 0, null, "The PC didn't get a network address", null, "The router didn't give the PC an address - no internet on that adapter.", "Restart the router; check the cable or Wi-Fi.");

            // known noise
            A("DistributedCOM", 10016, N, null, "A Windows component lacked a permission (DCOM 10016)", null, "A part of Windows asked another part for something without the right permission. Microsoft says to ignore these.", null);
            A("DistributedCOM", 10010, N, null, "A program didn't register in time (DCOM 10010)", null, "A background program took a bit long to start. Harmless.", null);
            A("DistributedCOM", 10005, N, null, "A program couldn't start a service it asked for (DCOM)", null, "Usually a service that's switched off on purpose.", null);
            A("DistributedCOM", 10028, N, null, "A program couldn't reach another computer (DCOM)", null, "Usually a printer or PC on the network that's off.", null);
            A("DistributedCOM", 10001, N, null, "A program couldn't be started (DCOM)", null, "A background program couldn't start once.", null);
            A("DeviceSetupManager", 131, N, null, "Device information couldn't be downloaded", null, "Windows couldn't fetch the picture and name of a device. Harmless.", null);
            A("DeviceSetupManager", 200, N, null, "Device setup couldn't reach Windows Update", null, "Device setup couldn't reach Windows Update for a moment.", null);
            A("DeviceSetupManager", 201, N, null, "Device setup couldn't reach Windows Update", null, "Device setup couldn't reach Windows Update for a moment.", null);
            A("DeviceSetupManager", 202, N, null, "Device setup couldn't reach Windows Update", null, "Device setup couldn't reach Windows Update for a moment.", null);
            A("User Profiles Service", 1530, N, null, "An app still had your settings open at sign-out", null, "Windows closed them for it. Harmless.", null);
            A("User Profiles Service", 1534, N, null, "A profile notification didn't run", null, "A small part of signing in or out didn't run. Harmless.", null);
            A("Winlogon", 6000, N, null, "A sign-in helper wasn't available", null, "A sign-in component wasn't there to be told about a sign-in. Harmless.", null);
            A("Security-SPP", 8198, N, null, "Activation couldn't be checked", null, "Windows couldn't check its activation for a moment - usually no internet.", null);
            A("Security-SPP", 8200, N, null, "A licence couldn't be fetched", null, "Windows couldn't fetch a licence for a moment.", null);
            A("Security-SPP", 16385, N, null, "The licensing task couldn't be scheduled", null, "Windows couldn't schedule its licence check. Harmless.", null);
            A("Perflib", 1008, N, null, "A performance counter couldn't load", null, "A component's performance counters (for monitoring tools) couldn't load.", null);
            A("Perflib", 1023, N, null, "A performance counter couldn't load", null, "A component's performance counters (for monitoring tools) couldn't load.", null);
            A("WMI", 10, N, null, "A WMI event filter couldn't be reactivated", null, "A leftover monitoring rule (often from removed software) refers to something that's gone.", null);
            A("Kernel-EventTracing", 2, N, null, "A logging session stopped", null, "One of Windows' internal logging sessions stopped.", null);
            A("Kernel-EventTracing", 3, N, null, "A logging session couldn't start", null, "One of Windows' internal logging sessions couldn't start.", null);
            A("Kernel-EventTracing", 28, N, null, "A logging session lost some events", null, "One of Windows' internal logging sessions was too busy.", null);
        }
    }
}
