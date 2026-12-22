using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TeachingBoard.Host
{
    /// <summary>
    /// Single-instance named-pipe IPC bridge so a third-party WPF whiteboard can launch or
    /// instantly switch modes (solid / function / tutor) via CLI without starting duplicate processes.
    /// </summary>
    internal sealed class SingleInstanceIpc : IDisposable
    {
        public const string MutexName = @"Local\TeachingBoard.Host.SingleInstance.v1";
        public const string PipeName = "TeachingBoard.Host.Ipc.v1";

        private static readonly DataContractJsonSerializer Serializer =
            new DataContractJsonSerializer(typeof(HostLaunchArgs));

        private readonly Mutex _mutex;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private Task _listenTask;

        public bool IsPrimaryInstance { get; }

        public event Action<HostLaunchArgs> CommandReceived;

        public SingleInstanceIpc()
        {
            _mutex = new Mutex(true, MutexName, out bool createdNew);
            IsPrimaryInstance = createdNew;
        }

        public void StartListening()
        {
            if (!IsPrimaryInstance || _listenTask != null) return;
            _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
        }

        public static bool TrySendToRunningInstance(HostLaunchArgs args, int timeoutMs = 1500)
        {
            try
            {
                using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    client.Connect(timeoutMs);
                    byte[] payload = Serialize(args ?? new HostLaunchArgs());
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

        private async Task ListenLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using (var server = new NamedPipeServerStream(
                        PipeName, PipeDirection.In, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
                    {
                        await WaitForConnectionAsync(server, token).ConfigureAwait(false);
                        if (token.IsCancellationRequested) break;

                        using (var ms = new MemoryStream())
                        {
                            await server.CopyToAsync(ms, 4096, token).ConfigureAwait(false);
                            HostLaunchArgs cmd = Deserialize(ms.ToArray());
                            if (cmd != null)
                                CommandReceived?.Invoke(cmd);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    try { await Task.Delay(120, token).ConfigureAwait(false); }
                    catch { break; }
                }
            }
        }

        private static Task WaitForConnectionAsync(NamedPipeServerStream server, CancellationToken token)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reg = token.Register(() =>
            {
                try { server.Dispose(); } catch { }
                tcs.TrySetCanceled(token);
            });

            server.BeginWaitForConnection(ar =>
            {
                try
                {
                    reg.Dispose();
                    if (!token.IsCancellationRequested)
                        server.EndWaitForConnection(ar);
                    tcs.TrySetResult(true);
                }
                catch (ObjectDisposedException)
                {
                    tcs.TrySetCanceled(token);
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }, null);

            return tcs.Task;
        }

        private static byte[] Serialize(HostLaunchArgs args)
        {
            using (var ms = new MemoryStream())
            {
                Serializer.WriteObject(ms, args);
                return ms.ToArray();
            }
        }

        private static HostLaunchArgs Deserialize(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                using (var ms = new MemoryStream(data))
                    return Serializer.ReadObject(ms) as HostLaunchArgs;
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            try { _cts.Cancel(); } catch { }
            try { _cts.Dispose(); } catch { }
            if (IsPrimaryInstance)
            {
                try { _mutex.ReleaseMutex(); } catch { }
            }
            try { _mutex.Dispose(); } catch { }
        }
    }
}
