// Hallow Doctor - where things live, and the few settings it keeps.
//   %APPDATA%\HallowDoctor        settings.json, status.json (counts only), crashes\ (Hallow Doctor's OWN crash reports)
//   %LOCALAPPDATA%\HallowDoctor   dumps\ (copies of C:\Windows\Minidump\*.dmp, made by the elevated helper), analysis\ (cdb's output
//                                 per dump), symbols\ (Microsoft's public symbols, downloaded by cdb on first use - can be turned off),
//                                 plans\ (the task list the elevated helper is given)
// Test mode: HALLOW_DOCTOR_TESTDIR = a folder; everything goes there and only FAKE sources are used (no event log, WMI, disk or
// Minidump folder of this PC is read; the helper never asks for admin).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowDoctor
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { return Env("HALLOW_DOCTOR_TESTDIR"); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowDoctor"); } }
        public static string LocalDir { get { return TestMode ? Path.Combine(TestDir, "local") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HallowDoctor"); } }
        public static string Dumps { get { return Path.Combine(LocalDir, "dumps"); } }
        public static string Analysis { get { return Path.Combine(LocalDir, "analysis"); } }
        public static string Symbols { get { return Path.Combine(LocalDir, "symbols"); } }
        public static string Plans { get { return Path.Combine(LocalDir, "plans"); } }
        // where Windows writes small crash dumps (admin-only folder). Test mode: a fake one inside the test folder.
        public static string Minidump { get { return TestMode ? Path.Combine(TestDir, "fake-windows", "Minidump") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump"); } }
        public static string FakeEvents { get { return TestMode ? Path.Combine(TestDir, "events") : null; } }
        // v1.3: Windows' kernel / full memory dump (admin-only, like Minidump). Test mode: a fake one inside the test folder.
        public static string MemoryDump { get { return TestMode ? Path.Combine(TestDir, "fake-windows", "MEMORY.DMP") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "MEMORY.DMP"); } }
        // Hallow Uninstall, if it's installed (for "Open in Hallow Uninstall")
        public static string UninstallExe { get { return TestMode ? Path.Combine(TestDir, "HallowUninstall.exe") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Hallow Uninstall", "HallowUninstall.exe"); } }

        // is `path` inside `dir` (or equal)? Full paths, case-insensitive, no "..\" tricks.
        public static bool Inside(string path, string dir)
        {
            try
            {
                var p = Path.GetFullPath(path).TrimEnd('\\') + "\\"; var d = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
                return p.StartsWith(d, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }

    public class DoctorSettings
    {
        public string Look = "follow";
        public bool UseHallowAccent = true;
        public bool SymbolDownload = true;     // cdb may fetch Microsoft's public symbols into %LOCALAPPDATA%\HallowDoctor\symbols
        public bool ShowAppCrashes;            // app crashes (Application log 1000) on the Crashes page - off by default
        public int DaysBack = 90;
        public string CdbPath;                 // only if cdb.exe isn't in the usual Windows SDK place
        public string LastUpdateCheck, LastCrashShown;
        public bool WatchCrashes;              // v1.2: the background crash watcher (starts at sign-in) - off by default
        public List<ChangeMark> Changes = new List<ChangeMark>();   // v1.2: "before / after" marks on the timeline; 1.6: kept in changes.json (ChangeStore.cs), this is a second copy
        public int NoticedDays = 7;            // v1.4: the Event log tab's range (1 / 7 / 30 days; anything else = 7)
        public bool NoticedEverything;         // v1.4: the Event log tab shows everything (off = important only)
        public bool ReportDriverList;          // 1.5: the report gets a driver-list appendix - off by default
        public bool ReportAllDrivers;          // 1.5: ... with Windows' own drivers too (off = third-party only)
        [ScriptIgnore] public List<ChangeMark> Marks { get { if (Changes == null) Changes = new List<ChangeMark>(); Changes.RemoveAll(c => c == null || string.IsNullOrWhiteSpace(c.Text)); return Changes; } }

        public static bool Frozen;   // --snap: nothing is written
        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        public static DoctorSettings Load()
        {
            try { if (File.Exists(FilePath)) return new JavaScriptSerializer().Deserialize<DoctorSettings>(File.ReadAllText(FilePath)) ?? new DoctorSettings(); } catch { }
            return new DoctorSettings();
        }
        public void Save()
        {
            if (Frozen) return;
            try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false)); } catch { }
        }
    }
}
