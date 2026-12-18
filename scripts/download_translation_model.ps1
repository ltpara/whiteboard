param(
    [ValidateSet("Q6_K", "Q4_K_M", "Q8_0")]
    [string]$Quant = "Q6_K",
    [string]$Proxy = ""
)

$ErrorActionPreference = "Stop"

$targetDir = Join-Path $env:LOCALAPPDATA "ltpara\Whiteboard\Models\ClassroomAi\Translator"
New-Item -ItemType Directory -Path $targetDir -Force | Out-Null

$fileName = "HY-MT1.5-1.8B-$Quant.gguf"
$outPath = Join-Path $targetDir $fileName
$url = if ([string]::IsNullOrWhiteSpace($Proxy)) {
    "https://hf-mirror.com/tencent/HY-MT1.5-1.8B-GGUF/resolve/main/$fileName"
} else {
    "https://huggingface.co/tencent/HY-MT1.5-1.8B-GGUF/resolve/main/$fileName"
}

$curlArgs = @("-L", "--fail", "--retry", "3", "--continue-at", "-", "-o", $outPath)
if (-not [string]::IsNullOrWhiteSpace($Proxy)) {
    $curlArgs += @("--proxy", $Proxy)
}
$curlArgs += $url

Write-Host "Downloading Tencent HY-MT1.5-1.8B ($Quant) to $outPath ..."
& curl.exe @curlArgs
if ($LASTEXITCODE -ne 0) {
    throw "Download failed with exit code $LASTEXITCODE. If HuggingFace is unreachable, pass -Proxy http://127.0.0.1:10808"
}

$sizeMB = [math]::Round((Get-Item $outPath).Length / 1MB, 1)
Write-Host "Done! Saved $fileName ($sizeMB MB) to $targetDir"
