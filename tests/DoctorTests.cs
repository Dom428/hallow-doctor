// Hallow Doctor tests. Strict rules: nothing on this PC is changed. HALLOW_DOCTOR_TESTDIR = %TEMP%\HallowDoctorTest<pid>, so every file
// the app writes goes there; the real event log / WMI / driver files are never read (their readers refuse in test mode - the
// parsers run on made-up fixtures in the exact format of real System-log events and real cdb output: a fictional PC with invented
// drivers, times and addresses, nothing from any real PC). The dump-copy helper runs only WITHOUT an admin prompt, on a fake
// Minidump folder. The one optional live check is OFF unless HALLOW_DOCTOR_LIVE_DUMP names a .dmp file: then cdb runs read-only on
// that dump, with symbols from the existing local cache only (never a symbol server). It is never part of the default run.
// The test folder is removed file by file at the end (never a recursive delete).
//   tests\DoctorTests.exe
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowDoctor.Tests
{
    public static partial class Run
    {
        static int pass, fail, skipped;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static void Skip(string name) { skipped++; Console.WriteLine("skip " + name); }
        static string Dir, Fix;

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Contains("--helper")) return Program.Main(args);   // the test-mode helper is this exe again (no admin prompt)
            Dir = Path.Combine(Path.GetTempPath(), "HallowDoctorTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_DOCTOR_TESTDIR", Dir);
            Environment.SetEnvironmentVariable("HALLOW_SYSTEM_LIGHT", "0");
            Directory.CreateDirectory(Dir);
            Demo.Teach();   // the fixtures' fictional products (VirtuaBox, GuardRail, PacketShield ...) get a vendor and a kind
            Fix = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName)), "fixtures");
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Program.LoadTheme(app);
            try
            {
                Ok(Paths.TestMode && Paths.Dir == Dir && Paths.Inside(Paths.Dumps, Dir) && Paths.Inside(Paths.Minidump, Dir), "test mode is on (data, dumps, the 'Minidump' folder all in the temp folder)");
                Ok(Directory.Exists(Fix), "fixtures found");
                Safety();
                BugcheckTable();
                EventParsing();
                CdbParsing();
                Classification();
                PatternsOnFixtures();
                HealthParsers();
                StepsAndReport();
                Scrubbing();
                HelperProtocol();
                PipeAndStatus();
                Watching();
                Comparing();
                BeforeAfterAndSettings();
                MoreFromCdb();
                DriverAge();
                WheaDetails();
                SataSmart();
                MemoryDump();
                Dialogs();
                CloseQuits();   // tests\QuitTests.cs (1.4.1: closing the window no longer crashes)
                WindowsNoticed();
                ReliabilityHistory();   // tests\ReliabilityTests.cs (1.5)
                DriverListAppendix();
                HelpMath();   // tests\DidItHelpTests.cs (1.6)
                HelpVerdicts();
                HelpStore();
                HelpPageAndReport();
                LiveCdb();
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Family.Stopping = true;
            Cleanup();
            Console.WriteLine();
            Ok(Updater.Ver(new Version(1, 4)) == "1.4" && Updater.Ver(new Version(1, 4, 1)) == "1.4.1" && Updater.Ver(new Version(1, 4, 0)) == "1.4", "1.2.2: update prompts show the full version number (1.4 -> 1.4, 1.4.1 -> 1.4.1, 1.4.0 -> 1.4)");
            Console.WriteLine(pass + " passed, " + fail + " failed" + (skipped > 0 ? ", " + skipped + " skipped" : ""));
            return fail == 0 ? 0 : 1;
        }

        static void Cleanup()
        {
            try
            {
                var root = Path.GetFullPath(Dir);
                if (!Path.GetFileName(root).StartsWith("HallowDoctorTest") || !Paths.Inside(root, Path.GetTempPath())) return;
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) if (Paths.Inside(f, root)) try { File.Delete(f); } catch { }
                foreach (var d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length)) if (Paths.Inside(d, root)) try { Directory.Delete(d, false); } catch { }
                Directory.Delete(root, false);
            }
            catch { }
        }
        static bool Pump(Func<bool> until, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (!until() && sw.ElapsedMilliseconds < ms)
            {
                var f = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false));
                Dispatcher.PushFrame(f); Thread.Sleep(10);
            }
            return until();
        }
        static string Fx(string name) { return File.ReadAllText(Path.Combine(Fix, name)); }
        static bool Throws(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }
        static string Ev(string provider, int id, int level, string utc, string data) { return "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='" + provider + "'/><EventID>" + id + "</EventID><Level>" + level + "</Level><TimeCreated SystemTime='" + utc + "'/></System>" + data + "</Event>"; }

        static List<DumpAnalysis> FixtureDumps()
        {
            var l = new List<DumpAnalysis>();
            for (int i = 1; i <= 4; i++) l.Add(CdbParse.Parse(Fx("dump" + i + ".cdb.txt"), "dump" + i + ".dmp"));
            return l;
        }

        // the files the drivers would be: everything third-party is "installed" except the emulator's, which was removed
        class Facts : IFileFacts
        {
            public bool Find(string image, out string company, out string signer)
            {
                company = signer = null;
                if (image.StartsWith("vbxhv", StringComparison.OrdinalIgnoreCase)) return false;
                if (image.Equals("msinbox.sys", StringComparison.OrdinalIgnoreCase)) { company = "Microsoft Corporation"; return true; }
                if (image.Equals("contoso.sys", StringComparison.OrdinalIgnoreCase)) { company = "Microsoft Corporation"; signer = "Contoso Ltd"; return true; }
                company = "Some Vendor"; return true;
            }
        }

        // ================================================================ safety basics
        static void Safety()
        {
            Ok(Throws(() => new RealEvents()), "the real event log reader refuses to exist in test mode");
            Ok(Throws(() => new RealHealth()), "the real WMI / disk reader refuses to exist in test mode");
            Ok(Throws(() => new RealFileFacts()), "the real driver-file reader refuses to exist in test mode");
            Ok(Throws(() => new ElevatedLauncher().Run("x.exe", "p", "s")), "the admin-prompt launcher refuses in test mode (never asks for UAC)");
            var sp = Cdb.SymbolPath(true, Path.Combine(Dir, "sym"), null);
            Ok(!sp.Contains("http") && sp.StartsWith("srv*"), "symbol path never has a server in test mode, even with download on: " + sp.Replace(Dir, "<test>"));
            Ok(Cdb.Arguments("a.dmp", "srv*x").Contains("-z \"a.dmp\"") && Cdb.Commands.Contains("!analyze -v") && Cdb.Commands.Contains("lm n") && Cdb.Commands.EndsWith("q"), "cdb runs !analyze -v and lm n, then quits");
            var verifierStep = NextSteps.VerifierText;
            Ok(verifierStep.Contains("verifier /reset") && verifierStep.Contains("never turns it on"), "Driver Verifier: instructions only, with how to turn it off");
        }

        // ================================================================ bugchecks
        static void BugcheckTable()
        {
            foreach (var c in new uint[] { 0x3B, 0xBE, 0x7E, 0x50, 0x0A, 0x1A, 0xD1, 0x124, 0x133, 0x139, 0x9F, 0xEF, 0x1E, 0x101, 0x116, 0xC2, 0x154 })
            {
                var b = Bugchecks.Get(c);
                Ok(b.Known && b.Plain.Length > 20 && b.Causes.Length > 10 && b.Name.Length > 3, "bugcheck " + Bugchecks.Hex(c) + " = " + b.Name + " in plain words");
            }
            Ok(Bugchecks.Get(0x124).Kind == "hardware" && Bugchecks.Get(0x3B).Kind == "memory" && Bugchecks.Get(0xD1).Kind == "driver", "kinds: 0x124 hardware, 0x3B memory, 0xD1 driver");
            Ok(Bugchecks.Normalize(0x1000007E) == 0x7E && Bugchecks.Hex(0x1000008E) == "0x8E", "0x1000007E = 0x7E (64-bit parameter flag)");
            uint v; Ok(Bugchecks.TryParseAny("59", out v) && v == 0x3B && Bugchecks.TryParseAny("0x3b", out v) && v == 0x3B && Bugchecks.TryParseHex("0000007e", out v) && v == 0x7E, "parse decimal (event 41) and hex codes");
            Ok(!Bugchecks.Get(0xABCDE).Known && Bugchecks.Get(0xABCDE).Name.Contains("0xABCDE"), "unknown code: honest fallback");
        }

        // ================================================================ events
        static void EventParsing()
        {
            var f = EventParse.Collect(FakeEvents.FromFolder(Path.Combine(Fix, "events")).Docs);
            Ok(f.BlueScreens == 4, "fixture: 4 blue screens (got " + f.BlueScreens + ")");
            var codes = f.Incidents.Where(i => i.BlueScreen).OrderBy(i => i.Time).Select(i => Bugchecks.Hex(i.Code)).ToList();
            Ok(string.Join(",", codes) == "0x3B,0x3B,0xBE,0x7E", "fixture: codes in order 0x3B, 0x3B, 0xBE, 0x7E (" + string.Join(",", codes) + ")");
            Ok(f.HardShutdowns == 1, "fixture: 1 unexpected shutdown without a bugcheck (41 code 0 + 6008)");
            var hard = f.Incidents.First(i => !i.BlueScreen);
            Ok(hard.Words.Contains("No dump: power loss or hard freeze") && hard.Has41 && hard.Has6008 && hard.LastRunning.HasValue, "hard shutdown wording + 6008 last-running time from its binary");
            Ok(f.Incidents.Where(i => i.BlueScreen).All(i => i.DumpFile != null && i.DumpFile.EndsWith(".dmp") && !i.DumpFile.Contains("\\") && i.Params.Length == 4), "each blue screen: dump file name only (no path) + 4 parameters");
            Ok(f.Incidents.Where(i => i.BlueScreen).All(i => i.Has41 && i.Has1001), "41 + 6008 + 1001 of one restart grouped into one incident");
            Ok(!f.Incidents.Any(i => i.Code == 0 && i.BlueScreen), "MemoryDiagnostics-Schedule's own event 1001 is not a blue screen");
            Ok(f.Drivers.Count > 10 && f.Drivers.Any(d => d.ImageFile == "vbxhv.sys" && d.Kernel) && f.Drivers.All(d => !d.ImageFile.Contains("\\")), "7045 kernel driver installs: file names only (vbxhv.sys among them; " + f.Drivers.Count + " read, e.g. " + string.Join(" ", f.Drivers.Take(3).Select(d => d.ImageFile)) + ")");
            Ok(f.LastMemTest != null && f.LastMemTest.Passed == true && f.LastMemTest.BadPages == 0, "Windows Memory Diagnostic 1101/1201: pass, 0 bad pages");

            // variants
            var legacy = Ev("BugCheck", 1001, 2, "2025-03-01T10:00:00Z", "<EventData><Data>The computer has rebooted from a bugcheck.  The bugcheck was: 0x1000007e (0xffffffffc0000005, 0xfffff80312345678, 0xffffd000a1b2c3d4, 0xffffd000a1b2c000). A dump was saved in: C:\\Windows\\MEMORY.DMP. Report Id: 030125-12345-01.</Data></EventData>");
            var nodump = Ev("Microsoft-Windows-WER-SystemErrorReporting", 1001, 2, "2025-03-02T10:00:00Z", "<EventData><Data Name='param1'>0x00000133 (0x0000000000000001, 0x0000000000001e00, 0xfffff8001a2fb320, 0x0000000000000000)</Data><Data Name='param2'></Data><Data Name='param3'>abc</Data></EventData>");
            var p41 = Ev("Microsoft-Windows-Kernel-Power", 41, 1, "2025-03-03T10:00:00Z", "<EventData><Data Name='BugcheckCode'>0</Data><Data Name='PowerButtonTimestamp'>133800000000000000</Data><Data Name='LongPowerButtonPressDetected'>true</Data></EventData>");
            var e6008 = Ev("EventLog", 6008, 2, "2025-03-04T10:00:00Z", "<EventData><Data>9:58:01 AM</Data><Data>\u200E3/\u200E4/\u200E2025</Data><Data></Data><Data></Data><Data>1</Data><Data></Data><Data></Data></EventData>");
            var whea = Ev("Microsoft-Windows-WHEA-Logger", 19, 3, "2025-03-05T10:00:00Z", "<EventData><Data Name='ErrorSource'>1</Data></EventData>") + Ev("Microsoft-Windows-WHEA-Logger", 18, 2, "2025-03-05T11:00:00Z", "<EventData/>");
            var ac = Ev("Application Error", 1000, 2, "2025-03-06T10:00:00Z", "<EventData><Data>game.exe</Data><Data>1.0</Data><Data>0</Data><Data>d3d12core.dll</Data></EventData>");
            var v = EventParse.Collect(new[] { "<Events>" + legacy + nodump + p41 + e6008 + whea + ac + "</Events>" });
            var lg = v.Incidents.FirstOrDefault(i => i.BlueScreen && i.Code == 0x7E);
            Ok(lg != null && lg.DumpFile == "MEMORY.DMP" && lg.Params.Length == 4 && lg.ReportId == "030125-12345-01", "1001 legacy whole-sentence variant (0x1000007e -> 0x7E, MEMORY.DMP, report id)");
            var nd = v.Incidents.FirstOrDefault(i => i.Code == 0x133);
            Ok(nd != null && nd.DumpFile == null, "1001 without a saved dump");
            var pb = v.Incidents.FirstOrDefault(i => !i.BlueScreen && i.Has41);
            Ok(pb != null && pb.PowerButton && pb.Words.Contains("power button"), "41 with the power button held: its own wording");
            var sh = v.Incidents.FirstOrDefault(i => i.Has6008 && !i.Has41);
            Ok(sh != null && sh.LastRunning.HasValue && sh.LastRunning.Value.Hour == 9 && sh.LastRunning.Value.Day == 4, "6008 without binary: localized text with direction marks parsed");
            Ok(v.Whea.Count == 2 && v.Whea.Count(w => w.Fatal) == 1, "WHEA: one corrected, one fatal");
            Ok(v.AppCrashes.Count == 1 && v.AppCrashes[0].App == "game.exe" && v.AppCrashes[0].Module == "d3d12core.dll", "app crash 1000: app + module");
            Ok(EventParse.ImageFile("\\??\\C:\\Program Files\\X\\drv.sys") == "drv.sys" && EventParse.ImageFile("\"C:\\a b\\svc.exe\" -k x") == "svc.exe" && EventParse.ImageFile("system32\\drivers\\wd\\KslD.sys") == "KslD.sys", "7045 image path -> file name");
        }

        // ================================================================ cdb output
        static void CdbParsing()
        {
            var d = FixtureDumps();
            var exp = new[] { new[] { "0x3B", "win32kfull", "win32kfull.sys", "AV_win32kfull!InternalRebuildHwndListForIMEClass", "chatapp.exe" },
                new[] { "0x3B", "nt", "ntkrnlmp.exe", "AV_nt!RtlRbRemoveNode", "svchost.exe" }, new[] { "0xBE", "nt", "ntkrnlmp.exe", "AV_nt!MiRaisedIrqlFault", "chatapp.exe" },
                new[] { "0x7E", "nt", "ntkrnlmp.exe", "AV_nt!RtlpHpVsSlotCompactChunks", "System" } };
            for (int i = 0; i < 4; i++)
            {
                var a = d[i]; var e = exp[i];
                Ok(a.Ok && Bugchecks.Hex(a.Code) == e[0] && a.ModuleName == e[1] && a.ImageName == e[2] && a.FailureBucket == e[3] && a.ProcessName == e[4], "dump " + (i + 1) + ": " + e[0] + " " + e[1] + " " + e[3]);
                Ok(a.Loaded.Count > 200 && a.Loaded.Any(m => m.Name == "vbxhv" && m.Image == "vbxhv.sys") && a.Loaded.Any(m => m.Image == "pshield.sys"), "dump " + (i + 1) + ": lm n parsed (" + a.Loaded.Count + " modules, the emulator's hypervisor among them)");
                Ok(a.Unloaded.Any(u => u.StartsWith("GRAIL-")) && a.Unloaded.Contains("grail.sys"), "dump " + (i + 1) + ": unloaded modules parsed (the GuardRail anti-cheat, truncated names too)");
                Ok(a.StackTop.Count >= 4 && a.StackTop[0].Contains("!") && !a.StackTop.Any(s => s.EndsWith("!KeBugCheckEx")), "dump " + (i + 1) + ": stack top (" + a.StackTop[0] + ")");
                Ok(a.CrashTime.HasValue && a.CrashTime.Value.Year == 2026 && a.CrashTime.Value.Month == 3 && a.MiniDump && a.Args.Length == 4, "dump " + (i + 1) + ": crash time " + Fmt.When(a.CrashTime) + ", minidump, 4 parameters");
            }
            Ok(d[0].BugcheckName == "SYSTEM_SERVICE_EXCEPTION" && d[2].BugcheckName == "ATTEMPTED_WRITE_TO_READONLY_MEMORY", "bugcheck names from !analyze");
            Ok(d[0].Place != d[1].Place && d.Select(x => x.Place).Distinct().Count() == 4, "4 different crash places");
            var bad = CdbParse.Parse("Microsoft (R) Windows Debugger\nCould not open dump file [x.dmp], HRESULT 0x80004005\n", "x.dmp");
            Ok(!bad.Ok && bad.Error.Contains("couldn't open"), "damaged dump: an error, not a crash");
            Ok(!CdbParse.Parse("", "y.dmp").Ok, "empty output: not ok");
            var unsym = CdbParse.Parse("BUGCHECK_CODE:  d1\n\nSTACK_TEXT:  \nffff`0001 ffff`0002 : 0 0 0 0 : nt+0x1234\nffff`0003 ffff`0004 : 0 0 0 0 : mydrv+0x55\n\nMODULE_NAME: mydrv\n", "z.dmp");
            Ok(unsym.Code == 0xD1 && !unsym.Symbolized && unsym.FaultModule == "mydrv" && PatternFinder.FrameModule(unsym.StackTop[1]) == "mydrv", "unsymbolized output still gives modules");
        }

        // ================================================================ Microsoft vs third-party
        static void Classification()
        {
            var facts = new Facts();
            foreach (var n in new[] { "ntkrnlmp.exe", "win32kfull.sys", "hal.dll", "dump_storport.sys", "dump_storpor", "Ntfs.sys", "WdFilter.sys", "NetworkPriva", "wesp_elam.sy", "mcupdate.dll", "stornvme.sys", "WUDFRd.sys" })
                Ok(Modules.Classify(n, n, facts).Windows, "Windows' own: " + n);
            foreach (var n in new[] { "vboxdrv.sys", "tap0901.sys", "WinDivert64.sys", "BEDaisy.sys", "EasyAntiChea", "nvlddmkm.sys", "vgk.sys", "WinRing0x64.sys", "RTCore64.sys", "vbxhv.sys", "GRAIL-CORE31", "pshield.sys", "klgbus.sys" })
                Ok(!Modules.Classify(n, n, facts).Windows, "third-party: " + n);
            Ok(Modules.Classify("vboxdrv", "vboxdrv.sys", facts).Category == "emulator" && Modules.Classify("vboxdrv", "vboxdrv.sys", facts).Vendor == "VirtualBox", "built-in list: VirtualBox = emulator");
            Ok(Modules.Classify("EasyAntiChea", "EasyAntiChea", facts).Category == "anticheat" && Modules.Classify("BEDaisy", "BEDaisy.sys", facts).Category == "anticheat", "built-in list: anti-cheat, truncated names too");
            Ok(Modules.Classify("tap0901", "tap0901.sys", facts).Category == "vpn" && Modules.Classify("WinDivert", "WinDivert64.sys", facts).Category == "vpn", "built-in list: VPN / packet filter drivers");
            var b = Modules.Classify("vbxhv", "vbxhv.sys", facts);
            Ok(b.Category == "emulator" && b.Risk == 3 && b.Vendor.Contains("VirtuaBox") && b.OnDisk == false, "the fixtures' (fictional) hypervisor: emulator, high risk, not on this PC any more");
            Ok(Modules.Classify("GRAIL-CORE31", "GRAIL-CORE31", facts).Category == "anticheat" && Modules.Classify("pshield", "pshield.sys", facts).Category == "vpn", "added products work like built-in ones (truncated anti-cheat name, VPN)");
            Ok(Modules.Classify("msinbox", "msinbox.sys", facts).Windows, "unknown file with Microsoft as company (and no other signer) = Windows");
            Ok(!Modules.Classify("contoso", "contoso.sys", facts).Windows && Modules.Classify("contoso", "contoso.sys", facts).Vendor == "Contoso Ltd", "Microsoft in the version info but signed by someone else = third-party (signer check)");
            Ok(!Modules.Classify("mystery", "mystery.sys", facts).Windows && Modules.Classify("mystery", "mystery.sys", facts).Vendor == "Some Vendor", "unknown third-party: vendor from the file");
            Ok(Modules.Key("pkt-tap.sys") == Modules.Key("pkt_tap"), "module name and image name match up (pkt_tap / pkt-tap.sys)");
        }

        // ================================================================ the pattern finder on the 4 made-up crashes
        static void PatternsOnFixtures()
        {
            var f = EventParse.Collect(FakeEvents.FromFolder(Path.Combine(Fix, "events")).Docs);
            var p = PatternFinder.Find(FixtureDumps(), f, new Facts());
            Func<IEnumerable<Suspect>, string, bool> has = (l, img) => l.Any(s => s.Info.Image.Equals(img, StringComparison.OrdinalIgnoreCase));
            Ok(p.Dumps == 4, "4 dumps analysed");
            Ok(has(p.Every, "vbxhv.sys") && has(p.Every, "pshield.sys") && has(p.Every, "psdivert.sys") && has(p.Every, "tlink.sys") && has(p.Every, "ewvad.sys"), "in EVERY crash: the emulator's hypervisor, two VPNs' drivers, virtual audio");
            Ok(p.Every.First().Info.Image == "vbxhv.sys", "the emulator's hypervisor ranked first among 'in every crash' (" + p.Every.First().Info.Image + ")");
            Ok(has(p.UnloadedEvery, "grail.sys") && has(p.UnloadedEvery, "GRAIL-CORE31"), "GuardRail anti-cheat: recently unloaded in every crash");
            Ok(!p.Every.Any(s => s.Info.Windows) && !has(p.Every, "ntkrnlmp.exe") && !has(p.Every, "win32kfull.sys"), "Windows' own modules never listed as suspects");
            Ok(has(p.Sometimes, "psguard.sys") && !has(p.Every, "psguard.sys"), "the VPN's threat-protection filter only sometimes");
            Ok(p.WindowsOwnFaults == 4 && p.DistinctPlaces == 4 && p.Stack.Count == 0, "all 4 crashed in Windows' own code, 4 places, no third-party code on the stack");
            var top = p.Top;
            Ok(top != null && top.Kind == "windows-own" && top.Confidence == "Likely" && top.Title.Contains("Windows' own code") && top.Title.Contains("RAM or a driver"), "verdict: corruption in Windows' own code -> RAM or a driver (Likely)");
            Ok(top.Body.Contains("vbxhv.sys") && top.Body.Contains("GuardRail") && (top.Body.Contains("pshield") || top.Body.Contains("psdivert") || top.Body.Contains("tlink")), "the verdict names the hypervisor, the anti-cheat and VPN drivers to look at first: " + string.Join(", ", top.Names));
            Ok(top.Body.Contains("Memory Diagnostic passed"), "the verdict mentions the passed memory test honestly");
            Ok(has(p.RecentInstalls, "vbxhv.sys"), "the emulator's hypervisor installed shortly before the first crash (7045)");
            Ok(p.Verdicts.Any(x => x.Kind == "power" && x.Title.Contains("without a dump")), "the hard shutdown has its own (weak) verdict");
            Ok(!p.Verdicts.Any(x => x.Kind == "hardware"), "no WHEA errors -> no hardware verdict");

            // same third-party driver on the stack
            var d1 = CdbParse.Parse("BUGCHECK_CODE:  d1\nMODULE_NAME: baddrv\nIMAGE_NAME:  baddrv.sys\nSYMBOL_NAME:  baddrv+1234\n\nSTACK_TEXT:  \nffff`0001 ffff`0002 : 0 : baddrv+0x1234\nffff`0003 ffff`0004 : 0 : nt!KiPageFault+0x1\n\nHALLOW_LM_BEGIN\nfffff800`00000000 fffff800`00100000   nt ntkrnlmp.exe\nfffff800`00200000 fffff800`00300000   baddrv baddrv.sys\nHALLOW_LM_END\n", "a.dmp");
            var d2 = CdbParse.Parse("BUGCHECK_CODE:  3b\nMODULE_NAME: nt\nSYMBOL_NAME:  nt!Foo+12\n\nSTACK_TEXT:  \nffff`0001 ffff`0002 : 0 : nt!Foo+0x12\nffff`0003 ffff`0004 : 0 : baddrv+0x99\n\nHALLOW_LM_BEGIN\nfffff800`00000000 fffff800`00100000   nt ntkrnlmp.exe\nfffff800`00200000 fffff800`00300000   baddrv baddrv.sys\nHALLOW_LM_END\n", "b.dmp");
            var q = PatternFinder.Find(new List<DumpAnalysis> { d1, d2 }, new Findings(), new Facts());
            Ok(q.Top != null && q.Top.Kind == "same-driver" && q.Top.Confidence == "Likely" && q.Top.Names.Contains("baddrv.sys"), "same third-party driver on the stack in 2 of 2 -> that driver (Likely)");
            var w = new Findings(); w.Whea.Add(new WheaEvent { Fatal = true, Id = 18, What = "Processor error (fatal)", Time = DateTime.Now });
            var r = PatternFinder.Find(new List<DumpAnalysis>(), w, new Facts());
            Ok(r.Top != null && r.Top.Kind == "hardware" && r.Top.Confidence == "Likely", "fatal WHEA error -> hardware (Likely)");
            var none = PatternFinder.Find(new List<DumpAnalysis>(), new Findings(), new Facts());
            Ok(none.Top != null && none.Top.Kind == "none", "nothing found: says so");
        }

        // ================================================================ health parsers
        static void HealthParsers()
        {
            foreach (var x in new[] { new object[] { "F5-6000J3636F16G", 6000 }, new object[] { "CMK32GX5M2B6000C36", 6000 }, new object[] { "KF560C36BBEK2-32", 6000 }, new object[] { "CP16G60C36U5B", 6000 },
                new object[] { "FLBD532G6000HC38ADC01", 6000 }, new object[] { "AX5U6000C3016G-B", 6000 }, new object[] { "F4-3600C16-16GTZNC", 3600 }, new object[] { "KVR32S22S8/16", 3200 }, new object[] { "M425R2GA3BB0-CQKOD", 0 }, new object[] { "", 0 } })
                Ok(HealthParse.RatedFromPart((string)x[0]) == (int)x[1], "rated speed from part number " + x[0] + " = " + x[1]);
            Fmt.Now = Demo.Today;
            var h = HealthParse.Read(Demo.Health());
            Ok(h.Bios != null && h.Bios.Version == "1404" && h.Bios.Date == new DateTime(2026, 1, 20) && !h.BiosOld, "BIOS: version + CIM date, recent");
            Ok(h.Ram != null && h.Ram.Sticks == 2 && h.Ram.ConfiguredMTs == 4800 && h.Ram.RatedMTs == 6000 && h.Ram.Type == "DDR5" && h.Ram.ProfileOff && !h.Ram.ProfileOn, "RAM: 4800 configured vs 6000 rated -> EXPO off");
            Ok(HealthParse.ProfileHint(h.Ram).Contains("EXPO / XMP looks OFF"), "EXPO hint wording");
            var on = HealthParse.Ram(new List<Dictionary<string, object>> { FakeHealth.Row("Capacity", 1L << 34, "ConfiguredClockSpeed", 6000, "Speed", 4800, "PartNumber", "F5-6000J3636F16G", "SMBIOSMemoryType", 34) });
            Ok(on.ProfileOn && !on.ProfileOff, "RAM at its rated 6000 -> EXPO on");
            var nv = h.Disks.First(d => d.Bus == "NVMe"); var sata = h.Disks.First(d => d.Bus == "SATA");
            Ok(nv.TempC == 36 && nv.WearPct == 2 && nv.SparePct == 100 && nv.PowerOnHours == 6120 && nv.MediaErrors == 0 && nv.Source.Contains("NVMe") && !nv.Warning, "NVMe health log: 36 C, 2% used, 100% spare, 6120 h, 0 media errors");
            Ok(sata.CountersNeedAdmin && sata.TempC == null && sata.Health == "Healthy", "SATA without admin: health shown, counters marked as needing admin");
            var worn = new DiskInfo(); HealthParse.Nvme(FakeHealth.NvmeLog(75, 5, 97, 40000, 9, 12), worn);
            Ok(worn.Warning && worn.MediaErrors == 12, "a worn, hot NVMe with media errors -> warning");
            Ok(!HealthParse.Nvme(new byte[512], new DiskInfo()), "an all-zero log = no data");
            var withCounters = HealthParse.Disks(new List<Dictionary<string, object>> { FakeHealth.Row("DeviceId", "0", "FriendlyName", "X", "BusType", 11, "MediaType", 4, "HealthStatus", 1) },
                new List<Dictionary<string, object>> { FakeHealth.Row("DeviceId", "0", "Temperature", 41, "Wear", 7, "PowerOnHours", 1200, "ReadErrorsUncorrected", 0) }, null);
            Ok(withCounters[0].TempC == 41 && withCounters[0].WearPct == 7 && withCounters[0].Health == "Warning" && withCounters[0].Warning, "reliability counters (as admin) + HealthStatus 1 = Warning");
            Ok(h.Stability.HasValue && Math.Abs(h.Stability.Value - 2.3) < 0.01, "Reliability Monitor: newest stability index");
            Ok(HealthParse.CimDate("20260917000000.000000+000") == new DateTime(2026, 9, 17) && HealthParse.CimDate(null) == null, "CIM dates");
            var old = HealthParse.Bios(new List<Dictionary<string, object>> { FakeHealth.Row("SMBIOSBIOSVersion", "0801", "ReleaseDate", "20230105000000.000000+000") }, null);
            Ok(new HealthReport { Bios = old }.BiosOld, "a BIOS from 2023 is old");
        }

        // ================================================================ next steps + report
        static State FixtureState()
        {
            var s = new State { F = EventParse.Collect(FakeEvents.FromFolder(Path.Combine(Fix, "events")).Docs), H = HealthParse.Read(Demo.Health()), CdbPath = "cdb.exe", UninstallInstalled = true };
            s.Dumps = FixtureDumps(); s.DumpFiles = s.Dumps.Select(d => d.DumpFile).ToList();
            s.P = PatternFinder.Find(s.Dumps, s.F, new Facts());
            return s;
        }
        static void StepsAndReport()
        {
            Fmt.Now = Demo.Today;
            var s = FixtureState(); var steps = NextSteps.Build(s);
            Func<string, Step> st = id => steps.FirstOrDefault(x => x.Id == id);
            Ok(st("copy") != null && st("copy").Done && st("analyse") != null && st("analyse").Done, "steps: dumps copied and analysed");
            var bs = steps.FirstOrDefault(x => x.Id == "drv-vbxhv");
            Ok(bs != null && bs.Done && bs.Title.Contains("no longer on this PC"), "steps: the emulator's driver is gone -> ticked");
            Ok(steps.Any(x => x.Id.StartsWith("drv-") && !x.Done && x.Action == "open-uninstall"), "steps: a remaining suspect driver -> \"Open in Hallow Uninstall\"");
            Ok(st("memtest") != null && st("memtest").Done && st("expo") != null && st("expo").Done, "steps: memory test passed, EXPO off (both ticked)");
            Ok(st("bios") != null && st("bios").Done, "steps: BIOS recent");
            var ver = st("verifier");
            Ok(ver != null && ver.Action == "verifier-text" && ver.Detail.Contains("verifier /reset") && !ver.Detail.Contains("vbxhv"), "steps: Driver Verifier as text only, naming installed suspects (not the removed one)");
            Ok(st("power") != null, "steps: power / temperature for the hard shutdown");
            var empty = NextSteps.Build(new State());
            Ok(empty.Count == 1 && empty[0].Done, "no crashes: nothing to do");
            var nodumps = new State { F = s.F }; var ns = NextSteps.Build(nodumps);
            Ok(ns.Any(x => x.Id == "copy" && !x.Done && x.Action == "copy-dumps"), "blue screens but no dumps -> \"Copy crash dumps\"");
            var nocdb = FixtureState(); nocdb.CdbPath = null; nocdb.Dumps.Clear(); var nc = NextSteps.Build(nocdb);
            Ok(nc.Any(x => x.Id == "cdb" && x.Action == "get-cdb" && x.Detail.Contains("winget")), "no cdb -> how to get it (winget / SDK), nothing downloaded");

            var rep = Report.Build(s, steps, "Windows 11", ScrubContext.Current());
            Ok(rep.Contains("# Hallow Doctor report") && rep.Contains("0x3B x2") && rep.Contains("0xBE") && rep.Contains("0x7E") && rep.Contains("vbxhv.sys") && rep.Contains("RAM or a driver"), "report: codes, the suspect driver and the verdict");
            Ok(rep.Contains("- [x]") && rep.Contains("- [ ]") && rep.Contains("not WinDbg"), "report: checklist and honest limits");
            Ok(!rep.Contains("\\Users\\") || rep.Contains("\\Users\\<user>"), "report: no user folders");
            var who = Environment.UserName; var pc = Environment.MachineName;
            Ok(rep.IndexOf(who, StringComparison.OrdinalIgnoreCase) < 0 && rep.IndexOf(pc, StringComparison.OrdinalIgnoreCase) < 0, "report: neither this user's name nor this PC's name appears");
        }

        static void Scrubbing()
        {
            var c = new ScrubContext { UserName = "alice", MachineName = "ALICE-DESKTOP", UserProfile = @"C:\Users\alice" };
            var s = Report.Scrub(@"Dump C:\Users\alice\Downloads\dumps\1.dmp on ALICE-DESKTOP, also c:\users\Bob\x.txt and D:\Users\carol\y; \\server\share\f.dmp; mail alice@example.com; Alice's PC; C:\Users\Public\ok", c);
            Ok(s.IndexOf("alice", StringComparison.OrdinalIgnoreCase) < 0 && !s.Contains("Bob") && !s.Contains("carol") && !s.Contains("ALICE-DESKTOP") && !s.Contains("server\\share") && !s.Contains("example.com"), "scrub: profile path, other users' folders, user name, PC name, UNC path, e-mail out");
            Ok(s.Contains("%USERPROFILE%") && s.Contains("<pc>") && s.Contains(@"C:\Users\Public\ok") && s.Contains("<email>"), "scrub: readable placeholders, public folder kept");
            Ok(Report.Scrub("vbxhv.sys 0x3B nt!RtlRbRemoveNode", c) == "vbxhv.sys 0x3B nt!RtlRbRemoveNode", "scrub leaves codes and driver names alone");
            Ok(Crash.NoPaths(@"Could not find C:\Users\alice\AppData\Local\HallowDoctor\dumps\x.dmp") == "Could not find <path>", "crash reports: paths scrubbed");
        }

        // ================================================================ the elevated helper's protocol (test mode: no admin prompt)
        static void HelperProtocol()
        {
            var src = Paths.Minidump; Directory.CreateDirectory(src); Directory.CreateDirectory(Path.Combine(src, "sub"));
            File.WriteAllText(Path.Combine(src, "032226-12048-01.dmp"), "PAGEDU64 fake dump one");
            File.WriteAllText(Path.Combine(src, "031826-9687-01.dmp"), "PAGEDU64 fake dump two");
            File.WriteAllText(Path.Combine(src, "notes.txt"), "not a dump");
            File.WriteAllText(Path.Combine(src, "has space.dmp"), "odd name");
            File.WriteAllText(Path.Combine(src, "sub", "nested.dmp"), "nested");
            var outside = Path.Combine(Dir, "outside"); Directory.CreateDirectory(outside);
            var exe = Process.GetCurrentProcess().MainModule.FileName;
            var r = DumpCopier.Run(new TestLauncher(), exe, false);
            var got = Directory.Exists(Paths.Dumps) ? Directory.GetFiles(Paths.Dumps).Select(Path.GetFileName).OrderBy(x => x).ToList() : new List<string>();
            Ok(r.Problem == null && r.Copied == 2 && r.Refused == 1, "helper copied the 2 dumps, refused the odd name (copied " + r.Copied + ", refused " + r.Refused + ", problem " + (r.Problem ?? "none") + ")");
            Ok(got.SequenceEqual(new[] { "031826-9687-01.dmp", "032226-12048-01.dmp" }), "only *.dmp from the Minidump folder itself (no .txt, no subfolder, no odd names) - into its own folder: " + string.Join(", ", got));
            Ok(File.ReadAllText(Path.Combine(Paths.Dumps, "032226-12048-01.dmp")) == "PAGEDU64 fake dump one", "copied byte for byte");
            Ok(Directory.GetFiles(src).Length == 4 && Directory.GetFiles(outside).Length == 0, "the source is untouched; nothing written elsewhere");
            Ok(!Directory.Exists(Paths.Plans) || Directory.GetFiles(Paths.Plans).Length == 0, "the task list and result are removed afterwards");
            var again = DumpCopier.Run(new TestLauncher(), exe, false);
            Ok(again.Copied == 0 && again.Skipped == 2, "a second copy skips what's already there");

            // tampering
            Directory.CreateDirectory(Paths.Plans);
            var plan = CopyPlan.New(); var pf = Path.Combine(Paths.Plans, plan.Id + ".json"); File.WriteAllText(pf, plan.Json());
            var sha = DumpCopy.Hash(pf);
            File.AppendAllText(pf, " ");
            Ok(new TestLauncher().Run(exe, pf, sha) == 4, "a task list changed after it was written is refused (4)");
            var op = Path.Combine(outside, "plan.json"); File.WriteAllText(op, CopyPlan.New().Json());
            Ok(new TestLauncher().Run(exe, op, DumpCopy.Hash(op)) == 3, "a task list outside Hallow Doctor's plans folder is refused (3)");
            var evil = new CopyPlan { Id = "evil", Tasks = new List<CopyTask> { new CopyTask { Op = "delete-everything" } } }; var ef = Path.Combine(Paths.Plans, "evil.json"); File.WriteAllText(ef, evil.Json());
            Ok(new TestLauncher().Run(exe, ef, DumpCopy.Hash(ef)) == 5, "an unknown task is refused (5)");
            Ok(!DumpCopy.IsSafeName("..\\x.dmp") && !DumpCopy.IsSafeName("a.dmp.exe") && !DumpCopy.IsSafeName("has space.dmp") && DumpCopy.IsSafeName("032226-12048-01.dmp"), "dump names checked");
            foreach (var f in new[] { pf, op, ef }) try { File.Delete(f); } catch { }
            // the app sees the copied dumps, unanalysed
            var ld = Controller.LoadDumps();
            Ok(ld.Item1.Count == 2 && ld.Item2.Count == 0, "the app lists 2 copied dumps, none analysed yet");
        }

        // ================================================================ pipe / status (counts only)
        static void PipeAndStatus()
        {
            Fmt.Now = Demo.Today;
            var src = new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = new Facts(), IsFake = true };
            var c = new Controller(src, new DoctorSettings(), false);
            c.St = FixtureState(); c.Recompute(false);
            Family.Stopping = false; Family.Serve("Doctor", c.Command);
            Func<string, string> send = line => { string reply = null; var t = new Thread(() => reply = Family.Send("Doctor", line, 15000)); t.Start(); Pump(() => !t.IsAlive, 20000); return reply; };
            Ok(Family.PipeName("Doctor").StartsWith("HallowFamily.Doctor." + Environment.UserName) && Family.PipeName("Doctor").Contains(".test"), "pipe name: HallowFamily.Doctor.<user> (+ a test suffix in test mode)");
            var ping = send("ping"); Ok(ping != null && ping.StartsWith("ok ") && ping.Contains("\"app\":\"Doctor\"") && ping.Contains("\"version\":\"" + Program.Version + "\""), "ping");
            var st = send("status");
            Ok(st != null && st.StartsWith("ok ") && st.Contains("\"blueScreens\":4") && st.Contains("\"unexpectedShutdowns\":1") && st.Contains("\"dumpsAnalysed\":4") && st.Contains("\"verdict\":\"windows-own\"") && st.Contains("\"memTest\":\"pass\""), "status: counts and states");
            var menu = send("menu");
            Ok(menu != null && menu.StartsWith("ok ") && menu.Contains("\"id\":\"patterns\""), "menu (Hub)");
            foreach (var reply in new[] { st, menu, ping, c.StatusJson() })
                Ok(reply != null && !reply.Contains("\\\\") && !reply.Contains(":\\") && !reply.Contains("vbxhv") && !reply.Contains("pshield") && !reply.Contains("grail") && !reply.Contains("GRAIL") && !reply.Contains(".dmp") && !reply.Contains(".sys") && !reply.Contains("0x") && reply.IndexOf(Environment.MachineName, StringComparison.OrdinalIgnoreCase) < 0,
                    "no driver, dump, code, path or PC name goes out: " + reply.Substring(0, Math.Min(40, reply.Length)));
            Ok(send("invoke nope").StartsWith("error"), "invoke: unknown item");
            Ok(send("open nowhere").StartsWith("error"), "open: unknown page");
            Ok(send("open patterns") == "error no window", "open needs the window (none in this test - nothing appears on screen)");
            Ok(send("frobnicate") == "error unknown command", "unknown command");
            c.Analysing = true; Ok(send("quit") == "error busy", "quit is refused while analysing");
            c.Analysing = false;
            Family.WriteStatus(c.StatusJson());
            var sj = File.ReadAllText(Path.Combine(Paths.Dir, "status.json"));
            Ok(sj.Contains("\"app\":\"Doctor\"") && !sj.Contains("\\\\") && !sj.Contains("vbxhv") && !sj.Contains(".sys"), "status.json in the data folder: counts only");
            Family.Stopping = true;
        }

        // ================================================================ v1.2: watch mode (fake events only - the real log is never watched)
        static string Utc(DateTime local) { return local.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture); }
        static string Ev41(DateTime t, int code) { return Ev("Microsoft-Windows-Kernel-Power", 41, 1, Utc(t), "<EventData><Data Name='BugcheckCode'>" + code + "</Data><Data Name='BugcheckParameter1'>0x0</Data><Data Name='BugcheckParameter2'>0x0</Data><Data Name='BugcheckParameter3'>0x0</Data><Data Name='BugcheckParameter4'>0x0</Data><Data Name='PowerButtonTimestamp'>0</Data></EventData>"); }
        static string Ev6008(DateTime t) { return Ev("EventLog", 6008, 2, Utc(t), "<EventData><Data>14:32:00</Data><Data>22/03/2026</Data></EventData>"); }
        static string Ev1001(DateTime t, string code) { return Ev("Microsoft-Windows-WER-SystemErrorReporting", 1001, 2, Utc(t), "<EventData><Data Name='param1'>" + code + " (0x0000000000000001, 0x0000000000000002, 0x0000000000000003, 0x0000000000000004)</Data><Data Name='param2'>C:\\Windows\\Minidump\\032226-99999-01.dmp</Data><Data Name='param3'>id-1</Data></EventData>"); }
        static void Watching()
        {
            var wf = Path.Combine(Paths.Dir, "watch.json"); if (File.Exists(wf)) File.Delete(wf);
            Ok(Throws(() => new RealWatchSource()), "the real event-log watcher refuses to exist in test mode");
            var src = new FakeWatchSource(); int changed = 0; src.Start(() => changed++);
            var shown = new List<NewCrash>();
            var start = new DateTime(2026, 3, 21, 20, 0, 0); var now = start;
            var w = new CrashWatch(src) { Now = () => now, CanShow = () => true, Show = nc => shown.Add(nc), Started = start.AddMinutes(-10) };
            src.Add(Ev41(start.AddDays(-3), 59));   // an old crash from before watching started
            Ok(w.Check() == null && w.Waiting == "baseline" && WatchState.Load().Seen == start.Ticks, "first check only sets the starting point (crashes from before aren't announced)");
            Ok(w.Check() == null && w.Waiting == null && shown.Count == 0, "the old crash is never announced");

            // a blue screen: 41 (code 126 = 0x7E) and 6008 at the next start, 1001 a little later
            var t0 = new DateTime(2026, 3, 22, 9, 15, 0);
            changed = 0; src.Add(Ev41(t0, 126)); src.Add(Ev6008(t0.AddSeconds(15))); src.Add(Ev("Service Control Manager", 7045, 4, Utc(t0.AddSeconds(20)), "<EventData><Data Name='ServiceName'>x</Data><Data Name='ImagePath'>x.sys</Data></EventData>"));
            Ok(changed == 3, "the fake source tells the watcher about each new event");
            now = t0.AddSeconds(30); w.Started = t0.AddSeconds(-5);
            Ok(w.Check() == null && w.Waiting == "settling", "waits while the restart's events are still coming in");
            now = t0.AddMinutes(3); w.Started = now.AddSeconds(-10);
            Ok(w.Check() == null && w.Waiting == "calm", "gives the sign-in a moment first");
            w.Started = t0.AddMinutes(-10); w.CanShow = () => false;
            Ok(w.Check() == null && w.Waiting == "game" && shown.Count == 0, "never during a full-screen game: it waits");
            w.CanShow = () => { throw new Exception("broken check"); };
            Ok(w.Check() == null && w.Waiting == "game", "a failing full-screen check counts as 'not now'");
            w.CanShow = () => true;
            var nc1 = w.Check();
            Ok(nc1 != null && shown.Count == 1 && nc1.BlueScreen && nc1.Code == 0x7E && nc1.Count == 1, "then ONE notification: blue screen 0x7E");
            Ok(nc1.Headline(t0.AddHours(1)).StartsWith("Your PC crashed at ") && nc1.Headline(t0.AddHours(1)).EndsWith(" - analyse it?") && nc1.Sub.Contains("0x7E"), "wording: \"" + nc1.Headline(t0.AddHours(1)) + "\" / " + nc1.Sub);
            var st = WatchState.Load();
            Ok(st.Pending != null && st.Pending.Code == 0x7E && st.Seen > t0.Ticks && st.Notified == now.Ticks, "watch.json: the crash waits to be looked at");
            Ok(w.Check() == null && shown.Count == 1, "nothing new: no second notification");
            src.Add(Ev1001(t0.AddMinutes(2), "0x0000007e")); now = t0.AddMinutes(6);
            Ok(w.Check() == null && shown.Count == 1 && WatchState.Load().Pending.Code == 0x7E, "WER's late 1001 of the same restart is folded in - no second notification");

            // a hard shutdown the next day while the first is still waiting
            var t1 = new DateTime(2026, 3, 23, 18, 0, 0);
            src.Add(Ev41(t1, 0)); src.Add(Ev6008(t1.AddSeconds(10))); now = t1.AddMinutes(4);
            var nc2 = w.Check();
            Ok(nc2 != null && shown.Count == 2 && !nc2.BlueScreen && nc2.Count == 2 && nc2.Sub.Contains("1 more since") && nc2.Sub.Contains("power loss"), "a later crash: a new notice, \"1 more since\", no blue screen: " + (nc2 == null ? "-" : nc2.Sub));
            var s2 = WatchState.Load(); s2.ClearPending(); s2.Save();
            Ok(WatchState.Load().Pending == null && WatchState.Load().Seen != 0, "dismissed: nothing waits, the starting point stays");
            Ok(CrashWatch.WhenWords(new DateTime(2026, 3, 22, 14, 32, 0), new DateTime(2026, 3, 22, 20, 0, 0)) == "at 14:32" && CrashWatch.WhenWords(new DateTime(2026, 3, 21, 14, 32, 0), new DateTime(2026, 3, 22, 9, 0, 0)) == "yesterday at 14:32" && CrashWatch.WhenWords(new DateTime(2026, 3, 2, 14, 32, 0), new DateTime(2026, 3, 22, 9, 0, 0)) == "on 2 Mar at 14:32", "\"at 14:32\" / \"yesterday at 14:32\" / \"on 2 Mar at 14:32\"");

            // full-screen check (Windows' answer and the foreground window are replaced - nothing is read from this desktop)
            var oldState = GameCheck.State; var oldFull = GameCheck.Fullscreen;
            try
            {
                GameCheck.State = () => 3; GameCheck.Fullscreen = () => false; bool d3d = GameCheck.Quiet();
                GameCheck.State = () => 4; bool pres = GameCheck.Quiet();
                GameCheck.State = () => 5; GameCheck.Fullscreen = () => true; bool borderless = GameCheck.Quiet();
                GameCheck.Fullscreen = () => false; bool desk = GameCheck.Quiet();
                Ok(!d3d && !pres && !borderless && desk, "quiet check: D3D full screen, presentation mode and a window covering the monitor all mean 'not now'");
            }
            finally { GameCheck.State = oldState; GameCheck.Fullscreen = oldFull; }

            // start at sign-in: a file in the test folder instead of the Run key
            AutoStart.Set(true);
            Ok(AutoStart.IsOn() && File.Exists(AutoStart.RunFile) && Paths.Inside(AutoStart.RunFile, Dir) && File.ReadAllText(AutoStart.RunFile).EndsWith("--watch"), "start at sign-in: test mode writes a file in the test folder (never the registry)");
            AutoStart.Set(false);
            Ok(!AutoStart.IsOn() && !File.Exists(AutoStart.RunFile), "turned off: the entry is gone");
            Ok(AutoStart.Command(@"X:\Apps\HallowDoctor.exe") == "\"X:\\Apps\\HallowDoctor.exe\" --watch", "the sign-in command runs --watch");

            // the Settings switch through the controller (no process is started in test mode)
            if (File.Exists(wf)) File.Delete(wf);
            Fmt.Now = Demo.Today;
            var c = new Controller(new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = new Facts(), IsFake = true }, new DoctorSettings(), false);
            c.St = FixtureState(); c.Recompute(false);
            Ok(!c.S.WatchCrashes && c.StatusJson().Contains("\"watching\":false") && c.StatusJson().Contains("\"newCrash\":false") && c.StatusJson().Contains("\"crashFreeDays\":"), "watch mode is off by default; status.json says so");
            c.SetWatch(true);
            Ok(c.S.WatchCrashes && AutoStart.IsOn() && WatchState.Load().Seen > 0 && DoctorSettings.Load().WatchCrashes, "turning it on: setting saved, sign-in entry, starting point set");
            c.SetWatch(false);
            Ok(!c.S.WatchCrashes && !AutoStart.IsOn() && !DoctorSettings.Load().WatchCrashes, "turning it off: setting and sign-in entry gone");
            // the window side: the new crash card's data, "open new", the menu
            c.Fresh = new NewCrash { Time = c.St.F.LastCrash.Value, EventTime = c.St.F.LastCrash.Value, BlueScreen = true, Code = 0x7E };
            var fi = c.FreshIncident();
            Ok(fi != null && fi.Code == 0x7E, "the watcher's crash is matched to its incident on the timeline");
            Ok(c.MenuItems().Any(o => o is Dictionary<string, object> && (string)((Dictionary<string, object>)o)["id"] == "new") && c.StatusJson().Contains("\"newCrash\":true"), "menu offers the new crash; status.json: newCrash true (no code or name)");
            Ok(c.Open("new") == "no window" && Controller.Pages.Contains("new"), "\"open new\" is a known page (needs the window - none in this test)");
            var ws = WatchState.Load(); ws.Set(c.Fresh); ws.Save();
            c.DismissFresh();
            Ok(c.Fresh == null && WatchState.Load().Pending == null, "dismissing clears the waiting crash in watch.json");
            if (File.Exists(wf)) File.Delete(wf);
        }

        // ================================================================ v1.2: the newest crash compared with the earlier ones
        static State MatchedFixtureState()
        {
            var s = FixtureState();
            var blue = s.F.Incidents.Where(i => i.BlueScreen).OrderBy(i => i.Time).ToList();
            var dumps = s.Dumps.OrderBy(d => d.CrashTime).ToList();
            for (int i = 0; i < Math.Min(blue.Count, dumps.Count); i++) dumps[i].DumpFile = blue[i].DumpFile;   // the fixture dumps get the names the events gave them
            s.DumpFiles = s.Dumps.Select(d => d.DumpFile).ToList(); s.P = PatternFinder.Find(s.Dumps, s.F, new Facts());
            return s;
        }
        static void Comparing()
        {
            Fmt.Now = Demo.Today;
            var s = MatchedFixtureState(); var L = s.P.Latest;
            Ok(L != null && !L.First && L.Crash.Code == 0x7E && L.Previous != null && !L.Previous.BlueScreen, "the newest crash (0x7E) is compared; the previous one was the hard shutdown");
            Ok(L.NewCode && L.Lines.Any(x => x.StartsWith("A new code: 0x7E") && x.Contains("0x3B") && x.Contains("0xBE")), "same bugcheck? no - a new code, with the earlier ones named");
            Ok(L.Analysed && L.RepeatDrivers.Count == 0 && L.Lines.Any(x => x.Contains("Windows' own code (nt) again")), "same driver on the stack? none - Windows' own code again");
            Ok(L.NewDrivers.Any(x => x.ImageFile == "psdivert.sys") && L.Lines.Any(x => x.StartsWith("Installed or updated since the previous crash") && x.Contains("psdivert.sys") && x.Contains("PacketShield")), "new driver since? psdivert.sys (updated 19 Mar) is named");
            Ok(L.Lines.Any(x => x.Contains("No third-party driver that wasn't already loaded")), "nothing loaded for the first time");
            Ok(s.P.Top.Body.Contains("The newest crash (") && s.P.Top.Body.Contains("a new code (0x7E)") && s.P.Top.Body.Contains("psdivert.sys"), "the top verdict's text is updated with the comparison");
            var rep = Report.Build(s, NextSteps.Build(s), "Windows 11", ScrubContext.Current());
            Ok(rep.Contains("### The newest crash compared with the earlier ones") && rep.Contains("Crash-free for "), "report: the comparison and the crash-free streak");

            // not analysed yet
            var na = MatchedFixtureState(); na.Dumps.RemoveAll(d => d.Code == 0x7E); na.P = PatternFinder.Find(na.Dumps, na.F, new Facts());
            Ok(!na.P.Latest.Analysed && na.P.Latest.Lines.Any(x => x.StartsWith("Its dump isn't analysed yet")), "new dump not analysed: says to copy and analyse it");

            // the same third-party driver on the stack again
            var d1 = CdbParse.Parse("BUGCHECK_CODE:  d1\nMODULE_NAME: baddrv\nIMAGE_NAME:  baddrv.sys\nSYMBOL_NAME:  baddrv+1234\n\nSTACK_TEXT:  \nffff`0001 ffff`0002 : 0 : baddrv+0x1234\n\nHALLOW_LM_BEGIN\nfffff800`00000000 fffff800`00100000   nt ntkrnlmp.exe\nfffff800`00200000 fffff800`00300000   baddrv baddrv.sys\nHALLOW_LM_END\n", "a.dmp");
            var d2 = CdbParse.Parse("BUGCHECK_CODE:  d1\nMODULE_NAME: nt\nSYMBOL_NAME:  nt!Foo+12\n\nSTACK_TEXT:  \nffff`0001 ffff`0002 : 0 : nt!Foo+0x12\nffff`0003 ffff`0004 : 0 : baddrv+0x99\n\nHALLOW_LM_BEGIN\nfffff800`00000000 fffff800`00100000   nt ntkrnlmp.exe\nfffff800`00200000 fffff800`00300000   baddrv baddrv.sys\nfffff800`00400000 fffff800`00500000   newfilt newfilt.sys\nHALLOW_LM_END\n", "b.dmp");
            var f = new Findings();
            f.Incidents.Add(new Incident { Time = new DateTime(2026, 3, 10, 20, 0, 0), BlueScreen = true, Code = 0xD1, DumpFile = "a.dmp", Has1001 = true });
            f.Incidents.Add(new Incident { Time = new DateTime(2026, 3, 14, 20, 0, 0), BlueScreen = true, Code = 0xD1, DumpFile = "b.dmp", Has1001 = true });
            f.Drivers.Add(new DriverInstall { Time = new DateTime(2026, 3, 12, 9, 0, 0), ImageFile = "newfilt.sys", Kernel = true });
            f.Drivers.Add(new DriverInstall { Time = new DateTime(2026, 3, 12, 9, 0, 0), ImageFile = "ntfs.sys", Kernel = true });
            var marks = new List<ChangeMark> { ChangeMark.New("Updated the VPN", new DateTime(2026, 3, 11, 12, 0, 0)), ChangeMark.New("too early", new DateTime(2026, 3, 1)) };
            var cmp = CrashCompare.For(f.Incidents[1], f, new List<DumpAnalysis> { d1, d2 }, new Facts(), marks);
            Ok(cmp.SameCode == 1 && cmp.Lines.Any(x => x.StartsWith("Same code as 1 earlier crash: 0xD1")), "same bugcheck? yes - 0xD1 again");
            Ok(cmp.SameDriverAgain && cmp.RepeatDrivers.Contains("baddrv.sys") && cmp.Lines.Any(x => x.StartsWith("baddrv.sys") && x.Contains("on the stack again")), "same driver on the stack? yes - baddrv.sys again");
            Ok(cmp.FirstTime.Contains("newfilt.sys") && cmp.NewDrivers.Count == 1 && cmp.NewDrivers[0].ImageFile == "newfilt.sys", "new driver since? newfilt.sys - installed since and loaded for the first time (Windows' own ntfs.sys left out)");
            Ok(cmp.ChangesBefore.Count == 1 && cmp.Lines.Any(x => x.Contains("\"Updated the VPN\"") && x.Contains("didn't stop")), "it came after a change you marked (only the one between the two crashes)");
            Ok(cmp.Summary.Contains("baddrv.sys on the stack again") && cmp.Summary.Contains("same code"), "summary sentence: " + cmp.Summary);
            var first = CrashCompare.For(f.Incidents[0], f, new List<DumpAnalysis> { d1, d2 }, new Facts(), null);
            Ok(first.First && first.Summary == null && first.Lines[0].StartsWith("The first crash"), "the first crash: nothing to compare with yet");
            var one = PatternFinder.Find(new List<DumpAnalysis> { d1 }, new Findings { Incidents = new List<Incident> { f.Incidents[0] } }, new Facts());
            Ok(one.Top != null && !one.Top.Body.Contains("The newest crash ("), "one crash only: the verdict isn't padded with a comparison");
        }

        // ================================================================ v1.2: before / after marks, crash-free streak, old settings, SIDs
        static void BeforeAfterAndSettings()
        {
            var f = new Findings();
            f.Incidents.Add(new Incident { Time = new DateTime(2026, 3, 1, 12, 0, 0) });
            f.Incidents.Add(new Incident { Time = new DateTime(2026, 3, 9, 12, 0, 0) });
            f.Incidents.Add(new Incident { Time = new DateTime(2026, 3, 11, 12, 0, 0) });
            var now = new DateTime(2026, 3, 15, 18, 0, 0);
            Ok(Streak.Current(f, now) == 4 && Streak.Longest(f, now) == 8 && Streak.Current(new Findings(), now) == null, "crash-free: 4 days now, longest gap 8 days, none = no streak");
            Ok(Streak.DaysText(0) == "under a day" && Streak.DaysText(1) == "1 day" && Streak.DaysText(5) == "5 days", "streak words");
            var before = ChangeMark.New("EXPO off", new DateTime(2026, 3, 5, 9, 0, 0)); var after = ChangeMark.New("Removed the emulator", new DateTime(2026, 3, 12, 9, 0, 0));
            Ok(Streak.Since(before, f, now) == "2 crashes since (last 11 Mar 2026)" && Streak.Since(after, f, now) == "No crash since - 3 crash-free days", "since each mark: \"" + Streak.Since(before, f, now) + "\" / \"" + Streak.Since(after, f, now) + "\"");
            Ok(ChangeMark.New("   ", now) == null && ChangeMark.New(new string('x', 200), now).Text.Length == 80 && ChangeMark.New("a\r\nb", now).Text == "a  b", "marks: empty refused, long cut to 80, one line");

            // a settings file from 1.1 (no WatchCrashes, no Changes) loads with safe defaults
            var sf = Path.Combine(Paths.Dir, "settings.json");
            File.WriteAllText(sf, "{\"Look\":\"dark\",\"UseHallowAccent\":true,\"SymbolDownload\":false,\"ShowAppCrashes\":false,\"DaysBack\":30,\"CdbPath\":null,\"LastUpdateCheck\":null,\"LastCrashShown\":null}");
            var old = DoctorSettings.Load();
            Ok(old.DaysBack == 30 && !old.SymbolDownload && !old.WatchCrashes && old.Marks.Count == 0, "a 1.1 settings file loads: watch off, no marks, the rest kept");
            File.WriteAllText(sf, "{\"Changes\":null,\"WatchCrashes\":true}");
            var nul = DoctorSettings.Load(); Ok(nul.WatchCrashes && nul.Marks != null && nul.Marks.Count == 0, "\"Changes\": null is fine");
            var ns = new DoctorSettings(); ns.Marks.Add(before); ns.Save();
            var back = DoctorSettings.Load(); var json = File.ReadAllText(sf);
            Ok(back.Marks.Count == 1 && back.Marks[0].Text == "EXPO off" && back.Marks[0].When == before.When && !json.Contains("\"Marks\"") && !json.Contains("\"When\""), "marks round-trip through settings.json (no computed fields written)");
            File.Delete(sf);

            // controller: add / remove (asks first - in --snap mode it doesn't show the question)
            var c = new Controller(new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = new Facts(), IsFake = true }, new DoctorSettings(), true);
            Fmt.Now = Demo.Today;
            Ok(c.AddChange("  ") != null && c.S.Marks.Count == 0, "an empty mark is refused with a hint");
            Ok(c.AddChange("Turned EXPO off") == null && c.S.Marks.Count == 1 && c.St.Changes.Count == 1 && c.S.Marks[0].When == Demo.Today, "a mark gets today's date and reaches the state");
            c.RemoveChange(c.S.Marks[0], null);
            Ok(c.S.Marks.Count == 0 && c.St.Changes.Count == 0, "removing a mark");
            Ok(!c.StatusJson().Contains("EXPO"), "status.json: marks are counted, never quoted");

            // the report: marks with before / after words; SIDs scrubbed
            var s = FixtureState(); s.Changes = Demo.Changes();
            var rep = Report.Build(s, NextSteps.Build(s), "Windows 11", ScrubContext.Current());
            Ok(rep.Contains("### Changes made (before / after)") && rep.Contains("Turned EXPO off") && rep.Contains("since"), "report: the changes you marked, with crashes / crash-free days since");
            var sc = new ScrubContext { UserName = "alice", MachineName = "ALICE-DESKTOP", UserProfile = @"C:\Users\alice" };
            var sid = Report.Scrub("owner S-1-5-21-1111111111-2222222222-3333333333-1001, cloud S-1-12-1-111-222-333-444, system S-1-5-18", sc);
            Ok(!sid.Contains("1111111111") && !sid.Contains("S-1-12-1-111") && sid.Contains("<sid>") && sid.Contains("S-1-5-18"), "scrub: account SIDs out (well-known ones like S-1-5-18 kept)");
        }

        // ================================================================ v1.3: more from cdb (lmvm, !thread, .cxr) - made-up output in cdb's layout
        const string BugStack = "BUGCHECK_CODE:  3b\nBUGCHECK_P1: c0000005\nBUGCHECK_P2: fffff8034b21a2b0\nBUGCHECK_P3: fffffe04dcd36820\nBUGCHECK_P4: 0\nMODULE_NAME: tlink\nIMAGE_NAME:  tlink.sys\nSYMBOL_NAME:  tlink+1a2b0\n\nSTACK_TEXT:  \n" +
            "ffffe40c`5d6a6eb8 fffff803`47e2b4a9 : 00000000`0000003b : nt!KeBugCheckEx\nffffe40c`5d6a6ec0 fffff803`47e2a8fc : 0 : nt!KiBugCheckDispatch+0x69\nffffe40c`5d6a7000 fffff803`47c1b0ff : 0 : nt!KiSystemServiceHandler+0x7c\n\nSTACK_COMMAND: kb\n\n" +
            "HALLOW_LM_BEGIN\nfffff800`00000000 fffff800`00100000   nt ntkrnlmp.exe\nfffff803`4b200000 fffff803`4b231000   tlink tlink.sys\nHALLOW_LM_END\n";
        static void MoreFromCdb()
        {
            Fmt.Now = Demo.Today;
            var a = CdbParse.Parse(BugStack, "e.dmp");
            Ok(a.Ok && a.BugcheckStack && a.ContextCmd == ".cxr 0xfffffe04dcd36820", "!analyze showed only the bugcheck's stack (KeBugCheckEx, STACK_COMMAND kb) -> context from 0x3B's 3rd parameter: " + a.ContextCmd);
            var cmds = CdbMore.Commands(a);
            Ok(cmds != null && cmds.Contains("lmvm tlink") && cmds.Contains("!thread") && cmds.Contains(".cxr 0xfffffe04dcd36820; kn 20; .cxr") && cmds.EndsWith("q") && !cmds.Contains("\""), "second pass: lmvm of the blamed module, !thread, .cxr + kn, then quit: " + cmds);
            var d4 = FixtureDumps()[3];
            Ok(!d4.BugcheckStack && d4.ContextCmd == ".cxr 0xffffb0090052e6d0" && CdbMore.Commands(d4) == ".echo HALLOW_LMVM_BEGIN; lmvm nt; .echo HALLOW_LMVM_END; q", "!analyze already used the context (.cxr in STACK_COMMAND): only lmvm, no !thread");
            var evil = CdbParse.Parse("BUGCHECK_CODE:  d1\nMODULE_NAME: x;.shell del\n", "f.dmp");
            Ok(CdbMore.Commands(evil) == null, "a module name that isn't a plain name never reaches cdb's command line");
            Ok(Cdb.Arguments("a.dmp", "srv*x", cmds).Contains("-c \"" + cmds + "\"") && Cdb.Commands.Contains("!analyze -v"), "the first pass is unchanged; the second has its own command list");

            var more = CdbMore.Parse(Fx("dump5.more.txt")); a.More = more;
            Ok(more != null && more.Module != null && more.Module.Image == "tlink.sys" && more.Module.FileVersion == "0.14.1.0" && more.Module.Company == "TunnelLink Networks" && more.Module.Built == new DateTime(2021, 11, 30, 14, 2, 11), "lmvm: image, version, company, build date");
            Ok(more.Thread != null && more.Thread.Processor == 6 && more.Thread.Process == "chatapp.exe" && more.Thread.Frames.Count == 6 && more.Thread.Frames[0] == "nt!KeBugCheckEx", "!thread: processor, process, the thread's stack");
            Ok(more.Context != null && more.Context.Source == ".cxr" && more.Context.Frames.Count == 6 && more.Context.Frames[0] == "tlink+0x1a2b0" && more.Context.Frames[2] == "NETIO!ProcessCallout+0x660", "kn after .cxr: the faulting code's own stack");
            var words = CdbMore.Words(a, new Facts());
            Ok(words.Count == 3 && words[0].Contains("tlink.sys: from TunnelLink Networks, version 0.14.1.0, built 30 Nov 2021") && words[1].StartsWith("At the saved exception context") && words[1].Contains("third-party code on it - tlink.sys (TunnelLink VPN)") && words[2].Contains("only Windows' own code"), "in plain words: " + string.Join(" | ", words));
            var rep = CdbMore.Lmvm("start             end                 module name\nfffff800`00000000 fffff800`00100000   nt         (pdb symbols)\n    Image name: ntkrnlmp.exe\n    Timestamp:        1A2B3C4D (This is a reproducible build file hash, not a timestamp)\n");
            Ok(rep != null && rep.Reproducible && !rep.Built.HasValue && CdbMore.ModuleWords(rep, null).Contains("no build date"), "a reproducible-build hash is not shown as a date");
            Ok(CdbMore.Parse("") == null && CdbMore.Parse("nothing useful here") == null, "empty / unrelated output: nothing");
            // the pattern finder sees third-party code on the saved context's stack
            var p = PatternFinder.Find(new List<DumpAnalysis> { a }, new Findings(), new Facts());
            Ok(p.Stack.Any(s => s.Info.Image == "tlink.sys"), "the pattern finder counts tlink.sys on the stack (from the second pass)");
            // the controller loads the second pass's cached output next to the first
            Directory.CreateDirectory(Paths.Dumps); Directory.CreateDirectory(Paths.Analysis);
            var dn = "032026-10204-01.dmp"; File.WriteAllText(Path.Combine(Paths.Dumps, dn), "PAGEDU64 fake");
            File.WriteAllText(Cdb.CacheFile(dn), BugStack);
            var ld = Controller.LoadDumps(); var la = ld.Item2.First(x => x.DumpFile == dn);
            Ok(!la.MoreRead && la.More == null && new State { Dumps = ld.Item2, DumpFiles = ld.Item1 }.MissingMore == 1, "analysed before 1.3: \"Read more details\" offered");
            File.WriteAllText(Cdb.MoreFile(dn), Fx("dump5.more.txt"));
            la = Controller.LoadDumps().Item2.First(x => x.DumpFile == dn);
            Ok(la.MoreRead && la.More != null && la.More.Module.Company == "TunnelLink Networks", "the cached second pass is loaded");
            var st = new State { Dumps = new List<DumpAnalysis> { la }, DumpFiles = new List<string> { dn } }; st.P = PatternFinder.Find(st.Dumps, st.F, new Facts());
            var r = Report.Build(st, NextSteps.Build(st), "Windows 11", ScrubContext.Current(), new Facts());
            Ok(r.Contains("Blamed module tlink.sys: from TunnelLink Networks") && r.Contains("(.cxr)") && r.Contains("tlink+0x1a2b0") && r.Contains("The faulting thread's own stack"), "report: more from the debugger");
            foreach (var f in new[] { Path.Combine(Paths.Dumps, dn), Cdb.CacheFile(dn), Cdb.MoreFile(dn) }) File.Delete(f);
        }

        // ================================================================ v1.3: driver age + anti-cheat as information only
        static void DriverAge()
        {
            Fmt.Now = Demo.Today;
            var inf = DriverAges.FromInf("[Version]\r\nSignature=\"$WINDOWS NT$\"\r\nClass=Net\r\nDriverVer = 08/14/2019,2.2.0.0\r\n");
            Ok(inf != null && inf.Date == new DateTime(2019, 8, 14) && inf.Version == "2.2.0.0" && inf.From == "driver package", "INF DriverVer -> date and version (month/day/year)");
            Ok(DriverAges.FromInf("DriverVer=13/40/2019") == null && DriverAges.FromInf("no version") == null, "a broken DriverVer is ignored");
            Ok(DriverAges.IsOld(inf, Fmt.Now) && !DriverAges.IsOld(new DriverAge { Date = new DateTime(2025, 1, 1) }, Fmt.Now) && !DriverAges.IsOld(null, Fmt.Now), "older than " + DriverAges.OldYears + " years = old");
            var facts = new FakeFileFacts().Add("pshield.sys", "PacketShield", null).Add("psdivert.sys", "PacketShield", null).Add("tlink.sys", "TunnelLink", null).Add("grail.sys", "GuardRail", null)
                .Dated("psdivert.sys", new DateTime(2019, 8, 14), "2.2.0.0").Dated("pshield.sys", new DateTime(2025, 6, 2), "4.12.0.3").Dated("grail.sys", new DateTime(2018, 1, 5), "1.0.0.0");
            var s = FixtureState(); s.P = PatternFinder.Find(s.Dumps, s.F, facts);
            Ok(s.P.Aged.Count == 3 && s.P.Aged[0].Info.Image == "grail.sys" && s.P.OldDrivers.Count == 2 && s.P.OldDrivers.Any(x => x.Info.Image == "psdivert.sys"), "drivers seen in crashes get their date, oldest first; 2 are old (" + string.Join(", ", s.P.Aged.Select(x => x.Info.Image)) + ")");
            Ok(!s.P.Aged.Any(x => x.Info.Image.StartsWith("vbxhv")) && !s.P.Aged.Any(x => x.Info.Windows), "only third-party drivers still on this PC");
            var steps = NextSteps.Build(s);
            var gs = new State { F = new Findings(), UninstallInstalled = true, Dumps = new List<DumpAnalysis> { CdbParse.Parse("BUGCHECK_CODE:  d1\nMODULE_NAME: grail\nIMAGE_NAME:  grail.sys\nSYMBOL_NAME:  grail+1234\n\nSTACK_TEXT:  \nffff`0001 ffff`0002 : 0 : grail+0x1234\n\nHALLOW_LM_BEGIN\nfffff800`00000000 fffff800`00100000   nt ntkrnlmp.exe\nfffff800`00200000 fffff800`00300000   grail grail.sys\nHALLOW_LM_END\n", "g.dmp") } };
            gs.DumpFiles = new List<string> { "g.dmp" }; gs.P = PatternFinder.Find(gs.Dumps, gs.F, facts);
            var ac = NextSteps.Build(gs).FirstOrDefault(x => x.Id == "drv-grail");
            Ok(ac != null && ac.Title.StartsWith("Anti-cheat: ") && ac.Title.Contains("information only") && ac.Action == null && ac.Body.Contains("never removes, disables or touches anti-cheat or game files"), "anti-cheat: named as anti-cheat, information only, no remove / uninstall button");
            Ok(!steps.Any(x => x.Title.StartsWith("Remove or update") && x.Title.Contains("GuardRail")), "never \"remove or update\" for anti-cheat");
            var old = steps.FirstOrDefault(x => x.Id == "old-drivers");
            Ok(old != null && old.Body.Contains("psdivert.sys") && !old.Body.Contains("grail.sys"), "old drivers step (anti-cheat left out): " + (old == null ? "-" : old.Title));
            Ok(NextSteps.VerifierFor(s.P).IndexOf("grail", StringComparison.OrdinalIgnoreCase) < 0, "Driver Verifier text still leaves anti-cheat out");
            var rep = Report.Build(s, steps, "Windows 11", ScrubContext.Current());
            Ok(rep.Contains("### Driver age") && rep.Contains("| psdivert.sys |") && rep.Contains("14 Aug 2019") && rep.Contains("Information only - Hallow Doctor never removes, disables or touches anti-cheat"), "report: driver age table, anti-cheat as information only");
            Ok(PatternFinder.Find(s.Dumps, s.F, new Facts()).Aged.Count == 0, "without dates (a file reader that can't tell): no driver age, nothing breaks");
        }

        // ================================================================ v1.3: WHEA error records (made-up, in CPER layout)
        static string Whea(int id, int level, string utc, byte[] rec, string extra) { return Ev("Microsoft-Windows-WHEA-Logger", id, level, utc, "<EventData><Data Name='ErrorSource'>1</Data>" + (extra ?? "") + (rec != null ? "<Data Name='Length'>" + rec.Length + "</Data><Data Name='RawData'>" + WheaRecord.ToHex(rec) + "</Data>" : "") + "</EventData>"); }
        static void WheaDetails()
        {
            var x = "<Events>" + Whea(19, 3, "2026-03-12T19:03:00Z", WheaRecord.Processor(2, 6, 1, 2), null) + Whea(19, 3, "2026-03-17T20:40:00Z", WheaRecord.Processor(2, 6, 1, 2), null) +
                Whea(18, 2, "2026-03-18T20:40:00Z", WheaRecord.Processor(1, 6, 8, 0), null) +
                Whea(17, 3, "2026-03-19T20:40:00Z", WheaRecord.PcieDevice(2, 0x10DE, 0x2704, 0x03, 0x00, 1, 0, 0, 0), null) +
                Whea(47, 3, "2026-03-20T20:40:00Z", WheaRecord.Memory(2, 2, 1, 2), null) +
                Whea(19, 3, "2026-03-21T20:40:00Z", null, "<Data Name='ApicId'>0xa</Data><Data Name='MCABank'>5</Data>") +
                Whea(19, 3, "2026-03-22T20:40:00Z", new byte[] { 1, 2, 3 }, null) + "</Events>";
            var f = EventParse.Collect(new[] { x });
            var w = f.Whea.OrderBy(e => e.Time).ToList();
            Ok(w.Count == 7, "7 WHEA events read");
            Ok(w[0].Decoded && w[0].Part == "processor" && w[0].Where == "Processor core (APIC id 6)" && w[0].Kind == "cache error (level 2)" && !w[0].Fatal && w[0].Plain.EndsWith("(corrected)"), "processor record: core (APIC id 6), cache error level 2, corrected: " + w[0].Plain);
            Ok(w[2].Fatal && w[2].Kind.StartsWith("internal error") && w[2].Plain.Contains("(fatal)"), "the record's own severity: fatal");
            Ok(w[3].Part == "pcie" && w[3].Where.Contains("graphics card") && w[3].Where.Contains("NVIDIA") && w[3].Where.Contains("bus 1, device 0, function 0"), "PCIe record: " + w[3].Where);
            Ok(w[4].Part == "memory" && w[4].Where == "Memory (module 2, bank 1)" && w[4].Kind == "single-bit ECC error", "memory record: " + w[4].Plain);
            Ok(w[5].Decoded && w[5].Where == "Processor core (APIC id 10)" && w[5].Kind == "machine-check bank 5", "no record: the named fields (ApicId 0xa, MCABank 5)");
            Ok(!w[6].Decoded && w[6].Plain == w[6].What, "a broken record: no crash, the old wording");
            var sum = WheaDecode.Summary(w);
            Ok(sum.Any(l => l.StartsWith("All the processor errors came from one core (APIC id 6)")) == false && sum.Any(l => l.Contains("2 different cores")), "two cores: a whole-CPU setting: " + string.Join(" | ", sum));
            var one = WheaDecode.Summary(w.Take(2).ToList());
            Ok(one.Count == 1 && one[0].StartsWith("All the processor errors came from one core (APIC id 6)"), "one core again and again: says so");
            Ok(sum.Any(l => l.Contains("graphics card") && l.Contains("link speed")) && sum.Any(l => l.StartsWith("Memory (module 2, bank 1)")), "PCIe and memory advice");
            var p = PatternFinder.Find(new List<DumpAnalysis>(), f, new Facts());
            Ok(p.Top.Kind == "hardware" && p.Top.Body.Contains("2 different cores") && p.Top.Body.Contains("graphics card"), "the hardware verdict says where");
            var s = new State { F = f, H = HealthParse.Read(Demo.Health()) };
            Ok(Report.Build(s, NextSteps.Build(s), "Windows 11", ScrubContext.Current()).Contains("Hardware errors (WHEA), decoded:"), "report: decoded WHEA lines");
            Ok(WheaDecode.Parse(new byte[200]) == null && WheaDecode.Hex("zz") == null, "not a CPER record: ignored");
        }

        // ================================================================ v1.3: SATA SMART through the helper (test mode: made-up drives, no admin prompt)
        static void SataSmart()
        {
            Ok(Throws(() => new RealSmartReader()), "the real SMART reader refuses to exist in test mode");
            var t = FakeSmartReader.Table(8, 2, 1, 34, 9214);
            var a = SmartParse.Attributes(WheaDecode.Hex(t));
            Ok(a[5] == 8 && a[197] == 2 && a[198] == 1 && a[194] == 34 && a[9] == 9214, "attribute table: 5 / 197 / 198 / 194 / 9");
            Ok(SmartParse.Model(@"IDE\DiskWDC_WD20EZBX-00AYRA0___________________01.01A01\5&2a1b3c&0&1.0.0") == "WDC WD20EZBX-00AYRA0 01.01A01" && SmartParse.Model(@"SCSI\Disk&Ven_&Prod_Fabrikam_SATA_SSD\4&1a2b&0&000000") == "Fabrikam SATA SSD", "model words from the instance name (the device instance is left out)");
            File.WriteAllText(FakeSmartReader.FilePath, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new List<SmartRaw> {
                new SmartRaw { Instance = @"SCSI\Disk&Ven_&Prod_Fabrikam_SATA_SSD_1TB\4&1a2b3c4d&0&000000", Data = FakeSmartReader.Table(0, 0, 0, 33, 1200) },
                new SmartRaw { Instance = @"IDE\DiskContoso_HDD_2TB______________1.0\5&aa&0&1.0.0", Data = t, PredictFailure = false } }));
            var exe = Process.GetCurrentProcess().MainModule.FileName;
            var r = DumpCopier.Run(new TestLauncher(), exe, false, DumpCopy.SmartOp);
            Ok(r.Problem == null && r.Smart.Count == 2 && r.Copied == 0, "the helper's second task returns 2 drives' SMART tables (nothing copied)");
            Ok(!Directory.Exists(Paths.Plans) || Directory.GetFiles(Paths.Plans).Length == 0, "its task list and result are removed afterwards");
            var disks = r.Smart.Select(SmartParse.Disk).ToList();
            Ok(!disks[0].Warning && disks[1].Warning && disks[1].Pending == 2 && SmartParse.Advice(disks[1]).StartsWith("Back up"), "a drive with pending / uncorrectable sectors needs attention");
            Ok(SmartParse.Words(disks[1]).Contains("8 reallocated sectors") && SmartParse.Words(disks[1]).Contains("2 pending sectors") && SmartParse.Words(disks[0]).Contains("no reallocated sectors"), "plain words: " + SmartParse.Words(disks[1]));
            var h = HealthParse.Read(Demo.Health());
            var res = new SmartResult { Read = "2026-03-23T14:20:00", Disks = disks };
            Ok(SmartParse.For(h.Disks.First(d => d.Bus == "SATA"), res) == disks[0] && SmartParse.For(h.Disks.First(d => d.Bus == "NVMe"), res) == null, "matched to its disk by model");
            SmartParse.Save(res); var back = SmartParse.Load();
            Ok(back != null && back.Disks.Count == 2 && back.Disks[1].Pending == 2 && Paths.Inside(Path.Combine(Paths.LocalDir, "smart.json"), Dir), "kept in the (test) data folder, round-trips");
            var s = new State { F = new Findings(), H = h, Smart = res };
            Ok(NextSteps.Build(s).Any(x => x.Id.StartsWith("smart-") && x.Title.Contains("Contoso")), "next steps: back up the drive with bad sectors");
            Ok(Report.Build(s, NextSteps.Build(s), "Windows 11", ScrubContext.Current()).Contains("SATA SMART Contoso HDD 2TB 1.0: ") && !Report.Build(s, NextSteps.Build(s), "Windows 11", ScrubContext.Current()).Contains("5&aa"), "report: SMART per drive, no device instance ids");
            var c = new Controller(new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = new Facts(), IsFake = true }, new DoctorSettings(), false);
            Ok(!c.StatusJson().Contains("Contoso") && !c.StatusJson().Contains("smart"), "status.json unchanged (counts only)");
            File.Delete(FakeSmartReader.FilePath); File.Delete(Path.Combine(Paths.LocalDir, "smart.json"));
        }

        // ================================================================ v1.3: the memory dump (a fake MEMORY.DMP in the test folder)
        static void MemoryDump()
        {
            Fmt.Now = Demo.Today;
            var src = Paths.MemoryDump; Ok(Paths.Inside(src, Dir), "test mode: MEMORY.DMP is a fake one in the test folder");
            Directory.CreateDirectory(Path.GetDirectoryName(src));
            File.WriteAllText(src, "PAGEDU64 fake kernel memory dump"); var when = new DateTime(2026, 3, 22, 2, 38, 0); File.SetLastWriteTime(src, when);
            var before = Directory.Exists(Paths.Dumps) ? Directory.GetFiles(Paths.Dumps).Length : 0;
            var m = MemDumpInfo.Probe(src, new List<string>());
            Ok(m != null && m.Size == new FileInfo(src).Length && m.Written == when && !m.Copied && m.Name == "MEMORY-260322-0238.dmp", "size and date read without copying: " + m.Name);
            var s = new State { F = EventParse.Collect(FakeEvents.FromFolder(Path.Combine(Fix, "events")).Docs), MemDump = m };
            var st = NextSteps.Build(s).FirstOrDefault(x => x.Id == "memdump");
            Ok(st != null && st.Action == "copy-memory" && st.Body.Contains("never upload or share it") && st.Title.Contains(Fmt.Size(m.Size)), "no small dumps: the memory dump is offered (size, warning) - on click only");
            var fs = FixtureState(); fs.MemDump = m; Ok(!NextSteps.Build(fs).Any(x => x.Id == "memdump"), "with small dumps: not offered");
            var exe = Process.GetCurrentProcess().MainModule.FileName;
            var r = DumpCopier.Run(new TestLauncher(), exe, false, DumpCopy.MemoryOp);
            var to = Path.Combine(Paths.Dumps, m.Name);
            Ok(r.Problem == null && r.Copied == 1 && File.Exists(to) && File.ReadAllText(to) == File.ReadAllText(src) && File.GetLastWriteTime(to) == when, "the helper's third task copies MEMORY.DMP as " + m.Name + (r.Problem != null ? " (" + r.Problem + ")" : ""));
            Ok(File.Exists(src) && Directory.GetFiles(Paths.Dumps).Length == before + 1 && !Directory.GetFiles(Paths.Dumps).Any(f => f.EndsWith(".part")), "the original stays; only that one file was added");
            var again = DumpCopier.Run(new TestLauncher(), exe, false, DumpCopy.MemoryOp);
            Ok(again.Copied == 0 && again.Skipped == 1, "a second copy skips it");
            var ld = Controller.LoadDumps(); var st2 = new State { DumpFiles = ld.Item1, MemDump = MemDumpInfo.Probe(src, ld.Item1) };
            Ok(st2.MemDump.Copied && ld.Item1.Contains(m.Name), "the app sees it copied (and analyses it like the others)");
            Ok(MemDumpInfo.IsMemoryCopy(m.Name) && !MemDumpInfo.IsMemoryCopy("032226-12048-01.dmp"), "a memory-dump copy isn't counted as a small dump");
            var plan = CopyPlan.New(DumpCopy.MemoryOp); Directory.CreateDirectory(Paths.Plans); var pf = Path.Combine(Paths.Plans, plan.Id + ".json"); File.WriteAllText(pf, plan.Json());
            var sha = DumpCopy.Hash(pf); File.AppendAllText(pf, " ");
            Ok(new TestLauncher().Run(exe, pf, sha) == 4, "a changed task list is refused for the new tasks too");
            File.Delete(pf);
            Ok(Throws(() => new ElevatedLauncher { WaitMinutes = 90 }.Run("x.exe", "p", "s")), "still no admin prompt in test mode");
            File.Delete(to); File.Delete(src);
        }

        // ================================================================ v1.3.1: Hallow Doctor's own dialog in place of the Windows message boxes
        // The dialog really waits (its nested frame) and is answered by the test hook. Real flows: a mark is removed only after
        // "Remove mark"; closing while busy is only ever answered "Keep running" (never Quit); nothing outside the test folder is touched.
        static void Dialogs()
        {
            var here = Path.GetDirectoryName(Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName));
            var src = Path.Combine(Path.GetDirectoryName(here), "src");
            if (Directory.Exists(src))
            {
                var hits = new List<string>();
                foreach (var f in Directory.GetFiles(src, "*.cs"))
                {
                    var lines = File.ReadAllLines(f);
                    for (int i = 0; i < lines.Length; i++) if (Regex.IsMatch(lines[i], @"MessageBox\s*\.\s*Show") && !lines[i].Contains("last-resort")) hits.Add(Path.GetFileName(f) + ":" + (i + 1));
                }
                Ok(hits.Count == 0, "no Windows message box call in src (" + (hits.Count == 0 ? "none" : string.Join(", ", hits)) + ")");
            }
            else Ok(false, "src folder next to tests: " + src);
            Func<string, bool> usesBox = file =>
            {
                if (!File.Exists(file)) return true;
                var bytes = File.ReadAllBytes(file); var needle = Encoding.ASCII.GetBytes("MessageBox\0");
                for (int i = 0; i + needle.Length <= bytes.Length; i++) { int j = 0; while (j < needle.Length && bytes[i + j] == needle[j]) j++; if (j == needle.Length) return true; }
                return false;
            };
            Ok(!usesBox(Path.Combine(Path.GetDirectoryName(here), "HallowDoctor.exe")) && !usesBox(Process.GetCurrentProcess().MainModule.FileName), "HallowDoctor.exe and the tests don't reference MessageBox at all");

            Fmt.Now = Demo.Today;
            var c = new Controller(new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = new Facts(), IsFake = true }, new DoctorSettings { Changes = Demo.Changes() }, false);
            c.St = Demo.State(true); c.LastRead = Demo.Today; c.Recompute(false);
            var w = new MainWindow(c); c.Win = w;
            var keepOff = HallowDialog.Offscreen; HallowDialog.Offscreen = true;
            int seen = 0, forced = 0; HallowDialog last = null;
            Func<Func<HallowDialog, int>, Action, HallowDialog> run = (answer, show) =>
            {
                last = null;
                HallowDialog.Shown = d => { seen++; last = d; int a = answer(d); if (a >= 0) d.Press(a); if (d.Waiting) { forced++; d.Cancel(); } };
                try { show(); } finally { HallowDialog.Shown = null; }
                return last;
            };
            Func<HallowDialog, Key, int> key = (d, k) => { var e = new KeyEventArgs(Keyboard.PrimaryDevice, new NoSource(), 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; d.Card.RaiseEvent(e); return -1; };
            try
            {
                int marks = c.S.Marks.Count; var mk = c.S.Marks[0];
                var d1 = run(d => d.Safe, () => c.RemoveChange(mk, w));
                Ok(d1 != null && d1.Title.StartsWith("Remove the mark \"" + mk.Text + "\"") && d1.Danger && d1.Labels.SequenceEqual(new[] { "Remove mark", "Keep it" }) && !d1.InWindow, "removing a mark asks first, inside the window: [Remove mark (red)] [Keep it]");
                Ok(c.S.Marks.Count == marks, "Keep it: the mark stays");
                Ok(w.Content is DockPanel && ((DockPanel)w.Content).IsEnabled, "the window gets its own content back, switched on");
                bool still = false, moved = false;
                run(d => { var before = w.Content; w.Go("patterns"); var lay = d.Card.Parent as Grid; still = d.Waiting; moved = w.Content != before && lay != null && lay.Parent == w.Content; return d.Safe; }, () => c.RemoveChange(mk, w));
                Ok(still && moved && c.S.Marks.Count == marks && w.Content is DockPanel, "the page redraws while asking (progress): still asking, the dimmed layer moves onto the new page");
                run(d => key(d, Key.Escape), () => c.RemoveChange(mk, w));
                Ok(forced == 0 && c.S.Marks.Count == marks, "Esc = Keep it");
                run(d => key(d, Key.Enter), () => c.RemoveChange(mk, w));
                Ok(forced == 0 && c.S.Marks.Count == marks, "Enter with nothing focused = Keep it, never the remove");
                run(d => 0, () => c.RemoveChange(mk, w));
                Ok(c.S.Marks.Count == marks - 1 && !c.S.Marks.Contains(mk), "Remove mark: removed");

                // closing while dumps are copied: asks; Keep running keeps the window (and never quits); X again while asking = Keep running
                c.Copying = true; int closed = 0; w.Closed += (s, e) => closed++;
                Action closeNow = () => { w.Close(); Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); };   // the question comes right after Closing
                var d2 = run(d => d.Safe, closeNow);
                Ok(d2 != null && d2.Title.StartsWith("Close while dumps") && d2.Danger && d2.Labels.SequenceEqual(new[] { "Close anyway", "Keep running" }) && closed == 0, "closing while busy asks first: [Close anyway (red)] [Keep running] - Keep running keeps it open");
                int before2 = forced;
                var d3 = run(d => { w.Close(); return -1; }, closeNow);
                Ok(d3 != null && forced == before2 && closed == 0, "closing again while it asks = Keep running (no second question)");
                c.Copying = false;

                // a note has one button; the memory test never asks or opens in test mode
                Ok(run(d => 0, () => HallowDialog.Info(w, "Update when the dumps are done", "Dumps are being copied or analysed - update when that's done.")).Labels.Length == 1, "a note has one button");
                int s0 = seen; c.ScheduleMemTest(w); Ok(seen == s0, "test mode: Memory Diagnostic doesn't ask or open");
                Ok(seen == 8, "every dialog above was really shown (" + seen + ")");
            }
            finally { HallowDialog.Shown = null; HallowDialog.Offscreen = keepOff; c.Copying = false; w.ClosingForQuit = true; w.Close(); }
        }
        class NoSource : PresentationSource   // a key event needs an input source; the card only reads the key
        {
            Visual root;
            public override Visual RootVisual { get { return root; } set { root = value; } }
            public override bool IsDisposed { get { return false; } }
            protected override CompositionTarget GetCompositionTargetCore() { return null; }
        }

        // ================================================================ v1.4: the Event log tab ("What Windows noticed")
        // Only made-up EventRecord-like entries (FakeLogSource) - the real event logs are never read here (RealLogSource refuses in test mode).
        const string TSys = "System", TApp = "Application", TWdf = "Microsoft-Windows-DriverFrameworks-UserMode/Operational", TWu = "Microsoft-Windows-WindowsUpdateClient/Operational";
        static FakeLogSource NoticedFixture(DateTime now)
        {
            var f = new FakeLogSource();
            for (int i = 0; i < 40; i++) f.Add(TWdf, "Microsoft-Windows-DriverFrameworks-UserMode", 2100, 4, now.AddMinutes(-5 - i * 10), "Received a Pnp or Power operation (27, 23) for device USB\\VID_0001&PID_0002\\A1.");
            for (int i = 0; i < 5; i++) f.Add(TWdf, "Microsoft-Windows-DriverFrameworks-UserMode", 2100, 4, now.AddMinutes(-7 - i * 10), "Received a Pnp or Power operation (27, 0) for device USB\\VID_0001&PID_0002\\A1.");
            for (int i = 0; i < 12; i++) f.Add(TSys, "Service Control Manager", 7000, 2, now.AddHours(-3 - i * 9), "The Contoso Updater service failed to start due to the following error: The system cannot find the file specified.", "Contoso Updater", "%%2");
            for (int i = 0; i < 2; i++) f.Add(TSys, "Service Control Manager", 7000, 2, now.AddHours(-4 - i * 20), "The Other Svc service failed to start due to the following error: Access is denied.", "Other Svc", "%%5");
            f.Add(TSys, "Service Control Manager", 7036, 4, now.AddHours(-1), "The Contoso Updater service entered the stopped state.", "Contoso Updater", "stopped");   // an ordinary note: not shown
            for (int i = 0; i < 3; i++) f.Add(TApp, "Application Hang", 1002, 2, now.AddHours(-2 - i * 30), "The program photoeditor.exe version 2.4 stopped interacting with Windows and was closed.", "photoeditor.exe", "2.4");
            for (int i = 0; i < 25; i++) f.Add(TSys, "Microsoft-Windows-DistributedCOM", 10016, 3, now.AddHours(-1 - i * 6), "The application-specific permission settings do not grant Local Activation permission for the COM Server application with CLSID {" + (i % 2 == 0 ? "2593F8B9-4EAF-457C-B68A-50F6B8EA6B54" : "D63B10C5-BB46-4990-A94F-E40B9D520160") + "} to the user NT AUTHORITY\\SYSTEM SID (S-1-5-18).");
            f.Add(TSys, "disk", 7, 2, now.AddHours(-50), "The device, \\Device\\Harddisk1\\DR1, has a bad block.", "\\Device\\Harddisk1\\DR1");
            f.Add(TSys, "disk", 7, 2, now.AddHours(-51), "The device, \\Device\\Harddisk2\\DR2, has a bad block.", "\\Device\\Harddisk2\\DR2");
            f.Add(TSys, "Microsoft-Windows-Kernel-Power", 41, 1, now.AddHours(-70), "The system has rebooted without cleanly shutting down first.", "0");
            for (int i = 0; i < 6; i++) f.Add(TApp, "Contoso Telemetry", 1201, 3, now.AddHours(-1 - i * 7), "Upload batch " + (1200 + i * 37) + " failed after " + (i + 2) + " retries (code 0x8007" + (2000 + i) + ").");
            f.Add(TApp, "Contoso Telemetry", 1201, 3, now.AddHours(-9), "Something else entirely happened.");
            f.Add(TApp, "Fabrikam.Agent", 3, 2, now.AddHours(-30), "Agent could not open its settings store.");
            var wu = "Installation Failure: Windows failed to install the following update with error 0x80070002: 2026-03 Cumulative Update (KB5099999).";
            f.Add(TSys, "Microsoft-Windows-WindowsUpdateClient", 20, 2, now.AddHours(-20), wu); f.Add(TWu, "Microsoft-Windows-WindowsUpdateClient", 20, 2, now.AddHours(-20), wu);
            f.Add(TApp, "Application Error", 1000, 2, now.AddHours(-26), "Faulting application path: C:\\Users\\alice\\AppData\\Local\\Tool\\tool.exe\r\nFaulting module name: tool.dll", "tool.exe", "1.0");
            f.Add(TSys, "Service Control Manager", 7000, 2, now.AddDays(-9), "The Old Svc service failed to start.", "Old Svc");   // outside 7 days
            return f;
        }
        static void WindowsNoticed()
        {
            Ok(Throws(() => new RealLogSource()), "Event log tab: the real event log reader refuses to exist in test mode");
            Ok(Sources.TestMode().Logs.IsFake, "Event log tab: test mode reads made-up events only");
            var now = new DateTime(2026, 3, 23, 15, 0, 0); Fmt.Now = now;
            var f = NoticedFixture(now);
            var cache = new LogCache(); var all = cache.Update(f, 7, now, null);
            var g = Noticed.Group(all);
            Func<Func<LogGroup, bool>, LogGroup> one = p => g.FirstOrDefault(p);

            // grouping
            var usb = one(x => x.Id == 2100);
            Ok(usb != null && usb.Count == 40 && usb.Title == "A USB device disconnected" && usb.CountWords(now, 7) == "40 times today" && usb.Last == now.AddMinutes(-5) && usb.First == now.AddMinutes(-395) && usb.Important,
                "40 USB unplugs -> one line: \"" + (usb == null ? "?" : usb.Sentence(now, 7)) + "\", first / last time");
            Ok(g.Count(x => x.Id == 2100) == 1, "a device start (27, 0) isn't counted as an unplug");
            var svc = one(x => x.Id == 7000 && x.Subject == "Contoso Updater");
            Ok(svc != null && svc.Count == 12 && svc.Sentence(now, 7) == "The service Contoso Updater keeps failing to start (12 times)", "service failures grouped per service: " + (svc == null ? "?" : svc.Sentence(now, 7)));
            var other = one(x => x.Id == 7000 && x.Subject == "Other Svc");
            Ok(other != null && other.Count == 2 && !g.Any(x => x.Subject == "Old Svc"), "another service gets its own line; events outside the range are left out");
            var hang = one(x => x.Id == 1002);
            Ok(hang != null && hang.Sentence(now, 7) == "photoeditor.exe stopped responding (3 times)", "app hangs: " + (hang == null ? "?" : hang.Sentence(now, 7)));
            var dcom = one(x => x.Id == 10016);
            Ok(dcom != null && dcom.Count == 25 && g.Count(x => x.Id == 10016) == 1 && dcom.Noise && !dcom.Important && dcom.Do.StartsWith("Harmless - Windows logs this often"), "DCOM 10016 with different CLSIDs: one line, harmless noise");
            var disks = g.Where(x => x.Id == 7).ToList();
            Ok(disks.Count == 2 && disks.Any(x => x.Title == "Disk 1 reported a bad block") && disks.Any(x => x.Title == "Disk 2 reported a bad block") && disks.All(x => x.Word.Page == "health" && x.Important), "bad blocks: one line per disk, linked to Health");
            Ok(g[0].Id == 41 && g[0].Level == 1 && g[0].Title == "Unexpected shutdown" && g[0].Word.Page == "crashes", "critical first: Unexpected shutdown (Kernel-Power 41), linked to Crashes");
            Ok(g.Select(x => x.Level >= 1 && x.Level <= 3 ? x.Level : 4).SequenceEqual(g.Select(x => x.Level >= 1 && x.Level <= 3 ? x.Level : 4).OrderBy(x => x)), "sorted critical, errors, warnings, then notes");
            var tel = g.Where(x => x.Provider == "Contoso Telemetry").ToList();
            Ok(tel.Count == 2 && tel.Any(x => x.Count == 6) && tel.All(x => !x.Known && !x.Important) && tel[0].Title.Contains("A warning from Contoso Telemetry (event 1201)"), "unknown events: similar text (numbers, hex taken out) grouped, different text apart; unknown warnings aren't 'important'");
            var agent = one(x => x.Provider == "Fabrikam.Agent");
            Ok(agent != null && agent.Important && !agent.Known && agent.What.Contains("no plain-words explanation"), "an unknown error is shown as important, honestly unexplained");
            Ok(!g.Any(x => x.Id == 7036), "ordinary notes (Information) aren't shown");
            var wu = one(x => x.Id == 20);
            Ok(wu != null && wu.Count == 1 && wu.Logs.Count == 2 && wu.Title.Contains("KB5099999"), "the same update failure in two logs counts once");
            Ok(Noticed.Shape("Batch 1234 failed {2593F8B9-4EAF-457C-B68A-50F6B8EA6B54} 0x80070002") == Noticed.Shape("batch 99 failed {D63B10C5-BB46-4990-A94F-E40B9D520160} 0x1"), "similar text: numbers, GUIDs, hex out");

            // filters
            Ok(Noticed.Filter(g, true, "").All(x => x.Important) && !Noticed.Filter(g, true, "").Contains(dcom) && Noticed.Filter(g, false, "").Contains(dcom), "Important only hides the noise; Everything shows it");
            var s1 = Noticed.Filter(g, false, "contoso updater");
            Ok(s1.Count == 1 && s1[0] == svc, "search by a service name");
            Ok(Noticed.Filter(g, false, "bad block").Count == 2 && Noticed.Filter(g, false, "10016").Single() == dcom && Noticed.Filter(g, false, "DistributedCOM").Single() == dcom, "search by words, event id and source");

            // the explanation table
            var w = LogWords.All;
            Ok(w.Count >= 140, "explanations built in: " + w.Count + " source / id pairs");
            Ok(w.All(x => x.Title.Length > 5 && x.What.Length > 10 && x.Do.Length > 10 && !string.IsNullOrEmpty(x.Provider)), "every explanation has a title, what it means and what you can do");
            Ok(w.All(x => x.Page == null || Controller.Pages.Contains(x.Page)), "links go to Doctor's own pages");
            Ok(w.Where(x => x.Noise).All(x => x.Do.StartsWith("Harmless")) && w.Count(x => x.Noise) >= 30, "known noise says it's harmless (" + w.Count(x => x.Noise) + ")");
            Ok(w.GroupBy(x => x.Provider.ToLowerInvariant() + "|" + x.Id + "|" + x.Contains).All(x => x.Count() == 1), "no source / id pair explained twice");
            Ok(new[] { "Kernel-Power|41", "disk|7", "Service Control Manager|7000", "Application Hang|1002", "Application Error|1000", "WHEA-Logger|19", "Kernel-PnP|219", "DriverFrameworks-UserMode|10111", "WindowsUpdateClient|20", "storahci|129", "stornvme|129", "DistributedCOM|10016" }
                .All(k => w.Any(x => x.Provider + "|" + x.Id == k)), "covers the channels asked for: Kernel-Power, Disk, storahci / stornvme, WHEA, Kernel-PnP, DriverFrameworks, Windows Update, Service Control Manager, Application Error / Hang");
            var kp = new LogEntry { Provider = "Microsoft-Windows-Kernel-Power", Id = 41 }; var kp2 = new LogEntry { Provider = "Kernel-Power", Id = 41 };
            Ok(LogWords.Find(kp) != null && LogWords.Find(kp) == LogWords.Find(kp2) && LogWords.Find(new LogEntry { Provider = "nvlddmkm", Id = 999 }).Title.Contains("NVIDIA") && LogWords.Find(new LogEntry { Provider = "nvlddmkm", Id = 153 }).Title.Contains("reset"), "sources match with or without Microsoft-Windows-; exact ids before a source's catch-all");
            Ok(LogWords.Fill("{s|An app} crashed", null) == "An app crashed" && LogWords.Fill("{s|An app} crashed", "tool.exe") == "tool.exe crashed" && LogWords.Clean("%%2") == null, "names fill the titles (and Windows' %%n placeholders aren't names)");

            // reading incrementally
            f.Asked.Clear();
            f.Add(TSys, "Service Control Manager", 7000, 2, now.AddMinutes(1), "The Contoso Updater service failed to start.", "Contoso Updater");
            var all2 = cache.Update(f, 7, now.AddMinutes(2), null);
            Ok(f.Asked.Any(a => a.StartsWith("System|") && !a.EndsWith("|0")) && !f.Asked.Any(a => a.EndsWith("|0") && (a.StartsWith("System|") || a.StartsWith("Application|"))) && all2.Count == all.Count + 1, "a refresh asks only for records newer than the last one seen (" + string.Join(", ", f.Asked.Take(2)) + ")");
            Ok(Noticed.Group(all2).First(x => x.Subject == "Contoso Updater" && x.Id == 7000).Count == 13, "the new one joins its group (13)");
            f.Asked.Clear(); var all30 = cache.Update(f, 30, now.AddMinutes(2), null);
            Ok(f.Asked.Contains("System|0") && all30.Any(e => e.Values.Contains("Old Svc")), "a longer range reads everything in range again");
            f.Asked.Clear(); var all1 = cache.Update(f, 1, now.AddMinutes(2), null);
            Ok(!f.Asked.Contains("System|0") && all1.All(e => e.Time >= now.AddMinutes(2).AddDays(-1)), "a shorter range keeps what was read and drops what's older");
            var fb = new FakeLogSource(); fb.Add(TSys, "disk", 7, 2, now, "The device, \\Device\\Harddisk1\\DR1, has a bad block.");
            var c2 = new LogCache(); c2.Update(f, 7, now.AddMinutes(2), null); var cleared = c2.Update(fb, 7, now.AddMinutes(2), null);
            Ok(fb.Asked.Contains("System|0") && cleared.Count == 1, "a cleared log (its newest record is older than the last one seen) is read again from the start");
            var big = new FakeLogSource(); for (int i = 0; i < 6100; i++) big.Add(TSys, "disk", 153, 3, now.AddSeconds(-i * 30), "The IO operation at logical block address 0x" + i.ToString("x") + " for Disk 1 was retried.", "\\Device\\Harddisk1\\DR1");
            var c3 = new LogCache(); var capped = c3.Update(big, 7, now, null);
            Ok(capped.Count == LogCache.CapFor(TSys) && c3.Capped && capped.Min(e => e.Time) > now.AddSeconds(-6100 * 30), "capped per log, newest first (" + capped.Count + " of 6100)");
            Ok(Noticed.Group(capped).Single().Count == LogCache.CapFor(TSys) && Noticed.Group(capped).Single().Times.Count == 500, "a busy group keeps its count and its newest 500 times");

            // export: a summary to save, scrubbed - nothing is written by itself
            var before = Directory.GetFiles(Dir, "*", SearchOption.AllDirectories).Length;
            var text = Noticed.Export(g, 7, now, all.Count, new ScrubContext { UserName = "alice", MachineName = "ALICE-PC", UserProfile = @"C:\Users\alice" });
            Ok(text.Contains("The service Contoso Updater keeps failing to start (12 times)") && text.Contains("A USB device disconnected (40 times today)") && text.Contains("WORTH A LOOK") && text.Contains("HARMLESS - WINDOWS LOGS THESE OFTEN") && text.Contains("What you can do:"), "export: plain-text summary with counts and plain words");
            Ok(text.IndexOf("alice", StringComparison.OrdinalIgnoreCase) < 0 && text.Contains("%USERPROFILE%"), "export: user folders and the user name scrubbed");
            Ok(Directory.GetFiles(Dir, "*", SearchOption.AllDirectories).Length == before, "export writes nothing by itself (Save as only)");

            // the controller: read off the UI thread; status / pipe get counts only
            var src = new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = new Facts(), Logs = Demo.Logs(DateTime.Now), IsFake = true };
            var c = new Controller(src, new DoctorSettings(), false);
            int uiThread = Thread.CurrentThread.ManagedThreadId; int readOn = -1;
            var spy = new SpyLogs((FakeLogSource)src.Logs, () => readOn = Thread.CurrentThread.ManagedThreadId); src.Logs = spy;
            c.ReadNoticed();
            Ok(c.Ev.Loading, "reading starts in the background");
            Ok(Pump(() => c.Ev.Read && !c.Ev.Loading, 15000) && readOn != uiThread && readOn != -1, "read on another thread, not the window's");
            Ok(c.Ev.Groups.Any(x => x.Id == 2100 && x.Count == 40) && c.Ev.Groups.Any(x => x.Subject == "Contoso Updater" && x.Count == 12) && c.Ev.Important > 5, "the made-up PC: " + c.Ev.Groups.Count + " lines, " + c.Ev.Important + " worth a look");
            var sj = c.StatusJson();
            Ok(sj.Contains("\"eventLogRead\":true") && sj.Contains("\"eventLogGroups\":" + c.Ev.Groups.Count) && sj.Contains("\"eventLogImportant\":" + c.Ev.Important), "status.json: the Event log as counts");
            Ok(new[] { "Contoso", "photoeditor", "USB", "VID_", "Harddisk", "Updater", "Fabrikam", "KB5099999", "DistributedCOM", "game.exe", "\\\\" }.All(x => sj.IndexOf(x, StringComparison.OrdinalIgnoreCase) < 0), "status.json / pipe status: no message, name, source or path from the logs");
            var menu = Family.Json(new Dictionary<string, object> { { "items", c.MenuItems() } });
            Ok(menu.Contains("\"id\":\"events\"") && !menu.Contains("Contoso") && Controller.Pages.Contains("events"), "the pipe can open the Event log tab (open events / menu)");

            // the page itself (made-up events; snapshots show it)
            var win = new MainWindow(c); c.Win = win; win.Go("events");
            Ok(win.Page == "events" && FindAll<TextBox>(win.Content as DependencyObject).Any(), "the Event log page builds, with its search box");
            win.EvSearch = "photoeditor"; win.Rebuild();
            var texts = FindAll<TextBlock>(win.Content as DependencyObject).Select(t => t.Text).ToList();
            Ok(texts.Any(t => t == "photoeditor.exe stopped responding") && !texts.Any(t => t == "A USB device disconnected"), "the search narrows the list");
            // 1.7: every page has its icon in the bar on the left, all of them show at the smallest window, and a badge only where something needs a look
            {
                var png = Path.Combine(Dir, "rail.png"); double last = 0, room = 0; bool icons = false; string names = "", badges = "";
                Snap.Save(win, png, win.MinWidth, win.MinHeight - 40, v =>
                {
                    var rail = FindAll<Rail>(v).First(); rail.Fit(); rail.UpdateLayout(); room = rail.ActualHeight - rail.End.ActualHeight;
                    var ps = rail.Pages.Children.OfType<RailButton>().ToList(); var bs = ps.Concat(rail.End.Children.OfType<RailButton>()).ToList();
                    icons = bs.All(b => b.Icon != null) && bs.Select(b => (string)b.Tag).OrderBy(x => x).SequenceEqual(Controller.Pages.Where(x => x != "new").OrderBy(x => x));
                    names = string.Join(",", bs.Select(b => (string)b.Content)); badges = string.Join(",", bs.Where(b => b.Badge != "").Select(b => (string)b.Tag)); last = ps.Last().TranslatePoint(new Point(0, ps.Last().ActualHeight), rail).Y;
                });
                File.Delete(png);
                Ok(icons && names == "Crashes,Dumps,Patterns,Health,Event log,Next steps,Report,Settings" && last > 100 && last <= room, "1.7 rail: every page has an icon and fits at the smallest window (" + Math.Round(last) + " of " + Math.Round(room) + ")");
                Ok(badges.Contains("events") && !badges.Contains("crashes") && !badges.Contains("dumps"), "1.7 rail: badges only for what needs a look (" + badges + ")");
            }
            win.ClosingForQuit = true; win.Close();

            // settings: safe defaults, older settings files load
            var sf = Path.Combine(Paths.Dir, "settings.json"); var had = File.Exists(sf) ? File.ReadAllText(sf) : null;
            File.WriteAllText(sf, "{\"Look\":\"dark\",\"DaysBack\":90,\"ShowAppCrashes\":true}");
            var old = DoctorSettings.Load();
            Ok(old.NoticedDays == 7 && !old.NoticedEverything && old.ShowAppCrashes, "a 1.3 settings file loads: 7 days, important only");
            var cc = new Controller(src, new DoctorSettings { NoticedDays = 5 }, false); Ok(cc.NoticedDays == 7, "an odd range falls back to 7 days");
            if (had != null) File.WriteAllText(sf, had); else File.Delete(sf);

            // read only: nothing in src clears or writes an event log
            var srcDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName))), "src");
            if (Directory.Exists(srcDir)) Ok(!Directory.GetFiles(srcDir, "*.cs").Any(x => Regex.IsMatch(File.ReadAllText(x), @"ClearLog|WriteEntry|EventLog\.Delete|ExportLog")), "read only: no ClearLog / WriteEntry / ExportLog anywhere in src");
            else Ok(false, "src folder next to tests");
        }
        class SpyLogs : ILogSource
        {
            readonly FakeLogSource inner; readonly Action seen;
            public SpyLogs(FakeLogSource f, Action a) { inner = f; seen = a; }
            public bool IsFake { get { return true; } }
            public LogRead Read(string channel, DateTime since, long after, int cap) { seen(); return inner.Read(channel, since, after, cap); }
            public long Newest(string channel) { return inner.Newest(channel); }
        }
        static List<T> FindAll<T>(DependencyObject root) where T : DependencyObject
        {
            var l = new List<T>(); if (root == null) return l;
            foreach (var ch in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) { if (ch is T) l.Add((T)ch); l.AddRange(FindAll<T>(ch)); }
            return l;
        }

        // ================================================================ optional, opt-in only: cdb on a dump you name, read only, local symbols only
        //   set HALLOW_DOCTOR_LIVE_DUMP=C:\path\to\some.dmp   (unset = skipped; the default run never touches a real dump)
        static void LiveCdb()
        {
            var dump = Environment.GetEnvironmentVariable("HALLOW_DOCTOR_LIVE_DUMP");
            if (string.IsNullOrWhiteSpace(dump)) { Skip("live cdb run (opt-in: set HALLOW_DOCTOR_LIVE_DUMP to a .dmp file)"); return; }
            dump = dump.Trim().Trim('"');
            var cdb = Cdb.Find(null);
            if (cdb == null || !File.Exists(dump) || !dump.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase)) { Skip("live cdb run (cdb or the named .dmp file isn't there)"); return; }
            var empty = Path.Combine(Dir, "no-symbols"); Directory.CreateDirectory(empty);
            var sym = Directory.Exists(Cdb.WinDbgCache) ? "srv*" + Cdb.WinDbgCache : "srv*" + empty;   // existing local cache, else an empty test-local one
            Ok(!sym.Contains("http"), "live: symbols from a local store only (" + (sym.Contains("ProgramData") ? "the existing WinDbg cache" : "an empty test folder") + ")");
            var before = new FileInfo(dump); var len = before.Length; var mtime = before.LastWriteTimeUtc;
            string err; var sw = Stopwatch.StartNew();
            var text = Cdb.Run(cdb, dump, sym, 5 * 60 * 1000, null, out err);
            Ok(text != null, "live: cdb ran (" + (err ?? (sw.ElapsedMilliseconds / 1000) + " s") + ")");
            if (text == null) return;
            var a = CdbParse.Parse(text, Path.GetFileName(dump));
            Ok(a.Ok && a.Code != 0 && a.Loaded.Count > 20, "live: " + Bugchecks.Hex(a.Code) + " with " + a.Loaded.Count + " modules" + (a.Symbolized ? "" : " (unsymbolized)"));
            var after = new FileInfo(dump);
            Ok(after.Length == len && after.LastWriteTimeUtc == mtime, "live: the dump is untouched");
            Ok(!Process.GetProcessesByName("cdb").Any(p => { try { return p.StartTime > DateTime.Now.AddMinutes(-10) && p.MainModule.FileName == cdb; } catch { return false; } }), "live: no cdb left running");
        }
    }
}
