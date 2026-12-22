// Hallow Doctor - PC health, read only:
//   BIOS version / date (Win32_BIOS, Win32_BaseBoard)
//   RAM: configured vs rated speed (Win32_PhysicalMemory; the rated speed is read from the part number - an EXPO/XMP hint)
//   Disks: MSFT_PhysicalDisk health (anyone can read), MSFT_StorageReliabilityCounter (Windows only lets administrators read it),
//          and for NVMe drives the drive's own health log (temperature, wear, spare, media errors) through IOCTL_STORAGE_QUERY_PROPERTY,
//          which works without admin
//   Reliability Monitor's stability index (Win32_ReliabilityStabilityMetrics, 1-10) - since 1.5 its whole history (Reliability.cs)
// Every parser takes plain dictionaries / bytes, so the tests feed them made-up values.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace HallowDoctor
{
    public class BiosInfo { public string Version, Vendor, Board; public DateTime? Date; }
    public class RamInfo
    {
        public int Sticks; public long TotalBytes; public int ConfiguredMTs, SpeedMTs, RatedMTs; public string PartNumber, Type, Maker;
        public bool ProfileOff { get { return RatedMTs > 0 && ConfiguredMTs > 0 && RatedMTs - ConfiguredMTs >= 200; } }
        public bool ProfileOn { get { return RatedMTs > 0 && ConfiguredMTs >= RatedMTs - 100 && ConfiguredMTs > (Type == "DDR4" ? 3200 : 5600); } }
    }
    public class DiskInfo
    {
        public string Id, Model, Bus, Media, Health, Operational; public long Size;
        public int? TempC, WearPct, SparePct, CriticalWarning; public long? PowerOnHours, MediaErrors, UnsafeShutdowns, ReadErrors, WriteErrors;
        public bool CountersNeedAdmin; public string Source;
        public bool Warning { get { return (Health != null && Health != "Healthy" && Health != "Unknown") || (WearPct.HasValue && WearPct >= 90) || (SparePct.HasValue && SparePct < 10) || (MediaErrors.HasValue && MediaErrors > 0) || (CriticalWarning.HasValue && CriticalWarning > 0) || (TempC.HasValue && TempC >= 70); } }
    }
    public class HealthReport
    {
        public BiosInfo Bios; public RamInfo Ram; public List<DiskInfo> Disks = new List<DiskInfo>();
        public double? Stability; public DateTime? StabilityTime; public bool IsAdmin; public List<string> Problems = new List<string>();
        public bool StabilityRead; public List<StabilityPoint> StabilityHistory = new List<StabilityPoint>();   // 1.5: every value Windows kept, oldest first
        public bool BiosOld { get { return Bios != null && Bios.Date.HasValue && Bios.Date < Fmt.Now.AddMonths(-12); } }
        public int Warnings { get { return Disks.Count(d => d.Warning) + (BiosOld ? 1 : 0); } }
    }

    public interface IHealthSource
    {
        List<Dictionary<string, object>> Wmi(string ns, string query);   // null = not allowed / failed
        byte[] NvmeHealthLog(string diskNumber);                          // 512-byte NVMe SMART / health log, or null
        bool IsAdmin { get; }
        bool IsFake { get; }
    }

    public static class HealthParse
    {
        static string S(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : null; }
        static long L(Dictionary<string, object> d, string k) { long x; return long.TryParse(S(d, k), NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ? x : 0; }
        static long? LN(Dictionary<string, object> d, string k) { long x; return long.TryParse(S(d, k), NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ? x : (long?)null; }

        // CIM datetime "20260917000000.000000+000" (or a .NET date string from tests)
        public static DateTime? CimDate(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            DateTime t;
            if (s.Length >= 14 && Regex.IsMatch(s, @"^\d{14}") && DateTime.TryParseExact(s.Substring(0, 14), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t;
            if (s.Length >= 8 && Regex.IsMatch(s, @"^\d{8}$") && DateTime.TryParseExact(s, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t;
            return null;
        }

        public static BiosInfo Bios(List<Dictionary<string, object>> bios, List<Dictionary<string, object>> board)
        {
            var b = bios != null ? bios.FirstOrDefault() : null; if (b == null) return null;
            var bd = board != null ? board.FirstOrDefault() : null;
            var date = CimDate(S(b, "ReleaseDate"));
            return new BiosInfo { Version = S(b, "SMBIOSBIOSVersion") ?? S(b, "Version"), Vendor = S(b, "Manufacturer"), Date = date.HasValue ? date.Value.Date : (DateTime?)null,
                Board = bd == null ? null : ((S(bd, "Manufacturer") ?? "") + " " + (S(bd, "Product") ?? "")).Trim() };
        }

        // rated speed from common part numbers (G.Skill F5-6000J..., Corsair CMK32GX5M2B6000C36, Kingston KF560C36..., Crucial CP16G60C36...,
        // TeamGroup ...6000HC38..., ADATA AX5U6000C30...). 0 = can't tell.
        public static int RatedFromPart(string part)
        {
            var p = (part ?? "").Trim().ToUpperInvariant(); if (p.Length == 0) return 0;
            var pats = new[] { new[] { @"^F[345]-(\d{4})", "1" }, new[] { @"M\d[A-Z](\d{4})C\d", "1" }, new[] { @"(\d{4})HC\d", "1" }, new[] { @"^AX[45]U(\d{4})C", "1" },
                new[] { @"^KF[345](\d{2})C\d", "100" }, new[] { @"^KVR(\d{2})", "100" }, new[] { @"\dG(\d{2})C\d{2}", "100" }, new[] { @"-(\d{4})-?C?\d{2}", "1" } };
            foreach (var x in pats)
            {
                var m = Regex.Match(p, x[0]); if (!m.Success) continue;
                var v = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * int.Parse(x[1], CultureInfo.InvariantCulture);
                if (v >= 1600 && v <= 10000) return v;
            }
            return 0;
        }
        public static RamInfo Ram(List<Dictionary<string, object>> sticks)
        {
            if (sticks == null || sticks.Count == 0) return null;
            var r = new RamInfo { Sticks = sticks.Count, TotalBytes = sticks.Sum(s => L(s, "Capacity")) };
            r.ConfiguredMTs = (int)sticks.Select(s => L(s, "ConfiguredClockSpeed")).Where(x => x > 0).DefaultIfEmpty(0).Min();
            r.SpeedMTs = (int)sticks.Select(s => L(s, "Speed")).Where(x => x > 0).DefaultIfEmpty(0).Min();
            r.PartNumber = sticks.Select(s => S(s, "PartNumber")).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            r.Maker = sticks.Select(s => S(s, "Manufacturer")).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            r.RatedMTs = sticks.Select(s => RatedFromPart(S(s, "PartNumber"))).DefaultIfEmpty(0).Min();
            var t = sticks.Select(s => L(s, "SMBIOSMemoryType")).FirstOrDefault();
            r.Type = t == 34 ? "DDR5" : t == 26 ? "DDR4" : t == 24 ? "DDR3" : t == 35 ? "LPDDR5" : null;
            return r;
        }
        public static string RamWords(RamInfo r)
        {
            if (r == null) return "Couldn't read the memory sticks.";
            var s = Fmt.Count(r.Sticks, "stick") + ", " + Math.Round(r.TotalBytes / 1073741824.0) + " GB" + (r.Type != null ? " " + r.Type : "") + ", running at " + (r.ConfiguredMTs > 0 ? r.ConfiguredMTs + " MT/s" : "an unknown speed");
            if (r.RatedMTs > 0) s += " (rated " + r.RatedMTs + " MT/s)";
            return s + ".";
        }
        public static string ProfileHint(RamInfo r)
        {
            if (r == null || r.RatedMTs == 0) return "Hallow Doctor can't tell the sticks' rated speed from their part number.";
            if (r.ProfileOff) return "EXPO / XMP looks OFF: the sticks run at the safe default speed, not their rated " + r.RatedMTs + " MT/s. That's the right setting while you test whether crashes are RAM-related. If the crashes stop, turn it back on later; if they come back, leave it off or try a slightly lower speed.";
            if (r.ProfileOn) return "EXPO / XMP looks ON (" + r.ConfiguredMTs + " MT/s) - an overclock profile. It's usually fine, but if crashes look like memory corruption, run a week with it off (in the BIOS) as a test.";
            return "The memory runs at about its rated speed.";
        }

        static readonly Dictionary<int, string> Bus = new Dictionary<int, string> { { 1, "SCSI" }, { 3, "ATA" }, { 7, "USB" }, { 8, "RAID" }, { 10, "SAS" }, { 11, "SATA" }, { 12, "SD" }, { 13, "MMC" }, { 15, "File-backed" }, { 16, "Storage Spaces" }, { 17, "NVMe" } };
        public static List<DiskInfo> Disks(List<Dictionary<string, object>> phys, List<Dictionary<string, object>> counters, Func<string, byte[]> nvme)
        {
            var list = new List<DiskInfo>();
            if (phys == null) return list;
            foreach (var p in phys)
            {
                var d = new DiskInfo { Id = S(p, "DeviceId") ?? "?", Model = S(p, "FriendlyName") ?? S(p, "Model") ?? "Disk", Size = L(p, "Size") };
                string b; d.Bus = Bus.TryGetValue((int)L(p, "BusType"), out b) ? b : "Other";
                var mt = L(p, "MediaType"); d.Media = mt == 3 ? "HDD" : mt == 4 ? "SSD" : mt == 5 ? "SCM" : (d.Bus == "NVMe" ? "SSD" : null);
                var h = LN(p, "HealthStatus"); d.Health = h == 0 ? "Healthy" : h == 1 ? "Warning" : h == 2 ? "Unhealthy" : "Unknown";
                var op = S(p, "OperationalStatus"); d.Operational = op == null ? null : op.Contains("2") ? "OK" : op;
                d.Source = "Windows storage health";
                if (counters == null) d.CountersNeedAdmin = true;
                else
                {
                    var c = counters.FirstOrDefault(x => S(x, "DeviceId") == d.Id);
                    if (c != null)
                    {
                        var t = LN(c, "Temperature"); if (t > 0) d.TempC = (int)t;
                        var w = LN(c, "Wear"); if (w.HasValue && w >= 0 && w <= 100 && (d.Media == "SSD" || w > 0)) d.WearPct = (int)w;
                        d.PowerOnHours = LN(c, "PowerOnHours"); d.ReadErrors = LN(c, "ReadErrorsUncorrected"); d.WriteErrors = LN(c, "WriteErrorsUncorrected");
                        d.Source = "Windows reliability counters";
                    }
                }
                if (d.Bus == "NVMe" && nvme != null)
                {
                    var log = nvme(d.Id);
                    if (log != null && Nvme(log, d)) d.Source = "the drive's own NVMe health log";
                }
                list.Add(d);
            }
            return list;
        }
        // NVMe SMART / Health Information log (log page 02h, 512 bytes)
        public static bool Nvme(byte[] log, DiskInfo d)
        {
            if (log == null || log.Length < 512) return false;
            int tempK = log[1] | (log[2] << 8);
            if (tempK == 0 && log[3] == 0 && log[5] == 0) return false;   // all zeros = no data
            d.CriticalWarning = log[0];
            if (tempK > 200 && tempK < 400) d.TempC = tempK - 273;
            d.SparePct = log[3]; d.WearPct = Math.Min(255, (int)log[5]);
            d.PowerOnHours = (long)BitConverter.ToUInt64(log, 128);
            d.UnsafeShutdowns = (long)BitConverter.ToUInt64(log, 144);
            d.MediaErrors = (long)BitConverter.ToUInt64(log, 160);
            return true;
        }
        public static string DiskWords(DiskInfo d)
        {
            var parts = new List<string>();
            parts.Add(d.Health == "Healthy" ? "Windows says healthy" : d.Health == "Unknown" ? "health unknown" : "Windows says: " + d.Health.ToLowerInvariant());
            if (d.TempC.HasValue) parts.Add(d.TempC + " \u00B0C");
            if (d.WearPct.HasValue) parts.Add(d.WearPct + "% of its rated life used");
            if (d.SparePct.HasValue && d.SparePct < 100) parts.Add(d.SparePct + "% spare left");
            if (d.MediaErrors.HasValue) parts.Add(d.MediaErrors == 0 ? "no media errors" : Fmt.Count((int)Math.Min(int.MaxValue, d.MediaErrors.Value), "media error"));
            if (d.ReadErrors.HasValue && d.ReadErrors > 0) parts.Add(d.ReadErrors + " uncorrected read errors");
            if (d.PowerOnHours.HasValue) parts.Add(d.PowerOnHours.Value.ToString("N0", CultureInfo.InvariantCulture) + " hours powered on");
            return string.Join(" \u00B7 ", parts);
        }

        public static void Stability(List<Dictionary<string, object>> rows, HealthReport h)
        {
            h.StabilityRead = rows != null;   // 1.5: null = the query failed; no rows = the Reliability Analysis task has no data
            if (rows == null || rows.Count == 0) return;
            h.StabilityHistory = StabilityHistory.Parse(rows.Select(r => new KeyValuePair<DateTime?, string>(CimDate(S(r, "TimeGenerated")), S(r, "SystemStabilityIndex"))));
            var best = rows.Select(r => new { T = CimDate(S(r, "TimeGenerated")), V = S(r, "SystemStabilityIndex") }).Where(x => x.T.HasValue && x.V != null).OrderByDescending(x => x.T).FirstOrDefault();
            double v; if (best != null && double.TryParse(best.V, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { h.Stability = Math.Round(v, 1); h.StabilityTime = best.T; }
        }

        public static HealthReport Read(IHealthSource src)
        {
            var h = new HealthReport { IsAdmin = src.IsAdmin };
            try { h.Bios = Bios(src.Wmi(@"root\cimv2", "SELECT SMBIOSBIOSVersion, Version, ReleaseDate, Manufacturer FROM Win32_BIOS"), src.Wmi(@"root\cimv2", "SELECT Manufacturer, Product FROM Win32_BaseBoard")); } catch (Exception e) { h.Problems.Add("BIOS: " + Crash.NoPaths(e.Message)); }
            try { h.Ram = Ram(src.Wmi(@"root\cimv2", "SELECT Capacity, Speed, ConfiguredClockSpeed, PartNumber, Manufacturer, SMBIOSMemoryType FROM Win32_PhysicalMemory")); } catch (Exception e) { h.Problems.Add("RAM: " + Crash.NoPaths(e.Message)); }
            try
            {
                var phys = src.Wmi(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus, OperationalStatus, Size FROM MSFT_PhysicalDisk");
                var counters = src.Wmi(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, Temperature, Wear, PowerOnHours, ReadErrorsUncorrected, WriteErrorsUncorrected FROM MSFT_StorageReliabilityCounter");
                h.Disks = Disks(phys, counters, src.NvmeHealthLog);
            }
            catch (Exception e) { h.Problems.Add("Disks: " + Crash.NoPaths(e.Message)); }
            try { Stability(src.Wmi(@"root\cimv2", "SELECT SystemStabilityIndex, TimeGenerated FROM Win32_ReliabilityStabilityMetrics"), h); } catch { }
            return h;
        }
    }

    // ---- the real PC (read only). Never in test mode.
    public class RealHealth : IHealthSource
    {
        public RealHealth() { if (Paths.TestMode) throw new InvalidOperationException("the real PC's health isn't read in test mode"); }
        public bool IsFake { get { return false; } }
        public bool IsAdmin { get { try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { return false; } } }
        public List<Dictionary<string, object>> Wmi(string ns, string query)
        {
            try
            {
                var list = new List<Dictionary<string, object>>();
                using (var s = new ManagementObjectSearcher(new ManagementScope(ns), new ObjectQuery(query), new EnumerationOptions { Timeout = TimeSpan.FromSeconds(30), ReturnImmediately = true, Rewindable = false }))
                using (var res = s.Get())
                    foreach (ManagementBaseObject o in res)
                        using (o)
                        {
                            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                            foreach (var p in o.Properties) { var v = p.Value; if (v is Array) v = string.Join(",", ((Array)v).Cast<object>().Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))); d[p.Name] = v; }
                            list.Add(d);
                        }
                return list;
            }
            catch { return null; }   // e.g. MSFT_StorageReliabilityCounter without admin: "access denied"
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inb, int inl, byte[] outb, int outl, out int ret, IntPtr ov);
        // IOCTL_STORAGE_QUERY_PROPERTY, StorageDeviceProtocolSpecificProperty, NVMe log page 2. The disk is opened with NO read or write
        // access (just to ask it a question), which is why this works without admin. Nothing is written.
        public byte[] NvmeHealthLog(string diskNumber)
        {
            int n; if (!int.TryParse(diskNumber, out n) || n < 0 || n > 64) return null;
            try
            {
                using (var h = CreateFile(@"\\.\PhysicalDrive" + n, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return null;
                    var inb = new byte[8 + 40 + 512]; var outb = new byte[inb.Length];
                    BitConverter.GetBytes(50).CopyTo(inb, 0);       // PropertyId = StorageDeviceProtocolSpecificProperty
                    BitConverter.GetBytes(0).CopyTo(inb, 4);        // QueryType = PropertyStandardQuery
                    BitConverter.GetBytes(3).CopyTo(inb, 8);        // ProtocolType = NVMe
                    BitConverter.GetBytes(2).CopyTo(inb, 12);       // DataType = log page
                    BitConverter.GetBytes(2).CopyTo(inb, 16);       // log page 2: SMART / health information
                    BitConverter.GetBytes(40).CopyTo(inb, 24);      // ProtocolDataOffset (from the start of STORAGE_PROTOCOL_SPECIFIC_DATA)
                    BitConverter.GetBytes(512).CopyTo(inb, 28);     // ProtocolDataLength
                    int ret; if (!DeviceIoControl(h, 0x2D1400, inb, inb.Length, outb, outb.Length, out ret, IntPtr.Zero)) return null;
                    var log = new byte[512]; Array.Copy(outb, 48, log, 0, 512); return log;
                }
            }
            catch { return null; }
        }
    }

    // ---- tests / snaps
    public class FakeHealth : IHealthSource
    {
        public readonly Dictionary<string, List<Dictionary<string, object>>> Classes = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, byte[]> Nvme = new Dictionary<string, byte[]>();
        public bool Admin;
        public bool IsFake { get { return true; } }
        public bool IsAdmin { get { return Admin; } }
        public List<Dictionary<string, object>> Wmi(string ns, string query)
        {
            var m = Regex.Match(query, @"FROM\s+(\w+)", RegexOptions.IgnoreCase); List<Dictionary<string, object>> v;
            return m.Success && Classes.TryGetValue(m.Groups[1].Value, out v) ? v : null;
        }
        public byte[] NvmeHealthLog(string disk) { byte[] b; return Nvme.TryGetValue(disk, out b) ? b : null; }
        public FakeHealth Add(string cls, params Dictionary<string, object>[] rows) { Classes[cls] = rows.ToList(); return this; }
        public static Dictionary<string, object> Row(params object[] kv) { var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }
        public static byte[] NvmeLog(int tempC, int spare, int usedPct, long hours, long unsafeShutdowns, long mediaErrors)
        {
            var b = new byte[512]; int k = tempC + 273; b[1] = (byte)(k & 0xFF); b[2] = (byte)(k >> 8); b[3] = (byte)spare; b[5] = (byte)usedPct;
            BitConverter.GetBytes((ulong)hours).CopyTo(b, 128); BitConverter.GetBytes((ulong)unsafeShutdowns).CopyTo(b, 144); BitConverter.GetBytes((ulong)mediaErrors).CopyTo(b, 160);
            return b;
        }
    }
}
