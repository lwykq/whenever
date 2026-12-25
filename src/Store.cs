// Rules, settings and history, as normal files in %APPDATA%\Whenever.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Whenever
{
    public class Entry
    {
        public DateTime Time;
        public string Sentence = "", Words = "";
        public bool Ok = true;
    }

    public class Store
    {
        static string folder;

        public static string Folder
        {
            get
            {
                if (folder != null) return folder;
                string other = Environment.GetEnvironmentVariable("WHENEVER_DATA");
                folder = string.IsNullOrEmpty(other) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Whenever") : Path.GetFullPath(other);
                Directory.CreateDirectory(folder);
                return folder;
            }
        }

        public List<Rule> Rules = new List<Rule>();
        public List<Entry> History = new List<Entry>();
        public Dictionary<string, object> Settings = new Dictionary<string, object>();
        /// <summary>Rules from a newer version that this one can't read. They stay in the file.</summary>
        readonly List<object> strange = new List<object>();

        public void Load()
        {
            Settings = Open("settings.json") as Dictionary<string, object> ?? new Dictionary<string, object>();
            foreach (var item in Open("rules.json") as object[] ?? new object[0])
            {
                Rule rule = null;
                try { rule = Rule.FromJson(item); } catch (Exception e) { Log.Write("A rule can't be read: " + e.Message); }
                if (rule == null) strange.Add(item);
                else if (!Rules.Any(r => r.Id == rule.Id)) Rules.Add(rule);
            }
            foreach (var item in (Open("history.json") as object[] ?? new object[0]).OfType<Dictionary<string, object>>())
            {
                DateTime time;
                object at, sentence, words, ok;
                if (!item.TryGetValue("time", out at) || !DateTime.TryParse(at as string, out time)) continue;
                item.TryGetValue("sentence", out sentence);
                item.TryGetValue("words", out words);
                item.TryGetValue("ok", out ok);
                History.Add(new Entry { Time = time, Sentence = sentence as string ?? "", Words = words as string ?? "", Ok = !Equals(ok, false) });
            }
        }

        public void SaveRules() { Save("rules.json", Rules.Select(r => (object)r.ToJson()).Concat(strange).ToList()); }
        public void SaveSettings() { Save("settings.json", Settings); }

        public void SaveHistory()
        {
            if (History.Count > 200) History.RemoveRange(0, History.Count - 200);
            Save("history.json", History.Select(h => new Dictionary<string, object> { { "time", h.Time.ToString("s") }, { "sentence", h.Sentence }, { "words", h.Words }, { "ok", h.Ok } }).ToList());
        }

        public string Get(string name) { object value; return Settings.TryGetValue(name, out value) ? value as string ?? "" : ""; }
        public void Set(string name, string value) { Settings[name] = value; SaveSettings(); }

        // -- files --

        static readonly object locked = new object();

        /// <summary>Writes a new file first and swaps it in, so a power cut can't leave half a file.</summary>
        public static void Save(string name, object value)
        {
            try
            {
                lock (locked)
                {
                    string file = Path.Combine(Folder, name), next = file + ".new";
                    File.WriteAllText(next, Json.Write(value), new UTF8Encoding(false));
                    if (File.Exists(file)) File.Replace(next, file, file + ".old", true);
                    else File.Move(next, file);
                }
            }
            catch (Exception e) { Log.Write("Couldn't save " + name + ": " + e.Message); }
        }

        /// <summary>Reads a file. When it's broken, it's put aside and the one from before is used.</summary>
        public static object Open(string name)
        {
            string file = Path.Combine(Folder, name);
            foreach (string path in new[] { file, file + ".old" })
            {
                if (!File.Exists(path)) continue;
                try { return Json.Read(File.ReadAllText(path)); }
                catch (Exception e)
                {
                    Log.Write(Path.GetFileName(path) + " is broken: " + e.Message);
                    try { File.Copy(path, Path.Combine(Folder, "broken " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") + " " + name), true); } catch { }
                }
            }
            return null;
        }

        // -- the key --

        /// <summary>The key is locked with the Windows account, so nobody else can read it from the file.</summary>
        public string Key
        {
            get
            {
                try { string saved = Get("key"); return saved == "" ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(saved), null, DataProtectionScope.CurrentUser)); }
                catch { return ""; }
            }
            set { Set("key", value == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser))); }
        }
    }
}
