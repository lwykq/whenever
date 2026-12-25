using System;
using System.Collections.Generic;
using System.Linq;
using Whenever;

namespace Tests
{
    static class ReaderTests
    {
        static readonly string[] apps = { "Discord", "Spotify", "Minecraft", "Minecraft Launcher", "Roblox", "Roblox Studio", "Steam", "Google Chrome", "Blender", "OBS Studio", "Visual Studio Code", "Counter-Strike 2", "Microsoft Edge", "Notepad", "Epic Games Launcher", "VLC media player", "Adobe Photoshop 2026", "Fortnite", "VALORANT", "Grand Theft Auto V", "Rocket League", "Paint", "Calculator", "Firefox", "WhatsApp", "Zoom Workplace", "Among Us", "Tom Clancy's Rainbow Six Siege" };
        static readonly string[] devices = { "Headphones (WH-1000XM5)", "Speakers (Realtek Audio)", "AirPods Pro" };
        static readonly string[] networks = { "HomeWifi", "School" };

        public static Reader Make() { return new Reader(new Names { Apps = () => apps, Devices = () => devices, Networks = () => networks }); }

        // What somebody types, and the sentence it has to become.
        static readonly string[,] good =
        {
            { "whenever I open Minecraft, mute Discord", "Whenever Minecraft opens, mute Discord." },
            { "whenever i open minecraft mute discord", "Whenever Minecraft opens, mute Discord." },
            { "When Minecraft opens, mute Discord and turn off my second screen", "Whenever Minecraft opens, mute Discord and black out the other screens." },
            { "Whenever I open Minecraft, mute Discord and turn off my second screen.", "Whenever Minecraft opens, mute Discord and black out the other screens." },
            { "if i start roblox then set the volume to 40", "Whenever Roblox opens, set the volume to 40%." },
            { "mute discord when i open minecraft", "Whenever Minecraft opens, mute Discord." },
            { "mute discord while minecraft is open", "While Minecraft is open, mute Discord." },
            { "while I'm playing minecraft, mute discord", "While Minecraft is open, mute Discord." },
            { "while i play roblox mute discord and spotify", "While Roblox is open, mute Discord and mute Spotify." },
            { "while im gaming, black out the other screens", "While any game is open, black out the other screens." },
            { "while I'm gaming, turn off my other monitors", "While any game is open, black out the other screens." },
            { "when i close steam, open spotify", "Whenever Steam closes, open Spotify." },
            { "whenever chrome closes pause the music", "Whenever Google Chrome closes, pause the music." },
            { "whenever a zip lands in Downloads, unpack it", "Whenever a zip lands in Downloads, unpack it." },
            { "whenever i download a zip, unzip it and delete the zip", "Whenever a zip lands in Downloads, unpack it and move it to the Recycle Bin." },
            { "when a pdf lands in downloads move it to documents", "Whenever a PDF lands in Downloads, move it to Documents." },
            { "whenever a picture is saved to my desktop, move it to pictures", "Whenever a picture lands in Desktop, move it to Pictures." },
            { "when i download a file open it", "Whenever a file lands in Downloads, open it." },
            { "whenever a .png lands in Downloads, move it to Pictures", "Whenever a png file lands in Downloads, move it to Pictures." },
            { "whenever my headphones disconnect, pause the music", "Whenever my headphones disconnect, pause the music." },
            { "when i unplug my headphones pause the music", "Whenever my headphones disconnect, pause the music." },
            { "when I connect my headphones, set the volume to 30%", "Whenever my headphones connect, set the volume to 30%." },
            { "whenever my airpods connect, open spotify", "Whenever AirPods Pro connects, open Spotify." },
            { "every 45 minutes, remind me to drink water", "Every 45 minutes, show \"Drink water\"." },
            { "every hour tell me to stand up", "Every 60 minutes, show \"Stand up\"." },
            { "every 2 hours, say \"take a break\" out loud", "Every 120 minutes, say \"take a break\" out loud." },
            { "every half hour remind me to look out of the window", "Every 30 minutes, show \"Look out of the window\"." },
            { "at 10pm switch to dark mode", "Whenever it's 22:00, switch to dark mode." },
            { "every day at 7 am, switch to light mode", "Whenever it's 07:00, switch to light mode." },
            { "whenever it's 22:30, lock the pc", "Whenever it's 22:30, lock the PC." },
            { "at midnight, tell me to go to bed", "Whenever it's 00:00, show \"Go to bed\"." },
            { "on weekdays at 8:15 open chrome", "Whenever it's 08:15 on weekdays, open Google Chrome." },
            { "every monday at 9 open discord", "Whenever it's 09:00 on Mondays, open Discord." },
            { "whenever it's 22:00 on weekdays, say \"Homework\" out loud", "Whenever it's 22:00 on weekdays, say \"Homework\" out loud." },
            { "while it's between 8pm and 7am, switch to dark mode", "While it's between 20:00 and 07:00, switch to dark mode." },
            { "whenever I'm still gaming at 1 AM, tell me to go to bed", "Whenever it's 01:00 while any game is open, show \"Go to bed\"." },
            { "if i'm away for 10 minutes, lock the pc", "Whenever I'm away for 10 minutes, lock the PC." },
            { "when i lock my pc, pause the music", "Whenever I lock the PC, pause the music." },
            { "while the pc is locked, mute the pc", "While the PC is locked, mute the PC." },
            { "when i unlock my computer open spotify", "Whenever I unlock the PC, open Spotify." },
            { "when windows starts, open discord and steam", "Whenever I log in to Windows, open Discord and open Steam." },
            { "whenever i turn on my pc, open spotify", "Whenever I log in to Windows, open Spotify." },
            { "when the battery is below 20%, switch to dark mode", "Whenever the battery drops below 20%, switch to dark mode." },
            { "when my battery gets under 15 percent tell me to plug it in", "Whenever the battery drops below 15%, show \"Plug it in\"." },
            { "when i unplug the charger, switch to dark mode", "Whenever the charger is unplugged, switch to dark mode." },
            { "while the charger is plugged in, keep the pc awake", "While the charger is plugged in, keep the PC awake." },
            { "whenever I connect to HomeWifi, unmute the pc", "Whenever I connect to HomeWifi, unmute the PC." },
            { "whenever i connect to school, mute the pc", "Whenever I connect to School, mute the PC." },
            { "when i plug in a usb stick, show \"Hi\"", "Whenever a USB drive is plugged in, show \"Hi\"." },
            { "whenever i press ctrl+alt+m, mute discord", "Whenever I press Ctrl+Alt+M, mute Discord." },
            { "when i press ctrl alt d open discord", "Whenever I press Ctrl+Alt+D, open Discord." },
            { "while blender is open, keep the pc awake", "While Blender is open, keep the PC awake." },
            { "while blender is running dont let the pc sleep", "While Blender is open, keep the PC awake." },
            { "whenever Minecraft has been open for 2 hours, tell me to take a break", "Whenever Minecraft has been open for 120 minutes, show \"Take a break\"." },
            { "when i've been playing roblox for 90 minutes tell me to take a break", "Whenever Roblox has been open for 90 minutes, show \"Take a break\"." },
            { "whenever I open Minecraft on weekends, open spotify", "Whenever Minecraft opens on weekends, open Spotify." },
            { "whenever i open steam between 22:00 and 6:00, show \"Go to bed\"", "Whenever Steam opens between 22:00 and 06:00, show \"Go to bed\"." },
            { "whenever discord opens while minecraft is open, mute discord", "Whenever Discord opens while Minecraft is open, mute Discord." },
            { "whenever i open youtube.com, mute spotify", null },
            { "whenever i open obs, open youtube.com and twitch.tv", "Whenever OBS Studio opens, open youtube.com and open twitch.tv." },
            { "whenever I open obs, mute discord, pause the music and switch to dark mode", "Whenever OBS Studio opens, mute Discord, pause the music, and switch to dark mode." },
            { "whenever i open vs code turn spotify down to 20%", "Whenever Visual Studio Code opens, set Spotify to 20%." },
            { "when i open valorant close chrome and discord", "Whenever VALORANT opens, close Google Chrome and close Discord." },
            { "whenever i open minceraft, mute discrod", "Whenever Minecraft opens, mute Discord." },
            { "wehnever i open minecraft, mute discord", "Whenever Minecraft opens, mute Discord." },
            { "whenever i open \"Among Us\", mute discord", "Whenever Among Us opens, mute Discord." },
            { "whenever I open cs2, set discord to 50%", "Whenever Counter-Strike 2 opens, set Discord to 50%." },
            { "when gta v opens, mute the pc", "Whenever Grand Theft Auto V opens, mute the PC." },
            { "whenever photoshop opens, set the volume to 10%, wait 5 seconds and play the music", "Whenever Adobe Photoshop 2026 opens, set the volume to 10%, wait 5 seconds, and play the music." },
            { "whenever i press f9, skip the song", "Whenever I press F9, skip the song." },
            { "whenever rainbow six siege opens, mute discord", "Whenever Tom Clancy's Rainbow Six Siege opens, mute Discord." },
            { "please mute discord whenever i open minecraft", "Whenever Minecraft opens, mute Discord." },
            { "whenever i open minecraft, please mute discord for me", "Whenever Minecraft opens, mute Discord." },
            { "as soon as i open minecraft can you mute discord", "Whenever Minecraft opens, mute Discord." },
            { "whenever I open Minecraft, mute Discord. When I close it, unmute it again.", "While Minecraft is open, mute Discord." },
            { "mute discord when i open minecraft and unmute it when i close it", "While Minecraft is open, mute Discord." },
            { "whenever a zip lands in C:\\Users\\Public\\Stuff, unpack it", "Whenever a zip lands in C:\\Users\\Public\\Stuff, unpack it." },
            { "whenever it's noon, open whatsapp", "Whenever it's 12:00, open WhatsApp." },
            { "whenever i get back to my pc, play the music", "Whenever I unlock the PC, play the music." },
            { "whenever a song lands in downloads, move it to music", "Whenever a song lands in Downloads, move it to Music." },
            { "whenever I open Minecraft, say \"Mute Discord, and have fun\" out loud", "Whenever Minecraft opens, say \"Mute Discord, and have fun\" out loud." },
            { "WHENEVER I OPEN MINECRAFT, MUTE DISCORD!!!", "Whenever Minecraft opens, mute Discord." },
            { "", null }, { "hello", null }, { "mute discord", null }, { "whenever i open minecraft", null }, { "whenever", null }, { ",", null }, { "whenever , mute discord", null },
            { "whenever i open minecraft, shut down the pc", null },
            { "whenever i open minecraft, delete system32", null },
            { "whenever a zip lands in downloads, delete my documents", null },
            { "whenever i open minecraft, unpack it", null },
            { "whenever i get an email, show a message", null },
            { "whenever mom calls, pause the music", null },
            { "whenever i open minecraft, run powershell -c rm -rf", null },
            { "whenever it rains, close the window", null },
            { "whenever i open minecraft, mute discord and order a pizza", null },
            { "whenever i open minecraft and discord closes, pause the music", null },
            { "whenever i open minecraft or roblox, mute discord", null },
            { "whenever i press m, mute discord", null },
            { "whenever it's 25:00, lock the pc", null },
            { "whenever i open minecraft, set the volume to 300%", null },
            { "every 0 minutes, show \"hi\"", null },
            { "whenever i open minecraft, don't mute discord", null },
            { "whenever i don't open minecraft, mute discord", null },
            { "whenever i open minecraft, mute everyone except my friends on discord", null },
            { "whenever i open minecraft, turn off the lights in my room", null },
            { "whenever i open youtube, mute spotify", null },
            { "every 30 minutes while minecraft is open, tell me to look away", "Every 30 minutes while Minecraft is open, show \"Look away\"." },
            { "whenever a .sketch file lands in downloads, move it to documents", "Whenever a .sketch file lands in Downloads, move it to Documents." },
            { "whenever i open minecraft, open cmd /c format c:", null },
            { "whenever i open minecraft, mute discord and call of duty", "Whenever Minecraft opens, mute Discord and mute Call of duty." },
            { "whenever i open minecraft, open spotify. when i close it, lock the pc", null },
            { "whenever i open minecraft on weekdays between 4pm and 6pm, show \"Homework first\"", "Whenever Minecraft opens on weekdays between 16:00 and 18:00, show \"Homework first\"." },
            { "While I'm gaming, mute Discord and black out the other screens", "While any game is open, mute Discord and black out the other screens." }
        };

