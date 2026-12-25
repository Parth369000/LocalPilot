param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location -LiteralPath $root
$fail = 0
$warn = 0
function Pass([string]$name){ Write-Output "PASS  $name" }
function Fail([string]$name){ Write-Output "FAIL  $name"; $script:fail++ }
function Warn([string]$name){ Write-Output "WARN  $name"; $script:warn++ }

Write-Output 'LocalPilot guard check (read-only, static/best-effort).'
Write-Output 'This checks a few enforceable/project rules; it does not prove runtime safety.'

# Required guard/docs files
foreach($f in 'AGENTS.md','runtime.lock','Build.ps1','BuildVoice.ps1','BuildMatch.ps1','.gitignore','README.md','TEST-PLAN.md','OFFLINE-RESULTS.md'){
  if(Test-Path -LiteralPath (Join-Path $root $f)){ Pass "Present: $f" } else { Fail "Missing: $f" }
}

# Build safeguards (enforceable when Build.ps1 is used)
$build = Get-Content -Raw -LiteralPath (Join-Path $root 'Build.ps1')
foreach($needle in @('runtime.lock','SHA256','Recompile','Existing output protected')){
  if($build.Contains($needle)){ Pass "Build.ps1 contains '$needle'" } else { Fail "Build.ps1 missing expected safeguard '$needle'" }
}
if($build -match '(?i)Mandatory\s*=\s*\$true' -and $build -match '\$RuntimeRoot'){ Pass 'Build.ps1 requires explicit RuntimeRoot parameter' } else { Fail 'Build.ps1 missing explicit RuntimeRoot parameter safeguard' }
if($build -match '(?m)^\s*if\(\$files\.Count -ne 69\)\{throw'){ Pass 'Build.ps1 enforces runtime.lock count (69)' } else { Warn 'Build.ps1 runtime.lock count check not found in expected form' }
if($build -match 'Get-FileHash\s+-Algorithm\s+SHA256'){ Pass 'Build.ps1 verifies SHA-256 hashes' } else { Fail 'Build.ps1 missing SHA-256 verification' }

# No obvious download/network/persistence patterns in project scripts/source (best-effort)
$scan = @()
$scan += Get-ChildItem -LiteralPath (Join-Path $root 'Source') -Filter *.cs -File
$scan += Get-ChildItem -LiteralPath $root -File | Where-Object { $_.Extension -in '.ps1','.cmd','.bat','.cs' -and $_.Name -ne 'Guard.ps1' }
$bad = @(
  'Invoke-WebRequest','Invoke-RestMethod','Start-BitsTransfer','curl.exe','wget',
  'System.Net.WebClient','System.Net.Http.HttpClient','DownloadFile','DownloadString',
  'System.Net.Sockets','TcpClient','UdpClient','FtpWebRequest',
  'HKLM:\','HKCU:\Software\Microsoft\Windows\CurrentVersion\Run','schtasks','New-Service','Set-Service','reg add','Restart-Computer'
)
$hits = @()
foreach($file in $scan){
  $text = Get-Content -Raw -LiteralPath $file.FullName
  foreach($pattern in $bad){
    if($text.IndexOf($pattern, [System.StringComparison]::OrdinalIgnoreCase) -ge 0){
      $hits += "{0}: {1}" -f $file.Name, $pattern
    }
  }
}
if($hits.Count -eq 0){ Pass 'No obvious download/network/persistence patterns found in Source/*.cs and project scripts' }
else {
  Fail 'Suspicious pattern(s) found (review intentionally):'
  $hits | Select-Object -Unique | ForEach-Object { Write-Output "  $_" }
}

# The larger local model may only be reached on this PC
if($build -match '\$models\.Count -ne 30\)\{throw'){ Pass 'Build.ps1 enforces models.lock count (30)' } else { Fail 'Build.ps1 models.lock count check not found' }
$web = @($scan | Where-Object { (Get-Content -Raw -LiteralPath $_.FullName) -match 'WebRequest|HttpClient|WebSocket' } | ForEach-Object { $_.Name })
$thinker = Get-Content -Raw -LiteralPath (Join-Path $root 'Source\Thinker.cs')
if(($web -join ',') -eq 'Thinker.cs' -and ([regex]::Matches($thinker,'WebRequest\.Create\(')).Count -eq 1 -and $thinker.Contains('WebRequest.Create("http://127.0.0.1:"+port+') -and
   $thinker.Contains('--host 127.0.0.1') -and $thinker.Contains('Proxy=null') -and $thinker.Contains('AllowAutoRedirect=false') -and $thinker.Contains('LLAMA_API_KEY')){ Pass 'Local model requests stay on 127.0.0.1 with no proxy or redirect' } else { Fail 'Local model connection is not limited to this PC' }

# Safety assertions present (best-effort; edit intentionally if behavior changes)
$policy = Get-Content -Raw -LiteralPath (Join-Path $root 'Source\PolicyTests.cs')
foreach($needle in @('Stop prevents starting an observation','Unchanged checkbox cannot verify','During dispatch only stop/corrections bypass busy guard','Dismiss words recognized only as pending-choice control')){
  if($policy.Contains($needle)){ Pass "PolicyTests contains '$needle'" } else { Fail "PolicyTests missing expected assertion '$needle'" }
}

# Temp patch scripts should not be left behind
$tmp = Get-ChildItem -LiteralPath $root -File -Filter '_tmp_patch*.py' -ErrorAction SilentlyContinue
if($tmp){ Fail ("Temporary patch script(s) present: " + (($tmp | Select-Object -ExpandProperty Name) -join ', ')) } else { Pass 'No temporary _tmp_patch*.py files present' }

Write-Output ""
Write-Output ("Summary: {0} fail, {1} warn" -f $fail, $warn)
if($fail -gt 0){ exit 1 } else { exit 0 }
