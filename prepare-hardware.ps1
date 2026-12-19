param([ValidateSet('x86','x64','arm64')][string]$Architecture='x86',[switch]$SkipRegistryDiscovery)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if ($env:OS -ne 'Windows_NT') { throw 'Windows is required for the GD101 worker.' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK before proceeding.' }
$logRoot = Join-Path $env:LOCALAPPDATA 'OBDetektiv\preflight'
$logDir = Join-Path $logRoot ([DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Path $logDir | Out-Null
function Invoke-Logged([string]$Name,[string]$Executable,[string[]]$Arguments) {
    $stdout = Join-Path $logDir "$Name.stdout.txt"
    $stderr = Join-Path $logDir "$Name.stderr.txt"
    & $Executable @Arguments > $stdout 2> $stderr
    $code = $LASTEXITCODE
    if ($code -ne 0) { throw "$Name failed (exit $code). See $logDir. No vehicle requests were issued." }
    Write-Host "$Name OK"
}
Invoke-Logged 'sdk' 'dotnet' @('--info')
Invoke-Logged 'restore' 'dotnet' @('restore','OBDetektiv.slnx')
Invoke-Logged 'build' 'dotnet' @('build','OBDetektiv.slnx','-c','Release','--no-restore')
Invoke-Logged 'checks' 'dotnet' @('run','--project','tests/OBDetektiv.Checks','-c','Release','--no-build')
Invoke-Logged 'publish' 'dotnet' @('publish','src/OBDetektiv.Cli','-c','Release','-r',"win-$Architecture",'--self-contained','true','-o',"artifacts/probe-$Architecture")
$worker = Join-Path $PSScriptRoot "artifacts/probe-$Architecture/OBDetektiv.Cli.exe"
Invoke-Logged 'worker-status' $worker @('status')
$status = Get-Content (Join-Path $logDir 'worker-status.stdout.txt') -Raw | ConvertFrom-Json
$version = ([xml](Get-Content -Raw (Join-Path $PSScriptRoot 'Directory.Build.props'))).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid project version.' }
if ($status.version -ne $version -or $status.nativeMessageSize -ne 4152 -or $status.architecture -ne $Architecture) { throw 'Worker version, architecture or message size mismatch.' }
Invoke-Logged 'adapter-lab' $worker @('adapter-lab','suite')
Invoke-Logged 'lifecycle-lab' $worker @('lifecycle-lab','suite')
Invoke-Logged 'probe-lab' $worker @('probe-lab','suite')
Invoke-Logged 'reference-compare' $worker @('reference-compare','examples/reference-baseline-demo.json','examples/reference-candidate-demo.json')
if ($SkipRegistryDiscovery) {
    Write-Host 'Registry discovery skipped.'
} else {
    Invoke-Logged 'drivers' $worker @('drivers')
}
Write-Host "Preflight completed; private logs: $logDir"
Write-Host 'No adapter was opened and no vehicle request was issued. Review logs before sharing.'
