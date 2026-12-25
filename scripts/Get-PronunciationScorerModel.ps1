[CmdletBinding()]
param(
    [string]$CacheDirectory = "",
    [string]$ModelDirectory = "",
    [string]$Proxy = "",
    [string]$MirrorBaseUrl = "https://hf-mirror.com/onnx-community/wav2vec2-lv-60-espeak-cv-ft-ONNX/resolve/main",
    [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($CacheDirectory)) {
    $CacheDirectory = Join-Path $repositoryRoot ".build\ai-classroom-downloads\wav2vec2-lv-60-espeak-cv-ft-onnx"
}
if ([string]::IsNullOrWhiteSpace($ModelDirectory)) {
    $localData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    $ModelDirectory = Join-Path $localData "ltpara\Whiteboard\Models\ClassroomAi\Pronunciation"
}
$CacheDirectory = [System.IO.Path]::GetFullPath($CacheDirectory).TrimEnd('\')
$ModelDirectory = [System.IO.Path]::GetFullPath($ModelDirectory).TrimEnd('\')

$filesSpec = @(
    [pscustomobject]@{ Remote = "onnx/model_int8.onnx";     Name = "model.int8.onnx";          Size = 317712780L; Sha256 = "74174710e34035bbb7f611601d016c32fc575de7a6f53b1078107dc10a84e7ae" },
    [pscustomobject]@{ Remote = "vocab.json";               Name = "vocab.json";               Size = 4637L;      Sha256 = "d732ab2456c0c017930001dc9af0b41b3b93d25b2eb9740bf9d925508d7d87d0" },
    [pscustomobject]@{ Remote = "config.json";              Name = "config.json";              Size = 2382L;      Sha256 = "428b7781d080ad9463dca0e17e5066073cb691bfc14a178a85e76ac79c1f4a0f" },
    [pscustomobject]@{ Remote = "preprocessor_config.json"; Name = "preprocessor_config.json"; Size = 212L;       Sha256 = "a2254a5b58f72cd4de3632f8eee64f3f098b7c1402128d2f419e7d00ae13e335" }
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
            throw "Wav2Vec2 发音打分模型文件缺失或校验失败：$p"
        }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $ModelDirectory "manifest.json") -PathType Leaf)) {
        throw "Wav2Vec2 发音打分模型缺少 manifest.json：$ModelDirectory"
    }
    Write-Output "Wav2Vec2 发音打分模型校验通过：$ModelDirectory"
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
        $url = $MirrorBaseUrl.TrimEnd('/') + "/" + $spec.Remote
        $args = @("--location", "--fail", "--retry", "10", "--retry-delay", "2", "--connect-timeout", "30", "--continue-at", "-", "--output", $cachedPath)
        if (-not [string]::IsNullOrWhiteSpace($Proxy)) { $args += @("--proxy", $Proxy) }
        $args += $url
        Write-Output "正在下载 $($spec.Name) ($([Math]::Round($spec.Size / 1MB, 1)) MB)..."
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
        modelId = "wav2vec2-lv-60-espeak-cv-ft-onnx-int8"
        modelVersion = "1.0.0"
        source = "https://huggingface.co/onnx-community/wav2vec2-lv-60-espeak-cv-ft-ONNX"
        revision = "main"
        license = "Apache-2.0"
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
Write-Output "Wav2Vec2 音素声学发音打分模型已安装并校验通过：$ModelDirectory"
