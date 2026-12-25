[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$RuntimeRoot,[switch]$Recompile,
      [ValidateSet('Standard','Candidate','Fixtures','Offline','Next')][string]$Flavor='Standard',
      [string]$ModelRoot,
      # Builds Next into its own folder, so a running copy is never touched.
      [ValidatePattern('^[a-z]{1,12}$')][string]$Slot)
# Build from the user's local, trusted 0.7 dependency bundle. No network or app launch.
$ErrorActionPreference='Stop'
$RuntimeRoot=(Resolve-Path -LiteralPath $RuntimeRoot).Path
$bundle=Join-Path $PSScriptRoot 'out\LocalPilot'
if($Flavor -eq 'Candidate'){$bundle+='.automation'}
if($Flavor -eq 'Fixtures'){$bundle+='.fixtures'}
if($Flavor -eq 'Offline'){$bundle+='.offline'}
if($Flavor -eq 'Next'){
    if(!$ModelRoot){throw 'Next needs -ModelRoot, the local folder with the larger models.'}
    $ModelRoot=(Resolve-Path -LiteralPath $ModelRoot).Path
    $bundle+='.'+$(if($Slot){$Slot}else{'next'})
}
$reuse=Test-Path -LiteralPath $bundle
if($reuse -and !$Recompile){
    throw "Existing output protected: $bundle. Use -Recompile only for an unused output."
}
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
    if(!$reuse){
        New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
        Copy-Item -LiteralPath $entry.File -Destination $dest
    }
    if((Get-FileHash -Algorithm SHA256 -LiteralPath $dest).Hash -ne $entry.Digest){throw "Dependency mismatch $($entry.Relative). Do not use this output."}
}
if($Flavor -eq 'Next'){
    # The larger models are hard links to ModelRoot, so they use no extra disk space. Never edit them in place.
    $models=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'models.lock')
    if($models.Count -ne 30){throw 'Incomplete models.lock'}
    foreach($line in $models){
        if($line -notmatch '^([a-f0-9]{64})  ((?:Brain/next|Speech/Models/en-next)/[\w.-]+)  ([\w.-]+/[\w.-]+)$' -or $line.Contains('..')){throw 'Invalid models.lock entry'}
        $digest=$Matches[1];$dest=Join-Path $bundle $Matches[2];$from=Join-Path $ModelRoot $Matches[3]
        if(!(Test-Path -LiteralPath $dest)){
            if(!(Test-Path -LiteralPath $from -PathType Leaf)){throw "Missing model file $from"}
            New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
            New-Item -ItemType HardLink -Path $dest -Target $from | Out-Null
        }
        if((Get-FileHash -Algorithm SHA256 -LiteralPath $dest).Hash -ne $digest){throw "Model mismatch $dest. Do not use this output."}
    }
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'THIRD-PARTY.txt') -Destination $bundle
& (Join-Path $PSScriptRoot 'BuildVoice.ps1') -Bundle $bundle
& (Join-Path $PSScriptRoot 'BuildMatch.ps1') -Bundle $bundle
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('UIAutomationClient','UIAutomationTypes','WindowsBase','System.Speech','PresentationCore','PresentationFramework') | ForEach-Object { "/reference:$fx\WPF\$_.dll" }
$refs+=@('Windows.Foundation','Windows.Graphics','Windows.Media','Windows.Storage','Windows.Globalization') | ForEach-Object { "/reference:$env:WINDIR\System32\WinMetadata\$_.winmd" }
$src=(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Source') -Filter '*.cs').FullName
if($Flavor -eq 'Offline' -or $Flavor -eq 'Next'){$refs+='/define:LOCAL_ONLY'}
if($Flavor -eq 'Fixtures'){
    # Dialog automation and synthetic platform adapters belong only in the fixture executable.
    $src+=(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Tests') -Filter '*.cs').FullName
    $refs+="/reference:$fx\WPF\UIAutomationProvider.dll"
    $refs+='/main:LocalPilot.RouteTests'
}
& "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /reference:Microsoft.CSharp.dll /reference:netstandard.dll "/reference:$bundle\NAudio.Core.dll" "/reference:$bundle\NAudio.WinMM.dll" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.Runtime.dll /reference:System.Runtime.WindowsRuntime.dll /reference:System.Xaml.dll /reference:System.Runtime.InteropServices.WindowsRuntime.dll @refs "/out:$bundle\LocalPilot.exe" "/resource:$PSScriptRoot\Source\Pilot.xaml,Pilot.xaml" "/resource:$PSScriptRoot\Source\Bar.xaml,Bar.xaml" "/win32icon:$PSScriptRoot\Source\pilot.ico" @src
if ($LASTEXITCODE) { throw 'Compilation failed.' }
Write-Output "Built $bundle\LocalPilot.exe"

