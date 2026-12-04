using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace NovaLite
{
    public partial class MainWindow : Window
    {
        private static readonly bool Da = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "da";
        private static string T(string da, string en) => Da ? da : en;

        private static readonly Brush Green = Br("#3DDC97"), Red = Br("#F2546B"), Amber = Br("#F5B451"), Accent = Br("#7C6CFF");
        private static readonly string IniPath = Path.Combine(DataDir(), "lite.ini");

        /// <summary>%AppData%\Novara - flytter den gamle NovaAFK-mappe med over første gang.</summary>
        private static string DataDir()
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(root, "Novara"), old = Path.Combine(root, "NovaAFK");
            try
            {
                if (!Directory.Exists(dir) && Directory.Exists(old))
                {
                    try { Directory.Move(old, dir); }
                    catch
                    {
                        Directory.CreateDirectory(dir);
                        foreach (var f in Directory.GetFiles(old)) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), false);
                    }
                }
            }
            catch { }
            return dir;
        }

        private readonly Dictionary<string, bool> _cfg = new Dictionary<string, bool>
        {
            ["walk"] = true, ["jump"] = true, ["camera"] = true, ["click"] = false, ["pause"] = true, ["rejoin"] = true, ["tip"] = false
        };
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        private readonly RobloxLog _log = new RobloxLog();
        private readonly Random _rng = new Random();
        private WF.NotifyIcon _tray;
        private WF.ToolStripMenuItem _trayToggle;

        private bool _running, _busy, _paused, _polling, _rejoining, _exiting;
        private volatile bool _cancel;
        private DateTime _startedAt, _next, _lastPoll, _leftAt, _rejoinAt;
        private (int code, DateTime at)? _kick;
        private long _startTick;
        private int _count, _tries;

        public MainWindow()
        {
            InitializeComponent();
            Load();
            WalkBox.Content = T("Gå lidt rundt", "Walk around");
            JumpBox.Content = T("Hop", "Jump");
            CameraBox.Content = T("Drej kameraet", "Turn the camera");
            ClickBox.Content = T("Klik (kun over Roblox)", "Click (only over Roblox)");
            PauseBox.Content = T("Smart pause, når du selv spiller", "Smart pause while you play");
            RejoinBox.Content = T("Join igen, hvis du bliver smidt ud", "Rejoin if you get kicked");
            HotkeyText.Text = T("starter og stopper, også i spillet", "starts and stops, even in-game");
            WalkBox.IsChecked = _cfg["walk"]; JumpBox.IsChecked = _cfg["jump"]; CameraBox.IsChecked = _cfg["camera"];
            ClickBox.IsChecked = _cfg["click"]; PauseBox.IsChecked = _cfg["pause"]; RejoinBox.IsChecked = _cfg["rejoin"];
            Say(T("Klar. Åbn Roblox og tryk Start.", "Ready. Open Roblox and hit Start."));

            SetupTray();
            UpdateUi();
            _timer.Tick += Tick;
            _timer.Start();
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(h).AddHook(WndProc);
                if (!Native.RegisterHotKey(h, 1, 0x4000, 0x77)) Say(T("F8 er optaget af et andet program", "F8 is taken by another program"));
            };
            Closing += (s, e) => { if (!_exiting) { e.Cancel = true; HideToTray(); } };
        }

        // ---------- Indstillinger (lille ini-fil) ----------

        private void Load()
        {
            try
            {
                foreach (var line in File.ReadAllLines(IniPath))
                {
                    var p = line.Split('=');
                    if (p.Length == 2 && _cfg.ContainsKey(p[0])) _cfg[p[0]] = p[1] == "1";
                }
            }
            catch { }
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(IniPath));
                File.WriteAllLines(IniPath, _cfg.Select(kv => kv.Key + "=" + (kv.Value ? "1" : "0")));
            }
            catch { }
        }

        private void Setting_Click(object sender, RoutedEventArgs e)
        {
            _cfg["walk"] = WalkBox.IsChecked == true;
            _cfg["jump"] = JumpBox.IsChecked == true;
            _cfg["camera"] = CameraBox.IsChecked == true;
            _cfg["click"] = ClickBox.IsChecked == true;
            _cfg["pause"] = PauseBox.IsChecked == true;
            _cfg["rejoin"] = RejoinBox.IsChecked == true;
            if (_running && _cfg["pause"]) InputWatcher.Start(); else InputWatcher.Stop();
            Save();
        }

        // ---------- Start / stop ----------

        private void Toggle()
        {
            if (_running) Stop(); else Start();
        }

        private void Start()
        {
            _running = true;
            _cancel = false;
            _paused = false;
            _rejoining = false;
            _kick = null;
            _count = 0;
            _startedAt = DateTime.Now;
            _startTick = (long)Native.GetTickCount64();
            _next = DateTime.Now.AddSeconds(1);
            if (_cfg["pause"]) InputWatcher.Start();
            Say(T("Startet", "Started"));
            UpdateUi();
        }

        private void Stop()
        {
            _running = false;
            _cancel = true;
            _paused = false;
            _rejoining = false;
            InputWatcher.Stop();
            Say(T($"Stoppet efter {DateTime.Now - _startedAt:hh\\:mm\\:ss}", $"Stopped after {DateTime.Now - _startedAt:hh\\:mm\\:ss}"));
            UpdateUi();
        }

        private bool UserActive()
        {
            if (!_cfg["pause"] || !InputWatcher.Running) return false;
            long last = InputWatcher.LastRealTick;
            return last > _startTick + 1500 && (long)Native.GetTickCount64() - last < 6000;
        }

        private void UpdateUi()
        {
            bool on = _running;
            Dot.Fill = !on ? Red : _paused || _rejoining ? Amber : Green;
            StateText.Text = !on ? T("Stoppet", "Stopped") : _rejoining ? T("Joiner igen", "Rejoining")
                           : _paused ? T("Pause", "Paused") : T("Kører", "Running");
            SubText.Text = !on ? T("tryk start", "press start")
                         : _paused ? T("pause, du bruger PC'en", "paused, you're using your PC") : T("har kørt i", "running for");
            CountText.Text = on ? _count + T(" handlinger", " actions") : "";
            MainIcon.Text = on ? "" : "";
            MainLabel.Text = on ? "Stop" : "Start";
            MainButton.Background = on ? Brushes.Transparent : Accent;
            MainButton.BorderBrush = on ? Br("#34363F") : Accent;
            MainButton.Foreground = on ? Red : Brushes.White;
            if (!on) TimeText.Text = "00:00:00";
            if (_trayToggle != null)
            {
                _trayToggle.Text = on ? "Stop" : "Start";
                _tray.Text = "Novara Lite - " + StateText.Text;
            }
        }

        // ---------- Løkke ----------

        private void Tick(object sender, EventArgs e)
        {
            var now = DateTime.Now;
            if (!_polling && (now - _lastPoll).TotalSeconds >= 2) { _lastPoll = now; _ = PollAsync(); }
            CheckKick(now);
            if (!_running) return;

            TimeText.Text = (now - _startedAt).ToString(@"hh\:mm\:ss");
            bool paused = UserActive();
            if (paused != _paused) { _paused = paused; UpdateUi(); }
            if (_busy || _paused || _rejoining || now < _next) return;
            _ = ActAsync();
        }

        private async Task ActAsync()
        {
            _busy = true;
            bool w = _cfg["walk"], j = _cfg["jump"], c = _cfg["camera"], k = _cfg["click"];
            bool ok = await Task.Run(() => Native.Perform(w, j, c, k, () => _cancel || UserActive()));
            if (_running && ok) { _count++; CountText.Text = _count + T(" handlinger", " actions"); }
            _next = DateTime.Now.AddSeconds(ok ? 0.4 + _rng.NextDouble() * 1.6 : 2);
            _busy = false;
        }

        // ---------- Smidt ud? Join igen ----------

        private async Task PollAsync()
        {
            _polling = true;
            try
            {
                foreach (var (kind, code) in await Task.Run(() => _log.Poll()))
                {
                    if (kind == LogKind.Left) { _leftAt = DateTime.Now; _kick = null; }
                    else if (kind == LogKind.Kicked && (DateTime.Now - _leftAt).TotalSeconds > 5) _kick = (code, DateTime.Now);
                    else if (kind == LogKind.Joined)
                    {
                        _kick = null; // teleport eller rejoin
                        if (_rejoining) { _rejoining = false; _tries = 0; Say(T("Tilbage i spillet", "Back in the game")); UpdateUi(); }
                    }
                }
            }
            finally { _polling = false; }
        }

        private void CheckKick(DateTime now)
        {
            if (_kick is (int code, DateTime at) && (now - at).TotalSeconds >= 6)
            {
                _kick = null;
                if (!_running) return;
                Notify(T($"Du blev smidt ud af Roblox (kode {code}).", $"You got kicked from Roblox (code {code})."));
                if (_cfg["rejoin"] && code != 273) { _tries = 0; _ = RejoinAsync(); }
            }
            else if (_rejoining && _running && (now - _rejoinAt).TotalSeconds > 120) _ = RejoinAsync();
        }

        private async Task RejoinAsync()
        {
            long place = _log.LastPlaceId;
            if (place <= 0 || _tries >= 5)
            {
                _rejoining = false;
                Notify(T("Kunne ikke joine igen. Prøv selv.", "Couldn't rejoin. Try it yourself."));
                UpdateUi();
                return;
            }
            _tries++;
            _rejoining = true;
            _rejoinAt = DateTime.Now;
            Say(T($"Joiner igen (forsøg {_tries} af 5)…", $"Rejoining (try {_tries} of 5)…"));
            UpdateUi();
            await Task.Run(() =>
            {
                foreach (var p in Process.GetProcessesByName("RobloxPlayerBeta"))
                    using (p) try { p.Kill(); p.WaitForExit(5000); } catch { }
            });
            await Task.Delay(2000);
            if (!_running) { _rejoining = false; return; }
            try { Process.Start("roblox://experiences/start?placeId=" + place); }
            catch { _rejoining = false; UpdateUi(); }
        }

        // ---------- Systembakke ----------

        private void SetupTray()
        {
            var menu = new WF.ContextMenuStrip();
            menu.Items.Add(T("Vis Novara", "Show Novara"), null, (s, e) => ShowWindow());
            _trayToggle = (WF.ToolStripMenuItem)menu.Items.Add("Start", null, (s, e) => Toggle());
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(T("Afslut", "Quit"), null, (s, e) => Quit());
            _tray = new WF.NotifyIcon
            {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetEntryAssembly().Location),
                ContextMenuStrip = menu,
                Visible = true
            };
            _tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowWindow(); };
        }

        private void HideToTray()
        {
            Hide();
            if (_cfg["tip"]) return;
            _cfg["tip"] = true;
            Save();
            _tray.ShowBalloonTip(4000, "Novara Lite",
                T("Den kører stadig her i systembakken. Højreklik for at afslutte.", "Still running down here in the tray. Right-click to quit."),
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
            _cancel = true;
            InputWatcher.Stop();
            Native.ReleaseAll();
            _tray.Visible = false;
            _tray.Dispose();
            Application.Current.Shutdown();
        }

        private void Notify(string msg)
        {
            Say(msg);
            _tray.ShowBalloonTip(5000, "Novara Lite", msg, WF.ToolTipIcon.Warning);
        }

        private void Say(string msg) => LogText.Text = DateTime.Now.ToString("HH:mm") + "  " + msg;

        private IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0312 && w.ToInt32() == 1) { Toggle(); handled = true; }
            return IntPtr.Zero;
        }

        private void Toggle_Click(object sender, RoutedEventArgs e) => Toggle();
        private void Hide_Click(object sender, RoutedEventArgs e) => HideToTray();
        private void Drag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }

        private static Brush Br(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }
}
