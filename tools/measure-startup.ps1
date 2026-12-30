# Windows-only. Starts only the local desktop, using a fresh empty profile per run.
#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Local')]
param(
    [ValidateRange(1,20)][int]$Runs=5,
    [switch]$UnderLoad,
    [switch]$MeasurePaging,
    [ValidateRange(64,1024)][int]$WorkingSetMiB,
    [Parameter(ParameterSetName='Local')][switch]$RegularBuild,
    [Parameter(Mandatory, ParameterSetName='Package')][string]$PreviewFolder
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Windows UI Automation required.' }
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
if (-not ('StartupNavigation' -as [type])) {
    $references = @('UIAutomationClient', 'UIAutomationTypes', 'WindowsBase', 'System')
    if ($PSVersionTable.PSEdition -eq 'Core') {
        $references += 'System.Diagnostics.Process', 'System.ComponentModel.Primitives', 'System.Threading.Thread'
    }
    Add-Type -Path (Join-Path $PSScriptRoot 'StartupNavigation.cs') -ReferencedAssemblies $references
}
if (($UnderLoad -or $WorkingSetMiB) -and -not ('StartupLoad' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'StartupLoad.cs')
}
if ($MeasurePaging -and -not ('StartupPaging' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'StartupPaging.cs')
}
$root = Split-Path $PSScriptRoot
$folder = Join-Path $root 'artifacts\desktop-local\win-x64'
if ($PreviewFolder) {
    $folder = $PreviewFolder
} elseif ($RegularBuild) {
    $tfm = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.TargetFramework
    $folder = Join-Path $root "src\OBDetektiv.Desktop\bin\Release\$tfm"
}
$exe = (Resolve-Path -LiteralPath (Join-Path $folder 'OBDetektiv.Desktop.exe')).Path
$previous = $env:OBDETEKTIV_DATA_ROOT
$times = @()
$windows = @()
$cpu = @()
$load = $null
$paging = if ($MeasurePaging) { [StartupPaging]::new() }
try {
    for ($i=1; $i -le $Runs; $i++) {
        $path = Join-Path ([IO.Path]::GetTempPath()) ('OBDetektiv-start-' + [guid]::NewGuid().ToString('N'))
        $test = New-Item -ItemType Directory -Path $path
        $env:OBDETEKTIV_DATA_ROOT = Join-Path $test.FullName 'private'
        $errors = Join-Path $test.FullName 'stderr.log'
        if ($UnderLoad) {
            $load = [StartupLoad]::new()
            Start-Sleep -Seconds 2
        }
        if ($paging) { $available = $paging.BeginSample() }
        if ($load) { $load.BeginSample() }
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $proc = Start-Process -FilePath $exe -WorkingDirectory $test.FullName -WindowStyle Hidden -PassThru -RedirectStandardError $errors
        $launchMs = $clock.ElapsedMilliseconds
        $navigation = $null
        $readyMs = $null
        $failed = $false
        try {
            if ($WorkingSetMiB) { [StartupLoad]::LimitWorkingSet($proc, $WorkingSetMiB) }
            $navigation = [StartupNavigation]::new()
            $navigation.Wait($proc, $clock)
            $readyMs = $clock.ElapsedMilliseconds
            if ($load) { $busy = $load.EndSample() }
            if ($paging) { $paging.EndSample($proc) }
            $windowMs = $navigation.WindowMs
            $cpuAtWindow = $navigation.WindowCpuMs
            $automationMs = $navigation.AutomationWindowMs
            if ($load) {
                $load.Dispose()
                $load = $null
                $cpu += $busy
                Write-Verbose "Run $i system CPU $busy %"
            }
            $proc.Refresh()
            Write-Verbose "Run $i launch call $launchMs ms, window $windowMs ms, CPU $cpuAtWindow ms, UIA window $automationMs ms"
            $resident = [Math]::Round($proc.WorkingSet64 / 1MB, 1)
            $peak = [Math]::Round($proc.PeakWorkingSet64 / 1MB, 1)
            $privateMiB = [Math]::Round($proc.PrivateMemorySize64 / 1MB, 1)
            Write-Verbose "Run $i resident $resident MiB, peak $peak MiB, private $privateMiB MiB"
            Write-Verbose "Run $i navigation $readyMs ms"
            do {
                $proc.Refresh()
                $priority = $proc.PriorityClass
                if ($priority -ne 'AboveNormal') { break }
                Start-Sleep -Milliseconds 50
            } until ($clock.Elapsed.TotalSeconds -gt 10)
            Write-Verbose "Run $i priority $priority, CPU $($proc.CPU) s"
            if ($priority -eq 'AboveNormal') { throw 'Startup priority was not restored' }
        } catch {
            $failed = $true
            Write-Verbose "Run $i failed after $($clock.ElapsedMilliseconds) ms, launch call $launchMs ms."
            if ($navigation.WindowMs) { Write-Verbose "First responsive window $($navigation.WindowMs) ms." }
            if ($navigation.AutomationWindowMs) { Write-Verbose "Last UIA window $($navigation.AutomationWindowMs) ms." }
            if ($paging -and $null -eq $readyMs -and !$proc.HasExited) {
                try {
                    $paging.EndSample($proc)
                    Write-Verbose "At failure: $available MiB initially available, $($paging.ProcessFaults) process faults, $($paging.PageReads) system reads, $($paging.PagesIn) pages in, $($paging.PagesOut) pages out."
                } catch { Write-Verbose "Paging sample unavailable: $_" }
            }
            throw
        } finally {
            if ($load) { $load.Dispose(); $load = $null }
            if (!$proc.HasExited -and (!$proc.CloseMainWindow() -or !$proc.WaitForExit(45000))) {
                if (!$proc.HasExited -and $proc.Path -eq $exe) { $proc.Kill(); $proc.WaitForExit() }
                if (!$failed) { throw 'No normal close of the isolated smoke process' }
                Write-Verbose 'No normal close of the isolated smoke process'
            }
        }
        $proc.Refresh()
        if ($proc.ExitCode -ne 0 -or (Get-Item -LiteralPath $errors).Length -ne 0) { throw "Desktop error in $errors" }
        Write-Verbose "Run $i clean exit after $($clock.ElapsedMilliseconds) ms"
        $proc.Dispose()
        $test.Refresh()
        if ($test.FullName -ne [IO.Path]::GetFullPath($path) -or $test.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
            throw 'Unexpected temporary profile path'
        }
        $test.Delete($true)
        $times += $readyMs
        $windows += $windowMs
        $sample = [pscustomobject]@{ Run=$i; LaunchMs=$launchMs; WindowMs=$windowMs; NavigationMs=$readyMs; Priority=$priority.ToString()
            WindowCpuMs=$cpuAtWindow; AutomationWindowMs=$automationMs; WindowToNavigationMs=($readyMs - $windowMs)
            ResidentMiB=$resident; PeakResidentMiB=$peak; PrivateMiB=$privateMiB
            WindowUnderFiveSeconds=($windowMs -lt 5000); NavigationUnderFiveSeconds=($readyMs -lt 5000) }
        if ($UnderLoad) { $sample | Add-Member NoteProperty CpuPercent $busy }
        if ($paging) {
            $sample | Add-Member -NotePropertyMembers @{
                AvailableMiB=$available; ProcessPageFaults=$paging.ProcessFaults
                SystemPagesIn=$paging.PagesIn; SystemPagesOut=$paging.PagesOut; SystemPageReads=$paging.PageReads
            }
        }
        $sample
    }
} finally {
    if ($load) { $load.Dispose() }
    if ($paging) { $paging.Dispose() }
    $env:OBDETEKTIV_DATA_ROOT = $previous
}
$sorted = @($windows | Sort-Object)
$median = ($sorted[[math]::Floor(($Runs-1)/2)] + $sorted[[math]::Floor($Runs/2)]) / 2
Write-Output "Window median $median ms, maximum $($sorted[-1]) ms."
$sorted = @($times | Sort-Object)
$median = ($sorted[[math]::Floor(($Runs-1)/2)] + $sorted[[math]::Floor($Runs/2)]) / 2
Write-Output "Navigation median $median ms, maximum $($sorted[-1]) ms. Measured from process launch, including UI Automation."
if ($UnderLoad) {
    $minimum = ($cpu | Measure-Object -Minimum).Minimum
    Write-Output "Lowest average system CPU usage during a launch: $minimum %."
    if ($minimum -lt 99.5) { throw 'Measured load below 100% at whole-percent precision.' }
    if ($sorted[-1] -ge 5000) { throw 'Navigation took at least five seconds under load.' }
}
