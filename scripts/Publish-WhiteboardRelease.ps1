[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$OutputDirectory = "",
    [switch]$CreateZip,
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot "dist\Whiteboard-$Configuration-x64"
}

if (-not $SkipBuild) {
    Write-Host "正在编译 Whiteboard.sln ($Configuration, x64)..." -ForegroundColor Cyan
    & dotnet build (Join-Path $repoRoot "Whiteboard.sln") -c $Configuration --nologo -v minimal
    if ($LASTEXITCODE -ne 0) {
        throw "Whiteboard.sln 编译失败（退出码 $LASTEXITCODE）。"
    }
}

$binDir = Join-Path $repoRoot "Whiteboard.App\bin\$Configuration\net48"
$exePath = Join-Path $binDir "Whiteboard.App.exe"
if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
    throw "未找到编译输出：$exePath"
}

foreach ($nativeOutput in @($binDir, (Join-Path $binDir "TutorHost"),
    (Join-Path $binDir "TeachingBoard"), (Join-Path $binDir "TeachingBoard\TutorHost"))) {
    & (Join-Path $PSScriptRoot "Copy-MsvcAppLocalRuntime.ps1") -AppOutputDirectory $nativeOutput
}

$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
$outputRoot = [IO.Path]::GetPathRoot($OutputDirectory).TrimEnd('\', '/')
$normalizedRepoRoot = [IO.Path]::GetFullPath($repoRoot).TrimEnd('\', '/')
$normalizedBinDir = [IO.Path]::GetFullPath($binDir).TrimEnd('\', '/')
$normalizedDefaultOutputDirectory = [IO.Path]::GetFullPath(
    (Join-Path $repoRoot "dist\Whiteboard-$Configuration-x64")).TrimEnd('\', '/')
if ([string]::IsNullOrWhiteSpace($OutputDirectory) -or
    $OutputDirectory -ieq $outputRoot -or
    $OutputDirectory -ieq $normalizedRepoRoot -or
    $OutputDirectory -ieq $normalizedBinDir -or
    ($OutputDirectory.StartsWith($normalizedRepoRoot + '\', [StringComparison]::OrdinalIgnoreCase) -and
        $OutputDirectory -ine $normalizedDefaultOutputDirectory) -or
    $normalizedRepoRoot.StartsWith($OutputDirectory + '\', [StringComparison]::OrdinalIgnoreCase) -or
    $normalizedBinDir.StartsWith($OutputDirectory + '\', [StringComparison]::OrdinalIgnoreCase) -or
    $OutputDirectory.StartsWith($normalizedBinDir + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw "发布输出目录不能覆盖源码目录、构建目录或磁盘根目录。"
}
if (Test-Path -LiteralPath $OutputDirectory) {
    Remove-Item -LiteralPath $OutputDirectory -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

Write-Host "正在整理发布文件到：$OutputDirectory" -ForegroundColor Cyan
foreach ($entry in (Get-ChildItem -LiteralPath $binDir -Force)) {
    Copy-Item -LiteralPath $entry.FullName -Destination (Join-Path $OutputDirectory $entry.Name) -Recurse -Force
}

# Remove debug symbol/xml noise in Release package
Get-ChildItem -LiteralPath $OutputDirectory -Recurse -File |
    Where-Object { $_.Extension -ieq ".pdb" } |
    ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue }

# Bundle model download & integrity check scripts for classroom IT deployment
$deployScriptsDir = Join-Path $OutputDirectory "ModelScripts"
New-Item -ItemType Directory -Path $deployScriptsDir -Force | Out-Null
$scriptFiles = @(
    "Get-PronunciationScorerModel.ps1",
    "Get-KokoroTtsModel.ps1",
    "Get-KokoroZhTtsModel.ps1",
    "Get-SenseVoiceAsrModel.ps1",
    "Get-ClassroomAiOptionalModels.ps1",
    "Install-ClassroomAiOptionalModelPackage.ps1"
)
foreach ($sf in $scriptFiles) {
    $srcScript = Join-Path $PSScriptRoot $sf
    if (Test-Path -LiteralPath $srcScript -PathType Leaf) {
        Copy-Item -LiteralPath $srcScript -Destination (Join-Path $deployScriptsDir $sf) -Force
    }
}
$deployLicensesDir = Join-Path $deployScriptsDir "licenses"
$repoLicensesDir = Join-Path $repoRoot "ClassroomAi.Onnx\Resources\licenses"
if (Test-Path -LiteralPath $repoLicensesDir -PathType Container) {
    New-Item -ItemType Directory -Path $deployLicensesDir -Force | Out-Null
    foreach ($licenseName in @("Apache-2.0.txt", "CC-BY-4.0.txt")) {
        $srcLicense = Join-Path $repoLicensesDir $licenseName
        if (Test-Path -LiteralPath $srcLicense -PathType Leaf) {
            Copy-Item -LiteralPath $srcLicense -Destination (Join-Path $deployLicensesDir $licenseName) -Force
        }
    }
}

$readmePath = Join-Path $OutputDirectory "部署说明.txt"
$readmeContent = @"
============================================================
智慧白板与 AI 英语外教教学软件 — 教室部署包 ($Configuration x64)
============================================================

一、直接启动
双击 Whiteboard.App.exe 即可运行（Windows 10/11 x64，内置 .NET Framework 4.8）。
离线 AI 工作进程随包附带 .NET 运行时，无需额外安装 .NET 10。

二、离线 AI 模型部署路径
所有离线模型默认存放在：
%LOCALAPPDATA%\ltpara\Whiteboard\Models\ClassroomAi\
  ├── ASR\sensevoice\      （中英语音识别）
  ├── TTS\en\ 与 TTS\zh\   （Kokoro 24kHz 自然语音）
  ├── Tutor\               （Gemma 4 E2B IT 本地外教）
  └── Pronunciation\       （Wav2Vec2-GOP 离线发音打分）

在部署包目录打开 PowerShell，运行以下命令下载并校验本地外教模型。
.\ModelScripts\Get-ClassroomAiOptionalModels.ps1 -TutorOnly -Download -ModelDirectory "`$env:LOCALAPPDATA\ltpara\Whiteboard\Models\ClassroomAi"
也可在软件内配置 DeepSeek / OpenAI 兼容 API（及可选 Azure Speech 发音评测）。

三、核心校验文件检查
- Whiteboard.App.exe
- TutorHost\ClassroomAi.ConsoleHost.exe
- TeachingBoard\TeachingBoard.Host.exe
- onnxruntime.dll / sherpa-onnx-c-api.dll / libvosk.dll

四、课前检查与零门槛体验
- 一键课堂体检：点击白板右下角「✨ AI 英语同窗」悬浮球 →「🩺 一键课堂体检」，
  5 秒内一次性检测麦克风、语音识别、朗读语音、在线/离线大模型、发音评测及 Windows 离线 OCR。
- 内置 K12 示范教案：首次打开「AI 英语外教」时会在软件目录 SampleLessons\ 下自动生成
  3 套标准 Word (.docx) 示范教案（小学三年级启蒙 / 小学五年级进阶 / 初中九年级中考），
  可在「📄 记录 → 📚 加载内置 K12 示范教案」或设置抽屉中一键载入体验。
- 白板图片识字：在白板画布上插入并选中任意英语教材截图或板书照片，顶部胶囊条即出现
  「🔊 识字朗读」「🌐 识字互译」「🎯 识字跟读」（基于 Windows 10/11 内置离线 OCR，无需联网）。
"@
[System.IO.File]::WriteAllText($readmePath, $readmeContent, (New-Object System.Text.UTF8Encoding($true)))

# Integrity check on packaged artifacts
$requiredPaths = @(
    (Join-Path $OutputDirectory "Whiteboard.App.exe"),
    (Join-Path $OutputDirectory "TutorHost\ClassroomAi.ConsoleHost.exe"),
    (Join-Path $OutputDirectory "TutorHost\coreclr.dll"),
    (Join-Path $OutputDirectory "TeachingBoard\TeachingBoard.Host.exe"),
    (Join-Path $OutputDirectory "TeachingBoard\TutorHost\coreclr.dll"),
    (Join-Path $OutputDirectory "TeachingBoard\vcruntime140.dll"),
    (Join-Path $OutputDirectory "TutorHost\vcruntime140.dll"),
    (Join-Path $OutputDirectory "TeachingBoard\TutorHost\vcruntime140.dll"),
    (Join-Path $OutputDirectory "onnxruntime.dll")
)
foreach ($req in $requiredPaths) {
    if (-not (Test-Path -LiteralPath $req -PathType Leaf)) {
        throw "发布包缺少关键依赖：$req"
    }
}

$fileCount = (Get-ChildItem -LiteralPath $OutputDirectory -Recurse -File).Count
Write-Host "发布包构建完成！共 $fileCount 个文件：$OutputDirectory" -ForegroundColor Green

if ($CreateZip) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zipPath = "$OutputDirectory.zip"
    $stagedZipPath = $zipPath + ".staging-" + [Guid]::NewGuid().ToString("N")
    $backupZipPath = $zipPath + ".backup-" + [Guid]::NewGuid().ToString("N")
    $backupCreated = $false
    Write-Host "正在打包 ZIP：$zipPath" -ForegroundColor Cyan
    try {
        [System.IO.Compression.ZipFile]::CreateFromDirectory(
            $OutputDirectory,
            $stagedZipPath,
            [System.IO.Compression.CompressionLevel]::Optimal,
            $false
        )
        if (Test-Path -LiteralPath $zipPath -PathType Leaf) {
            Move-Item -LiteralPath $zipPath -Destination $backupZipPath -Force
            $backupCreated = $true
        }
        try {
            Move-Item -LiteralPath $stagedZipPath -Destination $zipPath -Force
        }
        catch {
            if ($backupCreated -and -not (Test-Path -LiteralPath $zipPath) -and (Test-Path -LiteralPath $backupZipPath -PathType Leaf)) {
                Move-Item -LiteralPath $backupZipPath -Destination $zipPath -Force
                $backupCreated = $false
            }
            throw
        }
        if ($backupCreated -and (Test-Path -LiteralPath $backupZipPath -PathType Leaf)) {
            try { Remove-Item -LiteralPath $backupZipPath -Force }
            catch { Write-Warning "新 ZIP 已生成，但旧备份未能删除：$backupZipPath" }
        }
    }
    finally {
        if (Test-Path -LiteralPath $stagedZipPath -PathType Leaf) {
            Remove-Item -LiteralPath $stagedZipPath -Force -ErrorAction SilentlyContinue
        }
    }
    Write-Host "ZIP 打包完成：$zipPath" -ForegroundColor Green
}
