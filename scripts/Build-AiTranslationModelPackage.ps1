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
$ModelDirectory = [System.IO.Path]::GetFullPath($ModelDirectory)
$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)

& (Join-Path $PSScriptRoot "Get-AiTranslationModels.ps1") -OutputDirectory $ModelDirectory -VerifyOnly

$outputDirectory = Split-Path -Parent $OutputPath
New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
Compress-Archive -Path (Join-Path $ModelDirectory "*") -DestinationPath $OutputPath -CompressionLevel Optimal -Force
Write-Output "Offline translation model package created at $OutputPath"
