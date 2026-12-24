// Hallow Doctor - a made-up PC for --snap and test mode: four blue screens and a hard shutdown in March 2026 (the emulator
// hypervisor case), a passed memory test, EXPO off, a healthy NVMe and a SATA SSD whose counters need admin, two "before / after"
// marks and the last blue screen as the one the watcher noticed (v1.2). Every product, driver,
// file and number here is invented - nothing is read from this PC.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowDoctor
{
    public static class Demo
    {
        public static readonly DateTime Today = new DateTime(2026, 3, 23, 15, 0, 0);
        static DateTime D(int day, int h, int m) { return new DateTime(2026, 3, day, h, m, 0); }

        // the made-up PC's fictional third-party products, so they're classified like real ones (the tests use them too)
        static bool taught;
        public static void Teach()
        {
            if (taught) return; taught = true;
            Modules.AddKnown("vbxhv vbxnet virtuabox", "VirtuaBox (emulator)", "emulator", 3, "Runs a virtual machine inside Windows' kernel. Emulator hypervisor drivers are a well-known cause of memory-corruption blue screens, especially next to Windows' own virtualization (Hyper-V, Memory Integrity) or anti-cheat drivers.");
            Modules.AddKnown("grail- grail", "GuardRail anti-cheat", "anticheat", 2, "Anti-cheat drivers load with games and hook deep into Windows. They're usually loaded only while a game runs, so they may show as \"recently unloaded\".");
            Modules.AddKnown("pshield psdivert", "PacketShield VPN", "vpn", 1, "Sits in Windows' network path (a virtual adapter or traffic filter). Network and VPN drivers are a common cause of 0xD1 / 0x3B crashes.");
            Modules.AddKnown("psguard", "PacketShield Threat Guard", "security", 1, "A traffic / file filter. Filters run inside every network or file operation, so a bug there can corrupt memory far from where it shows up.");
            Modules.AddKnown("tlink", "TunnelLink VPN", "vpn", 1, "A VPN adapter. Having several VPN drivers at once adds up.");
            Modules.AddKnown("ewvad ewbus", "EchoWave (virtual audio)", "audio", 1, "Virtual audio devices. Virtual audio drivers occasionally cause crashes.");
            Modules.AddKnown("klg", "Keyline Gear (mouse / keyboard)", "peripheral", 0, "Mouse / keyboard software driver. Rarely a cause.");
        }

        public static FakeHealth Health()
        {
            var h = new FakeHealth();
            h.Add("Win32_BIOS", FakeHealth.Row("SMBIOSBIOSVersion", "1404", "ReleaseDate", "20260120000000.000000+000", "Manufacturer", "American Megatrends Inc."));
            h.Add("Win32_BaseBoard", FakeHealth.Row("Manufacturer", "Contoso", "Product", "B650 GAMING"));
            h.Add("Win32_PhysicalMemory",
                FakeHealth.Row("Capacity", 17179869184L, "Speed", 4800, "ConfiguredClockSpeed", 4800, "PartNumber", "CMK32GX5M2B6000C36", "Manufacturer", "Fabrikam Memory", "SMBIOSMemoryType", 34),
                FakeHealth.Row("Capacity", 17179869184L, "Speed", 4800, "ConfiguredClockSpeed", 4800, "PartNumber", "CMK32GX5M2B6000C36", "Manufacturer", "Fabrikam Memory", "SMBIOSMemoryType", 34));
            h.Add("MSFT_PhysicalDisk",
                FakeHealth.Row("DeviceId", "0", "FriendlyName", "Fabrikam SATA SSD 1TB", "MediaType", 4, "BusType", 11, "HealthStatus", 0, "OperationalStatus", "2", "Size", 1000204886016L),
                FakeHealth.Row("DeviceId", "1", "FriendlyName", "Fabrikam NVMe SSD 1TB", "MediaType", 4, "BusType", 17, "HealthStatus", 0, "OperationalStatus", "2", "Size", 1000204886016L));
            h.Nvme["1"] = FakeHealth.NvmeLog(36, 100, 2, 6120, 287, 0);
            h.Add("Win32_ReliabilityStabilityMetrics", StabilityRows().ToArray());
            h.Add("Win32_PnPSignedDriver", DriverRows().ToArray());   // 1.5: the report's driver-list appendix
            return h;
        }

        // 1.5: a made-up Reliability Monitor history, every 6 hours since 23 Dec 2025: a small dip for an app hang in January, then each
        // crash in March pulls it down (a blue screen to 70 %, the hard shutdown to 85 %, an app crash -0.2) and it climbs back 0.08 a day.
        // Ends with the two values the earlier versions showed (2.27 at 09:00, 2.31 at 10:00 on 23 Mar).
        public static List<Dictionary<string, object>> StabilityRows()
        {
            var hits = new List<KeyValuePair<DateTime, double>> {
                new KeyValuePair<DateTime, double>(new DateTime(2026, 1, 28, 18, 0, 0), -0.6),
                new KeyValuePair<DateTime, double>(D(9, 21, 15), 0.7), new KeyValuePair<DateTime, double>(D(11, 12, 3), -0.2), new KeyValuePair<DateTime, double>(D(15, 22, 42), 0.7),
                new KeyValuePair<DateTime, double>(D(16, 20, 1), -0.2), new KeyValuePair<DateTime, double>(D(18, 14, 7), 0.7), new KeyValuePair<DateTime, double>(D(18, 17, 20), 0.85),
                new KeyValuePair<DateTime, double>(D(20, 21, 44), -0.2), new KeyValuePair<DateTime, double>(D(22, 2, 38), 0.7) };
            var rows = new List<Dictionary<string, object>>(); double v = 9.4;
            for (var t = new DateTime(2025, 12, 23, 0, 0, 0); t <= D(23, 6, 0); t = t.AddHours(6))
            {
                v = Math.Min(10, v + 0.02);
                foreach (var x in hits.Where(x => x.Key > t.AddHours(-6) && x.Key <= t)) v = x.Value > 0 ? v * x.Value : Math.Max(1, v + x.Value);
                rows.Add(FakeHealth.Row("SystemStabilityIndex", Math.Round(v, 2), "TimeGenerated", t.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".000000+060"));
            }
            rows.Add(FakeHealth.Row("SystemStabilityIndex", 2.27, "TimeGenerated", "20260323090000.000000+060"));
            rows.Add(FakeHealth.Row("SystemStabilityIndex", 2.31, "TimeGenerated", "20260323100000.000000+060"));
            return rows;
        }

        // 1.5: Windows' driver list on the made-up PC (Win32_PnPSignedDriver rows): the fictional third-party drivers, a few of Windows'
        // own, a headset someone named, and a device with a serial-like name. Every name, id and number is invented.
        public static List<Dictionary<string, object>> DriverRows()
        {
            Func<string, string, string, string, string, bool, string, Dictionary<string, object>> r = (name, cls, prov, ver, date, signed, id) =>
                FakeHealth.Row("DeviceName", name, "DeviceClass", cls, "DriverProviderName", prov, "DriverVersion", ver, "DriverDate", date + "000000.******+***", "IsSigned", signed, "DeviceID", id);
            return new List<Dictionary<string, object>> {
                r("PacketShield VPN Adapter", "NET", "PacketShield Software", "4.12.0.3", "20250602", true, "ROOT\\NET\\0000"),
                r("PacketShield Divert", "SYSTEM", "PacketShield Software", "2.2.0.0", "20190814", true, "ROOT\\LEGACY_PSDIVERT\\0000"),
                r("TunnelLink Virtual Adapter", "NET", "TunnelLink", "0.14.1.0", "20211130", true, "ROOT\\NET\\0001"),
                r("EchoWave Virtual Audio", "MEDIA", "EchoWave Audio", "3.1.0.88", "20240918", true, "ROOT\\EWVAD\\0000"),
                r("EchoWave Virtual Audio Bus", "SYSTEM", "EchoWave Audio", "3.1.0.88", "20240918", true, "ROOT\\EWBUS\\0000"),
                r("Keyline Gear HID", "HIDCLASS", "Keyline Gear", "1.0.5.2", "20180206", false, "USB\\VID_0000&PID_0001\\KLG0000000001"),
                r("Keyline Gear HID", "HIDCLASS", "Keyline Gear", "1.0.5.2", "20180206", false, "USB\\VID_0000&PID_0002\\KLG0000000002"),
                r("Fabrikam GeForce Graphics", "DISPLAY", "Fabrikam Graphics", "32.0.15.9174", "20260210", true, "PCI\\VEN_0000&DEV_0000\\0"),
                r("Fabrikam High Definition Audio", "MEDIA", "Fabrikam Graphics", "1.4.2.6", "20250402", true, "HDAUDIO\\FUNC_01\\0"),
                r("Contoso USB Controller 7B4A92C1E0F3", "USB", "Contoso", "10.2.1.4", "20250115", true, "PCI\\VEN_0001&DEV_0002\\1"),
                r("Alex's Earbuds", "BLUETOOTH", "Contoso Audio", "2.0.1.0", "20250720", true, "BTHENUM\\{0000110B}_LOCALMFG&0002\\0"),
                r("High Definition Audio Controller", "MEDIA", "Microsoft", "10.0.26100.1", "20060621", true, "PCI\\VEN_0002&DEV_0003\\2"),
                r("Standard NVM Express Controller", "SCSIADAPTER", "Microsoft", "10.0.26100.1", "20060621", true, "PCI\\VEN_0003&DEV_0004\\3"),
                r("Generic PnP Monitor", "MONITOR", "Microsoft", "10.0.26100.1", "20060621", true, "DISPLAY\\ABC0000\\4"),
                r("Generic PnP Monitor", "MONITOR", "Microsoft", "10.0.26100.1", "20060621", true, "DISPLAY\\ABC0001\\5"),
                r("Fabrikam NVMe SSD 1TB", "DISKDRIVE", "Microsoft", "10.0.26100.1", "20060621", true, "SCSI\\DISK&VEN_NVME\\6"),
                r("Standard SATA AHCI Controller", "HDC", "(Standard IDE ATA/ATAPI controllers)", "10.0.26100.1", "20060621", true, "PCI\\VEN_0004&DEV_0005\\7") };
        }

        // every third-party driver "exists" except the emulator's, which was already removed
        // v1.3: and each has a made-up driver date / version (psdivert.sys, tlink.sys and klgbus.sys are old)
        class Files : IFileFacts, IDriverAge
        {
            public bool Find(string image, out string company, out string signer)
            {
                company = signer = null;
                if (image.StartsWith("vbx", StringComparison.OrdinalIgnoreCase)) return false;
                company = "Vendor"; return true;
            }
            public DriverAge Age(string image) { DriverAge a; return Ages.TryGetValue(image, out a) ? a : null; }
        }
        static readonly Dictionary<string, DriverAge> Ages = new Dictionary<string, DriverAge>(StringComparer.OrdinalIgnoreCase) {
            { "pshield.sys", new DriverAge { Date = new DateTime(2025, 6, 2), Version = "4.12.0.3", From = "driver package" } },
            { "psdivert.sys", new DriverAge { Date = new DateTime(2019, 8, 14), Version = "2.2.0.0", From = "driver package" } },
            { "psguard.sys", new DriverAge { Date = new DateTime(2026, 3, 12), Version = "4.12.1.0", From = "driver package" } },
            { "tlink.sys", new DriverAge { Date = new DateTime(2021, 11, 30), Version = "0.14.1.0", From = "driver package" } },
            { "ewvad.sys", new DriverAge { Date = new DateTime(2024, 9, 18), Version = "3.1.0.88", From = "driver package" } },
            { "ewbus.sys", new DriverAge { Date = new DateTime(2024, 9, 18), Version = "3.1.0.88", From = "driver package" } },
            { "klgbus.sys", new DriverAge { Date = new DateTime(2018, 2, 6), Version = "1.0.5.2", From = "driver package" } },
            { "klghid.sys", new DriverAge { Date = new DateTime(2018, 2, 6), Version = "1.0.5.2", From = "driver package" } },
            { "grail.sys", new DriverAge { Date = new DateTime(2026, 2, 26), Version = "7.4.0.19", From = "file" } },
            { "nvlddmkm.sys", new DriverAge { Date = new DateTime(2026, 2, 10), Version = "32.0.15.9174", From = "driver package" } },
            { "nvhda64v.sys", new DriverAge { Date = new DateTime(2025, 4, 2), Version = "1.4.2.6", From = "driver package" } } };
        public static IFileFacts Facts() { Teach(); return new Files(); }

        static readonly string[] Windows = { "nt ntkrnlmp.exe", "hal hal.dll", "win32kfull win32kfull.sys", "win32kbase win32kbase.sys", "win32k win32k.sys", "dxgkrnl dxgkrnl.sys", "dxgmms2 dxgmms2.sys",
            "tcpip tcpip.sys", "NETIO NETIO.SYS", "ndis ndis.sys", "afd afd.sys", "Ntfs Ntfs.sys", "storport storport.sys", "stornvme stornvme.sys", "storahci storahci.sys", "FLTMGR FLTMGR.SYS",
            "WdFilter WdFilter.sys", "Wdf01000 Wdf01000.sys", "ACPI ACPI.sys", "pci pci.sys", "USBXHCI USBXHCI.SYS", "UsbHub3 UsbHub3.sys", "HIDCLASS HIDCLASS.SYS", "ks ks.sys", "portcls portcls.sys",
            "CLFS CLFS.SYS", "cng cng.sys", "volsnap volsnap.sys", "fvevol fvevol.sys", "disk disk.sys", "CLASSPNP CLASSPNP.SYS", "BTHport BTHport.sys", "WifiCx WifiCx.sys", "dump_storport dump_storport.sys" };
        static readonly string[] Third = { "vbxhv vbxhv.sys", "pshield pshield.sys", "psdivert psdivert.sys", "tlink tlink.sys", "ewvad ewvad.sys", "ewbus ewbus.sys",
            "klgbus klgbus.sys", "klghid klghid.sys", "nvlddmkm nvlddmkm.sys", "nvhda64v nvhda64v.sys" };

        static DumpAnalysis Dump(string file, DateTime t, uint code, string name, string module, string image, string symbol, string process, string[] stack, string[] extra, string[] unloaded)
        {
            var d = new DumpAnalysis { DumpFile = file, CrashTime = t, Code = code, BugcheckName = name, ModuleName = module, ImageName = image, SymbolName = symbol, ProcessName = process, MoreRead = true,
                FailureBucket = "AV_" + System.Text.RegularExpressions.Regex.Replace(symbol, @"\+[0-9a-f]+$", ""), ImageVersion = "10.0.26100.6584", MiniDump = true, Os = "Windows 10 Kernel Version 26100",
                Args = new[] { "0xc0000005", "0xfffff80349221c3a", "0xfffffe04dcd36820", "0x0" }, StackTop = stack.ToList(), Unloaded = unloaded.ToList() };
            foreach (var m in Windows.Concat(Third).Concat(extra)) { var p = m.Split(' '); d.Loaded.Add(new LoadedModule { Name = p[0], Image = p[1] }); }
            return d;
        }

        public const string LastDump = "032226-12048-01.dmp";
        public static List<DumpAnalysis> Dumps()
        {
            var grail = new[] { "grail.sys", "GRAIL-CORE31", "GRAIL-CORE20", "WdNisDrv.sys" };
            return new List<DumpAnalysis> {
                Dump("030926-10937-01.dmp", D(9, 21, 14), 0x3B, "SYSTEM_SERVICE_EXCEPTION", "win32kfull", "win32kfull.sys", "win32kfull!InternalRebuildHwndListForIMEClass+13a", "chatapp.exe",
                    new[] { "win32kfull!InternalRebuildHwndListForIMEClass+0x13a", "win32kfull!BuildHwndList+0xc5", "win32kfull!NtUserBuildHwndList+0xc9", "win32k!NtUserBuildHwndList+0x8c", "nt!KiSystemServiceCopyEnd+0x28" },
                    new string[0], grail),
                Dump("031526-11562-01.dmp", D(15, 22, 41), 0x3B, "SYSTEM_SERVICE_EXCEPTION", "nt", "ntkrnlmp.exe", "nt!RtlRbRemoveNode+614", "svchost.exe",
                    new[] { "nt!RtlRbRemoveNode+0x614", "nt!RtlpHpVsChunkSplit+0x45", "nt!RtlpHpVsSlotAllocate+0x179", "nt!RtlpHpVsContextAllocate+0xd3", "nt!ExAllocateHeapPool+0x1f39", "nt!ExAllocatePool2+0x102" },
                    new[] { "psguard psguard.sys" }, grail),
                Dump("031826-9687-01.dmp", D(18, 14, 6), 0xBE, "ATTEMPTED_WRITE_TO_READONLY_MEMORY", "nt", "ntkrnlmp.exe", "nt!MiRaisedIrqlFault+2c3", "chatapp.exe",
                    new[] { "nt!MiRaisedIrqlFault+0x2c3", "nt!MmAccessFault+0x370", "nt!KiPageFault+0x39b", "nt!MiBuildForkPte+0x2bc", "nt!MiCloneVads+0x39f", "nt!MiCloneProcessAddressSpace+0x23d" },
                    new string[0], grail),
                Dump(LastDump, D(22, 2, 37), 0x7E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "nt", "ntkrnlmp.exe", "nt!RtlpHpVsSlotCompactChunks+1f1", "System",
                    new[] { "nt!RtlpHpVsSlotCompactChunks+0x1f1", "nt!RtlpHpVsContextCompact+0x84", "nt!RtlpHpHeapCompact+0x15", "nt!ExpHpCompactHeapCallback+0x23", "nt!ExpWorkerThread+0x29f" },
                    new string[0], grail),
            };
        }

        public static Findings Events()
        {
            var f = new Findings { EventsRead = 160, Oldest = D(1, 9, 0) };
            Func<DateTime, uint, string, Incident> bs = (t, c, dump) => new Incident { Time = t, BlueScreen = true, Code = c, DumpFile = dump, Has1001 = true, Has41 = true, Has6008 = true, Params = new[] { "0x00000000c0000005", "0xfffff80349221c3a", "0xfffffe04dcd36820", "0x0" } };
            f.Incidents.Add(bs(D(9, 21, 15), 0x3B, "030926-10937-01.dmp"));
            f.Incidents.Add(bs(D(15, 22, 42), 0x3B, "031526-11562-01.dmp"));
            f.Incidents.Add(bs(D(18, 14, 7), 0xBE, "031826-9687-01.dmp"));
            f.Incidents.Add(new Incident { Time = D(18, 17, 20), Has41 = true, Has6008 = true, LastRunning = D(18, 17, 16) });
            f.Incidents.Add(bs(D(22, 2, 38), 0x7E, LastDump));
            Action<DateTime, string, string> drv = (t, svc, img) => f.Drivers.Add(new DriverInstall { Time = t, Service = svc, ImageFile = img, Kernel = true, StartType = "demand start" });
            drv(D(2, 17, 5), "VirtuaBox Hypervisor", "vbxhv.sys");
            drv(D(2, 19, 41), "GuardRail", "grail.sys");
            drv(D(3, 10, 12), "PacketShield Divert", "psdivert.sys");
            drv(D(3, 10, 13), "psguard", "psguard.sys");
            drv(D(5, 21, 2), "nvlddmkm", "nvlddmkm.sys");
            drv(D(12, 9, 5), "psguard", "psguard.sys");
            f.MemTests.Add(new MemTest { Time = D(23, 10, 15), Result = "Pass", Passed = true, BadPages = 0, Launch = "Manual" });
            f.MemTestScheduled = D(23, 9, 40);
            f.AppCrashes.Add(new AppCrash { Time = D(16, 20, 1), App = "game.exe", Module = "d3d12core.dll" });
            f.AppCrashes.Add(new AppCrash { Time = D(20, 21, 44), App = "game.exe", Module = "d3d12core.dll" });
            f.AppCrashes.Add(new AppCrash { Time = D(11, 12, 3), App = "photoeditor.exe", Module = "ntdll.dll" });
            return f;
        }

        // the whole made-up state, ready for a window
        public static State State(bool analysed)
        {
            Teach();
            var s = new State { F = Events(), H = HealthParse.Read(Health()), CdbPath = @"C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe", UninstallInstalled = true };
            s.DumpFiles = Dumps().Select(d => d.DumpFile).ToList();
            s.Dumps = analysed ? Dumps() : new List<DumpAnalysis>();
            s.P = PatternFinder.Find(s.Dumps, s.F, Facts());
            s.Changes = Changes();
            return s;
        }

        // v1.2: two changes marked on the timeline (EXPO off before the last crash, the emulator removed after it), and the last crash as
        // the one the watcher noticed
        public static List<ChangeMark> Changes() { return new List<ChangeMark> { Change("Turned EXPO off", D(19, 10, 0), "bios"), Change("Removed the VirtuaBox emulator", D(22, 11, 30), "driver") }; }
        static ChangeMark Change(string text, DateTime when, string kind) { var m = ChangeMark.New(text, when); m.Kind = kind; return m; }
        // 1.6: another made-up history for "Did it help?": a crash every few days in January and February, a memory setting tried and
        // undone, a new graphics driver that changed nothing, and an unused Wi-Fi card switched off - quiet since then
        public static List<Incident> HelpCrashes()
        {
            var l = new List<Incident>(); var codes = new uint[] { 0x3B, 0xA, 0x3B, 0x1A, 0x50, 0x3B }; int i = 0;
            foreach (var h in new[] { 9 * 24 + 20, 12 * 24 + 15, 14 * 24 + 22, 18 * 24 + 19, 20 * 24 + 13, 23 * 24 + 21, 27 * 24 + 18, 29 * 24 + 23, 33 * 24 + 16, 36 * 24 + 20, 38 * 24 + 12, 42 * 24 + 21, 45 * 24 + 17, 48 * 24 + 22 })
                l.Add(new Incident { Time = new DateTime(2026, 1, 1).AddHours(h), BlueScreen = true, Code = codes[i++ % codes.Length], Has1001 = true, Has41 = true });
            return l;
        }
        public static List<ChangeMark> HelpChanges()
        {
            var ram = Change("Lowered the RAM speed to 5600", new DateTime(2026, 1, 20, 18, 0, 0), "bios"); ram.Undone = ChangeMark.Stamp(new DateTime(2026, 1, 31, 12, 0, 0));
            return new List<ChangeMark> { ram, Change("Installed the newest graphics driver", new DateTime(2026, 2, 4, 9, 30, 0), "driver"), Change("Switched off the unused Wi-Fi card", new DateTime(2026, 2, 19, 11, 0, 0), "device") };
        }
        public static NewCrash Fresh() { return new NewCrash { Time = D(22, 2, 38), EventTime = D(22, 2, 38), BlueScreen = true, Code = 0x7E }; }

        // ---------------------------------------------------------------- v1.3 (--snap only: added by the snapshots that show them)
        // a fifth crash where !analyze showed only the bugcheck's stack: the second cdb pass finds the VPN filter on the faulting thread
        public const string ThreadDumpFile = "032026-10204-01.dmp";
        public static DumpAnalysis ThreadDump()
        {
            var d = Dump(ThreadDumpFile, D(20, 23, 12), 0x3B, "SYSTEM_SERVICE_EXCEPTION", "pshield", "pshield.sys", "pshield+12b7c", "chatapp.exe",
                new[] { "nt!KiBugCheckDispatch+0x69", "nt!KiSystemServiceHandler+0x7c", "nt!RtlpExecuteHandlerForException+0xf", "nt!RtlDispatchException+0x2d6", "nt!KiDispatchException+0x1b4", "nt!KiExceptionDispatch+0x13c" },
                new string[0], new[] { "grail.sys", "GRAIL-CORE31" });
            d.BugcheckStack = true; d.ContextCmd = ".cxr 0xfffffe04dcd36820";
            d.More = CdbMore.Parse(MoreText);
            return d;
        }
        const string MoreText = @"0: kd> cdb: Reading initial command '.echo HALLOW_LMVM_BEGIN; lmvm pshield; .echo HALLOW_LMVM_END; .echo HALLOW_THREAD_BEGIN; !thread; .echo HALLOW_THREAD_END; q'
HALLOW_LMVM_BEGIN
Browse full module list
start             end                 module name
fffff803`4a1c0000 fffff803`4a1f9000   pshield    (deferred)
    Image path: \SystemRoot\System32\drivers\pshield.sys
    Image name: pshield.sys
    Browse all global symbols  functions  data  Symbol Reload
    Timestamp:        Mon Jun  2 11:40:05 2025 (683D7E05)
    CheckSum:         0003C2A1
    ImageSize:        00039000
    File version:     4.12.0.3
    Product version:  4.12.0.3
    File type:        3.6 Driver
    Information from resource tables:
        CompanyName:      PacketShield Software
        ProductName:      PacketShield VPN
        FileVersion:      4.12.0.3
        FileDescription:  PacketShield network filter
HALLOW_LMVM_END
HALLOW_THREAD_BEGIN
THREAD ffffc58e2d3b9080  Cid 1b2c.2e44  Teb: 000000c1d6a4f000 Win32Thread: 0000000000000000 RUNNING on processor 6
Owning Process            ffffc58e2a41d0c0       Image:         chatapp.exe
Child-SP          RetAddr               : Args to Child                                                           : Call Site
ffffe40c`5d6a6eb8 fffff803`47e2b4a9     : 00000000`0000003b 00000000`c0000005 fffff803`4a1d2b7c fffffe04`dcd36820 : nt!KeBugCheckEx
ffffe40c`5d6a6ec0 fffff803`47e2a8fc     : 00000000`00000000 00000000`00000000 00000000`00000000 00000000`00000000 : nt!KiBugCheckDispatch+0x69
ffffe40c`5d6a7000 fffff803`47c1b0ff     : 00000000`00000000 00000000`00000000 00000000`00000000 00000000`00000000 : nt!KiSystemServiceHandler+0x7c
ffffe40c`5d6a7040 fffff803`47b2a1c6     : 00000000`00000000 00000000`00000000 00000000`00000000 00000000`00000000 : nt!RtlpExecuteHandlerForException+0xf
ffffe40c`5d6a7070 fffff803`47b29d14     : 00000000`00000000 00000000`00000000 00000000`00000000 00000000`00000000 : nt!RtlDispatchException+0x2d6
ffffe40c`5d6a77e0 fffff803`47e2bc3c     : 00000000`00000000 00000000`00000000 00000000`00000000 00000000`00000000 : nt!KiDispatchException+0x1b4

HALLOW_THREAD_END
HALLOW_CXR_BEGIN
rax=0000000000000000 rbx=ffffc58e2f8a1010 rcx=0000000000000000
pshield+0x12b7c:
fffff803`4a1d2b7c 488b4108        mov     rax,qword ptr [rcx+8] ds:002b:00000000`00000008=????????????????
 # Child-SP          RetAddr               Call Site
00 fffffe04`dcd36f60 fffff803`4a1d14e2     pshield+0x12b7c
01 fffffe04`dcd36fa0 fffff803`4c3a1b20     pshield+0x114e2
02 fffffe04`dcd37000 fffff803`4c3a0d1f     NETIO!ProcessCallout+0x660
03 fffffe04`dcd37180 fffff803`4c39f4d5     NETIO!ArbitrateAndEnforce+0x71f
04 fffffe04`dcd372b0 fffff803`4c5a3b1e     NETIO!KfdClassify+0x3a5
05 fffffe04`dcd37690 fffff803`4c5a28e9     tcpip!WfpAleClassify+0x52
HALLOW_CXR_END
";
        // hardware errors with their error records: one processor core three times, and the graphics card's PCIe link once
        public static List<WheaEvent> Whea()
        {
            Func<DateTime, int, byte[], WheaEvent> w = (t, id, rec) => { var e = new LogEvent { Id = id, Level = 3, Provider = "Microsoft-Windows-WHEA-Logger", Time = t }; e.Named["RawData"] = WheaRecord.ToHex(rec); return EventParse.ParseWhea(e); };
            return new List<WheaEvent> { w(D(12, 20, 3), 19, WheaRecord.Processor(2, 6, 1, 2)), w(D(17, 21, 40), 19, WheaRecord.Processor(2, 6, 1, 2)), w(D(20, 22, 11), 19, WheaRecord.Processor(2, 6, 1, 2)),
                w(D(21, 19, 5), 17, WheaRecord.PcieDevice(2, 0x10DE, 0x2704, 0x03, 0x00, 1, 0, 0, 0)) };
        }
        // the SATA SSD's SMART, as the helper would read it
        public static SmartResult Smart()
        {
            var raw = new SmartRaw { Instance = @"SCSI\Disk&Ven_&Prod_Fabrikam_SATA_SSD_1TB\4&1a2b3c4d&0&000000", Data = FakeSmartReader.Table(8, 0, 0, 34, 9214) };
            return new SmartResult { Read = new DateTime(2026, 3, 23, 14, 20, 0).ToString("s"), Disks = new List<SmartDisk> { SmartParse.Disk(raw) } };
        }
        public static MemDumpInfo MemDump() { return new MemDumpInfo { Size = 2684354560L, Written = D(22, 2, 38) }; }

        // ---------------------------------------------------------------- v1.4: the Event log tab's made-up events (relative to `now`)
        // a USB device dropping off 40 times today, a broken updater service, a freezing photo editor, a disk with a bad block, the
        // usual noise (DCOM 10016, Schannel, time sync), an update that failed (in two logs - counted once) and two unknown sources
        public static FakeLogSource Logs(DateTime now)
        {
            var f = new FakeLogSource();
            Func<double, DateTime> ago = min => now.AddMinutes(-min);
            const string Sys = "System", App = "Application", Wdf = "Microsoft-Windows-DriverFrameworks-UserMode/Operational", Wu = "Microsoft-Windows-WindowsUpdateClient/Operational";
            for (int i = 0; i < 40; i++) f.Add(Wdf, "Microsoft-Windows-DriverFrameworks-UserMode", 2100, 4, ago(5 + i * 17), "Received a Pnp or Power operation (27, 23) for device USB\\VID_1A2B&PID_3C4D\\5&2F00A1&0&4.");
            for (int i = 0; i < 6; i++) f.Add(Wdf, "Microsoft-Windows-DriverFrameworks-UserMode", 2100, 4, ago(9 + i * 90), "Received a Pnp or Power operation (27, 0) for device USB\\VID_1A2B&PID_3C4D\\5&2F00A1&0&4.");   // a start, not an unplug - left out
            for (int i = 0; i < 12; i++) f.Add(Sys, "Service Control Manager", 7000, 2, ago(70 + i * 610), "The Contoso Updater service failed to start due to the following error: \r\nThe system cannot find the file specified.", "Contoso Updater", "%%2");
            for (int i = 0; i < 2; i++) f.Add(Sys, "Service Control Manager", 7031, 2, ago(400 + i * 2900), "The Fabrikam Sync service terminated unexpectedly.  It has done this " + (i + 1) + " time(s).  The following corrective action will be taken in 60000 milliseconds: Restart the service.", "Fabrikam Sync", (i + 1).ToString(), "60000", "1", "Restart the service");
            for (int i = 0; i < 3; i++) f.Add(App, "Application Hang", 1002, 2, ago(200 + i * 1500), "The program photoeditor.exe version 2.4.1.0 stopped interacting with Windows and was closed.", "photoeditor.exe", "2.4.1.0", "3f2c", "01db2a");
            for (int i = 0; i < 2; i++) f.Add(App, "Application Error", 1000, 2, ago(900 + i * 3000), "Faulting application name: game.exe, version: 1.0.0.0\r\nFaulting module name: d3d12core.dll", "game.exe", "1.0.0.0", "65f0a1b2", "d3d12core.dll");
            f.Add(Sys, "disk", 7, 2, ago(2600), "The device, \\Device\\Harddisk1\\DR1, has a bad block.", "\\Device\\Harddisk1\\DR1");
            for (int i = 0; i < 4; i++) f.Add(Sys, "storahci", 129, 3, ago(2590 + i * 3), "Reset to device, \\Device\\RaidPort0, was issued.", "\\Device\\RaidPort0");
            f.Add(Sys, "Microsoft-Windows-Kernel-Power", 41, 1, ago(5200), "The system has rebooted without cleanly shutting down first. This error could be caused if the system stopped responding, crashed, or lost power unexpectedly.", "0", "0x0");
            f.Add(Sys, "EventLog", 6008, 2, ago(5199), "The previous system shutdown at 01:12:40 was unexpected.", "01:12:40", "22/03/2026");
            for (int i = 0; i < 2; i++) f.Add(Sys, "Display", 4101, 3, ago(3100 + i * 40), "Display driver nvlddmkm stopped responding and has successfully recovered.", "nvlddmkm", "");
            for (int i = 0; i < 3; i++) f.Add(Sys, "Microsoft-Windows-WHEA-Logger", 19, 3, ago(1800 + i * 1440), "A corrected hardware error has occurred.\r\nComponent: Processor Core\r\nError Source: Corrected Machine Check", "1", "6");
            f.Add(Sys, "Microsoft-Windows-Kernel-Processor-Power", 37, 3, ago(4100), "The speed of processor 6 in group 0 is being limited by system firmware. The processor has been in this reduced performance state for 71 seconds since the last report.", "6", "0", "71");
            f.Add(Sys, "Microsoft-Windows-Resource-Exhaustion-Detector", 2004, 3, ago(4500), "Windows successfully diagnosed a low virtual memory condition. The following programs consumed the most virtual memory: photoeditor.exe (6120) consumed 9412018176 bytes.");
            foreach (var t in new[] { ago(1300), ago(5800) })
            {
                var m = "Installation Failure: Windows failed to install the following update with error 0x80070002: 2026-03 Cumulative Update for Windows 11 (KB5099999).";
                f.Add(Sys, "Microsoft-Windows-WindowsUpdateClient", 20, 2, t, m, "0x80070002", "2026-03 Cumulative Update for Windows 11 (KB5099999)");
                f.Add(Wu, "Microsoft-Windows-WindowsUpdateClient", 20, 2, t, m, "0x80070002", "2026-03 Cumulative Update for Windows 11 (KB5099999)");
            }
            var clsids = new[] { "{2593F8B9-4EAF-457C-B68A-50F6B8EA6B54}", "{D63B10C5-BB46-4990-A94F-E40B9D520160}", "{6B3B8D23-FA8D-40B9-8DBD-B950333E2C52}" };
            for (int i = 0; i < 25; i++) f.Add(Sys, "Microsoft-Windows-DistributedCOM", 10016, 3, ago(30 + i * 380), "The application-specific permission settings do not grant Local Activation permission for the COM Server application with CLSID " + clsids[i % 3] + " and APPID {15C20B67-12E7-4BB6-92BB-7AFF07997402} to the user NT AUTHORITY\\LOCAL SERVICE SID (S-1-5-19) from address LocalHost (Using LRPC).", "application-specific", "Local", "Activation", clsids[i % 3]);
            for (int i = 0; i < 8; i++) f.Add(Sys, "Schannel", 36887, 2, ago(110 + i * 700), "A fatal alert was received from the remote endpoint. The TLS protocol defined fatal alert code is " + (i % 2 == 0 ? "46" : "40") + ".", i % 2 == 0 ? "46" : "40");
            for (int i = 0; i < 2; i++) f.Add(Sys, "Microsoft-Windows-Time-Service", 134, 3, ago(3000 + i * 1440), "NtpClient was unable to set a manual peer to use as a time source because of DNS resolution error on 'time.example.test'. NtpClient will try again in 15 minutes.");
            for (int i = 0; i < 3; i++) f.Add(Sys, "Microsoft-Windows-Kernel-PnP", 219, 3, ago(5190 + i), "The driver \\Driver\\WUDFRd failed to load for the device SWD\\WPDBUSENUM\\_??_USBSTOR#Disk&Ven_Contoso.");
            for (int i = 0; i < 4; i++) f.Add(App, "Microsoft-Windows-User Profiles Service", 1530, 3, ago(800 + i * 1440), "Windows detected your registry file is still in use by other applications or services. The file will be unloaded now.");
            for (int i = 0; i < 6; i++) f.Add(App, "Contoso Telemetry", 1201, 3, ago(60 + i * 900), "Upload batch " + (1200 + i * 37) + " failed after " + (i % 3 + 2) + " retries (code 0x8007" + (2000 + i) + ").");
            f.Add(App, "Fabrikam.Agent", 3, 2, ago(2200), "Agent could not open its settings store; using defaults.");
            return f;
        }
    }
}
