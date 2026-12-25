[CmdletBinding()]
param(
    [string]$CacheDirectory = "",
    [string]$ModelDirectory = "",
    [string]$Proxy = "",
    [string]$MirrorBaseUrl = "https://hf-mirror.com/csukuangfj/kokoro-int8-multi-lang-v1_1/resolve/main",
    [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($CacheDirectory)) {
    $CacheDirectory = Join-Path $repositoryRoot ".build\ai-classroom-downloads\kokoro-v1.1-zh-int8"
}
if ([string]::IsNullOrWhiteSpace($ModelDirectory)) {
    $localData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    $ModelDirectory = Join-Path $localData "ltpara\Whiteboard\Models\ClassroomAi\TTS\zh"
}
$CacheDirectory = [System.IO.Path]::GetFullPath($CacheDirectory).TrimEnd('\')
$ModelDirectory = [System.IO.Path]::GetFullPath($ModelDirectory).TrimEnd('\')

$filesSpec = @(
    [pscustomobject]@{ Path = "model.int8.onnx"; Size = 114203914L; Sha256 = "05d793700b0b507f760c183c0e39bdd6a97b43d32fdc7bf7b54a5179f1b11222" },
    [pscustomobject]@{ Path = "voices.bin"; Size = 53790720L; Sha256 = "e64a5a581d8c2a350d848f51c3121657cd83aa07ed6109172177345874a7244c" },
    [pscustomobject]@{ Path = "tokens.txt"; Size = 1111L; Sha256 = "931ab2df2400cd65d580a22402024c2347ced8ae9ea300e545144b1aacc48e14" },
    [pscustomobject]@{ Path = "lexicon-zh.txt"; Size = 2120131L; Sha256 = "fea060803db3e59193987f1a3436f56917bda09f3b3595b6588e46ae60cebf93" },
    [pscustomobject]@{ Path = "lexicon-us-en.txt"; Size = 5956885L; Sha256 = "7daaab53a181be9885b853a8582bf1838186317e5dadacbcef9c426d6fa0da14" },
    [pscustomobject]@{ Path = "lexicon-gb-en.txt"; Size = 6366635L; Sha256 = "c4cbb37316f62210dff52718a7afcaae24f50c032cc75ab47ae67b831d1049e7" }
)

function Test-FileIntegrity($Root, $Spec) {
    $path = Join-Path $Root ($Spec.Path -replace '/', '\')
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $false }
    $item = Get-Item -LiteralPath $path
    if ($item.Length -ne $Spec.Size) { return $false }
    return ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ieq $Spec.Sha256)
}

if ($VerifyOnly) {
    foreach ($spec in $filesSpec) {
        if (-not (Test-FileIntegrity $ModelDirectory $spec)) {
            throw "Kokoro v1.1-zh 中文模型文件缺失或校验失败：$($spec.Path)"
        }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $ModelDirectory "manifest.json") -PathType Leaf)) {
        throw "Kokoro v1.1-zh 中文模型缺少 manifest.json：$ModelDirectory"
    }
    Write-Output "Kokoro v1.1-zh 中文模型校验通过：$ModelDirectory"
    return
}

New-Item -ItemType Directory -Path $CacheDirectory -Force | Out-Null
$curl = Get-Command curl.exe -ErrorAction Stop
foreach ($spec in $filesSpec) {
    $cachedPath = Join-Path $CacheDirectory ($spec.Path -replace '/', '\')
    if (-not (Test-FileIntegrity $CacheDirectory $spec)) {
        if (Test-Path -LiteralPath $cachedPath -PathType Leaf) {
            $item = Get-Item -LiteralPath $cachedPath
            if ($item.Length -ge $spec.Size) { Remove-Item -LiteralPath $cachedPath -Force }
        }
        $url = $MirrorBaseUrl.TrimEnd('/') + "/" + $spec.Path
        $args = @("--location", "--fail", "--retry", "10", "--retry-delay", "2", "--connect-timeout", "30", "--continue-at", "-", "--output", $cachedPath)
        if (-not [string]::IsNullOrWhiteSpace($Proxy)) { $args += @("--proxy", $Proxy) }
        $args += $url
        & $curl.Source @args
        if ($LASTEXITCODE -ne 0) { throw "下载 $($spec.Path) 失败，退出码 $LASTEXITCODE。" }
        if (-not (Test-FileIntegrity $CacheDirectory $spec)) {
            if (Test-Path -LiteralPath $cachedPath -PathType Leaf) { Remove-Item -LiteralPath $cachedPath -Force }
            throw "校验失败：$cachedPath"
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
        $rel = $spec.Path -replace '/', '\'
        $destFile = Join-Path $stagingDirectory $rel
        New-Item -ItemType Directory -Path (Split-Path -Parent $destFile) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $CacheDirectory $rel) -Destination $destFile -Force
        if (-not (Test-FileIntegrity $stagingDirectory $spec)) {
            throw "暂存目录校验失败：$($spec.Path)"
        }
    }

    $manifestFiles = @($filesSpec | ForEach-Object { [ordered]@{ path = $_.Path; size = $_.Size; sha256 = $_.Sha256 } })
    $manifest = [ordered]@{
        schemaVersion = 1
        modelId = "kokoro-int8-multi-lang-v1_1"
        modelVersion = "v1.1-zh"
        source = "https://huggingface.co/csukuangfj/kokoro-int8-multi-lang-v1_1"
        revision = "main"
        license = "Apache-2.0"
        files = $manifestFiles
    }
    [System.IO.File]::WriteAllText((Join-Path $stagingDirectory "manifest.json"), (ConvertTo-Json -InputObject $manifest -Depth 8) + [Environment]::NewLine, [System.Text.UTF8Encoding]::new($false))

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
Write-Output "Kokoro v1.1-zh 中文模型已安装并校验通过：$ModelDirectory"
