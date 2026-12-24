// Hallow Doctor - a crash and PC-health checkup in plain words. Part of the Hallow family: a normal window (no tray icon), the family
// pipe "HallowFamily.Doctor.<user>" (counts only), status.json, theme.json light / dark + accent, crash reports that stay on this PC
// (paths scrubbed), updates from GitHub that ask first, --snap for developer screenshots.
//   HallowDoctor.exe                          the window (a second start brings the first one up)
//   HallowDoctor.exe --cmd <line>             a family-pipe command (ping / status / open / menu / invoke / quit)
//   HallowDoctor.exe --helper <plan> <sha>    the elevated dump-copy helper (started by the app itself, with Windows' admin prompt)
//   HallowDoctor.exe --watch                  the background crash watcher (v1.2; only while "Watch for new crashes" is on - no window)
//   HallowDoctor.exe new                      the window, on the crash the watcher noticed
//   HallowDoctor.exe --snap <folder>          PNGs of every page, dark and light, from a made-up PC (v1.4: the Event log tab too; 1.5: the stability chart, the driver list)
//   HallowDoctor.exe --probe                  read-only counts from this PC's event log and WMI (developer check; changes nothing)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("Hallow Doctor")]
[assembly: AssemblyProduct("Hallow Doctor")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("A crash and PC-health checkup in plain words")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

namespace HallowDoctor
{
    public static class Program
    {
        public const string Version = "1.6";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            int hi = Array.IndexOf(args, "--helper");
            if (hi >= 0) { if (hi + 2 >= args.Length) return 2; return DumpCopy.HelperMain(args[hi + 1], args[hi + 2]); }
            if (args.Contains("--probe")) return Probe.Run();
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; DoctorSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]); return 0;
            }
            if (args.Contains("--watch")) return WatchHost.Run();
            var startS = DoctorSettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowDoctor" + leaf, out created);
            if (!created)
            {
                var page = args.FirstOrDefault(a => !a.StartsWith("--"));
                for (int i = 0; i < 12; i++) { var r = Family.Send("Doctor", "open" + (page != null ? " " + page : ""), 5000); if (r != null) return r.StartsWith("ok") ? 0 : 1; Thread.Sleep(250); }
                return 2;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            var c = new Controller(Paths.TestMode ? Sources.TestMode() : Sources.Real(), startS, false);
            c.Start(args.FirstOrDefault(a => !a.StartsWith("--")));
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowDoctor.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowDoctor\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                var fill = (Color)ColorConverter.ConvertFromString(Accent.FillHex); var line = (Color)ColorConverter.ConvertFromString(Accent.TextHex);
                d["SelBg"] = Frozen(Color.FromArgb((byte)(Look.IsLight ? 0x38 : 0x40), fill.R, fill.G, fill.B));
                d["SelLine"] = Frozen(Color.FromArgb(0xB0, line.R, line.G, line.B));
                d["HoverBg"] = Frozen(Look.IsLight ? Color.FromArgb(0x0E, 0, 0, 0) : Color.FromArgb(0x10, 255, 255, 255));
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowDoctor.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
        public static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }
    }

    public static class Native
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    }

    // where the facts come from: the real PC (read only), or made-up ones (test mode, --snap)
    public class Sources
    {
        public IEventSource Events; public IHealthSource Health; public IFileFacts Facts; public bool IsFake;
        public ILogSource Logs;   // v1.4: the Event log tab (errors and warnings of System, Application and a few more logs)
        public static Sources Real() { return new Sources { Events = new RealEvents(), Health = new RealHealth(), Facts = new RealFileFacts(), Logs = new RealLogSource() }; }
        public static Sources TestMode() { return new Sources { Events = FakeEvents.FromFolder(Paths.FakeEvents), Health = Demo.Health(), Facts = Demo.Facts(), Logs = Demo.Logs(DateTime.Now), IsFake = true }; }
    }

    public class Controller
    {
        public static Controller Current;
        public readonly DoctorSettings S; public Sources Src; public readonly bool SnapMode;
        public State St = new State(); public List<Step> Steps = new List<Step>();
        public bool Loading, Copying, Analysing; public string Progress; public DateTime? LastRead;
        public MainWindow Win; public IHelperLauncher Launcher; public string HelperExe = Program.ExePath;
        public event Action Changed;
        public string Message;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        DispatcherTimer statusSoon; string lastStatus; bool exiting; volatile bool stopAnalyse;
        public Action ShutdownApp; public bool Exiting { get { return exiting; } }   // 1.4.1: tests (closing the window without ending the test run)

        public Controller(Sources src, DoctorSettings s, bool snap)
        {
            Current = this; Src = src; S = s ?? new DoctorSettings(); SnapMode = snap;
            Launcher = Paths.TestMode || snap ? (IHelperLauncher)new TestLauncher() : new ElevatedLauncher();
            St.SymbolDownload = S.SymbolDownload; St.DaysBack = S.DaysBack;
            if (!snap) { ChangeLog = new ChangeStore(ChangeStore.DefaultPath); S.Changes = ChangeLog.Load(S.Marks); if (ChangeLog.Problem != null) Message = ChangeLog.Problem; }   // 1.6
        }
        public bool Busy { get { return Copying || Analysing; } }
        public void Start(string page)
        {
            Family.Serve("Doctor", Command);
            Fresh = WatchState.Load().Pending;
            Win = new MainWindow(this); if (page != null) Win.Page = Win.KnownPage(page) && page != "new" ? page : "crashes";
            Win.Show();
            if (Win.Page == "events") ReadNoticed();   // v1.4: started on the Event log tab
            StartLiveWatch();
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            ShowCrashNotice();
            Refresh();
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
        }
        void Fire() { var h = Changed; if (h != null) h(); WriteStatus(false); }
        public void Say(string msg) { Message = msg; Fire(); }

        // ================================================================ reading (read only)
        public void Refresh()
        {
            if (Ev.Read) ReadNoticed();   // v1.4: the Event log tab - only what's new since the last read
            if (Loading) return;
            Loading = true; Fire();
            new Thread(() =>
            {
                Findings f = null; HealthReport h = null; string err = null;
                try
                {
                    string e1; var docs = Src.Events.Read(S.DaysBack, S.ShowAppCrashes, out e1);
                    f = EventParse.Collect(docs); f.Error = e1;
                }
                catch (Exception e) { err = "Couldn't read the event log: " + Crash.NoPaths(e.Message); }
                try { h = HealthParse.Read(Src.Health); } catch (Exception e) { err = (err == null ? "" : err + " ") + "Health checks failed: " + Crash.NoPaths(e.Message); }
                var dumps = LoadDumps();
                var mem = Src.IsFake && !Paths.TestMode ? null : MemDumpInfo.Probe(Paths.MemoryDump, dumps.Item1);   // v1.3: size and date only (no admin needed)
                var smart = SmartParse.Load();
                DriverListResult drv = null; if (S.ReportDriverList) { try { drv = DriverList.Read(Src.Health, SnapMode ? Fmt.Now : DateTime.Now); } catch { } }   // 1.5: only when the appendix is on
                PatternResult p = null; try { p = PatternFinder.Find(dumps.Item2, f ?? new Findings(), Src.Facts); } catch (Exception e) { err = "Pattern finder: " + Crash.NoPaths(e.Message); }
                var cdb = Cdb.Find(S.CdbPath);
                ui.BeginInvoke(new Action(() =>
                {
                    Loading = false; LastRead = DateTime.Now;
                    if (f != null) St.F = f; if (h != null) St.H = h;
                    St.DumpFiles = dumps.Item1; St.Dumps = dumps.Item2; if (p != null) St.P = p; St.CdbPath = cdb; St.MemDump = mem; if (smart != null) St.Smart = smart; if (drv != null) St.Drivers = drv;
                    if (err != null) Message = err; else if (f != null && f.Error != null) Message = f.Error;
                    if (!SnapMode) Fresh = WatchState.Load().Pending;
                    Recompute(false);
                    Fire();
                }));
            }) { IsBackground = true, Name = "read" }.Start();
        }
        // copied dumps + their cached cdb output
        public static Tuple<List<string>, List<DumpAnalysis>> LoadDumps()
        {
            var names = new List<string>(); var list = new List<DumpAnalysis>();
            try
            {
                if (Directory.Exists(Paths.Dumps))
                    foreach (var f in new DirectoryInfo(Paths.Dumps).GetFiles("*.dmp").OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        names.Add(f.Name);
                        var cache = Cdb.CacheFile(f.Name);
                        if (File.Exists(cache))
                        {
                            try
                            {
                                var a = CdbParse.Parse(File.ReadAllText(cache), f.Name);
                                var more = Cdb.MoreFile(f.Name); if (File.Exists(more)) { a.MoreRead = true; try { a.More = CdbMore.Parse(File.ReadAllText(more)); } catch { } }   // v1.3
                                list.Add(a);
                            }
                            catch { }
                        }
                    }
            }
            catch { }
            return Tuple.Create(names, list);
        }
        public void Recompute(bool patterns)
        {
            St.SymbolDownload = S.SymbolDownload; St.DaysBack = S.DaysBack; St.Changes = S.Marks.ToList();
            St.IncludeDrivers = S.ReportDriverList; St.AllDrivers = S.ReportAllDrivers;
            St.UninstallInstalled = !SnapMode && File.Exists(Paths.UninstallExe) || SnapMode;
            if (patterns) St.P = PatternFinder.Find(St.Dumps, St.F, Src.Facts);
            Steps = NextSteps.Build(St);
        }

        // ================================================================ copying dumps (the one admin action) and analysing them
        public void CopyDumps()
        {
            if (Busy || SnapMode) return;
            Copying = true; Progress = "Waiting for the admin prompt..."; Fire();
            new Thread(() =>
            {
                DumpCopier.Result r;
                try { r = DumpCopier.Run(Launcher, HelperExe, Src.Health.IsAdmin); } catch (Exception e) { r = new DumpCopier.Result { Problem = Crash.NoPaths(e.Message) }; }
                var d = LoadDumps();
                ui.BeginInvoke(new Action(() =>
                {
                    Copying = false; Progress = null;
                    St.DumpFiles = d.Item1; St.Dumps = d.Item2;
                    if (Paths.TestMode || !Src.IsFake) St.MemDump = MemDumpInfo.Probe(Paths.MemoryDump, d.Item1);
                    Message = r.Problem ?? (r.Copied + r.Skipped == 0 ? "No crash dumps in C:\\Windows\\Minidump. " + (St.MemDump != null && !St.MemDump.Copied ? "But Windows kept a memory dump (MEMORY.DMP, " + Fmt.Size(St.MemDump.Size) + ") - the Dumps page can copy it." : "(Windows may be set not to keep them: System > About > Advanced system settings > Startup and Recovery > Small memory dump.)") :
                        "Copied " + Fmt.Count(r.Copied, "new dump") + (r.Skipped > 0 ? " (" + r.Skipped + " already here)" : "") + (r.Refused > 0 ? ", skipped " + r.Refused + " with unexpected names" : "") + ".");
                    Recompute(true); Fire();
                    if (r.Problem == null && St.CdbPath != null && St.Unanalysed > 0) AnalyseAll();
                }));
            }) { IsBackground = true, Name = "copy dumps" }.Start();
        }
        // v1.3: the memory dump (C:\Windows\MEMORY.DMP) - only offered when there are no small dumps; asks first, with its size and why
        // it must stay on this PC, then the same one-UAC helper (task "copy-memory-dump")
        public static string MemoryDumpText(MemDumpInfo m)
        {
            return "C:\\Windows\\MEMORY.DMP - " + Fmt.Size(m.Size) + ", written " + Fmt.When(m.Written) + ".\n\n" +
                "- It's large: copying needs " + Fmt.Size(m.Size) + " of free space (plus 1 GB to spare) and can take several minutes.\n- " + MemDumpInfo.Warning + "\n\nWindows asks for admin once. Nothing else is changed; the original stays where it is.";
        }
        public void CopyMemoryDump(Window owner)
        {
            var m = St.MemDump; if (Busy || SnapMode || m == null) return;
            if ((owner != null || !Paths.TestMode) && !HallowDialog.Confirm(owner, "Copy Windows' memory dump to Hallow Doctor's folder?", MemoryDumpText(m), "Copy the dump", "Cancel", false)) return;
            var el = Launcher as ElevatedLauncher; if (el != null) el.WaitMinutes = 90;
            Copying = true; Progress = "Waiting for the admin prompt... (then copying " + Fmt.Size(m.Size) + ")"; Fire();
            new Thread(() =>
            {
                DumpCopier.Result r;
                try { r = DumpCopier.Run(Launcher, HelperExe, Src.Health.IsAdmin, DumpCopy.MemoryOp); } catch (Exception e) { r = new DumpCopier.Result { Problem = Crash.NoPaths(e.Message) }; }
                if (el != null) el.WaitMinutes = 10;
                var d = LoadDumps();
                ui.BeginInvoke(new Action(() =>
                {
                    Copying = false; Progress = null;
                    St.DumpFiles = d.Item1; St.Dumps = d.Item2; St.MemDump = MemDumpInfo.Probe(Paths.MemoryDump, d.Item1);
                    Message = r.Problem ?? (r.Copied > 0 ? "Copied the memory dump. It stays on this PC - don't share it." : r.Skipped > 0 ? "The memory dump is already copied." : "There's no memory dump to copy any more.");
                    Recompute(true); Fire();
                    if (r.Problem == null && St.CdbPath != null && St.Unanalysed > 0) AnalyseAll();
                }));
            }) { IsBackground = true, Name = "copy memory dump" }.Start();
        }

        // v1.3: SATA SMART - the helper's task "read-sata-smart" (one admin prompt, only on click; reads, never writes)
        public void ReadSmart()
        {
            if (Busy || SnapMode) return;
            Copying = true; Progress = "Waiting for the admin prompt to read SATA SMART..."; Fire();
            new Thread(() =>
            {
                DumpCopier.Result r;
                try { r = DumpCopier.Run(Launcher, HelperExe, Src.Health.IsAdmin, DumpCopy.SmartOp); } catch (Exception e) { r = new DumpCopier.Result { Problem = Crash.NoPaths(e.Message) }; }
                var res = new SmartResult { Read = DateTime.Now.ToString("s"), Problem = r.Problem, Disks = r.Smart.Select(SmartParse.Disk).ToList() };
                ui.BeginInvoke(new Action(() =>
                {
                    Copying = false; Progress = null;
                    if (!r.Cancelled) { St.Smart = res; SmartParse.Save(res); }
                    Message = r.Problem ?? (res.Disks.Count == 0 ? "Windows has no SMART data for any drive (NVMe drives report theirs without admin - see Disks)." : "Read SMART from " + Fmt.Count(res.Disks.Count, "drive") + (res.Disks.Any(x => x.Warning) ? " - one needs attention." : " - nothing worrying."));
                    Recompute(false); Fire();
                }));
            }) { IsBackground = true, Name = "read smart" }.Start();
        }

        public void StopAnalysis() { stopAnalyse = true; }
        public void AnalyseAll() { Analyse(null); }
        // one dump (re-analyse) or every one without a cached result
        public void Analyse(string only)
        {
            if (Busy || SnapMode) return;
            var cdb = St.CdbPath ?? Cdb.Find(S.CdbPath); if (cdb == null) { Say("cdb.exe isn't installed - see the Dumps page for how to get it."); return; }
            var todo = only != null ? new List<string> { only } : St.DumpFiles.Where(n => !St.Dumps.Any(d => string.Equals(d.DumpFile, n, StringComparison.OrdinalIgnoreCase))).ToList();
            // v1.3: dumps analysed before 1.3 only get the second, smaller pass
            var moreOnly = only != null ? new List<string>() : St.Dumps.Where(d => d.Ok && !d.MoreRead && CdbMore.Commands(d) != null).Select(d => d.DumpFile).ToList();
            todo.AddRange(moreOnly);
            if (todo.Count == 0) return;
            Analysing = true; stopAnalyse = false; Fire();
            var sym = Cdb.SymbolPath(S.SymbolDownload, Paths.Symbols, Cdb.WinDbgCache);
            int timeout = S.SymbolDownload ? 15 * 60 * 1000 : 5 * 60 * 1000;
            new Thread(() =>
            {
                string lastErr = null; int done = 0;
                for (int i = 0; i < todo.Count && !stopAnalyse; i++)
                {
                    var name = todo[i]; var k = i + 1;
                    ui.BeginInvoke(new Action(() => { Progress = "Analysing " + k + " of " + todo.Count + "..." + (S.SymbolDownload && k == 1 ? " (the first one can take a few minutes while symbols download)" : ""); Fire(); }));
                    try { Directory.CreateDirectory(Paths.Symbols); Directory.CreateDirectory(Paths.Analysis); } catch { }
                    string err, text;
                    if (moreOnly.Contains(name)) { try { text = File.ReadAllText(Cdb.CacheFile(name)); } catch { text = null; } }
                    else
                    {
                        text = Cdb.Run(cdb, Path.Combine(Paths.Dumps, name), sym, timeout, () => stopAnalyse, out err);
                        if (text == null) { lastErr = err; continue; }
                        try { File.WriteAllText(Cdb.CacheFile(name), text, new System.Text.UTF8Encoding(false)); } catch { }
                    }
                    // v1.3: the second pass - lmvm of the blamed module, the faulting thread's own stack (read only, same limits)
                    var cmds = text == null ? null : CdbMore.Commands(CdbParse.Parse(text, name));
                    if (cmds != null && !stopAnalyse)
                    {
                        var more = Cdb.Run(cdb, Path.Combine(Paths.Dumps, name), sym, cmds, timeout, () => stopAnalyse, out err);
                        if (more != null) { try { File.WriteAllText(Cdb.MoreFile(name), more, new System.Text.UTF8Encoding(false)); } catch { } }
                        else if (moreOnly.Contains(name)) { lastErr = err; continue; }
                    }
                    done++;
                }
                var d = LoadDumps();
                ui.BeginInvoke(new Action(() =>
                {
                    Analysing = false; Progress = null; St.DumpFiles = d.Item1; St.Dumps = d.Item2;
                    Message = stopAnalyse ? "Analysis stopped (" + done + " done)." : lastErr != null ? "Analysed " + done + " of " + todo.Count + ". " + lastErr : "Analysed " + Fmt.Count(done, "dump") + ". See Patterns for what they have in common.";
                    Recompute(true); Fire();
                }));
            }) { IsBackground = true, Name = "analyse" }.Start();
        }

        // ================================================================ the memory test, Hallow Uninstall
        // opens Windows Memory Diagnostic (Windows asks for admin, then the user picks "Restart now" or "next time"). Never in test mode.
        public void ScheduleMemTest(Window owner)
        {
            if (SnapMode || Paths.TestMode) { Say("Test mode: Windows Memory Diagnostic would open now (nothing was started)."); return; }
            if (!HallowDialog.Confirm(owner, "Open Windows Memory Diagnostic?", "Windows asks for admin, then lets you choose \"Restart now and check for problems\" or \"Check for problems the next time I start my computer\". Save your work first if you pick restart now. The test takes about 20-60 minutes; the result shows after Windows starts again (and on Hallow Doctor's Health page).", "Open Memory Diagnostic", "Cancel", false)) return;
            try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "mdsched.exe")) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode != 1223) Say("Couldn't open Windows Memory Diagnostic: " + Crash.NoPaths(e.Message)); }
            catch (Exception e) { Say("Couldn't open Windows Memory Diagnostic: " + Crash.NoPaths(e.Message)); }
        }
        public void OpenInUninstall()
        {
            if (SnapMode || Paths.TestMode) { Say("Test mode: Hallow Uninstall would open now (nothing was started)."); return; }
            var r = Family.Send("Uninstall", "open installed", 5000);
            if (r != null && r.StartsWith("ok")) return;
            try { if (File.Exists(Paths.UninstallExe)) Process.Start(new ProcessStartInfo(Paths.UninstallExe) { UseShellExecute = true }); else Say("Hallow Uninstall isn't installed."); }
            catch (Exception e) { Say("Couldn't open Hallow Uninstall: " + Crash.NoPaths(e.Message)); }
        }
        public void OpenFolder(string dir) { if (SnapMode || Paths.TestMode) return; try { Directory.CreateDirectory(dir); Process.Start("explorer.exe", "\"" + dir + "\""); } catch { } }
        public string ReportText() { return Report.Build(St, Steps, SnapMode ? "Windows 11 25H2 (build 26200)" : Crash.WindowsVersion(), SnapMode ? new ScrubContext { UserName = "you", MachineName = "PC" } : ScrubContext.Current(), Src.Facts); }
        // 1.5: the report's driver-list appendix. Turning it on reads Windows' driver list (WMI, read only) off the window's thread, once
        public bool ReadingDrivers;
        public void SetDriverList(bool include, bool all)
        {
            S.ReportDriverList = include; S.ReportAllDrivers = all; S.Save(); Recompute(false);
            if (include && St.Drivers == null) ReadDrivers(); else Fire();
        }
        public void ReadDrivers()
        {
            if (ReadingDrivers) return;
            if (SnapMode) { try { St.Drivers = DriverList.Read(Src.Health, Fmt.Now); } catch { } Fire(); return; }
            ReadingDrivers = true; Fire();
            new Thread(() =>
            {
                DriverListResult r; try { r = DriverList.Read(Src.Health, DateTime.Now); } catch { r = new DriverListResult { Read = false, At = DateTime.Now }; }
                ui.BeginInvoke(new Action(() => { ReadingDrivers = false; St.Drivers = r; Fire(); }));
            }) { IsBackground = true, Name = "drivers" }.Start();
        }

        // ================================================================ v1.2: watch mode, the new crash, before / after marks
        public NewCrash Fresh;                 // the crash the watcher noticed and you haven't looked at yet
        IWatchSource live; DispatcherTimer liveSoon;
        // the incident on the timeline that the watcher's crash belongs to (the restart's events are within minutes)
        public Incident FreshIncident()
        {
            if (Fresh == null) return null;
            return St.F.Incidents.Where(i => Math.Abs((i.Time - Fresh.EventTime).TotalMinutes) <= 20).OrderBy(i => Math.Abs((i.Time - Fresh.EventTime).Ticks)).FirstOrDefault();
        }
        public Comparison FreshComparison() { var i = FreshIncident(); return i == null ? null : CrashCompare.For(i, St.F, St.Dumps, Src.Facts, St.Changes); }
        public void DismissFresh()
        {
            Fresh = null;
            if (!SnapMode) { var w = WatchState.Load(); w.ClearPending(); w.Save(); }
            Fire();
        }
        // "Copy and analyse the new dump": the usual one-UAC copy (it analyses new dumps by itself when cdb is there), or just the analysis
        public void CopyAndAnalyseFresh()
        {
            var i = FreshIncident();
            if (i != null && i.DumpFile != null && St.DumpFiles.Any(n => n.Equals(i.DumpFile, StringComparison.OrdinalIgnoreCase))) { Analyse(i.DumpFile); return; }
            CopyDumps();
        }
        // the Settings switch: the Run entry (or its test-mode file), the starting point, and the helper itself right away
        public void SetWatch(bool on)
        {
            S.WatchCrashes = on; S.Save();
            if (SnapMode) return;
            AutoStart.Set(on);
            if (on)
            {
                WatchState.Begin(DateTime.Now);
                if (!Paths.TestMode) { try { Process.Start(new ProcessStartInfo(Program.ExePath, "--watch") { UseShellExecute = false, CreateNoWindow = true }); } catch { } }
                StartLiveWatch();
                Say("Watching for new crashes. After a crash you get one quiet notification when you sign in again - never during a full-screen game.");
            }
            else { StopLiveWatch(); Say("Stopped watching. Nothing of Hallow Doctor runs in the background now (the helper closes within half a minute)."); }
        }
        // while the window is open: a new crash event re-reads the log once the restart's events have settled
        void StartLiveWatch()
        {
            if (!S.WatchCrashes || SnapMode || Paths.TestMode || live != null) return;
            try
            {
                live = new RealWatchSource();
                live.Start(() => ui.BeginInvoke(new Action(() =>
                {
                    if (liveSoon == null) { liveSoon = new DispatcherTimer { Interval = CrashWatch.Settle }; liveSoon.Tick += (s, e) => { liveSoon.Stop(); Refresh(); }; }
                    liveSoon.Stop(); liveSoon.Start();
                })));
            }
            catch { live = null; }
        }
        void StopLiveWatch() { if (live != null) live.Stop(); live = null; if (liveSoon != null) liveSoon.Stop(); }

        // 1.6: "Did it help?" - the changes you log live in changes.json (ChangeStore), each with a verdict (DidItHelp)
        public ChangeStore ChangeLog;   // null in --snap mode: nothing is read or written
        DateTime Clock { get { return SnapMode ? Fmt.Now : DateTime.Now; } }
        const string NoText = "Type what you changed first, e.g. \"EXPO off\" or \"removed the emulator\".";
        public DidItHelp Judge() { return new DidItHelp(St.F, St.Dumps, St.H == null ? null : St.H.StabilityHistory, S.DaysBack, Src.Facts, Clock); }
        // the new list is saved first; only then it's the list on the page
        string Commit(List<ChangeMark> next)
        {
            if (ChangeLog != null) { var err = ChangeLog.Save(next); if (err != null) return err; }
            S.Changes = next; S.Save(); Recompute(false); Fire(); return null;
        }
        public string AddChange(string text) { return AddChange(text, null, null); }
        public string AddChange(string text, string when, string kind)
        {
            DateTime t; string err; if (string.IsNullOrWhiteSpace(text)) return NoText;
            if (!ChangeWhen.Parse(when, Clock, out t, out err)) return err;
            var m = ChangeMark.New(text, t); m.Kind = kind;
            return Commit(S.Marks.Concat(new[] { m.Fixed() }).ToList());
        }
        // undone: null = still in place, "" = undone now, else the date typed
        public string EditChange(ChangeMark m, string text, string when, string kind, string undone)
        {
            if (string.IsNullOrWhiteSpace(text)) return NoText;
            DateTime t, u = DateTime.MinValue; string err;
            if (string.IsNullOrWhiteSpace(when)) return "Type when you changed it, like 19 Mar 2026 10:00.";
            if (!ChangeWhen.Parse(when, Clock, out t, out err)) return err;
            if (when.Trim() == Fmt.When(m.When)) t = m.When;   // untouched: keep the seconds
            if (undone != null && !ChangeWhen.Parse(undone, Clock, out u, out err)) return err;
            if (undone != null && m.UndoneWhen.HasValue && undone.Trim() == Fmt.When(m.UndoneWhen)) u = m.UndoneWhen.Value;
            if (undone != null && u < t) return "It can't be undone before you made it - check the two dates.";
            var n = ChangeMark.New(text, t); n.Id = m.Id; n.Kind = kind; n.Undone = undone == null ? null : ChangeMark.Stamp(u);
            var list = S.Marks.ToList(); int i = list.FindIndex(x => ReferenceEquals(x, m) || (x.Id != null && x.Id == m.Id)); if (i < 0) return "That change isn't in the list any more.";
            list[i] = n.Fixed(); return Commit(list);
        }
        public void RemoveChange(ChangeMark m, Window owner)
        {
            if (m == null) return;
            if (!SnapMode && !HallowDialog.Confirm(owner, "Remove the mark \"" + m.Text + "\" (" + Fmt.Date(m.When) + ")?", "Only this note is removed - nothing on the PC changes.", "Remove mark", "Keep it", true)) return;
            var e = Commit(S.Marks.Where(x => !ReferenceEquals(x, m) && (x.Id != null || m.Id != null ? x.Id != m.Id : x.Text != m.Text || x.Date != m.Date)).ToList()); if (e != null) Say(e);
        }

        // ================================================================ v1.4: "What Windows noticed" (the Event log tab) - read only, off the UI thread
        public class NoticedState
        {
            public List<LogGroup> Groups = new List<LogGroup>(); public int Events, Logs, Days = 7, Seen; public bool Read, Loading, Capped; public string Error; public DateTime? At;
            public int Important { get { return Groups.Count(g => g.Important); } }
        }
        public NoticedState Ev = new NoticedState();
        readonly LogCache logCache = new LogCache();
        public int NoticedDays { get { var d = S.NoticedDays; return d == 1 || d == 7 || d == 30 ? d : 7; } }
        // reads the logs in the background: the first time (or for a longer range) everything in range, after that only newer records
        public void ReadNoticed()
        {
            if (Ev.Loading || Src.Logs == null) return;
            if (SnapMode) { LoadNoticedNow(); Fire(); return; }
            Ev.Loading = true; Ev.Seen = 0; Fire();
            var days = NoticedDays; var now = DateTime.Now; var src = Src.Logs;
            new Thread(() =>
            {
                List<LogEntry> all = null; List<LogGroup> groups = null; string err = null;
                try { all = logCache.Update(src, days, now, n => ui.BeginInvoke(new Action(() => { Ev.Seen = n; Fire(); }))); groups = Noticed.Group(all); }
                catch (Exception e) { err = "Couldn't read the event logs: " + Crash.NoPaths(e.Message); }
                ui.BeginInvoke(new Action(() =>
                {
                    Ev.Loading = false;
                    if (groups != null) { Ev.Groups = groups; Ev.Events = all.Count; Ev.Days = days; Ev.Read = true; Ev.At = now; Ev.Capped = logCache.Capped; Ev.Logs = logCache.Logs; Ev.Error = logCache.Error; }
                    else Ev.Error = err;
                    if (NoticedDays != days) ReadNoticed();   // the range changed while reading
                    Fire();
                }));
            }) { IsBackground = true, Name = "event logs" }.Start();
        }
        // the same, right away (--snap and tests)
        public void LoadNoticedNow()
        {
            var now = SnapMode ? Fmt.Now : DateTime.Now; var days = NoticedDays;
            var all = logCache.Update(Src.Logs, days, now, null);
            Ev.Groups = Noticed.Group(all); Ev.Events = all.Count; Ev.Days = days; Ev.Read = true; Ev.At = now; Ev.Capped = logCache.Capped; Ev.Logs = logCache.Logs; Ev.Error = logCache.Error;
        }
        public void SetNoticedDays(int days) { S.NoticedDays = days; S.Save(); if (SnapMode) { LoadNoticedNow(); Fire(); } else ReadNoticed(); }
        public void SetNoticedEverything(bool on) { S.NoticedEverything = on; S.Save(); Fire(); }
        // "Export summary...": the plain-text summary (the window saves it only where you choose)
        public string NoticedSummary()
        {
            return Noticed.Export(Ev.Groups, Ev.Days, Ev.At ?? (SnapMode ? Fmt.Now : DateTime.Now), Ev.Events, SnapMode ? new ScrubContext { UserName = "you", MachineName = "PC" } : ScrubContext.Current());
        }

        // ================================================================ look
        public void ApplyLook(bool force)
        {
            var light = Look.Resolve(S.Look, Accent.FilePath); var acc = Accent.Pick(S.UseHallowAccent);
            if (!force && light == Look.IsLight && acc == Accent.Hex) return;
            Look.IsLight = light; Accent.Hex = acc; Program.LoadTheme(Application.Current); Look.TitleBars();
            if (Win != null) Win.Rebuild();
            WriteStatus(false);
        }
        void ShowCrashNotice()
        {
            var f = Crash.Files().FirstOrDefault(); if (f == null || f.Name == S.LastCrashShown) return;
            S.LastCrashShown = f.Name; S.Save();
            if (f.LastWriteTime < DateTime.Now.AddDays(-30)) return;
            Message = "Hallow Doctor closed unexpectedly last time. A crash report was saved on this PC (Settings > About). Nothing was sent anywhere.";
        }

        // ================================================================ the family pipe (counts only)
        bool OnUi(Action a) { var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(10)) == DispatcherOperationStatus.Completed; }
        static string Ok(Dictionary<string, object> d) { return "ok " + Family.Json(d); }
        public static readonly string[] Pages = { "crashes", "dumps", "patterns", "health", "events", "steps", "report", "settings", "new" };
        public string Command(string line)
        {
            var l = (line ?? "").Trim(); if (l.Length == 0) return "error no command";
            int sp = l.IndexOf(' '); var cmd = (sp < 0 ? l : l.Substring(0, sp)).ToLowerInvariant(); var arg = sp < 0 ? "" : l.Substring(sp + 1).Trim().ToLowerInvariant();
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Doctor" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUi(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open") { string err = null; if (!OnUi(() => err = Open(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "menu") { List<object> items = null; return OnUi(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Doctor" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; if (!OnUi(() => err = Invoke(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { if (Busy) return "error busy"; new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public string Open(string page)
        {
            var p = string.IsNullOrEmpty(page) ? "crashes" : page;
            if (!Pages.Contains(p)) return "unknown page";
            if (p == "new" && !SnapMode) Fresh = WatchState.Load().Pending ?? Fresh;   // the watcher just wrote it
            if (Win == null) return "no window";
            Win.Go(p); Win.Bring(); if (p == "new") Refresh(); return null;
        }
        public List<object> MenuItems()
        {
            Func<string, string, Dictionary<string, object>> it = (id, label) => new Dictionary<string, object> { { "id", id }, { "label", label } };
            var items = new List<object>(); if (Fresh != null) items.Add(it("new", "New crash - analyse it"));
            return items.Concat(new List<object> { it("crashes", "Crashes (" + St.F.Incidents.Count + ")"), it("patterns", "Patterns"), it("health", "Health"), it("events", "What Windows noticed"), it("steps", "Next steps (" + Steps.Count(s => !s.Done) + ")"),
                new Dictionary<string, object> { { "id", "-" } }, it("refresh", "Refresh"), it("settings", "Settings") }).ToList();
        }
        public string Invoke(string id)
        {
            if (Pages.Contains(id)) return Open(id);
            if (id == "refresh") { Refresh(); return null; }
            return "unknown item";
        }
        public string StatusJson()
        {
            var f = St.F ?? new Findings(); var h = St.H; var mt = f.LastMemTest; var top = St.P != null ? St.P.Top : null;
            return Family.Json(new Dictionary<string, object> {
                { "app", "Doctor" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "blueScreens", f.BlueScreens }, { "unexpectedShutdowns", f.HardShutdowns }, { "daysBack", S.DaysBack },
                { "lastBlueScreen", LastBlueScreen(f) },
                { "dumpsCopied", St.DumpFiles.Count }, { "dumpsAnalysed", St.Dumps.Count(d => d.Ok) }, { "cdbInstalled", St.CdbPath != null },
                { "suspectDrivers", St.P == null ? 0 : St.P.TopSuspects(5).Count }, { "verdict", top == null ? "none" : top.Kind }, { "confidence", top == null ? "none" : top.Confidence.ToLowerInvariant().Replace(' ', '-') },
                { "wheaErrors", f.Whea.Count }, { "memTest", mt == null ? "none" : mt.Passed == true ? "pass" : mt.Passed == false ? "fail" : "unknown" },
                { "healthWarnings", h == null ? 0 : h.Warnings }, { "openSteps", Steps.Count(s => !s.Done) },
                { "watching", S.WatchCrashes }, { "newCrash", Fresh != null }, { "crashFreeDays", Streak.Current(f, DateTime.Now) }, { "changesMarked", S.Marks.Count },
                { "eventLogRead", Ev.Read }, { "eventLogGroups", Ev.Groups.Count }, { "eventLogImportant", Ev.Important },   // v1.4: counts only - never a message, name or path
                { "loading", Loading }, { "busy", Busy }, { "look", Look.IsLight ? "light" : "dark" }, { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        static string LastBlueScreen(Findings f) { var t = f.Incidents.Where(i => i.BlueScreen).Select(i => (DateTime?)i.Time).Max(); return t.HasValue ? Family.Time(t.Value) : null; }
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); var key = System.Text.RegularExpressions.Regex.Replace(json, "\"updated\":\"[^\"]*\"", ""); if (key == lastStatus && !force) return; lastStatus = key; new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            if (force) lastStatus = null;
            statusSoon.Stop(); statusSoon.Start();
        }
        public void Quit()
        {
            if (exiting) return; exiting = true;
            stopAnalyse = true; StopLiveWatch();
            try { Family.WriteStatus(StatusJson()); } catch { }
            Family.Stopping = true;
            if (Win != null) { Win.ClosingForQuit = true; Win.Close(); }
            if (ShutdownApp != null) ShutdownApp(); else Application.Current.Shutdown();
        }

        // ================================================================ updates
        GhRelease pending; public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode || SnapMode) return;
            if (manual) UpdateText = "Checking for a newer Hallow Doctor...";
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach the update server - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Doctor v" + Updater.Ver(r.Version) + " is available."; if (!manual) Message = UpdateText + " Settings > About installs it."; }
                    Fire();
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (Busy) { HallowDialog.Info(owner, "Update when the dumps are done", "Dumps are being copied or analysed - update when that's done."); return; }
            if (!HallowDialog.Confirm(owner, "Install Hallow Doctor v" + Updater.Ver(pending.Version) + " now?", "It downloads from Hallow's release page, checks the file, and reopens by itself.", "Install update", "Not now", false)) return;
            var r = pending; UpdateText = "Updating..."; Fire();
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Doctor reopens by itself."; Fire(); })); }) { IsBackground = true }.Start();
        }
    }

    // ---- "--probe": read-only counts and codes from this PC (developer check). No names, paths or settings are changed or printed.
    public static class Probe
    {
        public static int Run()
        {
            var o = Family.ConsoleOut();
            try
            {
                if (Paths.TestMode) { o.WriteLine("probe reads the real PC - not in test mode"); return 1; }
                var src = Sources.Real(); string err;
                var f = EventParse.Collect(src.Events.Read(90, false, out err));
                o.WriteLine("events read: " + f.EventsRead + (err != null ? " (" + err + ")" : ""));
                o.WriteLine("blue screens: " + f.BlueScreens + " (" + string.Join(", ", f.Incidents.Where(i => i.BlueScreen).Select(i => Bugchecks.Hex(i.Code))) + "), with dump: " + f.Incidents.Count(i => i.DumpFile != null));
                o.WriteLine("unexpected shutdowns without a dump: " + f.HardShutdowns);
                o.WriteLine("WHEA: " + f.Whea.Count + ", kernel driver installs: " + f.Drivers.Count(d => d.Kernel) + ", memory test: " + (f.LastMemTest == null ? "none" : f.LastMemTest.Result));
                var h = HealthParse.Read(src.Health);
                o.WriteLine("BIOS date known: " + (h.Bios != null && h.Bios.Date.HasValue) + ", RAM configured " + (h.Ram != null ? h.Ram.ConfiguredMTs : 0) + " rated " + (h.Ram != null ? h.Ram.RatedMTs : 0));
                o.WriteLine("disks: " + h.Disks.Count + ", with NVMe log: " + h.Disks.Count(d => d.Source.StartsWith("the drive")) + ", counters need admin: " + h.Disks.Count(d => d.CountersNeedAdmin) + ", stability: " + (h.Stability.HasValue ? h.Stability.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "-"));
                o.WriteLine("cdb found: " + (Cdb.Find(null) != null));
                return 0;
            }
            catch (Exception e) { o.WriteLine("probe failed: " + Crash.NoPaths(e.Message)); return 1; }
        }
    }
}
