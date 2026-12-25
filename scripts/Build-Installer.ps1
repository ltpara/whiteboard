[CmdletBinding()]
param(
    [string]$CompilerPath = "",
    [string]$OutputDirectory = "",
    [string]$MsvcRuntimeDirectory = "",
    [switch]$NoRestore
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repositoryRoot "Whiteboard.App\Whiteboard.App.csproj"
$solutionPath = Join-Path $repositoryRoot "Whiteboard.sln"
$testProjectPath = Join-Path $repositoryRoot "Whiteboard.Core.Tests\Whiteboard.Core.Tests.csproj"
$setupScriptPath = Join-Path $repositoryRoot "installer\Whiteboard.iss"

if ([string]::IsNullOrWhiteSpace($CompilerPath)) {
    $compilerCommand = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($compilerCommand) { $CompilerPath = $compilerCommand.Source }
}
if ([string]::IsNullOrWhiteSpace($CompilerPath)) {
    foreach ($candidate in @(
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 7\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 7\ISCC.exe")
    )) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $CompilerPath = $candidate
            break
        }
    }
}
if ([string]::IsNullOrWhiteSpace($CompilerPath) -or
    -not (Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw "找不到 Inno Setup 7.1.1 编译器。请安装 Inno Setup 7.1.1，或使用 -CompilerPath 指定 ISCC.exe。"
}

$compilerVersionOutput = @(& $CompilerPath --version 2>&1)
if ($LASTEXITCODE -ne 0) {
    throw "无法读取 Inno Setup 编译器版本：$($compilerVersionOutput -join ' ')"
}
$compilerVersion = ($compilerVersionOutput -join " ").Trim()
if ($compilerVersion -notmatch '\b7\.1\.1\b') {
    throw "安装包脚本要求 Inno Setup 7.1.1，当前编译器版本为：$compilerVersion"
}
if (-not (Test-Path -LiteralPath $setupScriptPath -PathType Leaf)) {
    throw "找不到安装包脚本：$setupScriptPath"
}

$projectXml = [xml](Get-Content -LiteralPath $projectPath -Raw)
$versionNode = $projectXml.Project.PropertyGroup.Version | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($versionNode) -or $versionNode -notmatch '^\d+\.\d+\.\d+(?:\.\d+)?$') {
    throw "Whiteboard.App.csproj 中必须设置有效的三段或四段 Version。"
}
$appVersion = $versionNode.Trim()

