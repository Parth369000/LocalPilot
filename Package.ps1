[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Built,[Parameter(Mandatory=$true)][string]$OutFolder,
      [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version='0.9.0')
# Make the ready-to-run ZIP from a fresh "Build.ps1 -Flavor Offline" output. No network or app launch.
# Only listed files go in, so test reports, pictures and preferences can never be shared by accident.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$Built=(Resolve-Path -LiteralPath $Built).Path
$OutFolder=(Resolve-Path -LiteralPath $OutFolder).Path
$name="LocalPilot-$Version-windows-x64"
$zip=Join-Path $OutFolder "$name.zip"
if(Test-Path -LiteralPath $zip){throw "Existing package protected: $zip"}
$lock=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'runtime.lock')
if($lock.Count -ne 69){throw 'Incomplete runtime.lock'}
$sums=New-Object Collections.Generic.List[string]
$entries=New-Object Collections.Generic.List[object]
foreach($line in $lock){
    $digest,$relative=$line -split '  ',2
    if($relative.Contains('..')){throw 'Invalid relative path'}
    $file=Join-Path $Built $relative
    if((Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash -ne $digest){throw "Dependency mismatch $relative. Do not share this output."}
    $entries.Add(@($file,$relative));$sums.Add("$digest  $relative")
}
$own=@('LocalPilot.exe','Speech/Voice.exe','Language/Match.exe') | ForEach-Object { ,@((Join-Path $Built $_),$_) }
$own+=@('START-HERE.txt','THIRD-PARTY.txt','LICENSE') | ForEach-Object { ,@((Join-Path $PSScriptRoot $_),$_) }
foreach($entry in $own){
    $entries.Add($entry)
    $sums.Add((Get-FileHash -Algorithm SHA256 -LiteralPath $entry[0]).Hash.ToLowerInvariant()+'  '+$entry[1])
}
$out=[IO.Compression.ZipFile]::Open($zip,'Create')
try{
    foreach($entry in $entries){
        # Models barely shrink, so they are stored as they are.
        $level=if($entry[1] -match '\.(gguf|onnx)$'){'NoCompression'}else{'Optimal'}
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($out,$entry[0],"$name/$($entry[1])",$level)
    }
    $writer=New-Object IO.StreamWriter($out.CreateEntry("$name/SHA256SUMS.txt").Open())
    try{$writer.Write(($sums -join "`n")+"`n")}finally{$writer.Dispose()}
}finally{$out.Dispose()}
$hash=(Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$zip.sha256","$hash  $name.zip`n")
Write-Output "Packed $($entries.Count+1) files into $zip"
Write-Output "SHA-256 $hash"
