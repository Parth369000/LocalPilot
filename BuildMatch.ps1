param([Parameter(Mandatory=$true)][string]$Bundle)
$ErrorActionPreference='Stop'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs=@('Microsoft.ML.OnnxRuntime','System.Memory','System.Buffers','System.Runtime.CompilerServices.Unsafe','System.Numerics.Vectors')|ForEach-Object {"/reference:$Bundle\Language\$_.dll"}
& $compiler /nologo /codepage:65001 /optimize+ /target:exe /platform:x64 /reference:System.Web.Extensions.dll /reference:netstandard.dll @refs "/out:$Bundle\Language\Match.exe" "$PSScriptRoot\Match.cs"
if ($LASTEXITCODE) {throw 'Local matcher failed to compile.'}
