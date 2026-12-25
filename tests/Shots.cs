// "Tests.exe shots" draws every page of the window into out\shots, far outside of the screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whenever;

namespace Tests
{
    static class Shots
    {
        static string folder;

        static void Wait(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (s, e) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        static void Draw(Window window, string name)
        {
            Wait(350);
            var inside = (FrameworkElement)window.Content;
            const double scale = 1.5;
            var picture = new RenderTargetBitmap((int)(inside.ActualWidth * scale), (int)(inside.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var back = new DrawingVisual();
            using (var draw = back.RenderOpen()) draw.DrawRectangle(window.Background, null, new Rect(0, 0, inside.ActualWidth, inside.ActualHeight));
            picture.Render(back);
            picture.Render(inside);
            var file = new PngBitmapEncoder();
            file.Frames.Add(BitmapFrame.Create(picture));
            using (var stream = File.Create(Path.Combine(folder, name + ".png"))) file.Save(stream);
            Console.WriteLine("  " + name);
        }

        public static int All()
        {
            folder = Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "shots");
            Directory.CreateDirectory(folder);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var trouble = new List<string>();
            app.DispatcherUnhandledException += (s, e) => { trouble.Add(e.Exception.ToString()); e.Handled = true; };
            app.Startup += (s, e) =>
            {
                var main = new Whenever.Main(app, true);
                Look.Apply(app.Resources, false);
                Wait(1500);
                foreach (string mode in new[] { "light", "dark" })
                {
                    Look.Apply(app.Resources, mode == "dark");
                    main.Store.Rules.Clear();
                    main.Store.History.Clear();
                    var view = new MainWindow(main);
                    var window = view.Window;
                    window.WindowStartupLocation = WindowStartupLocation.Manual;
                    window.ShowActivated = window.ShowInTaskbar = false;
                    window.Left = -20000;
                    window.Show();
                    var wish = (TextBox)window.FindName("Wish");
                    Draw(window, mode + " 1 empty");
                    wish.Text = "whenever I open Minecraft, mute Discord and turn off my second screen"; Wait(400); Draw(window, mode + " 2 typed");
                    wish.Text = "whenever I open Minecraft, mute Discord and order a pizza"; Wait(400); Draw(window, mode + " 3 not understood");
                    main.Store.Rules.Add(Bench.Rule("while I'm gaming, mute Discord and black out the other screens"));
                    main.Store.Rules.Add(Bench.Rule("whenever a zip lands in Downloads, unpack it and move it to the recycle bin"));
                    main.Store.Rules.Add(Bench.Rule("whenever it's 22:00 on weekdays, say \"Homework\" out loud"));
                    main.Store.Rules.Add(Bench.Rule("every 45 minutes, show \"Stand up and drink some water\""));
                    main.Store.Rules[0].Runs = 12; main.Store.Rules[0].Last = DateTime.Today.AddHours(-3);
                    main.Store.Rules[1].Runs = 1; main.Store.Rules[1].Last = DateTime.Now;
                    main.Store.Rules[2].On = false;
                    wish.Text = ""; view.Refresh(); Draw(window, mode + " 4 rules");
                    view.Go("Ready"); Draw(window, mode + " 5 ready-made");
                    view.Go("History"); Draw(window, mode + " 6 no history");
                    main.Store.History.Add(new Entry { Time = DateTime.Now.AddDays(-1), Sentence = Words.Plain(main.Store.Rules[0]), Ok = true });
                    main.Store.History.Add(new Entry { Time = DateTime.Now, Sentence = Words.Plain(main.Store.Rules[1]), Words = "photos.zip has a password, so I can't unpack it.", Ok = false });
                    main.Store.History.Add(new Entry { Time = DateTime.Now, Sentence = Words.Plain(main.Store.Rules[1]), Words = "Unpacked holiday.zip.", Ok = true });
                    view.Refresh(); Draw(window, mode + " 7 history");
                    view.Go("Settings"); Draw(window, mode + " 8 settings");
                    view.Edit(Bench.Rule("while minecraft is open on weekdays between 16:00 and 20:00, mute discord, set the volume to 30%, and say \"Homework first\" out loud"), false); Draw(window, mode + " 9 change");
                    view.Edit(new Rule { When = Words.Get("file_arrives").Make(), Do = { Words.Get("mute_app").Make() } }, true); Draw(window, mode + " 10 by hand");
                    window.Width = 600; window.Height = 480; view.Go("Rules"); Draw(window, mode + " 11 small");
                    window.Close();
                }
                main.Leave();
            };
            app.Run();
            foreach (string one in trouble) Console.WriteLine("  FAILED  " + one);
            return trouble.Count == 0 ? 0 : 1;
        }
    }
}