        public static void All()
        {
            var reader = Make();
            for (int i = 0; i < good.GetLength(0); i++)
            {
                var reading = reader.Read(good[i, 0]);
                Run.Same(reading.Rule == null ? null : Words.Plain(reading.Rule), good[i, 1], "\"" + good[i, 0] + "\"" + (reading.Rule == null ? "  (says: " + reading.Problem + ")" : ""));
                if (reading.Rule == null) Run.True(!string.IsNullOrWhiteSpace(reading.Problem), "says why: " + good[i, 0]);
            }
            foreach (var made in Ready.Made)
            {
                var rule = reader.Read(made[1]).Rule;
                Run.Same(rule == null ? null : Words.Plain(rule), made[1], "ready-made");
            }
            foreach (string example in Ready.Examples) Run.True(reader.Read(example).Rule != null, "example: " + example + "  (" + reader.Read(example).Problem + ")");
        }

        // Every thread has its own, so the tests can use all of the processor and still always do the same.
        [ThreadStatic] static Random random;
        static T Pick<T>(IList<T> list) { return list[random.Next(list.Count)]; }

        static readonly string[] odd = { "Discord", "Spotify", "Minecraft", "Among Us", "Counter-Strike 2", "Paint", "Calculator", "Tom Clancy's Rainbow Six Siege", "Notepad++", "7-Zip", "Up", "The Forest", "Don't Starve Together", "It Takes Two", "A Way Out", "Hello, Neighbor", "Tom & Jerry", "Before Your Eyes", "Plants vs. Zombies", "Open Office", "Close Combat", "While True: learn()", "Portal 2", "Half-Life", "Paint 3D", "Bilibili 哔哩哔哩", "Müller Player", "2048", "On Air", "Mute Me", "File Pilot", "Windows Terminal", "Music", "Every Day", "At Night", "Set", "Volume Mixer", "Dark", "Wait", "PC Building Simulator", "100% Orange Juice" };
        static readonly string[] sayings = { "Go to bed", "Drink water", "Stop. Now, please", "It's late and you know it", "whenever, wherever", "50% done!", "Take a break, then go on", "mute Discord", "Ümläuts & 日本語", "a", "5", "open it", "while" };
        static readonly string[] folders = { "Downloads", "Desktop", "Documents", "Pictures", "Music", "Videos", "C:\\Stuff", "D:\\My Files\\Old, but good", "C:\\Users\\Public\\This and that" };

