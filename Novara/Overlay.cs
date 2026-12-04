using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NovaAFK
{
    /// <summary>Lille gennemsigtig boks oven på Roblox. Man kan klikke igennem den, og den tager aldrig fokus.</summary>
    internal class OverlayWindow : Window
    {
        private readonly TextBlock _text;
        private readonly Ellipse _dot;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);

        public OverlayWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Focusable = false;
            IsHitTestVisible = false;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 12.5;
            UseLayoutRounding = true;

            _dot = new Ellipse { Width = 7, Height = 7, Fill = Brushes.LimeGreen, VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock
            {
                Text = "novara", FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            _text = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xCA, 0xD4)),
                Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(_dot);
            row.Children.Add(name);
            row.Children.Add(_text);

            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x10, 0x11, 0x16)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 12, 6),
                Child = row
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var h = new WindowInteropHelper(this).Handle;
            const int GWL_EXSTYLE = -20;
            const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
            SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE);
        }

        public void SetContent(string text, Brush dot)
        {
            if (_text.Text != text) _text.Text = text;
            _dot.Fill = dot;
        }

        /// <summary>Placer nederst til venstre i Roblox-vinduet (koordinater i skærm-pixels).</summary>
        public void PlaceInside(int left, int bottom)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            double x = left / dpi.DpiScaleX + 16;
            double y = bottom / dpi.DpiScaleY - (ActualHeight > 0 ? ActualHeight : 32) - 16;
            if (Math.Abs(Left - x) > 0.5) Left = x;
            if (Math.Abs(Top - y) > 0.5) Top = y;
        }
    }
}
