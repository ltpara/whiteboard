# ClassroomAi C# modules

`ClassroomAi.Core` is the shared contract and policy assembly. It targets .NET Standard 2.0 and has no WPF, Whiteboard.App, or ONNX dependency. The other projects implement replaceable adapters against these contracts. A host can use only the capabilities it needs.

| Project | Host-independent responsibility | Runtime boundary |
| --- | --- | --- |
| `ClassroomAi.Core` | Translation, audio, speech-recognition, tutor, grammar, forced-alignment and pronunciation-assessment contracts; direction detection, approved phrase lookup, audio-quality gating and model manifest validation | .NET Standard 2.0 |
| `ClassroomAi.Onnx` | Offline Chinese-English and English-Chinese Marian translation | ONNX Runtime and tokenizer native assets for Windows x64 |
| `ClassroomAi.Sherpa` | Local Vosk-compatible speech recognition, Sherpa-ONNX forced alignment and an optional Sherpa-ONNX TTS adapter | Sherpa-ONNX native assets for Windows x64 |
| `ClassroomAi.Llm` | Local English tutor and grammar suggestions using a caller-supplied GGUF model | LLamaSharp CPU backend for the selected host runtime and architecture |
| `ClassroomAi.Windows` | Windows microphone enumeration/capture and PCM playback | Windows and NAudio |
| `ClassroomAi.SystemSpeech` | Local English speech through installed Windows SAPI voices | Windows `System.Speech`; English voice availability depends on the machine |

The shared boundaries use ordinary .NET types, asynchronous operations, caller-supplied model paths and cancellation tokens. UI types and Whiteboard document state stay in the host. `ClassroomAi.ConsoleHost` shows a separate .NET 10 host referencing these projects. A .NET Framework 4.8 host must build x64 with `Prefer32Bit=false` and include the matching native runtime assets. Other operating systems require separately built native backends.

## Translation API

The public translation boundary is `ITranslationService.TranslateAsync(TranslationRequest, CancellationToken)`. Requests carry source text, an explicit or automatic direction and caller-owned session, turn and revision identifiers. Results echo those identifiers so a host can discard a late result after an edit or cancel.

`LanguageDirectionDetector` handles Latin and CJK text. Numeric and punctuation-only input can remain unchanged. Ambiguous mixtures return `Unknown` so the host can ask for a direction. `ClassroomPhraseCatalog` performs whole-input lookup after normalizing Unicode compatibility forms, whitespace, Latin casing and terminal punctuation. Only teacher-reviewed entries marked `approved` override model output.

## Speech and feedback boundaries

`AudioQualityCalibration` records a profile for a microphone identity and placement. `AudioQualityAnalyzer` can reject empty, short, clipped, noisy or uncalibrated recordings. Its SNR is a recording-quality estimate, not a pronunciation measurement. ClassroomAi does not infer overlapping speakers from one mono microphone.

`IForcedAlignmentService` reports word and phone timing against a supplied reference sentence. Forced alignment does not determine whether the learner pronounced a word correctly. `IPronunciationAssessmentService` is an extension point. The current `UnavailablePronunciationAssessmentService` returns an unavailable/rejected status with no feedback, so no pronunciation score is displayed until a separately validated engine is supplied.

Grammar feedback returns source ranges tied to the exact original text. `GrammarCorrectionValidator` removes ranges that do not match that text, and hosts must leave the learner's original transcript editable.

## Build and reuse

Build with `dotnet build Whiteboard.sln`. Pack the individual reusable projects with `dotnet pack <project-path>`. The README files in the ONNX, Sherpa, and LLM projects describe their model-directory layouts. The translation model resources and the optional speech/tutor/alignment model packs are separate from the module assemblies. Runtime inference does not download models.
