using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Resources;
using ClassroomAi.Core.Translation;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Wpf
{
    public enum TutorWorkPriority
    {
        Background = 0,
        Normal = 1,
        Interactive = 2
    }

    /// <summary>
    /// Priority-aware async mutual exclusion lock so interactive user requests (tutor replies,
    /// interactive translations) always jump ahead of queued background tasks (grammar review,
    /// reply hints, warmup) while keeping FIFO order within the same priority level.
    /// </summary>
    internal sealed class PriorityAsyncLock
    {
        private sealed class Waiter
        {
            public int Priority { get; }
            public TaskCompletionSource<bool> Tcs { get; }
            public CancellationTokenRegistration Registration { get; set; }
            public bool Dequeued { get; set; }

            public Waiter(int priority)
            {
                Priority = priority;
                Tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        private readonly object _gate = new object();
        private readonly List<Waiter> _waiters = new List<Waiter>();
        private bool _held;

        public bool IsHeld
        {
            get { lock (_gate) return _held; }
        }

        public bool TryEnterImmediate()
        {
            lock (_gate)
            {
                if (_held) return false;
                _held = true;
                return true;
            }
        }

        public Task EnterAsync(int priority, CancellationToken token)
        {
            if (token.IsCancellationRequested)
                return Task.FromCanceled(token);

            Waiter waiter;
            lock (_gate)
            {
                if (!_held)
                {
                    _held = true;
                    return Task.CompletedTask;
                }

                waiter = new Waiter(priority);
                // Insert after existing waiters of >= priority (strict priority order, FIFO within equal priority).
                int insertIndex = _waiters.Count;
                for (int i = 0; i < _waiters.Count; i++)
                {
                    if (_waiters[i].Priority < priority)
                    {
                        insertIndex = i;
                        break;
                    }
                }
                _waiters.Insert(insertIndex, waiter);
            }

            if (token.CanBeCanceled)
            {
                CancellationTokenRegistration reg = token.Register(() =>
                {
                    bool removed;
                    lock (_gate)
                    {
                        removed = _waiters.Remove(waiter);
                        if (removed)
                        {
                            waiter.Dequeued = true;
                            waiter.Registration = default;
                        }
                    }
                    if (removed)
                        waiter.Tcs.TrySetCanceled(token);
                });

                bool shouldDisposeReg;
                lock (_gate)
                {
                    if (waiter.Dequeued)
                    {
                        shouldDisposeReg = true;
                    }
                    else
                    {
                        waiter.Registration = reg;
                        shouldDisposeReg = false;
                    }
                }
                if (shouldDisposeReg)
                    reg.Dispose();
            }

            return waiter.Tcs.Task;
        }

        public void Release()
        {
            Waiter next = null;
            CancellationTokenRegistration regToDispose = default;
            List<CancellationTokenRegistration> staleRegs = null;
            lock (_gate)
            {
                if (!_held) return;
                while (_waiters.Count > 0)
                {
                    Waiter candidate = _waiters[0];
                    _waiters.RemoveAt(0);
                    candidate.Dequeued = true;
                    CancellationTokenRegistration candidateReg = candidate.Registration;
                    candidate.Registration = default;
                    if (!candidate.Tcs.Task.IsCompleted)
                    {
                        next = candidate;
                        regToDispose = candidateReg;
                        break;
                    }
                    if (staleRegs == null) staleRegs = new List<CancellationTokenRegistration>();
                    staleRegs.Add(candidateReg);
                }
                if (next == null)
                    _held = false;
            }

            if (staleRegs != null)
            {
                foreach (CancellationTokenRegistration stale in staleRegs)
                    stale.Dispose();
            }

            if (next != null)
            {
                regToDispose.Dispose();
                if (!next.Tcs.TrySetResult(true))
                {
                    // Raced with cancellation right after dequeue: pass the permit on to the next waiter.
                    Release();
                }
            }
        }
    }

    // LLamaSharp's native bindings require the modern .NET runtime. Keep two lightweight
    // dedicated channels (Gemma tutor worker + optional HY-MT1.5 translator worker), with priority
    // scheduling, graceful cancellation without killing the shared Gemma process, and idle RAM reclamation.
    public sealed class TutorProcessService : ILocalConversationService, IGrammarFeedbackService, ITranslationService, IReplyHintService
    {
        private readonly string _modelDirectory;
        private readonly Func<bool> _isDedicatedTranslatorEnabled;
        private readonly WorkerChannel _tutorChannel;
        private readonly WorkerChannel _translatorChannel;
        private readonly RuleBasedGrammarFeedbackService _fallback = new RuleBasedGrammarFeedbackService();
        private readonly object _translationQueueGate = new object();
        private Action<Guid, long, bool> _translationQueueListeners;
        private volatile bool _disposed;

        public static readonly TimeSpan DefaultIdleTimeoutWhenWindowsClosed = TimeSpan.FromMinutes(2);
        public static readonly TimeSpan DefaultIdleTimeoutWhenWindowOpen = TimeSpan.FromMinutes(15);

        public TutorProcessService(
            string modelDirectory,
            Func<bool> isDedicatedTranslatorEnabled = null,
            Func<bool> hasActiveUiConsumer = null)
        {
            _modelDirectory = modelDirectory;
            _isDedicatedTranslatorEnabled = isDedicatedTranslatorEnabled;
            _tutorChannel = new WorkerChannel(
                () => "--tutor " + QuoteWindowsArgument(_modelDirectory) + " --no-translator",
                "本地外教进程",
                cancelKillTimeoutMs: 30000,
                hasActiveUiConsumer: hasActiveUiConsumer,
                idleTimeoutClosed: DefaultIdleTimeoutWhenWindowsClosed,
                idleTimeoutOpen: DefaultIdleTimeoutWhenWindowOpen);
            _translatorChannel = new WorkerChannel(
                () => "--translator " + QuoteWindowsArgument(GetTranslatorDirectory()),
                "本地翻译进程",
                cancelKillTimeoutMs: 12000,
                hasActiveUiConsumer: hasActiveUiConsumer,
                idleTimeoutClosed: DefaultIdleTimeoutWhenWindowsClosed,
                idleTimeoutOpen: DefaultIdleTimeoutWhenWindowOpen);
        }

        private string GetTranslatorDirectory()
        {
            return ResolveTranslatorDirectory(_modelDirectory);
        }

        internal static string ResolveTranslatorDirectory(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory)) return string.Empty;
            try
            {
                string fullPath = Path.GetFullPath(modelDirectory);
                string root = Path.GetPathRoot(fullPath);
                string trimmedPath = fullPath;
                while (trimmedPath.Length > (root?.Length ?? 0) &&
                       (trimmedPath.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ||
                        trimmedPath.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal)))
                    trimmedPath = trimmedPath.Substring(0, trimmedPath.Length - 1);
                string parentDir = Path.GetDirectoryName(trimmedPath);
                return string.IsNullOrWhiteSpace(parentDir) ? string.Empty : Path.Combine(parentDir, "Translator");
            }
            catch
            {
                return string.Empty;
            }
        }

        public bool IsModelAvailable => HasTutorModelFile(_modelDirectory);

        internal static bool HasTutorModelFile(string directory) => !string.IsNullOrWhiteSpace(FindTutorModelFile(directory));

        internal static string FindTutorModelFile(string directory) => TutorModelLocator.FindModelFile(directory);

        internal static string QuoteWindowsArgument(string value)
        {
            value = value ?? string.Empty;
            var result = new StringBuilder(value.Length + 2).Append('"');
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

        public bool IsDedicatedTranslatorAvailable
        {
            get
            {
                string translatorDir = GetTranslatorDirectory();
                if (string.IsNullOrWhiteSpace(translatorDir) || !Directory.Exists(translatorDir))
                    return false;
                try
                {
                    foreach (string path in Directory.GetFiles(translatorDir, "*.gguf"))
                    {
                        if (new FileInfo(path).Length > 100L * 1024L * 1024L)
                            return true;
                    }
                    return false;
                }
                catch
                {
                    return false;
                }
            }
        }

        public bool IsTranslationAvailable => IsModelAvailable || IsDedicatedTranslatorAvailable;

        public bool ShouldUseDedicatedTranslator
        {
            get
            {
                if (!IsDedicatedTranslatorAvailable) return false;
                // If no general tutor model (Gemma/Qwen) is installed, still fall back to HY-MT so offline translation works.
                if (!IsModelAvailable) return true;
                return _isDedicatedTranslatorEnabled != null && _isDedicatedTranslatorEnabled();
            }
        }

        public Task ReleaseDedicatedTranslatorAsync()
        {
            return _translatorChannel.CloseWorkerAsync();
        }

        public Task ReleaseTutorWorkerAsync()
        {
            return _tutorChannel.CloseWorkerAsync();
        }

        /// <summary>
        /// Immediately closes any currently idle local worker process(es) without interrupting
        /// an in-flight request (e.g. when the user switches to Online API mode).
        /// </summary>
        public Task ReleaseIdleWorkersAsync()
        {
            return Task.WhenAll(
                _tutorChannel.CloseWorkerIfIdleImmediateAsync(),
                _translatorChannel.CloseWorkerIfIdleImmediateAsync());
        }

        /// <summary>
        /// Re-evaluates idle auto-reclaim timers whenever TutorWindow / TranslationWindow opens or closes,
        /// so the ~3.1 GB Gemma worker is automatically released after all windows close and stay idle.
        /// </summary>
        public void NotifyUiConsumersChanged()
        {
            if (_disposed) return;
            _tutorChannel.ScheduleIdleCheck(() => _disposed);
            _translatorChannel.ScheduleIdleCheck(() => _disposed);
        }

        public bool IsTutorWorkerRunning => _tutorChannel.IsWorkerRunning;

        /// <summary>True while a request (tutor reply, translation, grammar review...) holds the shared Gemma worker.</summary>
        public bool IsTutorWorkerBusy => _tutorChannel.IsBusy;

        /// <summary>Short display name of the local tutor model actually installed (e.g. 本地 Gemma4).</summary>
        public string TutorModelDisplayName
        {
            get
            {
                string file = FindTutorModelFile(_modelDirectory);
                if (string.IsNullOrWhiteSpace(file)) return "本地大模型";
                string lower = Path.GetFileName(file).ToLowerInvariant();
                if (lower.Contains("gemma-4") || lower.Contains("gemma4")) return "本地 Gemma4";
                if (lower.Contains("gemma")) return "本地 Gemma";
                if (lower.Contains("qwen3.5") || lower.Contains("qwen35")) return "本地 Qwen3.5";
                if (lower.Contains("qwen3")) return "本地 Qwen3";
                if (lower.Contains("qwen")) return "本地 Qwen";
                return "本地大模型";
            }
        }

        /// <summary>
        /// Subscribes to "translation request had to wait behind another task on the shared worker"
        /// notifications scoped by (SessionId, Revision) so the originating translation window updates
        /// immediately upon dequeue without cross-window interference or late status overwrites.
        /// </summary>
        public IDisposable SubscribeTranslationQueueState(Action<Guid, long, bool> listener)
        {
            if (listener == null) return null;
            lock (_translationQueueGate) _translationQueueListeners += listener;
            return new TranslationQueueSubscription(this, listener);
        }

        private void RemoveTranslationQueueListener(Action<Guid, long, bool> listener)
        {
            lock (_translationQueueGate) _translationQueueListeners -= listener;
        }

        private void NotifyTranslationQueueState(Guid sessionId, long revision, bool queued)
        {
            Action<Guid, long, bool> listeners;
            lock (_translationQueueGate) listeners = _translationQueueListeners;
            if (listeners == null) return;
            foreach (Delegate handler in listeners.GetInvocationList())
            {
                try { ((Action<Guid, long, bool>)handler)(sessionId, revision, queued); }
                catch { }
            }
        }

        private sealed class TranslationQueueSubscription : IDisposable
        {
            private TutorProcessService _owner;
            private readonly Action<Guid, long, bool> _listener;

            public TranslationQueueSubscription(TutorProcessService owner, Action<Guid, long, bool> listener)
            {
                _owner = owner;
                _listener = listener;
            }

            public void Dispose()
            {
                TutorProcessService owner = Interlocked.Exchange(ref _owner, null);
                owner?.RemoveTranslationQueueListener(_listener);
            }
        }

        /// <summary>
        /// Starts the local tutor worker process on a background thread so Gemma-4 weights and its
        /// reusable 8K conversation context pre-load while the user opens the tutor window.
        /// </summary>
        public void WarmUpTutorInBackground()
        {
            if (_disposed || !IsModelAvailable) return;
            _tutorChannel.StartWorkerInBackground(() => _disposed);
        }

        public string ActiveExecutionDevice { get; private set; }
        public bool IsUsingGpu { get; private set; }

        public async Task WarmUpTutorAsync(CancellationToken token)
        {
            if (_disposed || !IsModelAvailable) return;
            JsonElement response = await ExchangeTutorAsync(new { WarmUp = true }, null, token, TutorWorkPriority.Normal).ConfigureAwait(false);
            if (response.ValueKind == JsonValueKind.Object)
            {
                if (response.TryGetProperty("Device", out JsonElement dev) && dev.ValueKind == JsonValueKind.String)
                    ActiveExecutionDevice = dev.GetString();
                if (response.TryGetProperty("IsGpu", out JsonElement isGpu) &&
                    (isGpu.ValueKind == JsonValueKind.True || isGpu.ValueKind == JsonValueKind.False))
                    IsUsingGpu = isGpu.GetBoolean();
                if (!string.IsNullOrWhiteSpace(ActiveExecutionDevice))
                    ClassroomAiLog.Info("Local tutor worker ready on " + ActiveExecutionDevice + ".");
            }
        }

        public async Task<(string Kind, double Confidence)> ClassifySolidSketchAsync(
            string featurePrompt, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(featurePrompt) || !IsModelAvailable)
                return (string.Empty, 0.0);

            JsonElement response = await ExchangeTutorAsync(
                new { ClassifySolidSketchPrompt = featurePrompt },
                null,
                token,
                TutorWorkPriority.Interactive).ConfigureAwait(false);
            string kind = response.TryGetProperty("Kind", out JsonElement k) ? (k.GetString() ?? string.Empty) : string.Empty;
            double confidence = response.TryGetProperty("Confidence", out JsonElement c) && c.ValueKind == JsonValueKind.Number
                ? c.GetDouble()
                : 0.0;
            return (kind, confidence);
        }

        public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!IsTranslationAvailable)
                throw new TranslationResourceException("本地翻译模型未安装。");

            var clock = Stopwatch.StartNew();
            WorkerChannel channel = ShouldUseDedicatedTranslator ? _translatorChannel : _tutorChannel;
            bool queued = channel.IsBusy;
            int dequeuedNotified = 0;
            Action onDequeued = queued
                ? (Action)(() =>
                {
                    if (Interlocked.Exchange(ref dequeuedNotified, 1) == 0)
                        NotifyTranslationQueueState(request.SessionId, request.Revision, false);
                })
                : null;
            if (queued) NotifyTranslationQueueState(request.SessionId, request.Revision, true);
            JsonElement response;
            try
            {
                response = await ExchangeOnChannelAsync(
                    channel,
                    new { TranslateText = request.Text, Direction = (int)request.Direction },
                    null,
                    token,
                    TutorWorkPriority.Interactive,
                    onDequeued).ConfigureAwait(false);
            }
            finally
            {
                onDequeued?.Invoke();
            }
            string translated = response.GetProperty("TranslatedText").GetString();
            TranslationDirection direction = (TranslationDirection)response.GetProperty("Direction").GetInt32();
            TranslationStatus status = (TranslationStatus)response.GetProperty("Status").GetInt32();
            string provider = response.TryGetProperty("ProviderName", out JsonElement p) ? p.GetString() : "本地外教";
            return new TranslationResult(request, translated, direction, status, clock.Elapsed, provider);
        }

        public Task<TutorReply> ReplyAsync(TutorRequest request, CancellationToken token) =>
            ReplyAsync(request, null, token);

        public async Task<System.Collections.Generic.IReadOnlyList<string>> SuggestRepliesAsync(
            ReplyHintRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!IsModelAvailable) return Array.Empty<string>();

            JsonElement response = await ExchangeTutorAsync(
                new
                {
                    SuggestHintsTutorReply = request.TutorReply,
                    request.LastStudentText,
                    request.ClassroomTopic,
                    Difficulty = (int)request.Difficulty,
                    request.History
                },
                null,
                token,
                TutorWorkPriority.Background).ConfigureAwait(false);
            string[] hints = response.TryGetProperty("Hints", out JsonElement hintsProp)
                ? hintsProp.Deserialize<string[]>()
                : null;
            return hints ?? Array.Empty<string>();
        }

        public async Task<TutorReply> ReplyAsync(TutorRequest request, IProgress<string> progress, CancellationToken token)
        {
            var clock = Stopwatch.StartNew();
            JsonElement response = await ExchangeTutorAsync(request, progress, token, TutorWorkPriority.Interactive).ConfigureAwait(false);
            return new TutorReply(request, response.GetProperty("Text").GetString(), clock.Elapsed);
        }

        public async Task<GrammarFeedbackResult> ReviewAsync(GrammarFeedbackRequest request, CancellationToken token)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.OriginalText) ||
                GrammarCorrectionValidator.IsStandardSpokenFormula(request.OriginalText))
                return new GrammarFeedbackResult(request, Array.Empty<GrammarCorrection>(), request.OriginalText, TimeSpan.Zero);
            if (!IsModelAvailable)
                return await _fallback.ReviewAsync(request, token).ConfigureAwait(false);
            var clock = Stopwatch.StartNew();
            try
            {
                JsonElement response = await ExchangeTutorAsync(request, null, token, TutorWorkPriority.Normal).ConfigureAwait(false);
                var corrections = response.GetProperty("Corrections").Deserialize<GrammarCorrection[]>();
                return new GrammarFeedbackResult(request, corrections,
                    GrammarCorrectionValidator.Apply(request.OriginalText, corrections), clock.Elapsed);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                ClassroomAiLog.Error("Local tutor grammar review failed. Using the K12 rule engine.", error);
                return await _fallback.ReviewAsync(request, token).ConfigureAwait(false);
            }
        }

        private Task<JsonElement> ExchangeTutorAsync(
            object request, IProgress<string> progress, CancellationToken token, TutorWorkPriority priority) =>
            ExchangeOnChannelAsync(_tutorChannel, request, progress, token, priority);

        private Task<JsonElement> ExchangeOnChannelAsync(
            WorkerChannel channel, object request, IProgress<string> progress, CancellationToken token,
            TutorWorkPriority priority, Action onDequeued = null)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TutorProcessService));
            return channel.ExchangeAsync(request, progress, token, priority, () => _disposed, onDequeued);
        }

        public void Dispose() => _ = DisposeAsync();

        public async Task DisposeAsync()
        {
            _disposed = true;
            await Task.WhenAll(
                _tutorChannel.DisposeAsync(),
                _translatorChannel.DisposeAsync()).ConfigureAwait(false);
        }

        private sealed class WorkerRemoteErrorException : InvalidOperationException
        {
            public WorkerRemoteErrorException(string message) : base(message) { }
        }

        private static class WorkerJobObject
        {
            private const int JobObjectExtendedLimitInformation = 9;
            private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;

            private static readonly object Gate = new object();
            private static IntPtr _jobHandle;
            private static bool _initialized;

            public static void TryAssignProcess(Process process)
            {
                if (process == null) return;
                try
                {
                    IntPtr job = EnsureJobHandle();
                    if (job == IntPtr.Zero) return;
                    AssignProcessToJobObject(job, process.Handle);
                }
                catch
                {
                    // Gracefully ignore if job assignment is unsupported or restricted by a nested job.
                }
            }

            private static IntPtr EnsureJobHandle()
            {
                lock (Gate)
                {
                    if (_initialized) return _jobHandle;
                    _initialized = true;

                    IntPtr handle = CreateJobObject(IntPtr.Zero, null);
                    if (handle == IntPtr.Zero) return IntPtr.Zero;

                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
                    {
                        BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
                        {
                            LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                        }
                    };

                    int length = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                    IntPtr infoPtr = Marshal.AllocHGlobal(length);
                    try
                    {
                        Marshal.StructureToPtr(info, infoPtr, false);
                        if (!SetInformationJobObject(handle, JobObjectExtendedLimitInformation, infoPtr, (uint)length))
                        {
                            CloseHandle(handle);
                            return IntPtr.Zero;
                        }
                        _jobHandle = handle;
                        return _jobHandle;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(infoPtr);
                    }
                }
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
            {
                public long PerProcessUserTimeLimit;
                public long PerJobUserTimeLimit;
                public uint LimitFlags;
                public UIntPtr MinimumWorkingSetSize;
                public UIntPtr MaximumWorkingSetSize;
                public uint ActiveProcessLimit;
                public UIntPtr Affinity;
                public uint PriorityClass;
                public uint SchedulingClass;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct IO_COUNTERS
            {
                public ulong ReadOperationCount;
                public ulong WriteOperationCount;
                public ulong OtherOperationCount;
                public ulong ReadTransferCount;
                public ulong WriteTransferCount;
                public ulong OtherTransferCount;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            {
                public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
                public IO_COUNTERS IoInfo;
                public UIntPtr ProcessMemoryLimit;
                public UIntPtr JobMemoryLimit;
                public UIntPtr PeakProcessMemoryUsed;
                public UIntPtr PeakJobMemoryUsed;
            }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool SetInformationJobObject(
                IntPtr hJob,
                int infoType,
                IntPtr lpJobObjectInfo,
                uint cbJobObjectInfoLength);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool CloseHandle(IntPtr hObject);
        }

        private sealed class WorkerChannel
        {
            private readonly Func<string> _argumentsFactory;
            private readonly string _workerLabel;
            private readonly int _cancelKillTimeoutMs;
            private readonly Func<bool> _hasActiveUiConsumer;
            private readonly TimeSpan _idleTimeoutClosed;
            private readonly TimeSpan _idleTimeoutOpen;
            private readonly PriorityAsyncLock _queue = new PriorityAsyncLock();
            private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
            private readonly object _stateLock = new object();
            private Process _worker;
            private CancellationTokenSource _activeWorkCts;
            private CancellationTokenSource _activeBackgroundCts;
            private Timer _idleTimer;
            private DateTime _lastActivityUtc = DateTime.UtcNow;
            private int _preemptBackgroundRequests;

            public WorkerChannel(
                Func<string> argumentsFactory,
                string workerLabel,
                int cancelKillTimeoutMs,
                Func<bool> hasActiveUiConsumer,
                TimeSpan idleTimeoutClosed,
                TimeSpan idleTimeoutOpen)
            {
                _argumentsFactory = argumentsFactory;
                _workerLabel = workerLabel;
                _cancelKillTimeoutMs = cancelKillTimeoutMs;
                _hasActiveUiConsumer = hasActiveUiConsumer;
                _idleTimeoutClosed = idleTimeoutClosed;
                _idleTimeoutOpen = idleTimeoutOpen;
            }

            public bool IsWorkerRunning
            {
                get
                {
                    Process existing = _worker;
                    try { return existing != null && !existing.HasExited; }
                    catch { return false; }
                }
            }

            public bool IsBusy => _queue.IsHeld;

            public void StartWorkerInBackground(Func<bool> isParentDisposed)
            {
                if (isParentDisposed() || IsWorkerRunning) return;

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _queue.EnterAsync((int)TutorWorkPriority.Background, _disposeCts.Token).ConfigureAwait(false);
                        try
                        {
                            if (!isParentDisposed())
                            {
                                EnsureWorkerStarted();
                                TouchActivity(isParentDisposed);
                            }
                        }
                        finally
                        {
                            _queue.Release();
                        }
                    }
                    catch
                    {
                    }
                });
            }

            public void ScheduleIdleCheck(Func<bool> isParentDisposed)
            {
                lock (_stateLock)
                {
                    _idleTimer?.Dispose();
                    _idleTimer = null;
                    if (isParentDisposed() || !IsWorkerRunning)
                        return;

                    bool hasUi = false;
                    try { hasUi = _hasActiveUiConsumer != null && _hasActiveUiConsumer(); }
                    catch { hasUi = false; }

                    TimeSpan targetIdle = hasUi ? _idleTimeoutOpen : _idleTimeoutClosed;
                    if (targetIdle <= TimeSpan.Zero)
                        return;

                    TimeSpan elapsed = DateTime.UtcNow - _lastActivityUtc;
                    TimeSpan remaining = targetIdle - elapsed;
                    if (remaining < TimeSpan.FromMilliseconds(250))
                        remaining = TimeSpan.FromMilliseconds(250);

                    _idleTimer = new Timer(_ => _ = TryReclaimIdleWorkerAsync(isParentDisposed),
                        null, remaining, Timeout.InfiniteTimeSpan);
                }
            }

            private void TouchActivity(Func<bool> isParentDisposed)
            {
                lock (_stateLock)
                    _lastActivityUtc = DateTime.UtcNow;
                ScheduleIdleCheck(isParentDisposed);
            }

            private void CancelIdleTimer()
            {
                lock (_stateLock)
                {
                    _idleTimer?.Dispose();
                    _idleTimer = null;
                }
            }

            private async Task TryReclaimIdleWorkerAsync(Func<bool> isParentDisposed)
            {
                if (isParentDisposed() || !IsWorkerRunning)
                    return;

                bool hasUi = false;
                try { hasUi = _hasActiveUiConsumer != null && _hasActiveUiConsumer(); }
                catch { hasUi = false; }

                TimeSpan requiredIdle = hasUi ? _idleTimeoutOpen : _idleTimeoutClosed;
                DateTime lastUtc;
                lock (_stateLock) lastUtc = _lastActivityUtc;
                if (DateTime.UtcNow - lastUtc < requiredIdle - TimeSpan.FromMilliseconds(200))
                {
                    ScheduleIdleCheck(isParentDisposed);
                    return;
                }

                // Only reclaim when completely idle so an active user turn is never interrupted.
                if (!_queue.TryEnterImmediate())
                    return;
                try
                {
                    lock (_stateLock) lastUtc = _lastActivityUtc;
                    if (DateTime.UtcNow - lastUtc >= requiredIdle - TimeSpan.FromMilliseconds(200))
                    {
                        CancelIdleTimer();
                        await Task.Run(CloseWorker).ConfigureAwait(false);
                    }
                    else
                    {
                        ScheduleIdleCheck(isParentDisposed);
                    }
                }
                finally
                {
                    _queue.Release();
                }
            }

            public async Task CloseWorkerIfIdleImmediateAsync()
            {
                if (!IsWorkerRunning) return;
                if (!_queue.TryEnterImmediate()) return;
                try
                {
                    CancelIdleTimer();
                    await Task.Run(CloseWorker).ConfigureAwait(false);
                }
                finally
                {
                    _queue.Release();
                }
            }

            private void EnsureWorkerStarted()
            {
                if (_worker != null && !_worker.HasExited) return;
                _worker?.Dispose();
                string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TutorHost");
                _worker = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(directory, "ClassroomAi.ConsoleHost.exe"),
                    Arguments = _argumentsFactory(),
                    WorkingDirectory = directory,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8
                });
                WorkerJobObject.TryAssignProcess(_worker);
                _worker.BeginErrorReadLine();
            }

            public async Task<JsonElement> ExchangeAsync(
                object request,
                IProgress<string> progress,
                CancellationToken token,
                TutorWorkPriority priority,
                Func<bool> isParentDisposed,
                Action onDequeued = null)
            {
                int dequeuedNotified = 0;
                void NotifyDequeuedOnce()
                {
                    if (onDequeued != null && Interlocked.Exchange(ref dequeuedNotified, 1) == 0)
                    {
                        try { onDequeued(); } catch { }
                    }
                }

                // If an interactive request (reply or translation) arrives while a disposable background
                // task (e.g. ReplyHints) is running, gracefully cancel the background task so it yields
                // the shared Gemma worker within ~100–300 ms without ever killing the process.
                bool incrementedPreempt = false;
                if (priority == TutorWorkPriority.Interactive)
                {
                    Interlocked.Increment(ref _preemptBackgroundRequests);
                    incrementedPreempt = true;
                    CancelActiveBackgroundWork();
                }

                using (var enterCts = CancellationTokenSource.CreateLinkedTokenSource(token, _disposeCts.Token))
                {
                    try
                    {
                        await _queue.EnterAsync((int)priority, enterCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (isParentDisposed() && !token.IsCancellationRequested)
                    {
                        throw new ObjectDisposedException(nameof(TutorProcessService));
                    }
                    finally
                    {
                        if (incrementedPreempt)
                            Interlocked.Decrement(ref _preemptBackgroundRequests);
                        NotifyDequeuedOnce();
                    }
                }

                CancellationTokenSource linkedWorkCts = null;
                try
                {
                    if (isParentDisposed()) throw new ObjectDisposedException(nameof(TutorProcessService));
                    CancelIdleTimer();

                    linkedWorkCts = CancellationTokenSource.CreateLinkedTokenSource(token, _disposeCts.Token);
                    lock (_stateLock)
                    {
                        _activeWorkCts = linkedWorkCts;
                        if (priority == TutorWorkPriority.Background)
                            _activeBackgroundCts = linkedWorkCts;
                    }
                    if (priority == TutorWorkPriority.Background && Volatile.Read(ref _preemptBackgroundRequests) > 0)
                        linkedWorkCts.Cancel();
                    CancellationToken effectiveToken = linkedWorkCts.Token;
                    try
                    {
                        effectiveToken.ThrowIfCancellationRequested();
                    }
                    catch (OperationCanceledException) when (isParentDisposed() && !token.IsCancellationRequested)
                    {
                        throw new ObjectDisposedException(nameof(TutorProcessService));
                    }

                    try
                    {
                        return await Task.Run(() => Exchange(request, progress, effectiveToken), effectiveToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (isParentDisposed() && !token.IsCancellationRequested)
                    {
                        throw new ObjectDisposedException(nameof(TutorProcessService));
                    }
                }
                finally
                {
                    if (linkedWorkCts != null)
                    {
                        lock (_stateLock)
                        {
                            if (ReferenceEquals(_activeWorkCts, linkedWorkCts))
                                _activeWorkCts = null;
                            if (ReferenceEquals(_activeBackgroundCts, linkedWorkCts))
                                _activeBackgroundCts = null;
                        }
                        linkedWorkCts.Dispose();
                    }
                    TouchActivity(isParentDisposed);
                    _queue.Release();
                }
            }

            private void CancelActiveWork()
            {
                CancellationTokenSource workCts;
                lock (_stateLock) workCts = _activeWorkCts;
                try { workCts?.Cancel(); }
                catch (ObjectDisposedException) { }
            }

            private void CancelActiveBackgroundWork()
            {
                CancellationTokenSource bgCts;
                lock (_stateLock) bgCts = _activeBackgroundCts;
                try { bgCts?.Cancel(); }
                catch (ObjectDisposedException) { }
            }

            private JsonElement Exchange(object request, IProgress<string> progress, CancellationToken token)
            {
                EnsureWorkerStarted();
                Process worker = _worker;
                int exchangeCompleted = 0;
                Timer cancelKillTimer = null;
                var cancelTimerLock = new object();
                void CompleteExchangeAndStopCancelTimer()
                {
                    Timer timerToDispose;
                    lock (cancelTimerLock)
                    {
                        Interlocked.Exchange(ref exchangeCompleted, 1);
                        timerToDispose = cancelKillTimer;
                        cancelKillTimer = null;
                    }
                    timerToDispose?.Dispose();
                }
                try
                {
                    // System.Text.Json escapes non-ASCII input, including Chinese course titles.
                    worker.StandardInput.WriteLine(JsonSerializer.Serialize(request));
                    int acknowledged = 0;
                    void Acknowledge(string command)
                    {
                        if (Interlocked.Exchange(ref acknowledged, 1) == 0) SendControl(worker, command);
                    }
                    using (token.Register(() =>
                    {
                        Acknowledge("cancel");
                        lock (cancelTimerLock)
                        {
                            if (Volatile.Read(ref exchangeCompleted) == 0 && cancelKillTimer == null)
                            {
                                try
                                {
                                    cancelKillTimer = new Timer(_ =>
                                    {
                                        // Serialize the active check and kill with exchange completion.
                                        // Otherwise the callback can observe an active exchange, pause,
                                        // then kill the worker after the exchange has completed and the
                                        // next request has already started using the same process.
                                        lock (cancelTimerLock)
                                        {
                                            if (Volatile.Read(ref exchangeCompleted) == 0)
                                                ForceKillWorker(worker);
                                        }
                                    }, null, _cancelKillTimeoutMs, Timeout.Infinite);
                                }
                                catch { }
                            }
                        }
                    }))
                    {
                        string line;
                        while ((line = worker.StandardOutput.ReadLine()) != null)
                        {
                            using var json = JsonDocument.Parse(line);
                            JsonElement message = json.RootElement;
                            if (message.TryGetProperty("Chunk", out var chunk))
                            {
                                if (!token.IsCancellationRequested) progress?.Report(chunk.GetString());
                                continue;
                            }
                            Acknowledge("done");
                            if (message.TryGetProperty("Canceled", out var canceledProp) &&
                                canceledProp.ValueKind == JsonValueKind.True)
                                throw new OperationCanceledException(token);
                            token.ThrowIfCancellationRequested();
                            if (message.TryGetProperty("Error", out var error))
                                throw new WorkerRemoteErrorException(error.GetString());
                            return message.Clone();
                        }
                    }
                    token.ThrowIfCancellationRequested();
                    throw new IOException($"{_workerLabel}已退出，请检查 .NET 10 x64 运行时和模型文件。");
                }
                catch (WorkerRemoteErrorException)
                {
                    CompleteExchangeAndStopCancelTimer();
                    bool exited = false;
                    try { exited = worker.HasExited; } catch { exited = true; }
                    if (exited) CloseWorker();
                    throw;
                }
                catch (OperationCanceledException)
                {
                    CompleteExchangeAndStopCancelTimer();
                    bool exited = false;
                    try { exited = worker.HasExited; } catch { exited = true; }
                    if (exited) CloseWorker();
                    throw;
                }
                catch
                {
                    CompleteExchangeAndStopCancelTimer();
                    CloseWorker();
                    throw;
                }
                finally
                {
                    CompleteExchangeAndStopCancelTimer();
                }
            }

            private static void ForceKillWorker(Process worker)
            {
                if (worker == null) return;
                try
                {
                    if (!worker.HasExited)
                        worker.Kill();
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }

            private static void SendControl(Process worker, string command)
            {
                try { worker.StandardInput.WriteLine(command); }
                catch (IOException) { }
                catch (InvalidOperationException) { }
            }

            private void CloseWorker()
            {
                if (_worker == null) return;
                using (Process worker = _worker)
                {
                    _worker = null;
                    try { worker.StandardInput.Close(); }
                    catch (IOException) { }
                    catch (ObjectDisposedException) { }
                    catch (InvalidOperationException) { }

                    try
                    {
                        if (!worker.HasExited && !worker.WaitForExit(2000))
                            worker.Kill();
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }

            public Task CloseWorkerAsync() => CloseWorkerCoreAsync(isDisposing: false);

            public Task DisposeAsync() => CloseWorkerCoreAsync(isDisposing: true);

            private async Task CloseWorkerCoreAsync(bool isDisposing)
            {
                CancelIdleTimer();
                if (isDisposing)
                {
                    try { _disposeCts.Cancel(); }
                    catch (ObjectDisposedException) { }
                }
                Interlocked.Increment(ref _preemptBackgroundRequests);
                CancelActiveBackgroundWork();
                CancelActiveWork();
                bool acquired = false;
                try
                {
                    using (var waitCts = new CancellationTokenSource(1800))
                    {
                        try
                        {
                            await _queue.EnterAsync((int)TutorWorkPriority.Interactive, waitCts.Token).ConfigureAwait(false);
                            acquired = true;
                        }
                        catch (OperationCanceledException)
                        {
                            Process stuckWorker = _worker;
                            await Task.Run(() => ForceKillWorker(stuckWorker)).ConfigureAwait(false);
                        }
                    }
                }
                finally
                {
                    Interlocked.Decrement(ref _preemptBackgroundRequests);
                }

                if (acquired)
                {
                    try { await Task.Run(CloseWorker).ConfigureAwait(false); }
                    finally { _queue.Release(); }
                    return;
                }

                // After force-killing a stuck worker, briefly acquire the queue to close/dispose the handle cleanly.
                using (var postKillCts = new CancellationTokenSource(500))
                {
                    try
                    {
                        await _queue.EnterAsync((int)TutorWorkPriority.Interactive, postKillCts.Token).ConfigureAwait(false);
                        try { await Task.Run(CloseWorker).ConfigureAwait(false); }
                        finally { _queue.Release(); }
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }
            }
        }
    }
}
