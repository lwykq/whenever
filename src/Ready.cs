// The rules people can take without typing anything.
namespace Whenever
{
    static class Ready
    {
        public static readonly string[][] Made =
        {
            new[] { "Gaming", "While any game is open, mute Discord and black out the other screens." },
            new[] { "Gaming", "Whenever any game has been open for 120 minutes, show \"That's two hours. Take a break\"." },
            new[] { "Gaming", "Whenever it's 01:00 while any game is open, say \"It's one in the morning. Go to bed\" out loud." },
            new[] { "Files", "Whenever a zip lands in Downloads, unpack it and move it to the Recycle Bin." },
            new[] { "Files", "Whenever a picture lands in Downloads, move it to Pictures." },
            new[] { "Sound", "While my headphones are connected, set the volume to 30%." },
            new[] { "Sound", "Whenever my headphones disconnect, pause the music." },
            new[] { "Sound", "While the PC is locked, pause the music." },
            new[] { "You", "Every 45 minutes, show \"Stand up and drink some water\"." },
            new[] { "You", "While it's between 20:00 and 07:00, switch to dark mode." }
        };

        /// <summary>What fades in the empty text box.</summary>
        public static readonly string[] Examples =
        {
            "whenever I open Minecraft, mute Discord",
            "while I'm gaming, black out the other screens",
            "whenever a zip lands in Downloads, unpack it",
            "whenever my headphones disconnect, pause the music",
            "every 45 minutes, remind me to drink water",
            "while Blender is open, keep the PC awake",
            "whenever I'm still gaming at 1 AM, tell me to go to bed"
        };
    }
}
