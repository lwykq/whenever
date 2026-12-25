// Everything that shows up outside the main window: messages, the voice, black screens and the icon next to the clock.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Whenever
{
    /// <summary>The two sets of colours.</summary>
    static class Look
    {
        static readonly string[] names = { "Page", "Paper", "Box", "Hover", "Line", "Edge", "Off", "Ink", "Muted", "Faint", "MainBack", "MainText", "SnackLink", "WhenBack", "WhenText", "OnlyBack", "OnlyText", "DoBack", "DoText", "TabText", "Bad" };
        static readonly string[] light = { "#F5F5F6", "#FFFFFF", "#FFFFFF", "#EFEFF1", "#E3E3E7", "#CDCED4", "#C3C5CC", "#17181C", "#62656E", "#A3A6AE", "#17181C", "#FFFFFF", "#FFD60A", "#FFE459", "#17181C", "#DDD6FF", "#17181C", "#BFF0D2", "#17181C", "#17181C", "#B3261E" };
        static readonly string[] dark = { "#141518", "#1D1F23", "#141518", "#2A2D32", "#2C2F35", "#43464E", "#4B4F58", "#F1F1F3", "#A0A4AD", "#666A74", "#FFD60A", "#17181C", "#5C4A00", "#54480A", "#FFEB85", "#3A3164", "#DCD4FF", "#17472E", "#B5F2CD", "#FFEB85", "#FF9B93" };

        public static bool Dark { get; private set; }

        public static void Apply(ResourceDictionary into, bool night)
        {
            Dark = night;
            for (int i = 0; i < names.Length; i++)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString((night ? dark : light)[i]));
                brush.Freeze();
                into[names[i]] = brush;
            }
        }

        public static object Load(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) return XamlReader.Load(stream);
        }

        /// <summary>The title bar of a window in the same colour as the window.</summary>
        public static void Frame(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int on = Dark ? 1 : 0, colour = Dark ? 0x181514 : 0xF6F5F5;
            Native.DwmSetWindowAttribute(handle, 20, ref on, 4);
            Native.DwmSetWindowAttribute(handle, 35, ref colour, 4); // Windows 11 only, 10 ignores it
        }

        /// <summary>A rule as a sentence with highlighter on it.</summary>
        public static void Write(TextBlock into, IEnumerable<Piece> pieces)
        {
            into.Inlines.Clear();
            foreach (var piece in pieces)
            {
                var run = new Run(piece.Text);
                if (piece.Mark != null)
                {
                    run.SetResourceReference(TextElement.BackgroundProperty, piece.Mark + "Back");
                    run.SetResourceReference(TextElement.ForegroundProperty, piece.Mark + "Text");
                }
                into.Inlines.Add(run);
            }
        }
    }

    /// <summary>A window that never takes the keyboard away from what you're doing.</summary>
    class Overlay : Window
    {
        public Overlay()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = ShowActivated = false;
            Topmost = true;
            SourceInitialized += (s, e) =>
            {
                var handle = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(handle, -20, new IntPtr((long)Native.GetWindowLong(handle, -20) | 0x08000000 | 0x80)); // no focus, not in Alt+Tab
            };
        }
    }

    public class Front : Pc.IFront
    {
        readonly Dispatcher ui;
        readonly List<Overlay> screens = new List<Overlay>();
        Overlay messages;
        StackPanel stack;
        SpeechSynthesizer voice;

        public Front(Dispatcher ui) { this.ui = ui; }

        // -- messages --

        public void Show(string text) { ui.BeginInvoke(new Action(() => Pop(text, null, null))); }

        public void Pop(string text, string button, Action clicked)
        {
            if (messages == null)
            {
                stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
                messages = new Overlay { AllowsTransparency = true, Background = Brushes.Transparent, Width = 392, SizeToContent = SizeToContent.Height, Content = stack, Title = "Whenever messages" };
                messages.SizeChanged += (s, e) => Place();
            }
            var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 21, VerticalAlignment = VerticalAlignment.Center };
            words.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            side.Children.Add(words);
            var row = new DockPanel();
            var mark = Mark(28);
            mark.VerticalAlignment = VerticalAlignment.Top;
            mark.Margin = new Thickness(0, 0, 13, 0);
            row.Children.Add(mark);
            row.Children.Add(side);
            var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(16, 15, 18, 15), Margin = new Thickness(16, 0, 16, 12), Child = row, Cursor = Cursors.Hand,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.22, Direction = 270 } };
            card.SetResourceReference(Border.BackgroundProperty, "Paper");
            card.SetResourceReference(Border.BorderBrushProperty, "Line");
            // Long texts stay longer, and nothing goes away while the mouse is on it.
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Min(20, 5 + text.Length / 14.0)) };
            Action close = () => { timer.Stop(); stack.Children.Remove(card); if (stack.Children.Count == 0) messages.Hide(); };
            timer.Tick += (s, e) => { if (!card.IsMouseOver) close(); };
            card.MouseLeftButtonUp += (s, e) => close();
            if (button != null)
            {
                var click = new Button { Content = button, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
                click.Click += (s, e) => { close(); clicked(); };
                side.Children.Add(click);
            }
            while (stack.Children.Count >= 4) stack.Children.RemoveAt(0);
            stack.Children.Add(card);
            card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            messages.Show();
            Place();
            timer.Start();
        }

        void Place()
        {
            var area = SystemParameters.WorkArea;
            messages.Left = area.Right - messages.Width;
            messages.Top = area.Bottom - messages.ActualHeight;
        }

        /// <summary>The yellow square with the comma.</summary>
        public static Border Mark(double size)
        {
            var comma = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 15.2,9.2 A 4.4,4.4 0 1 0 14.6,17.8 C 14.2,19.9 13,21.5 10.9,22.7 L 12.2,24.6 C 16.6,22.4 19.4,18.6 19.4,13.9 C 19.4,11 17.8,9.2 15.2,9.2 Z"), Fill = new SolidColorBrush(Color.FromRgb(23, 24, 28)) };
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.27), Background = new SolidColorBrush(Color.FromRgb(255, 214, 10)), Child = new Viewbox { Child = new Canvas { Width = 30, Height = 30, Children = { comma } } } };
        }

        // -- the voice --

        public void Say(string text)
        {
            ui.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (voice == null) { voice = new SpeechSynthesizer(); voice.SetOutputToDefaultAudioDevice(); }
                    voice.SpeakAsync(text);
                }
                catch (Exception e) { Log.Write("The voice doesn't work: " + e.Message); Pop(text, null, null); }
            }));
        }

        // -- black screens --

        // Nothing in here waits for the window thread. The window thread can be waiting for a rule at the same moment, and then both would wait forever.
        volatile bool dark;
        public bool IsDark { get { return dark; } }

        /// <summary>Puts something black over every screen but one. Nothing about the screens is changed, so windows stay where they are and games don't flicker.</summary>
        public void Dark(bool on, string why, IntPtr keep)
        {
            var areas = new List<Native.Rect>();
            if (on)
            {
                IntPtr stay = keep == IntPtr.Zero ? IntPtr.Zero : Native.MonitorFromWindow(keep, 2);
                Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr dc, ref Native.Rect rect, IntPtr extra) =>
                {
                    var info = new Native.MonitorInfo { Size = Marshal.SizeOf(typeof(Native.MonitorInfo)) };
                    if (Native.GetMonitorInfo(monitor, ref info) && (stay != IntPtr.Zero ? monitor != stay : (info.Flags & 1) == 0)) areas.Add(info.Monitor);
                    return true;
                }, IntPtr.Zero);
                if (areas.Count == 0) throw new Problem("There's only one screen, so there's nothing to black out.");
            }
            dark = on;
            ui.BeginInvoke(new Action(() =>
            {
                foreach (var old in screens) old.Close();
                screens.Clear();
                foreach (var area in areas) screens.Add(Black(area, why));
            }));
        }

        Overlay Black(Native.Rect area, string why)
        {
            var note = new TextBlock { Text = (why == "" ? "Dark" : "Dark while " + why) + ".\nClick to bring it back.", Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 155)), FontSize = 17, LineHeight = 26, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var window = new Overlay { Background = Brushes.Black, Content = note, Title = "Whenever black screen", WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, Width = 10, Height = 10 };
            window.MouseMove += (s, e) => { if (note.Opacity < 0.05) note.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(1)) { BeginTime = TimeSpan.FromSeconds(2) }); };
            window.MouseLeftButtonUp += (s, e) => { window.Close(); screens.Remove(window); dark = screens.Count > 0; };
            window.Loaded += (s, e) => note.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(1.5)) { BeginTime = TimeSpan.FromSeconds(3) });
            window.Show();
            // In real pixels, because screens can have different sizes of everything.
            var handle = new WindowInteropHelper(window).Handle;
            for (int i = 0; i < 2; i++) Native.SetWindowPos(handle, new IntPtr(-1), area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top, 0x10);
            return window;
        }

        // -- staying awake --

        public void Awake(bool on) { ui.BeginInvoke(new Action(() => Native.SetThreadExecutionState(on ? 0x80000003 : 0x80000000))); }

        public void Close()
        {
            foreach (var screen in screens.ToList()) screen.Close();
            screens.Clear();
            if (messages != null) messages.Close();
            if (voice != null) voice.Dispose();
        }
    }

    /// <summary>The icon next to the clock.</summary>
    class Tray : IDisposable
    {
        readonly Forms.NotifyIcon icon;
        readonly Forms.ToolStripMenuItem pause;

        public Tray(Action open, Action<bool> paused, Action quit)
        {
            pause = new Forms.ToolStripMenuItem("Pause all rules") { CheckOnClick = true };
            pause.Click += (s, e) => paused(pause.Checked);
            var menu = new Forms.ContextMenuStrip();
            var first = menu.Items.Add("Open Whenever", null, (s, e) => open());
            first.Font = new System.Drawing.Font(first.Font, System.Drawing.FontStyle.Bold);
            menu.Items.Add(pause);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit", null, (s, e) => quit());
            icon = new Forms.NotifyIcon { Icon = Icon(), Text = "Whenever", ContextMenuStrip = menu, Visible = true };
            icon.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
        }

        static System.Drawing.Icon Icon()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")) return new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }

        public void Update(bool paused, int on)
        {
            pause.Checked = paused;
            icon.Text = paused ? "Whenever (paused)" : "Whenever, " + Words.Count(on, "rule") + " on";
        }

        public void Dispose() { icon.Visible = false; icon.Dispose(); }
    }
}
