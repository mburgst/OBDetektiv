param([ValidateSet('x86','x64','arm64')][string]$Architecture='x86')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& dotnet publish src/OBDetektiv.Cli -c Release -r "win-$Architecture" --self-contained true -o "artifacts/probe-$Architecture"
if ($LASTEXITCODE -ne 0) { throw "Publish failed: $LASTEXITCODE" }
