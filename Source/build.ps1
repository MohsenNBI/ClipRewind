$ErrorActionPreference='Stop'

Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force bin | Out-Null
New-Item -ItemType Directory -Force bin\Fonts | Out-Null
Copy-Item Fonts\* bin\Fonts -Force
rustc -O --crate-type cdylib -C target-feature=+crt-static gesture.rs -o bin\Gesture.dll
if($LASTEXITCODE){throw 'rustc'}
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /optimize+ /platform:x64 /out:bin\IconBuilder.exe /define:ICON_BUILD /target:exe /codepage:65001 /lib:"$fx\WPF" /r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Security.dll,System.Net.Http.dll,System.IO.Compression.dll,System.Web.Extensions.dll Nava.cs Updates.cs Timeline.cs Privacy.cs TrayHost.cs
if($LASTEXITCODE){throw 'Icon build'}
& .\bin\IconBuilder.exe --export-icon
if($LASTEXITCODE){throw 'Icon export'}
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /optimize+ /platform:x64 /target:winexe /out:bin\ClipRewind.exe /win32icon:icon.ico /codepage:65001 /lib:"$fx\WPF" /r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Security.dll,System.Net.Http.dll,System.IO.Compression.dll,System.Web.Extensions.dll Nava.cs Updates.cs Timeline.cs Privacy.cs TrayHost.cs
if($LASTEXITCODE){throw 'C#'}
if($args -contains 'test'){
rustc --test gesture.rs -o gesture_test.exe
if($LASTEXITCODE){throw 'Rust test build'}
& .\gesture_test.exe
if($LASTEXITCODE){throw 'Rust test'}
$proc=Start-Process -WindowStyle Hidden .\bin\ClipRewind.exe -ArgumentList '--test' -Wait -PassThru
Get-Content test.log
if($proc.ExitCode){throw 'UI test'}
}






