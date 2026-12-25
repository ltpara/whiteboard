using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Principal;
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
        private const string HostPipeNamePrefix = "TeachingBoard.Host.Ipc.v1";
        private static readonly string HostPipeName = BuildHostPipeName();
        private const int MaximumPayloadBytes = 16 * 1024;
        private const int RunningHostConnectTimeoutMs = 120;
        private const int ShutdownRetryConnectTimeoutMs = 250;
        private const int ShutdownMaxRetryAttempts = 6;

        private readonly string _hostExePath;
        private readonly string _modelsDirectory;
        private readonly object _processLock = new object();
        private int? _launchedHostPid;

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

            string mode = ToModeArg(module);
            long ownerHwnd = 0;

            if (ownerWindow != null)
            {
                IntPtr hwnd = new WindowInteropHelper(ownerWindow).Handle;
                if (hwnd != IntPtr.Zero)
                    ownerHwnd = hwnd.ToInt64();
            }

            var command = new HostCommand
            {
                Mode = mode,
                OwnerHwnd = ownerHwnd,
                Topic = topic ?? string.Empty,
                ModelsDirectory = _modelsDirectory ?? string.Empty,
                ExitRequested = false
            };

            // Avoid creating a short-lived TeachingBoard.Host process for every click.
            // The running host owns the UI thread and can apply the command directly.
            // If it is not ready yet, retain the existing process-start fallback so
            // cold start and startup races continue to work as before.
            if (TrySendToRunningHost(command, RunningHostConnectTimeoutMs))
                return true;

            var args = new List<string>
            {
                "--mode",
                mode
            };

            if (ownerHwnd != 0)
            {
                args.Add("--owner");
                args.Add(ownerHwnd.ToString());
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
            int? trackedPid;
            lock (_processLock)
                trackedPid = _launchedHostPid;

            if (!File.Exists(_hostExePath) && !trackedPid.HasValue) return;

            var exitCommand = new HostCommand
            {
                Mode = "solid",
                Topic = string.Empty,
                ModelsDirectory = string.Empty,
                ExitRequested = true
            };

            // Only notify an already-running host via IPC; never cold-start TeachingBoard.Host.exe
            // when the user closed the parent whiteboard without ever opening the mini-board.
            // If we recently launched a host process that may still be creating its IPC pipe,
            // retry briefly (~1.5s total) before falling back to closing/terminating it cleanly.
            bool trackedHostAlive = trackedPid.HasValue && IsTrackedHostProcessAlive(trackedPid.Value);
            int maxAttempts = trackedHostAlive ? ShutdownMaxRetryAttempts : 1;
            int connectTimeoutMs = trackedHostAlive ? ShutdownRetryConnectTimeoutMs : RunningHostConnectTimeoutMs;

            bool ipcSent = false;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                if (TrySendToRunningHost(exitCommand, connectTimeoutMs))
                {
                    ipcSent = true;
                    break;
                }
                if (trackedPid.HasValue && !IsTrackedHostProcessAlive(trackedPid.Value))
                    break;
            }

            if (trackedPid.HasValue)
            {
                if (!ipcSent)
                    TryTerminateTrackedHostProcess(trackedPid.Value);

                lock (_processLock)
                {
                    if (_launchedHostPid == trackedPid)
                        _launchedHostPid = null;
                }
            }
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
                using (Process process = Process.Start(startInfo))
                {
                    if (process == null) return false;
                    lock (_processLock)
                        _launchedHostPid = process.Id;
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[TeachingBoardLauncher] Failed to launch host: " + ex);
                return false;
            }
        }

        private bool IsTrackedHostProcessAlive(int pid)
        {
            try
            {
                using (Process proc = Process.GetProcessById(pid))
                    return !proc.HasExited && IsMatchingHostProcess(proc);
            }
            catch
            {
                return false;
            }
        }

        private bool IsMatchingHostProcess(Process process)
        {
            try
            {
                string expectedName = Path.GetFileNameWithoutExtension(_hostExePath);
                return string.Equals(process.ProcessName, expectedName, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void TryTerminateTrackedHostProcess(int pid)
        {
            try
            {
                using (Process proc = Process.GetProcessById(pid))
                {
                    if (proc.HasExited || !IsMatchingHostProcess(proc)) return;
                    try
                    {
                        if (proc.CloseMainWindow() && proc.WaitForExit(1000))
                            return;
                    }
                    catch { }

                    if (!proc.HasExited)
                    {
                        try { proc.Kill(); } catch { }
                    }
                }
            }
            catch
            {
            }
        }

        private static string BuildHostPipeName()
        {
            int sessionId;
            using (Process currentProcess = Process.GetCurrentProcess())
                sessionId = currentProcess.SessionId;
            string userSid;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                userSid = identity?.User?.Value;
            return string.IsNullOrWhiteSpace(userSid)
                ? $"{HostPipeNamePrefix}.s{sessionId}"
                : $"{HostPipeNamePrefix}.s{sessionId}.{userSid}";
        }

        private static bool TrySendToRunningHost(HostCommand command, int timeoutMs)
        {
            try
            {
                byte[] payload = Serialize(command);
                if (payload.Length > MaximumPayloadBytes) return false;
                using (var client = new NamedPipeClientStream(".", HostPipeName, PipeDirection.Out))
                {
                    client.Connect(timeoutMs);
                    client.Write(payload, 0, payload.Length);
                    client.Flush();
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static byte[] Serialize(HostCommand command)
        {
            var serializer = new DataContractJsonSerializer(typeof(HostCommand));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, command);
                return stream.ToArray();
            }
        }

        [DataContract]
        private sealed class HostCommand
        {
            [DataMember(Order = 0)] public string Mode { get; set; }
            [DataMember(Order = 1)] public long OwnerHwnd { get; set; }
            [DataMember(Order = 2)] public string Topic { get; set; }
            [DataMember(Order = 3)] public string ModelsDirectory { get; set; }
            [DataMember(Order = 4)] public bool ExitRequested { get; set; }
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
            value = value ?? string.Empty;
            var result = new System.Text.StringBuilder(value.Length + 2).Append('"');
            int backslashes = 0;
            foreach (char character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (character == '"')
                {
                    result.Append('\\', backslashes * 2 + 1).Append('"');
                    backslashes = 0;
                    continue;
                }

                if (backslashes > 0)
                {
                    result.Append('\\', backslashes);
                    backslashes = 0;
                }
                result.Append(character);
            }

            if (backslashes > 0) result.Append('\\', backslashes * 2);
            return result.Append('"').ToString();
        }
    }
}
