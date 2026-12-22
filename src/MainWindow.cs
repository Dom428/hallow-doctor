// Hallow Doctor - the window: Crashes (timeline), Dumps (copy + cdb analysis + one dump's details), Patterns (verdicts and the driver
// tables), Health, Event log (v1.4: what Windows noticed), Next steps, Report, Settings. All built in code; colours come from Theme.xaml (light / dark + the accent).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowDoctor
{
    public class MainWindow : Window
    {
        readonly Controller C; public bool ClosingForQuit;
        public string Page = "crashes";
        public string SelectedDump; public bool ShowAllSometimes, ShowAllEvery, ShowCdbHelp, ShowAllAges;
        public readonly HashSet<string> OpenSteps = new HashSet<string>();
        ScrollViewer scroll; double keepScroll;

        public MainWindow(Controller c)
        {
            C = c; Title = "Hallow Doctor"; Width = 1200; Height = 800; MinWidth = 860; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Rebuild();
            c.Changed += () => { if (!c.SnapMode) Dispatcher.BeginInvoke(new Action(Refresh)); };
            Closing += (s, e) =>
            {
                if (ClosingForQuit) return;
                e.Cancel = true;
                if (HallowDialog.IsOpen) return;   // v1.3.1: closed while a question is open - the question answers its safe choice (it listens for this)
                if (C.Busy) { Dispatcher.BeginInvoke(new Action(AskClose)); return; }   // v1.3.1: asked after Closing is over (the dialog waits in the window)
                Dispatcher.BeginInvoke(new Action(C.Quit));   // 1.4.1: after Closing is over - Quit closes this window itself, which WPF refuses while it is closing (the crash on quit)
            };
            KeyDown += (s, e) => { if (e.Key == Key.F5 && !HallowDialog.IsOpen) C.Refresh(); };
        }
        // v1.3.1: closing while dumps are copied or analysed - Hallow Doctor's own question; Close anyway quits like before
        void AskClose()
        {
            if (HallowDialog.IsOpen) return;
            if (C.Busy && !HallowDialog.Confirm(this, "Close while dumps are being copied or analysed?", "Analysis stops; what's done is kept.", "Close anyway", "Keep running", true)) return;
            C.Quit();
        }
        public bool KnownPage(string p) { return Controller.Pages.Contains(p); }
        public void Bring() { if (WindowState == System.Windows.WindowState.Minimized) WindowState = System.Windows.WindowState.Normal; Show(); Activate(); }
        public void Go(string page)
        {
            Page = page == "new" ? "crashes" : page; Rebuild();   // v1.2: "new" = Crashes, with the new-crash card on top
            if (Page == "events" && !C.Ev.Read && !C.SnapMode) C.ReadNoticed();   // v1.4: the event logs are read the first time the tab opens
        }
        void Refresh() { if (scroll != null) keepScroll = scroll.VerticalOffset; Rebuild(); }

        public void Rebuild()
        {
            Ui.Prepare(this);
            // v1.1: text tabs along the top (settings behind the gear), a slim status bar at the bottom
            var right = new DockPanel { LastChildFill = true };
            var top = Nav(); DockPanel.SetDock(top, Dock.Top); right.Children.Add(top);
            var bar = StatusBar(); DockPanel.SetDock(bar, Dock.Bottom); right.Children.Add(bar);
            if (!string.IsNullOrEmpty(C.Message)) { var m = MessageBar(C.Message, () => C.Say(null)); DockPanel.SetDock(m, Dock.Top); right.Children.Add(m); }
            UIElement body;
            switch (Page)
            {
                case "dumps": body = DumpsPage(); break;
                case "patterns": body = PatternsPage(); break;
                case "health": body = HealthPage(); break;
                case "events": body = EventsPage(); break;
                case "steps": body = StepsPage(); break;
                case "report": body = ReportPage(); break;
                case "settings": body = SettingsPage(); break;
                default: body = CrashesPage(); break;
            }
            right.Children.Add(body);
            Content = right;
            if (scroll != null && keepScroll > 0) { var k = keepScroll; scroll.Loaded += (s, e) => scroll.ScrollToVerticalOffset(k); scroll.ScrollToVerticalOffset(k); }
            keepScroll = 0;
        }

        // ================================================================ parts
        static TextBlock T(string text, double size, string brushKey, FontWeight w) { return new TextBlock { Text = text, FontSize = size, Foreground = Ui.Res(brushKey), FontWeight = w, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; }
        static TextBlock Muted(string text) { return T(text, 11.5, "Muted", FontWeights.Normal); }
        static TextBlock Wrap(string text, string brushKey) { return new TextBlock { Text = text, FontSize = 12.5, Foreground = Ui.Res(brushKey), TextWrapping = TextWrapping.Wrap }; }
        static TextBlock WrapMuted(string text) { var t = Wrap(text, "Muted"); t.FontSize = 12; return t; }
        static FrameworkElement Ic(string name, double size, Brush b) { var i = Icons.Make(name, size, b); i.VerticalAlignment = VerticalAlignment.Center; return i; }
        Border MessageBar(string text, Action close)
        {
            var g = new DockPanel();
            if (close != null) { var x = Ui.IconBtn("x", "Dismiss", close); DockPanel.SetDock(x, Dock.Right); g.Children.Add(x); }
            var ic = Ic(close == null ? "spinner" : "circle-info", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var tb = Wrap(text, "Text"); tb.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(tb);
            return new Border { Child = g, Background = Ui.Res("Panel"), Padding = new Thickness(24, 8, 16, 8), MinHeight = 40 };
        }
        UIElement Header(string title, string sub, params UIElement[] right)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var sp = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 460 };
            foreach (var r in right) { if (r == null) continue; var fe = r as FrameworkElement; if (fe != null) fe.Margin = new Thickness(8, 0, 0, 6); sp.Children.Add(r); }
            DockPanel.SetDock(sp, Dock.Right); dp.Children.Add(sp);
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            if (sub != null) { var s = WrapMuted(sub); s.Margin = new Thickness(0, 3, 12, 0); left.Children.Add(s); }
            dp.Children.Add(left);
            return dp;
        }
        static Border Chip(string text, string fg, string bgHex, byte alpha)
        {
            var c = Pal.C(bgHex);
            return new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 3), Background = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Pal.B(fg) } };
        }
        static Border AccentChip(string text)
        {
            var c = Accent.Color;
            return new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 3), Background = new SolidColorBrush(Color.FromArgb(0x30, c.R, c.G, c.B)), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Accent.Brush } };
        }
        static Border CodeChip(string code) { return Chip(code, "#E05A64", "#E05A64", 0x2A); }
        static Border ConfChip(string conf)
        {
            if (conf == "Likely") return Chip("Likely", "#E05A64", "#E05A64", 0x2A);
            if (conf == "Possible") return Chip("Possible", "#FFB060", "#E0A030", 0x2A);
            return Chip("Weak hint", "#8F88A0", "#8F88A0", 0x26);
        }
        static Border RiskChip(ModInfo m)
        {
            if (m.Risk >= 3) return Chip(m.CategoryText, "#E05A64", "#E05A64", 0x2A);
            if (m.Risk == 2) return Chip(m.CategoryText, "#FFB060", "#E0A030", 0x2A);
            if (m.Risk == 1) return Chip(m.CategoryText, "#A98BE0", "#A98BE0", 0x26);
            return Chip(m.CategoryText, "#8F88A0", "#8F88A0", 0x22);
        }
        ScrollViewer Scroller(UIElement child) { var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = child, Focusable = false }; scroll = sv; return sv; }
        static StackPanel PageStack() { return new StackPanel { Margin = new Thickness(28, 22, 28, 24), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Stretch }; }
        static UIElement Line() { return new Border { Height = 0, Margin = new Thickness(0, 8, 0, 8) }; }   // v1.1: space, not a rule, between rows
        static UIElement Row(string label, string value)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var l = Muted(label); l.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(l);
            var v = Wrap(value ?? "-", "Text"); Grid.SetColumn(v, 1); g.Children.Add(v);
            return g;
        }
        static UIElement Tile(string number, string label, string sub, string icon, Brush tint)
        {
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ic(icon, 15, tint); ic.Margin = new Thickness(0, 0, 8, 0); top.Children.Add(ic);
            top.Children.Add(T(label, 12, "Muted", FontWeights.SemiBold));
            sp.Children.Add(top);
            sp.Children.Add(new TextBlock { Text = number, FontSize = 26, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), Margin = new Thickness(0, 4, 0, 0) });
            if (sub != null) { var s = WrapMuted(sub); sp.Children.Add(s); }
            return new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 14, 18, 16), Margin = new Thickness(0, 0, 12, 12), Child = sp };
        }
        static UniformGrid Tiles(params UIElement[] t) { var g = new UniformGrid { Columns = t.Length, Rows = 1, Margin = new Thickness(0, 0, -12, 0) }; foreach (var x in t) g.Children.Add(x); return g; }
        static TextBox CodeBox(string text) { return new TextBox { Style = Ui.St("Code"), Text = text, TextWrapping = TextWrapping.Wrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 4, 0, 0) }; }
        static Button AccentBtn(string label, string tip, Action click) { var b = new Button { Content = label, Style = Ui.St("Accent"), Padding = new Thickness(16, 8, 16, 8), ToolTip = tip }; if (click != null) b.Click += (s, e) => click(); return b; }

        // ================================================================ navigation
        // v1.1: the top bar - the app's name, text tabs (accent underline on the open page), the settings gear on the right
        UIElement Nav()
        {
            var g = new Grid { Height = 52 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Image { Source = Program.AppIcon(), Width = 22, Height = 22, Margin = new Thickness(0, 0, 9, 0) });
            brand.Children.Add(T("Hallow Doctor", 14, "Text", FontWeights.SemiBold));
            g.Children.Add(brand);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, ClipToBounds = true };
            var f = C.St.F;
            tabs.Children.Add(NavItem("crashes", "Crashes", f.Incidents.Count.ToString()));
            tabs.Children.Add(NavItem("dumps", "Dumps", C.St.DumpFiles.Count.ToString()));
            tabs.Children.Add(NavItem("patterns", "Patterns", null));
            tabs.Children.Add(NavItem("health", "Health", C.St.H != null && C.St.H.Warnings > 0 ? C.St.H.Warnings.ToString() : null));
            tabs.Children.Add(NavItem("events", "Event log", C.Ev.Read && C.Ev.Important > 0 ? C.Ev.Important.ToString() : null));   // v1.4
            tabs.Children.Add(NavItem("steps", "Next steps", C.Steps.Count(s => !s.Done).ToString()));
            tabs.Children.Add(NavItem("report", "Report", null));
            Grid.SetColumn(tabs, 1); g.Children.Add(tabs);
            var gear = new ToggleButton { Content = "Settings", Tag = "icon", Style = Ui.St("Ghost"), Padding = new Thickness(9, 8, 9, 8), ToolTip = "Settings", IsChecked = Page == "settings", Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            gear.Click += (s, e) => Go("settings");
            System.Windows.Automation.AutomationProperties.SetName(gear, "Settings");
            Grid.SetColumn(gear, 2); g.Children.Add(gear);
            return new Border { Background = Ui.Res("Bg"), Child = g };
        }
        UIElement NavItem(string page, string label, string count)
        {
            var tb = new TextBlock(); tb.Inlines.Add(new System.Windows.Documents.Run(label));
            if (count != null) tb.Inlines.Add(new System.Windows.Documents.Run("  " + count) { FontWeight = FontWeights.Normal, Foreground = Ui.Res("Muted") });
            var b = new ToggleButton { Content = tb, Style = Ui.St("Tab"), IsChecked = Page == page };
            b.Click += (s, e) => Go(page);
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            return b;
        }
        // v1.1: the slim status bar (was the sidebar's foot): when the facts were read, background work, the version
        UIElement StatusBar()
        {
            var dp = new DockPanel { Margin = new Thickness(20, 0, 20, 0) };
            var v = Muted("v" + Program.Version); v.FontSize = 11; DockPanel.SetDock(v, Dock.Right); dp.Children.Add(v);
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (C.Progress != null)
            {
                var ic = Ic("spinner", 12, Accent.Brush); ic.Margin = new Thickness(0, 0, 8, 0); left.Children.Add(ic);
                left.Children.Add(T(C.Progress, 11, "Text", FontWeights.Normal));
            }
            else
            {
                var r = Muted(C.Ev.Loading ? "Reading Windows' event logs..." + (C.Ev.Seen > 0 ? " " + C.Ev.Seen.ToString("N0", CultureInfo.InvariantCulture) + " events" : "") : C.Loading ? "Reading..." : C.LastRead.HasValue ? "Read " + C.LastRead.Value.ToString("HH:mm", CultureInfo.InvariantCulture) + " · F5 refreshes" : "");
                r.FontSize = 11; left.Children.Add(r);
            }
            dp.Children.Add(left);
            return new Border { Background = Ui.Res("Panel"), Height = 28, Child = dp };
        }

        // ================================================================ Crashes
        UIElement CrashesPage()
        {
            var sp = PageStack(); var f = C.St.F;
            sp.Children.Add(Header("Crashes", "Blue screens and unexpected shutdowns in the last " + C.S.DaysBack + " days, from Windows' event log.", Ui.Ghost("Refresh", "Read the event log again (F5)", C.Refresh)));
            var last = f.LastCrash; var now = C.SnapMode ? Fmt.Now : DateTime.Now; var free = Streak.Current(f, now);
            if (C.Fresh != null) sp.Children.Add(FreshCard());   // v1.2: the crash the watcher noticed, compared with the earlier ones
            // v1.2: the third tile is the crash-free streak (the last crash's time moved to its second line)
            sp.Children.Add(Tiles(
                Tile(f.BlueScreens.ToString(), "Blue screens", f.BlueScreens == 0 ? "none found" : string.Join(", ", f.Incidents.Where(i => i.BlueScreen).Select(i => Bugchecks.Hex(i.Code)).Distinct()), "bug", Pal.B("#E05A64")),
                Tile(f.HardShutdowns.ToString(), "Hard shutdowns", "no dump: power loss or hard freeze", "power-off", Pal.B("#FFB060")),
                Tile(free.HasValue ? Streak.DaysText(free.Value) : C.S.DaysBack + "+ days", "Crash-free", last.HasValue ? "last crash " + Fmt.When(last) + " · longest gap " + Streak.DaysText(Streak.Longest(f, now)) : "nothing in the log", "clock", Ui.Res("Muted"))));
            if (C.Loading && f.Incidents.Count == 0) { sp.Children.Add(Wrap("Reading the event log...", "Muted")); return Scroller(sp); }
            if (C.St.H != null) sp.Children.Add(StabilityCard());   // 1.5: Reliability Monitor's history, crashes marked on the same days
            var marks = C.S.Marks.OrderBy(m => m.When).ToList();
            if (f.Incidents.Count == 0)
            {
                var ok = new StackPanel(); ok.Children.Add(Ui.Heading("No crashes found")); ok.Children.Add(WrapMuted("Windows' event log has no blue screens or unexpected shutdowns in the last " + C.S.DaysBack + " days" + (f.Oldest.HasValue ? " (it goes back to " + Fmt.Date(f.Oldest) + ")" : "") + "."));
                foreach (var m in marks.AsEnumerable().Reverse()) { ok.Children.Add(Line()); ok.Children.Add(ChangeRow(m, now)); }
                sp.Children.Add(Ui.Card(ok));
            }
            else
            {
                // v1.2: the changes you marked sit on the timeline between the crashes
                var list = new StackPanel(); list.Children.Add(Ui.Label("TIMELINE - NEWEST FIRST"));
                var rows = f.Incidents.Select(i => Tuple.Create(i.Time, (object)i)).Concat(marks.Select(m => Tuple.Create(m.When, (object)m))).OrderByDescending(x => x.Item1).ToList();
                bool firstRow = true;
                foreach (var r in rows) { if (!firstRow) list.Children.Add(Line()); firstRow = false; list.Children.Add(r.Item2 is Incident ? IncidentRow((Incident)r.Item2) : ChangeRow((ChangeMark)r.Item2, now)); }
                sp.Children.Add(Ui.Card(list));
            }
            sp.Children.Add(MarkCard());
            if (C.S.ShowAppCrashes)
            {
                var ac = new StackPanel(); ac.Children.Add(Ui.Label("APP CRASHES"));
                if (f.AppCrashes.Count == 0) ac.Children.Add(WrapMuted("No app crashes in the Application log for this period."));
                foreach (var g in f.AppCrashes.GroupBy(a => a.App, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(8))
                {
                    var r = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    var cnt = Muted(Fmt.Count(g.Count(), "crash") + ", last " + Fmt.Ago(g.Max(a => a.Time))); DockPanel.SetDock(cnt, Dock.Right); r.Children.Add(cnt);
                    r.Children.Add(T(g.Key + (g.Select(a => a.Module).Distinct().Count() == 1 && !string.IsNullOrEmpty(g.First().Module) ? "  (in " + g.First().Module + ")" : ""), 12.5, "Text", FontWeights.Normal));
                    ac.Children.Add(r);
                }
                ac.Children.Add(Ui.Small("App crashes close one program; they don't restart Windows. Shown because \"Show app crashes\" is on in Settings."));
                sp.Children.Add(Ui.Card(ac));
            }
            if (f.Incidents.Any(i => i.BlueScreen) && C.St.DumpFiles.Count == 0 && C.Fresh == null)   // the new-crash card has the same button
            {
                var hint = new StackPanel();
                hint.Children.Add(Ui.Heading("Next: look inside the crash dumps"));
                hint.Children.Add(WrapMuted("The event log tells what crashed; the dumps tell where and which drivers were loaded. Windows keeps them in C:\\Windows\\Minidump, which only administrators can read - copying them asks for admin once."));
                var b = AccentBtn("Copy crash dumps", "Asks for admin once - copies C:\\Windows\\Minidump\\*.dmp to Hallow Doctor's own folder", C.CopyDumps); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); b.IsEnabled = !C.Busy;
                hint.Children.Add(b);
                sp.Children.Add(Ui.Card(hint));
            }
            return Scroller(sp);
        }
        UIElement IncidentRow(Incident i)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Ic(i.BlueScreen ? "bug" : "power-off", 16, Pal.B(i.BlueScreen ? "#E05A64" : "#FFB060")); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(2, 3, 0, 0); g.Children.Add(ic);
            var mid = new StackPanel(); Grid.SetColumn(mid, 1);
            var top = new WrapPanel();
            if (i.BlueScreen)
            {
                top.Children.Add(T("Blue screen", 13.5, "Text", FontWeights.SemiBold));
                var cc = CodeChip(Bugchecks.Hex(i.Code)); cc.Margin = new Thickness(8, 0, 8, 0); top.Children.Add(cc);
                var nm = T(i.Info.Name, 12, "Muted", FontWeights.Normal); nm.FontFamily = new FontFamily("Cascadia Mono, Consolas"); top.Children.Add(nm);
            }
            else top.Children.Add(T(i.Title, 13.5, "Text", FontWeights.SemiBold));
            mid.Children.Add(top);
            var w = Wrap(i.Words, "Text"); w.Margin = new Thickness(0, 3, 12, 0); mid.Children.Add(w);
            if (i.BlueScreen && i.Info.Known) { var cz = WrapMuted("Usually: " + i.Info.Causes); cz.Margin = new Thickness(0, 2, 12, 0); mid.Children.Add(cz); }
            var dump = MatchDump(i);
            var meta = Fmt.When(i.Time) + " (" + Fmt.Ago(i.Time) + ")" + (i.BlueScreen ? (i.DumpFile != null ? " \u00B7 dump " + i.DumpFile + (dump != null ? " \u00B7 analysed" : C.St.DumpFiles.Any(n => n.Equals(i.DumpFile, StringComparison.OrdinalIgnoreCase)) ? " \u00B7 copied" : "") : " \u00B7 no dump saved") : (i.LastRunning.HasValue ? " \u00B7 last sign of life " + Fmt.Time(i.LastRunning) : ""));
            var mt = WrapMuted(meta); mt.Margin = new Thickness(0, 4, 12, 0); mid.Children.Add(mt);
            g.Children.Add(mid);
            if (dump != null) { var b = Ui.Ghost("Details", "Open this dump's analysis", () => { SelectedDump = dump.DumpFile; Go("dumps"); }); b.VerticalAlignment = VerticalAlignment.Top; Grid.SetColumn(b, 2); g.Children.Add(b); }
            return g;
        }
        DumpAnalysis MatchDump(Incident i) { return CrashCompare.MatchDump(i, C.St.Dumps); }

        // ---- 1.5: Reliability Monitor history - the stability index over the period, blue screens / hard shutdowns on the same axis
        UIElement StabilityCard()
        {
            var h = C.St.H; var f = C.St.F; var now = C.SnapMode ? Fmt.Now : DateTime.Now; var from = now.AddDays(-C.S.DaysBack);
            var marks = StabilityHistory.Marks(f.Incidents);
            var sp = new StackPanel();
            var head = new DockPanel { LastChildFill = true };
            var legend = new WrapPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 0, 0, 6) }; DockPanel.SetDock(legend, Dock.Right);
            Action<Brush, string, bool> key = (b, text, dot) =>
            {
                var k = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
                if (dot) k.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = b, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
                else k.Children.Add(new Border { Width = 12, Height = 2, Background = b, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
                k.Children.Add(Muted(text)); legend.Children.Add(k);
            };
            var label = Ui.Label("STABILITY INDEX - LAST " + C.S.DaysBack + " DAYS"); head.Children.Add(legend); head.Children.Add(label);
            sp.Children.Add(head);
            var inRange = h.StabilityHistory.Where(p => p.Time >= from && p.Time <= now).ToList();
            if (inRange.Count > 0)
            {
                key(Accent.Brush, "stability (1-10)", false);
                if (marks.Any(m => m.BlueScreen && m.Time >= from)) key(Pal.B("#E05A64"), "blue screen", true);
                if (marks.Any(m => !m.BlueScreen && m.Time >= from)) key(Pal.B("#E0A030"), "hard shutdown", true);
                sp.Children.Add(new StabilityChartView(StabilityHistory.Daily(h.StabilityHistory, from, now), marks, from, now));
            }
            var w = WrapMuted(StabilityHistory.Words(h.StabilityRead, h.StabilityHistory, marks, from, now)); w.Margin = new Thickness(0, inRange.Count > 0 ? 8 : 0, 0, 0); sp.Children.Add(w);
            if (inRange.Count > 0) sp.Children.Add(Ui.Small("Windows' own Reliability Monitor index, the lowest value of each day. Each crash pulls it down; it climbs back slowly over crash-free days."));
            return Ui.Card(sp);
        }

        // ---- v1.2: the new crash (from the watcher), change marks
        UIElement FreshCard()
        {
            var nc = C.Fresh; var now = C.SnapMode ? Fmt.Now : DateTime.Now;
            var inc = C.FreshIncident(); var cmp = C.FreshComparison();
            var sp = new StackPanel();
            var head = new DockPanel();
            var hl = new StackPanel();
            hl.Children.Add(Ui.Label("NEW CRASH"));
            hl.Children.Add(new TextBlock { Text = "Your PC crashed " + CrashWatch.WhenWords(nc.Time, now), FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, -2, 0, 0) });
            var bs = inc != null ? inc.BlueScreen : nc.BlueScreen; var code = inc != null ? inc.Code : nc.Code;
            var sub = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (bs) { var cc = CodeChip(Bugchecks.Hex(code)); cc.Margin = new Thickness(0, 0, 8, 0); sub.Children.Add(cc); var nm = T(Bugchecks.Get(code).Name, 12, "Muted", FontWeights.Normal); nm.FontFamily = new FontFamily("Cascadia Mono, Consolas"); sub.Children.Add(nm); }
            else sub.Children.Add(T("No blue screen - power loss or a hard freeze", 12, "Muted", FontWeights.Normal));
            if (nc.Count > 1) sub.Children.Add(T("  \u00B7  " + (nc.Count - 1) + " more since", 12, "Muted", FontWeights.Normal));
            hl.Children.Add(sub);
            head.Children.Add(hl);
            sp.Children.Add(head);

            if (cmp != null && cmp.Lines.Count > 0)
            {
                var l = Ui.Label("COMPARED WITH THE EARLIER CRASHES"); l.Margin = new Thickness(0, 14, 0, 4); sp.Children.Add(l);
                CompareLines(sp, cmp.Lines);
            }
            else if (inc == null) { var w = WrapMuted("Reading the event log for its details..."); w.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(w); }

            // the one accent action: copy (one admin prompt) and analyse - or only analyse when it's already copied
            var row = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            bool analysed = cmp != null && cmp.Analysed;
            var dumpFile = inc != null ? inc.DumpFile : null;
            bool copied = dumpFile != null && C.St.DumpFiles.Any(n => n.Equals(dumpFile, StringComparison.OrdinalIgnoreCase));
            if (bs && !analysed && !(inc != null && inc.Has1001 && dumpFile == null))
            {
                var label = copied ? "Analyse the new dump" : C.St.CdbPath != null ? "Copy and analyse the new dump" : "Copy the new dump";
                var tip = copied ? "Analyses it (read only, in the background)" : "Asks for admin once - copies C:\\Windows\\Minidump\\*.dmp to Hallow Doctor's own folder" + (C.St.CdbPath != null ? ", then analyses the new one" : "");
                var b = AccentBtn(label, tip, C.CopyAndAnalyseFresh); b.IsEnabled = !C.Busy && (!copied || C.St.CdbPath != null); b.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(b);
            }
            if (analysed && cmp.Dump != null) { var d = Ui.Ghost("Details", "Open the new dump's analysis", () => { SelectedDump = cmp.Dump.DumpFile; Go("dumps"); }); d.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(d); }
            if (analysed) { var p = Ui.Ghost("Patterns", "What all the crashes have in common", () => Go("patterns")); p.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(p); }
            var done = Ui.Ghost(analysed || !bs ? "Done" : "Not now", "Hide this card (the crash stays on the timeline)", C.DismissFresh); done.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(done);
            sp.Children.Add(row);
            if (bs && !copied && C.St.CdbPath == null) sp.Children.Add(Ui.Small("cdb.exe isn't installed, so the dump can be copied but not analysed yet - see the Dumps page."));
            return Ui.Card(sp);
        }
        // the comparison's lines: what repeats or is new in amber, the rest muted
        void CompareLines(Panel sp, List<string> lines)
        {
            foreach (var line in lines)
            {
                bool again = line.Contains(" again"), drv = line.StartsWith("Installed or updated") || line.StartsWith("Loaded for the first"), mark = line.StartsWith("It came after"), wait = line.StartsWith("Its dump isn't") || line.StartsWith("Windows didn't save");
                sp.Children.Add(Note(again ? "arrows-rotate" : drv ? "puzzle-piece" : mark ? "wrench" : wait ? "circle-info" : "check", again || drv || mark ? "#FFB060" : "#8F88A0", line));
            }
        }
        UIElement ChangeRow(ChangeMark m, DateTime now)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Ic("wrench", 15, Ui.Res("Muted")); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(2, 3, 0, 0); g.Children.Add(ic);
            var mid = new StackPanel(); Grid.SetColumn(mid, 1);
            var top = new WrapPanel();
            top.Children.Add(T("You changed: ", 13.5, "Muted", FontWeights.Normal));
            var tt = new TextBlock { Text = m.Text, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap }; top.Children.Add(tt);
            mid.Children.Add(top);
            var meta = WrapMuted(Fmt.When(m.When) + " \u00B7 " + Streak.Since(m, C.St.F, now)); meta.Margin = new Thickness(0, 3, 12, 0); mid.Children.Add(meta);
            g.Children.Add(mid);
            var rm = Ui.IconBtn("Remove", "Remove this mark (asks first)", () => C.RemoveChange(m, this)); rm.Foreground = Ui.Res("Muted"); rm.VerticalAlignment = VerticalAlignment.Top; Grid.SetColumn(rm, 2); g.Children.Add(rm);
            return g;
        }
        UIElement MarkCard()
        {
            var sp = new StackPanel(); sp.Children.Add(Ui.Label("BEFORE / AFTER"));
            var s = WrapMuted("Changed something to stop the crashes? Mark it here - it goes on the timeline, and Hallow Doctor counts the crash-free days since."); s.Margin = new Thickness(0, -4, 0, 10); sp.Children.Add(s);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 460 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var hold = new Grid();
            var box = new TextBox { Style = Ui.St("Field"), MaxLength = 80 };
            System.Windows.Automation.AutomationProperties.SetName(box, "What you changed");
            var hint = new TextBlock { Text = "e.g. EXPO off, removed the emulator", Foreground = Ui.Res("Muted"), FontSize = 12.5, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            box.TextChanged += (o, e) => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            hold.Children.Add(box); hold.Children.Add(hint);
            g.Children.Add(hold);
            Action add = () => { var err = C.AddChange(box.Text); if (err != null) C.Say(err); };
            box.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; add(); } };
            var b = Ui.Ghost("Mark change", "Adds it to the timeline with today's date", add); b.Margin = new Thickness(8, 0, 0, 0); Grid.SetColumn(b, 1); g.Children.Add(b);
            sp.Children.Add(g);
            return Ui.Card(sp);
        }

        // ================================================================ Dumps
        UIElement DumpsPage()
        {
            var sp = PageStack(); var st = C.St;
            Button copy = Ui.Btn(st.DumpFiles.Count == 0 ? "Copy crash dumps" : "Copy again", "Asks for admin once: copies C:\\Windows\\Minidump\\*.dmp to Hallow Doctor's own folder. Nothing else is changed.", C.CopyDumps); copy.IsEnabled = !C.Busy;
            Button an = null;
            if (C.Analysing) an = Ui.Ghost("Stop", "Stop the analysis after the current dump", C.StopAnalysis);
            else if (st.CdbPath != null && st.Unanalysed > 0) { an = AccentBtn("Analyse dumps", "Analyses each new dump (read only, low priority)", C.AnalyseAll); an.IsEnabled = !C.Busy; }
            else if (st.CdbPath != null && st.MissingMore > 0) { an = Ui.Ghost("Read more details", "Asks the debugger for the blamed module's version and date and the faulting thread's stack (dumps analysed before 1.3; read only)", C.AnalyseAll); an.IsEnabled = !C.Busy; }
            sp.Children.Add(Header("Crash dumps", "Windows' small memory dumps, copied to Hallow Doctor's folder and analysed with Microsoft's debugging tools (read only).", copy, an));

            // cdb + symbols
            var tool = new StackPanel(); tool.Children.Add(Ui.Label("ANALYSIS TOOL"));
            if (st.CdbPath != null)
            {
                tool.Children.Add(Note("circle-check", "#6ED28C", "Microsoft's Debugging Tools (cdb.exe) are installed."));
                tool.Children.Add(Note(st.SymbolDownload ? "download" : "lock", "#8F88A0", st.SymbolDownload ? "Symbols: the first analysis downloads Microsoft's public symbols into Hallow Doctor's folder the first time (a few hundred MB, from Microsoft only). Turn it off in Settings to stay offline - function names may then be missing, module names still work." : "Symbols: local only (download is off in Settings). Function names may be missing; module names still work."));
            }
            else
            {
                tool.Children.Add(Note("triangle-exclamation", "#FFB060", "cdb.exe isn't installed, so dumps can be copied but not analysed yet. Hallow Doctor doesn't download it for you."));
                var t = CodeBox(NextSteps.CdbHelp); tool.Children.Add(t);
                var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                row.Children.Add(Ui.Ghost("Copy the app installer command", "Copies the Windows app installer command to the clipboard - paste it in a terminal yourself", () => { try { Clipboard.SetText("winget install --id Microsoft.WindowsSDK.10.0.26100 --override \"/features OptionId.WindowsDesktopDebuggers /quiet\""); C.Say("Copied. Paste it in a terminal (Windows asks for admin), then press Refresh here."); } catch { } }));
                var rf = Ui.Ghost("Refresh", "Look for cdb.exe again", C.Refresh); rf.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(rf);
                tool.Children.Add(row);
            }
            sp.Children.Add(Ui.Card(tool));

            // the list
            var list = new StackPanel(); list.Children.Add(Ui.Label("DUMPS (" + st.DumpFiles.Count + ")"));
            if (st.DumpFiles.Count == 0)
                list.Children.Add(WrapMuted(st.F.BlueScreens > 0 ? "None copied yet. \"Copy crash dumps\" asks for admin once and copies them from C:\\Windows\\Minidump - Hallow Doctor asks for admin only when you click." : "No dumps copied. Windows writes one per blue screen."));
            bool first = true;
            foreach (var name in st.DumpFiles.OrderByDescending(n => { var d = st.Dumps.FirstOrDefault(x => x.DumpFile == n); return d != null && d.CrashTime.HasValue ? d.CrashTime.Value : DateTime.MinValue; }).ThenByDescending(n => n))
            {
                if (!first) list.Children.Add(Line()); first = false;
                var d = st.Dumps.FirstOrDefault(x => x.DumpFile.Equals(name, StringComparison.OrdinalIgnoreCase));
                list.Children.Add(DumpRow(name, d));
            }
            sp.Children.Add(Ui.Card(list));

            // v1.3: no small dumps, but Windows kept a kernel / full memory dump: offer it (size, warning) - copied only on click
            if (!st.HasMinidumps && st.MemDump != null) sp.Children.Add(MemDumpCard(st.MemDump));

            var sel = st.Dumps.FirstOrDefault(x => x.DumpFile == SelectedDump);
            if (sel != null) sp.Children.Add(DumpDetail(sel));
            return Scroller(sp);
        }
        UIElement MemDumpCard(MemDumpInfo m)
        {
            var sp = new StackPanel(); sp.Children.Add(Ui.Label("MEMORY DUMP"));
            if (m.Copied) sp.Children.Add(Note("circle-check", "#6ED28C", "Windows' memory dump from " + Fmt.When(m.Written) + " is copied (" + m.Name + ", " + Fmt.Size(m.Size) + "). It stays on this PC - never share it."));
            else
            {
                sp.Children.Add(Wrap("No small crash dumps are copied, but Windows kept a memory dump: C:\\Windows\\MEMORY.DMP, " + Fmt.Size(m.Size) + ", written " + Fmt.When(m.Written) + ". Small dumps are quicker - try \"Copy crash dumps\" first; if there are none, Hallow Doctor can copy this one and analyse it the same way.", "Text"));
                var w = Note("triangle-exclamation", "#FFB060", "It's large - copying needs " + Fmt.Size(m.Size) + " of free space. " + MemDumpInfo.Warning); ((FrameworkElement)w).Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(w);
                var b = Ui.Btn("Copy the memory dump...", "Asks first (size, warning), then asks for admin once and copies MEMORY.DMP to Hallow Doctor's own folder. Nothing else is changed.", () => C.CopyMemoryDump(this));
                b.IsEnabled = !C.Busy; b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(b);
            }
            return Ui.Card(sp);
        }
        UIElement Note(string icon, string hex, string text)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var i = Ic(icon, 14, Pal.B(hex)); i.VerticalAlignment = VerticalAlignment.Top; i.Margin = new Thickness(0, 2, 0, 0); g.Children.Add(i);
            var t = Wrap(text, "Text"); Grid.SetColumn(t, 1); g.Children.Add(t);
            return g;
        }
        UIElement DumpRow(string name, DumpAnalysis d)
        {
            var g = new Grid { Cursor = d != null ? Cursors.Hand : null, Background = Brushes.Transparent };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bool sel = d != null && SelectedDump == d.DumpFile;
            g.Children.Add(Ic("file-lines", 15, sel ? Accent.Brush : Ui.Res("Muted")));
            var mid = new StackPanel(); Grid.SetColumn(mid, 1);
            var top = new WrapPanel();
            if (d != null && d.Ok)
            {
                top.Children.Add(T(d.CrashTime.HasValue ? Fmt.When(d.CrashTime) : name, 13, "Text", FontWeights.SemiBold));
                var cc = CodeChip(Bugchecks.Hex(d.Code)); cc.Margin = new Thickness(8, 0, 8, 0); top.Children.Add(cc);
                top.Children.Add(T(d.BugcheckName ?? d.Info.Name, 12, "Muted", FontWeights.Normal));
                mid.Children.Add(top);
                mid.Children.Add(WrapMuted(name + " \u00B7 crashed in " + (d.FaultModule ?? "?") + (d.ProcessName != null ? " \u00B7 while " + d.ProcessName + " was running" : "")));
            }
            else
            {
                top.Children.Add(T(name, 13, "Text", FontWeights.SemiBold)); mid.Children.Add(top);
                mid.Children.Add(WrapMuted(d != null ? d.Error : C.St.CdbPath == null ? "Not analysed - needs cdb.exe." : "Not analysed yet."));
            }
            g.Children.Add(mid);
            if (d != null && d.Ok)
            {
                var b = Ui.Ghost(sel ? "Hide" : "Details", null, () => { SelectedDump = sel ? null : d.DumpFile; Rebuild(); }); b.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(b, 2); g.Children.Add(b);
            }
            return g;
        }
        UIElement DumpDetail(DumpAnalysis d)
        {
            var sp = new StackPanel();
            var head = new WrapPanel(); head.Children.Add(CodeChip(Bugchecks.Hex(d.Code)));
            var hn = T(d.BugcheckName ?? d.Info.Name, 15, "Text", FontWeights.SemiBold); hn.Margin = new Thickness(10, 0, 0, 0); head.Children.Add(hn);
            sp.Children.Add(head);
            var pw = Wrap(d.Info.Plain + " " + d.Info.Causes, "Text"); pw.Margin = new Thickness(0, 8, 0, 10); sp.Children.Add(pw);
            sp.Children.Add(Row("Crashed", d.CrashTime.HasValue ? Fmt.When(d.CrashTime) + (d.Uptime != null ? " (after " + d.Uptime + " running)" : "") : "-"));
            var fmInfo = d.FaultModule == null ? null : Modules.Classify(d.FaultModule, d.ImageName, C.Src.Facts);
            sp.Children.Add(Row("Crashed in", (d.FaultModule ?? "-") + (d.ImageName != null ? " (" + d.ImageName + ")" : "") + (fmInfo != null ? (fmInfo.Windows ? " - part of Windows" : " - third-party: " + fmInfo.Vendor) : "")));
            sp.Children.Add(Row("Function", d.SymbolName ?? "-"));
            sp.Children.Add(Row("Process", d.ProcessName == null ? "-" : d.ProcessName + (d.ProcessName == "System" ? " (Windows itself)" : " (was running; rarely the cause of a blue screen)")));
            sp.Children.Add(Row("Failure bucket", d.FailureBucket ?? "-"));
            if (d.Args.Length == 4) sp.Children.Add(Row("Parameters", string.Join("  ", d.Args)));
            sp.Children.Add(Row("Dump", d.DumpFile + (d.MiniDump ? " (small memory dump)" : "")));
            if (d.StackTop.Count > 0)
            {
                var l = Ui.Label("TOP OF THE STACK"); l.Margin = new Thickness(0, 12, 0, 2); sp.Children.Add(l);
                sp.Children.Add(CodeBox(string.Join("\n", d.StackTop.Take(8))));
                if (!d.Symbolized) sp.Children.Add(Ui.Small("Without symbols the function names are missing; module names still count."));
            }
            // v1.3: more from the debugger - the blamed module's version / date / maker, the faulting thread's own stack
            if (d.More != null)
            {
                var ml = Ui.Label("MORE FROM THE DEBUGGER"); ml.Margin = new Thickness(0, 14, 0, 4); sp.Children.Add(ml);
                if (d.More.Module != null)
                {
                    var lm = d.Loaded.FirstOrDefault(x => x.Name.Equals(d.More.Module.Name, StringComparison.OrdinalIgnoreCase));
                    sp.Children.Add(Row("Blamed module", CdbMore.ModuleWords(d.More.Module, Modules.Classify(d.More.Module.Name, d.More.Module.Image ?? (lm != null ? lm.Image : d.ImageName), C.Src.Facts))));
                }
                foreach (var t in new[] { d.More.Context, d.More.Thread })
                {
                    if (t == null) continue;
                    var tr = Row(t.Source == "!thread" ? "Faulting thread" : t.Source == ".trap" ? "At the trap frame" : "At the exception", CdbMore.ThreadWords(t, d, C.Src.Facts, false)); ((FrameworkElement)tr).Margin = new Thickness(0, 8, 0, 2); sp.Children.Add(tr);
                    if (t.Frames.Count > 0) sp.Children.Add(CodeBox(string.Join("\n", t.Frames.Take(8))));
                }
                if (d.More.Thread != null) sp.Children.Add(Ui.Small("!analyze showed only the blue screen's own stack for this crash, so Hallow Doctor also asked for the faulting thread's stack."));
            }
            else if (!d.MoreRead && CdbMore.Commands(d) != null && C.St.CdbPath != null)
                sp.Children.Add(Ui.Small("More from the debugger (the blamed module's version and date, the faulting thread's stack) comes with \"Read more details\" at the top."));
            var third = d.Loaded.Select(m => Modules.Classify(m.Name, m.Image, C.Src.Facts)).Where(m => !m.Windows).OrderByDescending(m => m.Risk).ThenBy(m => m.Image, StringComparer.OrdinalIgnoreCase).ToList();
            var tl = Ui.Label("THIRD-PARTY DRIVERS LOADED (" + third.Count + " of " + d.Loaded.Count + " modules)"); tl.Margin = new Thickness(0, 14, 0, 6); sp.Children.Add(tl);
            sp.Children.Add(ModChips(third));
            var loadedKeys = new HashSet<string>(d.Loaded.Select(m => Modules.Key(m.Image)));
            var un = d.Unloaded.Select(u => Modules.Classify(u, u, C.Src.Facts)).Where(m => !m.Windows && !loadedKeys.Contains(m.Key)).ToList();
            if (un.Count > 0)
            {
                var ul = Ui.Label("RECENTLY UNLOADED THIRD-PARTY (" + un.Count + ")"); ul.Margin = new Thickness(0, 10, 0, 6); sp.Children.Add(ul);
                sp.Children.Add(ModChips(un));
                sp.Children.Add(Ui.Small("Drivers that were loaded earlier in this Windows session and unloaded before the crash - anti-cheat drivers come and go with games."));
            }
            var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var again = Ui.Ghost("Analyse again", "Analyse this dump again (e.g. after turning symbols on)", () => { foreach (var f in new[] { Cdb.CacheFile(d.DumpFile), Cdb.MoreFile(d.DumpFile) }) try { if (!C.SnapMode && !Paths.TestMode && File.Exists(f)) File.Delete(f); } catch { } C.Analyse(d.DumpFile); });
            again.IsEnabled = !C.Busy && C.St.CdbPath != null; row.Children.Add(again);
            sp.Children.Add(row);
            return Ui.Card(sp);
        }
        UIElement ModChips(List<ModInfo> mods)
        {
            var wp = new WrapPanel();
            foreach (var m in mods)
            {
                var c = m.Risk >= 3 ? "#E05A64" : m.Risk == 2 ? "#FFB060" : m.Risk == 1 ? "#A98BE0" : "#8F88A0";
                var bg = m.Risk >= 3 ? "#E05A64" : m.Risk == 2 ? "#E0A030" : m.Risk == 1 ? "#A98BE0" : "#8F88A0";
                var chip = Chip(m.Image + (m.OnDisk == false ? " (gone)" : ""), c, bg, 0x24); chip.Margin = new Thickness(0, 0, 6, 6);
                chip.ToolTip = m.Vendor + " - " + m.CategoryText;
                wp.Children.Add(chip);
            }
            if (mods.Count == 0) wp.Children.Add(WrapMuted("None."));
            return wp;
        }

        // ================================================================ Patterns
        UIElement PatternsPage()
        {
            var sp = PageStack(); var p = C.St.P;
            sp.Children.Add(Header("Patterns", "What the analysed crashes have in common" + (p.Dumps > 0 ? " (" + Fmt.Count(p.Dumps, "dump") + ")" : "") + ". Honest words: \"likely\" is a strong pattern, not proof."));
            foreach (var v in p.Verdicts)
            {
                var vs = new StackPanel();

                var tt = new TextBlock { Text = v.Title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                var hold = new DockPanel(); var cchip = ConfChip(v.Confidence); cchip.VerticalAlignment = VerticalAlignment.Top; cchip.Margin = new Thickness(0, 2, 0, 0); DockPanel.SetDock(cchip, Dock.Left); hold.Children.Add(cchip); hold.Children.Add(tt);
                vs.Children.Add(hold);
                var body = Wrap(v.Body, "Text"); body.Margin = new Thickness(0, 8, 0, 0); vs.Children.Add(body);
                sp.Children.Add(Ui.Card(vs));
            }
            // v1.2: the newest crash next to the earlier ones (with the changes you marked)
            if (p.Latest != null && !p.Latest.First)
            {
                var cmp = CrashCompare.For(p.Latest.Crash, C.St.F, C.St.Dumps, C.Src.Facts, C.St.Changes);
                var ls = new StackPanel(); ls.Children.Add(Ui.Label("THE NEWEST CRASH, COMPARED (" + Fmt.When(cmp.Crash.Time).ToUpperInvariant() + ")"));
                CompareLines(ls, cmp.Lines);
                sp.Children.Add(Ui.Card(ls));
            }
            if (p.Dumps == 0) return Scroller(sp);
            if (p.Stack.Count > 0) sp.Children.Add(SuspectCard("ON THE CRASHING STACK", "Third-party code that was running when Windows crashed, or was named as the faulting module.", p.Stack, false, 0));
            sp.Children.Add(SuspectCard("LOADED IN EVERY CRASH (" + p.Every.Count + ")", "Third-party drivers present in all " + Fmt.Count(p.Every.Count > 0 ? p.Every[0].Of : p.Dumps, "analysed crash") + ". Most PCs have many of these - the coloured kinds are the usual troublemakers.", p.Every, !ShowAllEvery, 8, () => { ShowAllEvery = !ShowAllEvery; Rebuild(); }, ShowAllEvery));
            if (p.UnloadedEvery.Count > 0) sp.Children.Add(SuspectCard("RECENTLY UNLOADED IN EVERY CRASH", "Loaded and unloaded again before each crash (typical for anti-cheat that starts with a game).", p.UnloadedEvery, false, 0));
            if (p.RecentInstalls.Count > 0) sp.Children.Add(SuspectCard("INSTALLED IN THE 2 WEEKS BEFORE THE FIRST CRASH", "From Windows' service install log (event 7045).", p.RecentInstalls, false, 0));
            if (p.Sometimes.Count > 0) sp.Children.Add(SuspectCard("LOADED IN SOME CRASHES ONLY (" + p.Sometimes.Count + ")", "Less likely to be the cause of every crash - but not ruled out.", p.Sometimes, !ShowAllSometimes, 5, () => { ShowAllSometimes = !ShowAllSometimes; Rebuild(); }, ShowAllSometimes));
            if (p.Aged.Count > 0) sp.Children.Add(AgeCard(p));
            return Scroller(sp);
        }
        static Border OldChip() { return Chip("Old driver", "#FFB060", "#E0A030", 0x2A); }
        // v1.3: driver age - third-party drivers seen in the crashes with their date on this PC, oldest first
        UIElement AgeCard(PatternResult p)
        {
            var sp = new StackPanel(); sp.Children.Add(Ui.Label("DRIVER AGE (" + p.Aged.Count + (p.OldDrivers.Count > 0 ? ", " + p.OldDrivers.Count + " OLD" : "") + ")"));
            var s = WrapMuted("Third-party drivers seen in the crashes, with their date on this PC (from the driver package Windows installed, else the file). Dated more than " + DriverAges.OldYears + " years ago = old: worth looking for a newer version."); s.Margin = new Thickness(0, -4, 0, 8); sp.Children.Add(s);
            bool first = true;
            foreach (var x in p.Aged.Take(ShowAllAges ? 100 : 8))
            {
                if (!first) sp.Children.Add(new Border { Height = 6 }); first = false;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var left = new StackPanel();
                var top = new WrapPanel();
                var nm = T(x.Info.Image, 12.5, "Text", FontWeights.SemiBold); nm.FontFamily = new FontFamily("Cascadia Mono, Consolas"); top.Children.Add(nm);
                top.Children.Add(T("  " + x.Info.Vendor + (x.Info.Category == "anticheat" && x.Info.Vendor.IndexOf("anti-cheat", StringComparison.OrdinalIgnoreCase) < 0 ? " (anti-cheat)" : ""), 12.5, "Muted", FontWeights.Normal));
                left.Children.Add(top);
                var w = WrapMuted(DriverAges.Words(x.Age, Fmt.Now) + (x.Age.From != null ? " · from the " + x.Age.From : "") + (x.Info.Category == "anticheat" ? " · anti-cheat: information only" : "")); w.Margin = new Thickness(0, 1, 12, 0); left.Children.Add(w);
                g.Children.Add(left);
                if (x.Old) { var oc = OldChip(); oc.VerticalAlignment = VerticalAlignment.Top; Grid.SetColumn(oc, 1); g.Children.Add(oc); }
                sp.Children.Add(g);
            }
            if (p.Aged.Count > 8) { var b = Ui.Ghost(ShowAllAges ? "Show fewer" : "Show all " + p.Aged.Count, null, () => { ShowAllAges = !ShowAllAges; Rebuild(); }); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(b); }
            return Ui.Card(sp);
        }
        UIElement SuspectCard(string title, string sub, List<Suspect> list, bool limit, int max) { return SuspectCard(title, sub, list, limit, max, null, false); }
        UIElement SuspectCard(string title, string sub, List<Suspect> list, bool limit, int max, Action toggle, bool expanded)
        {
            var sp = new StackPanel(); sp.Children.Add(Ui.Label(title));
            var s = WrapMuted(sub); s.Margin = new Thickness(0, -4, 0, 8); sp.Children.Add(s);
            var show = limit && max > 0 ? list.Take(max).ToList() : list;
            bool first = true; var told = new HashSet<string>();
            foreach (var x in show) { if (!first) sp.Children.Add(Line()); first = false; sp.Children.Add(SuspectRow(x, told.Add(x.Info.Vendor))); }
            if (list.Count == 0) sp.Children.Add(WrapMuted("None."));
            if (toggle != null && list.Count > max) { var b = Ui.Ghost(expanded ? "Show fewer" : "Show all", null, toggle); b.Content = expanded ? "Show fewer" : "Show all " + list.Count; b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(b); }
            return Ui.Card(sp);
        }
        UIElement SuspectRow(Suspect x, bool about)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel();
            var top = new WrapPanel();
            var nm = T(x.Info.Image, 13, "Text", FontWeights.SemiBold); nm.FontFamily = new FontFamily("Cascadia Mono, Consolas"); nm.FontSize = 12.5; top.Children.Add(nm);
            var vd = T("  " + x.Info.Vendor, 12.5, "Muted", FontWeights.Normal); top.Children.Add(vd);
            left.Children.Add(top);
            var facts = new List<string>();
            if (x.OnStack > 0) facts.Add("on the stack in " + x.OnStack + " of " + x.Of);
            if (x.Loaded > 0) facts.Add("loaded in " + x.Loaded + " of " + x.Of);
            if (x.Unloaded > 0) facts.Add("recently unloaded in " + x.Unloaded + " of " + x.Of);
            if (x.Installed != null) facts.Add("installed " + Fmt.When(x.Installed.Time));
            if (x.Info.OnDisk == false) facts.Add("not on this PC any more");
            if (x.Age != null && x.Age.Date.HasValue) facts.Add(DriverAges.Words(x.Age, Fmt.Now));   // v1.3
            var fl = WrapMuted(string.Join(" \u00B7 ", facts)); fl.Margin = new Thickness(0, 2, 12, 0); left.Children.Add(fl);
            if (about && x.Info.Risk >= 2 && x.Info.About != null) { var ab = Wrap(x.Info.About, "Text"); ab.FontSize = 12; ab.Margin = new Thickness(0, 4, 12, 0); left.Children.Add(ab); }
            if (about && x.Info.Category == "anticheat") { var ac = Wrap("Information only: Hallow Doctor never removes, disables or touches anti-cheat or game files.", "Muted"); ac.FontSize = 12; ac.Margin = new Thickness(0, 4, 12, 0); left.Children.Add(ac); }
            g.Children.Add(left);
            var chips = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            chips.Children.Add(RiskChip(x.Info));
            if (x.Old) { var oc = OldChip(); oc.HorizontalAlignment = HorizontalAlignment.Right; oc.Margin = new Thickness(0, 4, 0, 0); chips.Children.Add(oc); }
            Grid.SetColumn(chips, 1); g.Children.Add(chips);
            return g;
        }

        // ================================================================ Health
        UIElement HealthPage()
        {
            var sp = PageStack(); var h = C.St.H; var f = C.St.F;
            sp.Children.Add(Header("Health", "Read-only checks of the parts behind most crashes. Nothing is changed.", Ui.Ghost("Refresh", "Read everything again (F5)", C.Refresh)));
            if (h == null) { sp.Children.Add(Wrap(C.Loading ? "Reading..." : "Not read yet.", "Muted")); return Scroller(sp); }

            // memory
            var mem = new StackPanel(); mem.Children.Add(CardTitle("memory", "Memory (RAM)"));
            mem.Children.Add(Wrap(HealthParse.RamWords(h.Ram), "Text"));
            if (h.Ram != null) { var hint = WrapMuted(HealthParse.ProfileHint(h.Ram)); hint.Margin = new Thickness(0, 4, 0, 0); mem.Children.Add(hint); }
            mem.Children.Add(Line());
            var mt = f.LastMemTest;
            mem.Children.Add(Note(mt == null ? "circle-question" : mt.Passed == true ? "circle-check" : mt.Passed == false ? "circle-xmark" : "circle-question", mt == null ? "#8F88A0" : mt.Passed == true ? "#6ED28C" : mt.Passed == false ? "#E05A64" : "#8F88A0",
                mt == null ? "Windows Memory Diagnostic: no result in the event log." : "Windows Memory Diagnostic " + (mt.Passed == true ? "passed" : mt.Passed == false ? "found errors" + (mt.BadPages > 0 ? " (" + Fmt.Count(mt.BadPages, "bad page") + ")" : "") : "finished (" + mt.Result + ")") + " on " + Fmt.When(mt.Time) + ". It's a basic test - MemTest86 overnight is stronger."));
            var mb = Ui.Btn("Schedule memory test", "Opens Windows Memory Diagnostic - Windows asks for admin and you choose when to restart", () => C.ScheduleMemTest(this)); mb.HorizontalAlignment = HorizontalAlignment.Left; mb.Margin = new Thickness(0, 8, 0, 0); mem.Children.Add(mb);
            sp.Children.Add(Ui.Card(mem));

            // BIOS
            var bios = new StackPanel(); bios.Children.Add(CardTitle("microchip", "BIOS"));
            if (h.Bios == null) bios.Children.Add(WrapMuted("Couldn't read the BIOS version."));
            else
            {
                bios.Children.Add(Row("Version", h.Bios.Version));
                bios.Children.Add(Row("Released", h.Bios.Date.HasValue ? Fmt.Date(h.Bios.Date) + " (" + Fmt.Ago(h.Bios.Date) + ")" : "-"));
                if (h.Bios.Board != null) bios.Children.Add(Row("Board", h.Bios.Board));
                var v = h.BiosOld ? Note("triangle-exclamation", "#FFB060", "More than a year old - a BIOS update often fixes memory (EXPO/XMP) stability. Get it from the board maker's support page.") : Note("circle-check", "#6ED28C", "Recent enough.");
                bios.Children.Add(v);
            }
            sp.Children.Add(Ui.Card(bios));

            // disks
            var dk = new StackPanel(); dk.Children.Add(CardTitle("hard-drive", "Disks"));
            bool firstDisk = true; var matched = new List<SmartDisk>();
            foreach (var d in h.Disks)
            {
                if (!firstDisk) dk.Children.Add(Line()); firstDisk = false;
                var sm = SmartParse.For(d, C.St.Smart);   // v1.3: SATA SMART, if it was read
                var top = new DockPanel();
                var ch = d.Warning || (sm != null && sm.Warning) ? Chip("Check it", "#FFB060", "#E0A030", 0x2A) : Chip(d.Health == "Unknown" ? "Unknown" : "Healthy", d.Health == "Unknown" ? "#8F88A0" : "#6ED28C", d.Health == "Unknown" ? "#8F88A0" : "#6ED28C", 0x24);
                DockPanel.SetDock(ch, Dock.Right); top.Children.Add(ch);
                top.Children.Add(T(d.Model, 13, "Text", FontWeights.SemiBold));
                dk.Children.Add(top);
                dk.Children.Add(WrapMuted(d.Bus + (d.Media != null ? " " + d.Media : "") + " \u00B7 " + Fmt.Size(d.Size) + " \u00B7 from " + d.Source));
                var w = Wrap(HealthParse.DiskWords(d), "Text"); w.Margin = new Thickness(0, 3, 0, 0); dk.Children.Add(w);
                if (sm != null) { matched.Add(sm); dk.Children.Add(SmartLine(sm, false)); }
                else if (d.CountersNeedAdmin && d.Source == "Windows storage health") { var n = Ui.Small("Temperature and wear: Windows only lets administrators read these counters for this drive" + (IsSata(d) ? " - \"Read SATA SMART\" below reads its sector counters with one admin prompt." : " (run Hallow Doctor as administrator to see them).")); dk.Children.Add(n); }
            }
            if (h.Disks.Count == 0) dk.Children.Add(WrapMuted("Couldn't read the disks."));
            // v1.3: SATA SMART - reallocated / pending / uncorrectable sectors, admin only, read by the helper when you click
            var sr = C.St.Smart;
            if (sr != null) foreach (var x in sr.Disks.Where(x => !matched.Contains(x))) { dk.Children.Add(Line()); dk.Children.Add(T(x.Model, 13, "Text", FontWeights.SemiBold)); dk.Children.Add(SmartLine(x, true)); }
            if (h.Disks.Any(IsSata) || sr != null)
            {
                var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
                var rb = Ui.Btn(sr == null ? "Read SATA SMART..." : "Read SMART again", "One admin prompt: Hallow Doctor's helper reads the SATA drives' SMART counters (reallocated, pending, uncorrectable sectors). It only reads - nothing is sent to or changed on the drives.", C.ReadSmart);
                rb.IsEnabled = !C.Busy; rb.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(rb, Dock.Left); row.Children.Add(rb);
                var when = Muted(sr == null ? "Reallocated, pending and uncorrectable sectors - Windows only shows them to administrators." : "Read " + Fmt.When(ParseTime(sr.Read)) + (sr.Problem != null ? " - " + sr.Problem : "")); when.Margin = new Thickness(12, 0, 0, 0); when.TextWrapping = TextWrapping.Wrap; when.TextTrimming = TextTrimming.None;
                row.Children.Add(when);
                dk.Children.Add(row);
            }
            sp.Children.Add(Ui.Card(dk));

            // hardware errors + reliability, side by side
            var whea = new StackPanel(); whea.Children.Add(CardTitle("bolt", "Hardware errors (WHEA)"));
            if (f.Whea.Count == 0) whea.Children.Add(Note("circle-check", "#6ED28C", "None logged in the last " + C.S.DaysBack + " days."));
            else
            {
                whea.Children.Add(Note(f.Whea.Any(x => x.Fatal) ? "circle-xmark" : "triangle-exclamation", f.Whea.Any(x => x.Fatal) ? "#E05A64" : "#FFB060", (f.Whea.Any(x => x.Fatal) ? f.Whea.Count(x => x.Fatal) + " fatal, " : "None fatal, ") + f.Whea.Count(x => !x.Fatal) + " corrected; last " + Fmt.When(f.Whea.Max(x => x.Time)) + "."));
                // v1.3: decoded from each event's error record - which part, where, corrected or fatal
                foreach (var g in f.Whea.GroupBy(x => x.Plain).OrderByDescending(k => k.Count()).Take(5)) { var gl = WrapMuted(g.Count() + " x " + g.Key); gl.Margin = new Thickness(26, 2, 0, 0); whea.Children.Add(gl); }
                foreach (var line in WheaDecode.Summary(f.Whea)) { var sl = Wrap(line, "Text"); sl.Margin = new Thickness(26, 8, 0, 0); whea.Children.Add(sl); }
            }
            bool wheaWide = f.Whea.Any(x => x.Decoded);
            var rel = new StackPanel(); rel.Children.Add(CardTitle("gauge", "Reliability Monitor"));
            if (h.Stability.HasValue)
            {
                var num = new TextBlock { Text = h.Stability.Value.ToString("0.0", CultureInfo.InvariantCulture) + " / 10", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text") };
                rel.Children.Add(num);
                rel.Children.Add(WrapMuted("Windows' own stability index (" + Fmt.When(h.StabilityTime) + "). Each crash pulls it down; it climbs back over crash-free days. Its history is on the Crashes page, next to the timeline."));
            }
            else rel.Children.Add(WrapMuted(StabilityHistory.Words(h.StabilityRead, h.StabilityHistory, null, DateTime.MinValue, DateTime.MaxValue)));   // 1.5: says plainly when Windows has no data
            if (wheaWide) { sp.Children.Add(Ui.Card(whea)); sp.Children.Add(Ui.Card(rel)); }   // v1.3: the decoded details get the full width
            else
            {
                var two = new Grid { Margin = new Thickness(0, 0, 0, 0) };
                two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var c1 = Ui.Card(whea); var c2 = Ui.Card(rel); Grid.SetColumn(c2, 2); two.Children.Add(c1); two.Children.Add(c2);
                sp.Children.Add(two);
            }

            // recent driver installs
            var dr = new StackPanel(); dr.Children.Add(CardTitle("puzzle-piece", "Kernel drivers installed in the last 30 days"));
            var recent = f.Drivers.Where(x => x.Kernel && x.Time >= Fmt.Now.AddDays(-30)).GroupBy(x => x.ImageFile, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderBy(x => x.Time).First()).OrderByDescending(x => x.Time).ToList();
            if (recent.Count == 0) dr.Children.Add(WrapMuted("None."));
            foreach (var x in recent.Take(14))
            {
                var mi = Modules.Classify(Modules.Key(x.ImageFile), x.ImageFile, C.Src.Facts);
                var r = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var dt = Muted(Fmt.When(x.Time)); DockPanel.SetDock(dt, Dock.Right); r.Children.Add(dt);
                var nm = T(x.ImageFile, 12.5, "Text", FontWeights.SemiBold); nm.FontFamily = new FontFamily("Cascadia Mono, Consolas"); nm.FontSize = 12; DockPanel.SetDock(nm, Dock.Left); r.Children.Add(nm);
                r.Children.Add(T("   " + (mi.Windows ? "Windows" : mi.Vendor), 12, "Muted", FontWeights.Normal));
                dr.Children.Add(r);
            }
            if (recent.Count > 14) dr.Children.Add(Ui.Small("and " + (recent.Count - 14) + " more."));
            sp.Children.Add(Ui.Card(dr));
            return Scroller(sp);
        }
        static bool IsSata(DiskInfo d) { return d.Bus == "SATA" || d.Bus == "ATA"; }
        static DateTime? ParseTime(string s) { DateTime t; return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : (DateTime?)null; }
        UIElement SmartLine(SmartDisk s, bool loose)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            sp.Children.Add(Note(s.Warning ? "triangle-exclamation" : "circle-check", s.Warning ? "#FFB060" : "#6ED28C", "SMART: " + SmartParse.Words(s) + "."));
            var adv = SmartParse.Advice(s); if (adv != null) { var a = Ui.Small(adv); a.Margin = new Thickness(26, 0, 0, 0); sp.Children.Add(a); }
            return sp;
        }
        static UIElement CardTitle(string icon, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var i = Ic(icon, 15, Ui.Res("Muted")); i.Margin = new Thickness(0, 0, 9, 0); sp.Children.Add(i);
            sp.Children.Add(T(text, 14, "Text", FontWeights.SemiBold));
            return sp;
        }

        // ================================================================ v1.4: Event log - "What Windows noticed"
        // Errors and warnings from Windows' event logs, grouped (Noticed.cs). The messages are shown here only - never in status.json or
        // the pipe. Click a line for what it means, what you can do, the newest message and every time it happened.
        public string EvOpen, EvSearch = ""; public bool EvShowAll; bool evSearchFocused;
        StackPanel evList;
        UIElement EventsPage()
        {
            var sp = PageStack(); var ev = C.Ev;
            var export = AccentBtn("Export summary...", "Save a plain-text summary where you choose (nothing is uploaded)", ExportEvents); export.IsEnabled = ev.Read;
            var refresh = Ui.Ghost("Refresh", "Read the event logs again - only what's new (F5)", C.ReadNoticed); refresh.IsEnabled = !ev.Loading;
            sp.Children.Add(Header("What Windows noticed", "Errors and warnings from Windows' event logs, grouped and in plain words. Read only - nothing is cleared or changed, and the messages stay on this PC.", refresh, export));
            var now = ev.At ?? (C.SnapMode ? Fmt.Now : DateTime.Now);
            int imp = ev.Important, noise = ev.Groups.Count(g => g.Noise), errs = ev.Groups.Where(g => g.Level >= 1 && g.Level <= 2).Sum(g => g.Count);
            sp.Children.Add(Tiles(
                Tile(ev.Read ? imp.ToString() : "-", "Worth a look", ev.Read ? (imp == 0 ? "nothing that needs you" : "explained below, most serious first") : "not read yet", "triangle-exclamation", Pal.B("#FFB060")),
                Tile(ev.Read ? errs.ToString("N0", CultureInfo.InvariantCulture) : "-", "Errors", ev.Read ? "critical and error events in " + Noticed.RangeWords(ev.Days).ToLowerInvariant() : "", "circle-xmark", Pal.B("#E05A64")),
                Tile(ev.Read ? noise.ToString() : "-", "Harmless", "Windows logs these often", "circle-check", Ui.Res("Muted"))));

            // the filters: range, important only / everything, search
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var d in new[] { 1, 7, 30 })
            {
                var dd = d; var p = Pill(d == 1 ? "24 hours" : d + " days", C.NoticedDays == d, () => { if (C.NoticedDays != dd) C.SetNoticedDays(dd); else Rebuild(); });
                p.Margin = new Thickness(0, 0, 4, 8); bar.Children.Add(p);
            }
            bar.Children.Add(new Border { Width = 14 });
            var io = Pill("Important only", !C.S.NoticedEverything, () => C.SetNoticedEverything(false)); io.Margin = new Thickness(0, 0, 4, 8); bar.Children.Add(io);
            var all = Pill("Everything", C.S.NoticedEverything, () => C.SetNoticedEverything(true)); all.Margin = new Thickness(0, 0, 14, 8); bar.Children.Add(all);
            var hold = new Grid { Width = 250, Margin = new Thickness(0, 0, 0, 8) };
            var box = new TextBox { Style = Ui.St("Search"), Text = EvSearch, FontSize = 12.5 };
            System.Windows.Automation.AutomationProperties.SetName(box, "Search the events");
            var mag = Ic("magnifying-glass", 13, Ui.Res("Muted")); mag.HorizontalAlignment = HorizontalAlignment.Left; mag.Margin = new Thickness(13, 0, 0, 0); mag.IsHitTestVisible = false;
            var hint = new TextBlock { Text = "Search names, sources, messages", Foreground = Ui.Res("Muted"), FontSize = 12.5, Margin = new Thickness(35, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Visibility = EvSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed };
            box.TextChanged += (o, e) => { EvSearch = box.Text; hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FillEvents(); };
            box.GotKeyboardFocus += (o, e) => evSearchFocused = true; box.LostKeyboardFocus += (o, e) => evSearchFocused = false;
            box.KeyDown += (o, e) => { if (e.Key == Key.Escape && box.Text.Length > 0) { box.Text = ""; e.Handled = true; } };
            if (evSearchFocused) box.Loaded += (o, e) => { box.Focus(); box.CaretIndex = box.Text.Length; };   // a redraw (progress) keeps typing going
            hold.Children.Add(box); hold.Children.Add(mag); hold.Children.Add(hint);
            bar.Children.Add(hold);
            sp.Children.Add(bar);

            evList = new StackPanel(); sp.Children.Add(evList); FillEvents();
            return Scroller(sp);
        }
        static ToggleButton Pill(string text, bool on, Action click)
        {
            var b = new ToggleButton { Content = text, Style = Ui.St("Pill"), IsChecked = on };
            b.Click += (s, e) => click();
            return b;
        }
        // only the list is redrawn while typing a search or opening a line (the search box keeps its focus)
        void FillEvents()
        {
            if (evList == null) return;
            evList.Children.Clear();
            var ev = C.Ev; var now = ev.At ?? (C.SnapMode ? Fmt.Now : DateTime.Now);
            if (!ev.Read)
            {
                var w = new StackPanel(); w.Children.Add(Ui.Heading(ev.Loading ? "Reading Windows' event logs..." : "Not read yet"));
                w.Children.Add(WrapMuted(ev.Loading ? "System, Application and a few more logs - newest first, in the background." : "Press Refresh to read the event logs."));
                if (ev.Error != null) w.Children.Add(Ui.Small(ev.Error));
                evList.Children.Add(Ui.Card(w)); return;
            }
            var shown = Noticed.Filter(ev.Groups, !C.S.NoticedEverything, EvSearch);
            var card = new StackPanel();
            if (shown.Count == 0)
            {
                card.Children.Add(Ui.Heading(EvSearch.Trim().Length > 0 ? "Nothing matches \"" + EvSearch.Trim() + "\"" : C.S.NoticedEverything ? "No errors or warnings" : "Nothing worth a look"));
                var hidden = ev.Groups.Count - Noticed.Filter(ev.Groups, true, "").Count;
                card.Children.Add(WrapMuted(EvSearch.Trim().Length > 0 ? "Try another word, or \"Everything\"." : C.S.NoticedEverything ? "Windows' event logs have no errors or warnings in this period." :
                    "Windows logged nothing that needs you in " + Noticed.RangeWords(ev.Days).ToLowerInvariant() + "." + (hidden > 0 ? " " + Fmt.Count(hidden, "harmless or minor line") + " under \"Everything\"." : "")));
            }
            else
            {
                card.Children.Add(Ui.Label((C.S.NoticedEverything ? "Everything" : "Worth a look") + " - most serious first (" + shown.Count + ")"));
                var list = EvShowAll ? shown : shown.Take(40).ToList(); bool first = true;
                foreach (var g in list) { if (!first) card.Children.Add(new Border { Height = 4 }); first = false; card.Children.Add(EventRow(g, now)); }
                if (shown.Count > 40) { var b = Ui.Ghost(EvShowAll ? "Show fewer" : "Show all " + shown.Count, null, () => { EvShowAll = !EvShowAll; FillEvents(); }); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); card.Children.Add(b); }
            }
            evList.Children.Add(Ui.Card(card));
            var foot = Fmt.Count(ev.Events, "event") + " read from " + Fmt.Count(ev.Logs, "log") + " (System, Application and the device, driver and Windows Update logs that exist on this PC), " + Noticed.RangeWords(ev.Days).ToLowerInvariant() + ", read " + Fmt.When(ev.At) + "." +
                (ev.Capped ? " The busiest logs had more - only the newest " + LogCache.CapFor("System").ToString("N0", CultureInfo.InvariantCulture) + " per log are read." : "") +
                (!C.S.NoticedEverything ? " \"Important only\" hides known harmless noise and minor warnings Hallow Doctor doesn't know." : "") + " Hallow Doctor never clears a log.";
            var f = Ui.Small(foot); f.Margin = new Thickness(4, 0, 4, 0); evList.Children.Add(f);
            if (ev.Error != null) { var e2 = Ui.Small(ev.Error); e2.Margin = new Thickness(4, 4, 4, 0); evList.Children.Add(e2); }
        }
        UIElement EventRow(LogGroup g, DateTime now)
        {
            bool open = EvOpen == g.Key;
            var outer = new StackPanel();
            var head = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 7, 8, 7), Margin = new Thickness(-8, 0, -8, 0), Cursor = Cursors.Hand, ToolTip = open ? "Hide the details" : "What it means, what you can do, every time" };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string icon, hex;
            if (g.Noise) { icon = "circle-check"; hex = "#8F88A0"; }
            else if (g.Level == 1 || g.Level == 2) { icon = "circle-xmark"; hex = "#E05A64"; }
            else if (g.Level == 3) { icon = "triangle-exclamation"; hex = "#FFB060"; }
            else { icon = "plug"; hex = "#8F88A0"; }
            var ic = Ic(icon, 15, Pal.B(hex)); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(1, 2, 0, 0); grid.Children.Add(ic);
            var mid = new StackPanel(); Grid.SetColumn(mid, 1);
            mid.Children.Add(new TextBlock { Text = g.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res(g.Noise ? "Muted" : "Text"), TextWrapping = TextWrapping.Wrap });
            var meta = (g.Count > 1 ? "first " + Fmt.When(g.First) + " · last " + Fmt.When(g.Last) : Fmt.When(g.Last)) + " · " + g.Source + (g.Level == 1 ? " · critical" : "");
            var mt = WrapMuted(meta); mt.Margin = new Thickness(0, 2, 12, 0); mid.Children.Add(mt);
            grid.Children.Add(mid);
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            var cnt = g.Noise ? Chip("Harmless", "#8F88A0", "#8F88A0", 0x22) : g.Count > 1 ? Chip(g.CountWords(now, C.Ev.Days), g.Level <= 2 && g.Level >= 1 ? "#E05A64" : "#FFB060", g.Level <= 2 && g.Level >= 1 ? "#E05A64" : "#E0A030", 0x26) : Chip("once", "#8F88A0", "#8F88A0", 0x22);
            cnt.Margin = new Thickness(0, 1, 6, 0); right.Children.Add(cnt);
            if (g.Noise && g.Count > 1) { var c2 = Chip(g.Count.ToString("N0", CultureInfo.InvariantCulture) + "x", "#8F88A0", "#8F88A0", 0x22); c2.Margin = new Thickness(0, 1, 6, 0); right.Children.Add(c2); }
            var chev = Ic(open ? "chevron-down" : "chevron-right", 11, Ui.Res("Muted")); chev.Margin = new Thickness(2, 5, 0, 0); chev.VerticalAlignment = VerticalAlignment.Top; right.Children.Add(chev);
            Grid.SetColumn(right, 2); grid.Children.Add(right);
            head.Child = grid;
            head.MouseEnter += (s, e) => head.Background = Ui.Res("HoverBg");
            head.MouseLeave += (s, e) => head.Background = Brushes.Transparent;
            head.MouseLeftButtonUp += (s, e) => { EvOpen = open ? null : g.Key; FillEvents(); };
            System.Windows.Automation.AutomationProperties.SetName(head, g.Title);
            outer.Children.Add(head);
            if (open) outer.Children.Add(EventDetail(g));
            return outer;
        }
        UIElement EventDetail(LogGroup g)
        {
            var sp = new StackPanel { Margin = new Thickness(30, 4, 0, 10) };
            var what = Wrap(g.What, "Text"); sp.Children.Add(what);
            var todo = Note(g.Noise ? "circle-check" : "wrench", g.Noise ? "#6ED28C" : "#8F88A0", (g.Noise ? "" : "What you can do: ") + g.Do); ((FrameworkElement)todo).Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(todo);
            if (g.Word.Page != null)
            {
                var name = g.Word.Page == "crashes" ? "Crashes" : g.Word.Page == "health" ? "Health" : g.Word.Page == "dumps" ? "Dumps" : "Patterns (drivers)";
                var page = g.Word.Page;
                var b = Ui.Ghost("Open " + name, null, () => Go(page)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(b);
            }
            sp.Children.Add(Row("Source", LogWords.Short(g.Provider) + ", event " + g.Id + " (" + g.LevelText.ToLowerInvariant() + ") in " + string.Join(", ", g.Logs.Select(LogWords.LogName))));
            if (g.Subject != null) sp.Children.Add(Row("About", g.Subject));
            var ml = Ui.Label(g.Count > 1 ? "The newest message" : "The message"); ml.Margin = new Thickness(0, 10, 0, 2); sp.Children.Add(ml);
            var msg = (g.Message ?? "").Trim(); if (msg.Length > 2000) msg = msg.Substring(0, 2000) + "...";
            sp.Children.Add(CodeBox(msg.Length == 0 ? "(Windows has no text for this event.)" : msg));
            var tl = Ui.Label(g.Count == 1 ? "When" : "Every time (" + g.Count.ToString("N0", CultureInfo.InvariantCulture) + ", newest first)"); tl.Margin = new Thickness(0, 10, 0, 2); sp.Children.Add(tl);
            foreach (var line in g.TimesByDay(200)) { var tw = WrapMuted(line); tw.Margin = new Thickness(0, 1, 0, 1); sp.Children.Add(tw); }
            if (g.Count > 200) sp.Children.Add(Ui.Small("and " + (g.Count - 200).ToString("N0", CultureInfo.InvariantCulture) + " earlier."));
            return sp;
        }
        void ExportEvents()
        {
            if (C.SnapMode || !C.Ev.Read) return;
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "What Windows noticed " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt", Filter = "Text (*.txt)|*.txt", DefaultExt = ".txt" };
            if (dlg.ShowDialog(this) != true) return;
            try { File.WriteAllText(dlg.FileName, C.NoticedSummary(), new System.Text.UTF8Encoding(false)); C.Say("Summary saved."); } catch (Exception e) { C.Say("Couldn't save the summary: " + Crash.NoPaths(e.Message)); }
        }

        // ================================================================ Next steps
        UIElement StepsPage()
        {
            var sp = PageStack();
            sp.Children.Add(Header("Next steps", "A checklist from what Hallow Doctor found. It does the safe things for you when you click; BIOS settings and Driver Verifier stay in your hands."));
            var card = new StackPanel(); bool first = true;
            foreach (var s in C.Steps) { if (!first) card.Children.Add(Line()); first = false; card.Children.Add(StepRow(s)); }
            sp.Children.Add(Ui.Card(card));
            return Scroller(sp);
        }
        UIElement StepRow(Step s)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = s.Done ? Ic("circle-check", 17, Pal.B("#6ED28C")) : Ic(s.Icon ?? "square-check", 16, Ui.Res("Muted"));
            ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 2, 0, 0); g.Children.Add(ic);
            var mid = new StackPanel(); Grid.SetColumn(mid, 1);
            var t = new TextBlock { Text = s.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res(s.Done ? "Muted" : "Text"), TextWrapping = TextWrapping.Wrap };
            mid.Children.Add(t);
            var b = Wrap(s.Body, s.Done ? "Muted" : "Text"); b.Margin = new Thickness(0, 3, 14, 0); mid.Children.Add(b);
            if (s.Detail != null && OpenSteps.Contains(s.Id)) mid.Children.Add(CodeBox(s.Detail));
            g.Children.Add(mid);
            if (s.Action != null)
            {
                var label = s.Action == "verifier-text" || s.Action == "get-cdb" ? (OpenSteps.Contains(s.Id) ? "Hide the steps" : s.ActionLabel) : s.ActionLabel;
                Action act = () => DoStep(s);
                var btn = s != MainStep() ? Ui.Ghost(label, null, act) : AccentBtn(label, null, act);   // v1.1: one accent button - the first step to do
                btn.VerticalAlignment = VerticalAlignment.Top; btn.IsEnabled = !C.Busy || s.Action == "verifier-text" || s.Action == "get-cdb";
                Grid.SetColumn(btn, 2); g.Children.Add(btn);
            }
            return g;
        }
        Step MainStep() { return C.Steps.FirstOrDefault(x => !x.Done && x.Action != null && x.Action != "verifier-text" && x.Action != "get-cdb"); }
        void DoStep(Step s)
        {
            switch (s.Action)
            {
                case "copy-dumps": C.CopyDumps(); break;
                case "analyse": C.AnalyseAll(); break;
                case "memtest": C.ScheduleMemTest(this); break;
                case "open-uninstall": C.OpenInUninstall(); break;
                case "copy-memory": C.CopyMemoryDump(this); break;   // v1.3: asks first
                case "verifier-text": case "get-cdb": if (!OpenSteps.Remove(s.Id)) OpenSteps.Add(s.Id); Rebuild(); break;   // text only - never runs anything
            }
        }

        // ================================================================ Report
        UIElement ReportPage()
        {
            var text = C.ReportText();
            var dp = new DockPanel { Margin = new Thickness(28, 22, 28, 24) };
            var save = AccentBtn("Save report...", "Save as a Markdown / text file", () => SaveReport(text));
            var copy = Ui.Ghost("Copy to clipboard", "Paste it where you ask for help", () => { try { Clipboard.SetText(text); C.Say("Report copied to the clipboard."); } catch { } });
            var h = Header("Report", "Plain text (Markdown) to save or paste when you ask for help. User folders, your user name and the PC's name are removed.", copy, save);
            DockPanel.SetDock(h, Dock.Top); dp.Children.Add(h);
            // 1.5: the optional driver-list appendix (off by default) - third-party only unless "all drivers" is on too
            var opt = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var inc = Ui.Switch("Include a driver list (an appendix at the end, for forums that ask for one)", C.S.ReportDriverList, v => C.SetDriverList(v, C.S.ReportAllDrivers));
            opt.Children.Add(inc);
            if (C.S.ReportDriverList)
            {
                var all = Ui.Switch("All drivers, Windows' own too (off = third-party drivers only)", C.S.ReportAllDrivers, v => C.SetDriverList(true, v)); all.Margin = new Thickness(26, 0, 0, 4);
                opt.Children.Add(all);
                var n = C.St.Drivers; var note = C.ReadingDrivers || n == null ? "Reading Windows' driver list..." : !n.Read ? "Windows' driver list couldn't be read." :
                    Fmt.Count(n.ThirdParty.Count, "third-party driver") + " of " + n.All.Count + " (" + Fmt.When(n.At) + ").";
                var sm = Ui.Small(note + " Name, maker, version, date and signed yes / no only - no device ids or serial numbers; device names people choose (a Bluetooth headset, a phone) become a plain kind.");
                sm.Margin = new Thickness(26, 0, 0, 0); opt.Children.Add(sm);
            }
            DockPanel.SetDock(opt, Dock.Top); dp.Children.Add(opt);
            var box = new TextBox { Style = Ui.St("Code"), Text = text, TextWrapping = TextWrapping.Wrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true };
            dp.Children.Add(box);
            scroll = null;
            return dp;
        }
        void SaveReport(string text)
        {
            if (C.SnapMode) return;
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "Hallow Doctor report " + DateTime.Now.ToString("yyyy-MM-dd") + ".md", Filter = "Markdown (*.md)|*.md|Text (*.txt)|*.txt", DefaultExt = ".md" };
            if (dlg.ShowDialog(this) != true) return;
            try { File.WriteAllText(dlg.FileName, text, new System.Text.UTF8Encoding(false)); C.Say("Report saved."); } catch (Exception e) { C.Say("Couldn't save the report: " + Crash.NoPaths(e.Message)); }
        }

        // ================================================================ Settings
        UIElement SettingsPage()
        {
            var sp = PageStack(); sp.MaxWidth = 780; sp.HorizontalAlignment = HorizontalAlignment.Left;
            sp.Children.Add(Header("Settings", null));
            var look = new StackPanel();
            look.Children.Add(Ui.Label("LOOK"));
            var combo = new ComboBox { Style = Ui.St("Combo"), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var x in new[] { new[] { "follow", "Follow the Hallow family" }, new[] { "light", "Light" }, new[] { "dark", "Dark" } }) combo.Items.Add(new ComboBoxItem { Content = x[1], Tag = x[0] });
            combo.SelectedIndex = Look.Normalize(C.S.Look) == "light" ? 1 : Look.Normalize(C.S.Look) == "dark" ? 2 : 0;
            combo.SelectionChanged += (s, e) => { var it = combo.SelectedItem as ComboBoxItem; if (it == null) return; C.S.Look = (string)it.Tag; C.S.Save(); C.ApplyLook(true); };
            look.Children.Add(combo);
            look.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", C.S.UseHallowAccent, v => { C.S.UseHallowAccent = v; C.S.Save(); C.ApplyLook(true); }));
            sp.Children.Add(Ui.Card(look));

            var an = new StackPanel();
            an.Children.Add(Ui.Label("CRASHES AND DUMPS"));
            var days = new ComboBox { Style = Ui.St("Combo"), Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var d in new[] { 30, 90, 180, 365 }) days.Items.Add(new ComboBoxItem { Content = "Look back " + d + " days", Tag = d });
            days.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { 30, 90, 180, 365 }, C.S.DaysBack)); if (Array.IndexOf(new[] { 30, 90, 180, 365 }, C.S.DaysBack) < 0) days.SelectedIndex = 1;
            days.SelectionChanged += (s, e) => { var it = days.SelectedItem as ComboBoxItem; if (it == null) return; C.S.DaysBack = (int)it.Tag; C.S.Save(); C.Refresh(); };
            an.Children.Add(days);
            an.Children.Add(Ui.Switch("Show app crashes on the Crashes page (Application log)", C.S.ShowAppCrashes, v => { C.S.ShowAppCrashes = v; C.S.Save(); C.Refresh(); }));
            an.Children.Add(Ui.Switch("Download Microsoft's public symbols for dump analysis (first analysis only, into Hallow Doctor's folder)", C.S.SymbolDownload, v => { C.S.SymbolDownload = v; C.S.Save(); C.Recompute(false); Rebuild(); }));
            an.Children.Add(Ui.Small("Symbols come from Microsoft's symbol server (msdl.microsoft.com) and make function names readable. Off = nothing is downloaded; module names - what the pattern finder uses - still work."));
            an.Children.Add(Ui.Small("cdb.exe: " + (C.St.CdbPath != null ? "found" + (C.SnapMode ? "" : " (" + C.St.CdbPath + ")") : "not installed - see the Dumps page") + ". Dumps, analysis and symbols live in " + (C.SnapMode || Paths.TestMode ? "%LOCALAPPDATA%\\HallowDoctor" : Paths.LocalDir) + "."));
            var fr = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            fr.Children.Add(Ui.Ghost("Open the dumps folder", null, () => C.OpenFolder(Paths.Dumps)));
            an.Children.Add(fr);
            sp.Children.Add(Ui.Card(an));

            // v1.2: watch mode (off by default)
            var wt = new StackPanel();
            wt.Children.Add(Ui.Label("WATCH FOR NEW CRASHES"));
            wt.Children.Add(Ui.Switch("Watch for new crashes in the background (starts when you sign in)", C.S.WatchCrashes, v => { C.SetWatch(v); Rebuild(); }));
            wt.Children.Add(Ui.Small("A small helper with no window and no tray icon notices a new blue screen or unexpected shutdown (events 1001 / 41 / 6008) and shows one quiet notification after you sign in again - never during a full-screen game. Clicking it opens Hallow Doctor on that crash. It only reads the event log; off = nothing runs in the background."));
            sp.Children.Add(Ui.Card(wt));

            var about = new StackPanel();
            about.Children.Add(Ui.Label("ABOUT"));
            about.Children.Add(Wrap("Hallow Doctor " + Program.Version + " - a crash and PC-health checkup in plain words. It reads; it never changes drivers, services, the registry or BIOS settings. It asks for admin only when you click: to copy crash dumps (or the memory dump) and to read SATA SMART. Other Hallow apps only see counts.", "Text"));
            var ub = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var upd = C.HasUpdate ? Ui.Btn("Update now", null, () => C.InstallUpdate(this)) : Ui.Ghost("Check for updates", null, () => C.CheckForUpdate(true));
            upd.Margin = new Thickness(0, 0, 8, 0); ub.Children.Add(upd);
            ub.Children.Add(Ui.Ghost("Crash reports", Crash.Files().Count + " saved on this PC", () => C.OpenFolder(Crash.Dir)));
            about.Children.Add(ub);
            if (C.UpdateText != null) { var u = Ui.Small(C.UpdateText); u.Margin = new Thickness(0, 8, 0, 0); about.Children.Add(u); }
            // 1.2.1: the one place that names everything Hallow Doctor is built on (everyday screens use Hallow's own words)
            var pw = Ui.Label("What powers Hallow Doctor"); pw.Margin = new Thickness(0, 16, 0, 6); about.Children.Add(pw);
            foreach (var line in PoweredBy) about.Children.Add(Bullet(line));
            var talk = Ui.Small("Hallow Doctor talks only to the update server and, when symbol download is on, Microsoft's symbol server. Crash reports stay on this PC."); talk.Margin = new Thickness(0, 8, 0, 0); about.Children.Add(talk);
            sp.Children.Add(Ui.Card(about));
            return Scroller(sp);
        }
        public static readonly string[] PoweredBy = {
            "Crashes and unexpected shutdowns: Windows' event log (System, and Application when app crashes are on), read only. The background watcher reads the same log.",
            "Event log tab: Windows' event logs (System, Application and the device, driver and Windows Update logs), read only, explained from Hallow Doctor's own offline table.",
            "Dump analysis: Microsoft's Debugging Tools for Windows (cdb.exe), if you installed it. Symbols: Microsoft's public symbol server (msdl.microsoft.com), only when symbol download is on.",
            "Health: Windows Management Instrumentation (BIOS, RAM, disks, Reliability Monitor and its history), Windows Memory Diagnostic and Windows' hardware error (WHEA) events.",
            "The report's driver list (only when you switch it on): Windows' list of installed device drivers (Windows Management Instrumentation), read only.",
            "Copying dumps (or the memory dump) and reading SATA SMART: one Windows admin prompt for Hallow Doctor's own helper, only when you click.",
            "Updates: GitHub releases, checked with SHA-256 before installing.",
            "Icons: Font Awesome Free (CC BY 4.0, licence in FontAwesome-LICENSE.txt)." };
        static UIElement Bullet(string text)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = "•", FontSize = 11.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 2, 0, 0) });
            var t = Ui.Small(text); Grid.SetColumn(t, 1); g.Children.Add(t);
            return g;
        }
    }
}
