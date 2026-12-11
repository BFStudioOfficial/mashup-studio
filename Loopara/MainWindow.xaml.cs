using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace Loopara
{
    public partial class MainWindow : Window
    {
        private static bool Da = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "da";
        private static string T(string da, string en) => Da ? da : en;

        private static readonly Brush Green = App.Brush("#3DDC97"), Red = App.Brush("#F2546B"), Amber = App.Brush("#F5B451"),
                                      Accent = App.Brush("#F2762E"), AccentText = App.Brush("#FFA463"), AccentSoft = App.Brush("#24F2762E"),
                                      Muted = App.Brush("#6B6D7C"), Outline = App.Brush("#34363F");

        private const int MaxRows = 300; // flere rækker end det gør vinduet tungt - makroen spilles stadig helt

        private readonly Store _store = new Store();
        private readonly List<Step> _steps;
        private readonly Player _player = new Player();
        private readonly DispatcherTimer _ui = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly DispatcherTimer _cd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private WF.NotifyIcon _tray;
        private WF.ToolStripMenuItem _trayPlay, _trayRecord, _trayShow, _trayQuit;

        private IntPtr _target, _afkTarget;
        private int _countdown, _afkCount, _uiTicks, _lastRepeat;
        private string _countdownWhat, _countdownKind;
        private Action _countdownDone;
        private Step _capturing;
        private DateTime _startedAt, _recStartedAt, _lastAfk = DateTime.MinValue;
        private bool _afkBusy, _exiting, _loading = true;

        public MainWindow()
        {
            InitializeComponent();
            _steps = _store.LoadMacro();
            if (_store["lang"] != "") Da = _store["lang"] == "da";
            ApplyTexts();
            LoadSettings();
            _loading = false;

            BuildRows();
            BuildSaved();
            SetupTray();
            UpdateUi();
            Say(T("Klar.", "Ready."));

            // Første start: sprog, derefter en kort forklaring - ligesom Novara og Clickara
            if (!SetupDone) LangButton.Visibility = Visibility.Collapsed;
            if (_store["lang"] == "") LanguageOverlay.Visibility = Visibility.Visible;
            else if (!_store.Flag("accepted")) ConsentOverlay.Visibility = Visibility.Visible;

            _player.Finished += st => Dispatcher.BeginInvoke(new Action(() => Finish(st)));
            _ui.Tick += UiTick;
            _ui.Start();
            _cd.Tick += CountdownTick;
            PreviewKeyDown += CaptureKey;
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(h).AddHook(WndProc);
                bool f6 = Native.RegisterHotKey(h, 1, 0x4000, 0x75), f7 = Native.RegisterHotKey(h, 2, 0x4000, 0x76);
                if (!f6 || !f7) Say(T("F6/F7 bruges af et andet program", "F6/F7 is taken by another program"));
            };
            Closing += (s, e) => { if (!_exiting) { e.Cancel = true; HideToTray(); } };
        }

        private bool Recording => Recorder.Recording;
        private bool Busy => _player.Running || Recording || _countdown > 0;

        // ---------- Tekster og indstillinger ----------

        private void ApplyTexts()
        {
            AddButton.Content = T("+ Tilføj", "+ Add");
            ClearButton.Content = T("Ryd", "Clear");
            EmptyText.Text = T("Intet optaget endnu. Tryk Optag (eller F7), gør det, den skal gentage, og tryk F7 igen for at stoppe. Du kan også tilføje trin selv med + Tilføj.",
                               "Nothing recorded yet. Press Record (or F7), do what it should repeat, then press F7 again to stop. You can also add steps yourself with + Add.");
            RepeatLabel.Text = T("Gentag", "Repeat");
            RepeatSuffix.Text = T("gange  (tom = for evigt)", "times  (empty = forever)");
            SpeedLabel.Text = T("Fart", "Speed");
            MovesBox.Content = T("Optag musens bevægelser", "Record mouse movement");
            HumanBox.Content = T("Menneskelig (små tilfældige afvigelser)", "Human-like (tiny random changes)");
            SmartBox.Content = T("Pause, når jeg selv bruger mus eller tastatur", "Pause while I use the mouse or keyboard");
            SavedLabel.Text = T("GEMTE MAKROER", "SAVED MACROS");
            SaveName.Tag = T("Navn, fx Farm-runde", "Name, e.g. Farm loop");
            SaveButton.Content = T("Gem", "Save");

            AfkBox.Content = T("Anti-AFK, når du er væk", "Anti-AFK while you're away");
            Afk5.Content = "5 min"; Afk10.Content = "10 min"; Afk15.Content = "15 min";
            AfkJump.Content = T("Hop", "Jump");
            AfkWiggle.Content = T("Ryk musen", "Wiggle");
            AfkWalk.Content = T("Gå lidt", "Walk");
            PickWindowButton.Content = T("Vælg vindue", "Pick window");

            F6Text.Text = T("afspil/stop", "play/stop");
            F7Text.Text = T("optag/stop", "record/stop");

            LangButton.Content = Da ? "DA" : "EN";
            LangButton.ToolTip = T("Skift til engelsk", "Switch to Danish");
            ConsentTitle.Text = T("Lige en ting før du starter", "Quick heads-up");
            ConsentP1.Text = T("Loopara optager det, du gør med tastatur og mus, og gentager det for dig. Den rører ikke spillets filer og læser ikke noget fra spillet.",
                               "Loopara records what you do with your keyboard and mouse and repeats it for you. It doesn't touch the game's files or read anything from the game.");
            ConsentP2.Text = T("F7 starter og stopper optagelsen. F6 afspiller og stopper - når som helst, også inde i spillet.",
                               "F7 starts and stops recording. F6 plays and stops - at any time, even in-game.");
            ConsentP3.Text = T("Nogle spil har regler mod makroer. Dem må du selv holde øje med.",
                               "Some games have rules against macros. Keep an eye on those yourself.");
            ConsentOk.Text = T("Forstået", "Got it");
            if (_trayShow != null)
            {
                _trayShow.Text = T("Vis Loopara", "Show Loopara");
                _trayQuit.Text = T("Afslut", "Quit");
            }
        }

        // ---------- Første start og sprog ----------

        private bool SetupDone => _store["lang"] != "" && _store.Flag("accepted");

        private void SetLanguage(string lang)
        {
            _store["lang"] = lang;
            Da = lang == "da";
            ApplyTexts();
            BuildRows();
            BuildSaved();
            UpdateUi();
            AfkTick();
        }

        private void PickDanish_Click(object sender, RoutedEventArgs e) => FinishLanguagePick("da");
        private void PickEnglish_Click(object sender, RoutedEventArgs e) => FinishLanguagePick("en");

        private void FinishLanguagePick(string lang)
        {
            SetLanguage(lang);
            Say(T("Klar.", "Ready."));
            if (!_store.Flag("accepted"))
            {
                ConsentOverlay.Opacity = 0;
                ConsentOverlay.Visibility = Visibility.Visible;
                ConsentOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)));
            }
            FadeOut(LanguageOverlay);
        }

        private void ConsentAccept_Click(object sender, RoutedEventArgs e)
        {
            _store.SetFlag("accepted", true);
            LangButton.Visibility = Visibility.Visible;
            FadeOut(ConsentOverlay);
        }

        private void Lang_Click(object sender, RoutedEventArgs e)
        {
            if (!SetupDone) return;
            SetLanguage(Da ? "en" : "da");
            Say(T("Sprog skiftet til dansk", "Language set to English"));
        }

        private static void FadeOut(UIElement el)
        {
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
            a.Completed += (s, e) =>
            {
                el.Visibility = Visibility.Collapsed;
                el.BeginAnimation(OpacityProperty, null);
                el.Opacity = 1;
            };
            el.BeginAnimation(OpacityProperty, a);
        }

        private void LoadSettings()
        {
            RepeatBox.Text = _store["repeat"];
            string sp = _store["speed"];
            (sp == "0.5" ? Speed05 : sp == "2" ? Speed2 : sp == "4" ? Speed4 : Speed1).IsChecked = true;
            MovesBox.IsChecked = _store.Flag("moves");
            HumanBox.IsChecked = _store.Flag("human");
            SmartBox.IsChecked = _store.Flag("smart");
            AfkBox.IsChecked = _store.Flag("afk");
            int min = _store.Int("afkMin", 10);
            (min == 5 ? Afk5 : min == 15 ? Afk15 : Afk10).IsChecked = true;
            string act = _store["afkAction"];
            (act == "wiggle" ? AfkWiggle : act == "walk" ? AfkWalk : AfkJump).IsChecked = true;
            AfkDetails.Visibility = AfkBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _store["repeat"] = RepeatBox.Text.Trim();
            _store["speed"] = Speed05.IsChecked == true ? "0.5" : Speed2.IsChecked == true ? "2" : Speed4.IsChecked == true ? "4" : "1";
            _store.SetFlag("moves", MovesBox.IsChecked == true);
            _store.SetFlag("human", HumanBox.IsChecked == true);
            _store.SetFlag("smart", SmartBox.IsChecked == true);
            _store.SetFlag("afk", AfkBox.IsChecked == true);
            _store["afkMin"] = Afk5.IsChecked == true ? "5" : Afk15.IsChecked == true ? "15" : "10";
            _store["afkAction"] = AfkWiggle.IsChecked == true ? "wiggle" : AfkWalk.IsChecked == true ? "walk" : "jump";
            AfkDetails.Visibility = AfkBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (sender == AfkBox && AfkBox.IsChecked == true) _lastAfk = DateTime.MinValue;
            if (sender == Speed05 || sender == Speed1 || sender == Speed2 || sender == Speed4) UpdateUi();
            AfkTick();
        }

        private double Speed => Speed05.IsChecked == true ? 0.5 : Speed2.IsChecked == true ? 2 : Speed4.IsChecked == true ? 4 : 1;

        /// <summary>Sekunder med komma på dansk og punktum på engelsk.</summary>
        private static string Sec(double ms) => (ms / 1000.0).ToString("0.0", Da ? new CultureInfo("da-DK") : CultureInfo.InvariantCulture) + " s";

        private static int Num(string s, int fallback) =>
            int.TryParse((s ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= 0 ? v : fallback;

        private void Digits(object sender, TextCompositionEventArgs e)
        {
            foreach (char c in e.Text) if (!char.IsDigit(c)) { e.Handled = true; return; }
        }

        // ---------- Listen med trin ----------

        private static string KeyName(int vk)
        {
            var k = KeyInterop.KeyFromVirtualKey(vk);
            string n = k.ToString();
            if (n.Length == 2 && n[0] == 'D' && char.IsDigit(n[1])) return n.Substring(1);
            switch (k)
            {
                case Key.Return: return "Enter";
                case Key.Space: return T("Mellemrum", "Space");
                case Key.LeftShift: case Key.RightShift: return "Shift";
                case Key.LeftCtrl: case Key.RightCtrl: return "Ctrl";
                case Key.LeftAlt: case Key.RightAlt: return "Alt";
                case Key.Back: return "Backspace";
                case Key.None: return "#" + vk;
                default: return n;
            }
        }

        private static string BtnName(MouseBtn b) =>
            b == MouseBtn.Right ? T("Højre", "Right") : b == MouseBtn.Middle ? T("Midt", "Middle") : b == MouseBtn.X1 ? "X1" : b == MouseBtn.X2 ? "X2" : T("Venstre", "Left");

        private static string KeyMode(StepKind k) =>
            k == StepKind.KeyDown ? T("Hold", "Hold") : k == StepKind.KeyUp ? T("Slip", "Release") : T("Tryk", "Tap");

        private string Describe(Step s)
        {
            switch (s.Kind)
            {
                case StepKind.Press: return T($"Tryk {KeyName(s.Vk)}", $"Press {KeyName(s.Vk)}");
                case StepKind.KeyDown: return T($"Hold {KeyName(s.Vk)} nede", $"Hold {KeyName(s.Vk)}");
                case StepKind.KeyUp: return T($"Slip {KeyName(s.Vk)}", $"Release {KeyName(s.Vk)}");
                case StepKind.Click: return T($"Klik {s.X}, {s.Y}", $"Click {s.X}, {s.Y}");
                case StepKind.Down: return T($"Ned {s.X}, {s.Y}", $"Down {s.X}, {s.Y}");
                case StepKind.Up: return T($"Op {s.X}, {s.Y}", $"Up {s.X}, {s.Y}");
                case StepKind.Move:
                    return s.Path != null ? T($"Musebane  ·  {s.Path.Count} punkter", $"Mouse path  ·  {s.Path.Count} points")
                                          : T($"Flyt til {s.X}, {s.Y}", $"Move to {s.X}, {s.Y}");
                case StepKind.Scroll:
                    int n = Math.Max(1, Math.Abs(s.Delta) / 120);
                    return s.Delta >= 0 ? T($"Scroll op {n}", $"Scroll up {n}") : T($"Scroll ned {n}", $"Scroll down {n}");
                default: return T("Vent", "Wait");
            }
        }

        private static string StepIcon(Step s) =>
            s.IsKey ? "" : s.IsMouseButton ? "" : s.Kind == StepKind.Move ? "" : s.Kind == StepKind.Scroll ? "" : "";

        private void Changed()
        {
            _store.SaveMacro(_steps);
            BuildRows();
        }

        private void BuildRows()
        {
            StepsList.Children.Clear();
            int shown = Math.Min(_steps.Count, MaxRows);
            for (int i = 0; i < shown; i++) StepsList.Children.Add(Row(i));
            if (_steps.Count > shown)
                StepsList.Children.Add(new TextBlock
                {
                    Text = T($"… og {_steps.Count - shown} trin mere", $"… and {_steps.Count - shown} more steps"),
                    FontSize = 12, Foreground = Muted, Margin = new Thickness(30, 8, 0, 2)
                });
            bool any = _steps.Count > 0;
            EmptyBox.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            ListScroll.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            ClearButton.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            MacroLabel.Text = T("MAKRO", "MACRO") + (any ? $"  ·  {_steps.Count} {T("trin", "steps")}  ·  {Sec(Step.TotalMs(_steps))}" : "");
            if (!Busy) UpdateUi();
        }

        private FrameworkElement Row(int i)
        {
            var s = _steps[i];
            var g = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 4, 0, 0), Height = 32 };
            foreach (var w in new[] { new GridLength(30), new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(84), new GridLength(30) })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });

            var num = new Border
            {
                MinWidth = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = AccentSoft, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(5, 0, 5, 0),
                Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            g.Children.Add(num);

            // Hvad trinnet gør - klik for at vælge en ny tast eller et nyt sted
            bool capturing = s == _capturing;
            var what = new Button { Style = (Style)FindResource("Ghost"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 6, 0) };
            what.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = StepIcon(s), FontFamily = (FontFamily)FindResource("Icons"), FontSize = 12, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) },
                    new TextBlock { Text = capturing ? T("Tryk på en tast…", "Press a key…") : Describe(s), FontSize = 12.5,
                                    Foreground = capturing ? AccentText : (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }
                }
            };
            if (s.IsKey)
            {
                what.ToolTip = T("Klik og tryk så på den tast, den skal bruge", "Click, then press the key it should use");
                what.Click += (o, e) => StartCapture(s);
            }
            else if (s.HasPoint && s.Path == null)
            {
                what.ToolTip = T("Klik for at flytte stedet", "Click to move the spot");
                what.Click += (o, e) => OpenPicker(i);
            }
            else what.Cursor = Cursors.Arrow;
            Grid.SetColumn(what, 1);
            g.Children.Add(what);

            // Lille knap til at skifte: museknap, tryk/hold/slip eller scroll-retning
            Button chip = null;
            if (s.IsMouseButton)
            {
                chip = Chip(BtnName(s.Btn), T("Klik for at skifte knap", "Click to switch button"));
                chip.Click += (o, e) => { s.Btn = s.Btn == MouseBtn.Left ? MouseBtn.Right : s.Btn == MouseBtn.Right ? MouseBtn.Middle : MouseBtn.Left; Changed(); };
            }
            else if (s.IsKey)
            {
                chip = Chip(KeyMode(s.Kind), T("Tryk: tryk én gang  ·  Hold: hold nede  ·  Slip: slip igen", "Tap: press once  ·  Hold: keep it down  ·  Release: let go"));
                chip.Click += (o, e) => { s.Kind = s.Kind == StepKind.Press ? StepKind.KeyDown : s.Kind == StepKind.KeyDown ? StepKind.KeyUp : StepKind.Press; Changed(); };
            }
            else if (s.Kind == StepKind.Scroll)
            {
                chip = Chip(s.Delta >= 0 ? "↑" : "↓", T("Klik for at skifte retning", "Click to switch direction"));
                chip.Click += (o, e) => { s.Delta = -s.Delta; Changed(); };
            }
            if (chip != null)
            {
                Grid.SetColumn(chip, 2);
                g.Children.Add(chip);
            }

            var delayGrid = new Grid { Margin = new Thickness(6, 0, 0, 0) };
            var delay = new TextBox { Style = (Style)FindResource("Input"), Text = s.Delay.ToString(CultureInfo.InvariantCulture) };
            delay.ToolTip = T("Ventetid efter dette trin", "Wait after this step");
            delay.PreviewTextInput += Digits;
            delay.TextChanged += (o, e) =>
            {
                s.Delay = Math.Min(3600000, Num(delay.Text, 0));
                _store.SaveMacro(_steps);
                MacroLabel.Text = T("MAKRO", "MACRO") + $"  ·  {_steps.Count} {T("trin", "steps")}  ·  {Sec(Step.TotalMs(_steps))}";
            };
            delayGrid.Children.Add(delay);
            delayGrid.Children.Add(new TextBlock { Text = "ms", FontSize = 11.5, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0), IsHitTestVisible = false });
            Grid.SetColumn(delayGrid, 3);
            g.Children.Add(delayGrid);

            var del = new Button { Style = (Style)FindResource("Ghost"), Content = "", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 10, Padding = new Thickness(7, 6, 7, 6), HorizontalAlignment = HorizontalAlignment.Right };
            del.ToolTip = T("Fjern", "Remove");
            del.Click += (o, e) => { if (_capturing == s) _capturing = null; _steps.Remove(s); Changed(); };
            Grid.SetColumn(del, 4);
            g.Children.Add(del);
            return g;
        }

        private Button Chip(string text, string tip) =>
            new Button { Style = (Style)FindResource("Small"), Content = text, MinWidth = 62, Padding = new Thickness(8, 4, 8, 4), ToolTip = tip };

        private void StartCapture(Step s)
        {
            if (Busy) return;
            _capturing = s;
            BuildRows();
            Activate();
            Keyboard.Focus(this);
        }

        private void CaptureKey(object sender, KeyEventArgs e)
        {
            if (_capturing == null) return;
            e.Handled = true;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k != Key.Escape)
            {
                int vk = KeyInterop.VirtualKeyFromKey(k);
                if (vk > 0) _capturing.Vk = vk;
            }
            _capturing = null;
            Changed();
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            if (Busy) return;
            var menu = new ContextMenu { PlacementTarget = AddButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            void Item(string text, Action a) { var m = new MenuItem { Header = text }; m.Click += (o, ev) => a(); menu.Items.Add(m); }
            Item(T("Tast", "Key"), () =>
            {
                var s = new Step { Kind = StepKind.Press, Vk = 0x45, Hold = 60, Delay = 300 };
                _steps.Add(s);
                Changed();
                StartCapture(s);
                ListScroll.ScrollToEnd();
            });
            Item(T("Klik et sted", "Click a spot"), () => OpenPicker(-1));
            Item(T("Vent", "Wait"), () =>
            {
                _steps.Add(new Step { Kind = StepKind.Wait, Delay = 1000 });
                Changed();
                ListScroll.ScrollToEnd();
            });
            AddButton.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            if (Busy) return;
            _capturing = null;
            _steps.Clear();
            Changed();
            Say(T("Makroen er tom", "Macro cleared"));
        }

        private void OpenPicker(int edit)
        {
            if (Busy) return;
            string hint = edit < 0
                ? T("Klik de steder, den skal klikke   ·   Højreklik eller Esc, når du er færdig", "Click the places it should click   ·   Right-click or Esc when done")
                : T($"Klik det nye sted for trin {edit + 1}   ·   Esc for at annullere", $"Click the new place for step {edit + 1}   ·   Esc to cancel");
            int before = _steps.Count;
            var picker = new PickerWindow(_steps, edit, hint, (x, y) =>
            {
                if (edit < 0) _steps.Add(new Step { Kind = StepKind.Click, X = x, Y = y, Hold = 50, Delay = 500 });
                else { _steps[edit].X = x; _steps[edit].Y = y; }
            });
            picker.Closed += (o, e) =>
            {
                Changed();
                ShowWindow();
                if (edit < 0 && _steps.Count > before)
                {
                    Say(T($"{_steps.Count - before} klik tilføjet", $"{_steps.Count - before} click(s) added"));
                    ListScroll.ScrollToEnd();
                }
            };
            Hide();
            picker.Show();
        }

        // ---------- Gemte makroer ----------

        private void BuildSaved()
        {
            SavedList.Children.Clear();
            foreach (var name in _store.Saved())
            {
                var b = new Button { Style = (Style)FindResource("Small"), Content = name, Margin = new Thickness(0, 0, 6, 6), FontWeight = FontWeights.Normal };
                b.ToolTip = T("Klik for at hente  ·  højreklik for at slette", "Click to load  ·  right-click to delete");
                b.Click += (o, e) =>
                {
                    if (Busy) return;
                    _capturing = null;
                    _steps.Clear();
                    _steps.AddRange(_store.Load(name));
                    Changed();
                    Say(T($"Hentede \"{name}\"", $"Loaded \"{name}\""));
                };
                var del = new MenuItem { Header = T($"Slet \"{name}\"", $"Delete \"{name}\"") };
                del.Click += (o, e) => { _store.Delete(name); BuildSaved(); Say(T($"Slettede \"{name}\"", $"Deleted \"{name}\"")); };
                b.ContextMenu = new ContextMenu { Items = { del } };
                SavedList.Children.Add(b);
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            string name = SaveName.Text.Trim();
            if (_steps.Count == 0) { Say(T("Optag eller tilføj trin, før du gemmer", "Record or add steps before saving")); return; }
            if (!Store.ValidName(name)) { Say(T("Skriv et navn først", "Type a name first")); SaveName.Focus(); return; }
            _store.SaveAs(name, _steps);
            SaveName.Text = "";
            Keyboard.ClearFocus();
            BuildSaved();
            Say(T($"Gemt som \"{name}\"", $"Saved as \"{name}\""));
        }

        private void SaveName_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) Save_Click(sender, e);
        }

        // ---------- Optag ----------

        private void ToggleRecord(bool fromHotkey)
        {
            if (!SetupDone) { ShowWindow(); return; }
            if (_countdown > 0) { CancelCountdown(); return; }
            if (Recording) { StopRecording(); return; }
            if (_player.Running) { Say(T("Stop afspilningen først (F6)", "Stop playback first (F6)")); return; }
            _capturing = null;
            if (fromHotkey) { StartRecording(); return; }
            StartCountdown(3, "rec", T("Skift til dit spil…", "Switch to your game…"), StartRecording);
        }

        private void StartRecording()
        {
            Recorder.Start();
            _recStartedAt = DateTime.Now;
            Say(T("Optager… tryk F7 for at stoppe", "Recording… press F7 to stop"));
            UpdateUi();
        }

        private void StopRecording()
        {
            long stopT = Recorder.Now;
            var raw = Recorder.Stop();
            var steps = MacroBuilder.Build(raw, MovesBox.IsChecked == true, stopT);
            if (steps.Count == 0) Say(T("Der blev ikke optaget noget", "Nothing was recorded"));
            else
            {
                _steps.Clear();
                _steps.AddRange(steps);
                _store.SaveMacro(_steps);
                Say(T($"Optog {steps.Count} trin  ·  {Sec(Step.TotalMs(steps))}", $"Recorded {steps.Count} steps  ·  {Sec(Step.TotalMs(steps))}"));
            }
            BuildRows();
            UpdateUi();
        }

        // ---------- Afspil ----------

        private void TogglePlay(bool fromHotkey)
        {
            if (!SetupDone) { ShowWindow(); return; }
            if (_countdown > 0) { CancelCountdown(); return; }
            if (_player.Running) { StopRun(T("Stoppet", "Stopped")); return; }
            if (Recording) { Say(T("Stop optagelsen først (F7)", "Stop recording first (F7)")); return; }
            if (_steps.Count == 0) { Say(T("Optag eller tilføj noget først", "Record or add something first")); ShowWindow(); return; }
            _capturing = null;

            var fg = Native.Foreground();
            if (fromHotkey && Native.IsUsable(fg)) { Begin(fg); return; }
            StartCountdown(3, "play", T("Skift til dit spil…", "Switch to your game…"), () =>
            {
                var w = Native.Foreground();
                Begin(Native.IsUsable(w) ? w : IntPtr.Zero);
            });
        }

        private void Begin(IntPtr target)
        {
            _target = target;
            if (target != IntPtr.Zero) _afkTarget = target;
            _lastRepeat = Num(RepeatBox.Text, 0);
            bool smart = SmartBox.IsChecked == true;
            if (smart) InputWatcher.Start();
            _player.Start(_steps, _lastRepeat, Speed, HumanBox.IsChecked == true, smart, target);
            _startedAt = DateTime.Now;
            Say(target != IntPtr.Zero ? T($"Afspiller i \"{Short(Native.Title(target))}\"", $"Playing in \"{Short(Native.Title(target))}\"") : T("Afspiller", "Playing"));
            UpdateUi();
        }

        private void StopRun(string why)
        {
            int n = _player.Actions;
            _player.Stop();
            InputWatcher.Stop();
            Say($"{why}  ·  {n:N0} {T("handlinger", "actions")}  ·  {DateTime.Now - _startedAt:hh\\:mm\\:ss}");
            UpdateUi();
        }

        private void Finish(PlayState st)
        {
            if (st == PlayState.Idle) return;
            StopRun(st == PlayState.WindowGone ? T("Spillet blev lukket", "The game was closed") : T("Færdig", "Done"));
            if (!IsVisible) _tray.ShowBalloonTip(3000, "Loopara", LogText.Text.Substring(7), WF.ToolTipIcon.Info);
        }

        // ---------- Nedtælling (giver tid til at skifte til spillet) ----------

        private void StartCountdown(int seconds, string kind, string what, Action done)
        {
            _countdown = seconds;
            _countdownKind = kind;
            _countdownWhat = what;
            _countdownDone = done;
            _cd.Stop();
            _cd.Start();
            UpdateUi();
        }

        private void CountdownTick(object sender, EventArgs e)
        {
            _countdown--;
            if (_countdown <= 0)
            {
                _cd.Stop();
                _countdown = 0;
                var done = _countdownDone;
                _countdownDone = null;
                done?.Invoke();
            }
            UpdateUi();
        }

        private void CancelCountdown()
        {
            _cd.Stop();
            _countdown = 0;
            _countdownDone = null;
            Say(T("Annulleret", "Cancelled"));
            UpdateUi();
        }

        // ---------- Visning ----------

        private void UpdateUi()
        {
            bool play = _player.Running, rec = Recording, counting = _countdown > 0;
            bool idle = !play && !rec && !counting;
            MacroPanel.IsEnabled = idle;
            MacroPanel.Opacity = idle ? 1 : 0.55;

            if (counting)
            {
                Dot.Fill = Amber;
                StateText.Text = _countdownWhat;
                BigText.Text = _countdown.ToString();
                SubText.Text = _countdownKind == "rec" ? T("optagelsen starter om lidt", "recording starts in a moment")
                             : _countdownKind == "play" ? T("afspilningen starter om lidt", "playback starts in a moment")
                             : T("klik ind i dit spil", "click into your game");
                TimeText.Text = "";
            }
            else if (rec) RecordingText();
            else if (play) PlayingText();
            else
            {
                Dot.Fill = Muted;
                StateText.Text = T("Klar", "Ready");
                BigText.Text = _steps.Count.ToString("N0");
                SubText.Text = _steps.Count == 0 ? T("optag eller tilføj trin herunder", "record or add steps below")
                             : T($"trin klar  ·  {Sec(Step.TotalMs(_steps) / Speed)} pr. runde", $"steps ready  ·  {Sec(Step.TotalMs(_steps) / Speed)} per loop");
                TimeText.Text = "";
            }

            // Optag-knappen
            bool recCancel = counting && _countdownKind == "rec";
            RecordIcon.Text = rec || recCancel ? "" : "";
            RecordLabel.Text = recCancel ? T("Annuller", "Cancel") : rec ? "Stop" : T("Optag", "Record");
            RecordButton.Background = rec ? Red : Brushes.Transparent;
            RecordButton.BorderBrush = rec ? Red : Outline;
            RecordButton.Foreground = rec ? Brushes.White : (Brush)FindResource("Text");
            RecordIcon.Foreground = rec || recCancel ? RecordButton.Foreground : Red;
            RecordButton.IsEnabled = !play && !(counting && _countdownKind != "rec");
            RecordButton.Opacity = RecordButton.IsEnabled ? 1 : 0.4;

            // Afspil-knappen
            bool playCancel = counting && _countdownKind == "play";
            PlayIcon.Text = play || playCancel ? "" : "";
            PlayLabel.Text = playCancel ? T("Annuller", "Cancel") : play ? "Stop" : T("Afspil", "Play");
            bool filled = !play && !playCancel;
            PlayButton.Background = filled ? Accent : Brushes.Transparent;
            PlayButton.BorderBrush = filled ? Accent : Outline;
            PlayButton.Foreground = filled ? Brushes.White : play ? Red : (Brush)FindResource("Text");
            PlayButton.IsEnabled = !rec && !(counting && _countdownKind != "play");
            PlayButton.Opacity = PlayButton.IsEnabled ? 1 : 0.4;

            if (_trayPlay != null)
            {
                _trayPlay.Text = play ? T("Stop afspilning", "Stop playback") : T("Afspil", "Play");
                _trayRecord.Text = rec ? T("Stop optagelse", "Stop recording") : T("Optag", "Record");
                _tray.Text = "Loopara - " + StateText.Text;
            }
        }

        private void RecordingText()
        {
            Dot.Fill = Red;
            StateText.Text = T("Optager", "Recording");
            var t = DateTime.Now - _recStartedAt;
            BigText.Text = $"{(int)t.TotalMinutes}:{t.Seconds:00}";
            SubText.Text = T($"{Recorder.Count:N0} hændelser  ·  F7 stopper", $"{Recorder.Count:N0} events  ·  F7 stops");
            TimeText.Text = "";
        }

        private void PlayingText()
        {
            var st = _player.State;
            bool waiting = st == PlayState.WaitWindow || st == PlayState.WaitUser;
            Dot.Fill = waiting ? Amber : Green;
            StateText.Text = waiting ? T("Pause", "Paused") : T("Afspiller", "Playing");
            BigText.Text = _player.Actions.ToString("N0");
            TimeText.Text = (DateTime.Now - _startedAt).ToString(@"hh\:mm\:ss");
            if (st == PlayState.WaitWindow) SubText.Text = T("venter: spillet er ikke i front", "waiting: the game isn't in front");
            else if (st == PlayState.WaitUser) SubText.Text = T("venter, mens du selv spiller", "waiting while you play yourself");
            else SubText.Text = _lastRepeat > 0 ? T($"handlinger  ·  runde {_player.Loop} af {_lastRepeat}", $"actions  ·  loop {_player.Loop} of {_lastRepeat}")
                                                : T($"handlinger  ·  runde {_player.Loop}", $"actions  ·  loop {_player.Loop}");
        }

        private void UiTick(object sender, EventArgs e)
        {
            if (Recording) RecordingText();
            else if (_player.Running) PlayingText();
            if (++_uiTicks % 10 == 0) AfkTick();
        }

        // ---------- Anti-AFK ----------

        private IntPtr AfkTarget()
        {
            if (_afkTarget != IntPtr.Zero && Native.IsWindow(_afkTarget)) return _afkTarget;
            return Native.FindRoblox();
        }

        private void AfkTick()
        {
            if (AfkBox.IsChecked != true || !SetupDone) return;
            if (_player.Running) { AfkStatus.Text = T("Holder pause, mens makroen kører", "Resting while the macro plays"); return; }
            if (Recording) { AfkStatus.Text = T("Holder pause, mens du optager", "Resting while you record"); return; }
            var target = AfkTarget();
            if (target == IntPtr.Zero || !Native.IsWindow(target))
            {
                AfkStatus.Text = T("Intet spil fundet  ·  start Roblox eller vælg et vindue", "No game found  ·  open Roblox or pick a window");
                return;
            }
            int minutes = Afk5.IsChecked == true ? 5 : Afk15.IsChecked == true ? 15 : 10;
            double need = minutes * 60.0;
            // Tæller fra sidste gang DU rørte PC'en - eller fra sidste anti-AFK-tryk
            double idle = Math.Min(Native.IdleMs() / 1000.0, (DateTime.Now - _lastAfk).TotalSeconds);
            var left = TimeSpan.FromSeconds(Math.Max(0, need - idle));
            AfkStatus.Text = $"{Short(Native.Title(target))}  ·  {T("næste om", "next in")} {(int)left.TotalMinutes}:{left.Seconds:00}"
                           + (_afkCount > 0 ? $"  ·  {_afkCount}×" : "");
            if (idle < need || _afkBusy || _countdown > 0) return;

            _afkBusy = true;
            _lastAfk = DateTime.Now;
            string act = _store["afkAction"];
            Task.Run(() =>
            {
                if (!Native.ForceForeground(target)) return false;
                Thread.Sleep(350);
                if (act == "wiggle") Native.Wiggle();
                else if (act == "walk") { Native.Press(0x57, 250); Thread.Sleep(120); Native.Press(0x53, 250); }
                else Native.Press(0x20, 90);
                return true;
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                _afkBusy = false;
                if (t.Status == TaskStatus.RanToCompletion && t.Result) { _afkCount++; Say(T("Anti-AFK: holdt dig aktiv", "Anti-AFK: kept you active")); }
                else Say(T("Anti-AFK: kunne ikke hente spillet frem", "Anti-AFK: couldn't bring the game to front"));
            })));
        }

        private void PickWindow_Click(object sender, RoutedEventArgs e)
        {
            if (Busy) return;
            StartCountdown(3, "pick", T("Klik ind i spillet…", "Click into your game…"), () =>
            {
                var w = Native.Foreground();
                if (Native.IsUsable(w))
                {
                    _afkTarget = w;
                    Say(T($"Anti-AFK bruger nu \"{Short(Native.Title(w))}\"", $"Anti-AFK now uses \"{Short(Native.Title(w))}\""));
                }
                else Say(T("Fandt intet vindue - prøv igen", "No window found - try again"));
                AfkTick();
            });
        }

        // ---------- Systembakke ----------

        private void SetupTray()
        {
            var menu = new WF.ContextMenuStrip();
            _trayShow = (WF.ToolStripMenuItem)menu.Items.Add(T("Vis Loopara", "Show Loopara"), null, (s, e) => ShowWindow());
            _trayPlay = (WF.ToolStripMenuItem)menu.Items.Add(T("Afspil", "Play"), null, (s, e) => TogglePlay(false));
            _trayRecord = (WF.ToolStripMenuItem)menu.Items.Add(T("Optag", "Record"), null, (s, e) => ToggleRecord(false));
            menu.Items.Add(new WF.ToolStripSeparator());
            _trayQuit = (WF.ToolStripMenuItem)menu.Items.Add(T("Afslut", "Quit"), null, (s, e) => Quit());
            _tray = new WF.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetEntryAssembly().Location),
                ContextMenuStrip = menu,
                Text = "Loopara",
                Visible = true
            };
            _tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowWindow(); };
        }

        private void HideToTray()
        {
            Hide();
            if (_store.Flag("tip")) return;
            _store.SetFlag("tip", true);
            _tray.ShowBalloonTip(4000, "Loopara",
                T("Kører stadig her i systembakken. F6 og F7 virker stadig. Højreklik for at afslutte.", "Still running in the tray, and F6/F7 still work. Right-click to quit."),
                WF.ToolTipIcon.Info);
        }

        public void ShowWindow()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void Quit()
        {
            _exiting = true;
            _player.Stop();
            Recorder.Stop();
            InputWatcher.Stop();
            _tray.Visible = false;
            _tray.Dispose();
            Application.Current.Shutdown();
        }

        private void Say(string msg) => LogText.Text = DateTime.Now.ToString("HH:mm") + "  " + msg;

        private static string Short(string s) => s.Length > 30 ? s.Substring(0, 29) + "…" : s;

        private IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x0312) return IntPtr.Zero;
            handled = true;
            if (w.ToInt32() == 1) TogglePlay(true);
            else if (w.ToInt32() == 2) ToggleRecord(true);
            return IntPtr.Zero;
        }

        private void Record_Click(object sender, RoutedEventArgs e) => ToggleRecord(false);
        private void Play_Click(object sender, RoutedEventArgs e) => TogglePlay(false);
        private void Hide_Click(object sender, RoutedEventArgs e) => HideToTray();
        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void Drag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    }
}
