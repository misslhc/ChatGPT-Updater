param([ValidateSet("app","online","test")]$Target="app")
$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$refs = @('System.dll','System.Core.dll','System.Xml.dll','System.Xml.Linq.dll','System.Web.Extensions.dll','System.IO.Compression.dll','Microsoft.CSharp.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')
$flags = @('/nologo','/utf8output','/codepage:65001','/optimize+','/platform:anycpu','/warn:4')
foreach($ref in $refs) { $flags += "/reference:$fx\$ref" }
foreach($dir in @('dist','work')) { if (!(Test-Path -LiteralPath $dir)){New-Item -Type Directory -Path $dir | Out-Null} }
if ($Target -eq "online") {
  & "$fx\csc.exe" @flags /out:work\Online.exe src\Release.cs src\Store.cs src\RetailLinks.cs src\Install.cs src\InstallDisk.cs src\VolumeDeployment.cs tests\Online.cs
} else {
  & "$PSScriptRoot\icon.ps1"
  $flags += @('/resource:src\Main.xaml,Main.xaml','/resource:src\Reminder.xaml,Reminder.xaml','/resource:work\App.png,App.png','/win32icon:work\App.ico','/win32manifest:src\app.manifest')
  if ($Target -eq "app") {
    & "$fx\csc.exe" @flags /target:winexe /out:dist\ChatGPT-Updater.exe src\*.cs
  } else {
    & "$fx\csc.exe" @flags /target:exe /main:Updater.Tests /out:work\Tests.exe src\*.cs tests\Tests.cs
  }
}
if ($LASTEXITCODE -ne 0) { throw "Compile failed." }
