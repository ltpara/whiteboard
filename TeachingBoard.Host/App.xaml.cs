using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace TeachingBoard.Host
{
    public partial class App : Application
    {
        private const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hFile, uint dwFlags);

        static App()
        {
            // On Windows 11 24H2+, C:\Windows\System32\onnxruntime.dll (v1.17.1) can be loaded
            // by OS components before sherpa-onnx-c-api.dll loads, causing ORT API v28 mismatch
            // and AccessViolationException in SherpaOnnxCreateOfflineTts.
            // Preload our bundled onnxruntime.dll (1.32.0) first so the process binds to it.
            PreloadBundledNativeDll("onnxruntime_providers_shared.dll");
            PreloadBundledNativeDll("onnxruntime.dll");
        }

        private static void PreloadBundledNativeDll(string fileName)
        {
            try
            {
                string fullPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fileName);
                if (File.Exists(fullPath))
                {
                    LoadLibraryEx(fullPath, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
                }
            }
            catch
            {
            }
        }

        private SingleInstanceIpc _ipc;
        private MiniBoardWindow _mainWindow;

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            HostLaunchArgs args = HostLaunchArgs.Parse(e.Args);
            _ipc = new SingleInstanceIpc();

            if (!_ipc.IsPrimaryInstance)
            {
                SingleInstanceIpc.TrySendToRunningInstance(args);
                Shutdown(0);
                return;
            }

            if (args.ExitRequested)
            {
                Shutdown(0);
                return;
            }

            _mainWindow = new MiniBoardWindow(args);
            MainWindow = _mainWindow;

            _ipc.CommandReceived += cmd =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_mainWindow != null)
                        _mainWindow.ApplyLaunchCommand(cmd);
                }));
            };
            _ipc.StartListening();
            _mainWindow.Show();
        }

        private void Application_Exit(object sender, ExitEventArgs e)
        {
            try
            {
                var pendingCleanup = _mainWindow?.PendingShutdownCleanupTask;
                pendingCleanup?.Wait(TimeSpan.FromSeconds(5));
            }
            catch { }
            try { _ipc?.Dispose(); } catch { }
        }
    }
}
