using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Whiteboard.App
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            var home = new HomeWindow();
            MainWindow = home;
            home.Show();

            if (e.Args.Length == 0 || !string.Equals(Path.GetExtension(e.Args[0]), ".wboard",
                    StringComparison.OrdinalIgnoreCase)) return;

            string documentPath = e.Args[0];
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(() => home.OpenStartupDocument(documentPath)));
        }
    }
}
