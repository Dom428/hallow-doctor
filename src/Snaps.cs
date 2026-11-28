// Hallow Doctor - "--snap <folder>": every page drawn to PNGs in dark and light, at 1200 and 880 px wide, from the made-up PC in
// Demo.cs (no event log, WMI, disk or dump of this PC is read; nothing is saved; no pipe; no cdb run).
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
                    Shot(dir, "dumps-detail-" + tag, wide, 0, w => { w.SelectedDump = Demo.LastDump; w.Go("dumps"); }, true);
                    Shot(dir, "dumps-nocdb-" + tag, wide, h, w => w.Go("dumps"), false, c => { c.St.CdbPath = null; c.St.Dumps.Clear(); c.St.P = PatternFinder.Find(c.St.Dumps, c.St.F, c.Src.Facts); c.Recompute(false); });
                    Shot(dir, "patterns-" + tag, wide, h, w => w.Go("patterns"), true);
                    Shot(dir, "patterns-full-" + tag, wide, 0, w => w.Go("patterns"), true);
                    Shot(dir, "health-" + tag, wide, 0, w => w.Go("health"), true);
                    Shot(dir, "steps-" + tag, wide, 0, w => { w.OpenSteps.Add("verifier"); w.Go("steps"); }, true);
                    Shot(dir, "report-" + tag, wide, h, w => w.Go("report"), true);
                    Shot(dir, "settings-" + tag, wide, h, w => w.Go("settings"), true);
                }
            }
        }
        static void Shot(string dir, string name, double wide, double h, Action<MainWindow> setup, bool analysed) { Shot(dir, name, wide, h, setup, analysed, null); }
        static void Shot(string dir, string name, double wide, double h, Action<MainWindow> setup, bool analysed, Action<Controller> tweak)
        {
            var src = new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = Demo.Facts(), IsFake = true };
            var c = new Controller(src, new DoctorSettings { ShowAppCrashes = true }, true);
            c.St = Demo.State(analysed); c.LastRead = Demo.Today; c.Recompute(false);
            if (tweak != null) tweak(c);
            var w = new MainWindow(c); c.Win = w; setup(w);
            Snap.Save(w, Path.Combine(dir, name + ".png"), wide, h);
            w.ClosingForQuit = true; w.Close();
        }
    }
}
