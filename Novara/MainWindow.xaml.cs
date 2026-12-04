using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace NovaAFK
{
    public class LogEntry
    {
        public string Time { get; set; }
        public string Message { get; set; }
        public Brush Color { get; set; }
    }

    public partial class MainWindow : Window
    {
        private const int HotkeyId = 0x4E41;
        private const uint MOD_NOREPEAT = 0x4000;
        private const int ResumeAfterMs = 6000, StartGraceMs = 1500, PowerDelaySeconds = 60;
        private static readonly double RingCircumference = Math.PI * (196 - 6) / 6; // i stregtykkelser

        private static readonly Brush GreenB = Freeze("#3DDC97"), RedB = Freeze("#F2546B"),
            BlueB = Freeze("#38BDF8"), SubB = Freeze("#9A9CAB"), AmberB = Freeze("#F5B451"), MutedB = Freeze("#6B6D7C");

        private readonly AppSettings _settings = AppSettings.Load();
        private readonly DispatcherTimer _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly Random _rng = new Random();
        private readonly ObservableCollection<LogEntry> _log = new ObservableCollection<LogEntry>();

        private WF.NotifyIcon _tray;
        private WF.ToolStripMenuItem _trayShow, _trayToggle, _trayMini, _trayProfiles, _trayCancelPower, _trayQuit;
        private HwndSource _hwndSource;

        private bool _running, _busy, _exiting, _robloxFound, _robloxChecked, _hotkeyOk;
        private volatile bool _cancel;
        private DateTime _startedAt, _nextAction, _lastRobloxCheck = DateTime.MinValue;
        private int _actionCount;
        private ActionResult? _lastProblem; // så samme advarsel ikke gentages hele tiden

        // Auto-stop, Roblox-lukket og genvejstast
        private static readonly int[] AutoStopOptions = { 0, 30, 60, 120, 240, 480 };
        private static readonly string[] AfterStopOptions = { "none", "roblox", "sleep", "shutdown" };
        private readonly List<(int minutes, Button button)> _autoStopChips = new List<(int, Button)>();
        private readonly List<(string id, Button button)> _afterStopChips = new List<(string, Button)>();
        private int _robloxMisses;
        private bool _robloxSeenThisRun, _capturingHotkey;
        private IntPtr _hwnd;

        // Disconnect, rejoin, overlay og statistik
        private readonly RobloxLogWatcher _logWatcher = new RobloxLogWatcher();
        private readonly StatsStore _stats = StatsStore.Load();
        private OverlayWindow _overlay;
        private bool _polling, _rejoining;
        private DateTime _lastLogPoll = DateTime.MinValue, _lastSlowTick = DateTime.MinValue,
                         _leftAt = DateTime.MinValue, _rejoinStartedAt, _ignoreCloseUntil = DateTime.MinValue;
        private (int code, DateTime at)? _pendingKick;
        private int _rejoinAttempts;
        private readonly List<(Border bar, TextBlock label, TextBlock value)> _chart = new List<(Border, TextBlock, TextBlock)>();

        // v1.4: smart pause, strømspar, efter-stop, mini, tema, præstationer
        private bool _paused, _pauseLogged;
        private long _startTick;
        private DateTime _lastPauseLog = DateTime.MinValue, _lastPowerCheck = DateTime.MinValue, _lastAchCheck = DateTime.MinValue;
        private int _lowPid;
        private string _powerAction;
        private DateTime _powerAt;
        private MiniWindow _mini;
        private readonly List<(string id, Border ring)> _swatches = new List<(string, Border)>();

        public MainWindow()
        {
            Loc.Apply(_settings.Language ?? "en");
            Themes.Apply(_settings.Theme);
            InitializeComponent();
            LogList.ItemsSource = _log;
            try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/app.ico")); } catch { }

            foreach (int m in AutoStopOptions)
            {
                var chip = new Button { Style = (Style)FindResource("Chip"), FontSize = 12 };
                int minutes = m;
                chip.Click += (s, e) => { _settings.AutoStopMinutes = minutes; _settings.Save(); RefreshTexts(); };
                AutoStopChips.Children.Add(chip);
                _autoStopChips.Add((m, chip));
            }
            foreach (string a in AfterStopOptions)
            {
                var chip = new Button { Style = (Style)FindResource("Chip"), FontSize = 12 };
                string id = a;
                chip.Click += (s, e) => { _settings.AfterStop = id; _settings.Save(); RefreshTexts(); };
                AfterStopChips.Children.Add(chip);
                _afterStopChips.Add((a, chip));
            }
            BuildSwatches();

            BuildChart();
            if (Autostart.IsEnabled()) Autostart.Set(true); // hold stien opdateret, hvis .exe er flyttet
            ApplySettingsToUi();
            SetupTray();
            PreviewKeyDown += OnPreviewKeyDown;
            Deactivated += (s, e) => { if (_capturingHotkey) EndHotkeyCapture(); };

            _timer.Tick += Tick;
            _timer.Start();

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += OnClosing;

            CheckAchievements(silent: true); // det man allerede har opnået, uden at spamme
            RefreshTexts();
            if (_settings.Language != null) AddLog(Loc.T("log.ready"), SubB);
        }

        // ================= Opstart =================

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            _hwndSource.AddHook(WndProc);
            _hotkeyOk = RegisterHotkey(_settings.HotkeyVk, _settings.HotkeyMods);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Animate(Root, OpacityProperty, 1, 350, 0);
            Animate(RootShift, TranslateTransform.YProperty, 0, 400, 10);

            if (_settings.Language == null) LanguageOverlay.Visibility = Visibility.Visible;
            else if (!_settings.Accepted) ConsentOverlay.Visibility = Visibility.Visible;

            if (!_hotkeyOk) AddLog(Loc.T("log.hotkey", HotkeyName(_settings.HotkeyVk, _settings.HotkeyMods)), AmberB);
        }

        private void ApplySettingsToUi()
        {
            ApplyActionToggles();
            AutoFocusToggle.IsChecked = _settings.AutoFocus;
            SmartPauseToggle.IsChecked = _settings.SmartPause;
            LowPowerToggle.IsChecked = _settings.LowPower;
            CloseToTrayToggle.IsChecked = _settings.CloseToTray;
            NotifyToggle.IsChecked = _settings.NotifyOnClose;
            RejoinToggle.IsChecked = _settings.AutoRejoin;
            OverlayToggle.IsChecked = _settings.ShowOverlay;
            StartupToggle.IsChecked = Autostart.IsEnabled();
            WebhookBox.Text = _settings.WebhookUrl ?? "";
            BuildProfileChips();
            ShowTab(_settings.SettingsTab);
        }

        private void ApplyActionToggles()
        {
            WalkToggle.IsChecked = _settings.Walk;
            JumpToggle.IsChecked = _settings.Jump;
            CameraToggle.IsChecked = _settings.Camera;
            ClickToggle.IsChecked = _settings.Click;
            RandomToggle.IsChecked = _settings.RandomTiming;
        }

        private void ShowTab(string tab)
        {
            var tabs = new (string id, FrameworkElement panel, Button button)[]
            {
                ("actions", TabActions, TabActionsBtn), ("general", TabGeneral, TabGeneralBtn),
                ("alerts", TabAlerts, TabAlertsBtn), ("stats", TabStats, TabStatsBtn)
            };
            if (Array.FindIndex(tabs, t => t.id == tab) < 0) tab = "actions";
            foreach (var t in tabs)
            {
                bool on = t.id == tab;
                bool wasOn = t.panel.Visibility == Visibility.Visible;
                t.panel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                t.button.Tag = on ? "active" : null;
                if (on && !wasOn)
                {
                    // Lille glid + fade, når man skifter fane
                    var shift = new TranslateTransform(0, 6);
                    t.panel.RenderTransform = shift;
                    Animate(t.panel, OpacityProperty, 1, 200, 0);
                    Animate(shift, TranslateTransform.YProperty, 0, 220);
                }
            }
            TabScroll?.ScrollToTop();
            if (tab == "stats") RefreshStats();
            if (_settings.SettingsTab != tab)
            {
                _settings.SettingsTab = tab;
                _settings.Save();
            }
        }

        private void TabActions_Click(object sender, RoutedEventArgs e) => ShowTab("actions");
        private void TabGeneral_Click(object sender, RoutedEventArgs e) => ShowTab("general");
        private void TabAlerts_Click(object sender, RoutedEventArgs e) => ShowTab("alerts");
        private void TabStats_Click(object sender, RoutedEventArgs e) => ShowTab("stats");

        private void StartupToggle_Click(object sender, RoutedEventArgs e)
        {
            bool want = StartupToggle.IsChecked == true;
            if (!Autostart.Set(want)) AddLog(Loc.T("log.startupFail"), AmberB);
            StartupToggle.IsChecked = Autostart.IsEnabled();
        }

        // ================= Profiler =================

        private void BuildProfileChips()
        {
            ProfileChips.Children.Clear();
            foreach (var p in _settings.Profiles)
            {
                string name = p.Name;
                var chip = new Button
                {
                    Style = (Style)FindResource("Pill"),
                    Content = name,
                    Tag = name == _settings.ActiveProfile ? "active" : null
                };
                chip.Click += (s, e) => SelectProfile(name);
                ProfileChips.Children.Add(chip);
            }
            if (_settings.Profiles.Count < 6)
            {
                var add = new Button { Style = (Style)FindResource("Pill"), Content = Loc.T("profile.new"), Tag = "add" };
                add.Click += (s, e) => OpenProfileEditor();
                ProfileChips.Children.Add(add);
            }
            ProfileDeleteBtn.Visibility = _settings.Profiles.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SelectProfile(string name, bool log = true)
        {
            var p = _settings.Profiles.Find(x => x.Name == name);
            if (p == null) return;
            bool changed = _settings.ActiveProfile != name;
            _settings.ActiveProfile = name;
            _settings.Walk = p.Walk;
            _settings.Jump = p.Jump;
            _settings.Camera = p.Camera;
            _settings.Click = p.Click;
            _settings.RandomTiming = p.RandomTiming;
            _settings.Save();
            ApplyActionToggles();
            BuildProfileChips();
            if (changed && log) AddLog(Loc.T("log.profile", name), BlueB);
        }

        private void OpenProfileEditor()
        {
            ProfileEditor.Visibility = Visibility.Visible;
            ProfileNameBox.Text = "";
            ProfileNameBox.Focus();
        }

        private void CloseProfileEditor()
        {
            ProfileEditor.Visibility = Visibility.Collapsed;
            Keyboard.ClearFocus();
        }

        private void SaveProfile()
        {
            string name = ProfileNameBox.Text.Trim();
            if (name.Length == 0) { ProfileNameBox.Focus(); return; }
            CloseProfileEditor();
            if (_settings.Profiles.Exists(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                SelectProfile(_settings.Profiles.Find(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Name);
                return;
            }
            // Ny profil starter med det, der er slået til lige nu
            _settings.Profiles.Add(new Profile
            {
                Name = name, Walk = _settings.Walk, Jump = _settings.Jump, Camera = _settings.Camera,
                Click = _settings.Click, RandomTiming = _settings.RandomTiming
            });
            AddLog(Loc.T("log.profileNew", name), GreenB);
            SelectProfile(name, log: false);
        }

        private void ProfileSave_Click(object sender, RoutedEventArgs e) => SaveProfile();
        private void ProfileCancel_Click(object sender, RoutedEventArgs e) => CloseProfileEditor();

        private void ProfileNameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { SaveProfile(); e.Handled = true; }
            else if (e.Key == Key.Escape) { CloseProfileEditor(); e.Handled = true; }
        }

        private void ProfileNameBox_TextChanged(object sender, TextChangedEventArgs e) =>
            ProfilePlaceholder.Visibility = ProfileNameBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        private void ProfileDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_settings.Profiles.Count <= 1) return;
            var p = _settings.Active;
            _settings.Profiles.Remove(p);
            AddLog(Loc.T("log.profileDel", p.Name), SubB);
            SelectProfile(_settings.Profiles[0].Name, log: false);
        }

        // ================= Tema =================

        private void BuildSwatches()
        {
            foreach (var t in Themes.All)
            {
                string id = t.Id;
                var ring = new Border
                {
                    Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(2),
                    Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent,
                    Child = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = Themes.Brush(t.Accent) }
                };
                ring.MouseLeftButtonUp += (s, e) => SetTheme(id);
                ThemeSwatches.Children.Add(ring);
                _swatches.Add((id, ring));
            }
        }

        private void SetTheme(string id)
        {
            if (_settings.Theme == id) return;
            _settings.Theme = id;
            _settings.Save();
            Themes.Apply(id);
            RefreshTexts();
            if (TabStats.Visibility == Visibility.Visible) RefreshStats();
        }

        // ================= Statistik og præstationer =================

        private void BuildChart()
        {
            for (int i = 0; i < 7; i++)
            {
                ChartGrid.ColumnDefinitions.Add(new ColumnDefinition());
                var col = new Grid { Margin = new Thickness(5, 0, 5, 0) };
                col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                col.RowDefinitions.Add(new RowDefinition());
                col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var value = new TextBlock { FontSize = 11, Foreground = SubB, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
                var bar = new Border { CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Bottom, Height = 4 };
                var label = new TextBlock { FontSize = 11.5, Foreground = MutedB, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
                Grid.SetRow(value, 0);
                Grid.SetRow(bar, 1);
                Grid.SetRow(label, 2);
                col.Children.Add(value); col.Children.Add(bar); col.Children.Add(label);
                Grid.SetColumn(col, i);
                ChartGrid.Children.Add(col);
                _chart.Add((bar, label, value));
            }
        }

        private static CultureInfo GetCulture() => new CultureInfo(Loc.Lang == "da" ? "da-DK" : "en-US");

        private static string FormatHM(TimeSpan t)
        {
            int h = (int)t.TotalHours, m = t.Minutes;
            return h > 0 ? $"{h} {Loc.T("unit.h")} {m} {Loc.T("unit.min")}" : $"{m} {Loc.T("unit.min")}";
        }

        /// <summary>Alle gemte sessioner + den der kører lige nu.</summary>
        private List<Session> AllSessions()
        {
            var sessions = new List<Session>(_stats.Sessions);
            if (_running) sessions.Add(new Session { Start = _startedAt, Seconds = (DateTime.Now - _startedAt).TotalSeconds, Actions = _actionCount });
            return sessions;
        }

        private void RefreshStats()
        {
            var sessions = AllSessions();
            var today = DateTime.Today;
            int sinceMonday = ((int)today.DayOfWeek + 6) % 7;
            var weekStart = today.AddDays(-sinceMonday);
            double todayS = 0, weekS = 0, totalS = 0, longest = 0;
            long actions = 0;
            var perDay = new double[7];
            foreach (var s in sessions)
            {
                totalS += s.Seconds;
                actions += s.Actions;
                longest = Math.Max(longest, s.Seconds);
                var d = s.Start.Date;
                if (d == today) todayS += s.Seconds;
                if (d >= weekStart) weekS += s.Seconds;
                int ago = (int)(today - d).TotalDays;
                if (ago >= 0 && ago < 7) perDay[6 - ago] += s.Seconds;
            }

            var culture = GetCulture();
            StatToday.Text = FormatHM(TimeSpan.FromSeconds(todayS));
            StatWeek.Text = FormatHM(TimeSpan.FromSeconds(weekS));
            StatTotal.Text = FormatHM(TimeSpan.FromSeconds(totalS));
            StatLongest.Text = FormatHM(TimeSpan.FromSeconds(longest));
            StatSessions.Text = sessions.Count.ToString();
            StatActions.Text = actions.ToString("N0", culture);

            double max = Math.Max(1, System.Linq.Enumerable.Max(perDay));
            double full = Math.Max(20, ChartGrid.ActualHeight - 44);
            for (int i = 0; i < 7; i++)
            {
                var (bar, label, value) = _chart[i];
                var day = today.AddDays(i - 6);
                string name = culture.DateTimeFormat.GetAbbreviatedDayName(day.DayOfWeek).TrimEnd('.');
                label.Text = name.Length > 3 ? name.Substring(0, 3) : name;
                bool isToday = i == 6;
                if (isToday) bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                else bar.Background = Freeze("#2E3040");
                label.Foreground = isToday ? (Brush)FindResource("TextBrush") : MutedB;
                bar.Height = Math.Max(4, perDay[i] / max * full);
                double hours = perDay[i] / 3600;
                value.Text = perDay[i] <= 0 ? "" : hours >= 1 ? $"{hours:0.#} {Loc.T("unit.h")}" : $"{perDay[i] / 60:0} {Loc.T("unit.min")}";
            }

            BuildAchievements(Achievements.Summarize(sessions, _stats.Rejoins));
        }

        private void BuildAchievements(AchSummary sum)
        {
            AchGrid.Children.Clear();
            int unlocked = 0;
            foreach (var d in Achievements.All)
            {
                bool done = _stats.Achievements.TryGetValue(d.Id, out var when);
                if (done) unlocked++;
                double value = d.Value(sum);

                var circle = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), VerticalAlignment = VerticalAlignment.Top };
                if (done) circle.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                else circle.Background = Freeze("#262833");
                circle.Child = new TextBlock
                {
                    Text = d.Glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14,
                    Foreground = done ? Brushes.White : MutedB,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };

                var text = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock
                {
                    Text = Loc.T("ach." + d.Id), FontSize = 12.5, FontWeight = FontWeights.SemiBold,
                    Foreground = done ? (Brush)FindResource("TextBrush") : SubB, TextTrimming = TextTrimming.CharacterEllipsis
                });
                text.Children.Add(new TextBlock
                {
                    Text = done ? Loc.T("ach." + d.Id + ".d") : Achievements.Progress(d, value),
                    FontSize = 11, Foreground = MutedB, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis
                });
                if (!done)
                {
                    double frac = Math.Clamp(value / d.Target, 0, 1);
                    var track = new Grid { Height = 3, Margin = new Thickness(0, 6, 0, 0) };
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frac, GridUnitType.Star) });
                    track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - frac, GridUnitType.Star) });
                    var bg = new Border { CornerRadius = new CornerRadius(1.5), Background = Freeze("#262833") };
                    Grid.SetColumnSpan(bg, 2);
                    var fill = new Border { CornerRadius = new CornerRadius(1.5) };
                    fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                    track.Children.Add(bg);
                    if (frac > 0) track.Children.Add(fill);
                    text.Children.Add(track);
                }

                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(text, 1);
                row.Children.Add(circle);
                row.Children.Add(text);

                AchGrid.Children.Add(new Border
                {
                    Background = (Brush)FindResource("Panel2Brush"), CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 10, 10, 10), Margin = new Thickness(4),
                    Opacity = done ? 1 : 0.8, Child = row,
                    ToolTip = Loc.T("ach." + d.Id + ".d") + (done ? "\n" + Loc.T("ach.when", when.ToString("d", GetCulture())) : "")
                });
            }
            AchCount.Text = Loc.T("ach.count", unlocked, Achievements.All.Length);
        }

        private void CheckAchievements(bool silent)
        {
            _lastAchCheck = DateTime.Now;
            var sum = Achievements.Summarize(AllSessions(), _stats.Rejoins);
            bool changed = false;
            foreach (var d in Achievements.All)
            {
                if (_stats.Achievements.ContainsKey(d.Id) || d.Value(sum) < d.Target) continue;
                _stats.Achievements[d.Id] = DateTime.Now;
                changed = true;
                if (silent) continue;
                string msg = Loc.T("ach.unlocked", Loc.T("ach." + d.Id));
                AddLog(msg, GreenB);
                _tray?.ShowBalloonTip(4000, "Novara", msg, WF.ToolTipIcon.Info);
            }
            if (!changed) return;
            _stats.Save();
            if (TabStats.Visibility == Visibility.Visible) BuildAchievements(sum);
        }

        // ================= Sprog =================

        private void SetLanguage(string lang)
        {
            bool changed = _settings.Language != lang;
            _settings.Language = lang;
            _settings.Save();
            Loc.Apply(lang);
            RefreshTexts();
            if (TabStats.Visibility == Visibility.Visible) RefreshStats();
            if (changed) AddLog(Loc.T("log.lang"), SubB);
        }

        /// <summary>Tekster der sættes fra koden (resten følger med automatisk via DynamicResource).</summary>
        private void RefreshTexts()
        {
            LangDa.Tag = Loc.Lang == "da" ? "active" : null;
            LangEn.Tag = Loc.Lang == "en" ? "active" : null;

            StatusText.Text = Loc.T(_paused ? "state.paused" : _running ? "state.running" : "state.stopped");
            UpdateCenterLabel();

            foreach (var (minutes, button) in _autoStopChips)
            {
                button.Content = minutes == 0 ? Loc.T("autostop.off")
                               : minutes < 60 ? $"{minutes} {Loc.T("unit.min")}"
                               : $"{minutes / 60} {Loc.T("unit.h")}";
                button.Tag = minutes == _settings.AutoStopMinutes ? "active" : null;
            }
            foreach (var (id, button) in _afterStopChips)
            {
                button.Content = Loc.T("afterstop." + id);
                button.Tag = id == _settings.AfterStop ? "active" : null;
            }
            // "Når den stopper" giver kun mening, når auto-stop er slået til
            bool autoStopOn = _settings.AutoStopMinutes > 0;
            AfterStopRow.IsEnabled = autoStopOn;
            AfterStopRow.Opacity = autoStopOn ? 1 : 0.4;

            foreach (var (id, ring) in _swatches)
            {
                ring.BorderBrush = id == _settings.Theme ? (Brush)FindResource("TextBrush") : Brushes.Transparent;
                ring.ToolTip = Loc.T("theme." + id);
            }

            BuildProfileChips();

            string hk = HotkeyName(_settings.HotkeyVk, _settings.HotkeyMods);
            HotkeyKbdText.Text = hk;
            if (!_capturingHotkey) HotkeyButtonText.Text = hk;
            RobloxText.Text = !_robloxChecked ? Loc.T("roblox.searching")
                            : Loc.T(_robloxFound ? "roblox.found" : "roblox.missing");
            UpdatePowerBanner();
            UpdateMini();

            if (_trayShow != null)
            {
                _trayShow.Text = Loc.T("tray.show");
                _trayToggle.Text = Loc.T(_running ? "btn.stop" : "btn.start");
                _trayMini.Text = Loc.T("tray.mini");
                _trayProfiles.Text = Loc.T("tray.profile");
                _trayCancelPower.Text = Loc.T("tray.cancelPower");
                _trayQuit.Text = Loc.T("tray.quit");
                _tray.Text = Loc.T(_paused ? "state.paused" : _running ? "tray.running" : "tray.stopped");
            }
        }

        private void LangDa_Click(object sender, RoutedEventArgs e) => SetLanguage("da");
        private void LangEn_Click(object sender, RoutedEventArgs e) => SetLanguage("en");

        private void PickDanish_Click(object sender, RoutedEventArgs e) => FinishLanguagePick("da");
        private void PickEnglish_Click(object sender, RoutedEventArgs e) => FinishLanguagePick("en");

        private void FinishLanguagePick(string lang)
        {
            _settings.Language = lang;
            _settings.Save();
            Loc.Apply(lang);
            RefreshTexts();
            AddLog(Loc.T("log.ready"), SubB);

            if (!_settings.Accepted)
            {
                ConsentOverlay.Opacity = 0;
                ConsentOverlay.Visibility = Visibility.Visible;
                Animate(ConsentOverlay, OpacityProperty, 1, 200, 0);
            }
            FadeOutOverlay(LanguageOverlay);
        }

        // ================= Start / Stop =================

        private void StartAfk()
        {
            if (_running) return;
            if (_settings.Language == null || !_settings.Accepted) return; // første opsætning ikke færdig

            CancelPowerAction(log: _powerAction != null);
            _running = true;
            _cancel = false;
            _paused = false;
            _pauseLogged = false;
            _lastProblem = null;
            _robloxMisses = 0;
            _robloxSeenThisRun = _robloxFound;
            _pendingKick = null;
            _rejoining = false;
            _rejoinAttempts = 0;
            _startedAt = DateTime.Now;
            _startTick = Environment.TickCount64;
            _nextAction = DateTime.Now.AddSeconds(1);
            _actionCount = 0;
            ActionsText.Text = "0";
            LastText.Text = "–";
            if (_settings.SmartPause) InputWatcher.Start();

            UpdateRunningUi();
            RefreshLowPower();
            AddLog(Loc.T("log.started"), GreenB);
        }

        private void StopAfk(bool automatic = false)
        {
            if (!_running) return;
            _running = false;
            _cancel = true;
            _paused = false;
            _rejoining = false;
            _pendingKick = null;
            InputWatcher.Stop();
            _stats.Add(_startedAt, DateTime.Now - _startedAt, _actionCount);
            UpdateRunningUi();
            UpdateOverlay();
            RefreshLowPower();
            CheckAchievements(silent: false);
            if (TabStats.Visibility == Visibility.Visible) RefreshStats();
            AddLog(Loc.T("log.stopped", (DateTime.Now - _startedAt).ToString(@"hh\:mm\:ss"), _actionCount), RedB);
            if (automatic)
            {
                Notify(Loc.T("notify.autostop", FormatDuration(_settings.AutoStopMinutes)), WF.ToolTipIcon.Info);
                SchedulePowerAction();
            }
        }

        private void UpdateCenterLabel()
        {
            if (!_running) { CenterLabel.Text = Loc.T("center.stopped"); return; }
            if (_paused) { CenterLabel.Text = Loc.T("center.paused"); return; }
            if (_settings.AutoStopMinutes > 0)
            {
                var left = _startedAt.AddMinutes(_settings.AutoStopMinutes) - DateTime.Now;
                if (left < TimeSpan.Zero) left = TimeSpan.Zero;
                CenterLabel.Text = Loc.T("center.stopsIn", left.ToString(@"h\:mm\:ss"));
            }
            else CenterLabel.Text = Loc.T("center.running");
        }

        private static string FormatDuration(int minutes)
        {
            if (minutes < 60) return $"{minutes} {Loc.T("unit.min")}";
            return minutes % 60 == 0 ? $"{minutes / 60} {Loc.T("unit.h")}"
                                     : $"{minutes / 60} {Loc.T("unit.h")} {minutes % 60} {Loc.T("unit.min")}";
        }

        // ================= Smart pause =================

        /// <summary>Bruger du selv PC'en lige nu? (kaldes også fra baggrundstråden under en handling)</summary>
        private bool UserActive()
        {
            if (!_settings.SmartPause || !InputWatcher.Running) return false;
            long last = InputWatcher.LastRealTick;
            return last > _startTick + StartGraceMs && Environment.TickCount64 - last < ResumeAfterMs;
        }

        private void SetPaused(bool paused)
        {
            _paused = paused;
            if (paused)
            {
                StatusText.Foreground = AmberB;
                StatusDot.Fill = AmberB;
                StatusRipple.Fill = AmberB;
                ProgressRing.Stroke = AmberB;
                if ((DateTime.Now - _lastPauseLog).TotalSeconds > 60)
                {
                    _lastPauseLog = DateTime.Now;
                    _pauseLogged = true;
                    AddLog(Loc.T("log.paused"), AmberB);
                }
            }
            else
            {
                StatusText.Foreground = GreenB;
                StatusDot.Fill = GreenB;
                StatusRipple.Fill = GreenB;
                ProgressRing.SetResourceReference(Shape.StrokeProperty, "BlueBrush");
                if (_pauseLogged) { _pauseLogged = false; AddLog(Loc.T("log.resumed"), GreenB); }
                _nextAction = DateTime.Now.AddSeconds(0.3);
            }
            RefreshTexts();
            UpdateOverlay();
        }

        // ================= Strømspar =================

        private void RefreshLowPower()
        {
            _lastPowerCheck = DateTime.Now;
            int pid = 0;
            if (_running && _settings.LowPower)
            {
                var h = Native.FindRoblox();
                if (h != IntPtr.Zero) pid = Native.WindowPid(h);
            }
            int old = _lowPid;
            _lowPid = pid;
            if (old != 0 && old != pid) Task.Run(() => PowerSaver.Restore(old));
            if (pid != 0)
            {
                if (old == 0) AddLog(Loc.T("log.lowpower"), BlueB);
                Task.Run(() => PowerSaver.Apply(pid)); // lyden kan først slås fra, når Roblox spiller lyd
            }
        }

        // ================= Efter auto-stop: luk Roblox / dvale / sluk =================

        private void SchedulePowerAction()
        {
            if (_settings.AfterStop == "none") return;
            _powerAction = _settings.AfterStop;
            _powerAt = DateTime.Now.AddSeconds(PowerDelaySeconds);
            PowerBanner.Visibility = Visibility.Visible;
            Animate(PowerBanner, OpacityProperty, 1, 200, 0);
            UpdatePowerBanner();
            if (_trayCancelPower != null) _trayCancelPower.Visible = true;
            Notify(Loc.T("power." + _powerAction, "1:00"), WF.ToolTipIcon.Warning, force: true);
        }

        private string PowerCountdownText()
        {
            var left = _powerAt - DateTime.Now;
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            return Loc.T("power." + _powerAction, left.ToString(@"m\:ss"));
        }

        private void UpdatePowerBanner()
        {
            if (_powerAction == null) return;
            PowerText.Text = PowerCountdownText();
        }

        private void CancelPowerAction(bool log = true)
        {
            if (_powerAction == null) return;
            _powerAction = null;
            PowerBanner.Visibility = Visibility.Collapsed;
            if (_trayCancelPower != null) _trayCancelPower.Visible = false;
            if (log) AddLog(Loc.T("log.powerCancel"), GreenB);
            UpdateMini();
        }

        private void PowerCancel_Click(object sender, RoutedEventArgs e) => CancelPowerAction();

        private void ExecutePowerAction()
        {
            string action = _powerAction;
            CancelPowerAction(log: false);
            try
            {
                switch (action)
                {
                    case "roblox":
                        foreach (var p in System.Diagnostics.Process.GetProcessesByName("RobloxPlayerBeta"))
                        {
                            try { p.Kill(); } catch { } finally { p.Dispose(); }
                        }
                        AddLog(Loc.T("log.robloxClosed"), SubB);
                        break;
                    case "sleep":
                        _settings.Save();
                        WF.Application.SetSuspendState(WF.PowerState.Suspend, false, false);
                        break;
                    case "shutdown":
                        _settings.Save();
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown", "/s /t 0")
                        { CreateNoWindow = true, UseShellExecute = false });
                        break;
                }
            }
            catch (Exception ex) { AddLog(ex.Message, AmberB); }
        }

        // ================= Beskeder (Windows + Discord) =================

        private void Notify(string message, WF.ToolTipIcon icon, bool force = false)
        {
            AddLog(message, AmberB);
            if (!_settings.NotifyOnClose && !force) return;
            _tray?.ShowBalloonTip(5000, "Novara", message, icon);
            if (_settings.NotifyOnClose && Discord.IsValidWebhook(_settings.WebhookUrl)) _ = SendDiscordAsync(message, false);
        }

        private async Task SendDiscordAsync(string message, bool isTest)
        {
            bool ok = await Discord.SendAsync(_settings.WebhookUrl, message);
            if (!ok) AddLog(Loc.T("log.webhookFail"), AmberB);
            else if (isTest) AddLog(Loc.T("log.webhookOk"), GreenB);
        }

        private void WebhookBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            WebhookPlaceholder.Visibility = string.IsNullOrEmpty(WebhookBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            if (_settings.WebhookUrl == WebhookBox.Text.Trim()) return;
            _settings.WebhookUrl = WebhookBox.Text.Trim();
            _settings.Save();
        }

        private async void WebhookTest_Click(object sender, RoutedEventArgs e)
        {
            if (!Discord.IsValidWebhook(_settings.WebhookUrl)) { AddLog(Loc.T("log.webhookFail"), AmberB); return; }
            WebhookTestButton.IsEnabled = false;
            WebhookTestText.Text = Loc.T("webhook.sending");
            await SendDiscordAsync(Loc.T("webhook.testMsg"), true);
            WebhookTestText.Text = Loc.T("webhook.test");
            WebhookTestButton.IsEnabled = true;
        }

        // ================= Genvejstast =================

        private bool RegisterHotkey(uint vk, uint mods) =>
            Native.RegisterHotKey(_hwnd, HotkeyId, mods | MOD_NOREPEAT, vk);

        private void HotkeyButton_Click(object sender, RoutedEventArgs e)
        {
            if (_capturingHotkey) { EndHotkeyCapture(); return; }
            _capturingHotkey = true;
            Native.UnregisterHotKey(_hwnd, HotkeyId); // så den nuværende tast også kan vælges
            HotkeyButtonText.Text = Loc.T("hotkey.press");
            HotkeyButton.BorderBrush = (Brush)FindResource("AccentBrush");
            Keyboard.ClearFocus();
            Activate();
        }

        private void EndHotkeyCapture()
        {
            _capturingHotkey = false;
            HotkeyButton.ClearValue(BorderBrushProperty);
            _hotkeyOk = RegisterHotkey(_settings.HotkeyVk, _settings.HotkeyMods);
            RefreshTexts();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!_capturingHotkey) return;
            e.Handled = true;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin)
                return; // vent på selve tasten

            var mods = Keyboard.Modifiers & ~ModifierKeys.Windows;
            if (key == Key.Escape && mods == ModifierKeys.None) { EndHotkeyCapture(); return; }

            if (!IsAllowedHotkey(key, mods))
            {
                HotkeyButtonText.Text = Loc.T("hotkey.invalid");
                return;
            }

            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            uint m = (uint)mods; // WPF og Windows bruger samme værdier (Alt=1, Ctrl=2, Shift=4)
            if (RegisterHotkey(vk, m))
            {
                Native.UnregisterHotKey(_hwnd, HotkeyId); // EndHotkeyCapture registrerer igen
                _settings.HotkeyVk = vk;
                _settings.HotkeyMods = m;
                _settings.Save();
                AddLog(Loc.T("log.hotkeySet", HotkeyName(vk, m)), GreenB);
            }
            else
            {
                AddLog(Loc.T("log.hotkey", HotkeyName(vk, m)), AmberB);
            }
            EndHotkeyCapture();
        }

        /// <summary>Uden Ctrl/Alt/Shift tillades kun taster, man ikke bruger i spillet (F-taster m.m.).</summary>
        private static bool IsAllowedHotkey(Key key, ModifierKeys mods)
        {
            if (mods != ModifierKeys.None) return key != Key.Escape && key != Key.Tab;
            return (key >= Key.F1 && key <= Key.F24) || key == Key.Insert || key == Key.Home || key == Key.End ||
                   key == Key.PageUp || key == Key.PageDown || key == Key.Pause || key == Key.Scroll;
        }

        private static string HotkeyName(uint vk, uint mods)
        {
            var parts = new List<string>();
            if ((mods & 2) != 0) parts.Add("Ctrl");
            if ((mods & 1) != 0) parts.Add("Alt");
            if ((mods & 4) != 0) parts.Add("Shift");

            Key key = KeyInterop.KeyFromVirtualKey((int)vk);
            string name;
            if (key >= Key.D0 && key <= Key.D9) name = ((int)(key - Key.D0)).ToString();
            else if (key >= Key.NumPad0 && key <= Key.NumPad9) name = "Num " + (int)(key - Key.NumPad0);
            else if (key == Key.PageUp) name = "PgUp";
            else if (key == Key.PageDown) name = "PgDn";
            else if (key == Key.Insert) name = "Ins";
            else if (key == Key.Delete) name = "Del";
            else if (key == Key.Scroll) name = "ScrLk";
            else if (key == Key.Return) name = "Enter";
            else if (key == Key.Space) name = "Space";
            else name = key.ToString();
            parts.Add(name);
            return string.Join(" + ", parts);
        }

        private void UpdateRunningUi()
        {
            StartButton.IsEnabled = !_running;
            StopButton.IsEnabled = _running;
            StatusRipple.Fill = GreenB;
            ProgressRing.SetResourceReference(Shape.StrokeProperty, "BlueBrush");
            RefreshTexts();

            if (_running)
            {
                StatusText.Foreground = GreenB;
                StatusDot.Fill = GreenB;
                UptimeText.Text = "00:00:00";

                SetRing(0.22);
                Animate(ProgressRing, OpacityProperty, 1, 250);
                RingRotate.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(-90, 270, TimeSpan.FromSeconds(2.2)) { RepeatBehavior = RepeatBehavior.Forever });

                var ripple = new DoubleAnimation(0.6, 0, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever };
                var grow = new DoubleAnimation(1, 2.4, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever };
                StatusRipple.BeginAnimation(OpacityProperty, ripple);
                RippleScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                RippleScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            }
            else
            {
                StatusText.Foreground = SubB;
                StatusDot.Fill = RedB;

                RingRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                RingRotate.Angle = -90;
                SetRing(1);
                Animate(ProgressRing, OpacityProperty, 0.2, 250);

                StatusRipple.BeginAnimation(OpacityProperty, null);
                RippleScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                RippleScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                StatusRipple.Opacity = 0;
            }
        }

        // ================= Løkke =================

        private void Tick(object sender, EventArgs e)
        {
            var now = DateTime.Now;

            if ((now - _lastRobloxCheck).TotalMilliseconds >= 1000)
            {
                _lastRobloxCheck = now;
                bool found = Native.FindRoblox() != IntPtr.Zero;
                if (found != _robloxFound || !_robloxChecked)
                {
                    _robloxFound = found;
                    _robloxChecked = true;
                    RobloxText.Text = Loc.T(found ? "roblox.found" : "roblox.missing");
                    RobloxDot.Fill = found ? GreenB : AmberB;
                }

                // Roblox lukket/crashet mens vi kører? (3 sek i træk, så korte hop ikke tæller)
                if (found) { _robloxMisses = 0; if (_running) _robloxSeenThisRun = true; }
                else if (_running && _robloxSeenThisRun && ++_robloxMisses == 3)
                {
                    _robloxSeenThisRun = false;
                    if (!_rejoining && now > _ignoreCloseUntil)
                        Notify(Loc.T("notify.closed", now.ToString("HH:mm")), WF.ToolTipIcon.Warning);
                }
            }

            // Smart pause: skift kun når tilstanden ændrer sig
            bool paused = _running && UserActive();
            if (paused != _paused) SetPaused(paused);

            // Hvert halve sekund: overlay, mini, statistik, Roblox-loggen, rejoin og nedtælling
            if ((now - _lastSlowTick).TotalMilliseconds >= 500)
            {
                _lastSlowTick = now;
                UpdateOverlay();
                UpdateMini();
                UpdatePowerBanner();
                if (_running && TabStats.Visibility == Visibility.Visible && now.Second % 5 == 0) RefreshStats();
                if (_running && (now - _lastAchCheck).TotalSeconds >= 30) CheckAchievements(silent: false);
                CheckKickAndRejoin(now);
            }
            if (!_polling && (now - _lastLogPoll).TotalSeconds >= 2)
            {
                _lastLogPoll = now;
                _ = PollLogAsync();
            }
            if ((now - _lastPowerCheck).TotalSeconds >= 2 && (_lowPid != 0 || (_running && _settings.LowPower))) RefreshLowPower();
            if (_powerAction != null && now >= _powerAt) ExecutePowerAction();

            if (!_running) return;
            UptimeText.Text = (now - _startedAt).ToString(@"hh\:mm\:ss");
            UpdateCenterLabel();
            if (_settings.AutoStopMinutes > 0 && now - _startedAt >= TimeSpan.FromMinutes(_settings.AutoStopMinutes))
            {
                StopAfk(automatic: true);
                return;
            }
            if (_busy || _paused || now < _nextAction) return;
            _ = RunActionAsync();
        }

        // ================= Smidt ud? Join igen =================

        private async Task PollLogAsync()
        {
            _polling = true;
            try
            {
                var events = await Task.Run(() => _logWatcher.Poll());
                foreach (var ev in events)
                {
                    switch (ev.Kind)
                    {
                        case LogEventKind.Left:
                            _leftAt = DateTime.Now; // du forlod selv spillet - ikke en afbrydelse
                            _pendingKick = null;
                            break;
                        case LogEventKind.Kicked:
                            if ((DateTime.Now - _leftAt).TotalSeconds > 5) _pendingKick = (ev.Code, DateTime.Now);
                            break;
                        case LogEventKind.Joined:
                            _pendingKick = null; // teleport eller rejoin
                            if (_rejoining)
                            {
                                _rejoining = false;
                                _rejoinAttempts = 0;
                                _robloxSeenThisRun = true;
                                AddLog(Loc.T("log.rejoined"), GreenB);
                                _stats.Rejoins++;
                                _stats.Save();
                                CheckAchievements(silent: false);
                            }
                            break;
                    }
                }
            }
            finally { _polling = false; }
        }

        private void CheckKickAndRejoin(DateTime now)
        {
            // Vent 6 sek: kommer der et nyt "Joining game", var det bare en teleport
            if (_pendingKick is (int code, DateTime at) && (now - at).TotalSeconds >= 6)
            {
                _pendingKick = null;
                if (!_running) return;

                Notify(Loc.T("notify.kicked", ReasonText(code)), WF.ToolTipIcon.Warning);
                if (!_settings.AutoRejoin) return;
                if (code == 273) { AddLog(Loc.T("log.no273"), AmberB); return; }
                _rejoinAttempts = 0;
                _ = RejoinAsync();
                return;
            }

            // Kom vi ikke ind inden for 2 minutter? Prøv igen.
            if (_rejoining && _running && (now - _rejoinStartedAt).TotalSeconds > 120) _ = RejoinAsync();
        }

        private static string ReasonText(int code)
        {
            string key = "reason." + code;
            string text = Loc.T(key);
            return text == key ? Loc.T("reason.other", code) : text;
        }

        private async Task RejoinAsync()
        {
            long place = _logWatcher.LastPlaceId;
            if (place <= 0) { AddLog(Loc.T("log.noPlace"), AmberB); _rejoining = false; return; }
            if (_rejoinAttempts >= 5)
            {
                _rejoining = false;
                Notify(Loc.T("log.rejoinFail"), WF.ToolTipIcon.Warning);
                return;
            }

            _rejoinAttempts++;
            _rejoining = true;
            _rejoinStartedAt = DateTime.Now;
            _ignoreCloseUntil = DateTime.Now.AddSeconds(30);
            _robloxSeenThisRun = false;
            AddLog(Loc.T("log.rejoining", _rejoinAttempts), BlueB);

            // Luk den gamle (afbrudte) Roblox og start samme spil igen
            await Task.Run(() =>
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("RobloxPlayerBeta"))
                {
                    try { p.Kill(); p.WaitForExit(5000); } catch { } finally { p.Dispose(); }
                }
            });
            await Task.Delay(2000);
            if (!_running) { _rejoining = false; return; }
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    $"roblox://experiences/start?placeId={place}") { UseShellExecute = true });
            }
            catch
            {
                _rejoining = false;
                AddLog(Loc.T("log.rejoinFail"), AmberB);
            }
        }

        // ================= Overlay i spillet =================

        private void UpdateOverlay()
        {
            IntPtr roblox = _running && _settings.ShowOverlay ? Native.FindRoblox() : IntPtr.Zero;
            bool show = roblox != IntPtr.Zero && !Native.IsIconic(roblox) && Native.GetForegroundWindow() == roblox;

            if (!show)
            {
                if (_overlay != null && _overlay.IsVisible) _overlay.Hide();
                return;
            }

            if (_overlay == null) _overlay = new OverlayWindow();
            string time = (DateTime.Now - _startedAt).ToString(@"h\:mm\:ss");
            string text = _rejoining ? Loc.T("overlay.rejoining")
                        : _paused ? $"{time}  ·  {Loc.T("overlay.paused")}"
                        : $"{time}  ·  {_actionCount} {Loc.T("overlay.actions")}";
            _overlay.SetContent(text, _rejoining || _paused ? AmberB : GreenB);
            if (!_overlay.IsVisible) _overlay.Show();
            if (Native.GetRect(roblox, out int l, out _, out _, out int b)) _overlay.PlaceInside(l, b);
        }

        // ================= Minitilstand =================

        private void MiniButton_Click(object sender, RoutedEventArgs e) => EnterMini();

        private void EnterMini()
        {
            if (_mini == null)
            {
                _mini = new MiniWindow();
                _mini.ToggleRequested += () => { if (_running) StopAfk(); else StartAfk(); };
                _mini.ExpandRequested += () => ShowFromTray();

                var wa = SystemParameters.WorkArea;
                double left = _settings.MiniLeft, top = _settings.MiniTop;
                bool valid = !double.IsNaN(left) && !double.IsNaN(top) &&
                             left > SystemParameters.VirtualScreenLeft - 50 && top > SystemParameters.VirtualScreenTop - 50 &&
                             left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
                             top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50;
                _mini.Left = valid ? left : wa.Right - 330;
                _mini.Top = valid ? top : wa.Bottom - 100;
            }
            UpdateMini();
            _mini.Show();
            Hide();
        }

        private void CloseMini()
        {
            if (_mini == null) return;
            _settings.MiniLeft = _mini.Left;
            _settings.MiniTop = _mini.Top;
            _settings.Save();
            var m = _mini;
            _mini = null;
            m.Close();
        }

        private void UpdateMini()
        {
            if (_mini == null) return;
            string time = _running ? (DateTime.Now - _startedAt).ToString(@"hh\:mm\:ss") : "00:00:00";
            string sub = _powerAction != null ? PowerCountdownText()
                       : !_running ? Loc.T("mini.stopped")
                       : _rejoining ? Loc.T("overlay.rejoining")
                       : _paused ? Loc.T("overlay.paused")
                       : $"{_actionCount} {Loc.T("overlay.actions")}";
            Brush dot = !_running ? RedB : _paused || _rejoining ? AmberB : GreenB;
            _mini.SetState(time, sub, dot, _running);
        }

        // ================= Handlinger =================

        private async Task RunActionAsync()
        {
            _busy = true;
            try
            {
                if (Native.FindRoblox() == IntPtr.Zero)
                {
                    Problem(ActionResult.RobloxNotFound, "log.waitRoblox");
                    _nextAction = DateTime.Now.AddSeconds(2);
                    return;
                }

                var options = _settings.ToActionOptions();
                var (result, _) = await Task.Run(() => AfkActions.Perform(options, () => _cancel || UserActive()));
                if (!_running) return;

                switch (result)
                {
                    case ActionResult.Done:
                        _actionCount++;
                        ActionsText.Text = _actionCount.ToString();
                        LastText.Text = DateTime.Now.ToString("HH:mm:ss");
                        if (_lastProblem != null) { _lastProblem = null; AddLog(Loc.T("log.back"), GreenB); }
                        if (_actionCount == 1) AddLog(Loc.T("log.first"), BlueB);
                        else if (_actionCount % 50 == 0) AddLog(Loc.T("log.count", _actionCount), BlueB);
                        break;
                    case ActionResult.NotFocused:
                        Problem(result, "log.notFocused");
                        break;
                    case ActionResult.FocusFailed:
                        if (!UserActive()) Problem(result, "log.focusFailed");
                        break;
                    case ActionResult.NoActions:
                        Problem(result, "log.noActions");
                        break;
                }

                double pause = _settings.RandomTiming ? 0.4 + _rng.NextDouble() * 1.6 : 1.0;
                if (result != ActionResult.Done) pause = 2;
                _nextAction = DateTime.Now.AddSeconds(pause);
            }
            finally
            {
                _busy = false;
            }
        }

        private void Problem(ActionResult kind, string key)
        {
            if (_lastProblem == kind) return;
            _lastProblem = kind;
            AddLog(Loc.T(key), AmberB);
        }

        // ================= UI-hjælpere =================

        private void SetRing(double fraction)
        {
            ProgressRing.StrokeDashArray = new DoubleCollection { Math.Max(fraction * RingCircumference, 0.0001), 1000 };
        }

        private void AddLog(string message, Brush color)
        {
            _log.Insert(0, new LogEntry { Time = DateTime.Now.ToString("HH:mm:ss"), Message = message, Color = color });
            while (_log.Count > 5) _log.RemoveAt(_log.Count - 1);
        }

        private void FadeOutOverlay(UIElement overlay)
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            fade.Completed += (s, _) =>
            {
                overlay.Visibility = Visibility.Collapsed;
                overlay.BeginAnimation(OpacityProperty, null);
                overlay.Opacity = 1;
            };
            overlay.BeginAnimation(OpacityProperty, fade);
        }

        private static void Animate(IAnimatable target, DependencyProperty prop, double to, double ms, double? from = null)
        {
            var a = new DoubleAnimation
            {
                To = to,
                Duration = TimeSpan.FromMilliseconds(ms),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            if (from.HasValue) a.From = from.Value;
            target.BeginAnimation(prop, a);
        }

        private static Brush Freeze(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        // ================= Events fra UI =================

        private void StartButton_Click(object sender, RoutedEventArgs e) => StartAfk();
        private void StopButton_Click(object sender, RoutedEventArgs e) => StopAfk();

        private void Toggle_Changed(object sender, RoutedEventArgs e)
        {
            _settings.Walk = WalkToggle.IsChecked == true;
            _settings.Jump = JumpToggle.IsChecked == true;
            _settings.Camera = CameraToggle.IsChecked == true;
            _settings.Click = ClickToggle.IsChecked == true;
            _settings.RandomTiming = RandomToggle.IsChecked == true;
            _settings.AutoFocus = AutoFocusToggle.IsChecked == true;
            _settings.SmartPause = SmartPauseToggle.IsChecked == true;
            _settings.LowPower = LowPowerToggle.IsChecked == true;
            _settings.CloseToTray = CloseToTrayToggle.IsChecked == true;
            _settings.NotifyOnClose = NotifyToggle.IsChecked == true;
            _settings.AutoRejoin = RejoinToggle.IsChecked == true;
            _settings.ShowOverlay = OverlayToggle.IsChecked == true;

            // Den aktive profil husker handlingerne
            var p = _settings.Active;
            p.Walk = _settings.Walk;
            p.Jump = _settings.Jump;
            p.Camera = _settings.Camera;
            p.Click = _settings.Click;
            p.RandomTiming = _settings.RandomTiming;

            if (_running && _settings.SmartPause) { _startTick = Environment.TickCount64; InputWatcher.Start(); }
            else InputWatcher.Stop();
            RefreshLowPower();
            UpdateOverlay();
            _settings.Save();
        }

        private void ConsentAccept_Click(object sender, RoutedEventArgs e)
        {
            _settings.Accepted = true;
            _settings.Save();
            FadeOutOverlay(ConsentOverlay);
        }

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void TrayButton_Click(object sender, RoutedEventArgs e) => HideToTray();

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            if (_settings.CloseToTray) HideToTray();
            else ExitApp();
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (_exiting) return;
            e.Cancel = true; // fx Alt+F4
            if (_settings.CloseToTray) HideToTray();
            else ExitApp();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_HOTKEY = 0x0312;
            if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                if (_running) StopAfk(); else StartAfk();
                handled = true;
            }
            return IntPtr.Zero;
        }

        // ================= Systembakke =================

        private void SetupTray()
        {
            SD.Icon icon = null;
            try { icon = SD.Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { }

            var font = new SD.Font("Segoe UI", 10f);
            var menu = new WF.ContextMenuStrip
            {
                Renderer = new DarkMenuRenderer(),
                ShowImageMargin = false,
                Font = font,
                Padding = new WF.Padding(2, 4, 2, 4)
            };
            _trayShow = new WF.ToolStripMenuItem("", null, (s, e) => ShowFromTray());
            _trayToggle = new WF.ToolStripMenuItem("", null, (s, e) => { if (_running) StopAfk(); else StartAfk(); });
            _trayMini = new WF.ToolStripMenuItem("", null, (s, e) => EnterMini());
            _trayProfiles = new WF.ToolStripMenuItem("");
            _trayCancelPower = new WF.ToolStripMenuItem("", null, (s, e) => CancelPowerAction()) { Visible = false };
            _trayQuit = new WF.ToolStripMenuItem("", null, (s, e) => ExitApp());

            var drop = (WF.ToolStripDropDownMenu)_trayProfiles.DropDown;
            drop.Renderer = new DarkMenuRenderer();
            drop.ShowImageMargin = false;
            drop.ShowCheckMargin = false;
            drop.Font = font;

            menu.Opening += (s, e) =>
            {
                _trayProfiles.DropDownItems.Clear();
                foreach (var p in _settings.Profiles)
                {
                    string name = p.Name;
                    bool active = name == _settings.ActiveProfile;
                    _trayProfiles.DropDownItems.Add(new WF.ToolStripMenuItem((active ? "●  " : "     ") + name, null,
                        (a, b) => SelectProfile(name)));
                }
            };

            menu.Items.Add(_trayShow);
            menu.Items.Add(_trayToggle);
            menu.Items.Add(_trayMini);
            menu.Items.Add(_trayProfiles);
            menu.Items.Add(_trayCancelPower);
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(_trayQuit);

            _tray = new WF.NotifyIcon
            {
                Icon = icon ?? SD.SystemIcons.Application,
                Text = "Novara",
                ContextMenuStrip = menu,
                Visible = true
            };
            _tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowFromTray(); };
        }

        private void HideToTray()
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150));
            fade.Completed += (s, e) => Hide();
            Root.BeginAnimation(OpacityProperty, fade);

            if (!_settings.TrayTipShown)
            {
                _tray.ShowBalloonTip(4000, Loc.T("balloon.title"), Loc.T("balloon.body"), WF.ToolTipIcon.Info);
                _settings.TrayTipShown = true;
                _settings.Save();
            }
        }

        public void ShowFromTray()
        {
            CloseMini();
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Animate(Root, OpacityProperty, 1, 250, 0);
            Animate(RootShift, TranslateTransform.YProperty, 0, 300, 10);
        }

        private void ExitApp()
        {
            _exiting = true;
            if (_running) _stats.Add(_startedAt, DateTime.Now - _startedAt, _actionCount);
            _running = false;
            _cancel = true;
            _timer.Stop();
            InputWatcher.Stop();
            if (_lowPid != 0) PowerSaver.Restore(_lowPid);
            CloseMini();
            try { _overlay?.Close(); } catch { }
            Native.ReleaseAll();
            _settings.Save();
            try { Native.UnregisterHotKey(new WindowInteropHelper(this).Handle, HotkeyId); } catch { }
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            Application.Current.Shutdown();
        }
    }
}
