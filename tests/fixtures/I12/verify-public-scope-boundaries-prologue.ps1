$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$assembly = Join-Path $repo 'src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.dll'
$observationPath = Join-Path $PSScriptRoot 'public-scope-boundaries-prologue.json'
$observation = Get-Content -LiteralPath $observationPath -Raw | ConvertFrom-Json
if ((Get-FileHash -LiteralPath $assembly).Hash -ne $observation.assemblySha256) { throw 'Observed binary drift.' }
[void][Reflection.Assembly]::LoadFrom($assembly)
$inputPath = Join-Path $PSScriptRoot 'literal-rollback-two-pages.pdf'
if ((Get-FileHash -LiteralPath $inputPath).Hash -ne $observation.inputSha256) { throw 'Input drift.' }
$bytes = [IO.File]::ReadAllBytes($inputPath)
$results = @()
foreach ($kind in @('storage', 'work')) {
    foreach ($limit in $(if ($kind -eq 'storage') { @(157695L,157694L) } else { @(31860L,31859L) })) {
        $options = [PdfLibrary.PdfOpenOptions]::new()
        if ($kind -eq 'storage') { $options.MaxAccountedStorageBytes = $limit } else { $options.MaxLifetimeWork = $limit }
        $source = [IO.MemoryStream]::new($bytes, $false); $document = $null; $phase = 'Open'
        try {
            $document = [PdfLibrary.PdfDocument]::Open($source, $options)
            if ($kind -eq 'work') {
                $phase = 'ExpectedLongOutputRefusal'
                $textOptions = [PdfLibrary.PdfTextExtractionOptions]::new(); $textOptions.MaxTextCodeUnits = 299; $textOptions.MaxGlyphs = 300
                try { $null = $document.GetPageText(1, $textOptions); throw 'Expected output refusal.' }
                catch [PdfLibrary.PdfException] { if ($_.Exception.LimitName -ne 'MaxTextCodeUnits') { throw } }
            }
            $phase = 'ShortGetPageText'
            if ($document.GetPageText(0).Text -cne 'H A!') { throw 'Literal text differs.' }
            if ($kind -eq 'storage') {
                $phase = 'ExpectedLongStorageRefusal'
                try { $null = $document.GetPageText(1); throw 'Expected larger output storage refusal.' }
                catch [PdfLibrary.PdfException] { if ($_.Exception.LimitName -ne 'MaxAccountedStorageBytes') { throw } }
                $phase = 'ShortRetryAfterStorageRefusal'
                if ($document.GetPageText(0).Text -cne 'H A!') { throw 'Storage was not restored.' }
            }
            $results += [ordered]@{ kind = $kind; limit = $limit; admitted = $true; finalPhase = $phase }
        }
        catch [PdfLibrary.PdfException] {
            $wanted = if ($kind -eq 'storage') { 'MaxAccountedStorageBytes' } else { 'MaxLifetimeWork' }
            if ($_.Exception.Code -ne 'ResourceLimitExceeded' -or $_.Exception.FeatureId -ne 'PDF-080' -or $_.Exception.Operation -ne 'GetPageText' -or $_.Exception.LimitName -ne $wanted -or $phase -ne 'ShortGetPageText') { throw }
            $results += [ordered]@{ kind = $kind; limit = $limit; admitted = $false; finalPhase = $phase; code = $_.Exception.Code; featureId = $_.Exception.FeatureId; operation = $_.Exception.Operation; limitName = $_.Exception.LimitName }
        }
        finally { if ($null -ne $document) { $document.Dispose() }; $source.Dispose() }
    }
}
$bindings = @()
foreach ($path in @($assembly,$inputPath,$observationPath,$PSCommandPath)) { $bindings += [ordered]@{ path = $path; bytes = (Get-Item -LiteralPath $path).Length; sha256 = (Get-FileHash -LiteralPath $path).Hash } }
$receipt = [ordered]@{ scope = 'Literal public configured admission/failure-phase/rollback verification; not private work or physical heap'; bindings = $bindings; results = $results }
$target = Join-Path $PSScriptRoot 'public-scope-boundary-verification-prologue.json'
if (Test-Path -LiteralPath $target) { throw 'Refusing to overwrite.' }
[IO.File]::WriteAllText($target, ($receipt | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
$results | ForEach-Object { [PSCustomObject]$_ } | ConvertTo-Json -Depth 6
