#requires -Version 7
<#
.SYNOPSIS
Builds the packages Folikon and Folikon.EInvoice and uses them from a new project, the way a developer would.

.DESCRIPTION
Checks that the packages contain exactly the expected files, that Folikon has no dependencies, and that
Folikon.EInvoice has only Folikon. Everything is written to the folder 'artifacts'. Nothing is published.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$packages = Join-Path $root 'artifacts/packages'
$project = Join-Path $root 'artifacts/package-check'
foreach ($folder in $packages, $project) {
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    New-Item $folder -ItemType Directory | Out-Null
}

$expected = @{
    'Folikon' = @{
        Files = 'README.md', 'THIRD-PARTY-NOTICES.md', 'licenses/OFL.txt', 'licenses/UNICODE-LICENSE.txt',
            'lib/net10.0/Folikon.dll', 'lib/net10.0/Folikon.xml', 'lib/net10.0/Folikon.Core.dll', 'lib/net10.0/Folikon.Core.xml', 'lib/net10.0/Folikon.Layout.dll'
        Dependencies = @()
    }
    'Folikon.EInvoice' = @{
        Files = 'README.md', 'THIRD-PARTY-NOTICES.md', 'licenses/UNICODE-LICENSE.txt', 'lib/net10.0/Folikon.EInvoice.dll', 'lib/net10.0/Folikon.EInvoice.xml'
        Dependencies = @('Folikon {version}')
    }
}
$report = foreach ($name in $expected.Keys | Sort-Object) {
    dotnet pack (Join-Path $root "src/$name") -c Release -o $packages --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "The package $name could not be built." }

    $package = Get-ChildItem $packages -Filter *.nupkg | Where-Object Name -match "^$([regex]::Escape($name))\.\d"
    $version = $package.BaseName.Substring($name.Length + 1)
    $archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $files = $archive.Entries.FullName | Where-Object { $_ -notmatch '^(_rels|package|\[Content_Types\])' } | Sort-Object
        $difference = Compare-Object (@($expected[$name].Files) + "$name.nuspec" | Sort-Object) $files
        if ($difference) { throw "$name has other files than expected:`n$($difference | Out-String)" }
        $reader = [IO.StreamReader]::new($archive.GetEntry("$name.nuspec").Open())
        $nuspec = [xml]$reader.ReadToEnd()
        $reader.Dispose()
        $dependencies = @($nuspec.package.metadata.dependencies.group.dependency | Where-Object { $_ } | ForEach-Object { "$($_.id) $($_.version)" })
        $wanted = @($expected[$name].Dependencies | ForEach-Object { $_ -replace '\{version\}', $version })
        if (Compare-Object @($wanted + '-') @($dependencies + '-')) { throw "$name has the dependencies '$($dependencies -join ', ')' instead of '$($wanted -join ', ')'." }
    }
    finally { $archive.Dispose() }
    "ok     $($package.Name): $([Math]::Round($package.Length / 1KB)) KB, dependencies: $($dependencies.Count ? $dependencies -join ', ' : 'none')"
}
$report

# The project has its own settings and package folder, so that nothing comes from this repository. Only Folikon.EInvoice
# is named, because it brings Folikon with it.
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
  <ItemGroup><PackageReference Include="Folikon.EInvoice" Version="*-*" /></ItemGroup>
</Project>
"@
Set-Content (Join-Path $project 'Program.cs') @'
using Folikon;
using Folikon.EInvoice;

try { Pdf.Create(doc => doc.Paragraph("No title")).ToArray(); }
catch (DocumentException e) { Console.WriteLine(e.Message); }

Pdf.Create(doc =>
{
    doc.Title("Package check").Culture("en-IE").Margins(25.Mm);
    doc.Heading("Package check");
    doc.Table(new[] { ("Bolt", 1.5m), ("Nut", 2m) }, t => { t.Column("Name", x => x.Item1); t.Column("Price", x => x.Item2).AsMoney("EUR"); });
}).Save("check.pdf");

var invoice = new Invoice
{
    Number = "1", Date = new(2027, 1, 4), Culture = "en-IE", DeliveryDate = new(2027, 1, 4),
    Seller = new() { Name = "Seller", Address = new("Road 1", "D01", "Dublin", "IE"), VatId = "IE1234567FA" },
    Buyer = new() { Name = "Buyer", Address = new("Road 2", "D02", "Dublin", "IE") },
    Lines = [new("Bolt", 2, Unit.Piece, 1.5m, Vat.Standard(0.23m))],
    Payment = new() { DueDate = new(2027, 2, 4) },
};
invoice.SavePdf("invoice.pdf");
try { (invoice with { Payment = null }).SavePdf("wrong.pdf"); }
catch (InvoiceException e) { Console.WriteLine(e.Message); }
'@

Push-Location $project
try { $output = dotnet run --project Check.csproj 2>&1 | Out-String }
finally { Pop-Location }
$missing = 'check.pdf', 'invoice.pdf' | Where-Object { -not (Test-Path (Join-Path $project $_)) }
if ($LASTEXITCODE -ne 0 -or $output -notmatch 'doc\.Title' -or $output -notmatch 'BR-CO-25' -or $missing) { throw "The packages do not work in a new project:`n$output" }
'ok     both work in a new project'

# The examples, with the packages in place of the projects of this repository.
$examples = Get-ChildItem (Join-Path $root 'examples') -Directory
foreach ($example in $examples) {
    $copy = New-Item (Join-Path $project "examples/$($example.Name)") -ItemType Directory
    Copy-Item (Join-Path $example.FullName '*') $copy -Include *.cs
    $text = Get-Content (Join-Path $example.FullName "$($example.Name).csproj") -Raw
    $changed = $text -replace '<ProjectReference Include="\.\./\.\./src/([^/]+)/[^"]+" />', '<PackageReference Include="$1" Version="*-*" />'
    if ($changed -eq $text) { throw "The example $($example.Name) has no reference that could be replaced." }
    Set-Content (Join-Path $copy "$($example.Name).csproj") $changed
}
$projects = $examples | ForEach-Object { '<Project Path="examples/{0}/{0}.csproj" />' -f $_.Name }
Set-Content (Join-Path $project 'Examples.slnx') "<Solution>$projects</Solution>"
$output = dotnet build (Join-Path $project 'Examples.slnx') --nologo -v quiet 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { throw "The examples do not build with the packages:`n$output" }
# The web service needs requests, which the tests send.
foreach ($example in $examples | Where-Object Name -ne 'WebApi') {
    $output = dotnet (Join-Path $project "examples/$($example.Name)/bin/Debug/net10.0/$($example.Name).dll") $project 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "The example $($example.Name) does not work with the packages:`n$output" }
}
$missing = 'invoice.pdf', 'own-invoice.pdf', 'report.pdf' | Where-Object { -not (Test-Path (Join-Path $project $_)) }
if ($missing) { throw "The examples did not create $missing." }
"ok     $($examples.Count) examples work with the packages"
