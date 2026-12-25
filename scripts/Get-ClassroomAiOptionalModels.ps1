[CmdletBinding()]
param(
    [string]$CacheDirectory = "",
    [string]$ModelDirectory = "",
    [string]$PackageDirectory = "",
    [string]$Proxy = "",
    [switch]$Download,
    [switch]$TutorOnly,
    [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$buildDirectory = Join-Path $repositoryRoot ".build"
if ([string]::IsNullOrWhiteSpace($CacheDirectory)) { $CacheDirectory = Join-Path $buildDirectory "ai-classroom-downloads" }
if ([string]::IsNullOrWhiteSpace($ModelDirectory)) { $ModelDirectory = Join-Path $buildDirectory "Models\ClassroomAi" }
if ([string]::IsNullOrWhiteSpace($PackageDirectory)) { $PackageDirectory = Join-Path $repositoryRoot "artifacts\ClassroomAi-Models" }
$CacheDirectory = [System.IO.Path]::GetFullPath($CacheDirectory).TrimEnd('\')
$ModelDirectory = [System.IO.Path]::GetFullPath($ModelDirectory).TrimEnd('\')
$PackageDirectory = [System.IO.Path]::GetFullPath($PackageDirectory).TrimEnd('\')
$packageWorkspace = $PackageDirectory + ".staging-" + [Guid]::NewGuid().ToString("N")
$packageBackupDirectory = Join-Path $packageWorkspace "backup"
$modelParentDirectory = Split-Path -Parent $ModelDirectory
$modelLeafName = Split-Path -Leaf $ModelDirectory
$packageOutputNames = @(
    "ClassroomAi-ASR-Models.zip",
    "ClassroomAi-Tutor-Model.zip",
    "ClassroomAi-Alignment-Model.zip"
)

$tutorRevision = "0314792d7f1f7e229411f620751375812bb9faf2"
$tutorModelId = "gemma-4-E2B-it-Q4_K_M"
$assets = @(
    [pscustomobject]@{ Name="vosk-model-small-en-us-0.15.zip"; Url="https://alphacephei.com/vosk/models/vosk-model-small-en-us-0.15.zip"; Size=41205931L; Sha256="30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498" },
    [pscustomobject]@{ Name="vosk-model-small-cn-0.22.zip"; Url="https://alphacephei.com/vosk/models/vosk-model-small-cn-0.22.zip"; Size=43898754L; Sha256="3af8b0e7e0f835ae9d414ce5df580237a3cfb08d586c9fbbb0f7ff29ad5b14ba" },
    [pscustomobject]@{ Name="english-mfa-v3.1.0.tar.bz2"; Url="https://github.com/k2-fsa/sherpa-onnx/releases/download/fa-models/english-mfa-v3.1.0.tar.bz2"; Size=47559669L; Sha256="945eb4c4a7e620c10ec26d85976b8c9a4221c5d739e01260893acecc0fa81f1f" },
    [pscustomobject]@{ Name="$tutorModelId.gguf"; Url="https://huggingface.co/unsloth/gemma-4-E2B-it-GGUF/resolve/$tutorRevision/$tutorModelId.gguf"; Size=3106738272L; Sha256="740185b21d22ceb83a11c3aa62ad5842ef32c70f6096d756bbee85a1e4ec34b8" }
)

function Get-VerifiedAsset($Asset) {
    $path = Join-Path $CacheDirectory $Asset.Name
    if ($Download) {
        New-Item -ItemType Directory -Path $CacheDirectory -Force | Out-Null
        $isVerified = $false
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $existingFile = Get-Item -LiteralPath $path
            if ($existingFile.Length -eq [long]$Asset.Size) {
                $existingHash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
                $isVerified = $existingHash -eq $Asset.Sha256
                if (-not $isVerified) { Remove-Item -LiteralPath $path -Force }
            }
            elseif ($existingFile.Length -gt [long]$Asset.Size) {
                Remove-Item -LiteralPath $path -Force
            }
        }
        if (-not $isVerified) {
            $curl = Get-Command curl.exe -ErrorAction Stop
            $arguments = @("--location", "--fail", "--retry", "20", "--retry-all-errors", "--retry-delay", "2", "--connect-timeout", "30", "--max-time", "21600", "--continue-at", "-", "--output", $path)
            if (-not [string]::IsNullOrWhiteSpace($Proxy)) { $arguments += @("--proxy", $Proxy) }
            $arguments += $Asset.Url
            & $curl.Source @arguments
            if ($LASTEXITCODE -ne 0) { throw "下载 $($Asset.Name) 失败，curl 退出代码 $LASTEXITCODE。再次运行 -Download 可续传。" }
        }
    }
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少模型资源 $($Asset.Name)。可用 -Download 获取。" }
    $file = Get-Item -LiteralPath $path
    if ($file.Length -ne [long]$Asset.Size) { throw "模型资源长度不符：$($Asset.Name)" }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $Asset.Sha256) { throw "模型资源 SHA-256 不符：$($Asset.Name)" }
    return $path
}

function Expand-VoskZip([string]$ArchivePath, [string]$ArchiveRoot, [string]$Destination) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($ArchivePath)
    $destinationRoot = [System.IO.Path]::GetFullPath($Destination).TrimEnd('\') + '\'
    try {
        foreach ($entry in $archive.Entries) {
            if (-not $entry.FullName.StartsWith($ArchiveRoot + "/", [StringComparison]::Ordinal) -or $entry.FullName.Contains("..") -or $entry.FullName.Contains(":")) {
                throw "Vosk 模型归档包含不安全或非预期路径：$($entry.FullName)"
            }
            $relative = $entry.FullName.Substring($ArchiveRoot.Length).TrimStart('/') -replace '/', '\'
            if ([string]::IsNullOrWhiteSpace($relative)) { continue }
            $target = [System.IO.Path]::GetFullPath((Join-Path $Destination $relative))
            if (-not $target.StartsWith($destinationRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "Vosk 路径越出模型目录。" }
            if ([string]::IsNullOrEmpty($entry.Name)) { New-Item -ItemType Directory -Path $target -Force | Out-Null; continue }
            New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
            $input = $entry.Open(); $output = [System.IO.File]::Create($target)
            try { $input.CopyTo($output) } finally { $input.Dispose(); $output.Dispose() }
        }
    }
    finally { $archive.Dispose() }
}

function New-Manifest([string]$Directory, [string]$ModelId, [string]$Version, [string]$Source, [string]$Revision, [string]$License) {
    $manifestPath = Join-Path $Directory "manifest.json"
    $files = @(Get-ChildItem -LiteralPath $Directory -File -Recurse |
        Where-Object { $_.FullName -ne $manifestPath } | Sort-Object FullName | ForEach-Object {
            [ordered]@{ path=$_.FullName.Substring($Directory.Length).TrimStart('\').Replace('\', '/'); size=[long]$_.Length; sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
        })
    if ($files.Count -eq 0) { throw "模型目录没有文件：$Directory" }
    $manifest = [ordered]@{ schemaVersion=1; modelId=$ModelId; modelVersion=$Version; source=$Source; revision=$Revision; license=$License; files=$files }
    [System.IO.File]::WriteAllText($manifestPath, (ConvertTo-Json -InputObject $manifest -Depth 8) + [Environment]::NewLine, [System.Text.UTF8Encoding]::new($false))
}

function Test-Manifest([string]$Directory) {
    $manifestPath = Join-Path $Directory "manifest.json"
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw "缺少模型 manifest.json：$Directory" }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or $manifest.files.Count -eq 0) { throw "模型 manifest 格式无效：$Directory" }
    $rootPrefix = [System.IO.Path]::GetFullPath($Directory).TrimEnd('\') + '\'
    foreach ($asset in $manifest.files) {
        $path = [System.IO.Path]::GetFullPath((Join-Path $Directory ($asset.path -replace '/', '\')))
        if (-not $path.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw "模型 manifest 路径越界：$($asset.path)" }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "模型文件缺失：$($asset.path)" }
        if ((Get-Item -LiteralPath $path).Length -ne [long]$asset.size) { throw "模型文件大小不符：$($asset.path)" }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $asset.sha256) { throw "模型文件 SHA-256 不符：$($asset.path)" }
    }
}

function Write-Package([string]$SourceRoot, [string]$OutputPath, [string[]]$Prefixes, [string[]]$Files) {
    Add-Type -AssemblyName System.IO.Compression
    $temporary = $OutputPath + ".staging-" + [Guid]::NewGuid().ToString("N")
    $backup = $null
    $root = [System.IO.Path]::GetFullPath($SourceRoot).TrimEnd('\') + '\'
    New-Item -ItemType Directory -Path (Split-Path -Parent $OutputPath) -Force | Out-Null
    try {
        $includedFiles = @()
        $stream = [System.IO.File]::Create($temporary)
        try {
            $zip = [System.IO.Compression.ZipArchive]::new($stream, [System.IO.Compression.ZipArchiveMode]::Create, $false, [System.Text.Encoding]::UTF8)
            try {
                foreach ($file in (Get-ChildItem -LiteralPath $SourceRoot -File -Recurse | Sort-Object FullName)) {
                    $relative = $file.FullName.Substring($root.Length).Replace('\', '/')
                    $include = $Files -contains $relative
                    foreach ($prefix in $Prefixes) { if ($relative.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { $include = $true } }
                    if (-not $include) { continue }
                    $includedFiles += $relative
                    $entry = $zip.CreateEntry($relative, [System.IO.Compression.CompressionLevel]::NoCompression)
                    $entry.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                    $input = [System.IO.File]::OpenRead($file.FullName); $output = $entry.Open()
                    try { $input.CopyTo($output) } finally { $input.Dispose(); $output.Dispose() }
                }
            }
            finally { $zip.Dispose() }
        }
        finally { $stream.Dispose() }

        if ($includedFiles.Count -eq 0) { throw "模型扩展包没有包含任何文件：$OutputPath" }
        foreach ($requiredFile in $Files) {
            if ($includedFiles -notcontains $requiredFile) { throw "模型扩展包缺少必要文件：$requiredFile" }
        }

        $backup = $OutputPath + ".backup-" + [Guid]::NewGuid().ToString("N")
        $hasBackup = $false
        try {
            if (Test-Path -LiteralPath $OutputPath -PathType Leaf) { Move-Item -LiteralPath $OutputPath -Destination $backup; $hasBackup = $true }
            Move-Item -LiteralPath $temporary -Destination $OutputPath
        }
        catch {
            if ($hasBackup -and -not (Test-Path -LiteralPath $OutputPath)) { Move-Item -LiteralPath $backup -Destination $OutputPath }
            throw
        }
        if ($hasBackup) {
            try { Remove-Item -LiteralPath $backup -Force }
            catch { Write-Warning "新模型包已发布，但旧备份未能删除：$backup" }
        }
    }
    finally {
        if (Test-Path -LiteralPath $temporary -PathType Leaf) { Remove-Item -LiteralPath $temporary -Force }
        if (-not [string]::IsNullOrEmpty($backup) -and (Test-Path -LiteralPath $backup -PathType Leaf)) { Remove-Item -LiteralPath $backup -Force }
    }
}

if ($TutorOnly) {
    $tutorDirectory = Join-Path $ModelDirectory "Tutor"
    if (-not $VerifyOnly) {
        $model = Get-VerifiedAsset $assets[3]
        New-Item -ItemType Directory -Path $tutorDirectory -Force | Out-Null
        $destination = Join-Path $tutorDirectory $assets[3].Name
        if ((Get-ChildItem -LiteralPath $tutorDirectory -Force | Where-Object { $_.Name -notin @($assets[3].Name, 'manifest.json') })) {
            throw "请指定单独的模型测试目录，以免影响已安装的外教模型。"
        }
        if ($model -ne $destination) {
            $stagedTutor = $destination + ".staging-" + [Guid]::NewGuid().ToString("N")
            $tutorBackup = $destination + ".backup-" + [Guid]::NewGuid().ToString("N")
            $tutorBackupCreated = $false
            try {
                Copy-Item -LiteralPath $model -Destination $stagedTutor -Force
                if (Test-Path -LiteralPath $destination -PathType Leaf) {
                    Move-Item -LiteralPath $destination -Destination $tutorBackup -Force
                    $tutorBackupCreated = $true
                }
                Move-Item -LiteralPath $stagedTutor -Destination $destination -Force
                if ($tutorBackupCreated) {
                    try { Remove-Item -LiteralPath $tutorBackup -Force }
                    catch { Write-Warning "新外教模型已部署，但旧备份未能删除：$tutorBackup" }
                }
            }
            catch {
                if ($tutorBackupCreated -and (Test-Path -LiteralPath $tutorBackup -PathType Leaf) -and
                    -not (Test-Path -LiteralPath $destination)) {
                    Move-Item -LiteralPath $tutorBackup -Destination $destination -Force
                }
                throw
            }
            finally {
                if (Test-Path -LiteralPath $stagedTutor -PathType Leaf) { Remove-Item -LiteralPath $stagedTutor -Force }
            }
        }
        New-Manifest $tutorDirectory $tutorModelId $tutorRevision $assets[3].Url $tutorRevision "Apache-2.0"
    }
    Test-Manifest $tutorDirectory
    $manifest = Get-Content -LiteralPath (Join-Path $tutorDirectory 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.files.Count -ne 1 -or $manifest.files[0].path -ne $assets[3].Name -or $manifest.files[0].sha256 -ne $assets[3].Sha256) {
        throw "Unexpected Gemma model in $tutorDirectory"
    }
    Write-Output "Verified $tutorDirectory"
    return
}

if ($VerifyOnly) {
    Test-Manifest (Join-Path $ModelDirectory "ASR\en")
    Test-Manifest (Join-Path $ModelDirectory "ASR\zh")
    Test-Manifest (Join-Path $ModelDirectory "Alignment")
    Test-Manifest (Join-Path $ModelDirectory "Tutor")
    Write-Output "AI 教室 ASR、对齐和外教模型清单均通过校验：$ModelDirectory"
    return
}

$workspaceName = $modelLeafName + ".staging-" + [Guid]::NewGuid().ToString("N")
$workspace = Join-Path $modelParentDirectory $workspaceName
$stagedModels = Join-Path $workspace "models"
$extractDirectory = Join-Path $workspace "extracted"
$enDirectory = Join-Path $stagedModels "ASR\en"
$zhDirectory = Join-Path $stagedModels "ASR\zh"
$alignmentDirectory = Join-Path $stagedModels "Alignment"
$tutorDirectory = Join-Path $stagedModels "Tutor"
$licenseDirectory = Join-Path $stagedModels "licenses"
New-Item -ItemType Directory -Path $enDirectory,$zhDirectory,$alignmentDirectory,$tutorDirectory,$extractDirectory,$licenseDirectory -Force | Out-Null
$backupName = $modelLeafName + ".backup-" + [Guid]::NewGuid().ToString("N")
$backupDirectory = Join-Path $modelParentDirectory $backupName
$managedSubdirs = @("ASR\en", "ASR\zh", "Alignment", "Tutor", "licenses")
$installedSubdirs = [System.Collections.Generic.List[string]]::new()
$backedUpSubdirs = [System.Collections.Generic.List[string]]::new()
$installedPackagePaths = [System.Collections.Generic.List[string]]::new()
$backedUpPackagePaths = [System.Collections.Generic.List[string]]::new()
$rollbackSucceeded = $true

function Resolve-BundledLicensePath([string]$LicenseFileName) {
    $candidates = @(
        (Join-Path $PSScriptRoot ("licenses\" + $LicenseFileName)),
        (Join-Path $repositoryRoot ("ClassroomAi.Onnx\Resources\licenses\" + $LicenseFileName))
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return $candidate
        }
    }
    throw "未找到许可证文件 $LicenseFileName，请确认 ModelScripts\licenses 或源码许可证目录完整。"
}

try {
    $enZip = Get-VerifiedAsset $assets[0]; $zhZip = Get-VerifiedAsset $assets[1]
    $mfaArchive = Get-VerifiedAsset $assets[2]; $tutorModel = Get-VerifiedAsset $assets[3]
    Expand-VoskZip $enZip "vosk-model-small-en-us-0.15" $enDirectory
    Expand-VoskZip $zhZip "vosk-model-small-cn-0.22" $zhDirectory
    $tar = Get-Command tar.exe -ErrorAction Stop
    $entries = @(& $tar.Source -tjf $mfaArchive)
    if ($LASTEXITCODE -ne 0 -or $entries.Count -eq 0) { throw "无法读取 MFA 模型归档。" }
    foreach ($entry in $entries) {
        if (-not $entry.StartsWith("english-mfa-v3.1.0/", [StringComparison]::Ordinal) -or $entry.Contains("..") -or $entry.Contains(":")) { throw "MFA 模型归档包含不安全或意外路径：$entry" }
    }
    & $tar.Source -xjf $mfaArchive -C $extractDirectory
    if ($LASTEXITCODE -ne 0) { throw "无法解压 MFA 模型归档。" }
    $mfaDirectory = Join-Path $extractDirectory "english-mfa-v3.1.0"
    Get-ChildItem -LiteralPath $mfaDirectory -File | Where-Object { $_.Name -ne "en.wav" } | Copy-Item -Destination $alignmentDirectory
    Copy-Item -LiteralPath $tutorModel -Destination (Join-Path $tutorDirectory $assets[3].Name)
    Copy-Item -LiteralPath (Resolve-BundledLicensePath "Apache-2.0.txt") -Destination $licenseDirectory
    Copy-Item -LiteralPath (Resolve-BundledLicensePath "CC-BY-4.0.txt") -Destination $licenseDirectory
    @'
# Offline speech recognition model notices

The Vosk English vosk-model-small-en-us-0.15 and Chinese vosk-model-small-cn-0.22 archives are distributed under Apache-2.0. Their model page reports English WER 9.85 on LibriSpeech test-clean and 10.38 on TEDLIUM. The Chinese model reports CER 23.54 on SpeechIO-02, 38.29 on SpeechIO-06 and 17.15 on THCHS. These are upstream corpus measurements, not classroom-device results.

Source: https://alphacephei.com/vosk/models
'@ | Set-Content -LiteralPath (Join-Path $licenseDirectory "ASR-NOTICE.md") -Encoding UTF8
    @'
# Local tutor model notice

Google Gemma 4 E2B IT, quantized by Unsloth, is licensed under Apache-2.0. The selected Q4_K_M GGUF file is 3,106,738,272 bytes.

Source: https://huggingface.co/unsloth/gemma-4-E2B-it-GGUF/tree/0314792d7f1f7e229411f620751375812bb9faf2
'@ | Set-Content -LiteralPath (Join-Path $licenseDirectory "TUTOR-NOTICE.md") -Encoding UTF8
    @'
# English forced-alignment model notice

english-mfa-v3.1.0 is the Sherpa-ONNX packaged Montreal Forced Aligner English acoustic model. Its archive declares CC BY 4.0. The archive's en.wav demonstration recording is excluded. Forced alignment reports word and phone timing against supplied reference text and does not measure pronunciation accuracy.

Source: https://github.com/k2-fsa/sherpa-onnx/releases/download/fa-models/english-mfa-v3.1.0.tar.bz2
'@ | Set-Content -LiteralPath (Join-Path $licenseDirectory "ALIGNMENT-NOTICE.md") -Encoding UTF8
    $mfaReadme = Join-Path $mfaDirectory "README.md"
    if (Test-Path -LiteralPath $mfaReadme -PathType Leaf) { Copy-Item -LiteralPath $mfaReadme -Destination (Join-Path $alignmentDirectory "README.md") }

    New-Manifest $enDirectory "vosk-model-small-en-us" "0.15" $assets[0].Url "0.15" "Apache-2.0"
    New-Manifest $zhDirectory "vosk-model-small-cn" "0.22" $assets[1].Url "0.22" "Apache-2.0"
    New-Manifest $alignmentDirectory "english-mfa" "3.1.0" $assets[2].Url "fa-models" "CC-BY-4.0"
    New-Manifest $tutorDirectory $tutorModelId $tutorRevision $assets[3].Url $tutorRevision "Apache-2.0"
    Test-Manifest $enDirectory; Test-Manifest $zhDirectory; Test-Manifest $alignmentDirectory; Test-Manifest $tutorDirectory

    New-Item -ItemType Directory -Path $packageWorkspace -Force | Out-Null
    Write-Package $stagedModels (Join-Path $packageWorkspace $packageOutputNames[0]) @("ASR/") @("licenses/Apache-2.0.txt", "licenses/ASR-NOTICE.md")
    Write-Package $stagedModels (Join-Path $packageWorkspace $packageOutputNames[1]) @("Tutor/") @("licenses/Apache-2.0.txt", "licenses/TUTOR-NOTICE.md")
    Write-Package $stagedModels (Join-Path $packageWorkspace $packageOutputNames[2]) @("Alignment/") @("licenses/CC-BY-4.0.txt", "licenses/ALIGNMENT-NOTICE.md")

    New-Item -ItemType Directory -Path $ModelDirectory -Force | Out-Null
    foreach ($relSubdir in $managedSubdirs) {
        $targetSubdir = Join-Path $ModelDirectory $relSubdir
        $stagedSubdir = Join-Path $stagedModels $relSubdir
        $targetParent = Split-Path -Parent $targetSubdir
        New-Item -ItemType Directory -Path $targetParent -Force | Out-Null
        if (Test-Path -LiteralPath $targetSubdir -PathType Container) {
            $backupSubdir = Join-Path $backupDirectory $relSubdir
            New-Item -ItemType Directory -Path (Split-Path -Parent $backupSubdir) -Force | Out-Null
            Move-Item -LiteralPath $targetSubdir -Destination $backupSubdir
            $backedUpSubdirs.Add($relSubdir)
        }
        Move-Item -LiteralPath $stagedSubdir -Destination $targetSubdir
        $installedSubdirs.Add($relSubdir)
    }
    Test-Manifest (Join-Path $ModelDirectory "ASR\en"); Test-Manifest (Join-Path $ModelDirectory "ASR\zh")
    Test-Manifest (Join-Path $ModelDirectory "Alignment"); Test-Manifest (Join-Path $ModelDirectory "Tutor")

    New-Item -ItemType Directory -Path $PackageDirectory,$packageBackupDirectory -Force | Out-Null
    foreach ($packageName in $packageOutputNames) {
        $packageSource = Join-Path $packageWorkspace $packageName
        $packageDestination = Join-Path $PackageDirectory $packageName
        if (-not (Test-Path -LiteralPath $packageSource -PathType Leaf)) {
            throw "没有生成完整的模型扩展包：$packageName"
        }
        if (Test-Path -LiteralPath $packageDestination -PathType Leaf) {
            $packageBackup = Join-Path $packageBackupDirectory $packageName
            Move-Item -LiteralPath $packageDestination -Destination $packageBackup
            $backedUpPackagePaths.Add($packageBackup)
        }
        Move-Item -LiteralPath $packageSource -Destination $packageDestination
        $installedPackagePaths.Add($packageDestination)
    }

    if ($backedUpSubdirs.Count -gt 0 -and (Test-Path -LiteralPath $backupDirectory -PathType Container)) {
        $prefix = [System.IO.Path]::GetFullPath((Split-Path -Parent $ModelDirectory)).TrimEnd('\') + '\'
        if (-not [System.IO.Path]::GetFullPath($backupDirectory).StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw "模型备份目录超出预期范围。" }
        try {
            Remove-Item -LiteralPath $backupDirectory -Recurse -Force
            $backedUpSubdirs.Clear()
        }
        catch {
            Write-Warning "新模型已校验并启用，但旧模型备份未能删除：$backupDirectory"
        }
    }
}
catch {
    $rollbackSucceeded = $true
    foreach ($packagePath in $installedPackagePaths) {
        try {
            if (Test-Path -LiteralPath $packagePath -PathType Leaf) {
                Remove-Item -LiteralPath $packagePath -Force
            }
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法移除本次安装的模型包 $packagePath：$($_.Exception.Message)"
        }
    }
    foreach ($packageBackup in $backedUpPackagePaths) {
        try {
            $packageName = Split-Path -Leaf $packageBackup
            $packageDestination = Join-Path $PackageDirectory $packageName
            if ((Test-Path -LiteralPath $packageBackup -PathType Leaf) -and
                -not (Test-Path -LiteralPath $packageDestination)) {
                Move-Item -LiteralPath $packageBackup -Destination $packageDestination
            }
            elseif (Test-Path -LiteralPath $packageBackup -PathType Leaf) {
                throw "旧模型包目标位置已被占用：$packageDestination"
            }
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法恢复模型包备份 $packageBackup：$($_.Exception.Message)"
        }
    }
    foreach ($relSubdir in $installedSubdirs) {
        try {
            $targetSubdir = Join-Path $ModelDirectory $relSubdir
            if (Test-Path -LiteralPath $targetSubdir -PathType Container) {
                Remove-Item -LiteralPath $targetSubdir -Recurse -Force
            }
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法移除本次安装的模型目录 $(Join-Path $ModelDirectory $relSubdir)：$($_.Exception.Message)"
        }
    }
    foreach ($relSubdir in $backedUpSubdirs) {
        try {
            $backupSubdir = Join-Path $backupDirectory $relSubdir
            $targetSubdir = Join-Path $ModelDirectory $relSubdir
            if (Test-Path -LiteralPath $backupSubdir -PathType Container) {
                if (Test-Path -LiteralPath $targetSubdir) {
                    throw "旧模型目录目标位置仍存在：$targetSubdir"
                }
                New-Item -ItemType Directory -Path (Split-Path -Parent $targetSubdir) -Force | Out-Null
                Move-Item -LiteralPath $backupSubdir -Destination $targetSubdir
            }
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法恢复模型目录备份 $(Join-Path $backupDirectory $relSubdir)：$($_.Exception.Message)"
        }
    }
    if (Test-Path -LiteralPath $backupDirectory -PathType Container) {
        try {
            $backupPrefix = [System.IO.Path]::GetFullPath($modelParentDirectory).TrimEnd('\') + '\'
            $backupFullPath = [System.IO.Path]::GetFullPath($backupDirectory)
            if (-not $backupFullPath.StartsWith($backupPrefix, [StringComparison]::OrdinalIgnoreCase)) {
                throw "模型备份目录超出预期范围：$backupFullPath"
            }
            if ($rollbackSucceeded) {
                Remove-Item -LiteralPath $backupFullPath -Recurse -Force
            }
            else {
                Write-Warning "回滚未完全成功，保留模型备份以便恢复：$backupFullPath"
            }
        }
        catch {
            Write-Warning "无法安全清理模型备份目录 $backupDirectory：$($_.Exception.Message)"
        }
    }
    throw
}
finally {
    if (Test-Path -LiteralPath $workspace -PathType Container) {
        $prefix = [System.IO.Path]::GetFullPath((Split-Path -Parent $workspace)).TrimEnd('\') + '\'
        if (-not [System.IO.Path]::GetFullPath($workspace).StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw "模型临时目录超出预期范围。" }
        Remove-Item -LiteralPath $workspace -Recurse -Force
    }
    if ((Test-Path -LiteralPath $packageWorkspace -PathType Container) -and (-not $rollbackSucceeded)) {
        Write-Warning "模型包回滚未完全成功，保留暂存备份供手动恢复：$packageWorkspace"
    }
    elseif (Test-Path -LiteralPath $packageWorkspace -PathType Container) {
        $prefix = [System.IO.Path]::GetFullPath((Split-Path -Parent $packageWorkspace)).TrimEnd('\') + '\'
        if (-not [System.IO.Path]::GetFullPath($packageWorkspace).StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw "模型扩展包暂存目录超出预期范围。" }
        Remove-Item -LiteralPath $packageWorkspace -Recurse -Force
    }
}

Write-Output "可选离线 AI 教室模型准备完成：$ModelDirectory"
Write-Output "扩展包输出位置：$PackageDirectory"
