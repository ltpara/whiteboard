using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Whiteboard.Core.Infrastructure;

namespace Whiteboard.App
{
    public partial class App : Application
    {
        private readonly RollingLog _log = new RollingLog();

        public App()
        {
            DispatcherUnhandledException += Application_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            _log.Write("INFO", "Application started.");
            var home = new HomeWindow();
            MainWindow = home;
            home.Show();

            if (e.Args.Length == 0 || !string.Equals(Path.GetExtension(e.Args[0]), ".wboard",
                    StringComparison.OrdinalIgnoreCase)) return;

            string documentPath = e.Args[0];
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(() => home.OpenStartupDocument(documentPath)));
        }

        private void Application_DispatcherUnhandledException(object sender,
            DispatcherUnhandledExceptionEventArgs e)
        {
            _log.Write("ERROR", "Unhandled UI thread exception.", e.Exception);
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject as Exception;
            string message = "Unhandled application exception. Process terminating: " + e.IsTerminating + ".";
            _log.Write("FATAL", message, exception);
        }
    }
}
