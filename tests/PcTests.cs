using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;
using Whenever;

namespace Tests
{
    /// <summary>The real Windows, with a pretend app. Nothing you'd notice: its window is outside of the screen and it plays silence.</summary>
    static class PcTests
    {
        class Quiet : Pc.IFront
        {
            public List<string> Did = new List<string>();
            public void Show(string text) { Did.Add("show " + text); }
            public void Say(string text) { Did.Add("say " + text); }
            public void Dark(bool on, string why, IntPtr keep) { IsDark = on; Did.Add("dark " + on + " " + why); }
            public bool IsDark { get; private set; }
            public void Awake(bool on) { Did.Add("awake " + on); }
        }

        static bool Until(Func<bool> done, int seconds = 10) { for (int i = 0; i < seconds * 10; i++) { if (done()) return true; Thread.Sleep(100); } return done(); }

        public static void All()
        {
            var clock = Stopwatch.StartNew();
            var moment = Apps.Now();
            Run.True(moment.Processes.Count > 5, "sees processes: " + moment.Processes.Count);
            for (int i = 0; i < 20; i++) { moment = Apps.Now(); foreach (string app in new[] { "Minecraft", "Discord", "any game", "Roblox", "Spotify" }) Apps.IsOpen(app, moment); }
            Run.True(clock.ElapsedMilliseconds / 20 < 250, "looking around is quick: " + clock.ElapsedMilliseconds / 20 + " ms");
            using (var done = new ManualResetEvent(false)) { Apps.LookAround(() => done.Set()); done.WaitOne(20000); }
            var names = Apps.AllNames();
            Run.True(names.Count > 3 && names.All(n => n.Trim() != ""), "finds installed apps: " + names.Count);
            Run.True(names.Any(n => n.Contains("Notepad") || n.Contains("Paint") || n.Contains("Edge")), "with the usual ones");
            Run.Same(Folders.Find("Downloads").Length > 3, true, "Downloads is at " + Folders.Find("Downloads").Length + " letters");
            Pc.Networks();

            // which program is which
            var fits = new[,]
            {
                { "Minecraft", "Minecraft.Windows.exe", "Minecraft", "yes" }, { "Minecraft", "javaw.exe", "Minecraft 1.21.4", "yes" }, { "Minecraft", "javaw.exe", "Minecraft* 1.20.1 - Singleplayer", "yes" }, { "Minecraft", "javaw.exe", "IntelliJ IDEA", "no" },
                { "Minecraft", "MinecraftLauncher.exe", "Minecraft Launcher", "no" }, { "Minecraft Launcher", "MinecraftLauncher.exe", "Minecraft Launcher", "yes" }, { "Minecraft", "chrome.exe", "Minecraft Wiki - Google Chrome", "no" },
                { "Roblox", "RobloxPlayerBeta.exe", "Roblox", "yes" }, { "Roblox", "RobloxStudioBeta.exe", "Roblox Studio", "no" }, { "Discord", "Discord.exe", "Friends - Discord", "yes" }, { "Google Chrome", "chrome.exe", "New Tab", "yes" }, { "Visual Studio Code", "Code.exe", "a.txt", "yes" },
                { "Spotify", "Spotify.exe", "Song", "yes" }, { "OBS Studio", "obs64.exe", "OBS 30", "yes" }, { "Paint", "paintdotnet.exe", "Paint.NET", "no" }, { "Paint", "mspaint.exe", "Untitled - Paint", "yes" }
            };
            for (int i = 0; i < fits.GetLength(0); i++) Run.Same(Apps.Fits(fits[i, 0], new Running { File = fits[i, 1], Path = "C:\\Programs\\x\\" + fits[i, 1] }, fits[i, 2]) ? "yes" : "no", fits[i, 3], fits[i, 0] + " = " + fits[i, 1] + " \"" + fits[i, 2] + "\"");

            // the pretend app
            string pretend = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Pretend.exe"), game = Path.Combine(Store.Folder, "Whenever Test Game.exe");
            Directory.CreateDirectory(Store.Folder);
            File.Copy(pretend, game, true);
            var front = new Quiet();
            var pc = new Pc(front);
            Pc.ThemeKey = @"Software\WheneverTests";
            var ran = new List<string>();
            var engine = new Engine(pc, s => { });
            engine.Ran += (r, ok, words) => { lock (ran) ran.Add(ok + words); };
            var part = new Part("app_opens", "app", "Whenever Test Game");
            Run.True(!Apps.IsOpen(part["app"], Apps.Now()), "the pretend app isn't open yet");
            bool sound = Sound.Default() != "";
            using (var key = Registry.CurrentUser.CreateSubKey(Pc.ThemeKey)) { key.SetValue("AppsUseLightTheme", 1); key.SetValue("SystemUsesLightTheme", 0); }
            var rule = new Rule { When = part, Back = true, Do = { new Part("mute_app", "app", "Whenever Test Game"), new Part("theme", "mode", "dark"), new Part("awake"), new Part("dark") } };
            engine.Use(new[] { rule });
            bool leaving = false;
            var ticking = new Thread(() => { while (!leaving) { engine.Tick(); Thread.Sleep(200); } });
            ticking.Start();
            Process started = null;
            try
            {
                Thread.Sleep(500);
                started = Process.Start(new ProcessStartInfo(game, "\"Some Title\" sound") { UseShellExecute = false });
                Run.True(Until(() => pc.Read("theme") == "dark"), "notices the app and switches to dark mode");
                Run.True(Until(() => front.IsDark), "black screens");
                Run.True(front.Did.Contains("dark True Whenever Test Game is open") && front.Did.Contains("awake True"), "says why: " + string.Join(", ", front.Did));
                if (sound)
                {
                    Run.True(Until(() => pc.Read("mute:Whenever Test Game") == "1"), "mutes the app");
                    pc.Write("level:Whenever Test Game", "25", null); Run.Same(pc.Read("level:Whenever Test Game"), "25", "sets the volume of the app"); pc.Write("level:Whenever Test Game", "100", null);
                }
                else Console.WriteLine("    (no speakers here, so sound isn't tested)");
                Run.Same(pc.Run(new Part("close", "app", "Whenever Test Game"), new About()), "", "closes the app");
                Run.True(started.WaitForExit(5000), "it's closed");
                Run.True(Until(() => pc.Read("theme") == "light/dark"), "the colours are back, light apps and dark taskbar: " + pc.Read("theme"));
                Run.True(Until(() => !front.IsDark && front.Did.Contains("awake False")), "everything else is back");
                if (sound)
                {
                    started = Process.Start(new ProcessStartInfo(game, "\"Some Title\" sound") { UseShellExecute = false });
                    engine.Use(new Rule[0]);
                    Run.True(Until(() => pc.Read("mute:Whenever Test Game") == "0"), "and it isn't muted for ever: " + pc.Read("mute:Whenever Test Game"));
                    string device = Sound.Default(); int level = Sound.GetLevel(device); bool muted = Sound.GetMute(device);
                    pc.Write("volume:" + device, level.ToString(), null); Run.Same(Sound.GetLevel(device), level, "the volume of the PC"); pc.Write("silence:" + device, muted ? "1" : "0", null); Run.Same(Sound.GetMute(device), muted, "mute of the PC");
                    Run.True(Sound.Devices().Count > 0, "speakers and headphones: " + Sound.Devices().Count);
                }
                Run.True(Until(() => { try { pc.Run(new Part("open", "target", game), new About()); return true; } catch (Exception e) { Console.WriteLine(e.Message); return false; } }), "opens a program by its path");
                Run.True(Until(() => Apps.IsOpen("Whenever Test Game", Apps.Now())), "and it's open");
                try { pc.Run(new Part("open", "target", "Surely Not An App 77"), new About()); Run.True(false, "an app that isn't there"); } catch (Problem e) { Run.True(e.Message.Contains("can't find"), e.Message); }
                Files.WriteMark(game, System.Text.Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n"));
                try { pc.Run(new Part("open", "target", Path.GetFullPath(game)), new About()); Run.True(false, "opens a downloaded program by its path!"); } catch (Problem e) { Run.True(e.Message.Contains("from the internet"), e.Message); }
                try { pc.Run(new Part("open_file"), new About { File = game }); Run.True(false, "opens a downloaded program!"); } catch (Problem e) { Run.True(e.Message.Contains("could run a program"), e.Message); }
            }
            finally
            {
                leaving = true;
                ticking.Join();
                engine.Quit();
                foreach (var left in Process.GetProcessesByName("Whenever Test Game")) try { left.Kill(); left.WaitForExit(2000); } catch { }
                Registry.CurrentUser.DeleteSubKeyTree(Pc.ThemeKey, false);
            }
            lock (ran) Run.True(ran.Count >= 1 && ran[0].StartsWith("True"), "no complaints: " + string.Join(" / ", ran));
        }
    }
}
