using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using Whenever;

namespace Tests
{
    static class FileTests
    {
        static string root;
        static readonly byte[] internet = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");

        static string New(string name) { string folder = Path.Combine(root, name); Directory.CreateDirectory(folder); return folder; }

        static string Zip(string path, params string[] names)
        {
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
                foreach (string name in names) { var entry = archive.CreateEntry(name); if (!name.EndsWith("/")) using (var writer = new StreamWriter(entry.Open())) writer.Write("this is " + name); }
            return path;
        }

        static string Try(Func<string> work) { try { return work(); } catch (Problem e) { return "Problem: " + e.Message; } }
        static string List(string folder) { return string.Join(", ", Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories).Select(f => f.Substring(folder.Length + 1)).OrderBy(f => f, StringComparer.Ordinal)); }

        public static void All()
        {
            root = Path.Combine(Store.Folder, "files " + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(root);

            // unpacking
            string a = New("one"), zip = Zip(Path.Combine(a, "photos.zip"), "a.txt", "sub/b.txt", "empty/");
            Files.WriteMark(zip, internet);
            Console.WriteLine("    " + Try(() => Files.Unpack(zip)));
            Run.Same(List(a), "photos, photos.zip, photos\\a.txt, photos\\empty, photos\\sub, photos\\sub\\b.txt", "unpacked into its own folder");
            Run.Same(File.ReadAllText(Path.Combine(a, "photos\\sub\\b.txt")), "this is sub/b.txt", "the content is right");
            Run.True(Files.ReadMark(Path.Combine(a, "photos\\a.txt")) != null, "the files are still marked as downloaded");
            Files.Unpack(zip); Run.True(Directory.Exists(Path.Combine(a, "photos (2)")), "again: next to the first, nothing overwritten");
            Run.True((File.GetAttributes(Path.Combine(a, "photos")) & FileAttributes.Hidden) == 0, "the folder isn't hidden");

            a = New("two"); zip = Zip(Path.Combine(a, "mod.zip"), "mod/a.txt", "mod/b.txt"); Files.Unpack(zip); Run.Same(List(a), "mod, mod.zip, mod\\a.txt, mod\\b.txt", "a zip with one folder in it doesn't become a folder in a folder");
            a = New("three"); zip = Zip(Path.Combine(a, "one.zip"), "only.txt"); Files.Unpack(zip); Run.True(List(a).Contains("only.txt"), "a zip with one file: " + List(a));
            foreach (string evil in new[] { "../evil.txt", "..\\..\\evil.txt", "C:\\evil.txt", "/evil.txt", "a/../../evil.txt", "\\\\server\\x" })
            {
                a = New("evil" + evil.GetHashCode()); zip = Zip(Path.Combine(a, "evil.zip"), "good.txt", evil);
                string said = Try(() => Files.Unpack(zip));
                bool outside = File.Exists(Path.Combine(root, "evil.txt")) || File.Exists("C:\\evil.txt") || File.Exists(Path.Combine(Path.GetDirectoryName(root), "evil.txt"));
                Run.True(!outside && (said.StartsWith("Problem") ? List(a) == "evil.zip" : true), "a zip that wants out (" + evil + "): " + said + " / " + List(a));
            }
            a = New("broken"); zip = Path.Combine(a, "broken.zip"); File.WriteAllText(zip, "this is no zip"); Run.True(Try(() => Files.Unpack(zip)).StartsWith("Problem"), "broken zip"); Run.Same(List(a), "broken.zip", "nothing is left behind");
            a = New("cut"); zip = Zip(Path.Combine(a, "x.zip"), "a.txt", "b.txt"); var bytes = File.ReadAllBytes(zip); File.WriteAllBytes(zip, bytes.Take(bytes.Length / 2).ToArray()); Run.True(Try(() => Files.Unpack(zip)).StartsWith("Problem"), "half a zip"); Run.Same(List(a), "x.zip", "nothing is left behind");
            a = New("empty"); zip = Zip(Path.Combine(a, "x.zip")); Run.True(Try(() => Files.Unpack(zip)).Contains("empty"), "empty zip");
            a = New("password"); zip = Zip(Path.Combine(a, "x.zip"), "a.txt"); bytes = File.ReadAllBytes(zip); bytes[6] |= 1; for (int i = 0; i < bytes.Length - 10; i++) if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 1 && bytes[i + 3] == 2) bytes[i + 8] |= 1; File.WriteAllBytes(zip, bytes);
            Run.True(Try(() => Files.Unpack(zip)).Contains("password"), "zip with a password");
            Run.True(Try(() => Files.Unpack(Path.Combine(root, "gone.zip"))).Contains("isn't there"), "no zip at all");
            Run.True(Try(() => { string rar = Path.Combine(root, "x.rar"); File.WriteAllText(rar, ""); return Files.Unpack(rar); }).Contains("only unpack zip"), "a rar");
            a = New("umlauts"); zip = Zip(Path.Combine(a, "Übung 日本.zip"), "ä/ö.txt", "日本.txt"); Files.Unpack(zip); Run.True(File.Exists(Path.Combine(a, "Übung 日本\\日本.txt")), "special letters");

            // moving
            a = New("from"); string to = Path.Combine(root, "to", "deeper"); File.WriteAllText(Path.Combine(a, "x.txt"), "1"); Files.WriteMark(Path.Combine(a, "x.txt"), internet);
            Files.Move(Path.Combine(a, "x.txt"), to); File.WriteAllText(Path.Combine(a, "x.txt"), "2"); Files.Move(Path.Combine(a, "x.txt"), to);
            Run.Same(List(to), "x (2).txt, x.txt", "moved twice, nothing overwritten"); Run.Same(File.ReadAllText(Path.Combine(to, "x.txt")), "1", "the first is still the first");
            Run.True(Files.ReadMark(Path.Combine(to, "x.txt")) != null, "still marked as downloaded");
            Run.True(Try(() => Files.Move(Path.Combine(a, "gone.txt"), to)).StartsWith("Problem"), "file is gone");
            Run.True(Try(() => Files.Move(Path.Combine(to, "x.txt"), "Q:\\nowhere")).StartsWith("Problem"), "folder can't be made");
            Run.True(Files.IsProgram("a.EXE") && Files.IsProgram("b.lnk") && Files.IsProgram("c.pdf.js") && !Files.IsProgram("d.pdf"), "programs are recognised");

            // the Recycle Bin (really used, with one tiny file)
            string bin = Path.Combine(root, "whenever test, can be deleted.txt"); File.WriteAllText(bin, "test"); Run.True(!Try(() => Files.Recycle(bin)).StartsWith("Problem") && !File.Exists(bin), "Recycle Bin");

            // watching
            var landed = new List<string>();
            string down = New("down");
            File.WriteAllText(Path.Combine(down, "old.txt"), "old");
            using (var watcher = new Watcher(f => landed.Add(Path.GetFileName(f))))
            {
                Action<int> wait = seconds => { for (int i = 0; i < seconds * 4; i++) { Thread.Sleep(250); watcher.Check(); } };
                Func<string> got = () => { string names = string.Join(",", landed); landed.Clear(); return names; };
                watcher.Watch(new[] { down }); wait(1); Run.Same(got(), "", "files that are already there don't count");
                File.WriteAllText(Path.Combine(down, "a.txt"), "x"); wait(1); Run.Same(got(), "a.txt", "a new file"); wait(1); Run.Same(got(), "", "only once");
                using (var slow = new FileStream(Path.Combine(down, "slow.bin"), FileMode.Create, FileAccess.Write, FileShare.Read)) { for (int i = 0; i < 4; i++) { slow.WriteByte(1); slow.Flush(); wait(1); } Run.Same(got(), "", "not while it's still being written"); }
                wait(1); Run.Same(got(), "slow.bin", "when it's finished");
                File.WriteAllText(Path.Combine(down, "Unconfirmed 1.crdownload"), "x"); wait(1); Run.Same(got(), "", "Chrome isn't done yet"); File.Move(Path.Combine(down, "Unconfirmed 1.crdownload"), Path.Combine(down, "game.zip")); wait(1); Run.Same(got(), "game.zip", "Chrome is done");
                File.WriteAllText(Path.Combine(down, "f.zip"), ""); File.WriteAllText(Path.Combine(down, "f.zip.part"), "x"); wait(3); Run.Same(got(), "", "Firefox isn't done yet"); File.Delete(Path.Combine(down, "f.zip")); File.Move(Path.Combine(down, "f.zip.part"), Path.Combine(down, "f.zip")); wait(1); Run.Same(got(), "f.zip", "Firefox is done");
                File.WriteAllText(Path.Combine(down, "old.txt"), "changed"); wait(1); Run.Same(got(), "", "saving an old file isn't new");
                File.WriteAllText(Path.Combine(down, "old.tmp"), "swap"); File.Delete(Path.Combine(down, "old.txt")); File.Move(Path.Combine(down, "old.tmp"), Path.Combine(down, "old.txt")); wait(1); Run.Same(got(), "", "saving by swapping isn't new");
                File.Move(Path.Combine(down, "old.txt"), Path.Combine(down, "renamed.txt")); wait(1); Run.Same(got(), "", "a new name isn't a new file");
                Files.Unpack(Zip(Path.Combine(down, "z.zip"), "in.txt", "in2.txt")); wait(1); Run.Same(got(), "z.zip", "unpacking doesn't set off more");
                for (int i = 0; i < 200; i++) File.WriteAllText(Path.Combine(down, "many" + i), "x"); wait(1); Run.Same(landed.Count, 200, "200 at once"); landed.Clear();
                watcher.Watch(new string[0]); File.WriteAllText(Path.Combine(down, "late.txt"), "x"); wait(1); Run.Same(got(), "", "nobody is watching any more");
            }
        }
    }
}
