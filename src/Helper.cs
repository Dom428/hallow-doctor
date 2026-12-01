// Hallow Doctor - the ONE thing that needs admin: copying Windows' crash dumps (C:\Windows\Minidump is readable by administrators only)
// to Hallow Doctor's own folder, where the app (running as you) can analyse them.
//   HallowDoctor.exe --helper <plan.json> <sha256>       started by the app with Windows' admin prompt, only when you click "Copy crash dumps"
// The helper:
//   - accepts a task list only from Hallow Doctor's own plans folder, and only if its SHA-256 matches the hash on its command line
//   - knows exactly three tasks: "copy-minidumps" - every *.dmp directly inside %WINDIR%\Minidump (names checked, no subfolders, no links);
//     v1.3 "read-sata-smart" - SATA drives' SMART tables (WMI root\wmi, read only, Smart.cs); v1.3 "copy-memory-dump" - %WINDIR%\MEMORY.DMP
//     (offered only when there are no minidumps; needs its size + 1 GB free)
//   - copies them to %LOCALAPPDATA%\HallowDoctor\dumps (it works the folders out itself; the list can't redirect them), never overwrites
//     a different file, deletes nothing, changes nothing else, and writes <plan>.result.json
// Test mode: the same exe and protocol, started WITHOUT the admin prompt, on a fake Minidump folder inside the test folder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HallowDoctor
{
    public class CopyTask { public string Op; public bool Ok; public string Error; }
    public class CopyPlan
    {
        public string Id, Created; public List<CopyTask> Tasks = new List<CopyTask>();
        public List<string> Copied = new List<string>(), Skipped = new List<string>(), Refused = new List<string>();
        public List<SmartRaw> Smart = new List<SmartRaw>();   // v1.3: read-sata-smart's answer (filled by the helper)
        public string Json() { return new JavaScriptSerializer().Serialize(this); }
        public static CopyPlan FromJson(string s) { return new JavaScriptSerializer().Deserialize<CopyPlan>(s); }
        public static CopyPlan New() { return New(DumpCopy.Op); }
        public static CopyPlan New(string op) { return new CopyPlan { Id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6), Created = DateTime.Now.ToString("s"), Tasks = new List<CopyTask> { new CopyTask { Op = op } } }; }
    }

    public static class DumpCopy
    {
        public const string Op = "copy-minidumps";
        public const string SmartOp = "read-sata-smart";        // v1.3: the second task - read SATA drives' SMART counters (read only)
        public const string MemoryOp = "copy-memory-dump";      // v1.3: the third - copy %WINDIR%\MEMORY.DMP (only offered when there are no minidumps)
        public static readonly string[] Ops = { Op, SmartOp, MemoryOp };
        static readonly Regex SafeName = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._\-]{0,80}\.dmp$", RegexOptions.IgnoreCase);
        public static bool IsSafeName(string n) { return n != null && SafeName.IsMatch(n) && !n.Contains(".."); }
        public static string Hash(string file) { using (var f = File.OpenRead(file)) using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); }
        public static string ResultFile(string planFile) { return Path.ChangeExtension(planFile, ".result.json"); }

        static bool IsLink(string path) { try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; } catch { return true; } }
        // dest and every folder above it up to the data folder must be real folders (a junction could point the admin copy elsewhere)
        static bool SafeDest(string dest, string root)
        {
            if (!Paths.Inside(dest, root)) return false;
            for (var d = new DirectoryInfo(dest); d != null && Paths.Inside(d.FullName, root); d = d.Parent)
                if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            var r = new DirectoryInfo(root); if (r.Exists && (r.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            return true;
        }

        // the copy itself (helper, or the app when it already runs as admin)
        public static void CopyAll(CopyPlan plan, string src, string dest, string root)
        {
            if (!SafeDest(dest, root)) throw new InvalidOperationException("the dumps folder isn't a plain folder");
            if (!Directory.Exists(src)) return;   // no dumps written yet
            if (IsLink(src)) throw new InvalidOperationException("the Minidump folder is a link");
            Directory.CreateDirectory(dest);
            if (!SafeDest(dest, root)) throw new InvalidOperationException("the dumps folder isn't a plain folder");
            foreach (var f in new DirectoryInfo(src).GetFiles("*.dmp", SearchOption.TopDirectoryOnly))
            {
                var name = f.Name;
                if (!IsSafeName(name) || (f.Attributes & FileAttributes.ReparsePoint) != 0 || !Paths.Inside(f.FullName, src)) { plan.Refused.Add(name); continue; }
                var to = Path.Combine(dest, name);
                if (!Paths.Inside(to, dest)) { plan.Refused.Add(name); continue; }
                try
                {
                    if (File.Exists(to)) { if (new FileInfo(to).Length == f.Length) { plan.Skipped.Add(name); continue; } to = Path.Combine(dest, Path.GetFileNameWithoutExtension(name) + "-" + f.LastWriteTime.ToString("HHmmss") + ".dmp"); if (File.Exists(to)) { plan.Skipped.Add(name); continue; } }
                    var tmp = to + ".part";
                    if (File.Exists(tmp)) File.Delete(tmp);   // our own unfinished copy from an earlier try
                    File.Copy(f.FullName, tmp, false);
                    File.Move(tmp, to);
                    File.SetLastWriteTime(to, f.LastWriteTime);
                    plan.Copied.Add(Path.GetFileName(to));
                }
                catch (Exception e) { plan.Refused.Add(name + ": " + Crash.NoPaths(e.Message)); }
            }
        }

        // v1.3: MEMORY.DMP -> dumps\MEMORY-<yyMMdd-HHmm>.dmp (named by when Windows wrote it), only if there's room for it plus 1 GB
        public static string MemoryName(DateTime written) { return "MEMORY-" + written.ToString("yyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture) + ".dmp"; }
        public static void CopyMemory(CopyPlan plan, string src, string dest, string root)
        {
            if (!SafeDest(dest, root)) throw new InvalidOperationException("the dumps folder isn't a plain folder");
            if (!File.Exists(src)) return;   // no memory dump
            if (IsLink(src)) throw new InvalidOperationException("the memory dump is a link");
            Directory.CreateDirectory(dest);
            if (!SafeDest(dest, root)) throw new InvalidOperationException("the dumps folder isn't a plain folder");
            var f = new FileInfo(src); var name = MemoryName(f.LastWriteTime); var to = Path.Combine(dest, name);
            if (File.Exists(to) && new FileInfo(to).Length == f.Length) { plan.Skipped.Add(name); return; }
            if (File.Exists(to)) { plan.Refused.Add(name + ": a different file has this name"); return; }
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dest))).AvailableFreeSpace;
            if (free < f.Length + (1L << 30)) throw new InvalidOperationException("not enough free space for the memory dump (" + Fmt.Size(f.Length) + " plus 1 GB to spare, " + Fmt.Size(free) + " free)");
            var tmp = to + ".part";
            if (File.Exists(tmp)) File.Delete(tmp);   // our own unfinished copy from an earlier try
            File.Copy(src, tmp, false);
            File.Move(tmp, to);
            File.SetLastWriteTime(to, f.LastWriteTime);
            plan.Copied.Add(name);
        }

        // the helper process. Exit codes: 0 done, 3 plan not in our plans folder, 4 changed since written, 5 unknown task, 1 failed
        public static int HelperMain(string planFile, string sha)
        {
            try
            {
                planFile = Path.GetFullPath(planFile);
                if (!Paths.Inside(planFile, Paths.Plans) || !planFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return 3;
                if (Hash(planFile) != (sha ?? "").Trim().ToLowerInvariant()) return 4;
                var plan = CopyPlan.FromJson(File.ReadAllText(planFile));
                if (plan == null || plan.Tasks == null || plan.Tasks.Count == 0 || plan.Tasks.Any(t => t == null || !Ops.Contains(t.Op))) return 5;
                plan.Smart = new List<SmartRaw>();   // answers only come from the helper itself
                foreach (var t in plan.Tasks)
                {
                    try
                    {
                        if (t.Op == Op) CopyAll(plan, Paths.Minidump, Paths.Dumps, Paths.LocalDir);
                        else if (t.Op == MemoryOp) CopyMemory(plan, Paths.MemoryDump, Paths.Dumps, Paths.LocalDir);
                        else if (t.Op == SmartOp) plan.Smart.AddRange(Paths.TestMode ? new FakeSmartReader().Read() : new RealSmartReader().Read());
                        t.Ok = true;
                    }
                    catch (Exception e) { t.Ok = false; t.Error = Crash.NoPaths(e.Message); }
                }
                File.WriteAllText(ResultFile(planFile), plan.Json(), new UTF8Encoding(false));
                return 0;
            }
            catch (Exception e) { Crash.Write(e, "helper"); return 1; }
        }
    }

    // v1.3: Windows' memory dump as seen from the app (its size and date are readable without admin; its contents aren't)
    public class MemDumpInfo
    {
        public long Size; public DateTime Written; public bool Copied;
        public string Name { get { return DumpCopy.MemoryName(Written); } }
        public static MemDumpInfo Probe(string path, IEnumerable<string> copied)
        {
            try
            {
                var f = new FileInfo(path); if (!f.Exists || f.Length <= 0) return null;
                var m = new MemDumpInfo { Size = f.Length, Written = f.LastWriteTime };
                m.Copied = copied != null && copied.Any(n => string.Equals(n, m.Name, StringComparison.OrdinalIgnoreCase));
                return m;
            }
            catch { return null; }
        }
        public static bool IsMemoryCopy(string dumpName) { return dumpName != null && dumpName.StartsWith("MEMORY-", StringComparison.OrdinalIgnoreCase); }
        public const string Warning = "It holds a copy of everything that was in memory at the crash - open documents, web pages, possibly passwords. Keep it on this PC: never upload or share it, even when asked for a dump (share the report instead). Analysing it takes longer than a small dump.";
    }

    public interface IHelperLauncher { int Run(string exe, string planFile, string sha); }
    // the real one: "runas" = Windows' admin prompt. Only when the user clicks; never in test mode or --snap.
    public class ElevatedLauncher : IHelperLauncher
    {
        public int WaitMinutes = 10;   // v1.3: longer for a big memory dump
        public int Run(string exe, string planFile, string sha)
        {
            if (Paths.TestMode || Snap.On) throw new InvalidOperationException("no admin prompt in test mode");
            var p = Process.Start(new ProcessStartInfo(exe, "--helper \"" + planFile + "\" " + sha) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            if (!p.WaitForExit(WaitMinutes * 60 * 1000)) return -2;
            return p.ExitCode;
        }
    }
    // test mode: the same exe and protocol, started WITHOUT runas
    public class TestLauncher : IHelperLauncher
    {
        public int Run(string exe, string planFile, string sha)
        {
            if (!Paths.TestMode) throw new InvalidOperationException("test launcher outside test mode");
            var psi = new ProcessStartInfo(exe, "--helper \"" + planFile + "\" " + sha) { UseShellExecute = false, CreateNoWindow = true };
            psi.EnvironmentVariables["HALLOW_DOCTOR_TESTDIR"] = Paths.TestDir;
            var p = Process.Start(psi);
            if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } return -2; }
            return p.ExitCode;
        }
    }

    // the app's side: write the list, start the helper (one prompt), read the result, tidy up
    public static class DumpCopier
    {
        public class Result { public int Copied, Skipped, Refused; public string Problem; public bool Cancelled; public List<string> Names = new List<string>(); public List<SmartRaw> Smart = new List<SmartRaw>(); }
        public static Result Run(IHelperLauncher launcher, string exe, bool alreadyAdmin) { return Run(launcher, exe, alreadyAdmin, DumpCopy.Op); }
        // v1.3: any one of the helper's tasks (copy-minidumps, read-sata-smart, copy-memory-dump)
        public static Result Run(IHelperLauncher launcher, string exe, bool alreadyAdmin, string op)
        {
            var r = new Result(); var plan = CopyPlan.New(op);
            if (alreadyAdmin && !Paths.TestMode)
            {
                try
                {
                    if (op == DumpCopy.MemoryOp) DumpCopy.CopyMemory(plan, Paths.MemoryDump, Paths.Dumps, Paths.LocalDir);
                    else if (op == DumpCopy.SmartOp) plan.Smart.AddRange(new RealSmartReader().Read());
                    else DumpCopy.CopyAll(plan, Paths.Minidump, Paths.Dumps, Paths.LocalDir);
                }
                catch (Exception e) { r.Problem = Crash.NoPaths(e.Message); }
                r.Copied = plan.Copied.Count; r.Skipped = plan.Skipped.Count; r.Refused = plan.Refused.Count; r.Names = plan.Copied.ToList(); r.Smart = plan.Smart; return r;
            }
            Directory.CreateDirectory(Paths.Plans);
            var file = Path.Combine(Paths.Plans, plan.Id + ".json");
            File.WriteAllText(file, plan.Json(), new UTF8Encoding(false));
            int code;
            try { code = launcher.Run(exe, file, DumpCopy.Hash(file)); }
            catch (System.ComponentModel.Win32Exception e) { code = e.NativeErrorCode == 1223 ? -1223 : -1; }
            var res = DumpCopy.ResultFile(file);
            if (code == 0 && File.Exists(res))
            {
                var done = CopyPlan.FromJson(File.ReadAllText(res));
                r.Copied = done.Copied.Count; r.Skipped = done.Skipped.Count; r.Refused = done.Refused.Count; r.Names = done.Copied.ToList(); r.Smart = done.Smart ?? new List<SmartRaw>();
                var bad = done.Tasks.FirstOrDefault(t => !t.Ok); if (bad != null) r.Problem = bad.Error;
            }
            else if (code == -1223) { r.Cancelled = true; r.Problem = "The admin prompt was cancelled - nothing was copied."; }
            else r.Problem = "The copy helper didn't finish (code " + code + ").";
            try { File.Delete(file); if (File.Exists(res)) File.Delete(res); } catch { }
            return r;
        }
    }
}
