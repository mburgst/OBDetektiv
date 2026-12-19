# Local development package only. No driver distribution or GitHub release.
param([ValidateSet('x64','arm64')][string]$DesktopArchitecture='x64',
      [ValidateSet('x86','x64','arm64')][string[]]$WorkerArchitectures=@('x86','x64'))
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if ($env:OS -ne 'Windows_NT') { throw 'Windows packaging requires Windows.' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw '.NET 10 SDK required.' }
function Run-Dotnet([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed: $LASTEXITCODE" }
}
$version = ([xml](Get-Content -Raw (Join-Path $PSScriptRoot 'Directory.Build.props'))).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid project version.' }
$root=Join-Path $PSScriptRoot 'artifacts'
New-Item -ItemType Directory -Force $root | Out-Null
$stage=Join-Path $root ("OBDetektiv-$version-win-$DesktopArchitecture-local-"+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage | Out-Null
Run-Dotnet @('restore','OBDetektiv.slnx')
Run-Dotnet @('build','OBDetektiv.slnx','-c','Release','--no-restore')
Run-Dotnet @('run','--project','tests/OBDetektiv.Checks','-c','Release','--no-build')
Run-Dotnet @('publish','src/OBDetektiv.Desktop','-c','Release','-r',"win-$DesktopArchitecture",'--self-contained','true','-o',$stage)
foreach($arch in ($WorkerArchitectures | Select-Object -Unique)) {
    $worker=Join-Path $stage "artifacts/probe-$arch"
    Run-Dotnet @('publish','src/OBDetektiv.Cli','-c','Release','-r',"win-$arch",'--self-contained','true','-o',$worker)
}
Copy-Item -Path @('LICENSE','docs/LOCAL-PACKAGE.md','docs/FIRST-HARDWARE-TEST.md','docs/ELM327.md','docs/GRA-CAPTURE.md','docs/GRA-ZYKLEN.md','docs/GD101-STANDTEST.md','docs/Q5-STANDPROTOKOLL.html') -Destination $stage
Copy-Item -LiteralPath 'docs/Q5-STANDPROTOKOLL.md' -Destination $stage
Copy-Item -LiteralPath 'docs/GRA-MODULBEFUNDE.md','examples/gra-module-faults-demo.json' -Destination $stage
Copy-Item -LiteralPath 'examples/gra-direct-03.json','examples/gra-direct-16.json' -Destination $stage
Copy-Item -LiteralPath 'examples/gd101-id-19.json','examples/gd101-id-03.json','examples/gd101-id-16.json' -Destination $stage
Copy-Item -LiteralPath 'docs/Q5-DIAGNOSEWEGE.md','examples/gd101-tp20-19.json','examples/gd101-tp20-03.json','examples/gd101-tp20-16.json' -Destination $stage
Copy-Item -LiteralPath 'examples/gd101-tp20-observation.json','examples/gd101-gateway-record.json' -Destination $stage
Copy-Item -LiteralPath 'examples/gd101-gateway-trace.json' -Destination $stage
Copy-Item -LiteralPath 'examples/gd101-gateway-first.json' -Destination $stage
$inventory=Join-Path $stage 'dependency-inventory.json'
& dotnet package list --project OBDetektiv.slnx --include-transitive --format json --output-version 1 > $inventory
if($LASTEXITCODE -ne 0){throw 'Dependency inventory failed.'}
$zip="$stage.zip"
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
$hash=(Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path "$zip.sha256" -Value "$hash  $([IO.Path]::GetFileName($zip))" -Encoding ascii
Write-Host "LOCAL DEVELOPMENT PACKAGE (not cleared for public redistribution): $zip"
