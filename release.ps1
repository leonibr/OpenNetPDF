#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-DotNetStep {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $args failed ($LASTEXITCODE)" }
}
$feed = Join-Path $PSScriptRoot 'artifacts/packages'
$consumer = Join-Path $PSScriptRoot 'artifacts/consumer'
if ((Test-Path $feed) -or (Test-Path $consumer)) { throw 'Use a fresh checkout or move the previous artifacts directory.' }
Invoke-DotNetStep restore NPDF.slnx --locked-mode
Invoke-DotNetStep build NPDF.slnx -c Release --no-restore
foreach ($suite in 'Core','Web') {
    Invoke-DotNetStep test "tests/PdfLibrary.$suite.Tests" -c Release --no-build --logger "trx;LogFileName=$suite.trx" --results-directory artifacts/results
}
foreach ($library in 'Core','Layout') {
    Invoke-DotNetStep pack "src/PdfLibrary.$library" -c Release --no-build -o $feed
}
Invoke-DotNetStep new console --no-restore -o $consumer -f net10.0
$example = (((Get-Content README.md -Raw) -split '```csharp')[1] -split '```')[0]
if (!$example) { throw 'Missing README example' }
Set-Content "$consumer/Program.cs" ($example + [Environment]::NewLine + 'Console.WriteLine(typeof(PdfLibrary.Layout.PdfParagraphLayout).Assembly.FullName);')
# The generated consumer must not inherit or edit repository package versions.
Set-Content "$consumer/Directory.Packages.props" '<Project />'
Set-Content "$consumer/Directory.Build.props" '<Project />'
foreach ($package in 'NPdf','NPdf.Layout') {
    Invoke-DotNetStep add $consumer package $package --version 0.1.0-alpha.1 --no-restore
}
Push-Location $consumer
try {
    Invoke-DotNetStep restore --source $feed --packages "$consumer/cache"
    Invoke-DotNetStep run --no-restore -c Release
    if ((Get-Item letter.pdf).Length -lt 1) { throw 'Missing PDF' }
} finally { Pop-Location }
