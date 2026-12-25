// The main window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Whenever
{
    public class MainWindow
    {
        public readonly Window Window;
        readonly Main main;
        readonly DispatcherTimer typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }, examples = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }, snack = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        readonly TextBox wish;
        readonly TextBlock example, hint;
        readonly Button turnOn, askClaude;
        readonly StackPanel ruleList, form;
        readonly string[] tabs = { "Rules", "Ready", "History", "Settings" };
        Rule made, editing;
        Action undo;
        int shown;
        bool loading, asking;

        T Find<T>(string name) where T : class { return (T)Window.FindName(name); }

        public MainWindow(Main main)
        {
            this.main = main;
            Window = (Window)Look.Load("Window.xaml");
            using (var icon = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                Window.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(icon, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            Window.SourceInitialized += (s, e) => Look.Frame(Window);
            wish = Find<TextBox>("Wish");
            example = Find<TextBlock>("Example");
            hint = Find<TextBlock>("Hint");
            turnOn = Find<Button>("TurnOn");
            askClaude = Find<Button>("AskClaude");
            ruleList = Find<StackPanel>("RuleList");
            form = Find<StackPanel>("EditForm");

            foreach (string tab in tabs) { string name = tab; Find<RadioButton>("Tab" + tab).Checked += (s, e) => Go(name); }
            wish.TextChanged += (s, e) => { example.Visibility = wish.Text == "" ? Visibility.Visible : Visibility.Hidden; turnOn.IsEnabled = false; made = null; typing.Stop(); typing.Start(); };
            wish.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Read(); if (made != null) Add(); } };
            typing.Tick += (s, e) => { typing.Stop(); Read(); };
            examples.Tick += (s, e) => { shown = (shown + 1) % Ready.Examples.Length; example.Text = Ready.Examples[shown]; example.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400))); };
            example.Text = Ready.Examples[0];
            snack.Tick += (s, e) => { snack.Stop(); Find<Border>("Snack").Visibility = Visibility.Collapsed; undo = null; };
            turnOn.Click += (s, e) => Add();
            askClaude.Click += async (s, e) => await Ask();
            Find<Button>("ByHand").Click += (s, e) => { Read(); var start = made ?? new Rule { When = Words.Get("app_opens").Make(), Do = { Words.Get("mute_app").Make() } }; Edit(start.Copy(), true); };
            Find<Button>("SnackUndo").Click += (s, e) => { var back = undo; snack.Stop(); Find<Border>("Snack").Visibility = Visibility.Collapsed; undo = null; if (back != null) back(); };
            Find<Button>("StartupYes").Click += (s, e) => { SetStartup(true); Refresh(); };
            Find<Button>("StartupNo").Click += (s, e) => { main.Store.Set("startup asked", "yes"); Refresh(); };
            Find<Button>("Resume").Click += (s, e) => main.Pause(false);

            Find<CheckBox>("SetStartup").Click += (s, e) => { SetStartup(Find<CheckBox>("SetStartup").IsChecked == true); Refresh(); };
            Find<CheckBox>("SetPaused").Click += (s, e) => main.Pause(Find<CheckBox>("SetPaused").IsChecked == true);
            var key = Find<PasswordBox>("KeyBox");
            Action save = () => { string typed = key.Password.Trim(); if (typed == "") return; key.Clear(); main.Store.Key = typed; Refresh(); Read(); Say("Saved. You'll see Ask Claude when a sentence is too hard for me.", null); };
            Find<Button>("KeySave").Click += (s, e) => save();
            key.KeyDown += (s, e) => { if (e.Key == Key.Enter) save(); };
            Find<Button>("KeyRemove").Click += (s, e) => { main.Store.Key = ""; Refresh(); Read(); };
            Find<Button>("KeyGet").Click += (s, e) => Browse("https://platform.claude.com/settings/keys");
            var model = Find<ComboBox>("Model");
            foreach (var one in Claude.Models) model.Items.Add(new ComboBoxItem { Content = one[1], Tag = one[0] });
            model.SelectionChanged += (s, e) => { if (!loading && model.SelectedItem != null) main.Store.Set("model", (string)((ComboBoxItem)model.SelectedItem).Tag); };
            Find<TextBlock>("Version").Text = "Whenever " + Main.Version;
            Find<Button>("Page").Click += (s, e) => Browse(Main.Site);
            Find<Button>("Bug").Click += (s, e) => Browse(Main.Site + "/issues");
            Find<Button>("Data").Click += (s, e) => Process.Start("explorer.exe", "\"" + Store.Folder + "\"");
            Find<Button>("Quit").Click += (s, e) => main.Leave();
            FillReady();
            Read();
            Refresh();
        }

        public bool IsOpen { get { return Window.Dispatcher.CheckAccess() ? Window.IsVisible : open; } }
        volatile bool open;

        public void Show()
        {
            if (!Window.IsVisible) { Window.Show(); examples.Start(); }
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            open = true;
            Window.IsVisibleChanged -= Hidden;
            Window.IsVisibleChanged += Hidden;
            Window.Activate();
            Refresh();
            if (Find<ScrollViewer>("PageRules").Visibility == Visibility.Visible) wish.Focus();
        }

        void Hidden(object sender, DependencyPropertyChangedEventArgs e) { open = Window.IsVisible; if (!open) examples.Stop(); }

        // -- pages --

        public void Go(string page)
        {
            foreach (string name in tabs.Concat(new[] { "Edit" })) Find<ScrollViewer>("Page" + name).Visibility = name == page ? Visibility.Visible : Visibility.Collapsed;
            if (page != "Edit") { editing = null; Find<RadioButton>("Tab" + page).IsChecked = true; }
            Find<ScrollViewer>("Page" + page).ScrollToTop();
            Refresh();
        }

        public void Refresh()
        {
            loading = true;
            var rules = main.Store.Rules;
            Find<Border>("Startup").Visibility = rules.Count > 0 && main.Store.Get("startup asked") == "" && !Startup.On ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("Resume").Visibility = main.Engine.Paused ? Visibility.Visible : Visibility.Collapsed;
            Find<CheckBox>("SetStartup").IsChecked = Startup.On;
            Find<CheckBox>("SetPaused").IsChecked = main.Engine.Paused;
            bool key = main.Store.Key != "";
            Find<DockPanel>("KeyRow").Visibility = key ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("KeyGet").Visibility = key ? Visibility.Collapsed : Visibility.Visible;
            Find<DockPanel>("KeyThere").Visibility = key ? Visibility.Visible : Visibility.Collapsed;
            var model = Find<ComboBox>("Model");
            string wanted = main.Store.Get("model");
            model.SelectedItem = model.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == wanted) ?? model.Items[0];
            loading = false;
            FillRules();
            if (Find<ScrollViewer>("PageHistory").Visibility == Visibility.Visible) FillHistory();
            if (Find<ScrollViewer>("PageReady").Visibility == Visibility.Visible) FillReady();
        }

        void SetStartup(bool on)
        {
            try { Startup.On = on; main.Store.Set("startup asked", "yes"); }
            catch (Exception e) { Log.Write("Startup: " + e.Message); Say("Windows didn't let me change that.", null); }
        }

        // -- a new rule --

        void Read()
        {
            typing.Stop();
            var preview = Find<Border>("Preview");
            string text = wish.Text.Trim();
            askClaude.Visibility = Visibility.Collapsed;
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            if (text == "") { made = null; turnOn.IsEnabled = false; preview.Visibility = Visibility.Collapsed; hint.Text = "Write when, then what. Everything runs on this PC."; return; }
            var reading = main.Reader.Read(text);
            made = reading.Rule;
            turnOn.IsEnabled = made != null;
            preview.Visibility = made == null ? Visibility.Collapsed : Visibility.Visible;
            if (made == null)
            {
                hint.Text = reading.Problem;
                if (main.Store.Key != "" && text.Contains(" ")) askClaude.Visibility = Visibility.Visible;
                return;
            }
            Preview(made, reading.Notes);
            hint.Text = main.Store.Rules.Any(r => r.Meaning() == made.Meaning()) ? "You already have this one." : "This is how I read it. Right?";
        }

        void Preview(Rule rule, IEnumerable<string> notes)
        {
            Look.Write(Find<TextBlock>("PreviewText"), Words.Sentence(rule));
            var note = Find<TextBlock>("PreviewNote");
            note.Text = string.Join("\n", new[] { Words.Afterwards(rule) }.Concat(notes).Concat(Hints(rule)).Where(n => n != ""));
            note.Visibility = note.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Small things people should know before they turn a rule on.</summary>
        static IEnumerable<string> Hints(Rule rule)
        {
            if (rule.When.Kind == "idle") yield return "Doesn't count while a game, a video or music is on.";
            if (rule.When.Kind == "every") yield return "Starts counting again after you lock the PC.";
            if (Words.Same(rule.When["app"], Words.AnyGame) || rule.Only.Any(o => Words.Same(o["app"], Words.AnyGame))) yield return "A game is anything that fills the whole screen, except browsers and video players.";
            if (rule.Do.Any(d => d.Kind == "dark")) yield return "Click a black screen to bring it back.";
            if (rule.Do.Any(d => d.Kind == "recycle")) yield return "It goes to the Recycle Bin, so you can get it back.";
        }

        async Task Ask()
        {
            if (asking) return;
            string text = wish.Text.Trim(), key = main.Store.Key, model = main.Store.Get("model");
            if (model == "") model = Claude.Models[0][0];
            asking = true;
            askClaude.IsEnabled = false;
            hint.Text = "Asking Claude...";
            string sentence = null, problem = null;
            try { sentence = await Task.Run(() => Claude.Rewrite(key, model, text)); }
            catch (Problem e) { problem = e.Message; }
            catch (Exception e) { Log.Write("Claude: " + e); problem = "That didn't work. Try it again."; }
            asking = false;
            askClaude.IsEnabled = true;
            if (wish.Text.Trim() != text) return; // typed on in the meantime
            var reading = sentence == null ? null : main.Reader.Read(sentence);
            if (reading != null && reading.Rule == null) { Log.Write("Claude wrote: " + sentence); problem = "Claude's rule doesn't fit what I can do. Try to say it in another way."; }
            if (problem != null) { hint.Text = problem; return; }
            made = reading.Rule;
            turnOn.IsEnabled = true;
            askClaude.Visibility = Visibility.Collapsed;
            Find<Border>("Preview").Visibility = Visibility.Visible;
            Preview(made, reading.Notes);
            hint.Text = "This is how Claude reads it. Right?";
        }

        void Add()
        {
            if (made == null) return;
            var rule = made.Copy();
            rule.Id = Guid.NewGuid().ToString("N").Substring(0, 12);
            if (!Insert(rule)) return;
            wish.Text = "";
            Read();
        }

        bool Insert(Rule rule)
        {
            if (main.Store.Rules.Any(r => r.Meaning() == rule.Meaning())) { Say("You already have this one.", null); return false; }
            main.Store.Rules.Insert(0, rule);
            main.Changed();
            Refresh();
            Say(rule.When.Kind == "keys" && main.Taken.Contains(rule.When["keys"]) ? "Another program already uses " + rule.When["keys"] + ". Pick another shortcut." : "It's on.", null);
            return true;
        }

        // -- the list --

        void FillRules()
        {
            ruleList.Children.Clear();
            Find<DockPanel>("RulesHead").Visibility = main.Store.Rules.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (main.Store.Rules.Count == 0)
            {
                ruleList.Children.Add(Text("Title", "Nothing here yet"));
                ruleList.Children.Add(Text("Quiet", "Try one of these, or look under Ready-made."));
                foreach (string line in Ready.Examples.Take(3))
                {
                    string use = line;
                    var button = Link(line, () => { wish.Text = use; wish.CaretIndex = use.Length; wish.Focus(); });
                    button.HorizontalAlignment = HorizontalAlignment.Left;
                    button.FontSize = 15;
                    button.Margin = new Thickness(0, 10, 0, 0);
                    ruleList.Children.Add(button);
                }
                return;
            }
            foreach (var rule in main.Store.Rules) ruleList.Children.Add(Card(rule));
        }

        UIElement Card(Rule rule)
        {
            var sentence = Text("Sentence", "");
            Look.Write(sentence, Words.Sentence(rule));
            var under = new List<string> { Words.Afterwards(rule) };
            if (rule.When.Kind == "keys" && rule.On && main.Taken.Contains(rule.When["keys"])) under.Add("Another program already uses this shortcut.");
            under.Add(rule.Runs == 0 ? "Hasn't run yet." : "Ran " + (rule.Runs == 1 ? "once" : rule.Runs.ToString("N0", CultureInfo.InvariantCulture) + " times") + (rule.Last.HasValue ? ", last " + When(rule.Last.Value) : "") + ".");
            var info = Text("Quiet", string.Join(" ", under.Where(u => u != "")));
            info.Margin = new Thickness(0, 5, 0, 7);

            var links = new WrapPanel();
            var test = Link("Try it now", null);
            test.Click += async (s, e) =>
            {
                test.IsEnabled = false;
                if (rule.Back) Say("I'll put it back in five seconds.", null);
                await main.Engine.Try(rule, 5);
                test.IsEnabled = true;
            };
            links.Children.Add(test);
            links.Children.Add(Link("Change", () => Edit(rule.Copy(), false)));
            links.Children.Add(Link("Copy", () => { try { Clipboard.SetDataObject(Words.Plain(rule), true); Say("Copied. Paste it to a friend, they can paste it into their Whenever.", null); } catch (Exception) { Say("Something else is using the clipboard. Try it again.", null); } }));
            links.Children.Add(Link("Delete", () =>
            {
                int at = main.Store.Rules.IndexOf(rule);
                main.Store.Rules.Remove(rule);
                main.Changed();
                Refresh();
                Say("Deleted.", () => { main.Store.Rules.Insert(Math.Min(Math.Max(at, 0), main.Store.Rules.Count), rule); main.Changed(); Refresh(); });
            }));

            var on = new CheckBox { IsChecked = rule.On, Margin = new Thickness(18, 2, 0, 0) };
            on.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            AutomationProperties.SetName(on, Words.Plain(rule));
            on.Click += (s, e) => { rule.On = on.IsChecked == true; main.Changed(); sentence.Opacity = rule.On ? 1 : 0.5; };
            sentence.Opacity = rule.On ? 1 : 0.5;
            DockPanel.SetDock(on, Dock.Right);
            var side = new StackPanel();
            side.Children.Add(sentence);
            side.Children.Add(info);
            side.Children.Add(links);
            var row = new DockPanel();
            row.Children.Add(on);
            row.Children.Add(side);
            return Boxed(row);
        }

        static string When(DateTime time)
        {
            int days = (DateTime.Today - time.Date).Days;
            return (days == 0 ? "today" : days == 1 ? "yesterday" : time.ToString("d MMM", CultureInfo.InvariantCulture)) + " at " + time.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        void FillReady()
        {
            var list = Find<StackPanel>("ReadyList");
            list.Children.Clear();
            string before = "";
            foreach (var one in Ready.Made)
            {
                var rule = main.Reader.Read(one[1]).Rule;
                if (rule == null) { Log.Write("Ready-made rule doesn't work: " + one[1]); continue; }
                if (one[0] != before) { var title = Text("Title", before = one[0]); if (list.Children.Count == 0) title.Margin = new Thickness(0, 12, 0, 12); list.Children.Add(title); }
                var sentence = Text("Sentence", "");
                Look.Write(sentence, Words.Sentence(rule));
                bool there = main.Store.Rules.Any(r => r.Meaning() == rule.Meaning());
                var add = new Button { Content = there ? "Added" : "Add", IsEnabled = !there, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(18, 0, 0, 0), MinWidth = 72 };
                add.Click += (s, e) => { rule.Id = Guid.NewGuid().ToString("N").Substring(0, 12); Insert(rule.Copy()); FillReady(); };
                DockPanel.SetDock(add, Dock.Right);
                var side = new StackPanel();
                side.Children.Add(sentence);
                if (rule.Back) { var note = Text("Quiet", Words.Afterwards(rule)); note.Margin = new Thickness(0, 4, 0, 0); side.Children.Add(note); }
                var row = new DockPanel();
                row.Children.Add(add);
                row.Children.Add(side);
                list.Children.Add(Boxed(row));
            }
        }

        void FillHistory()
        {
            var list = Find<StackPanel>("HistoryList");
            list.Children.Clear();
            if (main.Store.History.Count == 0) { list.Children.Add(Text("Title", "Nothing has happened yet")); list.Children.Add(Text("Quiet", "Every time a rule runs, you'll see it here.")); return; }
            string day = "";
            foreach (var entry in Enumerable.Reverse(main.Store.History).Take(100))
            {
                int ago = (DateTime.Today - entry.Time.Date).Days;
                string name = ago == 0 ? "Today" : ago == 1 ? "Yesterday" : entry.Time.ToString("d MMMM", CultureInfo.InvariantCulture);
                if (name != day) { var title = Text("Title", day = name); if (list.Children.Count == 0) title.Margin = new Thickness(0, 6, 0, 12); list.Children.Add(title); }
                var time = Text("Quiet", entry.Time.ToString("HH:mm", CultureInfo.InvariantCulture));
                time.Width = 56;
                time.Margin = new Thickness(0, 1, 0, 0);
                var side = new StackPanel();
                var sentence = Text(null, entry.Sentence);
                sentence.TextWrapping = TextWrapping.Wrap;
                side.Children.Add(sentence);
                if (entry.Words != "")
                {
                    var words = Text("Quiet", entry.Words);
                    if (!entry.Ok) words.SetResourceReference(TextBlock.ForegroundProperty, "Bad");
                    words.Margin = new Thickness(0, 2, 0, 0);
                    side.Children.Add(words);
                }
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
                row.Children.Add(time);
                row.Children.Add(side);
                list.Children.Add(row);
            }
        }

        // -- changing a rule --

        public void Edit(Rule rule, bool fresh)
        {
            editing = rule;
            foreach (string tab in tabs) Find<RadioButton>("Tab" + tab).IsChecked = false;
            Go("Edit");
            FillForm(fresh);
        }

        void FillForm(bool fresh)
        {
            form.Children.Clear();
            var rule = editing;
            var sentence = Text("Sentence", "");
            sentence.FontSize = 21;
            sentence.LineHeight = 31;
            var note = Text("Quiet", "");
            note.Margin = new Thickness(0, 8, 0, 0);
            var save = new Button { Content = fresh ? "Turn it on" : "Save" };
            save.SetResourceReference(FrameworkElement.StyleProperty, "Main");
            var back = new CheckBox { IsChecked = rule.Back };
            var backRow = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            Action update = () =>
            {
                string problem = Words.Problem(rule);
                var kind = Words.Get(rule.When.Kind);
                bool can = kind.Lasts && rule.Do.Any(d => Words.Get(d.Kind).Returns);
                backRow.Visibility = can ? Visibility.Visible : Visibility.Collapsed;
                rule.Back = can && back.IsChecked == true;
                bool empty = new[] { rule.When }.Concat(rule.Only).Concat(rule.Do).Any(p => Words.Get(p.Kind).Fields.Any(f => f.Type != "type" && p[f.Name].Trim() == ""));
                var see = rule.Copy();
                foreach (var part in new[] { see.When }.Concat(see.Only).Concat(see.Do)) foreach (var field in Words.Get(part.Kind).Fields) if (field.Type != "type" && part[field.Name].Trim() == "") part[field.Name] = "\u2026";
                Look.Write(sentence, Words.Sentence(see));
                save.IsEnabled = problem == null;
                note.Text = problem != null ? empty ? "Fill in the empty boxes." : problem : string.Join("\n", new[] { Words.Afterwards(rule) }.Concat(Hints(rule)).Where(n => n != ""));
                note.Visibility = note.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            };
            var top = new StackPanel();
            top.Children.Add(sentence);
            top.Children.Add(note);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            save.Click += (s, e) =>
            {
                rule.Tidy();
                foreach (var part in new[] { rule.When }.Concat(rule.Only).Concat(rule.Do)) foreach (string name in part.Values.Keys.ToList()) part[name] = part[name].Trim();
                if (fresh) { if (Insert(rule)) { wish.Text = ""; Go("Rules"); } return; }
                int at = main.Store.Rules.FindIndex(r => r.Id == rule.Id);
                if (at < 0) main.Store.Rules.Insert(0, rule); else { rule.On = main.Store.Rules[at].On; rule.Runs = main.Store.Rules[at].Runs; rule.Last = main.Store.Rules[at].Last; main.Store.Rules[at] = rule; }
                main.Changed();
                Go("Rules");
                Say("Saved.", null);
            };
            var cancel = new Button { Content = "Cancel", Margin = new Thickness(8, 0, 0, 0) };
            cancel.Click += (s, e) => Go("Rules");
            buttons.Children.Add(save);
            buttons.Children.Add(cancel);
            top.Children.Add(buttons);
            var card = Boxed(top);
            card.Margin = new Thickness(0, 6, 0, 0);
            form.Children.Add(card);

            form.Children.Add(Text("Title", "When"));
            form.Children.Add(Line(rule.When, Group.When, null, update, next => { rule.When = next; FillForm(fresh); }));
            back.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            back.Click += (s, e) => update();
            AutomationProperties.SetName(back, "Put everything back when it ends");
            var label = Text(null, "Put everything back when it ends");
            label.Margin = new Thickness(12, 0, 0, 0);
            label.VerticalAlignment = VerticalAlignment.Center;
            backRow.Children.Add(back);
            backRow.Children.Add(label);
            form.Children.Add(backRow);

            form.Children.Add(Text("Title", "Only if"));
            for (int i = 0; i < rule.Only.Count; i++)
            {
                int at = i;
                form.Children.Add(Line(rule.Only[i], Group.Only, () => { rule.Only.RemoveAt(at); FillForm(fresh); }, update, next => { rule.Only[at] = next; FillForm(fresh); }));
            }
            if (rule.Only.Count < 4) form.Children.Add(Plus(rule.Only.Count == 0 ? "Add a condition" : "Add another", () => { rule.Only.Add(Words.All.First(k => k.Group == Group.Only && !rule.Only.Any(o => o.Kind == k.Name)).Make()); FillForm(fresh); }));

            form.Children.Add(Text("Title", "Do"));
            for (int i = 0; i < rule.Do.Count; i++)
            {
                int at = i;
                form.Children.Add(Line(rule.Do[i], Group.Do, rule.Do.Count == 1 ? (Action)null : () => { rule.Do.RemoveAt(at); FillForm(fresh); }, update, next => { rule.Do[at] = next; FillForm(fresh); }));
            }
            if (rule.Do.Count < 10) form.Children.Add(Plus("And also...", () => { rule.Do.Add(Words.Get("show").Make()); FillForm(fresh); }));
            update();
        }

        Button Plus(string text, Action click)
        {
            var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
            button.Click += (s, e) => click();
            return button;
        }

        /// <summary>One line of the form: what kind it is, and its boxes.</summary>
        UIElement Line(Part part, Group group, Action remove, Action changed, Action<Part> replace)
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var kinds = new ComboBox { Width = 250, VerticalAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(kinds, group == Group.When ? "When" : group == Group.Only ? "Only if" : "Do");
            foreach (var kind in Words.All.Where(k => k.Group == group && (!k.NeedsFile || editing.When.Kind == "file_arrives" || k.Name == part.Kind))) kinds.Items.Add(new ComboBoxItem { Content = kind.Label, Tag = kind.Name });
            kinds.SelectedItem = kinds.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == part.Kind);
            kinds.SelectionChanged += (s, e) =>
            {
                var next = Words.Get((string)((ComboBoxItem)kinds.SelectedItem).Tag).Make();
                foreach (var field in Words.Get(next.Kind).Fields) if (part.Values.ContainsKey(field.Name) && Words.Get(part.Kind).Fields.Any(f => f.Name == field.Name && f.Type == field.Type)) next[field.Name] = part[field.Name];
                Window.Dispatcher.BeginInvoke(new Action(() => replace(next)));
            };
            line.Children.Add(kinds);
            if (remove != null)
            {
                var x = Link("Remove", remove);
                x.Margin = new Thickness(14, 7, 0, 0);
                x.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(x, Dock.Right);
                line.Children.Add(x);
            }
            var boxes = new WrapPanel();
            foreach (var field in Words.Get(part.Kind).Fields)
            {
                var box = Box(part, field, changed);
                box.Margin = new Thickness(10, 0, 0, 4);
                boxes.Children.Add(box);
                if (field.After != null) { var after = Text(null, field.After); after.Margin = new Thickness(8, 7, 0, 0); boxes.Children.Add(after); }
            }
            line.Children.Add(boxes);
            return line;
        }

        FrameworkElement Box(Part part, Field field, Action changed)
        {
            Action<string> set = value => { part[field.Name] = value; changed(); };
            switch (field.Type)
            {
                case "app": case "target": case "device": case "network": case "type": case "folder":
                    var list = new ComboBox { IsEditable = true, Width = field.Type == "type" ? 130 : field.Type == "folder" ? 190 : 230, IsTextSearchEnabled = field.Type != "type" };
                    AutomationProperties.SetName(list, field.Type == "app" ? "App" : field.Type == "target" ? "App or website" : Words.Capital(field.Type));
                    var items = field.Type == "app" ? new[] { "any game" }.Where(g => part.Kind.StartsWith("app_") && part.Kind != "app_volume" || part.Kind.StartsWith("only_")).Concat(main.AppNames)
                        : field.Type == "target" ? main.AppNames : field.Type == "device" ? new[] { "my headphones" }.Concat(main.DeviceNames)
                        : field.Type == "network" ? main.NetworkNames : field.Type == "folder" ? Folders.Names : new[] { "any file" }.Concat(Words.Types.Keys);
                    foreach (string item in items) list.Items.Add(item);
                    list.Text = field.Type == "device" && Words.Same(part[field.Name], Words.Headphones) ? "my headphones" : field.Type == "type" && part[field.Name] == "" ? "any file" : part[field.Name];
                    list.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s, e) =>
                    {
                        string text = list.Text.Trim().Replace("\"", "'");
                        if (field.Type == "device" && Words.Same(text, "my headphones")) text = Words.Headphones;
                        if (field.Type == "type") text = Words.Same(text, "any file") ? "" : text.TrimStart('.').ToLowerInvariant();
                        if (field.Type == "folder") text = Folders.Known(text) ?? text;
                        set(text);
                    }));
                    if (field.Type != "folder") return list;
                    var browse = new Button { Content = "Browse", Margin = new Thickness(6, 0, 0, 0) };
                    browse.Click += (s, e) => { using (var dialog = new System.Windows.Forms.FolderBrowserDialog()) if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) list.Text = dialog.SelectedPath; };
                    return new StackPanel { Orientation = Orientation.Horizontal, Children = { list, browse } };
                case "mode":
                    var modes = new ComboBox { Width = 110 };
                    foreach (string mode in new[] { "dark", "light" }) modes.Items.Add(mode);
                    modes.SelectedItem = part[field.Name];
                    modes.SelectionChanged += (s, e) => set((string)modes.SelectedItem);
                    return modes;
                case "days":
                    var days = new WrapPanel();
                    foreach (string day in Words.Days)
                    {
                        var button = new ToggleButton { Content = day, Tag = day, IsChecked = part[field.Name].Split(',').Contains(day) };
                        button.SetResourceReference(FrameworkElement.StyleProperty, "Day");
                        button.Click += (s, e) => set(Words.SortDays(days.Children.Cast<ToggleButton>().Where(b => b.IsChecked == true).Select(b => (string)b.Tag)));
                        days.Children.Add(button);
                    }
                    return days;
                case "keys":
                    var press = new TextBox { Width = 190, Text = part[field.Name], IsReadOnly = true };
                    AutomationProperties.SetName(press, "Press a shortcut");
                    press.PreviewKeyDown += (s, e) =>
                    {
                        var key = e.Key == Key.System ? e.SystemKey : e.Key;
                        if (key == Key.Tab) return;
                        e.Handled = true;
                        var found = new Keys { Key = (uint)KeyInterop.VirtualKeyFromKey(key) };
                        if (Keyboard.IsKeyDown(Key.LeftAlt) || Keyboard.IsKeyDown(Key.RightAlt)) found.Modifiers |= 1;
                        if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl)) found.Modifiers |= 2;
                        if (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift)) found.Modifiers |= 4;
                        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) found.Modifiers |= 8;
                        string text = found.ToString();
                        if (Keys.Parse(text) != null && Keys.Parse(text).Key == found.Key) set(press.Text = text);
                    };
                    return press;
                default:
                    var box = new TextBox { Text = part[field.Name], Width = field.Type == "text" ? 330 : 74, MaxLength = field.Type == "text" ? 300 : 5 };
                    AutomationProperties.SetName(box, field.Type == "text" ? "Text" : field.Type == "time" ? "Time" : "Number");
                    box.TextChanged += (s, e) => set(box.Text.Replace("\"", "'"));
                    if (field.Type == "time") box.LostFocus += (s, e) => { string time = Reader.Time(box.Text); if (time != null) box.Text = time; };
                    return box;
            }
        }

        // -- small things --

        TextBlock Text(string style, string text)
        {
            var block = new TextBlock { Text = text };
            if (style != null) block.SetResourceReference(FrameworkElement.StyleProperty, style);
            return block;
        }

        Button Link(string text, Action click)
        {
            var button = new Button { Content = text };
            button.SetResourceReference(FrameworkElement.StyleProperty, "Link");
            if (click != null) button.Click += (s, e) => click();
            return button;
        }

        Border Boxed(UIElement inside)
        {
            var card = new Border { Child = inside };
            card.SetResourceReference(FrameworkElement.StyleProperty, "Card");
            return card;
        }

        /// <summary>A short line at the bottom, with Undo if there's something to undo.</summary>
        void Say(string text, Action back)
        {
            undo = back;
            Find<TextBlock>("SnackText").Text = text;
            Find<Button>("SnackUndo").Visibility = back == null ? Visibility.Collapsed : Visibility.Visible;
            Find<Border>("Snack").Visibility = Visibility.Visible;
            snack.Stop();
            snack.Start();
        }

        static void Browse(string address) { try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); } catch (Exception e) { Log.Write("Browser: " + e.Message); } }
    }
}
