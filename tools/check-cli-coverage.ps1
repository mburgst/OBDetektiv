#Requires -Version 7.0
# Separate metric for CLI.exe's managed entry assembly. Never scans a port or loads a driver.
param([switch]$RunFixtures, [ref]$ReportPath)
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
    # The checks reference a byte-identical copy of the CLI. Merge by module and
    # source location so each branch has one denominator across both processes.
    $tests = "tests/OBDetektiv.CliChecks/bin/Release/$tfm/OBDetektiv.CliChecks.dll"
    $copy = Join-Path (Split-Path $tests) 'OBDetektiv.Cli.dll'
    if ((Get-FileHash $app).Hash -ne (Get-FileHash $copy).Hash) { throw 'Rebuild the solution before measuring the CLI' }
    $policy = Join-Path $work.FullName 'policies.json'
    $policyLog = Join-Path $work.FullName 'policies.log'
    dotnet tool run coverlet -- "$tests" --target dotnet --targetargs "$tests" --include '[OBDetektiv.Cli]*' `
        --format json --output $policy *> $policyLog
    if ($LASTEXITCODE -or !(Test-Path $policy)) {
        Get-Content $policyLog -Tail 30
        throw 'CLI policy coverage failed'
    }
    $target = (Get-Command pwsh -CommandType Application | Select-Object -First 1).Source
    dotnet tool run coverlet -- "$app" --target "$target" --include-test-assembly --include '[OBDetektiv.Cli]*' `
        --targetargs '-NoProfile -File tools/check-cli-coverage.ps1 -RunFixtures' --merge-with $policy --format lcov --output $report *> $log
    if ($LASTEXITCODE -or !(Select-String -Path $log -SimpleMatch 'Offline checks completed.' -Quiet)) {
        Get-Content $log -Tail 38
        throw 'CLI coverage failed'
    }
    if (!(Select-String -Path $policyLog -Pattern '^PASS ' -Quiet)) { throw 'No CLI policy checks ran' }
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
    if ($PSBoundParameters.ContainsKey('ReportPath')) { $ReportPath.Value = $report }
} finally { Pop-Location }
