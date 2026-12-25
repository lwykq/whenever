using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Whenever;

namespace Tests
{
    /// <summary>A PC that only exists in here, with a clock that can be turned.</summary>
    class Fake : World
    {
        public DateTime Clock = new DateTime(2026, 12, 21, 12, 0, 0); // a Monday
        public bool IsLocked;
        public HashSet<string> On = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Values = new Dictionary<string, string>();
        public HashSet<string> New = new HashSet<string>();
        public List<string> Did = new List<string>();
        public Func<Part, string> Before = p => "";

        public override DateTime Now { get { return Clock; } }
        public override bool Locked { get { return IsLocked; } }
        public override void Look(ICollection<Rule> rules) { }
        public override bool IsTrue(Part part) { lock (On) return On.Contains(part.Kind == "app_opens" ? part["app"] : part.Kind == "lock" ? "locked" : part.Kind); }
        public override string KeyOf(Part action, About about) { return action.Kind == "mute_app" || action.Kind == "unmute_app" ? "mute:" + action["app"] : action.Kind == "app_volume" ? "level:" + action["app"] : action.Kind == "volume" ? "volume:0" : action.Kind; }
        public override string ValueOf(Part action) { return action.Kind == "mute_app" ? "1" : action.Kind == "unmute_app" ? "0" : action.Kind == "theme" ? action["mode"] : action["percent"] == "" ? "1" : action["percent"]; }
        public override string Read(string key) { lock (Values) { string value; return Values.TryGetValue(key, out value) ? value : null; } }
        public override bool Write(string key, string value, About about) { lock (Values) { Did.Add(key + "=" + value); if (!Values.ContainsKey(key) && key.Contains(":") && !key.StartsWith("volume")) return false; Values[key] = value; return true; } }
        public override bool Fresh(string key) { lock (Values) return New.Remove(key); }
        public override string Run(Part action, About about) { string words = Before(action); lock (Values) Did.Add(Words.Get(action.Kind).Say(action) + (about.File == "" ? "" : " <" + about.File + ">")); return words; }
    }

    class Bench
    {
        public readonly Fake World = new Fake();
        public readonly Engine Engine;
        public object Saved;
        public readonly List<string> Ran = new List<string>();
        public readonly List<Rule> Stopped = new List<Rule>();
        static readonly Reader reader = ReaderTests.Make();

        public Bench(params string[] sentences)
        {
            Engine = new Engine(World, s => Saved = Json.Read(Json.Write(s)));
            Engine.Ran += (rule, ok, words) => { lock (Ran) Ran.Add((ok ? "ok" : "no") + (words == "" ? "" : " " + words)); };
            Engine.TooMuch += rule => Stopped.Add(rule);
            Engine.Use(sentences.Select(Rule));
            Go(1);
        }

        public static Rule Rule(string sentence)
        {
            var reading = reader.Read(sentence);
            if (reading.Rule == null) throw new Exception(sentence + ": " + reading.Problem);
            return reading.Rule;
        }

        public void Go(int seconds) { for (int i = 0; i < seconds; i++) { World.Clock = World.Clock.AddSeconds(1); Engine.Tick(); } Engine.Settle(5000); }
        public void Open(string app) { lock (World.On) World.On.Add(app); Go(1); }
        public void Close(string app) { lock (World.On) World.On.Remove(app); Go(5); }
        public string Did { get { Engine.Settle(5000); lock (World.Values) { string did = string.Join("; ", World.Did); World.Did.Clear(); return did; } } }
        public string Is(string key) { Engine.Settle(5000); return World.Read(key); }
    }

