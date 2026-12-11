using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Loopara
{
    /// <summary>
    /// Gennemsigtigt lag over hele skærmen (alle skærme). Klik for at sætte et punkt.
    /// Viser de punkter, der allerede er, med nummer og rækkefølge.
    /// </summary>
    internal sealed class PickerWindow : Window
    {
        private readonly Canvas _canvas = new Canvas();
        private readonly List<Step> _steps;
        private readonly int _editIndex; // -1 = tilføj nye punkter, ellers flyt dette punkt
        private readonly Action<int, int> _onPick;
        private readonly Line _h = Hair(), _v = Hair();
        private readonly Border _tag;
        private readonly TextBlock _tagText = new TextBlock { Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold };
        private readonly Canvas _marks = new Canvas();

        private static readonly Brush Accent = App.Brush("#F2762E");

        public PickerWindow(List<Step> steps, int editIndex, string hint, Action<int, int> onPick)
        {
            _steps = steps;
            _editIndex = editIndex;
            _onPick = onPick;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = new SolidColorBrush(Color.FromArgb(0x55, 0x06, 0x07, 0x0B));
            Cursor = Cursors.Cross;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Left = SystemParameters.VirtualScreenLeft; Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth; Height = SystemParameters.VirtualScreenHeight;

            _tag = new Border { Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x10, 0x11, 0x16)), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4, 8, 4), Child = _tagText, IsHitTestVisible = false };
            _canvas.Children.Add(_marks);
            _canvas.Children.Add(_h);
            _canvas.Children.Add(_v);
            _canvas.Children.Add(_tag);
            Content = _canvas;

            SourceInitialized += (s, e) =>
            {
                // Dæk hele det virtuelle skrivebord i rigtige pixels
                var hwnd = new WindowInteropHelper(this).Handle;
                Native.SetWindowPos(hwnd, new IntPtr(-1), Native.GetSystemMetrics(76), Native.GetSystemMetrics(77),
                                    Native.GetSystemMetrics(78), Native.GetSystemMetrics(79), 0x0010 | 0x0040);
            };
            Loaded += (s, e) =>
            {
                Activate();
                Keyboard.Focus(this);
                AddHint(hint);
                DrawMarks();
                Track();
            };
            MouseMove += (s, e) => Track();
            MouseLeftButtonUp += (s, e) => Pick();
            MouseRightButtonUp += (s, e) => Close();
            KeyDown += (s, e) => { if (e.Key == Key.Escape || e.Key == Key.Enter || e.Key == Key.Space) Close(); };
            Deactivated += (s, e) => { if (IsVisible) Close(); };
        }

        private static Line Hair() => new Line
        {
            Stroke = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 4 },
            IsHitTestVisible = false
        };

        private Point ToLocal(int x, int y) => PointFromScreen(new Point(x, y));

        private void Track()
        {
            var c = Native.Cursor();
            var p = ToLocal(c.X, c.Y);
            _h.X1 = 0; _h.X2 = ActualWidth; _h.Y1 = _h.Y2 = p.Y;
            _v.Y1 = 0; _v.Y2 = ActualHeight; _v.X1 = _v.X2 = p.X;
            _tagText.Text = $"{c.X}, {c.Y}";
            _tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double tx = p.X + 16, ty = p.Y + 16;
            if (tx + _tag.DesiredSize.Width > ActualWidth) tx = p.X - 16 - _tag.DesiredSize.Width;
            if (ty + _tag.DesiredSize.Height > ActualHeight) ty = p.Y - 16 - _tag.DesiredSize.Height;
            Canvas.SetLeft(_tag, tx);
            Canvas.SetTop(_tag, ty);
        }

        private void Pick()
        {
            var c = Native.Cursor();
            _onPick(c.X, c.Y);
            if (_editIndex >= 0) { Close(); return; }
            DrawMarks();
        }

        private void DrawMarks()
        {
            _marks.Children.Clear();
            Point? prev = null;
            int n = 0;
            for (int i = 0; i < _steps.Count && n < 80; i++)
            {
                var s = _steps[i];
                if (!s.HasPoint || s.Kind == StepKind.Move) continue; // baner ville fylde hele skærmen
                n++;
                var p = ToLocal(s.X, s.Y);
                if (prev is Point a)
                    _marks.Children.Add(new Line { X1 = a.X, Y1 = a.Y, X2 = p.X, Y2 = p.Y, Stroke = Accent, StrokeThickness = 2, Opacity = 0.55, StrokeDashArray = new DoubleCollection { 3, 3 } });
                prev = p;
                bool editing = i == _editIndex;
                var dot = new Border
                {
                    Width = 26, Height = 26, CornerRadius = new CornerRadius(13),
                    Background = editing ? Brushes.Transparent : Accent,
                    BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
                    Opacity = editing ? 0.6 : 1,
                    Child = new TextBlock { Text = (i + 1).ToString(), Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(dot, p.X - 13);
                Canvas.SetTop(dot, p.Y - 13);
                _marks.Children.Add(dot);
            }
        }

        private void AddHint(string text)
        {
            // Placér beskeden øverst på hovedskærmen
            var top = ToLocal(Native.GetSystemMetrics(0) / 2, 0);
            var hint = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x10, 0x11, 0x16)),
                BorderBrush = App.Brush("#2A2C35"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 11, 18, 11),
                IsHitTestVisible = false,
                Child = new TextBlock { Text = text, Foreground = App.Brush("#ECECF1"), FontSize = 14 }
            };
            hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(hint, top.X - hint.DesiredSize.Width / 2);
            Canvas.SetTop(hint, top.Y + 28);
            _canvas.Children.Add(hint);
        }
    }
}
