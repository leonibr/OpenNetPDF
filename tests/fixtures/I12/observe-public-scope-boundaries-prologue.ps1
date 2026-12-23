$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$assembly = Join-Path $repo 'src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.dll'
[void][Reflection.Assembly]::LoadFrom($assembly)
$inputPath = Join-Path $PSScriptRoot 'literal-rollback-two-pages.pdf'
$bytes = [IO.File]::ReadAllBytes($inputPath)
$probes = @()
function Probe([long]$limit, [string]$kind) {
    $options = [PdfLibrary.PdfOpenOptions]::new()
    if ($kind -eq 'storage') { $options.MaxAccountedStorageBytes = $limit }
    else { $options.MaxLifetimeWork = $limit }
    $source = [IO.MemoryStream]::new($bytes, $false)
    $document = $null
    try {
        $document = [PdfLibrary.PdfDocument]::Open($source, $options)
        if ($kind -eq 'work') {
            $textOptions = [PdfLibrary.PdfTextExtractionOptions]::new()
            $textOptions.MaxTextCodeUnits = 299; $textOptions.MaxGlyphs = 300
            try { $null = $document.GetPageText(1, $textOptions); throw 'Expected controlled output refusal.' }
            catch [PdfLibrary.PdfException] {
                if ($_.Exception.LimitName -ne 'MaxTextCodeUnits') { throw }
            }
        }
        $text = $document.GetPageText(0)
        if ($text.Text -cne 'H A!') { throw 'Literal result differs.' }
        return [ordered]@{ kind = $kind; limit = $limit; admitted = $true; code = $null; featureId = $null; operation = $null; limitName = $null }
    }
    catch [PdfLibrary.PdfException] {
        if ($_.Exception.Code -ne 'ResourceLimitExceeded') { throw }
        return [ordered]@{ kind = $kind; limit = $limit; admitted = $false; code = $_.Exception.Code; featureId = $_.Exception.FeatureId; operation = $_.Exception.Operation; limitName = $_.Exception.LimitName }
    }
    finally { if ($null -ne $document) { $document.Dispose() }; $source.Dispose() }
}
$boundaries = @()
foreach ($kind in @('storage', 'work')) {
    $low = if ($kind -eq 'storage') { 20479L } else { 1L }
    $high = 1048576L
    $upper = Probe $high $kind; $probes += $upper
    if (-not $upper.admitted) { throw 'Finite upper probe refused.' }
    while ($high - $low -gt 1) {
        $middle = $low + [long][Math]::Floor(($high - $low) / 2.0)
        $result = Probe $middle $kind; $probes += $result
        if ($result.admitted) { $high = $middle } else { $low = $middle }
    }
    $positive = Probe $high $kind; $negative = Probe ($high - 1) $kind
    $probes += $positive; $probes += $negative
    if (-not $positive.admitted -or $negative.admitted) { throw 'Adjacent public boundary differs.' }
    $boundaries += [ordered]@{ kind = $kind; observedMinimalConfiguredAdmission = $high; adjacentRefusal = $negative }
}
$receipt = [ordered]@{ scope = 'Public fresh workflow observation, not private counter/exact heap/native CPU'; workflows = [ordered]@{ storage = 'Fresh Open(two-page source), GetPageText(0)'; work = 'Fresh Open, GetPageText(1 MaxText299/MaxGlyph300) expected output refusal, GetPageText(0)' }; assemblySha256 = (Get-FileHash -LiteralPath $assembly).Hash; inputSha256 = (Get-FileHash -LiteralPath $inputPath).Hash; scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash; boundaries = $boundaries; probes = $probes }
$target = Join-Path $PSScriptRoot 'public-scope-boundaries-prologue.json'
if (Test-Path -LiteralPath $target) { throw 'Refusing to overwrite observations.' }
[IO.File]::WriteAllText($target, ($receipt | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
$boundaries | ForEach-Object { [PSCustomObject]$_ } | ConvertTo-Json -Depth 6
