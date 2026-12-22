// Hallow Doctor 1.5 - the report's optional "driver list" appendix, for forums that ask for one. Read only, no admin:
// Win32_PnPSignedDriver (one row per device with its driver). Third-party drivers only by default (a switch adds Windows' own).
// Only name, provider, version, date and signed yes / no go into the report: never a device id, hardware id, serial number, INF
// path, user name or the PC's name. Names a person may have chosen (a Bluetooth headset, a phone, a printer queue: "Alex's
// Earbuds") become a plain kind ("Bluetooth device"); MAC-like and long hex / serial-like strings are taken out of the rest.
// DriverList.Parse / Appendix are pure (the tests feed made-up rows).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowDoctor
{
    public class DriverEntry
    {
        public string Name, Provider, Version, Kind; public DateTime? Date; public bool? Signed; public bool ThirdParty; public int Devices = 1;
    }
    public class DriverListResult
    {
        public bool Read;   // false = Windows' driver list couldn't be read
        public List<DriverEntry> All = new List<DriverEntry>();
        public DateTime At;
        public List<DriverEntry> ThirdParty { get { return All.Where(d => d.ThirdParty).ToList(); } }
    }

    public static class DriverList
    {
        public const string Query = "SELECT DeviceName, DeviceClass, DriverProviderName, DriverVersion, DriverDate, IsSigned, DeviceID FROM Win32_PnPSignedDriver";

        static string S(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : null; }

        // Windows' own = provided by Microsoft (inbox and Windows Update's Microsoft drivers); everything else is third-party
        public static bool IsMicrosoft(string provider)
        {
            var p = (provider ?? "").Trim();
            return Regex.IsMatch(p, @"^(Microsoft( Corporation| Windows)?|\(Standard [^)]*\))$", RegexOptions.IgnoreCase);
        }

        // classes whose device names people choose themselves (or that carry another PC's / account's name)
        static readonly Dictionary<string, string> PersonalKinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "BLUETOOTH", "Bluetooth device" }, { "WPD", "Portable device" }, { "PRINTQUEUE", "Printer queue" }, { "PRINTER", "Printer" },
            { "AUDIOENDPOINT", "Audio endpoint" }, { "SOFTWAREDEVICE", "Software device" } };
        static readonly string[] PersonalIds = { "BTHENUM\\", "BTHLE\\", "BTHLEDEVICE\\", "BTHHFENUM\\", "BTHMODEM\\", "SWD\\WPDBUSENUM", "SWD\\PRINTENUM", "WSDPRINT\\", "SWD\\MMDEVAPI" };

        // the name that may go into a report (the device id is only looked at, never kept)
        public static string SafeName(string name, string deviceClass, string deviceId)
        {
            var n = (name ?? "").Trim(); var cls = (deviceClass ?? "").Trim(); var id = (deviceId ?? "").Trim();
            string kind; bool personalClass = PersonalKinds.TryGetValue(cls, out kind);
            bool personalId = PersonalIds.Any(p => id.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            bool possessive = Regex.IsMatch(n, @"\w['\u2019]s\b", RegexOptions.IgnoreCase);
            if (personalClass || personalId || possessive)
            {
                if (!personalClass) kind = id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) ? "Bluetooth device" : id.StartsWith("SWD\\WPD", StringComparison.OrdinalIgnoreCase) ? "Portable device" : id.IndexOf("PRINT", StringComparison.OrdinalIgnoreCase) >= 0 ? "Printer" : "Device";
                return kind + (cls.Length > 0 && !kind.Equals(cls, StringComparison.OrdinalIgnoreCase) && !personalClass ? " (" + cls + ")" : "");
            }
            n = Regex.Replace(n, @"\b[0-9A-Fa-f]{2}([:-])(?:[0-9A-Fa-f]{2}\1){4}[0-9A-Fa-f]{2}\b", "<mac>");   // 00:1A:2B:3C:4D:5E
            n = Regex.Replace(n, @"\b(?=[0-9A-Za-z]*\d)(?=[0-9A-Za-z]*[A-Za-z])[0-9A-Za-z]{12,}\b", "<id>");    // serial-like: long letters + digits
            n = Regex.Replace(n, @"\b[0-9A-Fa-f]{12,}\b", "<id>");
            n = Regex.Replace(n, @"\{[0-9A-Fa-f\-]{20,}\}", "<id>");
            return n.Length == 0 ? (cls.Length > 0 ? "Device (" + cls + ")" : "Device") : n;
        }

        public static DriverListResult Parse(List<Dictionary<string, object>> rows, DateTime at)
        {
            var r = new DriverListResult { Read = rows != null, At = at };
            if (rows == null) return r;
            var list = new List<DriverEntry>();
            foreach (var row in rows)
            {
                var prov = S(row, "DriverProviderName"); var ver = S(row, "DriverVersion");
                if (string.IsNullOrEmpty(prov) && string.IsNullOrEmpty(ver)) continue;   // a device without a driver
                var signed = S(row, "IsSigned");
                list.Add(new DriverEntry {
                    Name = SafeName(S(row, "DeviceName"), S(row, "DeviceClass"), S(row, "DeviceID")), Kind = S(row, "DeviceClass"),
                    Provider = string.IsNullOrEmpty(prov) ? "unknown" : prov, Version = string.IsNullOrEmpty(ver) ? "-" : ver,
                    Date = HealthParse.CimDate(S(row, "DriverDate")),
                    Signed = signed == null ? (bool?)null : signed.Equals("True", StringComparison.OrdinalIgnoreCase) || signed == "1",
                    ThirdParty = !IsMicrosoft(prov) });
            }
            // the same driver on several devices = one line with a count
            r.All = list.GroupBy(d => (d.Name + "|" + d.Provider + "|" + d.Version + "|" + (d.Date.HasValue ? d.Date.Value.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : "") + "|" + d.Signed).ToLowerInvariant())
                .Select(g => { var f = g.First(); f.Devices = g.Count(); return f; })
                .OrderBy(d => d.ThirdParty ? 0 : 1).ThenBy(d => d.Provider, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
            return r;
        }

        public static DriverListResult Read(IHealthSource src, DateTime at) { return Parse(src.Wmi(@"root\cimv2", Query), at); }

        static string Esc(string s) { return (s ?? "").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " "); }

        // the appendix (Markdown). null result = not read yet
        public static string Appendix(DriverListResult r, bool all)
        {
            var sb = new StringBuilder();
            sb.AppendLine("## Appendix: driver list (" + (all ? "all drivers" : "third-party drivers") + ")");
            sb.AppendLine();
            if (r == null) { sb.AppendLine("Still reading Windows' driver list - open the report again in a moment."); sb.AppendLine(); return sb.ToString(); }
            if (!r.Read) { sb.AppendLine("Windows' driver list couldn't be read on this PC."); sb.AppendLine(); return sb.ToString(); }
            var list = all ? r.All : r.ThirdParty;
            int third = r.All.Where(d => d.ThirdParty).Sum(d => d.Devices), total = r.All.Sum(d => d.Devices);
            sb.AppendLine("From Windows' list of installed device drivers (read " + Fmt.When(r.At) + "): " + Fmt.Count(total, "device") + " with a driver, " + third + " of them with a third-party driver."
                + (all ? "" : " Windows' own (Microsoft) drivers are left out.") + " Names, makers, versions, dates and signatures only - no device ids or serial numbers.");
            sb.AppendLine();
            if (list.Count == 0) { sb.AppendLine(all ? "No drivers found." : "No third-party drivers found."); sb.AppendLine(); return sb.ToString(); }
            sb.AppendLine("| Driver (device) | Provider | Version | Date | Signed |");
            sb.AppendLine("|---|---|---|---|---|");
            foreach (var d in list)
                sb.AppendLine("| " + Esc(d.Name) + (d.Devices > 1 ? " (x" + d.Devices + ")" : "") + " | " + Esc(d.Provider) + " | " + Esc(d.Version) + " | " + (d.Date.HasValue ? d.Date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "-") + " | " + (d.Signed == true ? "yes" : d.Signed == false ? "NO" : "?") + " |");
            sb.AppendLine();
            int unsigned = list.Where(d => d.Signed == false).Sum(d => d.Devices);
            if (unsigned > 0) { sb.AppendLine("Windows' list marks " + Fmt.Count(unsigned, "device") + " as having a driver that isn't signed.");sb.AppendLine(); }
            return sb.ToString();
        }
    }
}
