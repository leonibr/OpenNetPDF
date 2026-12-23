$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$assembly = Join-Path $repo 'src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.dll'
[void][Reflection.Assembly]::LoadFrom($assembly)
$first = Get-Content (Join-Path $PSScriptRoot 'literal-pdfs.json') -Raw | ConvertFrom-Json
$additional = Get-Content (Join-Path $PSScriptRoot 'additional-literal-pdfs.json') -Raw | ConvertFrom-Json
$long = Get-Content (Join-Path $PSScriptRoot 'extraction-measurement-input-proof.json') -Raw | ConvertFrom-Json
$profiles = @(
    @{Name='simple-short'; Row=($first.fixtures | Where-Object file -eq 'simple-truetype-basic.pdf'); Query='A'; Starts=@(2)},
    @{Name='identity-short'; Row=($first.fixtures | Where-Object file -eq 'type0-cross-byte-last-wins.pdf'); Query='XD'; Starts=@(2)},
    @{Name='form-short'; Row=($additional.fixtures | Where-Object file -eq 'simple-nested-repeated-form-resource-scope.pdf'); Query='XA'; Starts=@(0,2)}
)
foreach ($row in $long.profiles) { $profiles += @{Name=$row.profile;Row=$row;Query=$row.query;Starts=$row.expectedMatchStarts} }
$records = @(); $checks = 0
function SameNumber($actual,$expected) {
    if ([Math]::Abs([double]$actual-[double]$expected) -gt 0.0000001) { throw "Geometry differs: $actual / $expected" }
    $script:checks++
}
foreach ($profile in $profiles) {
    $row = $profile.Row
    $path = Join-Path $PSScriptRoot $row.file
    $bytes = [IO.File]::ReadAllBytes($path)
    $source = [IO.MemoryStream]::new($bytes,$false)
    $open = [PdfLibrary.PdfOpenOptions]::new(); $open.MaxInputBytes=262144; $open.LeaveOpen=$true
    $extraction = [PdfLibrary.PdfTextExtractionOptions]::new()
    $search = [PdfLibrary.PdfTextSearchOptions]::new()
    $document = $null
    try {
        $document = [PdfLibrary.PdfDocument]::Open($source,$open)
        $results = @($document.GetPageText(0,$extraction),$document.GetPageText(0,$extraction))
        foreach ($result in $results) {
            if ($result.Text -cne $row.expectedText -or $result.Glyphs.Count -ne $row.expectedGlyphs.Count) { throw 'Literal text/count differs.' }
            $checks += 2
            for ($i=0; $i -lt $result.Glyphs.Count; $i++) {
                $g=$result.Glyphs[$i]; $e=$row.expectedGlyphs[$i]
                if ($g.CharacterCode -ne $e.characterCode -or $g.Utf16Start -ne $e.utf16Start -or $g.Utf16Length -ne $e.utf16Length -or $g.RenderingMode -ne $e.renderingMode -or $g.SourceObject -ne $e.sourceObject -or $g.SourceGeneration -ne $e.sourceGeneration) { throw 'Literal glyph domain differs.' }
                $checks += 6
                SameNumber $g.Baseline.X $e.baseline[0]; SameNumber $g.Baseline.Y $e.baseline[1]
                SameNumber $g.Advance.X $e.advance[0]; SameNumber $g.Advance.Y $e.advance[1]
                $corners=@($g.MetricQuad.BottomLeft,$g.MetricQuad.BottomRight,$g.MetricQuad.TopRight,$g.MetricQuad.TopLeft)
                for ($q=0;$q -lt 4;$q++) { SameNumber $corners[$q].X $e.metricQuad[$q][0]; SameNumber $corners[$q].Y $e.metricQuad[$q][1] }
            }
        }
        $matches=$results[1].FindText($profile.Query,$search)
        if ($matches.Count -ne $profile.Starts.Count) { throw 'Literal match count differs.' }; $checks++
        for ($i=0;$i -lt $matches.Count;$i++) {
            $match=$matches[$i]; $start=[int]$profile.Starts[$i]
            if ($match.Utf16Start -ne $start -or $match.Utf16Length -ne $profile.Query.Length) { throw 'Literal match span differs.' }; $checks += 2
            $expectedIndices=@(for($j=0;$j -lt $row.expectedGlyphs.Count;$j++){ $e=$row.expectedGlyphs[$j]; if($e.utf16Start -lt $start+$profile.Query.Length -and $e.utf16Start+$e.utf16Length -gt $start){$j} })
            if ($match.GlyphIndices.Count -ne $expectedIndices.Count) { throw 'Literal match association count differs.' }; $checks++
            for($j=0;$j -lt $expectedIndices.Count;$j++){ if($match.GlyphIndices[$j] -ne $expectedIndices[$j]){throw 'Literal glyph association differs.'};$checks++ }
        }
        $records += [ordered]@{profile=$profile.Name;inputBytes=$bytes.Length;inputSha256=(Get-FileHash -LiteralPath $path).Hash;twoReparses=$true;utf16Units=$results[1].Text.Length;glyphs=$results[1].Glyphs.Count;matches=$matches.Count;sourcePositionAfterOperations=$source.Position;borrowedSourceReadableBeforeDispose=$source.CanRead}
    }
    finally { if($null -ne $document){$document.Dispose()};$source.Dispose();$document=$null;$results=$null;$matches=$null }
}
$receipt=[ordered]@{qualification='Finite default public admission and independent literal geometry/domain checks; not timing, benchmark or private counter';assemblySha256=(Get-FileHash -LiteralPath $assembly).Hash;scriptSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;runtimeVersion=[Environment]::Version.ToString();processArchitecture=[Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString();checks=$checks;profiles=$records}
$target=Join-Path $PSScriptRoot 'extraction-measurement-admission.json'
if(Test-Path -LiteralPath $target){throw 'Refusing overwrite.'}
[IO.File]::WriteAllText($target,($receipt|ConvertTo-Json -Depth 10),[Text.UTF8Encoding]::new($false))
[PSCustomObject]@{checks=$checks;profiles=$records;receiptSha256=(Get-FileHash -LiteralPath $target).Hash}|ConvertTo-Json -Depth 10
