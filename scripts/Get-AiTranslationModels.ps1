[CmdletBinding()]
param(
    [string]$OutputDirectory = "",
    [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$sourceManifestPath = Join-Path $repositoryRoot "ClassroomAi.Onnx\Resources\manifest.json"
$sourcePhrasePath = Join-Path $repositoryRoot "ClassroomAi.Onnx\Resources\classroom-phrases.json"
$sourceLicensesPath = Join-Path $repositoryRoot "ClassroomAi.Onnx\Resources\licenses"

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repositoryRoot ".build\Models\Translation"
}
elseif (-not [System.IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory = Join-Path $repositoryRoot $OutputDirectory
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')

foreach ($requiredSource in @($sourceManifestPath, $sourcePhrasePath)) {
    if (-not (Test-Path -LiteralPath $requiredSource -PathType Leaf)) {
        throw "Translation package source file is missing: $requiredSource"
    }
}
if (-not (Test-Path -LiteralPath $sourceLicensesPath -PathType Container)) {
    throw "Translation package license notices are missing: $sourceLicensesPath"
}

$manifest = Get-Content -LiteralPath $sourceManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($manifest.schemaVersion -ne 1 -or $manifest.assets.Count -ne 10) {
    throw "The pinned translation asset manifest is invalid."
}

function Assert-AssetMatches([string]$Path, $Asset) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Translation model file is missing: $($Asset.path)"
    }
    $item = Get-Item -LiteralPath $Path
    if ($item.Length -ne [long]$Asset.length) {
        throw "Translation model file has the wrong size: $($Asset.path)"
    }
    $actualHash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $Asset.sha256.ToLowerInvariant()) {
        throw "Translation model file failed SHA-256 verification: $($Asset.path)"
    }
}

