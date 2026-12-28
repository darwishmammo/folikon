#requires -Version 7
<#
.SYNOPSIS
Builds the packages Folikon and Folikon.EInvoice and uses them from a new project, the way a developer would.

.DESCRIPTION
Checks that the packages contain exactly the expected files, that Folikon has no dependencies, and that
Folikon.EInvoice has only Folikon. Then it builds the examples with the packages. Everything is written to the folder
'artifacts'. Nothing is published, but the pipeline publishes exactly the files that were checked here.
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
        Files = 'README.md', 'THIRD-PARTY-NOTICES.md', 'icon.png', 'licenses/OFL.txt', 'licenses/UNICODE-LICENSE.txt',
            'lib/net10.0/Folikon.dll', 'lib/net10.0/Folikon.xml', 'lib/net10.0/Folikon.Core.dll', 'lib/net10.0/Folikon.Core.xml', 'lib/net10.0/Folikon.Layout.dll'
        Symbols = 'lib/net10.0/Folikon.pdb', 'lib/net10.0/Folikon.Core.pdb', 'lib/net10.0/Folikon.Layout.pdb'
        Dependencies = @()
    }
    'Folikon.EInvoice' = @{
        Files = 'README.md', 'THIRD-PARTY-NOTICES.md', 'icon.png', 'licenses/UNICODE-LICENSE.txt', 'lib/net10.0/Folikon.EInvoice.dll', 'lib/net10.0/Folikon.EInvoice.xml'
        Symbols = @('lib/net10.0/Folikon.EInvoice.pdb')
        Dependencies = @('Folikon {version}')
    }
}

# As on GitHub. Without a remote repository, another address shows that the links are right.
$settings = @('-c', 'Release', '--nologo', '-v', 'quiet', '-p:ContinuousIntegrationBuild=true')
$commit = git -C $root rev-parse HEAD
if (-not (git -C $root remote)) { $settings += '-p:RepositoryUrl=https://github.com/example/folikon' }

function Get-Files($archive) { $archive.Entries.FullName | Where-Object { $_ -notmatch '^(_rels|package|\[Content_Types\])' } | Sort-Object }
function Get-Text($archive, $name) {
    $reader = [IO.StreamReader]::new($archive.GetEntry($name).Open())
    try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}

$report = foreach ($name in $expected.Keys | Sort-Object) {
    dotnet pack (Join-Path $root "src/$name") -o $packages @settings
    if ($LASTEXITCODE -ne 0) { throw "The package $name could not be built." }

    $package = Get-ChildItem $packages -Filter *.nupkg | Where-Object Name -match "^$([regex]::Escape($name))\.\d"
    $version = $package.BaseName.Substring($name.Length + 1)
    $archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $difference = Compare-Object (@($expected[$name].Files) + "$name.nuspec" | Sort-Object) (Get-Files $archive)
        if ($difference) { throw "$name has other files than expected:`n$($difference | Out-String)" }
        $about = ([xml](Get-Text $archive "$name.nuspec")).package.metadata
        $dependencies = @($about.dependencies.group.dependency | Where-Object { $_ } | ForEach-Object { "$($_.id) $($_.version)" })
        $wanted = @($expected[$name].Dependencies | ForEach-Object { $_ -replace '\{version\}', $version })
        if (Compare-Object @($wanted + '-') @($dependencies + '-')) { throw "$name has the dependencies '$($dependencies -join ', ')' instead of '$($wanted -join ', ')'." }
        if ($about.license.'#text' -ne 'MIT' -or $about.icon -ne 'icon.png' -or $about.readme -ne 'README.md') { throw "$name does not name its licence, icon or readme." }
        if ($about.authors -ne 'Folikon contributors') { throw "$name has the author '$($about.authors)'." }
        if ($about.repository.commit -ne $commit -or $about.repository.url -notmatch '^https://') { throw "$name does not say from which commit it is: $($about.repository.OuterXml)" }
        if ($about.releaseNotes -notmatch "^https://\S+/blob/$commit/CHANGELOG\.md$") { throw "$name does not lead to its changes: '$($about.releaseNotes)'" }
        # The website of NuGet knows neither the files of the repository nor HTML.
        $readme = Get-Text $archive 'README.md'
        $broken = [regex]::Matches($readme, '\]\((?!https://)[^)]*\)|<img[^>]*>|!\[[^\]]*\]\((?!https://raw\.githubusercontent\.com/)[^)]*\)').Value
        if ($broken) { throw "The readme of $name has parts that do not work on the website of NuGet: $($broken -join ', ')" }
        if ($readme -notmatch "/blob/$commit/docs/") { throw "The readme of $name has no links to the guide." }
    }
    finally { $archive.Dispose() }

    $archive = [IO.Compression.ZipFile]::OpenRead([IO.Path]::ChangeExtension($package.FullName, 'snupkg'))
    try {
        $difference = Compare-Object (@($expected[$name].Symbols) + "$name.nuspec" | Sort-Object) (Get-Files $archive)
        if ($difference) { throw "The symbols of $name have other files than expected:`n$($difference | Out-String)" }
    }
    finally { $archive.Dispose() }
    "ok     $($package.Name): $([Math]::Round($package.Length / 1KB)) KB, dependencies: $($dependencies.Count ? $dependencies -join ', ' : 'none')"
}
$report

# Anybody can build the same files again from the same commit.
$output = Join-Path $root 'src/Folikon.EInvoice/bin/Release/net10.0'
$first = Get-FileHash "$output/Folikon*.dll", "$output/Folikon*.pdb"
dotnet build (Join-Path $root 'src/Folikon.EInvoice') --no-incremental @settings | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The second build failed.' }
if (Compare-Object $first (Get-FileHash "$output/Folikon*.dll", "$output/Folikon*.pdb") -Property Path, Hash) { throw 'A second build gives other files.' }
"ok     a second build gives the same $($first.Count) files"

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