        static string Value(Field field, string kind)
        {
            switch (field.Type)
            {
                case "app": return kind.StartsWith("app_") && kind != "app_volume" || kind.StartsWith("only_") ? random.Next(6) == 0 ? Words.AnyGame : Pick(odd) : Pick(odd);
                case "target": return random.Next(3) == 0 ? Pick(new[] { "youtube.com", "https://example.com/a?b=c&d=1", "twitch.tv/someone" }) : Pick(odd);
                case "number": return (field.Name == "percent" ? random.Next(0, 101) : field.Name == "seconds" ? random.Next(1, 3600) : random.Next(1, 1440)).ToString();
                case "time": return random.Next(24).ToString("00") + ":" + random.Next(60).ToString("00");
                case "type": return Pick(new[] { "", "zip", "pdf", "picture", "video", "song", "document", "installer", "png", "blend", "exe", "7z", "ods", "sketch", "f3d" });
                case "folder": return Pick(folders);
                case "device": return Pick(new[] { Words.Headphones, "AirPods Pro", "Headphones (WH-1000XM5)", "Speakers (Realtek Audio)", "LG TV", "Tom's Buds" });
                case "network": return Pick(new[] { "HomeWifi", "School", "FRITZ!Box 7590", "Tom and Anna", "Pretty Fly for a WiFi", "5G" });
                case "text": return Pick(sayings);
                case "mode": return Pick(new[] { "dark", "light" });
                case "days": return Words.SortDays(Words.Days.Where(d => random.Next(2) == 0).Concat(new[] { Pick(Words.Days) }));
                case "keys": return Pick(new[] { "Ctrl+Alt+M", "Ctrl+Shift+F5", "Win+J", "F9", "Ctrl+Alt+Shift+Win+PageUp", "Alt+Space", "Ctrl+1" });
            }
            throw new Exception(field.Type);
        }

