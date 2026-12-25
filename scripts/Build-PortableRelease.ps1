[CmdletBinding()]
param(
    [string]$OutputDirectory = "",
    [string]$MsvcRuntimeDirectory = "",
    [switch]$NoRestore
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path $repositoryRoot "Whiteboard.sln"
$quickStartPath = Join-Path $repositoryRoot "docs\快速开始.md"

$dotnetCommand = Get-Command dotnet.exe -ErrorAction SilentlyContinue
$dotnetPath = if ($dotnetCommand) { $dotnetCommand.Source } else { $null }
if ([string]::IsNullOrWhiteSpace($dotnetPath)) {
    $defaultDotnetPath = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
    if (Test-Path -LiteralPath $defaultDotnetPath -PathType Leaf) {
        $dotnetPath = $defaultDotnetPath
    }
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

$configuration = "Release"
$buildArguments = @("build", $solutionPath, "--configuration", $configuration)
if ($NoRestore) { $buildArguments += "--no-restore" }
& $dotnetPath @buildArguments
if ($LASTEXITCODE -ne 0) {
    throw "Release 构建失败，退出代码：$LASTEXITCODE"
}

& $dotnetPath run --project (Join-Path $repositoryRoot "Whiteboard.Core.Tests\Whiteboard.Core.Tests.csproj") `
    --configuration $configuration --no-build
if ($LASTEXITCODE -ne 0) {
    throw "核心验证失败，退出代码：$LASTEXITCODE"
}

& $dotnetPath run --project (Join-Path $repositoryRoot "Whiteboard.App.Tests\Whiteboard.App.Tests.csproj") `
    --configuration $configuration --no-build
if ($LASTEXITCODE -ne 0) {
    throw "应用验证失败，退出代码：$LASTEXITCODE"
}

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
$applicationPath = Join-Path $appOutput "Whiteboard.App.exe"
$corePath = Join-Path $appOutput "Whiteboard.Core.dll"
if (-not (Test-Path -LiteralPath $applicationPath -PathType Leaf) -or
    -not (Test-Path -LiteralPath $corePath -PathType Leaf)) {
    throw "Release 输出缺少应用程序或核心组件。"
}
$frameworkSmokeTest = Join-Path $repositoryRoot "Whiteboard.App.Tests\bin\Release\net48\Whiteboard.App.Tests.exe"
& $frameworkSmokeTest --teaching-board-host-only (Join-Path $appOutput "TeachingBoard\TeachingBoard.Host.exe")
if ($LASTEXITCODE -ne 0) { throw "Teaching board host verification failed." }
& $frameworkSmokeTest --translation-model-smoke $translationModelDirectory
if ($LASTEXITCODE -ne 0) { throw "The .NET Framework x64 translation model smoke test failed." }
$requiredAiFiles = @(
    "TeachingBoard\TeachingBoard.Host.exe", "TeachingBoard\TutorHost\coreclr.dll", "TutorHost\coreclr.dll",
    "ClassroomAi.Core.dll", "ClassroomAi.Onnx.dll", "ClassroomAi.Sherpa.dll",
    "ClassroomAi.Llm.dll", "ClassroomAi.Windows.dll", "ClassroomAi.SystemSpeech.dll",
    "onnxruntime.dll", "onnxruntime_providers_shared.dll", "hf_tokenizers.dll",
    "sherpa-onnx-c-api.dll", "runtimes\win-x64\native\avx2\llama.dll",
    "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "VC-REDIST-NOTICE.md",
    "Models\Translation\manifest.json",
    "Models\Translation\en-zh\onnx\encoder_model_quantized.onnx",
    "Models\Translation\zh-en\onnx\encoder_model_quantized.onnx"
)
foreach ($relativePath in $requiredAiFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $appOutput $relativePath) -PathType Leaf)) {
        throw "Release 输出缺少 AI 教室组件：$relativePath"
    }
}
$executableStream = [System.IO.File]::OpenRead($applicationPath)
try {
    $executableReader = [System.IO.BinaryReader]::new($executableStream)
    if ($executableReader.ReadUInt16() -ne 0x5a4d) { throw "Release 应用程序缺少有效的 Windows 可执行文件头。" }
    $executableStream.Position = 0x3c
    $peOffset = $executableReader.ReadInt32()
    if ($peOffset -lt 64 -or $peOffset -gt ($executableStream.Length - 6)) {
        throw "Release 应用程序的 PE 文件头位置无效。"
    }
    $executableStream.Position = $peOffset
    if ($executableReader.ReadUInt32() -ne 0x00004550 -or $executableReader.ReadUInt16() -ne 0x8664) {
        throw "Release 应用程序不是有效的 Windows x64 程序。"
    }
}
finally {
    $executableStream.Dispose()
}
if (-not (Test-Path -LiteralPath $quickStartPath -PathType Leaf)) {
    throw "缺少快速开始文档：$quickStartPath"
}

