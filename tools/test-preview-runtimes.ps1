# Only for a fresh, offline Windows Sandbox with a trusted, unpacked preview.
# Extract both runtime folders from verified Microsoft ZIPs.
#Requires -Version 5.1
param(
    [Parameter(Mandatory)][string]$PreviewFolder,
    [Parameter(Mandatory)][string]$RuntimeX64,
    [Parameter(Mandatory)][string]$RuntimeX86
)
$ErrorActionPreference = 'Stop'
if ((Get-Command dotnet.exe -ErrorAction SilentlyContinue) -or
    (Test-Path 'C:\Program Files\dotnet\shared\Microsoft.NETCore.App\10.*') -or
    (Test-Path 'C:\Program Files (x86)\dotnet\shared\Microsoft.NETCore.App\10.*') -or
    $env:DOTNET_ROOT -or $env:DOTNET_ROOT_X64 -or $env:DOTNET_ROOT_X86 -or
    [Environment]::GetEnvironmentVariable('DOTNET_ROOT(x86)')) {
    throw 'Use an isolated guest without a configured .NET runtime.'
}
function Test-PreviewLauncher([int]$ExpectedCode, [string]$ExpectedOutput) {
    $output = & "$env:SystemRoot\System32\cmd.exe" /d /c OBDetektiv-Start.cmd --check
    $result = $LASTEXITCODE
    if ($result -ne $ExpectedCode -or ($output -join ' ') -notlike $ExpectedOutput) {
        throw "Expected $ExpectedCode $ExpectedOutput, got $result $output"
    }
    if (Get-Process -Name OBDetektiv.Desktop -ErrorAction SilentlyContinue) {
        throw 'Unexpected GUI during the non-interactive runtime check.'
    }
    Write-Output "PASS $ExpectedCode $ExpectedOutput"
}
Push-Location -LiteralPath $PreviewFolder
try {
    Test-PreviewLauncher 2 '*x64 FEHLER*'
    $env:DOTNET_ROOT_X86 = $RuntimeX86
    Test-PreviewLauncher 2 '*x64 FEHLER*'
    $env:DOTNET_ROOT_X86 = $null
    $env:DOTNET_ROOT_X64 = $RuntimeX64
    Test-PreviewLauncher 1 '*x64 OK*x86 OPTIONAL*'
    $env:DOTNET_ROOT_X86 = $RuntimeX86
    Test-PreviewLauncher 0 '*x64 OK*x86 OK*'
    $env:DOTNET_ROOT_X86 = $RuntimeX64
    Test-PreviewLauncher 1 '*x64 OK*x86 OPTIONAL*'
} finally {
    $env:DOTNET_ROOT_X86 = $null
    $env:DOTNET_ROOT_X64 = $null
    Pop-Location
}