        static Part Random(Group group, bool file)
        {
            var kind = Pick(Words.All.Where(k => k.Group == group && (file || !k.NeedsFile)).ToList());
            var part = new Part(kind.Name);
            foreach (var field in kind.Fields) part[field.Name] = Value(field, kind.Name);
            return part;
        }

        public static Rule RandomRule()
        {
            if (random == null) random = new Random(1);
            while (true)
            {
                var rule = new Rule { When = Random(Group.When, false), Back = random.Next(2) == 0 };
                for (int i = random.Next(6) - 3; i > 0; i--) { var only = Random(Group.Only, false); if (!rule.Only.Any(o => o.Kind == only.Kind)) rule.Only.Add(only); }
                for (int i = random.Next(1, 5); i > 0; i--) rule.Do.Add(Random(Group.Do, rule.When.Kind == "file_arrives"));
                if (Words.Problem(rule.Tidy()) == null) return rule;
            }
        }

        /// <summary>Cuts the work into pieces and gives every piece its own reader and its own random numbers.</summary>
        static void Split(int pieces, Action<int> work) { System.Threading.Tasks.Parallel.For(0, pieces, i => { random = new Random(1000 + i); work(i); }); }

        /// <summary>The sentence a rule is shown as has to give exactly the same rule again. Sharing depends on it.</summary>
        public static void BackAndForth()
        {
            int wrong = 0;
            Split(100, piece =>
            {
                Reader reader = Make(), bare = new Reader(new Names());
                for (int i = 0; i < 200; i++)
                {
                    var rule = RandomRule();
                    string plain = Words.Plain(rule);
                    foreach (var one in new[] { reader, bare })
                    {
                        var reading = one.Read(plain);
                        if (reading.Rule != null && reading.Rule.Meaning() == rule.Meaning()) continue;
                        if (System.Threading.Interlocked.Increment(ref wrong) <= 25) Console.WriteLine("    {0}\n      -> {1}", plain, reading.Rule == null ? "no: " + reading.Problem : Words.Plain(reading.Rule));
                        break;
                    }
                }
            });
            Run.Same(wrong, 0, "20000 random rules, written and read back");
        }

