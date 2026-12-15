# ClassroomAi.Windows

Windows-specific implementations of ClassroomAi.Core audio contracts. WindowsAudioCaptureService captures mono PCM16 at 16 kHz and can expose live input level for a host meter. WindowsAudioPlaybackService plays PCM clips locally and supports stop and cancellation.

The host chooses and displays a microphone. Capture does not upload audio, infer speakers, or calculate pronunciation scores. Store audio only for the active turn and release it after processing or cancellation.
