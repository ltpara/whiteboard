[CmdletBinding()]
param(
    [string]$ModelDirectory = "",
    [string]$OutputPath = ""
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($ModelDirectory)) {
    $ModelDirectory = Join-Path $repositoryRoot ".build\Models\Translation"
}
elseif (-not [System.IO.Path]::IsPathRooted($ModelDirectory)) {
    $ModelDirectory = Join-Path $repositoryRoot $ModelDirectory
}
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $repositoryRoot "artifacts\ClassroomAi-Translation-Models.zip"
}
elseif (-not [System.IO.Path]::IsPathRooted($OutputPath)) {
    $OutputPath = Join-Path $repositoryRoot $OutputPath
}
$ModelDirectory = [System.IO.Path]::GetFullPath($ModelDirectory).TrimEnd('\')
$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)

& (Join-Path $PSScriptRoot "Get-AiTranslationModels.ps1") -OutputDirectory $ModelDirectory -VerifyOnly

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$outputDirectory = Split-Path -Parent $OutputPath
New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null

$stagedOutputPath = $OutputPath + ".staging-" + [Guid]::NewGuid().ToString("N")
$backupOutputPath = $OutputPath + ".backup-" + [Guid]::NewGuid().ToString("N")
$backupCreated = $false
try {
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $ModelDirectory,
        $stagedOutputPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false
    )
    if (Test-Path -LiteralPath $OutputPath -PathType Leaf) {
        Move-Item -LiteralPath $OutputPath -Destination $backupOutputPath -Force
        $backupCreated = $true
    }
    try {
        Move-Item -LiteralPath $stagedOutputPath -Destination $OutputPath -Force
    }
    catch {
        if ($backupCreated -and -not (Test-Path -LiteralPath $OutputPath) -and (Test-Path -LiteralPath $backupOutputPath -PathType Leaf)) {
            Move-Item -LiteralPath $backupOutputPath -Destination $OutputPath -Force
            $backupCreated = $false
        }
        throw
    }
    if ($backupCreated -and (Test-Path -LiteralPath $backupOutputPath -PathType Leaf)) {
        try { Remove-Item -LiteralPath $backupOutputPath -Force }
        catch { Write-Warning "Translation model package created, but could not remove backup: $backupOutputPath" }
    }
}
finally {
    if (Test-Path -LiteralPath $stagedOutputPath -PathType Leaf) {
        Remove-Item -LiteralPath $stagedOutputPath -Force -ErrorAction SilentlyContinue
    }
}
Write-Output "Offline translation model package created at $OutputPath"
