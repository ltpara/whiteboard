# ClassroomAi.Sherpa

This project provides local speech adapters behind `ClassroomAi.Core` contracts. It targets .NET Standard 2.0 and depends on Sherpa-ONNX 2.0.4. Windows hosts need the matching x64 native runtime assets. The services do not download models.

## Speech recognition

`VoskSpeechRecognitionService` lazily loads the Chinese and English Vosk/Kaldi model directories passed through `VoskSpeechRecognitionOptions`. Each model directory must contain a `manifest.json` with SHA-256 and byte length for every model file. Model packages can be placed at `Models/ClassroomAi/ASR/zh` and `Models/ClassroomAi/ASR/en`. The service serializes inference and preserves caller session, turn and revision identifiers. Automatic language selection runs both candidate recognizers and selects the result matching the observed script.

## Forced alignment

`SherpaForcedAlignmentService` uses the English MFA v3.1.0 acoustic model distributed by the Sherpa-ONNX forced-alignment release. Its model directory contains `final.alimdl`, `tree`, `lda.mat`, `phones.txt`, `meta.json`, `lexicon.txt` and a `manifest.json` that verifies the payload. Place it at `Models/ClassroomAi/Alignment`.

The service returns word and phone time intervals for supplied reference text. The result is alignment only. It does not measure pronunciation accuracy, and word timing must not be presented as a pronunciation score. Unsupported words, incompatible audio or missing resources return a status without an accuracy value.

## Optional speech synthesis

`OfflineSpeechSynthesisService` supports a Sherpa-ONNX VITS model when a compatible model package and manifest are present. The Whiteboard host currently prefers an installed offline model when configured and otherwise uses the `ClassroomAi.SystemSpeech` adapter. If neither has an English voice, captions remain available.

## License notices

The adapter uses Sherpa-ONNX under Apache-2.0. Speech-model licenses are separate from the runtime license and must be shipped with each model package. See the model-package notice and `docs/素材来源.md` for pinned source versions and attribution.
