[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$InstallerPath,
    [string]$PreviousInstallerPath = ""
)

$ErrorActionPreference = "Stop"
$installerPath = (Resolve-Path -LiteralPath $InstallerPath).Path
$firstInstallerPath = $installerPath
if (-not [string]::IsNullOrWhiteSpace($PreviousInstallerPath)) {
    $firstInstallerPath = (Resolve-Path -LiteralPath $PreviousInstallerPath).Path
}
$testId = [Guid]::NewGuid().ToString("N")
$sandboxRoot = [System.IO.Path]::GetFullPath((Join-Path ([System.IO.Path]::GetTempPath()) ("WhiteboardInstallerTest-" + $testId)))
$temporaryRoot = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $sandboxRoot.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "安装测试目录超出系统临时目录范围。"
}
$installRoot = Join-Path $sandboxRoot "Application"
$programsRoot = [Environment]::GetFolderPath([Environment+SpecialFolder]::Programs)
$shortcutPath = Join-Path $programsRoot "Whiteboard\Whiteboard.lnk"
$uninstallKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{C904ECF1-7335-4E37-9A49-8254AD88269F}_is1"
$associationKeyPath = "HKCU:\Software\Classes\.wboard"
$expectedAssociation = "ltpara.Whiteboard.Courseware"
$associationProgIdPath = "HKCU:\Software\Classes\$expectedAssociation"
$capabilitiesKeyPath = "HKCU:\Software\ltpara\Whiteboard\Capabilities"
$installerBackupKeyPath = "HKCU:\Software\ltpara\Whiteboard\Installer"
$previousAssociationKeyExists = Test-Path -LiteralPath $associationKeyPath
$previousAssociationExists = $false
$previousAssociation = $null
if ($previousAssociationKeyExists) {
    $previousAssociationKey = Get-Item -LiteralPath $associationKeyPath
    $previousAssociationExists = $previousAssociationKey.GetValueNames() -contains ""
    if ($previousAssociationExists) {
        $previousAssociation = $previousAssociationKey.GetValue("", $null,
            [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    }
}
$protectedPaths = @($uninstallKeyPath, $shortcutPath, $associationProgIdPath,
    $capabilitiesKeyPath, $installerBackupKeyPath)
$existingPaths = @($protectedPaths | Where-Object { Test-Path -LiteralPath $_ })
$registeredApplicationsKey = Get-Item -LiteralPath "HKCU:\Software\RegisteredApplications" -ErrorAction SilentlyContinue
$whiteboardRegistrationExists = $registeredApplicationsKey -and
    ($registeredApplicationsKey.GetValueNames() -contains "ltpara Whiteboard")
if ($existingPaths.Count -gt 0 -or $whiteboardRegistrationExists) {
    $conflicts = @($existingPaths)
    if ($whiteboardRegistrationExists) { $conflicts += "HKCU:\Software\RegisteredApplications\ltpara Whiteboard" }
    throw "为保护现有安装，安装测试已停止。请先卸载现有版本或移除冲突注册项：$($conflicts -join '; ')"
}
$associationChanged = $false
$installerLog = Join-Path $sandboxRoot "installer.log"

New-Item -ItemType Directory -Path $sandboxRoot -Force | Out-Null
$installSucceeded = $false
try {
    $installArguments = @(
        "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-",
        "/DIR=$installRoot", "/TASKS=associate", "/LOG=$installerLog"
    )
    $installProcess = Start-Process -FilePath $firstInstallerPath -ArgumentList $installArguments `
        -PassThru -Wait -WindowStyle Hidden
    if ($installProcess.ExitCode -ne 0) { throw "静默安装失败，退出代码：$($installProcess.ExitCode)" }

    $associationChanged = $true
    $backupBeforeUpgrade = Get-ItemProperty -LiteralPath $installerBackupKeyPath
    $upgradeProcess = Start-Process -FilePath $installerPath -ArgumentList $installArguments `
        -PassThru -Wait -WindowStyle Hidden
    if ($upgradeProcess.ExitCode -ne 0) { throw "覆盖安装失败，退出代码：$($upgradeProcess.ExitCode)" }
    $backupAfterUpgrade = Get-ItemProperty -LiteralPath $installerBackupKeyPath
    foreach ($name in @("PreviousWboardKeyExists", "PreviousWboardAssociationExists", "PreviousWboardAssociation")) {
        if ($backupAfterUpgrade.$name -ne $backupBeforeUpgrade.$name) {
            throw "覆盖安装修改了原文件关联备份：$name"
        }
    }

    foreach ($requiredFile in @("Whiteboard.App.exe", "Whiteboard.Core.dll", "README.md", "快速开始.md", "unins000.exe")) {
        if (-not (Test-Path -LiteralPath (Join-Path $installRoot $requiredFile) -PathType Leaf)) {
            throw "安装目录缺少必要文件：$requiredFile"
        }
    }
    if (-not (Test-Path -LiteralPath $shortcutPath -PathType Leaf)) {
        throw "安装程序没有创建开始菜单快捷方式。"
    }
    if (-not (Test-Path -LiteralPath $uninstallKeyPath)) {
        throw "安装程序没有注册当前用户的卸载入口。"
    }
    if (-not (Test-Path -LiteralPath $associationKeyPath) -or
        (Get-Item -LiteralPath $associationKeyPath).GetValue("") -ne $expectedAssociation) {
        throw "安装程序没有注册所选的 .wboard 文件关联。"
    }
    $associationCommandPath = "HKCU:\Software\Classes\ltpara.Whiteboard.Courseware\shell\open\command"
    $expectedOpenCommand = '"' + (Join-Path $installRoot "Whiteboard.App.exe") + '" "%1"'
    if (-not (Test-Path -LiteralPath $associationCommandPath) -or
        (Get-Item -LiteralPath $associationCommandPath).GetValue("") -ne $expectedOpenCommand) {
        throw "文件关联没有把课件路径传递给应用程序。"
    }
    $associationChanged = $true
    $installSucceeded = $true
}
finally {
    $uninstallerPath = Join-Path $installRoot "unins000.exe"
    if (Test-Path -LiteralPath $uninstallerPath -PathType Leaf) {
        $uninstallProcess = Start-Process -FilePath $uninstallerPath `
            -ArgumentList @("/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART") `
            -PassThru -Wait -WindowStyle Hidden
        if ($uninstallProcess.ExitCode -ne 0) {
            throw "测试卸载失败，退出代码：$($uninstallProcess.ExitCode)；测试目录保留在 $sandboxRoot"
        }
    }

    if (-not (Test-Path -LiteralPath $installRoot) -and
        -not (Test-Path -LiteralPath $shortcutPath) -and
        -not (Test-Path -LiteralPath $uninstallKeyPath)) {
        if ($associationChanged) {
            $restoredAssociationExists = Test-Path -LiteralPath $associationKeyPath
            $restoredAssociation = $null
            $restoredAssociationValueExists = $false
            if ($restoredAssociationExists) {
                $restoredAssociationKey = Get-Item -LiteralPath $associationKeyPath
                $restoredAssociationValueExists = $restoredAssociationKey.GetValueNames() -contains ""
                if ($restoredAssociationValueExists) {
                    $restoredAssociation = $restoredAssociationKey.GetValue("", $null,
                        [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                }
            }
            if ($restoredAssociationExists -ne $previousAssociationKeyExists -or
                $restoredAssociationValueExists -ne $previousAssociationExists -or
                $restoredAssociation -ne $previousAssociation) {
                throw "卸载后没有恢复安装前的 .wboard 文件关联；测试目录保留在 $sandboxRoot"
            }
        }
        if (Test-Path -LiteralPath $sandboxRoot) {
            Remove-Item -LiteralPath $sandboxRoot -Recurse -Force
        }
    }
    elseif ($installSucceeded) {
        throw "静默卸载后仍有程序文件、快捷方式或卸载注册项；测试目录保留在 $sandboxRoot"
    }
}

Write-Output "安装、覆盖安装、关联备份保留、文件部署、开始菜单入口、卸载注册和静默卸载验证通过。"
