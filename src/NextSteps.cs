// Hallow Doctor - the "next steps" checklist, generated from what was found. Things Hallow Doctor can do get a button (copy dumps,
// analyse, schedule the memory test, open Hallow Uninstall). Things it must never do itself - BIOS settings, Driver Verifier - are
// instructions in words only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowDoctor
{
    public class Step
    {
        public string Id, Title, Body, Detail, Action, ActionLabel, Icon; public bool Done;
    }

    // everything the app knows right now (Controller state, or a made-up one in tests / snaps)
    public class State
    {
        public Findings F = new Findings();
        public List<DumpAnalysis> Dumps = new List<DumpAnalysis>();
        public List<string> DumpFiles = new List<string>();      // copied dump file names
        public PatternResult P = new PatternResult();
        public HealthReport H;
        public string CdbPath; public bool UninstallInstalled, SymbolDownload = true; public int DaysBack = 90;
        public List<ChangeMark> Changes = new List<ChangeMark>();   // v1.2: before / after marks (from Settings)
        public MemDumpInfo MemDump;                                 // v1.3: C:\Windows\MEMORY.DMP, if Windows kept one
        public SmartResult Smart;                                   // v1.3: the last SATA SMART read (admin, on click)
        public bool IncludeDrivers, AllDrivers; public DriverListResult Drivers;   // 1.5: the report's driver-list appendix (Settings) and the list (null = not read)
        public int MissingMore { get { return Dumps.Count(d => d.Ok && !d.MoreRead && CdbMore.Commands(d) != null); } }   // v1.3: analysed before 1.3
        public bool HasMinidumps { get { return DumpFiles.Any(n => !MemDumpInfo.IsMemoryCopy(n)); } }
        public int Unanalysed { get { return DumpFiles.Count(n => !Dumps.Any(d => string.Equals(d.DumpFile, n, StringComparison.OrdinalIgnoreCase))); } }
    }

    public static class NextSteps
    {
        public const string VerifierText =
            "Driver Verifier makes Windows check chosen drivers strictly, so a buggy one crashes right away with its own name in the dump " +
            "(0xC4 DRIVER_VERIFIER_DETECTED_VIOLATION) instead of corrupting memory quietly. It's an advanced tool: the PC may crash at startup " +
            "while it's on. Hallow Doctor never turns it on for you.\n\n" +
            "1. Make a restore point, and know how to reach Safe Mode (hold Shift while clicking Restart > Troubleshoot > Advanced options > Startup Settings).\n" +
            "2. In an administrator Command Prompt, verify only the third-party suspects, e.g.:  verifier /standard /driver suspect1.sys suspect2.sys\n" +
            "3. Restart and use the PC normally for a day or two. A crash now names the driver - analyse the new dump here.\n" +
            "4. Turn it OFF when done (or if Windows won't start - from Safe Mode or Advanced options > Command Prompt):  verifier /reset  then restart.\n" +
            "Never verify all drivers or Windows' own drivers - that's slow and finds nothing useful.";

        public static List<Step> Build(State s)
        {
            var steps = new List<Step>(); var f = s.F ?? new Findings(); var p = s.P ?? new PatternResult(); var h = s.H;
            var top = p.Top; bool memVerdict = top != null && top.Kind == "windows-own" || p.Verdicts.Any(v => v.Kind == "windows-own");
            bool anyCrash = f.Incidents.Count > 0 || s.Dumps.Count > 0;

            // ---- dumps
            if (f.BlueScreens > 0 || s.DumpFiles.Count > 0)
            {
                if (s.DumpFiles.Count == 0)
                    steps.Add(new Step { Id = "copy", Icon = "copy", Title = "Copy the crash dumps", Action = "copy-dumps", ActionLabel = "Copy crash dumps",
                        Body = "Windows saved a small dump for each blue screen in C:\\Windows\\Minidump, which only administrators can read. Copying them asks for admin once; nothing else is changed." });
                else
                {
                    steps.Add(new Step { Id = "copy", Icon = "copy", Done = true, Title = Fmt.Count(s.DumpFiles.Count, "crash dump") + " copied", Body = "Copy again after a new blue screen to include it.", Action = "copy-dumps", ActionLabel = "Copy again" });
                    if (s.CdbPath == null)
                        steps.Add(new Step { Id = "cdb", Icon = "download", Title = "Install Microsoft's Debugging Tools to analyse the dumps", Action = "get-cdb", ActionLabel = "How to get it",
                            Body = "Dump analysis uses cdb.exe from the Windows SDK's Debugging Tools. Hallow Doctor doesn't download it for you.", Detail = CdbHelp });
                    else if (s.Unanalysed > 0)
                        steps.Add(new Step { Id = "analyse", Icon = "magnifying-glass", Title = "Analyse " + Fmt.Count(s.Unanalysed, "dump"), Action = "analyse", ActionLabel = "Analyse dumps",
                            Body = "Analyses each dump (read only, in the background)." + (s.SymbolDownload ? " The first time, it downloads Microsoft's public symbols (a few hundred MB) - you can turn that off in Settings." : "") });
                    else steps.Add(new Step { Id = "analyse", Icon = "magnifying-glass", Done = true, Title = "All dumps analysed", Body = "See the Patterns page for what they have in common." });
                }
                // v1.3: no small dumps, but Windows kept a kernel / full memory dump - offered, never copied without a click
                if (!s.HasMinidumps && s.MemDump != null && !s.MemDump.Copied)
                    steps.Add(new Step { Id = "memdump", Icon = "hard-drive", Title = "Copy the memory dump instead (" + Fmt.Size(s.MemDump.Size) + ")", Action = "copy-memory", ActionLabel = "Copy the memory dump...",
                        Body = "No small crash dumps are copied, but Windows kept a memory dump from " + Fmt.When(s.MemDump.Written) + " (C:\\Windows\\MEMORY.DMP). Try \"Copy crash dumps\" first - small dumps are quicker; if there are none, copy this one. Copying it asks for admin once and needs " + Fmt.Size(s.MemDump.Size) + " of free space. " + MemDumpInfo.Warning });
            }

            // ---- suspect drivers
            foreach (var x in p.TopSuspects(3).Where(x => x.Info.Risk >= 1 || x.OnStack > 0))
            {
                var where = x.OnStack > 0 ? "on the crashing stack in " + x.OnStack + " of " + Math.Max(1, x.Of) + " crashes" : x.Loaded > 0 ? "loaded in " + x.Loaded + " of " + x.Of + " crashes" : x.Unloaded > 0 ? "recently unloaded in " + x.Unloaded + " of " + x.Of + " crashes" : "installed shortly before the first crash";
                if (x.Info.OnDisk == false)
                {
                    steps.Add(new Step { Id = "drv-" + x.Info.Key, Icon = "puzzle-piece", Done = true, Title = x.Info.Vendor + " driver (" + x.Info.Image + ") is no longer on this PC",
                        Body = "It was " + where + ". If the crashes stop now, it was the likely cause; if they continue, it wasn't the only one." });
                    continue;
                }
                // v1.3: anti-cheat is named as anti-cheat and is information only - no remove / update button, no uninstall offer
                if (x.Info.Category == "anticheat")
                {
                    steps.Add(new Step { Id = "drv-" + x.Info.Key, Icon = "circle-info", Title = "Anti-cheat: " + x.Label + " - information only", Body = "It was " + where + ". " + AntiCheatText });
                    continue;
                }
                var st = new Step { Id = "drv-" + x.Info.Key, Icon = "puzzle-piece", Title = "Remove or update " + x.Info.Vendor + " (" + x.Info.Image + ")", Body = "It was " + where + ". " + Advice(x.Info) + (x.Old ? " This driver is " + DriverAges.Words(x.Age, Fmt.Now) + " - look for a newer version first." : "") };
                if (s.UninstallInstalled && x.Info.Category != "gpu" && x.Info.Category != "chipset") { st.Action = "open-uninstall"; st.ActionLabel = "Open in Hallow Uninstall"; }
                steps.Add(st);
            }
            // v1.3: old third-party drivers seen in the crashes (anti-cheat left out - information only)
            var old = p.OldDrivers.Where(x => x.Info.Category != "anticheat").ToList();
            if (old.Count > 0)
                steps.Add(new Step { Id = "old-drivers", Icon = "clock", Title = "Look for newer versions of " + (old.Count == 1 ? "an old driver" : old.Count + " old drivers"),
                    Body = "Seen in the crashes and dated more than " + DriverAges.OldYears + " years ago: " + string.Join(", ", old.Take(5).Select(x => x.Info.Image + " (" + x.Info.Vendor + ", " + (x.Age.Date.HasValue ? x.Age.Date.Value.ToString("MMM yyyy", CultureInfo.InvariantCulture) : "?") + ")")) + (old.Count > 5 ? " and " + (old.Count - 5) + " more" : "") +
                        ". Old drivers miss years of fixes; get the current version from the maker's site, or remove the app if you don't use it." });

            // ---- memory
            var mt = f.LastMemTest; var first = f.FirstCrash;
            if (memVerdict || (mt != null) || f.Incidents.Any(i => i.BlueScreen && Bugchecks.IsMemoryKind(i.Code)))
            {
                if (mt == null || (first.HasValue && mt.Time < first.Value && mt.Passed != false))
                    steps.Add(new Step { Id = "memtest", Icon = "memory", Title = "Test the RAM", Action = "memtest", ActionLabel = "Schedule memory test",
                        Body = "Windows Memory Diagnostic runs at the next restart (about 20-60 minutes) and shows its result after Windows starts again. For stronger proof, run MemTest86 from a USB stick overnight (4 passes).",
                        Detail = "Hallow Doctor opens Windows Memory Diagnostic; Windows asks for admin and then lets you choose \"Restart now\" or \"Check the next time I start\". Nothing restarts without you choosing it." });
                else if (mt.Passed == true)
                    steps.Add(new Step { Id = "memtest", Icon = "memory", Done = true, Title = "Windows Memory Diagnostic passed (" + Fmt.Date(mt.Time) + ")",
                        Body = "A short test: RAM can pass it and still fail at EXPO/XMP speed under heat and load. MemTest86 overnight is stronger proof.", Action = "memtest", ActionLabel = "Test again" });
                else
                    steps.Add(new Step { Id = "memtest", Icon = "memory", Title = "Memory errors found (" + Fmt.Date(mt.Time) + ")",
                        Body = "Windows Memory Diagnostic found " + (mt.BadPages > 0 ? Fmt.Count(mt.BadPages, "bad page") : "errors") + ". Turn EXPO/XMP off, reseat the sticks, then test one stick at a time to find the bad one - and replace it (RAM usually has a lifetime warranty)." });
            }
            if (h != null && h.Ram != null)
            {
                if (h.Ram.ProfileOff && anyCrash)
                    steps.Add(new Step { Id = "expo", Icon = "memory", Done = true, Title = "RAM runs at default speed (EXPO / XMP off)", Body = "Good while testing (" + h.Ram.ConfiguredMTs + " MT/s, rated " + h.Ram.RatedMTs + "). After one or two crash-free weeks you can turn it back on in the BIOS; if crashes return, leave it off or lower the speed a step." });
                else if (h.Ram.ProfileOn && memVerdict)
                    steps.Add(new Step { Id = "expo", Icon = "memory", Title = "Try a week with EXPO / XMP off", Body = "Your RAM runs its overclock profile (" + h.Ram.ConfiguredMTs + " MT/s). In the BIOS, set the memory profile to Disabled / Auto, save, and use the PC normally. If the crashes stop, the profile wasn't stable on this system (a BIOS update often helps)." });
            }

            // ---- BIOS
            if (h != null && h.Bios != null && h.Bios.Date.HasValue)
            {
                if (h.BiosOld)
                    steps.Add(new Step { Id = "bios", Icon = "microchip", Title = "Update the BIOS (yours is from " + Fmt.Date(h.Bios.Date) + ")",
                        Body = "Get it from " + (string.IsNullOrEmpty(h.Bios.Board) ? "your PC or motherboard maker's" : "the support page for your " + h.Bios.Board) + " site and follow their steps (don't switch off during the update). BIOS updates often fix memory stability and add CPU microcode fixes. Hallow Doctor never changes BIOS settings." });
                else
                    steps.Add(new Step { Id = "bios", Icon = "microchip", Done = true, Title = "BIOS is recent (" + h.Bios.Version + ", " + Fmt.Date(h.Bios.Date) + ")", Body = "Nothing to do here." });
            }

            // ---- hardware / disks / power
            if (f.Whea.Count > 0)
                steps.Add(new Step { Id = "whea", Icon = "triangle-exclamation", Title = "Check hardware settings and temperatures", Body = "Windows logged " + Fmt.Count(f.Whea.Count, "hardware error") + ". Undo any CPU / GPU overclock or undervolt (PBO, Curve Optimizer), check temperatures under load, and make sure the power supply is up to the job." + string.Concat(WheaDecode.Summary(f.Whea).Select(x => " " + x)) });
            if (h != null) foreach (var d in h.Disks.Where(x => x.Warning))
                steps.Add(new Step { Id = "disk-" + d.Id, Icon = "hard-drive", Title = "Back up and check " + d.Model, Body = "This drive reports: " + HealthParse.DiskWords(d) + ". Back up what matters, update its firmware, and consider replacing it." });
            if (s.Smart != null) foreach (var d in s.Smart.Disks.Where(x => x.Warning))   // v1.3: SATA SMART (read with admin, on click)
                steps.Add(new Step { Id = "smart-" + d.Model, Icon = "hard-drive", Title = "Back up " + d.Model, Body = "SMART: " + SmartParse.Words(d) + ". " + (SmartParse.Advice(d) ?? "") });
            if (f.HardShutdowns > 0)
                steps.Add(new Step { Id = "power", Icon = "power-off", Title = "Watch power and temperatures", Body = Fmt.Count(f.HardShutdowns, "shutdown") + " happened without a blue screen. If they repeat: check the power cable / socket / UPS, temperatures under load, and any overclock. A freeze that needs the power button points the same way." });
            if (p.Stack.Any(x => x.Info.Category == "gpu"))
                steps.Add(new Step { Id = "gpu", Icon = "gamepad", Title = "Clean-install the graphics driver", Body = "The graphics driver was on a crashing stack. Install the newest driver from NVIDIA / AMD / Intel with the \"clean install\" / \"factory reset\" option." });

            // ---- advanced, words only
            if (s.Dumps.Count > 0 && (memVerdict || p.Stack.Count > 0))
                steps.Add(new Step { Id = "verifier", Icon = "flask", Title = "If crashes continue: Driver Verifier (advanced, instructions only)", Body = "Makes a buggy driver crash with its own name. Hallow Doctor shows the steps but never turns it on.", Action = "verifier-text", ActionLabel = "Show the steps", Detail = VerifierFor(p) });
            if (anyCrash)
                steps.Add(new Step { Id = "watch", Icon = "clock", Title = "Change one thing at a time, then wait", Body = "Mark each change on the Crashes page (\"EXPO off\", \"removed the emulator\") - Hallow Doctor compares the crashes before and after it and tells you when a quiet spell means something. If there's no crash for two weeks, add things back one by one (EXPO, apps you removed) and give each a week - then you'll know exactly what it was." });
            if (steps.Count == 0)
                steps.Add(new Step { Id = "fine", Icon = "circle-check", Done = true, Title = "Nothing to do", Body = "No crashes in the last " + s.DaysBack + " days and nothing worrying in the health checks." });
            return steps;
        }

        // the steps with this PC's third-party suspects that are still installed (file names only)
        // (anti-cheat drivers are left out: they fight being verified and their games refuse to start)
        public static string VerifierFor(PatternResult p)
        {
            var names = p.TopSuspects(6).Where(x => x.Info.OnDisk != false && x.Info.Category != "anticheat" && x.Info.Image.EndsWith(".sys", StringComparison.OrdinalIgnoreCase)).Select(x => x.Info.Image).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
            return names.Count == 0 ? VerifierText : VerifierText.Replace("suspect1.sys suspect2.sys", string.Join(" ", names));
        }

        public const string AntiCheatText = "It's a game's anti-cheat. Hallow Doctor shows it for information only: it never removes, disables or touches anti-cheat or game files. If you want to act on it, update the game, or uninstall games you no longer play yourself.";

        static string Advice(ModInfo m)
        {
            switch (m.Category)
            {
                case "emulator": return "If you don't need the emulator, uninstall it (its driver goes with it). If you do, update it and make sure only one virtualization product is active.";
                case "anticheat": return "It belongs to a game, so it stays while the game is installed. Update the game, and uninstall games you no longer play.";
                case "vpn": return "Keep only the VPN you use, update it, and remove the others (each brings its own network driver).";
                case "security": return "Update the app it belongs to, or turn off / remove that protection feature as a test.";
                case "hwaccess": return "Uninstall the monitoring / RGB / overclocking tool it came with, or update it to a version without this driver.";
                case "audio": return "Update or remove the app that installed the virtual audio device.";
                case "gpu": return "Clean-install the newest graphics driver.";
                case "network": return "Update it from the PC or motherboard maker's support page.";
                default: return "Update or remove the app it belongs to.";
            }
        }

        public const string CdbHelp =
            "cdb.exe is part of Microsoft's \"Debugging Tools for Windows\" (in the Windows SDK). Install it one of these ways:\n\n" +
            "\u2022 With the Windows app installer (paste this into a terminal):  winget install --id Microsoft.WindowsSDK.10.0.26100 --override \"/features OptionId.WindowsDesktopDebuggers /quiet\"\n" +
            "\u2022 Or download the Windows SDK installer from Microsoft (search \"Windows SDK download\"), run it and tick only \"Debugging Tools for Windows\".\n\n" +
            "Hallow Doctor looks for it in C:\\Program Files (x86)\\Windows Kits\\10\\Debuggers\\x64\\cdb.exe (or on PATH). WinDbg from the Microsoft Store doesn't include a cdb.exe Hallow Doctor can use.";
    }
}