$commit = "working-tree"
$gitCommand = Get-Command git -ErrorAction SilentlyContinue
if ($gitCommand) {
    $gitCommit = (& $gitCommand.Source -C $repositoryRoot rev-parse --short HEAD 2>$null)
    if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($gitCommit)) {
        $commit = $gitCommit.Trim()
    }
}
$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$archivePath = Join-Path $OutputDirectory ("Whiteboard-win-x64-{0}-{1}.zip" -f $commit, $timestamp)
$stagingRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("Whiteboard-release-" + [Guid]::NewGuid().ToString("N"))
$stagingFullPath = [System.IO.Path]::GetFullPath($stagingRoot)
$temporaryRoot = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $stagingFullPath.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "临时打包目录超出系统临时目录范围。"
}

try {
    New-Item -ItemType Directory -Path $stagingFullPath | Out-Null
    Get-ChildItem -LiteralPath $appOutput -File -Recurse |
        Where-Object { $_.Extension -notin @(".pdb", ".xml", ".lib", ".a") } |
        ForEach-Object {
            $relativePath = $_.FullName.Substring($appOutput.Length).TrimStart('\')
            $destinationPath = Join-Path $stagingFullPath $relativePath
            $destinationParent = Split-Path -Parent $destinationPath
            New-Item -ItemType Directory -Path $destinationParent -Force | Out-Null
            Copy-Item -LiteralPath $_.FullName -Destination $destinationPath
        }

    Copy-Item -LiteralPath (Join-Path $repositoryRoot "README.md") -Destination $stagingFullPath
    Copy-Item -LiteralPath $quickStartPath -Destination (Join-Path $stagingFullPath "快速开始.md")
    $documentationDirectory = Join-Path $stagingFullPath "docs"
    New-Item -ItemType Directory -Path $documentationDirectory | Out-Null
    foreach ($documentName in @("快速开始.md", "版本记录.md", "AI教室模块集成.md")) {
        Copy-Item -LiteralPath (Join-Path $repositoryRoot "docs\$documentName") -Destination $documentationDirectory
    }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stagedArchivePath = $archivePath + ".staging-" + [Guid]::NewGuid().ToString("N")
    try {
        [System.IO.Compression.ZipFile]::CreateFromDirectory(
            $stagingFullPath,
            $stagedArchivePath,
            [System.IO.Compression.CompressionLevel]::Optimal,
            $false
        )
        $archive = [System.IO.Compression.ZipFile]::OpenRead($stagedArchivePath)
        try {
            $entryNames = @($archive.Entries | ForEach-Object { $_.FullName -replace '\\', '/' })
        }
        finally {
            $archive.Dispose()
        }
        $missingEntries = @("Whiteboard.App.exe", "Whiteboard.App.exe.config", "Whiteboard.Core.dll",
            "TeachingBoard/TeachingBoard.Host.exe", "TeachingBoard/TutorHost/coreclr.dll", "TutorHost/coreclr.dll",
            "ClassroomAi.Core.dll", "ClassroomAi.Onnx.dll", "ClassroomAi.Sherpa.dll",
            "ClassroomAi.Llm.dll", "ClassroomAi.Windows.dll", "ClassroomAi.SystemSpeech.dll",
            "onnxruntime.dll", "hf_tokenizers.dll", "sherpa-onnx-c-api.dll",
            "runtimes/win-x64/native/avx2/llama.dll",
            "Models/Translation/manifest.json", "Models/Translation/en-zh/onnx/encoder_model_quantized.onnx",
            "Models/Translation/zh-en/onnx/encoder_model_quantized.onnx", "README.md", "快速开始.md",
            "docs/AI教室模块集成.md") |
            Where-Object { $entryNames -notcontains $_ }
        if ($missingEntries.Count -gt 0) {
            throw "便携包缺少必要文件：$($missingEntries -join ', ')"
        }
        & $frameworkSmokeTest --translation-model-smoke (Join-Path $stagingFullPath "Models\Translation")
        if ($LASTEXITCODE -ne 0) { throw "The portable package model smoke test failed." }
        if (Test-Path -LiteralPath $archivePath -PathType Leaf) {
            Remove-Item -LiteralPath $archivePath -Force
        }
        Move-Item -LiteralPath $stagedArchivePath -Destination $archivePath
        Write-Output "便携包已生成：$archivePath"
    }
    finally {
        if (Test-Path -LiteralPath $stagedArchivePath -PathType Leaf) {
            Remove-Item -LiteralPath $stagedArchivePath -Force -ErrorAction SilentlyContinue
        }
    }
}
finally {
    if (Test-Path -LiteralPath $stagingFullPath -PathType Container) {
        Remove-Item -LiteralPath $stagingFullPath -Recurse -Force
    }
}
