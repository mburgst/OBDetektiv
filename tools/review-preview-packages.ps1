# Verify the packages of a local build. Only public NuGet advisory pages are requested.
#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Archive, [Parameter(Mandatory)][string]$ExpectedSha256)
$ErrorActionPreference = 'Stop'
if ($ExpectedSha256 -notmatch '^[A-Fa-f0-9]{64}$' -or
    (Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $ExpectedSha256) {
    throw 'Unexpected ZIP digest'
}
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    $reader = [IO.StreamReader]::new($zip.GetEntry('OBDetektiv.cdx.json').Open())
    try { $bom = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
} finally { $zip.Dispose() }

$packages = @($bom.components | Where-Object purl)
if (!$packages.Count) { throw 'Empty package list' }
$cache = $env:NUGET_PACKAGES ?? (Join-Path $HOME '.nuget/packages')
$paths = foreach ($pkg in $packages) {
    $name = $pkg.name.ToLowerInvariant()
    $version = $pkg.version
    if ($name -notmatch '^[a-z0-9][a-z0-9._-]*$' -or $version -notmatch '^\d+(\.\d+){1,3}$') {
        throw 'Unexpected package identity'
    }
    $path = Join-Path $cache "$name/$version/$name.$version.nupkg"
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $name $version" }
    $path
}
$previous = $env:NUGET_CERT_REVOCATION_MODE
try {
    $env:NUGET_CERT_REVOCATION_MODE = 'offline'
    dotnet nuget verify --all @paths
    if ($LASTEXITCODE) { throw 'Package signature verification failed' }
} finally { $env:NUGET_CERT_REVOCATION_MODE = $previous }

$sdk = dotnet --version
if ($LASTEXITCODE) { throw 'SDK required' }
$homeDir = Split-Path (Get-Command dotnet.exe).Source
Add-Type -Path (Join-Path $homeDir "sdk/$sdk/NuGet.Versioning.dll")
$endpoint = (Invoke-RestMethod https://api.nuget.org/v3/index.json).resources |
    Where-Object { $_.'@type' -like 'VulnerabilityInfo/*' } | Select-Object -First 1
if ($endpoint.'@id' -notlike 'https://api.nuget.org/*') { throw 'Unexpected NuGet endpoint' }
$pages = Invoke-RestMethod $endpoint.'@id'
$reviewed = 0
$affected = 0
$records = 0
foreach ($page in $pages) {
    if ($page.'@id' -notlike 'https://api.nuget.org/*') { throw 'Unexpected advisory page' }
    $info = (Invoke-WebRequest $page.'@id').Content | ConvertFrom-Json -AsHashtable
    $records += $info.Count
    Write-Output "Page $($page.'@name') updated $($page.'@updated') ids $($info.Count)"
    foreach ($pkg in $packages) {
        foreach ($advisory in $info[$pkg.name.ToLowerInvariant()]) {
            $reviewed++
            $range = [NuGet.Versioning.VersionRange]::Parse($advisory.versions)
            if ($range.Satisfies([NuGet.Versioning.NuGetVersion]::Parse($pkg.version))) {
                $affected++
                Write-Warning "$($pkg.name) $($pkg.version) $($advisory.url) $($advisory.versions)"
            }
        }
    }
}
if (!$records) { throw 'Empty advisory data' }
Write-Output "Packages $($packages.Count), advisory ranges $reviewed, matches $affected"
if ($affected) { throw 'Review affected packages' }
Write-Output 'Review embedded native libraries separately.'
