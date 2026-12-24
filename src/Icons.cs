// Hallow Doctor - Font Awesome icons (path data in Icons.g.cs). Buttons get their icon from their label.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowDoctor
{
    public static partial class Icons
    {
        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();

        // exact label -> icon
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Cancel", "xmark" }, { "x", "xmark" }, { "Close", "xmark" }, { "OK", "check" }, { "Settings", "gear" }, { "Check for updates", "arrows-rotate" },
            { "Updating...", "spinner" }, { "Crash reports", "folder-open" }, { "Refresh", "arrows-rotate" }, { "Copy crash dumps", "shield-halved" }, { "Copy again", "shield-halved" },
            { "Analyse dumps", "magnifying-glass" }, { "Analyse again", "magnifying-glass" }, { "Stop", "ban" }, { "Details", "chevron-right" }, { "Show the steps", "chevron-down" }, { "Hide the steps", "chevron-right" },
            { "How to get it", "download" }, { "Hide", "chevron-right" }, { "Copy the app installer command", "copy" }, { "Schedule memory test", "memory" }, { "Test again", "memory" },
            { "Open in Hallow Uninstall", "arrow-up-right-from-square" }, { "Save report...", "floppy-disk" }, { "Copy to clipboard", "clipboard" }, { "Open the data folder", "folder-open" },
            { "Open the dumps folder", "folder-open" }, { "Show all", "chevron-down" }, { "Show fewer", "chevron-right" }, { "Back", "chevron-left" },
            { "Export summary...", "file-export" }, { "Open Crashes", "chevron-right" }, { "Open Health", "chevron-right" }, { "Open Dumps", "chevron-right" }, { "Open Patterns (drivers)", "chevron-right" },
            { "Copy and analyse the new dump", "shield-halved" }, { "Copy the new dump", "shield-halved" }, { "Remove", "trash-can" }, { "Mark change", "check" }, { "Save change", "check" }, { "Patterns", "chart-line" }, { "Done", "check" },
        };
        static readonly string[][] Prefixes = { new[] { "Update", "download" }, new[] { "Analyse", "magnifying-glass" } };
        public static string ForLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string n; if (Labels.TryGetValue(label.Trim(), out n)) return n;
            foreach (var p in Prefixes) if (label.StartsWith(p[0], StringComparison.OrdinalIgnoreCase)) return p[1];
            return null;
        }
        public static bool Has(string name) { return name != null && Data.ContainsKey(name); }

        public static Geometry Get(string name)
        {
            if (name == null) return null;
            Geometry g;
            if (!cache.TryGetValue(name, out g))
            {
                string d; if (!Data.TryGetValue(name, out d)) return null;
                g = Geometry.Parse(d); g.Freeze(); cache[name] = g;
            }
            return g;
        }
        public static FrameworkElement Make(string name, double size, Brush fill)
        {
            return new Path { Data = Get(name), Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size, SnapsToDevicePixels = true };
        }
    }

    // Used by the button styles in Theme.xaml.
    public class IconConv : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.Get(Icons.ForLabel(v as string)); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.ForLabel(v as string) != null ? Visibility.Visible : Visibility.Collapsed; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconGap : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { var s = v as string; return s != null && s.Length > 1 ? new Thickness(0, 0, 7, 0) : new Thickness(0); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class LabelVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { var s = v as string; return s != null && s.Length == 1 && Icons.ForLabel(s) != null ? Visibility.Collapsed : Visibility.Visible; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
}
