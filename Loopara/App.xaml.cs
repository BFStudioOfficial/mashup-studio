using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace Loopara
{
    public partial class App : Application
    {
        private Mutex _mutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            _mutex = new Mutex(true, "Loopara_SingleInstance_v1", out bool createdNew);
            if (!createdNew)
            {
                try { EventWaitHandle.OpenExisting("Loopara_Show_v1").Set(); } catch { }
                Shutdown();
                return;
            }
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Loopara_Show_v1");
            new Thread(() => { while (true) { show.WaitOne(); Dispatcher.BeginInvoke(new Action(() => (MainWindow as MainWindow)?.ShowWindow())); } })
            { IsBackground = true }.Start();

            DispatcherUnhandledException += (s, ex) =>
            {
                ex.Handled = true;
                Native.ReleaseButtons();
            };
            // Kun til automatiske tests: optag også input, som andre programmer sender
            if (Array.IndexOf(e.Args, "--accept-injected") >= 0) Recorder.AcceptInjected = true;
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
