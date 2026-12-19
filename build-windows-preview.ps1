# Windows preview build only. No driver, signing, tag, upload or GitHub operation.
#Requires -Version 7.0
param([ValidateRange(6,999)][int]$Preview = 6)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Run on Windows.' }
Set-Location $PSScriptRoot
$revision = git rev-parse --verify HEAD
if ($LASTEXITCODE -or !$revision) { throw 'Cannot identify the source commit.' }
$changes = git status --porcelain -- src Directory.Build.props Directory.Packages.props global.json tools docs/preview build-windows-preview.ps1 LICENSE
if ($LASTEXITCODE -or $changes) { throw 'Commit source changes first.' }
& "$PSScriptRoot/tools/check-nuget.ps1"
$base = ([xml](Get-Content -Raw Directory.Build.props)).Project.PropertyGroup.Version
if ($base -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version.' }
$version = "$base-preview.$Preview"
$work = Join-Path $PSScriptRoot ("artifacts/preview-" + [guid]::NewGuid().ToString('N'))
$payload = Join-Path $work 'payload'
New-Item -ItemType Directory -Path $payload | Out-Null
Write-Output "Staging $work"
function Publish-PreviewApp($project, $arch, $destination) {
    dotnet publish "src/$project" -c Release -r "win-$arch" --self-contained false -p:RollForward=LatestPatch "-p:Version=$version" -p:ContinuousIntegrationBuild=true -p:DebugType=None -p:DebugSymbols=false -o $destination
    if ($LASTEXITCODE) { throw "Publish failed for $project win-$arch" }
}
Publish-PreviewApp OBDetektiv.Desktop x64 $payload
foreach ($arch in 'x86','x64') {
    Publish-PreviewApp OBDetektiv.Cli $arch (Join-Path $payload "artifacts/probe-$arch")
}
@{version=$version; revision=$revision} | ConvertTo-Json | Set-Content "$work/build.json" -Encoding utf8
Write-Output "Next: py -3 tools/pack_preview.py `"$work`" <path-to-Apache-2.0.txt> --host-packages <directory>"
