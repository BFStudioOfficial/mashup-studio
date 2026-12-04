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

namespace Clickara
{
    public partial class MainWindow : Window
    {
        private static bool Da = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "da";
        private static string T(string da, string en) => Da ? da : en;

        private static readonly Brush Green = App.Brush("#3DDC97"), Red = App.Brush("#F2546B"), Amber = App.Brush("#F5B451"),
                                      Accent = App.Brush("#12A594"), AccentText = App.Brush("#4FD6C3"), AccentSoft = App.Brush("#2412A594"),
                                      Muted = App.Brush("#6B6D7C");

        private readonly Store _store = new Store();
        private readonly List<Step> _steps;
        private readonly Clicker _clicker = new Clicker();
        private readonly DispatcherTimer _ui = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly DispatcherTimer _cd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private WF.NotifyIcon _tray;
        private WF.ToolStripMenuItem _trayToggle, _trayShow, _trayQuit;

        private IntPtr _target, _afkTarget;
        private int _countdown, _afkCount, _uiTicks;
        private string _countdownWhat;
        private Action _countdownDone;
        private Step _capturing;
        private DateTime _startedAt, _lastAfk = DateTime.MinValue;
        private bool _afkBusy, _exiting, _loading = true, _lastRunWasSpots;
        private int _lastRepeat;

