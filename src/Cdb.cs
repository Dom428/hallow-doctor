// Hallow Doctor - dump analysis with cdb.exe (the console debugger from Microsoft's Debugging Tools for Windows, part of the Windows
// SDK). Hallow Doctor never downloads cdb itself; it only uses one that's installed. Per dump it runs, read only, at low priority and
// with a time limit:
//   cdb -z <dump> -y <symbol path> -c "!analyze -v; .echo HALLOW_LM_BEGIN; lm n; .echo HALLOW_LM_END; q"
// Symbol path: srv*<%LOCALAPPDATA%\HallowDoctor\symbols>*https://msdl.microsoft.com/download/symbols when "download symbols" is on
// (Microsoft's public symbols, fetched on first use), else only local stores (no network). An existing WinDbg cache
// (C:\ProgramData\Dbg\sym) is read too. Test mode: never a server.
// The output is parsed for BUGCHECK_CODE, MODULE_NAME / IMAGE_NAME, FAILURE_BUCKET_ID, PROCESS_NAME, the top of the stack and the
// loaded / recently unloaded modules. v1.3: a second, smaller read-only pass per dump (lmvm of the blamed module; !thread / .cxr when
// !analyze used the bugcheck stack) - see More.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace HallowDoctor
{
    public class LoadedModule { public string Name, Image; }

    public class DumpAnalysis
    {
        public string DumpFile; public DateTime? CrashTime; public uint Code; public string BugcheckName; public string[] Args = new string[0];
        public string ModuleName, ImageName, ImageVersion, FailureBucket, ProcessName, SymbolName, Os, Uptime;
        public List<string> StackTop = new List<string>();
        public List<LoadedModule> Loaded = new List<LoadedModule>();
        public List<string> Unloaded = new List<string>();
        public bool MiniDump, Symbolized = true; public string Error;
        // v1.3: did !analyze show only the bugcheck's own stack (KeBugCheckEx on top, no .cxr / .trap)? + the context it could use
        public bool BugcheckStack; public string StackCommand, ContextCmd;
        public DumpMore More; public bool MoreRead;   // v1.3: the second, smaller cdb pass (lmvm of the blamed module, the faulting thread's own stack)
        public BugcheckInfo Info { get { return Bugchecks.Get(Code); } }
        public bool Ok { get { return Error == null && Code != 0; } }
        // the module the crash happened in: MODULE_NAME, else the part of SYMBOL_NAME / the bucket before "!"
        public string FaultModule
        {
            get
            {
                if (!string.IsNullOrEmpty(ModuleName) && ModuleName != "Unknown_Module") return ModuleName;
                var s = SymbolName ?? ""; var i = s.IndexOf('!'); if (i > 0) return s.Substring(0, i);
                return ImageName != null ? Path.GetFileNameWithoutExtension(ImageName) : null;
            }
        }
        // where in the module it fell over (for "different places each time")
        public string Place { get { return !string.IsNullOrEmpty(SymbolName) ? Regex.Replace(SymbolName, @"\+[0-9a-fx]+$", "", RegexOptions.IgnoreCase) : FailureBucket; } }
    }

    public static class CdbParse
    {
        static string Field(string text, string name)
        {
            var m = Regex.Match(text, "^" + Regex.Escape(name) + @":[ \t]*(.*?)[ \t]*\r?$", RegexOptions.Multiline);
            return m.Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : null;
        }
        public static DumpAnalysis Parse(string text, string dumpFile)
        {
            var a = new DumpAnalysis { DumpFile = dumpFile };
            text = text ?? "";
            if (text.Trim().Length == 0) { a.Error = "The analysis gave no output. Details: cdb returned nothing."; return a; }
            a.MiniDump = text.IndexOf("Mini Kernel Dump File", StringComparison.OrdinalIgnoreCase) >= 0;
            uint code;
            var bc = Field(text, "BUGCHECK_CODE");
            if (bc != null && Bugchecks.TryParseHex(bc, out code)) a.Code = Bugchecks.Normalize(code);
            else
            {
                var m = Regex.Match(text, @"^Bugcheck code ([0-9A-Fa-f]+)", RegexOptions.Multiline);   // the dump header, before !analyze
                if (m.Success && Bugchecks.TryParseHex(m.Groups[1].Value, out code)) a.Code = Bugchecks.Normalize(code);
            }
            var nm = Regex.Match(text, @"^([A-Z0-9_]{6,}) \(([0-9a-f]+)\)\s*$", RegexOptions.Multiline);
            if (nm.Success) { a.BugcheckName = nm.Groups[1].Value; if (a.Code == 0 && Bugchecks.TryParseHex(nm.Groups[2].Value, out code)) a.Code = Bugchecks.Normalize(code); }
            var args = new List<string>();
            for (int i = 1; i <= 4; i++) { var p = Field(text, "BUGCHECK_P" + i); if (p != null) args.Add("0x" + p); }
            if (args.Count == 4) a.Args = args.ToArray();
            a.ModuleName = Field(text, "MODULE_NAME"); a.ImageName = Field(text, "IMAGE_NAME"); a.ImageVersion = Field(text, "IMAGE_VERSION");
            a.FailureBucket = Field(text, "FAILURE_BUCKET_ID"); a.ProcessName = Field(text, "PROCESS_NAME"); a.SymbolName = Field(text, "SYMBOL_NAME");
            var os = Regex.Match(text, @"^(Windows \d+ Kernel Version \d+)", RegexOptions.Multiline); if (os.Success) a.Os = os.Groups[1].Value;
            var up = Regex.Match(text, @"^System Uptime: (.+?)\r?$", RegexOptions.Multiline); if (up.Success) a.Uptime = up.Groups[1].Value.Trim();
            a.CrashTime = SessionTime(text);
            a.StackTop = Stack(text);
            a.Symbolized = !(a.StackTop.Count > 0 && a.StackTop.All(s => !s.Contains("!")));
            if (text.IndexOf("Symbols can not be loaded", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Kernel symbols are WRONG", StringComparison.OrdinalIgnoreCase) >= 0) a.Symbolized = false;
            Modules(text, a);
            // v1.3: which stack !analyze showed, and a saved context (.cxr) or trap frame (.trap) it names
            a.StackCommand = Field(text, "STACK_COMMAND");
            var first = FirstRawFrame(text);
            var sc = (a.StackCommand ?? "").ToLowerInvariant();
            a.BugcheckStack = first != null && first.EndsWith("!KeBugCheckEx", StringComparison.OrdinalIgnoreCase) && !sc.Contains(".cxr") && !sc.Contains(".trap");
            var cx = Regex.Match(text, @"^CONTEXT:\s+[0-9a-f`]+\s+--\s+\(\.cxr\s+(0x[0-9a-f]+)\)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            var tf = Regex.Match(text, @"^TRAP_FRAME:\s+[0-9a-f`]+\s+--\s+\(\.trap\s+(0x[0-9a-f]+)\)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (cx.Success) a.ContextCmd = ".cxr " + cx.Groups[1].Value.ToLowerInvariant();
            else if (tf.Success) a.ContextCmd = ".trap " + tf.Groups[1].Value.ToLowerInvariant();
            else if (a.Args.Length == 4)
            {
                // the bugcheck's own parameters: 0x7E arg 4 and 0x3B arg 3 are a context record, 0x8E arg 3 a trap frame
                string addr = a.Code == 0x7E ? a.Args[3] : a.Code == 0x3B || a.Code == 0x8E ? a.Args[2] : null;
                if (addr != null && Regex.IsMatch(addr, "^0x[0-9a-f]{8,16}$", RegexOptions.IgnoreCase) && Regex.IsMatch(addr, "[1-9a-f]", RegexOptions.IgnoreCase))
                    a.ContextCmd = (a.Code == 0x8E ? ".trap " : ".cxr ") + addr.ToLowerInvariant();
            }
            if (a.Code == 0) a.Error = text.IndexOf("Could not open dump file", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Failed to open", StringComparison.OrdinalIgnoreCase) >= 0
                ? "The dump couldn't be opened (damaged or incomplete?). Details: cdb couldn't open it." : "No crash code found in the analysis. Details: no bugcheck in cdb's output.";
            return a;
        }

        // "Debug session time: Mon Mar  9 21:14:37.528 2026 (UTC + 1:00)" -> the crash time (the PC's local time then)
        public static DateTime? SessionTime(string text)
        {
            var m = Regex.Match(text, @"^Debug session time:\s*\w{3}\s+(\w{3})\s+(\d{1,2})\s+(\d{1,2}):(\d{2}):(\d{2})(?:\.\d+)?\s+(\d{4})", RegexOptions.Multiline);
            if (!m.Success) return null;
            DateTime t;
            var s = m.Groups[1].Value + " " + m.Groups[2].Value + " " + m.Groups[6].Value + " " + m.Groups[3].Value + ":" + m.Groups[4].Value + ":" + m.Groups[5].Value;
            return DateTime.TryParseExact(s, "MMM d yyyy H:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : (DateTime?)null;
        }

        // STACK_TEXT: lines "<sp> <ret> : <args> : module!function+0x..". Up to 10 frames, KeBugCheckEx skipped.
        public static List<string> Stack(string text)
        {
            var r = new List<string>();
            var i = text.IndexOf("\nSTACK_TEXT:", StringComparison.Ordinal); if (i < 0) return r;
            var lines = text.Substring(i + 1).Split('\n').Skip(1);
            foreach (var raw in lines)
            {
                var l = raw.TrimEnd('\r'); if (l.Trim().Length == 0) { if (r.Count > 0) break; continue; }
                var k = l.LastIndexOf(" : ", StringComparison.Ordinal); if (k < 0) break;
                var f = l.Substring(k + 3).Trim(); if (f.Length == 0) continue;
                if (f.EndsWith("!KeBugCheckEx", StringComparison.OrdinalIgnoreCase)) continue;
                r.Add(f); if (r.Count >= 10) break;
            }
            return r;
        }

        // v1.3: the first frame of STACK_TEXT as cdb printed it (before KeBugCheckEx is skipped)
        public static string FirstRawFrame(string text)
        {
            var i = text.IndexOf("\nSTACK_TEXT:", StringComparison.Ordinal); if (i < 0) return null;
            foreach (var raw in text.Substring(i + 1).Split('\n').Skip(1))
            {
                var l = raw.TrimEnd('\r'); if (l.Trim().Length == 0) continue;
                var k = l.LastIndexOf(" : ", StringComparison.Ordinal); if (k < 0) return null;
                var f = l.Substring(k + 3).Trim(); if (f.Length > 0) return f;
            }
            return null;
        }

        // "lm n": "fffff800`2ae00000 fffff800`2b23b000   win32kfull win32kfull.sys"; "Unloaded modules:" lines have a (truncated) name only
        static void Modules(string text, DumpAnalysis a)
        {
            var bm = Regex.Match(text, "^HALLOW_LM_BEGIN", RegexOptions.Multiline); var start = bm.Success ? bm.Index : -1;   // the marker also appears in cdb's echo of the command line
            if (start < 0) start = text.IndexOf("start             end                 module name", StringComparison.Ordinal);
            if (start < 0) return;
            var em = new Regex("^HALLOW_LM_END", RegexOptions.Multiline).Match(text, start + 1); var end = em.Success ? em.Index : text.Length;
            bool unloaded = false;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var un = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in text.Substring(start, end - start).Split('\n'))
            {
                var l = raw.Trim(); if (l.Length == 0) continue;
                if (l.StartsWith("Unloaded modules", StringComparison.OrdinalIgnoreCase)) { unloaded = true; continue; }
                var p = Regex.Split(l, @"\s+");
                if (p.Length < 3 || !Regex.IsMatch(p[0], "^[0-9a-f]{8}`[0-9a-f]{8}$", RegexOptions.IgnoreCase)) continue;
                if (unloaded) { if (un.Add(p[2])) a.Unloaded.Add(p[2]); }
                else if (p.Length >= 4 && names.Add(p[2])) a.Loaded.Add(new LoadedModule { Name = p[2], Image = p[3] });
                else if (p.Length == 3 && names.Add(p[2])) a.Loaded.Add(new LoadedModule { Name = p[2], Image = p[2] });
            }
        }
    }

    public static class Cdb
    {
        public const string MsSymbols = "https://msdl.microsoft.com/download/symbols";
        public const string WinDbgCache = @"C:\ProgramData\Dbg\sym";

        // the usual places (Windows SDK / WDK Debugging Tools), then PATH; a path from Settings first
        public static string Find(string configured)
        {
            var c = new List<string>();
            if (!string.IsNullOrWhiteSpace(configured)) c.Add(configured.Trim().Trim('"'));
            foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
                if (!string.IsNullOrEmpty(pf)) c.Add(Path.Combine(pf, @"Windows Kits\10\Debuggers\x64\cdb.exe"));
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { if (d.Trim().Length > 0) c.Add(Path.Combine(d.Trim().Trim('"'), "cdb.exe")); } catch { }
            foreach (var x in c) try { if (File.Exists(x)) return x; } catch { }
            return null;
        }

        // never a server in test mode, whatever the setting says
        public static string SymbolPath(bool download, string cache, string extraLocalStore)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(extraLocalStore) && Directory.Exists(extraLocalStore)) parts.Add("srv*" + extraLocalStore);
            parts.Add("srv*" + cache + (download && !Paths.TestMode ? "*" + MsSymbols : ""));
            return string.Join(";", parts);
        }
        public const string Commands = "!analyze -v; .echo HALLOW_LM_BEGIN; lm n; .echo HALLOW_LM_END; q";
        public static string Arguments(string dump, string symPath) { return Arguments(dump, symPath, Commands); }
        public static string Arguments(string dump, string symPath, string commands) { return "-z \"" + dump + "\" -y \"" + symPath + "\" -c \"" + commands + "\""; }

        // runs cdb on one dump; returns its whole output (null + error on failure). Low priority, time limit, cancellable.
        public static string Run(string cdb, string dump, string symPath, int timeoutMs, Func<bool> cancel, out string error) { return Run(cdb, dump, symPath, Commands, timeoutMs, cancel, out error); }
        // v1.3: the same, with other read-only commands (the "more" pass: lmvm, !thread, .cxr + kn - see CdbMore.Commands)
        public static string Run(string cdb, string dump, string symPath, string commands, int timeoutMs, Func<bool> cancel, out string error)
        {
            error = null;
            if (commands == null || commands.IndexOf('"') >= 0) { error = "Nothing to run."; return null; }
            if (Snap.On) { error = "not in --snap"; return null; }
            if (cdb == null || !File.Exists(cdb)) { error = "cdb.exe isn't installed."; return null; }
            if (!File.Exists(dump)) { error = "The dump file is gone."; return null; }
            var psi = new ProcessStartInfo(cdb, Arguments(dump, symPath, commands)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(dump) };
            foreach (var v in new[] { "_NT_SYMBOL_PATH", "_NT_ALT_SYMBOL_PATH", "_NT_SYMCACHE_PATH", "_NT_EXECUTABLE_IMAGE_PATH", "_NT_SOURCE_PATH" }) psi.EnvironmentVariables.Remove(v);
            Process p = null;
            try
            {
                p = Process.Start(psi);
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                try { p.StandardInput.Close(); } catch { }   // nothing to type: if cdb ever waits for input it gets end-of-file and quits
                var outTask = p.StandardOutput.ReadToEndAsync(); var errTask = p.StandardError.ReadToEndAsync();
                var sw = Stopwatch.StartNew();
                while (!p.WaitForExit(250))
                {
                    if ((cancel != null && cancel()) || sw.ElapsedMilliseconds > timeoutMs)
                    {
                        try { p.Kill(); } catch { }
                        p.WaitForExit(5000);
                        error = cancel != null && cancel() ? "Stopped." : "The analysis took longer than " + (timeoutMs / 60000) + " minutes and was stopped. Details: cdb timed out.";
                        return null;
                    }
                }
                p.WaitForExit();
                var text = outTask.Result; try { errTask.Wait(2000); } catch { }
                return text;
            }
            catch (Exception e) { error = "The analysis couldn't run. Details: cdb: " + Crash.NoPaths(e.Message); return null; }
            finally { if (p != null) p.Dispose(); }
        }

        // the cached output for a dump (analysis\<dump>.cdb.txt)
        public static string CacheFile(string dumpName) { return Path.Combine(Paths.Analysis, dumpName + ".cdb.txt"); }
        // v1.3: the "more" pass's output (analysis\<dump>.more.txt)
        public static string MoreFile(string dumpName) { return Path.Combine(Paths.Analysis, dumpName + ".more.txt"); }
    }
}