    static class EngineTests
    {
        public static void All()
        {
            // opening and closing
            var b = new Bench("whenever minecraft opens, open spotify");
            b.Go(5); Run.Same(b.Did, "", "nothing happens by itself");
            b.Open("Minecraft"); Run.Same(b.Did, "open Spotify", "runs when it opens");
            b.Go(60); Run.Same(b.Did, "", "only once");
            b.World.On.Remove("Minecraft"); b.Go(1); b.World.On.Add("Minecraft"); b.Go(5); Run.Same(b.Did, "", "a flicker of a second doesn't count");
            b.Close("Minecraft"); b.Open("Minecraft"); Run.Same(b.Did, "open Spotify", "again after closing");
            b = new Bench(); b.World.On.Add("Minecraft"); b.Engine.Use(new[] { Bench.Rule("whenever minecraft opens, open spotify") }); b.Go(5); Run.Same(b.Did, "", "an app that was open before the rule doesn't count");
            b = new Bench("whenever minecraft closes, open spotify"); b.Open("Minecraft"); Run.Same(b.Did, "", "closes: not when it opens"); b.Close("Minecraft"); Run.Same(b.Did, "open Spotify", "closes");

            // while
            b = new Bench("while minecraft is open, mute discord and set the volume to 30%");
            b.World.Values["mute:Discord"] = "0"; b.World.Values["volume:0"] = "80";
            b.Open("Minecraft"); Run.Same(b.Is("mute:Discord") + b.Is("volume:0"), "130", "while: changed");
            b.Close("Minecraft"); Run.Same(b.Is("mute:Discord") + b.Is("volume:0"), "080", "while: put back");
            b.Open("Minecraft"); b.World.Values["volume:0"] = "55"; b.Close("Minecraft"); Run.Same(b.Is("volume:0"), "55", "changed by hand stays");
            b.World.Values["mute:Discord"] = "1"; b.Open("Minecraft"); b.Close("Minecraft"); Run.Same(b.Is("mute:Discord"), "1", "was muted before, stays muted");
            b = new Bench(); b.World.Values["mute:Discord"] = "0"; b.World.On.Add("Minecraft"); b.Engine.Use(new[] { Bench.Rule("while minecraft is open, mute discord") }); b.Go(2); Run.Same(b.Is("mute:Discord"), "1", "while: also when it was already open");
            b.Engine.Use(new Rule[0]); Run.Same(b.Is("mute:Discord"), "0", "deleting the rule puts it back");
            var rule = Bench.Rule("while minecraft is open, mute discord"); b.Engine.Use(new[] { rule }); b.Go(1); Run.Same(b.Is("mute:Discord"), "1", "a new rule starts right away");
            rule.On = false; b.Engine.Use(new[] { rule }); Run.Same(b.Is("mute:Discord"), "0", "switching it off puts it back");
            rule.On = true; b.Engine.Use(new[] { rule }); b.Go(1); b.Engine.Paused = true; Run.Same(b.Is("mute:Discord"), "0", "pausing puts it back"); b.Go(5); Run.Same(b.Is("mute:Discord"), "0", "paused is paused");
            b.Engine.Paused = false; b.Go(1); Run.Same(b.Is("mute:Discord"), "1", "going on"); b.Engine.Quit(); Run.Same(b.World.Read("mute:Discord"), "0", "quitting puts it back");

            // two rules, one thing
            b = new Bench("while minecraft is open, set the volume to 30%", "while blender is open, set the volume to 10%");
            b.World.Values["volume:0"] = "80";
            b.Open("Minecraft"); b.Open("Blender"); Run.Same(b.Is("volume:0"), "10", "the last one wins");
            b.Close("Blender"); Run.Same(b.Is("volume:0"), "30", "back to the other rule"); b.Close("Minecraft"); Run.Same(b.Is("volume:0"), "80", "back to the start");
            b.Open("Minecraft"); b.Open("Blender"); b.Close("Minecraft"); Run.Same(b.Is("volume:0"), "10", "the other one ends first"); b.Close("Blender"); Run.Same(b.Is("volume:0"), "80", "and back to the start");

            // apps without sound
            b = new Bench("while minecraft is open, mute discord");
            b.Open("Minecraft"); Run.True(b.Ran.Last().Contains("makes no sound right now"), "says that Discord makes no sound");
            b.World.Values["mute:Discord"] = "0"; b.World.New.Add("mute:Discord"); b.Go(3); Run.Same(b.Is("mute:Discord"), "1", "muted as soon as it makes a sound");
            b.World.Values.Remove("mute:Discord"); b.Close("Minecraft"); b.World.Values["mute:Discord"] = "1"; b.Go(3); Run.Same(b.Is("mute:Discord"), "0", "Discord was closed first: put back when it's there again");
            b = new Bench("whenever minecraft opens, mute discord"); b.Open("Minecraft"); b.World.Values["mute:Discord"] = "0"; b.Go(3); Run.Same(b.Is("mute:Discord"), "1", "once: muted later");

            // after a crash
            b = new Bench("while minecraft is open, set the volume to 30%"); b.World.Values["volume:0"] = "80"; b.Open("Minecraft"); b.Engine.Settle(5000);
            var after = new Bench(); after.World.Values["volume:0"] = "30"; after.Engine.Holds.Recover(b.Saved); Run.Same(after.Is("volume:0"), "80", "put back after a crash");
            after = new Bench(); after.World.Values["volume:0"] = "45"; after.Engine.Holds.Recover(b.Saved); Run.Same(after.Is("volume:0"), "45", "but not when it was changed since");
            foreach (string broken in new[] { "null", "[1]", "{}", "[{\"key\":5}]", "[{\"key\":\"volume:0\",\"before\":null,\"value\":\"1\"}]", "\"x\"" }) after.Engine.Holds.Recover(Json.Read(broken));

            // times
            b = new Bench("whenever it's 22:00, switch to dark mode"); b.World.Clock = new DateTime(2026, 12, 21, 21, 59, 50); b.Go(5); Run.Same(b.Did, "", "not before ten"); b.Go(30); Run.Same(b.Did, "theme=dark", "at ten"); b.Go(120); Run.Same(b.Did, "", "only once a day");
            b.World.Clock = b.World.Clock.Date.AddDays(1).AddHours(21).AddMinutes(59).AddSeconds(58); b.Go(1); b.Did.ToString(); b.Go(5); Run.Same(b.Did, "theme=dark", "again the next day");
            b.World.Clock = b.World.Clock.AddHours(-3); b.Go(5); Run.Same(b.Did, "", "clock set back");
            b = new Bench("whenever it's 00:00, lock the pc"); b.World.Clock = new DateTime(2026, 12, 21, 23, 59, 57); b.Go(1); b.Go(10); Run.Same(b.Did, "lock the PC", "midnight");
            b = new Bench("whenever it's 07:00, lock the pc"); b.World.Clock = new DateTime(2026, 12, 21, 6, 30, 0); b.Go(1); b.World.Clock = new DateTime(2026, 12, 21, 7, 3, 0); b.Go(1); Run.Same(b.Did, "lock the PC", "woken up three minutes late"); 
            b = new Bench("whenever it's 07:00, lock the pc"); b.World.Clock = new DateTime(2026, 12, 21, 6, 30, 0); b.Go(1); b.World.Clock = new DateTime(2026, 12, 21, 9, 0, 0); b.Go(3); Run.Same(b.Did, "", "woken up two hours late");
            b = new Bench("whenever it's 08:00 on weekdays, lock the pc"); b.World.Clock = new DateTime(2026, 12, 25, 7, 59, 57); b.Go(1); b.Go(9); Run.Same(b.Did, "lock the PC", "Friday is a weekday"); b.World.Clock = new DateTime(2026, 12, 26, 7, 59, 57); b.Go(9); Run.Same(b.Did, "", "Saturday isn't");
            b = new Bench("while it's between 20:00 and 07:00, switch to dark mode"); b.World.Values["theme"] = "light"; b.World.Clock = new DateTime(2026, 12, 21, 19, 59, 58); b.Go(1); Run.Same(b.Is("theme"), "light", "still day"); b.Go(5); Run.Same(b.Is("theme"), "dark", "night");
            b.World.Clock = new DateTime(2026, 12, 22, 3, 0, 0); b.Go(1); Run.Same(b.Is("theme"), "dark", "still night"); b.World.Clock = new DateTime(2026, 12, 22, 7, 0, 0); b.Go(2); Run.Same(b.Is("theme"), "light", "morning");

            // counting
            b = new Bench("every 45 minutes, show \"Water\""); b.Go(44 * 60); Run.Same(b.Did, "", "44 minutes"); b.Go(65); Run.Same(b.Did, "show \"Water\"", "45 minutes"); b.Go(45 * 60); Run.Same(b.Did, "show \"Water\"", "and again");
            b.Go(40 * 60); b.World.IsLocked = true; b.Go(20 * 60); b.World.IsLocked = false; b.Go(30 * 60); Run.Same(b.Did, "", "starts again after a break"); b.Go(16 * 60); Run.Same(b.Did, "show \"Water\"", "and then it counts");
            b = new Bench("whenever minecraft has been open for 60 minutes, show \"Break\""); b.Open("Minecraft"); b.Go(59 * 60); Run.Same(b.Did, "", "59 minutes"); b.Go(62); Run.Same(b.Did, "show \"Break\"", "an hour"); b.Go(3600 * 2); Run.Same(b.Did, "", "once per session"); b.Close("Minecraft"); b.Open("Minecraft"); b.Go(3602); Run.Same(b.Did, "show \"Break\"", "next session");

            // conditions
            b = new Bench("whenever discord opens while minecraft is open, mute the pc"); b.Open("Discord"); Run.Same(b.Did, "", "condition not true"); b.Close("Discord"); b.Open("Minecraft"); b.Open("Discord"); Run.Same(b.Did, "mute=1", "condition true");
            b = new Bench("whenever discord opens while minecraft is closed, mute the pc"); b.Open("Discord"); Run.Same(b.Did, "mute=1", "closed: true"); b.Close("Discord"); b.Open("Minecraft"); b.Open("Discord"); Run.Same(b.Did, "", "closed: not true");
            b = new Bench("while minecraft is open between 22:00 and 06:00, set the volume to 20%"); b.World.Values["volume:0"] = "70"; b.Open("Minecraft"); Run.Same(b.Is("volume:0"), "70", "not at noon"); b.World.Clock = new DateTime(2026, 12, 21, 22, 0, 0); b.Go(2); Run.Same(b.Is("volume:0"), "20", "at night"); b.World.Clock = new DateTime(2026, 12, 22, 6, 0, 0); b.Go(2); Run.Same(b.Is("volume:0"), "70", "put back when the night ends");

            // locking
            b = new Bench("whenever I unlock the pc, open spotify", "while the pc is locked, mute the pc"); b.World.Values["mute"] = "0"; b.Open("locked"); Run.Same(b.Did, "mute=1", "locked"); b.World.On.Remove("locked"); b.Go(2); Run.True(b.Did.Contains("open Spotify") && b.Is("mute") == "0", "unlocked");

            // files, order and mistakes
            b = new Bench("whenever a zip lands in downloads, unpack it and move it to the recycle bin");
            b.Engine.Happened("file_arrives", w => w["type"] == "zip", () => new About { File = "a.zip" }); Run.Same(b.Did, "unpack it <a.zip>; move it to the Recycle Bin <a.zip>", "file: both, in order");
            b.World.Before = p => { if (p.Kind == "unpack") throw new Problem("This zip is broken."); return ""; };
            b.Engine.Happened("file_arrives", w => true, () => new About { File = "b.zip" }); Run.Same(b.Did, "", "a zip that can't be unpacked is never deleted"); Run.Same(b.Ran.Last(), "no This zip is broken.", "and it says why");
            b = new Bench("whenever minecraft opens, open spotify, open steam, and lock the pc"); b.World.Before = p => { if (p["target"] == "Spotify") throw new Problem("Spotify isn't there."); return ""; }; b.Open("Minecraft"); Run.Same(b.Did, "open Steam; lock the PC", "one mistake doesn't stop the rest"); Run.Same(b.Ran.Last(), "no Spotify isn't there.", "but it's told");
            b = new Bench("whenever I press ctrl+alt+m, open spotify, wait 60 seconds, and open steam"); b.Engine.Happened("keys", w => true, () => new About()); Thread.Sleep(300); b.Engine.Use(new Rule[0]); Run.Same(b.Did, "open Spotify", "deleting a rule stops it while it waits");

            // running wild
            b = new Bench("whenever I press ctrl+alt+m, open spotify"); for (int i = 0; i < 30; i++) b.Engine.Happened("keys", w => true, () => new About()); b.Engine.Settle(5000); Run.Same(b.Stopped.Count, 1, "a rule that runs wild is switched off"); Run.Same(b.World.Did.Count, 20, "after 20 times");
            b = new Bench("whenever a file lands in downloads, open it"); for (int i = 0; i < 100; i++) b.Engine.Happened("file_arrives", w => true, () => new About { File = i + ".txt" }); Run.Same(b.Stopped.Count, 0, "a hundred files at once are fine");

            // trying it
            b = new Bench(); b.World.Values["volume:0"] = "80"; var tried = b.Engine.Try(Bench.Rule("while minecraft is open, set the volume to 30%"), 1); Thread.Sleep(300); Run.Same(b.World.Read("volume:0"), "30", "try: changed"); tried.Wait(5000); Run.Same(b.World.Read("volume:0"), "80", "try: put back");
            Random();
        }

