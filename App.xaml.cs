using System;
using System.Windows;
using System.Threading.Tasks;
using System.IO;
using System.Diagnostics;
using System.Threading;

namespace zxmapper
{
    public partial class App : Application
    {
        private static string logPath = "zxmapper_debug.log";
        private const string AppName = "ZXMapper";
        private static Mutex _mutex = null;

        public App()
        {
            LogMessage("Application starting...");
            try
            {
                this.DispatcherUnhandledException += App_DispatcherUnhandledException;
                AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
                TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
                LogMessage("Event handlers registered");
            }
            catch (Exception ex)
            {
                LogMessage($"Error in App constructor: {ex}");
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            LogMessage("OnStartup called");

            const string mutexName = "Global\\" + AppName;
            _mutex = new Mutex(true, mutexName, out bool createdNew);

            if (!createdNew)
            {
                LogMessage("Another instance is already running. Exiting.");
                _mutex = null;
                Shutdown();
                return;
            }

            LogMessage("No other instance found. Continuing startup.");

            base.OnStartup(e);
            
            try
            {
                var mainWindow = new MainWindow();
                mainWindow.Show();
                LogMessage("MainWindow created and shown");
            }
            catch (Exception ex)
            {
                LogMessage($"Error in OnStartup: {ex}");
                ShowError("Startup Error", ex);
                Shutdown();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            LogMessage("OnExit called");

            if (_mutex != null)
            {
                _mutex.ReleaseMutex();
                _mutex.Dispose();
            }

            base.OnExit(e);
        }

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            LogMessage($"Dispatcher Exception: {e.Exception}");
            ShowError("Application Error (Dispatcher)", e.Exception);
            e.Handled = true;
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            LogMessage($"Domain Exception: {e.ExceptionObject}");
            ShowError("Application Error (Domain)", e.ExceptionObject as Exception);
        }

        private void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            LogMessage($"Task Exception: {e.Exception}");
            ShowError("Application Error (Task)", e.Exception);
            e.SetObserved();
        }

        private void ShowError(string title, Exception ex)
        {
            string message = $"Error: {ex.Message}\n\nStack Trace:\n{ex.StackTrace}";
            if (ex.InnerException != null)
            {
                message += $"\n\nInner Exception:\n{ex.InnerException.Message}";
            }
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private static void LogMessage(string message)
        {
            try
            {
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                string logMessage = $"{timestamp}: {message}\n";
                File.AppendAllText(logPath, logMessage);
                Debug.WriteLine(logMessage);
            }
            catch
            {
                // Ignore logging errors
            }
        }
    }
} 