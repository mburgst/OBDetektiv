# Windows-only. Starts only the local desktop, using a fresh empty profile per run.
#Requires -Version 5.1
[CmdletBinding()]
param([ValidateRange(1,20)][int]$Runs=5, [switch]$RegularBuild)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Windows UI Automation required.' }
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$root = Split-Path $PSScriptRoot
$relative = 'artifacts\desktop-local\win-x64\OBDetektiv.Desktop.exe'
if ($RegularBuild) {
    $tfm = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.TargetFramework
    $relative = "src\OBDetektiv.Desktop\bin\Release\$tfm\OBDetektiv.Desktop.exe"
}
$exe = (Resolve-Path -LiteralPath (Join-Path $root $relative)).Path
$tabs = [System.Windows.Automation.PropertyCondition]::new(
    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::TabItem)
$previous = $env:OBDETEKTIV_DATA_ROOT
$times = @()
try {
    for ($i=1; $i -le $Runs; $i++) {
        $path = Join-Path ([IO.Path]::GetTempPath()) ('OBDetektiv-start-' + [guid]::NewGuid().ToString('N'))
        $test = New-Item -ItemType Directory -Path $path
        $env:OBDETEKTIV_DATA_ROOT = Join-Path $test.FullName 'private'
        $errors = Join-Path $test.FullName 'stderr.log'
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $proc = Start-Process -FilePath $exe -WorkingDirectory $test.FullName -WindowStyle Hidden -PassThru -RedirectStandardError $errors
        try {
            do {
                Start-Sleep -Milliseconds 40
                $proc.Refresh()
                if ($proc.HasExited) { throw 'Unexpected early exit' }
            } until ($proc.MainWindowHandle -ne 0 -or $clock.Elapsed.TotalSeconds -gt 45)
            if (!$proc.MainWindowHandle -or !$proc.Responding) { throw 'No responsive native window' }
            $windowMs = $clock.ElapsedMilliseconds
            $window = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
            if ($window.Current.ProcessId -ne $proc.Id) { throw 'Unexpected process id' }
            do {
                $items = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $tabs)
                if ($items.Count -eq 8 -and $items[0].Current.IsEnabled) { break }
                if ($clock.Elapsed.TotalSeconds -gt 45) { throw 'Missing overview navigation' }
                Start-Sleep -Milliseconds 50
            } while ($true)
            $readyMs = $clock.ElapsedMilliseconds
        } finally {
            if (!$proc.HasExited -and (!$proc.CloseMainWindow() -or !$proc.WaitForExit(25000))) {
                if (!$proc.HasExited -and $proc.Path -eq $exe) { $proc.Kill(); $proc.WaitForExit() }
                throw 'No normal close of the isolated smoke process'
            }
        }
        $proc.Refresh()
        if ($proc.ExitCode -ne 0 -or (Get-Item -LiteralPath $errors).Length -ne 0) { throw "Desktop error in $errors" }
        $proc.Dispose()
        $test.Refresh()
        if ($test.FullName -ne [IO.Path]::GetFullPath($path) -or $test.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
            throw 'Unexpected temporary profile path'
        }
        $test.Delete($true)
        $times += $readyMs
        [pscustomobject]@{ Run=$i; WindowMs=$windowMs; NavigationMs=$readyMs; UnderFiveSeconds=($readyMs -lt 5000) }
    }
} finally { $env:OBDETEKTIV_DATA_ROOT = $previous }
$sorted = @($times | Sort-Object)
$median = ($sorted[[math]::Floor(($Runs-1)/2)] + $sorted[[math]::Floor($Runs/2)]) / 2
Write-Output "Navigation median $median ms, maximum $($sorted[-1]) ms. Measured from process launch, including UI Automation."
