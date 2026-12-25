// Reads a sentence like "whenever I open Minecraft, mute Discord" and makes a rule out of it. No AI, no internet.
// It never guesses quietly: every word has to fit somewhere, or it says which part it didn't get.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Whenever
{
    /// <summary>What's on this PC, so "discord" becomes "Discord" and "headphones" finds the headphones.</summary>
    public class Names
    {
        public Func<IEnumerable<string>> Apps = () => new string[0];
        public Func<IEnumerable<string>> Devices = () => new string[0];
        public Func<IEnumerable<string>> Networks = () => new string[0];
    }

    public class Reading
    {
        public Rule Rule;
        /// <summary>Why there's no rule, or what's missing.</summary>
        public string Problem;
        /// <summary>Things worth knowing that don't stop the rule, like an app that isn't on this PC.</summary>
        public List<string> Notes = new List<string>();
    }

    public class Reader
    {
        readonly Names names;
        List<string> quotes, notes;
        string hint, ending, undoing;
        Part trigger;

        public Reader(Names names) { this.names = names; }

        // Windows only remembers 15 patterns, and there are a few hundred in here.
        static Reader() { Regex.CacheSize = Math.Max(Regex.CacheSize, 600); }

        const string Start = @"(?:whenever|when|every ?time(?: that)?|each time(?: that)?|any ?time(?: that)?|as soon as|once|if)";
        const string During = @"(?:while|as long as|whilst|during the time)";
        const string Clock = @"(?:\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm|a\.m\.|p\.m\.|o'?clock)?(?: (?:in the (?:morning|afternoon|evening)|at night))?|midnight|noon|midday)";
        const string Amount = @"(?:\d+|a|an|one|two|three|five|ten|fifteen|twenty|thirty|half an|half a|half|a couple of|a few)";
        const string Unit = @"(?:seconds?|secs?|minutes?|mins?|hours?|hrs?|m|h|s)";
        const string PC = @"(?:(?:the |my |this )?(?:pc|computer|laptop|screen|desktop)|windows)";
        const string Other = @"(?:(?:my |the |all )*(?:other|others|second|2nd|third|side|extra|left|right|secondary) (?:screens?|monitors?|displays?))";
        const string DayWord = @"(?:weekdays|weekends|workdays|school days|the weekend|a weekday|a weekend|(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:days?)?)";

        static readonly string[] verbs =
        {
            "mute", "unmute", "silence", "set", "turn", "put", "change", "lower", "raise", "drop", "bring", "volume", "pause", "stop", "play", "resume", "continue", "unpause", "skip",
            "black", "darken", "dim", "blank", "switch", "go", "use", "enable", "disable", "keep", "don't", "dont", "open", "start", "launch", "run", "close", "quit", "exit", "kill", "shut",
            "show", "display", "pop", "tell", "remind", "warn", "notify", "alert", "say", "read", "speak", "unpack", "unzip", "extract", "move", "send", "delete", "trash", "remove", "recycle",
            "throw", "lock", "sleep", "wait", "next", "make", "max", "restart", "reboot", "log", "type", "click", "press", "email", "text", "message", "please", "just", "also", "then", "automatically", "activate"
        };

        // Only used to fix typos, after the sentence didn't work the way it was written.
        static readonly string[] common = (string.Join(" ", verbs) + " whenever when while every time opens open closes close connects connect disconnects plugged unplugged charger battery headphones "
            + "minutes minute hours hour seconds weekdays weekends between screens screen monitor monitors second other volume music discord spotify minecraft chrome lands arrives downloads desktop "
            + "documents pictures download game games gaming playing dark light mode message computer folder recycle unlock locked away back afterwards after before file picture video song headset").Split(' ').Distinct().ToArray();

        public Reading Read(string text)
        {
            var first = Try(text);
            if (first.Rule != null) return first;
            string corrected = FixTypos(text);
            if (corrected != null)
            {
                var second = Try(corrected);
                if (second.Rule != null) return second;
            }
            return first;
        }

        Reading Try(string text)
        {
            quotes = new List<string>();
            notes = new List<string>();
            hint = null;
            trigger = null;
            var result = new Reading { Notes = notes };
            string clean = Clean(text);
            if (clean == "") { result.Problem = "Write what should happen, like \"whenever I open Minecraft, mute Discord\"."; return result; }

            var rule = Split(clean);
            if (rule != null)
            {
                result.Problem = Words.Problem(rule);
                if (result.Problem == null) result.Rule = rule.Tidy();
                else notes.Clear();
                return result;
            }
            notes.Clear();
            result.Problem = hint ?? Explain(clean);
            return result;
        }

        string Clean(string text)
        {
            text = (text ?? "").Replace('\u2018', '\'').Replace('\u2019', '\'').Replace('\u201c', '"').Replace('\u201d', '"').Replace('\u201e', '"');
            text = Regex.Replace(text, "\"([^\"]*)\"", m => { quotes.Add(m.Groups[1].Value.Trim()); return "\u0001" + (char)('A' + Math.Min(quotes.Count - 1, 25)) + "\u0001"; });
            text = Regex.Replace(text, @"\s+", " ").Trim(' ', '.', '!', ',', ';', '"');
            return text;
        }

        /// <summary>Puts quoted text back in.</summary>
        string Fill(string text)
        {
            return Regex.Replace(text.Trim(), "\u0001([A-Z])\u0001", m => quotes[m.Groups[1].Value[0] - 'A']).Trim();
        }

        static bool Quoted(string text) { return Regex.IsMatch(text.Trim(), "^\u0001[A-Z]\u0001$"); }

        static Match Is(string text, string pattern) { return Regex.Match(text, "^(?:" + pattern + ")$", RegexOptions.IgnoreCase); }

        // -- cutting the sentence into trigger and actions --

        /// <summary>People like to say the way back too: "... When I close it, unmute it again." or "... and unmute it when I close it".</summary>
        static Match Reverse(string s)
        {
            const string Undo = "(?<undo>unmute|bring|turn|put|switch|set|change)(?<what>[^,.]*?)(?: again| back| on| off| up| to normal)*";
            const string End = "(?:when(?:ever)?|once|after|as soon as|if) (?:i (?:close|quit|exit|leave|stop(?: playing| using)?)(?<app>[^,.]*?)|(?<app>[^,.]+?) (?:closes|ends|stops|is closed)|i'?m (?:done|finished))(?: again)?";
            foreach (string form in new[] { "(?<s>.+?)(?:[.;,]+| and)(?: and| then)* " + End + "[, ]+(?:then )?" + Undo, "(?<s>.+?)(?:[.;,]+| and)(?: and| then)* " + Undo + " " + End })
            {
                var m = Is(s, form);
                if (m.Success) return m;
            }
            return null;
        }

        Rule Split(string s)
        {
            undoing = null;
            ending = null;
            var back = Regex.Match(s, @"(?:,? (?:and |then |and then )*(?:put|bring|change|turn|set) (?:it|them|that|everything|things|it all) (?:all )?back(?: again)?(?: to normal)?|,? (?:and |then |and then )*(?:undo|revert|reverse) (?:it|that|everything|them))(?: (?:after|afterwards?|again|later|when .+|once .+|as soon as .+))?$|,? until .+$", RegexOptions.IgnoreCase);
            bool wantsBack = false;
            var second = Reverse(s);
            if (second != null) { ending = second.Groups["app"].Value.Trim(); undoing = second.Groups["undo"].Value.ToLowerInvariant(); s = second.Groups["s"].Value; wantsBack = true; }
            if (back.Success && back.Index > 0) { s = s.Substring(0, back.Index).Trim(' ', ','); wantsBack = true; }

            Match m;
            // "every 45 minutes, ..." and "every day at 8, ..."
            if (Regex.IsMatch(s, "^every (?:" + Amount + " )?" + Unit + @"\b", RegexOptions.IgnoreCase))
            {
                foreach (int cut in Cuts(s))
                {
                    var whole = Finish(ReadTrigger(s.Substring(0, cut), false), s.Substring(cut), wantsBack);
                    if (whole != null) return whole;
                }
                return null;
            }
            if ((m = Regex.Match(s, "^(?:every ?day|every (?<d>" + DayWord + ")|daily|on (?<d>" + DayWord + "(?:(?:,| and|, and) " + DayWord + ")*))(?: at)? (?<t>" + Clock + @")\b,?\s*(?<rest>.+)$", RegexOptions.IgnoreCase)).Success
                || (m = Regex.Match(s, "^at (?<t>" + Clock + ")(?: (?:every ?day|on (?<d>" + DayWord + "(?:(?:,| and|, and) " + DayWord + @")*)))?\b,?\s*(?<rest>.+)$", RegexOptions.IgnoreCase)).Success)
            {
                string at = Time(m.Groups["t"].Value);
                if (at == null) return null;
                var rule = new Rule { When = new Part("time", "at", at) };
                if (m.Groups["d"].Success) { var days = ReadDays(m.Groups["d"].Value); if (days == null) return null; rule.Only.Add(new Part("only_days", "days", days)); }
                return Finish(rule, m.Groups["rest"].Value, wantsBack);
            }

            // "whenever X, do Y"
            if ((m = Regex.Match(s, "^(?<start>" + Start + "|" + During + @")\s+(?<rest>.+)$", RegexOptions.IgnoreCase)).Success)
            {
                bool during = Is(m.Groups["start"].Value, During).Success;
                string rest = m.Groups["rest"].Value;
                foreach (int cut in Cuts(rest))
                {
                    string left = rest.Substring(0, cut).Trim(' ', ','), right = rest.Substring(cut).Trim(' ', ',');
                    var rule = ReadTrigger(left, during);
                    if (rule == null) continue;
                    var whole = Finish(rule, right, wantsBack);
                    if (whole != null) return whole;
                }
                return null;
            }

            // "do Y whenever X"
            var turns = Regex.Matches(s, @"\s(?<start>" + Start + "|" + During + @"|every(?= \d| hour| minute| half| day)|at(?= \d| midnight| noon))\s+", RegexOptions.IgnoreCase);
            for (int i = turns.Count - 1; i >= 0; i--)
            {
                string left = s.Substring(0, turns[i].Index).Trim(' ', ','), start = turns[i].Groups["start"].Value, right = s.Substring(turns[i].Index + turns[i].Length);
                Rule rule;
                if (Words.Same(start, "every") || Words.Same(start, "at")) rule = TimeOnly(start, right);
                else rule = ReadTrigger(right, Is(start, During).Success);
                if (rule == null) continue;
                var whole = Finish(rule, left, wantsBack);
                if (whole != null) return whole;
            }
            return null;
        }

        Rule TimeOnly(string start, string right)
        {
            Match m;
            if (Words.Same(start, "every") && (m = Is(right, "(?<n>" + Amount + " )?(?<u>" + Unit + ")")).Success) return new Rule { When = Every(m.Groups["n"].Value, m.Groups["u"].Value) };
            if ((m = Is(right, "(?:day at )?(?<t>" + Clock + ")(?: (?:every ?day|on (?<d>" + DayWord + "(?:(?:,| and|, and) " + DayWord + ")*)))?")).Success && Time(m.Groups["t"].Value) != null)
            {
                var rule = new Rule { When = new Part("time", "at", Time(m.Groups["t"].Value)) };
                if (m.Groups["d"].Success) { var days = ReadDays(m.Groups["d"].Value); if (days == null) return null; rule.Only.Add(new Part("only_days", "days", days)); }
                return rule;
            }
            return null;
        }

        /// <summary>Places where the trigger could end: the commas first, then every word that could start an action.</summary>
        static IEnumerable<int> Cuts(string s)
        {
            for (int i = 0; i < s.Length; i++) if (s[i] == ',') yield return i + 1;
            foreach (Match m in Regex.Matches(s, @"(?<= )(?:then |also |please |just |can you |could you |i want you to |i want it to |it should |you should )*(?:" + string.Join("|", verbs.Select(Regex.Escape)) + @")\b", RegexOptions.IgnoreCase)) yield return m.Index;
        }

        Rule Finish(Rule rule, string actions, bool wantsBack)
        {
            if (rule == null || rule.When == null) return null;
            trigger = rule.When;
            int before = notes.Count;
            var list = ReadActions(actions);
            if (list == null || list.Count == 0) { notes.RemoveRange(before, notes.Count - before); return null; }
            rule.Do = list;
            if (wantsBack && !Words.Get(rule.When.Kind).Lasts) { hint = "I can't tell when to put it back. That works with things that end, like \"while Minecraft is open\"."; return null; }
            if (undoing != null)
            {
                // The way back has to fit: the same app closes, and "unmute" needs something that was muted.
                if (ending != "" && !Is(ending, "it|that|this|the game|the app|playing|gaming").Success && !Words.Same(App(ending), rule.When["app"])) return null;
                if (undoing == "unmute" ? !list.Any(p => p.Kind == "mute" || p.Kind == "mute_app") : !list.Any(p => Words.Get(p.Kind).Returns)) return null;
            }
            rule.Back = rule.Back || wantsBack;
            if (rule.When.Kind == "every" && rule.When.Number("minutes") < 1) { hint = "Every minute is the fastest I can do."; return null; }
            return rule;
        }

        // -- triggers --

        Rule ReadTrigger(string s, bool during)
        {
            int before = notes.Count;
            var rule = new Rule { Back = during };
            s = Regex.Replace(s.Trim(' ', ','), @"^(?:that|only) ", "", RegexOptions.IgnoreCase);

            // "I'm still gaming at 1 AM" is a time with a condition.
            Match m = Is(s, @"(?:i'?m|i am) (?:still )?(?:up|awake|on|at|using|playing|gaming|in)(?<what> .+?)? (?:at|after|past) (?<t>" + Clock + ")");
            if (m.Success && Time(m.Groups["t"].Value) != null)
            {
                rule.When = new Part("time", "at", Time(m.Groups["t"].Value));
                string what = Regex.Replace(m.Groups["what"].Value.Trim(), "^(?:on|at|playing|using) ", "", RegexOptions.IgnoreCase);
                bool pc = what == "" ? !Regex.IsMatch(s, @"\b(playing|gaming)\b", RegexOptions.IgnoreCase) : Is(what, PC).Success;
                if (!pc) { string app = what == "" ? Words.AnyGame : App(what); if (app == null) return null; rule.Only.Add(new Part("only_open", "app", app)); }
                rule.Back = false;
                return rule;
            }

            // Conditions stand at the end, so they come off from the back.
            for (int i = 0; i < 6; i++)
            {
                rule.When = Trigger(s, ref during);
                if (rule.When != null) { rule.Back = during; return Unique(rule); }
                Part only;
                string shorter = Condition(s, out only);
                if (shorter == null) break;
                rule.Only.Insert(0, only);
                s = shorter;
            }
            notes.RemoveRange(before, notes.Count - before);
            return null;
        }

        static Rule Unique(Rule rule)
        {
            return rule.Only.Select(o => o.Kind).Where(k => k != "only_open" && k != "only_closed").GroupBy(k => k).Any(g => g.Count() > 1) ? null : rule;
        }

        string Condition(string s, out Part only)
        {
            only = null;
            const string And = @"(?:,? (?:and|but)(?: only)?(?: if| when| while)?| only(?: if| when)?)?";
            Match m;
            if ((m = Is(s, "(?<s>.+?)" + And + " (?:it'?s |it is )?(?:on |during )?(?<d>(?:the )?" + DayWord + "(?:(?:,| and|, and| or) " + DayWord + ")*)")).Success)
            {
                string days = ReadDays(m.Groups["d"].Value);
                if (days != null) { only = new Part("only_days", "days", days); return m.Groups["s"].Value; }
            }
            if ((m = Is(s, "(?<s>.+?)" + And + " (?:it'?s |it is )?(?:between|from) (?<a>" + Clock + ") (?:and|to|until|till) (?<b>" + Clock + ")")).Success)
            {
                string a = Time(m.Groups["a"].Value, m.Groups["b"].Value), b = Time(m.Groups["b"].Value);
                if (a != null && b != null) { only = new Part("only_between", "from", a, "to", b); return m.Groups["s"].Value; }
            }
            if ((m = Is(s, "(?<s>.+?)" + And + " (?:it'?s |it is )?(?<w>after|past|before) (?<t>" + Clock + ")")).Success && Time(m.Groups["t"].Value) != null)
            {
                only = Sided(new Part("only_between"), m.Groups["w"].Value, Time(m.Groups["t"].Value));
                return m.Groups["s"].Value;
            }
            if ((m = Is(s, "(?<s>.+?)" + And + " (?:it'?s )?(?:at night|night|late)")).Success) { only = new Part("only_between", "from", "22:00", "to", "06:00"); return m.Groups["s"].Value; }
            if ((m = Is(s, "(?<s>.+?)" + And + " (?:it'?s )?(?:in the )?morning")).Success) { only = new Part("only_between", "from", "06:00", "to", "12:00"); return m.Groups["s"].Value; }
            if ((m = Is(s, "(?<s>.+)(?:,? (?:and|but)(?: only)?(?: if| when| while)?| only (?:if|when|while)| while| if) (?<app>[^,]+?) (?<n>isn'?t|is not|is) (?:already )?(?<o>open|running|closed)")).Success)
            {
                string app = App(m.Groups["app"].Value);
                if (app != null)
                {
                    bool open = m.Groups["n"].Value.ToLower() == "is" ^ m.Groups["o"].Value.ToLower() == "closed";
                    only = new Part(open ? "only_open" : "only_closed", "app", app);
                    return m.Groups["s"].Value;
                }
            }
            if ((m = Is(s, "(?<s>.+?)(?:,? (?:and|but)(?: only)?(?: if| when| while)?| while| if) (?:i'?m|i am) (?:gaming|playing(?: a game| games| something)?|in a game)")).Success) { only = new Part("only_open", "app", Words.AnyGame); return m.Groups["s"].Value; }
            return null;
        }

        static Part Sided(Part part, string word, string time)
        {
            bool after = !Words.Same(word, "before");
            part["from"] = after ? time : string.CompareOrdinal(time, "06:00") > 0 ? "00:00" : "18:00";
            part["to"] = !after ? time : string.CompareOrdinal(time, "12:00") >= 0 ? "06:00" : "00:00";
            if (part["from"] == part["to"]) part[after ? "to" : "from"] = "12:00";
            return part;
        }

        Part Trigger(string s, ref bool during)
        {
            Match m;
            string app;
            // time
            if ((m = Is(s, "every (?<n>" + Amount + " )?(?<u>" + Unit + ")")).Success) return during ? null : Every(m.Groups["n"].Value, m.Groups["u"].Value);
            if ((m = Is(s, "(?:it'?s |it is |it gets |it hits |it turns |the clock hits |the clock says |the time is )?(?:at )?(?<t>" + Clock + ")")).Success)
            {
                string at = Time(m.Groups["t"].Value);
                if (at != null && !during) return new Part("time", "at", at);
            }
            if ((m = Is(s, "(?:it'?s |it is )?(?:between|from) (?<a>" + Clock + ") (?:and|to|until|till) (?<b>" + Clock + ")")).Success)
            {
                string a = Time(m.Groups["a"].Value, m.Groups["b"].Value), b = Time(m.Groups["b"].Value);
                if (a != null && b != null) return new Part("clock", "from", a, "to", b);
            }
            if ((m = Is(s, "(?:it'?s |it is )?(?<w>after|past|before) (?<t>" + Clock + ")")).Success && Time(m.Groups["t"].Value) != null) return Sided(new Part("clock"), m.Groups["w"].Value, Time(m.Groups["t"].Value));
            if (Is(s, "(?:it'?s |it is |it gets )?(?:night|nighttime|night time|late|dark outside)").Success) return new Part("clock", "from", "22:00", "to", "06:00");

            // you and the PC
            if ((m = Is(s, "(?:i'?m |i am |i'?ve been |i have been |i go |i )?(?:away|idle|gone|afk|not here|inactive|leave)(?: from (?:my |the )?(?:pc|computer|desk|keyboard))?(?: for)?(?: (?:more than |over |at least )?(?<n>" + Amount + ") (?<u>" + Unit + "))?")).Success
                || (m = Is(s, "i (?:don'?t|do not|haven'?t|have not) (?:touch(?:ed)?|used?|move[d]?) (?:the |my )?(?:pc|computer|mouse|keyboard|anything)(?: for)?(?: (?<n>" + Amount + ") (?<u>" + Unit + "))?")).Success
                || (m = Is(s, PC + "(?:'s| is| has been) (?:idle|unused|not used)(?: for)?(?: (?<n>" + Amount + ") (?<u>" + Unit + "))?")).Success)
                return new Part("idle", "minutes", m.Groups["n"].Success ? Minutes(m.Groups["n"].Value, m.Groups["u"].Value) : "10");
            if (Is(s, "(?:i lock " + PC + "|" + PC + " (?:locks|is locked|gets locked)|i lock it)").Success) return new Part("lock");
            if (Is(s, "(?:i unlock " + PC + "|" + PC + " (?:unlocks|is unlocked|gets unlocked)|i(?:'?m| am| come| get|'ve come) back(?: (?:to|at) (?:" + PC + "|my desk))?)").Success) return during ? null : new Part("unlock");
            if (Is(s, "(?:i (?:log|sign) ?(?:in|on)(?: to| into)?(?: " + PC + ")?|i (?:turn on|start|boot|start up|boot up|switch on) " + PC + "|i turn " + PC + " on|" + PC + " (?:starts|boots|turns on|starts up|boots up|is turned on))").Success) return during ? null : new Part("starts");
            if ((m = Is(s, "(?:the |my )?battery (?:drops|is|gets|goes|falls)(?: to)?(?: (?:below|under|lower than|less than|down to))? (?<n>[0-9]{1,3}) ?(?:%|percent)")).Success) return new Part("battery", "percent", m.Groups["n"].Value);
            if (Is(s, "(?:the |my )?battery (?:is|gets|runs) (?:low|empty|out)").Success) return new Part("battery", "percent", "20");
            if (Is(s, "(?:i (?:unplug|disconnect|pull out|take out) (?:the |my )?(?:charger|power|power cable|laptop)|(?:the |my )?(?:charger|power|laptop|power cable) (?:is |gets )?(?:unplugged|disconnected|disconnects|pulled out)|(?:i'?m |it'?s )?(?:running )?on battery(?: power)?)").Success) return new Part("charger_out");
            if (Is(s, "(?:i (?:plug in|connect) (?:the |my )?(?:charger|power|power cable|laptop)|(?:the |my )?(?:charger|power|power cable|laptop) (?:is |gets )?(?:plugged in|connected|connects|charging))").Success) return new Part("charger_in");
            if (Is(s, "(?:i (?:plug in|connect|insert|put in) )?(?:a |an |my |the |any )?(?:usb|usb stick|usb drive|usb key|flash drive|thumb drive|memory stick|sd card|external drive|hard drive|external hard drive)(?: (?:is |gets )?(?:plugged in|connected|connects|inserted|shows up))?").Success) return during ? null : new Part("drive_connects");
            if ((m = Is(s, "i (?:press|hit|push|use) (?<k>.+)")).Success)
            {
                string typed = Regex.Replace(Fill(m.Groups["k"].Value), @"\s*(?:\+| and |-)\s*|\s+(?=\S+$)|(?<=\b(?:ctrl|control|alt|shift|win|windows))\s+", "+", RegexOptions.IgnoreCase);
                var keys = Keys.Parse(typed) ?? Keys.Parse(Fill(m.Groups["k"].Value));
                if (keys != null) return during ? null : new Part("keys", "keys", keys.ToString());
                if (Regex.IsMatch(typed, @"\+|^\S$")) hint = "That shortcut won't work. Use one with Ctrl, Alt or Win in it, like Ctrl+Alt+M.";
            }

            // files
            if ((m = Is(s, @"(?:a |an |any |some |new |one |another )*(?<k>[^\s,]+(?: files?)?|files?) (?:lands?|arrives?|shows? up|appears?|comes?|(?:is|gets|are|get) (?:downloaded|added|saved|put|dropped)|(?:finishes|is done|finished) downloading|downloads)(?: (?:in|into|to|on|inside) (?<f>.+?))?")).Success
                || (m = Is(s, @"i (?:download|save|get|add|drop|put) (?:a |an |any |some |new |one |another )*(?<k>[^\s,]+(?: files?)?)(?: (?:in|into|to|on|inside|from) (?<f>.+?))?")).Success)
            {
                string type = FileType(m.Groups["k"].Value);
                string folder = type == null ? null : !m.Groups["f"].Success || Is(m.Groups["f"].Value, "the (?:internet|web|browser)|my browser").Success ? "Downloads" : Folder(m.Groups["f"].Value);
                if (type != null && folder != null && !during) return new Part("file_arrives", "type", type, "folder", folder);
            }

            // headphones, networks
            if ((m = Is(s, "i(?:'?m| am)? connect(?:ed)? to (?<n>.+)")).Success && Known(m.Groups["n"].Value, names.Devices()) == null && !HeadphoneWord(m.Groups["n"].Value))
            {
                string name = Regex.Replace(Quoted(m.Groups["n"].Value) ? m.Groups["n"].Value : Regex.Replace(m.Groups["n"].Value, "^(?:the |my )", "", RegexOptions.IgnoreCase), "(?: wi-?fi| network)$", "", RegexOptions.IgnoreCase);
                if (Is(name, "wi-?fi|internet|network|a network").Success) { hint = "Say which network, like \"whenever I connect to HomeWifi\"."; return null; }
                if (Loose(name)) return null;
                name = Fill(name);
                string known = Known(name, names.Networks());
                if (known == null) notes.Add("You're not connected to a network called \"" + name + "\" right now, so check the name.");
                return new Part("network", "name", known ?? name);
            }
            if ((m = Is(s, "(?<n>.+?) (?:disconnects?|(?:is|are|gets?) (?:disconnected|unplugged|turned off))")).Success || (m = Is(s, "i (?:disconnect|unplug|take off|turn off) (?<n>.+)")).Success)
            {
                string device = DeviceName(m.Groups["n"].Value);
                if (device != null) return during ? null : new Part("device_disconnects", "device", device);
            }
            if ((m = Is(s, "(?<n>.+?) (?:connects?|(?:is|are|gets?) (?:connected|plugged in|turned on))")).Success || (m = Is(s, "i(?:'?m)? (?:connect(?:ed)?(?: to)?|plug in|put on|turn on|wear|wearing|using) (?<n>.+)")).Success)
            {
                string device = DeviceName(m.Groups["n"].Value);
                if (device != null) return new Part("device_connects", "device", device);
            }

            // apps
            if ((m = Is(s, "(?:i(?:'ve| have) been (?:playing|using|in|on|watching) |i (?:play|use|am on|am in) |i'?m (?:playing |using |on |in ))(?<a>.+?) for (?:more than |over |at least )?(?<n>" + Amount + ") (?<u>" + Unit + ")")).Success
                || (m = Is(s, "(?<a>.+?)(?:'s| has| is| was)(?: been)? (?:open|running)(?: for)? (?:more than |over |at least )?(?<n>" + Amount + ") (?<u>" + Unit + ")")).Success
                || (m = Is(s, "i(?:'ve| have) been (?<a>gaming|playing) for (?:more than |over |at least )?(?<n>" + Amount + ") (?<u>" + Unit + ")")).Success)
                return during || (app = App(m.Groups["a"].Value)) == null ? null : new Part("app_open_for", "app", app, "minutes", Minutes(m.Groups["n"].Value, m.Groups["u"].Value));
            if (Is(s, "(?:i(?:'?m| am) |i )?(?:gaming|game|in a game|playing|playing (?:a |any |some )?(?:games?|video games?))").Success) { during = true; return new Part("app_opens", "app", Words.AnyGame); }
            if ((m = Is(s, "(?<a>.+?)(?:'s| is| are) (?:open|running|on|up)")).Success || (m = Is(s, "(?:i(?:'?m| am) )(?:playing|using|in|running|watching|on) (?<a>.+)")).Success)
            {
                if ((app = App(m.Groups["a"].Value)) == null) return null;
                during = true;
                return new Part("app_opens", "app", app);
            }
            if ((m = Is(s, "(?:i |we )?(?:close|quit|exit|leave|stop playing|stop using|stop) (?<a>.+)")).Success || (m = Is(s, "(?<a>.+?) (?:closes|quits|exits|stops|ends|is closed|gets closed|isn'?t open anymore|is not open anymore)")).Success)
                return during || (app = App(m.Groups["a"].Value)) == null ? null : new Part("app_closes", "app", app);
            if ((m = Is(s, "(?:i |we )?(?:open|start|launch|run|play|fire up|boot up|start playing|start using|use)(?: up)? (?<a>.+)")).Success || (m = Is(s, "(?<a>.+?) (?:opens|starts|launches|runs|opens up|starts up|is opened|is started|is launched|gets opened)")).Success)
                return (app = App(m.Groups["a"].Value)) == null ? null : new Part("app_opens", "app", app);
            return null;
        }

        // -- actions --

        static readonly Regex joint = new Regex(@"(?:,\s*|\s+)(?:and then|then|and also|and|&|plus|also)\s+|,\s*|;\s*|\s+&\s+", RegexOptions.IgnoreCase);

        List<Part> ReadActions(string s)
        {
            s = s.Trim(' ', ',', ';');
            if (s == "") return null;
            foreach (Match m in joint.Matches(s))
            {
                if (m.Index == 0) continue;
                string left = s.Substring(0, m.Index), right = s.Substring(m.Index + m.Length);
                int before = notes.Count;
                var first = Action(left);
                var rest = first == null ? null : ReadActions(right);
                if (first != null && rest == null)
                {
                    // "mute Discord and Spotify"
                    var verb = Regex.Match(left, "^(?:mute|unmute|close|open|pause|start|launch|quit|silence) ", RegexOptions.IgnoreCase);
                    if (verb.Success && !Regex.IsMatch(right, @"^(?:it|(?:order|buy|get|make|give|do|find|search|install|print|write|record|take|sing|call (?!of )|ask|check|save|eat|i) |(?:" + string.Join("|", verbs.Select(Regex.Escape)) + @")\b)", RegexOptions.IgnoreCase)) rest = ReadActions(verb.Value + right);
                }
                if (rest != null) { rest.Insert(0, first); return rest; }
                notes.RemoveRange(before, notes.Count - before);
            }
            var only = Action(s);
            return only == null ? null : new List<Part> { only };
        }

        Part Action(string s)
        {
            s = Regex.Replace(s.Trim(' ', ','), @"^(?:(?:please|just|also|then|and|automatically|always|immediately|can you|could you|i want (?:you |it )?to|it should|you should|the pc should) )+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?: (?:please|automatically|for me|too|as well|immediately|right away|instead))+$", "", RegexOptions.IgnoreCase);
            bool file = trigger.Kind == "file_arrives";
            Match m;
            string name;

            // the file
            if (file)
            {
                const string It = "(?:it|them|that|this|(?:the |that )(?:file|zip|zip file|original|picture|image|pdf|video|song|installer|document|archive|download|original file|original zip))";
                if (Is(s, "(?:unpack|unzip|extract|uncompress)(?: " + It + ")?").Success) return new Part("unpack");
                if (Is(s, "(?:delete|trash|remove|recycle|bin|throw away|get rid of)(?: " + It + ")?(?: afterwards?)?").Success || Is(s, "(?:throw|move|put|send|drop) " + It + " (?:away|(?:to|in|into) (?:the |my )?(?:recycle bin|trash|bin|trash can))").Success) return new Part("recycle");
                if (Is(s, "open(?: up)? " + It).Success) return new Part("open_file");
                if ((m = Is(s, "(?:move|put|send|drop|save) " + It + " (?:to|in|into|inside) (?<f>.+)")).Success) { string to = Folder(m.Groups["f"].Value); return to == null ? null : new Part("move", "folder", to); }
            }

            // messages first, because they can contain anything
            if ((m = Is(s, "(?:say|speak|read out|announce) (?<t>.+?)(?: (?:out loud|aloud|loudly))?")).Success || (m = Is(s, "tell me out loud (?:to |that )?(?<t>.+)")).Success) return Message("say", m.Groups["t"].Value);
            if ((m = Is(s, "(?:show|display|pop up)(?: me)?(?: (?:a |the )?(?:message|note|reminder|pop-?up|notification)(?: (?:saying|that says|which says|with|like))?:?)? (?<t>.+)")).Success
                || (m = Is(s, "(?:tell|remind|warn|notify|alert) me(?: (?:to|that|about|with))?:? (?<t>.+)")).Success) return Message("show", m.Groups["t"].Value);
            if ((m = Is(s, "wait(?: for)? (?<n>" + Amount + ") (?<u>" + Unit + ")")).Success) return new Part("wait", "seconds", Seconds(m.Groups["n"].Value, m.Groups["u"].Value));

            // the PC
            if (Is(s, "(?:lock " + PC + "|lock)").Success) return new Part("lock_pc");
            if (Is(s, "(?:put " + PC + " to sleep|(?:make )?" + PC + " (?:go to )?sleep|send " + PC + " to sleep|sleep|go to sleep|sleep mode)").Success) return new Part("sleep_pc");
            if (Is(s, "(?:keep " + PC + " (?:awake|on|from sleeping|from going to sleep)|(?:don'?t|do not|never) (?:let " + PC + " )?(?:go to )?sleep|(?:don'?t|do not) turn off the screen|(?:stop|prevent) " + PC + " from (?:sleeping|going to sleep))").Success) return new Part("awake");
            if (Is(s, "(?:shut ?down|turn off|power off|restart|reboot|switch off|shut off|log (?:out|off)(?: of)?)(?: " + PC + ")?").Success || Is(s, "turn " + PC + " off").Success)
            { hint = "Whenever can't shut down or restart the PC, because you could lose something you didn't save. It can lock it or put it to sleep."; return null; }

            // screens and looks
            if (Is(s, "(?:black out|blackout|turn off|switch off|darken|dim|kill|blank|shut off|disable|black|make dark) " + Other).Success || Is(s, "(?:turn|switch|make|go) " + Other + " (?:off|black|dark)").Success) return new Part("dark");
            if (Is(s, "(?:turn on|switch on|bring back|enable|light up|wake up?) " + Other).Success || Is(s, "(?:turn|switch|bring) " + Other + " (?:back(?: on)?|on)").Success) return new Part("light");
            if ((m = Is(s, "(?:(?:switch|change|go|turn|set)(?: (?:windows|" + PC + "|it|everything))? (?:to |into )?|turn on |use |enable |activate |put on )(?:the )?(?<m>dark|light)(?: mode| theme)?")).Success) return new Part("theme", "mode", m.Groups["m"].Value.ToLowerInvariant());
            if (Is(s, "(?:turn off|disable|leave) dark mode").Success) return new Part("theme", "mode", "light");

            // music
            if (Is(s, "(?:pause|stop)(?: (?:the |my |any |all )?(?:music|songs?|videos?|media|playback|sound|audio|spotify|youtube|everything|whatever(?:'s| is) playing))?(?: playing)?").Success) return new Part("pause");
            if (Is(s, "(?:play|resume|continue|unpause|start|restart)(?: playing)? (?:the |my |some )?(?:music|songs?|media|playback|video)").Success || Is(s, "(?:play|resume|unpause)").Success) return new Part("play");
            if (Is(s, "(?:skip|next)(?: (?:the |this )?(?:song|track))?|(?:play |skip to )the next (?:song|track)|skip (?:a|one) (?:song|track)").Success) return new Part("next");

            // sound
            const string Sound = @"(?:(?:the |my |all |all the )?(?:(?:pc|computer|main|system|windows) )?(?:sounds?|volume|audio|speakers?|headphones|pc|computer)|everything|all|windows)";
            const string Percent = @"(?<p>\d{1,3} ?(?:%|percent)?|half|full|max|maximum|zero)";
            if (Is(s, "(?:mute|silence) " + Sound).Success || Is(s, "(?:turn off|shut off|kill) (?:the |all )?(?:sounds?|audio|volume)").Success || Is(s, "turn (?:the )?(?:sound|audio|volume) off").Success) return new Part("mute");
            if (Is(s, "unmute " + Sound).Success || Is(s, "turn (?:on )?(?:the )?(?:sound|audio|volume)(?: back)?(?: on)?").Success) return new Part("unmute");
            if (Is(s, "mute(?: it)?").Success) return trigger.Values.ContainsKey("app") && !Words.Same(trigger["app"], Words.AnyGame) ? new Part("mute_app", "app", trigger["app"]) : s.Length == 4 ? new Part("mute") : null;
            if ((m = Is(s, "(?:(?:set|turn|put|change|lower|raise|drop|bring|make)(?: up| down)? )?" + Sound + "(?: up| down)?(?: back)?(?: to| at)? " + Percent)).Success
                || (m = Is(s, "(?:set|turn|put) (?:it|the volume) (?:to|at|up to|down to) " + Percent)).Success) return Level(new Part("volume"), m.Groups["p"].Value);
            if (Is(s, "max(?: out)? (?:the )?volume").Success) return new Part("volume", "percent", "100");
            if ((m = Is(s, "(?:set|change|turn|put|lower|raise)(?: up| down)? (?:the )?volume of (?<a>.+?)(?: up| down)? (?:to|at) " + Percent)).Success
                || (m = Is(s, "(?:set|turn|put|change|lower|raise|drop|bring)(?: up| down)? (?<a>.+?)(?:'s)?(?: volume)?(?: up| down)? (?:to|at) " + Percent)).Success)
                return (name = App(m.Groups["a"].Value, true)) == null ? null : Level(new Part("app_volume", "app", name), m.Groups["p"].Value);
            if ((m = Is(s, "(?:turn|bring) down (?<a>.+)")).Success || (m = Is(s, "(?:turn|bring) (?<a>.+) down")).Success || (m = Is(s, "lower (?:the volume of )?(?<a>.+?)(?:'s volume)?")).Success)
            {
                if (Is(m.Groups["a"].Value, Sound).Success) return new Part("volume", "percent", "30");
                return (name = App(m.Groups["a"].Value, true)) == null ? null : new Part("app_volume", "app", name, "percent", "30");
            }
            if ((m = Is(s, "(?<v>mute|silence|unmute) (?<a>.+)")).Success) return (name = App(m.Groups["a"].Value, true)) == null ? null : new Part(m.Groups["v"].Value.ToLower() == "unmute" ? "unmute_app" : "mute_app", "app", name);

            // apps, last because "open" and "close" take almost anything
            if ((m = Is(s, "(?:close|quit|exit|kill|stop|shut|end)(?: down)? (?<a>.+)")).Success) return (name = App(m.Groups["a"].Value, true)) == null ? null : new Part("close", "app", name);
            if ((m = Is(s, "(?:open|start|launch|run|go to|open up|visit|load)(?: up)? (?<a>.+)")).Success) return Target(m.Groups["a"].Value);

            if (Is(s, "(?:type|click|press|email|text|message|write|post|tweet|call|order|buy|send|download|record|print|install|uninstall|rename|copy|run a command|screenshot|take a) ?.*").Success)
                hint = "Whenever can't do \"" + Short(Fill(s)) + "\" yet.";
            return null;
        }

        static Part Level(Part part, string percent)
        {
            string word = percent.ToLowerInvariant();
            int number = word == "half" ? 50 : word == "zero" ? 0 : word.StartsWith("full") || word.StartsWith("max") ? 100 : int.Parse(Regex.Match(word, @"\d+").Value);
            part["percent"] = number.ToString();
            return part;
        }

        Part Message(string kind, string text)
        {
            bool quoted = Quoted(text);
            text = Fill(text).Replace("\"", "'");
            if (text == "" || Is(text, "me|it").Success) return null;
            return new Part(kind, "text", quoted ? text : Words.Capital(text));
        }

        static readonly Dictionary<string, string> sites = new Dictionary<string, string>
        {
            { "youtube", "youtube.com" }, { "gmail", "gmail.com" }, { "google", "google.com" }, { "netflix", "netflix.com" }, { "twitch", "twitch.tv" }, { "reddit", "reddit.com" }, { "github", "github.com" },
            { "twitter", "x.com" }, { "x", "x.com" }, { "instagram", "instagram.com" }, { "tiktok", "tiktok.com" }, { "wikipedia", "wikipedia.org" }, { "claude", "claude.ai" }, { "chatgpt", "chatgpt.com" }, { "google docs", "docs.google.com" }
        };

        Part Target(string text)
        {
            string target = Fill(Quoted(text) ? text : Regex.Replace(text, "^(?:the |my )?(?:app |website |site |page |folder )?|(?: app| website| site| page)$", "", RegexOptions.IgnoreCase));
            if (Loose(text)) return null;
            string known = Quoted(text) ? names.Apps().FirstOrDefault(n => Words.Same(n, target)) : Known(target, names.Apps()) ?? Short(target, names.Apps().ToList()), site;
            if (known == null && !Quoted(text) && Regex.IsMatch(target, @"^(?:powershell|pwsh|cmd|wscript|cscript|bash|wsl|rundll32|regsvr32|mshta|python|node|curl)\b.+|\s--?\w|\s/\w\b|\bcommands?\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(target, @"^[A-Za-z]:\\"))
            {
                hint = "Whenever doesn't run commands, on purpose. It would make rules from other people dangerous.";
                return null;
            }
            if (target == "" || Is(target, "it|them|that|this").Success) return null;
            if (known != null) return new Part("open", "target", known);
            if (Words.LooksLikeSite(target) || Regex.IsMatch(target, @"^[A-Za-z]:\\")) return new Part("open", "target", target);
            if (sites.TryGetValue(target.ToLowerInvariant(), out site)) return new Part("open", "target", site);
            if (Folders.Known(target) != null) return new Part("open", "target", Folders.Known(target));
            if (!Quoted(text) && TooMuch(target)) return null;
            if (Regex.IsMatch(target, @"^\w+://") || Regex.IsMatch(target, @"^\\\\")) return null;
            notes.Add("I can't find \"" + target + "\" on this PC, so check the name.");
            return new Part("open", "target", target);
        }

        // -- names --

        static readonly Regex notAName = new Regex(@"\b(?:except|but|not|don'?t|unless|if|when|whenever|while|then|only|until|because|every|everything|always|never|or|for \d+|at \d+)\b|,", RegexOptions.IgnoreCase);

        // A condition that hangs behind a name: "Minecraft on weekends", "C:\\Stuff while Steam is open".
        static readonly Regex tail = new Regex(@"\b(?:on (?:the )?" + DayWord + @"|(?:between|from|after|before|past) (?:\d+|noon|midnight)|at night|in the (?:morning|afternoon|evening)|while|only if|only when)\b", RegexOptions.IgnoreCase);

        /// <summary>More than one name: a part in quotation marks and something behind it, or a condition.</summary>
        static bool Loose(string text) { return !Quoted(text) && (text.IndexOf('\u0001') >= 0 || tail.IsMatch(text)); }

        static bool TooMuch(string name) { return name.Split(' ').Length > 6 || notAName.IsMatch(name); }

        /// <summary>The app somebody means, written the way it's called on this PC. Null when it can't be an app.</summary>
        string App(string text, bool acting = false)
        {
            bool quoted = Quoted(text);
            if (Loose(text)) return null;
            string name = Fill(text);
            if (!quoted)
            {
                name = Regex.Replace(name, @"^(?:the |my )?(?:app |game |program )?(?!$)|(?<=.)(?:'s)? (?:app|program|window)$", "", RegexOptions.IgnoreCase).Trim();
                if (Is(name, "(?:any |a |an |some |the |my )?(?:games?|video games?|full-?screen game|gaming|something)|playing|one").Success) return Words.AnyGame;
                if (Is(name, "it|that|this|that app|the app").Success) return trigger != null && trigger.Values.ContainsKey("app") ? trigger["app"] : null;
                if (Is(name, "i|you|we|he|she|they|me|something|anything|nothing|" + PC + "|a file|an app|any app|app|a|an|the|" + Other).Success) return null;
            }
            if (name == "" || name.Length > 80) return null;
            var all = names.Apps().ToList();
            // "Minecraft" means the game, not the launcher. The same with Roblox and its Studio.
            string game = new[] { "Minecraft", "Roblox" }.FirstOrDefault(g => Words.Same(g, name));
            if (game != null && all.Any(n => n.IndexOf(game, StringComparison.OrdinalIgnoreCase) >= 0)) return game;
            string known = quoted ? all.FirstOrDefault(n => Words.Same(n, name)) : Known(name, all) ?? Short(name, all);
            if (known != null) return known;
            if (Words.LooksLikeSite(name) || !quoted && sites.ContainsKey(name.ToLowerInvariant()))
            {
                hint = acting ? "I can only do that with whole apps, not with a website. Use the name of your browser." : "I can't see which website is open, only which app. Use the name of your browser.";
                return null;
            }
            if (!quoted && Regex.IsMatch(name, @"\bor\b", RegexOptions.IgnoreCase)) hint = "One app for each rule, please. Make a second rule for the other one.";
            if (!quoted && (TooMuch(name) || joint.IsMatch(name))) return null;
            string shown = Words.Capital(name);
            string note = "I can't find an app called \"" + shown + "\" on this PC. The rule waits until there is one.";
            if (!notes.Contains(note)) notes.Add(note);
            return shown;
        }

        /// <summary>"cs2" is Counter-Strike 2, "gta v" is Grand Theft Auto V, "vs code" is Visual Studio Code.</summary>
        static string Short(string name, List<string> all)
        {
            string wanted = Apps.Plain(name);
            if (wanted == "vscode") wanted = "vsc";
            if (wanted == "gta" || wanted == "gta5") wanted = "gtav";
            if (wanted.Length < 3) return null;
            var fits = all.Where(n => string.Concat(Regex.Matches(n, @"\d+|[A-Za-z]+").Cast<Match>().Select(m => char.IsDigit(m.Value[0]) ? m.Value : m.Value.Substring(0, 1))).ToLowerInvariant() == wanted).ToList();
            return fits.Count == 1 ? fits[0] : null;
        }

        static bool HeadphoneWord(string text) { return Is(text.Trim(), "(?:the |my |any |some |a pair of |bluetooth )*(?:headphones?|headset|earphones|earbuds|ear buds|buds|head phones)").Success; }

        string DeviceName(string text)
        {
            if (HeadphoneWord(text)) return Words.Headphones;
            if (Loose(text)) return null;
            string name = Fill(Quoted(text) ? text : Regex.Replace(text, "^(?:the |my |a |any )+", "", RegexOptions.IgnoreCase));
            string known = Known(name, names.Devices());
            if (known != null) return known;
            if (Quoted(text) || Regex.IsMatch(name, @"\b(?:airpods?|buds|speakers?|headset|headphones|soundbar|monitor|tv|bose|sony|jbl|beats|galaxy|earbuds|jabra|soundcore|hyperx|logitech|razer|steelseries|corsair)\b", RegexOptions.IgnoreCase) && !TooMuch(name))
            {
                notes.Add("I don't see \"" + name + "\" in your sound devices yet. The rule waits until they connect.");
                return name;
            }
            return null;
        }

        /// <summary>Finds a name in a list: the same, then the only one that starts with it or contains it, then one with a small typo.</summary>
        public static string Known(string name, IEnumerable<string> list)
        {
            string wanted = Apps.Plain(name);
            if (wanted == "") return null;
            var all = list.Where(n => !string.IsNullOrEmpty(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var same = all.FirstOrDefault(n => Words.Same(n, name)) ?? all.FirstOrDefault(n => Apps.Plain(n) == wanted);
            if (same != null) return same;
            if (wanted.Length < 3) return null;
            var word = new Regex(@"(^|\W)" + Regex.Escape(name.Trim()) + @"($|\W)", RegexOptions.IgnoreCase);
            var words = all.Where(n => word.IsMatch(n)).ToList();
            if (words.Count > 0) return words.Count == 1 ? words[0] : words.Where(n => n.StartsWith(name, StringComparison.OrdinalIgnoreCase)).OrderBy(n => n.Length).FirstOrDefault() ?? words.OrderBy(n => n.Length).First();
            if (wanted.Length < 5) return null;
            // A different number or a plus is a different app: Portal and Portal 2, Notepad and Notepad++.
            Func<string, string> marks = n => Regex.Replace(n, @"[^\d+#]", "");
            var near = all.Where(n => marks(n) == marks(name) && Distance(Apps.Plain(n), wanted) <= (wanted.Length > 8 ? 2 : 1)).ToList();
            return near.Count == 1 ? near[0] : null;
        }

        string Folder(string text)
        {
            bool quoted = Quoted(text);
            if (Loose(text)) return null;
            string name = Fill(quoted ? text : Regex.Replace(text, @"^(?:the |my )+|(?: folder)$", "", RegexOptions.IgnoreCase));
            string known = Folders.Known(name);
            if (known != null) return known;
            if (Regex.IsMatch(name, @"^[A-Za-z]:\\")) return name.TrimEnd('\\').Length == 2 ? name : name.TrimEnd('\\');
            if (!quoted && TooMuch(name)) return null;
            hint = "I don't know the folder \"" + Short(name) + "\". Use Downloads, Desktop, Documents, Pictures, Music or Videos, or the whole path like D:\\Stuff.";
            return null;
        }

        static string FileType(string text)
        {
            if (Regex.IsMatch(text.Trim(), @"^\.[A-Za-z0-9]{1,12}(?: files?)?$")) return Regex.Match(text.ToLowerInvariant(), "[a-z0-9]+").Value;
            string word = Regex.Replace(text.Trim().ToLowerInvariant(), " files?$", "");
            if (Regex.IsMatch(word, "^(files?|something|anything|stuff|downloads?|new|things?)$")) return "";
            var also = new Dictionary<string, string>
            {
                { "image", "picture" }, { "photo", "picture" }, { "pic", "picture" }, { "movie", "video" }, { "clip", "video" }, { "music", "song" }, { "track", "song" },
                { "doc", "document" }, { "setup", "installer" }, { "archive", "zip" }
            };
            string one = word.Length > 3 && word.EndsWith("s") ? word.TrimEnd('s') : word;
            if (Words.Types.ContainsKey(one)) return one;
            if (also.ContainsKey(one)) return also[one];
            return Words.Endings.Contains(word) ? word : null;
        }

        // -- numbers, times and days --

        Part Every(string amount, string unit)
        {
            return new Part("every", "minutes", Minutes(amount.Trim() == "" ? "1" : amount.Trim(), unit));
        }

        static double Many(string amount)
        {
            switch (amount.Trim().ToLowerInvariant())
            {
                case "a": case "an": case "one": return 1;
                case "half an": case "half a": case "half": return 0.5;
                case "two": case "a couple of": return 2;
                case "three": case "a few": return 3;
                case "five": return 5;
                case "ten": return 10;
                case "fifteen": return 15;
                case "twenty": return 20;
                case "thirty": return 30;
            }
            double number;
            return double.TryParse(amount, out number) ? Math.Min(number, 100000) : 0;
        }

        static string Seconds(string amount, string unit)
        {
            char u = char.ToLowerInvariant(unit[0]);
            return ((int)(Many(amount) * (u == 'h' ? 3600 : u == 'm' ? 60 : 1))).ToString();
        }

        static string Minutes(string amount, string unit) { return (int.Parse(Seconds(amount, unit)) / 60).ToString(); }

        /// <summary>"1 AM", "13.30", "8 in the evening" and so on as 24 hour time. "from 10 to 11 pm" gives the first one the pm too.</summary>
        public static string Time(string text, string other = null)
        {
            string s = text.Trim().ToLowerInvariant().Replace(".m.", "m").Replace("a.m", "am").Replace("p.m", "pm");
            if (s == "midnight") return "00:00";
            if (s == "noon" || s == "midday") return "12:00";
            var m = Regex.Match(s, @"^(\d{1,2})(?:[:.](\d{2}))?\s*(am|pm|o'?clock)?(?: (in the morning|in the afternoon|in the evening|at night))?$");
            if (!m.Success) return null;
            int hour = int.Parse(m.Groups[1].Value), minute = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
            string half = m.Groups[3].Value, part = m.Groups[4].Value;
            if (half != "am" && half != "pm") half = part == "in the morning" ? "am" : part == "in the afternoon" || part == "in the evening" ? "pm" : part == "at night" ? (hour >= 6 && hour < 12 ? "pm" : "am") : "";
            if (half == "" && other != null && !m.Groups[2].Success)
            {
                var o = Regex.Match(other.ToLowerInvariant(), @"^(\d{1,2}).*?([ap])\.?m");
                if (o.Success) half = int.Parse(o.Groups[1].Value) % 12 > hour % 12 ? o.Groups[2].Value + "m" : o.Groups[2].Value == "a" ? "pm" : "am";
            }
            if (half != "" && hour <= 12) hour = hour % 12 + (half == "pm" ? 12 : 0);
            return hour == 24 && minute == 0 ? "00:00" : hour > 23 || minute > 59 ? null : hour.ToString("00") + ":" + minute.ToString("00");
        }

        static string ReadDays(string text)
        {
            var days = new List<string>();
            foreach (string word in Regex.Split(text.ToLowerInvariant(), @",? (?:and|or) |, ?"))
            {
                string day = Regex.Replace(word.Trim(), "^(?:the |a )", "");
                if (Regex.IsMatch(day, "^(weekdays?|workdays?|school days?)$")) days.AddRange(Words.Days.Take(5));
                else if (Regex.IsMatch(day, "^weekends?$")) days.AddRange(Words.Days.Skip(5));
                else
                {
                    string found = day.Length < 3 ? null : Words.Days.FirstOrDefault(d => day.StartsWith(d.ToLowerInvariant()));
                    if (found == null) return null;
                    days.Add(found);
                }
            }
            return Words.SortDays(days);
        }

        // -- when it doesn't work --

        string Explain(string s)
        {
            Match m;
            if (!Regex.IsMatch(s, @"\b(?:" + Start + "|" + During + @"|every|at \d+|daily)\b", RegexOptions.IgnoreCase)) return "Start with when it should happen, like \"whenever I open Minecraft, ...\".";
            if ((m = Regex.Match(s, "^(?:" + Start + "|" + During + @")\s+(?<rest>.+)$", RegexOptions.IgnoreCase)).Success)
            {
                string rest = m.Groups["rest"].Value, seen = null;
                foreach (int cut in Cuts(rest).Concat(new[] { rest.Length }))
                {
                    string left = rest.Substring(0, cut).Trim(' ', ',');
                    int before = notes.Count;
                    var rule = ReadTrigger(left, false);
                    notes.RemoveRange(before, notes.Count - before);
                    if (rule == null) continue;
                    if (cut >= rest.Length) return "I got the first part. Now add what should happen, like \", mute Discord\".";
                    seen = rest.Substring(cut).Trim(' ', ',');
                    trigger = rule.When;
                    break;
                }
                if (seen != null)
                {
                    foreach (string clause in joint.Split(seen)) if (clause.Trim() != "" && Action(clause) == null) return hint ?? "I understand when, but not \"" + Short(Fill(clause)) + "\".";
                    return "I understand when, but not \"" + Short(Fill(seen)) + "\".";
                }
                int comma = rest.IndexOf(',');
                return "I don't get when this should happen: \"" + Short(Fill(comma > 0 ? rest.Substring(0, comma) : rest)) + "\".";
            }
            return "I don't get this one yet.";
        }

        static string Short(string text) { return text.Length > 60 ? text.Substring(0, 57) + "..." : text; }

        string FixTypos(string text)
        {
            bool changed = false;
            var known = new HashSet<string>(common);
            foreach (string app in names.Apps()) foreach (string word in Regex.Split(app.ToLowerInvariant(), @"\W+")) known.Add(word);
            int inside = 0;
            string result = Regex.Replace(text ?? "", "\"|[A-Za-z']{3,}", m =>
            {
                if (m.Value == "\"") { inside ^= 1; return m.Value; }
                string word = m.Value.ToLowerInvariant();
                if (inside == 1 || known.Contains(word) || plain.Contains(word)) return m.Value;
                int allowed = word.Length > 7 ? 2 : 1;
                var near = common.Where(k => k.Length > 3 && Math.Abs(k.Length - word.Length) <= allowed).Select(k => new { Word = k, Far = Distance(k, word) }).Where(k => k.Far <= allowed).OrderBy(k => k.Far).ToList();
                if (near.Count == 0 || near.Count > 1 && near[0].Far == near[1].Far && near[0].Word.TrimEnd('s') != near[1].Word.TrimEnd('s')) return m.Value;
                changed = true;
                return near[0].Word;
            });
            return changed ? result : null;
        }

        static readonly HashSet<string> plain = new HashSet<string>(("the and for with that this from into out are was has have been can get got its it's i'm you your all any new off too not but now one two day days night late here "
            + "there them they stay stick step water drink break bed eat walk home work word like want need look long back down still hey stretch posture live love life read slow show shop card care cold cool hour four five time them then than").Split(' '));

        /// <summary>How many letters are different. Two swapped letters count as one.</summary>
        public static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            return d[a.Length, b.Length];
        }
    }
}
