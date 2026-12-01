// Hallow Doctor - which kernel modules are Windows' own and which come from someone else. Three checks, in order:
//   1. a built-in list of Windows' inbox drivers (and Microsoft's own add-ons: Defender, Hyper-V, Bluetooth stack ...)
//   2. the file on this PC (System32\drivers, System32, DriverStore): its company name and its signer (embedded Authenticode)
//   3. not found and not in the list = third-party, vendor unknown ("not on this PC now" - often already removed)
// Known third-party drivers get a vendor and a category (emulator hypervisor, anti-cheat, VPN / network filter, low-level hardware
// access, ...) with a "risk" weight: how often that kind of driver is the cause of memory-corruption crashes. Risk is a hint for
// ranking, never a verdict on its own. v1.3: driver age (IDriverAge) - the DriverStore package's DriverVer, else the file's version / date.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace HallowDoctor
{
    public class ModInfo
    {
        public string Name, Image, Vendor, Category, About; public bool Windows; public int Risk; public bool? OnDisk;
        public string Key { get { return Modules.Key(Image ?? Name); } }
        public string CategoryText
        {
            get
            {
                switch (Category)
                {
                    case "emulator": return "Emulator / hypervisor";
                    case "anticheat": return "Anti-cheat";
                    case "vpn": return "VPN / network filter";
                    case "hwaccess": return "Low-level hardware access";
                    case "security": return "Security filter";
                    case "audio": return "Virtual audio";
                    case "gpu": return "Graphics driver";
                    case "network": return "Network adapter";
                    case "peripheral": return "Peripheral / RGB";
                    case "chipset": return "Chipset / board";
                    default: return "Third-party driver";
                }
            }
        }
    }

    public interface IFileFacts
    {
        // the driver file on this PC: false = not found. company = version info; signer = embedded signature's organisation (or null)
        bool Find(string image, out string company, out string signer);
    }

    // v1.3: driver age. Date / version of a third-party driver on this PC: the driver package's own "DriverVer" (its INF in the
    // DriverStore - the date Windows shows in Device Manager), else the file's version and date. Read only.
    public class DriverAge { public DateTime? Date; public string Version, From; }
    public interface IDriverAge { DriverAge Age(string image); }   // null = not found
    public static class DriverAges
    {
        public const int OldYears = 3;   // a driver dated more than 3 years ago is "old": worth looking for a newer version
        public static bool IsOld(DriverAge a, DateTime now) { return a != null && a.Date.HasValue && a.Date.Value < now.AddYears(-OldYears); }
        // "DriverVer = 03/14/2019,2.1.0.4" (the date is always month/day/year)
        public static DriverAge FromInf(string inf)
        {
            var m = Regex.Match(inf ?? "", @"^\s*DriverVer\s*=\s*(\d{1,2})/(\d{1,2})/(\d{4})\s*(?:,\s*([0-9][0-9.]*))?", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            int mo = int.Parse(m.Groups[1].Value), d = int.Parse(m.Groups[2].Value), y = int.Parse(m.Groups[3].Value);
            if (mo < 1 || mo > 12 || d < 1 || d > 31 || y < 1990 || y > 2100) return null;
            try { return new DriverAge { Date = new DateTime(y, mo, Math.Min(d, DateTime.DaysInMonth(y, mo))), Version = m.Groups[4].Success && m.Groups[4].Value.Length > 0 ? m.Groups[4].Value : null, From = "driver package" }; }
            catch { return null; }
        }
        public static string Words(DriverAge a, DateTime now)
        {
            if (a == null) return "date unknown";
            var s = (a.Date.HasValue ? "dated " + a.Date.Value.ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + " (" + Fmt.Ago(a.Date) + ")" : "date unknown") + (a.Version != null ? ", version " + a.Version : "");
            return s;
        }
    }

    public static class Modules
    {
        // Windows' own kernel modules (image names, lower case, without extension)
        static readonly HashSet<string> Inbox = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static Modules()
        {
            foreach (var n in (
                "ntkrnlmp ntoskrnl ntkrnlpa ntkrpamp hal halmacpi halacpi kdcom kdnet kdstub kd_02_10ec kd_02_8086 kd_07_1415 bootvid pshed clfs tm cng ci clipsp " +
                "acpi acpiex acx01000 afd afunix agilevpn ahcache amdppm amdwps amdsata amdxata bam basicdisplay basicrender beep bfs bindflt bowser bthenum bthpan bthport " +
                "bthusb bthmini bthleenum bthhfenum bthmodem bthpan bthle rfcomm hidbth cdd cdrom cea cimfs classpnp cldflt cmimcext compositebus condrv crashdmp csc dfsc disk " +
                "drmk dxgkrnl dxgmms1 dxgmms2 ehstorclass executioncontext fastfat filecrypt fileinfo fltmgr fs_rec fvevol fwpkclnt gameflt hdaudbus hdaudio hidclass hidparse " +
                "hidusb hidi2c hidinterrupt http intelpep intelpmt intelppm iorate kbdclass kbdhid kdnic kerb3961kernel ks ksecdd ksecpkg ksld ksthunk lltdio luafv " +
                "microsoft.bluetooth.legacy.leenumerator microsoft.bluetooth.audio mmcss monitor mouclass mouhid mountmgr mpsdrv mrxsmb mrxsmb10 mrxsmb20 msfs msgpioclx mshidkmdf mshidumdf " +
                "msisadrv mslldp msrpc msseccore mssmbios mup ndis ndiscap ndistapi ndisuio ndisvirtualbus ndiswan ndproxy ndu netadaptercx netbios netbt netio npfs npsvctrig " +
                "nsiproxy ntfs ntosext null nvmedisk nwifi pacer partmgr pci pcw pdc peauth portcls prm qwavedrv rasl2tp raspppoe raspptp rassstp rasacd rasgre rdbss rdpbus " +
                "rdyboost rhproxy rspndr spaceport spbcx srv2 srvnet storahci stornvme storport storqosflt swenum symcryptk tbs tcpip tcpipreg tdi tdx tpm ucmcx ucmucsiacpiclient ucmucsicx ucpd " +
                "ucx01000 uefi uiomap umbus unionfs usb4devicerouter usb4hostrouter usbaudio usbaudio2 usbccgp usbd usbhub3 usbxhci usbehci usbport usbhub usbstor uaspstor " +
                "vdrvroot vhf vid volmgr volmgrx volsnap volume vwifibus vwififlt wanarp watchdog wcifs wdf01000 wdfilter wdfldr wdnisdrv wdboot wdainisdrv werkernel wfplwfs " +
                "wificx win32k win32kbase win32kbase_rs win32kfull winaccel windowstrustedrt windowstrustedrtproxy winhvr winhv winusb wmiacpi wmilib wof wpprecorder wsdprint wsdscan " +
                "wtd wudfrd wudfpf xvdd mcupdate mcupdate_authenticamd mcupdate_genuineintel globmerger winsetupmon networkprivacypolicy hwpolicy dam kmpdc wesp wesp_elam " +
                "storvsp storvsc vmbus vmbkmcl vmbkmclr hvservice hvsocket hvcrash vpci vkrnlintvsp vkrnlintvsc hyperkbd hypervideo vmgencounter vmswitch passthruparser " +
                "netvsc bxvbda iastorav msahci pciide pciidex atapi ataport intelide amdk8 amdppm processr acpitime acpipagr acpipmi acpidev wmiacpi battc cmbatt compbatt " +
                "lsi_sas lsi_sas2i lsi_sas3i megasas megasas2i megasas35i percsas2i percsas3i sbp2port 1394ohci sdbus sdstor rtsuer serial serenum parport i8042prt sermouse " +
                "scmbus scmdisk0101 storufs stornvme ufx01000 ufxchipidea usbser usbprint usbvideo usbcir wdiwifi vmsproxy vmsvsf winmad winverbs mlx4_bus ndisimplatform " +
                "netadapter rndismp rndismp6 usb80236 wpdupfltr wudfwpdfs wudfwpdmtp mtpusb smbdirect spaceparser hidir hidspi buttonconverter circlass mausbhost mausbip " +
                "gpuenergydrv gpuenergydrv dxgkrnl basicrender bcmfn2 bthenum bthavrcptransport bthhfaud bthleenum bthmodem dmvsc dumpfve fdc flpydisk gencounter hvsifltr " +
                "intelpmax intelpmt ipfltdrv irenum isapnp kbdhid ldrmon mpsdrv mskssrv mspclock mspqm mssecflt mssmbios mstee mvumis ndfltr netvsc npcap_microsoft " +
                "nvraid nvstor pacer pcmcia qwavedrv ramdisk rdpdr rdpvideominiport rdyboost refs refsv1 sdfs sfloppy simpleth sisraid2 sisraid4 smclib spaceport " +
                "srvnet stexstor storflt tsusbflt tsusbgd tsusbhub tunnel udfs umpass urschipidea urscx01000 ursreg usbcir viahduaud vmbusr vmbushid vmusbbus " +
                "vsmraid vstxraid wacompen wcnfs wdmcompanionfilter wfpcapture wimmount windowsfilteringplatform wintap winquic wscvreg xboxgip xinputhid dynamic " +
                "intelpep amdgpio2_ms appvstrm appvvemgr appvvfs bindflt bthmodem cldflt csagent_ms dxgkrnl hwnclx iagpio iai2c intelppm msquic ntfs pdc spaceport tcpip wtd " +
                "acx01000 bthle iumsdk iumbase ium lsm mup netvsc").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                Inbox.Add(n);
        }

        // module / image name -> comparable key: lower case, no extension. "pkt-tap.sys" and the module name "pkt_tap" both -> "pkt_tap"
        public static string Key(string image)
        {
            var s = (image ?? "").Trim().ToLowerInvariant();
            foreach (var ext in new[] { ".sys", ".dll", ".exe" }) if (s.EndsWith(ext)) { s = s.Substring(0, s.Length - ext.Length); break; }
            return s.Replace('-', '_').Replace('.', '_');
        }
        static string InboxKey(string image)
        {
            var s = (image ?? "").Trim().ToLowerInvariant();
            foreach (var ext in new[] { ".sys", ".dll", ".exe" }) if (s.EndsWith(ext)) { s = s.Substring(0, s.Length - ext.Length); break; }
            return s;
        }

        public static bool IsInbox(string image)
        {
            var k = InboxKey(image); if (k.Length == 0) return false;
            if (Inbox.Contains(k) || Inbox.Contains(k.Replace('_', '.')) || Inbox.Contains(k.Replace('-', '_'))) return true;
            if (k.StartsWith("dump_") || k.StartsWith("mcupdate") || k.StartsWith("kd_") || k.StartsWith("hal") && k.Length <= 9) return true;   // crash-dump stack copies, microcode, debugger transports, HALs
            // the unloaded-module list truncates names to 12 characters ("UcmUcsiAcpiC", "wesp_elam.sy", "NetworkPriva")
            var raw = (image ?? "").Trim().ToLowerInvariant();
            if (raw.Length == 12)
            {
                var stem = raw.EndsWith(".sy") ? raw.Substring(0, raw.Length - 3) : raw.EndsWith(".s") ? raw.Substring(0, raw.Length - 2) : raw.EndsWith(".") ? raw.Substring(0, raw.Length - 1) : raw;
                if (stem.StartsWith("dump_")) return true;
                if (stem.Length >= 5 && Inbox.Any(x => x.StartsWith(stem) || (x + ".sys").StartsWith(raw))) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- known third-party drivers
        class Known { public string Prefix, Vendor, Category, About; public int Risk; }
        static readonly List<Known> known = new List<Known>();
        static void K(string prefixes, string vendor, string cat, int risk, string about) { foreach (var p in prefixes.Split(' ')) known.Add(new Known { Prefix = p.ToLowerInvariant(), Vendor = vendor, Category = cat, Risk = risk, About = about }); }
        static Modules_Known init = new Modules_Known();
        class Modules_Known
        {
            public Modules_Known()
            {
                const string emu = "Runs a virtual machine inside Windows' kernel. Emulator hypervisor drivers are a well-known cause of memory-corruption blue screens, especially next to Windows' own virtualization (Hyper-V, Memory Integrity) or anti-cheat drivers.";
                K("bstkdrv bstk bluestacks hd-hypervisor", "BlueStacks (Android emulator)", "emulator", 3, emu);
                K("ld9boxsup ldplayer ld9box ldvbox", "LDPlayer (Android emulator)", "emulator", 3, emu);
                K("memudrv memuhyperv", "MEmu (Android emulator)", "emulator", 3, emu);
                K("noxvm noxhyperv", "Nox (Android emulator)", "emulator", 3, emu);
                K("vboxdrv vboxsup vboxnetlwf vboxnetadp vboxusbmon vboxusb", "VirtualBox", "emulator", 2, emu);
                K("vmx86 vmmon vmci vmusb vmnetadapter vmnetbridge vmnetuserif hcmon", "VMware", "emulator", 2, emu);
                K("intelhaxm haxm aehd gvm", "Android Emulator hypervisor", "emulator", 2, emu);
                const string ac = "Anti-cheat drivers load with games and hook deep into Windows. They're a frequent factor in crashes - more so together with emulators or other low-level drivers. They're usually loaded only while a game runs, so they may show as \"recently unloaded\".";
                K("ace_ ace- acebase anticheatexpert", "Anti-Cheat Expert (Tencent)", "anticheat", 2, ac);
                K("easyanticheat easyantichea easyantich eac_", "Easy Anti-Cheat", "anticheat", 1, ac);
                K("bedaisy battleye", "BattlEye", "anticheat", 1, ac);
                K("vgk vgc", "Riot Vanguard", "anticheat", 2, ac);
                K("faceit", "FACEIT", "anticheat", 2, ac);
                K("denuvo", "Denuvo Anti-Cheat", "anticheat", 2, ac);
                K("atvi- atvi_ randgrid", "Call of Duty Ricochet anti-cheat", "anticheat", 2, ac);
                K("mhyprot", "miHoYo anti-cheat", "anticheat", 2, ac);
                K("xhunter", "XIGNCODE3", "anticheat", 2, ac);
                K("npptnt nprotect gameguard", "nProtect GameGuard", "anticheat", 2, ac);
                K("eaanticheat eaac", "EA Javelin anti-cheat", "anticheat", 1, ac);
                const string vpn = "Sits in Windows' network path (a virtual adapter or traffic filter). Network and VPN drivers are a common cause of 0xD1 / 0x3B crashes; having several VPN drivers at once adds up.";
                K("tapnordvpn nordlwf nordvpn ndivert", "NordVPN", "vpn", 1, vpn);
                K("travis mshield nordsec", "NordVPN Threat Protection", "security", 1, "A traffic / file filter from NordVPN's Threat Protection. Filters run inside every network or file operation, so a bug there can corrupt memory far from where it shows up.");
                K("tapprotonvpn protonvpn", "Proton VPN", "vpn", 1, vpn);
                K("tap0901 tapwindows tap-windows", "OpenVPN TAP adapter", "vpn", 1, vpn);
                K("ovpn_dco ovpn-dco", "OpenVPN Data Channel Offload", "vpn", 1, vpn);
                K("wintun", "Wintun (WireGuard / VPN apps)", "vpn", 1, vpn);
                K("wireguard", "WireGuard", "vpn", 1, vpn);
                K("windivert", "WinDivert (packet filter used by VPNs / game boosters)", "vpn", 1, vpn);
                K("npcap", "Npcap (packet capture)", "vpn", 1, vpn);
                K("expressvpn xvpn", "ExpressVPN", "vpn", 1, vpn);
                K("psi_mf", "Pulse / Ivanti VPN", "vpn", 1, vpn);
                K("ztap zttap", "ZeroTier", "vpn", 1, vpn);
                const string hw = "Gives programs raw access to hardware (sensors, fan / RGB control, overclocking). These drivers are often old, crash-prone and a known security risk; Windows' vulnerable-driver blocklist bans several.";
                K("winring0 winring0x64", "WinRing0 (used by many monitoring / RGB tools)", "hwaccess", 3, hw);
                K("inpoutx64 inpout32", "InpOut (port I/O)", "hwaccess", 2, hw);
                K("rtcore64 rtcore32", "MSI Afterburner (RTCore)", "hwaccess", 2, hw);
                K("asio asio2 asio3 asusgio asupio asrdrv", "ASUS / ASRock hardware I/O", "hwaccess", 2, hw);
                K("glckio2 glckio", "ASUS GPU Tweak (GLCKIO)", "hwaccess", 2, hw);
                K("eneio64 enetechio", "ENE RGB controller access", "hwaccess", 2, hw);
                K("gdrv gvcidrv", "Gigabyte hardware access", "hwaccess", 2, hw);
                K("msio64 msio32 ntiolib nticelib", "MSI hardware access", "hwaccess", 2, hw);
                K("cpuz cpuz1", "CPU-Z", "hwaccess", 1, hw);
                K("hwinfo hwinfo64a hwinfo32", "HWiNFO", "hwaccess", 1, hw);
                K("kprocesshacker systeminformer", "Process Hacker / System Informer", "hwaccess", 1, hw);
                K("corsairllaccess", "Corsair iCUE hardware access", "hwaccess", 2, hw);
                K("amifldrv", "AMI firmware flasher", "hwaccess", 1, hw);
                K("iqvw64e", "Intel network diagnostics", "hwaccess", 1, hw);
                K("nvoclock", "NVIDIA overclocking", "hwaccess", 2, hw);
                K("phymem physmem", "Physical memory access", "hwaccess", 3, hw);
                const string gpu = "Graphics drivers are big and appear in almost every crash's module list. They're only a real suspect when they're on the stack or named as the faulting module.";
                K("nvlddmkm", "NVIDIA graphics driver", "gpu", 1, gpu);
                K("amdkmdag atikmdag atikmpag amdkmpfd", "AMD graphics driver", "gpu", 1, gpu);
                K("igdkmd igdkmdn igdkmdnd igdkmd64", "Intel graphics driver", "gpu", 1, gpu);
                K("nvhda nvvad nvvhci nvmodulex", "NVIDIA (audio / helpers)", "peripheral", 0, "NVIDIA's HD Audio or virtual audio helper. Rarely a cause.");
                K("atihdw amdacpbus amdacp", "AMD audio", "peripheral", 0, "AMD's HDMI / DisplayPort audio. Rarely a cause.");
                K("amdfendr amdgpio amdpsp amdi2c amdppkg amdxe amdsfh amduw amdpcidev amdpmf amdpcie amdsmf amdcsp", "AMD chipset", "chipset", 0, "Part of AMD's chipset drivers. Rarely a cause; keep them up to date from AMD's site.");
                K("e2f e1d e1r e1i ixgbe iavf iwlwifi netwtw netwbw", "Intel network", "network", 1, "Intel network adapter driver. Network drivers can cause 0x9F / 0xD1 crashes; update from the PC or board maker.");
                K("rtwlane rtwlanu rtwlan rtl8 rt640 rtcx rtots rtux", "Realtek network", "network", 1, "Realtek network adapter driver. Network drivers can cause 0x9F / 0xD1 crashes; update from the PC or board maker.");
                K("mtkwecx mtkwlex mtkwl mt7", "MediaTek Wi-Fi", "network", 1, "MediaTek Wi-Fi driver. Wi-Fi drivers are a common cause of 0x9F / 0xD1 crashes; update from the PC or board maker.");
                K("mtkbt", "MediaTek Bluetooth", "network", 1, "MediaTek Bluetooth driver. Update from the PC or board maker if Bluetooth is involved.");
                K("killer kfecore", "Killer networking", "network", 1, "Killer network software - its traffic shaping filter has a history of crashes.");
                K("rtusba rtdusbad rtkvhd rtkvhd64", "Realtek audio", "peripheral", 0, "Realtek audio driver. Rarely a cause.");
                K("iteucm", "ITE (USB-C controller)", "chipset", 0, "USB-C controller driver from ITE. Rarely a cause.");
                K("ucmcxrtk", "Realtek (USB-C controller)", "chipset", 0, "USB-C controller driver from Realtek. Rarely a cause.");
                K("logi_ logi- lgbusenum lgvirhid lghub logibolt", "Logitech", "peripheral", 0, "Logitech device / G HUB driver. Rarely a cause, but G HUB's virtual devices have caused crashes after updates.");
                K("ssdevfactory steelseries sonar", "SteelSeries (Sonar virtual audio)", "audio", 1, "SteelSeries GG / Sonar's virtual audio devices. Virtual audio drivers occasionally cause crashes.");
                K("vbaudio vbvm voicemeeter", "VB-Audio (Voicemeeter / Cable)", "audio", 1, "Virtual audio cable driver. Virtual audio drivers occasionally cause crashes.");
                K("razer rzpnk rzdev rzudd rzendpoint", "Razer", "peripheral", 0, "Razer device driver. Rarely a cause.");
                K("corsairvbus cvbus corsairgaming", "Corsair", "peripheral", 1, "Corsair device driver.");
                K("aswsp aswarpot aswsnx aswbidsdriver aswvmm aswstm aswrdr", "Avast / AVG antivirus", "security", 1, "Antivirus file / network filter. Third-party antivirus filters are a classic cause of 0x3B / 0x50 crashes.");
                K("klif kneps klflt klhk", "Kaspersky", "security", 1, "Antivirus file / network filter.");
                K("eamonm ehdrv epfw", "ESET", "security", 1, "Antivirus file / network filter.");
                K("mbam mwac farflt", "Malwarebytes", "security", 1, "Anti-malware filter driver.");
                K("bdselfpr gzflt trufos avc3 avckf", "Bitdefender", "security", 1, "Antivirus file / network filter.");
                K("csagent", "CrowdStrike Falcon", "security", 1, "Endpoint security sensor.");
                K("netlimiter nltdi nlnetfilter", "NetLimiter", "vpn", 1, vpn);
                K("speedfan", "SpeedFan", "hwaccess", 2, hw);
                K("hwrwdrv", "RWEverything", "hwaccess", 3, hw);
            }
        }

        // the made-up PC of --snap / test mode adds its fictional products here (the list above is real product knowledge)
        public static void AddKnown(string prefixes, string vendor, string cat, int risk, string about)
        {
            lock (known) { if (!known.Any(k => k.Vendor == vendor)) K(prefixes, vendor, cat, risk, about); }
        }

        static Known Lookup(string name, string image)
        {
            var a = (name ?? "").ToLowerInvariant(); var b = (image ?? "").ToLowerInvariant();
            Known best = null;
            foreach (var k in known)
                if ((a.StartsWith(k.Prefix) || b.StartsWith(k.Prefix)) && (best == null || k.Prefix.Length > best.Prefix.Length)) best = k;
            return best;
        }

        public static ModInfo Classify(string name, string image, IFileFacts facts)
        {
            var m = new ModInfo { Name = name, Image = image ?? name };
            if (IsInbox(m.Image) || IsInbox(name)) { m.Windows = true; m.Vendor = "Microsoft (part of Windows)"; return m; }
            var k = Lookup(name, m.Image);
            string company = null, signer = null; bool found = false;
            if (facts != null && LooksLikeFile(m.Image)) { try { found = facts.Find(m.Image, out company, out signer); } catch { found = false; } m.OnDisk = found; }
            if (k == null && found && IsMicrosoft(company) && (signer == null || IsMicrosoft(signer)))
            { m.Windows = true; m.Vendor = "Microsoft"; return m; }
            if (k != null) { m.Vendor = k.Vendor; m.Category = k.Category; m.Risk = k.Risk; m.About = k.About; }
            else
            {
                m.Vendor = !string.IsNullOrWhiteSpace(signer) ? signer.Trim() : !string.IsNullOrWhiteSpace(company) ? company.Trim() : "Unknown vendor";
                m.About = found ? "A third-party driver on this PC." : "A third-party driver that isn't on this PC any more (or Hallow Doctor couldn't find its file).";
            }
            return m;
        }
        static bool LooksLikeFile(string image) { return !string.IsNullOrEmpty(image) && Regex.IsMatch(image, @"\.(sys|dll|exe)$", RegexOptions.IgnoreCase); }
        public static bool IsMicrosoft(string s) { return s != null && s.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0 && s.IndexOf("Hardware Compatibility Publisher", StringComparison.OrdinalIgnoreCase) < 0; }
    }

    // ---- the real files: System32\drivers, System32, then the DriverStore (indexed once, in the background). Read only.
    public class RealFileFacts : IFileFacts, IDriverAge
    {
        readonly string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Dictionary<string, List<string>> store; readonly object gate = new object();
        readonly Dictionary<string, Tuple<bool, string, string>> cache = new Dictionary<string, Tuple<bool, string, string>>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, DriverAge> ages = new Dictionary<string, DriverAge>(StringComparer.OrdinalIgnoreCase);
        public RealFileFacts() { if (Paths.TestMode) throw new InvalidOperationException("the real driver files aren't read in test mode"); }
        static bool BadName(string image) { return string.IsNullOrEmpty(image) || image.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0; }
        // the file Windows uses: System32\drivers, System32, else the DriverStore (caller holds the lock)
        string PathOf(string image)
        {
            foreach (var d in new[] { Path.Combine(win, "System32", "drivers"), Path.Combine(win, "System32") }) { var p = Path.Combine(d, image); if (File.Exists(p)) return p; }
            Index(); List<string> l; return store.TryGetValue(image, out l) ? l[0] : null;
        }
        public bool Find(string image, out string company, out string signer)
        {
            company = signer = null;
            if (BadName(image)) return false;
            lock (gate)
            {
                Tuple<bool, string, string> c;
                if (!cache.TryGetValue(image, out c))
                {
                    string path = PathOf(image);
                    if (path == null) c = Tuple.Create(false, (string)null, (string)null);
                    else
                    {
                        string co = null, si = null;
                        try { co = FileVersionInfo.GetVersionInfo(path).CompanyName; } catch { }
                        try { var cert = X509Certificate.CreateFromSignedFile(path); var mm = Regex.Match(cert.Subject ?? "", @"(?:^|,\s*)O=(""[^""]+""|[^,]+)"); if (mm.Success) si = mm.Groups[1].Value.Trim('"'); } catch { }   // catalog-signed files have no embedded signature
                        c = Tuple.Create(true, co, si);
                    }
                    cache[image] = c;
                }
                company = c.Item2; signer = c.Item3; return c.Item1;
            }
        }
        string StoreRoot { get { return Path.Combine(win, "System32", "DriverStore", "FileRepository"); } }
        void Index()
        {
            if (store != null) return;
            store = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var d in Directory.GetDirectories(StoreRoot))
                    try { foreach (var f in Directory.EnumerateFiles(d, "*.sys", SearchOption.AllDirectories)) { var n = Path.GetFileName(f); List<string> l; if (!store.TryGetValue(n, out l)) store[n] = l = new List<string>(); l.Add(f); } } catch { }
            }
            catch { }
        }

        // v1.3: the driver's date / version. The DriverStore package whose copy matches the file in use (same file version) gives the
        // INF's DriverVer; without a package, the file's own version and date. Read only.
        public DriverAge Age(string image)
        {
            if (BadName(image)) return null;
            lock (gate)
            {
                DriverAge a;
                if (ages.TryGetValue(image, out a)) return a;
                a = null;
                try
                {
                    var path = PathOf(image);
                    if (path != null)
                    {
                        var ver = FileVer(path);
                        List<string> copies; store.TryGetValue(image, out copies);
                        var best = (copies ?? new List<string>()).Select(c => new { Copy = c, Inf = Inf(c) }).Where(x => x.Inf != null)
                            .OrderByDescending(x => ver != null && FileVer(x.Copy) == ver).ThenByDescending(x => x.Inf.Date).FirstOrDefault();
                        if (best != null) { a = best.Inf; if (a.Version == null) a.Version = ver; }
                        else a = new DriverAge { Date = File.GetLastWriteTime(path), Version = ver, From = "file" };
                    }
                }
                catch { a = null; }
                ages[image] = a; return a;
            }
        }
        static string FileVer(string path)
        {
            try { var v = FileVersionInfo.GetVersionInfo(path).FileVersion; if (string.IsNullOrWhiteSpace(v)) return null; return v.Trim().Split(' ')[0]; } catch { return null; }
        }
        // the package folder is the first folder under FileRepository; its *.inf holds DriverVer
        DriverAge Inf(string copy)
        {
            try
            {
                var root = StoreRoot.TrimEnd('\\') + "\\";
                if (!copy.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
                var rest = copy.Substring(root.Length); var k = rest.IndexOf('\\'); if (k <= 0) return null;
                var pkg = Path.Combine(StoreRoot, rest.Substring(0, k));
                foreach (var inf in Directory.GetFiles(pkg, "*.inf", SearchOption.TopDirectoryOnly))
                {
                    var a = DriverAges.FromInf(File.ReadAllText(inf)); if (a != null) return a;
                }
            }
            catch { }
            return null;
        }
    }

    // ---- tests / snaps: a made-up list of files that "exist"
    public class FakeFileFacts : IFileFacts, IDriverAge
    {
        public readonly Dictionary<string, string[]> Files = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);   // image -> { company, signer }
        public readonly Dictionary<string, DriverAge> Ages = new Dictionary<string, DriverAge>(StringComparer.OrdinalIgnoreCase);    // v1.3: image -> made-up date / version
        public FakeFileFacts Add(string image, string company, string signer) { Files[image] = new[] { company, signer }; return this; }
        public FakeFileFacts Dated(string image, DateTime date, string version) { Ages[image] = new DriverAge { Date = date, Version = version, From = "driver package" }; return this; }
        public DriverAge Age(string image) { DriverAge a; return Ages.TryGetValue(image, out a) ? a : null; }
        public bool Find(string image, out string company, out string signer)
        {
            string[] v; company = signer = null;
            if (!Files.TryGetValue(image, out v)) return false;
            company = v[0]; signer = v[1]; return true;
        }
    }
}
