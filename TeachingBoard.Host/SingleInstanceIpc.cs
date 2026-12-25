using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Principal;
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
        private static readonly string ScopedMutexName = BuildMutexName();
        private const string PipeNamePrefix = "TeachingBoard.Host.Ipc.v1";
        public static string PipeName { get; } = BuildPipeName();
        private const int MaximumPayloadBytes = 16 * 1024;
        private const int MaxConcurrentPipeClients = 4;
        private static readonly TimeSpan PayloadReadTimeout = TimeSpan.FromSeconds(2);

        private static readonly DataContractJsonSerializer Serializer =
            new DataContractJsonSerializer(typeof(HostLaunchArgs));

        private readonly Mutex _mutex;
        private readonly PipeSecurity _pipeSecurity;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly SemaphoreSlim _clientSlots = new SemaphoreSlim(MaxConcurrentPipeClients, MaxConcurrentPipeClients);
        private readonly object _clientTasksLock = new object();
        private readonly List<Task> _activeClientTasks = new List<Task>();
        private Task _listenTask;
        private int _disposed;

        public bool IsPrimaryInstance { get; }

        public event Action<HostLaunchArgs> CommandReceived;

        public SingleInstanceIpc()
        {
            _mutex = new Mutex(true, ScopedMutexName, out bool createdNew);
            IsPrimaryInstance = createdNew;
            if (createdNew)
                _pipeSecurity = CreatePipeSecurity();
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
                byte[] payload = Serialize(args ?? new HostLaunchArgs());
                if (payload.Length > MaximumPayloadBytes) return false;
                using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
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

        private async Task ListenLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                NamedPipeServerStream server = null;
                bool slotAcquired = false;
                try
                {
                    await _clientSlots.WaitAsync(token).ConfigureAwait(false);
                    slotAcquired = true;

                    server = CreateServer();
                    await WaitForConnectionAsync(server, token).ConfigureAwait(false);
                    if (token.IsCancellationRequested)
                    {
                        try { server.Dispose(); } catch { }
                        try { _clientSlots.Release(); } catch { }
                        break;
                    }

                    // Hand off the connected pipe to a background reader so the listener
                    // immediately creates the next pipe instance and a slow client cannot block --exit.
                    NamedPipeServerStream connectedServer = server;
                    server = null;
                    slotAcquired = false;
                    Task clientTask = Task.Run(() => HandleConnectedClientAsync(connectedServer, token));
                    TrackClientTask(clientTask);
                }
                catch (OperationCanceledException)
                {
                    if (server != null) try { server.Dispose(); } catch { }
                    if (slotAcquired) try { _clientSlots.Release(); } catch { }
                    break;
                }
                catch
                {
                    if (server != null) try { server.Dispose(); } catch { }
                    if (slotAcquired) try { _clientSlots.Release(); } catch { }
                    try { await Task.Delay(120, token).ConfigureAwait(false); }
                    catch { break; }
                }
            }
        }

        private void TrackClientTask(Task clientTask)
        {
            lock (_clientTasksLock)
            {
                _activeClientTasks.RemoveAll(t => t == null || t.IsCompleted);
                _activeClientTasks.Add(clientTask);
            }
        }

        private async Task HandleConnectedClientAsync(NamedPipeServerStream server, CancellationToken token)
        {
            try
            {
                using (server)
                using (var ms = new MemoryStream())
                using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    try
                    {
                        using (readCts.Token.Register(() =>
                        {
                            try { server.Dispose(); } catch { }
                        }))
                        {
                            readCts.CancelAfter(PayloadReadTimeout);
                            byte[] buffer = new byte[4096];
                            while (true)
                            {
                                int read = await server.ReadAsync(buffer, 0, buffer.Length, readCts.Token)
                                    .ConfigureAwait(false);
                                if (read == 0) break;
                                if (ms.Length + read > MaximumPayloadBytes)
                                    throw new InvalidDataException("IPC command payload is too large.");
                                ms.Write(buffer, 0, read);
                            }
                        }
                    }
                    catch (Exception) when (readCts.IsCancellationRequested && !token.IsCancellationRequested)
                    {
                        // Drop an incomplete client command; the listener already accepts later commands.
                        return;
                    }

                    if (token.IsCancellationRequested) return;
                    HostLaunchArgs cmd = Deserialize(ms.ToArray());
                    if (cmd != null)
                        CommandReceived?.Invoke(cmd);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
            finally
            {
                try { _clientSlots.Release(); } catch (ObjectDisposedException) { }
            }
        }

        private NamedPipeServerStream CreateServer()
        {
            PipeSecurity security = _pipeSecurity ?? CreatePipeSecurity();
            return new NamedPipeServerStream(
                PipeName, PipeDirection.In, MaxConcurrentPipeClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous,
                4096, 4096, security);
        }

        internal static string BuildPipeName()
        {
            int sessionId;
            using (Process currentProcess = Process.GetCurrentProcess())
                sessionId = currentProcess.SessionId;
            string userSid;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                userSid = identity?.User?.Value;
            return string.IsNullOrWhiteSpace(userSid)
                ? $"{PipeNamePrefix}.s{sessionId}"
                : $"{PipeNamePrefix}.s{sessionId}.{userSid}";
        }

        private static string BuildMutexName()
        {
            int sessionId;
            using (Process currentProcess = Process.GetCurrentProcess())
                sessionId = currentProcess.SessionId;
            string userSid;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                userSid = identity?.User?.Value;
            return string.IsNullOrWhiteSpace(userSid)
                ? MutexName
                : $"{MutexName}.s{sessionId}.{userSid}";
        }

        internal static PipeSecurity CreatePipeSecurity()
        {
            SecurityIdentifier currentUser;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                currentUser = identity?.User;
            if (currentUser == null)
                throw new InvalidOperationException("Unable to determine the current user for IPC pipe security.");

            var security = new PipeSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.SetOwner(currentUser);
            security.AddAccessRule(new PipeAccessRule(currentUser, PipeAccessRights.FullControl, AccessControlType.Allow));
            return security;
        }

        private static Task WaitForConnectionAsync(NamedPipeServerStream server, CancellationToken token)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationTokenRegistration reg = token.Register(() =>
            {
                try { server.Dispose(); } catch { }
                tcs.TrySetCanceled(token);
            });

            try
            {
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
            }
            catch (ObjectDisposedException)
            {
                reg.Dispose();
                tcs.TrySetCanceled(token);
            }
            catch (Exception ex)
            {
                reg.Dispose();
                tcs.TrySetException(ex);
            }

            return tcs.Task;
        }

        private static byte[] Serialize(HostLaunchArgs args)
        {
            using (var ms = new MemoryStream())
            {
                Serializer.WriteObject(ms, args);
                if (ms.Length > MaximumPayloadBytes)
                    throw new InvalidDataException("IPC command payload is too large.");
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
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            try { _cts.Cancel(); } catch { }
            var pendingTasks = new List<Task>();
            Task listenTask = _listenTask;
            if (listenTask != null) pendingTasks.Add(listenTask);
            lock (_clientTasksLock)
            {
                pendingTasks.AddRange(_activeClientTasks.Where(t => t != null && !t.IsCompleted));
                _activeClientTasks.Clear();
            }

            if (pendingTasks.Count > 0)
            {
                Task allPending = Task.WhenAll(pendingTasks);
                bool completed = false;
                try { completed = allPending.Wait(500); } catch { completed = true; }
                if (completed)
                {
                    try { _cts.Dispose(); } catch { }
                    try { _clientSlots.Dispose(); } catch { }
                }
                else
                {
                    allPending.ContinueWith(_ =>
                    {
                        try { _cts.Dispose(); } catch { }
                        try { _clientSlots.Dispose(); } catch { }
                    }, TaskScheduler.Default);
                }
            }
            else
            {
                try { _cts.Dispose(); } catch { }
                try { _clientSlots.Dispose(); } catch { }
            }
            if (IsPrimaryInstance)
            {
                try { _mutex.ReleaseMutex(); } catch { }
            }
            try { _mutex.Dispose(); } catch { }
        }
    }
}
