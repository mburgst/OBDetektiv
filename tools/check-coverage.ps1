#Requires -Version 7.0
# Run after dotnet tool restore and a Release build. Each invocation gets its
# own merge file. The report covers the product DLLs loaded by both suites.
param([switch]$RunUiFixtures, [switch]$IncludeCli)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $tfm = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.TargetFramework
    if ($RunUiFixtures) {
        # The restart processes share one isolated folder of synthetic data.
        $app = "tests/OBDetektiv.UiSmoke/bin/Release/$tfm/OBDetektiv.UiSmoke.dll"
        dotnet $app
        if ($LASTEXITCODE) { throw 'UI suite failed' }
        $folder = [IO.Directory]::CreateTempSubdirectory('OBDetektiv-Coverage-')
        try {
            $visits = Join-Path $folder.FullName 'visits'
            foreach ($stage in 'create','resume','verify','interrupt','recover','interrupt-profile','restore-profile','interrupt-skip','skip','versions','version-restart') {
                dotnet $app --visit-roundtrip $stage $visits
                if ($LASTEXITCODE) { throw "Visit fixture failed at $stage" }
            }
            $settings = Join-Path $folder.FullName 'settings'
            $cruise = Join-Path $folder.FullName 'cruise'
            foreach ($stage in 'cruise','cruise-restart') {
                dotnet $app --visit-roundtrip $stage $cruise
                if ($LASTEXITCODE) { throw "Cruise fixture failed at $stage" }
            }
            foreach ($stage in 'settings','settings-restart') {
                dotnet $app --visit-roundtrip $stage $settings
                if ($LASTEXITCODE) { throw "Settings fixture failed at $stage" }
            }
        } finally {
            $folder.Delete($true)
        }
        Write-Output 'OBDetektiv.UiSmoke completed.'
        return
    }
    $work = New-Item -ItemType Directory -Path "artifacts/coverage/$([guid]::NewGuid().ToString('N'))"
    $report = Join-Path $work.FullName 'coverage.info'
    $merge = Join-Path $work.FullName 'checks.json'
    foreach ($suite in 'Checks','UiSmoke') {
        $app = "tests/OBDetektiv.$suite/bin/Release/$tfm/OBDetektiv.$suite"
        $hostPath = if ($IsWindows) { "$app.exe" } else { $app }
        $options = if ($suite -eq 'Checks') { @('--format','json','--output',$merge) }
                   # LCOV totals can include branches with no BRDA entry. Keep the full
                   # per-method map locally alongside the portable, normalized report.
                   else { @('--merge-with',$merge,'--format','lcov','--format','json','--output',"$($work.FullName)/") }
        $target = (Resolve-Path $hostPath).Path
        if ($suite -eq 'UiSmoke') {
            $target = (Get-Command pwsh -CommandType Application | Select-Object -First 1).Source
            $options += @('--targetargs','-NoProfile -File tools/check-coverage.ps1 -RunUiFixtures')
        }
        $log = Join-Path $work.FullName "$suite.log"
        dotnet tool run coverlet -- "$app.dll" --target $target --include '[OBDetektiv.*]*' @options *> $log
        # A terminated test host can leave Coverlet with a zero exit code and an empty report.
        # Require the final message from each suite before accepting its contribution.
        if ($LASTEXITCODE -or !(Select-String -LiteralPath $log -Quiet -SimpleMatch "OBDetektiv.$suite completed.")) {
            Get-Content $log -Tail 35
            throw "Coverage failed or did not finish for $suite"
        }
    }
    if (!(Test-Path -LiteralPath (Join-Path $work.FullName 'coverage.json') -PathType Leaf)) {
        throw 'Missing merged coverage details.'
    }
    # Generated Avalonia member names can contain control characters that XML
    # cannot encode. Keep LCOV and strip local roots from source file names.
    $root = (Get-Location).Path + [IO.Path]::DirectorySeparatorChar
    $totals = @{LF=0; LH=0; BRF=0; BRH=0}
    $modules = [Collections.Generic.HashSet[string]]::new()
    $lines = foreach ($line in [IO.File]::ReadLines($report)) {
        if ($line.StartsWith('SF:')) {
            $source = $line.Substring(3)
            if (!$source.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw "Non-repository coverage source $source" }
            $source = $source.Substring($root.Length).Replace('\','/')
            if ($source -match '^src/OBDetektiv\.([^/]+)/') { [void]$modules.Add($Matches[1]) }
            "SF:$source"
        } else {
            if ($line -match '^(LF|LH|BRF|BRH):(\d+)$') { $totals[$Matches[1]] += [int]$Matches[2] }
            $line -replace '[\x00-\x1f]', '_'
        }
    }
    foreach ($module in 'Core','Desktop','History','J2534') {
        if (!$modules.Contains($module)) { throw "Coverage missing for $module." }
    }
    [IO.File]::WriteAllLines($report, [string[]]$lines)
    $scope = 'Core, Desktop, History and J2534. Separate CLI processes and real hardware are outside this metric.'
    if ($IncludeCli) {
        if ($modules.Contains('Cli')) { throw 'CLI already included in module coverage' }
        $cliReport = $null
        & "$PSScriptRoot/check-cli-coverage.ps1" -ReportPath ([ref]$cliReport)
        $cli = @{LF=0; LH=0; BRF=0; BRH=0}
        foreach ($line in [IO.File]::ReadLines($cliReport)) {
            if ($line -match '^(LF|LH|BRF|BRH):(\d+)$') { $cli[$Matches[1]] += [int]$Matches[2] }
        }
        if ($cli.LH -le 0 -or $cli.BRH -le 0 -or $cli.LH -gt $cli.LF -or $cli.BRH -gt $cli.BRF) {
            throw 'Invalid CLI coverage totals'
        }
        foreach ($key in $cli.Keys) { $totals[$key] += $cli[$key] }
        $scope = "Core, Desktop, History, J2534 and CLI. CLI branches $($cli.BRH) / $($cli.BRF). Offline only."
    }
    $summary = @('### Product code covered by offline tests', '',
        '| Metric | Covered | Total | Coverage |', '| --- | ---: | ---: | ---: |')
    foreach ($metric in 'Lines','Branches') {
        if ($metric -eq 'Lines') { $total=$totals.LF; $hits=$totals.LH }
        else { $total=$totals.BRF; $hits=$totals.BRH }
        if ($total -le 0 -or $hits -le 0 -or $hits -gt $total) { throw "Invalid $metric report." }
        $summary += "| $metric | $hits | $total | $([math]::Round(100*$hits/$total,2))% |"
    }
    $summary += '', $scope
    $summary | Write-Output
    if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content $env:GITHUB_STEP_SUMMARY }
    Write-Output "LCOV report $report"
} finally { Pop-Location }
