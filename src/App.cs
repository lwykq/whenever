// Starts everything and holds it together.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("Whenever")]
[assembly: AssemblyProduct("Whenever")]
[assembly: AssemblyDescription("Type one sentence and your PC does it from then on.")]
[assembly: AssemblyCompany("lwykq")]
[assembly: AssemblyCopyright("Copyright (c) 2026 lwykq")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: ComVisible(false)]
[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

namespace Whenever
{
    public class Main
    {
        public const string Site = "https://github.com/lwykq/whenever";
        public static string Version { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; } }

        public readonly Store Store = new Store();
        public readonly Engine Engine;
        public readonly Reader Reader;
        public readonly Front Front;
        readonly Pc pc;
        readonly Tray tray;
        readonly Application app;
        MainWindow window;
        Thread watching;
        volatile bool leaving;
        volatile List<string> appNames = new List<string>(), deviceNames = new List<string>(), networkNames = new List<string>();
        HwndSource keys;
        readonly Dictionary<int, string> hotkeys = new Dictionary<int, string>();

        public Main(Application app, bool quiet)
        {
            this.app = app;
            Look.Apply(app.Resources, Pc.Theme() == "dark");
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Look.Load("Look.xaml"));
            Store.Load();
            Front = new Front(app.Dispatcher);
            pc = new Pc(Front);
            Engine = new Engine(pc, held => Store.Save("holds.json", held));
            Reader = new Reader(new Names { Apps = () => appNames, Devices = () => deviceNames, Networks = () => networkNames });
            Engine.Ran += (rule, ok, words) => app.Dispatcher.BeginInvoke(new Action(() => Ran(rule, ok, words)));
            Engine.TooMuch += rule => app.Dispatcher.BeginInvoke(new Action(() => TooMuch(rule)));
            pc.Watcher = new Watcher(path => Engine.Happened("file_arrives", w => Words.Same(Folders.Find(w["folder"]).TrimEnd('\\'), Path.GetDirectoryName(path).TrimEnd('\\')) && Files.Fits(path, w["type"]), () => new About { File = path }));
            pc.DrivePlugged = () => Engine.Happened("drive_connects", w => true, () => new About());

            keys = new HwndSource(new HwndSourceParameters("Whenever keys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            keys.AddHook(OnMessage);
            SystemEvents.SessionSwitch += (s, e) =>
            {
                if (e.Reason == SessionSwitchReason.SessionLock) pc.ScreenLocked = true;
                if (e.Reason == SessionSwitchReason.SessionUnlock) pc.ScreenLocked = false;
            };
            SystemEvents.SessionEnding += (s, e) => { leaving = true; Engine.Quit(); };
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                bool night = Pc.Theme() == "dark";
                if (night == Look.Dark) return;
                Look.Apply(app.Resources, night);
                if (window != null) Look.Frame(window.Window);
            };
            tray = new Tray(Open, Pause, Leave);
            if (Store.Get("paused") == "yes") Engine.Paused = true;
            Startup.Refresh();
            Use();
            watching = new Thread(Watch) { IsBackground = true, Name = "Watching" };
            watching.Start();
            if (quiet) Engine.Happened("starts", w => true, () => new About());
            else Open();
        }

        // -- watching --

        void Watch()
        {
            Apps.LookAround(LookUpNames);
            Engine.Holds.Recover(Store.Open("holds.json"));
            int beat = 0;
            while (!leaving)
            {
                var clock = Stopwatch.StartNew();
                try { Engine.Tick(); }
                catch (Exception e) { Log.Write("Tick: " + e); }
                // The names are only for typing rules, so nobody needs them while the window is closed.
                if (++beat % 10 == 0 && window != null && window.IsOpen) LookUpNames();
                Thread.Sleep(Math.Max(100, 1000 - (int)clock.ElapsedMilliseconds));
            }
        }

        void LookUpNames()
        {
            try
            {
                appNames = Apps.AllNames();
                deviceNames = Sound.Devices(true).Select(d => d.Name).Distinct().ToList();
                networkNames = Pc.Networks();
            }
            catch (Exception e) { Log.Write("Names: " + e.Message); }
        }

        public List<string> AppNames { get { return appNames; } }
        public List<string> DeviceNames { get { return deviceNames; } }
        public List<string> NetworkNames { get { return networkNames; } }

        IntPtr OnMessage(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            string pressed;
            if (message == 0x312 && hotkeys.TryGetValue(w.ToInt32(), out pressed)) Engine.Happened("keys", p => Words.Same(p["keys"], pressed), () => new About());
            return IntPtr.Zero;
        }

        // -- rules --

        /// <summary>After every change: saves the rules and tells everybody.</summary>
        public void Changed() { Store.SaveRules(); Use(); }

        void Use()
        {
            foreach (int id in hotkeys.Keys) Native.UnregisterHotKey(keys.Handle, id);
            hotkeys.Clear();
            int next = 1;
            var taken = new List<string>();
            if (!Engine.Paused)
                foreach (string shortcut in Store.Rules.Where(r => r.On && r.When.Kind == "keys").Select(r => r.When["keys"]).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var parsed = Keys.Parse(shortcut);
                    if (parsed != null && Native.RegisterHotKey(keys.Handle, next, parsed.Modifiers | 0x4000, parsed.Key)) hotkeys[next++] = shortcut;
                    else taken.Add(shortcut);
                }
            Taken = taken;
            Engine.Use(Store.Rules);
            tray.Update(Engine.Paused, Store.Rules.Count(r => r.On));
        }

        /// <summary>Shortcuts that another program already has.</summary>
        public List<string> Taken = new List<string>();

        public void Pause(bool on)
        {
            Engine.Paused = on;
            Store.Set("paused", on ? "yes" : "");
            Use();
            if (window != null) window.Refresh();
        }

        void Ran(Rule ran, bool ok, string words)
        {
            var rule = Store.Rules.FirstOrDefault(r => r.Id == ran.Id);
            if (rule != null) { rule.Runs++; rule.Last = DateTime.Now; Store.SaveRules(); }
            Store.History.Add(new Entry { Time = DateTime.Now, Sentence = Words.Plain(ran), Words = words, Ok = ok });
            Store.SaveHistory();
            if (!ok) Front.Pop(words, null, null);
            if (window != null) window.Refresh();
        }

        void TooMuch(Rule ran)
        {
            var rule = Store.Rules.FirstOrDefault(r => r.Id == ran.Id);
            if (rule == null) return;
            rule.On = false;
            Changed();
            Store.History.Add(new Entry { Time = DateTime.Now, Sentence = Words.Plain(rule), Words = "Switched off, because it ran far too often in one minute.", Ok = false });
            Store.SaveHistory();
            Front.Pop("I switched a rule off, because it ran far too often in one minute.", "Show me", Open);
            if (window != null) window.Refresh();
        }

        // -- open and close --

        public void Open()
        {
            if (window == null)
            {
                window = new MainWindow(this);
                window.Window.Closing += (s, e) =>
                {
                    if (leaving) return;
                    e.Cancel = true;
                    window.Window.Hide();
                    if (Store.Get("told") == "") { Store.Set("told", "yes"); Front.Pop("Whenever keeps running down here, next to the clock. Right-click its icon to quit.", null, null); }
                };
            }
            window.Show();
        }

        public void Leave()
        {
            if (leaving) return;
            leaving = true;
            Engine.Quit();
            tray.Dispose();
            Front.Close();
            app.Shutdown();
        }
    }

    /// <summary>Starting with Windows: one line in the registry, the same place other apps use.</summary>
    public static class Startup
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        static string Command { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray"; } }

        public static bool On
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Run))
                using (var approved = Registry.CurrentUser.OpenSubKey(Approved))
                {
                    if (key == null || key.GetValue("Whenever") == null) return false;
                    var state = approved == null ? null : approved.GetValue("Whenever") as byte[]; // the switch in the Task Manager
                    return state == null || state.Length == 0 || (state[0] & 1) == 0;
                }
            }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Run))
                {
                    if (value) key.SetValue("Whenever", Command); else key.DeleteValue("Whenever", false);
                }
                if (value) using (var approved = Registry.CurrentUser.OpenSubKey(Approved, true)) if (approved != null) approved.DeleteValue("Whenever", false);
            }
        }

        /// <summary>If the app was moved to another folder, the line has to follow.</summary>
        public static void Refresh()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Run, true))
                    if (key != null && key.GetValue("Whenever") != null && !Equals(key.GetValue("Whenever"), Command)) key.SetValue("Whenever", Command);
            }
            catch (Exception e) { Log.Write("Startup: " + e.Message); }
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // One Whenever for each data folder. A second start only shows the first one.
            string name = "Whenever-" + BitConverter.ToString(new System.Security.Cryptography.SHA256CryptoServiceProvider().ComputeHash(System.Text.Encoding.UTF8.GetBytes(Store.Folder.ToLowerInvariant()))).Replace("-", "").Substring(0, 16);
            bool first;
            using (var one = new Mutex(true, name, out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-show"))
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-quit"))
            {
                bool quitting = args.Contains("--quit");
                if (!first)
                {
                    if (!quitting) { if (!args.Contains("--tray")) show.Set(); return 0; }
                    quit.Set();
                    try { if (!one.WaitOne(10000)) return 1; } catch (AbandonedMutexException) { }
                    one.ReleaseMutex();
                    return 0;
                }
                if (quitting) return 0;

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (s, e) => { Log.Write("Window: " + e.Exception); e.Handled = true; };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Crash: " + e.ExceptionObject);
                Main main = null;
                app.Startup += (s, e) =>
                {
                    try { main = new Main(app, args.Contains("--tray")); }
                    catch (Exception problem)
                    {
                        Log.Write("Start: " + problem);
                        MessageBox.Show("Whenever couldn't start:\n\n" + problem.Message, "Whenever");
                        app.Shutdown(1);
                    }
                };
                var ears = new Thread(() =>
                {
                    while (true)
                    {
                        int which = WaitHandle.WaitAny(new WaitHandle[] { show, quit });
                        app.Dispatcher.BeginInvoke(new Action(() => { if (main == null) return; if (which == 0) main.Open(); else main.Leave(); }));
                        if (which == 1) return;
                    }
                }) { IsBackground = true };
                ears.Start();
                int code = app.Run();
                one.ReleaseMutex();
                // Everything is saved and put back. Reading the list of apps can keep Windows from ending the process for a while, and then an update can't replace it.
                Native.TerminateProcess(Native.GetCurrentProcess(), (uint)code);
                return code;
            }
        }
    }
}
