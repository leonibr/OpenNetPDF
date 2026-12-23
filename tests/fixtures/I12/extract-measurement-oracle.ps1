$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$oracleBin = Join-Path $repo 'tests/PdfLibrary.Core.Tests/bin/Release/net10.0'
$manifestPath = Join-Path $PSScriptRoot 'extraction-measurement-domain-proof-v2.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$bindings = @()
foreach ($file in Get-ChildItem -LiteralPath $oracleBin -Filter 'UglyToad.PdfPig*.dll') {
    $bindings += [ordered]@{ path = [IO.Path]::GetRelativePath($repo, $file.FullName).Replace('\', '/'); bytes = $file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash; assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($file.FullName).Version.ToString() }
}
foreach ($name in @('UglyToad.PdfPig.Core.dll', 'UglyToad.PdfPig.Tokens.dll', 'UglyToad.PdfPig.Tokenization.dll', 'UglyToad.PdfPig.Fonts.dll', 'UglyToad.PdfPig.dll')) {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $oracleBin $name))
}
$observations = @()
foreach ($fixture in ($manifest.profiles | Where-Object { $null -ne $_.expectedText })) {
    $path = Join-Path $PSScriptRoot $fixture.file
    $bytes = [IO.File]::ReadAllBytes($path)
    if ($bytes.Length -ne $fixture.inputBytes -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -cne $fixture.inputSha256) { throw 'Pinned input differs.' }
    $document = $null
    try {
        $document = [UglyToad.PdfPig.PdfDocument]::Open($bytes, [UglyToad.PdfPig.ParsingOptions]::new())
        $page = $document.GetPage(1)
        $letters = @($page.Letters | ForEach-Object {
            [ordered]@{ value = $_.Value; utf16CodeUnits = $_.Value.Length; startBaseline = @($_.StartBaseLine.X, $_.StartBaseLine.Y); endBaseline = @($_.EndBaseLine.X, $_.EndBaseLine.Y); fontSize = $_.FontSize; inkRectangle = [ordered]@{ bottomLeft = @($_.GlyphRectangle.BottomLeft.X, $_.GlyphRectangle.BottomLeft.Y); bottomRight = @($_.GlyphRectangle.BottomRight.X, $_.GlyphRectangle.BottomRight.Y); topRight = @($_.GlyphRectangle.TopRight.X, $_.GlyphRectangle.TopRight.Y); topLeft = @($_.GlyphRectangle.TopLeft.X, $_.GlyphRectangle.TopLeft.Y) } }
        })
        $observations += [ordered]@{ file = $fixture.file; inputSha256 = $fixture.inputSha256; outcome = 'Opened'; pageCount = $document.NumberOfPages; expectedText = $fixture.expectedText; actualText = $page.Text; exactTextMatch = $page.Text -ceq $fixture.expectedText; actualUtf16CodeUnits = $page.Text.Length; actualUtf8Sha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($page.Text))); letters = $letters }
    }
    catch {
        $observations += [ordered]@{ file = $fixture.file; inputSha256 = $fixture.inputSha256; outcome = 'OracleException'; exceptionType = $_.Exception.GetType().FullName; message = $_.Exception.Message; exactTextMatch = $false }
    }
    finally { if ($null -ne $document) { $document.Dispose() } }
}
$receipt = [ordered]@{ scope = 'Existing licensed managed PdfPig measurement-input oracle observations; no timing, collector certification or I12 acceptance'; method = 'Fresh public PdfDocument.Open(byte[], ParsingOptions) per pinned input, GetPage(1), Text and Letters; Dispose in finally'; limitations = @('GlyphRectangle is ink geometry, not the PDF descriptor ascent/descent metric quad.', 'EndBaseLine excludes following character/word spacing; compare subsequent start positions separately.', 'Oracle differences remain recorded and do not rewrite literal expectations.'); manifestSha256 = (Get-FileHash -LiteralPath $manifestPath).Hash; scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash; host = [ordered]@{ powershell = $PSVersionTable.PSVersion.ToString(); runtime = [Runtime.InteropServices.RuntimeInformation]::FrameworkDescription; os = [Runtime.InteropServices.RuntimeInformation]::OSDescription; architecture = [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString() }; oracleBindings = $bindings; observations = $observations }
$target = Join-Path $PSScriptRoot 'extraction-measurement-oracle-observations.json'
if (Test-Path -LiteralPath $target) { throw 'Refusing to overwrite oracle evidence.' }
[IO.File]::WriteAllText($target, ($receipt | ConvertTo-Json -Depth 20), [Text.UTF8Encoding]::new($false))
$observations | Select-Object file, outcome, exactTextMatch, actualUtf16CodeUnits | ConvertTo-Json
