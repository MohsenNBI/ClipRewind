$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
& .\build.ps1 test
$v=[Reflection.AssemblyName]::GetAssemblyName("$PSScriptRoot\bin\ClipRewind.exe").Version
$version=$v.ToString($(if($v.Revision){4}elseif($v.Build){3}else{2}))
Copy-Item bin\ClipRewind.exe,bin\Gesture.dll .. -Force
Copy-Item icon.ico ..\ClipRewind.ico -Force
Copy-Item -Recurse -Force Fonts ..\
Set-Location ..
$zip="../ClipRewind-$version.zip"
tar.exe -a -cf $zip ClipRewind.exe Gesture.dll Guide.txt ClipRewind.ico Fonts Source/build.ps1 Source/release.ps1 Source/Nava.cs Source/Updates.cs Source/Timeline.cs Source/Privacy.cs Source/TrayHost.cs Source/gesture.rs Source/Fonts
if($LASTEXITCODE){throw 'Packaging failed'}
Write-Host "Tag v$version | Asset ClipRewind-$version.zip"
