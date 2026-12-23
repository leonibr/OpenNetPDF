$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
[void][Reflection.Assembly]::LoadFrom((Join-Path $repo 'src/PdfLibrary.Core/bin/Release/net10.0/PdfLibrary.Core.dll'))
$fontBytes = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'ABeeZee-Regular.ttf'))
if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($fontBytes)) -ne '2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9') { throw 'Approved font changed.' }
$profiles = @('register-only', 'short-none', 'short-flate', 'latin95-none', 'latin95-flate', 'long4096-none', 'long4096-flate')
$observations = @()
foreach ($profile in $profiles) {
    $registrationOnly = $profile -eq 'register-only'
    $text = if ($registrationOnly) { $null } elseif ($profile.StartsWith('short-')) { 'H A!' } elseif ($profile.StartsWith('latin95-')) { -join (32..126 | ForEach-Object { [char]$_ }) } else { [string]::new([char]'H', 4096) }
    $compression = if ($registrationOnly) { $null } elseif ($profile.EndsWith('-flate')) { 'Flate' } else { 'None' }
    $build = [PdfLibrary.PdfBuildOptions]::new()
    $fontOptions = [PdfLibrary.PdfFontOptions]::new()
    $source = [IO.MemoryStream]::new($fontBytes, $false)
    $buffer = $output = $save = $builder = $null
    if (!$registrationOnly) {
        $buffer = [byte[]]::new(262144)
        $output = [IO.MemoryStream]::new($buffer, 0, $buffer.Length, $true, $false)
        $output.SetLength(0)
        $save = [PdfLibrary.PdfSaveOptions]::new()
        $save.ContentCompression = [Enum]::Parse([PdfLibrary.PdfContentCompression], $compression)
        $save.MaxOutputBytes = 262144
    }
    $sourceStart = $source.Position
    $outputStart = if ($output) { $output.Position } else { $null }
    $outputLengthStart = if ($output) { $output.Length } else { $null }
    $report = $payload = $null
    try {
        $builder = [PdfLibrary.PdfDocumentBuilder]::Create($build)
        $font = $builder.EmbedTrueTypeFont($source, $fontOptions, [Threading.CancellationToken]::None)
        if (!$registrationOnly) {
            $page = $builder.AddPage([PdfLibrary.PdfPageSize]::new(612, 792))
            $page.DrawText($font, $text, 40, 700, 8, [Threading.CancellationToken]::None)
            $report = $builder.Save($output, $save, [Threading.CancellationToken]::None)
            if ($output.Capacity -ne 262144 -or $output.Length -ne $report.BytesWritten -or $report.CleanupFailed) { throw 'Fixed caller output/report mismatch.' }
            $payload = [byte[]]::new([int]$output.Length)
            [Array]::Copy($buffer, $payload, $payload.Length)
            $target = Join-Path $PSScriptRoot ('text-measurement-' + $profile + '.pdf')
            if (Test-Path -LiteralPath $target) { throw 'Refusing to overwrite fixed recipe output.' }
            [IO.File]::WriteAllBytes($target, $payload)
        }
        $observations += [ordered]@{
            profile = $profile; admittedUnderUnchangedDefaults = $true; freshBuilderAndWrappers = $true;
            sourceStartPosition = $sourceStart; sourceAfterPosition = $source.Position; leaveSourceOpen = $source.CanRead;
            callerFontCapacity = $fontBytes.Length; callerOutputCapacity = if ($registrationOnly) { $null } else { 262144 };
            outputStartPosition = $outputStart; outputStartLength = $outputLengthStart;
            outputCapacityAfter = if ($output) { $output.Capacity } else { $null };
            outputBytes = if ($report) { $report.BytesWritten } else { $null };
            outputSha256 = if ($payload) { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($payload)) } else { $null };
            pageCount = if ($report) { $report.PageCount } else { $null };
            textCodeUnits = if ($registrationOnly) { $null } else { $text.Length };
            cleanupFailed = if ($report) { $report.CleanupFailed } else { $null }
        }
    }
    finally { if ($builder) { $builder.Dispose() }; $source.Dispose(); if ($output) { $output.Dispose() } }
}
$receipt = [ordered]@{ scope = 'Public fixed recipe preparation only; no performance measurement/capture'; runtime = [Environment]::Version.ToString(); powershell = $PSVersionTable.PSVersion.ToString(); observations = $observations }
$targetProof = Join-Path $PSScriptRoot 'text-measurement-public-observations.json'
if (Test-Path -LiteralPath $targetProof) { throw 'Refusing to overwrite preparation evidence.' }
[IO.File]::WriteAllText($targetProof, ($receipt | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
foreach ($observation in $observations) {
    [pscustomobject]@{ profile = $observation['profile']; outputBytes = $observation['outputBytes']; outputSha256 = $observation['outputSha256'] } | ConvertTo-Json -Depth 4
}
