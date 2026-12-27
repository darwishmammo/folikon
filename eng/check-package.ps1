#requires -Version 7
<#
.SYNOPSIS
Builds the Folikon package and uses it from a new project, the way a developer would.

.DESCRIPTION
Checks that the package contains exactly the three assemblies with documentation, the licences, and no
dependencies. Everything is written to the folder 'artifacts'. Nothing is published.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$packages = Join-Path $root 'artifacts/packages'
$project = Join-Path $root 'artifacts/package-check'
foreach ($folder in $packages, $project) {
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    New-Item $folder -ItemType Directory | Out-Null
}

dotnet pack (Join-Path $root 'src/Folikon') -c Release -o $packages --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'The package could not be built.' }

$package = Get-ChildItem $packages -Filter *.nupkg
$archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
try {
    $files = $archive.Entries.FullName | Where-Object { $_ -notmatch '^(_rels|package|\[Content_Types\])' } | Sort-Object
    $expected = @(
        'Folikon.nuspec', 'README.md', 'THIRD-PARTY-NOTICES.md', 'licenses/OFL.txt', 'licenses/UNICODE-LICENSE.txt',
        'lib/net10.0/Folikon.dll', 'lib/net10.0/Folikon.xml', 'lib/net10.0/Folikon.Core.dll', 'lib/net10.0/Folikon.Core.xml', 'lib/net10.0/Folikon.Layout.dll'
    ) | Sort-Object
    $difference = Compare-Object $expected $files
    if ($difference) { throw "The package has other files than expected:`n$($difference | Out-String)" }
    $reader = [IO.StreamReader]::new($archive.GetEntry('Folikon.nuspec').Open())
    $nuspec = $reader.ReadToEnd()
    $reader.Dispose()
    if ($nuspec -match '<dependency ') { throw "The package has dependencies:`n$nuspec" }
}
finally { $archive.Dispose() }

# The project has its own settings and package folder, so that nothing comes from this repository.
Set-Content (Join-Path $project 'Directory.Build.props') '<Project />'
Set-Content (Join-Path $project 'Directory.Packages.props') '<Project />'
Set-Content (Join-Path $project 'nuget.config') @"
<configuration>
  <config><add key="globalPackagesFolder" value="packages" /></config>
  <packageSources><clear /><add key="local" value="$packages" /></packageSources>
</configuration>
"@
Set-Content (Join-Path $project 'Check.csproj') @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><PackageReference Include="Folikon" Version="*-*" /></ItemGroup>
</Project>
"@
Set-Content (Join-Path $project 'Program.cs') @'
using Folikon;

try { Pdf.Create(doc => doc.Paragraph("No title")).ToArray(); }
catch (DocumentException e) { Console.WriteLine(e.Message); }

Pdf.Create(doc =>
{
    doc.Title("Package check").Culture("en-IE").Margins(25.Mm);
    doc.Heading("Package check");
    doc.Table(new[] { ("Bolt", 1.5m), ("Nut", 2m) }, t => { t.Column("Name", x => x.Item1); t.Column("Price", x => x.Item2).AsMoney("EUR"); });
}).Save("check.pdf");
'@

Push-Location $project
try { $output = dotnet run --project Check.csproj 2>&1 | Out-String }
finally { Pop-Location }
$pdf = Join-Path $project 'check.pdf'
if ($LASTEXITCODE -ne 0 -or $output -notmatch 'doc\.Title' -or -not (Test-Path $pdf)) { throw "The package does not work in a new project:`n$output" }
"ok     $($package.Name): $([Math]::Round($package.Length / 1KB)) KB, no dependencies, works in a new project"
