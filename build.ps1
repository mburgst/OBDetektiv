$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Run-Dotnet { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $LASTEXITCODE" } }
Run-Dotnet restore OBDetektiv.slnx
Run-Dotnet build OBDetektiv.slnx -c Debug --no-restore
Run-Dotnet run --project tests/OBDetektiv.Checks --no-build
