[CmdletBinding()]
param(
    [string]$CacheDirectory = "",
    [string]$ModelDirectory = "",
    [string]$Proxy = "",
    [string]$MirrorBaseUrl = "https://hf-mirror.com/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/main",
    [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($CacheDirectory)) {
    $CacheDirectory = Join-Path $repositoryRoot ".build\ai-classroom-downloads\sensevoice-2024-07-17"
}
if ([string]::IsNullOrWhiteSpace($ModelDirectory)) {
    $localData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    $ModelDirectory = Join-Path $localData "ltpara\Whiteboard\Models\ClassroomAi\ASR\sensevoice"
}
$CacheDirectory = [System.IO.Path]::GetFullPath($CacheDirectory).TrimEnd('\')
$ModelDirectory = [System.IO.Path]::GetFullPath($ModelDirectory).TrimEnd('\')

$filesSpec = @(
    [pscustomobject]@{ Name = "model.int8.onnx"; Size = 239233841L; Sha256 = "c71f0ce00bec95b07744e116345e33d8cbbe08cef896382cf907bf4b51a2cd51" },
    [pscustomobject]@{ Name = "tokens.txt";      Size = 315894L;    Sha256 = "f449eb28dc567533d7fa59be34e2abca8784f771850c78a47fb731a31429a1dc" }
)

function Test-FileIntegrity($Path, $Spec) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    $item = Get-Item -LiteralPath $Path
    if ($item.Length -ne $Spec.Size) { return $false }
    return ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ieq $Spec.Sha256)
}

if ($VerifyOnly) {
    foreach ($spec in $filesSpec) {
        $p = Join-Path $ModelDirectory $spec.Name
        if (-not (Test-FileIntegrity $p $spec)) {
            throw "SenseVoiceSmall 模型文件缺失或校验失败：$p"
        }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $ModelDirectory "manifest.json") -PathType Leaf)) {
        throw "SenseVoiceSmall 模型缺少 manifest.json：$ModelDirectory"
    }
    Write-Output "SenseVoiceSmall 模型校验通过：$ModelDirectory"
    return
}

New-Item -ItemType Directory -Path $CacheDirectory -Force | Out-Null
$curl = Get-Command curl.exe -ErrorAction Stop

foreach ($spec in $filesSpec) {
    $cachedPath = Join-Path $CacheDirectory $spec.Name
    if (-not (Test-FileIntegrity $cachedPath $spec)) {
        if (Test-Path -LiteralPath $cachedPath -PathType Leaf) {
            $item = Get-Item -LiteralPath $cachedPath
            if ($item.Length -ge $spec.Size) { Remove-Item -LiteralPath $cachedPath -Force }
        }
        $url = $MirrorBaseUrl.TrimEnd('/') + "/" + $spec.Name
        $args = @("--location", "--fail", "--retry", "10", "--retry-delay", "2", "--connect-timeout", "30", "--continue-at", "-", "--output", $cachedPath)
        if (-not [string]::IsNullOrWhiteSpace($Proxy)) { $args += @("--proxy", $Proxy) }
        $args += $url
        & $curl.Source @args
        if ($LASTEXITCODE -ne 0) { throw "下载 $($spec.Name) 失败，退出码 $LASTEXITCODE。" }
        if (-not (Test-FileIntegrity $cachedPath $spec)) {
            if (Test-Path -LiteralPath $cachedPath -PathType Leaf) { Remove-Item -LiteralPath $cachedPath -Force }
            throw "下载文件校验失败：$cachedPath"
        }
    }
}

$modelParent = Split-Path -Parent $ModelDirectory
$modelLeaf = Split-Path -Leaf $ModelDirectory
New-Item -ItemType Directory -Path $modelParent -Force | Out-Null
$stagingDirectory = Join-Path $modelParent ($modelLeaf + ".staging-" + [Guid]::NewGuid().ToString("N"))
$backupDirectory = Join-Path $modelParent ($modelLeaf + ".backup-" + [Guid]::NewGuid().ToString("N"))
$backupCreated = $false
try {
    New-Item -ItemType Directory -Path $stagingDirectory -Force | Out-Null
    foreach ($spec in $filesSpec) {
        $stagedFile = Join-Path $stagingDirectory $spec.Name
        Copy-Item -LiteralPath (Join-Path $CacheDirectory $spec.Name) -Destination $stagedFile -Force
        if (-not (Test-FileIntegrity $stagedFile $spec)) {
            throw "暂存目录校验失败：$($spec.Name)"
        }
    }

    $manifestFiles = @($filesSpec | Sort-Object Name | ForEach-Object {
        [ordered]@{
            path = $_.Name
            size = $_.Size
            sha256 = $_.Sha256
        }
    })
    $manifest = [ordered]@{
        schemaVersion = 1
        modelId = "sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17-int8"
        modelVersion = "2024-07-17"
        source = "https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17"
        revision = "2024-07-17"
        license = "MIT"
        files = $manifestFiles
    }
    $manifestPath = Join-Path $stagingDirectory "manifest.json"
    [System.IO.File]::WriteAllText($manifestPath, (ConvertTo-Json -InputObject $manifest -Depth 8) + [Environment]::NewLine, [System.Text.UTF8Encoding]::new($false))

    if (Test-Path -LiteralPath $ModelDirectory) {
        Move-Item -LiteralPath $ModelDirectory -Destination $backupDirectory
        $backupCreated = $true
    }
    try {
        Move-Item -LiteralPath $stagingDirectory -Destination $ModelDirectory
    }
    catch {
        if ($backupCreated -and -not (Test-Path -LiteralPath $ModelDirectory) -and (Test-Path -LiteralPath $backupDirectory)) {
            Move-Item -LiteralPath $backupDirectory -Destination $ModelDirectory
            $backupCreated = $false
        }
        throw
    }

    if ($backupCreated -and (Test-Path -LiteralPath $backupDirectory -PathType Container)) {
        try { Remove-Item -LiteralPath $backupDirectory -Recurse -Force }
        catch { Write-Warning "新模型已安装，旧备份未能删除：$backupDirectory" }
    }
}
finally {
    if (Test-Path -LiteralPath $stagingDirectory -PathType Container) {
        Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
    }
}
Write-Output "SenseVoiceSmall 已安装并校验通过：$ModelDirectory"
