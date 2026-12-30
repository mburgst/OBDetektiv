# No adapter/driver operations. Run before the first hardware test.
param([switch]$NoBuild)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK first.' }
$base = [Environment]::GetFolderPath('LocalApplicationData')
if ([string]::IsNullOrWhiteSpace($base)) { throw 'Local application data directory unavailable.' }
$logDir = Join-Path (Join-Path $base 'OBDetektiv/offline-validation') ([DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $logDir | Out-Null
Write-Host ("PowerShell {0} ({1})" -f $PSVersionTable.PSVersion, $PSVersionTable.PSEdition)
# Works in Windows PowerShell 5.1 and PowerShell 7. Native output is captured through
# System.Diagnostics.Process so that stderr text never becomes a PowerShell error record
# and every log is written as UTF-8 without BOM in both PowerShell editions.
$utf8 = New-Object System.Text.UTF8Encoding $false
$dotnetPath = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Path
function ConvertTo-NativeArgument([string]$Value) {
    if ($Value.Length -gt 0 -and $Value -notmatch '[\s"]') { return $Value }
    $builder = New-Object System.Text.StringBuilder
    [void]$builder.Append('"')
    $slashes = 0
    foreach ($ch in $Value.ToCharArray()) {
        if ($ch -eq '\') { $slashes++; continue }
        if ($ch -eq '"') { [void]$builder.Append('\', 2 * $slashes + 1); [void]$builder.Append('"') }
        else { if ($slashes -gt 0) { [void]$builder.Append('\', $slashes) }; [void]$builder.Append($ch) }
        $slashes = 0
    }
    if ($slashes -gt 0) { [void]$builder.Append('\', 2 * $slashes) }
    [void]$builder.Append('"')
    return $builder.ToString()
}
function Read-Utf8File([string]$Path) {
    return [System.IO.File]::ReadAllText((Resolve-Path -LiteralPath $Path).ProviderPath, $utf8)
}
function Write-Utf8File {
    param([Parameter(Mandatory=$true)][string]$LiteralPath, [Parameter(ValueFromPipeline=$true)][AllowEmptyString()][string[]]$Value)
    begin { $lines = New-Object System.Collections.Generic.List[string] }
    process { foreach ($line in $Value) { $lines.Add($line) } }
    end {
        $target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($LiteralPath)
        [System.IO.File]::WriteAllText($target, ([string]::Join([Environment]::NewLine, $lines) + [Environment]::NewLine), $utf8)
    }
}
function Invoke-OfflineCheck([string]$Name,[string[]]$Arguments,[int]$ExpectedExit=0) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $dotnetPath
    $info.Arguments = [string]::Join(' ', @($Arguments | ForEach-Object { ConvertTo-NativeArgument $_ }))
    $info.WorkingDirectory = $PSScriptRoot
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = $utf8
    $info.StandardErrorEncoding = $utf8
    $process = [System.Diagnostics.Process]::Start($info)
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $stdout = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    $stderr = $stderrTask.Result
    [System.IO.File]::WriteAllText((Join-Path $logDir "$Name.stdout.txt"), $stdout, $utf8)
    [System.IO.File]::WriteAllText((Join-Path $logDir "$Name.stderr.txt"), $stderr, $utf8)
    $exit = $process.ExitCode
    $process.Dispose()
    if ($exit -ne $ExpectedExit) { throw "$Name returned exit $exit (expected $ExpectedExit). Private logs: $logDir" }
    Write-Host "$Name OK"
}
Invoke-OfflineCheck 'sdk' @('--info')
if (!$NoBuild) {
    Invoke-OfflineCheck 'restore' @('restore','OBDetektiv.slnx')
    Invoke-OfflineCheck 'build' @('build','OBDetektiv.slnx','-c','Release','--no-restore')
}
Invoke-OfflineCheck 'checks' @('run','--project','tests/OBDetektiv.Checks','-c','Release','--no-build')
Invoke-OfflineCheck 'cli-checks' @('run','--project','tests/OBDetektiv.CliChecks','-c','Release','--no-build')
Invoke-OfflineCheck 'ui-smoke' @('run','--project','tests/OBDetektiv.UiSmoke','-c','Release','--no-build')
# Run the freshly built CLI in a separate process per check, without re-evaluating MSBuild each time.
$tfm = ([xml](Get-Content -Raw -LiteralPath 'Directory.Build.props')).Project.PropertyGroup.TargetFramework
$cli = @(Join-Path $PSScriptRoot "src/OBDetektiv.Cli/bin/Release/$tfm/OBDetektiv.Cli.dll")
if (-not (Test-Path -LiteralPath $cli[0] -PathType Leaf)) { throw 'Release CLI missing after solution build.' }
# Public offline commands only. Keep the fixtures inside the private validation directory.
$smokeDll = Join-Path $PSScriptRoot "tests/OBDetektiv.UiSmoke/bin/Release/$tfm/OBDetektiv.UiSmoke.dll"
$visitRoot = Join-Path $logDir 'private-visit-restart'
foreach ($stage in 'create','resume','verify','interrupt','recover','interrupt-profile','restore-profile','interrupt-skip','skip','versions','version-restart') {
    Invoke-OfflineCheck "visit-restart-$stage" @($smokeDll,'--visit-roundtrip',$stage,$visitRoot)
}
# Resume two profiles from their stored inputs without opening stand files.
$cruiseRoot = Join-Path $logDir 'private-cruise'
foreach ($stage in 'cruise','cruise-restart') {
    Invoke-OfflineCheck "visit-restart-$stage" @($smokeDll,'--visit-roundtrip',$stage,$cruiseRoot)
}
$cruiseDb = Join-Path $cruiseRoot 'history.db'
$cruiseProfile = Read-Utf8File (Join-Path $cruiseRoot 'visit-smoke.id')
Invoke-OfflineCheck 'cruise-guides' ($cli + @('history','cruise-guides',$cruiseProfile,'--db',$cruiseDb))
$guides = Read-Utf8File (Join-Path $logDir 'cruise-guides.stdout.txt') | ConvertFrom-Json
$latest = $guides | Where-Object title -eq 'Neu / Ausfall'
if ($guides.Count -ne 2 -or $latest.revision -ne 3) { throw 'Saved cruise guide list mismatch.' }
Invoke-OfflineCheck 'cruise-guide' ($cli + @('history','cruise-guide',$cruiseProfile,$latest.basis,'--db',$cruiseDb))
$resumed = Read-Utf8File (Join-Path $logDir 'cruise-guide.stdout.txt') | ConvertFrom-Json
if ($resumed.guide.next.id -ne 'repeat-inhibit') { throw 'Restored cruise question mismatch.' }
# Change profile preferences in the GUI, close immediately, then reopen in a separate process.
$settingsRoot = Join-Path $logDir 'private-settings'
foreach ($stage in 'settings','settings-restart') {
    Invoke-OfflineCheck "visit-restart-$stage" @($smokeDll,'--visit-roundtrip',$stage,$settingsRoot)
}
$settingsDb = Join-Path $settingsRoot 'history.db'
Invoke-OfflineCheck 'settings-profiles' ($cli + @('history','vehicles','--db',$settingsDb))
$owner = (Read-Utf8File (Join-Path $logDir 'settings-profiles.stdout.txt') | ConvertFrom-Json)[0].id
$settingsVisit = Read-Utf8File (Join-Path $settingsRoot 'visit-smoke.id')
$prefs = $cli + @('history','countercheck-settings',$owner,'--db',$settingsDb)
$assigned = $cli + @('history','visit-recurrences',$owner,$settingsVisit,'--db',$settingsDb)
Invoke-OfflineCheck 'settings-read' $prefs
$stored = Read-Utf8File (Join-Path $logDir 'settings-read.stdout.txt') | ConvertFrom-Json
if ($stored.minutes -ne 5 -or $stored.available -ne 'pressure') { throw 'Expected GUI settings for the assigned vehicle.' }
Invoke-OfflineCheck 'settings-overview' $assigned
$map = (Read-Utf8File (Join-Path $logDir 'settings-overview.stdout.txt') | ConvertFrom-Json).findings | Where-Object metricId -eq 'map'
$assigned += @([string]$map.number)
Invoke-OfflineCheck 'settings-detail' $assigned
$seen = Read-Utf8File (Join-Path $logDir 'settings-detail.stdout.txt') | ConvertFrom-Json
if ($seen.finding.plan.recommendedCountercheckId -ne 'measurement') { throw 'CLI detail did not apply the vehicle settings.' }
$air = $seen.finding.plan.counterchecks | Where-Object causeId -eq 'air-path'
if (($seen.detectedSources.source -join ',') -ne 'basic,extended' -or
    $air.observation.source -ne 'extended' -or $air.observation.revision -ne 3 -or $air.observation.frame -ne 12 -or
    $air.observation.recency -ne 'recent' -or $air.observation.reliability -ne 'repeated' -or
    $air.observation.recordingsInWindow -ne 3 -or !$air.observation.preferred -or
    $null -ne $air.priority -or $seen.unreadableProfileVersions -ne 0) {
    throw 'Observed channels must be traceable and cannot override manual exclusions.'
}
Invoke-OfflineCheck 'settings-override' ($assigned + @('--minutes','unlimited'))
$once = Read-Utf8File (Join-Path $logDir 'settings-override.stdout.txt') | ConvertFrom-Json
if ($once.finding.resources.available -ne 'pressure' -or $null -ne $once.finding.resources.minutes) {
    throw 'Overriding one option must inherit the other.'
}
Invoke-OfflineCheck 'settings-reject-source' ($prefs + @('--available','basic,none')) 1
Invoke-OfflineCheck 'settings-reject-mixed' ($prefs + @('--reset','--minutes','1')) 1
Invoke-OfflineCheck 'settings-update' ($prefs + @('--available','all'))
$updatedPrefs = Read-Utf8File (Join-Path $logDir 'settings-update.stdout.txt') | ConvertFrom-Json
if ($updatedPrefs.minutes -ne 5 -or $updatedPrefs.available -ne 'all') { throw 'One-off overrides must not change profile settings.' }
Invoke-OfflineCheck 'settings-reset' ($prefs + @('--reset'))
Invoke-OfflineCheck 'settings-reset-detail' $assigned
$clean = Read-Utf8File (Join-Path $logDir 'settings-reset-detail.stdout.txt') | ConvertFrom-Json
if ($clean.reviewId -ne $seen.reviewId -or $null -ne $clean.finding.resources.minutes -or
    $clean.finding.plan.recommendedCountercheckId -ne 'air-path') { throw 'Profile reset must preserve decisions.' }
$visitDb = Join-Path $visitRoot 'history.db'
Invoke-OfflineCheck 'visit-profiles' ($cli + @('history','vehicles','--db',$visitDb))
$visitProfile = (Read-Utf8File (Join-Path $logDir 'visit-profiles.stdout.txt') | ConvertFrom-Json)[0].id
Invoke-OfflineCheck 'visit-list' ($cli + @('history','visits',$visitProfile,'--db',$visitDb))
$visits = Read-Utf8File (Join-Path $logDir 'visit-list.stdout.txt') | ConvertFrom-Json
$visitId = Read-Utf8File (Join-Path $visitRoot 'visit-smoke.id')
$updated = @($visits | Where-Object { $_.id -eq $visitId -and $_.revision -eq 3 })
$drafts = @($visits | Where-Object { $_.id -ne $visitId -and $_.revision -eq 1 })
if ($visits.Count -ne 2 -or $updated.Count -ne 1 -or $drafts.Count -ne 1) { throw 'Expected one updated visit and one autosaved draft.' }
Invoke-OfflineCheck 'visit-summary' ($cli + @('history','visit-summary',$visitProfile,$visitId,'--db',$visitDb))
$visitSummary = Read-Utf8File (Join-Path $logDir 'visit-summary.stdout.txt') | ConvertFrom-Json
if ($visitSummary.id -ne $visitId -or !$visitSummary.hasNotes -or $visitSummary.frames -lt 1 -or
    $visitSummary.battery -lt 1 -or $visitSummary.origin -ne 'example' -or $visitSummary.notes) {
    throw 'Unexpected saved visit summary.'
}
Invoke-OfflineCheck 'visit-draft-summary' ($cli + @('history','visit-summary',$visitProfile,$drafts[0].id,'--db',$visitDb))
$draftSummary = Read-Utf8File (Join-Path $logDir 'visit-draft-summary.stdout.txt') | ConvertFrom-Json
if ($draftSummary.origin -ne 'empty' -or !$draftSummary.hasNotes -or $null -ne $draftSummary.frames -or
    $null -ne $draftSummary.battery -or $null -ne $draftSummary.vehicleData -or $null -ne $draftSummary.faults) {
    throw 'A notes-only draft must not turn missing observations into zero or a fault result.'
}
Invoke-OfflineCheck 'visit-wrong-profile' ($cli + @('history','visit-summary','-',$visitId,'--db',$visitDb)) 1
Invoke-OfflineCheck 'visit-delete-refused' ($cli + @('history','delete-visit',$visitProfile,$visitId,'3','--db',$visitDb)) 1

Invoke-OfflineCheck 'visit-versions' ($cli + @('history','visit-versions',$visitProfile,$visitId,'--db',$visitDb))
$versions = Read-Utf8File (Join-Path $logDir 'visit-versions.stdout.txt') | ConvertFrom-Json
if (($versions.revision -join ',') -ne '3,2,1' -or $versions[0].notes) { throw 'Unexpected visit version index.' }
Invoke-OfflineCheck 'visit-first' ($cli + @('history','visit-summary',$visitProfile,$visitId,'1','--db',$visitDb))
$first = Read-Utf8File (Join-Path $logDir 'visit-first.stdout.txt') | ConvertFrom-Json
if ($first.revision -ne 1 -or !$first.hasNotes -or $first.notes -or $first.frames -lt 1) { throw 'Unexpected visit version summary.' }
$restoreVisit = @('history','restore-visit',$visitProfile,$visitId,'1','3','--db',$visitDb)
Invoke-OfflineCheck 'visit-restore-unconfirmed' ($cli + $restoreVisit) 1
Invoke-OfflineCheck 'visit-restore-version' ($cli + $restoreVisit + @('--confirm'))
$restoredVisit = Read-Utf8File (Join-Path $logDir 'visit-restore-version.stdout.txt') | ConvertFrom-Json
if ($restoredVisit.id -ne $visitId -or $restoredVisit.revision -ne 4 -or $restoredVisit.restoredFrom -ne 1) {
    throw 'Restore must append a new revision of the same visit.'
}
$compareVisit = @('history','compare-visit',$visitProfile,$visitId,'--db',$visitDb)
Invoke-OfflineCheck 'visit-compare' ($cli + $compareVisit + @('1','2'))
$comparison = Read-Utf8File (Join-Path $logDir 'visit-compare.stdout.txt') | ConvertFrom-Json
if (($comparison.changedFields -join ',') -ne 'Notizen' -or $comparison.details) { throw 'Expected only a change to the notes.' }
Invoke-OfflineCheck 'visit-compare-details' ($cli + $compareVisit + @('1','2','--details'))
$details = Read-Utf8File (Join-Path $logDir 'visit-compare-details.stdout.txt') | ConvertFrom-Json
if ($details.details[0].before -ne 'Erste Notiz' -or $details.details[0].after -ne 'Fortgesetzt') { throw 'Wrong note comparison.' }
Invoke-OfflineCheck 'visit-compare-restored' ($cli + $compareVisit + @('1','4'))
$equalVersions = Read-Utf8File (Join-Path $logDir 'visit-compare-restored.stdout.txt') | ConvertFrom-Json
if ($equalVersions.changedFields.Count -ne 0) { throw 'Expected identical restored content.' }
Invoke-OfflineCheck 'visit-compare-invalid' ($cli + $compareVisit + @('2','2')) 1
Invoke-OfflineCheck 'visit-series' ($cli + $compareVisit + @('1','3','--series','1'))
$series = (Read-Utf8File (Join-Path $logDir 'visit-series.stdout.txt') | ConvertFrom-Json).series
if ($series.number -ne 1 -or $series.total -lt 1 -or $series.rows.Count -gt 20 -or
    $series.rows[0].field -notlike 'Messrahmen *' -or $series.rows[0].before -eq $series.rows[0].after) {
    throw 'Expected a bounded page of changed measurements.'
}
Invoke-OfflineCheck 'visit-series-empty' ($cli + $compareVisit + @('1','2','--series','1'))
$unchanged = (Read-Utf8File (Join-Path $logDir 'visit-series-empty.stdout.txt') | ConvertFrom-Json).series
if ($unchanged.total -ne 0 -or $unchanged.rows.Count -ne 0) { throw 'Notes must not affect measurement details.' }
Invoke-OfflineCheck 'visit-series-range' ($cli + $compareVisit + @('1','2','--series','2')) 1
Invoke-OfflineCheck 'visit-series-invalid' ($cli + $compareVisit + @('1','3','--series','0')) 1
foreach ($basis in 'elapsed','utc','position') {
    Invoke-OfflineCheck "visit-align-$basis" ($cli + $compareVisit + @('1','3','--align',$basis,'--series','1'))
    $aligned = Read-Utf8File (Join-Path $logDir "visit-align-$basis.stdout.txt") | ConvertFrom-Json
    $frames = $aligned.alignments[0]
    if ($frames.basis -ne $basis -or $frames.matched -ne 10 -or $frames.onlyBefore -ne 0 -or
        $frames.onlyAfter -ne 0 -or $aligned.series.total -ne $series.total) { throw "Unexpected alignment for $basis." }
}
Invoke-OfflineCheck 'visit-align-invalid' ($cli + $compareVisit + @('1','3','--align','unknown')) 1
Invoke-OfflineCheck 'visit-pairs' ($cli + $compareVisit + @('1','3','--series','1','--paired'))
if ((Read-Utf8File (Join-Path $logDir 'visit-pairs.stdout.txt') | ConvertFrom-Json).series.total -ne 20) {
    throw 'Expected all 20 matched changes.'
}
Invoke-OfflineCheck 'visit-pairs-invalid' ($cli + $compareVisit + @('1','3','--align','position','--series','1','--paired')) 1
Invoke-OfflineCheck 'visit-maneuvers' ($cli + $compareVisit + @('1','3','--maneuvers'))
$maneuvers = Read-Utf8File (Join-Path $logDir 'visit-maneuvers.stdout.txt') | ConvertFrom-Json
if (!$maneuvers.compatible -or $maneuvers.matched -ne 1 -or $maneuvers.sections[0].before.motion -ne 'steady' -or
    $maneuvers.sections[0].after.loadBand -ne 'highLoad') { throw 'Expected a matched high-load steady section.' }
if ($maneuvers.abnormalPairs -ne 1 -or $maneuvers.sections[0].abnormalCount -lt 2) {
    throw 'Expected a flagged pair with pressure and airflow differences.'
}
Invoke-OfflineCheck 'visit-maneuver-detail' ($cli + $compareVisit + @('1','3','--maneuvers','1'))
$section = (Read-Utf8File (Join-Path $logDir 'visit-maneuver-detail.stdout.txt') | ConvertFrom-Json).section
$pressure = @($section.metrics | Where-Object { $_.id -eq 'map' })
if ($pressure.Count -ne 1 -or $pressure[0].difference -ne 120 -or $pressure[0].unit -ne 'kPa') {
    throw 'Expected the signed change of the observed absolute intake pressure.'
}
if ($pressure[0].assessment.level -ne 'abnormal' -or $pressure[0].assessment.threshold -ne 20 -or
    $pressure[0].assessment.medianDifference -ne 120 -or !$pressure[0].assessment.nextCheck) {
    throw 'Expected the pressure finding, comparison threshold, median difference and next check.'
}
Invoke-OfflineCheck 'visit-maneuver-zero' ($cli + $compareVisit + @('1','3','--maneuvers','0')) 1
Invoke-OfflineCheck 'visit-maneuver-range' ($cli + $compareVisit + @('1','3','--maneuvers','2')) 1
Invoke-OfflineCheck 'visit-maneuver-mode' ($cli + $compareVisit + @('1','3','--align','utc','--maneuvers')) 1
# The complete historical comparison can request an optional control without changing the decision.
$controlDb = Join-Path $visitRoot 'control.db'
$controlProfile, $controlVisit, $controlNumber = Get-Content -LiteralPath (Join-Path $visitRoot 'control.ids')
$controlList = $cli + @('history','visit-recurrences',$controlProfile,$controlVisit,$controlNumber,'--db',$controlDb)
Invoke-OfflineCheck 'control-plan' $controlList
$controlReport = Read-Utf8File (Join-Path $logDir 'control-plan.stdout.txt') | ConvertFrom-Json
$plan = $controlReport.finding.plan
if ($plan.capture.control.trigger -ne 'historical' -or 'baro' -notin $plan.capture.control.channelIds -or
    $plan.suggestion.outcome -ne 'supports' -or $plan.completed.Count -ne 0) { throw 'Missing historical control task.' }
Invoke-OfflineCheck 'control-limited' ($controlList + @('--minutes','5'))
$limited = Read-Utf8File (Join-Path $logDir 'control-limited.stdout.txt') | ConvertFrom-Json
if ($null -ne $limited.finding.plan.capture -or $limited.reviewId -ne $controlReport.reviewId) { throw 'Control ignored time limit.' }
$controlTask = $cli + @('history','visit-capture',$controlProfile,$controlVisit,$controlNumber,'air-path',$controlReport.reviewId,'--db',$controlDb,'--recording')
foreach ($sample in 'current','capture') {
    Invoke-OfflineCheck "control-$sample" ($controlTask + @(Join-Path $visitRoot "$sample.json"))
    $reply = Read-Utf8File (Join-Path $logDir "control-$sample.stdout.txt") | ConvertFrom-Json
    if (!$reply.review.complete -or $reply.control.trigger -ne 'historical' -or
        ($reply.review.summary -match 'keine aktuelle Kontrolle') -ne ($sample -eq 'capture')) {
        throw 'Control review must distinguish historical evidence from a current recording.'
    }
}
# The read-only preview cannot change either the review ID or the evidence. Save both atomically.
$saveControl = $cli + @('history','visit-check',$controlProfile,$controlVisit,$controlNumber,'--control')
$choice = @('air-path',$controlReport.reviewId,'inconclusive','--db',$controlDb)
Invoke-OfflineCheck 'control-reject-old' ($saveControl + @(Join-Path $visitRoot 'capture.json') + $choice) 1
Invoke-OfflineCheck 'control-save' ($saveControl + @(Join-Path $visitRoot 'current.json') + $choice)
$commitControl = Read-Utf8File (Join-Path $logDir 'control-save.stdout.txt') | ConvertFrom-Json
if ($commitControl.reassessment.before -ne 'unknown' -or $commitControl.reassessment.after -ne 'single' -or
    $commitControl.reviewId -eq $controlReport.reviewId) { throw 'Expected a separate channel reassessment.' }
Invoke-OfflineCheck 'control-read' $controlList
$reopenedControl = Read-Utf8File (Join-Path $logDir 'control-read.stdout.txt') | ConvertFrom-Json
$airControl = $reopenedControl.finding.plan.counterchecks | Where-Object causeId -eq 'air-path'
if (!$airControl.observation.fromControl -or $airControl.observation.reliability -ne 'single' -or
    $airControl.observation.recordingsInWindow -ne 1 -or $null -ne $airControl.capture.control -or
    $airControl.observation.capturedAt -ne $commitControl.reassessment.capturedAt -or
    $reopenedControl.recordings.Count -ne 3 -or $reopenedControl.reviewId -ne $commitControl.reviewId) {
    throw 'Reopened profile failed to retain the separate control or changed the comparison.'
}
# Review a separate synthetic recording and a pressure pair. Neither path writes a manual outcome.
$taskDb = Join-Path $visitRoot 'capture.db'
$taskId = Read-Utf8File (Join-Path $visitRoot 'capture.id')
$noSeriesId = Read-Utf8File (Join-Path $visitRoot 'no-series.id')
Invoke-OfflineCheck 'visit-no-series' ($cli + @('history','compare-visit','-',$noSeriesId,'1','2','--maneuvers','--db',$taskDb)) 1
$noSeries = Read-Utf8File (Join-Path $logDir 'visit-no-series.stderr.txt') | ConvertFrom-Json
if ($noSeries.type -ne 'InvalidOperationException' -or $noSeries.error -notmatch 'Messreihe') {
    throw 'A revision with only notes cannot establish a maneuver comparison.'
}
$simulatedHtml = Join-Path $logDir 'capture-report.html'
Invoke-OfflineCheck 'visit-simulated-capture' ($cli + @('visit-report',$simulatedHtml,'--live',(Join-Path $visitRoot 'capture.json')))
$simulatedReport = Read-Utf8File (Join-Path $logDir 'visit-simulated-capture.stdout.txt') | ConvertFrom-Json
if (!$simulatedReport.simulated -or !$simulatedReport.live -or $simulatedReport.faults -or
    (Read-Utf8File $simulatedHtml) -notmatch 'SIMULATION') {
    throw 'The ELM example alone must mark both report outputs as simulated without a fault reading.'
}
$taskList = @('history','visit-recurrences','-',$taskId,'--db',$taskDb)
Invoke-OfflineCheck 'capture-list' ($cli + $taskList)
$tasks = Read-Utf8File (Join-Path $logDir 'capture-list.stdout.txt') | ConvertFrom-Json
$mapTask = $tasks.findings | Where-Object metricId -eq 'map'
$railTask = $tasks.findings | Where-Object metricId -eq 'rail'
if ($mapTask.recommendation.causeId -ne 'air-path' -or $railTask.recommendation.causeId -ne 'rail-control') {
    throw 'Missing recording or independent pressure check.'
}
$task = @('history','visit-capture','-',$taskId,'--db',$taskDb)
$airTask = $task + @([string]$mapTask.number,'air-path',$tasks.reviewId)
$pairTask = $task + @([string]$railTask.number,'rail-control',$tasks.reviewId)
$recordingFile = Join-Path $visitRoot 'capture.json'
Invoke-OfflineCheck 'capture-recording' ($cli + $airTask + @('--recording',$recordingFile))
$seen = Read-Utf8File (Join-Path $logDir 'capture-recording.stdout.txt') | ConvertFrom-Json
if (!$seen.review.complete -or $seen.review.note -notmatch 'map=140kPa' -or $seen.reviewId -ne $tasks.reviewId) {
    throw 'Expected a separate review with the matching pressure.'
}
Invoke-OfflineCheck 'capture-gap' ($cli + $airTask + @('--recording',(Join-Path $visitRoot 'partial.json')))
$gap = Read-Utf8File (Join-Path $logDir 'capture-gap.stdout.txt') | ConvertFrom-Json
if ($gap.review.complete -or $gap.review.note -or $gap.review.summary -notmatch 'Geringere Last') {
    throw 'A missing lower-load section cannot provide a note.'
}
Invoke-OfflineCheck 'capture-manual' ($cli + $pairTask + @('--manual','600,5','590.2','Prüfstand'))
$pair = Read-Utf8File (Join-Path $logDir 'capture-manual.stdout.txt') | ConvertFrom-Json
if (!$pair.review.complete -or $pair.review.note -notmatch 'bar' -or $pair.review.note -notmatch 'Prüfstand') {
    throw 'Pressure pair without units or provenance.'
}
Invoke-OfflineCheck 'capture-incomplete' ($cli + $pairTask + @('--manual','600','NaN','Test'))
$invalid = Read-Utf8File (Join-Path $logDir 'capture-incomplete.stdout.txt') | ConvertFrom-Json
if ($invalid.review.complete -or $invalid.review.note -or !$invalid.review.summary) { throw 'Invalid pair produced a note.' }
Invoke-OfflineCheck 'capture-missing' ($cli + $task) 1
Invoke-OfflineCheck 'capture-profile-missing' ($cli + $task + @('--profile','1','cause','token','--recording')) 1
Invoke-OfflineCheck 'capture-wrong-mode' ($cli + $pairTask + @('--recording',$recordingFile)) 1
Invoke-OfflineCheck 'capture-value-for-file' ($cli + $airTask + @('--manual','10','12','Test')) 1
Invoke-OfflineCheck 'capture-no-source' ($cli + $pairTask + @('--manual','10','12')) 1
Invoke-OfflineCheck 'capture-file-extra' ($cli + $airTask + @('--recording',$recordingFile,'extra')) 1
Invoke-OfflineCheck 'capture-unknown' ($cli + $pairTask + @('--other','Test')) 1
foreach ($index in '0','99',[string]$mapTask.number) {
    Invoke-OfflineCheck "capture-wrong-$index" ($cli + $task + @($index,'missing',$tasks.reviewId,'--recording',$recordingFile)) 1
}
Invoke-OfflineCheck 'capture-reopen' ($cli + $taskList)
$afterCapture = Read-Utf8File (Join-Path $logDir 'capture-reopen.stdout.txt') | ConvertFrom-Json
if ($afterCapture.reviewId -ne $tasks.reviewId -or ($afterCapture.findings | Where-Object recordedChecks -ne 0)) {
    throw 'Reviewing evidence changed a stored outcome.'
}

$seriesId = Read-Utf8File (Join-Path $visitRoot 'recurrence.id')
$recurrences = @('history','visit-recurrences','-',$seriesId,'--db',$visitDb)
Invoke-OfflineCheck 'visit-recurrences' ($cli + $recurrences)
$review = Read-Utf8File (Join-Path $logDir 'visit-recurrences.stdout.txt') | ConvertFrom-Json
$pressureFinding = @($review.findings | Where-Object metricId -eq 'map')
if ($review.count -ne 2 -or $review.recordings.Count -ne 4 -or $pressureFinding.Count -ne 1 -or
    $pressureFinding[0].hits -ne 2 -or $pressureFinding[0].belowThreshold -ne 1) { throw 'Expected two recurring changes.' }
Invoke-OfflineCheck 'visit-recurrence-detail' ($cli + $recurrences + @([string]$pressureFinding[0].number))
$detail = (Read-Utf8File (Join-Path $logDir 'visit-recurrence-detail.stdout.txt') | ConvertFrom-Json).finding
if ($detail.hits[1].difference -ne 120 -or !$detail.possibleCause -or !$detail.nextCheck) { throw 'Missing evidence or next check.' }
$firstCause = $detail.hypotheses[0]
if ($detail.hypotheses.Count -lt 3 -or $firstCause.rank -ne 1 -or !$firstCause.reason -or !$firstCause.interpretation -or
    $firstCause.nextCheck -ne $detail.nextCheck -or $pressureFinding[0].leadingCauses[0].id -ne $firstCause.id -or
    $firstCause.title -ne $detail.possibleCause) { throw 'Inconsistent ranked causes in CLI overview and detail.' }
if ($detail.recommendation.causeId -ne $firstCause.id -or $detail.recommendation.step -ne $firstCause.nextCheck -or
    $pressureFinding[0].recommendation.causeId -ne $firstCause.id) { throw 'Unexpected initial recommendation.' }
if ($detail.plan.currentStep -ne 1 -or $detail.plan.completed.Count -ne 0 -or
    $detail.plan.remaining[0].causeId -ne $firstCause.id -or $detail.plan.total -ne $pressureFinding[0].totalChecks) {
    throw 'The initial plan must start with the recommendation.'
}
$assessment = $detail.plan.suggestion
if ($assessment.causeId -ne $firstCause.id -or $assessment.source -ne 'recording-comparison' -or
    $assessment.outcome -notin @('supports','contradicts','inconclusive') -or !$assessment.reason -or
    $assessment.evidence -notmatch 'kPa' -or $firstCause.result) { throw 'Expected an unsaved measurement suggestion.' }
Invoke-OfflineCheck 'visit-recurrence-profile' ($cli + $recurrences + @('--profile')) 1
Invoke-OfflineCheck 'visit-recurrence-zero' ($cli + $recurrences + @('0')) 1
Invoke-OfflineCheck 'visit-recurrence-range' ($cli + $recurrences + @('3')) 1
$record = @('history','visit-check','-',$seriesId,[string]$pressureFinding[0].number,$firstCause.id,'--db',$visitDb)
Invoke-OfflineCheck 'visit-check-record' ($cli + $record + @($review.reviewId,'contradicts','Test im Stand'))
$recorded = Read-Utf8File (Join-Path $logDir 'visit-check-record.stdout.txt') | ConvertFrom-Json
$tested = $recorded.finding.hypotheses | Where-Object id -eq $firstCause.id
if ($tested.rank -le 1 -or $tested.result.note -ne 'Test im Stand' -or $tested.result.source -ne 'manual-unverified' -or
    $tested.measurementSupport -ne $firstCause.support -or $tested.support -ne 'weakened') { throw 'Check did not change rank.' }
$suggestion = $recorded.finding.recommendation
$target = @($recorded.finding.hypotheses | Where-Object id -eq $suggestion.causeId)
if ($target.Count -ne 1 -or $target[0].result -or !$suggestion.reason -or $suggestion.step -ne $target[0].nextCheck -or
    $recorded.finding.nextCheck -ne $suggestion.step) { throw 'Expected a separate untested check.' }
$plan = $recorded.finding.plan
if ($plan.currentStep -ne 2 -or $plan.completed.Count -ne 1 -or $plan.completed[0].outcome -ne 'contradicts' -or
    $plan.completed[0].causeId -ne $firstCause.id -or $plan.remaining[0].causeId -ne $suggestion.causeId -or
    $plan.suggestion.causeId -ne $suggestion.causeId -or $plan.remaining.Count -ne ($plan.total - 1)) { throw 'Saved check did not advance the plan.' }
$capture = @('history','visit-capture','-',$seriesId,[string]$pressureFinding[0].number,$firstCause.id,'--db',$visitDb)
Invoke-OfflineCheck 'visit-capture-stale' ($cli + $capture + @($review.reviewId,'--manual','12','12','Test')) 1
Invoke-OfflineCheck 'visit-check-stale' ($cli + $record + @($review.reviewId,'supports')) 1
Invoke-OfflineCheck 'visit-check-reopen' ($cli + $recurrences)
$reopened = Read-Utf8File (Join-Path $logDir 'visit-check-reopen.stdout.txt') | ConvertFrom-Json
$savedFinding = $reopened.findings | Where-Object metricId -eq 'map'
if ($recorded.reviewId -ne $reopened.reviewId -or $savedFinding.recordedChecks -ne 1 -or
    $savedFinding.recommendation.causeId -ne $suggestion.causeId -or $savedFinding.nextCheck -ne $suggestion.step) {
    throw 'Reopened check differs.'
}
Invoke-OfflineCheck 'visit-check-clear' ($cli + $record + @($recorded.reviewId,'clear'))
$cleared = Read-Utf8File (Join-Path $logDir 'visit-check-clear.stdout.txt') | ConvertFrom-Json
if ($cleared.reviewId -ne $review.reviewId -or $cleared.finding.hypotheses[0].id -ne $firstCause.id -or
    $cleared.finding.plan.suggestion.evidence -ne $assessment.evidence -or
    $cleared.finding.plan.suggestion.outcome -ne $assessment.outcome -or
    $cleared.finding.recommendation.causeId -ne $firstCause.id -or $cleared.finding.plan.currentStep -ne 1) { throw 'Reset differs.' }
# A correction must replace the manual assessment without accumulating evidence.
Invoke-OfflineCheck 'visit-check-support' ($cli + $record + @($cleared.reviewId,'supports','  Prüfschritt Öltemperatur  '))
$supported = Read-Utf8File (Join-Path $logDir 'visit-check-support.stdout.txt') | ConvertFrom-Json
$positive = $supported.finding.hypotheses | Where-Object id -eq $firstCause.id
if ($positive.result.note -ne 'Prüfschritt Öltemperatur' -or $positive.result.outcome -ne 'supports' -or
    $positive.measurementSupport -ne $firstCause.support -or !$positive.result.savedUtc) { throw 'Manual support lost provenance.' }
Invoke-OfflineCheck 'visit-check-stale-clear' ($cli + $record + @($cleared.reviewId,'clear')) 1
Invoke-OfflineCheck 'visit-check-uncertain' ($cli + $record + @($supported.reviewId,'inconclusive'))
$uncertain = Read-Utf8File (Join-Path $logDir 'visit-check-uncertain.stdout.txt') | ConvertFrom-Json
$neutral = $uncertain.finding.hypotheses | Where-Object id -eq $firstCause.id
if ($neutral.result.outcome -ne 'inconclusive' -or $neutral.result.note -ne '' -or
    $neutral.support -ne $firstCause.support -or $neutral.result.source -ne 'manual-unverified') {
    throw 'Inconclusive result must keep its own identity without changing measurement support.'
}
$counterchecks = @($uncertain.finding.plan.counterchecks)
if ($counterchecks.Count -ne 1 -or $counterchecks[0].causeId -ne $firstCause.id -or
    $counterchecks[0].trigger -ne 'inconclusive' -or !$counterchecks[0].step -or !$counterchecks[0].reason -or
    $uncertain.finding.plan.recommendedCountercheckId -ne $firstCause.id -or $counterchecks[0].priority -ne 1 -or
    !$counterchecks[0].benefit.explanation -or $counterchecks[0].benefit.rankIfSupported -lt 1 -or
    $counterchecks[0].benefit.rankIfContradicted -lt 1 -or $counterchecks[0].capture.causeId -ne $firstCause.id) { throw 'Expected a separate countercheck for the unclear result.' }
$resources = @('history','visit-recurrences','-',$seriesId,[string]$pressureFinding[0].number,'--db',$visitDb)
Invoke-OfflineCheck 'countercheck-none' ($cli + $resources + @('--available','none','--minutes','1'))
$deferred = Read-Utf8File (Join-Path $logDir 'countercheck-none.stdout.txt') | ConvertFrom-Json
$blocked = $deferred.finding.plan.counterchecks[0]
if ($deferred.reviewId -ne $uncertain.reviewId -or $deferred.finding.plan.recommendedCountercheckId -or
    $null -ne $blocked.priority -or !$blocked.deferredReason -or $blocked.effort.minutes -lt 1 -or
    !$blocked.effort.requirement) { throw 'Deferred countercheck changed evidence or lost its explanation.' }
Invoke-OfflineCheck 'countercheck-fit' ($cli + $resources + @('--minutes',[string]$blocked.effort.minutes,'--available',$blocked.effort.source))
$fit = Read-Utf8File (Join-Path $logDir 'countercheck-fit.stdout.txt') | ConvertFrom-Json
if ($fit.reviewId -ne $uncertain.reviewId -or $fit.finding.plan.recommendedCountercheckId -ne $firstCause.id) {
    throw 'The available time and measurement source should fit exactly.'
}
Invoke-OfflineCheck 'countercheck-invalid-budget' ($cli + $resources + @('--minutes','0')) 1
Invoke-OfflineCheck 'countercheck-invalid-source' ($cli + $resources + @('--available','basic,unknown')) 1
Invoke-OfflineCheck 'visit-check-remove' ($cli + $record + @($uncertain.reviewId,'clear'))
$removed = Read-Utf8File (Join-Path $logDir 'visit-check-remove.stdout.txt') | ConvertFrom-Json
if ($removed.reviewId -ne $review.reviewId -or $removed.finding.plan.counterchecks.Count -ne 0 -or
    $null -ne $removed.finding.plan.recommendedCountercheckId) { throw 'Cleared review must recover the original assessment.' }
Invoke-OfflineCheck 'visit-check-already-clear' ($cli + $record + @($removed.reviewId,'clear')) 1
Invoke-OfflineCheck 'visit-check-profile-without-findings' ($cli + @('history','visit-check',$visitProfile,$visitId,
    '--profile','1',$firstCause.id,$removed.reviewId,'supports','--db',$visitDb)) 1
$metric = [string]$pressureFinding[0].number
Invoke-OfflineCheck 'visit-check-number-zero' ($cli + @('history','visit-check','-',$seriesId,'0',$firstCause.id,
    $removed.reviewId,'inconclusive','--db',$visitDb)) 1
Invoke-OfflineCheck 'visit-check-missing-cause' ($cli + @('history','visit-check','-',$seriesId,$metric,'unknown',
    $removed.reviewId,'supports','--db',$visitDb)) 1
Invoke-OfflineCheck 'visit-recurrences-unchanged' ($cli + $recurrences)
$unchanged = Read-Utf8File (Join-Path $logDir 'visit-recurrences-unchanged.stdout.txt') | ConvertFrom-Json
if ($unchanged.reviewId -ne $review.reviewId -or @($unchanged.findings | Where-Object recordedChecks -ne 0).Count) {
    throw 'Rejected edits must not change any manual result.'
}
# A valid token makes this a real write if a malformed option were silently accepted.
$editWithOptions = @('history','visit-check','-',$seriesId,$metric,'--db',$visitDb)
Invoke-OfflineCheck 'countercheck-reject-numeric-source' ($cli + $editWithOptions + @(
    '--available','64',$firstCause.id,$unchanged.reviewId,'inconclusive')) 1
Invoke-OfflineCheck 'countercheck-note-as-text' ($cli + $editWithOptions + @(
    '--minutes','1','--available','none',$firstCause.id,$unchanged.reviewId,'inconclusive','--minutes'))
$withNote = Read-Utf8File (Join-Path $logDir 'countercheck-note-as-text.stdout.txt') | ConvertFrom-Json
$item = $withNote.finding.hypotheses | Where-Object id -eq $firstCause.id
if ($item.result.note -cne '--minutes' -or $withNote.finding.plan.recommendedCountercheckId -or
    !$withNote.finding.plan.counterchecks[0].deferredReason) { throw 'Decision note and options must be independent.' }
Invoke-OfflineCheck 'countercheck-all-sources' ($cli + $resources + @(
    '--available','basic,extended,pressure,target,independent,context','--minutes','1440'))
$allSources = Read-Utf8File (Join-Path $logDir 'countercheck-all-sources.stdout.txt') | ConvertFrom-Json
if ($allSources.reviewId -ne $withNote.reviewId -or $allSources.finding.plan.recommendedCountercheckId -ne $firstCause.id) {
    throw 'All sources and the maximum time must restore the recommendation without changing the saved note.'
}
Invoke-OfflineCheck 'countercheck-defaults' ($cli + $resources)
$defaults = Read-Utf8File (Join-Path $logDir 'countercheck-defaults.stdout.txt') | ConvertFrom-Json
if ($defaults.reviewId -ne $withNote.reviewId -or $null -ne $defaults.finding.resources.minutes -or
    $defaults.finding.plan.recommendedCountercheckId -ne $firstCause.id) { throw 'The filter must not persist.' }
Invoke-OfflineCheck 'countercheck-clear-note' ($cli + $record + @($withNote.reviewId,'clear'))
$reset = Read-Utf8File (Join-Path $logDir 'countercheck-clear-note.stdout.txt') | ConvertFrom-Json
if ($reset.reviewId -ne $review.reviewId -or $reset.finding.plan.completed.Count) { throw 'Review not restored.' }
Invoke-OfflineCheck 'visit-restore-conflict' ($cli + $restoreVisit + @('--confirm')) 1
Invoke-OfflineCheck 'visit-previous' ($cli + @('history','visit-summary',$visitProfile,$visitId,'3','--db',$visitDb))
if ((Read-Utf8File (Join-Path $logDir 'visit-previous.stdout.txt')) -ne (Read-Utf8File (Join-Path $logDir 'visit-summary.stdout.txt'))) {
    throw 'Original visit changed after restore.'
}

Invoke-OfflineCheck 'help-visit' ($cli + @('help','visit-report'))
if ((Read-Utf8File (Join-Path $logDir 'help-visit.stdout.txt')) -notmatch 'visit-report NEW.html') {
    throw 'Missing visit-report help.'
}
Invoke-OfflineCheck 'next-set' ($cli + @('next-check','demo','set'))
Invoke-OfflineCheck 'next-gap' ($cli + @('next-check','demo','gap'))
$setReview = Read-Utf8File (Join-Path $logDir 'next-set.stdout.txt') | ConvertFrom-Json
$gapReview = Read-Utf8File (Join-Path $logDir 'next-gap.stdout.txt') | ConvertFrom-Json
if ($setReview.alternatives.Count -ne 2 -or $setReview.quality.pairs -ne 6 -or
    $gapReview.alternatives.Count -ne 0 -or $gapReview.quality.pairs -ne 5) {
    throw 'Next investigation lost evidence or evaluated a missing phase.'
}
$driveFixture = Join-Path $logDir 'visit-drive.json'
$referenceFixture = Join-Path $logDir 'my-reference.json'
$reportFixture = Join-Path $logDir 'private-visit.html'
Invoke-OfflineCheck 'drive-sample' ($cli + @('telemetry','--demo','--seconds','6','--out',$driveFixture))
Invoke-OfflineCheck 'drive-no-overwrite' ($cli + @('telemetry','--demo','--out',$driveFixture)) 1
Invoke-OfflineCheck 'drive-quality' ($cli + @('quality','key-on',$driveFixture))
Invoke-OfflineCheck 'mark-reference' ($cli + @('reference-drive','mark','-',$driveFixture,'offline example','stable synthetic data',$referenceFixture))
Invoke-OfflineCheck 'reject-self-reference' ($cli + @('reference-drive','compare','-',$referenceFixture,$driveFixture)) 1
Invoke-OfflineCheck 'visit-html' ($cli + @('visit-report',$reportFixture,'--live',$driveFixture,'--fault-lab','multi'))
$reportText = Read-Utf8File $reportFixture
if ($reportText -notmatch 'SIMULATION' -or $reportText -notmatch 'P0300' -or $reportText -match 'ATSH7E0|ATCRA7E8|receivedUtc') {
    throw 'Visit HTML lacks the simulation label, loses fault codes or exposes transport data.'
}
Invoke-OfflineCheck 'visit-no-overwrite' ($cli + @('visit-report',$reportFixture,'--no-codes')) 1
Invoke-OfflineCheck 'visit-no-duplicate' ($cli + @('visit-report',(Join-Path $logDir 'duplicate.html'),'--vehicle','A','--vehicle','B')) 1
Invoke-OfflineCheck 'thermostat-invalid-codes' ($cli + @('thermostat-review',$driveFixture,'--codes',',')) 1
if ($reportText -ne (Read-Utf8File $reportFixture)) { throw 'Existing HTML changed.' }
Invoke-OfflineCheck 'worker-status' ($cli + @('status'))
$workerInfo = Read-Utf8File (Join-Path $logDir 'worker-status.stdout.txt') | ConvertFrom-Json
if ($workerInfo.version -ne ([xml](Get-Content -Raw -LiteralPath 'Directory.Build.props')).Project.PropertyGroup.Version -or
    $workerInfo.nativeMessageSize -ne 4152 -or $workerInfo.architecture -notin 'x86','x64','arm64' -or
    !$workerInfo.os -or $workerInfo.liveEcu -ne 'experimental-mode01-mode03-and-engine-uds' -or
    $workerInfo.mode -ne 'read-only-development' -or !$workerInfo.hardwareProbe -or !$workerInfo.pinnedEcu -or !$workerInfo.elm327) {
    throw "Incomplete worker status. Private logs: $logDir"
}
foreach ($way in 'j2534','elm') {
    Invoke-OfflineCheck "worker-check-$way" ($cli + @('worker-check',$way))
    $startup = Read-Utf8File (Join-Path $logDir "worker-check-$way.stdout.txt") | ConvertFrom-Json
    $expectedMode = if ($way -eq 'elm') { 'ELM327' } else { 'J2534' }
    if ($startup.schema -ne 'autodiag.worker-startup.v1' -or $startup.source -ne 'offline-worker-status' -or
        $startup.mode -ne $expectedMode -or $startup.state -ne 'compatible' -or !$startup.compatible -or
        $startup.timeoutSeconds -ne 10 -or $null -eq $startup.elapsedMs -or $startup.elapsedMs -lt 0) {
        throw "Unexpected worker startup report for $way. Private logs: $logDir"
    }
}
Invoke-OfflineCheck 'worker-check-reject-extra' ($cli + @('worker-check','elm','extra')) -ExpectedExit 1
Invoke-OfflineCheck 'adapter-lab' ($cli + @('adapter-lab','suite'))
Invoke-OfflineCheck 'gra-lab' ($cli + @('gra-lab','suite'))
$gra = Read-Utf8File (Join-Path $logDir 'gra-lab.stdout.txt') | ConvertFrom-Json
if ($gra.source -ne 'simulation' -or $gra.total -ne 9 -or $gra.passed -ne $gra.total) { throw 'GRA simulation failed.' }
Invoke-OfflineCheck 'gra-capture' ($cli + @('gra-lab','capture','transfer'))
Invoke-OfflineCheck 'gra-definitions' ($cli + @('gra-lab','definitions'))
foreach ($name in 'gra-capture','gra-definitions') {
    Read-Utf8File (Join-Path $logDir "$name.stdout.txt") | Write-Utf8File -LiteralPath (Join-Path $logDir "$name.json")
}
Invoke-OfflineCheck 'gra-review' ($cli + @('gra-review',(Join-Path $logDir 'gra-capture.json'),(Join-Path $logDir 'gra-definitions.json')))
$review = Read-Utf8File (Join-Path $logDir 'gra-review.stdout.txt') | ConvertFrom-Json
if ($review.source -ne 'simulation' -or $review.brakeComparison -ne 'agree' -or
    ($review.tracks | Where-Object { $_.signal.step -eq 'set' -and $_.signal.channel -eq '01' }).state -ne 'unchanged') {
    throw 'GRA file review failed.'
}
Invoke-OfflineCheck 'gra-cycle-lab' ($cli + @('gra-cycle','suite'))
$cycles = Read-Utf8File (Join-Path $logDir 'gra-cycle-lab.stdout.txt') | ConvertFrom-Json
if ($cycles.source -ne 'simulation' -or $cycles.total -ne 6 -or $cycles.passed -ne $cycles.total) { throw 'Cycle simulations failed.' }
$cycleA = Join-Path $logDir 'cycle-a.json'
$cycleB = Join-Path $logDir 'cycle-b.json'
Invoke-OfflineCheck 'gra-cycle-sample' ($cli + @('gra-cycle','sample','set','A'))
Read-Utf8File (Join-Path $logDir 'gra-cycle-sample.stdout.txt') | Write-Utf8File -LiteralPath $cycleA
Invoke-OfflineCheck 'gra-cycle-pack' ($cli + @('gra-cycle','pack',(Join-Path $logDir 'gra-capture.json'),(Join-Path $logDir 'gra-definitions.json'),'-','B','failed','-',$cycleB))
Invoke-OfflineCheck 'gra-cycle-series' ($cli + @('gra-cycle','series',$cycleA,$cycleB))
Invoke-OfflineCheck 'gra-cycle-duplicate' ($cli + @('gra-cycle','series',$cycleA,$cycleA)) 1
Invoke-OfflineCheck 'gra-cycle-compare' ($cli + @('gra-cycle','compare',$cycleA,$cycleB))
$pair = Read-Utf8File (Join-Path $logDir 'gra-cycle-compare.stdout.txt') | ConvertFrom-Json
if ($pair.source -ne 'simulation' -or $pair.changed -ne 1 -or $pair.same -ne 11 -or
    $pair.rows[0].step -ne 'set' -or $pair.rows[0].module -ne '01' -or $pair.rows[0].changedPhases[0] -ne 'during' -or
    $null -ne $pair.b.capturedUtc -or $null -ne $pair.b.context.supplyVolts) { throw 'Cycle file comparison failed.' }
if ($pair.plan.complete -ne 12 -or $pair.plan.planned -ne 12 -or $pair.plan.open.Count -ne 1) { throw 'Cycle follow-up failed.' }
$cycleHtml = Join-Path $logDir 'cycles.html'
Invoke-OfflineCheck 'gra-cycle-html' ($cli + @('gra-cycle','html',$cycleA,$cycleB,$cycleHtml))
Invoke-OfflineCheck 'gra-cycle-no-overwrite' ($cli + @('gra-cycle','html',$cycleA,$cycleB,$cycleHtml)) 1
if ((Read-Utf8File $cycleHtml) -notmatch '01 SET') { throw 'Cycle test sheet failed.' }
$seriesFile = Join-Path $logDir 'supply.json'
$seriesHtml = Join-Path $logDir 'supply.html'
Invoke-OfflineCheck 'supply-sample' ($cli + @('supply-review','sample'))
Read-Utf8File (Join-Path $logDir 'supply-sample.stdout.txt') | Write-Utf8File -LiteralPath $seriesFile
Invoke-OfflineCheck 'supply-review' ($cli + @('supply-review',$seriesFile))
$series = Read-Utf8File (Join-Path $logDir 'supply-review.stdout.txt') | ConvertFrom-Json
if ($series.source -ne 'simulation' -or $series.firstStop -ne 2 -or $series.gaps -ne 1 -or $series.min -ne 11.79) { throw 'Voltage replay failed.' }
Invoke-OfflineCheck 'supply-html' ($cli + @('supply-review',$seriesFile,$seriesHtml))
if ((Read-Utf8File $seriesHtml) -notmatch '11,79 V') { throw 'Voltage test sheet failed.' }
foreach ($slot in 'A','B') {
    Invoke-OfflineCheck "stand-session-$slot" ($cli + @('stand-session','sample',$slot))
    Read-Utf8File (Join-Path $logDir "stand-session-$slot.stdout.txt") | Write-Utf8File -LiteralPath (Join-Path $logDir "session-$slot.json")
}
$logA = Join-Path $logDir 'session-A.json'
$logB = Join-Path $logDir 'session-B.json'
Invoke-OfflineCheck 'stand-session-pair' ($cli + @('stand-session','review',$logA,$logB))
$sessions = Read-Utf8File (Join-Path $logDir 'stand-session-pair.stdout.txt') | ConvertFrom-Json
if ($sessions.source -ne 'simulation' -or $sessions.signals.changed -ne 1 -or $sessions.b.reportedCruise -ne 'failed') { throw 'Stand session pair failed.' }
if ($sessions.signals.plan.contrasts[0].pattern -ne 'failed-only' -or $sessions.signals.plan.contrasts[0].failedSlot -ne 'B' -or $sessions.stopChecks.Count -ne 0) { throw 'SET contrast lost.' }
Invoke-OfflineCheck 'stand-session-html' ($cli + @('stand-session','html',$logA,$logB,(Join-Path $logDir 'pair.html')))
$manual = Join-Path $logDir 'manual-session.json'
Invoke-OfflineCheck 'stand-session-create' ($cli + @('stand-session','create',[guid]::NewGuid().ToString('N'),'Start1','-','on','unknown','open-timeout','-','-','-',$manual))
Invoke-OfflineCheck 'stand-session-abort' ($cli + @('stand-session','review',$manual))
$abort = Read-Utf8File (Join-Path $logDir 'stand-session-abort.stdout.txt') | ConvertFrom-Json
if (!$abort.a.hasStop -or $null -ne $abort.a.supply -or $null -ne $abort.a.ignitionUtc) { throw 'Timeout record lost or missing data fabricated.' }
if ($abort.stopChecks[0].kind -ne 'open-timeout' -or $abort.stopChecks[0].probes.Count -ne 0) { throw 'Opening timeout not isolated.' }
Invoke-OfflineCheck 'stand-session-reject-mixed' ($cli + @('stand-session','review',$manual,$logB)) 1
Invoke-OfflineCheck 'elm-fault-suite' ($cli + @('elm-fault-lab','suite'))
$ef = Read-Utf8File (Join-Path $logDir 'elm-fault-suite.stdout.txt') | ConvertFrom-Json
if ($ef.source -ne 'simulation' -or $ef.total -lt 31 -or $ef.total -ne $ef.passed -or !$workerInfo.elmMode03) { throw 'ELM Mode 03 lab failed.' }
Invoke-OfflineCheck 'elm-fault-multi' ($cli + @('elm-fault-lab','run','multi'))
Invoke-OfflineCheck 'gra-module-faults' ($cli + @('gra-module-faults','examples/gra-module-faults-demo.json'))
$graFaults = Read-Utf8File (Join-Path $logDir 'gra-module-faults.stdout.txt') | ConvertFrom-Json
if ($graFaults.liveAllowed -ne $false -or $graFaults.modules.Count -ne 2 -or
    $graFaults.modules[0].codes[0] -ne '123456' -or $graFaults.modules[1].outcome -ne 'reported-empty') {
    throw 'Unexpected offline GRA module results.'
}
Invoke-OfflineCheck 'gra-module-plan' ($cli + @('gra-module-faults','examples/reference-baseline-demo.json'))
Invoke-OfflineCheck 'gd101-tp20-plan' ($cli + @('gd101-tp20','plan'))
Invoke-OfflineCheck 'tp-inspect' ($cli + @('gd101-tp20','inspect','examples/gd101-tp20-observation.json'))
$observed = Read-Utf8File (Join-Path $logDir 'tp-inspect.stdout.txt') | ConvertFrom-Json
if ($observed.declaredDestination -ne $null -or $observed.observedTarget -ne '59' -or
    $observed.partCandidate -ne 'DEMO0000019' -or $observed.liveAllowed -ne $false) { throw 'Unexpected TP observation.' }
Invoke-OfflineCheck 'tp-gateway-record' ($cli + @('gd101-tp20','gateway-record','examples/gd101-gateway-record.json'))
Invoke-OfflineCheck 'tp-gateway-trace' ($cli + @('gd101-tp20','gateway-trace','examples/gd101-gateway-trace.json'))
Invoke-OfflineCheck 'tp-first' ($cli + @('gd101-tp20','gateway-trace','examples/gd101-gateway-first.json'))
$firstTrace = Read-Utf8File (Join-Path $logDir 'tp-first.stdout.txt') | ConvertFrom-Json
if ($firstTrace.state -ne 'identity-first' -or $firstTrace.firstService -ne '1A 9B' -or
    !$firstTrace.timingAvailable -or $firstTrace.services.Count -ne 1 -or $firstTrace.routeConfirmed -ne $false -or
    $firstTrace.liveAllowed -ne $false) { throw 'Unexpected first-service comparison.' }
foreach ($testCase in 'ok','drop') {
    Invoke-OfflineCheck "tp-supervise-$testCase" ($cli + @('gd101-tp20','supervise',$testCase))
    $supervised = Read-Utf8File (Join-Path $logDir "tp-supervise-$testCase.stdout.txt") | ConvertFrom-Json
    if ($supervised.source -ne 'simulation' -or $supervised.address -ne '19' -or $supervised.liveAllowed -ne $false -or
        $supervised.routeConfirmed -ne $false -or !$supervised.deviceClosed -or
        ($testCase -eq 'ok' -and (!$supervised.complete -or $supervised.identity.service -ne '1A 9B')) -or
        ($testCase -eq 'drop' -and ($supervised.complete -or $supervised.state -ne 'supply-stop' -or $supervised.identity))) {
        throw "Unexpected supervised test $testCase."
    }
}
$traceResult = Read-Utf8File (Join-Path $logDir 'tp-gateway-trace.stdout.txt') | ConvertFrom-Json
if ($traceResult.liveAllowed -ne $false -or $traceResult.routeConfirmed -ne $false -or !$traceResult.channelClosed -or
    $traceResult.framesChecked -ne 55 -or $traceResult.source -ne 'simulation' -or
    $traceResult.observedTarget -ne '68' -or $traceResult.partCandidate -ne 'DEMO0000019' -or
    ($traceResult.services.bytes -join ',') -ne '152,48,17' -or ($traceResult.pairs.candidateHex -join ',') -ne '52,65,68') {
    throw 'Unexpected offline gateway trace.'
}
$gateway = Read-Utf8File (Join-Path $logDir 'tp-gateway-record.stdout.txt') | ConvertFrom-Json
if ($gateway.liveAllowed -ne $false -or ($gateway.pairs.candidateHex -join ',') -ne '52,65,68' -or
    $gateway.state -ne 'pattern-unverified') { throw 'Unexpected gateway comparison.' }
$tpPlan = Read-Utf8File (Join-Path $logDir 'gd101-tp20-plan.stdout.txt') | ConvertFrom-Json
if ((($tpPlan | ForEach-Object { $_.address }) -join ',') -ne '19,03,16' -or ($tpPlan | Where-Object { $_.liveAllowed -ne $false -or $_.missing -notcontains 'tp-destination' })) {
    throw 'Unexpected TP 2.0 route claim.'
}
foreach ($moduleId in '19','03','16') {
    Invoke-OfflineCheck "tp-abi-$moduleId" ($cli + @('gd101-tp20','abi',$moduleId))
    $abi = Read-Utf8File (Join-Path $logDir "tp-abi-$moduleId.stdout.txt") | ConvertFrom-Json
    if ($abi.address -ne $moduleId -or $abi.liveAllowed -ne $false -or !$abi.complete -or !$abi.closed -or
        $abi.source -ne 'simulation' -or $abi.messageSize -ne 4152 -or $abi.sent -ne 6 -or $abi.received -ne 12 -or
        $abi.observation.partCandidate -ne "DEMO00000$moduleId" -or $abi.observation.liveAllowed -ne $false) {
        throw "Unexpected J2534 simulation for $moduleId."
    }
    Invoke-OfflineCheck "gd101-tp20-$moduleId" ($cli + @('gd101-tp20','review',"examples/gd101-tp20-$moduleId.json"))
    $tp = Read-Utf8File (Join-Path $logDir "gd101-tp20-$moduleId.stdout.txt") | ConvertFrom-Json
    if ($tp.address -ne $moduleId -or $tp.source -ne 'simulation' -or $tp.liveAllowed -ne $false -or
        !$tp.complete -or $tp.framesChecked -ne 11 -or $tp.state -ne 'positive-option-unverified') {
        throw "Unexpected TP 2.0 replay for $moduleId."
    }
    Invoke-OfflineCheck "gd101-id-$moduleId" ($cli + @('gd101-id','review',"examples/gd101-id-$moduleId.json"))
    $firstId = Read-Utf8File (Join-Path $logDir "gd101-id-$moduleId.stdout.txt") | ConvertFrom-Json
    if ($firstId.address -ne $moduleId -or !$firstId.complete -or $firstId.liveAllowed -ne $false -or
        $firstId.observations.Count -ne 2 -or $firstId.source -ne 'simulation' -or
        ($firstId.matchedCommands[-3..-1] -join ',') -ne '22F187,ATRV,22F189') {
        throw "Unexpected first identification for $moduleId."
    }
    Invoke-OfflineCheck "gd101-id-stop-$moduleId" ($cli + @('gd101-id','simulate',$moduleId,'no-route'))
    $stoppedId = Read-Utf8File (Join-Path $logDir "gd101-id-stop-$moduleId.stdout.txt") | ConvertFrom-Json
    if ($stoppedId.state -ne 'route-open' -or $stoppedId.matchedCommands.Count -ne 0 -or $stoppedId.complete) {
        throw "First identification continued without a route for $moduleId."
    }
}
foreach ($moduleId in '03','16') {
    Invoke-OfflineCheck "gra-virtual-$moduleId" ($cli + @('gra-direct','simulate',$moduleId,'mismatch'))
    $virtualRead = Read-Utf8File (Join-Path $logDir "gra-virtual-$moduleId.stdout.txt") | ConvertFrom-Json
    if ($virtualRead.sentFrames.Count -ne 2 -or $virtualRead.report.outcome -ne 'identity-mismatch') {
        throw "Virtual $moduleId continued after mismatched software."
    }
    Invoke-OfflineCheck "gra-direct-$moduleId" ($cli + @('gra-direct','review',"examples/gra-direct-$moduleId.json"))
    $direct = Read-Utf8File (Join-Path $logDir "gra-direct-$moduleId.stdout.txt") | ConvertFrom-Json
    if ($direct.liveAllowed -ne $false -or $direct.address -ne $moduleId -or
        ($direct.steps.request -join ',') -ne '22F187,22F189,1902FF' -or
        ($moduleId -eq '03' -and ($direct.faults.codes -join ',') -ne '123456,654321') -or
        ($moduleId -eq '16' -and $direct.outcome -ne 'positive-empty')) {
        throw "Unexpected offline identity or DTC result for $moduleId."
    }
}
$multi = Read-Utf8File (Join-Path $logDir 'elm-fault-multi.stdout.txt') | ConvertFrom-Json
if (($multi.result.report.codes -join ',') -ne 'P0133,P0420,P0100,P0300' -or $multi.result.report.source -ne 'simulation') { throw 'ELM multi-frame codes missing.' }
Invoke-OfflineCheck 'elm-fault-no-consent' ($cli + @('elm-faults','COM99',('A' * 64),'--confirm-stationary-stable')) 1
$refused = Read-Utf8File (Join-Path $logDir 'elm-fault-no-consent.stderr.txt') | ConvertFrom-Json
if ($refused.type -ne 'ArgumentException' -or $refused.error -notlike '*--confirm-0100-03*') { throw 'Missing ELM Mode 03 consent not rejected.' }
Invoke-OfflineCheck 'elm-lab' ($cli + @('elm-lab','suite'))
$elmAnswer = Join-Path $logDir 'elm-answer.json'
$elmSheet = Join-Path $logDir 'elm-sheet.html'
Invoke-OfflineCheck 'elm-capture' ($cli + @('elm-lab','capture','low'))
Copy-Item -LiteralPath (Join-Path $logDir 'elm-capture.stdout.txt') -Destination $elmAnswer
Invoke-OfflineCheck 'elm-review' ($cli + @('elm-review',$elmAnswer,$elmSheet))
$elmReview = Read-Utf8File (Join-Path $logDir 'elm-review.stdout.txt') | ConvertFrom-Json
if ($elmReview.source -ne 'simulation' -or !$elmReview.stop -or $elmReview.voltage -ne 11.79 -or
    $elmReview.phases.Count -ne 4 -or !(Select-String -Quiet -LiteralPath $elmSheet -Pattern '11,79 V') -or
    (Select-String -Quiet -LiteralPath $elmSheet -Pattern '31312E3739560D3E|DEMO')) {
    throw "Invalid ELM replay or raw data exposed. Private logs: $logDir"
}
Invoke-OfflineCheck 'elm-review-no-overwrite' ($cli + @('elm-review',$elmAnswer,$elmSheet)) -ExpectedExit 1
Invoke-OfflineCheck 'elm-review-series' ($cli + @('supply-review',$elmAnswer))
$elmPoint = Read-Utf8File (Join-Path $logDir 'elm-review-series.stdout.txt') | ConvertFrom-Json
if ($elmPoint.source -ne 'simulation' -or $elmPoint.firstStop -ne 1 -or $elmPoint.min -ne 11.79) {
    throw "ELM supply projection failed. Private logs: $logDir"
}
$altered = Read-Utf8File $elmAnswer | ConvertFrom-Json
$altered.voltage = 12.6
$altered | ConvertTo-Json -Depth 10 | Write-Utf8File -LiteralPath (Join-Path $logDir 'elm-altered.json')
Invoke-OfflineCheck 'elm-reject-contradiction' ($cli + @('elm-review',(Join-Path $logDir 'elm-altered.json'))) -ExpectedExit 1
$elm = Read-Utf8File (Join-Path $logDir 'elm-lab.stdout.txt') | ConvertFrom-Json
$low = $elm.runs | Where-Object scenario -eq 'low'
if ($elm.source -ne 'simulation' -or $elm.total -ne 11 -or $elm.passed -ne $elm.total -or
    $low.result.voltage -ne 11.79 -or !$low.result.stop -or $low.result.state -ne 'voltage-out-of-range') {
    throw 'ELM327 simulation or low voltage check failed.'
}
Invoke-OfflineCheck 'elm-requires-consent' ($cli + @('elm-probe','COM99',('A' * 64))) 1
$deniedElm = Read-Utf8File (Join-Path $logDir 'elm-requires-consent.stderr.txt') | ConvertFrom-Json
if ($deniedElm.type -ne 'ArgumentException' -or $deniedElm.error -notlike '*--confirm-stationary*') {
    throw 'ELM327 consent check failed.'
}
Invoke-OfflineCheck 'lifecycle-lab' ($cli + @('lifecycle-lab','suite'))
Invoke-OfflineCheck 'probe-lab' ($cli + @('probe-lab','suite'))
$lab = Read-Utf8File (Join-Path $logDir 'probe-lab.stdout.txt') | ConvertFrom-Json
if ($lab.source -ne 'simulation' -or $lab.passed -ne 14 -or $lab.total -ne 14 -or
    ($lab.runs | Where-Object scenario -eq 'no-voltage-export').outcome -ne 'voltage-unavailable') {
    throw "Synthetic probe suite did not produce the expected results. Private logs: $logDir"
}
Invoke-OfflineCheck 'stand-lab' ($cli + @('stand-lab','suite'))
Invoke-OfflineCheck 'motor-preview' ($cli + @('motor-preview','101','62F18744454D4F','62F1885357','-'))
$motor = Read-Utf8File (Join-Path $logDir 'motor-preview.stdout.txt') | ConvertFrom-Json
if ($motor.source -ne 'offline-unverified' -or $motor.identities[0].part.text -ne 'DEMO' -or
    $motor.identities[0].software.text -ne 'SW' -or $null -ne $motor.identities[0].candidate) { throw 'Incorrect identity preview.' }
$stand = Read-Utf8File (Join-Path $logDir 'stand-lab.stdout.txt') | ConvertFrom-Json
$drop = $stand.runs | Where-Object scenario -eq 'voltage-drop'
if ($stand.source -ne 'simulation' -or $stand.total -ne 5 -or $stand.passed -ne 5 -or
    $drop.supply.min -ne 11.79 -or $null -ne $drop.route -or $null -ne $drop.engine) { throw 'Stand test stop failed.' }
Invoke-OfflineCheck 'probe-lab-double-failure' ($cli + @('probe-lab','run','version-and-close-fail'))
$dual = Read-Utf8File (Join-Path $logDir 'probe-lab-double-failure.stdout.txt') | ConvertFrom-Json
if ($dual.source -ne 'simulation' -or $dual.outcome -ne 'probe-failed' -or -not $dual.matchesExpectation -or
    $dual.errors.Count -ne 2 -or $dual.phases[-1].stage -ne 'Close' -or $dual.phases[-1].state -ne 'Failed') {
    throw "Synthetic probe lost the version or cleanup failure. Private logs: $logDir"
}
Invoke-OfflineCheck 'driver-file-check' ($cli + @('driver-file-check','src/OBDetektiv.J2534/bin/Release/net10.0/OBDetektiv.J2534.dll'))
$pe = Read-Utf8File (Join-Path $logDir 'driver-file-check.stdout.txt') | ConvertFrom-Json
if ($pe.source -ne 'offline-driver-file' -or -not $pe.isDll -or $pe.api -ne 'unregistered' -or
    $pe.canExports.entries.Count -ne 6 -or $pe.canExports.liveAllowed -ne $false -or
    $pe.canExports.abiVerified -ne $false -or @($pe.canExports.entries | Where-Object state -ne 'missing').Count -ne 0 -or
    $pe.sha256 -notmatch '^[0-9A-F]{64}$' -or $pe.probeCandidate -or $pe.probeExports.requiredPresent -or
    ($pe.probeExports.entries | Where-Object name -eq 'PassThruReadVersion').state -ne 'missing') {
    throw "File inspection did not distinguish a managed DLL from a probe candidate. Private logs: $logDir"
}
$fixtureDll = 'src/OBDetektiv.J2534/bin/Release/net10.0/OBDetektiv.J2534.dll'
$fixtureHash = (Get-FileHash -LiteralPath $fixtureDll).Hash.ToLowerInvariant()
Invoke-OfflineCheck 'driver-file-check-pinned' ($cli + @('driver-file-check',$fixtureDll,'--sha256',$fixtureHash))
$verifiedPin = Read-Utf8File (Join-Path $logDir 'driver-file-check-pinned.stdout.txt') | ConvertFrom-Json
if (-not $verifiedPin.matchesExpectedSha256 -or $verifiedPin.probeCandidate -or $verifiedPin.registeredLibraryPath) {
    throw "File hash comparison incorrectly prepared a registered probe. Private logs: $logDir"
}
Invoke-OfflineCheck 'driver-file-check-changed-hash' ($cli + @('driver-file-check',$fixtureDll,'--sha256',('0' * 64))) -ExpectedExit 1
$badPin = Read-Utf8File (Join-Path $logDir 'driver-file-check-changed-hash.stdout.txt') | ConvertFrom-Json
if ($badPin.matchesExpectedSha256 -ne $false -or $badPin.sha256 -ne $verifiedPin.sha256) {
    throw "Mismatched file digest did not return its own finding. Private logs: $logDir"
}
Invoke-OfflineCheck 'probe-requires-explicit-confirmation' ($cli + @('probe','offline-test-placeholder')) -ExpectedExit 1
$deniedProbe = Read-Utf8File (Join-Path $logDir 'probe-requires-explicit-confirmation.stderr.txt') | ConvertFrom-Json
if ($deniedProbe.type -ne 'ArgumentException' -or $deniedProbe.error -notlike '*--confirm erforderlich*') {
    throw "Unconfirmed probe did not stop at the public argument check. Private logs: $logDir"
}
Invoke-OfflineCheck 'probe-rejects-malformed-pin' ($cli + @('probe','offline-test-placeholder','--confirm','--sha256','invalid-fixture-hash')) -ExpectedExit 1
$invalidPin = Read-Utf8File (Join-Path $logDir 'probe-rejects-malformed-pin.stderr.txt') | ConvertFrom-Json
if ($invalidPin.type -ne 'ArgumentException' -or $invalidPin.error -notlike '*64 Hexzeichen*') {
    throw "Malformed fingerprint did not stop at the public argument check. Private logs: $logDir"
}
$probeFixtureId = 'c8c2782076654b3b9184f650b288aa32'
$probeResponse = Join-Path $logDir 'test-adapter-probe.json'
$probeJournal = Join-Path $logDir "$probeFixtureId.jsonl"
$interruptedProbeJournal = Join-Path $logDir 'test-probe-timeout.jsonl'
$probeJson = @{
    source='hardware-probe'; driverId='private-synthetic-driver-fixture'; firmware='test-fw'; dllVersion='test-dll'; apiVersion='04.04'
    status='Artificial fixture only'; supplyVoltage=$null; voltageStatus='unsupported'; journalRunId=$probeFixtureId
    assessment=@{ state='within-development-limits'; detail='This supplied assessment must be ignored' }
}
$probeJson | ConvertTo-Json -Depth 4 | Write-Utf8File -LiteralPath $probeResponse
$probeStages = 'Process:Enter','Open:Enter','Open:Completed','Version:Enter','Version:Completed','Voltage:Enter','Voltage:Completed','Close:Enter','Close:Completed','Process:Completed'
function Write-ProbeJournalFixture([string[]]$Stages) {
    foreach ($phase in $Stages) {
        $stage,$state = $phase.Split(':')
        @{schema='autodiag.worker-stage.v1'; utc='2026-01-01T08:30:00Z'; stage=$stage; state=$state} | ConvertTo-Json -Compress
    }
}
Write-ProbeJournalFixture $probeStages | Write-Utf8File -LiteralPath $probeJournal
Write-ProbeJournalFixture ($probeStages[0..7] + 'Process:TimedOut') | Write-Utf8File -LiteralPath $interruptedProbeJournal
Invoke-OfflineCheck 'probe-evidence-review' ($cli + @('probe-review',$probeResponse,$probeJournal))
$probeText = Read-Utf8File (Join-Path $logDir 'probe-evidence-review.stdout.txt')
$savedProbe = $probeText | ConvertFrom-Json
if ($savedProbe.source -ne 'offline-unverified' -or $savedProbe.journal.association -ne 'matching-recorded-id' -or
    $savedProbe.journal.state -ne 'probe-phases-returned' -or $savedProbe.result.assessment.state -ne 'voltage-unavailable' -or
    $probeText -match 'private-synthetic-driver-fixture|This supplied assessment') {
    throw "Probe evidence did not keep recorded phase return separate from voltage and identifiers. Private logs: $logDir"
}
Invoke-OfflineCheck 'probe-evidence-journal-only' ($cli + @('probe-review','--journal',$interruptedProbeJournal))
$interruptedProbe = Read-Utf8File (Join-Path $logDir 'probe-evidence-journal-only.stdout.txt') | ConvertFrom-Json
if ($null -ne $interruptedProbe.result -or $interruptedProbe.journal.state -ne 'incomplete-probe' -or
    $interruptedProbe.journal.timeline.finding -ne 'worker-timeout' -or $null -ne $interruptedProbe.journal.timeline.phases[-1].elapsedMs -or
    $interruptedProbe.journal.review.processStatus -ne 'TimedOut' -or $interruptedProbe.journal.review.unclosedStages[0] -ne 'Close') {
    throw "Probe journal timeout was not distinguished from a recorded close. Private logs: $logDir"
}
$failedOpen = Join-Path $logDir 'test-probe-open-failed.jsonl'
Write-ProbeJournalFixture @('Process:Enter','Open:Enter','Open:Failed','Process:Failed') | Write-Utf8File -LiteralPath $failedOpen
Invoke-OfflineCheck 'probe-evidence-open-failed' ($cli + @('probe-review','--journal',$failedOpen))
$failure = Read-Utf8File (Join-Path $logDir 'probe-evidence-open-failed.stdout.txt') | ConvertFrom-Json
if ($failure.journal.timeline.finding -ne 'open-failed' -or $null -ne $failure.result -or $failure.nextCheck -match '0x') {
    throw "Failed Open was not distinguished from a worker timeout. Private logs: $logDir"
}
Invoke-OfflineCheck 'probe-evidence-reject-misleading-file' ($cli + @('probe-review','examples/dossier-demo.json')) -ExpectedExit 1
Invoke-OfflineCheck 'uds-lab' ($cli + @('lab','suite'))
Invoke-OfflineCheck 'reference-comparison' ($cli + @('reference-compare','examples/reference-baseline-demo.json','examples/reference-candidate-demo.json'))
Invoke-OfflineCheck 'reference-plan' ($cli + @('reference-plan','examples/reference-baseline-demo.json','cruise'))
Invoke-OfflineCheck 'standard-obd-review' ($cli + @('standard-obd-review','4101810FC848','43010571','47010571','4A00'))
Invoke-OfflineCheck 'acquisition-plan' ($cli + @('acquisition-plan','examples/dossier-demo.json'))
Invoke-OfflineCheck 'definition-profiles' ($cli + @('definition-profiles','examples/definitions-demo.json'))
Invoke-OfflineCheck 'recorder-plan' ($cli + @('recorder-plan','battery'))
Invoke-OfflineCheck 'trigger-review' ($cli + @('trigger-review','examples/trigger-voltage-demo.json','voltage','below','12.5','0.2','2','2','2'))
Invoke-OfflineCheck 'electrical-plan' ($cli + @('electrical-plan','examples/dossier-demo.json'))
Invoke-OfflineCheck 'session-review' ($cli + @('session-review','examples/dossier-demo.json'))
Invoke-OfflineCheck 'module-history' ($cli + @('module-history','examples/reference-baseline-demo.json','examples/reference-history-demo.json'))
$fixtureDb = Join-Path $logDir 'reference-fixture.db'
$referenceCli = $cli + @('history','--db',$fixtureDb)
$earlyReference = 'examples/reference-baseline-demo.json'
$lateReference = 'examples/reference-history-demo.json'
$fixtureContext = 'Synthetic stationary fixture'
Invoke-OfflineCheck 'history-fixture-profile' ($referenceCli + @('add-vehicle','Offline test fixture','Q5 example','unknown','2010','unknown'))
$profile = Read-Utf8File (Join-Path $logDir 'history-fixture-profile.stdout.txt') | ConvertFrom-Json
Invoke-OfflineCheck 'history-import-reference-before' ($referenceCli + @('import-reference',$profile.id,$earlyReference,$fixtureContext,'Before fixture'))
Invoke-OfflineCheck 'history-import-reference-after' ($referenceCli + @('import-reference',$profile.id,$lateReference,$fixtureContext,'After fixture'))
$referenceBefore = Read-Utf8File (Join-Path $logDir 'history-import-reference-before.stdout.txt') | ConvertFrom-Json
$referenceAfter = Read-Utf8File (Join-Path $logDir 'history-import-reference-after.stdout.txt') | ConvertFrom-Json
Invoke-OfflineCheck 'history-module-review' ($referenceCli + @('module-history',$referenceBefore.id,$referenceAfter.id))
$historyReview = Read-Utf8File (Join-Path $logDir 'history-module-review.stdout.txt') | ConvertFrom-Json
$engineChanges = @($historyReview.modules | Where-Object address -eq '01' | ForEach-Object changes)
if ($historyReview.vehicleProfileId -ne $profile.id -or $historyReview.source -ne 'simulation' -or
    $historyReview.captureContext -ne $fixtureContext -or $historyReview.captureCount -ne 2 -or
    $engineChanges.Count -ne 1 -or $engineChanges[0].field -ne 'softwareVersion' -or $engineChanges[0].newValue -ne '0002') {
    throw "Stored module history differs from the synthetic fixture. Private logs: $logDir"
}
Invoke-OfflineCheck 'history-reference-plan' ($referenceCli + @('reference-plan',$referenceAfter.id,'cruise'))
$plan = Read-Utf8File (Join-Path $logDir 'history-reference-plan.stdout.txt') | ConvertFrom-Json
if ($plan.vehicleProfileId -ne $profile.id -or $plan.plan.source -ne 'simulation' -or $plan.plan.items[0].address -ne '19') {
    throw "Stored reference plan differs from the synthetic fixture. Private logs: $logDir"
}
# Test-only data in the manual input format. The identifiers and observations are invented.
$manualFixture = Join-Path $logDir 'manual-reference-test-fixture.json'
$manualPayload = @{
    schema='autodiag.reference-scan.v1'; source='manual-unverified'; tool='other'; toolVersion='TEST-ONLY'
    vehicleAlias='test-fixture'; capturedAt='2026-01-01T10:00:00+01:00'; captureContext='Synthetic stationary test input'
    modules=@(
        @{address='01'; reachability='responded'; installation='reported-present'; partNumber='TEST-ENGINE'; softwareVersion='0001'; protocol='uds'},
        @{address='16'; reachability='responded'; installation='reported-absent'}
    )
}
ConvertTo-Json $manualPayload -Depth 6 | Write-Utf8File -LiteralPath $manualFixture
$emptyMatrix = Join-Path $logDir 'empty-signal-test.csv'
'step;channel;before;during;after' | Write-Utf8File -LiteralPath $emptyMatrix
$unboundCase = Join-Path $logDir 'unbound-test-dossier.json'
$boundCase = Join-Path $logDir 'bound-test-dossier.json'
$refCase = Join-Path $logDir 'test-dossier-with-reference.json'
Invoke-OfflineCheck 'history-import-manual-reference-fixture' ($referenceCli + @('import-reference',$profile.id,$manualFixture,'-','Manual input test fixture'))
$manualReference = Read-Utf8File (Join-Path $logDir 'history-import-manual-reference-fixture.stdout.txt') | ConvertFrom-Json
Invoke-OfflineCheck 'dossier-reference-fixture-case' ($cli + @('dossier','cruise',$emptyMatrix,'manual',$unboundCase))
Invoke-OfflineCheck 'history-bind-reference-fixture-case' ($referenceCli + @('bind-dossier',$profile.id,$unboundCase,$boundCase))
Invoke-OfflineCheck 'history-attach-reference-fixture' ($referenceCli + @('attach-reference',$boundCase,$manualReference.id,$refCase))
Invoke-OfflineCheck 'dossier-embedded-reference-review' ($cli + @('dossier','review',$refCase))
$dossierReview = Read-Utf8File (Join-Path $logDir 'dossier-embedded-reference-review.stdout.txt') | ConvertFrom-Json
if ($dossierReview.referenceEvidence.snapshot.entryId -ne $manualReference.id -or
    $dossierReview.referenceEvidence.snapshot.capture.toolVersion -ne 'TEST-ONLY' -or
    $dossierReview.referenceEvidence.next.address -ne '16' -or $dossierReview.referenceEvidence.next.state -ne 'contradiction') {
    throw "Dossier reference differs from the manual-format test fixture. Private logs: $logDir"
}
Invoke-OfflineCheck 'dossier-reference-diff' ($cli + @('dossier','diff',$boundCase,$refCase))
$refDiff = Read-Utf8File (Join-Path $logDir 'dossier-reference-diff.stdout.txt') | ConvertFrom-Json
if ($refDiff.referenceChange.kind -ne 'added' -or $refDiff.referenceChange.afterEntryId -ne $manualReference.id) {
    throw "Dossier diff missed the new archival association. Private logs: $logDir"
}
$manualDigitalFixture = Join-Path $logDir 'manual-digital-test-fixture.json'
$digitalPayload = @{
    schema='autodiag.digital.v1'; source='manual-unverified'; step='resume'
    samples=@(
        @{milliseconds=0; column=$false; engine=$false; marker='before'},
        @{milliseconds=120; column=$true; engine=$false; marker='during'},
        @{milliseconds=240; column=$false; engine=$false; marker='after'}
    )
}
ConvertTo-Json $digitalPayload -Depth 6 | Write-Utf8File -LiteralPath $manualDigitalFixture
$digitizedCase = Join-Path $logDir 'test-dossier-with-digital.json'
$updatedCase = Join-Path $logDir 'test-dossier-after-signal-edit.json'
$safeDraft = Join-Path $logDir 'signal-edit-test.csv'
$lossyDraft = Join-Path $logDir 'signal-edit-lossy-test.csv'
@('step;channel;before;during;after','resume;01;0;0;0','resume;16;0;1;0','brake-pedal;01;0;1;0') | Write-Utf8File -LiteralPath $safeDraft
@('step;channel;before;during;after','resume;16;0;1;0') | Write-Utf8File -LiteralPath $lossyDraft
Invoke-OfflineCheck 'dossier-signal-edit-digital-fixture' ($cli + @('dossier','merge-digital',$refCase,$manualDigitalFixture,$digitizedCase))
Invoke-OfflineCheck 'dossier-preview-signal-edit' ($cli + @('dossier','preview-signals',$digitizedCase,$safeDraft))
$edit = Read-Utf8File (Join-Path $logDir 'dossier-preview-signal-edit.stdout.txt') | ConvertFrom-Json
if (-not $edit.hasChanges -or $edit.changes.Count -ne 1 -or $edit.changes[0].step -ne 'brake-pedal' -or
    $edit.retainedDigitalSteps[0] -ne 'resume' -or $edit.replacedDigitalSteps.Count -ne 0) {
    throw "Signal preview differs from the synthetic fixture. Private logs: $logDir"
}
Invoke-OfflineCheck 'dossier-update-signal-edit' ($cli + @('dossier','update-signals',$digitizedCase,$safeDraft,$updatedCase))
Invoke-OfflineCheck 'dossier-review-signal-edit' ($cli + @('dossier','review',$updatedCase))
$updated = Read-Utf8File (Join-Path $logDir 'dossier-review-signal-edit.stdout.txt') | ConvertFrom-Json
if ($updated.evidenceRevision -ne $edit.afterRevision -or $updated.digitalEvidence[0].step -ne 'resume' -or
    $updated.referenceEvidence.snapshot.entryId -ne $manualReference.id) {
    throw "Signal edit lost existing provenance. Private logs: $logDir"
}
Invoke-OfflineCheck 'dossier-reject-lossy-signal-edit' ($cli + @('dossier','preview-signals',$digitizedCase,$lossyDraft)) -ExpectedExit 1
$rejected = Read-Utf8File (Join-Path $logDir 'dossier-reject-lossy-signal-edit.stderr.txt') | ConvertFrom-Json
if ($rejected.type -ne 'InvalidDataException' -or $rejected.error -notlike '*bekannte Phasenwerte entfernen*') {
    throw "Signal preview did not reject the missing known phase as expected. Private logs: $logDir"
}
$catalogFile = Join-Path $logDir 'test-definition-catalog.json'
$catalogPayload = @{
    schema='autodiag.definitions.v1'
    signals=@(
        @{
            id='test-engine-entry'; label='Invented offline definition'; unit='bool'; provenance='Artificial test document'; validation='unverified'
            ecu=@{module='01'; partNumber='TEST-ENGINE'; softwareVersion='0001'; protocol='uds'}
            responsePrefixHex='62FFFF'; payloadBytes=4; offset=3; width=1; byteOrder='big'; signed=$false; factor=1; bias=0; bit=0
        },
        @{
            id='test-synthetic-entry'; label='Separate synthetic fixture'; unit='bool'; provenance='Synthetic test data'; validation='synthetic'
            ecu=@{module='01'; partNumber='TEST-ENGINE'; softwareVersion='0001'; protocol='synthetic'}
            responsePrefixHex='AA'; payloadBytes=2; offset=1; width=1; byteOrder='big'; signed=$false; factor=1; bias=0; bit=$null
        }
    )
}
ConvertTo-Json $catalogPayload -Depth 6 | Write-Utf8File -LiteralPath $catalogFile
Invoke-OfflineCheck 'dossier-definition-match' ($cli + @('dossier','definition-match',$refCase,$catalogFile))
$match = Read-Utf8File (Join-Path $logDir 'dossier-definition-match.stdout.txt') | ConvertFrom-Json
$engineMatch = $match.modules | Where-Object address -eq '01'
$columnMatch = $match.modules | Where-Object address -eq '16'
if ($match.source -ne 'offline-unverified' -or $match.evidenceRevision -ne $dossierReview.evidenceRevision -or
    $match.syntheticProfilesExcluded -ne 1 -or $engineMatch.state -ne 'exact-unverified-match' -or
    $engineMatch.candidates[0].id -ne 'test-engine-entry' -or $columnMatch.state -ne 'reference-contradiction') {
    throw "Exact catalogue comparison differs from the test fixture. Private logs: $logDir"
}
Invoke-OfflineCheck 'acquisition-with-definition-match' ($cli + @('acquisition-plan',$refCase,$catalogFile))
$acquisition = Read-Utf8File (Join-Path $logDir 'acquisition-with-definition-match.stdout.txt') | ConvertFrom-Json
if ($acquisition.definitionCheck.catalogSha256 -ne $match.catalogSha256 -or
    ($acquisition.items | Where-Object id -eq 'gra-inhibit').state -ne 'definition-required') {
    throw "Catalogue result incorrectly altered the measurement requirement. Private logs: $logDir"
}
$catalogReport = Join-Path $logDir 'test-dossier-with-definition-match.html'
Invoke-OfflineCheck 'dossier-html-with-definition-match' ($cli + @('dossier','html',$refCase,$catalogReport,$catalogFile))
$report = Read-Utf8File $catalogReport
if ($report -notmatch 'test-engine-entry' -or $report -notmatch $match.catalogSha256 -or $report -match '62FFFF') {
    throw "HTML did not preserve the offline catalogue comparison as expected. Private logs: $logDir"
}
Invoke-OfflineCheck 'dossier-definition-requires-reference' ($cli + @('dossier','definition-match',$boundCase,$catalogFile)) -ExpectedExit 1
$noRef = Read-Utf8File (Join-Path $logDir 'dossier-definition-requires-reference.stderr.txt') | ConvertFrom-Json
if ($noRef.type -ne 'InvalidDataException' -or $noRef.error -notlike '*historische Modulreferenz*') {
    throw "Matcher did not report the missing historical reference. Private logs: $logDir"
}
$fixtureConditions = 'Offline fixture <before and after> with identical normalization'
$currentHash = (Get-FileHash -LiteralPath $updatedCase).Hash
Invoke-OfflineCheck 'dossier-recheck' ($cli + @('dossier','recheck',$digitizedCase,$updatedCase,$fixtureConditions,$fixtureConditions))
$recheck = Read-Utf8File (Join-Path $logDir 'dossier-recheck.stdout.txt') | ConvertFrom-Json
$resume = $recheck.steps | Where-Object step -eq 'resume'
$engine = $resume.after.channels | Where-Object address -eq '01'
if ($recheck.schema -ne 'autodiag.cruise-recheck.v1' -or $recheck.afterRevision -ne $updated.evidenceRevision -or
    $recheck.setup.conditionsState -ne 'reported-same' -or $recheck.setup.referenceState -ne 'same-historical-reference' -or
    $resume.state -ne 'same-documented-phases' -or $engine.phases[1].state -ne 'inactive' -or
    $engine.phases[1].relativeMilliseconds -ne 120 -or $null -ne $engine.phases[1].enteredAt -or $recheck.inhibitCheck.id -ne 'gra-inhibit') {
    throw "GRA recheck lost fixture context or phase provenance. Private logs: $logDir"
}
Invoke-OfflineCheck 'dossier-recheck-missing-conditions' ($cli + @('dossier','recheck',$digitizedCase,$updatedCase))
$noConditions = Read-Utf8File (Join-Path $logDir 'dossier-recheck-missing-conditions.stdout.txt') | ConvertFrom-Json
if ($noConditions.setup.conditionsState -ne 'undocumented' -or $noConditions.next.id -ne 'capture-conditions') {
    throw "Missing comparison conditions did not become the next task. Private logs: $logDir"
}
$recheckReport = Join-Path $logDir 'test-gra-recheck.html'
Invoke-OfflineCheck 'dossier-recheck-html' ($cli + @('dossier','recheck-html',$digitizedCase,$updatedCase,$recheckReport,$fixtureConditions,$fixtureConditions))
$html = Read-Utf8File $recheckReport
if ($html -notmatch '&lt;before and after&gt;' -or $html -match '<before and after>' -or $html -notmatch 'Sperrgrund') {
    throw "The recheck HTML report lost its conditions or the inhibit task. Private logs: $logDir"
}
Invoke-OfflineCheck 'dossier-recheck-avoid-overwrite' ($cli + @('dossier','recheck-html',$digitizedCase,$updatedCase,$recheckReport)) -ExpectedExit 1
if ((Read-Utf8File $recheckReport) -ne $html -or (Get-FileHash -LiteralPath $updatedCase).Hash -ne $currentHash) {
    throw "The recheck overwrote protected input or output. Private logs: $logDir"
}
Invoke-OfflineCheck 'dossier-recheck-reject-profile-mismatch' ($cli + @('dossier','recheck',$unboundCase,$updatedCase)) -ExpectedExit 1
$wrongPair = Read-Utf8File (Join-Path $logDir 'dossier-recheck-reject-profile-mismatch.stderr.txt') | ConvertFrom-Json
if ($wrongPair.type -ne 'InvalidDataException' -or $wrongPair.error -notlike '*unterschiedliche lokale Fahrzeugzuordnungen*') {
    throw "The recheck did not refuse incompatible profile assignments. Private logs: $logDir"
}
Write-Host "Offline checks completed. Private logs: $logDir"
Write-Host 'No adapter was opened. The headless UI smoke test passed; the manual click test (docs/WINDOWS-KLICKTEST.md) and GD101 validation are still required. Review logs before sharing.'
if ($env:GITHUB_STEP_SUMMARY) {
    $count = @(Get-ChildItem -LiteralPath $logDir -Filter '*.stdout.txt').Count
    "Full Windows validation passed all $count process checks, including expected refusals." |
        Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8
}