        public MainWindow()
        {
            InitializeComponent();
            _steps = _store.LoadSteps();
            if (_store["lang"] != "") Da = _store["lang"] == "da";
            ApplyTexts();
            LoadSettings();
            _loading = false;

            RefreshMode();
            BuildRows();
            BuildPresets();
            SetupTray();
            UpdateUi();
            Say(T("Klar.", "Ready."));

            // Første start: sprog, derefter en kort forklaring - ligesom Novara
            if (!SetupDone) LangButton.Visibility = Visibility.Collapsed;
            if (_store["lang"] == "") LanguageOverlay.Visibility = Visibility.Visible;
            else if (!_store.Flag("accepted")) ConsentOverlay.Visibility = Visibility.Visible;

            _clicker.Finished += st => Dispatcher.BeginInvoke(new Action(() => Finish(st)));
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

        private bool Spots => SpotsTab.IsChecked == true;

        // ---------- Tekster og indstillinger ----------

        private void ApplyTexts()
        {
            SpotsTab.Content = T("Punkter", "Spots");
            SimpleTab.Content = T("Simpel", "Simple");
            AddButton.Content = T("+ Tilføj", "+ Add");
            ClearButton.Content = T("Ryd", "Clear");
            EmptyText.Text = T("Ingen punkter endnu. Tryk Tilføj og klik de steder, den skal klikke - eller hold musen over et sted og tryk F7.",
                               "No spots yet. Press Add and click the places it should click - or hover a spot and press F7.");
            RepeatLabel.Text = T("Gentag", "Repeat");
            RepeatSuffix.Text = T("gange  (tom = for evigt)", "times  (empty = forever)");
            HumanBox.Content = HumanBox2.Content = T("Menneskelig (små tilfældige afvigelser)", "Human-like (tiny random offsets)");
            SmartBox.Content = T("Pause, når jeg selv bruger musen", "Pause while I use the mouse");
            PresetLabel.Text = T("GEMTE SÆT", "SAVED SETS");
            PresetName.Tag = T("Navn, fx Farm-runde", "Name, e.g. Farm loop");
            SaveButton.Content = T("Gem", "Save");

            IntervalLabel.Text = T("KLIK HVER", "CLICK EVERY");
            ButtonLabel.Text = T("KNAP", "BUTTON");
            BtnLeft.Content = T("Venstre", "Left");
            BtnRight.Content = T("Højre", "Right");
            BtnDouble.Content = T("Dobbelt", "Double");
            LimitLabel.Text = T("STOP EFTER", "STOP AFTER");
            LimitSuffix.Text = T("klik  (tom = aldrig)", "clicks  (empty = never)");
            SimpleHint.Text = T("Klikker der, hvor musen er. Hold musen over stedet og tryk F6.",
                                "Clicks wherever your mouse is. Hover the spot and press F6.");

            AfkBox.Content = T("Anti-AFK, når du er væk", "Anti-AFK while you're away");
            Afk5.Content = "5 min"; Afk10.Content = "10 min"; Afk15.Content = "15 min";
            AfkJump.Content = T("Hop", "Jump");
            AfkWiggle.Content = T("Ryk musen", "Wiggle");
            AfkWalk.Content = T("Gå lidt", "Walk");
            PickWindowButton.Content = T("Vælg vindue", "Pick window");

            F6Text.Text = T("start/stop", "start/stop");
            F7Text.Text = T("nyt punkt ved musen", "add spot at mouse");

            LangButton.Content = Da ? "DA" : "EN";
            LangButton.ToolTip = T("Skift til engelsk", "Switch to Danish");
            ConsentTitle.Text = T("Lige en ting før du starter", "Quick heads-up");
            ConsentP1.Text = T("Clickara flytter musen og klikker for dig - de steder, du selv vælger. Den rører ikke spillets filer og læser ikke noget fra spillet.",
                               "Clickara moves your mouse and clicks for you - on the spots you pick. It doesn't touch the game's files or read anything from the game.");
            ConsentP2.Text = T("Tryk F6 for at starte og stoppe, når som helst - også inde i spillet.",
                               "Press F6 to start and stop at any time - even in-game.");
            ConsentP3.Text = T("Nogle spil har regler mod auto-klikkere. Dem må du selv holde øje med.",
                               "Some games have rules against auto-clickers. Keep an eye on those yourself.");
            ConsentOk.Text = T("Forstået", "Got it");
            if (_trayShow != null)
            {
                _trayShow.Text = T("Vis Clickara", "Show Clickara");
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
            UpdateCps();
            BuildRows();
            BuildPresets();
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
            (_store["mode"] == "simple" ? SimpleTab : SpotsTab).IsChecked = true;
            RepeatBox.Text = _store["repeat"];
            HumanBox.IsChecked = HumanBox2.IsChecked = _store.Flag("human");
            SmartBox.IsChecked = _store.Flag("smart");
            IntervalBox.Text = _store["interval"];
            (_store["button"] == "Right" ? BtnRight : _store["button"] == "Double" ? BtnDouble : BtnLeft).IsChecked = true;
            LimitBox.Text = _store["limit"];
            AfkBox.IsChecked = _store.Flag("afk");
            int min = _store.Int("afkMin", 10);
            (min == 5 ? Afk5 : min == 15 ? Afk15 : Afk10).IsChecked = true;
            string act = _store["afkAction"];
            (act == "wiggle" ? AfkWiggle : act == "walk" ? AfkWalk : AfkJump).IsChecked = true;
            UpdateCps();
            AfkDetails.Visibility = AfkBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (sender == HumanBox2) HumanBox.IsChecked = HumanBox2.IsChecked;
            if (sender == HumanBox) HumanBox2.IsChecked = HumanBox.IsChecked;
            _store["repeat"] = RepeatBox.Text.Trim();
            _store.SetFlag("human", HumanBox.IsChecked == true);
            _store.SetFlag("smart", SmartBox.IsChecked == true);
            _store["interval"] = IntervalBox.Text.Trim();
            _store["button"] = BtnRight.IsChecked == true ? "Right" : BtnDouble.IsChecked == true ? "Double" : "Left";
            _store["limit"] = LimitBox.Text.Trim();
            _store.SetFlag("afk", AfkBox.IsChecked == true);
            _store["afkMin"] = Afk5.IsChecked == true ? "5" : Afk15.IsChecked == true ? "15" : "10";
            _store["afkAction"] = AfkWiggle.IsChecked == true ? "wiggle" : AfkWalk.IsChecked == true ? "walk" : "jump";
            AfkDetails.Visibility = AfkBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (sender == AfkBox && AfkBox.IsChecked == true) _lastAfk = DateTime.MinValue;
            UpdateCps();
            AfkTick();
        }

        private void UpdateCps()
        {
            int ms = Num(IntervalBox.Text, 0);
            CpsText.Text = ms <= 0 ? "" : ms < 10 ? T("mindst 10 ms", "minimum 10 ms")
                         : T($"= {1000.0 / ms:0.#} klik i sekundet", $"= {1000.0 / ms:0.#} clicks per second");
        }

        private void Mode_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            _store["mode"] = Spots ? "spots" : "simple";
            RefreshMode();
        }

        private void RefreshMode()
        {
            SpotsPanel.Visibility = Spots ? Visibility.Visible : Visibility.Collapsed;
            SimplePanel.Visibility = Spots ? Visibility.Collapsed : Visibility.Visible;
            if (!_clicker.Running && _countdown == 0) UpdateUi();
        }

        private static int Num(string s, int fallback) =>
            int.TryParse((s ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= 0 ? v : fallback;

        private void Digits(object sender, TextCompositionEventArgs e)
        {
            foreach (char c in e.Text) if (!char.IsDigit(c)) { e.Handled = true; return; }
        }

        // ---------- Listen med punkter ----------

        private static string KindName(StepKind k) =>
            k == StepKind.Right ? T("Højre", "Right") : k == StepKind.Double ? T("Dobbelt", "Double") : k == StepKind.Key ? T("Tast", "Key") : T("Venstre", "Left");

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
                case Key.Back: return "Backspace";
                default: return n;
            }
        }

        private void BuildRows()
        {
            StepsList.Children.Clear();
            for (int i = 0; i < _steps.Count; i++) StepsList.Children.Add(Row(i));
            bool any = _steps.Count > 0;
            EmptyBox.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            ListScroll.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            ClearButton.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            SpotsLabel.Text = T("PUNKTER", "SPOTS") + (any ? "  ·  " + _steps.Count : "");
            if (!_clicker.Running && _countdown == 0) UpdateUi();
        }

        private FrameworkElement Row(int i)
        {
            var s = _steps[i];
            var g = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 4, 0, 0), Height = 32 };
            foreach (var w in new[] { new GridLength(30), new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(84), new GridLength(30) })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });

            var num = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = AccentSoft, HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            g.Children.Add(num);

            // Hvor: koordinater (klik for at flytte) eller tast (klik for at vælge en ny)
            bool key = s.Kind == StepKind.Key;
            var where = new Button { Style = (Style)FindResource("Ghost"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 6, 0) };
            where.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = key ? "" : "", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 12, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) },
                    new TextBlock { Text = key ? KeyName(s.Vk) : $"{s.X}, {s.Y}", FontSize = 12.5, Foreground = (Brush)FindResource("Text"), VerticalAlignment = VerticalAlignment.Center }
                }
            };
            where.ToolTip = key ? T("Klik og tryk så på den tast, der skal trykkes", "Click, then press the key it should press")
                                : T("Klik for at flytte punktet", "Click to move this spot");
            where.Click += (o, e) => { if (key) StartCapture(s, where); else OpenPicker(i); };
            Grid.SetColumn(where, 1);
            g.Children.Add(where);

            var kind = new Button { Style = (Style)FindResource("Small"), Content = KindName(s.Kind), MinWidth = 70, Padding = new Thickness(8, 4, 8, 4) };
            kind.ToolTip = T("Klik for at skifte: venstre, højre, dobbelt eller tast", "Click to switch: left, right, double or key");
            kind.Click += (o, e) =>
            {
                s.Kind = (StepKind)(((int)s.Kind + 1) % 4);
                if (s.Kind != StepKind.Key && s.X == 0 && s.Y == 0) { var c = Native.Cursor(); s.X = c.X; s.Y = c.Y; }
                _store.SaveSteps(_steps);
                BuildRows();
            };
            Grid.SetColumn(kind, 2);
            g.Children.Add(kind);

            var delayGrid = new Grid { Margin = new Thickness(6, 0, 0, 0) };
            var delay = new TextBox { Style = (Style)FindResource("Input"), Text = s.Delay.ToString(CultureInfo.InvariantCulture) };
            delay.ToolTip = T("Ventetid efter dette trin", "Wait after this step");
            delay.PreviewTextInput += Digits;
            delay.TextChanged += (o, e) => { s.Delay = Math.Min(3600000, Num(delay.Text, 0)); _store.SaveSteps(_steps); };
            delayGrid.Children.Add(delay);
            delayGrid.Children.Add(new TextBlock { Text = "ms", FontSize = 11.5, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0), IsHitTestVisible = false });
            Grid.SetColumn(delayGrid, 3);
            g.Children.Add(delayGrid);

            var del = new Button { Style = (Style)FindResource("Ghost"), Content = "", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 10, Padding = new Thickness(7, 6, 7, 6), HorizontalAlignment = HorizontalAlignment.Right };
            del.ToolTip = T("Fjern", "Remove");
            del.Click += (o, e) => { _steps.Remove(s); _store.SaveSteps(_steps); BuildRows(); };
            Grid.SetColumn(del, 4);
            g.Children.Add(del);
            return g;
        }

        private void StartCapture(Step s, Button b)
        {
            _capturing = s;
            b.Content = new TextBlock { Text = T("Tryk på en tast…", "Press a key…"), FontSize = 12.5, Foreground = AccentText };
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
                _store.SaveSteps(_steps);
            }
            _capturing = null;
            BuildRows();
        }

        private void Add_Click(object sender, RoutedEventArgs e) => OpenPicker(-1);

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            _steps.Clear();
            _store.SaveSteps(_steps);
            BuildRows();
            Say(T("Alle punkter fjernet", "All spots removed"));
        }

        private Step NewStep(int x, int y)
        {
            var last = _steps.Count > 0 ? _steps[_steps.Count - 1] : null;
            return new Step
            {
                X = x, Y = y,
                Delay = last?.Delay ?? 500,
                Kind = last != null && last.Kind != StepKind.Key ? last.Kind : StepKind.Left
            };
        }

        private void OpenPicker(int edit)
        {
            if (_clicker.Running || _countdown > 0) return;
            string hint = edit < 0
                ? T("Klik de steder, den skal klikke   ·   Højreklik eller Esc, når du er færdig", "Click the places it should click   ·   Right-click or Esc when done")
                : T($"Klik det nye sted for punkt {edit + 1}   ·   Esc for at annullere", $"Click the new place for spot {edit + 1}   ·   Esc to cancel");
            int before = _steps.Count;
            var picker = new PickerWindow(_steps, edit, hint, (x, y) =>
            {
                if (edit < 0) _steps.Add(NewStep(x, y));
                else { _steps[edit].X = x; _steps[edit].Y = y; }
            });
            picker.Closed += (o, e) =>
            {
                _store.SaveSteps(_steps);
                BuildRows();
                ShowWindow();
                if (edit < 0 && _steps.Count > before) Say(T($"{_steps.Count - before} punkt(er) tilføjet", $"{_steps.Count - before} spot(s) added"));
            };
            Hide();
            picker.Show();
        }

        // ---------- Gemte sæt ----------

        private void BuildPresets()
        {
            PresetList.Children.Clear();
            foreach (var name in _store.Presets())
            {
                var b = new Button { Style = (Style)FindResource("Small"), Content = name, Margin = new Thickness(0, 0, 6, 6), FontWeight = FontWeights.Normal };
                b.ToolTip = T("Klik for at hente  ·  højreklik for at slette", "Click to load  ·  right-click to delete");
                b.Click += (o, e) =>
                {
                    if (_clicker.Running) return;
                    _steps.Clear();
                    _steps.AddRange(_store.LoadPreset(name));
                    _store.SaveSteps(_steps);
                    BuildRows();
                    Say(T($"Hentede \"{name}\"", $"Loaded \"{name}\""));
                };
                var del = new MenuItem { Header = T($"Slet \"{name}\"", $"Delete \"{name}\"") };
                del.Click += (o, e) => { _store.DeletePreset(name); BuildPresets(); Say(T($"Slettede \"{name}\"", $"Deleted \"{name}\"")); };
                b.ContextMenu = new ContextMenu { Items = { del } };
                PresetList.Children.Add(b);
            }
        }

        private void SavePreset_Click(object sender, RoutedEventArgs e)
        {
            string name = PresetName.Text.Trim();
            if (_steps.Count == 0) { Say(T("Tilføj punkter, før du gemmer", "Add spots before saving")); return; }
            if (!Store.ValidName(name)) { Say(T("Skriv et navn først", "Type a name first")); PresetName.Focus(); return; }
            _store.SavePreset(name, _steps);
            PresetName.Text = "";
            Keyboard.ClearFocus();
            BuildPresets();
            Say(T($"Gemt som \"{name}\"", $"Saved as \"{name}\""));
        }

        private void PresetName_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SavePreset_Click(sender, e);
        }

        // ---------- Start / stop ----------

        private void Toggle(bool fromHotkey)
        {
            if (!SetupDone) { ShowWindow(); return; } // første opsætning ikke færdig
            if (_countdown > 0) { CancelCountdown(); return; }
            if (_clicker.Running) { StopRun(T("Stoppet", "Stopped")); return; }
            if (Spots && _steps.Count == 0) { Say(T("Tilføj mindst ét punkt først", "Add at least one spot first")); ShowWindow(); return; }

            var fg = Native.Foreground();
            if (fromHotkey && Native.IsUsable(fg)) { Begin(fg); return; }
            StartCountdown(3, T("Skift til dit spil…", "Switch to your game…"), () =>
            {
                var w = Native.Foreground();
                Begin(Native.IsUsable(w) ? w : IntPtr.Zero);
            });
        }

        private void Begin(IntPtr target)
        {
            _target = target;
            if (target != IntPtr.Zero) _afkTarget = target;
            bool human = HumanBox.IsChecked == true;
            _lastRunWasSpots = Spots;
            if (Spots)
            {
                _lastRepeat = Num(RepeatBox.Text, 0);
                bool smart = SmartBox.IsChecked == true;
                if (smart) InputWatcher.Start();
                _clicker.StartSpots(_steps, _lastRepeat, human, smart, target);
            }
            else
            {
                var kind = BtnRight.IsChecked == true ? StepKind.Right : BtnDouble.IsChecked == true ? StepKind.Double : StepKind.Left;
                _clicker.StartSimple(Math.Max(10, Num(IntervalBox.Text, 100)), kind, Num(LimitBox.Text, 0), human, target);
            }
            _startedAt = DateTime.Now;
            Say(target != IntPtr.Zero ? T($"Kører i \"{Short(Native.Title(target))}\"", $"Running in \"{Short(Native.Title(target))}\"") : T("Kører", "Running"));
            UpdateUi();
        }

        private void StopRun(string why)
        {
            int clicks = _clicker.Clicks;
            _clicker.Stop();
            InputWatcher.Stop();
            Say($"{why}  ·  {clicks:N0} {T("klik", "clicks")}  ·  {DateTime.Now - _startedAt:hh\\:mm\\:ss}");
            UpdateUi();
            BigText.Text = clicks.ToString("N0");
        }

        private void Finish(EngineState st)
        {
            if (st != EngineState.Idle)
            {
                string why = st == EngineState.WindowGone ? T("Spillet blev lukket", "The game was closed") : T("Færdig", "Done");
                StopRun(why);
                if (!IsVisible) _tray.ShowBalloonTip(3000, "Clickara", LogText.Text.Substring(7), WF.ToolTipIcon.Info);
            }
        }

        // ---------- Nedtælling (giver tid til at skifte til spillet) ----------

        private void StartCountdown(int seconds, string what, Action done)
        {
            _countdown = seconds;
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
            bool run = _clicker.Running, counting = _countdown > 0;
            ModeTabs.IsEnabled = SpotsPanel.IsEnabled = SimplePanel.IsEnabled = !run && !counting;
            ModeTabs.Opacity = SpotsPanel.Opacity = SimplePanel.Opacity = run || counting ? 0.55 : 1;

            if (counting)
            {
                Dot.Fill = Amber;
                StateText.Text = _countdownWhat;
                BigText.Text = _countdown.ToString();
                SubText.Text = T("starter om lidt", "starting in a moment");
                TimeText.Text = "";
            }
            else if (run) RunningText();
            else
            {
                Dot.Fill = Red;
                StateText.Text = T("Stoppet", "Stopped");
                SubText.Text = Spots ? (_steps.Count == 0 ? T("tilføj punkter herunder", "add spots below") : T($"{_steps.Count} punkter klar", $"{_steps.Count} spots ready"))
                                     : T("klik der, hvor musen er", "clicks where your mouse is");
                TimeText.Text = "";
            }

            MainIcon.Text = counting ? "" : run ? "" : "";
            MainLabel.Text = counting ? T("Annuller", "Cancel") : run ? "Stop" : "Start";
            bool filled = !run && !counting;
            MainButton.Background = filled ? Accent : Brushes.Transparent;
            MainButton.BorderBrush = filled ? Accent : App.Brush("#34363F");
            MainButton.Foreground = filled ? Brushes.White : run ? Red : (Brush)FindResource("Text");
            if (_trayToggle != null)
            {
                _trayToggle.Text = run ? "Stop" : "Start";
                _tray.Text = "Clickara - " + StateText.Text;
            }
        }

        private void RunningText()
        {
            var st = _clicker.State;
            bool waiting = st == EngineState.WaitWindow || st == EngineState.WaitUser;
            Dot.Fill = waiting ? Amber : Green;
            StateText.Text = waiting ? T("Pause", "Paused") : T("Kører", "Running");
            BigText.Text = _clicker.Clicks.ToString("N0");
            var elapsed = DateTime.Now - _startedAt;
            TimeText.Text = elapsed.ToString(@"hh\:mm\:ss");
            if (st == EngineState.WaitWindow) SubText.Text = T("venter: spillet er ikke i front", "waiting: the game isn't in front");
            else if (st == EngineState.WaitUser) SubText.Text = T("venter, mens du bruger musen", "waiting while you use the mouse");
            else if (_lastRunWasSpots)
                SubText.Text = _lastRepeat > 0 ? T($"klik  ·  runde {_clicker.Loop} af {_lastRepeat}", $"clicks  ·  loop {_clicker.Loop} of {_lastRepeat}")
                                               : T($"klik  ·  runde {_clicker.Loop}", $"clicks  ·  loop {_clicker.Loop}");
            else
            {
                double cps = elapsed.TotalSeconds > 0.5 ? _clicker.Clicks / elapsed.TotalSeconds : 0;
                SubText.Text = T($"klik  ·  {cps:0.0} i sekundet", $"clicks  ·  {cps:0.0} per second");
            }
        }

        private void UiTick(object sender, EventArgs e)
        {
            if (_clicker.Running) RunningText();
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
            if (_clicker.Running) { AfkStatus.Text = T("Holder pause, mens klikkeren kører", "Resting while the clicker runs"); return; }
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
            if (idle < need || _afkBusy) return;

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
            if (_clicker.Running) return;
            StartCountdown(3, T("Klik ind i spillet…", "Click into your game…"), () =>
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
            _trayShow = (WF.ToolStripMenuItem)menu.Items.Add(T("Vis Clickara", "Show Clickara"), null, (s, e) => ShowWindow());
            _trayToggle = (WF.ToolStripMenuItem)menu.Items.Add("Start", null, (s, e) => Toggle(false));
            menu.Items.Add(new WF.ToolStripSeparator());
            _trayQuit = (WF.ToolStripMenuItem)menu.Items.Add(T("Afslut", "Quit"), null, (s, e) => Quit());
            _tray = new WF.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetEntryAssembly().Location),
                ContextMenuStrip = menu,
                Text = "Clickara",
                Visible = true
            };
            _tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowWindow(); };
        }

        private void HideToTray()
        {
            Hide();
            if (_store.Flag("tip")) return;
            _store.SetFlag("tip", true);
            _tray.ShowBalloonTip(4000, "Clickara",
                T("Kører stadig her i systembakken. F6 virker stadig. Højreklik for at afslutte.", "Still running in the tray, and F6 still works. Right-click to quit."),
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
            _clicker.Stop();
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
            if (w.ToInt32() == 1) Toggle(true);
            else if (w.ToInt32() == 2 && SetupDone && !_clicker.Running && _countdown == 0)
            {
                var c = Native.Cursor();
                _steps.Add(NewStep(c.X, c.Y));
                _store.SaveSteps(_steps);
                if (!Spots) SpotsTab.IsChecked = true;
                BuildRows();
                Say(T($"Punkt {_steps.Count} tilføjet ved {c.X}, {c.Y}", $"Spot {_steps.Count} added at {c.X}, {c.Y}"));
            }
            return IntPtr.Zero;
        }

        private void Toggle_Click(object sender, RoutedEventArgs e) => Toggle(false);
        private void Hide_Click(object sender, RoutedEventArgs e) => HideToTray();
        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void Drag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    }
}
