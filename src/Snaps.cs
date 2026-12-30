// Hallow Doctor - "--snap <folder>": every page drawn to PNGs in dark and light, at 1200 and 880 px wide, from the made-up PC in
// Demo.cs (no event log, WMI, disk or dump of this PC is read; nothing is saved; no pipe; no cdb run). v1.2 adds the new-crash card
// (before and after its dump is analysed) and the watcher's notification (360 px, and 300 px for narrow). v1.4 adds the Event log tab
// (made-up events from Demo.Logs - no log of this PC is read). 1.5 adds the stability chart (also 30 days, and "no data") and the report
// with the driver-list appendix (third-party / all - made-up driver rows from Demo.DriverRows).
using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace HallowDoctor
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            Fmt.Now = Demo.Today;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                foreach (var wide in new[] { 1200, 880 })
                {
                    double h = wide == 1200 ? 800 : 700; var tag = look + "-" + wide;
                    Shot(dir, "crashes-" + tag, wide, h, w => w.Go("crashes"), true);
                    Shot(dir, "crashes-full-" + tag, wide, 0, w => w.Go("crashes"), true);
                    Shot(dir, "new-crash-" + tag, wide, h, w => w.Go("new"), true, c => { c.Fresh = Demo.Fresh(); c.St.DumpFiles.Remove(Demo.LastDump); c.St.Dumps.RemoveAll(d => d.DumpFile == Demo.LastDump); c.Recompute(true); });
                    Shot(dir, "new-crash-analysed-" + tag, wide, 0, w => w.Go("new"), true, c => c.Fresh = Demo.Fresh());
                    Shot(dir, "dumps-detail-" + tag, wide, 0, w => { w.SelectedDump = Demo.LastDump; w.Go("dumps"); }, true);
                    Shot(dir, "dumps-nocdb-" + tag, wide, h, w => w.Go("dumps"), false, c => { c.St.CdbPath = null; c.St.Dumps.Clear(); c.St.P = PatternFinder.Find(c.St.Dumps, c.St.F, c.Src.Facts); c.Recompute(false); });
                    Shot(dir, "patterns-" + tag, wide, h, w => w.Go("patterns"), true);
                    Shot(dir, "patterns-full-" + tag, wide, 0, w => w.Go("patterns"), true);
                    Shot(dir, "health-" + tag, wide, 0, w => w.Go("health"), true);
                    Shot(dir, "steps-" + tag, wide, 0, w => { w.OpenSteps.Add("verifier"); w.Go("steps"); }, true);
                    Shot(dir, "report-" + tag, wide, h, w => w.Go("report"), true);
                    Shot(dir, "settings-" + tag, wide, h, w => w.Go("settings"), true);
                    Shot(dir, "settings-full-" + tag, wide, 0, w => w.Go("settings"), true);   // 1.2.1: down to Settings > About ("What powers Hallow Doctor")
                    // v1.3: more from cdb (a fifth crash with the faulting thread's stack), the memory-dump offer, WHEA details + SATA SMART,
                    // driver age (Patterns), the anti-cheat / old-driver steps
                    Shot(dir, "dumps-more-" + tag, wide, 0, w => { w.SelectedDump = Demo.ThreadDumpFile; w.Go("dumps"); }, true, c => { c.St.Dumps.Add(Demo.ThreadDump()); c.St.DumpFiles.Add(Demo.ThreadDumpFile); c.Recompute(true); });
                    Shot(dir, "dumps-memory-" + tag, wide, h, w => w.Go("dumps"), false, c => { c.St.DumpFiles.Clear(); c.St.Dumps.Clear(); c.St.MemDump = Demo.MemDump(); c.Recompute(true); });
                    Shot(dir, "health-new-" + tag, wide, 0, w => w.Go("health"), true, c => { c.St.F.Whea.AddRange(Demo.Whea()); c.St.Smart = Demo.Smart(); c.Recompute(true); });
                    Shot(dir, "patterns-age-" + tag, wide, 0, w => w.Go("patterns"), true, c => { c.St.Dumps.Add(Demo.ThreadDump()); c.St.DumpFiles.Add(Demo.ThreadDumpFile); c.St.F.Whea.AddRange(Demo.Whea()); c.Recompute(true); });
                    Shot(dir, "steps-new-" + tag, wide, 0, w => w.Go("steps"), false, c => { c.St.DumpFiles.Clear(); c.St.Dumps.Clear(); c.St.MemDump = Demo.MemDump(); c.St.F.Whea.AddRange(Demo.Whea()); c.St.Smart = Demo.Smart(); c.Recompute(true); });
                    // v1.4: the Event log tab ("What Windows noticed") from made-up events: important only, a line opened, everything, a search
                    Shot(dir, "events-" + tag, wide, h, w => w.Go("events"), true, c => c.LoadNoticedNow());
                    Shot(dir, "events-full-" + tag, wide, 0, w => w.Go("events"), true, c => c.LoadNoticedNow());
                    Shot(dir, "events-open-" + tag, wide, 0, w => { w.EvOpen = Controller.Current.Ev.Groups.First(g => g.Id == 2100).Key; w.Go("events"); }, true, c => c.LoadNoticedNow());
                    Shot(dir, "events-service-" + tag, wide, 0, w => { w.EvOpen = Controller.Current.Ev.Groups.First(g => g.Id == 7000).Key; w.Go("events"); }, true, c => c.LoadNoticedNow());
                    Shot(dir, "events-everything-" + tag, wide, 0, w => w.Go("events"), true, c => { c.S.NoticedEverything = true; c.S.NoticedDays = 30; c.LoadNoticedNow(); });
                    Shot(dir, "events-search-" + tag, wide, h, w => { w.EvSearch = "photoeditor"; w.Go("events"); }, true, c => c.LoadNoticedNow());
                    Shot(dir, "events-empty-" + tag, wide, h, w => w.Go("events"), true, c => { c.Src.Logs = new FakeLogSource(); c.LoadNoticedNow(); });
                    // 1.5: Reliability Monitor history next to the timeline (and when Windows has no data), the report's driver-list appendix
                    Shot(dir, "message-" + tag, wide, h, w => w.Go("health"), true, c => c.Message = "Report saved.");   // 1.7: the message line on top
                    Shot(dir, "crashes-nostability-" + tag, wide, h, w => w.Go("crashes"), true, c => { c.St.H.StabilityHistory.Clear(); c.St.H.Stability = null; });
                    Shot(dir, "crashes-30days-" + tag, wide, h, w => w.Go("crashes"), true, c => { c.S.DaysBack = 30; c.Recompute(false); });
                    Shot(dir, "report-drivers-" + tag, wide, h, w => w.Go("report"), true, c => { c.S.ReportDriverList = true; c.Recompute(false); c.ReadDrivers(); });
                    Shot(dir, "report-drivers-full-" + tag, wide, 0, w => w.Go("report"), true, c => { c.S.ReportDriverList = true; c.Recompute(false); c.ReadDrivers(); });
                    Shot(dir, "report-alldrivers-full-" + tag, wide, 0, w => w.Go("report"), true, c => { c.S.ReportDriverList = true; c.S.ReportAllDrivers = true; c.Recompute(false); c.ReadDrivers(); });
                    // 1.6: "Did it help?" - a longer history with four verdicts, two changes with no crash in between, a change being edited, nothing logged yet
                    Action<Controller> hist = c => { c.St.F.Incidents = Demo.HelpCrashes(); c.St.F.Oldest = new DateTime(2025, 12, 20); c.St.Dumps.Clear(); c.St.DumpFiles.Clear(); c.S.Changes = Demo.HelpChanges(); c.Recompute(true); };
                    Shot(dir, "didithelp-" + tag, wide, 0, w => w.Go("crashes"), true, hist);
                    Shot(dir, "didithelp-which-" + tag, wide, h, w => w.Go("crashes"), true, c => { hist(c); c.AddChange("Updated the BIOS", "1 Mar 2026 20:00", "bios"); });
                    Shot(dir, "didithelp-edit-" + tag, wide, h + 200, w => { w.StartEdit(w.LoggedChanges.Last()); w.EditingChange.Undone = true; w.EditingChange.UndoneWhen = "31 Feb"; w.EditingChange.Error = ChangeWhen.Help; w.Go("crashes"); }, true, hist);
                    Shot(dir, "didithelp-empty-" + tag, wide, h, w => w.Go("crashes"), true, c => { c.S.Changes = new System.Collections.Generic.List<ChangeMark>(); c.Recompute(false); });
                    Shot(dir, "didithelp-report-" + tag, wide, 0, w => w.Go("report"), true, hist);
                }
                foreach (var wide in new[] { (int)CrashToast.W, 300 }) Toast(dir, "toast-" + look + "-" + wide, wide);
                // v1.3.1: Hallow Doctor's own dialog (no more Windows message boxes) over the page, normal and narrow, and on its own
                foreach (var wide in new[] { 1200, 880 })
                {
                    double h = wide == 1200 ? 800 : 700; var tag = look + "-" + wide;
                    Dialog(dir, "dialog-close-busy-" + tag, wide, h, w => HallowDialog.Confirm(w, "Close while dumps are being copied or analysed?", "Analysis stops; what's done is kept.", "Close anyway", "Keep running", true));
                    Dialog(dir, "dialog-remove-mark-" + tag, wide, h, w => HallowDialog.Confirm(w, "Remove the mark \"Turned EXPO off\" (" + Fmt.Date(Demo.Today.AddDays(-9)) + ")?", "Only this note is removed - nothing on the PC changes.", "Remove mark", "Keep it", true));
                    Dialog(dir, "dialog-memory-dump-" + tag, wide, h, w => HallowDialog.Confirm(w, "Copy Windows' memory dump to Hallow Doctor's folder?", Controller.MemoryDumpText(Demo.MemDump()), "Copy the dump", "Cancel", false));
                    Dialog(dir, "dialog-busy-note-" + tag, wide, h, w => HallowDialog.Info(w, "Update when the dumps are done", "Dumps are being copied or analysed - update when that's done."));
                }
                {
                    var pw = new Window(); Ui.Prepare(pw);
                    var card = (System.Windows.Controls.Border)HallowDialog.Preview(pw, "Install Hallow Doctor v1.4 now?", "It downloads from Hallow's release page, checks the file, and reopens by itself.", false, "Install update", "Not now");
                    card.Margin = new Thickness(0); card.BorderBrush = (System.Windows.Media.Brush)pw.FindResource("Line"); card.BorderThickness = new Thickness(1);
                    pw.Background = System.Windows.Media.Brushes.Transparent; pw.Content = card;
                    Snap.Save(pw, Path.Combine(dir, "dialog-window-" + look + ".png"), 440, 0); pw.Close();
                }
            }
        }
        static void Shot(string dir, string name, double wide, double h, Action<MainWindow> setup, bool analysed) { Shot(dir, name, wide, h, setup, analysed, null); }
        static void Shot(string dir, string name, double wide, double h, Action<MainWindow> setup, bool analysed, Action<Controller> tweak)
        {
            var src = new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = Demo.Facts(), Logs = Demo.Logs(Demo.Today), IsFake = true };
            var c = new Controller(src, new DoctorSettings { ShowAppCrashes = true, Changes = Demo.Changes() }, true);
            c.St = Demo.State(analysed); c.LastRead = Demo.Today; c.Recompute(false);
            if (tweak != null) tweak(c);
            var w = new MainWindow(c); c.Win = w; setup(w);
            Snap.Save(w, Path.Combine(dir, name + ".png"), wide, h);
            w.ClosingForQuit = true; w.Close();
        }
        // v1.3.1: a dialog as it shows over the Crashes page - it really waits; the snapshot is taken from inside, then it answers its safe choice
        static void Dialog(string dir, string name, double wide, double h, Action<MainWindow> ask)
        {
            var src = new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = Demo.Facts(), Logs = Demo.Logs(Demo.Today), IsFake = true };
            var c = new Controller(src, new DoctorSettings { ShowAppCrashes = true, Changes = Demo.Changes() }, true);
            c.St = Demo.State(true); c.LastRead = Demo.Today; c.Recompute(false);
            var w = new MainWindow(c); c.Win = w; w.Go("crashes");
            var keep = HallowDialog.Offscreen; HallowDialog.Offscreen = true;
            HallowDialog.Shown = d => { Snap.Save(w, Path.Combine(dir, name + ".png"), wide, h); d.Cancel(); };
            try { ask(w); } finally { HallowDialog.Shown = null; HallowDialog.Offscreen = keep; }
            w.ClosingForQuit = true; w.Close();
        }
        // the notification on the page background, with a margin around it
        static void Toast(string dir, string name, double wide)
        {
            var w = new Window(); Ui.Prepare(w);
            w.Content = new System.Windows.Controls.Border { Padding = new Thickness(16), Child = CrashToast.Body(Demo.Fresh(), Demo.Today, null, null) };
            Snap.Save(w, Path.Combine(dir, name + ".png"), wide + 32, 0);
            w.Close();
        }
    }
}
