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
$licenseStage = Join-Path $staging ("licenses\" + $Component)
$licenseTarget = Join-Path $ModelDirectory ("licenses\" + $Component)
$licenseBackup = Join-Path $modelParent ($Component + ".licenses.backup-" + [Guid]::NewGuid().ToString("N"))
$backupCreated = $false
$componentInstalled = $false
$licenseBackupCreated = $false
$licenseInstalled = $false
$installedAsrSubdirs = [System.Collections.Generic.List[string]]::new()
$backedUpAsrSubdirs = [System.Collections.Generic.List[string]]::new()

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
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or $manifest.files.Count -eq 0) {
        throw "模型 manifest 格式无效：$manifestPath"
    }
    $directoryPrefix = [System.IO.Path]::GetFullPath($Directory).TrimEnd('\') + '\'
    $expectedPaths = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    [void]$expectedPaths.Add([System.IO.Path]::GetFullPath($manifestPath))
    foreach ($file in $manifest.files) {
        $normalizedRel = if ($null -ne $file.path) { $file.path.Replace('\', '/') } else { "" }
        if ([string]::IsNullOrWhiteSpace($normalizedRel) -or [System.IO.Path]::IsPathRooted($normalizedRel) -or
            $normalizedRel.Contains(':') -or ($normalizedRel.Split('/') -contains '..')) {
            throw "模型 manifest 包含不安全路径：$($file.path)"
        }
        $relative = $normalizedRel -replace '/', '\'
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
        [void]$expectedPaths.Add($path)
    }
    foreach ($existing in (Get-ChildItem -LiteralPath $Directory -File -Recurse)) {
        $fullExisting = [System.IO.Path]::GetFullPath($existing.FullName)
        if (-not $expectedPaths.Contains($fullExisting)) {
            throw "模型目录包含未在 manifest 中声明的额外文件：$($existing.FullName)"
        }
    }
}

try {
    $entries = @($archive.Entries)
    if ($entries.Count -eq 0 -or $entries.Count -gt 100000) {
        throw "模型扩展包文件数量无效。"
    }
    $requiredFiles = @(Get-RequiredPackageFiles $Component)
    $names = @($entries | ForEach-Object { $_.FullName.Replace('\', '/').TrimEnd('/') })
    foreach ($requiredFile in $requiredFiles) {
        if ($names -notcontains $requiredFile) { throw "模型扩展包缺少必要文件：$requiredFile" }
    }

    $allowedPrefix = $Component + "/"
    $maxUncompressedGiB = if ($Component -eq "Tutor") { 6 } else { 2 }
    $maxUncompressedBytes = [long]$maxUncompressedGiB * 1073741824L
    $totalLength = 0L
    foreach ($entry in $entries) {
        $entryName = $entry.FullName.Replace('\', '/')
        if ([string]::IsNullOrWhiteSpace($entryName) -or [System.IO.Path]::IsPathRooted($entryName) -or
            $entryName.Contains(':') -or ($entryName.Split('/') -contains '..')) {
            throw "模型扩展包包含不安全路径：$($entry.FullName)"
        }
        if (-not $entryName.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase) -and
            -not $entryName.StartsWith("licenses/", [StringComparison]::OrdinalIgnoreCase)) {
            throw "模型扩展包包含未声明组件：$($entry.FullName)"
        }
        if (($entry.ExternalAttributes -band 0xF0000000) -eq 0xA0000000) {
            throw "模型扩展包不允许符号链接：$($entry.FullName)"
        }
        if ([long]$entry.Length -lt 0 -or [long]$entry.Length -gt ($maxUncompressedBytes - $totalLength)) {
            throw "模型扩展包超过 $maxUncompressedGiB GiB 解压限制。"
        }
        $totalLength += [long]$entry.Length
    }

    New-Item -ItemType Directory -Path $stagedComponent -Force | Out-Null
    $stagingPrefix = [System.IO.Path]::GetFullPath($staging).TrimEnd('\') + '\'
    $actualTotalBytes = 0L
    $buffer = New-Object byte[] 81920
    foreach ($entry in $entries) {
        $entryName = $entry.FullName.Replace('\', '/')
        if ($entryName.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            $relative = $entryName.Substring($allowedPrefix.Length)
            $destination = [System.IO.Path]::GetFullPath((Join-Path $stagedComponent ($relative -replace '/', '\')))
        }
        else {
            $relative = $entryName.Substring("licenses/".Length)
            $destination = [System.IO.Path]::GetFullPath((Join-Path $licenseStage ($relative -replace '/', '\')))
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
        $output = $null
        try {
            $output = [System.IO.File]::Create($destination)
            while (($read = $input.Read($buffer, 0, $buffer.Length)) -gt 0) {
                $actualTotalBytes += [long]$read
                if ($actualTotalBytes -gt $maxUncompressedBytes) {
                    throw "模型扩展包实际解压大小超过 $maxUncompressedGiB GiB 限制。"
                }
                $output.Write($buffer, 0, $read)
            }
        }
        finally {
            if ($null -ne $output) { $output.Dispose() }
            if ($null -ne $input) { $input.Dispose() }
        }
    }

    if ($Component -eq "ASR") {
        $unexpectedAsrItems = @(Get-ChildItem -LiteralPath $stagedComponent -Force | Where-Object { $_.Name -notin @("en", "zh") })
        if ($unexpectedAsrItems.Count -gt 0) {
            throw "ASR 模型包包含未声明的顶层文件或目录：$($unexpectedAsrItems[0].Name)"
        }
        Test-ComponentManifest (Join-Path $stagedComponent "en")
        Test-ComponentManifest (Join-Path $stagedComponent "zh")
    }
    else {
        Test-ComponentManifest $stagedComponent
    }

    New-Item -ItemType Directory -Path $modelParent -Force | Out-Null
    if ($Component -eq "ASR") {
        New-Item -ItemType Directory -Path $componentRoot -Force | Out-Null
        foreach ($language in @("en", "zh")) {
            $targetLanguage = Join-Path $componentRoot $language
            $backupLanguage = Join-Path $backup $language
            if (Test-Path -LiteralPath $targetLanguage -PathType Container) {
                New-Item -ItemType Directory -Path $backup -Force | Out-Null
                Move-Item -LiteralPath $targetLanguage -Destination $backupLanguage
                $backedUpAsrSubdirs.Add($language)
                $backupCreated = $true
            }
            Move-Item -LiteralPath (Join-Path $stagedComponent $language) -Destination $targetLanguage
            $installedAsrSubdirs.Add($language)
        }
    }
    else {
        if (Test-Path -LiteralPath $componentRoot -PathType Container) {
            Move-Item -LiteralPath $componentRoot -Destination $backup
            $backupCreated = $true
        }
        Move-Item -LiteralPath $stagedComponent -Destination $componentRoot
        $componentInstalled = $true
    }

    New-Item -ItemType Directory -Path (Split-Path -Parent $licenseTarget) -Force | Out-Null
    if (Test-Path -LiteralPath $licenseTarget -PathType Container) {
        Move-Item -LiteralPath $licenseTarget -Destination $licenseBackup
        $licenseBackupCreated = $true
    }
    Move-Item -LiteralPath $licenseStage -Destination $licenseTarget
    $licenseInstalled = $true

    if ($Component -ne "ASR" -and $backupCreated) {
        try {
            Remove-Item -LiteralPath $backup -Recurse -Force
            $backupCreated = $false
        }
        catch { Write-Warning "新模型已安装，旧版备份未能删除：$backup" }
    }
    if ($licenseBackupCreated) {
        try {
            Remove-Item -LiteralPath $licenseBackup -Recurse -Force
            $licenseBackupCreated = $false
        }
        catch { Write-Warning "新模型已安装，旧许可文件备份未能删除：$licenseBackup" }
    }
    if ($Component -eq "ASR" -and $backupCreated) {
        try {
            if (Test-Path -LiteralPath $backup -PathType Container) {
                $backupPrefix = [System.IO.Path]::GetFullPath($modelParent).TrimEnd('\') + '\'
                $backupFullPath = [System.IO.Path]::GetFullPath($backup)
                if (-not $backupFullPath.StartsWith($backupPrefix, [StringComparison]::OrdinalIgnoreCase)) {
                    throw "ASR 备份目录超出预期范围：$backupFullPath"
                }
                Remove-Item -LiteralPath $backupFullPath -Recurse -Force
            }
            $backupCreated = $false
        }
        catch { Write-Warning "新模型已安装，旧 ASR 目录备份未能删除：$backup" }
    }
}
catch {
    $rollbackSucceeded = $true
    if ($licenseInstalled) {
        try {
            if (Test-Path -LiteralPath $licenseTarget -PathType Container) {
                Remove-Item -LiteralPath $licenseTarget -Recurse -Force
            }
            $licenseInstalled = $false
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法移除本次安装的许可文件：$($_.Exception.Message)"
        }
    }
    if ($licenseBackupCreated) {
        try {
            if (Test-Path -LiteralPath $licenseBackup -PathType Container) {
                if (Test-Path -LiteralPath $licenseTarget) { throw "许可文件目标位置仍存在：$licenseTarget" }
                Move-Item -LiteralPath $licenseBackup -Destination $licenseTarget
            }
            $licenseBackupCreated = $false
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法恢复许可文件备份 $licenseBackup：$($_.Exception.Message)"
        }
    }

    if ($Component -eq "ASR") {
        foreach ($language in $installedAsrSubdirs) {
            try {
                $targetLanguage = Join-Path $componentRoot $language
                if (Test-Path -LiteralPath $targetLanguage -PathType Container) {
                    Remove-Item -LiteralPath $targetLanguage -Recurse -Force
                }
            }
            catch {
                $rollbackSucceeded = $false
                Write-Warning "无法移除本次安装的 ASR 目录 $language：$($_.Exception.Message)"
            }
        }
        foreach ($language in $backedUpAsrSubdirs) {
            try {
                $backupLanguage = Join-Path $backup $language
                $targetLanguage = Join-Path $componentRoot $language
                if (Test-Path -LiteralPath $backupLanguage -PathType Container) {
                    if (Test-Path -LiteralPath $targetLanguage) { throw "ASR 目录目标位置仍存在：$targetLanguage" }
                    Move-Item -LiteralPath $backupLanguage -Destination $targetLanguage
                }
            }
            catch {
                $rollbackSucceeded = $false
                Write-Warning "无法恢复 ASR 目录备份 $language：$($_.Exception.Message)"
            }
        }
    }
    elseif ($componentInstalled) {
        try {
            if (Test-Path -LiteralPath $componentRoot -PathType Container) {
                Remove-Item -LiteralPath $componentRoot -Recurse -Force
            }
            $componentInstalled = $false
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法移除本次安装的 $Component 模型目录：$($_.Exception.Message)"
        }
    }
    if ($Component -ne "ASR" -and $backupCreated) {
        try {
            if (Test-Path -LiteralPath $backup -PathType Container) {
                if (Test-Path -LiteralPath $componentRoot) { throw "模型目录恢复目标仍存在：$componentRoot" }
                Move-Item -LiteralPath $backup -Destination $componentRoot
            }
            $backupCreated = $false
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法恢复模型备份 $backup：$($_.Exception.Message)"
        }
    }
    elseif ($Component -eq "ASR" -and $backupCreated -and $rollbackSucceeded) {
        try {
            if (Test-Path -LiteralPath $backup -PathType Container) {
                $backupPrefix = [System.IO.Path]::GetFullPath($modelParent).TrimEnd('\') + '\'
                $backupFullPath = [System.IO.Path]::GetFullPath($backup)
                if (-not $backupFullPath.StartsWith($backupPrefix, [StringComparison]::OrdinalIgnoreCase)) {
                    throw "ASR 备份目录超出预期范围：$backupFullPath"
                }
                Remove-Item -LiteralPath $backupFullPath -Recurse -Force
            }
            $backupCreated = $false
        }
        catch {
            $rollbackSucceeded = $false
            Write-Warning "无法清理已恢复的 ASR 备份 $backup：$($_.Exception.Message)"
        }
    }

    if (-not $rollbackSucceeded) {
        foreach ($recoveryPath in @($backup, $licenseBackup)) {
            if (Test-Path -LiteralPath $recoveryPath) {
                Write-Warning "回滚未完全成功，保留备份供手动恢复：$recoveryPath"
            }
        }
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
