using System;
using System.IO;
using System.Windows;
using ThirdPartyWhiteboard.Integration;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private TeachingBoardLauncher _teachingBoardLauncher;

        private TeachingBoardLauncher GetTeachingBoardLauncher()
        {
            if (_teachingBoardLauncher != null) return _teachingBoardLauncher;

            string hostExe = ResolveTeachingBoardHostPath();
            string modelRoot = GetClassroomAiModelRoot();
            _teachingBoardLauncher = new TeachingBoardLauncher(hostExe, modelRoot);
            return _teachingBoardLauncher;
        }

        private static string ResolveTeachingBoardHostPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                // 1. Standard third-party deployment layout
                Path.Combine(baseDir, "TeachingBoard", "TeachingBoard.Host.exe"),
#if DEBUG
                // 2. Local solution development layout (match current configuration first)
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "TeachingBoard.Host", "bin", "Debug", "net48", "TeachingBoard.Host.exe")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "TeachingBoard.Host", "bin", "Release", "net48", "TeachingBoard.Host.exe"))
#else
                // 2. Local solution development layout (match current configuration first)
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "TeachingBoard.Host", "bin", "Release", "net48", "TeachingBoard.Host.exe")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "TeachingBoard.Host", "bin", "Debug", "net48", "TeachingBoard.Host.exe"))
#endif
            };

            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                    return candidate;
            }

            return candidates[0];
        }

        private void LaunchTeachingBoardSolid_Click(object sender, RoutedEventArgs e)
        {
            CloseTeachingBoardHostPopups();
            GetTeachingBoardLauncher().OpenSolidGeometry(this);
        }

        private void LaunchTeachingBoardFunction_Click(object sender, RoutedEventArgs e)
        {
            CloseTeachingBoardHostPopups();
            GetTeachingBoardLauncher().OpenFunctionGraph(this);
        }

        private void LaunchTeachingBoardTutor_Click(object sender, RoutedEventArgs e)
        {
            CloseTeachingBoardHostPopups();
            string topic = _document?.Title;
            GetTeachingBoardLauncher().OpenAiTutor(this, topic);
        }

        private void CloseTeachingBoardHostPopups()
        {
            if (TeachingToolsPopup != null) TeachingToolsPopup.IsOpen = false;
            if (SubjectToolsPopup != null) SubjectToolsPopup.IsOpen = false;
        }

        private void ShutdownTeachingBoardHost()
        {
            _teachingBoardLauncher?.Shutdown();
        }
    }
}
