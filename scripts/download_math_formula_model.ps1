param(
    [string]$TargetDir = (Join-Path $env:LOCALAPPDATA "ltpara\Whiteboard\Models\MathFormula\pix2text-mfr-1.5"),
    [string]$Proxy = ""
)

$ErrorActionPreference = "Stop"

New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null

$repoBase = "https://huggingface.co/breezedeus/pix2text-mfr-1.5/resolve/main"
$files = @(
    @{ Name = "config.json";              MinBytes = 500 },
    @{ Name = "generation_config.json";   MinBytes = 100 },
    @{ Name = "preprocessor_config.json"; MinBytes = 200 },
    @{ Name = "special_tokens_map.json";  MinBytes = 200 },
    @{ Name = "tokenizer_config.json";    MinBytes = 200 },
    @{ Name = "tokenizer.json";           MinBytes = 50000 },
    @{ Name = "decoder_model.onnx";       MinBytes = 25000000 },
    @{ Name = "encoder_model.onnx";       MinBytes = 75000000 }
)

Write-Host "Downloading Pix2Text-MFR 1.5 (FP32 ONNX, ~114 MB) to: $TargetDir"
foreach ($f in $files) {
    $outPath = Join-Path $TargetDir $f.Name
    if ((Test-Path $outPath) -and ((Get-Item $outPath).Length -ge $f.MinBytes)) {
        Write-Host "  [SKIP] $($f.Name) already present ($((Get-Item $outPath).Length) bytes)"
        continue
    }

    $url = "$repoBase/$($f.Name)"
    Write-Host "  [GET ] $($f.Name) ..."
    $curlArgs = @("-L", "--retry", "3", "--fail", "-o", $outPath)
    if (-not [string]::IsNullOrWhiteSpace($Proxy)) {
        $curlArgs += @("--proxy", $Proxy)
    }
    $curlArgs += $url

    & curl.exe @curlArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to download $($f.Name) from $url (exit code $LASTEXITCODE)"
    }

    $size = (Get-Item $outPath).Length
    if ($size -lt $f.MinBytes) {
        throw "Downloaded file $($f.Name) is unexpectedly small ($size bytes)"
    }
    Write-Host "  [OK  ] $($f.Name) ($size bytes)"
}

Write-Host "Pix2Text-MFR 1.5 offline math formula model is ready at: $TargetDir"
