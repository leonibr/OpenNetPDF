#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-DotNetStep {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $args failed ($LASTEXITCODE)" }
}
$commit = & git rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Could not determine the Git commit for package verification.' }
[xml]$coreProject = Get-Content 'src/OpenNetPdf/OpenNetPdf.csproj' -Raw
$versionPrefix = $coreProject.SelectSingleNode('/Project/PropertyGroup/VersionPrefix').InnerText
$versionSuffix = $coreProject.SelectSingleNode('/Project/PropertyGroup/VersionSuffix').InnerText
$version = $versionPrefix
if ($versionSuffix) { $version = "$versionPrefix-$versionSuffix" }

$repository = 'https://github.com/leonibr/OpenNetPDF'
$feed = Join-Path $PSScriptRoot 'artifacts/packages'
$consumer = Join-Path $PSScriptRoot 'artifacts/consumer'
if ((Test-Path $feed) -or (Test-Path $consumer)) { throw 'Use a fresh checkout or move the previous artifacts directory.' }
Invoke-DotNetStep restore OpenNetPdf.slnx --locked-mode
Invoke-DotNetStep build OpenNetPdf.slnx -c Release --no-restore -warnaserror '-p:ContinuousIntegrationBuild=true'
Invoke-DotNetStep run --project tools/OpenNetPdf.Tools.ApiReview -c Release
foreach ($suite in 'Core','Web') {
    $testArguments = @('test', "tests/OpenNetPdf.Tests.$suite", '-c', 'Release', '--no-build',
        '--logger', "trx;LogFileName=$suite.trx", '--results-directory', 'artifacts/results')
    if ($suite -eq 'Web') {
        # Test hosts use fixed configuration. Avoid opening a file watcher per host.
        $testArguments += @('--environment', 'DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false')
    }
    Invoke-DotNetStep @testArguments
}
foreach ($project in 'OpenNetPdf','OpenNetPdf.Layout') {
    Invoke-DotNetStep pack "src/$project" -c Release --no-build -o $feed
}
# Compile each example separately. The preview reads the preceding drawing. Layout resolves Core transitively.
function Invoke-PackageExample {
    param([string]$Markdown, [int]$Index, [string]$Output)
    $blocks = [regex]::Matches((Get-Content $Markdown -Raw), '(?s)```csharp\s+(.*?)```')
    if ($blocks.Count -le $Index) { throw "Missing C# example $Index in $Markdown" }
    Set-Content Program.cs $blocks[$Index].Groups[1].Value
    Invoke-DotNetStep run --no-restore -c Release
    if ((Get-Item $Output).Length -lt 1) { throw "Missing output $Output" }
}

$root = $PSScriptRoot
foreach ($package in 'OpenNetPdf','OpenNetPdf.Layout') {
    $project = Join-Path $consumer "$package.Consumer"
    Invoke-DotNetStep new console --no-restore -o $project -f net10.0
    Push-Location $project
    try {
        Set-Content Directory.Packages.props '<Project />'
        Set-Content Directory.Build.props '<Project />'
        $path = (Get-Item *.csproj).FullName
        [xml]$xml = Get-Content $path -Raw
        $references = $xml.CreateElement('ItemGroup')
        $reference = $xml.CreateElement('PackageReference')
        $reference.SetAttribute('Include', $package)
        $reference.SetAttribute('Version', $version)
        [void]$references.AppendChild($reference)
        [void]$xml.DocumentElement.AppendChild($references)
        $xml.Save($path)
        Invoke-DotNetStep restore --source $feed --packages "$consumer/cache"
        $installed = "$consumer/cache/$($package.ToLowerInvariant())/$version"
        [xml]$manifest = Get-Content "$installed/$($package.ToLowerInvariant()).nuspec" -Raw
        $meta = $manifest.package.metadata
        if ($meta.id -cne $package -or $meta.version -ne $version -or
            $meta.projectUrl -cne $repository -or $meta.repository.url -cne "$repository.git" -or
            $meta.repository.commit -cne $commit -or
            !$meta.tags -or !$meta.releaseNotes -or $meta.readme -cne 'Package.md' -or
            $meta.icon -cne 'opennetpdf.png' -or !(Test-Path "$installed/$($meta.icon)")) {
            throw "Missing release metadata or branding in $package"
        }
        $dependencies = @($meta.dependencies.group.dependency | Where-Object { $_ })
        if ($package -eq 'OpenNetPdf' -and $dependencies.Count -ne 0) {
            throw 'Core must remain dependency-free'
        }
        if ($package -eq 'OpenNetPdf.Layout' -and ($dependencies.Count -ne 1 -or
            $dependencies[0].id -cne 'OpenNetPdf' -or $dependencies[0].version -ne $meta.version)) {
            throw 'Layout must reference the matching Core package'
        }
        $binary = "$installed/lib/net10.0/$package.dll"
        if ([System.Reflection.AssemblyName]::GetAssemblyName($binary).Name -cne $package) {
            throw "Unexpected library assembly name in $package"
        }
        $documentation = "$installed/lib/net10.0/$package.xml"
        [xml]$docs = Get-Content $documentation -Raw
        if ($docs.doc.assembly.name -cne $package -or !$docs.doc.members.member) {
            throw "Missing or mismatched IntelliSense documentation in $package"
        }
        if ($package -eq 'OpenNetPdf') {
            Invoke-PackageExample "$root/README.md" 0 letter.pdf
            Invoke-PackageExample "$installed/Package.md" 0 drawing.pdf
            Invoke-PackageExample "$installed/Package.md" 1 drawing.pdf
        } else {
            Copy-Item "$root/tests/fixtures/I11/ABeeZee-Regular.ttf" licensed-font.ttf
            Invoke-PackageExample "$installed/Package.md" 0 paragraphs.pdf
            Invoke-PackageExample "$installed/Package.md" 1 table.pdf
        }
    } finally { Pop-Location }
}
