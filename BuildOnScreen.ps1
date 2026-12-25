# Compiles the on-screen action check next to LocalPilot Next. Building does not run it.
param([ValidatePattern('^[a-z]{1,12}$')][string]$Slot='next')
$ErrorActionPreference='Stop'
$bundle=Join-Path $PSScriptRoot "out\LocalPilot.$Slot"
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('UIAutomationClient','UIAutomationTypes','UIAutomationProvider','WindowsBase','System.Speech','PresentationCore','PresentationFramework') | ForEach-Object { "/reference:$fx\WPF\$_.dll" }
$refs+=@('Windows.Foundation','Windows.Graphics','Windows.Media','Windows.Storage','Windows.Globalization') | ForEach-Object { "/reference:$env:WINDIR\System32\WinMetadata\$_.winmd" }
$src=(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Source'),(Join-Path $PSScriptRoot 'Tests') -Filter '*.cs').FullName
& "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /define:LOCAL_ONLY /main:LocalPilot.ActionRoutes /reference:Microsoft.CSharp.dll /reference:netstandard.dll "/reference:$bundle\NAudio.Core.dll" "/reference:$bundle\NAudio.WinMM.dll" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.Runtime.dll /reference:System.Runtime.WindowsRuntime.dll /reference:System.Xaml.dll /reference:System.Runtime.InteropServices.WindowsRuntime.dll @refs "/out:$bundle\OnScreen.exe" "/resource:$PSScriptRoot\Source\Pilot.xaml,Pilot.xaml" "/resource:$PSScriptRoot\Source\Bar.xaml,Bar.xaml" @src
if($LASTEXITCODE){throw 'Compilation failed.'}
