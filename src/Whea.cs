// Hallow Doctor 1.3 - WHEA details: the hardware error record inside a WHEA-Logger event (its "RawData", a UEFI CPER record:
// "CPER" header, section descriptors, sections), decoded into plain words:
//   processor   which core (local APIC id) and the kind of error (cache / TLB / bus / internal), from the processor sections
//   memory      node / card / module / bank / device and the kind (single-bit ECC, multi-bit ECC ...), from the memory section
//   PCIe        which device (bus / device / function, vendor, kind: graphics card, NVMe drive ...) and the port type
// plus corrected vs fatal from the record's severity. Events without a record fall back to their named fields (ApicId, MCABank,
// Bus / Device / Function, VendorID). Only bytes from the event log are read; nothing on the PC is touched.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowDoctor
{
    public static class WheaDecode
    {
        public static readonly Guid ProcessorGeneric = new Guid("9876CCAD-47B4-4BDB-B65E-16F193C4F3DB");
        public static readonly Guid ProcessorX86 = new Guid("DC3EA0B0-A144-4797-B95B-53FA242B6E1D");
        public static readonly Guid Memory = new Guid("A5BC1114-6F64-4EDE-B863-3E83ED7C83B1");
        public static readonly Guid Memory2 = new Guid("61EC04FC-48E6-D813-25C9-8DAA44750B12");
        public static readonly Guid Pcie = new Guid("D995E954-BBC1-430F-AD91-B44DCB3C6F35");
        public static readonly Guid PciBus = new Guid("C5753963-3B84-4095-BF78-EDDAD3F9C9DD");
        public static readonly Guid PciDevice = new Guid("EB5E4685-CA66-4769-B6A2-26068B001326");
        static readonly Guid CacheCheck = new Guid("A55701F5-E3EF-43DE-AC72-249B573FAD2C"), TlbCheck = new Guid("FC06B535-5E1F-4562-9F25-0A3B9ADB63C3"),
            BusCheck = new Guid("1CF3F8B3-C5B1-49A2-AA59-5EEF92FFA63C"), MsCheck = new Guid("48AB7F57-DC34-4F6C-A7D3-B0B5B0A74314");

        public class Record { public int Severity = -1; public List<Sec> Sections = new List<Sec>(); }
        public class Sec { public Guid Type; public int Severity; public byte[] Data; }

        public static byte[] Hex(string s)
        {
            s = (s ?? "").Trim(); if (s.Length < 8 || s.Length % 2 != 0) return null;
            var b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++) { int v; if (!int.TryParse(s.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return null; b[i] = (byte)v; }
            return b;
        }
        static uint U32(byte[] b, int o) { return o + 4 <= b.Length ? BitConverter.ToUInt32(b, o) : 0; }
        static ulong U64(byte[] b, int o) { return o + 8 <= b.Length ? BitConverter.ToUInt64(b, o) : 0; }
        static int U16(byte[] b, int o) { return o + 2 <= b.Length ? BitConverter.ToUInt16(b, o) : 0; }

        // header (128 bytes) + section descriptors (72 bytes each); each section checked to lie inside the record
        public static Record Parse(byte[] b)
        {
            if (b == null || b.Length < 128 || b[0] != 'C' || b[1] != 'P' || b[2] != 'E' || b[3] != 'R' || U32(b, 6) != 0xFFFFFFFF) return null;
            var r = new Record { Severity = (int)U32(b, 12) };
            int count = U16(b, 10); if (count > 16) count = 16;
            for (int i = 0; i < count; i++)
            {
                int d = 128 + i * 72; if (d + 72 > b.Length) break;
                uint off = U32(b, d), len = U32(b, d + 4);
                if (off < 128 || len == 0 || off + len > b.Length) continue;
                var g = new byte[16]; Array.Copy(b, d + 16, g, 0, 16);
                var data = new byte[len]; Array.Copy(b, off, data, 0, len);
                r.Sections.Add(new Sec { Type = new Guid(g), Severity = (int)U32(b, d + 48), Data = data });
            }
            return r;
        }

        public static string SeverityWords(int s) { return s == 1 ? "fatal" : s == 0 ? "uncorrected" : s == 2 ? "corrected" : s == 3 ? "information only" : null; }

        // the event -> part / where / kind (and corrected vs fatal from the record itself)
        public static void Apply(LogEvent e, WheaEvent w)
        {
            var rec = Parse(Hex(e.Get("RawData")) ?? Hex(e.Binary));
            if (rec != null)
            {
                if (rec.Severity >= 0 && rec.Severity <= 2) { w.Fatal = rec.Severity != 2; w.Severity = SeverityWords(rec.Severity); }
                foreach (var s in rec.Sections) if (Decode(s, w)) { w.Decoded = true; break; }
            }
            if (!w.Decoded) Named(e, w);
        }

        static bool Decode(Sec s, WheaEvent w)
        {
            var b = s.Data;
            if (s.Type == ProcessorGeneric && b.Length >= 160)
            {
                ulong valid = U64(b, 0); w.Part = "processor";
                w.Where = (valid & (1 << 8)) != 0 ? "Processor core (APIC id " + U64(b, 152) + ")" : "Processor";
                if ((valid & (1 << 2)) != 0)
                {
                    int t = b[10], lvl = b[13];
                    w.Kind = t == 1 ? "cache error" + ((valid & (1 << 5)) != 0 && lvl > 0 ? " (level " + lvl + ")" : "") : t == 2 ? "TLB error (address translation)" : t == 4 ? "bus / interconnect error" : t == 8 ? "internal error (micro-architecture)" : null;
                }
                return true;
            }
            if (s.Type == ProcessorX86 && b.Length >= 16)
            {
                ulong valid = U64(b, 0); w.Part = "processor";
                w.Where = (valid & 1) != 0 ? "Processor core (APIC id " + U64(b, 8) + ")" : "Processor";
                int n = (int)((valid >> 2) & 0x3F);
                if (n > 0 && b.Length >= 64 + 16)
                {
                    var g = new byte[16]; Array.Copy(b, 64, g, 0, 16); var t = new Guid(g);
                    w.Kind = t == CacheCheck ? "cache error" : t == TlbCheck ? "TLB error (address translation)" : t == BusCheck ? "bus / interconnect error" : t == MsCheck ? "internal error (micro-architecture)" : null;
                }
                return true;
            }
            if ((s.Type == Memory || s.Type == Memory2) && b.Length >= 73)
            {
                ulong valid = U64(b, 0); w.Part = "memory";
                var at = new List<string>();
                if ((valid & (1 << 3)) != 0 && U16(b, 32) > 0) at.Add("node " + U16(b, 32));
                if ((valid & (1 << 4)) != 0) at.Add("card " + U16(b, 34));
                if ((valid & (1 << 5)) != 0) at.Add("module " + U16(b, 36));
                if ((valid & (1 << 6)) != 0) at.Add("bank " + U16(b, 38));
                if ((valid & (1 << 7)) != 0) at.Add("device " + U16(b, 40));
                w.Where = at.Count > 0 ? "Memory (" + string.Join(", ", at) + ")" : "Memory";
                if ((valid & (1 << 14)) != 0) w.Kind = MemoryKind(b[72]);
                return true;
            }
            if (s.Type == Pcie && b.Length >= 40)
            {
                ulong valid = U64(b, 0); w.Part = "pcie";
                string port = (valid & 1) != 0 ? PortType((int)U32(b, 8)) : null;
                if ((valid & (1 << 3)) != 0)
                {
                    int ven = U16(b, 24), dev = U16(b, 26), cls = b[30], sub = b[29], fn = b[31], dv = b[32], bus = b[35];
                    var what = port == null || port.StartsWith("device") ? DeviceKind(cls, sub) : port;
                    w.Where = "PCI Express " + what + " (" + Vendor(ven) + ", " + ven.ToString("X4") + ":" + dev.ToString("X4") + ") at bus " + bus + ", device " + dv + ", function " + fn;
                }
                else w.Where = "PCI Express " + (port ?? "device");
                return true;
            }
            if ((s.Type == PciBus || s.Type == PciDevice) && b.Length >= 8) { w.Part = "pci"; w.Where = "PCI device or bus"; return true; }
            return false;
        }

        // events without a record (or one Hallow Doctor can't read): the named fields Windows also writes
        static void Named(LogEvent e, WheaEvent w)
        {
            var apic = e.Get("ApicId") ?? e.Get("APICId"); var bank = e.Get("MCABank");
            if (apic != null) { w.Part = "processor"; w.Where = "Processor core (APIC id " + Num(apic) + ")"; if (bank != null) w.Kind = "machine-check bank " + Num(bank); w.Decoded = true; return; }
            var bus = e.Get("Bus"); var ven = e.Get("VendorID") ?? e.Get("VendorId");
            if (bus != null && ven != null)
            {
                int v; var vn = int.TryParse(Num(ven), out v) ? Vendor(v) : ven;
                w.Part = "pcie"; w.Where = "PCI Express device (" + vn + ") at bus " + Num(bus) + ", device " + Num(e.Get("Device") ?? "?") + ", function " + Num(e.Get("Function") ?? "?"); w.Decoded = true;
            }
        }
        static string Num(string s)
        {
            s = (s ?? "").Trim(); long v;
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && long.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return v.ToString(CultureInfo.InvariantCulture);
            return s;
        }

        public static string MemoryKind(int t)
        {
            switch (t)
            {
                case 2: return "single-bit ECC error"; case 3: return "multi-bit ECC error"; case 4: return "single-symbol ChipKill error"; case 5: return "multi-symbol ChipKill error";
                case 6: return "master abort"; case 7: return "target abort"; case 8: return "parity error"; case 9: return "watchdog timeout"; case 10: return "invalid address";
                case 11: return "mirror broken"; case 12: return "memory sparing"; case 13: return "scrub found a corrected error"; case 14: return "scrub found an uncorrected error"; case 15: return "memory mapped out";
                default: return null;
            }
        }
        static string PortType(int t)
        {
            switch (t)
            {
                case 0: return "device"; case 1: return "device (legacy)"; case 4: return "root port"; case 5: return "switch (upstream port)"; case 6: return "switch (downstream port)";
                case 7: return "PCIe-to-PCI bridge"; case 8: return "PCI-to-PCIe bridge"; case 9: return "built-in device"; case 10: return "root complex event collector"; default: return null;
            }
        }
        static string DeviceKind(int cls, int sub)
        {
            if (cls == 0x03) return "graphics card"; if (cls == 0x01 && sub == 0x08) return "NVMe drive"; if (cls == 0x01) return "storage controller"; if (cls == 0x02) return "network adapter";
            if (cls == 0x04) return "audio / video device"; if (cls == 0x06) return "bridge"; if (cls == 0x0C) return "USB / serial controller"; return "device";
        }
        static readonly Dictionary<int, string> Vendors = new Dictionary<int, string> {
            { 0x10DE, "NVIDIA" }, { 0x1002, "AMD" }, { 0x1022, "AMD" }, { 0x8086, "Intel" }, { 0x10EC, "Realtek" }, { 0x144D, "Samsung" }, { 0x15B7, "SanDisk / WD" }, { 0x1987, "Phison" },
            { 0x1CC1, "ADATA" }, { 0x126F, "Silicon Motion" }, { 0x1B21, "ASMedia" }, { 0x14E4, "Broadcom" }, { 0x168C, "Qualcomm Atheros" }, { 0x17CB, "Qualcomm" }, { 0x1179, "Kioxia / Toshiba" },
            { 0x1E0F, "Kioxia" }, { 0x2646, "Kingston" }, { 0x1C5C, "SK hynix" }, { 0x1344, "Micron" }, { 0x1D97, "Maxio" }, { 0x1E4B, "Maxio" }, { 0x14C3, "MediaTek" }, { 0x1912, "Renesas" } };
        public static string Vendor(int id) { string v; return Vendors.TryGetValue(id, out v) ? v : "vendor " + id.ToString("X4"); }

        // ---------------------------------------------------------------- the pattern across events, in plain words
        public static List<string> Summary(List<WheaEvent> all)
        {
            var l = new List<string>(); if (all == null || all.Count == 0) return l;
            var cpu = all.Where(w => w.Part == "processor" && w.Where != null && w.Where.Contains("APIC id")).GroupBy(w => w.Where).OrderByDescending(g => g.Count()).ToList();
            if (cpu.Count == 1 && cpu[0].Count() >= 2)
                l.Add("All the processor errors came from one core (" + cpu[0].Key.Replace("Processor core (", "").TrimEnd(')') + "). One core that misbehaves usually means a setting that's too tight for it: an undervolt / Curve Optimizer value, PBO or a CPU overclock. Undo those first.");
            else if (cpu.Count > 1)
                l.Add("Processor errors came from " + cpu.Count + " different cores - more like a whole-CPU setting (overclock, undervolt, voltage, heat) than one weak core.");
            var pci = all.Where(w => w.Part == "pcie" && w.Where != null).GroupBy(w => w.Where).OrderByDescending(g => g.Count()).FirstOrDefault();
            if (pci != null)
                l.Add(pci.Key.Replace("PCI Express ", "A PCI Express ") + " reported " + Fmt.Count(pci.Count(), "error") + ". Reseat that card or drive, and if it keeps happening set the slot's link speed one step lower in the BIOS (for example Gen 4 instead of Gen 5).");
            var mem = all.Where(w => w.Part == "memory").GroupBy(w => w.Where).OrderByDescending(g => g.Count()).FirstOrDefault();
            if (mem != null)
                l.Add(mem.Key + " reported " + Fmt.Count(mem.Count(), "error") + " - test the RAM, and if it repeats, try that stick alone or swap it.");
            return l;
        }
    }

    // ---- made-up error records for tests and --snap (the real ones come from the event log)
    public static class WheaRecord
    {
        static byte[] Wrap(Guid type, int severity, byte[] section)
        {
            var b = new byte[128 + 72 + section.Length];
            b[0] = (byte)'C'; b[1] = (byte)'P'; b[2] = (byte)'E'; b[3] = (byte)'R'; BitConverter.GetBytes((ushort)0x0210).CopyTo(b, 4); BitConverter.GetBytes(0xFFFFFFFF).CopyTo(b, 6);
            BitConverter.GetBytes((ushort)1).CopyTo(b, 10); BitConverter.GetBytes((uint)severity).CopyTo(b, 12); BitConverter.GetBytes((uint)b.Length).CopyTo(b, 20);
            BitConverter.GetBytes((uint)200).CopyTo(b, 128); BitConverter.GetBytes((uint)section.Length).CopyTo(b, 132); type.ToByteArray().CopyTo(b, 128 + 16); BitConverter.GetBytes((uint)severity).CopyTo(b, 128 + 48);
            section.CopyTo(b, 200);
            return b;
        }
        public static byte[] Processor(int severity, ulong apicId, int errorType, int level)
        {
            var s = new byte[192]; BitConverter.GetBytes((ulong)((1 << 2) | (1 << 5) | (1 << 8))).CopyTo(s, 0); s[10] = (byte)errorType; s[13] = (byte)level; BitConverter.GetBytes(apicId).CopyTo(s, 152);
            return Wrap(WheaDecode.ProcessorGeneric, severity, s);
        }
        public static byte[] Memory(int severity, int module, int bank, int errorType)
        {
            var s = new byte[80]; BitConverter.GetBytes((ulong)((1 << 5) | (1 << 6) | (1 << 14))).CopyTo(s, 0); BitConverter.GetBytes((ushort)module).CopyTo(s, 36); BitConverter.GetBytes((ushort)bank).CopyTo(s, 38); s[72] = (byte)errorType;
            return Wrap(WheaDecode.Memory, severity, s);
        }
        public static byte[] PcieDevice(int severity, int vendor, int device, int baseClass, int subClass, int bus, int dev, int fn, int portType)
        {
            var s = new byte[208]; BitConverter.GetBytes((ulong)(1 | (1 << 3))).CopyTo(s, 0); BitConverter.GetBytes((uint)portType).CopyTo(s, 8);
            BitConverter.GetBytes((ushort)vendor).CopyTo(s, 24); BitConverter.GetBytes((ushort)device).CopyTo(s, 26); s[29] = (byte)subClass; s[30] = (byte)baseClass; s[31] = (byte)fn; s[32] = (byte)dev; s[35] = (byte)bus;
            return Wrap(WheaDecode.Pcie, severity, s);
        }
        public static string ToHex(byte[] b) { return BitConverter.ToString(b).Replace("-", ""); }
    }
}
