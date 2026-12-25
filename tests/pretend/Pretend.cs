// A pretend app for the tests: a window far outside of every screen, that can play silence.
//   Pretend.exe "Title" [sound] [visible]
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

class Pretend : Form
{
    protected override bool ShowWithoutActivation { get { return true; } }

    [STAThread]
    static void Main(string[] args)
    {
        var window = new Pretend { Text = args.Length > 0 ? args[0] : "Pretend", StartPosition = FormStartPosition.Manual, Width = 300, Height = 200, Left = args.Contains("visible") ? 100 : -20000, Top = 100 };
        if (args.Contains("sound"))
        {
            var wav = new MemoryStream();
            var writer = new BinaryWriter(wav);
            int length = 44100 * 2;
            writer.Write("RIFF".ToCharArray()); writer.Write(36 + length); writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(44100); writer.Write(88200); writer.Write((short)2); writer.Write((short)16);
            writer.Write("data".ToCharArray()); writer.Write(length); writer.Write(new byte[length]);
            wav.Position = 0;
            var player = new System.Media.SoundPlayer(wav);
            window.Shown += (s, e) => { try { player.PlayLooping(); } catch { } };
        }
        // Never stays around when a test forgets it.
        var end = new Timer { Interval = 120000 };
        end.Tick += (s, e) => window.Close();
        end.Start();
        Application.Run(window);
    }
}
