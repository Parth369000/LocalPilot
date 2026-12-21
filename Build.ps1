[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$RuntimeRoot)
# Build from the user's local, trusted 0.7 dependency bundle. No network or app launch.
$ErrorActionPreference='Stop'
$RuntimeRoot=(Resolve-Path -LiteralPath $RuntimeRoot).Path
$bundle=Join-Path $PSScriptRoot 'out\LocalPilot'
if(Test-Path -LiteralPath $bundle){throw 'Build destination exists. Move the previous out\LocalPilot folder before rebuilding.'}
$files=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'runtime.lock')
if($files.Count -ne 69){throw 'Incomplete runtime.lock'}
$assets=foreach($line in $files){
    if($line -notmatch '^([a-f0-9]{64})  ((?:NAudio[\w.-]+|(?:Speech|Language|Brain)/[\w./-]+))$'){throw 'Invalid runtime.lock entry'}
    $relative=$Matches[2]
    $digest=$Matches[1]
    if($relative.Contains('..')){throw 'Invalid relative path'}
    $asset=Join-Path $RuntimeRoot $relative
    if(!(Test-Path -LiteralPath $asset -PathType Leaf)){throw "Missing dependency $relative"}
    [pscustomobject]@{File=$asset; Relative=$relative; Digest=$digest}
}
foreach($entry in $assets){
    $dest=Join-Path $bundle $entry.Relative
    New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
    Copy-Item -LiteralPath $entry.File -Destination $dest
    if((Get-FileHash -Algorithm SHA256 -LiteralPath $dest).Hash -ne $entry.Digest){throw "Dependency mismatch $($entry.Relative). Do not use this output."}
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'THIRD-PARTY.txt') -Destination $bundle
& (Join-Path $PSScriptRoot 'BuildVoice.ps1') -Bundle $bundle
& (Join-Path $PSScriptRoot 'BuildMatch.ps1') -Bundle $bundle
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('UIAutomationClient','UIAutomationTypes','WindowsBase','System.Speech','PresentationCore','PresentationFramework') | ForEach-Object { "/reference:$fx\WPF\$_.dll" }
$refs+=@('Windows.Foundation','Windows.Graphics','Windows.Media','Windows.Storage','Windows.Globalization') | ForEach-Object { "/reference:$env:WINDIR\System32\WinMetadata\$_.winmd" }
$src=(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Source') -Filter '*.cs').FullName
& "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /reference:Microsoft.CSharp.dll /reference:netstandard.dll "/reference:$bundle\NAudio.Core.dll" "/reference:$bundle\NAudio.WinMM.dll" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.Runtime.dll /reference:System.Runtime.WindowsRuntime.dll /reference:System.Xaml.dll /reference:System.Runtime.InteropServices.WindowsRuntime.dll @refs "/out:$bundle\LocalPilot.exe" "/resource:$PSScriptRoot\Source\Pilot.xaml,Pilot.xaml" @src
if ($LASTEXITCODE) { throw 'Compilation failed.' }
Write-Output "Built $bundle\LocalPilot.exe"

