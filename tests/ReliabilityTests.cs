// Hallow Doctor 1.5: Reliability Monitor history (the stability chart next to the crash timeline) and the report's driver-list
// appendix. Made-up values only: the stability rows and the driver rows come from Demo.cs / FakeHealth - the real WMI
// (Win32_ReliabilityStabilityMetrics, Win32_PnPSignedDriver) is never queried in tests (RealHealth refuses in test mode).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowDoctor.Tests
{
    public static partial class Run
    {
        static KeyValuePair<DateTime?, string> KV(DateTime? t, string v) { return new KeyValuePair<DateTime?, string>(t, v); }

        static void ReliabilityHistory()
        {
            var t0 = new DateTime(2026, 3, 1, 10, 0, 0);
            // parsing: bad values dropped, repeats folded, oldest first
            var p = StabilityHistory.Parse(new[] { KV(t0.AddHours(2), "7.5"), KV(t0, "9.1"), KV(null, "5"), KV(t0.AddHours(3), "abc"), KV(t0.AddHours(4), "11"), KV(t0.AddHours(5), "-1"), KV(t0.AddHours(6), "NaN"), KV(t0.AddHours(2), "7.4"), KV(t0.AddHours(7), " 10 ") });
            Ok(p.Count == 3 && p[0].Time == t0 && p[0].Value == 9.1 && p[1].Value == 7.4 && p[2].Value == 10, "1.5 stability: rows parsed oldest first, bad / out-of-range values dropped, the same time kept once");
            Ok(StabilityHistory.Parse(null).Count == 0, "1.5 stability: no rows -> no points");

            // reading through the health source: failed / empty / full
            var failed = HealthParse.Read(new FakeHealth());
            Ok(!failed.StabilityRead && failed.StabilityHistory.Count == 0 && StabilityHistory.Words(failed.StabilityRead, failed.StabilityHistory, null, t0, t0.AddDays(1)).Contains("Couldn't read"), "1.5 stability: the query failing is said plainly");
            var empty = HealthParse.Read(new FakeHealth().Add("Win32_ReliabilityStabilityMetrics"));
            var emptyWords = StabilityHistory.Words(empty.StabilityRead, empty.StabilityHistory, null, t0, t0.AddDays(1));
            Ok(empty.StabilityRead && empty.StabilityHistory.Count == 0 && !empty.Stability.HasValue && emptyWords.Contains("Reliability Analysis task has no data"), "1.5 stability: no data from Windows' Reliability Analysis task -> 'has no data' (" + emptyWords + ")");
            var h = HealthParse.Read(Demo.Health());
            Ok(h.StabilityRead && h.StabilityHistory.Count > 300 && Math.Abs(h.Stability.Value - 2.3) < 0.01 && h.StabilityHistory.Last().Value == 2.31, "1.5 stability: the made-up PC's history (" + h.StabilityHistory.Count + " values, newest 2.31 - the newest-value tile is unchanged)");
            Ok(h.StabilityHistory.Zip(h.StabilityHistory.Skip(1), (a, b) => a.Time < b.Time).All(x => x), "1.5 stability: history in time order");

            // one point per day = the day's lowest
            var now = Demo.Today; var from = now.AddDays(-90);
            var daily = StabilityHistory.Daily(h.StabilityHistory, from, now);
            Ok(daily.Count >= 89 && daily.Count <= 91 && daily.All(d => d.Time.Hour == 12), "1.5 stability: one point per day (" + daily.Count + " for 90 days)");
            var mar9 = h.StabilityHistory.Where(x => x.Time.Date == new DateTime(2026, 3, 10)).Min(x => x.Value);
            Ok(daily.First(d => d.Time.Date == new DateTime(2026, 3, 10)).Value == mar9, "1.5 stability: a day's point is its lowest value");
            Ok(StabilityHistory.Daily(new List<StabilityPoint> { new StabilityPoint(from.AddDays(-5), 3) }, from, now).Count == 0, "1.5 stability: values before the period are left out");

            // the words
            var marks = StabilityHistory.Marks(Demo.Events().Incidents);
            var words = StabilityHistory.Words(true, h.StabilityHistory, marks, from, now);
            Ok(words.StartsWith("Now 2.3 / 10, lowest ") && words.Contains("22 Mar 2026") && words.Contains("dropped after each of the 5 crashes"), "1.5 stability: in words - " + words);
            var flat = new List<StabilityPoint> { new StabilityPoint(t0, 10), new StabilityPoint(t0.AddDays(1), 10), new StabilityPoint(t0.AddDays(2), 10) };
            var flatWords = StabilityHistory.Words(true, flat, new List<ChartMark> { new ChartMark { Time = t0.AddHours(30), BlueScreen = true } }, t0.AddDays(-1), t0.AddDays(3));
            Ok(flatWords == "Now 10.0 / 10. It didn't move much around the crashes.", "1.5 stability: flat at 10 with a crash -> " + flatWords);
            var late = StabilityHistory.Words(true, flat, null, t0.AddDays(-30), t0.AddDays(3));
            Ok(late.Contains("data starts on 1 Mar 2026"), "1.5 stability: data starting late in the period is said (" + late + ")");
            Ok(StabilityHistory.Words(true, flat, null, t0.AddDays(10), t0.AddDays(20)).Contains("newest value is from 3 Mar 2026"), "1.5 stability: nothing in the period -> when the newest value is from");
            Ok(StabilityHistory.DroppedAfter(flat.Concat(new[] { new StabilityPoint(t0.AddDays(2).AddHours(6), 7) }).ToList(), t0.AddDays(2).AddHours(1)) && !StabilityHistory.DroppedAfter(flat, t0.AddHours(1)), "1.5 stability: 'dropped after' a crash looks one day ahead");

            // the chart's layout (pure)
            var L = StabilityChart.Layout(daily, marks, from, now, 600, 130);
            var pts = L.Segments.SelectMany(s => s).ToList();
            Ok(L.Segments.Count == 1 && pts.Count == daily.Count, "1.5 chart: one unbroken line through every day (" + pts.Count + " points)");
            Ok(pts.All(q => q.X >= L.Left - 0.01 && q.X <= L.Right + 0.01 && q.Y >= L.Top - 0.01 && q.Y <= L.Bottom + 0.01), "1.5 chart: every point inside the plot area");
            Ok(pts.Zip(pts.Skip(1), (a, b) => a.X < b.X).All(x => x), "1.5 chart: time runs left to right");
            Ok(Math.Abs(L.YTicks.First(t => t.Text == "10").Pos - L.Top) < 0.01 && Math.Abs(L.YTicks.First(t => t.Text == "1").Pos - L.Bottom) < 0.01, "1.5 chart: 10 at the top, 1 at the bottom");
            var lowPt = pts.OrderByDescending(q => q.Y).First(); var lowDay = daily.OrderBy(d => d.Value).First();
            Ok(Math.Abs(lowPt.X - (L.Left + (L.Right - L.Left) * (lowDay.Time - from).TotalSeconds / (now - from).TotalSeconds)) < 0.01, "1.5 chart: the lowest point sits on its day");
            Ok(L.Marks.Count == 4 && L.Marks.Sum(m => m.Count) == 5 && L.Marks.Count(m => m.Count == 2 && m.BlueScreen && m.Shutdown) == 1, "1.5 chart: 5 crashes marked; the blue screen and the hard shutdown 3 hours apart share one mark (red with an amber ring)");
            var bsX = L.Left + (L.Right - L.Left) * (new DateTime(2026, 3, 9, 21, 15, 0) - from).TotalSeconds / (now - from).TotalSeconds;
            Ok(L.Marks.Any(m => Math.Abs(m.X - bsX) < 0.01 && m.BlueScreen), "1.5 chart: a blue screen is marked at its own time on the same axis as the line");
            var wideL = StabilityChart.Layout(daily, marks, from, now, 3000, 130);
            Ok(wideL.Marks.Count == 5, "1.5 chart: wide enough, every crash gets its own mark");
            Ok(L.XTicks.Count >= 2 && L.XTicks.Count <= 8 && L.XTicks.Select(t => t.Text).Distinct().Count() == L.XTicks.Count && L.XTicks.All(t => t.Pos >= L.Left - 0.01 && t.Pos <= L.Right + 0.01), "1.5 chart: dates along the bottom (" + string.Join(", ", L.XTicks.Select(t => t.Text)) + ")");
            var narrow = StabilityChart.Layout(daily, marks, from, now, 180, 130);
            Ok(narrow.XTicks.Count == 2 && narrow.Points == daily.Count, "1.5 chart: narrow - just the first and last date");
            Ok(StabilityChart.Layout(daily, marks, now.AddDays(-365), now, 600, 130).XTicks.All(t => t.Text.Contains("20")), "1.5 chart: a year shows months");
            var gap = new List<StabilityPoint> { new StabilityPoint(t0, 9), new StabilityPoint(t0.AddDays(1), 9), new StabilityPoint(t0.AddDays(6), 8), new StabilityPoint(t0.AddDays(7), 8) };
            Ok(StabilityChart.Layout(gap, null, t0.AddDays(-1), t0.AddDays(8), 600, 130).Segments.Count == 2, "1.5 chart: days without data break the line");
            Ok(StabilityChart.Layout(null, new List<ChartMark> { new ChartMark { Time = t0.AddDays(-30) } }, t0, t0.AddDays(5), 600, 130).Marks.Count == 0, "1.5 chart: crashes outside the period aren't marked; no points is fine");

            // drawn (not on screen): the view lays itself out at the card's width
            var view = new StabilityChartView(daily, marks, from, now);
            view.Measure(new Size(700, 130)); view.Arrange(new Rect(0, 0, 700, 130));
            var bmp = new RenderTargetBitmap(700, 130, 96, 96, PixelFormats.Pbgra32); bmp.Render(view);
            Ok(view.Last != null && Math.Abs(view.Last.Width - 700) < 0.01 && view.Last.Points == daily.Count, "1.5 chart: the view draws the layout at its own width");

            // the Crashes page: the chart next to the timeline; without data, the plain sentence and no chart
            var src = new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = Demo.Facts(), Logs = Demo.Logs(Demo.Today), IsFake = true };
            var keepNow = Fmt.Now; Fmt.Now = Demo.Today;
            try
            {
                var c = new Controller(src, new DoctorSettings(), true); c.St = Demo.State(true); c.Recompute(false);
                var w = new MainWindow(c); c.Win = w; w.Go("crashes");
                Ok(FindAll<StabilityChartView>(w).Count == 1 && FindAll<TextBlock>(w).Any(t => t.Text == "STABILITY INDEX - LAST 90 DAYS") && FindAll<TextBlock>(w).Any(t => (t.Text ?? "").StartsWith("Now 2.3 / 10")), "1.5 Crashes page: the stability chart and its words");
                var texts = FindAll<TextBlock>(w).Select(t => t.Text ?? "").ToList();
                Ok(texts.IndexOf("STABILITY INDEX - LAST 90 DAYS") >= 0 && texts.IndexOf("STABILITY INDEX - LAST 90 DAYS") < texts.IndexOf("TIMELINE - NEWEST FIRST"), "1.5 Crashes page: the chart sits right above the timeline");
                c.St.H.StabilityHistory.Clear(); c.St.H.Stability = null; w.Go("crashes");
                Ok(FindAll<StabilityChartView>(w).Count == 0 && FindAll<TextBlock>(w).Any(t => (t.Text ?? "").Contains("Reliability Analysis task has no data")), "1.5 Crashes page: no data -> said plainly, no empty chart");
                w.Go("health");
                Ok(FindAll<TextBlock>(w).Any(t => (t.Text ?? "").Contains("Reliability Analysis task has no data")), "1.5 Health page: the same plain sentence");
                w.ClosingForQuit = true; w.Close();
                var rep = Report.Build(Demo.State(true), new List<Step>(), null, null);
                Ok(rep.Contains("- Stability index over the last 90 days: Now 2.3 / 10, lowest"), "1.5 report: the stability history in words");
            }
            finally { Fmt.Now = keepNow; }
        }

        static void DriverListAppendix()
        {
            Ok(DriverList.IsMicrosoft("Microsoft") && DriverList.IsMicrosoft("Microsoft Corporation") && DriverList.IsMicrosoft("(Standard system devices)") && !DriverList.IsMicrosoft("Contoso") && !DriverList.IsMicrosoft("Microsoftish Tools") && !DriverList.IsMicrosoft(null), "1.5 drivers: Windows' own = Microsoft-provided; everything else third-party");
            // names a person chose, MACs and serial-like strings never reach the report
            Ok(DriverList.SafeName("Alex's Earbuds", "BLUETOOTH", "BTHENUM\\{0000110B}\\0") == "Bluetooth device", "1.5 drivers: a Bluetooth device's own name -> 'Bluetooth device'");
            Ok(DriverList.SafeName("Sam\u2019s Phone", "WPD", "SWD\\WPDBUSENUM\\x") == "Portable device", "1.5 drivers: a phone's name -> 'Portable device'");
            Ok(DriverList.SafeName("Headphones (Jo's Buds)", "AudioEndpoint", "SWD\\MMDEVAPI\\x") == "Audio endpoint", "1.5 drivers: an audio endpoint with a person's name -> 'Audio endpoint'");
            Ok(DriverList.SafeName("Kim's Keyboard", "HIDCLASS", "HID\\VID_1\\2") == "Device (HIDCLASS)", "1.5 drivers: any possessive name -> a plain kind");
            Ok(DriverList.SafeName("Office Printer", "PRINTQUEUE", "SWD\\PRINTENUM\\x") == "Printer queue", "1.5 drivers: printer queues (named by people) -> 'Printer queue'");
            Ok(DriverList.SafeName("Contoso Adapter 00:1A:2B:3C:4D:5E", "NET", "PCI\\x") == "Contoso Adapter <mac>", "1.5 drivers: MAC addresses taken out");
            Ok(DriverList.SafeName("Contoso USB Controller 7B4A92C1E0F3", "USB", "PCI\\x") == "Contoso USB Controller <id>" && DriverList.SafeName("Drive SN4KX92H7Q1ZT88", "DISKDRIVE", "x") == "Drive <id>", "1.5 drivers: serial-like strings taken out");
            Ok(DriverList.SafeName("Intel(R) Wi-Fi 6E AX211 160MHz", "NET", "PCI\\x") == "Intel(R) Wi-Fi 6E AX211 160MHz" && DriverList.SafeName("Fabrikam GeForce RTX 4070", "DISPLAY", "PCI\\x") == "Fabrikam GeForce RTX 4070", "1.5 drivers: ordinary product names unchanged");
            Ok(DriverList.SafeName(null, "MEDIA", null) == "Device (MEDIA)" && DriverList.SafeName("", null, null) == "Device", "1.5 drivers: no name -> 'Device'");

            var at = new DateTime(2026, 3, 23, 15, 0, 0);
            var r = DriverList.Parse(Demo.DriverRows(), at);
            Ok(r.Read && r.All.Sum(d => d.Devices) == 17 && r.ThirdParty.Count == 10 && r.All.Count == 15, "1.5 drivers: 17 devices -> 15 lines (" + r.ThirdParty.Count + " third-party)");
            var klg = r.All.First(d => d.Provider == "Keyline Gear");
            Ok(klg.Devices == 2 && klg.Signed == false && klg.Date == new DateTime(2018, 2, 6) && klg.Version == "1.0.5.2", "1.5 drivers: the same driver on two devices = one line x2 (version, CIM date, not signed)");
            Ok(r.All.TakeWhile(d => d.ThirdParty).Count() == r.ThirdParty.Count, "1.5 drivers: third-party first");
            Ok(!DriverList.Parse(null, at).Read && DriverList.Appendix(DriverList.Parse(null, at), false).Contains("couldn't be read"), "1.5 drivers: the list failing to read is said");
            Ok(DriverList.Parse(new List<Dictionary<string, object>> { FakeHealth.Row("DeviceName", "No driver here", "DeviceClass", "UNKNOWN") }, at).All.Count == 0, "1.5 drivers: devices without a driver are left out");

            var third = DriverList.Appendix(r, false); var all = DriverList.Appendix(r, true);
            Ok(third.Contains("## Appendix: driver list (third-party drivers)") && third.Contains("| Driver (device) | Provider | Version | Date | Signed |") && third.Contains("| PacketShield Divert | PacketShield Software | 2.2.0.0 | 2019-08-14 | yes |") && third.Contains("| Keyline Gear HID (x2) | Keyline Gear | 1.0.5.2 | 2018-02-06 | NO |"), "1.5 drivers: the appendix table (name, provider, version, date, signed)");
            Ok(!third.Contains("Generic PnP Monitor") && !third.Contains("| Microsoft |") && third.Contains("Windows' own (Microsoft) drivers are left out") && third.Contains("17 devices with a driver, 11 of them with a third-party driver"), "1.5 drivers: third-party only by default");
            Ok(all.Contains("(all drivers)") && all.Contains("| Generic PnP Monitor (x2) | Microsoft |") && all.Contains("Standard SATA AHCI Controller"), "1.5 drivers: the switch adds Windows' own");
            Ok(new[] { third, all }.All(a => !a.Contains("Alex") && !a.Contains("7B4A92C1E0F3") && !a.Contains("BTHENUM") && !a.Contains("VID_") && !a.Contains("KLG0000000001") && !a.Contains("ROOT\\") && !a.Contains("PCI\\") && !a.Contains("oem")), "1.5 drivers: no person's name, serial, device / hardware id or INF in the appendix");
            Ok(third.Contains("| Bluetooth device | Contoso Audio |"), "1.5 drivers: the named headset shows as 'Bluetooth device'");
            Ok(DriverList.Appendix(null, false).Contains("Still reading"), "1.5 drivers: not read yet -> says so");

            // the report: off by default; on = the appendix (scrubbed like the rest: the PC's and the user's name)
            var s = Demo.State(true); var ctx = new ScrubContext { UserName = "jordan", MachineName = "JORDAN-RIG" };
            Ok(!Report.Build(s, new List<Step>(), null, ctx).Contains("Appendix") && !new DoctorSettings().ReportDriverList && !new DoctorSettings().ReportAllDrivers, "1.5 report: no driver list unless asked (default off)");
            s.IncludeDrivers = true; s.Drivers = DriverList.Parse(Demo.DriverRows().Concat(new[] { FakeHealth.Row("DeviceName", "JORDAN-RIG Virtual Mic for jordan", "DeviceClass", "MEDIA", "DriverProviderName", "Contoso", "DriverVersion", "1.0", "DriverDate", "20250101000000.******+***", "IsSigned", true, "DeviceID", "ROOT\\X") }).ToList(), at);
            var rep = Report.Build(s, new List<Step>(), null, ctx);
            Ok(rep.Contains("## Appendix: driver list (third-party drivers)") && rep.IndexOf("## Appendix") > rep.IndexOf("## Next steps") && rep.Contains("| <pc> Virtual Mic for <user> |") && !rep.Contains("JORDAN") && !rep.Contains("jordan"), "1.5 report: the appendix after Next steps, the PC's and the user's name scrubbed");
            s.AllDrivers = true;
            Ok(Report.Build(s, new List<Step>(), null, ctx).Contains("(all drivers)"), "1.5 report: all drivers when that switch is on");

            // the switch: reads the list off the window's thread from the (fake) source, saved in settings; older settings files load with it off
            var c = new Controller(new Sources { Events = new FakeEvents(), Health = Demo.Health(), Facts = Demo.Facts(), Logs = new FakeLogSource(), IsFake = true }, new DoctorSettings(), false);
            int uiThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
            c.SetDriverList(true, false);
            Ok(c.ReadingDrivers && c.St.Drivers == null, "1.5 drivers: turning the appendix on starts reading in the background");
            Ok(Pump(() => !c.ReadingDrivers, 5000) && c.St.Drivers != null && c.St.Drivers.Read && c.St.IncludeDrivers && !c.St.AllDrivers && Report.Build(c.St, c.Steps, null, null).Contains("## Appendix: driver list (third-party drivers)"), "1.5 drivers: read, and in the report");
            var saved = DoctorSettings.Load();
            Ok(saved.ReportDriverList && !saved.ReportAllDrivers, "1.5 drivers: the switch is kept in settings.json (test folder)");
            c.SetDriverList(true, true);
            Ok(!c.ReadingDrivers && Report.Build(c.St, c.Steps, null, null).Contains("(all drivers)"), "1.5 drivers: 'all drivers' uses the list already read");
            c.SetDriverList(false, true);
            Ok(!Report.Build(c.St, c.Steps, null, null).Contains("Appendix"), "1.5 drivers: off again -> no appendix");
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"Look\":\"dark\",\"DaysBack\":90,\"NoticedDays\":7}");
            var older = DoctorSettings.Load();
            Ok(older.Look == "dark" && !older.ReportDriverList && !older.ReportAllDrivers, "1.5 drivers: a 1.4 settings file loads with the appendix off");
            File.Delete(Path.Combine(Paths.Dir, "settings.json"));
        }
    }
}
