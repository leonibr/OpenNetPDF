$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$oracleBin = Join-Path $repo 'tests/PdfLibrary.Core.Tests/bin/Release/net10.0'
foreach ($name in @('UglyToad.PdfPig.Core.dll', 'UglyToad.PdfPig.Tokens.dll', 'UglyToad.PdfPig.Tokenization.dll', 'UglyToad.PdfPig.Fonts.dll', 'UglyToad.PdfPig.dll')) {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $oracleBin $name))
}
$observations = @()
foreach ($profile in @('short-none', 'short-flate', 'latin95-none', 'latin95-flate', 'long4096-none', 'long4096-flate')) {
    $expected = if ($profile.StartsWith('short-')) { 'H A!' } elseif ($profile.StartsWith('latin95-')) { -join (32..126 | ForEach-Object { [char]$_ }) } else { [string]::new([char]'H', 4096) }
    $pdf = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot ('text-measurement-' + $profile + '.pdf')))
    $document = [UglyToad.PdfPig.PdfDocument]::Open($pdf, [UglyToad.PdfPig.ParsingOptions]::new())
    try {
        $page = $document.GetPage(1)
        $text = $page.Text
        if ($document.NumberOfPages -ne 1 -or $text -cne $expected) { throw 'Independent extraction differs from recipe literal.' }
        $observations += [ordered]@{ profile = $profile; pageCount = $document.NumberOfPages; codeUnits = $text.Length; extractedUtf8Sha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text))); letterCount = $page.Letters.Count; firstBaselineX = $page.Letters[0].StartBaseLine.X; firstBaselineY = $page.Letters[0].StartBaseLine.Y; finalBaselineX = $page.Letters[$page.Letters.Count - 1].EndBaseLine.X }
    }
    finally { $document.Dispose() }
}
$bindings = @()
foreach ($file in Get-ChildItem -LiteralPath $oracleBin -Filter 'UglyToad.PdfPig*.dll') {
    $bindings += [ordered]@{ path = [IO.Path]::GetRelativePath($repo, $file.FullName).Replace('\', '/'); bytes = $file.Length; sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash }
}
$receipt = [ordered]@{ scope = 'Licensed managed PdfPig correctness outside timing; no product Open/text-reader claim'; oracleBindings = $bindings; observations = $observations }
$target = Join-Path $PSScriptRoot 'text-measurement-extraction-proof.json'
if (Test-Path -LiteralPath $target) { throw 'Refusing to overwrite oracle evidence.' }
[IO.File]::WriteAllText($target, ($receipt | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
$observations | ConvertTo-Json -Depth 5