$dotnetCommand = Get-Command dotnet.exe -ErrorAction SilentlyContinue
$dotnetPath = if ($dotnetCommand) { $dotnetCommand.Source } else { $null }
if ([string]::IsNullOrWhiteSpace($dotnetPath)) {
    $defaultDotnetPath = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
    if (Test-Path -LiteralPath $defaultDotnetPath -PathType Leaf) { $dotnetPath = $defaultDotnetPath }
}
if ([string]::IsNullOrWhiteSpace($dotnetPath)) {
    throw "找不到 .NET SDK。请安装 .NET SDK 后重试。"
}

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repositoryRoot "artifacts"
}
elseif (-not [System.IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory = Join-Path $repositoryRoot $OutputDirectory
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$translationModelDirectory = Join-Path $repositoryRoot ".build\Models\Translation"
& (Join-Path $PSScriptRoot "Get-AiTranslationModels.ps1") -OutputDirectory $translationModelDirectory -VerifyOnly

$buildArguments = @("build", $solutionPath, "--configuration", "Release")
if ($NoRestore) { $buildArguments += "--no-restore" }
& $dotnetPath @buildArguments
if ($LASTEXITCODE -ne 0) { throw "Release 构建失败，退出代码：$LASTEXITCODE" }

& $dotnetPath run --project $testProjectPath --configuration Release --no-build
if ($LASTEXITCODE -ne 0) { throw "核心验证失败，退出代码：$LASTEXITCODE" }

& $dotnetPath run --project (Join-Path $repositoryRoot "Whiteboard.App.Tests\Whiteboard.App.Tests.csproj") `
    --configuration Release --no-build
if ($LASTEXITCODE -ne 0) { throw "应用验证失败，退出代码：$LASTEXITCODE" }

$appOutput = Join-Path $repositoryRoot "Whiteboard.App\bin\Release\net48"
$runtimeScript = Join-Path $PSScriptRoot "Copy-MsvcAppLocalRuntime.ps1"
foreach ($nativeOutput in @($appOutput, (Join-Path $appOutput "TutorHost"),
    (Join-Path $appOutput "TeachingBoard"), (Join-Path $appOutput "TeachingBoard\TutorHost"))) {
    if ([string]::IsNullOrWhiteSpace($MsvcRuntimeDirectory)) {
        & $runtimeScript -AppOutputDirectory $nativeOutput
    }
    else {
        & $runtimeScript -AppOutputDirectory $nativeOutput -RuntimeDirectory $MsvcRuntimeDirectory
    }
}

$translationSmokeTest = Join-Path $repositoryRoot "Whiteboard.App.Tests\bin\Release\net48\Whiteboard.App.Tests.exe"
& $translationSmokeTest --translation-model-smoke $translationModelDirectory
if ($LASTEXITCODE -ne 0) { throw "The .NET Framework x64 translation model smoke test failed." }

& $translationSmokeTest --teaching-board-host-only (Join-Path $appOutput "TeachingBoard\TeachingBoard.Host.exe")
if ($LASTEXITCODE -ne 0) { throw "Teaching board host verification failed." }
foreach ($requiredFile in @(
    "TeachingBoard\TeachingBoard.Host.exe", "TeachingBoard\TutorHost\coreclr.dll", "TutorHost\coreclr.dll",
    "Whiteboard.App.exe", "Whiteboard.App.exe.config", "Whiteboard.Core.dll",
    "ClassroomAi.Core.dll", "ClassroomAi.Onnx.dll", "ClassroomAi.Sherpa.dll",
    "ClassroomAi.Llm.dll", "ClassroomAi.Windows.dll", "ClassroomAi.SystemSpeech.dll",
    "onnxruntime.dll", "onnxruntime_providers_shared.dll", "hf_tokenizers.dll",
    "sherpa-onnx-c-api.dll", "runtimes\win-x64\native\avx2\llama.dll",
    "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "VC-REDIST-NOTICE.md",
    "Models\Translation\manifest.json",
    "Models\Translation\en-zh\onnx\encoder_model_quantized.onnx",
    "Models\Translation\zh-en\onnx\encoder_model_quantized.onnx")) {
    if (-not (Test-Path -LiteralPath (Join-Path $appOutput $requiredFile) -PathType Leaf)) {
        throw "Release 输出缺少必要文件：$requiredFile"
    }
}

$compileArguments = @(
    "--quiet-progress",
    "--define=AppSourceDir=$appOutput",
    "--define=AppVersion=$appVersion",
    "--define=RepositoryRoot=$repositoryRoot",
    "--output-dir=$OutputDirectory",
    $setupScriptPath
)
& $CompilerPath @compileArguments
if ($LASTEXITCODE -ne 0) { throw "Windows 安装包编译失败，退出代码：$LASTEXITCODE" }

$installerPath = Join-Path $OutputDirectory ("Whiteboard-Setup-win-x64-{0}.exe" -f $appVersion)
if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) {
    throw "安装包编译器未生成预期文件：$installerPath"
}

$installerStream = [System.IO.File]::OpenRead($installerPath)
try {
    $reader = [System.IO.BinaryReader]::new($installerStream)
    if ($reader.ReadUInt16() -ne 0x5a4d) { throw "安装包缺少有效的 Windows 可执行文件头。" }
}
finally {
    $installerStream.Dispose()
}

Write-Output "Windows x64 安装包已生成：$installerPath"
