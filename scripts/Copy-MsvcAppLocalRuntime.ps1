[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$AppOutputDirectory,
    [string]$RuntimeDirectory = ""
)

$ErrorActionPreference = "Stop"
$AppOutputDirectory = [System.IO.Path]::GetFullPath($AppOutputDirectory)
if (-not (Test-Path -LiteralPath $AppOutputDirectory -PathType Container)) {
    throw "应用输出目录不存在：$AppOutputDirectory"
}

if ([string]::IsNullOrWhiteSpace($RuntimeDirectory)) {
    $visualStudioRoots = @(
        (Join-Path $env:ProgramFiles "Microsoft Visual Studio"),
        (Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio")
    ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_ -PathType Container) }
    if ($visualStudioRoots.Count -eq 0) {
        throw "找不到 Visual Studio x64 C++ Redistributable 源目录。"
    }
    $candidates = @(
        foreach ($visualStudioRoot in $visualStudioRoots) {
            foreach ($instance in (Get-ChildItem -LiteralPath $visualStudioRoot -Directory -Recurse -Depth 1 -ErrorAction SilentlyContinue)) {
                $redistRoot = Join-Path $instance.FullName "VC\Redist\MSVC"
                foreach ($versionDirectory in (Get-ChildItem -LiteralPath $redistRoot -Directory -ErrorAction SilentlyContinue)) {
                    try { $runtimeVersion = [Version]$versionDirectory.Name }
                    catch { continue }
                    $x64Directory = Join-Path $versionDirectory.FullName "x64"
                    foreach ($crtDirectory in (Get-ChildItem -LiteralPath $x64Directory -Directory -Filter "Microsoft.VC*.CRT" -ErrorAction SilentlyContinue)) {
                        [pscustomobject]@{ Version = $runtimeVersion; Path = $crtDirectory.FullName }
                    }
                }
            }
        })
    $candidates = @($candidates | Sort-Object Version -Descending)
    if ($candidates.Count -eq 0) {
        throw "没有安装可用于应用本地部署的 Visual Studio x64 C++ Runtime。"
    }
    $RuntimeDirectory = $candidates[0].Path
}

$RuntimeDirectory = [System.IO.Path]::GetFullPath($RuntimeDirectory)
if (-not (Test-Path -LiteralPath $RuntimeDirectory -PathType Container)) {
    throw "指定的 MSVC Runtime 目录不存在：$RuntimeDirectory"
}
$runtimeFiles = @(Get-ChildItem -LiteralPath $RuntimeDirectory -File | Where-Object { $_.Extension -eq ".dll" })
foreach ($requiredFile in @("vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll")) {
    if (-not ($runtimeFiles.Name -contains $requiredFile)) {
        throw "MSVC Runtime 目录缺少 x64 依赖 $requiredFile：$RuntimeDirectory"
    }
}
foreach ($runtimeFile in $runtimeFiles) {
    Copy-Item -LiteralPath $runtimeFile.FullName -Destination $AppOutputDirectory -Force
}

$noticePath = Join-Path $AppOutputDirectory "VC-REDIST-NOTICE.md"
$notice = @'
# Microsoft Visual C++ Runtime

The x64 Microsoft Visual C++ Runtime DLLs in this directory are app-local redistributable files copied from the installed Visual Studio C++ Redistributable package. They allow the packaged native inference libraries to start on Windows systems that do not already have a compatible Visual C++ 2015–2022 runtime installed. These files are runtime dependencies. They are not required by the portable ClassroomAi.Core contracts.
'@
[System.IO.File]::WriteAllText($noticePath, $notice + [Environment]::NewLine, [System.Text.UTF8Encoding]::new($false))
Write-Output "App-local x64 Microsoft C++ Runtime copied from $RuntimeDirectory"
