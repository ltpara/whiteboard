#Requires -Version 5.1
# Use Windows PowerShell for the built-in WinRT projection. Silent, one second per color.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null=[Windows.Media.Editing.MediaComposition,Windows.Media.Editing,ContentType=WindowsRuntime]
$null=[Windows.Media.Editing.MediaClip,Windows.Media.Editing,ContentType=WindowsRuntime]

$null=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
$null=[Windows.Media.MediaProperties.MediaEncodingProfile,Windows.Media.MediaProperties,ContentType=WindowsRuntime]
$null=[Windows.Media.Transcoding.TranscodeFailureReason,Windows.Media.Transcoding,ContentType=WindowsRuntime]
$async=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 }
$method = $async | Where-Object {$_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'} | Select-Object -First 1
$progress = $async | Where-Object {$_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperationWithProgress`2'} | Select-Object -First 1
$composition = New-Object Windows.Media.Editing.MediaComposition
foreach ($color in @('Red','Green','Blue','Yellow','Magenta')) {
 $rgb = [Windows.UI.Colors,Windows.UI,ContentType=WindowsRuntime]::$color
 $clip = [Windows.Media.Editing.MediaClip]::CreateFromColor($rgb,[TimeSpan]::FromSeconds(1))
 [System.Collections.Generic.ICollection[Windows.Media.Editing.MediaClip]].GetMethod("Add").Invoke($composition.Clips,@($clip))
}
$output = Join-Path (Split-Path $PSScriptRoot) '.build'
[void][IO.Directory]::CreateDirectory($output)
$path = Join-Path $output 'video-colors.mp4'
[IO.File]::WriteAllBytes($path,[byte[]]@())
$op=[Windows.Storage.StorageFile]::GetFileFromPathAsync($path)
$file=$method.MakeGenericMethod([Windows.Storage.StorageFile]).Invoke($null,@($op)).GetAwaiter().GetResult()
$profile=[Windows.Media.MediaProperties.MediaEncodingProfile]::CreateMp4('Vga')
$profile.Audio=$null
$profile.Video.Width=320
$profile.Video.Height=180
$render=$composition.RenderToFileAsync($file,'Precise',$profile)
$result = $progress.MakeGenericMethod([Windows.Media.Transcoding.TranscodeFailureReason],[double]).Invoke($null,@($render)).GetAwaiter().GetResult()
if ($result -ne 'None') { throw "Video generation failed: $result" }
Get-Item $path | Select-Object Name,Length
