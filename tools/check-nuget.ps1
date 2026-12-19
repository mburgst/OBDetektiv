# Online check, separate from the offline regression suite. Uses the stable NuGet feed.
#Requires -Version 7.0
param([switch]$NoRestore)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    if (!$NoRestore) {
        dotnet restore OBDetektiv.slnx
        if ($LASTEXITCODE) { throw 'NuGet restore failed.' }
    }

    $expected = ([xml](Get-Content OBDetektiv.slnx -Raw)).SelectNodes('//Project').Count
    $problems = [Collections.Generic.HashSet[string]]::new()
    foreach ($mode in 'outdated', 'vulnerable') {
        $json = dotnet package list --project OBDetektiv.slnx "--$mode" --include-transitive --no-restore --source https://api.nuget.org/v3/index.json --format json --output-version 1
        if ($LASTEXITCODE) { throw "NuGet $mode check failed." }
        $report = $json | ConvertFrom-Json
        if (!$expected -or $report.version -ne 1 -or $report.projects.Count -ne $expected -or $report.problems) {
            throw "Incomplete NuGet $mode report. Review the feed and restore output."
        }
        foreach ($project in $report.projects) {
            foreach ($target in $project.frameworks) {
                foreach ($pkg in @($target.topLevelPackages) + @($target.transitivePackages)) {
                    if (!$pkg) { continue }
                    $detail = if ($mode -eq 'outdated') { $pkg.latestVersion } else { $pkg.vulnerabilities.advisoryurl -join ', ' }
                    [void]$problems.Add("$mode $($pkg.id) $($pkg.resolvedVersion) -> $detail")
                }
            }
        }
        Write-Output "Checked $expected projects including transitive dependencies ($mode)."
    }
    if ($problems.Count) {
        $problems | Sort-Object | Write-Output
        throw 'Review packages, update Directory.Packages.props and rerun validation.'
    }
} finally {
    Pop-Location
}