function Test-ModelDirectory([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Container)) {
        throw "Translation model package directory is missing: $Path"
    }
    $installedManifest = Join-Path $Path "manifest.json"
    if (-not (Test-Path -LiteralPath $installedManifest -PathType Leaf)) {
        throw "Translation model package is missing manifest.json."
    }
    $actual = Get-Content -LiteralPath $installedManifest -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($actual.schemaVersion -ne $manifest.schemaVersion -or
        $actual.packageVersion -ne $manifest.packageVersion -or
        $actual.tokenizerImplementation -ne $manifest.tokenizerImplementation -or
        $actual.tokenizerNormalization -ne $manifest.tokenizerNormalization -or
        $actual.onnxRuntimeVersion -ne $manifest.onnxRuntimeVersion -or
        $actual.assets.Count -ne $manifest.assets.Count) {
        throw "Translation model manifest does not match the pinned source manifest."
    }

    foreach ($asset in $manifest.assets) {
        $installedAsset = $actual.assets | Where-Object { $_.path -ceq $asset.path } | Select-Object -First 1
        if (-not $installedAsset -or $installedAsset.direction -cne $asset.direction -or
            [long]$installedAsset.length -ne [long]$asset.length -or
            $installedAsset.sha256 -cne $asset.sha256 -or $installedAsset.url -cne $asset.url) {
            throw "Translation model manifest asset entry differs from the pinned source: $($asset.path)"
        }
        Assert-AssetMatches (Join-Path $Path ($asset.path -replace '/', '\')) $asset
    }

    foreach ($requiredPath in @("classroom-phrases.json", "licenses\NOTICE.md", "licenses\CLASSROOM-PHRASES.md",
            "licenses\Apache-2.0.txt", "licenses\CC-BY-4.0.txt")) {
        if (-not (Test-Path -LiteralPath (Join-Path $Path $requiredPath) -PathType Leaf)) {
            throw "Translation model package is missing $requiredPath"
        }
    }
}

if ($VerifyOnly) {
    Test-ModelDirectory $OutputDirectory
    Write-Output "Pinned offline translation models and package notices are valid at $OutputDirectory"
    return
}

$parentDirectory = Split-Path -Parent $OutputDirectory
$directoryName = Split-Path -Leaf $OutputDirectory
New-Item -ItemType Directory -Path $parentDirectory -Force | Out-Null
$stagingDirectory = Join-Path $parentDirectory ($directoryName + ".staging-" + [Guid]::NewGuid().ToString("N"))
$backupDirectory = Join-Path $parentDirectory ($directoryName + ".backup-" + [Guid]::NewGuid().ToString("N"))
$backupCreated = $false

try {
    New-Item -ItemType Directory -Path $stagingDirectory -Force | Out-Null
    foreach ($asset in $manifest.assets) {
        $relativePath = $asset.path -replace '/', '\'
        $stagedFile = Join-Path $stagingDirectory $relativePath
        $existingFile = Join-Path $OutputDirectory $relativePath
        New-Item -ItemType Directory -Path (Split-Path -Parent $stagedFile) -Force | Out-Null

        $reuseExisting = $false
        if (Test-Path -LiteralPath $existingFile -PathType Leaf) {
            try {
                Assert-AssetMatches $existingFile $asset
                $reuseExisting = $true
            }
            catch {
                $reuseExisting = $false
            }
        }

        if ($reuseExisting) {
            Copy-Item -LiteralPath $existingFile -Destination $stagedFile
            Write-Output "Using verified cached model asset $relativePath"
        }
        else {
            Write-Output "Downloading pinned model asset $relativePath"
            Invoke-WebRequest -Uri $asset.url -OutFile $stagedFile -UseBasicParsing
            Assert-AssetMatches $stagedFile $asset
        }
    }

    Copy-Item -LiteralPath $sourceManifestPath -Destination (Join-Path $stagingDirectory "manifest.json")
    Copy-Item -LiteralPath $sourcePhrasePath -Destination (Join-Path $stagingDirectory "classroom-phrases.json")
    Copy-Item -LiteralPath $sourceLicensesPath -Destination (Join-Path $stagingDirectory "licenses") -Recurse
    Test-ModelDirectory $stagingDirectory

    if (Test-Path -LiteralPath $OutputDirectory) {
        if (-not (Test-Path -LiteralPath $OutputDirectory -PathType Container)) {
            throw "The translation model output path exists as a file: $OutputDirectory"
        }
        Move-Item -LiteralPath $OutputDirectory -Destination $backupDirectory
        $backupCreated = $true
    }

    try {
        Move-Item -LiteralPath $stagingDirectory -Destination $OutputDirectory
        Test-ModelDirectory $OutputDirectory
    }
    catch {
        if ($backupCreated) {
            if (Test-Path -LiteralPath $OutputDirectory) {
                Remove-Item -LiteralPath $OutputDirectory -Recurse -Force -ErrorAction SilentlyContinue
            }
            if (-not (Test-Path -LiteralPath $OutputDirectory) -and (Test-Path -LiteralPath $backupDirectory)) {
                Move-Item -LiteralPath $backupDirectory -Destination $OutputDirectory
                $backupCreated = $false
            }
        }
        throw
    }

    if ($backupCreated) {
        $resolvedParent = (Resolve-Path -LiteralPath $parentDirectory).Path.TrimEnd('\') + '\'
        $resolvedBackup = (Resolve-Path -LiteralPath $backupDirectory).Path
        if (-not $resolvedBackup.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
            throw "The translation package backup escaped its expected parent directory."
        }
        Remove-Item -LiteralPath $resolvedBackup -Recurse -Force
        $backupCreated = $false
    }
}
finally {
    if (Test-Path -LiteralPath $stagingDirectory -PathType Container) {
        $resolvedParent = (Resolve-Path -LiteralPath $parentDirectory).Path.TrimEnd('\') + '\'
        $resolvedStaging = (Resolve-Path -LiteralPath $stagingDirectory).Path
        if (-not $resolvedStaging.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
            throw "The translation package staging directory escaped its expected parent directory."
        }
        Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
    }
}

Test-ModelDirectory $OutputDirectory
Write-Output "Verified offline translation models and package notices are ready at $OutputDirectory"
