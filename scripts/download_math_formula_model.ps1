param(
    [string]$TargetDir = (Join-Path $env:LOCALAPPDATA "ltpara\Whiteboard\Models\MathFormula\pix2text-mfr-1.5"),
    [string]$Proxy = "",
    [hashtable]$ExpectedSha256 = $null
)

$ErrorActionPreference = "Stop"

$TargetDir = [System.IO.Path]::GetFullPath($TargetDir).TrimEnd('\')
$targetParent = Split-Path -Parent $TargetDir
$targetLeaf = Split-Path -Leaf $TargetDir
New-Item -ItemType Directory -Force -Path $targetParent | Out-Null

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

function Test-MathModelFile([string]$Path, [hashtable]$Spec, [string]$Sha256) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    if ((Get-Item -LiteralPath $Path).Length -lt $Spec.MinBytes) { return $false }
    if (-not [string]::IsNullOrWhiteSpace($Sha256)) {
        return ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ieq $Sha256)
    }
    return $true
}

$curl = Get-Command curl.exe -ErrorAction Stop
$stagingDir = Join-Path $targetParent ($targetLeaf + ".staging-" + [Guid]::NewGuid().ToString("N"))
$backupDir = Join-Path $targetParent ($targetLeaf + ".backup-" + [Guid]::NewGuid().ToString("N"))
$backupCreated = $false

Write-Host "Downloading Pix2Text-MFR 1.5 (FP32 ONNX, ~114 MB) to: $TargetDir"
try {
    New-Item -ItemType Directory -Force -Path $stagingDir | Out-Null

    foreach ($f in $files) {
        $expectedHash = if ($null -ne $ExpectedSha256 -and $ExpectedSha256.ContainsKey($f.Name)) { [string]$ExpectedSha256[$f.Name] } else { "" }
        $existingPath = Join-Path $TargetDir $f.Name
        $stagedPath = Join-Path $stagingDir $f.Name

        if (Test-MathModelFile $existingPath $f $expectedHash) {
            Copy-Item -LiteralPath $existingPath -Destination $stagedPath -Force
            Write-Host "  [SKIP] $($f.Name) already present ($((Get-Item -LiteralPath $stagedPath).Length) bytes)"
            continue
        }

        $url = "$repoBase/$($f.Name)"
        Write-Host "  [GET ] $($f.Name) ..."
        $curlArgs = @("-L", "--retry", "3", "--fail", "--connect-timeout", "30", "-o", $stagedPath)
        if (-not [string]::IsNullOrWhiteSpace($Proxy)) {
            $curlArgs += @("--proxy", $Proxy)
        }
        $curlArgs += $url

        & $curl.Source @curlArgs
        if ($LASTEXITCODE -ne 0) {
            if (Test-Path -LiteralPath $stagedPath -PathType Leaf) { Remove-Item -LiteralPath $stagedPath -Force }
            throw "Failed to download $($f.Name) from $url (exit code $LASTEXITCODE)"
        }

        if (-not (Test-Path -LiteralPath $stagedPath -PathType Leaf)) {
            throw "Downloaded file $($f.Name) is missing."
        }
        $size = (Get-Item -LiteralPath $stagedPath).Length
        if ($size -lt $f.MinBytes) {
            Remove-Item -LiteralPath $stagedPath -Force
            throw "Downloaded file $($f.Name) is unexpectedly small ($size bytes)"
        }
        if (-not [string]::IsNullOrWhiteSpace($expectedHash)) {
            $actualHash = (Get-FileHash -LiteralPath $stagedPath -Algorithm SHA256).Hash
            if ($actualHash -ine $expectedHash) {
                Remove-Item -LiteralPath $stagedPath -Force
                throw "SHA-256 verification failed for $($f.Name) (expected $expectedHash, got $actualHash)"
            }
        }
        Write-Host "  [OK  ] $($f.Name) ($size bytes)"
    }

    if (Test-Path -LiteralPath $TargetDir) {
        Move-Item -LiteralPath $TargetDir -Destination $backupDir
        $backupCreated = $true
    }
    try {
        Move-Item -LiteralPath $stagingDir -Destination $TargetDir
    }
    catch {
        if ($backupCreated -and -not (Test-Path -LiteralPath $TargetDir) -and (Test-Path -LiteralPath $backupDir)) {
            Move-Item -LiteralPath $backupDir -Destination $TargetDir
            $backupCreated = $false
        }
        throw
    }

    if ($backupCreated -and (Test-Path -LiteralPath $backupDir -PathType Container)) {
        try { Remove-Item -LiteralPath $backupDir -Recurse -Force }
        catch { Write-Warning "Math formula model updated, but could not remove backup: $backupDir" }
    }
}
finally {
    if (Test-Path -LiteralPath $stagingDir -PathType Container) {
        Remove-Item -LiteralPath $stagingDir -Recurse -Force
    }
}

Write-Host "Pix2Text-MFR 1.5 offline math formula model is ready at: $TargetDir"
