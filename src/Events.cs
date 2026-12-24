// Hallow Doctor - the crash timeline from Windows' event logs (read only):
//   System 1001 (WER-SystemErrorReporting / BugCheck)  "rebooted from a bugcheck": code, 4 parameters, where the dump went
//   System 41 (Kernel-Power)                            "rebooted without cleanly shutting down" (BugcheckCode 0 = no blue screen)
//   System 6008 (EventLog)                              "the previous system shutdown was unexpected"
//   System 7045 (Service Control Manager)              a service / kernel driver was installed
//   System WHEA-Logger                                  hardware errors (corrected or fatal)
//   System MemoryDiagnostics-Results 1101 / 1201        Windows Memory Diagnostic's result
//   Application 1000 (Application Error)                an app crashed (optional)
// Events of one restart (41 + 6008 + 1001) become one incident. Everything is parsed from the events' XML, so it works in any
// Windows language (6008's time comes from its binary SYSTEMTIME, not the localized text).
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace HallowDoctor
{
    public class LogEvent
    {
        public int Id, Level; public long RecordId; public string Provider, Binary; public DateTime Time;
        public readonly Dictionary<string, string> Named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Values = new List<string>();
        public string Get(string name) { string v; return Named.TryGetValue(name, out v) ? v : null; }
        public string AllText { get { return string.Join(" ", Values); } }
    }

    public class Incident
    {
        public DateTime Time; public bool BlueScreen; public uint Code; public string[] Params = new string[0];
        public string DumpFile; public string ReportId; public bool Has1001, Has41, Has6008, PowerButton; public DateTime? LastRunning;
        public BugcheckInfo Info { get { return BlueScreen ? Bugchecks.Get(Code) : null; } }
        public string Title { get { return BlueScreen ? "Blue screen " + Bugchecks.Hex(Code) + " " + Info.Name : PowerButton ? "Unexpected shutdown - power button held" : "Unexpected shutdown"; } }
        public string Words
        {
            get
            {
                if (BlueScreen) return Info.Plain;
                if (PowerButton) return "No dump: the power button was held down (often because the PC had frozen).";
                return "No dump: power loss or hard freeze. Windows didn't get to write anything - think power supply, overheating, an overclock, or a freeze too deep for a blue screen.";
            }
        }
    }
    public class DriverInstall { public DateTime Time; public string Service, ImageFile, StartType; public bool Kernel; }
    public class WheaEvent
    {
        public DateTime Time; public int Id; public bool Fatal; public string What;
        // v1.3: decoded from the event's raw error record (Whea.cs): which part, where, and the kind of error, in plain words
        public string Part, Where, Kind, Severity; public bool Decoded;
        public string Plain { get { return Where == null ? What : Where + (Kind != null ? " - " + Kind : "") + " (" + (Severity ?? (Fatal ? "fatal" : "corrected")) + ")"; } }
    }
    public class MemTest { public DateTime Time; public string Result; public bool? Passed; public int BadPages; public string Launch; }
    public class AppCrash { public DateTime Time; public string App, Module; }

    public class Findings
    {
        public List<Incident> Incidents = new List<Incident>();
        public List<DriverInstall> Drivers = new List<DriverInstall>();
        public List<WheaEvent> Whea = new List<WheaEvent>();
        public List<MemTest> MemTests = new List<MemTest>();
        public DateTime? MemTestScheduled;
        public List<AppCrash> AppCrashes = new List<AppCrash>();
        public int EventsRead; public DateTime? Oldest; public string Error;
        public int BlueScreens { get { return Incidents.Count(i => i.BlueScreen); } }
        public int HardShutdowns { get { return Incidents.Count(i => !i.BlueScreen); } }
        public MemTest LastMemTest { get { return MemTests.OrderByDescending(m => m.Time).FirstOrDefault(); } }
        public DateTime? FirstCrash { get { var b = Incidents.OrderBy(i => i.Time).FirstOrDefault(); return b == null ? (DateTime?)null : b.Time; } }
        public DateTime? LastCrash { get { var b = Incidents.OrderByDescending(i => i.Time).FirstOrDefault(); return b == null ? (DateTime?)null : b.Time; } }
    }

    public static class EventParse
    {
        static readonly XNamespace E = "http://schemas.microsoft.com/win/2004/08/events/event";

        // one or more <Event> elements (a fixture file wraps several in <Events>)
        public static List<LogEvent> Read(string xml)
        {
            var list = new List<LogEvent>();
            if (string.IsNullOrWhiteSpace(xml)) return list;
            XDocument d; try { d = XDocument.Parse(xml); } catch { return list; }
            foreach (var ev in d.Descendants().Where(x => x.Name.LocalName == "Event"))
            {
                var e = One(ev); if (e != null) list.Add(e);
            }
            return list;
        }
        static XElement Child(XElement p, string local) { return p == null ? null : p.Elements().FirstOrDefault(x => x.Name.LocalName == local); }
        static LogEvent One(XElement ev)
        {
            var sys = Child(ev, "System"); if (sys == null) return null;
            var e = new LogEvent();
            var prov = Child(sys, "Provider"); e.Provider = prov == null ? "" : ((string)prov.Attribute("Name") ?? (string)prov.Attribute("EventSourceName") ?? "");
            int n; var id = Child(sys, "EventID"); if (id == null || !int.TryParse(id.Value.Trim(), out n)) return null; e.Id = n & 0xFFFF;
            var lvl = Child(sys, "Level"); if (lvl != null && int.TryParse(lvl.Value.Trim(), out n)) e.Level = n;
            long rid; var rec = Child(sys, "EventRecordID"); if (rec != null && long.TryParse(rec.Value.Trim(), out rid)) e.RecordId = rid;
            var tc = Child(sys, "TimeCreated"); DateTime t;
            if (tc == null || !DateTime.TryParse((string)tc.Attribute("SystemTime"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return null;
            e.Time = DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime();
            var data = Child(ev, "EventData");
            if (data != null)
                foreach (var x in data.Elements())
                {
                    if (x.Name.LocalName == "Data") { var name = (string)x.Attribute("Name"); e.Values.Add(x.Value); if (!string.IsNullOrEmpty(name)) e.Named[name] = x.Value; }
                    else if (x.Name.LocalName == "Binary") e.Binary = x.Value.Trim();
                }
            var user = Child(ev, "UserData");
            if (user != null)
                foreach (var block in user.Elements())
                    foreach (var x in block.Elements()) { e.Named[x.Name.LocalName] = x.Value; e.Values.Add(x.Value); }
            return e;
        }

        // ---------------------------------------------------------------- typed events
        public static bool IsBugcheck1001(LogEvent e) { return e.Id == 1001 && (e.Provider.IndexOf("SystemErrorReporting", StringComparison.OrdinalIgnoreCase) >= 0 || e.Provider.Equals("BugCheck", StringComparison.OrdinalIgnoreCase) || e.Provider.Equals("Save Dump", StringComparison.OrdinalIgnoreCase)); }
        static readonly Regex BugLine = new Regex(@"0x([0-9A-Fa-f]{1,16})\s*\(\s*(0x[0-9A-Fa-f]+)\s*,\s*(0x[0-9A-Fa-f]+)\s*,\s*(0x[0-9A-Fa-f]+)\s*,\s*(0x[0-9A-Fa-f]+)\s*\)");
        static readonly Regex DumpPath = new Regex(@"(?:[A-Za-z]:|%SystemRoot%|\\SystemRoot)\\[^""<>|\r\n]*?\.dmp\b", RegexOptions.IgnoreCase);
        // 1001: param1 = "0x0000007e (0x..., 0x..., 0x..., 0x...)", param2 = the dump's path, param3 = report id. Older / other
        // variants put the whole sentence in one Data element; both are covered by searching all values.
        public static bool Parse1001(LogEvent e, out uint code, out string[] pars, out string dump, out string report)
        {
            code = 0; pars = new string[0]; dump = null; report = e.Get("param3");
            var text = e.AllText; var m = BugLine.Match(text);
            if (!m.Success) { var p1 = e.Get("param1") ?? (e.Values.Count > 0 ? e.Values[0] : null); if (!Bugchecks.TryParseHex(FirstToken(p1), out code)) return false; }
            else { Bugchecks.TryParseHex(m.Groups[1].Value, out code); pars = new[] { m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value }; }
            code = Bugchecks.Normalize(code);
            var dm = DumpPath.Match(text); if (dm.Success) dump = Path.GetFileName(dm.Value.Trim());
            if (report == null) { var rm = Regex.Match(text, @"Report Id:\s*([0-9A-Za-z\-]+)"); if (rm.Success) report = rm.Groups[1].Value; }
            return code != 0;
        }
        static string FirstToken(string s) { if (s == null) return null; s = s.Trim(); var i = s.IndexOfAny(new[] { ' ', '(' }); return i > 0 ? s.Substring(0, i) : s; }

        // 6008: the binary holds two SYSTEMTIMEs (local, then UTC) of the last moment Windows was known to be running
        public static DateTime? Parse6008(LogEvent e)
        {
            try
            {
                if (!string.IsNullOrEmpty(e.Binary) && e.Binary.Length >= 32)
                {
                    var b = new byte[16]; for (int i = 0; i < 16; i++) b[i] = Convert.ToByte(e.Binary.Substring(i * 2, 2), 16);
                    Func<int, int> w = i => b[i] | (b[i + 1] << 8);
                    int y = w(0), mo = w(2), d = w(6), h = w(8), mi = w(10), s = w(12);
                    if (y >= 2000 && y <= 2100 && mo >= 1 && mo <= 12 && d >= 1 && d <= 31 && h < 24 && mi < 60 && s < 60) return new DateTime(y, mo, d, h, mi, s, DateTimeKind.Local);
                }
            }
            catch { }
            if (e.Values.Count >= 2)
            {
                var clean = new Func<string, string>(v => Regex.Replace(v ?? "", "[\u200E\u200F\u202A-\u202E]", "").Trim());
                var s = clean(e.Values[1]) + " " + clean(e.Values[0]); DateTime t;
                if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out t)) return t;
                if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t)) return t;
            }
            return null;
        }

        public static DriverInstall Parse7045(LogEvent e)
        {
            var img = e.Get("ImagePath") ?? (e.Values.Count > 1 ? e.Values[1] : "");
            var type = e.Get("ServiceType") ?? (e.Values.Count > 2 ? e.Values[2] : "");
            var file = ImageFile(img);
            return new DriverInstall { Time = e.Time, Service = e.Get("ServiceName") ?? (e.Values.Count > 0 ? e.Values[0] : ""), ImageFile = file, StartType = e.Get("StartType") ?? "",
                Kernel = file.EndsWith(".sys", StringComparison.OrdinalIgnoreCase) || type.IndexOf("kernel", StringComparison.OrdinalIgnoreCase) >= 0 || type.IndexOf("file system", StringComparison.OrdinalIgnoreCase) >= 0 };
        }
        // "\??\C:\Program Files\X\drv.sys", "\SystemRoot\System32\drivers\a.sys", "\"C:\x\svc.exe\" -k" -> just the file name
        public static string ImageFile(string img)
        {
            var s = (img ?? "").Trim(); if (s.Length == 0) return "";
            if (s.StartsWith("\"")) { var q = s.IndexOf('"', 1); s = q > 0 ? s.Substring(1, q - 1) : s.Trim('"'); }
            else { var m = Regex.Match(s, @"^.*?\.(sys|exe|dll)\b", RegexOptions.IgnoreCase); if (m.Success) s = m.Value; }
            var i = s.LastIndexOfAny(new[] { '\\', '/' }); return i >= 0 ? s.Substring(i + 1) : s;
        }

        static readonly Dictionary<int, string> WheaWords = new Dictionary<int, string> {
            { 1, "Fatal hardware error" }, { 17, "PCI Express error (corrected)" }, { 18, "Processor error (fatal)" }, { 19, "Processor / cache error (corrected)" },
            { 20, "Fatal hardware error" }, { 46, "Memory error (fatal)" }, { 47, "Memory error (corrected)" }, { 41, "Hardware error (corrected)" },
        };
        public static WheaEvent ParseWhea(LogEvent e)
        {
            string w; if (!WheaWords.TryGetValue(e.Id, out w)) w = e.Level <= 2 ? "Hardware error" : "Hardware error (corrected)";
            var r = new WheaEvent { Time = e.Time, Id = e.Id, Fatal = e.Level == 1 || e.Level == 2 || e.Id == 1 || e.Id == 18 || e.Id == 20 || e.Id == 46, What = w };
            try { WheaDecode.Apply(e, r); } catch { }   // v1.3: the raw error record (or the event's named fields) -> part, place, kind
            return r;
        }
        public static MemTest ParseMemTest(LogEvent e)
        {
            var r = e.Get("CompletionType") ?? e.Get("Result") ?? ""; int bad; int.TryParse(e.Get("NumBadPages") ?? "0", out bad);
            bool? passed = null;
            if (r.Equals("Pass", StringComparison.OrdinalIgnoreCase) || r.Equals("Passed", StringComparison.OrdinalIgnoreCase) || r == "0") passed = bad == 0;
            else if (r.Equals("Fail", StringComparison.OrdinalIgnoreCase) || r.Equals("Failed", StringComparison.OrdinalIgnoreCase) || r == "1") passed = false;
            if (bad > 0) passed = false;
            return new MemTest { Time = e.Time, Result = r, Passed = passed, BadPages = bad, Launch = e.Get("LaunchType") };
        }
        public static AppCrash ParseAppCrash(LogEvent e)
        {
            return new AppCrash { Time = e.Time, App = e.Get("AppName") ?? (e.Values.Count > 0 ? e.Values[0] : "?"), Module = e.Get("ModuleName") ?? (e.Values.Count > 3 ? e.Values[3] : "") };
        }

        // ---------------------------------------------------------------- everything -> findings
        public static Findings Collect(IEnumerable<string> xmlDocs)
        {
            var all = new List<LogEvent>();
            foreach (var x in xmlDocs) all.AddRange(Read(x));
            return Collect(all);
        }
        public static Findings Collect(List<LogEvent> all)
        {
            var f = new Findings { EventsRead = all.Count };
            if (all.Count > 0) { var sys = all.Where(e => e.Provider != "Application Error").ToList(); f.Oldest = (sys.Count > 0 ? sys : all).Min(e => e.Time); }   // 1.6: how far the System log goes back (the Application log is another log)
            var crashEvents = new List<LogEvent>();
            var seen = new HashSet<string>();
            foreach (var e in all.OrderBy(x => x.Time))
            {
                var key = e.Provider + "|" + e.Id + "|" + e.Time.Ticks + "|" + e.RecordId + "|" + e.AllText; if (!seen.Add(key)) continue;   // the same event from two queries
                if (IsBugcheck1001(e) || (e.Id == 41 && e.Provider.IndexOf("Kernel-Power", StringComparison.OrdinalIgnoreCase) >= 0) || (e.Id == 6008 && e.Provider == "EventLog")) crashEvents.Add(e);
                else if (e.Id == 7045 && e.Provider.IndexOf("Service Control Manager", StringComparison.OrdinalIgnoreCase) >= 0) f.Drivers.Add(Parse7045(e));
                else if (e.Provider.IndexOf("WHEA-Logger", StringComparison.OrdinalIgnoreCase) >= 0) f.Whea.Add(ParseWhea(e));
                else if (e.Provider.IndexOf("MemoryDiagnostics-Results", StringComparison.OrdinalIgnoreCase) >= 0) { var m = ParseMemTest(e); if (!f.MemTests.Any(x => Math.Abs((x.Time - m.Time).TotalMinutes) < 2)) f.MemTests.Add(m); else { var old = f.MemTests.First(x => Math.Abs((x.Time - m.Time).TotalMinutes) < 2); if (old.Passed == null) old.Passed = m.Passed; old.BadPages = Math.Max(old.BadPages, m.BadPages); if (old.Launch == null) old.Launch = m.Launch; } }
                else if (e.Provider.IndexOf("MemoryDiagnostics-Schedule", StringComparison.OrdinalIgnoreCase) >= 0) f.MemTestScheduled = e.Time;
                else if (e.Id == 1000 && e.Provider == "Application Error") f.AppCrashes.Add(ParseAppCrash(e));
            }
            f.Incidents = Group(crashEvents);
            return f;
        }

        // events of one restart -> one incident (41, 6008 and 1001 are all written within a minute or two of booting again)
        public static List<Incident> Group(List<LogEvent> evs)
        {
            var list = new List<Incident>(); Incident cur = null;
            foreach (var e in evs.OrderBy(x => x.Time))
            {
                bool is1001 = IsBugcheck1001(e), is41 = e.Id == 41 && !is1001, is6008 = e.Id == 6008;
                if (cur == null || (e.Time - cur.Time).TotalMinutes > 20 || (is1001 && cur.Has1001) || (is41 && cur.Has41) || (is6008 && cur.Has6008))
                {
                    cur = new Incident { Time = e.Time }; list.Add(cur);
                }
                if (is1001)
                {
                    uint code; string[] pars; string dump, rep;
                    if (Parse1001(e, out code, out pars, out dump, out rep)) { cur.BlueScreen = true; cur.Code = code; if (pars.Length == 4) cur.Params = pars; cur.DumpFile = dump; cur.ReportId = rep; }
                    cur.Has1001 = true;
                }
                else if (is41)
                {
                    cur.Has41 = true; uint code;
                    if (Bugchecks.TryParseAny(e.Get("BugcheckCode"), out code) && code != 0 && !cur.BlueScreen)
                    {
                        cur.BlueScreen = true; cur.Code = Bugchecks.Normalize(code);
                        var p = new[] { e.Get("BugcheckParameter1"), e.Get("BugcheckParameter2"), e.Get("BugcheckParameter3"), e.Get("BugcheckParameter4") };
                        if (p.All(x => x != null)) cur.Params = p;
                    }
                    var pb = e.Get("PowerButtonTimestamp"); var lp = e.Get("LongPowerButtonPressDetected");
                    if ((pb != null && pb != "0") || (lp != null && lp.Equals("true", StringComparison.OrdinalIgnoreCase))) cur.PowerButton = true;
                }
                else if (is6008) { cur.Has6008 = true; cur.LastRunning = Parse6008(e); }
            }
            foreach (var i in list) if (i.BlueScreen) i.PowerButton = false;
            return list;
        }
    }

    // ---------------------------------------------------------------- where the events come from
    public interface IEventSource { List<string> Read(int daysBack, bool appCrashes, out string error); bool IsFake { get; } }

    // the real event logs, read only (EventLogReader). Never in test mode.
    public class RealEvents : IEventSource
    {
        public RealEvents() { if (Paths.TestMode) throw new InvalidOperationException("the real event logs aren't read in test mode"); }
        public bool IsFake { get { return false; } }
        public List<string> Read(int daysBack, bool appCrashes, out string error)
        {
            error = null; var r = new List<string>();
            long ms = (long)Math.Max(1, daysBack) * 24L * 3600 * 1000;
            var t = "TimeCreated[timediff(@SystemTime) <= " + ms + "]";
            Query("System", "*[System[(EventID=1001 or EventID=41 or EventID=6008 or EventID=7045) and " + t + "]]", 3000, r, ref error);
            Query("System", "*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and " + t + "]]", 1000, r, ref error);
            Query("System", "*[System[Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results' or @Name='Microsoft-Windows-MemoryDiagnostics-Schedule']]]", 20, r, ref error);
            if (appCrashes) Query("Application", "*[System[EventID=1000 and Provider[@Name='Application Error'] and " + t + "]]", 500, r, ref error);
            return r;
        }
        static void Query(string log, string xpath, int max, List<string> into, ref string error)
        {
            try
            {
                var q = new EventLogQuery(log, PathType.LogName, xpath) { ReverseDirection = true };
                using (var rd = new EventLogReader(q))
                {
                    for (int i = 0; i < max; i++)
                    {
                        using (var rec = rd.ReadEvent()) { if (rec == null) break; try { into.Add(rec.ToXml()); } catch { } }
                    }
                }
            }
            catch (Exception e) { error = "Couldn't read the " + log + " log: " + Crash.NoPaths(e.Message); }
        }
    }

    // made-up / fixture events: every *.xml in a folder (each may hold several <Event> elements)
    public class FakeEvents : IEventSource
    {
        public readonly List<string> Docs = new List<string>();
        public bool IsFake { get { return true; } }
        public static FakeEvents FromFolder(string dir)
        {
            var f = new FakeEvents();
            try { if (dir != null && Directory.Exists(dir)) foreach (var x in Directory.GetFiles(dir, "*.xml").OrderBy(s => s, StringComparer.Ordinal)) f.Docs.Add(File.ReadAllText(x)); } catch { }
            return f;
        }
        public List<string> Read(int daysBack, bool appCrashes, out string error) { error = null; return Docs.ToList(); }
    }
}
