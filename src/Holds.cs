// Remembers how things were, so they can be put back. Works when two rules want the same thing, when somebody changes it
// by hand in between, and when Whenever or the PC crashed in the middle.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Whenever
{
    public class Holds
    {
        class Hold
        {
            public string Before;
            public List<KeyValuePair<string, string>> Owners = new List<KeyValuePair<string, string>>();
            public string Value { get { return Owners[Owners.Count - 1].Value; } }
        }

        /// <summary>A change that has to wait, because the app isn't there right now.</summary>
        class Owed
        {
            public string Value, OnlyIf;
            public DateTime Until;
        }

        readonly World world;
        readonly Action<object> save;
        readonly Dictionary<string, Hold> holds = new Dictionary<string, Hold>();
        readonly Dictionary<string, Owed> owed = new Dictionary<string, Owed>();
        readonly object locked = new object();

        public Holds(World world, Action<object> save) { this.world = world; this.save = save ?? (o => { }); }

        // Only these outlive a crash. A black screen or a paused song goes away by itself.
        static bool Lasting(string key) { return key.StartsWith("mute:") || key.StartsWith("level:") || key.StartsWith("volume:") || key.StartsWith("silence:") || key == "theme"; }
        static bool AboutApp(string key) { return key.StartsWith("mute:") || key.StartsWith("level:"); }

        /// <summary>Changes something until the owner lets go of it.</summary>
        public string Take(string owner, string key, string value, About about)
        {
            lock (locked)
            {
                Hold hold;
                if (!holds.TryGetValue(key, out hold))
                {
                    hold = new Hold { Before = world.Read(key) };
                    Owed waiting;
                    // It was still waiting to be put back, so what it says now isn't how it really was.
                    if (owed.TryGetValue(key, out waiting) && waiting.OnlyIf != null && (hold.Before == null || hold.Before == waiting.OnlyIf)) hold.Before = waiting.Value;
                    owed.Remove(key);
                    holds[key] = hold;
                }
                hold.Owners.RemoveAll(o => o.Key == owner);
                hold.Owners.Add(new KeyValuePair<string, string>(owner, value));
                Save();
                return world.Write(key, value, about) ? "" : Later(key);
            }
        }

        /// <summary>Changes something for good.</summary>
        public string Set(string key, string value, About about)
        {
            lock (locked)
            {
                Hold hold;
                if (holds.TryGetValue(key, out hold)) hold.Before = value; // somebody holds it, so this is what it goes back to
                owed.Remove(key);
                if (hold != null && hold.Value != value) return "It's kept the way it is until another rule ends.";
                if (world.Write(key, value, about)) return "";
                if (!AboutApp(key)) return "";
                owed[key] = new Owed { Value = value, Until = world.Now.AddHours(12) };
                return Later(key);
            }
        }

        static string Later(string key) { return AboutApp(key) ? key.Substring(key.IndexOf(':') + 1) + " makes no sound right now. It happens as soon as it does." : ""; }

        /// <summary>Puts back everything this owner changed, unless another rule still wants it or somebody changed it by hand.</summary>
        public void Drop(string owner)
        {
            lock (locked)
            {
                foreach (string key in holds.Keys.ToList())
                {
                    var hold = holds[key];
                    int mine = hold.Owners.FindIndex(o => o.Key == owner);
                    if (mine < 0) continue;
                    string value = hold.Value;
                    hold.Owners.RemoveAt(mine);
                    try
                    {
                        string now = world.Read(key);
                        if (hold.Owners.Count > 0) { if (now == value && hold.Value != value) world.Write(key, hold.Value, null); continue; }
                        holds.Remove(key);
                        if (hold.Before == null || hold.Before == value) continue;
                        if (now == null) { if (Lasting(key)) owed[key] = new Owed { Value = hold.Before, OnlyIf = value, Until = world.Now.AddDays(60) }; }
                        else if (now == value) world.Write(key, hold.Before, null);
                    }
                    catch (Exception e) { Log.Write("Couldn't put " + key + " back: " + e.Message); }
                }
                Save();
            }
        }

        public void DropAll()
        {
            List<string> owners;
            lock (locked) owners = holds.Values.SelectMany(h => h.Owners).Select(o => o.Key).Distinct().ToList();
            foreach (string owner in owners) Drop(owner);
        }

        /// <summary>An app that starts playing sound later gets the same treatment. Runs every few seconds.</summary>
        public void Check()
        {
            if (!System.Threading.Monitor.TryEnter(locked)) return; // busy, the next round is soon
            try
            {
                bool changed = false;
                foreach (string key in owed.Keys.ToList())
                {
                    string now = world.Read(key);
                    var debt = owed[key];
                    if (now == null && world.Now < debt.Until) continue;
                    if (now != null && (debt.OnlyIf == null || now == debt.OnlyIf)) world.Write(key, debt.Value, null);
                    owed.Remove(key);
                    changed = true;
                }
                foreach (var pair in holds.Where(h => AboutApp(h.Key)).ToList())
                {
                    if (!world.Fresh(pair.Key)) continue;
                    if (pair.Value.Before == null) pair.Value.Before = world.Read(pair.Key);
                    world.Write(pair.Key, pair.Value.Value, null);
                    changed = true;
                }
                if (changed) Save();
            }
            finally { System.Threading.Monitor.Exit(locked); }
        }

        public bool Any { get { lock (locked) return holds.Count > 0 || owed.Count > 0; } }

        void Save()
        {
            var list = holds.Where(h => Lasting(h.Key) && h.Value.Before != null && h.Value.Owners.Count > 0).Select(h => Entry(h.Key, h.Value.Before, h.Value.Value))
                .Concat(owed.Where(o => o.Value.OnlyIf != null && !holds.ContainsKey(o.Key)).Select(o => Entry(o.Key, o.Value.Value, o.Value.OnlyIf))).ToList();
            save(list);
        }

        static Dictionary<string, object> Entry(string key, string before, string value) { return new Dictionary<string, object> { { "key", key }, { "before", before }, { "value", value } }; }

        /// <summary>After a crash: what was still changed back then gets put back as soon as it can.</summary>
        public void Recover(object saved)
        {
            var list = saved as object[];
            if (list == null) return;
            lock (locked)
            {
                foreach (var entry in list.OfType<Dictionary<string, object>>())
                {
                    object key, before, value;
                    if (!entry.TryGetValue("key", out key) || !entry.TryGetValue("before", out before) || !entry.TryGetValue("value", out value) || !(key is string) || before == null || value == null || !Lasting((string)key)) continue;
                    owed[(string)key] = new Owed { Value = before.ToString(), OnlyIf = value.ToString(), Until = world.Now.AddDays(60) };
                }
            }
            Check();
        }
    }
}
