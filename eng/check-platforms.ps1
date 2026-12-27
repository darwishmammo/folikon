#requires -Version 7
<#
.SYNOPSIS
Checks that Folikon writes identical files on Windows, Debian, Alpine and ARM, and as a Native AOT program.

.DESCRIPTION
Needs Docker Desktop, which can also emulate the ARM processor. The platforms run at the same time. The Native AOT build works on a copy inside its
container, so it does not touch the files in this folder; its downloads are kept in the Docker
volume 'folikon-nuget'.

.PARAMETER Parallel
How many platforms run at the same time. Use fewer if the computer has other work.
#>
param([int]$Parallel = 5)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'artifacts/smoke'

dotnet publish (Join-Path $root 'tests/Folikon.Smoke') -c Release -o $app --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'The smoke app could not be published.' }

$buildNative = @'
set -e
mkdir /work
cd /repo
tar --exclude=bin --exclude=obj -cf - global.json Directory.Build.props Directory.Packages.props .editorconfig src tests/Directory.Build.props tests/Folikon.Smoke tests/Shared tests/Samples tests/assets README.md THIRD-PARTY-NOTICES.md | tar -xf - -C /work
cd /work
dotnet publish tests/Folikon.Smoke -c Release -p:PublishAot=true -o /out --nologo -v quiet >&2
/out/Folikon.Smoke
'@ -replace "`r", ''

$platforms = @(
    @{ Name = 'Windows';    Command = 'dotnet'; Arguments = @("$app/Folikon.Smoke.dll") }
    @{ Name = 'Debian';     Command = 'docker'; Arguments = @('run', '--rm', '-v', "${app}:/app:ro", 'mcr.microsoft.com/dotnet/runtime:10.0', 'dotnet', '/app/Folikon.Smoke.dll') }
    @{ Name = 'Alpine';     Command = 'docker'; Arguments = @('run', '--rm', '-v', "${app}:/app:ro", 'mcr.microsoft.com/dotnet/runtime:10.0-alpine-amd64', 'dotnet', '/app/Folikon.Smoke.dll') }
    @{ Name = 'Alpine ARM'; Command = 'docker'; Arguments = @('run', '--rm', '--platform', 'linux/arm64', '-v', "${app}:/app:ro", 'mcr.microsoft.com/dotnet/runtime:10.0-alpine-arm64v8', 'dotnet', '/app/Folikon.Smoke.dll') }
    @{ Name = 'Native AOT'; Command = 'docker'; Arguments = @('run', '--rm', '-v', "${root}:/repo:ro", '-v', 'folikon-nuget:/root/.nuget/packages', 'mcr.microsoft.com/dotnet/sdk:10.0-aot', 'sh', '-c', $buildNative) }
)

$results = $platforms | ForEach-Object -ThrottleLimit $Parallel -Parallel {
    $platform = $_
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $errors = New-TemporaryFile
    $output = & $platform.Command @($platform.Arguments) 2> $errors
    [pscustomobject]@{
        Name    = $platform.Name
        Failed  = $LASTEXITCODE -ne 0
        Hashes  = ($output | Where-Object { $_ -match '^\S+ [0-9A-F]{64}$' }) -join "`n"
        Seconds = [int]$clock.Elapsed.TotalSeconds
        Errors  = Get-Content $errors -Raw
    }
    Remove-Item $errors
}

$expected = ($results | Where-Object Name -eq 'Windows').Hashes
if (-not $expected) { throw 'The smoke app printed nothing on Windows.' }
$good = 0
foreach ($result in $results) {
    $same = -not $result.Failed -and $result.Hashes -eq $expected
    if ($same) { $good++ }
    Write-Host "$($same ? 'ok    ' : 'FAILED') $($result.Name) ($($result.Seconds) s)"
    if (-not $same) { Write-Host $result.Hashes; Write-Host $result.Errors }
}
Write-Host $expected
Write-Host "$good of $($platforms.Count) platforms produced identical files"
exit ($good -eq $platforms.Count ? 0 : 1)
