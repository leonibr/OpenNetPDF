$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$assembly = Join-Path $repo 'src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.dll'
[void][Reflection.Assembly]::LoadFrom($assembly)
$inputPath = Join-Path $PSScriptRoot 'simple-overlapping-search.pdf'
$source = [IO.File]::OpenRead($inputPath)
$document = $null
try { $document = [PdfLibrary.PdfDocument]::Open($source); $text = $document.GetPageText(0) }
finally { if ($null -ne $document) { $document.Dispose() }; $source.Dispose() }
$probes = @()
function Probe([long]$limit) {
    $options = [PdfLibrary.PdfTextSearchOptions]::new()
    $options.MaxWork = $limit; $options.MaxQueryCodeUnits = 3; $options.MaxMatches = 2
    $options.MaxAccountedStorageBytes = 744
    try {
        $matches = $text.FindText('ABA', $options)
        if ($matches.Count -ne 2 -or $matches[1].Utf16Start -ne 2) { throw 'Independent overlap differs.' }
        return [ordered]@{ limit=$limit; admitted=$true; count=2 }
    }
    catch [PdfLibrary.PdfException] {
        if ($_.Exception.Code -ne 'ResourceLimitExceeded' -or $_.Exception.FeatureId -ne 'PDF-080' -or $_.Exception.Operation -ne 'FindText' -or $_.Exception.LimitName -ne 'MaxWork') { throw }
        return [ordered]@{ limit=$limit; admitted=$false; code=$_.Exception.Code; featureId=$_.Exception.FeatureId; operation=$_.Exception.Operation; limitName=$_.Exception.LimitName }
    }
}
$low = 1L; $high = 10000L
$upper = Probe $high; $probes += $upper
if (-not $upper.admitted) { throw 'Finite upper refused.' }
while ($high-$low -gt 1) {
    $middle = $low + [long][Math]::Floor(($high-$low)/2.0)
    $result = Probe $middle; $probes += $result
    if ($result.admitted) { $high=$middle } else { $low=$middle }
}
$positive = Probe $high; $negative = Probe ($high-1); $probes += $positive; $probes += $negative
if (-not $positive.admitted -or $negative.admitted) { throw 'Adjacent outcome differs.' }
$receipt = [ordered]@{ qualification='Observed configured per-call search admission; not private work counter, CPU or heap';
    sourceDisposedBeforeSearch=$true; query='ABA'; fixtureSha256=(Get-FileHash -LiteralPath $inputPath).Hash;
    assemblySha256=(Get-FileHash -LiteralPath $assembly).Hash; scriptSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;
    observedMinimalConfiguredAdmission=$high; adjacentRefusal=$negative; probes=$probes }
$target = Join-Path $PSScriptRoot 'public-search-work-observation.json'
if (Test-Path -LiteralPath $target) { throw 'Refusing overwrite.' }
[IO.File]::WriteAllText($target,($receipt|ConvertTo-Json -Depth 10),[Text.UTF8Encoding]::new($false))
[PSCustomObject]@{ observedMinimalConfiguredAdmission=$high; adjacentRefusal=$negative } | ConvertTo-Json -Depth 6
