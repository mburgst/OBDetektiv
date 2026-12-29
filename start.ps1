# -Prepare compiles a local Windows development build. It never builds the preview package.
[CmdletBinding()]
param([switch]$Prepare)
$ErrorActionPreference = 'Stop'

function Get-DesktopInputStamp {
    # Compare content, not modification times. Include added and removed files.
    $inputs = @('global.json','Directory.Build.props','Directory.Packages.props','start.ps1')
    $files = foreach ($project in 'Desktop','Core','History','J2534') {
        # Skip build output before walking its contents, including RID-specific native libraries.
        $folders = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
        $folders.Push([IO.DirectoryInfo]::new((Join-Path $PSScriptRoot "src/OBDetektiv.$project")))
        while ($folders.Count) {
            $folder = $folders.Pop()
            foreach ($file in $folder.EnumerateFiles()) { $file }
            foreach ($child in $folder.EnumerateDirectories()) {
                if ($child.Name -notin 'bin','obj' -and !$child.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
                    $folders.Push($child)
                }
            }
        }
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $manifest = foreach ($item in (@(Get-Item -LiteralPath $inputs) + $files | Sort-Object FullName)) {
            $stream = $item.OpenRead()
            try { $item.FullName.Substring($PSScriptRoot.Length) + '=' + [Convert]::ToBase64String($sha.ComputeHash($stream)) }
            finally { $stream.Dispose() }
        }
        [Convert]::ToBase64String($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($manifest -join "`n"))))
    } finally { $sha.Dispose() }
}

Push-Location $PSScriptRoot
try {
    $win64 = $env:OS -eq 'Windows_NT' -and ($env:PROCESSOR_ARCHITECTURE -eq 'AMD64' -or $env:PROCESSOR_ARCHITEW6432 -eq 'AMD64')
    $project = 'src/OBDetektiv.Desktop/OBDetektiv.Desktop.csproj'
    $folder = Join-Path $PSScriptRoot 'artifacts/desktop-local/win-x64'
    $exe = Join-Path $folder 'OBDetektiv.Desktop.exe'
    $stamp = Join-Path $folder 'source.stamp'
    if ($Prepare) {
        if (!$win64) { throw 'The optimized local build requires Windows x64.' }
        $before = Get-DesktopInputStamp
        if (Test-Path -LiteralPath $stamp) { [IO.File]::WriteAllText($stamp, '') }
        # Composite publish outputs cannot be reused by this framework-dependent build.
        $build = Join-Path $PSScriptRoot 'artifacts/desktop-local/build'
        dotnet publish $project -c Release -r win-x64 --self-contained false --artifacts-path $build -p:PrecompileNuGetAssets=true -warnaserror -o $folder
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Desktop compilation failed.' }
        if ($before -ne (Get-DesktopInputStamp)) { throw 'Source changed during compilation. Run -Prepare again.' }
        [IO.File]::WriteAllText($stamp, $before)
        Write-Output "Local ReadyToRun desktop $exe"
        return
    }

    if ($win64 -and (Test-Path -LiteralPath $exe -PathType Leaf) -and (Test-Path -LiteralPath $stamp -PathType Leaf) -and
        [IO.File]::ReadAllText($stamp) -ceq (Get-DesktopInputStamp)) {
        & $exe | Out-Default
    } else {
        & dotnet run --project $project
    }
    if ($LASTEXITCODE -ne 0) { throw "Desktop failed: $LASTEXITCODE" }
} finally { Pop-Location }
