// The real PC: looks at Windows and does things in it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Whenever
{
    public class Pc : World
    {
        /// <summary>Messages, speech, black screens and "stay awake" belong to the window thread, so App.cs does them.</summary>
        public interface IFront
        {
            void Show(string text);
            void Say(string text);
            void Dark(bool on, string why, IntPtr keep);
            bool IsDark { get; }
            void Awake(bool on);
        }

        readonly IFront front;
        Moment moment = new Moment();
        List<SoundDevice> devices = new List<SoundDevice>();
        List<string> networks = new List<string>();
        Native.Power power;
        readonly Dictionary<string, HashSet<string>> seen = new Dictionary<string, HashSet<string>>();
        List<string> paused = new List<string>();
        HashSet<string> drives;
        uint awaySince;
        bool away, awake;
        int looks;

        public bool ScreenLocked;
        public Watcher Watcher;
        public Action DrivePlugged = delegate { };

        public Pc(IFront front) { this.front = front; }

        public override DateTime Now { get { return DateTime.Now; } }
        public override bool Locked { get { return ScreenLocked; } }

        // -- looking --

        public override void Look(ICollection<Rule> rules)
        {
            var parts = rules.Select(r => r.When).Concat(rules.SelectMany(r => r.Only)).ToList();
            Func<string, bool> any = start => parts.Any(p => p.Kind.StartsWith(start));
            looks++;
            if (any("app_") || any("only_open") || any("only_closed")) moment = Apps.Now();
            if (any("device_") && looks % 2 == 0 || looks == 1) devices = Sound.Devices();
            if (any("network") && looks % 5 == 0 || looks == 1 && any("network")) networks = Networks();
            if (any("battery") || any("charger_")) Native.GetSystemPowerStatus(out power);
            if (any("drive_"))
            {
                var now = Drives();
                if (drives != null && now.Any(d => !drives.Contains(d))) DrivePlugged();
                drives = now;
            }
            else drives = null;
            if (Watcher != null)
            {
                Watcher.Watch(rules.Where(r => r.When.Kind == "file_arrives").Select(r => Folders.Find(r.When["folder"])));
                Watcher.Check();
            }
        }

        static HashSet<string> Drives()
        {
            return new HashSet<string>(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable && d.IsReady || d.DriveType == DriveType.Fixed).Select(d => d.Name));
        }

        public static List<string> Networks()
        {
            var names = new List<string>();
            try
            {
                dynamic manager = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
                foreach (dynamic network in manager.GetNetworks(1)) names.Add((string)network.GetName());
            }
            catch (Exception e) { Log.Write("Networks: " + e.Message); }
            return names;
        }

        public override bool IsTrue(Part part)
        {
            switch (part.Kind)
            {
                case "app_opens": return Apps.IsOpen(part["app"], moment);
                case "device_connects": return Device(part["device"]) != null;
                case "lock": return ScreenLocked;
                case "idle": return Away(part.Number("minutes"));
                case "network": return networks.Any(n => Words.Same(n, part["name"]));
                case "battery": return HasBattery && power.Percent <= 100 && power.Percent < part.Number("percent");
                case "charger_out": return HasBattery && power.Line == 0;
                case "charger_in": return HasBattery && power.Line == 1;
            }
            return false;
        }

        bool HasBattery { get { return power.Flag != 255 && (power.Flag & 128) == 0; } }

        SoundDevice Device(string name)
        {
            return Words.Same(name, Words.Headphones) ? devices.FirstOrDefault(d => d.Headphones) : devices.FirstOrDefault(d => Words.Same(d.Name, name));
        }

        /// <summary>Nobody touched mouse or keyboard for a while, and no game, video or song is on. Stays true until somebody does.</summary>
        bool Away(int minutes)
        {
            var last = new Native.LastInput { Size = 8 };
            if (!Native.GetLastInputInfo(ref last)) return false;
            if (away && last.Time != awaySince) away = false;
            uint idle = unchecked((uint)Environment.TickCount - last.Time);
            if (idle < minutes * 60000L) return false;
            if (!away && (Apps.SomethingFullscreen() || Sound.Playing())) return false;
            away = true;
            awaySince = last.Time;
            return true;
        }

        // -- things that can be put back --

        public override string KeyOf(Part action, About about)
        {
            switch (action.Kind)
            {
                case "mute_app": case "unmute_app": return "mute:" + action["app"];
                case "app_volume": return "level:" + action["app"];
                case "volume": return "volume:" + Target(about);
                case "mute": case "unmute": return "silence:" + Target(about);
                case "pause": return "paused";
                case "dark": return "dark";
                case "theme": return "theme";
                case "awake": return "awake";
            }
            throw new ArgumentException(action.Kind);
        }

        /// <summary>"Whenever my headphones connect, set the volume" means the volume of the headphones.</summary>
        string Target(About about)
        {
            string id = "";
            if (about != null && about.Device != "")
            {
                var device = Device(about.Device);
                // Bluetooth headphones set their own volume right after they connect. Wait until that's over.
                if (device != null) { id = device.Id; System.Threading.Thread.Sleep(1500); }
            }
            if (id == "") id = Sound.Default();
            if (id == "") throw new Problem("There are no speakers or headphones connected.");
            return id;
        }

        public override string ValueOf(Part action)
        {
            switch (action.Kind)
            {
                case "app_volume": case "volume": return action["percent"];
                case "theme": return action["mode"];
                case "unmute": case "unmute_app": return "0";
            }
            return "1";
        }

        static List<Session> SoundsOf(string key) { return Sound.Sessions(Apps.Processes(key.Substring(key.IndexOf(':') + 1), Apps.Now())); }

        public override string Read(string key)
        {
            string id = key.Substring(key.IndexOf(':') + 1);
            try
            {
                if (key.StartsWith("mute:")) { var list = SoundsOf(key); return list.Count == 0 ? null : list.All(s => s.Muted) ? "1" : "0"; }
                if (key.StartsWith("level:")) { var list = SoundsOf(key); return list.Count == 0 ? null : list[0].Level.ToString(); }
                if (key.StartsWith("volume:")) return Sound.GetLevel(id).ToString();
                if (key.StartsWith("silence:")) return Sound.GetMute(id) ? "1" : "0";
            }
            catch (Problem) { return null; }
            if (key == "theme") { string apps = Theme(), bars = Theme("SystemUsesLightTheme"); return apps == bars ? apps : apps + "/" + bars; }
            if (key == "dark") return front.IsDark ? "1" : "0";
            if (key == "awake") return awake ? "1" : "0";
            if (key == "paused") return Sound.Playing() ? "0" : "1";
            return null;
        }

        public override bool Fresh(string key)
        {
            HashSet<string> known;
            seen.TryGetValue(key, out known);
            return SoundsOf(key).Any(s => known == null || !known.Contains(s.Id));
        }

        public override bool Write(string key, string value, About about)
        {
            string id = key.Substring(key.IndexOf(':') + 1);
            if (key.StartsWith("mute:") || key.StartsWith("level:"))
            {
                var list = SoundsOf(key);
                foreach (var session in list) if (key[0] == 'm') session.Muted = value == "1"; else session.Level = int.Parse(value);
                seen[key] = new HashSet<string>(list.Select(s => s.Id));
                return list.Count > 0;
            }
            if (key.StartsWith("volume:")) { Sound.SetLevel(id, int.Parse(value)); return true; }
            if (key.StartsWith("silence:")) { Sound.SetMute(id, value == "1"); return true; }
            if (key == "theme") { SetTheme(value); return true; }
            if (key == "awake") { front.Awake(awake = value == "1"); return true; }
            if (key == "paused")
            {
                if (value == "1") { var now = Sound.Pause(); if (now.Count > 0) paused = now; }
                else if (paused.Count > 0) { Sound.Play(paused); paused = new List<string>(); }
                return true;
            }
            if (key == "dark")
            {
                IntPtr keep = IntPtr.Zero;
                string why = "";
                if (about != null && about.Rule != null)
                {
                    var app = about.Rule.When.Kind.StartsWith("app_") ? about.Rule.When : about.Rule.Only.FirstOrDefault(o => o.Kind == "only_open");
                    if (app != null)
                    {
                        var now = Apps.Now();
                        keep = Words.Same(app["app"], Words.AnyGame) ? (Apps.Fullscreen(now) != 0 ? Native.GetForegroundWindow() : IntPtr.Zero) : Apps.WindowsOf(app["app"], now).FirstOrDefault();
                    }
                    if (about.Rule.Back) why = Words.Get(about.Rule.When.Kind).During(about.Rule.When).Replace("\"", "");
                }
                front.Dark(value == "1", why, keep);
                return true;
            }
            return false;
        }

        // -- dark and light mode --

        // The tests use another place, so they don't change how the PC looks.
        public static string ThemeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        public static string Theme(string name = "AppsUseLightTheme")
        {
            using (var key = Registry.CurrentUser.OpenSubKey(ThemeKey)) return key != null && Equals(key.GetValue(name), 0) ? "dark" : "light";
        }

        /// <summary>"dark", "light", or "light/dark" for somebody who has light apps and a dark taskbar.</summary>
        static void SetTheme(string mode)
        {
            string[] both = mode.Split('/');
            using (var key = Registry.CurrentUser.CreateSubKey(ThemeKey))
            {
                key.SetValue("AppsUseLightTheme", both[0] == "light" ? 1 : 0, RegistryValueKind.DWord);
                key.SetValue("SystemUsesLightTheme", both[both.Length - 1] == "light" ? 1 : 0, RegistryValueKind.DWord);
            }
            IntPtr result;
            Native.SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 1000, out result);
        }

        // -- things that happen once --

        public override string Run(Part action, About about)
        {
            switch (action.Kind)
            {
                case "show": front.Show(action["text"]); return "";
                case "say": front.Say(action["text"]); return "";
                case "play": return Sound.Play(null) ? "" : "There was no music to play.";
                case "next": return Sound.Next() ? "" : "There was no song to skip.";
                case "light": front.Dark(false, "", IntPtr.Zero); return "";
                case "open": return Open(action["target"]);
                case "close": return Close(action["app"]);
                case "lock_pc": if (!Native.LockWorkStation()) throw new Problem("Windows didn't let me lock the PC."); return "";
                case "sleep_pc": if (!Native.SetSuspendState(false, false, false)) throw new Problem("Windows didn't let me put the PC to sleep."); return "";
                case "unpack": return Files.Unpack(File(about));
                case "move": return Files.Move(File(about), Folders.Find(action["folder"]));
                case "recycle": return Files.Recycle(File(about));
                case "open_file":
                    if (Files.IsProgram(File(about))) throw new Problem("I didn't open " + Path.GetFileName(about.File) + ", because it could run a program. Open it yourself if you trust it.");
                    Process.Start(new ProcessStartInfo(about.File) { UseShellExecute = true });
                    return "";
            }
            throw new Problem("I don't know how to do \"" + action.Kind + "\".");
        }

        static string File(About about)
        {
            if (string.IsNullOrEmpty(about.File)) throw new Problem("This one needs a real file. Put one in the folder to try it.");
            return about.File;
        }

        static string Open(string target)
        {
            if (Folders.Known(target) != null) { Process.Start("explorer.exe", "\"" + Folders.Find(target) + "\""); return ""; }
            if (Apps.Launch(target)) return "";
            if (Words.LooksLikeSite(target)) { Process.Start(new ProcessStartInfo(Regex.IsMatch(target, "^https?://", RegexOptions.IgnoreCase) ? target : "https://" + target) { UseShellExecute = true }); return ""; }
            if (Regex.IsMatch(target, @"^[A-Za-z]:\\") && (System.IO.File.Exists(target) || Directory.Exists(target)))
            {
                if (Files.IsProgram(target) && Files.ReadMark(target) != null) throw new Problem("I didn't open " + Path.GetFileName(target) + ", because it's a program from the internet. Open it yourself if you trust it.");
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(target) ?? target });
                return "";
            }
            throw new Problem("I can't find \"" + target + "\" on this PC.");
        }

        /// <summary>The same as clicking the X. Apps can still ask if you want to save, nothing gets killed.</summary>
        static string Close(string app)
        {
            var windows = Apps.WindowsOf(app, Apps.Now()).ToList();
            foreach (var window in windows) Native.PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
            return windows.Count == 0 ? app + " wasn't open." : "";
        }
    }
}
