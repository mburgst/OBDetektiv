# Run only in a fresh interactive Windows Sandbox after test-preview-runtimes.ps1.
# Use the trusted unpacked ZIP and only the separate Windows x64 runtime.
#Requires -Version 5.1
param(
    [Parameter(Mandatory)][string]$PreviewFolder,
    [Parameter(Mandatory)][string]$RuntimeX64
)
$ErrorActionPreference = 'Stop'
if ($env:DOTNET_ROOT_X86 -or (Get-Process AutoDiag.Desktop -ErrorAction SilentlyContinue)) {
    throw 'Expected an isolated guest without an x86 runtime or a running desktop.'
}
$oldRoot = $env:DOTNET_ROOT_X64
$process = $null
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
function Wait-PreviewElement([string]$Pattern) {
    $until = [DateTime]::UtcNow.AddSeconds(120)
    do {
        $scope = [System.Windows.Automation.TreeScope]::Descendants
        if ($Pattern.StartsWith('*')) {
            $items = $window.FindAll($scope, [System.Windows.Automation.Condition]::TrueCondition)
            foreach ($item in $items) {
                if ($item.Current.Name -like $Pattern) { return $item }
            }
        } else {
            $condition = [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::NameProperty, $Pattern)
            $item = $window.FindFirst($scope, $condition)
            if ($item) { return $item }
        }
        Start-Sleep -Milliseconds 500
    } while ([DateTime]::UtcNow -lt $until)
    throw "Missing UI element $Pattern"
}
Push-Location -LiteralPath $PreviewFolder
try {
    $env:DOTNET_ROOT_X64 = $RuntimeX64
    # Feed the optional-x86 acknowledgement without exposing a command prompt.
    # A file keeps the desktop from inheriting a PowerShell output pipe.
    $log = [IO.Path]::GetTempFileName()
    $key = [IO.Path]::GetTempFileName()
    'x' | Set-Content -LiteralPath $key -Encoding ascii
    $launcher = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -WindowStyle Hidden -PassThru `
        -WorkingDirectory (Get-Location).Path -ArgumentList ('/d /c AutoDiag-Start.cmd < "' + $key + '" > "' + $log + '"')
    $launcherHandle = $launcher.Handle
    if (!$launcher.WaitForExit(60000)) { throw 'Launcher timeout.' }
    $launcherCode = $launcher.ExitCode
    $until = [DateTime]::UtcNow.AddSeconds(120)
    do {
        Start-Sleep -Milliseconds 500
        $process = Get-Process AutoDiag.Desktop -ErrorAction SilentlyContinue
        if ($process -and $process.MainWindowHandle -and $process.MainWindowTitle -like 'AutoDiag*') { break }
    } while ([DateTime]::UtcNow -lt $until)
    if (!$process -or !$process.MainWindowHandle) { throw "Desktop startup failed ($launcherCode)" }
    if ($launcherCode -ne 0 -or (Get-Content $log -Raw) -notlike '*x64 OK*x86 OPTIONAL*') {
        throw 'Unexpected launcher status while x86 is unavailable.'
    }
    $core = @($process.Modules | Where-Object ModuleName -eq 'coreclr.dll')
    $shared = (Resolve-Path (Join-Path $RuntimeX64 'shared\Microsoft.NETCore.App')).Path
    if ($core.Count -ne 1 -or $core[0].FileName -notlike "$shared\10.0.*\coreclr.dll") {
        throw 'Unexpected runtime location.'
    }
    $window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    # Allow Avalonia to finish the initial layout and view transitions before interaction.
    Start-Sleep -Seconds 4
    $tab = Wait-PreviewElement 'Signalvergleich'
    $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Seconds 3
    $button = Wait-PreviewElement 'Vergleich simulieren'
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 4
    $null = Wait-PreviewElement '*SIMULATION*1 verschieden*11 gleich*0 l?ckenhaft*0 gesperrt*'
} finally {
    Pop-Location
    $env:DOTNET_ROOT_X64 = $oldRoot
    if ($process -and !$process.HasExited) {
        # Retain the handle to read the exit code after a regular window close.
        $held = $process.Handle
        if (!$process.CloseMainWindow() -or !$process.WaitForExit(60000) -or $process.ExitCode -ne 0) {
            throw 'Desktop did not exit cleanly.'
        }
    } elseif ($process) { throw 'Desktop exited unexpectedly.' }
}
Write-Output 'PASS x64-only launch, external runtime, SET simulation and normal exit'
