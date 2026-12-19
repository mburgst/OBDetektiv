$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& dotnet run --project src/OBDetektiv.Desktop
if ($LASTEXITCODE -ne 0) { throw "Desktop failed: $LASTEXITCODE" }
