// Hallow Doctor 1.6 - where the changes you log are kept: %APPDATA%\HallowDoctor\changes.json (this PC only).
//   - written atomically (a temp file, then swapped in); the version before it stays next to it as changes.json.bak
//   - a damaged file is never lost silently: it's set aside as changes.damaged-<time>.json, the .bak (or the copy older versions kept
//     in settings.json) is used instead, and the page says so
//   - a file that can't be opened, or one from a newer Hallow Doctor, is left alone: nothing is saved over it
// Marks made with 1.2 - 1.5 lived in settings.json; they're taken over once, and settings.json keeps a copy.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowDoctor
{
    public class ChangeFile { public int Version = 1; public List<ChangeMark> Changes; }

    public class ChangeStore
    {
        public const int FileVersion = 1;
        public static string DefaultPath { get { return Path.Combine(Paths.Dir, "changes.json"); } }
        readonly string file;
        public string Problem;      // in plain words, for the page
        public bool Blocked;        // the file on disk must not be written over
        public string SetAside;     // the damaged file's new name (no folder)
        public ChangeStore(string path) { file = path; }
        string Bak { get { return file + ".bak"; } }

        // the saved list. `older` = the marks in settings.json: used the first time, and when changes.json can't be read
        public List<ChangeMark> Load(List<ChangeMark> older)
        {
            Problem = null; Blocked = false; SetAside = null;
            var fallback = Clean(older); bool partly, newer;
            if (!File.Exists(file))
            {
                var b = File.Exists(Bak) ? Parse(Text(Bak), out partly, out newer) : null;
                var first = b ?? fallback;
                if (first.Count > 0) Save(first);   // 1.2 - 1.5: taken over from settings.json
                return first;
            }
            string text;
            try { text = File.ReadAllText(file); }
            catch (Exception e)
            {
                Blocked = true; Problem = "The saved changes couldn't be opened (" + Crash.NoPaths(e.Message) + "). Nothing is saved over them - start Hallow Doctor again to retry.";
                return fallback;
            }
            var list = Parse(text, out partly, out newer);
            if (newer) { Blocked = true; Problem = "The saved changes were made by a newer Hallow Doctor. They're left as they are - update Hallow Doctor to edit them."; return list ?? fallback; }
            if (list != null && !partly) return list;

            // damaged: keep the file under another name first, then go on with the best copy there is
            if (!KeepAside()) { Blocked = true; Problem = "The saved changes are damaged and couldn't be set aside, so nothing is saved over them."; return list ?? fallback; }
            bool p2, n2; var bak = list == null && File.Exists(Bak) ? Parse(Text(Bak), out p2, out n2) : null;
            var use = list ?? bak ?? fallback;
            Problem = "The saved changes were damaged. The damaged file was kept (" + SetAside + ", in Hallow Doctor's data folder); " +
                (list != null ? "what could be read is shown here." : bak != null ? "the copy from the save before is shown here - the newest edit may be missing." : use.Count > 0 ? "an older copy is shown here." : "there was no other copy, so the list starts empty.");
            Write(use, null);   // not over the .bak
            return use;
        }

        // null = saved; else why not
        public string Save(List<ChangeMark> list)
        {
            if (Blocked) return Problem;
            return Write(list, Bak);
        }
        string Write(List<ChangeMark> list, string bak)
        {
            var tmp = file + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var b = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(new ChangeFile { Version = FileVersion, Changes = Clean(list) }));
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(b, 0, b.Length); f.Flush(true); }
                if (File.Exists(file)) File.Replace(tmp, file, bak); else File.Move(tmp, file);
                return null;
            }
            catch (Exception e)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return "Couldn't save the change: " + Crash.NoPaths(e.Message);
            }
        }

        static string Text(string path) { try { return File.ReadAllText(path); } catch { return null; } }
        static bool Blank(ChangeMark m) { return m == null || string.IsNullOrWhiteSpace(m.Text); }
        static List<ChangeMark> Clean(List<ChangeMark> l) { return (l ?? new List<ChangeMark>()).Where(m => !Blank(m)).Select(m => m.Fixed()).ToList(); }
        // null = not a changes file at all; partly = some entries made no sense
        static List<ChangeMark> Parse(string text, out bool partly, out bool newer)
        {
            partly = newer = false;
            if (string.IsNullOrWhiteSpace(text)) return null;
            ChangeFile c; try { c = new JavaScriptSerializer().Deserialize<ChangeFile>(text); } catch { return null; }
            if (c == null || c.Changes == null) return null;
            newer = c.Version > FileVersion; partly = c.Changes.Any(Blank);
            return Clean(c.Changes);
        }
        bool KeepAside()
        {
            var stamp = "changes.damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            for (int i = 0; i < 20; i++)
            {
                var name = stamp + (i == 0 ? "" : "-" + (i + 1)) + ".json"; var to = Path.Combine(Path.GetDirectoryName(file), name);
                if (File.Exists(to)) continue;
                try { File.Copy(file, to, false); SetAside = name; return true; } catch { return false; }
            }
            return false;
        }
    }
}
