using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;

namespace ThirdPartyWhiteboard.Integration
{
    /// <summary>
    /// 可从第三方 WPF 白板唤起的教学功能模块。
    /// </summary>
    public enum TeachingBoardModule
    {
        SolidGeometry,
        FunctionGraph,
        AiTutor
    }

    /// <summary>
    /// 第三方 WPF 白板零依赖接入辅助类（兼容 .NET Framework 4.5+ 与 .NET 6/8/10，不限 x86/x64）。
    /// 直接将本文件复制到第三方白板项目中，绑定 3 个按钮点击事件即可完成第一阶段集成。
    /// </summary>
    public sealed class TeachingBoardLauncher
    {
        private readonly string _hostExePath;
        private readonly string _modelsDirectory;

        /// <param name="hostExePath">
        /// TeachingBoard.Host.exe 的绝对或相对路径；留空时默认查找：
        /// {当前白板目录}\TeachingBoard\TeachingBoard.Host.exe
        /// </param>
        /// <param name="modelsDirectory">
        /// 可选：自定义 AI 外教本地模型根目录（包含 ASR / TTS / Alignment / Pronunciation / LLM 等子目录）。
        /// </param>
        public TeachingBoardLauncher(string hostExePath = null, string modelsDirectory = null)
        {
            _hostExePath = string.IsNullOrWhiteSpace(hostExePath)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TeachingBoard", "TeachingBoard.Host.exe")
                : hostExePath;
            _modelsDirectory = modelsDirectory;
        }

        public bool OpenSolidGeometry(Window ownerWindow = null)
            => Open(TeachingBoardModule.SolidGeometry, ownerWindow);

        public bool OpenFunctionGraph(Window ownerWindow = null)
            => Open(TeachingBoardModule.FunctionGraph, ownerWindow);

        public bool OpenAiTutor(Window ownerWindow = null, string topic = null)
            => Open(TeachingBoardModule.AiTutor, ownerWindow, topic);

        /// <summary>
        /// 唤起或切换独立板中板宿主到指定功能模块（单实例常驻，重复调用通过命名管道毫秒级切换，不会重复启动进程）。
        /// </summary>
        public bool Open(TeachingBoardModule module, Window ownerWindow = null, string topic = null)
        {
            if (!File.Exists(_hostExePath))
            {
                MessageBox.Show(
                    ownerWindow,
                    "未找到教学板中板组件：\n" + _hostExePath + "\n\n请确认已将 TeachingBoard 发布目录部署到白板程序同级目录。",
                    "教学组件未部署",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return false;
            }

            var args = new List<string>
            {
                "--mode",
                ToModeArg(module)
            };

            if (ownerWindow != null)
            {
                IntPtr hwnd = new WindowInteropHelper(ownerWindow).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    args.Add("--owner");
                    args.Add(hwnd.ToInt64().ToString());
                }
            }

            if (!string.IsNullOrWhiteSpace(topic))
            {
                args.Add("--topic");
                args.Add(QuoteArg(topic));
            }

            if (!string.IsNullOrWhiteSpace(_modelsDirectory))
            {
                args.Add("--models");
                args.Add(QuoteArg(_modelsDirectory));
            }

            return StartHostProcess(string.Join(" ", args));
        }

        /// <summary>
        /// 建议在第三方白板主窗口 Closing/Closed 时调用，通知板中板宿主优雅退出。
        /// </summary>
        public void Shutdown()
        {
            if (!File.Exists(_hostExePath)) return;
            StartHostProcess("--exit");
        }

        private bool StartHostProcess(string arguments)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = _hostExePath,
                    Arguments = arguments,
                    WorkingDirectory = Path.GetDirectoryName(_hostExePath) ?? AppDomain.CurrentDomain.BaseDirectory,
                    UseShellExecute = false
                };
                Process.Start(startInfo);
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[TeachingBoardLauncher] Failed to launch host: " + ex);
                return false;
            }
        }

        private static string ToModeArg(TeachingBoardModule module)
        {
            switch (module)
            {
                case TeachingBoardModule.FunctionGraph:
                    return "function";
                case TeachingBoardModule.AiTutor:
                    return "tutor";
                default:
                    return "solid";
            }
        }

        private static string QuoteArg(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
