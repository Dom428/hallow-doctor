// Hallow Doctor 1.2 - watch mode (optional, OFF by default): a small background helper with no window and no tray icon.
//   HallowDoctor.exe --watch     started at sign-in (HKCU ...\Run "Hallow Doctor watch", only while "Watch for new crashes" is on)
// It notices a new crash event in the System log (1001 BugCheck / 41 Kernel-Power / 6008 EventLog) - those are written while Windows
// starts again, so the notice naturally comes after the next sign-in - and shows ONE quiet notification ("Your PC crashed at 14:32 -
// analyse it?"). It waits until the events of that restart have settled, gives the sign-in a moment, and never shows anything while a
// full-screen game or presentation is in front (it simply waits). Clicking it opens Hallow Doctor on the new crash, where
// "Copy and analyse the new dump" runs the usual one-UAC helper flow. The helper itself reads only; it never asks for admin.
// State: <data folder>\watch.json (the newest crash event already noticed, and the crash waiting to be looked at - times only).
// Test mode: fake events, a file instead of the Run key, no process is started.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace HallowDoctor
{
    // a crash the watcher noticed: when it happened (the last sign of life if 6008 knows it, else the restart), what it was
    public class NewCrash
    {
        public DateTime Time, EventTime; public bool BlueScreen; public uint Code; public int Count = 1;
        public string Headline(DateTime now) { return "Your PC crashed " + CrashWatch.WhenWords(Time, now) + " - analyse it?"; }
        public string Sub
        {
            get
            {
                var s = BlueScreen ? "Blue screen " + Bugchecks.Hex(Code) + " " + Bugchecks.Get(Code).Name : "No blue screen - power loss or a hard freeze";
                return s + (Count > 1 ? " · " + (Count - 1) + " more since" : "");
            }
        }
    }

    // watch.json - times as local ticks (0 = none)
    public class WatchState
    {
        public long Seen;                       // the newest crash event already noticed (0 = the watcher hasn't set its starting point)
        public long Crash, CrashEvent;          // the crash waiting to be looked at (0 = none)
        public bool BlueScreen; public uint Code; public int Count;
        public long Restart;                    // the restart (first event) of the last crash noticed - later events of it are folded in
        public long Notified;

        static string FilePath { get { return Path.Combine(Paths.Dir, "watch.json"); } }
        public static WatchState Load()
        {
            try { if (File.Exists(FilePath)) return new JavaScriptSerializer().Deserialize<WatchState>(File.ReadAllText(FilePath)) ?? new WatchState(); } catch { }
            return new WatchState();
        }
        public void Save()
        {
            if (DoctorSettings.Frozen) return;
            try
            {
                Directory.CreateDirectory(Paths.Dir);
                var tmp = FilePath + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch { }
        }
        [ScriptIgnore] public NewCrash Pending { get { return Crash == 0 ? null : new NewCrash { Time = new DateTime(Crash), EventTime = new DateTime(CrashEvent == 0 ? Crash : CrashEvent), BlueScreen = BlueScreen, Code = Code, Count = Math.Max(1, Count) }; } }
        public void Set(NewCrash c) { Crash = c.Time.Ticks; CrashEvent = c.EventTime.Ticks; BlueScreen = c.BlueScreen; Code = c.Code; Count = c.Count; Restart = c.EventTime.Ticks; }
        public void ClearPending() { Crash = CrashEvent = 0; BlueScreen = false; Code = 0; Count = 0; }
        // the starting point when watching is turned on: crashes from before that are never announced
        public static void Begin(DateTime now) { var s = Load(); if (s.Seen == 0) { s.Seen = now.Ticks; s.Save(); } }
    }

    // ---------------------------------------------------------------- where new crash events come from
    public interface IWatchSource
    {
        List<string> Since(DateTime since);        // crash events (1001 / 41 / 6008) written after this time, as XML
        void Start(Action changed);                // calls changed (on any thread) when a new one is written
        void Stop();
    }

    // the real System log: EventLogReader for "since", EventLogWatcher for live events. Read only. Never in test mode or --snap.
    public class RealWatchSource : IWatchSource
    {
        public const string Ids = "(EventID=1001 or EventID=41 or EventID=6008)";
        EventLogWatcher w;
        public RealWatchSource() { if (Paths.TestMode || Snap.On) throw new InvalidOperationException("the real event log isn't watched in test mode"); }
        public List<string> Since(DateTime since)
        {
            var r = new List<string>();
            var utc = since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
            try
            {
                var q = new EventLogQuery("System", PathType.LogName, "*[System[" + Ids + " and TimeCreated[@SystemTime>='" + utc + "']]]") { ReverseDirection = true };
                using (var rd = new EventLogReader(q))
                    for (int i = 0; i < 60; i++) using (var rec = rd.ReadEvent()) { if (rec == null) break; try { r.Add(rec.ToXml()); } catch { } }
            }
            catch { }
            return r;
        }
        public void Start(Action changed)
        {
            if (w != null) return;
            try
            {
                w = new EventLogWatcher(new EventLogQuery("System", PathType.LogName, "*[System[" + Ids + "]]"));
                w.EventRecordWritten += (s, e) => { try { if (e.EventRecord != null) e.EventRecord.Dispose(); } catch { } changed(); };
                w.Enabled = true;
            }
            catch { w = null; }
        }
        public void Stop() { try { if (w != null) { w.Enabled = false; w.Dispose(); } } catch { } w = null; }
    }

    // made-up events (tests, test mode): Add() is "Windows wrote an event"
    public class FakeWatchSource : IWatchSource
    {
        readonly List<string> docs = new List<string>(); Action changed;
        public static FakeWatchSource FromFolder(string dir) { var f = new FakeWatchSource(); foreach (var d in FakeEvents.FromFolder(dir).Docs) f.docs.Add(d); return f; }
        public void Add(string xml) { lock (docs) docs.Add(xml); var c = changed; if (c != null) c(); }
        public List<string> Since(DateTime since) { lock (docs) return docs.ToList(); }   // CrashWatch filters by time itself
        public void Start(Action c) { changed = c; }
        public void Stop() { changed = null; }
    }

    // ---------------------------------------------------------------- the decision: is there a new crash, and may we say so now?
    public class CrashWatch
    {
        public static readonly TimeSpan Settle = TimeSpan.FromSeconds(90);   // 41, 6008 and 1001 of one restart arrive within a minute or two
        public static readonly TimeSpan Calm = TimeSpan.FromSeconds(45);     // let the sign-in finish first
        public readonly IWatchSource Src;
        public Func<DateTime> Now = () => DateTime.Now;
        public Func<bool> CanShow = GameCheck.Quiet;
        public Action<NewCrash> Show;
        public DateTime Started;
        public string Waiting;   // why nothing was shown yet: "baseline", "settling", "calm", "game" (null = nothing new)

        public CrashWatch(IWatchSource src) { Src = src; Started = DateTime.Now; }

        public static bool IsCrashEvent(LogEvent e) { return EventParse.IsBugcheck1001(e) || (e.Id == 41 && e.Provider.IndexOf("Kernel-Power", StringComparison.OrdinalIgnoreCase) >= 0) || (e.Id == 6008 && e.Provider == "EventLog"); }

        public NewCrash Check()
        {
            var st = WatchState.Load(); var now = Now();
            if (st.Seen == 0) { st.Seen = now.Ticks; st.Save(); Waiting = "baseline"; return null; }
            var evs = new List<LogEvent>();
            foreach (var x in Src.Since(new DateTime(st.Seen))) evs.AddRange(EventParse.Read(x));
            evs = evs.Where(e => e.Time.Ticks > st.Seen && IsCrashEvent(e)).GroupBy(e => e.Provider + "|" + e.Id + "|" + e.Time.Ticks).Select(g => g.First()).OrderBy(e => e.Time).ToList();
            if (evs.Count == 0) { Waiting = null; return null; }

            // late events of the restart already announced (WER often writes 1001 a minute after 41): folded in, no second notice
            if (st.Restart != 0)
            {
                var restart = new DateTime(st.Restart);
                var late = evs.Where(e => e.Time >= restart && (e.Time - restart).TotalMinutes <= 20).ToList();
                if (late.Count > 0)
                {
                    var inc = EventParse.Group(late).FirstOrDefault();
                    if (inc != null && inc.BlueScreen && st.Crash != 0 && Math.Abs(st.CrashEvent - st.Restart) < TimeSpan.TicksPerMinute * 20) { st.BlueScreen = true; st.Code = inc.Code; }
                    st.Seen = late.Max(e => e.Time).Ticks; st.Save();
                    evs = evs.Except(late).ToList();
                    if (evs.Count == 0) { Waiting = null; return null; }
                }
            }

            var incs = EventParse.Group(evs); var last = incs.Last(); var newest = evs.Max(e => e.Time);
            if (now - newest < Settle && !last.Has1001) { Waiting = "settling"; return null; }
            if (now - Started < Calm) { Waiting = "calm"; return null; }
            if (!SafeCanShow()) { Waiting = "game"; return null; }
            var nc = new NewCrash { Time = last.LastRunning ?? last.Time, EventTime = last.Time, BlueScreen = last.BlueScreen, Code = last.Code, Count = incs.Count };
            if (st.Crash != 0) nc.Count += Math.Max(1, st.Count);   // an earlier one is still waiting to be looked at
            st.Seen = newest.Ticks; st.Set(nc); st.Notified = now.Ticks; st.Save();
            Waiting = null;
            if (Show != null) Show(nc);
            return nc;
        }
        bool SafeCanShow() { try { return CanShow == null || CanShow(); } catch { return false; } }

        // "at 14:32" / "yesterday at 14:32" / "on 21 Mar at 14:32"
        public static string WhenWords(DateTime t, DateTime now)
        {
            var hm = t.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            if (t.Date == now.Date) return "at " + hm;
            if (t.Date == now.Date.AddDays(-1)) return "yesterday at " + hm;
            return "on " + t.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture) + " at " + hm;
        }
    }

    // ---------------------------------------------------------------- "never during a full-screen game"
    public static class GameCheck
    {
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }

        // Windows' own answer: 2 busy (a full-screen app), 3 Direct3D full screen, 4 presentation mode. Tests replace it.
        public static Func<int> State = () => { try { int st; return SHQueryUserNotificationState(out st) == 0 ? st : 0; } catch { return 0; } };
        public static Func<bool> Fullscreen = ForegroundFillsMonitor;
        public static bool Quiet() { var s = State(); if (s == 2 || s == 3 || s == 4) return false; return !Fullscreen(); }

        // borderless "full-screen windowed" games: the window in front covers its whole monitor (the desktop and taskbar don't count)
        public static bool ForegroundFillsMonitor()
        {
            try
            {
                var h = GetForegroundWindow(); if (h == IntPtr.Zero) return false;
                var cls = new StringBuilder(64); GetClassName(h, cls, 64); var c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;
                RECT r; if (!GetWindowRect(h, out r)) return false;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return false;
                return r.L <= mi.rcMonitor.L && r.T <= mi.rcMonitor.T && r.R >= mi.rcMonitor.R && r.B >= mi.rcMonitor.B;
            }
            catch { return false; }
        }
    }

    // ---------------------------------------------------------------- start at sign-in (HKCU Run - per user, no admin). Test mode: a file.
    public static class AutoStart
    {
        public const string RunName = "Hallow Doctor watch";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static string RunFile { get { return Path.Combine(Paths.Dir, "run-watch.txt"); } }
        public static string Command(string exe) { return "\"" + exe + "\" --watch"; }
        public static bool IsOn()
        {
            if (Snap.On) return false;
            if (Paths.TestMode) return File.Exists(RunFile);
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; } catch { return false; }
        }
        public static void Set(bool on)
        {
            if (Snap.On) return;
            if (Paths.TestMode)
            {
                try { if (on) { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(RunFile, Command("HallowDoctor.exe")); } else if (File.Exists(RunFile)) File.Delete(RunFile); } catch { }
                return;
            }
            try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) { if (on) k.SetValue(RunName, Command(Program.ExePath)); else k.DeleteValue(RunName, false); } } catch { }
        }
    }

    // ---------------------------------------------------------------- the background process
    public static class WatchHost
    {
        public static int Run()
        {
            if (Snap.On) return 2;
            var s = DoctorSettings.Load();
            if (!s.WatchCrashes) return 0;   // turned off: the Run entry is gone too, this is just a stale start
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created; var mutex = new Mutex(true, @"Local\HallowDoctor.Watch" + leaf, out created);
            if (!created) return 0;
            Accent.Hex = Accent.Pick(s.UseHallowAccent); Look.IsLight = Look.Resolve(s.Look, Accent.FilePath);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Program.LoadTheme(app);
            app.DispatcherUnhandledException += (o, e) => { Crash.Write(e.Exception, "watch"); e.Handled = true; Environment.Exit(1); };
            IWatchSource src = Paths.TestMode ? (IWatchSource)FakeWatchSource.FromFolder(Paths.FakeEvents) : new RealWatchSource();
            var watch = new CrashWatch(src); CrashToast toast = null;
            watch.Show = nc => { toast = new CrashToast(nc, DateTime.Now, OpenDoctor); toast.Show(); };
            Action check = () => { try { if (toast == null || !toast.IsVisible) watch.Check(); } catch (Exception e) { Crash.Write(e, "watch check"); } };
            src.Start(() => app.Dispatcher.BeginInvoke(new Action(() => { var once = new DispatcherTimer { Interval = CrashWatch.Settle + TimeSpan.FromSeconds(5) }; once.Tick += (o, e) => { once.Stop(); check(); }; once.Start(); check(); })));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            timer.Tick += (o, e) =>
            {
                var now = DoctorSettings.Load();
                if (!now.WatchCrashes) { timer.Stop(); src.Stop(); app.Shutdown(); return; }
                var light = Look.Resolve(now.Look, Accent.FilePath); var acc = Accent.Pick(now.UseHallowAccent);
                if (light != Look.IsLight || acc != Accent.Hex) { Look.IsLight = light; Accent.Hex = acc; Program.LoadTheme(app); }
                check();
            };
            timer.Start();
            app.Dispatcher.BeginInvoke(check);
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        // brings the Doctor window up on the new crash (or starts it). Never starts anything in test mode.
        static void OpenDoctor()
        {
            var r = Family.Send("Doctor", "open new", 5000);
            if (r != null && r.StartsWith("ok")) return;
            if (Paths.TestMode) return;
            try { Process.Start(new ProcessStartInfo(Program.ExePath, "new") { UseShellExecute = true }); } catch { }
        }
    }

    // ---------------------------------------------------------------- the one quiet notification (bottom right, never takes focus)
    public class CrashToast : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        public const double W = 360;

        public CrashToast(NewCrash nc, DateTime now, Action open)
        {
            Title = "Hallow Doctor"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Width = W; SizeToContent = SizeToContent.Height;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5; Foreground = Ui.Res("Text");
            Content = Body(nc, now, () => { Close(); if (open != null) open(); }, Close);
            SourceInitialized += (s, e) => { var h = new WindowInteropHelper(this).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80); };   // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            Loaded += (s, e) => { var wa = SystemParameters.WorkArea; Left = wa.Right - ActualWidth - 16; Top = wa.Bottom - ActualHeight - 16; };
            var life = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) }; life.Tick += (s, e) => { life.Stop(); Close(); }; life.Start();   // it stays waiting in the app
        }

        // the card itself (also drawn by --snap)
        public static Border Body(NewCrash nc, DateTime now, Action open, Action dismiss)
        {
            var sp = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var x = Ui.IconBtn("x", "Not now", dismiss); x.Padding = new Thickness(6); x.Margin = new Thickness(0, -6, -8, 0); DockPanel.SetDock(x, Dock.Right); top.Children.Add(x);
            top.Children.Add(new Image { Source = Program.AppIcon(), Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            top.Children.Add(new TextBlock { Text = "HALLOW DOCTOR", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(top);
            sp.Children.Add(new TextBlock { Text = nc.Headline(now), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = nc.Sub, FontSize = 11.5, Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var go = new Button { Content = "Analyse", Style = Ui.St("Accent"), Padding = new Thickness(14, 6, 14, 6), ToolTip = "Opens Hallow Doctor on this crash" };
            go.Click += (s, e) => { if (open != null) open(); };
            row.Children.Add(go);
            var later = Ui.Ghost("Not now", "It waits in Hallow Doctor until you look", dismiss); later.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(later);
            sp.Children.Add(row);
            var b = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 14, 18, 16), Child = sp, Cursor = Cursors.Hand };
            b.MouseLeftButtonUp += (s, e) => { if (e.OriginalSource is TextBlock || e.OriginalSource == b) { if (open != null) open(); } };
            return b;
        }
    }
}
