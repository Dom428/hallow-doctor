// Hallow Doctor 1.6 - the Crashes page's "Did it help?" card: log a change (what, when, which kind), and for each one the crashes
// before and after it with an honest verdict (DidItHelp.cs). Edit, mark undone, remove. Nothing here changes a device, driver or setting.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowDoctor
{
    public partial class MainWindow
    {
        // what's typed but not saved yet - the page is rebuilt whenever something was read, so it lives here
        public class ChangeDraft { public string Id, Text = "", When = "", Kind, UndoneWhen = "", Error; public bool Undone; public string Focus; }
        public ChangeDraft NewChange = new ChangeDraft(), EditingChange; public bool ShowAllChanges;

        public List<ChangeMark> LoggedChanges { get { return C.S.Marks; } }
        Dictionary<ChangeMark, ChangeVerdict> Verdicts(List<ChangeMark> marks)
        {
            var d = new Dictionary<ChangeMark, ChangeVerdict>(); if (marks.Count == 0) return d;
            var j = C.Judge(); foreach (var m in marks) d[m] = j.Judge(m, marks); return d;
        }
        static Border VerdictChip(ChangeVerdict v)
        {
            switch (v.Kind)
            {
                case "helped": return Chip("Looks good", "#6ED28C", "#6ED28C", 0x24);
                case "undone-helped": return Chip("Seemed to help", "#6ED28C", "#6ED28C", 0x24);
                case "which": return Chip("Something helped", "#FFB060", "#E0A030", 0x2A);
                case "early": return Chip("Too early", "#8F88A0", "#8F88A0", 0x26);
                case "fewer": return Chip("Fewer crashes", "#FFB060", "#E0A030", 0x2A);
                case "different": return Chip("Different crash", "#FFB060", "#E0A030", 0x2A);
                case "still": case "undone-still": return Chip("Still crashing", "#E05A64", "#E05A64", 0x2A);
                case "more": return Chip("More crashes", "#E05A64", "#E05A64", 0x2A);
                default: return Chip("Can't tell", "#8F88A0", "#8F88A0", 0x26);
            }
        }
        static string DateOf(ChangeMark m) { return m.When == DateTime.MinValue ? "no date" : Fmt.When(m.When); }
        static void DiamondKey(Panel legend, string text)
        {
            var k = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
            k.Children.Add(new System.Windows.Shapes.Path { Data = StabilityChartView.Diamond(4.5, 4.5, 4.5), Fill = Ui.Res("Text"), Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
            k.Children.Add(Muted(text)); legend.Children.Add(k);
        }

        // on the timeline, between the crashes: the short form
        UIElement ChangeRow(ChangeMark m, Dictionary<ChangeMark, ChangeVerdict> verdicts)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var ic = Ic("wrench", 15, Ui.Res("Muted")); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(2, 3, 0, 0); g.Children.Add(ic);
            var mid = new StackPanel(); Grid.SetColumn(mid, 1);
            var tt = new TextBlock { FontSize = 13.5, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap };
            tt.Inlines.Add(new System.Windows.Documents.Run("You changed: ") { Foreground = Ui.Res("Muted") }); tt.Inlines.Add(new System.Windows.Documents.Run(m.Text) { FontWeight = FontWeights.SemiBold });
            mid.Children.Add(tt);
            var meta = WrapMuted(DateOf(m) + (m.UndoneWhen.HasValue ? " \u00B7 undone " + Fmt.When(m.UndoneWhen) : "") + " \u00B7 " + verdicts[m].Headline); meta.Margin = new Thickness(0, 3, 12, 0); mid.Children.Add(meta);
            g.Children.Add(mid);
            return g;
        }

        // ---- the card
        UIElement HelpCard(List<ChangeMark> marks, Dictionary<ChangeMark, ChangeVerdict> verdicts)
        {
            var sp = new StackPanel(); sp.Children.Add(Ui.Label("DID IT HELP?"));
            var s = WrapMuted("Changed something to stop the crashes? Log it here. Hallow Doctor compares the crashes before and after it, and says when a quiet spell means something."); s.Margin = new Thickness(0, -4, 0, 10); sp.Children.Add(s);
            if (C.ChangeLog != null && C.ChangeLog.Problem != null) { var n = Note("triangle-exclamation", "#FFB060", C.ChangeLog.Problem); ((FrameworkElement)n).Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(n); }
            sp.Children.Add(ChangeForm(NewChange, null));
            var show = marks.AsEnumerable().Reverse().ToList(); int max = 4;
            foreach (var m in ShowAllChanges ? show : show.Take(max))
            {
                sp.Children.Add(new Border { Height = 1, Background = Ui.Res("Line"), Opacity = 0.6, Margin = new Thickness(0, 14, 0, 14) });
                sp.Children.Add(EditingChange != null && EditingChange.Id == m.Id ? ChangeForm(EditingChange, m) : HelpRow(m, verdicts[m]));
            }
            if (show.Count > max) { var b = Ui.Ghost(ShowAllChanges ? "Show fewer" : "Show all " + show.Count, null, () => { ShowAllChanges = !ShowAllChanges; Refresh(); }); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(b); }
            return Ui.Card(sp);
        }
        UIElement HelpRow(ChangeMark m, ChangeVerdict v)
        {
            var sp = new StackPanel();
            var head = new DockPanel();
            var chip = VerdictChip(v); chip.VerticalAlignment = VerticalAlignment.Top; chip.Margin = new Thickness(12, 1, 0, 0); DockPanel.SetDock(chip, Dock.Right); head.Children.Add(chip);
            head.Children.Add(new TextBlock { Text = m.Text, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(head);
            var meta = WrapMuted(DateOf(m) + (m.KindName != null ? " \u00B7 " + m.KindName : "") + (m.UndoneWhen.HasValue ? " \u00B7 undone " + Fmt.When(m.UndoneWhen) : "")); meta.Margin = new Thickness(0, 2, 0, 0); sp.Children.Add(meta);
            var hl = Wrap(v.Headline, "Text"); hl.FontWeight = FontWeights.SemiBold; hl.Margin = new Thickness(0, 9, 0, 0); sp.Children.Add(hl);
            if (v.Facts.Length > 0) { var f = Wrap(v.Facts, "Text"); f.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(f); }
            var t = WrapMuted(v.Text); t.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(t);
            foreach (var n in v.Notes) { var x = WrapMuted(n); x.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(x); }
            var row = new WrapPanel { Margin = new Thickness(-10, 6, 0, -6) };   // the quiet buttons' own padding lines up with the text
            row.Children.Add(Named(Ui.Ghost("Edit", "Change the text, the date or the kind", () => StartEdit(m)), "Edit " + m.Text));
            if (m.When > DateTime.MinValue)
                row.Children.Add(m.UndoneWhen.HasValue
                    ? Named(Ui.Ghost("Not undone", "It's in place after all", () => Tell(C.EditChange(m, m.Text, Fmt.When(m.When), m.Kind, null))), "Not undone: " + m.Text)
                    : Named(Ui.Ghost("I undid it", "Marks it as undone today - Edit sets another date", () => Tell(C.EditChange(m, m.Text, Fmt.When(m.When), m.Kind, ""))), "I undid it: " + m.Text));
            row.Children.Add(Named(Ui.Ghost("Remove", "Remove this note (asks first)", () => C.RemoveChange(m, this)), "Remove " + m.Text));
            sp.Children.Add(row);
            return sp;
        }
        static Button Named(Button b, string name) { System.Windows.Automation.AutomationProperties.SetName(b, name); return b; }
        void Tell(string err) { if (err != null) C.Say(err); }
        public void StartEdit(ChangeMark m)
        {
            EditingChange = new ChangeDraft { Id = m.Id, Text = m.Text, When = m.When == DateTime.MinValue ? "" : Fmt.When(m.When), Kind = m.Kind, Undone = m.UndoneWhen.HasValue, UndoneWhen = m.UndoneWhen.HasValue ? Fmt.When(m.UndoneWhen) : "", Focus = "text" };
            Refresh();
        }

        // ---- the form: a new change (edit = null) or one being edited
        UIElement ChangeForm(ChangeDraft d, ChangeMark edit)
        {
            var sp = new StackPanel(); var row = new WrapPanel();
            Action go = () =>
            {
                d.Error = edit == null ? C.AddChange(d.Text, d.When, d.Kind) : C.EditChange(edit, d.Text, d.When, d.Kind, d.Undone ? d.UndoneWhen : null);
                if (d.Error == null) { if (edit == null) NewChange = new ChangeDraft(); else EditingChange = null; }
                Refresh();
            };
            Action cancel = () => { EditingChange = null; Refresh(); };
            row.Children.Add(Input(d, "text", "What you changed", "e.g. EXPO off, removed the emulator", 290, 80, () => d.Text, x => d.Text = x, go, edit == null ? null : cancel));
            row.Children.Add(Input(d, "when", "When you changed it", edit == null ? "now, or 19 Mar 2026 10:00" : "19 Mar 2026 10:00", 190, 40, () => d.When, x => d.When = x, go, edit == null ? null : cancel));
            var kind = new ComboBox { Style = Ui.St("Combo"), Width = 150, Height = 32, FontSize = 12.5, Margin = new Thickness(0, 0, 8, 8), ToolTip = "What kind of change (optional)" };
            System.Windows.Automation.AutomationProperties.SetName(kind, "Kind of change");
            kind.Items.Add(new ComboBoxItem { Content = "Any kind", Tag = null }); foreach (var k in ChangeMark.Kinds) kind.Items.Add(new ComboBoxItem { Content = k[1], Tag = k[0] });
            kind.SelectedIndex = 1 + Array.FindIndex(ChangeMark.Kinds, k => k[0] == d.Kind);
            kind.SelectionChanged += (o, e) => { var it = kind.SelectedItem as ComboBoxItem; d.Kind = it == null ? null : (string)it.Tag; };
            row.Children.Add(kind);
            Action<Button> add = b => { b.Margin = new Thickness(0, 0, 8, 8); row.Children.Add(b); };
            if (edit == null) add(Ui.Ghost("Mark change", "Adds it to the timeline", go));
            sp.Children.Add(row);
            if (edit != null)
            {
                var un = new WrapPanel(); var sw = Ui.Switch("I undid this change", d.Undone, on => { d.Undone = on; Refresh(); }); sw.Margin = new Thickness(0, 6, 14, 8); un.Children.Add(sw);
                if (d.Undone) un.Children.Add(Input(d, "undone", "When you undid it", "now, or 25 Mar 2026 18:00", 190, 40, () => d.UndoneWhen, x => d.UndoneWhen = x, go, cancel));
                sp.Children.Add(un);
                row = new WrapPanel(); add(Ui.Ghost("Save change", null, go)); add(Ui.Ghost("Cancel", "Keep it as it was", cancel)); sp.Children.Add(row);
            }
            if (d.Error != null) { var n = Note("triangle-exclamation", "#FFB060", d.Error); sp.Children.Add(n); }
            return sp;
        }
        UIElement Input(ChangeDraft d, string id, string name, string hintText, double width, int max, Func<string> get, Action<string> set, Action enter, Action esc)
        {
            var hold = new Grid { Width = width, Margin = new Thickness(0, 0, 8, 8) };
            var box = new TextBox { Style = Ui.St("Field"), MaxLength = max, Text = get() ?? "", ToolTip = name };
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            var hint = new TextBlock { Text = hintText, Foreground = Ui.Res("Muted"), FontSize = 12.5, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis, Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed };
            box.TextChanged += (o, e) => { set(box.Text); hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            box.GotKeyboardFocus += (o, e) => d.Focus = id;
            box.LostKeyboardFocus += (o, e) => { if (d.Focus == id) d.Focus = null; };   // a rebuilt page takes the focus away; the new box (made before that) takes it back
            box.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; enter(); } else if (e.Key == Key.Escape && esc != null) { e.Handled = true; esc(); } };
            if (d.Focus == id)
            {
                RoutedEventHandler first = null;
                first = (o, e) => { box.Loaded -= first; if (!HallowDialog.IsOpen) { box.Focus(); box.CaretIndex = box.Text.Length; } };
                box.Loaded += first;
            }
            hold.Children.Add(box); hold.Children.Add(hint); return hold;
        }
    }
}
