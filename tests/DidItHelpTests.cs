// Hallow Doctor 1.6: "Did it help?" - the verdict on a change you logged (made-up crashes only), changes.json (test folder), the
// Crashes page's card, the chart marks and the report.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace HallowDoctor.Tests
{
    public static partial class Run
    {
        static readonly DateTime H0 = new DateTime(2026, 6, 1, 12, 0, 0);   // "now" in these tests
        static DateTime Ago(double days) { return H0.AddDays(-days); }
        static Incident Bs(double ago, uint code) { return new Incident { Time = Ago(ago), BlueScreen = true, Code = code, Has1001 = true }; }
        static Findings Fnd(params Incident[] l) { return new Findings { EventsRead = 100, Oldest = Ago(200), Incidents = l.OrderBy(i => i.Time).ToList() }; }
        static Incident[] Every(double from, double to, double step, uint code) { var l = new List<Incident>(); for (var d = from; d >= to - 0.001; d -= step) l.Add(Bs(d, code)); return l.ToArray(); }
        static ChangeMark Chg(string text, double ago) { return ChangeMark.New(text, Ago(ago)); }
        static ChangeVerdict J(Findings f, ChangeMark m, params ChangeMark[] others) { return new DidItHelp(f, null, null, 90, null, H0).Judge(m, new[] { m }.Concat(others).ToList()); }
        static string Say(ChangeVerdict v) { return v.Kind + ": " + v.Headline + " | " + v.Facts + " | " + v.Text + " | " + string.Join(" ", v.Notes); }

        static void HelpMath()
        {
            Ok(Math.Abs(DidItHelp.Luck(4, 20, 0, 20) - 1 / 16.0) < 1e-9, "1.6 chance: 4 crashes in 20 days, then 20 quiet days = 1/16");
            Ok(Math.Abs(DidItHelp.AtMost(1, 3, 0.5) - 0.5) < 1e-9 && DidItHelp.AtMost(3, 3, 0.5) == 1 && DidItHelp.AtMost(0, 5, 0) == 1, "1.6 chance: the binomial tail");
            Ok(Math.Abs(DidItHelp.Luck(500, 100, 0, 1) - Math.Pow(100 / 101.0, 500)) < 1e-9, "1.6 chance: hundreds of crashes don't overflow");
            Ok(Math.Abs(DidItHelp.Luck(1000, 1000, 0, 3) - Math.Exp(-3)) < 0.002, "1.6 chance: with a well-known rate it is Poisson's e^(-rate x days)");
            Ok(DidItHelp.Luck(3, 10, 0, 0) == 1, "1.6 chance: no time passed = says nothing");
            var need = DidItHelp.DaysNeeded(4, 20); Ok(Math.Abs(DidItHelp.Luck(4, 20, 0, need) - DidItHelp.Enough) < 1e-9 && double.IsInfinity(DidItHelp.DaysNeeded(0, 20)), "1.6 chance: the days needed are where luck drops to 1 in 20");
            Ok(DidItHelp.LuckWords(1 / 3.0) == "about 1 in 3 times" && DidItHelp.LuckWords(0.8) == "about 8 in 10 times" && DidItHelp.LuckWords(0.99) == "almost every time" && DidItHelp.LuckWords(0.0001) == "less than 1 in 1,000 times" && DidItHelp.LuckWords(0.0123) == "about 1 in 80 times" && DidItHelp.LuckWords(0.5) == "about 1 in 2 times", "1.6 chance: in simple words");

            DateTime t; string e; Func<string, DateTime?> p = s => ChangeWhen.Parse(s, H0, out t, out e) ? t : (DateTime?)null;
            Ok(p("") == H0 && p(null) == H0 && p("now") == H0 && p("19 Mar 2026 10:05") == new DateTime(2026, 3, 19, 10, 5, 0) && p("2026-03-19") == new DateTime(2026, 3, 19, 12, 0, 0) && p("yesterday 18:00") == new DateTime(2026, 5, 31, 18, 0, 0) && p("9:30") == new DateTime(2026, 6, 1, 9, 30, 0), "1.6 date: empty = now, 19 Mar 2026 10:05, 2026-03-19, yesterday 18:00, 9:30");
            Ok(p("31 Feb 2026") == null && p("sometime") == null && p("19 Mar 2026 25:00") == null && p("1 Jan 1900") == null, "1.6 date: nonsense is refused");
            Ok(!ChangeWhen.Parse("2 Jun 2026", H0, out t, out e) && e.Contains("future"), "1.6 date: the future is refused, and says so");
        }

        static void HelpVerdicts()
        {
            var often = Every(60, 21, 3, 0x3B);   // every 3 days until 21 days ago
            var v = J(Fnd(often), Chg("x", 20));
            Ok(v.Kind == "helped" && v.After == 0 && v.BeforeSame == 7 && v.Text.Contains("about one every 3 days") && v.Text.Contains("not proof") && v.FreeWords.StartsWith("20 days"), "1.6 verdict: every 3 days, then 20 quiet days - " + Say(v));
            v = J(Fnd(Every(43, 4, 3, 0x3B)), Chg("x", 3));
            Ok(v.Kind == "early" && v.Chance > 0.3 && v.Text.Contains("by chance about") && v.JudgeOn > H0 && v.JudgeOn < H0.AddDays(14), "1.6 verdict: 3 quiet days are too early - " + Say(v));
            // the date is honest: quiet until then = "helped", the day before the last one = not yet
            var fx = Fnd(Every(43, 4, 3, 0x3B)); var mx = Chg("x", 3); var on = v.JudgeOn.Value;
            Ok(new DidItHelp(fx, null, null, 90, null, on).Judge(mx, new List<ChangeMark> { mx }).Kind == "helped" && new DidItHelp(fx, null, null, 90, null, on.AddDays(-1.5)).Judge(mx, new List<ChangeMark> { mx }).Kind == "early", "1.6 verdict: on the date it names (and not before) it does mean something (" + Fmt.Date(on) + ")");

            // few or no crashes before
            v = J(Fnd(), Chg("x", 20)); Ok(v.Kind == "nothing" && v.Headline == "Nothing to compare with", "1.6 verdict: no crash before it - " + Say(v));
            v = J(Fnd(Bs(30, 0x3B)), Chg("x", 20)); Ok(v.Kind == "few" && v.Text.Contains("Only one crash") && v.Notes.Any(n => n.Contains("Look back")), "1.6 verdict: one crash before it - " + Say(v));
            v = J(Fnd(Bs(21.0, 0x3B), Bs(20.9, 0x3B), Bs(20.8, 0x3B), Bs(20.7, 0x3B)), Chg("x", 20)); Ok(v.Kind == "few" && v.Text.Contains("half a day"), "1.6 verdict: four crashes in one evening aren't a rate - " + Say(v));
            v = J(Fnd(Bs(70, 0x3B), Bs(30, 0x3B)), Chg("x", 20)); Ok(v.Kind == "few" && !v.JudgeOn.HasValue && v.Text.Contains("more than a year"), "1.6 verdict: two crashes before it would take over a year - " + Say(v));

            // crashes since
            v = J(Fnd(often.Concat(Every(18, 1, 3, 0x3B)).ToArray()), Chg("x", 20)); Ok(v.Kind == "still" && v.Cause == "same" && v.Headline.Contains("wasn't the whole cause"), "1.6 verdict: the same crash goes on - " + Say(v));
            v = J(Fnd(Every(80, 41, 2, 0x3B).Concat(new[] { Bs(35, 0x3B) }).ToArray()), Chg("x", 40)); Ok(v.Kind == "fewer" && v.Text.Contains("more than luck"), "1.6 verdict: one crash in 40 days instead of 20 - " + Say(v));
            v = J(Fnd(Every(80, 21, 15, 0x3B).Concat(Every(19, 1, 2, 0x3B)).ToArray()), Chg("x", 20)); Ok(v.Kind == "more", "1.6 verdict: worse than before - " + Say(v));
            v = J(Fnd(Bs(5, 0x3B)), Chg("x", 20)); Ok(v.Kind == "still" && v.Text.Contains("no crash before this change") && v.Cause == null, "1.6 verdict: crashes only since the change - " + Say(v));

            // the same cause or another one
            v = J(Fnd(often.Concat(new[] { Bs(5, 0x124) }).ToArray()), Chg("x", 20)); Ok(v.Kind == "different" && v.Text.Contains("0x3B") && v.Text.Contains("0x124") && v.Text.Contains("only about"), "1.6 cause: a hardware error after a row of 0x3B is another crash - " + Say(v));
            v = J(Fnd(Every(60, 21, 3, 0x1A).Concat(new[] { Bs(15, 0x50), Bs(12, 0x50), Bs(9, 0x50), Bs(6, 0x50), Bs(3, 0x50), Bs(1, 0x50) }).ToArray()), Chg("x", 20)); Ok(v.Cause == "unclear" && v.Kind == "still" && v.Text.Contains("isn't clear"), "1.6 cause: two 'memory was damaged' codes don't prove another cause - " + Say(v));
            Func<string, double, string, DumpAnalysis> dump = (file, ago, drv) => { var d = new DumpAnalysis { DumpFile = file, CrashTime = Ago(ago), Code = 0xD1, ModuleName = drv, StackTop = new List<string> { drv + "+0x12" } }; d.Loaded.Add(new LoadedModule { Name = drv, Image = drv + ".sys" }); return d; };
            var fd = Fnd(Every(60, 21, 3, 0xD1).Concat(new[] { Bs(5, 0xD1) }).ToArray()); var md = Chg("x", 20);
            Func<string, ChangeVerdict> withDrv = drv => new DidItHelp(fd, new List<DumpAnalysis> { dump("a.dmp", 60, "netdrv"), dump("b.dmp", 5, drv) }, null, 90, null, H0).Judge(md, new List<ChangeMark> { md });
            Ok(withDrv("netdrv").Cause == "same", "1.6 cause: the same driver on the stack again");
            Ok(dump("a", 1, "netdrv").Ok, "1.6 cause: (the made-up dump counts as analysed)");
            var twoOnly = Fnd(Bs(60, 0xD1), Bs(50, 0xD1), Bs(40, 0xD1), Bs(5, 0xD1));
            v = new DidItHelp(twoOnly, new List<DumpAnalysis> { dump("a.dmp", 60, "netdrv"), dump("a2.dmp", 50, "netdrv"), dump("a3.dmp", 40, "netdrv"), dump("b.dmp", 5, "audiodrv") }, null, 90, null, H0).Judge(md, new List<ChangeMark> { md });
            Ok(v.Kind == "different" && v.Text.Contains("another driver on the stack"), "1.6 cause: the same code but another driver is another cause - " + Say(v));

            // several changes
            var a = Chg("New driver", 20); var b = Chg("New BIOS", 15);
            v = J(Fnd(often), a, b); Ok(v.Kind == "which" && v.Headline.Contains("can't tell which") && v.Notes.Any(n => n.Contains("\"New BIOS\"")), "1.6 overlap: two changes without a crash in between - " + Say(v));
            Ok(J(Fnd(often), b, a).Kind == "which", "1.6 overlap: said for both of them");
            var mid = Fnd(often.Concat(new[] { Bs(17, 0x3B) }).ToArray());
            v = J(mid, a, b); Ok(v.Kind == "still" && v.Notes.Any(n => n.Contains("No crash since a later change, \"New BIOS\"")), "1.6 overlap: a crash between them clears it up - the first didn't do it: " + Say(v));
            v = J(mid, b, a); Ok(v.Kind == "helped" && v.Others.Count == 0, "1.6 overlap: ... the second gets the credit: " + Say(v));
            // the quiet time after a later change isn't the first one's drop
            var f3 = Fnd(Every(80, 41, 3, 0x3B)); v = J(f3, Chg("first", 60), Chg("second", 40)); Ok(v.Kind == "still", "1.6 overlap: quiet after a later change isn't counted as the first one's drop - " + Say(v));

            // undone
            Func<double, double, ChangeMark> und = (made, un) => { var m = Chg("RAM slower", made); m.Undone = ChangeMark.Stamp(Ago(un)); return m; };
            v = J(Fnd(often.Concat(new[] { Bs(3, 0x3B), Bs(1, 0x3B) }).ToArray()), und(20, 5)); Ok(v.Kind == "undone-helped" && v.Facts.Contains("2 crashes in the 5 days since you undid it") && v.Text.Contains("Worth doing again"), "1.6 undone: quiet with it, back without it - " + Say(v));
            v = J(Fnd(often.Concat(new[] { Bs(16, 0x3B) }).ToArray()), und(20, 18)); Ok(v.Kind == "undone-early", "1.6 undone: two quiet days with it say nothing - " + Say(v));
            v = J(Fnd(often), und(20, 5)); Ok(v.Kind == "undone-quiet", "1.6 undone: quiet with it and without it - " + Say(v));
            v = J(Fnd(often.Concat(new[] { Bs(10, 0x3B) }).ToArray()), und(20, 5)); Ok(v.Kind == "undone-still" && v.After == 1, "1.6 undone: it crashed while it was in place - " + Say(v));

            // records that don't reach back
            var late = Fnd(); late.Oldest = Ago(10); v = J(late, Chg("x", 20)); Ok(v.Kind == "none" && v.Headline.Contains("don't reach back") && v.BeforeWords == null, "1.6 records: the log starts after the change - " + Say(v));
            v = J(Fnd(often), Chg("x", 120)); Ok(v.Kind != "helped" && v.Kind != "early" && v.BeforeWords == null, "1.6 records: a change from before the period - " + Say(v));
            v = J(Fnd(), Chg("x", 120)); Ok(v.Kind == "none" && v.Notes.Any(n => n.Contains("Look back")), "1.6 records: ... and nothing since: can't say, with the setting to change - " + Say(v));
            v = new DidItHelp(new Findings { Error = "Couldn't read the System log" }, null, null, 90, null, H0).Judge(md, null); Ok(v.Kind == "none" && v.Headline.Contains("couldn't be read"), "1.6 records: an unreadable log isn't 'no crashes'");
            v = J(Fnd(Every(85, 41, 8, 0x3B)), Chg("x", 40)); Ok(v.JudgeOn == null || v.Notes.Any(n => n.Contains("stay in view")) || v.JudgeOn < Ago(85 - 90), "1.6 records: says when the crashes before it would drop out of view - " + Say(v));
            var od = new DidItHelp(Fnd(), Enumerable.Range(0, 5).Select(i => dump("o" + i + ".dmp", 100 + i * 5, "netdrv")).ToList(), null, 90, null, H0); v = od.Judge(md, null);
            Ok(v.Chance >= 0, "1.6 records: analysed dumps older than the event log still count as crashes before it - " + Say(v));

            // when it crashed, not when Windows came back
            var slow = new Incident { Time = Ago(19.5), LastRunning = Ago(20.5), Has6008 = true, Has41 = true }; v = J(Fnd(slow), Chg("x", 20)); Ok(v.After == 0, "1.6 time: a crash before the change that was only logged after it counts as before");

            // the PC off (Reliability Monitor's days)
            Func<Func<int, bool>, List<StabilityPoint>> days = keep => Enumerable.Range(0, 71).Where(keep).Select(d => new StabilityPoint(Ago(d), 8)).ToList();
            var f9 = Fnd(Every(60, 21, 3, 0x3B)); var all = new DidItHelp(f9, null, days(d => true), 90, null, H0).Judge(md, null);
            Ok(all.Kind == "helped" && all.OffDays == 0, "1.6 PC off: values every day = calendar days");
            v = new DidItHelp(f9, null, days(d => d < 2 || d > 19), 90, null, H0).Judge(md, null); Ok(v.Kind == "early" && v.OffDays == 18 && v.Notes.Any(n => n.Contains("probably off")), "1.6 PC off: a holiday isn't a crash-free spell - " + Say(v));
            v = new DidItHelp(f9, null, days(d => d > 19), 90, null, H0).Judge(md, null); Ok(v.OffDays == 0 && v.Kind == "helped", "1.6 PC off: data that stopped says nothing - calendar days");
            v = new DidItHelp(f9, null, days(d => d < 2 || (d > 19 && d != 30)), 90, null, H0).Judge(md, null); Ok(v.OffDays == 0, "1.6 PC off: no value on a day it crashed = that data isn't a record of PC-on days");
            Ok(new DidItHelp(null, null, null, 90, null, H0).Judge(new ChangeMark { Text = "x", Date = "rubbish" }, null).Headline.Contains("date"), "1.6 verdict: a change without a readable date");
        }

        static void HelpStore()
        {
            var dir = Path.Combine(Dir, "store"); Directory.CreateDirectory(dir); var file = Path.Combine(dir, "changes.json");
            var old = new List<ChangeMark> { new ChangeMark { Text = "EXPO off", Date = "2026-03-05T09:00:00" } };   // as 1.5 saved it
            var s = new ChangeStore(file); var l = s.Load(old);
            Ok(l.Count == 1 && l[0].Id != null && File.Exists(file) && s.Problem == null, "1.6 store: marks from 1.5's settings.json are taken over");
            var m = l[0]; m.Kind = "bios"; m.Undone = "2026-03-09T10:00:00"; Ok(s.Save(l) == null && File.Exists(file + ".bak") && !File.Exists(file + ".tmp"), "1.6 store: saved in one step, the version before kept as .bak");
            var b = new ChangeStore(file).Load(new List<ChangeMark>()); Ok(b.Count == 1 && b[0].Id == m.Id && b[0].KindName == "BIOS or RAM" && b[0].UndoneWhen == new DateTime(2026, 3, 9, 10, 0, 0) && !File.ReadAllText(file).Contains("UndoneWhen"), "1.6 store: text, date, kind and undone come back");
            l.Add(ChangeMark.New("second", H0)); s.Save(l);
            Func<int> aside = () => Directory.GetFiles(dir, "changes.damaged-*.json").Length;

            File.WriteAllText(file, "{\"Version\":1,\"Chan"); var d = new ChangeStore(file); var r = d.Load(old);
            Ok(r.Count == 1 && r[0].Text == "EXPO off" && r[0].Kind == "bios" && d.Problem.Contains("damaged") && aside() == 1 && File.ReadAllText(Path.Combine(dir, d.SetAside)) == "{\"Version\":1,\"Chan", "1.6 store: a damaged file is set aside, the copy before it is used, and it's said");
            var again = new ChangeStore(file); Ok(again.Load(null).Count == 1 && again.Problem == null && aside() == 1, "1.6 store: the next start is clean");
            File.WriteAllText(file, ""); File.WriteAllText(file + ".bak", "x"); d = new ChangeStore(file); r = d.Load(old); Ok(r.Count == 1 && d.Problem != null && aside() == 2, "1.6 store: both damaged -> the copy in settings.json");
            File.WriteAllText(file, "[1,2]"); File.Delete(file + ".bak"); d = new ChangeStore(file); r = d.Load(null); Ok(r.Count == 0 && d.Problem.Contains("no other copy") && aside() == 3, "1.6 store: nothing left -> empty, said, the damaged file kept");
            File.WriteAllText(file, "{\"Version\":1,\"Changes\":[{\"Text\":\"good\",\"Date\":\"2026-03-05T09:00:00\",\"Kind\":\"spaceship\"},{\"Text\":null}]}"); d = new ChangeStore(file); r = d.Load(null); Ok(r.Count == 1 && r[0].Kind == null && d.Problem != null && aside() == 4, "1.6 store: one bad entry -> the rest is kept, the file set aside");
            var newer = "{\"Version\":2,\"Changes\":[{\"Text\":\"good\",\"Date\":\"2026-03-05T09:00:00\"}]}"; File.WriteAllText(file, newer); d = new ChangeStore(file); r = d.Load(null); Ok(r.Count == 1 && d.Blocked && d.Save(r) != null && File.ReadAllText(file) == newer, "1.6 store: a newer version's file is never written over");
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { d = new ChangeStore(file); r = d.Load(old); Ok(r.Count == 1 && d.Blocked && d.Problem.Contains("couldn't be opened") && !d.Problem.Contains(dir) && d.Save(r) != null, "1.6 store: a locked file isn't treated as damaged, and isn't written over"); }
            Ok(File.ReadAllText(file) == newer, "1.6 store: ... it's still there afterwards");

            // through the app: add with a date, edit, undo, refuse nonsense, and a failed save changes nothing
            var real = ChangeStore.DefaultPath; foreach (var x in new[] { real, real + ".bak" }) File.Delete(x);
            var c = new Controller(new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = new Facts(), Logs = new FakeLogSource(), IsFake = true }, new DoctorSettings(), false);
            Ok(c.AddChange("Switched off the Wi-Fi card", "yesterday 18:00", "device") == null && c.S.Marks.Count == 1 && c.S.Marks[0].When == DateTime.Now.Date.AddHours(-6) && c.S.Marks[0].Kind == "device" && File.ReadAllText(real).Contains("Wi-Fi"), "1.6 log: added with a past date and a kind, saved");
            Ok(c.AddChange("x", "31 Feb 2026", null) != null && c.AddChange(" ", "", null) != null && c.S.Marks.Count == 1, "1.6 log: a bad date or no text is refused");
            var k = c.S.Marks[0]; Ok(c.EditChange(k, "Wi-Fi card off", Fmt.When(k.When), "hardware", "") == null && c.S.Marks.Count == 1 && c.S.Marks[0].Id == k.Id && c.S.Marks[0].Text == "Wi-Fi card off" && c.S.Marks[0].UndoneWhen.HasValue, "1.6 log: edited, and undone now");
            k = c.S.Marks[0]; Ok(c.EditChange(k, k.Text, Fmt.When(k.When), k.Kind, "1 Jan 2020") != null && c.EditChange(k, k.Text, "", k.Kind, null) != null && c.S.Marks[0].UndoneWhen.HasValue, "1.6 log: undone before it was made, or no date: refused");
            Ok(c.EditChange(k, k.Text, Fmt.When(k.When), k.Kind, null) == null && !c.S.Marks[0].UndoneWhen.HasValue && c.S.Marks[0].When == k.When, "1.6 log: not undone after all (the date untouched)");
            var st = c.StatusJson(); Ok(st.Contains("\"changesMarked\":1") && !st.Contains("Wi-Fi") && !c.Command("menu").Contains("Wi-Fi"), "1.6 log: status.json and the pipe get the count, never the text");
            using (new FileStream(real, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Ok(c.AddChange("can't be saved") != null && c.S.Marks.Count == 1, "1.6 log: when it can't be saved it's said, and the list stays as it was");
            var c2 = new Controller(c.Src, new DoctorSettings(), false); Ok(c2.S.Marks.Count == 1 && c2.S.Marks[0].Text == "Wi-Fi card off", "1.6 log: there after a restart");
            foreach (var x in new[] { real, real + ".bak", Path.Combine(Paths.Dir, "settings.json") }) File.Delete(x);
        }

        static void HelpPageAndReport()
        {
            var keepNow = Fmt.Now; Fmt.Now = Demo.Today;
            try
            {
                var src = new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = Demo.Facts(), Logs = Demo.Logs(Demo.Today), IsFake = true };
                var c = new Controller(src, new DoctorSettings { Changes = Demo.HelpChanges() }, true); c.St = Demo.State(true); c.St.F.Incidents = Demo.HelpCrashes(); c.St.F.Oldest = new DateTime(2025, 12, 20); c.St.Dumps.Clear(); c.Recompute(true);
                var w = new MainWindow(c); c.Win = w; w.Go("crashes"); var texts = FindAll<TextBlock>(w).Select(t => t.Text ?? "").ToList();
                Ok(texts.Contains("DID IT HELP?") && texts.Contains("Looks like it helped") && texts.Contains("Still crashing after it - this wasn't the whole cause") && texts.Contains("It still crashed while this was in place"), "1.6 page: a verdict for each logged change");
                var view = FindAll<StabilityChartView>(w).Single(); view.Measure(new Size(700, 130)); view.Arrange(new Rect(0, 0, 700, 130)); new System.Windows.Media.Imaging.RenderTargetBitmap(700, 130, 96, 96, System.Windows.Media.PixelFormats.Pbgra32).Render(view);
                Ok(view.Last.Changes.Count == 3 && texts.Contains("a change you made"), "1.6 chart: the three changes are marked");
                Func<string, TextBox> box = n => FindAll<TextBox>(w).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == n); Action<string> click = n => FindAll<Button>(w).First(x => (x.Content as string) == n).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                box("What you changed").Text = "Half typed"; w.Rebuild(); Ok(box("What you changed").Text == "Half typed", "1.6 page: a redraw keeps what you were typing");
                box("When you changed it").Text = "nonsense"; click("Mark change"); Ok(c.S.Marks.Count == 3 && FindAll<TextBlock>(w).Any(t => t.Text == ChangeWhen.Help) && box("What you changed").Text == "Half typed", "1.6 page: a wrong date is explained, nothing lost");
                box("When you changed it").Text = "1 Mar 2026"; click("Mark change"); Ok(c.S.Marks.Count == 4 && box("What you changed").Text == "" && FindAll<TextBlock>(w).Count(t => (t.Text ?? "").StartsWith("Something helped - but")) == 2, "1.6 page: logged; the two newest can't be told apart");
                w.StartEdit(c.S.Marks[3]); Ok(FindAll<Button>(w).Any(x => (x.Content as string) == "Save change"), "1.6 page: editing in place"); click("Cancel"); Ok(w.EditingChange == null && c.S.Marks.Count == 4, "1.6 page: Cancel keeps it as it was");
                w.ClosingForQuit = true; w.Close();

                var from = Demo.Today.AddDays(-90); var L = StabilityChart.Layout(null, null, new List<DateTime> { from.AddDays(45), from.AddDays(45.2), from.AddDays(-1), from.AddDays(80) }, from, Demo.Today, 600, 130);
                Ok(L.Changes.Count == 2 && L.Changes[0].Count == 2 && Math.Abs(L.Changes[0].X - (L.Left + L.Right) / 2) < 0.01 && L.Marks.Count == 0, "1.6 chart: on the time axis, close ones share a mark, older ones left out");

                var s = Demo.State(true); s.Changes = new List<ChangeMark> { ChangeMark.New(@"jordan's driver from C:\Users\jordan\Downloads on JORDAN-RIG, mail jo@example.com", new DateTime(2026, 3, 19, 10, 0, 0)), ChangeMark.New("Second thing of jordan", new DateTime(2026, 3, 20, 10, 0, 0)) };
                var rep = Report.Build(s, new List<Step>(), null, new ScrubContext { UserName = "jordan", MachineName = "JORDAN-RIG", UserProfile = @"C:\Users\jordan" });
                Ok(rep.Contains("Did it help? Still crashing after it") && rep.Contains("### Changes made (before / after)") && rep.Contains("Second thing of <user>") && rep.IndexOf("jordan", StringComparison.OrdinalIgnoreCase) < 0 && !rep.Contains("jo@example.com"), "1.6 report: the verdicts, your own words scrubbed like the rest");
            }
            finally { Fmt.Now = keepNow; }
        }
    }
}
