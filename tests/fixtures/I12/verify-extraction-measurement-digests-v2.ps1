$ErrorActionPreference='Stop'
$repo=(Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$assembly=Join-Path $repo 'src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.dll'
[void][Reflection.Assembly]::LoadFrom($assembly)
$proofPath=Join-Path $PSScriptRoot 'extraction-measurement-domain-proof-v2.json'
$proof=Get-Content -LiteralPath $proofPath -Raw|ConvertFrom-Json
$culture=[Globalization.CultureInfo]::InvariantCulture
function Coordinate($value){return [Math]::Round([double]$value,6,[MidpointRounding]::ToEven).ToString('F6',$culture)}
function HashText([string]$value){return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes($value)))}
$rows=@()
foreach($row in $proof.profiles){
    $bytes=[IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $row.file))
    $source=[IO.MemoryStream]::new($bytes,$false)
    $open=[PdfLibrary.PdfOpenOptions]::new();$open.MaxInputBytes=262144;$open.LeaveOpen=$true
    $document=$null
    try{
        $document=[PdfLibrary.PdfDocument]::Open($source,$open)
        $text=$document.GetPageText(0)
        $matches=$text.FindText($row.query)
        $glyphLines=[Text.StringBuilder]::new()
        foreach($g in $text.Glyphs){
            $fields=[Collections.Generic.List[string]]::new()
            foreach($value in @($g.CharacterCode,$g.Utf16Start,$g.Utf16Length)){$fields.Add($value.ToString($culture))}
            foreach($point in @($g.Baseline,$g.Advance,$g.MetricQuad.BottomLeft,$g.MetricQuad.BottomRight,$g.MetricQuad.TopRight,$g.MetricQuad.TopLeft)){$fields.Add((Coordinate $point.X));$fields.Add((Coordinate $point.Y))}
            foreach($value in @($g.RenderingMode,$g.SourceObject,$g.SourceGeneration,$g.SourceOffset)){if($null -eq $value){throw 'Closed expected source domain is non-null.'};$fields.Add($value.ToString($culture))}
            [void]$glyphLines.Append(($fields -join '|')).Append("`n")
        }
        $matchLines=[Text.StringBuilder]::new()
        foreach($match in $matches){
            $fields=[Collections.Generic.List[string]]::new()
            $fields.Add($match.Utf16Start.ToString($culture));$fields.Add($match.Utf16Length.ToString($culture));$fields.Add(($match.GlyphIndices -join ','))
            foreach($quad in $match.MetricQuads){foreach($point in @($quad.BottomLeft,$quad.BottomRight,$quad.TopRight,$quad.TopLeft)){$fields.Add((Coordinate $point.X));$fields.Add((Coordinate $point.Y))}}
            [void]$matchLines.Append(($fields -join '|')).Append("`n")
        }
        $glyphDigest=HashText $glyphLines.ToString();$matchDigest=HashText $matchLines.ToString()
        if($glyphDigest -cne $row.expectedGlyphDigest -or $matchDigest -cne $row.expectedMatchDigest){throw "Canonical domain differs for $($row.profile): glyph=$glyphDigest expected=$($row.expectedGlyphDigest); match=$matchDigest expected=$($row.expectedMatchDigest)"}
        $rows += [ordered]@{profile=$row.profile;glyphDigest=$glyphDigest;matchDigest=$matchDigest;glyphs=$text.Glyphs.Count;matches=$matches.Count}
    }finally{if($null -ne $document){$document.Dispose()};$source.Dispose()}
}
$receipt=[ordered]@{qualification='Public canonical equality against primary literal expectations; no timing or private counter';proofSha256=(Get-FileHash -LiteralPath $proofPath).Hash;assemblySha256=(Get-FileHash -LiteralPath $assembly).Hash;scriptSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;profiles=$rows}
$target=Join-Path $PSScriptRoot 'extraction-measurement-digest-verification-v2.json'
if(Test-Path -LiteralPath $target){throw 'Refusing overwrite.'}
[IO.File]::WriteAllText($target,($receipt|ConvertTo-Json -Depth 8),[Text.UTF8Encoding]::new($false))
[PSCustomObject]@{profiles=$rows;receiptSha256=(Get-FileHash -LiteralPath $target).Hash}|ConvertTo-Json -Depth 8
