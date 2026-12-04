using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace Clickara
{
    public partial class App : Application
    {
        private Mutex _mutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            _mutex = new Mutex(true, "Clickara_SingleInstance_v1", out bool createdNew);
            if (!createdNew)
            {
                try { EventWaitHandle.OpenExisting("Clickara_Show_v1").Set(); } catch { }
                Shutdown();
                return;
            }
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Clickara_Show_v1");
            new Thread(() => { while (true) { show.WaitOne(); Dispatcher.BeginInvoke(new Action(() => (MainWindow as MainWindow)?.ShowWindow())); } })
            { IsBackground = true }.Start();

            DispatcherUnhandledException += (s, ex) =>
            {
                ex.Handled = true;
                Native.Button(false, false);
                Native.Button(true, false);
            };
            base.OnStartup(e);
            MainWindow = new MainWindow();
            MainWindow.Show();
        }

        public static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }
}
