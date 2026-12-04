using System;
using System.Threading;
using System.Windows;

namespace NovaLite
{
    public partial class App : Application
    {
        private Mutex _mutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Samme navn som den store Nova AFK, så de aldrig kører samtidig og trykker taster oven i hinanden
            _mutex = new Mutex(true, "NovaAFK_SingleInstance_v1", out bool createdNew);
            if (!createdNew)
            {
                try { EventWaitHandle.OpenExisting("NovaAFK_Show_v1").Set(); } catch { }
                Shutdown();
                return;
            }
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "NovaAFK_Show_v1");
            new Thread(() => { while (true) { show.WaitOne(); Dispatcher.BeginInvoke(new Action(() => (MainWindow as MainWindow)?.ShowWindow())); } })
            { IsBackground = true }.Start();

            DispatcherUnhandledException += (s, ex) => { ex.Handled = true; Native.ReleaseAll(); };
            base.OnStartup(e);
            MainWindow = new MainWindow();
            MainWindow.Show();
        }
    }
}
