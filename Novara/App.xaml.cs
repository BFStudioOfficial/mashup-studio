using System;
using System.Threading;
using System.Windows;

namespace NovaAFK
{
    public partial class App : Application
    {
        private Mutex _mutex;
        private EventWaitHandle _showEvent;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Kun én kørende kopi - starter man igen, hentes den eksisterende frem.
            _mutex = new Mutex(true, "NovaAFK_SingleInstance_v1", out bool createdNew);
            if (!createdNew)
            {
                try { EventWaitHandle.OpenExisting("NovaAFK_Show_v1").Set(); } catch { }
                Shutdown();
                return;
            }

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "NovaAFK_Show_v1");
            var listener = new Thread(() =>
            {
                while (true)
                {
                    _showEvent.WaitOne();
                    Dispatcher.BeginInvoke(new Action(() => (MainWindow as MainWindow)?.ShowFromTray()));
                }
            }) { IsBackground = true };
            listener.Start();

            DispatcherUnhandledException += (s, ex) =>
            {
                ex.Handled = true;
                Native.ReleaseAll();
                MessageBox.Show(Loc.T("error") + "\n\n" + ex.Exception.Message, "Novara",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            };

            base.OnStartup(e);
            var window = new MainWindow();
            MainWindow = window;
            // Startet med Windows (--tray): bliv i systembakken, men gør hotkey m.m. klar
            if (Array.IndexOf(e.Args, "--tray") >= 0) new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
            else window.Show();
        }
    }
}
