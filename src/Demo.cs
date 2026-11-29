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
            h.Add("Win32_ReliabilityStabilityMetrics", FakeHealth.Row("SystemStabilityIndex", 2.31, "TimeGenerated", "20260323100000.000000+060"), FakeHealth.Row("SystemStabilityIndex", 2.27, "TimeGenerated", "20260323090000.000000+060"));
            return h;
        }

        // every third-party driver "exists" except the emulator's, which was already removed
        class Files : IFileFacts
        {
            public bool Find(string image, out string company, out string signer)
            {
                company = signer = null;
                if (image.StartsWith("vbx", StringComparison.OrdinalIgnoreCase)) return false;
                company = "Vendor"; return true;
            }
        }
        public static IFileFacts Facts() { Teach(); return new Files(); }

        static readonly string[] Windows = { "nt ntkrnlmp.exe", "hal hal.dll", "win32kfull win32kfull.sys", "win32kbase win32kbase.sys", "win32k win32k.sys", "dxgkrnl dxgkrnl.sys", "dxgmms2 dxgmms2.sys",
            "tcpip tcpip.sys", "NETIO NETIO.SYS", "ndis ndis.sys", "afd afd.sys", "Ntfs Ntfs.sys", "storport storport.sys", "stornvme stornvme.sys", "storahci storahci.sys", "FLTMGR FLTMGR.SYS",
            "WdFilter WdFilter.sys", "Wdf01000 Wdf01000.sys", "ACPI ACPI.sys", "pci pci.sys", "USBXHCI USBXHCI.SYS", "UsbHub3 UsbHub3.sys", "HIDCLASS HIDCLASS.SYS", "ks ks.sys", "portcls portcls.sys",
            "CLFS CLFS.SYS", "cng cng.sys", "volsnap volsnap.sys", "fvevol fvevol.sys", "disk disk.sys", "CLASSPNP CLASSPNP.SYS", "BTHport BTHport.sys", "WifiCx WifiCx.sys", "dump_storport dump_storport.sys" };
        static readonly string[] Third = { "vbxhv vbxhv.sys", "pshield pshield.sys", "psdivert psdivert.sys", "tlink tlink.sys", "ewvad ewvad.sys", "ewbus ewbus.sys",
            "klgbus klgbus.sys", "klghid klghid.sys", "nvlddmkm nvlddmkm.sys", "nvhda64v nvhda64v.sys" };

        static DumpAnalysis Dump(string file, DateTime t, uint code, string name, string module, string image, string symbol, string process, string[] stack, string[] extra, string[] unloaded)
        {
            var d = new DumpAnalysis { DumpFile = file, CrashTime = t, Code = code, BugcheckName = name, ModuleName = module, ImageName = image, SymbolName = symbol, ProcessName = process,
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
        public static List<ChangeMark> Changes() { return new List<ChangeMark> { ChangeMark.New("Turned EXPO off", D(19, 10, 0)), ChangeMark.New("Removed the VirtuaBox emulator", D(22, 11, 30)) }; }
        public static NewCrash Fresh() { return new NewCrash { Time = D(22, 2, 38), EventTime = D(22, 2, 38), BlueScreen = true, Code = 0x7E }; }
    }
}
