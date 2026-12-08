using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FocusTimer
{
    // ------------------------------------------------------------------ sounds
    static class Sounds
    {
        public static readonly string[] Names = { "Alarm", "Chimes", "Tada", "Ring", "Custom" };
        static readonly string[] Files = { "Alarm01.wav", "chimes.wav", "tada.wav", "Ring06.wav" };
        public const int CustomIndex = 4;

        static string Media(string f)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", f);
        }

        public static string PathFor(int choice, string custom)
        {
            if (choice == CustomIndex && !string.IsNullOrEmpty(custom) && File.Exists(custom)) return custom;
            if (choice < 0 || choice >= Files.Length) choice = 0;
            return Media(Files[choice]);
        }

        public static void Play(string path)
        {
            try
            {
                if (File.Exists(path)) Native.PlaySound(path, IntPtr.Zero, 0x20000 | 0x0001 | 0x0002); // FILENAME | ASYNC | NODEFAULT
                else System.Media.SystemSounds.Exclamation.Play();
            }
            catch { }
        }

        // focusEnded: true when a focus session just finished (break starts), false when a break finished.
        public static void PlayEnd(Settings s, bool focusEnded)
        {
            Play(focusEnded ? PathFor(s.SoundChoice, s.SoundFile) : PathFor(s.BreakSoundChoice, s.BreakSoundFile));
        }

        // The cue a minute before a focus session ends. Quiet built-ins, or your own .wav.
        public static readonly string[] HeadsUpNames = { "Soft", "Ding", "Chimes", "Custom" };
        static readonly string[] HeadsUpFiles = { "Windows Notify System Generic.wav", "Windows Ding.wav", "chimes.wav" };
        public const int HeadsUpCustom = 3;

        public static string HeadsUpPath(int choice, string custom)
        {
            if (choice == HeadsUpCustom && !string.IsNullOrEmpty(custom) && File.Exists(custom)) return custom;
            if (choice < 0 || choice >= HeadsUpFiles.Length) choice = 0;
            return Media(HeadsUpFiles[choice]);
        }

        public static void PlayHeadsUp(Settings s) { Play(HeadsUpPath(s.HeadsUpChoice, s.HeadsUpFile)); }
    }

    // ------------------------------------------------------------------ authenticode
    static class Signature
    {
        public struct Result
        {
            public bool Signed, Valid;
            public string Subject;
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        static extern uint WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WINTRUST_DATA data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile, pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData, pSIPClientData;
            public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData, pwszURLReference;
            public uint dwProvFlags, dwUIContext;
            public IntPtr pSignatureSettings;
        }

        const uint TRUST_E_NOSIGNATURE = 0x800B0100, TRUST_E_SUBJECT_FORM_UNKNOWN = 0x800B0003, TRUST_E_PROVIDER_UNKNOWN = 0x800B0001;

        public static Result Check(string path)
        {
            var r = new Result();
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var fi = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)), pcwszFilePath = path };
            IntPtr pFile = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            try
            {
                Marshal.StructureToPtr(fi, pFile, false);
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = 2,            // WTD_UI_NONE
                    fdwRevocationChecks = 0,   // WTD_REVOKE_NONE
                    dwUnionChoice = 1,         // WTD_CHOICE_FILE
                    pFile = pFile,
                    dwProvFlags = 0x10,        // WTD_REVOCATION_CHECK_NONE: works offline
                };
                uint hr = WinVerifyTrust(IntPtr.Zero, ref action, ref data);
                r.Valid = hr == 0;
                r.Signed = hr != TRUST_E_NOSIGNATURE && hr != TRUST_E_SUBJECT_FORM_UNKNOWN && hr != TRUST_E_PROVIDER_UNKNOWN;
            }
            catch { }
            finally
            {
                Marshal.DestroyStructure(pFile, typeof(WINTRUST_FILE_INFO));
                Marshal.FreeHGlobal(pFile);
            }
            if (r.Signed)
                try { r.Subject = X509Certificate.CreateFromSignedFile(path).Subject; } catch { }
            return r;
        }
    }

    // ------------------------------------------------------------------ updates
    class UpdateInfo
    {
        public Version Version;
        public string Tag, ExeUrl, SumsUrl, PageUrl;
    }

    // Asks GitHub for the latest release. This (and downloading an update you accept)
    // is the app's only network use, and it only happens when update checks are on.
    static class Updater
    {
        public const string Repo = "sirajju/focus-timer";
        public const string ProjectUrl = "https://github.com/" + Repo;
        public const string LatestApi = "https://api.github.com/repos/" + Repo + "/releases/latest";

        public static Version Current
        {
            get { var v = typeof(Updater).Assembly.GetName().Version; return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
        }

        public static string CurrentText { get { return "v" + Current.ToString(3); } }

        static WebClient Client()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
            var c = new WebClient();
            c.Headers[HttpRequestHeader.UserAgent] = "FocusTimer-Updater";
            c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            c.Encoding = Encoding.UTF8;
            return c;
        }

        // Returns the latest release, or null if it has no FocusTimer.exe. Throws on network errors.
        public static UpdateInfo Fetch(string apiUrl)
        {
            string json;
            using (var c = Client()) json = c.DownloadString(apiUrl);
            return Parse(json);
        }

        public static UpdateInfo Parse(string json)
        {
            var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
            if (!tag.Success) return null;
            var m = Regex.Match(tag.Groups[1].Value, @"(\d+)\.(\d+)\.(\d+)");
            if (!m.Success) return null;
            var u = new UpdateInfo
            {
                Tag = tag.Groups[1].Value,
                Version = new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)),
            };
            var page = Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]+/releases/tag/[^\"]+)\"");
            u.PageUrl = page.Success ? page.Groups[1].Value : ProjectUrl + "/releases/latest";
            foreach (Match a in Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
            {
                string url = a.Groups[1].Value;
                if (url.EndsWith("/FocusTimer.exe", StringComparison.OrdinalIgnoreCase)) u.ExeUrl = url;
                else if (url.EndsWith("/SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) u.SumsUrl = url;
            }
            return u.ExeUrl != null && u.SumsUrl != null ? u : null;
        }

        public static bool IsNewer(UpdateInfo u) { return u != null && u.Version > Current; }

        // Downloads, verifies and swaps in the new exe next to targetExe. Returns null on
        // success, or a message saying why nothing was changed.
        public static string Apply(UpdateInfo u, string targetExe)
        {
            return Stage(u, targetExe) ?? Swap(targetExe);
        }

        public static string StagedPath(string targetExe) { return Path.Combine(Path.GetDirectoryName(targetExe), "FocusTimer.new.exe"); }

        // Downloads the update and checks it (SHA-256 against the release's SHA256SUMS.txt, and the
        // same publisher if this copy is signed), leaving it next to targetExe as FocusTimer.new.exe.
        // Returns null when it's ready to swap in, or why it isn't (and nothing is left behind).
        public static string Stage(UpdateInfo u, string targetExe)
        {
            string tmp = StagedPath(targetExe);
            byte[] exe; string sums;
            try
            {
                using (var c = Client())
                {
                    exe = c.DownloadData(u.ExeUrl);
                    sums = c.DownloadString(u.SumsUrl);
                }
            }
            catch (Exception ex) { return "The download failed: " + ex.Message; }

            string expected = null;
            foreach (var line in sums.Split('\n'))
            {
                var p = line.Trim().Split(new[] { ' ', '*' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 2 && p[1].Equals("FocusTimer.exe", StringComparison.OrdinalIgnoreCase)) expected = p[0].ToLowerInvariant();
            }
            string actual;
            using (var sha = SHA256.Create()) actual = BitConverter.ToString(sha.ComputeHash(exe)).Replace("-", "").ToLowerInvariant();
            if (expected == null || expected != actual) return "The download didn't match its published checksum, so it wasn't installed.";

            try
            {
                File.WriteAllBytes(tmp, exe);
                var cur = Signature.Check(targetExe);
                var nu = Signature.Check(tmp);
                string why = null;
                if (nu.Signed && !nu.Valid) why = "The update's signature isn't valid, so it wasn't installed.";
                else if (cur.Valid && !(nu.Valid && nu.Subject == cur.Subject))
                    why = "The update isn't signed by the same publisher as this copy, so it wasn't installed.";
                if (why != null) { TryDelete(tmp); return why; }
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                TryDelete(tmp);
                return "Windows didn't allow writing to " + Path.GetDirectoryName(targetExe) + ". Install Focus Timer (Settings > About) or download the new version yourself.";
            }
            catch (Exception ex)
            {
                TryDelete(tmp);
                return "The update couldn't be downloaded: " + ex.Message;
            }
        }

        // Puts a staged update in place. The running exe is renamed (Windows allows that) and
        // removed on the next start. Returns null on success, or why nothing changed.
        public static string Swap(string targetExe)
        {
            string tmp = StagedPath(targetExe), old = Path.Combine(Path.GetDirectoryName(targetExe), "FocusTimer.old.exe");
            if (!File.Exists(tmp)) return "The downloaded update is missing.";
            try
            {
                TryDelete(old);
                File.Move(targetExe, old);
                try { File.Move(tmp, targetExe); }
                catch { File.Move(old, targetExe); throw; }
                return null;
            }
            catch (Exception ex)
            {
                TryDelete(tmp);
                return "The update couldn't be installed: " + ex.Message;
            }
        }

        // Leftovers from an update: the previous exe and any half-written download.
        public static void CleanUp(string exePath)
        {
            string dir = Path.GetDirectoryName(exePath);
            TryDelete(Path.Combine(dir, "FocusTimer.old.exe"));
            TryDelete(Path.Combine(dir, "FocusTimer.new.exe"));
        }

        static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }
    }

    // ------------------------------------------------------------------ install / uninstall
    // A per-user install, no admin rights: the exe goes to %LOCALAPPDATA%\Programs\FocusTimer,
    // with a Start menu shortcut and an entry in Settings > Apps for uninstalling.
    static class Installer
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\FocusTimer";

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FocusTimer"); }
        }
        public static string ExePath { get { return Path.Combine(Dir, "FocusTimer.exe"); } }
        public static string ShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Focus Timer.lnk"); }
        }

        public static bool IsInstalledCopy
        {
            get
            {
                try { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(ExePath), StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            }
        }

        public static bool IsInstalled { get { return File.Exists(ExePath); } }

        // Copies sourceExe into dir and registers it. Returns the installed exe path.
        public static string Install(string sourceExe, string dir, string shortcut, bool register)
        {
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, "FocusTimer.exe");
            if (!string.Equals(Path.GetFullPath(sourceExe), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                File.Copy(sourceExe, target, true);
            if (shortcut != null) CreateShortcut(shortcut, target);
            if (register) Register(target);
            return target;
        }

        public static void Install(bool startup)
        {
            string exe = Install(Application.ExecutablePath, Dir, ShortcutPath, true);
            Settings.SetStartup(startup, exe);
        }

        // Writes (or refreshes, e.g. after an update) the Settings > Apps entry.
        public static void Register(string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
                {
                    k.SetValue("DisplayName", "Focus Timer");
                    k.SetValue("DisplayVersion", Updater.Current.ToString(3));
                    k.SetValue("Publisher", "sirajju");
                    k.SetValue("DisplayIcon", exe + ",0");
                    k.SetValue("InstallLocation", Path.GetDirectoryName(exe));
                    k.SetValue("UninstallString", "\"" + exe + "\" --uninstall");
                    k.SetValue("QuietUninstallString", "\"" + exe + "\" --uninstall --quiet");
                    k.SetValue("URLInfoAbout", Updater.ProjectUrl);
                    k.SetValue("HelpLink", Updater.ProjectUrl);
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
                    if (k.GetValue("InstallDate") == null) k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                }
            }
            catch { }
        }

        static void CreateShortcut(string lnk, string target)
        {
            object shell = null, link = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(lnk));
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                shell = Activator.CreateInstance(t);
                link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type lt = link.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(target) });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "Floating single-task focus timer" });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { target + ",0" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch { }
            finally
            {
                if (link != null) Marshal.FinalReleaseComObject(link);
                if (shell != null) Marshal.FinalReleaseComObject(shell);
            }
        }

        // Removes everything the install added. The exe can't delete itself while running,
        // so a hidden cmd waits a moment and then removes the install folder.
        public static void Uninstall(bool removeData)
        {
            try { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); } catch { }
            Settings.SetStartup(false, null);
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            if (removeData) try { if (Directory.Exists(Settings.Dir)) Directory.Delete(Settings.Dir, true); } catch { }
        }

        public static void ScheduleFolderRemoval()
        {
            if (Directory.Exists(Dir))
            {
                try
                {
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + Dir + "\"")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden,
                    });
                }
                catch { }
            }
        }
    }
}
