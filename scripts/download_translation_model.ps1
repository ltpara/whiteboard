param(
    [ValidateSet("Q6_K", "Q4_K_M", "Q8_0")]
    [string]$Quant = "Q6_K",
    [string]$Proxy = "",
    [string]$ExpectedSha256 = ""
)

$ErrorActionPreference = "Stop"

$targetDir = [System.IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA "ltpara\Whiteboard\Models\ClassroomAi\Translator")).TrimEnd('\')
New-Item -ItemType Directory -Path $targetDir -Force | Out-Null

$fileName = "HY-MT1.5-1.8B-$Quant.gguf"
$outPath = Join-Path $targetDir $fileName
$stagingPath = Join-Path $targetDir ($fileName + ".staging-" + [Guid]::NewGuid().ToString("N"))
$backupPath = Join-Path $targetDir ($fileName + ".backup-" + [Guid]::NewGuid().ToString("N"))
$url = if ([string]::IsNullOrWhiteSpace($Proxy)) {
    "https://hf-mirror.com/tencent/HY-MT1.5-1.8B-GGUF/resolve/main/$fileName"
} else {
    "https://huggingface.co/tencent/HY-MT1.5-1.8B-GGUF/resolve/main/$fileName"
}

if (-not [string]::IsNullOrWhiteSpace($ExpectedSha256) -and (Test-Path -LiteralPath $outPath -PathType Leaf)) {
    $existingHash = (Get-FileHash -LiteralPath $outPath -Algorithm SHA256).Hash
    if ($existingHash -ieq $ExpectedSha256) {
        $existingSizeMB = [math]::Round((Get-Item -LiteralPath $outPath).Length / 1MB, 1)
        Write-Host "Already verified $fileName ($existingSizeMB MB) at $targetDir"
        return
    }
}

$curl = Get-Command curl.exe -ErrorAction Stop
$curlArgs = @("-L", "--fail", "--retry", "3", "--connect-timeout", "30", "-o", $stagingPath)
if (-not [string]::IsNullOrWhiteSpace($Proxy)) {
    $curlArgs += @("--proxy", $Proxy)
}
$curlArgs += $url

$backupCreated = $false
try {
    Write-Host "Downloading Tencent HY-MT1.5-1.8B ($Quant) to $outPath ..."
    & $curl.Source @curlArgs
    if ($LASTEXITCODE -ne 0) {
        if (Test-Path -LiteralPath $stagingPath -PathType Leaf) { Remove-Item -LiteralPath $stagingPath -Force }
        throw "Download failed with exit code $LASTEXITCODE. If HuggingFace is unreachable, pass -Proxy http://127.0.0.1:10808"
    }

    if (-not (Test-Path -LiteralPath $stagingPath -PathType Leaf) -or (Get-Item -LiteralPath $stagingPath).Length -le 0) {
        if (Test-Path -LiteralPath $stagingPath -PathType Leaf) { Remove-Item -LiteralPath $stagingPath -Force }
        throw "Downloaded model file is missing or empty: $fileName"
    }

    if (-not [string]::IsNullOrWhiteSpace($ExpectedSha256)) {
        $actualHash = (Get-FileHash -LiteralPath $stagingPath -Algorithm SHA256).Hash
        if ($actualHash -ine $ExpectedSha256) {
            Remove-Item -LiteralPath $stagingPath -Force
            throw "SHA-256 verification failed for $fileName (expected $ExpectedSha256, got $actualHash)."
        }
    }

    if (Test-Path -LiteralPath $outPath -PathType Leaf) {
        Move-Item -LiteralPath $outPath -Destination $backupPath -Force
        $backupCreated = $true
    }
    try {
        Move-Item -LiteralPath $stagingPath -Destination $outPath -Force
    }
    catch {
        if ($backupCreated -and -not (Test-Path -LiteralPath $outPath) -and (Test-Path -LiteralPath $backupPath -PathType Leaf)) {
            Move-Item -LiteralPath $backupPath -Destination $outPath -Force
            $backupCreated = $false
        }
        throw
    }

    if ($backupCreated -and (Test-Path -LiteralPath $backupPath -PathType Leaf)) {
        try { Remove-Item -LiteralPath $backupPath -Force }
        catch { Write-Warning "Saved new model, but could not delete backup: $backupPath" }
    }
}
finally {
    if (Test-Path -LiteralPath $stagingPath -PathType Leaf) {
        Remove-Item -LiteralPath $stagingPath -Force
    }
}

$sizeMB = [math]::Round((Get-Item -LiteralPath $outPath).Length / 1MB, 1)
Write-Host "Done! Saved $fileName ($sizeMB MB) to $targetDir"
