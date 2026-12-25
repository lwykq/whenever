// Every trigger, condition and action there is, and how it's written. The sentence a rule is shown as can always be
// read back by Reader.cs, so sharing a rule is just copying its sentence.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Whenever
{
    public enum Group { When, Only, Do }

    public class Field
    {
        public string Name, Type, Default, After;
        public Field(string name, string type, string normal, string after) { Name = name; Type = type; Default = normal; After = after; }
    }

    public class Kind
    {
        public string Name, Label;
        public Group Group;
        public Field[] Fields = new Field[0];
        /// <summary>A trigger that starts and ends, so things can be put back.</summary>
        public bool Lasts;
        /// <summary>An action that can be put back.</summary>
        public bool Returns;
        /// <summary>An action that works on the file that just landed.</summary>
        public bool NeedsFile;
        public Func<Part, string> Say;
        /// <summary>For triggers that last: how it reads after "While", and what ends it.</summary>
        public Func<Part, string> During, Ends;

        public Part Make()
        {
            var part = new Part(Name);
            foreach (var field in Fields) part[field.Name] = field.Default;
            return part;
        }
    }

    /// <summary>A bit of the sentence. Mark says which highlighter it gets.</summary>
    public class Piece
    {
        public string Text;
        public Group? Mark;
        public Piece(string text, Group? mark) { Text = text; Mark = mark; }
    }

    public static class Words
    {
        public const string AnyGame = "any game";
        public const string Headphones = "headphones";
        public static readonly string[] Days = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        public static readonly Dictionary<string, string[]> Types = new Dictionary<string, string[]>
        {
            { "zip", new[] { "zip" } },
            { "pdf", new[] { "pdf" } },
            { "picture", new[] { "png", "jpg", "jpeg", "gif", "webp", "heic", "bmp", "avif" } },
            { "video", new[] { "mp4", "mov", "mkv", "webm", "avi", "m4v" } },
            { "song", new[] { "mp3", "wav", "flac", "m4a", "ogg", "opus", "aac" } },
            { "document", new[] { "doc", "docx", "odt", "txt", "rtf", "xls", "xlsx", "ppt", "pptx", "csv" } },
            { "installer", new[] { "exe", "msi", "msix" } }
        };

        /// <summary>Endings people write without the dot, like "a png file".</summary>
        public static readonly HashSet<string> Endings = new HashSet<string>(Types.Values.SelectMany(t => t)
            .Concat("rar 7z json xml html svg psd blend stl obj jar iso torrent apk dll py js css md epub srt ttf otf log tar gz mcpack gmd aseprite ics ods step gcode raw dng cr2 webp".Split(' ')));

        public static readonly List<Kind> All = new List<Kind>();
        static readonly Dictionary<string, Kind> byName = new Dictionary<string, Kind>();

        public static Kind Get(string name)
        {
            Kind kind;
            return name != null && byName.TryGetValue(name, out kind) ? kind : null;
        }

        static Kind Add(Group group, string name, string label, Func<Part, string> say, params Field[] fields)
        {
            var kind = new Kind { Group = group, Name = name, Label = label, Say = say, Fields = fields };
            All.Add(kind);
            byName[name] = kind;
            return kind;
        }

        static Kind Lasting(string name, string label, Func<Part, string> say, Func<Part, string> during, Func<Part, string> ends, params Field[] fields)
        {
            var kind = Add(Group.When, name, label, say, fields);
            kind.Lasts = true;
            kind.During = during;
            kind.Ends = ends;
            return kind;
        }

        static Field App(string normal) { return new Field("app", "app", normal, null); }
        static Field Number(string name, string normal, string after) { return new Field(name, "number", normal, after); }

        static Words()
        {
            // -- triggers --
            Lasting("app_opens", "an app opens", p => Quote(p["app"]) + " opens", p => Quote(p["app"]) + " is open", p => (Same(p["app"], AnyGame) ? "the game" : p["app"]) + " closes", App(""));
            Add(Group.When, "app_closes", "an app closes", p => Quote(p["app"]) + " closes", App(""));
            Add(Group.When, "app_open_for", "an app has been open for a while",
                p => Quote(p["app"]) + " has been open for " + Count(p.Number("minutes"), "minute"), App(""), Number("minutes", "60", "minutes"));
            Add(Group.When, "time", "it's a certain time", p => "it's " + p["at"], new Field("at", "time", "22:00", null));
            Lasting("clock", "it's between two times", p => "it's between " + p["from"] + " and " + p["to"],
                p => "it's between " + p["from"] + " and " + p["to"], p => "it's " + p["to"],
                new Field("from", "time", "22:00", "and"), new Field("to", "time", "07:00", null));
            Add(Group.When, "every", "every few minutes", p => "every " + Count(p.Number("minutes"), "minute"), Number("minutes", "45", "minutes"));
            Add(Group.When, "file_arrives", "a file lands in a folder",
                p => TypeName(p["type"]) + " lands in " + Quote(p["folder"]), new Field("type", "type", "", "in"), new Field("folder", "folder", "Downloads", null));
            Lasting("device_connects", "headphones or speakers connect", p => Device(p["device"], true) + (Many(p["device"]) ? " connect" : " connects"),
                p => Device(p["device"], true) + (Many(p["device"]) ? " are connected" : " is connected"),
                p => Device(p["device"]) + (Many(p["device"]) ? " disconnect" : " disconnects"), new Field("device", "device", Headphones, null));
            Add(Group.When, "device_disconnects", "headphones or speakers disconnect",
                p => Device(p["device"], true) + (Many(p["device"]) ? " disconnect" : " disconnects"), new Field("device", "device", Headphones, null));
            Add(Group.When, "drive_connects", "a USB drive is plugged in", p => "a USB drive is plugged in");
            Lasting("idle", "you're away from the PC", p => "I'm away for " + Count(p.Number("minutes"), "minute"),
                p => "I'm away for " + Count(p.Number("minutes"), "minute"), p => "you're back", Number("minutes", "10", "minutes"));
            Lasting("lock", "you lock the PC", p => "I lock the PC", p => "the PC is locked", p => "you unlock the PC");
            Add(Group.When, "unlock", "you unlock the PC", p => "I unlock the PC");
            Add(Group.When, "starts", "you log in to Windows", p => "I log in to Windows");
            Lasting("battery", "the battery gets low", p => "the battery drops below " + p["percent"] + "%",
                p => "the battery is below " + p["percent"] + "%", p => "the battery is at " + p["percent"] + "% again", Number("percent", "20", "%"));
            Lasting("charger_out", "the charger is unplugged", p => "the charger is unplugged", p => "the charger is unplugged", p => "the charger is back in");
            Lasting("charger_in", "the charger is plugged in", p => "the charger is plugged in", p => "the charger is plugged in", p => "the charger is unplugged");
            Lasting("network", "you connect to a network", p => "I connect to " + Quote(p["name"]), p => "I'm connected to " + Quote(p["name"]),
                p => "you leave " + p["name"], new Field("name", "network", "", null));
            Add(Group.When, "keys", "you press a shortcut", p => "I press " + p["keys"], new Field("keys", "keys", "Ctrl+Alt+M", null));

            // -- conditions --
            Add(Group.Only, "only_days", "only on some days", p => "on " + DayNames(p["days"]), new Field("days", "days", "Mon,Tue,Wed,Thu,Fri", null));
            Add(Group.Only, "only_between", "only between two times", p => "between " + p["from"] + " and " + p["to"],
                new Field("from", "time", "22:00", "and"), new Field("to", "time", "06:00", null));
            Add(Group.Only, "only_open", "only while an app is open", p => "while " + Quote(p["app"]) + " is open", App(""));
            Add(Group.Only, "only_closed", "only while an app is closed", p => "while " + Quote(p["app"]) + " is closed", App(""));

            // -- actions --
            Add(Group.Do, "mute_app", "mute an app", p => "mute " + Quote(p["app"]), App("")).Returns = true;
            Add(Group.Do, "unmute_app", "unmute an app", p => "unmute " + Quote(p["app"]), App("")).Returns = true;
            Add(Group.Do, "app_volume", "set the volume of an app", p => "set " + Quote(p["app"]) + " to " + p["percent"] + "%", App(""), Number("percent", "30", "%")).Returns = true;
            Add(Group.Do, "volume", "set the PC volume", p => "set the volume to " + p["percent"] + "%", Number("percent", "30", "%")).Returns = true;
            Add(Group.Do, "mute", "mute the PC", p => "mute the PC").Returns = true;
            Add(Group.Do, "unmute", "unmute the PC", p => "unmute the PC").Returns = true;
            Add(Group.Do, "pause", "pause the music", p => "pause the music").Returns = true;
            Add(Group.Do, "play", "play the music", p => "play the music");
            Add(Group.Do, "next", "skip the song", p => "skip the song");
            Add(Group.Do, "dark", "black out the other screens", p => "black out the other screens").Returns = true;
            Add(Group.Do, "light", "bring the other screens back", p => "bring the other screens back");
            Add(Group.Do, "theme", "switch dark or light mode", p => "switch to " + p["mode"] + " mode", new Field("mode", "mode", "dark", null)).Returns = true;
            Add(Group.Do, "awake", "keep the PC awake", p => "keep the PC awake").Returns = true;
            Add(Group.Do, "open", "open an app or website", p => "open " + Quote(p["target"]), new Field("target", "target", "", null));
            Add(Group.Do, "close", "close an app", p => "close " + Quote(p["app"]), App(""));
            Add(Group.Do, "show", "show a message", p => "show " + InQuotes(p["text"]), new Field("text", "text", "", null));
            Add(Group.Do, "say", "say something out loud", p => "say " + InQuotes(p["text"]) + " out loud", new Field("text", "text", "", null));
            Add(Group.Do, "unpack", "unpack the zip", p => "unpack it").NeedsFile = true;
            Add(Group.Do, "move", "move the file to a folder", p => "move it to " + Quote(p["folder"]), new Field("folder", "folder", "Documents", null)).NeedsFile = true;
            Add(Group.Do, "recycle", "put the file in the Recycle Bin", p => "move it to the Recycle Bin").NeedsFile = true;
            Add(Group.Do, "open_file", "open the file", p => "open it").NeedsFile = true;
            Add(Group.Do, "lock_pc", "lock the PC", p => "lock the PC");
            Add(Group.Do, "sleep_pc", "put the PC to sleep", p => "put the PC to sleep");
            Add(Group.Do, "wait", "wait a bit", p => "wait " + Count(p.Number("seconds"), "second"), Number("seconds", "10", "seconds"));
        }

        // -- a rule as a sentence --

        public static List<Piece> Sentence(Rule rule)
        {
            var pieces = new List<Piece>();
            var when = Get(rule.When.Kind);
            string said = rule.Back && when.During != null ? when.During(rule.When) : when.Say(rule.When);
            if (rule.When.Kind == "every") pieces.Add(new Piece("E" + said.Substring(1), Group.When));
            else
            {
                pieces.Add(new Piece(rule.Back ? "While " : "Whenever ", null));
                pieces.Add(new Piece(said, Group.When));
            }
            foreach (var only in rule.Only)
            {
                pieces.Add(new Piece(" ", null));
                pieces.Add(new Piece(Get(only.Kind).Say(only), Group.Only));
            }
            for (int i = 0; i < rule.Do.Count; i++)
            {
                pieces.Add(new Piece(i == 0 || i < rule.Do.Count - 1 ? ", " : rule.Do.Count == 2 ? " and " : ", and ", null));
                pieces.Add(new Piece(Get(rule.Do[i].Kind).Say(rule.Do[i]), Group.Do));
            }
            pieces.Add(new Piece(".", null));
            return pieces;
        }

        public static string Plain(Rule rule) { return string.Concat(Sentence(rule).Select(p => p.Text)); }

        /// <summary>What still has to be filled in or can't work, in plain words. Null when the rule is fine.</summary>
        public static string Problem(Rule rule)
        {
            if (rule.When == null) return "Pick when it should happen.";
            if (rule.Do.Count == 0) return "Pick at least one thing to do.";
            foreach (var part in new[] { rule.When }.Concat(rule.Only).Concat(rule.Do))
            {
                var kind = Get(part.Kind);
                if (kind == null) return "There's a part in this rule that I don't know.";
                foreach (var field in kind.Fields)
                {
                    string value = part[field.Name].Trim();
                    switch (field.Type)
                    {
                        case "number":
                            int number;
                            if (!int.TryParse(value, out number)) return "Put a number in \"" + kind.Label + "\".";
                            if (field.Name == "percent" && (number < 0 || number > 100)) return "The percent has to be between 0 and 100.";
                            if (field.Name == "minutes" && (number < 1 || number > 1440)) return "The minutes have to be between 1 and 1440.";
                            if (field.Name == "seconds" && (number < 1 || number > 3600)) return "The seconds have to be between 1 and 3600.";
                            break;
                        case "time":
                            if (!Regex.IsMatch(value, "^([01][0-9]|2[0-3]):[0-5][0-9]$")) return "Write times like 22:00.";
                            break;
                        case "type":
                            if (value != "" && !Regex.IsMatch(value, "^[a-z0-9]{1,12}$")) return "Write the kind of file like zip, pdf or png.";
                            break;
                        case "days":
                            if (value == "" || value.Split(',').Any(d => !Days.Contains(d))) return "Pick at least one day.";
                            break;
                        case "mode":
                            if (value != "dark" && value != "light") return "Pick dark or light.";
                            break;
                        case "keys":
                            if (Keys.Parse(value) == null) return "Press a shortcut with Ctrl, Alt or Win in it, like Ctrl+Alt+M.";
                            break;
                        default:
                            if (value == "") return "Something is missing in \"" + kind.Label + "\".";
                            if (value.Length > 300) return "That's too long in \"" + kind.Label + "\".";
                            if (value.IndexOfAny(new[] { '"', '\n', '\r' }) >= 0) return "Leave out the quotation marks in \"" + kind.Label + "\".";
                            break;
                    }
                }
                if (kind.NeedsFile && rule.When.Kind != "file_arrives")
                    return "\"" + Capital(kind.Label) + "\" only works when a file lands in a folder.";
                if ((part.Kind == "clock" || part.Kind == "only_between") && part["from"] == part["to"]) return "The two times are the same.";
                if (part.Kind == "close" && Same(part["app"], AnyGame)) return "Say which app to close.";
                if ((part.Kind == "mute_app" || part.Kind == "unmute_app" || part.Kind == "app_volume") && Same(part["app"], AnyGame)) return "Say which app to turn down.";
            }
            int gone = rule.Do.FindIndex(d => d.Kind == "move" || d.Kind == "recycle");
            if (gone >= 0 && rule.Do.Skip(gone + 1).Any(d => Get(d.Kind).NeedsFile)) return "After the file is moved or deleted, nothing else can use it. Put that last.";
            if (rule.When.Kind == "app_opens" && rule.Do.Any(d => d.Kind == "close" && Same(d["app"], rule.When["app"])) && rule.Back) return "This would close the app and wait for it at the same time.";
            return null;
        }

        // -- helpers --

        public static bool Same(string a, string b) { return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase); }
        public static string Capital(string text) { return string.IsNullOrEmpty(text) ? "" : char.ToUpper(text[0]) + text.Substring(1); }
        public static string Count(int number, string word) { return number + " " + word + (number == 1 ? "" : "s"); }
        static string InQuotes(string text) { return "\"" + text + "\""; }

        /// <summary>Names with commas or little words in them get quotation marks, so the sentence can't be read wrong.</summary>
        public static string Quote(string name)
        {
            return (Regex.IsMatch(name, @"[,;&%.]|^(a|an|the|my|it|i|up)\b|\b(and|then|while|on|between|before|after|when|whenever|opens?|closes?|closed|is|are|has|for|to|in|at|every|until|out|lands?|connects?|disconnects?|volume|file|folder|or|plus|also|except|but|not|don'?t|unless|if|only|because|every|everything|always|never)\b", RegexOptions.IgnoreCase) || name.Split(' ').Length > 6)
                && !Regex.IsMatch(name, @"^[A-Za-z]:\\[^,;&\s]*$") && !LooksLikeSite(name) ? InQuotes(name) : name;
        }

        public static bool LooksLikeSite(string text)
        {
            return Regex.IsMatch(text, @"^(https?://)?([a-z0-9-]+\.)+[a-z]{2,}(:\d+)?(/[^\s,""]*)?$", RegexOptions.IgnoreCase)
                && !Regex.IsMatch(text, @"^[^/]+\.(exe|bat|cmd|msi|ps1|vbs|js|lnk|scr|zip|pdf|txt|png|jpg)$", RegexOptions.IgnoreCase);
        }

        static string Device(string device, bool quote = false) { return Same(device, Headphones) ? "my headphones" : quote ? Quote(device) : device; }
        static bool Many(string device) { return Same(device, Headphones); }

        public static string TypeName(string type)
        {
            if (type == "") return "a file";
            string name = type == "pdf" ? "PDF" : type;
            if (!Types.ContainsKey(type)) name = (Endings.Contains(type) ? "" : ".") + name + " file";
            return ("aeiou".IndexOf(name[0]) >= 0 ? "an " : "a ") + name;
        }

        public static string DayNames(string days)
        {
            if (days == "Mon,Tue,Wed,Thu,Fri") return "weekdays";
            if (days == "Sat,Sun") return "weekends";
            var full = new Dictionary<string, string> { { "Mon", "Mondays" }, { "Tue", "Tuesdays" }, { "Wed", "Wednesdays" }, { "Thu", "Thursdays" }, { "Fri", "Fridays" }, { "Sat", "Saturdays" }, { "Sun", "Sundays" } };
            var names = days.Split(',').Where(full.ContainsKey).Select(d => full[d]).ToList();
            return string.Join(" and ", names);
        }

        public static string SortDays(IEnumerable<string> days) { return string.Join(",", Days.Where(days.Contains)); }

        /// <summary>One line for under the sentence, for example "Puts it back when Minecraft closes."</summary>
        public static string Afterwards(Rule rule)
        {
            if (!rule.Back) return "";
            return "Puts it back when " + Get(rule.When.Kind).Ends(rule.When) + (rule.Only.Count > 0 ? ", or when the rest stops being true." : ".");
        }
    }

    /// <summary>Shortcuts like Ctrl+Alt+M.</summary>
    public class Keys
    {
        public uint Modifiers, Key;
        static readonly Dictionary<string, uint> special = new Dictionary<string, uint>
        {
            { "Space", 0x20 }, { "Enter", 0x0D }, { "Home", 0x24 }, { "End", 0x23 }, { "PageUp", 0x21 }, { "PageDown", 0x22 }, { "Insert", 0x2D }, { "Delete", 0x2E },
            { "Up", 0x26 }, { "Down", 0x28 }, { "Left", 0x25 }, { "Right", 0x27 }, { "Pause", 0x13 }
        };

        /// <summary>Null when it isn't a shortcut that is safe to take, like a plain letter.</summary>
        public static Keys Parse(string text)
        {
            var keys = new Keys();
            foreach (string part in (text ?? "").Split('+').Select(p => p.Trim()))
            {
                string found;
                switch (part.ToLowerInvariant())
                {
                    case "alt": keys.Modifiers |= 1; continue;
                    case "ctrl": case "control": keys.Modifiers |= 2; continue;
                    case "shift": keys.Modifiers |= 4; continue;
                    case "win": case "windows": keys.Modifiers |= 8; continue;
                }
                if (keys.Key != 0) return null;
                int number;
                if (Regex.IsMatch(part, "^[A-Za-z0-9]$")) keys.Key = char.ToUpperInvariant(part[0]);
                else if (Regex.IsMatch(part, "^[Ff][0-9]{1,2}$") && int.TryParse(part.Substring(1), out number) && number >= 1 && number <= 24) keys.Key = (uint)(0x6F + number);
                else if ((found = special.Keys.FirstOrDefault(k => Words.Same(k, part.Replace(" ", "")))) != null) keys.Key = special[found];
                else return null;
            }
            bool function = keys.Key >= 0x70 && keys.Key <= 0x87;
            return keys.Key != 0 && ((keys.Modifiers & ~4u) != 0 || function) ? keys : null;
        }

        /// <summary>Always written the same way: Ctrl+Alt+Shift+Win+Key.</summary>
        public override string ToString()
        {
            string name = Key >= 0x70 && Key <= 0x87 ? "F" + (Key - 0x6F) : special.ContainsValue(Key) ? special.First(p => p.Value == Key).Key : ((char)Key).ToString();
            return ((Modifiers & 2) != 0 ? "Ctrl+" : "") + ((Modifiers & 1) != 0 ? "Alt+" : "") + ((Modifiers & 4) != 0 ? "Shift+" : "") + ((Modifiers & 8) != 0 ? "Win+" : "") + name;
        }
    }
}
