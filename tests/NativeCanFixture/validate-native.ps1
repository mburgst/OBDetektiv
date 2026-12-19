# Optional development test. No vendor DLL, SDK, driver registration or device is used.
$ErrorActionPreference='Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Windows required' }
function Invoke-FixtureTool([string]$Tool, [string[]]$Arguments) {
    & $Tool @Arguments
    if ($LASTEXITCODE) { throw "$Tool exited with $LASTEXITCODE" }
}
$root=Join-Path $PSScriptRoot ('bin/check-' + [Guid]::NewGuid().ToString('N'))
$symbols=[ordered]@{
    FixtureBegin=4; FixtureTime=0; FixtureDone=0
    PassThruOpen=8; PassThruClose=4; PassThruIoctl=16
    PassThruConnect=20; PassThruDisconnect=4; PassThruStartMsgFilter=24
    PassThruStopMsgFilter=8; PassThruWriteMsgs=16; PassThruReadMsgs=16
}
foreach ($arch in 'x86','x64') {
    $out=Join-Path $root $arch
    New-Item -ItemType Directory -Path $out | Out-Null
    $cpu=if ($arch -eq 'x86') {'i686'} else {'x86_64'}
    $dll=Join-Path $out 'OBDetektiv.SyntheticCan.dll'
    $obj=Join-Path $out 'fixture.obj'
    $exports=foreach ($entry in $symbols.GetEnumerator()) {
        $name=$entry.Key
        if ($arch -eq 'x86') { "/export:$name=_$name@$($entry.Value)" } else { "/export:$name" }
    }
    Invoke-FixtureTool 'clang.exe' @("--target=$cpu-pc-windows-msvc",'-std=c11','-ffreestanding','-Wall','-Werror',
        '-O2','-c',"$PSScriptRoot/fixture.c",'-o',$obj)
    Invoke-FixtureTool 'lld-link.exe' (@('/dll','/noentry','/nodefaultlib',"/out:$dll",$obj)+$exports)
    $hash=(Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
    Invoke-FixtureTool 'dotnet' @('publish',"$PSScriptRoot/NativeCanFixture.csproj",'-c','Release',
        '-r',"win-$arch",'--self-contained','true',"-p:FixtureHash=$hash",'-p:NuGetAudit=false','-o',$out)
    $exe=Join-Path $out 'NativeCanFixture.exe'
    $process=Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -RedirectStandardOutput "$out/stdout.log" -RedirectStandardError "$out/stderr.log"
    if (!$process.WaitForExit(30000)) {
        $process.Kill()
        throw "$arch fixture timeout"
    }
    $process.WaitForExit()
    Get-Content "$out/stdout.log","$out/stderr.log"
    if ($process.ExitCode -ne 0 -or (Select-String '^PASS:' "$out/stdout.log").Count -ne 8) { throw "$arch fixture failed" }
    Write-Output "$arch synthetic DLL SHA-256 $hash"
}
