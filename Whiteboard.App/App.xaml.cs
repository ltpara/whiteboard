using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Whiteboard.Core.Infrastructure;

namespace Whiteboard.App
{
    public partial class App : Application
    {
        public App()
        {
            DispatcherUnhandledException += Application_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            // Ensure every Window across the entire product renders razor-sharp Display ClearType text
            // and crisp 1px pixel-aligned borders at 100% / 125% / 150% / 200% Windows DPI.
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler(OnAnyWindowLoaded));
        }

        private static void OnAnyWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is Window w)
            {
                TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
                TextOptions.SetTextRenderingMode(w, TextRenderingMode.ClearType);
                TextOptions.SetTextHintingMode(w, TextHintingMode.Fixed);
                w.UseLayoutRounding = true;
                w.SnapsToDevicePixels = true;
            }
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            ApplicationLog.Info("Application started.");
            ShutdownMode = ShutdownMode.OnMainWindowClose;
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
            ApplicationLog.Error("Unhandled UI thread exception.", e.Exception);
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject as Exception;
            string message = "Unhandled application exception. Process terminating: " + e.IsTerminating + ".";
            ApplicationLog.Fatal(message, exception);
        }
    }

    internal static class ApplicationLog
    {
        private static readonly RollingLog Log = new RollingLog();

        public static void Info(string message)
        {
            Log.Write("INFO", message);
        }

        public static void Error(string message, Exception exception)
        {
            Log.Write("ERROR", message, exception);
        }

        public static void Fatal(string message, Exception exception)
        {
            Log.Write("FATAL", message, exception);
        }
    }
}
