using ClassroomAi.Core.Speech;
using NAudio.Wave;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.Windows
{
    public sealed class WindowsAudioPlaybackService : IAudioPlaybackService
    {
        private readonly object _gate = new object();
        private WaveOutEvent _output;
        private WaveFileReader _reader;
        private MemoryStream _sourceStream;
        private TaskCompletionSource<Exception> _playbackStopped;
        private bool _disposed;
        private bool _started;
        private bool _stopRequested;

        public bool IsPlaying
        {
            get { lock (_gate) return _output != null && _started && !_stopRequested; }
        }

        public TimeSpan PlaybackPosition
        {
            get { lock (_gate) return _reader?.CurrentTime ?? TimeSpan.Zero; }
        }

        public TimeSpan PlaybackDuration
        {
            get { lock (_gate) return _reader?.TotalTime ?? TimeSpan.Zero; }
        }

        public async Task PlayAsync(AudioClip clip, CancellationToken cancellationToken)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            cancellationToken.ThrowIfCancellationRequested();
            WaveOutEvent output;
            Task<Exception> stopped;

            // If Stop() was just called on a previous clip, wait briefly for NAudio's asynchronous
            // PlaybackStopped callback to finish CleanupPlayback() instead of throwing a race error.
            while (true)
            {
                Task<Exception> pendingStop = null;
                lock (_gate)
                {
                    ThrowIfDisposed();
                    if (_output == null)
                    {
                        _sourceStream = new MemoryStream(clip.CopyWaveData(), writable: false);
                        _reader = new WaveFileReader(_sourceStream);
                        _output = new WaveOutEvent();
                        _playbackStopped = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
                        _output.PlaybackStopped += Output_PlaybackStopped;
                        try
                        {
                            _output.Init(_reader);
                        }
                        catch
                        {
                            CleanupPlayback(_output, null);
                            throw;
                        }
                        _started = false;
                        _stopRequested = false;
                        output = _output;
                        stopped = _playbackStopped.Task;
                        break;
                    }

                    if (!_stopRequested || _playbackStopped == null)
                        throw new InvalidOperationException("Audio playback is already active.");

                    pendingStop = _playbackStopped.Task;
                }

                using (var delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    Task finished = await Task.WhenAny(pendingStop, Task.Delay(1500, delayCts.Token)).ConfigureAwait(false);
                    delayCts.Cancel();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (finished != pendingStop)
                    {
                        // Defensive fallback if the audio driver never raised PlaybackStopped.
                        CleanupPlayback(null, null);
                    }
                }
            }

            using (cancellationToken.Register(() => Stop()))
            {
                bool startPlayback;
                lock (_gate)
                {
                    startPlayback = ReferenceEquals(_output, output) && !_stopRequested && !_disposed;
                    if (startPlayback)
                    {
                        _started = true;
                        try
                        {
                            output.Play();
                        }
                        catch
                        {
                            _started = false;
                            _stopRequested = true;
                            CleanupPlayback(output, null);
                            throw;
                        }
                    }
                }

                if (!startPlayback)
                {
                    CleanupPlayback(output, null);
                    cancellationToken.ThrowIfCancellationRequested();
                    throw new ObjectDisposedException(nameof(WindowsAudioPlaybackService));
                }

                Exception playbackError = await stopped.ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                    cancellationToken.ThrowIfCancellationRequested();
                if (playbackError != null)
                    throw new InvalidOperationException("Audio playback failed.", playbackError);
            }
        }

        public void Stop()
        {
            WaveOutEvent output;
            lock (_gate)
            {
                _stopRequested = true;
                output = _started ? _output : null;
            }
            if (output == null) return;
            try { output.Stop(); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        public void Dispose()
        {
            WaveOutEvent output;
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                output = _output;
            }

            if (output != null)
                Stop();
        }

        private void Output_PlaybackStopped(object sender, StoppedEventArgs e)
        {
            WaveOutEvent output = sender as WaveOutEvent;
            CleanupPlayback(output, e.Exception);
        }

        private void CleanupPlayback(WaveOutEvent expectedOutput, Exception error)
        {
            WaveOutEvent output;
            WaveFileReader reader;
            MemoryStream sourceStream;
            TaskCompletionSource<Exception> stopped;
            lock (_gate)
            {
                if (_output == null || (expectedOutput != null && !ReferenceEquals(_output, expectedOutput))) return;
                output = _output;
                reader = _reader;
                sourceStream = _sourceStream;
                stopped = _playbackStopped;
                _output = null;
                _reader = null;
                _sourceStream = null;
                _playbackStopped = null;
                _started = false;
                _stopRequested = false;
            }

            output.PlaybackStopped -= Output_PlaybackStopped;
            output.Dispose();
            reader?.Dispose();
            sourceStream?.Dispose();
            stopped?.TrySetResult(error);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WindowsAudioPlaybackService));
        }
    }
}
