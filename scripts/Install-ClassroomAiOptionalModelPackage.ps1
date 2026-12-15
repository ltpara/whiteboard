[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PackagePath,
    [Parameter(Mandatory = $true)]
    [ValidateSet("ASR", "Tutor", "Alignment")]
    [string]$Component,
    [string]$ModelDirectory = ""
)

$ErrorActionPreference = "Stop"
$PackagePath = (Resolve-Path -LiteralPath $PackagePath -ErrorAction Stop).Path
if (-not (Test-Path -LiteralPath $PackagePath -PathType Leaf)) {
    throw "模型扩展包不存在：$PackagePath"
}
if ([string]::IsNullOrWhiteSpace($ModelDirectory)) {
    $localData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
    $ModelDirectory = Join-Path $localData "ltpara\Whiteboard\Models\ClassroomAi"
}
$ModelDirectory = [System.IO.Path]::GetFullPath($ModelDirectory)
$componentRoot = [System.IO.Path]::GetFullPath((Join-Path $ModelDirectory $Component))
$modelParent = [System.IO.Path]::GetFullPath((Split-Path -Parent $componentRoot))
$rootPrefix = $modelParent.TrimEnd('\') + '\'
if (-not $componentRoot.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "目标模型目录超出 ClassroomAi 模型根目录。"
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($PackagePath)
$staging = Join-Path $modelParent ($Component + ".staging-" + [Guid]::NewGuid().ToString("N"))
$stagedComponent = Join-Path $staging $Component
$backup = Join-Path $modelParent ($Component + ".backup-" + [Guid]::NewGuid().ToString("N"))
$backupCreated = $false
$componentInstalled = $false

function Get-RequiredPackageFiles([string]$PackageComponent) {
    switch ($PackageComponent) {
        "ASR" {
            return @("licenses/Apache-2.0.txt", "licenses/ASR-NOTICE.md",
                "ASR/en/manifest.json", "ASR/zh/manifest.json")
        }
        "Tutor" {
            return @("licenses/Apache-2.0.txt", "licenses/TUTOR-NOTICE.md", "Tutor/manifest.json")
        }
        "Alignment" {
            return @("licenses/CC-BY-4.0.txt", "licenses/ALIGNMENT-NOTICE.md", "Alignment/manifest.json")
        }
    }
}

function Test-ComponentManifest([string]$Directory) {
    $manifestPath = Join-Path $Directory "manifest.json"
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
        throw "模型包缺少 manifest.json：$Directory"
    }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or $manifest.files.Count -eq 0) {
        throw "模型 manifest 格式无效：$manifestPath"
    }
    $directoryPrefix = [System.IO.Path]::GetFullPath($Directory).TrimEnd('\') + '\'
    foreach ($file in $manifest.files) {
        if ([string]::IsNullOrWhiteSpace($file.path) -or [System.IO.Path]::IsPathRooted($file.path) -or
            $file.path.Contains(':') -or $file.path.Contains('..')) {
            throw "模型 manifest 包含不安全路径：$($file.path)"
        }
        $relative = $file.path -replace '/', '\'
        $path = [System.IO.Path]::GetFullPath((Join-Path $Directory $relative))
        if (-not $path.StartsWith($directoryPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "模型 manifest 路径越出组件目录：$($file.path)"
        }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "模型文件缺失：$($file.path)"
        }
        $actual = Get-Item -LiteralPath $path
        if ($actual.Length -ne [long]$file.size) {
            throw "模型文件大小不符：$($file.path)"
        }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $file.sha256) {
            throw "模型文件 SHA-256 不符：$($file.path)"
        }
    }
}

