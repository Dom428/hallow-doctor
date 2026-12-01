// Hallow Doctor 1.3 - SATA SMART: reallocated, pending and uncorrectable sectors of SATA drives. Windows only lets administrators
// read them (WMI root\wmi MSStorageDriver_FailurePredictData / ...Status), so this is the elevated helper's SECOND task,
// "read-sata-smart", started only when you click "Read SATA SMART" on the Health page (one admin prompt). The helper reads, never
// writes: no SMART command is sent to a drive, nothing is changed. The app keeps the result in %LOCALAPPDATA%\HallowDoctor\smart.json
// (model names and counters only). Test mode: the helper reads made-up drives from <test folder>\fake-smart.json instead.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HallowDoctor
{
    // what the helper hands back: WMI's instance name and the 512-byte SMART attribute table as hex
    public class SmartRaw { public string Instance, Data; public bool PredictFailure; }

    public class SmartDisk
    {
        public string Model; public bool PredictFailure; public long? Reallocated, Pending, Uncorrectable, ReportedUncorrectable, Crc, PowerOnHours; public int? TempC;
        public bool Warning { get { return PredictFailure || Reallocated > 0 || Pending > 0 || Uncorrectable > 0 || ReportedUncorrectable > 0; } }
    }
    public class SmartResult { public string Read; public List<SmartDisk> Disks = new List<SmartDisk>(); public string Problem; }

    public static class SmartParse
    {
        // the attribute table: 2-byte revision, then 30 entries of 12 bytes: id, flags (2), current, worst, raw (6), reserved
        public static Dictionary<int, long> Attributes(byte[] b)
        {
            var d = new Dictionary<int, long>();
            if (b == null || b.Length < 362) return d;
            for (int i = 0; i < 30; i++)
            {
                int o = 2 + i * 12; int id = b[o]; if (id == 0) continue;
                long raw = 0; for (int k = 5; k >= 0; k--) raw = (raw << 8) | b[o + 5 + k];
                if (!d.ContainsKey(id)) d[id] = raw;
            }
            return d;
        }
        public static SmartDisk Disk(SmartRaw r)
        {
            var a = Attributes(WheaDecode.Hex(r.Data));
            Func<int, long?> v = id => a.ContainsKey(id) ? a[id] : (long?)null;
            var d = new SmartDisk { Model = Model(r.Instance), PredictFailure = r.PredictFailure, Reallocated = v(5), Pending = v(197), Uncorrectable = v(198), ReportedUncorrectable = v(187), Crc = v(199) };
            var h = v(9); if (h.HasValue) d.PowerOnHours = h.Value & 0xFFFFFFFF;          // some drives keep minutes / extra data in the upper bytes
            var t = v(194) ?? v(190); if (t.HasValue && (t.Value & 0xFF) > 0 && (t.Value & 0xFF) < 100) d.TempC = (int)(t.Value & 0xFF);
            return d;
        }
        // "IDE\DiskWDC_WD20EZBX-00AYRA0___________________01.01A01\5&2a..." / "SCSI\Disk&Ven_&Prod_Fabrikam_SATA_SS\4&..." -> the model words only
        // (the part after the second "\" is the device instance - never shown)
        public static string Model(string instance)
        {
            var s = instance ?? ""; var p = s.Split('\\'); s = p.Length >= 2 ? p[1] : p[0];
            s = Regex.Replace(s, "^Disk", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"&?(Ven|Prod|Rev)_", " ", RegexOptions.IgnoreCase).Replace('_', ' ');
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s.Length == 0 ? "SATA drive" : s;
        }
        public static string Words(SmartDisk d)
        {
            var parts = new List<string>();
            if (d.PredictFailure) parts.Add("the drive itself predicts failure");
            parts.Add(Count(d.Reallocated, "reallocated sector")); parts.Add(Count(d.Pending, "pending sector")); parts.Add(Count(d.Uncorrectable, "uncorrectable sector"));
            if (d.ReportedUncorrectable > 0) parts.Add(d.ReportedUncorrectable + " reported uncorrectable errors");
            if (d.Crc > 0) parts.Add(d.Crc + " cable (CRC) errors");
            if (d.TempC.HasValue) parts.Add(d.TempC + " °C");
            if (d.PowerOnHours.HasValue) parts.Add(d.PowerOnHours.Value.ToString("N0", CultureInfo.InvariantCulture) + " hours powered on");
            return string.Join(" · ", parts.Where(x => x != null));
        }
        static string Count(long? n, string one) { return n.HasValue ? (n == 0 ? "no " + one + "s" : Fmt.Count((int)Math.Min(int.MaxValue, n.Value), one)) : null; }
        public static string Advice(SmartDisk d)
        {
            if (d.PredictFailure || d.Pending > 0 || d.Uncorrectable > 0) return "Back up this drive now: sectors it can't read are a sign it's failing.";
            if (d.Reallocated > 0) return "The drive has replaced worn sectors. Back up, and check again in a few weeks - a growing number means it's wearing out.";
            if (d.Crc > 0) return "Cable errors: reseat or replace the SATA cable.";
            return null;
        }
        // which MSFT_PhysicalDisk the SMART entry belongs to (by model words; a guess - shown as the SMART model otherwise)
        public static SmartDisk For(DiskInfo disk, SmartResult r)
        {
            if (disk == null || r == null) return null;
            Func<string, string> n = x => Regex.Replace((x ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
            var dm = n(disk.Model); if (dm.Length < 4) return null;
            return r.Disks.FirstOrDefault(s => { var sm = n(s.Model); return sm.Length >= 4 && (sm.Contains(dm) || dm.Contains(sm)); });
        }

        static string FilePath { get { return Path.Combine(Paths.LocalDir, "smart.json"); } }
        public static SmartResult Load()
        {
            try { if (File.Exists(FilePath)) return new JavaScriptSerializer().Deserialize<SmartResult>(File.ReadAllText(FilePath)); } catch { }
            return null;
        }
        public static void Save(SmartResult r)
        {
            if (DoctorSettings.Frozen || r == null) return;
            try { Directory.CreateDirectory(Paths.LocalDir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(r), new UTF8Encoding(false)); } catch { }
        }
    }

    // ---- where the helper gets them
    public interface ISmartReader { List<SmartRaw> Read(); }
    // the real drives (admin only - the helper). Never in test mode.
    public class RealSmartReader : ISmartReader
    {
        public RealSmartReader() { if (Paths.TestMode) throw new InvalidOperationException("the real drives aren't read in test mode"); }
        public List<SmartRaw> Read()
        {
            var list = new List<SmartRaw>(); var fail = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\wmi"), new ObjectQuery("SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus")))
                using (var res = s.Get())
                    foreach (ManagementBaseObject o in res) using (o) { var n = Convert.ToString(o["InstanceName"]); if (n != null) fail[n] = o["PredictFailure"] is bool && (bool)o["PredictFailure"]; }
            }
            catch { }
            using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\wmi"), new ObjectQuery("SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData")))
            using (var res = s.Get())
                foreach (ManagementBaseObject o in res)
                    using (o)
                    {
                        var n = Convert.ToString(o["InstanceName"]); var data = o["VendorSpecific"] as byte[]; if (n == null || data == null) continue;
                        bool pf; fail.TryGetValue(n, out pf);
                        list.Add(new SmartRaw { Instance = n, Data = WheaRecord.ToHex(data), PredictFailure = pf });
                    }
            return list;
        }
    }
    // test mode: made-up drives from <test folder>\fake-smart.json
    public class FakeSmartReader : ISmartReader
    {
        public static string FilePath { get { return Paths.TestMode ? Path.Combine(Paths.TestDir, "fake-smart.json") : null; } }
        public List<SmartRaw> Read()
        {
            if (!Paths.TestMode) throw new InvalidOperationException("fake drives outside test mode");
            return File.Exists(FilePath) ? new JavaScriptSerializer().Deserialize<List<SmartRaw>>(File.ReadAllText(FilePath)) : new List<SmartRaw>();
        }
        // a made-up attribute table
        public static string Table(long reallocated, long pending, long uncorrectable, int tempC, long hours)
        {
            var b = new byte[512]; b[0] = 0x10;
            var at = new[] { new long[] { 9, hours }, new long[] { 5, reallocated }, new long[] { 194, tempC }, new long[] { 197, pending }, new long[] { 198, uncorrectable }, new long[] { 199, 0 } };
            for (int i = 0; i < at.Length; i++) { int o = 2 + i * 12; b[o] = (byte)at[i][0]; b[o + 3] = 100; b[o + 4] = 100; var raw = BitConverter.GetBytes(at[i][1]); Array.Copy(raw, 0, b, o + 5, 6); }
            return WheaRecord.ToHex(b);
        }
    }
}
