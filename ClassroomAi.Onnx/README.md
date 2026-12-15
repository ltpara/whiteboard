# ClassroomAi.Onnx

The Windows x64 CPU implementation of ClassroomAi.Core.ITranslationService. It loads the pinned Marian ONNX models from a caller-supplied directory, loads each direction on first use, serializes inference, and retains the sessions until DisposeAsync.

## Prepare the model resource package

From the repository root, run the following command.

    ./scripts/Get-AiTranslationModels.ps1

The default output is .build/Models/Translation. The script verifies each model file's byte count and SHA-256 before atomically replacing an existing package. Runtime translation reads only that directory and performs no network requests.

Use the model directory explicitly when creating the service.

    var options = new MarianTranslationOptions(modelDirectory);
    ITranslationService translator = new MarianTranslationService(options);
    TranslationResult result = await translator.TranslateAsync(
        new TranslationRequest("请两人一组，轮流提问。", TranslationDirection.Auto),
        cancellationToken);
    await translator.DisposeAsync();

Whiteboard.App uses the same API and reads Models/Translation beside its executable. A different host can reference the two module projects or their NuGet packages and point the options at the same standalone model package. Model weights are not embedded in either assembly.

## Runtime and model package

- The Core and ONNX projects target .NET Standard 2.0. The ONNX implementation's native runtime is Windows x64 CPU.
- A .NET Framework 4.8 host must set PlatformTarget to x64 and Prefer32Bit to false. The package build target copies its ONNX Runtime and tokenizer native DLLs to the host output directory.
- A modern .NET host should target win-x64 so the native runtime assets are selected.
- The model package version, source commits, file sizes, and SHA-256 values are in Resources/manifest.json. The bundle also includes model notices, Apache-2.0 and CC BY 4.0 license texts, and the editable phrase catalog.
- The phrase catalog starts empty. Add only teacher-reviewed translations with approval set to approved.

Build the reusable module packages with dotnet pack ClassroomAi.Onnx/ClassroomAi.Onnx.csproj. Build a separate model-resource archive with scripts/Build-AiTranslationModelPackage.ps1 after downloading the models.
