// Which apps are on this PC, which are open, and which process belongs to "Minecraft".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace Whenever
{
    public class Running
    {
        public uint Id, Parent;
        string file = "", path, name, plain;
        public string File { get { return file; } set { file = value ?? ""; name = plain = null; } }
        /// <summary>The file without .exe, small.</summary>
        public string Name { get { return name ?? (name = (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - 4) : file).ToLowerInvariant()); } }
        public string PlainName { get { return plain ?? (plain = Apps.Plain(Name)); } }
        public string Path { get { return path ?? (path = Native.PathOf(Id)); } set { path = value; } }
    }

    public class Opened
    {
        public IntPtr Window;
        public uint Process;
        public string Title = "";
    }

    /// <summary>All processes and the windows people can see, at one moment.</summary>
    public class Moment
    {
        public Dictionary<uint, Running> Processes = new Dictionary<uint, Running>();
        public List<Opened> Windows = new List<Opened>();
    }

    public static class Apps
    {
        class Installed { public string Name, Id, File; }

        static List<Installed> installed = new List<Installed>();
        static DateTime looked = DateTime.MinValue;
        static int looking;
        static readonly Dictionary<IntPtr, uint> storeWindows = new Dictionary<IntPtr, uint>();
        static readonly Dictionary<string, string[]> described = new Dictionary<string, string[]>();
        static readonly HashSet<uint> games = new HashSet<uint>();
        static readonly object locked = new object();

        // Apps whose file has another name than the app. "java:" means a Java window with that title.
        static readonly Dictionary<string, string[]> known = new Dictionary<string, string[]>
        {
            { "minecraft", new[] { "minecraft.windows", "java:minecraft" } }, { "minecraftlauncher", new[] { "minecraftlauncher" } },
            { "chrome", new[] { "chrome" } }, { "googlechrome", new[] { "chrome" } }, { "edge", new[] { "msedge" } }, { "microsoftedge", new[] { "msedge" } },
            { "word", new[] { "winword" } }, { "powerpoint", new[] { "powerpnt" } }, { "outlook", new[] { "outlook", "olk" } }, { "outlookclassic", new[] { "outlook" } }, { "teams", new[] { "ms-teams", "teams" } }, { "microsoftteams", new[] { "ms-teams", "teams" } },
            { "vscode", new[] { "code" } }, { "visualstudiocode", new[] { "code" } }, { "visualstudio", new[] { "devenv" } }, { "obs", new[] { "obs64", "obs32" } }, { "obsstudio", new[] { "obs64", "obs32" } },
            { "roblox", new[] { "robloxplayerbeta" } }, { "robloxplayer", new[] { "robloxplayerbeta" } }, { "robloxstudio", new[] { "robloxstudiobeta" } },
            { "epicgames", new[] { "epicgameslauncher" } }, { "epicgameslauncher", new[] { "epicgameslauncher" } }, { "gta", new[] { "gta5", "gta5_enhanced", "gta6" } }, { "gta5", new[] { "gta5", "gta5_enhanced" } }, { "gtav", new[] { "gta5", "gta5_enhanced" } }, { "grandtheftautov", new[] { "gta5", "gta5_enhanced" } },
            { "counterstrike", new[] { "cs2" } }, { "counterstrike2", new[] { "cs2" } }, { "taskmanager", new[] { "taskmgr" } }, { "calculator", new[] { "calculatorapp" } }, { "settings", new[] { "systemsettings" } },
            { "paint", new[] { "mspaint" } }, { "whatsapp", new[] { "whatsapp", "whatsapp.root" } }, { "operagx", new[] { "opera" } }, { "windowsterminal", new[] { "windowsterminal" } }, { "terminal", new[] { "windowsterminal" } },
            { "premierepro", new[] { "adobe premiere pro" } }, { "aftereffects", new[] { "afterfx" } }, { "davinciresolve", new[] { "resolve" } }, { "photos", new[] { "photos", "microsoft.photos" } }
        };

        // These fill the screen too, but they're not games.
        static readonly HashSet<string> notGames = new HashSet<string>(("chrome msedge firefox opera brave vivaldi arc zen explorer shellexperiencehost startmenuexperiencehost searchhost lockapp applicationframehost "
            + "vlc mpc-hc64 mpc-hc mpc-be64 mpv potplayermini64 wmplayer microsoft.media.player spotify powerpnt acrobat acrord32 sumatrapdf photos microsoft.photos mstsc vmconnect virtualboxvm vmware "
            + "devenv code winword excel obs64 obs32 snippingtool screenclippinghost whenever claude discord teams ms-teams zoom netflix disneyplus textinputhost windowsterminal powershell cmd nvidia_overlay").Split(' '));

        /// <summary>Only letters and numbers, small: "Visual Studio Code" and "visualstudiocode" are the same.</summary>
        public static string Plain(string name) { return Regex.Replace((name ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}+#]", ""); }

        static string FileName(string file) { return Regex.Replace(file ?? "", @"\.exe$", "", RegexOptions.IgnoreCase); }

        // -- what's installed --

        /// <summary>Reads the list of apps from the Start menu. Takes a moment, so it runs beside everything else.</summary>
        public static void LookAround(Action done = null)
        {
            if (Interlocked.Exchange(ref looking, 1) == 1) return;
            var thread = new Thread(() =>
            {
                var found = new List<Installed>();
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                    foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
                    {
                        string name = item.Name, id = item.Path, target = "";
                        try { target = item.ExtendedProperty("System.Link.TargetParsingPath") as string ?? ""; } catch { }
                        if (Regex.IsMatch(name, @"\b(uninstall|readme|license|documentation|release notes|website|manual|help)\b", RegexOptions.IgnoreCase)) continue;
                        found.Add(new Installed { Name = name, Id = id, File = target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(target) : "" });
                    }
                }
                catch (Exception e) { Log.Write("Couldn't read the list of apps: " + e.Message); }
                if (found.Count > 0) lock (locked) { installed = found; wants.Clear(); }
                looked = DateTime.Now;
                Interlocked.Exchange(ref looking, 0);
                if (done != null) done();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
        }

        static List<Installed> List()
        {
            if (DateTime.Now - looked > TimeSpan.FromMinutes(15)) LookAround();
            lock (locked) return installed;
        }

        /// <summary>Names people know: installed apps, and what's open right now.</summary>
        public static List<string> AllNames()
        {
            var all = List().Select(a => a.Name).ToList();
            var now = Now();
            foreach (var window in now.Windows)
            {
                Running process;
                if (!now.Processes.TryGetValue(window.Process, out process)) continue;
                string file = FileName(process.File), plain = Plain(file);
                if (plain == "applicationframehost" || plain == "explorer" || plain == "textinputhost" || plain == "whenever") continue;
                if (plain == "javaw" || plain == "java") { if (window.Title.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase)) all.Add("Minecraft"); continue; }
                string better = Described(process.Path).FirstOrDefault(d => d != "" && d.Length < 40);
                if (!all.Any(n => Fits(n, process, window.Title))) all.Add(better ?? Words.Capital(file));
            }
            return all.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Starts an app by its name. False when there's none like that.</summary>
        public static bool Launch(string name)
        {
            string plain = Plain(name);
            var app = List().FirstOrDefault(a => Words.Same(a.Name, name)) ?? List().FirstOrDefault(a => Plain(a.Name) == plain) ?? List().FirstOrDefault(a => a.File != "" && Plain(FileName(a.File)) == plain);
            if (app == null) return false;
            Process.Start(new ProcessStartInfo("explorer.exe", "\"shell:AppsFolder\\" + app.Id.Replace("\"", "") + "\"") { UseShellExecute = false });
            return true;
        }

        // -- what's open --

        public static Moment Now()
        {
            var now = new Moment();
            IntPtr snapshot = Native.CreateToolhelp32Snapshot(2, 0);
            if (snapshot != new IntPtr(-1))
            {
                try
                {
                    var entry = new Native.ProcessEntry { Size = (uint)Marshal.SizeOf(typeof(Native.ProcessEntry)) };
                    if (Native.ProcessFirst(snapshot, ref entry))
                        do now.Processes[entry.Id] = new Running { Id = entry.Id, Parent = entry.Parent, File = entry.File }; while (Native.ProcessNext(snapshot, ref entry));
                }
                finally { Native.CloseHandle(snapshot); }
            }
            uint own = (uint)Process.GetCurrentProcess().Id;
            Native.EnumWindows((window, extra) =>
            {
                if (!Native.IsWindowVisible(window) || Native.GetWindow(window, 4) != IntPtr.Zero) return true;
                if (((long)Native.GetWindowLong(window, -20) & 0x80) != 0) return true; // little helper windows
                int cloaked;
                if (Native.DwmGetWindowAttribute(window, 14, out cloaked, 4) == 0 && cloaked == 1) return true; // hidden by its own app. 2 is another desktop, that counts
                string title = Native.Title(window);
                if (title == "") return true;
                uint process;
                Native.GetWindowThreadProcessId(window, out process);
                if (process == own) return true;
                Running host;
                if (now.Processes.TryGetValue(process, out host) && Words.Same(host.File, "ApplicationFrameHost.exe")) process = Inside(window, process);
                now.Windows.Add(new Opened { Window = window, Process = process, Title = title });
                return true;
            }, IntPtr.Zero);
            return now;
        }

        /// <summary>Store apps like the calculator live in a window of another process. Remembers who's inside, because a minimized one doesn't say.</summary>
        static uint Inside(IntPtr window, uint host)
        {
            uint found = 0;
            Native.EnumChildWindows(window, (child, extra) =>
            {
                uint process;
                Native.GetWindowThreadProcessId(child, out process);
                if (process == host) return true;
                found = process;
                return false;
            }, IntPtr.Zero);
            lock (storeWindows)
            {
                if (storeWindows.Count > 200) storeWindows.Clear();
                if (found != 0) storeWindows[window] = found;
                else if (!storeWindows.TryGetValue(window, out found)) found = host;
            }
            return found;
        }

        /// <summary>An app is open when you can see its window, minimized counts too. Only sitting in the tray doesn't.</summary>
        public static bool IsOpen(string app, Moment now)
        {
            if (Words.Same(app, Words.AnyGame)) return AnyGame(now);
            return now.Windows.Any(w => now.Processes.ContainsKey(w.Process) && Fits(app, now.Processes[w.Process], w.Title));
        }

        /// <summary>All processes of an app. Some play their sound in a helper process, so children count too.</summary>
        public static HashSet<uint> Processes(string app, Moment now)
        {
            var titles = now.Windows.GroupBy(w => w.Process).ToDictionary(g => g.Key, g => g.First().Title);
            var found = new HashSet<uint>(now.Processes.Values.Where(p => Fits(app, p, titles.ContainsKey(p.Id) ? titles[p.Id] : "")).Select(p => p.Id));
            foreach (var process in now.Processes.Values.Where(p => Words.Same(p.File, "msedgewebview2.exe")))
            {
                uint up = process.Parent;
                Running parent;
                for (int i = 0; i < 4 && now.Processes.TryGetValue(up, out parent); i++, up = parent.Parent) if (found.Contains(up)) { found.Add(process.Id); break; }
            }
            return found;
        }

        public static IEnumerable<IntPtr> WindowsOf(string app, Moment now)
        {
            return now.Windows.Where(w => now.Processes.ContainsKey(w.Process) && Fits(app, now.Processes[w.Process], w.Title)).Select(w => w.Window).ToList();
        }

        class Wanted { public string Name; public string[] Files; public HashSet<string> Installed; }
        static readonly Dictionary<string, Wanted> wants = new Dictionary<string, Wanted>();

        static Wanted Want(string app)
        {
            lock (locked)
            {
                Wanted want;
                if (wants.TryGetValue(app, out want)) return want;
                want = new Wanted { Name = Plain(FileName(app)) };
                known.TryGetValue(want.Name, out want.Files);
                want.Installed = new HashSet<string>(installed.Where(a => a.File != "" && Plain(a.Name) == want.Name && !Regex.IsMatch(a.File, "^(update|launcher|cmd|powershell|explorer|rundll32|javaw?|python.*)\\.exe$", RegexOptions.IgnoreCase))
                    .Select(a => a.File.ToLowerInvariant()));
                if (wants.Count > 500) wants.Clear();
                return wants[app] = want;
            }
        }

        public static bool Fits(string app, Running process, string title)
        {
            var want = Want(app);
            string wanted = want.Name, file = process.Name;
            if (wanted == "") return false;
            bool java = file == "javaw" || file == "java";
            if (want.Files != null)
            {
                foreach (string name in want.Files)
                    if (name.StartsWith("java:") ? java && Plain(title).StartsWith(name.Substring(5)) && !Plain(title).Contains("launcher") : name == file) return true;
                return false;
            }
            if (java) return title != "" && Plain(title).StartsWith(wanted);
            string plain = process.PlainName;
            if (plain == wanted) return plain != "explorer" || title != "";
            if (plain.StartsWith(wanted) && plain.EndsWith("win64shipping")) return true;
            if (want.Installed.Contains(process.File.ToLowerInvariant())) return true;
            if (plain == "explorer" || plain == "applicationframehost" || plain == "svchost") return wanted == "fileexplorer" && plain == "explorer" && title != "";
            if (title == "") return false;
            if (!notGames.Contains(file) && Plain(title) == wanted) return true;
            // The description costs a look at the file, so it comes last and is remembered.
            return Described(process.Path).Any(d => Plain(d) == wanted);
        }

        static string[] Described(string path)
        {
            if (path == "") return new string[0];
            lock (described)
            {
                string[] names;
                if (described.TryGetValue(path, out names)) return names;
                try { var info = FileVersionInfo.GetVersionInfo(path); names = new[] { (info.FileDescription ?? "").Trim(), (info.ProductName ?? "").Trim() }; }
                catch { names = new string[0]; }
                return described[path] = names;
            }
        }

        // -- games --

        /// <summary>A game is an app that fills a whole screen and isn't a browser or a video player. It stays a game until it closes, even in the background.</summary>
        static bool AnyGame(Moment now)
        {
            uint process = Fullscreen(now);
            lock (games)
            {
                games.RemoveWhere(id => !now.Windows.Any(w => w.Process == id));
                if (process != 0) games.Add(process);
                return games.Count > 0;
            }
        }

        /// <summary>The app in front if it covers its whole screen, but not browsers, players and Windows itself.</summary>
        public static uint Fullscreen(Moment now)
        {
            IntPtr window = Native.GetForegroundWindow();
            uint id;
            Running process;
            Native.GetWindowThreadProcessId(window, out id);
            if (window == IntPtr.Zero || !Covers(window) || !now.Processes.TryGetValue(id, out process) || !now.Windows.Any(w => w.Window == window)) return 0;
            return notGames.Contains(FileName(process.File).ToLowerInvariant()) ? 0 : id;
        }

        /// <summary>Anything at all that covers the whole screen, a video in the browser too.</summary>
        public static bool SomethingFullscreen()
        {
            IntPtr window = Native.GetForegroundWindow();
            string name = window == IntPtr.Zero ? "" : Native.Class(window);
            return window != IntPtr.Zero && name != "Progman" && name != "WorkerW" && name != "Shell_TrayWnd" && Covers(window);
        }

        static bool Covers(IntPtr window)
        {
            Native.Rect rect;
            var info = new Native.MonitorInfo { Size = Marshal.SizeOf(typeof(Native.MonitorInfo)) };
            if (!Native.GetWindowRect(window, out rect) || !Native.GetMonitorInfo(Native.MonitorFromWindow(window, 2), ref info)) return false;
            // A maximized window covers the screen too when the taskbar hides itself, but it still has its title bar.
            if (((long)Native.GetWindowLong(window, -16) & 0x00C00000) == 0x00C00000) return false;
            return rect.Left <= info.Monitor.Left && rect.Top <= info.Monitor.Top && rect.Right >= info.Monitor.Right && rect.Bottom >= info.Monitor.Bottom;
        }
    }

    public static class Folders
    {
        static readonly Dictionary<string, string> ids = new Dictionary<string, string>
        {
            { "Downloads", "374DE290-123F-4565-9164-39C4925E467B" }, { "Desktop", "B4BFCC3A-DB2C-424C-B029-7FE99A87C641" }, { "Documents", "FDD39AD0-238F-46AF-ADB4-6C85480369C7" },
            { "Pictures", "33E28130-4E1E-4676-835A-98395C3BC3BB" }, { "Music", "4BD8D571-6D19-48D3-BE97-422220080E43" }, { "Videos", "18989B1D-99B5-455B-841C-AB7C74E4DDFC" }, { "Screenshots", "B7BEDE81-DF94-4682-A7D8-57A52620B86F" }
        };

        public static IEnumerable<string> Names { get { return ids.Keys; } }

        /// <summary>"my downloads folder" and "download" are both "Downloads".</summary>
        public static string Known(string name)
        {
            string plain = Regex.Replace((name ?? "").Trim().ToLowerInvariant(), "^(the |my )+| folder$", "");
            return ids.Keys.FirstOrDefault(k => k.ToLowerInvariant() == plain || k.ToLowerInvariant().TrimEnd('s') == plain);
        }

        /// <summary>Where a folder really is. People move them, so Windows gets asked.</summary>
        public static string Find(string name)
        {
            string known = Known(name);
            if (known == null) return name;
            IntPtr path;
            if (Native.SHGetKnownFolderPath(new Guid(ids[known]), 0, IntPtr.Zero, out path) != 0) return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), known);
            try { return Marshal.PtrToStringUni(path); }
            finally { Marshal.FreeCoTaskMem(path); }
        }
    }
}
