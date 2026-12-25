// Watches for the triggers and runs the rules. Looks once a second, and only at what the rules need.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Whenever
{
    public class Engine
    {
        /// <summary>Something that is true or not, like "Minecraft is open". Going away has to last three seconds, because games flicker when they start.</summary>
        class Signal
        {
            public bool On, Rose, Fell, Known;
            public DateTime Since, Quiet = DateTime.MaxValue;
        }

        class State
        {
            public bool Active, Fired;
            public DateTime Last;
            public Task Work = Task.FromResult(0);
            public int Round;
            public List<DateTime> Recent = new List<DateTime>();
        }

        readonly World world;
        readonly Holds holds;
        readonly Dictionary<string, Signal> signals = new Dictionary<string, Signal>();
        readonly Dictionary<string, State> states = new Dictionary<string, State>();
        readonly object locked = new object();
        List<Rule> rules = new List<Rule>();
        DateTime before = DateTime.MinValue;
        int ticks;
        bool paused;

        /// <summary>A rule ran: did it work, and what is there to say.</summary>
        public event Action<Rule, bool, string> Ran = delegate { };
        /// <summary>A rule was switched off because it ran far too often.</summary>
        public event Action<Rule> TooMuch = delegate { };

        public Engine(World world, Action<object> save) { this.world = world; holds = new Holds(world, save); }

        public Holds Holds { get { return holds; } }

        public bool Paused
        {
            get { return paused; }
            set
            {
                lock (locked)
                {
                    paused = value;
                    if (value) foreach (var rule in rules) Stop(rule.Id);
                    signals.Clear();
                }
            }
        }

        /// <summary>The rules as they are now. What was changed or removed is put back first.</summary>
        public void Use(IEnumerable<Rule> list)
        {
            lock (locked)
            {
                var next = list.Select(r => r.Copy()).ToList();
                foreach (var old in rules)
                {
                    var same = next.FirstOrDefault(r => r.Id == old.Id);
                    if (same != null && same.On == old.On && same.Meaning() == old.Meaning()) continue;
                    Stop(old.Id);
                    State state;
                    if (states.TryGetValue(old.Id, out state)) { state.Fired = false; state.Last = world.Now; }
                }
                rules = next;
            }
        }

        State Of(Rule rule)
        {
            State state;
            if (!states.TryGetValue(rule.Id, out state)) states[rule.Id] = state = new State { Last = world.Now };
            return state;
        }

        // -- once a second --

        public void Tick()
        {
            lock (locked)
            {
                if (paused) { before = world.Now; return; }
                var active = rules.Where(r => r.On).ToList();
                world.Look(active);
                var now = world.Now;
                // After sleep, times that were missed only count for five minutes. When the clock is set back, nothing runs twice.
                if (before == DateTime.MinValue || now < before) before = now;
                if (now - before > TimeSpan.FromMinutes(5)) before = now.AddMinutes(-5);
                if (ticks++ % 2 == 0) try { holds.Check(); } catch (Exception e) { Log.Write("Check: " + e.Message); }

                foreach (var signal in signals.Values) signal.Rose = signal.Fell = false;
                var seen = new HashSet<string>();
                foreach (var rule in active)
                {
                    try { Check(rule, Of(rule), now, seen); }
                    catch (Exception e) { Log.Write("Rule \"" + Words.Plain(rule) + "\": " + e); }
                }
                before = now;
            }
        }

        Signal Sense(Part part, DateTime now, HashSet<string> seen)
        {
            string key = part.ToString();
            Signal signal;
            if (!signals.TryGetValue(key, out signal)) signals[key] = signal = new Signal();
            if (!seen.Add(key)) return signal;
            bool on = part.Kind == "clock" ? Between(now, part["from"], part["to"]) : world.IsTrue(part);
            if (!signal.Known)
            {
                signal.Known = true;
                signal.On = on;
                signal.Since = now;
                return signal;
            }
            if (on)
            {
                signal.Quiet = DateTime.MaxValue;
                if (!signal.On) { signal.On = signal.Rose = true; signal.Since = now; }
            }
            else if (signal.On)
            {
                if (signal.Quiet == DateTime.MaxValue) signal.Quiet = now;
                bool flickers = part.Kind == "app_opens" || part.Kind == "device_connects" || part.Kind == "network";
                if (!flickers || now - signal.Quiet >= TimeSpan.FromSeconds(3)) { signal.On = false; signal.Fell = true; signal.Since = now; signal.Quiet = DateTime.MaxValue; }
            }
            return signal;
        }

        public static bool Between(DateTime now, string from, string to)
        {
            string time = now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            int start = string.CompareOrdinal(time, from), end = string.CompareOrdinal(time, to);
            return string.CompareOrdinal(from, to) < 0 ? start >= 0 && end < 0 : start >= 0 || end < 0;
        }

        bool Allowed(Rule rule, DateTime now, HashSet<string> seen)
        {
            foreach (var only in rule.Only)
            {
                bool ok;
                if (only.Kind == "only_days") ok = only["days"].Split(',').Contains(Words.Days[((int)now.DayOfWeek + 6) % 7]);
                else if (only.Kind == "only_between") ok = Between(now, only["from"], only["to"]);
                else ok = Sense(new Part("app_opens", "app", only["app"]), now, seen).On == (only.Kind == "only_open");
                if (!ok) return false;
            }
            return true;
        }

        void Check(Rule rule, State state, DateTime now, HashSet<string> seen)
        {
            var when = rule.When;
            var kind = Words.Get(when.Kind);
            // Looked at every time, so it's known how it was before.
            foreach (var only in rule.Only.Where(o => o.Kind == "only_open" || o.Kind == "only_closed")) Sense(new Part("app_opens", "app", only["app"]), now, seen);
            if (kind.Lasts)
            {
                var signal = Sense(when, now, seen);
                if (!rule.Back) { if (signal.Rose && Allowed(rule, now, seen)) Fire(rule, state, new About { Device = DeviceOf(rule) }); return; }
                bool on = signal.On && Allowed(rule, now, seen);
                if (on && !state.Active) Begin(rule, state);
                else if (!on && state.Active) Stop(rule.Id);
                return;
            }
            switch (when.Kind)
            {
                case "app_closes": if (Sense(new Part("app_opens", "app", when["app"]), now, seen).Fell && Allowed(rule, now, seen)) Fire(rule, state, new About()); break;
                case "device_disconnects": if (Sense(new Part("device_connects", "device", when["device"]), now, seen).Fell && Allowed(rule, now, seen)) Fire(rule, state, new About()); break;
                case "unlock": if (Sense(new Part("lock"), now, seen).Fell && Allowed(rule, now, seen)) Fire(rule, state, new About()); break;
                case "app_open_for":
                    var open = Sense(new Part("app_opens", "app", when["app"]), now, seen);
                    if (!open.On) state.Fired = false;
                    else if (!state.Fired && now - open.Since >= TimeSpan.FromMinutes(when.Number("minutes"))) { state.Fired = true; if (Allowed(rule, now, seen)) Fire(rule, state, new About()); }
                    break;
                case "every":
                    if (world.Locked || now < state.Last) state.Last = now; // counting starts again when you're back
                    else if (now - state.Last >= TimeSpan.FromMinutes(when.Number("minutes"))) { state.Last = now; if (Allowed(rule, now, seen)) Fire(rule, state, new About()); }
                    break;
                case "time":
                    var at = now.Date + TimeSpan.Parse(when["at"]);
                    if (at > now) at = at.AddDays(-1);
                    if (at > before && Allowed(rule, at, seen)) Fire(rule, state, new About());
                    break;
            }
        }

        string DeviceOf(Rule rule) { return rule.When.Kind == "device_connects" ? rule.When["device"] : ""; }

        // -- things that just happen --

        public void Happened(string kind, Func<Part, bool> fits, Func<About> about)
        {
            lock (locked)
            {
                if (paused) return;
                foreach (var rule in rules.Where(r => r.On && r.When.Kind == kind && fits(r.When)).ToList())
                    if (Allowed(rule, world.Now, new HashSet<string>())) Fire(rule, Of(rule), about());
            }
        }

        // -- running --

        void Fire(Rule rule, State state, About about)
        {
            var now = world.Now;
            state.Recent.RemoveAll(t => now - t > TimeSpan.FromMinutes(1) || t > now);
            state.Recent.Add(now);
            if (state.Recent.Count > (rule.When.Kind == "file_arrives" ? 300 : 20))
            {
                rule.On = false;
                state.Recent.Clear();
                TooMuch(rule);
                return;
            }
            int round = state.Round;
            about.Rule = rule;
            about.Stopped = () => { lock (locked) return state.Round != round; };
            Queue(state, () => Perform(rule, about, null));
        }

        void Begin(Rule rule, State state)
        {
            state.Active = true;
            int round = state.Round;
            var about = new About { Rule = rule, Device = DeviceOf(rule), Stopped = () => { lock (locked) return state.Round != round; } };
            Queue(state, () => Perform(rule, about, "rule:" + rule.Id));
        }

        /// <summary>Ends a rule and puts back what it changed. Things it still wanted to do don't happen any more.</summary>
        void Stop(string id)
        {
            State state;
            if (!states.TryGetValue(id, out state)) return;
            state.Round++;
            if (!state.Active) return;
            state.Active = false;
            Queue(state, () => holds.Drop("rule:" + id));
        }

        /// <summary>One thing after the other for each rule, and never in the way of the others.</summary>
        void Queue(State state, Action work)
        {
            state.Work = state.Work.ContinueWith(t =>
            {
                try { work(); }
                catch (Exception e) { Log.Write("Work: " + e); }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        void Perform(Rule rule, About about, string owner)
        {
            var problems = new List<string>();
            var said = new List<string>();
            foreach (var action in rule.Do)
            {
                if (about.Stopped()) break;
                var kind = Words.Get(action.Kind);
                try
                {
                    string words;
                    if (action.Kind == "wait") { Wait(action.Number("seconds"), about); continue; }
                    if (kind.Returns)
                    {
                        string key = world.KeyOf(action, about), value = world.ValueOf(action);
                        words = owner == null ? holds.Set(key, value, about) : holds.Take(owner, key, value, about);
                    }
                    else words = world.Run(action, about);
                    if (!string.IsNullOrEmpty(words)) said.Add(words);
                }
                catch (Exception e)
                {
                    problems.Add(e is Problem ? e.Message : Words.Capital(kind.Say(action)) + " didn't work: " + e.Message);
                    if (!(e is Problem)) Log.Write(kind.Name + ": " + e);
                    if (kind.NeedsFile) break; // never delete a zip that couldn't be unpacked
                }
            }
            Ran(rule, problems.Count == 0, string.Join(" ", problems.Concat(said).Distinct()));
        }

        void Wait(int seconds, About about)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until && !about.Stopped()) Thread.Sleep(100);
        }

        /// <summary>Runs a rule right now to see what it does. What can be put back is put back after a few seconds.</summary>
        public Task Try(Rule rule, int seconds)
        {
            rule = rule.Copy();
            return Task.Run(() =>
            {
                string owner = "try:" + Guid.NewGuid();
                var stop = DateTime.UtcNow.AddMinutes(5);
                Perform(rule, new About { Rule = rule, Device = DeviceOf(rule), Stopped = () => DateTime.UtcNow > stop }, rule.Back ? owner : null);
                if (!rule.Back) return;
                Thread.Sleep(seconds * 1000);
                holds.Drop(owner);
            });
        }

        /// <summary>Waits until everything that was started is done. For the tests and for quitting.</summary>
        public void Settle(int milliseconds)
        {
            Task[] work;
            lock (locked) work = states.Values.Select(s => s.Work).ToArray();
            try { Task.WaitAll(work, milliseconds); } catch { }
        }

        public void Quit()
        {
            lock (locked) { paused = true; foreach (var rule in rules) Stop(rule.Id); }
            Settle(2000);
            holds.DropAll();
        }
    }
}
