using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace FocusTimer
{
    // ------------------------------------------------------------------ history
    // One line per event in %APPDATA%\FocusTimer\history.tsv:
    //   2026-12-08T10:15:00 <tab> focus <tab> 25 <tab> task text     (a completed focus session)
    //   2026-12-08T10:16:02 <tab> task  <tab> 0  <tab> task text     (a task marked done)
    class HistoryEntry
    {
        public DateTime When;   // local time
        public string Kind;     // "focus" or "task"
        public int Minutes;
        public string Task;
    }

    class History
    {
        public readonly List<HistoryEntry> Entries = new List<HistoryEntry>();

        public static string FilePath { get { return Path.Combine(Settings.Dir, "history.tsv"); } }

        public static History Load()
        {
            var h = new History();
            try
            {
                if (!File.Exists(FilePath)) return h;
                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    var p = line.Split('\t');
                    if (p.Length < 3) continue;
                    DateTime when; int min;
                    if (!DateTime.TryParseExact(p[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out when)) continue;
                    if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out min)) min = 0;
                    h.Entries.Add(new HistoryEntry { When = when, Kind = p[1], Minutes = Math.Max(0, min), Task = p.Length > 3 ? p[3] : "" });
                }
            }
            catch { }
            return h;
        }

        public void Add(string kind, int minutes, string task, DateTime when)
        {
            var e = new HistoryEntry { When = when, Kind = kind, Minutes = minutes, Task = Clean(task) };
            Entries.Add(e);
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                File.AppendAllText(FilePath,
                    e.When.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "\t" + kind + "\t" +
                    minutes.ToString(CultureInfo.InvariantCulture) + "\t" + e.Task + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        static string Clean(string s) { return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ").Trim(); }

        IEnumerable<HistoryEntry> Focus { get { return Entries.Where(e => e.Kind == "focus"); } }

        public int MinutesOn(DateTime day) { return Focus.Where(e => e.When.Date == day.Date).Sum(e => e.Minutes); }
        public int SessionsOn(DateTime day) { return Focus.Count(e => e.When.Date == day.Date); }

        public int MinutesBetween(DateTime from, DateTime toExclusive)
        {
            return Focus.Where(e => e.When >= from && e.When < toExclusive).Sum(e => e.Minutes);
        }

        // Consecutive days with at least one finished focus session. A streak stays alive
        // through today until midnight, so it counts back from yesterday if today has none yet.
        public int CurrentStreak(DateTime today)
        {
            var days = new HashSet<DateTime>(Focus.Select(e => e.When.Date));
            DateTime d = today.Date;
            if (!days.Contains(d)) d = d.AddDays(-1);
            int n = 0;
            while (days.Contains(d)) { n++; d = d.AddDays(-1); }
            return n;
        }

        public int BestStreak()
        {
            var days = Focus.Select(e => e.When.Date).Distinct().OrderBy(d => d).ToList();
            int best = 0, run = 0;
            for (int i = 0; i < days.Count; i++)
            {
                run = i > 0 && days[i] == days[i - 1].AddDays(1) ? run + 1 : 1;
                best = Math.Max(best, run);
            }
            return best;
        }

        // Minutes per task over a window, biggest first.
        public List<KeyValuePair<string, int>> TopTasks(DateTime from, int count)
        {
            return Focus.Where(e => e.When >= from)
                .GroupBy(e => string.IsNullOrEmpty(e.Task) ? "(no task)" : e.Task)
                .Select(g => new KeyValuePair<string, int>(g.Key, g.Sum(e => e.Minutes)))
                .OrderByDescending(p => p.Value).Take(count).ToList();
        }

        public List<HistoryEntry> RecentDone(int count)
        {
            return Entries.Where(e => e.Kind == "task").OrderByDescending(e => e.When).Take(count).ToList();
        }

        public static string Duration(int minutes)
        {
            if (minutes < 60) return minutes + "m";
            return (minutes / 60) + "h" + (minutes % 60 > 0 ? " " + (minutes % 60) + "m" : "");
        }
    }

    // ------------------------------------------------------------------ task queue
    // Tasks waiting after the current one, one per line in %APPDATA%\FocusTimer\tasks.txt.
    class TaskQueue
    {
        public readonly List<string> Items = new List<string>();

        static string FilePath { get { return Path.Combine(Settings.Dir, "tasks.txt"); } }

        public static TaskQueue Load()
        {
            var q = new TaskQueue();
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                        if (line.Trim().Length > 0) q.Items.Add(line.Trim());
            }
            catch { }
            return q;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                File.WriteAllLines(FilePath, Items.ToArray(), new UTF8Encoding(false));
            }
            catch { }
        }

        public void Add(string task)
        {
            task = (task ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (task.Length == 0) return;
            if (task.Length > 90) task = task.Substring(0, 90);
            Items.Add(task);
        }

        public string Next { get { return Items.Count > 0 ? Items[0] : null; } }

        public string PopNext()
        {
            if (Items.Count == 0) return null;
            string t = Items[0];
            Items.RemoveAt(0);
            return t;
        }
    }

    // ------------------------------------------------------------------ presets
    // "15/5, 25/5, 50/10": focus/break minutes. A bare number keeps the current break.
    struct Preset
    {
        public int Focus, Break;
        public string Label { get { return Break > 0 ? Focus + " / " + Break + " min" : Focus + " min, no break"; } }

        public static List<Preset> Parse(string text, int defaultBreak)
        {
            var list = new List<Preset>();
            foreach (var part in (text ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = part.Split('/');
                int f, b = defaultBreak;
                if (!int.TryParse(p[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out f)) continue;
                if (p.Length > 1 && !int.TryParse(p[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out b)) continue;
                if (f < 1 || f > 600 || b < 0 || b > 120) continue;
                list.Add(new Preset { Focus = f, Break = b });
                if (list.Count == 9) break;
            }
            return list;
        }

        public static string Format(List<Preset> list)
        {
            return string.Join(", ", list.Select(p => p.Focus + "/" + p.Break).ToArray());
        }
    }
}
