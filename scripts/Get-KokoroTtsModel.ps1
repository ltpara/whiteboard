[CmdletBinding()]
param(
    [string]$CacheDirectory = "",
    [string]$ModelDirectory = "",
    [string]$Proxy = "",
    [string]$MirrorRepoUrl = "https://hf-mirror.com/csukuangfj/kokoro-int8-multi-lang-v1_0",
    [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($CacheDirectory)) {
    $CacheDirectory = Join-Path $repositoryRoot ".build\ai-classroom-downloads\kokoro-v1.0-int8"
}
if ([string]::IsNullOrWhiteSpace($ModelDirectory)) {
    $localData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    $ModelDirectory = Join-Path $localData "ltpara\Whiteboard\Models\ClassroomAi\TTS\en"
}
$CacheDirectory = [System.IO.Path]::GetFullPath($CacheDirectory).TrimEnd('\')
$ModelDirectory = [System.IO.Path]::GetFullPath($ModelDirectory).TrimEnd('\')

$filesSpec = @(
    [pscustomobject]@{ Path = "model.int8.onnx";          Size = 114202993L; Sha256 = "75635ea3b85a32d00094dcdd61a258aba87c160f7c264c304a7b3ae9d734195e" },
    [pscustomobject]@{ Path = "voices.bin";               Size = 28200960L;  Sha256 = "1c5a5b983d3d50d8586d437a51f3faa2da7919ce76a013c081e65671a3447c29" },
    [pscustomobject]@{ Path = "tokens.txt";               Size = 687L;       Sha256 = "6ebb6bb288f20f3ae8d004d3c2ca27697da27c037d75e81a60e2a6a663f95425" },
    [pscustomobject]@{ Path = "lexicon-us-en.txt";        Size = 5956885L;   Sha256 = "7daaab53a181be9885b853a8582bf1838186317e5dadacbcef9c426d6fa0da14" },
    [pscustomobject]@{ Path = "lexicon-gb-en.txt";        Size = 6366635L;   Sha256 = "c4cbb37316f62210dff52718a7afcaae24f50c032cc75ab47ae67b831d1049e7" },
    [pscustomobject]@{ Path = "lexicon-zh.txt";           Size = 2365182L;   Sha256 = "902bc2d20ac7c449c5ecbbbb23c89d12119c03ed5b8ed27f114f0260c9e35229" },
    [pscustomobject]@{ Path = "espeak-ng-data/en_dict";   Size = 166944L;    Sha256 = "71bd330ba8a2e3e8076e631508208ef49449d6147c17b7bd2b4b1e1468292e35" },
    [pscustomobject]@{ Path = "espeak-ng-data/phondata";  Size = 550424L;    Sha256 = "4e0288957874029a8c3c9f41a8f517ad4bf18127046decbdd4b9d1d6807ce3a3" },
    [pscustomobject]@{ Path = "espeak-ng-data/phonindex"; Size = 39074L;     Sha256 = "3ca7b8fa3b42624e4b0f152707e7a39245fce569aa99ea47c055d9e622fcf0c4" },
    [pscustomobject]@{ Path = "espeak-ng-data/phontab";   Size = 55796L;     Sha256 = "886f3fa402cb0ba73d483aa8ad000af47a6b7cc06293c75a97913fba68a530f6" }
)

function Test-FileIntegrity($Root, $Spec) {
    $path = Join-Path $Root ($Spec.Path -replace '/', '\')
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $false }
    $item = Get-Item -LiteralPath $path
    if ($item.Length -ne $Spec.Size) { return $false }
    return ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ieq $Spec.Sha256)
}

function Invoke-CurlDownload($Url, $Destination, $ProxyUrl) {
    $parent = Split-Path -Parent $Destination
    if (-not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    $curl = Get-Command curl.exe -ErrorAction Stop
    $args = @("--location", "--fail", "--retry", "10", "--retry-delay", "2", "--connect-timeout", "30", "--continue-at", "-", "--output", $Destination)
    if (-not [string]::IsNullOrWhiteSpace($ProxyUrl)) { $args += @("--proxy", $ProxyUrl) }
    $args += $Url
    & $curl.Source @args
    if ($LASTEXITCODE -ne 0) { throw "下载失败：$Url（退出码 $LASTEXITCODE）" }
}

if ($VerifyOnly) {
    foreach ($spec in $filesSpec) {
        if (-not (Test-FileIntegrity $ModelDirectory $spec)) {
            throw "Kokoro TTS 模型文件缺失或校验失败：$($spec.Path)"
        }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $ModelDirectory "manifest.json") -PathType Leaf)) {
        throw "Kokoro TTS 模型缺少 manifest.json：$ModelDirectory"
    }
    Write-Output "Kokoro v1.0 INT8 模型校验通过：$ModelDirectory"
    return
}

New-Item -ItemType Directory -Path $CacheDirectory, $ModelDirectory -Force | Out-Null
$baseResolveUrl = $MirrorRepoUrl.TrimEnd('/') + "/resolve/main"

# 1. 获取 espeak-ng-data 及元数据文件（通过浅克隆避免 350+ 小文件触发镜像限流）
$espeakDir = Join-Path $CacheDirectory "espeak-ng-data"
if (-not (Test-Path -LiteralPath $espeakDir -PathType Container)) {
    $tempClone = Join-Path ([System.IO.Path]::GetTempPath()) ("kokoro-clone-" + [Guid]::NewGuid().ToString("N"))
    $prevSkip = $env:GIT_LFS_SKIP_SMUDGE
    try {
        $env:GIT_LFS_SKIP_SMUDGE = "1"
        $gitArgs = @("clone", "--depth", "1")
        if (-not [string]::IsNullOrWhiteSpace($Proxy)) { $gitArgs += @("-c", "http.proxy=$Proxy") }
        $gitArgs += @(($MirrorRepoUrl.TrimEnd('/') + ".git"), $tempClone)
        & git @gitArgs
        if ($LASTEXITCODE -ne 0) { throw "克隆 Kokoro 仓库元数据失败，退出码 $LASTEXITCODE。" }
        Copy-Item -LiteralPath (Join-Path $tempClone "espeak-ng-data") -Destination $espeakDir -Recurse -Force
        foreach ($metaFile in @("tokens.txt", "LICENSE", "README.md")) {
            $srcMeta = Join-Path $tempClone $metaFile
            if (Test-Path -LiteralPath $srcMeta -PathType Leaf) {
                Copy-Item -LiteralPath $srcMeta -Destination (Join-Path $CacheDirectory $metaFile) -Force
            }
        }
    }
    finally {
        $env:GIT_LFS_SKIP_SMUDGE = $prevSkip
        if (Test-Path -LiteralPath $tempClone) { Remove-Item -LiteralPath $tempClone -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

# 2. 解析并补全缓存中任何 Git LFS 指针文件
$cachePrefix = $CacheDirectory.TrimEnd('\') + '\'
$lfsPointers = @(Get-ChildItem -LiteralPath $CacheDirectory -Recurse -File | Where-Object { $_.Length -lt 300 } | Where-Object {
    (Get-Content -LiteralPath $_.FullName -TotalCount 1 -ErrorAction SilentlyContinue) -eq "version https://git-lfs.github.com/spec/v1"
})
foreach ($ptr in $lfsPointers) {
    $rel = $ptr.FullName.Substring($cachePrefix.Length).Replace('\', '/')
    Remove-Item -LiteralPath $ptr.FullName -Force
    Invoke-CurlDownload ($baseResolveUrl + "/" + $rel) $ptr.FullName $Proxy
}

# 3. 校验并下载全部核心大文件
foreach ($spec in $filesSpec) {
    if (-not (Test-FileIntegrity $CacheDirectory $spec)) {
        $cachedPath = Join-Path $CacheDirectory ($spec.Path -replace '/', '\')
        if (Test-Path -LiteralPath $cachedPath -PathType Leaf) {
            $item = Get-Item -LiteralPath $cachedPath
            if ($item.Length -ge $spec.Size) { Remove-Item -LiteralPath $cachedPath -Force }
        }
        Invoke-CurlDownload ($baseResolveUrl + "/" + $spec.Path) $cachedPath $Proxy
        if (-not (Test-FileIntegrity $CacheDirectory $spec)) {
            if (Test-Path -LiteralPath $cachedPath -PathType Leaf) { Remove-Item -LiteralPath $cachedPath -Force }
            throw "下载文件校验失败：$cachedPath"
        }
    }
}

# 4. 暂存并原子切换到目标目录（失败时自动回滚，避免清空现有可用模型）
$modelParent = Split-Path -Parent $ModelDirectory
$modelLeaf = Split-Path -Leaf $ModelDirectory
New-Item -ItemType Directory -Path $modelParent -Force | Out-Null
$stagingDirectory = Join-Path $modelParent ($modelLeaf + ".staging-" + [Guid]::NewGuid().ToString("N"))
$backupDirectory = Join-Path $modelParent ($modelLeaf + ".backup-" + [Guid]::NewGuid().ToString("N"))
$backupCreated = $false
try {
    New-Item -ItemType Directory -Path $stagingDirectory -Force | Out-Null
    foreach ($entry in (Get-ChildItem -LiteralPath $CacheDirectory -Force)) {
        Copy-Item -LiteralPath $entry.FullName -Destination (Join-Path $stagingDirectory $entry.Name) -Recurse -Force
    }

    $manifestFiles = @($filesSpec | ForEach-Object {
        [ordered]@{
            path = $_.Path
            size = $_.Size
            sha256 = $_.Sha256
        }
    })
    $manifest = [ordered]@{
        schemaVersion = 1
        modelId = "kokoro-int8-multi-lang-v1_0"
        modelVersion = "v1.0"
        source = "https://huggingface.co/csukuangfj/kokoro-int8-multi-lang-v1_0"
        revision = "main"
        license = "Apache-2.0"
        files = $manifestFiles
    }
    $manifestPath = Join-Path $stagingDirectory "manifest.json"
    [System.IO.File]::WriteAllText($manifestPath, (ConvertTo-Json -InputObject $manifest -Depth 8) + [Environment]::NewLine, [System.Text.UTF8Encoding]::new($false))

    foreach ($spec in $filesSpec) {
        if (-not (Test-FileIntegrity $stagingDirectory $spec)) {
            throw "暂存目录文件校验失败：$($spec.Path)"
        }
    }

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
Write-Output "Kokoro v1.0 INT8 已安装并校验通过：$ModelDirectory"
