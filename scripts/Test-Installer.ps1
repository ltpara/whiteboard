[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$InstallerPath
)

$ErrorActionPreference = "Stop"
$installerPath = (Resolve-Path -LiteralPath $InstallerPath).Path
$testId = [Guid]::NewGuid().ToString("N")
$sandboxRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("WhiteboardInstallerTest-" + $testId)
$installRoot = Join-Path $sandboxRoot "Application"
$programsRoot = [Environment]::GetFolderPath([Environment+SpecialFolder]::Programs)
$shortcutPath = Join-Path $programsRoot "Whiteboard\Whiteboard.lnk"
$uninstallKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{C904ECF1-7335-4E37-9A49-8254AD88269F}_is1"
$associationKeyPath = "HKCU:\Software\Classes\.wboard"
$expectedAssociation = "ltpara.Whiteboard.Courseware"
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
$associationChanged = $false
$installerLog = Join-Path $sandboxRoot "installer.log"

New-Item -ItemType Directory -Path $sandboxRoot -Force | Out-Null
$installSucceeded = $false
try {
    $installArguments = @(
        "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-", "/NOICONS",
        "/DIR=$installRoot", "/TASKS=associate", "/LOG=$installerLog"
    )
    $installProcess = Start-Process -FilePath $installerPath -ArgumentList $installArguments -PassThru -Wait
    if ($installProcess.ExitCode -ne 0) { throw "静默安装失败，退出代码：$($installProcess.ExitCode)" }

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
            -ArgumentList @("/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART") -PassThru -Wait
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

Write-Output "安装、文件部署、开始菜单入口、卸载注册和静默卸载验证通过。"
