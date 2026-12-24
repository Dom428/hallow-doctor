// Hallow Doctor 1.6 - "Did it help?": the crashes before and after a change you logged, and an honest verdict (pure - no UI, no files).
//   Crashes:  the timeline's incidents plus analysed dumps the event log no longer knows, at the moment they happened (the dump's
//             time or 6008's last sign of life - the event itself is only written when Windows starts again).
//   Chance:   how often would a spell with this few crashes come up by luck if nothing had changed? Crashes at a steady rate, the
//             same before and after: given all of them, each falls into the time after the change with the chance after / (before +
//             after) (the exact test for two Poisson rates). Unlike e^(-rate x days) it knows that three crashes don't pin down a rate.
//             The time before starts at the first crash, which itself isn't counted. Crashes within half a day count as one (one bad
//             evening isn't a rate), and less than a week before the change counts as a week.
//   Judging:  under 1 in 20 = it means something; the date shown is when a spell without a crash gets there.
//   PC off:   only from Reliability Monitor's daily values, which Doctor already reads - if they cover the whole time, a day without
//             any value isn't counted, before or after. Otherwise calendar days.
//   It can't tell: changes with no crash in between, too few crashes before, records that start after the change - and says so.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowDoctor
{
    public class CrashPoint
    {
        public DateTime Time; public bool BlueScreen, Analysed; public uint Code;
        public HashSet<string> Drivers = new HashSet<string>();   // third-party, on the stack (Modules.Key)
        public string Name { get { return BlueScreen ? Bugchecks.Hex(Code) : "a shutdown without a dump"; } }
    }

    public class ChangeVerdict
    {
        // helped | early | few | nothing | none | still | fewer | more | different | which | undone-helped | undone-early | undone-still | undone-quiet
        public string Kind, Headline, Text; public string BeforeWords, SinceWords, FreeWords;
        public List<string> Notes = new List<string>(), Others = new List<string>();
        public int BeforeSame, After; public double Chance = -1; public DateTime? JudgeOn; public int OffDays;
        public string Cause;   // same | unclear | different (crashes since the change next to the ones before), null = nothing to compare
        public string Facts { get { return string.Join(" \u00B7 ", new[] { BeforeWords, SinceWords, FreeWords }.Where(x => x != null)); } }
    }

    public class DidItHelp
    {
        public const double Enough = 0.05;
        readonly List<CrashPoint> crashes; readonly DateTime now, reach; readonly bool logStartsLate, unreadable; readonly int daysBack; readonly HashSet<DateTime> onDays; readonly DateTime onFirst, onLast;

        public DidItHelp(Findings f, List<DumpAnalysis> dumps, List<StabilityPoint> stability, int daysBack, IFileFacts facts, DateTime now)
        {
            f = f ?? new Findings(); this.now = now; this.daysBack = daysBack;
            crashes = Points(f, dumps, facts).Where(c => c.Time <= now).ToList();
            var look = now.AddDays(-daysBack);
            logStartsLate = f.Oldest.HasValue && f.Oldest.Value > look.AddDays(3); reach = logStartsLate ? f.Oldest.Value : look;
            unreadable = f.Error != null && f.EventsRead == 0;
            var pts = (stability ?? new List<StabilityPoint>()).Where(p => p.Time <= now).ToList();
            onDays = new HashSet<DateTime>(pts.Select(p => p.Time.Date));
            if (onDays.Count > 0) { onFirst = onDays.Min(); onLast = onDays.Max(); }
        }

        // when it happened, not when Windows was back to log it
        public static DateTime Moment(Incident i, DumpAnalysis d)
        {
            if (d != null && d.CrashTime.HasValue && d.CrashTime.Value <= i.Time && d.CrashTime.Value > i.Time.AddDays(-14)) return d.CrashTime.Value;
            if (i.LastRunning.HasValue && i.LastRunning.Value <= i.Time && i.LastRunning.Value > i.Time.AddDays(-14)) return i.LastRunning.Value;
            return i.Time;
        }
        public static List<CrashPoint> Points(Findings f, List<DumpAnalysis> dumps, IFileFacts facts)
        {
            var list = new List<CrashPoint>(); dumps = (dumps ?? new List<DumpAnalysis>()).Where(d => d != null && d.Ok).ToList(); var used = new HashSet<DumpAnalysis>();
            Action<CrashPoint, DumpAnalysis> look = (p, d) => { if (d == null) return; p.Analysed = true; foreach (var m in CrashCompare.StackThird(d, facts)) p.Drivers.Add(m.Key); };
            foreach (var i in f.Incidents)
            {
                var d = CrashCompare.MatchDump(i, dumps); if (d != null) used.Add(d);
                var p = new CrashPoint { Time = Moment(i, d), BlueScreen = i.BlueScreen, Code = i.Code }; look(p, d); list.Add(p);
            }
            // dumps from before the event log starts (or whose events are gone)
            foreach (var d in dumps.Where(d => !used.Contains(d) && d.CrashTime.HasValue))
            {
                var t = d.CrashTime.Value;
                if (list.Any(x => x.BlueScreen && x.Code == d.Code && Math.Abs((x.Time - t).TotalHours) < 24)) continue;
                var p = new CrashPoint { Time = t, BlueScreen = true, Code = d.Code }; look(p, d); list.Add(p);
            }
            return list.OrderBy(p => p.Time).ToList();
        }

        // ---------------------------------------------------------------- the numbers
        // crashes within half a day of each other are one
        public static List<DateTime> Spells(IEnumerable<CrashPoint> l)
        {
            var r = new List<DateTime>(); foreach (var c in l.OrderBy(x => x.Time)) if (r.Count == 0 || (c.Time - r[r.Count - 1]).TotalHours > 12) r.Add(c.Time); return r;
        }
        // chance of at most k of n crashes in the part `q` of the time
        public static double AtMost(int k, int n, double q)
        {
            if (k >= n || q <= 0) return 1; if (q >= 1) return 0;
            double sum = 0, c = 0;   // c = log of n over i
            for (int i = 0; i <= k; i++) { if (i > 0) c += Math.Log(n - i + 1) - Math.Log(i); sum += Math.Exp(c + i * Math.Log(q) + (n - i) * Math.Log(1 - q)); }
            return Math.Min(1, sum);
        }
        // `before` crashes in T days, `after` in t days: how often luck alone gives this few after it (or fewer)
        public static double Luck(int before, double T, int after, double t) { return t <= 0 ? 1 : AtMost(after, before + after, t / (T + t)); }
        public static double DaysNeeded(int before, double T) { return before < 1 ? double.PositiveInfinity : T * (Math.Pow(1 / Enough, 1.0 / before) - 1); }
        public static string LuckWords(double p)
        {
            if (p >= 0.95) return "almost every time";
            if (p > 0.55) return "about " + Math.Max(6, (int)Math.Round(p * 10)) + " in 10 times";
            if (p < 0.001) return "less than 1 in 1,000 times";
            var n = Math.Round(1 / p); if (n > 100) n = Math.Round(n / 50) * 50; else if (n > 20) n = Math.Round(n / 5) * 5;
            return "about 1 in " + Math.Max(2, n).ToString("0", CultureInfo.InvariantCulture) + " times";
        }
        static string OnlyLuck(double p) { return p < 0.001 ? LuckWords(p) : "only " + LuckWords(p); }
        static string RateWords(int n, double days)
        {
            var d = days / Math.Max(1, n);
            return d < 0.75 ? "more than one a day" : d < 1.5 ? "about one a day" : "about one every " + (int)Math.Round(d) + " days";
        }

        // days without any Reliability Monitor value between two moments (0 when that data doesn't cover the time, or misses a day the PC crashed on)
        int Off(DateTime from, DateTime to)
        {
            int n = 0; var stop = to.Date < onLast ? to.Date : onLast;
            for (var d = from.Date.AddDays(1); d < stop; d = d.AddDays(1)) if (!onDays.Contains(d)) n++;
            return n;
        }
        bool KnowsOff(DateTime from)
        {
            if (onDays.Count == 0 || onFirst > from.Date.AddDays(1) || onLast < now.Date.AddDays(-2)) return false;
            return crashes.Where(c => c.Time >= from && c.Time.Date > onFirst && c.Time.Date < onLast).All(c => onDays.Contains(c.Time.Date));
        }

        // ---------------------------------------------------------------- the same cause again?
        // the same third-party driver on the stack, else the same code; codes that all mean "memory was damaged" differ from crash to crash
        static int Alike(CrashPoint a, CrashPoint b)   // 2 same, 1 can't say, 0 different
        {
            if (!a.BlueScreen && !b.BlueScreen) return 2;
            if (a.BlueScreen != b.BlueScreen) return 1;
            if (a.Drivers.Count > 0 && b.Drivers.Count > 0) return a.Drivers.Overlaps(b.Drivers) ? 2 : 0;
            if (a.Code == b.Code) return 2;
            return Bugchecks.IsMemoryKind(a.Code) && Bugchecks.IsMemoryKind(b.Code) ? 1 : 0;
        }
        static string CauseOf(List<CrashPoint> before, List<CrashPoint> after)
        {
            if (before.Count == 0 || after.Count == 0) return null;
            int best = after.Max(a => before.Max(b => Alike(a, b))); return best == 2 ? "same" : best == 1 ? "unclear" : "different";
        }
        static string Codes(IEnumerable<CrashPoint> l) { var n = l.Select(x => x.Name).Distinct().ToList(); return string.Join(", ", n.Take(3)) + (n.Count > 3 ? " ..." : ""); }

        // ---------------------------------------------------------------- one change
        static string Quote(ChangeMark m) { return "\"" + m.Text + "\""; }
        public ChangeVerdict Judge(ChangeMark m, List<ChangeMark> all)
        {
            var v = new ChangeVerdict();
            if (m.When == DateTime.MinValue) return Say(v, "none", "Its date couldn't be read", "Edit it and set when you made the change.");
            var end = m.UndoneWhen ?? now; if (end > now) end = now; if (end < m.When) end = m.When; bool undone = m.UndoneWhen.HasValue;
            var before = crashes.Where(c => c.Time < m.When).ToList(); var after = crashes.Where(c => c.Time >= m.When && (!undone || c.Time < end)).ToList(); var later = undone ? crashes.Where(c => c.Time >= end).ToList() : new List<CrashPoint>();
            bool covered = m.When >= reach;

            // the facts: the same length of time before it, since it, days without a crash
            var span = TimeSpan.FromDays(Math.Max(1, (end - m.When).TotalDays)); var from = m.When - span; bool cut = from < reach; if (cut) from = reach;
            v.BeforeSame = crashes.Count(c => c.Time >= from && c.Time < m.When); v.After = after.Count;
            if (covered && (m.When - from).TotalHours >= 12) v.BeforeWords = Fmt.Count(v.BeforeSame, "crash") + " in the " + Span((m.When - from).TotalDays) + " before" + (cut ? " (as far back as the records go)" : "");
            v.SinceWords = Fmt.Count(after.Count, "crash") + " in the " + Span((end - m.When).TotalDays) + (undone ? " it was in place" : " since");
            if (undone) v.FreeWords = Fmt.Count(later.Count, "crash") + " in the " + Span((now - end).TotalDays) + " since you undid it";
            else { var last = after.Count > 0 ? after.Last().Time : m.When; v.FreeWords = Streak.DaysText(Streak.Days(now - last)) + " without a crash now"; }

            if (unreadable && crashes.Count == 0) return Say(v, "none", "Can't say - the event log couldn't be read", "Press Refresh to try again.");

            // other changes with no crash in between: nothing can tell them apart
            var gapFrom = before.Count > 0 ? before.Last().Time : DateTime.MinValue; var firstAfter = crashes.FirstOrDefault(c => c.Time >= m.When); var gapTo = firstAfter != null ? firstAfter.Time : now;
            var start = m.When;
            foreach (var o in (all ?? new List<ChangeMark>()).Where(o => o != null && !ReferenceEquals(o, m) && (o.Id == null || o.Id != m.Id) && o.When > DateTime.MinValue).OrderBy(o => o.When))
            {
                bool made = o.When > gapFrom && o.When <= gapTo, un = o.UndoneWhen.HasValue && o.UndoneWhen.Value > gapFrom && o.UndoneWhen.Value <= gapTo;
                if (made) v.Others.Add(Quote(o) + " (" + Fmt.Date(o.When) + (un ? ", undone " + Fmt.Date(o.UndoneWhen) : "") + ")"); else if (un) v.Others.Add("undoing " + Quote(o) + " (" + Fmt.Date(o.UndoneWhen) + ")");
                if (made && o.When < start) start = o.When; if (un && o.UndoneWhen.Value < start) start = o.UndoneWhen.Value;
            }

            // the rate before
            var spells = Spells(before); int n = Math.Max(0, spells.Count - 1); double rawT = 0, T = 7, t = Math.Max(0, (end - start).TotalDays);
            if (spells.Count > 0)
            {
                rawT = (start - spells[0]).TotalDays;
                if (KnowsOff(spells[0])) { int offB = Off(spells[0], start), offA = Off(start, end); rawT -= offB; t = Math.Max(0, t - offA); v.OffDays = offB + offA; }
                rawT = Math.Max(0, rawT); T = Math.Max(7, rawT);
            }
            var rate = n > 0 ? RateWords(n, Math.Max(0.5, rawT)) : null; int k = Spells(after).Count;

            if (undone) Undone(v, m, before, after, later, covered, n, T, t, rate);
            else if (after.Count > 0) Crashed(v, m, all, before, after, covered, n, rawT, T, t, k, rate);
            else Quiet(v, before, start, covered, n, T, t, rate);
            Extras(v, before, covered, spells);
            return v;
        }
        static string Span(double days) { var d = (int)Math.Floor(days + 0.02); return d <= 1 ? "day" : d + " days"; }
        static ChangeVerdict Say(ChangeVerdict v, string kind, string head, string text) { v.Kind = kind; v.Headline = head; v.Text = text; return v; }
        string RecordsStart { get { return logStartsLate ? "the event log on this PC starts on " + Fmt.Date(reach) : "Hallow Doctor looks back " + daysBack + " days (to " + Fmt.Date(reach) + ")"; } }

        void Quiet(ChangeVerdict v, List<CrashPoint> before, DateTime start, bool covered, int n, double T, double t, string rate)
        {
            if (!covered) { Say(v, "none", "Can't say - the records don't reach back that far", "No crash is known since, but " + RecordsStart + " - after this change."); return; }
            if (before.Count == 0) { Say(v, "nothing", "Nothing to compare with", "The records show no crash before this change either, so a quiet spell says nothing about it."); return; }
            if (n == 0) { Say(v, "few", "Too few crashes before it to judge", before.Count == 1 ? "Only one crash is known before this change - that doesn't show how often the PC crashed." : "The " + before.Count + " crashes before it all came within half a day - that doesn't show how often the PC crashed."); return; }
            var p = v.Chance = Luck(n, T, 0, t);
            if (p <= Enough)
            {
                if (v.Others.Count > 0) Say(v, "which", "Something helped - but Hallow Doctor can't tell which change", "At your old rate (" + rate + ") a quiet spell this long happens by chance " + OnlyLuck(p) + ".");
                else Say(v, "helped", "Looks like it helped", "At your old rate (" + rate + ") a quiet spell this long happens by chance " + OnlyLuck(p) + ". That's a good sign, not proof.");
                return;
            }
            v.JudgeOn = When(start, T, t, DaysNeeded(n, T));
            var s = "At your old rate (" + rate + ") a quiet spell this long happens by chance " + LuckWords(p) + ".";
            if (v.JudgeOn.Value > start.AddDays(365)) { v.JudgeOn = null; Say(v, "few", "Too few crashes before it to judge", s + " With so few crashes to compare with, it would take more than a year without one to mean something."); return; }
            Say(v, "early", "Too early to say", s + " If there's still no crash on " + Fmt.Date(v.JudgeOn) + ", it means something.");
        }
        // the day the quiet spell is long enough (days the PC is off made up for at the rate seen so far)
        DateTime When(DateTime start, double T, double t, double need)
        {
            var share = 1.0; var cal = (now - start).TotalDays; if (cal >= 3 && t < cal - 0.5) share = Math.Max(0.2, t / cal);
            return now.AddDays(Math.Min(100000, Math.Max(0, need - t) / share)).Date.AddDays(1);
        }

        void Crashed(ChangeVerdict v, ChangeMark m, List<ChangeMark> all, List<CrashPoint> before, List<CrashPoint> after, bool covered, int n, double rawT, double T, double t, int k, string rate)
        {
            var lastAfter = after.Last(); v.Cause = CauseOf(before, after); var last = " The last one: " + lastAfter.Name + " on " + Fmt.Date(lastAfter.Time) + ".";
            var sinceThen = (all ?? new List<ChangeMark>()).Where(o => o != null && !ReferenceEquals(o, m) && (o.Id == null || o.Id != m.Id) && o.When > lastAfter.Time).OrderBy(o => o.When).ToList();
            // a quiet spell after a later change isn't this one's doing: this one is judged up to there
            if (sinceThen.Count > 0) t = Math.Max(0, t - (now - sinceThen[0].When).TotalDays);
            if (sinceThen.Count > 0) v.Notes.Add("No crash since a later change, " + Quote(sinceThen[0]) + " (" + Fmt.Date(sinceThen[0].When) + ").");
            if (all != null && all.Any(o => o != null && !ReferenceEquals(o, m) && (o.Id == null || o.Id != m.Id) && o.When > after[0].Time && o.When <= lastAfter.Time)) v.Notes.Add("You made other changes since, so the numbers aren't about this one alone.");
            if (before.Count == 0)
            {
                Say(v, "still", "Crashes since, none known before it", covered ? "The records show no crash before this change. If the crashes really began after it, the change itself is worth a second look." + last : "It crashed after this change, so it wasn't the whole fix." + last + " There's nothing to compare with: " + RecordsStart + ", after the change.");
                return;
            }
            if (v.Cause == "different")
            {
                var head = "A different crash since - the old kind hasn't come back";
                var s = "Before: " + Codes(before) + ". Since: " + Codes(after) + (after.Any(a => a.Drivers.Count > 0) ? ", with another driver on the stack" : "") + " - probably another cause.";
                if (covered && n > 0) { var q = v.Chance = Luck(n, T, 0, t); s += q <= Enough ? " For the old kind, a quiet spell this long happens by chance " + OnlyLuck(q) + "." : " It's too early to call the old kind gone: at the old rate (" + rate + ") a spell this long without it happens by chance " + LuckWords(q) + "."; }
                Say(v, "different", head, s); return;
            }
            var why = v.Cause == "same" ? " It's the same kind of crash as before (" + Codes(after.Where(a => before.Any(b => Alike(a, b) == 2))) + ")." : " Whether it's the same cause isn't clear: the codes differ, but they do that when memory gets damaged, and a hard freeze leaves no code.";
            if (covered && n > 0)
            {
                var low = Luck(n, T, k, t);
                if (low <= Enough) { v.Chance = low; Say(v, "fewer", "Fewer crashes, but not gone", "This wasn't the whole cause, but the drop is more than luck usually gives (" + LuckWords(low) + " at your old rate, " + rate + ")." + why + last); return; }
                if (n >= 2 && rawT >= 7 && k >= 2 && t > 0 && 1 - AtMost(k - 1, n + k, t / (rawT + t)) <= Enough) { Say(v, "more", "Crashing more often since", "Before: " + rate + ". That got worse after this change, by more than luck usually gives." + why + last); return; }
            }
            Say(v, "still", "Still crashing after it - this wasn't the whole cause", (rate != null ? "Before: " + rate + "." : "It crashed again after the change.") + why + last);
        }

        void Undone(ChangeVerdict v, ChangeMark m, List<CrashPoint> before, List<CrashPoint> after, List<CrashPoint> later, bool covered, int n, double T, double t, string rate)
        {
            if (after.Count > 0) { v.Cause = CauseOf(before, after); Say(v, "undone-still", v.Cause == "different" ? "A different crash while it was in place" : "It still crashed while this was in place", "So it wasn't the whole cause" + (v.Cause == "different" ? " - or something else was wrong too (" + Codes(after) + ")." : ".")); return; }
            if (!covered) { Say(v, "none", "Can't say - the records don't reach back that far", "No crash is known while it was in place, but " + RecordsStart + " - after this change."); return; }
            if (before.Count == 0) { Say(v, "nothing", "Nothing to compare with", "The records show no crash before this change, so the time with it says nothing."); return; }
            var p = n > 0 ? v.Chance = Luck(n, T, 0, t) : 1; var luck = n > 0 ? "a quiet spell that long happens by chance " + (p <= Enough ? OnlyLuck(p) : LuckWords(p)) + " at your old rate (" + rate + ")" : "too few crashes are known before it to say how much that means";
            if (later.Count == 0) { Say(v, "undone-quiet", "Quiet with it and without it", "No crash while it was in place, and none since you undid it - so this change may not be what stopped them."); return; }
            if (p <= Enough) Say(v, "undone-helped", v.Others.Count > 0 ? "Something helped while it was in place" : "It seems to have helped", "No crash while it was in place - " + luck + " - and the crashes came back after you undid it. Worth doing again.");
            else Say(v, "undone-early", "It wasn't in place long enough to tell", "No crash while it was in place, but " + luck + ". The crashes came back after you undid it, so it may be worth trying again for longer.");
        }

        void Extras(ChangeVerdict v, List<CrashPoint> before, bool covered, List<DateTime> spells)
        {
            if (v.Others.Count > 0 && (v.Kind == "which" || v.Kind == "early" || v.Kind == "undone-helped" || v.Kind == "undone-early"))
                v.Notes.Add("No crash came between this and " + string.Join(", ", v.Others.Take(3)) + (v.Others.Count > 3 ? " and " + (v.Others.Count - 3) + " more" : "") + ", so Hallow Doctor can't tell them apart.");
            if (v.OffDays > 0 && v.Chance >= 0) v.Notes.Add("On " + Fmt.Count(v.OffDays, "day") + " Windows recorded nothing, so the PC was probably off - " + (v.OffDays == 1 ? "it isn't" : "they aren't") + " counted.");
            bool slides = v.JudgeOn.HasValue && spells.Count > 0 && !logStartsLate && v.JudgeOn.Value > spells[0].AddDays(daysBack);
            if (daysBack < 365 && !logStartsLate && (slides || !covered || v.Kind == "few" || v.Kind == "nothing"))
                v.Notes.Add(slides ? "Choose a longer \"Look back\" in Settings (now " + daysBack + " days), so the crashes before this change stay in view until then." : "A longer \"Look back\" in Settings (now " + daysBack + " days) may show more crashes before it.");
            else if (covered && logStartsLate && (v.Kind == "few" || v.Kind == "nothing")) v.Notes.Add("The event log on this PC only starts on " + Fmt.Date(reach) + "; older crashes are unknown.");
        }
    }

    // reading a date someone typed: "19 Mar 2026 10:00", "2026-03-19", "yesterday 18:00", "18:00" (today); empty = now
    public static class ChangeWhen
    {
        static readonly string[] Dates = { "d MMM yyyy", "d MMMM yyyy", "yyyy-MM-dd" };
        public const string Help = "Type the date like 19 Mar 2026 10:00 (or \"yesterday 18:00\", or leave it empty for now).";
        public static bool Parse(string text, DateTime now, out DateTime t, out string error)
        {
            t = now; error = null; var s = System.Text.RegularExpressions.Regex.Replace((text ?? "").Trim(), @"\s+", " ");
            if (s.Length == 0 || s.Equals("now", StringComparison.OrdinalIgnoreCase)) return true;
            var clock = TimeSpan.FromHours(12); bool hasClock = false;
            var m = System.Text.RegularExpressions.Regex.Match(s, @"(?:^|\s)(\d{1,2}):(\d{2})$");
            if (m.Success)
            {
                int h = int.Parse(m.Groups[1].Value), mi = int.Parse(m.Groups[2].Value); if (h > 23 || mi > 59) { error = Help; return false; }
                clock = new TimeSpan(h, mi, 0); hasClock = true; s = s.Substring(0, m.Index).Trim();
            }
            DateTime d;
            if (s.Length == 0 || s.Equals("today", StringComparison.OrdinalIgnoreCase)) d = now.Date;
            else if (s.Equals("yesterday", StringComparison.OrdinalIgnoreCase)) d = now.Date.AddDays(-1);
            else if (!DateTime.TryParseExact(s, Dates, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && !DateTime.TryParseExact(s, CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern, CultureInfo.CurrentCulture, DateTimeStyles.None, out d)) { error = Help; return false; }
            t = d.Date + clock; if (!hasClock && d.Date == now.Date && t > now) t = now;
            if (t > now.AddMinutes(1)) { error = "That's in the future - log a change once you've made it."; return false; }
            if (t.Year < 2000) { error = Help; return false; }
            return true;
        }
    }
}
