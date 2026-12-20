using ClassroomAi.Core.Speech;
using NAudio.Wave;
using System;
using System.IO;
using System.Runtime.ExceptionServices;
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
                WaveOutEvent pendingOutput = null;
                WaveOutEvent failedOutput = null;
                WaveFileReader failedReader = null;
                MemoryStream failedStream = null;
                TaskCompletionSource<Exception> failedStopped = null;
                Exception initError = null;
                lock (_gate)
                {
                    ThrowIfDisposed();
                    if (_output == null)
                    {
                        var sourceStream = new MemoryStream(clip.CopyWaveData(), writable: false);
                        WaveFileReader reader = null;
                        WaveOutEvent newOutput = null;
                        var stoppedTcs = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
                        try
                        {
                            reader = new WaveFileReader(sourceStream);
                            newOutput = new WaveOutEvent();
                            newOutput.PlaybackStopped += Output_PlaybackStopped;
                            newOutput.Init(reader);
                            _sourceStream = sourceStream;
                            _reader = reader;
                            _output = newOutput;
                            _playbackStopped = stoppedTcs;
                            _started = false;
                            _stopRequested = false;
                            output = newOutput;
                            stopped = stoppedTcs.Task;
                            break;
                        }
                        catch (Exception ex)
                        {
                            initError = ex;
                            failedOutput = newOutput;
                            failedReader = reader;
                            failedStream = sourceStream;
                            failedStopped = stoppedTcs;
                        }
                    }
                    else
                    {
                        if (!_stopRequested || _playbackStopped == null)
                            throw new InvalidOperationException("Audio playback is already active.");

                        pendingStop = _playbackStopped.Task;
                        pendingOutput = _output;
                    }
                }

                if (initError != null)
                {
                    DisposeDetachedPlayback(failedOutput, failedReader, failedStream, failedStopped, null);
                    ExceptionDispatchInfo.Capture(initError).Throw();
                }

                using (var delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    Task finished = await Task.WhenAny(pendingStop, Task.Delay(1500, delayCts.Token)).ConfigureAwait(false);
                    delayCts.Cancel();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (finished != pendingStop)
                    {
                        // Defensive fallback if the audio driver never raised PlaybackStopped.
                        CleanupPlayback(pendingOutput, null);
                    }
                }
            }

            using (cancellationToken.Register(() => Stop()))
            {
                bool startPlayback;
                bool wasDisposed;
                Exception playError = null;
                WaveOutEvent failedOutput = null;
                WaveFileReader failedReader = null;
                MemoryStream failedStream = null;
                TaskCompletionSource<Exception> failedStopped = null;
                lock (_gate)
                {
                    wasDisposed = _disposed;
                    startPlayback = ReferenceEquals(_output, output) && !_stopRequested && !_disposed;
                    if (startPlayback)
                    {
                        _started = true;
                        try
                        {
                            output.Play();
                        }
                        catch (Exception ex)
                        {
                            playError = ex;
                            DetachPlaybackLocked(output, out failedOutput, out failedReader, out failedStream, out failedStopped);
                        }
                    }
                }

                if (playError != null)
                {
                    DisposeDetachedPlayback(failedOutput, failedReader, failedStream, failedStopped, null);
                    ExceptionDispatchInfo.Capture(playError).Throw();
                }

                if (!startPlayback)
                {
                    CleanupPlayback(output, null);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (wasDisposed)
                        throw new ObjectDisposedException(nameof(WindowsAudioPlaybackService));
                    return;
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
                if (!DetachPlaybackLocked(expectedOutput, out output, out reader, out sourceStream, out stopped))
                    return;
            }

            DisposeDetachedPlayback(output, reader, sourceStream, stopped, error);
        }

        private bool DetachPlaybackLocked(
            WaveOutEvent expectedOutput,
            out WaveOutEvent output,
            out WaveFileReader reader,
            out MemoryStream sourceStream,
            out TaskCompletionSource<Exception> stopped)
        {
            if (_output == null || (expectedOutput != null && !ReferenceEquals(_output, expectedOutput)))
            {
                output = null;
                reader = null;
                sourceStream = null;
                stopped = null;
                return false;
            }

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
            return true;
        }

        private void DisposeDetachedPlayback(
            WaveOutEvent output,
            WaveFileReader reader,
            MemoryStream sourceStream,
            TaskCompletionSource<Exception> stopped,
            Exception error)
        {
            if (output != null)
            {
                output.PlaybackStopped -= Output_PlaybackStopped;
                try { output.Dispose(); } catch { }
            }
            try { reader?.Dispose(); } catch { }
            try { sourceStream?.Dispose(); } catch { }
            stopped?.TrySetResult(error);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WindowsAudioPlaybackService));
        }
    }
}