        /// <summary>Whatever somebody types: no crash, no hanging, and always either a rule that works or a reason.</summary>
        public static void Nonsense()
        {
            string[] words = "whenever when while every if i open opens close minecraft discord mute the pc volume to 30% , , . and then \" ' it a zip lands in downloads unpack move at 22:00 on weekdays between 5 minutes not don't screens my headphones connect say show ( ) [ * + \\ / ? ! : ; é 日 𝕏 \t ctrl+alt+m battery below 20 any game is open for hours with".Split(' ');
            int bad = 0;
            Split(100, piece =>
            {
                var reader = Make();
                for (int i = 0; i < 200; i++)
                {
                    string text = string.Join(random.Next(8) == 0 ? "" : " ", Enumerable.Range(0, random.Next(1, 24)).Select(n => Pick(words)));
                    string said = null;
                    try
                    {
                        var reading = reader.Read(text);
                        if (reading.Rule == null ? string.IsNullOrWhiteSpace(reading.Problem) : Words.Problem(reading.Rule) != null) said = "";
                    }
                    catch (Exception e) { said = e.ToString(); }
                    if (said != null && System.Threading.Interlocked.Increment(ref bad) < 5) Console.WriteLine("    " + text + "\n" + said);
                }
            });
            Run.Same(bad, 0, "20000 lines of nonsense");
            foreach (string text in new[] { new string('a', 600), string.Concat(Enumerable.Repeat("and ", 150)), "whenever " + string.Concat(Enumerable.Repeat("minecraft opens and ", 28)), "whenever i open minecraft, " + string.Concat(Enumerable.Repeat("mute discord and ", 34)), string.Concat(Enumerable.Repeat("whenever i open ", 37)), new string('"', 600), "whenever " + new string(' ', 580) + "x" })
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Make().Read(text);
                Run.True(clock.ElapsedMilliseconds < 700, "never slow: " + clock.ElapsedMilliseconds + " ms for " + text.Substring(0, 30));
            }
        }
    }
}
