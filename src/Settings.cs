using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FocusTimer
{
    class Settings
    {
        // ---- timer + behaviour
        public int FocusMinutes = 15, BreakMinutes = 5;
        public bool AutoStartOnLaunch = false, AutoStartNext = false, PlaySound = true, AlwaysOnTop = true, Celebrate = true;
        public string Presets = "15/5, 25/5, 50/10";   // focus/break pairs, keys 1-9
        public int LongBreakMinutes = 15, LongBreakEvery = 4; // every Nth focus session; 0 = off

        // ---- alerts
        public int SoundChoice = 0;    // Sounds.Names
        public string SoundFile = "";  // custom .wav
        public int BreakSoundChoice = 0;   // sound when a break ends (Sounds.Names)
        public string BreakSoundFile = "";
        public bool HeadsUp = false;   // quiet cue a minute before the end
        public int HeadsUpChoice = 0;      // Sounds.HeadsUpNames
        public string HeadsUpFile = "";
        public int Ambient = 0;            // Ambient.Names: sound while focusing
        public string AmbientFile = "";
        public int AmbientVolume = 35;     // 0-100
        public bool AskNotes = true;       // "what did you get done?" after a focus session
        public bool WeeklySummary = true;  // Monday notification about last week
        public string LastWeekly = "";     // Monday (yyyy-MM-dd) of the week last summarised
        public int Hotkey = 1;             // Hotkeys.Names: modifier for the global hotkeys
        public int AwayMinutes = 5;        // pause focus after this long with no input; 0 = off
        public int GuardMode = 0;          // Guard.Modes: 0 off, 1 remind, 2 minimise
        public string GuardList = FocusTimer.Guard.DefaultList;
        public int NudgeMinutes = 0;   // pulse the play button after this long idle; 0 = off

        // ---- app
        public bool CheckUpdates = false, InstallPrompted = false;
        public long LastUpdateCheck = 0;

        // ---- appearance (expanded timer)
        public int Theme = 0;          // Pal.ThemeNames
        public int Accent = 0;         // Pal.Accents index, or Pal.CustomIndex
        public int CustomAccent = 0x8B7CF6;
        public int BreakColor = -1;    // -1 mint, else Pal.Accents index or Pal.CustomIndex
        public int BgColor = -1;       // -1 the theme's background, else RGB
        public int UiScale = 1;        // 0 small, 1 normal, 2 large
        public int TimeFont = 1;       // 0 thin, 1 classic, 2 bold, 3 mono
        public int Progress = 0;       // 0 bar, 1 ring, 2 hidden, 3 wave
        public int Corners = 0;        // 0 round, 1 soft, 2 square
        public int Opacity = 97;
        public bool ShowTask = true, ShowReset = true, ShowDone = true, ShowSeconds = true, DimIdle = false;

        // ---- collapsed views
        public bool MiniShowTask = false;
        public int DockSide = 0;       // 0 right, 1 left, 2 top (island)
        public int DockStyle = 0;      // 0 tab, 1 slim strip (peeks on hover)
        public bool DockShowPlay = true;

        // ---- state
        public bool Compact = false, Docked = false, TrayHinted = false;
        public int X = int.MinValue, Y = int.MinValue, DockY = int.MinValue, IslandX = int.MinValue, DoneToday = 0, CycleCount = 0;
        public string Task = "", DoneDate = "";

        // ---- session in progress, saved on exit so a restart picks up where it left off
        public int SessMode = 0, SessTotal = 0, SessLeft = 0;   // SessTotal 0 = nothing to resume
        public long SessEnd = 0;                                // UTC ticks when running, 0 when paused

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FocusTimer"); }
        }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public Settings Clone() { return (Settings)MemberwiseClone(); }

        // Copies the user's preferences (what the Settings dialog edits), not live state
        // like position, today's count or the current task.
        public void CopyPrefsFrom(Settings o)
        {
            FocusMinutes = o.FocusMinutes; BreakMinutes = o.BreakMinutes;
            AutoStartOnLaunch = o.AutoStartOnLaunch; AutoStartNext = o.AutoStartNext;
            PlaySound = o.PlaySound; AlwaysOnTop = o.AlwaysOnTop; Celebrate = o.Celebrate;
            Presets = o.Presets; LongBreakMinutes = o.LongBreakMinutes; LongBreakEvery = o.LongBreakEvery;
            SoundChoice = o.SoundChoice; SoundFile = o.SoundFile; HeadsUp = o.HeadsUp;
            BreakSoundChoice = o.BreakSoundChoice; BreakSoundFile = o.BreakSoundFile; HeadsUpChoice = o.HeadsUpChoice; HeadsUpFile = o.HeadsUpFile; NudgeMinutes = o.NudgeMinutes;
            Ambient = o.Ambient; AmbientFile = o.AmbientFile; AmbientVolume = o.AmbientVolume;
            AskNotes = o.AskNotes; WeeklySummary = o.WeeklySummary; Hotkey = o.Hotkey;
            AwayMinutes = o.AwayMinutes; GuardMode = o.GuardMode; GuardList = o.GuardList;
            CheckUpdates = o.CheckUpdates;
            Theme = o.Theme; Accent = o.Accent; CustomAccent = o.CustomAccent; BreakColor = o.BreakColor; BgColor = o.BgColor; UiScale = o.UiScale;
            TimeFont = o.TimeFont; Progress = o.Progress; Corners = o.Corners; Opacity = o.Opacity;
            ShowTask = o.ShowTask; ShowReset = o.ShowReset; ShowDone = o.ShowDone; ShowSeconds = o.ShowSeconds; DimIdle = o.DimIdle;
            MiniShowTask = o.MiniShowTask; DockSide = o.DockSide; DockStyle = o.DockStyle; DockShowPlay = o.DockShowPlay;
        }

        public static Settings Load()
        {
            var s = new Settings();
            var d = new Dictionary<string, string>();
            try
            {
                if (File.Exists(FilePath))
                    foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int i = raw.IndexOf('=');
                        if (i > 0) d[raw.Substring(0, i).Trim()] = raw.Substring(i + 1);
                    }
            }
            catch { }

            s.FocusMinutes = Int(d, "FocusMinutes", s.FocusMinutes, 1, 600);
            s.BreakMinutes = Int(d, "BreakMinutes", s.BreakMinutes, 0, 120);
            s.AutoStartOnLaunch = Bool(d, "AutoStartOnLaunch", s.AutoStartOnLaunch);
            s.AutoStartNext = Bool(d, "AutoStartNext", s.AutoStartNext);
            s.PlaySound = Bool(d, "PlaySound", s.PlaySound);
            s.AlwaysOnTop = Bool(d, "AlwaysOnTop", s.AlwaysOnTop);
            s.Celebrate = Bool(d, "Celebrate", s.Celebrate);
            s.Presets = Str(d, "Presets", s.Presets);
            s.LongBreakMinutes = Int(d, "LongBreakMinutes", s.LongBreakMinutes, 1, 120);
            s.LongBreakEvery = Int(d, "LongBreakEvery", s.LongBreakEvery, 0, 12);
            s.SoundChoice = Int(d, "SoundChoice", s.SoundChoice, 0, Sounds.Names.Length - 1);
            s.SoundFile = Str(d, "SoundFile", s.SoundFile);
            s.HeadsUp = Bool(d, "HeadsUp", s.HeadsUp);
            // Older settings had one sound for everything: the break sound starts out the same.
            s.BreakSoundChoice = Int(d, "BreakSoundChoice", s.SoundChoice, 0, Sounds.Names.Length - 1);
            s.BreakSoundFile = Str(d, "BreakSoundFile", s.SoundFile);
            s.HeadsUpChoice = Int(d, "HeadsUpChoice", s.HeadsUpChoice, 0, Sounds.HeadsUpNames.Length - 1);
            s.HeadsUpFile = Str(d, "HeadsUpFile", s.HeadsUpFile);
            s.Ambient = Int(d, "Ambient", s.Ambient, 0, FocusTimer.Ambient.Names.Length - 1);
            s.AmbientFile = Str(d, "AmbientFile", s.AmbientFile);
            s.AmbientVolume = Int(d, "AmbientVolume", s.AmbientVolume, 0, 100);
            s.AskNotes = Bool(d, "AskNotes", s.AskNotes);
            s.WeeklySummary = Bool(d, "WeeklySummary", s.WeeklySummary);
            s.LastWeekly = Str(d, "LastWeekly", s.LastWeekly);
            s.Hotkey = Int(d, "Hotkey", s.Hotkey, 0, Hotkeys.Names.Length - 1);
            s.AwayMinutes = Int(d, "AwayMinutes", s.AwayMinutes, 0, 120);
            s.GuardMode = Int(d, "GuardMode", s.GuardMode, 0, FocusTimer.Guard.Modes.Length - 1);
            s.GuardList = Str(d, "GuardList", s.GuardList);
            s.NudgeMinutes = Int(d, "NudgeMinutes", s.NudgeMinutes, 0, 120);
            s.CheckUpdates = Bool(d, "CheckUpdates", s.CheckUpdates);
            s.InstallPrompted = Bool(d, "InstallPrompted", s.InstallPrompted);
            long luc;
            s.LastUpdateCheck = long.TryParse(Str(d, "LastUpdateCheck", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out luc) && luc > 0 ? luc : 0;
            s.CycleCount = Int(d, "CycleCount", 0, 0, 12);

            s.Theme = Int(d, "Theme", s.Theme, 0, Pal.ThemeNames.Length - 1);
            s.Accent = Int(d, "Accent", s.Accent, 0, Pal.CustomIndex);
            s.CustomAccent = Hex(d, "CustomAccent", s.CustomAccent);
            s.BreakColor = Int(d, "BreakColor", s.BreakColor, -1, Pal.CustomIndex);
            int bgv;
            string bgs = Str(d, "BgColor", "");
            s.BgColor = bgs.Length == 6 && int.TryParse(bgs, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bgv) ? bgv : -1;
            s.UiScale = Int(d, "UiScale", s.UiScale, 0, 2);
            s.TimeFont = Int(d, "TimeFont", s.TimeFont, 0, 3);
            s.Progress = Int(d, "Progress", s.Progress, 0, 3);
            s.Corners = Int(d, "Corners", s.Corners, 0, 2);
            s.Opacity = Int(d, "Opacity", s.Opacity, 40, 100);
            s.ShowTask = Bool(d, "ShowTask", s.ShowTask);
            s.ShowReset = Bool(d, "ShowReset", s.ShowReset);
            s.ShowDone = Bool(d, "ShowDone", s.ShowDone);
            s.ShowSeconds = Bool(d, "ShowSeconds", s.ShowSeconds);
            s.DimIdle = Bool(d, "DimIdle", s.DimIdle);

            s.MiniShowTask = Bool(d, "MiniShowTask", s.MiniShowTask);
            s.DockSide = Int(d, "DockSide", s.DockSide, 0, 2);
            s.DockStyle = Int(d, "DockStyle", s.DockStyle, 0, 1);
            s.DockShowPlay = Bool(d, "DockShowPlay", s.DockShowPlay);

            s.Compact = Bool(d, "Compact", s.Compact);
            s.Docked = Bool(d, "Docked", s.Docked);
            s.TrayHinted = Bool(d, "TrayHinted", s.TrayHinted);
            s.X = Int(d, "X", s.X, int.MinValue, int.MaxValue);
            s.Y = Int(d, "Y", s.Y, int.MinValue, int.MaxValue);
            s.DockY = Int(d, "DockY", s.DockY, int.MinValue, int.MaxValue);
            s.IslandX = Int(d, "IslandX", s.IslandX, int.MinValue, int.MaxValue);
            s.DoneToday = Int(d, "DoneToday", s.DoneToday, 0, int.MaxValue);
            s.DoneDate = Str(d, "DoneDate", s.DoneDate);
            s.Task = Str(d, "Task", s.Task);
            s.SessMode = Int(d, "SessMode", 0, 0, 2);
            s.SessTotal = Int(d, "SessTotal", 0, 0, 600 * 60);
            s.SessLeft = Int(d, "SessLeft", 0, 0, 600 * 60);
            long end;
            s.SessEnd = long.TryParse(Str(d, "SessEnd", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out end) && end > 0 ? end : 0;
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                Put(sb, "FocusMinutes", FocusMinutes); Put(sb, "BreakMinutes", BreakMinutes);
                Put(sb, "AutoStartOnLaunch", AutoStartOnLaunch); Put(sb, "AutoStartNext", AutoStartNext);
                Put(sb, "PlaySound", PlaySound); Put(sb, "AlwaysOnTop", AlwaysOnTop); Put(sb, "Celebrate", Celebrate);
                sb.AppendLine("Presets=" + (Presets ?? "").Replace("\r", " ").Replace("\n", " "));
                Put(sb, "LongBreakMinutes", LongBreakMinutes); Put(sb, "LongBreakEvery", LongBreakEvery);
                Put(sb, "SoundChoice", SoundChoice);
                sb.AppendLine("SoundFile=" + (SoundFile ?? ""));
                Put(sb, "BreakSoundChoice", BreakSoundChoice);
                sb.AppendLine("BreakSoundFile=" + (BreakSoundFile ?? ""));
                Put(sb, "HeadsUpChoice", HeadsUpChoice);
                sb.AppendLine("HeadsUpFile=" + (HeadsUpFile ?? ""));
                Put(sb, "Ambient", Ambient);
                sb.AppendLine("AmbientFile=" + (AmbientFile ?? ""));
                Put(sb, "AmbientVolume", AmbientVolume);
                Put(sb, "AskNotes", AskNotes); Put(sb, "WeeklySummary", WeeklySummary);
                sb.AppendLine("LastWeekly=" + (LastWeekly ?? ""));
                Put(sb, "Hotkey", Hotkey);
                Put(sb, "AwayMinutes", AwayMinutes); Put(sb, "GuardMode", GuardMode);
                sb.AppendLine("GuardList=" + (GuardList ?? "").Replace("\r", " ").Replace("\n", " "));
                Put(sb, "HeadsUp", HeadsUp); Put(sb, "NudgeMinutes", NudgeMinutes);
                Put(sb, "CheckUpdates", CheckUpdates); Put(sb, "InstallPrompted", InstallPrompted);
                sb.AppendLine("LastUpdateCheck=" + LastUpdateCheck.ToString(CultureInfo.InvariantCulture));
                Put(sb, "CycleCount", CycleCount);
                Put(sb, "Theme", Theme); Put(sb, "Accent", Accent);
                sb.AppendLine("CustomAccent=" + (CustomAccent & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture));
                Put(sb, "BreakColor", BreakColor);
                sb.AppendLine("BgColor=" + (BgColor < 0 ? "" : (BgColor & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture)));
                Put(sb, "UiScale", UiScale); Put(sb, "TimeFont", TimeFont); Put(sb, "Progress", Progress);
                Put(sb, "Corners", Corners); Put(sb, "Opacity", Opacity);
                Put(sb, "ShowTask", ShowTask); Put(sb, "ShowReset", ShowReset); Put(sb, "ShowDone", ShowDone);
                Put(sb, "ShowSeconds", ShowSeconds); Put(sb, "DimIdle", DimIdle);
                Put(sb, "MiniShowTask", MiniShowTask); Put(sb, "DockSide", DockSide);
                Put(sb, "DockStyle", DockStyle); Put(sb, "DockShowPlay", DockShowPlay);
                Put(sb, "Compact", Compact); Put(sb, "Docked", Docked); Put(sb, "TrayHinted", TrayHinted);
                Put(sb, "X", X); Put(sb, "Y", Y); Put(sb, "DockY", DockY); Put(sb, "IslandX", IslandX);
                Put(sb, "DoneToday", DoneToday);
                sb.AppendLine("DoneDate=" + DoneDate);
                if (SessTotal > 0)
                {
                    Put(sb, "SessMode", SessMode); Put(sb, "SessTotal", SessTotal); Put(sb, "SessLeft", SessLeft);
                    sb.AppendLine("SessEnd=" + SessEnd.ToString(CultureInfo.InvariantCulture));
                }
                sb.AppendLine("Task=" + (Task ?? "").Replace("\r", " ").Replace("\n", " "));
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public void RollDate()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (DoneDate != today) { DoneDate = today; DoneToday = 0; }
        }

        static void Put(StringBuilder sb, string k, int v) { sb.AppendLine(k + "=" + v.ToString(CultureInfo.InvariantCulture)); }
        static void Put(StringBuilder sb, string k, bool v) { sb.AppendLine(k + "=" + (v ? "1" : "0")); }

        static string Str(Dictionary<string, string> d, string k, string def)
        {
            string v;
            return d.TryGetValue(k, out v) ? v.Trim() : def;
        }

        static bool Bool(Dictionary<string, string> d, string k, bool def)
        {
            string v;
            if (!d.TryGetValue(k, out v)) return def;
            v = v.Trim().ToLowerInvariant();
            return v == "1" || v == "true";
        }

        static int Int(Dictionary<string, string> d, string k, int def, int lo, int hi)
        {
            string v; int r;
            if (!d.TryGetValue(k, out v) || !int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r)) return def;
            return Clamp(r, lo, hi);
        }

        static int Hex(Dictionary<string, string> d, string k, int def)
        {
            string v; int r;
            if (!d.TryGetValue(k, out v) || !int.TryParse(v.Trim().TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)) return def;
            return r & 0xFFFFFF;
        }

        public static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }

        // ---- launch with Windows (per-user Run key, no admin needed)
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "FocusTimer";

        public static bool StartupEnabled
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                        return k != null && k.GetValue(RunName) != null;
                }
                catch { return false; }
            }
        }

        public static void SetStartup(bool on, string exe = null)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + (exe ?? Application.ExecutablePath) + "\"");
                    else if (k.GetValue(RunName) != null) k.DeleteValue(RunName, false);
                }
            }
            catch { }
        }
    }
}
