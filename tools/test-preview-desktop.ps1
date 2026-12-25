# Run only in a fresh interactive Windows Sandbox with the trusted unpacked ZIP.
# Use a separate Windows x64 runtime or both installed Windows runtimes.
#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PreviewFolder,
    [Parameter(Mandatory, ParameterSetName='Separate')][string]$RuntimeX64,
    [Parameter(Mandatory, ParameterSetName='Installed')][switch]$Installed,
    [switch]$TestHistory
)
$ErrorActionPreference = 'Stop'
if ((Get-ChildItem Env:DOTNET_ROOT*) -or (Get-Process OBDetektiv.Desktop -ErrorAction SilentlyContinue)) {
    throw 'Expected an isolated guest without runtime overrides or a running desktop.'
}
if ($Installed) {
    $RuntimeX64 = Join-Path $env:ProgramW6432 'dotnet'
    $expected = '*x64 OK*x86 OK*'
} else {
    $expected = '*x64 OK*x86 OPTIONAL*'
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
function Invoke-PreviewButton([string]$Name) {
    $button = Wait-PreviewElement $Name
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Wait-PreviewFile([string]$Path) {
    $until = [DateTime]::UtcNow.AddSeconds(60)
    while (!(Test-Path -LiteralPath $Path -PathType Leaf)) {
        if ([DateTime]::UtcNow -gt $until) { throw 'Expected history output missing.' }
        Start-Sleep -Milliseconds 500
    }
}
Push-Location -LiteralPath $PreviewFolder
try {
    if (!$Installed) { $env:DOTNET_ROOT_X64 = $RuntimeX64 }
    if ($TestHistory) {
        $profileDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OBDetektiv'
        $db = Join-Path $profileDir 'history.db'
        $backup = Join-Path $profileDir 'private\OBDetektiv-backup.db'
        $restore = Join-Path $profileDir 'private\OBDetektiv-restored.db'
        if ($env:USERNAME -ne 'WDAGUtilityAccount' -or (Test-Path $profileDir)) {
            throw 'History fixture requires a fresh Windows Sandbox with no OBDetektiv profile.'
        }
        $cli = Join-Path (Get-Location).Path 'artifacts\probe-x64\OBDetektiv.Cli.exe'
        $vehicle = & $cli history --db $db add-vehicle OfflineFixture Model Engine 2010 Auto | ConvertFrom-Json
        if ($LASTEXITCODE -or !$vehicle.id) { throw 'Cannot create synthetic vehicle.' }
        $note = & $cli history --db $db maintenance $vehicle.id Fixture SyntheticOnly 1234 | ConvertFrom-Json
        if ($LASTEXITCODE -or !$note.id) { throw 'Cannot create synthetic note.' }
    }
    # Feed the optional-x86 acknowledgement without exposing a command prompt.
    # A file keeps the desktop from inheriting a PowerShell output pipe.
    $log = [IO.Path]::GetTempFileName()
    $key = [IO.Path]::GetTempFileName()
    'x' | Set-Content -LiteralPath $key -Encoding ascii
    $launcher = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -WindowStyle Hidden -PassThru `
        -WorkingDirectory (Get-Location).Path -ArgumentList ('/d /c OBDetektiv-Start.cmd < "' + $key + '" > "' + $log + '"')
    $launcherHandle = $launcher.Handle
    if (!$launcher.WaitForExit(60000)) { throw 'Launcher timeout.' }
    $launcherCode = $launcher.ExitCode
    $until = [DateTime]::UtcNow.AddSeconds(120)
    do {
        Start-Sleep -Milliseconds 500
        $process = Get-Process OBDetektiv.Desktop -ErrorAction SilentlyContinue
        if ($process -and $process.MainWindowHandle -and $process.MainWindowTitle -like 'OBDetektiv*') { break }
    } while ([DateTime]::UtcNow -lt $until)
    if (!$process -or !$process.MainWindowHandle) { throw "Desktop startup failed ($launcherCode)" }
    $status = Get-Content $log -Raw
    if ($launcherCode -ne 0 -or $status -notlike $expected) {
        throw "Unexpected launcher status $launcherCode, expected $expected, got:`n$status"
    }
    $core = @($process.Modules | Where-Object ModuleName -eq 'coreclr.dll')
    $shared = (Resolve-Path (Join-Path $RuntimeX64 'shared\Microsoft.NETCore.App')).Path
    if ($core.Count -ne 1 -or $core[0].FileName -notlike "$shared\10.0.*\coreclr.dll") {
        throw 'Unexpected runtime location.'
    }
    $window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    # Allow Avalonia to finish the initial layout and view transitions before interaction.
    Start-Sleep -Seconds 4
    # Same path as START-HIER.txt. The simple view hides the signal comparison page itself.
    $tab = Wait-PreviewElement 'Tempomat'
    $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Seconds 3
    Invoke-PreviewButton ('Signalmonitor und Z'+[char]0xFC+'ndzyklen')
    Start-Sleep -Seconds 3
    Invoke-PreviewButton 'Vergleich simulieren'
    Start-Sleep -Seconds 4
    $null = Wait-PreviewElement '*SIMULATION*1 verschieden*11 gleich*0 l?ckenhaft*0 gesperrt*'
    if ($TestHistory) {
        $tab = Wait-PreviewElement 'Fahrzeughistorie'
        $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Seconds 3
        Invoke-PreviewButton 'Backup erstellen'
        Wait-PreviewFile $backup
        $before = (Get-FileHash $backup).Hash
        Invoke-PreviewButton ('Backup pr'+[char]0xFC+'fen')
        Start-Sleep -Seconds 2
        Invoke-PreviewButton 'In neue Datei wiederherstellen'
        Wait-PreviewFile $restore
        if ((Get-FileHash $backup).Hash -ne $before) { throw 'Backup changed during restore.' }
        foreach ($file in $db,$backup,$restore) {
            $saved = & $cli history --db $file show $note.id | ConvertFrom-Json
            if ($LASTEXITCODE -or $saved.payload -notlike '*SyntheticOnly*') { throw 'Missing synthetic note.' }
        }
        Write-Output 'PASS UI backup and restore, note readable from all three databases'
    }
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
Write-Output "PASS $expected, external runtime, SET simulation and normal exit"
