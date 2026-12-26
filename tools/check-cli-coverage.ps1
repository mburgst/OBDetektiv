#Requires -Version 7.0
# Separate metric for CLI.exe's managed entry assembly. Never scans a port or loads a driver.
param([switch]$RunFixtures)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    if ($RunFixtures) {
        foreach ($script in 'check_cli_boundaries','check_cli_examples') {
            if ($IsWindows -and (Get-Command py -ErrorAction SilentlyContinue)) {
                py -3.12 -B "tools/$script.py"
            } else {
                python -B "tools/$script.py"
            }
            if ($LASTEXITCODE) { throw "$script failed" }
        }
        & ./validate-offline.ps1 -NoBuild
        return
    }
    $tfm = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.TargetFramework
    $app = "src/OBDetektiv.Cli/bin/Release/$tfm/OBDetektiv.Cli.dll"
    $work = New-Item -ItemType Directory -Path "artifacts/coverage/$([guid]::NewGuid().ToString('N'))"
    $log = Join-Path $work.FullName 'Cli.log'
    $report = Join-Path $work.FullName 'cli.info'
    $target = (Get-Command pwsh -CommandType Application | Select-Object -First 1).Source
    dotnet tool run coverlet -- "$app" --target "$target" --include-test-assembly --include '[OBDetektiv.Cli]*' `
        --targetargs '-NoProfile -File tools/check-cli-coverage.ps1 -RunFixtures' --format lcov --output $report *> $log
    if ($LASTEXITCODE) {
        Get-Content $log -Tail 38
        throw 'CLI coverage failed'
    }
    $lines = [IO.File]::ReadAllLines($report)
    $prefix = (Get-Location).Path + [IO.Path]::DirectorySeparatorChar
    $lines = foreach ($line in $lines) {
        if ($line.StartsWith("SF:$prefix")) { 'SF:' + $line.Substring(3 + $prefix.Length).Replace('\','/') }
        else { $line }
    }
    if (!($lines -match '^SF:src/OBDetektiv\.Cli/') -or ($lines -match '^SF:(?!src/OBDetektiv\.Cli/)') -or
        !($lines -match '^LH:[1-9]')) { throw 'Unexpected or empty CLI coverage' }
    [IO.File]::WriteAllLines($report, [string[]]$lines)
    Get-Content $log -Tail 17
    Write-Output "CLI LCOV report $report"
} finally { Pop-Location }
