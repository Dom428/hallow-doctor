// Hallow Doctor - the pattern finder: what the analysed crashes have in common.
//   - third-party drivers loaded in EVERY crash, only in some, and recently unloaded in every crash (anti-cheat comes and goes)
//   - third-party code on the stack or named as the faulting module
//   - kernel drivers installed shortly before the first crash (System event 7045)
//   - WHEA hardware errors and unexpected shutdowns without a dump
// and verdicts in honest words: "Likely" / "Possible" / "Weak hint". A driver loaded in every crash is a suspect, not proof - on most
// PCs dozens of drivers are loaded in every crash; risk categories (emulator hypervisors, anti-cheat, VPN filters ...) order them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowDoctor
{
    public class Suspect
    {
        public ModInfo Info; public int Loaded, Unloaded, OnStack, Of; public bool Faulting; public DriverInstall Installed; public int Score;
        public DriverAge Age;   // v1.3: the driver's date / version on this PC (driver package or file), for drivers seen in crashes
        public bool Old { get { return DriverAges.IsOld(Age, Fmt.Now); } }
        public bool SeenInCrash { get { return Loaded + Unloaded + OnStack > 0; } }
        // v1.3: anti-cheat is named as anti-cheat even when the vendor's name doesn't say so
        public string Label { get { return Info.Vendor + (Info.Category == "anticheat" && Info.Vendor.IndexOf("anti-cheat", StringComparison.OrdinalIgnoreCase) < 0 ? " anti-cheat" : "") + " (" + Info.Image + ")"; } }
    }
    public class Verdict
    {
        public string Kind, Confidence, Title, Body; public List<string> Names = new List<string>();
        public int Weight { get { return Confidence == "Likely" ? 3 : Confidence == "Possible" ? 2 : 1; } }
    }
    public class PatternResult
    {
        public int Dumps; public List<Suspect> Every = new List<Suspect>(), Sometimes = new List<Suspect>(), UnloadedEvery = new List<Suspect>(), Stack = new List<Suspect>(), RecentInstalls = new List<Suspect>();
        public List<Verdict> Verdicts = new List<Verdict>();
        public int WindowsOwnFaults, DistinctPlaces, MemoryKind; public List<string> Codes = new List<string>(); public List<string> Places = new List<string>();
        public Verdict Top { get { return Verdicts.FirstOrDefault(); } }
        public Comparison Latest;   // v1.2: the newest crash next to the earlier ones
        // v1.3: third-party drivers seen in crashes (loaded, unloaded or on the stack) with their date on this PC, oldest first
        public List<Suspect> Aged = new List<Suspect>();
        public List<Suspect> OldDrivers { get { return Aged.Where(s => s.Old).ToList(); } }
        // the drivers worth acting on, most likely first
        public List<Suspect> TopSuspects(int n)
        {
            return Stack.Concat(Every.Where(s => s.Info.Risk >= 1)).Concat(UnloadedEvery.Where(s => s.Info.Risk >= 1)).Concat(RecentInstalls)
                .GroupBy(s => s.Info.Vendor).Select(g => g.OrderByDescending(s => s.OnStack).ThenByDescending(s => s.Loaded + s.Unloaded).ThenByDescending(s => s.Score).First()).OrderByDescending(s => s.OnStack > 0 || s.Loaded + s.Unloaded > 0).ThenByDescending(s => s.Score).Take(n).ToList();   // seen in a crash beats "only installed recently"
        }
    }

    public static class PatternFinder
    {
        public static PatternResult Find(List<DumpAnalysis> dumps, Findings f, IFileFacts facts)
        {
            f = f ?? new Findings();
            var r = new PatternResult();
            var ok = (dumps ?? new List<DumpAnalysis>()).Where(d => d.Ok).OrderBy(d => d.CrashTime ?? DateTime.MaxValue).ToList();
            var withMods = ok.Where(d => d.Loaded.Count > 0).ToList();
            r.Dumps = ok.Count; int n = withMods.Count;
            var all = new Dictionary<string, Suspect>();
            Func<string, string, Suspect> get = (name, image) =>
            {
                var key = Modules.Key(image ?? name); Suspect s;
                if (!all.TryGetValue(key, out s)) { s = new Suspect { Info = Modules.Classify(name, image, facts), Of = n }; all[key] = s; }
                return s;
            };
            foreach (var d in withMods)
            {
                var here = new HashSet<string>();
                foreach (var m in d.Loaded) { var s = get(m.Name, m.Image); if (s.Info.Windows) continue; if (here.Add(s.Info.Key)) s.Loaded++; }
                var gone = new HashSet<string>();
                foreach (var u in d.Unloaded) { var s = get(u, u); if (s.Info.Windows || here.Contains(s.Info.Key)) continue; if (gone.Add(s.Info.Key)) s.Unloaded++; }
                // the stack and the faulting module
                var onStack = new HashSet<string>();
                foreach (var frame in d.StackTop.Concat(CdbMore.Frames(d)))   // v1.3: + the faulting thread's own stack / the saved context's
                {
                    var mod = FrameModule(frame); if (mod == null) continue;
                    var lm = d.Loaded.FirstOrDefault(x => x.Name.Equals(mod, StringComparison.OrdinalIgnoreCase));
                    var s = get(mod, lm != null ? lm.Image : mod);
                    if (!s.Info.Windows && onStack.Add(s.Info.Key)) s.OnStack++;
                }
                var fm = d.FaultModule;
                if (fm != null)
                {
                    var lm = d.Loaded.FirstOrDefault(x => x.Name.Equals(fm, StringComparison.OrdinalIgnoreCase));
                    var s = get(fm, lm != null ? lm.Image : (d.ImageName ?? fm));
                    if (s.Info.Windows) r.WindowsOwnFaults++;
                    else { s.Faulting = true; if (onStack.Add(s.Info.Key)) s.OnStack++; }
                }
            }
            r.Places = ok.Select(d => d.Place).Where(p => p != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            r.DistinctPlaces = r.Places.Count;
            r.Codes = ok.Select(d => Bugchecks.Hex(d.Code)).Distinct().ToList();
            r.MemoryKind = ok.Count(d => Bugchecks.IsMemoryKind(d.Code));

            // drivers installed in the 14 days before the first crash
            var first = FirstCrash(ok, f);
            if (first.HasValue)
                foreach (var g in f.Drivers.Where(x => x.Kernel && x.Time <= first.Value && x.Time >= first.Value.AddDays(-14)).GroupBy(x => Modules.Key(x.ImageFile)))
                {
                    var di = g.OrderBy(x => x.Time).First();
                    var key = Modules.Key(di.ImageFile); Suspect s;
                    if (!all.TryGetValue(key, out s)) { s = new Suspect { Info = Modules.Classify(Modules.Key(di.ImageFile), di.ImageFile, facts), Of = n }; all[key] = s; }
                    if (s.Info.Windows) continue;
                    s.Installed = di; r.RecentInstalls.Add(s);
                }

            foreach (var s in all.Values)
                s.Score = s.Info.Risk * 10 + (s.Info.Category == "vpn" || s.Info.Category == "security" || s.Info.Category == "audio" ? 3 : 0) + (s.Info.Category == "gpu" && s.OnStack == 0 ? -8 : 0) + (n > 0 && s.Loaded == n ? 6 : 0) + (n > 0 && s.Unloaded + s.Loaded == n && s.Unloaded > 0 ? 4 : 0) + s.OnStack * 12 + (s.Faulting ? 6 : 0) + (s.Installed != null ? 5 : 0) + (s.Info.OnDisk == false ? 0 : 1);
            Func<IEnumerable<Suspect>, List<Suspect>> order = l => l.OrderByDescending(s => s.Score).ThenBy(s => s.Info.Image, StringComparer.OrdinalIgnoreCase).ToList();
            r.Every = order(all.Values.Where(s => n > 0 && s.Loaded == n));
            r.Sometimes = order(all.Values.Where(s => s.Loaded > 0 && s.Loaded < n));
            r.UnloadedEvery = order(all.Values.Where(s => n > 0 && s.Unloaded == n && s.Loaded == 0));
            r.Stack = order(all.Values.Where(s => s.OnStack > 0));
            r.RecentInstalls = order(r.RecentInstalls);
            // v1.3: driver age - only for third-party drivers seen in a crash and still on this PC (read only: driver package / file)
            var ages = facts as IDriverAge;
            if (ages != null)
                foreach (var s in all.Values.Where(x => x.SeenInCrash && !x.Info.Windows && x.Info.OnDisk == true))
                {
                    try { s.Age = ages.Age(s.Info.Image); } catch { s.Age = null; }
                    if (s.Age != null && (s.Age.Date.HasValue || s.Age.Version != null)) r.Aged.Add(s);
                }
            r.Aged = r.Aged.OrderBy(s => s.Age.Date ?? DateTime.MaxValue).ThenBy(s => s.Info.Image, StringComparer.OrdinalIgnoreCase).ToList();
            r.Verdicts = Verdicts(r, ok, f, n);
            // v1.2: the newest crash compared with the earlier ones - one sentence added to the top verdict
            var newest = CrashCompare.Newest(f);
            if (newest != null)
            {
                r.Latest = CrashCompare.For(newest, f, ok, facts, null);
                var top = r.Top; if (top != null && top.Kind != "none" && r.Latest.Summary != null) top.Body += " " + r.Latest.Summary;
            }
            return r;
        }

        static DateTime? FirstCrash(List<DumpAnalysis> ok, Findings f)
        {
            var t = new List<DateTime>();
            if (f.FirstCrash.HasValue) t.Add(f.FirstCrash.Value);
            t.AddRange(ok.Where(d => d.CrashTime.HasValue).Select(d => d.CrashTime.Value));
            return t.Count == 0 ? (DateTime?)null : t.Min();
        }

        // "win32kfull!InternalRebuild...+0x13a" -> "win32kfull"; "nt+0x1234" -> "nt"; "0x00007ff9`bdc31624" -> null
        public static string FrameModule(string frame)
        {
            if (string.IsNullOrEmpty(frame) || frame.StartsWith("0x")) return null;
            var i = frame.IndexOf('!'); if (i > 0) return frame.Substring(0, i);
            i = frame.IndexOf('+'); if (i > 0) return frame.Substring(0, i);
            return null;
        }

        static string Names(IEnumerable<Suspect> l) { var x = l.Select(s => s.Label).ToList(); if (x.Count == 0) return ""; if (x.Count == 1) return x[0]; return string.Join(", ", x.Take(x.Count - 1)) + " and " + x.Last(); }

        static List<Verdict> Verdicts(PatternResult r, List<DumpAnalysis> ok, Findings f, int n)
        {
            var v = new List<Verdict>();
            // 1. the hardware said so
            int fatal = f.Whea.Count(w => w.Fatal), corrected = f.Whea.Count(w => !w.Fatal);
            bool c124 = ok.Any(d => d.Code == 0x124) || f.Incidents.Any(i => i.BlueScreen && i.Code == 0x124);
            if (fatal > 0 || c124)
                v.Add(new Verdict { Kind = "hardware", Confidence = "Likely", Title = "The hardware reported errors → hardware",
                    Body = "Windows logged " + (fatal > 0 ? Fmt.Count(fatal, "fatal hardware error") + " (WHEA)" : "") + (fatal > 0 && c124 ? " and " : "") + (c124 ? "a 0x124 blue screen" : "") +
                        ". That's the processor, memory or another part reporting a failure itself - not a guess from the crash location. Usual causes: an overclock or undervolt (PBO / Curve Optimizer, EXPO/XMP), heat, the power supply, or a failing part." });
            else if (corrected > 0)
                v.Add(new Verdict { Kind = "hardware", Confidence = corrected >= 10 ? "Possible" : "Weak hint", Title = "Corrected hardware errors were logged",
                    Body = "Windows logged " + Fmt.Count(corrected, "corrected hardware error") + " (WHEA). Windows fixed them, but " + (corrected >= 10 ? "this many" : "they") + " can point at an unstable setting or part (overclock / undervolt, EXPO/XMP, heat)." });
            // v1.3: where the hardware said the errors were (decoded WHEA records)
            var hw = v.FirstOrDefault(x => x.Kind == "hardware"); if (hw != null) foreach (var line in WheaDecode.Summary(f.Whea)) hw.Body += " " + line;

            // 2. the same third-party driver on the stack
            var stack = r.Stack.Where(s => s.OnStack >= 1).ToList();
            var strong = stack.Where(s => s.OnStack >= 2).ToList();
            if (strong.Count > 0)
            {
                var s = strong[0];
                v.Add(new Verdict { Kind = "same-driver", Confidence = "Likely", Title = "The same third-party driver is on the stack → that driver", Names = strong.Select(x => x.Info.Image).ToList(),
                    Body = s.Label + " was on the crashing stack (or named as the faulting module) in " + s.OnStack + " of " + n + " crashes. When the same outside driver is involved again and again, it's very likely the cause: update it, or remove the app it belongs to." });
            }
            else if (stack.Count > 0)
                v.Add(new Verdict { Kind = "same-driver", Confidence = "Possible", Title = "A third-party driver was on the stack once", Names = stack.Select(x => x.Info.Image).ToList(),
                    Body = Names(stack.Take(3)) + " appeared on the crashing stack in one crash. Once isn't a pattern yet - if it shows up again, it's the prime suspect." });

            // 3. Windows' own code, different places -> something else corrupted memory
            if (n >= 1 && r.WindowsOwnFaults >= Math.Max(1, n - (n >= 4 ? 1 : 0)) && strong.Count == 0)
            {
                var suspects = r.TopSuspects(4);
                string conf = n >= 3 && r.DistinctPlaces >= 3 && r.MemoryKind >= n - 1 ? "Likely" : n >= 2 && r.DistinctPlaces >= 2 ? "Possible" : "Weak hint";
                var body = (n == 1 ? "The analysed crash happened" : "All " + (r.WindowsOwnFaults == n ? "" : r.WindowsOwnFaults + " of ") + n + " analysed crashes happened") + " inside Windows' own code (" + string.Join(", ", ok.Select(d => d.FaultModule).Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).Take(4)) + ")" +
                    (r.DistinctPlaces > 1 ? ", in " + r.DistinctPlaces + " different places" : "") + (r.Codes.Count > 1 ? ", with codes " + string.Join(", ", r.Codes) : "") + ". " +
                    "Windows' kernel runs on millions of PCs; when it falls over somewhere different each time, something else usually damaged its memory first: a third-party driver with a bug, or RAM that isn't fully stable (also at its EXPO/XMP speed). Where it crashed is where the damage was found, not who caused it.";
                if (suspects.Count > 0) body += " Drivers to look at first: " + Names(suspects) + ".";
                var mt = f.LastMemTest;
                if (mt != null && mt.Passed == true) body += " Windows Memory Diagnostic passed on " + Fmt.Date(mt.Time) + " - that makes failing RAM less likely, but it's a short test and doesn't check stability at EXPO/XMP speed under load.";
                else if (mt != null && mt.Passed == false) body += " Windows Memory Diagnostic found errors on " + Fmt.Date(mt.Time) + " - that points at the RAM.";
                v.Add(new Verdict { Kind = "windows-own", Confidence = conf, Title = "Corruption in Windows' own code across different places → RAM or a driver", Body = body, Names = suspects.Select(s => s.Info.Image).ToList() });
            }

            // 4. shutdowns without a dump
            var hard = f.HardShutdowns;
            if (hard > 0)
                v.Add(new Verdict { Kind = "power", Confidence = hard >= 3 ? "Possible" : "Weak hint", Title = Fmt.Count(hard, "unexpected shutdown") + " without a dump → power or a hard freeze",
                    Body = "Windows restarted without a blue screen " + (hard == 1 ? "once" : hard + " times") + ": power loss, the power button held, or a freeze too deep to write a dump. If it keeps happening: check temperatures, the power supply, and any overclock / undervolt." });

            // 5. installed just before
            if (r.RecentInstalls.Count > 0)
            {
                var first = FirstCrash(ok, f);
                var parts = r.RecentInstalls.Take(4).Select(s => s.Label + " (" + Days(first.Value - s.Installed.Time) + " before)").ToList();
                v.Add(new Verdict { Kind = "recent", Confidence = "Weak hint", Title = "Kernel drivers installed shortly before the first crash", Names = r.RecentInstalls.Select(s => s.Info.Image).ToList(),
                    Body = "In the two weeks before the first crash Windows installed: " + string.Join(", ", parts) + ". Timing alone proves nothing, but a new driver right before crashes start is worth a look." });
            }

            if (v.Count == 0)
            {
                if (f.Incidents.Count == 0 && ok.Count == 0)
                    v.Add(new Verdict { Kind = "none", Confidence = "Weak hint", Title = "No crashes found", Body = "No blue screens or unexpected shutdowns in the event log for the period Hallow Doctor looked at." });
                else if (ok.Count == 0)
                    v.Add(new Verdict { Kind = "none", Confidence = "Weak hint", Title = "Analyse the crash dumps for a verdict", Body = "The event log shows " + Fmt.Count(f.BlueScreens, "blue screen") + ", but no dump has been analysed yet. Copy the crash dumps and analyse them (Dumps page) - that's where the pattern comes from." });
                else
                    v.Add(new Verdict { Kind = "none", Confidence = "Weak hint", Title = "No clear pattern yet", Body = "The analysed crashes don't share an obvious cause. More crashes (sadly) make the picture clearer; meanwhile the health checks and next steps still apply." });
            }
            return v.OrderByDescending(x => x.Weight).ToList();
        }
        public static string Days(TimeSpan t) { var d = (int)Math.Round(t.TotalDays); return d <= 0 ? "the same day" : d == 1 ? "1 day" : d + " days"; }
    }
}