        /// <summary>Lots of rules and apps opening and closing for hours. When everything ends, everything has to be how it was, and the engine must not get stuck.</summary>
        static void Random()
        {
            var random = new Random(3);
            string[] apps = { "Minecraft", "Blender", "Steam", "Roblox" }, targets = { "Discord", "Spotify" };
            for (int round = 0; round < 40; round++)
            {
                var b = new Bench();
                foreach (string target in targets) { b.World.Values["mute:" + target] = "0"; b.World.Values["level:" + target] = "100"; }
                b.World.Values["volume:0"] = "80"; b.World.Values["theme"] = "light";
                string start = string.Join(",", b.World.Values.OrderBy(v => v.Key).Select(v => v.Key + v.Value));
                Func<Rule> make = () => Bench.Rule("while " + apps[random.Next(4)] + " is open, " + new[] { "mute Discord", "mute Spotify", "set Discord to 20%", "set the volume to " + random.Next(100) + "%", "switch to dark mode" }[random.Next(5)] + " and " + new[] { "set the volume to 5%", "set Spotify to 40%", "mute Discord" }[random.Next(3)]);
                var rules = Enumerable.Range(0, 6).Select(i => make()).ToList();
                b.Engine.Use(rules);
                for (int step = 0; step < 60; step++)
                {
                    string app = apps[random.Next(4)];
                    lock (b.World.On) if (!b.World.On.Remove(app)) b.World.On.Add(app);
                    if (random.Next(8) == 0) { rules[random.Next(rules.Count)] = make(); b.Engine.Use(rules); }
                    if (random.Next(20) == 0) b.Engine.Paused = !b.Engine.Paused;
                    b.Go(random.Next(1, 8));
                }
                b.Engine.Paused = false;
                lock (b.World.On) b.World.On.Clear();
                b.Go(6);
                Run.Same(string.Join(",", b.World.Values.OrderBy(v => v.Key).Select(v => v.Key + v.Value)), start, "everything is back, round " + round);
                Run.True(!b.Engine.Holds.Any, "nothing is held any more, round " + round);
            }
        }
    }
}
