// What happens with files that land in a folder: waiting until they're complete, unpacking, moving, recycling.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Whenever
{
    /// <summary>Watches folders and says when a new file is there and complete.</summary>
    public class Watcher : IDisposable
    {
        class Waiting { public DateTime Since; public long Size = -1; public int Steady; }

        readonly Action<string> landed;
        readonly Dictionary<string, FileSystemWatcher> watchers = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Waiting> waiting = new Dictionary<string, Waiting>(StringComparer.OrdinalIgnoreCase);

        public Watcher(Action<string> landed) { this.landed = landed; }

        // What browsers and tools call a file while they're still writing it.
        static readonly Regex unfinished = new Regex(@"(\.(crdownload|part|partial|tmp|temp|download|opdownload|aria2|!ut|bc!|filepart)|^~\$.*|^\.whenever-.*|^desktop\.ini|^thumbs\.db)$", RegexOptions.IgnoreCase);

        // Files that were here before aren't new. Many programs save by writing a new file and swapping the names,
        // so a name that was only gone for a moment doesn't count as new either.
        readonly HashSet<string> here = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, DateTime> gone = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public void Watch(IEnumerable<string> folders)
        {
            lock (waiting) WatchAll(new HashSet<string>(folders, StringComparer.OrdinalIgnoreCase));
        }

        void WatchAll(HashSet<string> wanted)
        {
            foreach (string old in watchers.Keys.Where(k => !wanted.Contains(k)).ToList())
            {
                watchers[old].Dispose();
                watchers.Remove(old);
                here.RemoveWhere(f => string.Equals(Path.GetDirectoryName(f), old.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            }
            foreach (string folder in wanted)
            {
                if (watchers.ContainsKey(folder) || !Directory.Exists(folder)) continue;
                try
                {
                    foreach (string file in Directory.EnumerateFiles(folder)) here.Add(file);
                    var watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName, InternalBufferSize = 65536 };
                    watcher.Created += (s, e) => Add(e.FullPath);
                    watcher.Renamed += (s, e) =>
                    {
                        // A file that was already here and only got another name isn't new.
                        bool old;
                        lock (waiting) { old = here.Contains(e.OldFullPath) && !waiting.Remove(e.OldFullPath); if (old) here.Add(e.FullPath); gone[e.OldFullPath] = DateTime.UtcNow; }
                        if (!old) Add(e.FullPath);
                    };
                    watcher.Deleted += (s, e) => { lock (waiting) gone[e.FullPath] = DateTime.UtcNow; };
                    string name = folder;
                    watcher.Error += (s, e) => { lock (waiting) watchers.Remove(name); watcher.Dispose(); Log.Write("Lost sight of " + name); };
                    watcher.EnableRaisingEvents = true;
                    watchers[folder] = watcher;
                }
                catch (Exception e) { Log.Write("Can't watch " + folder + ": " + e.Message); }
            }
        }

        void Add(string path)
        {
            if (unfinished.IsMatch(Path.GetFileName(path))) return;
            lock (waiting)
            {
                DateTime left;
                if (here.Contains(path) && (!gone.TryGetValue(path, out left) || DateTime.UtcNow - left < TimeSpan.FromSeconds(2))) return;
                here.Add(path);
                gone.Remove(path);
                if (!waiting.ContainsKey(path)) waiting[path] = new Waiting { Since = DateTime.UtcNow };
            }
        }

        /// <summary>Once a second: is one of the new files complete now?</summary>
        public void Check()
        {
            var ready = new List<string>();
            lock (waiting)
            {
                foreach (string old in gone.Where(g => DateTime.UtcNow - g.Value > TimeSpan.FromSeconds(5)).Select(g => g.Key).ToList()) { gone.Remove(old); if (!File.Exists(old)) here.Remove(old); }
                foreach (string path in waiting.Keys.ToList())
                {
                    var file = waiting[path];
                    if (!File.Exists(path) || DateTime.UtcNow - file.Since > TimeSpan.FromHours(6)) { waiting.Remove(path); continue; }
                    if (File.Exists(path + ".part") || File.Exists(path + ".crdownload")) continue;
                    long size = Complete(path);
                    if (size < 0 || size != file.Size) { file.Size = size; file.Steady = 0; continue; }
                    // An empty file is often one that's about to be filled.
                    if (++file.Steady < (size == 0 ? 10 : 1)) continue;
                    waiting.Remove(path);
                    ready.Add(path);
                }
            }
            foreach (string path in ready) landed(path);
        }

        /// <summary>The size, or -1 while somebody is still writing it.</summary>
        static long Complete(string path)
        {
            try { using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return file.Length; }
            catch { return -1; }
        }

        public void Dispose() { foreach (var watcher in watchers.Values) watcher.Dispose(); watchers.Clear(); }
    }

    public static class Files
    {
        // Opening one of these runs a program. A file that just came from the internet should never do that by itself.
        static readonly Regex programs = new Regex(@"\.(exe|com|scr|pif|bat|cmd|ps1|psm1|vbs|vbe|js|jse|wsf|wsh|hta|msi|msix|msixbundle|appx|appxbundle|appinstaller|msp|mst|lnk|url|reg|inf|cpl|jar|jnlp|chm|hlp|scf|library-ms|searchconnector-ms|settingcontent-ms|application|gadget|iso|img|vhd|vhdx|dll|sys|docm|xlsm|pptm|one|py|pyw|rdp|theme|themepack|deskthemepack|diagcab)$", RegexOptions.IgnoreCase);

        public static bool IsProgram(string path) { return programs.IsMatch(path); }

        public static bool Fits(string path, string type)
        {
            if (type == "") return true;
            string end = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            string[] ends;
            return Words.Types.TryGetValue(type, out ends) ? ends.Contains(end) : end == type;
        }

        /// <summary>A name that's still free: "photos", "photos (2)", "photos (3)"...</summary>
        public static string Free(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string folder = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), end = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                string next = Path.Combine(folder, name + " (" + i + ")" + end);
                if (!File.Exists(next) && !Directory.Exists(next)) return next;
            }
        }

        public static string Move(string file, string folder)
        {
            if (!File.Exists(file)) throw new Problem(Path.GetFileName(file) + " isn't there any more.");
            if (string.Equals(Path.GetFullPath(folder).TrimEnd('\\'), Path.GetDirectoryName(file).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "It's already in that folder.";
            try { Directory.CreateDirectory(folder); }
            catch { throw new Problem("I can't get to the folder " + folder + "."); }
            string to = Free(Path.Combine(folder, Path.GetFileName(file)));
            File.Move(file, to);
            return "Moved " + Path.GetFileName(file) + " to " + Path.GetFileName(folder.TrimEnd('\\')) + ".";
        }

        // -- unpacking --

        /// <summary>Unpacks a zip next to itself. Nothing is left behind when it doesn't work, and nothing gets overwritten.</summary>
        public static string Unpack(string zip)
        {
            string name = Path.GetFileName(zip);
            if (!File.Exists(zip)) throw new Problem(name + " isn't there any more.");
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new Problem("I can only unpack zip files, not " + name + ".");
            if (Locked(zip)) throw new Problem(name + " has a password, so I can't unpack it.");
            string folder = Path.GetDirectoryName(zip), work = Path.Combine(folder, ".whenever-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            byte[] mark = ReadMark(zip);
            try
            {
                using (var archive = ZipFile.OpenRead(zip))
                {
                    if (archive.Entries.Count == 0) throw new Problem(name + " is empty.");
                    long needed = archive.Entries.Sum(e => e.Length);
                    if (needed > new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace - 500L * 1024 * 1024) throw new Problem("There isn't enough space to unpack " + name + ".");
                    Directory.CreateDirectory(work);
                    File.SetAttributes(work, FileAttributes.Directory | FileAttributes.Hidden);
                    string root = Path.GetFullPath(work) + "\\";
                    foreach (var entry in archive.Entries)
                    {
                        string to = Path.GetFullPath(Path.Combine(work, entry.FullName.Replace('/', '\\')));
                        if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Problem(name + " tries to put files somewhere else. I didn't unpack it.");
                        if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\")) { Directory.CreateDirectory(to); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        entry.ExtractToFile(to, false);
                        if (new FileInfo(to).Length != entry.Length) throw new Problem(name + " is damaged.");
                        // Windows marks files from the internet, so it can warn before they run. That mark has to stay on what comes out.
                        if (mark != null) WriteMark(to, mark);
                    }
                }
                // One folder inside is the folder. Otherwise it gets one with the name of the zip.
                string[] files = Directory.GetFiles(work), folders = Directory.GetDirectories(work);
                bool one = files.Length == 0 && folders.Length == 1;
                string result = Free(Path.Combine(folder, one ? Path.GetFileName(folders[0]) : Path.GetFileNameWithoutExtension(zip)));
                Directory.Move(one ? folders[0] : work, result);
                if (!one) File.SetAttributes(result, FileAttributes.Directory);
                return "Unpacked " + name + ".";
            }
            catch (InvalidDataException) { throw new Problem(name + " is damaged or not a real zip, so I can't unpack it."); }
            catch (PathTooLongException) { throw new Problem("The names in " + name + " are too long for Windows."); }
            catch (ArgumentException) { throw new Problem("There are names in " + name + " that Windows doesn't allow."); }
            finally { try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception e) { Log.Write("Couldn't clean up " + work + ": " + e.Message); } }
        }

        /// <summary>Does the zip have a password? .NET doesn't notice and would write nonsense, so this looks at the list inside the zip.</summary>
        static bool Locked(string zip)
        {
            using (var file = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int length = (int)Math.Min(file.Length, 66000);
                var end = new byte[length];
                file.Seek(-length, SeekOrigin.End);
                Fill(file, end);
                int at = length - 22;
                while (at >= 0 && !(end[at] == 0x50 && end[at + 1] == 0x4B && end[at + 2] == 5 && end[at + 3] == 6)) at--;
                if (at < 0) return false; // not a zip, unpacking says so
                long list = BitConverter.ToUInt32(end, at + 16);
                int count = BitConverter.ToUInt16(end, at + 10);
                if (list >= file.Length) return false;
                file.Seek(list, SeekOrigin.Begin);
                var head = new byte[46];
                for (int i = 0; i < count && Fill(file, head) && BitConverter.ToUInt32(head, 0) == 0x02014B50; i++)
                {
                    if ((head[8] & 1) != 0) return true;
                    file.Seek(BitConverter.ToUInt16(head, 28) + BitConverter.ToUInt16(head, 30) + BitConverter.ToUInt16(head, 32), SeekOrigin.Current);
                }
                return false;
            }
        }

        static bool Fill(Stream stream, byte[] into)
        {
            for (int at = 0, got; at < into.Length; at += got) if ((got = stream.Read(into, at, into.Length - at)) == 0) return false;
            return true;
        }

        // -- the "from the internet" mark --

        public static byte[] ReadMark(string path)
        {
            IntPtr handle = Native.CreateFile(path + ":Zone.Identifier", 0x80000000, 1, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (handle == new IntPtr(-1)) return null;
            using (var file = new FileStream(new SafeFileHandle(handle, true), FileAccess.Read))
            using (var copy = new MemoryStream()) { file.CopyTo(copy); return copy.Length > 0 && copy.Length < 20000 ? copy.ToArray() : null; }
        }

        public static void WriteMark(string path, byte[] mark)
        {
            IntPtr handle = Native.CreateFile(path + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero);
            if (handle == new IntPtr(-1)) return; // a USB drive can't store it
            using (var file = new FileStream(new SafeFileHandle(handle, true), FileAccess.Write)) file.Write(mark, 0, mark.Length);
        }

        // -- the Recycle Bin --

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Operation
        {
            public IntPtr Window; public uint What;
            [MarshalAs(UnmanagedType.LPWStr)] public string From;
            [MarshalAs(UnmanagedType.LPWStr)] public string To;
            public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool Stopped;
            public IntPtr Names;
            [MarshalAs(UnmanagedType.LPWStr)] public string Title;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int SHFileOperation(ref Operation operation);

        /// <summary>Into the Recycle Bin. If Windows can't do that, for example on a USB drive, it asks before it deletes for real.</summary>
        public static string Recycle(string file)
        {
            if (!File.Exists(file)) throw new Problem(Path.GetFileName(file) + " isn't there any more.");
            var operation = new Operation { What = 3, From = file + "\0\0", Flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000 }; // undo, no questions, silent, no error boxes, but warn if it would be gone for good
            int failed = SHFileOperation(ref operation);
            if (failed != 0 || operation.Stopped || File.Exists(file)) throw new Problem("I couldn't put " + Path.GetFileName(file) + " in the Recycle Bin.");
            return Path.GetFileName(file) + " is in the Recycle Bin.";
        }
    }
}