try {
    $entries = @($archive.Entries)
    if ($entries.Count -eq 0 -or $entries.Count -gt 100000) {
        throw "模型扩展包文件数量无效。"
    }
    $requiredFiles = @(Get-RequiredPackageFiles $Component)
    $names = @($entries | ForEach-Object { $_.FullName.TrimEnd('/') })
    foreach ($requiredFile in $requiredFiles) {
        if ($names -notcontains $requiredFile) { throw "模型扩展包缺少必要文件：$requiredFile" }
    }

    $allowedPrefix = $Component + "/"
    $totalLength = 0L
    foreach ($entry in $entries) {
        $entryName = $entry.FullName.Replace('\', '/')
        if ([string]::IsNullOrWhiteSpace($entryName) -or [System.IO.Path]::IsPathRooted($entryName) -or
            $entryName.Contains(':') -or $entryName.Contains('../') -or $entryName.StartsWith('../')) {
            throw "模型扩展包包含不安全路径：$($entry.FullName)"
        }
        if (-not $entryName.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase) -and
            -not $entryName.StartsWith("licenses/", [StringComparison]::OrdinalIgnoreCase)) {
            throw "模型扩展包包含未声明组件：$($entry.FullName)"
        }
        if (($entry.ExternalAttributes -band 0xF0000000) -eq 0xA0000000) {
            throw "模型扩展包不允许符号链接：$($entry.FullName)"
        }
        $totalLength += [long]$entry.Length
        if ($totalLength -gt 2147483648L) { throw "模型扩展包超过 2 GiB 解压限制。" }
    }

    New-Item -ItemType Directory -Path $stagedComponent -Force | Out-Null
    $stagingPrefix = [System.IO.Path]::GetFullPath($staging).TrimEnd('\') + '\'
    foreach ($entry in $entries) {
        $entryName = $entry.FullName.Replace('\', '/')
        if ($entryName.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            $relative = $entryName.Substring($allowedPrefix.Length)
            $destination = [System.IO.Path]::GetFullPath((Join-Path $stagedComponent ($relative -replace '/', '\')))
        }
        else {
            $relative = $entryName.Substring("licenses/".Length)
            $licenseDirectory = Join-Path $stagedComponent "licenses"
            $destination = [System.IO.Path]::GetFullPath((Join-Path $licenseDirectory ($relative -replace '/', '\')))
        }
        if (-not $destination.StartsWith($stagingPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "模型扩展包路径越出暂存目录：$($entry.FullName)"
        }
        if ([string]::IsNullOrEmpty($entry.Name)) {
            New-Item -ItemType Directory -Path $destination -Force | Out-Null
            continue
        }
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        $input = $entry.Open()
        $output = [System.IO.File]::Create($destination)
        try { $input.CopyTo($output) }
        finally { $input.Dispose(); $output.Dispose() }
    }

    if ($Component -eq "ASR") {
        Test-ComponentManifest (Join-Path $stagedComponent "en")
        Test-ComponentManifest (Join-Path $stagedComponent "zh")
    }
    else {
        Test-ComponentManifest $stagedComponent
    }

    New-Item -ItemType Directory -Path $modelParent -Force | Out-Null
    if (Test-Path -LiteralPath $componentRoot -PathType Container) {
        Move-Item -LiteralPath $componentRoot -Destination $backup
        $backupCreated = $true
    }
    Move-Item -LiteralPath $stagedComponent -Destination $componentRoot
    $componentInstalled = $true
    if ($backupCreated) {
        try {
            Remove-Item -LiteralPath $backup -Recurse -Force
            $backupCreated = $false
        }
        catch { Write-Warning "新模型已安装，旧版备份未能删除：$backup" }
    }
}
catch {
    if ($componentInstalled -and (Test-Path -LiteralPath $componentRoot -PathType Container)) {
        Remove-Item -LiteralPath $componentRoot -Recurse -Force
        $componentInstalled = $false
    }
    if ($backupCreated -and (Test-Path -LiteralPath $backup -PathType Container)) {
        Move-Item -LiteralPath $backup -Destination $componentRoot
        $backupCreated = $false
    }
    throw
}
finally {
    $archive.Dispose()
    if (Test-Path -LiteralPath $staging -PathType Container) {
        if (-not ([System.IO.Path]::GetFullPath($staging).StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase))) {
            throw "模型暂存目录超出预期范围。"
        }
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}

Write-Output "AI 教室 $Component 模型包已校验并安装到：$componentRoot"
