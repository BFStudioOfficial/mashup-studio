using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NovaAFK
{
    /// <summary>Lille vindue, der ligger øverst: tid, status og start/stop.</summary>
    public partial class MiniWindow : Window
    {
        public event Action ToggleRequested;
        public event Action ExpandRequested;

        private bool? _shownRunning;

        public MiniWindow()
        {
            InitializeComponent();
            ExpandButton.ToolTip = Loc.T("tip.expand");
            Loaded += (s, e) => Card.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        }

        public void SetState(string time, string sub, Brush dot, bool running)
        {
            if (TimeText.Text != time) TimeText.Text = time;
            if (SubText.Text != sub) SubText.Text = sub;
            Dot.Fill = dot;
            ExpandButton.ToolTip = Loc.T("tip.expand");

            if (_shownRunning == running) return;
            _shownRunning = running;
            if (running)
            {
                ToggleButton.Style = (Style)FindResource("GhostButton");
                ToggleButton.Foreground = (Brush)FindResource("RedBrush");
                ToggleIcon.Text = "";
            }
            else
            {
                ToggleButton.Style = (Style)FindResource("PrimaryButton");
                ToggleButton.ClearValue(ForegroundProperty);
                ToggleIcon.Text = "";
            }
        }

        private void Card_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { ExpandRequested?.Invoke(); return; }
            try { DragMove(); } catch (InvalidOperationException) { }
        }

        private void Toggle_Click(object sender, RoutedEventArgs e) => ToggleRequested?.Invoke();
        private void Expand_Click(object sender, RoutedEventArgs e) => ExpandRequested?.Invoke();
    }
}
