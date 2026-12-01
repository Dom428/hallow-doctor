// Hallow Doctor 1.3 - more from cdb: a second, small read-only pass per dump, built from what !analyze said:
//   lmvm <blamed module>      its version, build date and company (from the dump's image header / version resource)
//   !thread                   the faulting thread's own stack - only when !analyze showed just the bugcheck's stack
//   .cxr / .trap <addr>; kn   the stack at the saved exception context or trap frame !analyze names (or the bugcheck's own
//                             parameters hold: 0x7E arg 4, 0x3B arg 3, 0x8E arg 3), then .cxr to reset
// Every name and address that goes into the command line is checked first (module names: letters, digits, _ . -; addresses: hex).
// Output: analysis\<dump>.more.txt, parsed into DumpMore and said in plain words on the Dumps page and in the report.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowDoctor
{
    public class ModuleFacts
    {
        public string Name, Image, FileVersion, ProductVersion, Company, Description; public DateTime? Built; public bool Reproducible;
    }
    public class ThreadFacts { public string Process, Source; public int? Processor; public List<string> Frames = new List<string>(); }
    public class DumpMore { public ModuleFacts Module; public ThreadFacts Thread, Context; }

    public static class CdbMore
    {
        static readonly Regex SafeModule = new Regex(@"^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,63}$");
        static readonly Regex SafeContext = new Regex(@"^\.(cxr|trap) 0x[0-9a-f]{8,16}$", RegexOptions.IgnoreCase);

        // the commands for the second pass, or null when there's nothing more to ask
        public static string Commands(DumpAnalysis a)
        {
            if (a == null || !a.Ok) return null;
            var parts = new List<string>();
            var mod = a.FaultModule;
            if (mod != null && SafeModule.IsMatch(mod)) parts.Add(".echo HALLOW_LMVM_BEGIN; lmvm " + mod + "; .echo HALLOW_LMVM_END");
            if (a.BugcheckStack)
            {
                parts.Add(".echo HALLOW_THREAD_BEGIN; !thread; .echo HALLOW_THREAD_END");
                if (a.ContextCmd != null && SafeContext.IsMatch(a.ContextCmd)) parts.Add(".echo HALLOW_CXR_BEGIN; " + a.ContextCmd + "; kn 20; .cxr; .echo HALLOW_CXR_END");
            }
            if (parts.Count == 0) return null;
            parts.Add("q");
            return string.Join("; ", parts);
        }

        static string Section(string text, string name)
        {
            var b = new Regex("^HALLOW_" + name + "_BEGIN", RegexOptions.Multiline).Match(text); if (!b.Success) return null;   // the marker is also in cdb's echo of the command line, never at a line start
            var e = new Regex("^HALLOW_" + name + "_END", RegexOptions.Multiline).Match(text, b.Index + 1);
            return text.Substring(b.Index, (e.Success ? e.Index : text.Length) - b.Index);
        }
        static string Line(string s, string label)
        {
            var m = Regex.Match(s, @"^\s*" + Regex.Escape(label) + @":[ \t]*(.*?)[ \t]*\r?$", RegexOptions.Multiline);
            return m.Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : null;
        }

        public static DumpMore Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var r = new DumpMore();
            var lm = Section(text, "LMVM"); if (lm != null) r.Module = Lmvm(lm);
            var th = Section(text, "THREAD"); if (th != null) r.Thread = Thread(th);
            var cx = Section(text, "CXR"); if (cx != null) r.Context = Kn(cx);
            return r.Module == null && r.Thread == null && r.Context == null ? null : r;
        }

        // lmvm: the module line, then "Image name:", "Timestamp:", "File version:", and (when the version resource is in the dump)
        // "CompanyName:" / "FileDescription:" under "Information from resource tables:"
        public static ModuleFacts Lmvm(string s)
        {
            var mod = Regex.Match(s, @"^[0-9a-f]{8}`[0-9a-f]{8}\s+[0-9a-f]{8}`[0-9a-f]{8}\s+(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (!mod.Success) return null;
            var m = new ModuleFacts { Name = mod.Groups[1].Value, Image = Line(s, "Image name") };
            var fv = Line(s, "File version") ?? Line(s, "FileVersion"); if (fv != null) m.FileVersion = fv.Split(' ')[0];
            var pv = Line(s, "Product version") ?? Line(s, "ProductVersion"); if (pv != null) m.ProductVersion = pv.Split(' ')[0];
            m.Company = Line(s, "CompanyName"); m.Description = Line(s, "FileDescription");
            var ts = Line(s, "Timestamp");
            if (ts != null)
            {
                if (ts.IndexOf("reproducible build", StringComparison.OrdinalIgnoreCase) >= 0) m.Reproducible = true;
                else
                {
                    var d = Regex.Match(ts, @"^\w{3}\s+(\w{3})\s+(\d{1,2})\s+(\d{1,2}:\d{2}:\d{2})\s+(\d{4})"); DateTime t;
                    if (d.Success && DateTime.TryParseExact(d.Groups[1].Value + " " + d.Groups[2].Value + " " + d.Groups[4].Value + " " + d.Groups[3].Value, "MMM d yyyy H:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) m.Built = t;
                    else
                    {
                        var h = Regex.Match(ts, @"\b([0-9A-Fa-f]{8})\b"); uint secs;
                        if (h.Success && uint.TryParse(h.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out secs) && secs > 0)
                            m.Built = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(secs).ToLocalTime();
                    }
                    if (m.Built.HasValue && (m.Built.Value.Year < 1995 || m.Built.Value > Fmt.Now.AddDays(2))) { m.Built = null; m.Reproducible = true; }   // a hash, not a date
                }
            }
            if (m.Image == null && m.Name != null) m.Image = m.Name;
            return m;
        }

        // !thread: "THREAD ffff...  Cid ...  RUNNING on processor 3", "Owning Process ...  Image:  System", then the stack under "Child-SP"
        public static ThreadFacts Thread(string s)
        {
            var t = new ThreadFacts { Source = "!thread" };
            var p = Regex.Match(s, @"RUNNING on processor (\d+)"); int n; if (p.Success && int.TryParse(p.Groups[1].Value, out n)) t.Processor = n;
            var img = Regex.Match(s, @"^\s*Owning Process\s+\S+\s+Image:\s+(\S+)", RegexOptions.Multiline); if (img.Success) t.Process = img.Groups[1].Value;
            var i = s.IndexOf("Child-SP", StringComparison.Ordinal);
            if (i >= 0)
                foreach (var raw in s.Substring(i).Split('\n').Skip(1))
                {
                    var l = raw.TrimEnd('\r'); if (l.Trim().Length == 0) { if (t.Frames.Count > 0) break; continue; }
                    var k = l.LastIndexOf(" : ", StringComparison.Ordinal); if (k < 0) break;
                    var f = l.Substring(k + 3).Trim(); if (f.Length > 0) t.Frames.Add(f);
                    if (t.Frames.Count >= 12) break;
                }
            return t.Frames.Count == 0 && t.Process == null ? null : t;
        }

        // .cxr / .trap then "kn": " # Child-SP          RetAddr               Call Site" / "00 ffffb009`0052ee90 fffff800`cf48d278     pshield+0x1a2b"
        public static ThreadFacts Kn(string s)
        {
            var t = new ThreadFacts { Source = s.IndexOf(".trap", StringComparison.OrdinalIgnoreCase) >= 0 ? ".trap" : ".cxr" };
            foreach (Match m in Regex.Matches(s, @"^\s*[0-9a-f]{2,3}\s+[0-9a-f]{8}`[0-9a-f]{8}\s+[0-9a-f]{8}`[0-9a-f]{8}\s+(\S.*?)\s*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            {
                t.Frames.Add(m.Groups[1].Value); if (t.Frames.Count >= 12) break;
            }
            return t.Frames.Count == 0 ? null : t;
        }

        // the first third-party module on a stack (null = only Windows' own code)
        public static ModInfo FirstThird(IEnumerable<string> frames, DumpAnalysis d, IFileFacts facts)
        {
            foreach (var f in frames ?? new string[0])
            {
                var mod = PatternFinder.FrameModule(f); if (mod == null) continue;
                var lm = d.Loaded.FirstOrDefault(x => x.Name.Equals(mod, StringComparison.OrdinalIgnoreCase));
                var info = Modules.Classify(mod, lm != null ? lm.Image : mod, facts);
                if (!info.Windows) return info;
            }
            return null;
        }

        // ---------------------------------------------------------------- plain words
        public static string ModuleWords(ModuleFacts m, ModInfo info)
        {
            if (m == null) return null;
            var parts = new List<string>();
            var who = m.Company ?? (info != null && info.Windows ? "Microsoft (part of Windows)" : info != null && info.Vendor != "Unknown vendor" ? info.Vendor : null);
            parts.Add(who != null ? "from " + who : "maker not in the dump");
            parts.Add(m.FileVersion != null ? "version " + m.FileVersion : "version not in the dump");
            if (m.Built.HasValue) parts.Add("built " + Fmt.Date(m.Built) + " (" + Fmt.Ago(m.Built) + ")");
            else if (m.Reproducible) parts.Add("no build date (it carries a build hash instead, as Windows' own files do)");
            return (m.Image ?? m.Name) + ": " + string.Join(", ", parts) + ".";
        }
        public static string ThreadWords(ThreadFacts t, DumpAnalysis d, IFileFacts facts) { return ThreadWords(t, d, facts, true); }
        // lead = start with which stack it is (the report); the window has that in the row's label
        public static string ThreadWords(ThreadFacts t, DumpAnalysis d, IFileFacts facts, bool lead)
        {
            if (t == null) return null;
            var third = FirstThird(t.Frames, d, facts);
            var where = t.Source == "!thread" ? "The faulting thread's own stack" : "At the saved " + (t.Source == ".trap" ? "trap frame" : "exception context");
            var who = t.Process != null ? "process " + t.Process + (t.Processor.HasValue ? ", processor " + t.Processor : "") : t.Processor.HasValue ? "processor " + t.Processor : null;
            var what = third != null ? "third-party code on it - " + third.Image + " (" + third.Vendor + (third.Category == "anticheat" && third.Vendor.IndexOf("anti-cheat", StringComparison.OrdinalIgnoreCase) < 0 ? ", anti-cheat" : "") + ")."
                : "only Windows' own code on it.";
            if (lead) return where + (who != null ? " (" + who + ")" : "") + ": " + what;
            return char.ToUpperInvariant(what[0]) + what.Substring(1).TrimEnd('.') + (who != null ? " (" + who + ")" : "") + ".";
        }
        public static List<string> Words(DumpAnalysis d, IFileFacts facts)
        {
            var l = new List<string>(); if (d == null || d.More == null) return l;
            if (d.More.Module != null)
            {
                var lm = d.Loaded.FirstOrDefault(x => x.Name.Equals(d.More.Module.Name, StringComparison.OrdinalIgnoreCase));
                var info = Modules.Classify(d.More.Module.Name, d.More.Module.Image ?? (lm != null ? lm.Image : d.ImageName), facts);
                l.Add("Blamed module " + ModuleWords(d.More.Module, info));
            }
            if (d.More.Context != null) l.Add(ThreadWords(d.More.Context, d, facts));
            if (d.More.Thread != null) l.Add(ThreadWords(d.More.Thread, d, facts));
            return l;
        }
        // every extra frame the second pass found (the pattern finder counts third-party code there as "on the stack")
        public static IEnumerable<string> Frames(DumpAnalysis d)
        {
            if (d == null || d.More == null) return new string[0];
            return (d.More.Context != null ? d.More.Context.Frames : new List<string>()).Concat(d.More.Thread != null ? d.More.Thread.Frames : new List<string>());
        }
    }
}
