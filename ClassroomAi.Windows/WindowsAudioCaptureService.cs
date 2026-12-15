using ClassroomAi.Core.Speech;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Windows
{
    public sealed class WindowsAudioCaptureService : IAudioCaptureService
    {
        private readonly WindowsAudioOptions _options;
        private readonly object _gate = new object();
        private WaveInEvent _waveIn;
        private MemoryStream _pcmData;
        private TaskCompletionSource<Exception> _recordingStopped;
        private Task<AudioClip> _stopTask;
        private Timer _maximumDurationTimer;
        private bool _recording;
        private bool _discardRecording;
        private bool _disposed;

        public event EventHandler<AudioLevelChangedEventArgs> LevelChanged;

        public bool IsRecording
        {
            get { lock (_gate) return _recording && _stopTask == null; }
        }

        public string DeviceName { get; }

        public static IReadOnlyList<AudioInputDevice> GetInputDevices()
        {
            var devices = new List<AudioInputDevice>();
            for (int index = 0; index < WaveInEvent.DeviceCount; index++)
            {
                WaveInCapabilities capabilities = WaveInEvent.GetCapabilities(index);
                string stableId = capabilities.ProductGuid == Guid.Empty
                    ? capabilities.NameGuid.ToString("N")
                    : capabilities.ProductGuid.ToString("N") + ":" + capabilities.NameGuid.ToString("N");
                devices.Add(new AudioInputDevice(index, capabilities.ProductName,
                    stableId == ":" || stableId.Length == 0 ? Guid.Empty : CreateGuidFromName(stableId)));
            }
            return devices.AsReadOnly();
        }

        public WindowsAudioCaptureService(WindowsAudioOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            if (_options.DeviceNumber >= WaveInEvent.DeviceCount)
                throw new ArgumentOutOfRangeException(nameof(options), "The selected microphone device is unavailable.");
            DeviceName = WaveInEvent.GetCapabilities(_options.DeviceNumber).ProductName;
        }

        public void StartRecording()
        {
            WaveInEvent waveIn;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (_recording || _stopTask != null)
                    throw new InvalidOperationException("A recording is already active or still stopping.");

                _pcmData?.Dispose();
                _pcmData = new MemoryStream();
                _recordingStopped = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
                _stopTask = null;
                _recording = true;
                _discardRecording = false;
                waveIn = new WaveInEvent
                {
                    DeviceNumber = _options.DeviceNumber,
                    WaveFormat = new WaveFormat(_options.SampleRate, _options.BitsPerSample, _options.Channels),
                    BufferMilliseconds = 50,
                    NumberOfBuffers = 3
                };
                waveIn.DataAvailable += WaveIn_DataAvailable;
                waveIn.RecordingStopped += WaveIn_RecordingStopped;
                _waveIn = waveIn;
                _maximumDurationTimer?.Dispose();
                _maximumDurationTimer = new Timer(MaximumDurationReached, null,
                    TimeSpan.FromSeconds(_options.MaximumDurationSeconds), Timeout.InfiniteTimeSpan);
            }

            try
            {
                waveIn.StartRecording();
            }
            catch
            {
                lock (_gate)
                {
                    _recording = false;
                    _waveIn = null;
                    _recordingStopped = null;
                    _maximumDurationTimer?.Dispose();
                    _maximumDurationTimer = null;
                    _pcmData?.Dispose();
                    _pcmData = null;
                }
                waveIn.Dispose();
                throw;
            }
        }

        public Task<AudioClip> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] data;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (!_recording || _stopTask != null || _pcmData == null)
                    throw new InvalidOperationException("No microphone recording is active.");
                data = _pcmData.ToArray();
            }

            return Task.FromResult(WaveFileBuilder.CreatePcm16MonoClip(data, _options.SampleRate));
        }

        public Task<AudioClip> StopRecordingAsync(CancellationToken cancellationToken)
        {
            Task<AudioClip> stopTask;
            WaveInEvent waveToStop = null;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (_recordingStopped == null && _stopTask == null)
                    throw new InvalidOperationException("No microphone recording is active.");

                if (_stopTask == null)
                {
                    waveToStop = _waveIn;
                    _stopTask = Task.Run(() => StopCoreAsync(_recordingStopped.Task));
                }
                stopTask = _stopTask;
            }

            if (waveToStop != null)
            {
                try
                {
                    waveToStop.StopRecording();
                }
                catch (InvalidOperationException)
                {
                }
            }

            return AwaitWithCancellationAsync(stopTask, cancellationToken);
        }

        public void CancelRecording()
        {
            bool shouldStop = false;
            lock (_gate)
            {
                if (_disposed || (_recordingStopped == null && _stopTask == null)) return;
                _discardRecording = true;
                shouldStop = _stopTask == null;
            }

            if (!shouldStop) return;
            try { ObserveStopTask(StopRecordingAsync(CancellationToken.None)); }
            catch (InvalidOperationException)
            {
            }
        }

        public void Dispose()
        {
            WaveInEvent waveToStop = null;
            WaveInEvent waveToDispose = null;
            Timer timerToDispose = null;
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                timerToDispose = _maximumDurationTimer;
                _maximumDurationTimer = null;
                if (_recordingStopped != null && _stopTask == null)
                {
                    _discardRecording = true;
                    waveToStop = _waveIn;
                    _stopTask = Task.Run(() => StopCoreAsync(_recordingStopped.Task));
                    _ = _stopTask.ContinueWith(task => _ = task.Exception,
                        TaskContinuationOptions.OnlyOnFaulted);
                }
                else if (!_recording && _stopTask == null)
                {
                    _pcmData?.Dispose();
                    _pcmData = null;
                    waveToDispose = _waveIn;
                    _waveIn = null;
                }
            }

            timerToDispose?.Dispose();
            waveToDispose?.Dispose();
            if (waveToStop != null)
            {
                try { waveToStop.StopRecording(); }
                catch { }
            }
        }

        private void WaveIn_DataAvailable(object sender, WaveInEventArgs e)
        {
            double rms;
            double peak;
            lock (_gate)
            {
                if (!_recording || _stopTask != null || _pcmData == null) return;
                int bytesAvailable = Math.Min(e.BytesRecorded, e.Buffer.Length);
                _pcmData.Write(e.Buffer, 0, bytesAvailable);
                WaveFileBuilder.CalculatePcm16Level(e.Buffer, bytesAvailable, out rms, out peak);
            }

            EventHandler<AudioLevelChangedEventArgs> handler = LevelChanged;
            if (handler != null)
            {
                try { handler(this, new AudioLevelChangedEventArgs(rms, peak, DateTimeOffset.UtcNow)); }
                catch { }
            }
        }

        private void WaveIn_RecordingStopped(object sender, StoppedEventArgs e)
        {
            lock (_gate)
            {
                _recording = false;
                _recordingStopped?.TrySetResult(e.Exception);
            }
        }

        private async Task<AudioClip> StopCoreAsync(Task<Exception> stopped)
        {
            Exception error = await stopped.ConfigureAwait(false);
            byte[] recordedData;
            bool discard;
            WaveInEvent waveIn;
            Timer timer;
            lock (_gate)
            {
                discard = _discardRecording || _disposed;
                recordedData = discard || _pcmData == null ? Array.Empty<byte>() : _pcmData.ToArray();
                _pcmData?.Dispose();
                _pcmData = null;
                waveIn = _waveIn;
                _waveIn = null;
                timer = _maximumDurationTimer;
                _maximumDurationTimer = null;
                _recordingStopped = null;
                _recording = false;
                _stopTask = null;
            }
            timer?.Dispose();
            waveIn?.Dispose();
            if (error != null) throw new InvalidOperationException("Microphone recording stopped unexpectedly.", error);
            return WaveFileBuilder.CreatePcm16MonoClip(recordedData, _options.SampleRate);
        }

        private void MaximumDurationReached(object state)
        {
            try
            {
                ObserveStopTask(StopRecordingAsync(CancellationToken.None));
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static void ObserveStopTask(Task<AudioClip> task)
        {
            _ = task.ContinueWith(completed => _ = completed.Exception,
                TaskContinuationOptions.OnlyOnFaulted);
        }

        private static async Task<AudioClip> AwaitWithCancellationAsync(
            Task<AudioClip> task, CancellationToken cancellationToken)
        {
            if (!cancellationToken.CanBeCanceled) return await task.ConfigureAwait(false);
            Task canceled = Task.Delay(Timeout.Infinite, cancellationToken);
            Task completed = await Task.WhenAny(task, canceled).ConfigureAwait(false);
            if (completed != task) cancellationToken.ThrowIfCancellationRequested();
            return await task.ConfigureAwait(false);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WindowsAudioCaptureService));
        }

        private static Guid CreateGuidFromName(string value)
        {
            byte[] hash;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(value ?? string.Empty));
            var guid = new byte[16];
            Array.Copy(hash, guid, guid.Length);
            return new Guid(guid);
        }
    }
}
