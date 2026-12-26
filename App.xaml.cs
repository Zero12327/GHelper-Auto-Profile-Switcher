using System;
using System.Linq;
using System.Threading;
using System.Windows;

namespace GHelperAutoProfileSwitcher
{
    public partial class App : System.Windows.Application
    {
        private const string SingleInstanceMutexName = @"Local\GHelperAutoProfileSwitcher_SingleInstance_Mutex";
        private const string ShowWindowEventName = @"Local\GHelperAutoProfileSwitcher_ShowWindow_Event";

        private Mutex? _singleInstanceMutex;
        private bool _ownsMutex;
        private EventWaitHandle? _showWindowEvent;
        private ManualResetEvent? _shutdownEvent;
        private MainWindow? _mainWindow;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool startHidden = e.Args.Any(arg => string.Equals(arg, "-hidden", StringComparison.OrdinalIgnoreCase));

            _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
            _ownsMutex = createdNew;

            if (!createdNew)
            {
                if (!startHidden)
                {
                    try
                    {
                        using var existingEvent = EventWaitHandle.OpenExisting(ShowWindowEventName);
                        existingEvent.Set();
                    }
                    catch
                    {
                        // Primary instance may still be starting or exiting
                    }
                }

                Shutdown();
                return;
            }

            this.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
            _shutdownEvent = new ManualResetEvent(false);

            _mainWindow = new MainWindow();

            StartActivationListener();

            if (!startHidden)
            {
                _mainWindow.Show();
            }
        }

        private void StartActivationListener()
        {
            var waitHandles = new WaitHandle[] { _showWindowEvent!, _shutdownEvent! };
            var listenerThread = new Thread(() =>
            {
                try
                {
                    while (true)
                    {
                        int signaled = WaitHandle.WaitAny(waitHandles);
                        if (signaled == 1)
                        {
                            break;
                        }

                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            _mainWindow?.BringToForeground();
                        }));
                    }
                }
                catch
                {
                    // Ignore wait handle disposal during shutdown
                }
            })
            {
                IsBackground = true,
                Name = "SingleInstanceActivationListener"
            };
            listenerThread.Start();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                _shutdownEvent?.Set();
            }
            catch
            {
                // Ignore
            }

            _showWindowEvent?.Dispose();
            _shutdownEvent?.Dispose();

            if (_singleInstanceMutex != null)
            {
                if (_ownsMutex)
                {
                    try
                    {
                        _singleInstanceMutex.ReleaseMutex();
                    }
                    catch
                    {
                        // Ignore
                    }
                }
                _singleInstanceMutex.Dispose();
            }

            base.OnExit(e);
        }
    }
}