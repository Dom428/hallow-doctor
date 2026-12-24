// Hallow Doctor 1.2 - the newest crash next to the earlier ones, crash-free streaks, and "before / after" change marks.
//   - same bugcheck code as before, or a new one?
//   - the same third-party driver on the stack again? (needs the new dump analysed) Loaded for the first time?
//   - kernel drivers installed or updated since the previous crash (System 7045)
//   - did it come after a change you marked ("EXPO off", "removed the emulator")?
// The answer is a few plain lines for the new-crash card and one sentence added to the top verdict. Codes and driver names only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowDoctor
{
    // a change you made, marked on the timeline (1.6: changes.json - ChangeStore.cs). Text is yours; it's shown in the report like everything else (scrubbed).
    public class ChangeMark
    {
        public string Text, Date;   // Date: "yyyy-MM-ddTHH:mm:ss" (local)
        [System.Web.Script.Serialization.ScriptIgnore] public DateTime When { get { DateTime t; return DateTime.TryParse(Date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t) ? t : DateTime.MinValue; } }
        // 1.6: an id (to edit it), a kind (Kinds, or null) and when it was undone (same format as Date; null = still in place)
        public string Id, Kind, Undone;
        [System.Web.Script.Serialization.ScriptIgnore] public DateTime? UndoneWhen { get { DateTime t; return Undone != null && DateTime.TryParse(Undone, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t) ? t : (DateTime?)null; } }
        [System.Web.Script.Serialization.ScriptIgnore] public string KindName { get { var k = Kinds.FirstOrDefault(x => x[0] == Kind); return k == null ? null : k[1]; } }
        public static readonly string[][] Kinds = { new[] { "driver", "Driver" }, new[] { "device", "Device" }, new[] { "windows", "Windows update" }, new[] { "bios", "BIOS or RAM" }, new[] { "hardware", "Hardware" }, new[] { "other", "Other" } };
        public static ChangeMark New(string text, DateTime when)
        {
            var t = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); if (t.Length > 80) t = t.Substring(0, 80).Trim();
            return t.Length == 0 ? null : new ChangeMark { Text = t, Date = Stamp(when), Id = Guid.NewGuid().ToString("N") };
        }
        public static string Stamp(DateTime t) { return t.ToString("s", CultureInfo.InvariantCulture); }
        // a copy with sound fields, whatever the file said
        public ChangeMark Fixed()
        {
            var n = New(Text, When); if (n == null) return null;
            n.Date = Date; if (!string.IsNullOrWhiteSpace(Id)) n.Id = Id;
            n.Kind = Kinds.Any(x => x[0] == Kind) ? Kind : null; n.Undone = UndoneWhen.HasValue ? Stamp(UndoneWhen.Value) : null;
            return n;
        }
    }

    public class Comparison
    {
        public Incident Crash, Previous; public DumpAnalysis Dump;
        public List<string> Lines = new List<string>();
        public string Summary;            // one sentence for the verdict
        public bool First, Analysed, NewCode, SameDriverAgain;
        public int SameCode;
        public List<string> RepeatDrivers = new List<string>(), FirstTime = new List<string>();
        public List<DriverInstall> NewDrivers = new List<DriverInstall>();
        public List<ChangeMark> ChangesBefore = new List<ChangeMark>();
    }

    public static class CrashCompare
    {
        // the analysed dump that belongs to an incident: by file name, else the same code within an hour
        public static DumpAnalysis MatchDump(Incident i, List<DumpAnalysis> dumps)
        {
            if (i == null || !i.BlueScreen || dumps == null) return null;
            var d = dumps.FirstOrDefault(x => x.Ok && i.DumpFile != null && x.DumpFile.Equals(i.DumpFile, StringComparison.OrdinalIgnoreCase));
            return d ?? dumps.FirstOrDefault(x => x.Ok && x.CrashTime.HasValue && x.Code == i.Code && Math.Abs((i.Time - x.CrashTime.Value).TotalMinutes) < 60);
        }

        // third-party modules on a dump's stack, or named as the faulting module (image names)
        public static List<ModInfo> StackThird(DumpAnalysis d, IFileFacts facts)
        {
            var list = new List<ModInfo>(); var seen = new HashSet<string>();
            Action<string, string> add = (name, image) => { var m = Modules.Classify(name, image, facts); if (!m.Windows && seen.Add(m.Key)) list.Add(m); };
            foreach (var frame in d.StackTop)
            {
                var mod = PatternFinder.FrameModule(frame); if (mod == null) continue;
                var lm = d.Loaded.FirstOrDefault(x => x.Name.Equals(mod, StringComparison.OrdinalIgnoreCase));
                add(mod, lm != null ? lm.Image : mod);
            }
            if (d.FaultModule != null) { var lm = d.Loaded.FirstOrDefault(x => x.Name.Equals(d.FaultModule, StringComparison.OrdinalIgnoreCase)); add(d.FaultModule, lm != null ? lm.Image : (d.ImageName ?? d.FaultModule)); }
            return list;
        }

        public static Incident Newest(Findings f) { return f == null ? null : f.Incidents.OrderByDescending(i => i.Time).FirstOrDefault(); }

        public static Comparison For(Incident crash, Findings f, List<DumpAnalysis> dumps, IFileFacts facts, List<ChangeMark> changes)
        {
            f = f ?? new Findings(); dumps = dumps ?? new List<DumpAnalysis>();
            var c = new Comparison { Crash = crash };
            if (crash == null) return c;
            var earlier = f.Incidents.Where(i => i.Time < crash.Time.AddMinutes(-1)).OrderBy(i => i.Time).ToList();
            c.Previous = earlier.LastOrDefault();
            var parts = new List<string>();
            var day = crash.Time.ToString("d MMM", CultureInfo.InvariantCulture);
            if (earlier.Count == 0)
            {
                c.First = true;
                c.Lines.Add("The first crash in the event log for this period - nothing to compare it with yet.");
            }
            else
            {
                // the code
                var earlierBlue = earlier.Where(i => i.BlueScreen).ToList();
                if (crash.BlueScreen)
                {
                    c.SameCode = earlierBlue.Count(i => i.Code == crash.Code);
                    if (c.SameCode > 0) { c.Lines.Add("Same code as " + Fmt.Count(c.SameCode, "earlier crash") + ": " + Bugchecks.Hex(crash.Code) + " " + crash.Info.Name + "."); parts.Add("the same code as before (" + Bugchecks.Hex(crash.Code) + ")"); }
                    else if (earlierBlue.Count > 0) { c.NewCode = true; c.Lines.Add("A new code: " + Bugchecks.Hex(crash.Code) + " " + crash.Info.Name + " (earlier: " + string.Join(", ", earlierBlue.Select(i => Bugchecks.Hex(i.Code)).Distinct()) + ")."); parts.Add("a new code (" + Bugchecks.Hex(crash.Code) + ")"); }
                    else { c.NewCode = true; c.Lines.Add("The first blue screen - the earlier ones were shutdowns without a dump."); parts.Add("the first blue screen"); }
                }
                else
                {
                    var hard = earlier.Count(i => !i.BlueScreen);
                    c.Lines.Add(hard > 0 ? "Another shutdown without a dump (" + hard + " earlier)." : "No blue screen this time - the earlier crashes were blue screens.");
                    parts.Add(hard > 0 ? "another shutdown without a dump" : "a shutdown without a dump this time");
                }
                var gap = crash.Time - c.Previous.Time;
                c.Lines.Add(PatternFinder.Days(gap) == "the same day" ? "The same day as the previous crash." : PatternFinder.Days(gap) + " after the previous crash (" + Fmt.When(c.Previous.Time) + ").");
            }

            // the stack, once the dump is analysed
            c.Dump = MatchDump(crash, dumps);
            if (crash.BlueScreen && c.Dump == null)
                c.Lines.Add(crash.DumpFile == null && crash.Has1001 ? "Windows didn't save a dump for it, so its stack can't be compared." : "Its dump isn't analysed yet - copy and analyse it to compare the stack and drivers.");
            else if (c.Dump != null)
            {
                c.Analysed = true;
                var before = dumps.Where(x => x.Ok && x != c.Dump && (!x.CrashTime.HasValue || !c.Dump.CrashTime.HasValue || x.CrashTime.Value < c.Dump.CrashTime.Value)).ToList();
                var mine = StackThird(c.Dump, facts);
                if (mine.Count > 0)
                {
                    foreach (var m in mine)
                    {
                        int k = before.Count(x => StackThird(x, facts).Any(o => o.Key == m.Key));
                        if (k > 0) { c.RepeatDrivers.Add(m.Image); c.Lines.Add(m.Image + " (" + m.Vendor + ") was on the stack again - also in " + Fmt.Count(k, "earlier crash") + "."); }
                        else c.Lines.Add(m.Image + " (" + m.Vendor + ") was on the stack - not in the earlier crashes.");
                    }
                    c.SameDriverAgain = c.RepeatDrivers.Count > 0;
                    parts.Add(c.SameDriverAgain ? string.Join(", ", c.RepeatDrivers) + " on the stack again" : string.Join(", ", mine.Select(m => m.Image)) + " on the stack for the first time");
                }
                else
                {
                    bool again = before.Count > 0 && before.All(x => { var fm = x.FaultModule; return fm == null || Modules.Classify(fm, x.ImageName ?? fm, facts).Windows; });
                    var place = c.Dump.Place; bool newPlace = place != null && !before.Any(x => string.Equals(x.Place, place, StringComparison.OrdinalIgnoreCase));
                    c.Lines.Add("No third-party driver on its stack: it crashed in Windows' own code (" + (c.Dump.FaultModule ?? "?") + ")" + (again ? " again" : "") + (again && newPlace ? ", in a different place" : "") + ".");
                    parts.Add("Windows' own code" + (again ? " again" + (newPlace ? " in a new place" : "") : ""));
                }
                var withMods = before.Where(x => x.Loaded.Count > 0).ToList();
                if (withMods.Count > 0)
                {
                    var known = new HashSet<string>(withMods.SelectMany(x => x.Loaded.Select(m => Modules.Key(m.Image))));
                    c.FirstTime = c.Dump.Loaded.Where(m => !known.Contains(Modules.Key(m.Image))).Select(m => Modules.Classify(m.Name, m.Image, facts)).Where(m => !m.Windows).Select(m => m.Image).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    c.Lines.Add(c.FirstTime.Count > 0 ? "Loaded for the first time in a crash: " + string.Join(", ", c.FirstTime.Take(5)) + "." : "No third-party driver that wasn't already loaded in earlier crashes.");
                    if (c.FirstTime.Count > 0) parts.Add(string.Join(", ", c.FirstTime.Take(3)) + " loaded for the first time");
                }
            }

            // drivers installed since the previous crash
            if (c.Previous != null)
            {
                c.NewDrivers = f.Drivers.Where(x => x.Kernel && x.Time > c.Previous.Time && x.Time <= crash.Time).GroupBy(x => Modules.Key(x.ImageFile)).Select(g => g.OrderBy(x => x.Time).Last())
                    .Where(x => !Modules.Classify(Modules.Key(x.ImageFile), x.ImageFile, facts).Windows).OrderBy(x => x.Time).ToList();
                if (c.NewDrivers.Count > 0)
                {
                    c.Lines.Add("Installed or updated since the previous crash: " + string.Join(", ", c.NewDrivers.Take(4).Select(x => x.ImageFile + " (" + Modules.Classify(Modules.Key(x.ImageFile), x.ImageFile, facts).Vendor + ", " + Fmt.Date(x.Time) + ")")) + ".");
                    parts.Add("new since the previous crash: " + string.Join(", ", c.NewDrivers.Take(3).Select(x => x.ImageFile)));
                }
                else { c.Lines.Add("No third-party kernel driver was installed or updated since the previous crash."); parts.Add("no new drivers since the previous crash"); }
            }

            // changes you marked
            if (changes != null)
            {
                var from = c.Previous != null ? c.Previous.Time : DateTime.MinValue;
                var at = DidItHelp.Moment(crash, c.Dump);   // 1.6: when it crashed, not when Windows was back to log it; a change already undone isn't blamed
                c.ChangesBefore = changes.Where(x => x != null && x.When > from && x.When < at && !(x.UndoneWhen.HasValue && x.UndoneWhen.Value <= at)).OrderBy(x => x.When).ToList();
                foreach (var m in c.ChangesBefore) c.Lines.Add("It came after you marked \"" + m.Text + "\" (" + Fmt.Date(m.When) + ") - that change alone didn't stop the crashes.");
            }

            c.Summary = c.First ? null : "The newest crash (" + day + "): " + string.Join("; ", parts) + ".";
            return c;
        }
    }

    // crash-free days: since the last crash, the longest gap, and since each change you marked
    public static class Streak
    {
        public static int Days(TimeSpan t) { return Math.Max(0, (int)Math.Floor(t.TotalDays)); }
        public static int? Current(Findings f, DateTime now) { var last = f == null ? null : f.LastCrash; return last.HasValue ? Days(now - last.Value) : (int?)null; }
        public static int Longest(Findings f, DateTime now)
        {
            var t = (f ?? new Findings()).Incidents.Select(i => i.Time).OrderBy(x => x).ToList(); int best = 0;
            for (int i = 1; i < t.Count; i++) best = Math.Max(best, Days(t[i] - t[i - 1]));
            if (t.Count > 0) best = Math.Max(best, Days(now - t.Last()));
            return best;
        }
        public static string DaysText(int d) { return d < 1 ? "under a day" : Fmt.Count(d, "day"); }
        // "No crash since - 4 crash-free days" / "2 crashes since (last 22 Mar)"
        public static string Since(ChangeMark m, Findings f, DateTime now)
        {
            var after = (f ?? new Findings()).Incidents.Where(i => i.Time > m.When).OrderBy(i => i.Time).ToList();
            if (after.Count == 0) { var d = Days(now - m.When); return "No crash since" + (d >= 1 ? " - " + Fmt.Count(d, "crash-free day") : " (under a day ago)"); }
            return Fmt.Count(after.Count, "crash") + " since (last " + Fmt.Date(after.Last().Time) + ")";
        }
    }
}
