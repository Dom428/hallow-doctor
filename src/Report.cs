// Hallow Doctor - the report you can save or paste when asking for help: Markdown (reads fine as plain text too). It names codes,
// drivers and modules, never paths or people: user folders, the user name, the PC's name, account SIDs and e-mail addresses are
// scrubbed at the end.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowDoctor
{
    public static class Fmt
    {
        public static DateTime Now = DateTime.Now;   // --snap / tests fix it
        public static string Date(DateTime? t) { return t.HasValue ? t.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "-"; }
        public static string When(DateTime? t) { return t.HasValue ? t.Value.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture) : "-"; }
        public static string Time(DateTime? t) { return t.HasValue ? t.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "-"; }
        public static string Ago(DateTime? t)
        {
            if (!t.HasValue) return "-";
            var d = (Now.Date - t.Value.Date).TotalDays;
            if (d < 1) return "today"; if (d < 2) return "yesterday"; if (d < 31) return (int)d + " days ago";
            if (d < 365) { var mo = Math.Max(1, (int)(d / 30.4)); return mo + (mo == 1 ? " month ago" : " months ago"); } return (int)(d / 365) + (d < 730 ? " year ago" : " years ago");
        }
        public static string Count(int n, string one) { return n + " " + (n == 1 ? one : one.EndsWith("s") || one.EndsWith("sh") || one.EndsWith("ch") ? one + "es" : one + "s"); }
        public static string Size(long b)
        {
            if (b <= 0) return "-";
            if (b < 1000L * 1000 * 1000) return (b / 1e6).ToString("0", CultureInfo.InvariantCulture) + " MB";
            if (b < 1000L * 1000 * 1000 * 1000) return (b / 1e9).ToString("0", CultureInfo.InvariantCulture) + " GB";
            return (b / 1e12).ToString("0.#", CultureInfo.InvariantCulture) + " TB";
        }
    }

    public class ScrubContext
    {
        public string UserName, MachineName, UserProfile;
        public static ScrubContext Current() { return new ScrubContext { UserName = Environment.UserName, MachineName = Environment.MachineName, UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }; }
    }

    public static class Report
    {
        // paths and people out
        public static string Scrub(string s, ScrubContext c)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            if (c != null && !string.IsNullOrEmpty(c.UserProfile) && c.UserProfile.Length > 3) s = Regex.Replace(s, Regex.Escape(c.UserProfile), "%USERPROFILE%", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?i)\b([A-Z]):\\(?:Users|Documents and Settings)\\(?!Public\\|Default\\|All Users\\|<user>)[^\\/:*?""<>|\r\n]+", "$1:\\Users\\<user>");
            s = Regex.Replace(s, @"\\\\[A-Za-z0-9_.$\-]+\\[^\s""<>|]+", "<network path>");
            s = Regex.Replace(s, @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", "<email>");
            s = Regex.Replace(s, @"\bS-1-(?:5-21|12-1)(?:-\d+){2,}\b", "<sid>", RegexOptions.IgnoreCase);   // v1.2: user / account SIDs (S-1-5-18 and friends are no one's)
            if (c != null && !string.IsNullOrEmpty(c.MachineName) && c.MachineName.Length >= 2) s = Regex.Replace(s, @"(?<![A-Za-z0-9])" + Regex.Escape(c.MachineName) + @"(?![A-Za-z0-9])", "<pc>", RegexOptions.IgnoreCase);
            if (c != null && !string.IsNullOrEmpty(c.UserName) && c.UserName.Length >= 2) s = Regex.Replace(s, @"(?<![A-Za-z0-9])" + Regex.Escape(c.UserName) + @"(?![A-Za-z0-9])", "<user>", RegexOptions.IgnoreCase);
            return s;
        }

        static string Esc(string s) { return (s ?? "").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " "); }

        public static string Build(State s, List<Step> steps, string windows, ScrubContext ctx) { return Build(s, steps, windows, ctx, null); }
        public static string Build(State s, List<Step> steps, string windows, ScrubContext ctx, IFileFacts facts)
        {
            var f = s.F ?? new Findings(); var p = s.P ?? new PatternResult(); var h = s.H;
            var sb = new StringBuilder();
            sb.AppendLine("# Hallow Doctor report");
            sb.AppendLine();
            sb.AppendLine("Made " + Fmt.When(Fmt.Now) + " by Hallow Doctor " + Program.Version + (string.IsNullOrEmpty(windows) ? "" : " on " + windows) + ". Looked at the last " + s.DaysBack + " days.");
            sb.AppendLine();
            sb.AppendLine("## Summary");
            sb.AppendLine();
            sb.AppendLine("- Blue screens: " + f.BlueScreens + (f.BlueScreens > 0 ? " (" + string.Join(", ", f.Incidents.Where(i => i.BlueScreen).GroupBy(i => Bugchecks.Hex(i.Code)).Select(g => g.Key + (g.Count() > 1 ? " x" + g.Count() : ""))) + ")" : ""));
            sb.AppendLine("- Unexpected shutdowns without a dump: " + f.HardShutdowns);
            sb.AppendLine("- Crash dumps copied: " + s.DumpFiles.Count + ", analysed: " + s.Dumps.Count(d => d.Ok));
            if (s.MemDump != null && !s.HasMinidumps) sb.AppendLine("- Memory dump (MEMORY.DMP): " + Fmt.Size(s.MemDump.Size) + " from " + Fmt.When(s.MemDump.Written) + (s.MemDump.Copied ? ", copied (kept on this PC)" : ", not copied"));
            sb.AppendLine("- Hardware errors (WHEA): " + f.Whea.Count + (f.Whea.Count > 0 ? " (" + f.Whea.Count(w => w.Fatal) + " fatal)" : ""));
            var mt = f.LastMemTest; sb.AppendLine("- Windows Memory Diagnostic: " + (mt == null ? "no result found" : (mt.Passed == true ? "passed" : mt.Passed == false ? "FOUND ERRORS" : mt.Result) + " on " + Fmt.Date(mt.Time)));
            if (p.Top != null) sb.AppendLine("- Verdict (" + p.Top.Confidence.ToLowerInvariant() + "): " + p.Top.Title.Replace("\u2192", "->"));
            sb.AppendLine();

            sb.AppendLine("## Crash timeline");
            sb.AppendLine();
            if (f.Incidents.Count == 0) sb.AppendLine("No blue screens or unexpected shutdowns found.");
            else
            {
                sb.AppendLine("| When (restart) | What | Code | Dump |");
                sb.AppendLine("|---|---|---|---|");
                foreach (var i in f.Incidents.OrderByDescending(x => x.Time))
                    sb.AppendLine("| " + Fmt.When(i.Time) + " | " + Esc(i.BlueScreen ? "Blue screen - " + i.Info.Name : i.Title) + " | " + (i.BlueScreen ? Bugchecks.Hex(i.Code) : "-") + " | " + (i.DumpFile != null ? Esc(i.DumpFile) : i.BlueScreen ? "not saved" : "no dump: power loss or hard freeze") + " |");
            }
            // v1.2: crash-free days, the changes you marked, the newest crash next to the earlier ones
            var free = Streak.Current(f, Fmt.Now);
            if (free.HasValue) { sb.AppendLine(); sb.AppendLine("Crash-free for " + Streak.DaysText(free.Value) + " since the last crash (longest gap: " + Streak.DaysText(Streak.Longest(f, Fmt.Now)) + ")."); }
            var marks = (s.Changes ?? new List<ChangeMark>()).Where(m => m != null).OrderBy(m => m.When).ToList();
            if (marks.Count > 0)
            {
                sb.AppendLine(); sb.AppendLine("### Changes made (before / after)"); sb.AppendLine();
                // 1.6: with the verdict - your own words go through the same scrubbing as everything else (at the end)
                var help = new DidItHelp(f, s.Dumps, h == null ? null : h.StabilityHistory, s.DaysBack, facts, Fmt.Now);
                foreach (var m in marks)
                {
                    var v = help.Judge(m, marks);
                    sb.AppendLine("- " + (m.When == DateTime.MinValue ? "no date" : Fmt.When(m.When)) + ": " + Esc(m.Text) + (m.KindName != null ? " (" + m.KindName + ")" : "") + (m.UndoneWhen.HasValue ? " - undone " + Fmt.When(m.UndoneWhen) : ""));
                    if (v.Facts.Length > 0) sb.AppendLine("  - " + v.Facts.Replace(" \u00B7 ", "; ") + ".");
                    sb.AppendLine("  - Did it help? " + v.Headline + ". " + Esc(v.Text));
                    foreach (var n in v.Notes) sb.AppendLine("  - " + Esc(n));
                }
            }
            if (p.Latest != null && !p.Latest.First && p.Latest.Lines.Count > 0)
            {
                sb.AppendLine(); sb.AppendLine("### The newest crash compared with the earlier ones (" + Fmt.When(p.Latest.Crash.Time) + ")"); sb.AppendLine();
                foreach (var l in p.Latest.Lines) sb.AppendLine("- " + l);
            }
            sb.AppendLine();

            if (s.Dumps.Count > 0)
            {
                sb.AppendLine("## Dump analysis (cdb !analyze -v)");
                sb.AppendLine();
                foreach (var d in s.Dumps.OrderByDescending(x => x.CrashTime ?? DateTime.MinValue))
                {
                    sb.AppendLine("### " + (d.CrashTime.HasValue ? Fmt.When(d.CrashTime) : d.DumpFile) + " - " + (d.Ok ? Bugchecks.Hex(d.Code) + " " + (d.BugcheckName ?? d.Info.Name) : "not analysed"));
                    sb.AppendLine();
                    if (!d.Ok) { sb.AppendLine("- " + Esc(d.Error)); sb.AppendLine(); continue; }
                    sb.AppendLine("- Dump: " + Esc(d.DumpFile) + (d.MiniDump ? " (small memory dump)" : ""));
                    sb.AppendLine("- In plain words: " + d.Info.Plain);
                    if (d.Args.Length == 4) sb.AppendLine("- Parameters: " + string.Join(", ", d.Args));
                    sb.AppendLine("- Faulting module: " + Esc(d.FaultModule ?? "-") + (d.ImageName != null ? " (" + Esc(d.ImageName) + (d.ImageVersion != null ? " " + Esc(d.ImageVersion) : "") + ")" : ""));
                    if (d.ProcessName != null) sb.AppendLine("- Process: " + Esc(d.ProcessName));
                    if (d.FailureBucket != null) sb.AppendLine("- Failure bucket: " + Esc(d.FailureBucket));
                    if (d.StackTop.Count > 0) { sb.AppendLine("- Stack top:"); sb.AppendLine(); sb.AppendLine("```"); foreach (var fr in d.StackTop.Take(6)) sb.AppendLine(fr); sb.AppendLine("```"); }
                    if (!d.Symbolized) sb.AppendLine("- Note: without symbols the function names are missing; the module names still count.");
                    // v1.3: more from cdb (lmvm, !thread / .cxr)
                    if (d.More != null)
                    {
                        foreach (var l in CdbMore.Words(d, facts)) sb.AppendLine("- " + Esc(l));
                        foreach (var t in new[] { d.More.Context, d.More.Thread })
                            if (t != null && t.Frames.Count > 0) { sb.AppendLine(); sb.AppendLine("```"); sb.AppendLine("(" + t.Source + ")"); foreach (var fr in t.Frames.Take(8)) sb.AppendLine(fr); sb.AppendLine("```"); }
                    }
                    sb.AppendLine("- Modules loaded: " + d.Loaded.Count + ", recently unloaded: " + d.Unloaded.Count);
                    sb.AppendLine();
                }
            }

            sb.AppendLine("## Pattern finder");
            sb.AppendLine();
            foreach (var v in p.Verdicts) { sb.AppendLine("**" + v.Confidence + ": " + v.Title.Replace("\u2192", "->") + "**"); sb.AppendLine(); sb.AppendLine(v.Body); sb.AppendLine(); }
            Action<string, List<Suspect>, bool> table = (title, list, counts) =>
            {
                if (list.Count == 0) return;
                sb.AppendLine("### " + title); sb.AppendLine();
                sb.AppendLine("| Driver | From | Kind | In crashes | On this PC now |"); sb.AppendLine("|---|---|---|---|---|");
                foreach (var x in list) sb.AppendLine("| " + Esc(x.Info.Image) + " | " + Esc(x.Info.Vendor) + " | " + Esc(x.Info.CategoryText) + " | " + (x.Loaded > 0 ? x.Loaded + "/" + x.Of + " loaded" : x.Unloaded > 0 ? x.Unloaded + "/" + x.Of + " unloaded" : x.Installed != null ? "installed " + Fmt.Date(x.Installed.Time) : "-") + (x.OnStack > 0 ? ", on stack " + x.OnStack : "") + " | " + (x.Info.OnDisk == true ? "yes" : x.Info.OnDisk == false ? "no" : "?") + " |");
                sb.AppendLine();
            };
            table("On the crashing stack (third-party)", p.Stack, true);
            table("Loaded in every crash (third-party)", p.Every, true);
            table("Recently unloaded in every crash (third-party)", p.UnloadedEvery, true);
            table("Loaded in some crashes only (third-party)", p.Sometimes, true);
            table("Kernel drivers installed in the 2 weeks before the first crash", p.RecentInstalls, true);
            // v1.3: driver age; anti-cheat named as anti-cheat, information only
            if (p.Aged.Count > 0)
            {
                sb.AppendLine("### Driver age (third-party drivers seen in the crashes)"); sb.AppendLine();
                sb.AppendLine("| Driver | From | Date on this PC | Version | Old (> " + DriverAges.OldYears + " years) |"); sb.AppendLine("|---|---|---|---|---|");
                foreach (var x in p.Aged) sb.AppendLine("| " + Esc(x.Info.Image) + " | " + Esc(x.Info.Vendor) + (x.Info.Category == "anticheat" ? " (anti-cheat)" : "") + " | " + (x.Age.Date.HasValue ? Fmt.Date(x.Age.Date) : "-") + " | " + Esc(x.Age.Version ?? "-") + " | " + (x.Old ? "yes" : "no") + " |");
                sb.AppendLine();
            }
            var ac = p.Every.Concat(p.UnloadedEvery).Concat(p.Sometimes).Concat(p.Stack).Where(x => x.Info.Category == "anticheat").Select(x => x.Info.Vendor).Distinct().ToList();
            if (ac.Count > 0) { sb.AppendLine("Anti-cheat seen in the crashes: " + Esc(string.Join(", ", ac)) + ". Information only - Hallow Doctor never removes, disables or touches anti-cheat or game files."); sb.AppendLine(); }

            sb.AppendLine("## Health");
            sb.AppendLine();
            if (h == null) sb.AppendLine("Not read.");
            else
            {
                if (h.Bios != null) sb.AppendLine("- BIOS: " + Esc(h.Bios.Version) + ", " + Fmt.Date(h.Bios.Date) + (h.Bios.Board != null ? " (" + Esc(h.Bios.Board) + ")" : "") + (h.BiosOld ? " - more than a year old" : ""));
                sb.AppendLine("- RAM: " + HealthParse.RamWords(h.Ram) + (h.Ram != null && h.Ram.PartNumber != null ? " Part number " + Esc(h.Ram.PartNumber) + "." : ""));
                if (h.Ram != null) sb.AppendLine("- EXPO / XMP: " + HealthParse.ProfileHint(h.Ram));
                foreach (var d in h.Disks) sb.AppendLine("- Disk " + Esc(d.Model) + " (" + d.Bus + (d.Media != null ? " " + d.Media : "") + ", " + Fmt.Size(d.Size) + "): " + HealthParse.DiskWords(d) + (d.CountersNeedAdmin && d.Source == "Windows storage health" ? " (wear / temperature need admin to read)" : ""));
                if (s.Smart != null) foreach (var d in s.Smart.Disks) sb.AppendLine("- SATA SMART " + Esc(d.Model) + ": " + SmartParse.Words(d) + (d.Warning ? " - NEEDS ATTENTION" : ""));   // v1.3
                if (h.Stability.HasValue) sb.AppendLine("- Reliability Monitor stability index: " + h.Stability.Value.ToString("0.0", CultureInfo.InvariantCulture) + " / 10 (" + Fmt.Date(h.StabilityTime) + ")");
                if (h.StabilityRead || h.Stability.HasValue) sb.AppendLine("- Stability index over the last " + s.DaysBack + " days: " + StabilityHistory.Words(h.StabilityRead, h.StabilityHistory, StabilityHistory.Marks(f.Incidents), Fmt.Now.AddDays(-s.DaysBack), Fmt.Now));   // 1.5
            }
            if (f.Whea.Count > 0)   // v1.3: decoded WHEA records
            {
                sb.AppendLine("- Hardware errors (WHEA), decoded:");
                foreach (var g in f.Whea.GroupBy(w => w.Plain).OrderByDescending(k => k.Count())) sb.AppendLine("  - " + g.Count() + " x " + Esc(g.Key) + ", last " + Fmt.When(g.Max(w => w.Time)));
                foreach (var l in WheaDecode.Summary(f.Whea)) sb.AppendLine("  - " + Esc(l));
            }
            var kern = f.Drivers.Where(d => d.Kernel && d.Time >= Fmt.Now.AddDays(-30)).ToList();
            sb.AppendLine("- Kernel drivers installed in the last 30 days: " + kern.Count + (kern.Count > 0 ? " (" + string.Join(", ", kern.Select(d => d.ImageFile).Distinct(StringComparer.OrdinalIgnoreCase).Take(15)) + ")" : ""));
            sb.AppendLine();

            sb.AppendLine("## Next steps");
            sb.AppendLine();
            foreach (var st in steps) sb.AppendLine("- [" + (st.Done ? "x" : " ") + "] " + st.Title + " - " + st.Body);
            sb.AppendLine();
            if (s.IncludeDrivers) sb.Append(DriverList.Appendix(s.Drivers, s.AllDrivers));   // 1.5: the optional driver list, for forums that ask
            sb.AppendLine("---");
            sb.AppendLine("Hallow Doctor is not WinDbg: it reads what Windows and cdb report and looks for patterns. Confidence words are honest guesses, not proof. User folders, the user name and the PC's name were removed from this report.");
            return Scrub(sb.ToString(), ctx);
        }
    }
}
