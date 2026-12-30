#Requires -Version 7.0
# One fresh 2 GiB Windows Sandbox per invocation. Runs after the first are warm controls.
[CmdletBinding()]
param([ValidateRange(1,20)][int]$Runs = 1)

$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') { throw 'Windows x64 required.' }
$wsb = (Get-Command wsb.exe -CommandType Application).Source
$desktop = Join-Path (Split-Path $PSScriptRoot) 'artifacts\desktop-local\win-x64'
$exe = 'OBDetektiv.Desktop.exe'
if (!(Test-Path -LiteralPath "$desktop/$exe" -PathType Leaf) -or
    !(Get-Content -LiteralPath "$desktop/source.stamp" -Raw)) { throw 'Run .\start.ps1 -Prepare first.' }

$dotnet = Join-Path $env:ProgramFiles 'dotnet'
$runtime = Get-ChildItem "$dotnet/shared/Microsoft.NETCore.App" -Directory |
    Where-Object { $_.Name -match '^10\.0\.\d+$' } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$runtime) { throw 'Install a stable .NET 10 x64 runtime first.' }
$version = $runtime.Name

# Transfer a single archive. Only binaries, runtime files and the existing measurement tools enter the guest.
$id = [guid]::NewGuid().ToString()
$root = Join-Path ([IO.Path]::GetTempPath()) "OBDetektiv-sandbox-$id"
$work = New-Item -ItemType Directory -Path $root
try {
    $lab = New-Item -ItemType Directory -Path "$root/Input"
    $results = New-Item -ItemType Directory -Path "$root/Results"
    $dlls = Get-ChildItem -LiteralPath $desktop -File -Filter '*.dll' -Name
    tar.exe -cf "$lab/desktop.tar" -C $desktop $exe OBDetektiv.Desktop.deps.json OBDetektiv.Desktop.runtimeconfig.json @dlls `
        -C $dotnet "host/fxr/$version" "shared/Microsoft.NETCore.App/$version" `
        -C $PSScriptRoot measure-startup.ps1 StartupLoad.cs StartupPaging.cs StartupNavigation.cs
    if ($LASTEXITCODE) { throw 'Could not stage desktop and runtime.' }

    $guest = @'
param([int]$Runs)
$ErrorActionPreference = 'Stop'
$log = 'C:\Results\startup.txt'
try {
    New-Item -ItemType Directory -Path C:\Test | Out-Null
    tar.exe -xf C:\Lab\desktop.tar -C C:\Test
    if ($LASTEXITCODE) { throw 'Could not extract test files.' }
    $env:DOTNET_ROOT_X64 = 'C:\Test'
    $os = Get-CimInstance Win32_OperatingSystem
    "Guest memory $($os.TotalVisibleMemorySize) KiB, $([Environment]::ProcessorCount) logical processors" |
        Out-File -Encoding utf8 $log
    if ($os.TotalVisibleMemorySize -lt 2000000 -or $os.TotalVisibleMemorySize -gt 2097152) { throw 'Unexpected guest RAM.' }
    & C:\Test\measure-startup.ps1 -PreviewFolder C:\Test -Runs $Runs -UnderLoad -MeasurePaging -Verbose *>&1 |
        Out-File -Append -Encoding utf8 -Width 180 $log
    $result = 'Passed'
} catch {
    $_ | Out-File -Append -Encoding utf8 -Width 180 $log
    $result = 'Failed'
}
$result | Set-Content C:\Results\status.txt -Encoding ascii
'@
    Set-Content "$lab/guest.ps1" $guest -Encoding ascii

    $config = @"
<Configuration>
  <Networking>Disable</Networking><VGpu>Disable</VGpu><ClipboardRedirection>Disable</ClipboardRedirection>
  <MemoryInMB>2048</MemoryInMB>
  <MappedFolders>
    <MappedFolder><HostFolder>$([Security.SecurityElement]::Escape($lab.FullName))</HostFolder><SandboxFolder>C:\Lab</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
    <MappedFolder><HostFolder>$([Security.SecurityElement]::Escape($results.FullName))</HostFolder><SandboxFolder>C:\Results</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
  </MappedFolders>
  <LogonCommand><Command>powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File C:\Lab\guest.ps1 $Runs</Command></LogonCommand>
</Configuration>
"@
    Write-Verbose "Windows Sandbox $id, .NET $version"
    & $wsb start --id $id --config $config --raw | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot start Windows Sandbox.' }
    try {
        Start-Process -FilePath $wsb -ArgumentList @('connect','--id',$id) -WindowStyle Hidden
        $deadline = (Get-Date).AddMinutes(25)
        while (!(Test-Path -LiteralPath "$results/status.txt" -PathType Leaf)) {
            if ((Get-Date) -gt $deadline) { throw 'Sandbox did not finish in time.' }
            Start-Sleep -Seconds 3
        }
        Get-Content -LiteralPath "$results/startup.txt"
        if ((Get-Content -LiteralPath "$results/status.txt" -Raw).Trim() -ne 'Passed') { throw 'Sandbox startup check failed.' }
    } finally {
        & $wsb stop --id $id --raw | Out-Null
        if ($LASTEXITCODE) { throw "Cannot stop sandbox $id." }
    }
} finally {
    $work.Refresh()
    if ($work.FullName -ne [IO.Path]::GetFullPath($root) -or $work.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected temporary folder.'
    }
    $work.Delete($true)
}
