// What the engine can see and do. The real one is Pc.cs, the tests use a pretend one.
using System;
using System.Collections.Generic;
using System.IO;

namespace Whenever
{
    /// <summary>Something went wrong in a way worth telling, in plain words.</summary>
    public class Problem : Exception
    {
        public Problem(string message) : base(message) { }
    }

    /// <summary>What a run is about: the file that landed, or the headphones that connected.</summary>
    public class About
    {
        public Rule Rule;
        public string File = "", Device = "";
        /// <summary>Called while waiting. True when the rule ended or was switched off.</summary>
        public Func<bool> Stopped = () => false;
    }

    public abstract class World
    {
        public abstract DateTime Now { get; }
        public abstract bool Locked { get; }

        /// <summary>Looks at everything once, before the rules are checked. The rules say what's worth looking at.</summary>
        public abstract void Look(ICollection<Rule> rules);

        /// <summary>Is it so right now: an app is open, headphones are connected, the battery is low.</summary>
        public abstract bool IsTrue(Part part);

        // Things that can be put back have a key, like "mute:Discord", and a value.
        // Read gives null when there's nothing to read, like the volume of an app that hasn't made a sound yet.
        public abstract string KeyOf(Part action, About about);
        public abstract string ValueOf(Part action);
        public abstract string Read(string key);
        public abstract bool Write(string key, string value, About about);
        /// <summary>True when there's something new behind the key that hasn't got the value yet, like an app that just started playing sound.</summary>
        public abstract bool Fresh(string key);

        /// <summary>Everything that just happens once. Gives back a few words when there's something to say about it.</summary>
        public abstract string Run(Part action, About about);
    }

    public static class Log
    {
        static readonly object locked = new object();

        public static void Write(string line)
        {
            try
            {
                lock (locked)
                {
                    string file = Path.Combine(Store.Folder, "whenever.log");
                    if (File.Exists(file) && new FileInfo(file).Length > 500000) File.Delete(file);
                    File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
