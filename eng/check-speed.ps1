#requires -Version 7
<#
.SYNOPSIS
Measures how much time and memory Folikon and MigraDoc need for the same document.

.DESCRIPTION
Each measurement runs in a process of its own, one after the other, so that none disturbs another. The table is printed
and saved as artifacts/speed.json. Close games and other busy programs first.

.PARAMETER Only
Measures one library: folikon or migradoc.
#>
param([ValidateSet('folikon', 'migradoc')][string]$Only)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$longest = 90

dotnet build (Join-Path $root 'eng/Speed') -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'The program could not be built.' }
$program = Join-Path $root 'eng/Speed/bin/Release/net10.0/Speed.dll'

$results = foreach ($document in @{ Rows = 10; Runs = 200 }, @{ Rows = 300; Runs = 40 }, @{ Rows = 34000; Runs = 0 }) {
    foreach ($library in $Only ? $Only : @('folikon', 'migradoc')) {
        $start = [Diagnostics.ProcessStartInfo]::new('dotnet', "`"$program`" $library $($document.Rows) $($document.Runs)")
        $start.RedirectStandardOutput = $true
        $process = [Diagnostics.Process]::Start($start)
        $output = $process.StandardOutput.ReadToEndAsync()
        if ($process.WaitForExit($longest * 1000)) { $output.Result | ConvertFrom-Json }
        else {
            $process.Kill()
            [pscustomobject]@{ Library = $library; Rows = $document.Rows; MedianMs = "more than $($longest * 1000)" }
        }
    }
}
$results | ConvertTo-Json | Set-Content (Join-Path $root 'artifacts/speed.json')
$results | Format-Table Library, Rows, MedianMs, PauseMs, AllocatedMb, PeakMb, FirstMs, FileKb -AutoSize | Out-String -Width 200
