using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public PdfShapedParagraph ShapeParagraph(string text, IReadOnlyList<PdfParagraphFontSpan> spans,
        PdfParagraphShapingOptions? options = null, CancellationToken cancellationToken = default)
    {
        const string operation = "ShapeParagraph";
        ArgumentNullException.ThrowIfNull(text); ArgumentNullException.ThrowIfNull(spans);
        var direction = options?.BaseDirection ?? PdfParagraphBaseDirection.LeftToRight;
        var endpoints = options?.LineEnds;
        var ligatures = options?.StandardLigatures ?? true; var kerning = options?.Kerning ?? true;
        var maxSpans = options?.MaxFontSpans ?? 256; var maxLines = options?.MaxLines ?? 256;
        var maxRuns = options?.MaxRuns ?? 512; var maxTrials = options?.MaxFontTrials ?? 4096;
        var maxGlyphs = options?.MaxOutputGlyphs ?? 8192; var maxWork = options?.MaxWork ?? 10_000_000;
        var maxStorage = options?.MaxAccountedStorageBytes ?? 16_777_216;
        var deadline = options?.Deadline ?? TimeSpan.FromSeconds(30);
        if (!Enum.IsDefined(direction) || maxSpans is <= 0 or > 256 || maxLines is <= 0 or > 256
            || maxRuns is <= 0 or > 512 || maxTrials is <= 0 or > 4096 || maxGlyphs is <= 0 or > 8192
            || maxWork is <= 0 or > 10_000_000 || maxStorage is <= 0 or > 16_777_216
            || deadline <= TimeSpan.Zero || deadline > TimeSpan.FromSeconds(30))
            throw new ArgumentOutOfRangeException(nameof(options));

        EnterOperation(access: AuthorizationAccess.Facts); var started = Stopwatch.GetTimestamp();
        long work = 0, storage = 0, retained = 0;
        UnicodeTrueTypeValidationResult?[]? temporaryFonts = null;
        try
        {
            ThrowIfDisposed(); Check();
            // Bounded operation settings, callbacks and snapshot bookkeeping.
            Reserve(2048);
            if (text.Length > this.options.MaxTextCodeUnitsPerRun) throw Limit("MaxTextCodeUnitsPerRun");
            if (text.Length > this.options.MaxLifetimeTextCodeUnits - lifetimeTextUnits) throw Limit("MaxLifetimeTextCodeUnits");
            for (var i = 0; i < text.Length; i++)
            {
                Charge(1);
                if (char.IsHighSurrogate(text[i]))
                {
                    if (i + 1 == text.Length || !char.IsLowSurrogate(text[i + 1]))
                        throw new ArgumentException("Text contains ill-formed UTF16.", nameof(text));
                    Charge(1); i++;
                }
                else if (char.IsLowSurrogate(text[i]))
                    throw new ArgumentException("Text contains ill-formed UTF16.", nameof(text));
            }
            var count = spans.Count; Charge(1);
            if (count > maxSpans) throw Limit("MaxFontSpans");
            if (count < 0 || text.Length == 0 && count != 0 || text.Length != 0 && count == 0)
                throw new ArgumentException("Font spans must partition the input.", nameof(spans));
            Reserve(ArrayStorage(count, Unsafe.SizeOf<ParagraphSpanSnapshot>()));
            var snapshots = new ParagraphSpanSnapshot[count];
            var previous = 0; var declaredCount = count;
            for (var i = 0; i < count; i++)
            {
                Charge(1);
                var span = spans[i] ?? throw new ArgumentException("A font span is null.", nameof(spans));
                var start = span.Utf16Start; var length = span.Utf16Length;
                var font = span.Font; var profile = span.Profile; var candidates = span.FallbackFonts;
                if (font is null || candidates is null) throw new ArgumentException("A font or candidate list is null.", nameof(spans));
                if (!Enum.IsDefined(profile) || start != previous || length <= 0 || length > text.Length - previous)
                    throw new ArgumentException("Invalid font span partition or profile.", nameof(spans));
                previous += length;
                var fallbackCount = candidates.Count; Charge(1);
                if (fallbackCount is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(spans), "At most eight font candidates including the primary are allowed.");
                Reserve(ArrayStorage(fallbackCount, IntPtr.Size));
                var fallback = new PdfFont[fallbackCount];
                for (var j = 0; j < fallback.Length; j++)
                {
                    Charge(1);
                    fallback[j] = candidates[j] ?? throw new ArgumentException("A fallback font is null.", nameof(spans));
                }
                snapshots[i] = new(start, length, font, profile, fallback);
                declaredCount += fallback.Length;
            }
            if (previous != text.Length) throw new ArgumentException("Font spans must cover all input.", nameof(spans));

            // Validate every declared handle, including unused candidate entries.
            Reserve(ArrayStorage(declaredCount, IntPtr.Size));
            var declared = new PdfFont[declaredCount]; var declaredAt = 0;
            foreach (var span in snapshots)
            {
                ValidateHandle(span.Font); declared[declaredAt++] = span.Font;
                foreach (var font in span.Fallbacks) { ValidateHandle(font); declared[declaredAt++] = font; }
            }
            foreach (var span in snapshots)
            for (var i = 0; i < span.Fallbacks.Length; i++)
            {
                Charge(1);
                if (ReferenceEquals(span.Font, span.Fallbacks[i])) throw new ArgumentException("Font candidates must be distinct within a span.", nameof(spans));
                for (var j = 0; j < i; j++)
                { Charge(1); if (ReferenceEquals(span.Fallbacks[j], span.Fallbacks[i])) throw new ArgumentException("Font candidates must be distinct within a span.", nameof(spans)); }
            }
            long distinctProgramBytes = 0;
            for (var i = 0; i < declared.Length; i++)
            {
                Charge(1); var font = declared[i];
                if (font.Length > 33_554_432) throw Limit("MaxFontProgramBytes");
                var seen = false;
                for (var j = 0; j < i; j++) { Charge(1); if (ReferenceEquals(font, declared[j])) { seen = true; break; } }
                if (!seen)
                {
                    distinctProgramBytes += font.Length;
                    if (distinctProgramBytes > 67_108_864) throw Limit("MaxFontProgramBytes");
                }
            }

            var endCount = endpoints?.Count ?? 0; Charge(1);
            if (endCount > maxLines) throw Limit("MaxLines");
            if (endCount < 0) throw new ArgumentOutOfRangeException(nameof(options));
            if (endpoints is not null && (text.Length == 0 ? endCount != 0 : endCount == 0))
                throw new ArgumentException("Explicit line ends must cover the input.", nameof(options));
            Reserve(ArrayStorage(endCount, sizeof(int)));
            var ends = new int[endCount];
            for (var i = 0; i < endCount; i++) { Charge(1); ends[i] = endpoints![i]; }

            Reserve(ArrayStorage(declaredCount, Unsafe.SizeOf<ParagraphShapingFont>())
                + ArrayStorage(count, Unsafe.SizeOf<ParagraphShapingStyle>())
                + ArrayStorage(declaredCount, IntPtr.Size));
            var fonts = new ParagraphShapingFont[declaredCount]; var styles = new ParagraphShapingStyle[count];
            temporaryFonts = new UnicodeTrueTypeValidationResult?[declaredCount];
            for (var i = 0; i < declaredCount; i++)
            {
                Charge(1); var font = declared[i]; var metadata = font.Unicode;
                if (metadata is null)
                {
                    for (var j = 0; j < i; j++)
                    {
                        Charge(1);
                        if (ReferenceEquals(declared[j], font)) { metadata = temporaryFonts[j]; break; }
                    }
                    if (metadata is null)
                    {
                        metadata = UnicodeTrueTypeValidation.Validate(font.ProgramBytes, font.Length, font.Options,
                            operation, Charge, Reserve, Release, Check);
                        temporaryFonts[i] = metadata;
                    }
                }
                var facts = metadata.Facts;
                if (facts.CapHeight is null || facts.EstimatedStemV is null)
                    throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-013");
                fonts[i] = new(i, font.ProgramBytes, facts.UnitsPerEm, facts.Ascent, facts.Descent);
            }
            declaredAt = 0;
            for (var i = 0; i < count; i++)
            {
                Charge(1); var span = snapshots[i]; int primary = declaredAt++;
                Reserve(ArrayStorage(span.Fallbacks.Length, sizeof(int)));
                var fallbackIndices = new int[span.Fallbacks.Length];
                for (var j = 0; j < fallbackIndices.Length; j++) { Charge(1); fallbackIndices[j] = declaredAt++; }
                styles[i] = new(span.Start, span.Length, primary, (ParagraphShapingProfile)span.Profile, fallbackIndices);
            }
            var settings = new ParagraphShapingSettings
            {
                Direction = (ParagraphBidiDirection)direction, StandardLigatures = ligatures, Kerning = kerning,
                MaxInputCodeUnits = this.options.MaxTextCodeUnitsPerRun, MaxSpans = maxSpans,
                MaxLines = maxLines, MaxRuns = maxRuns, MaxFontTrials = maxTrials,
                MaxOutputGlyphs = maxGlyphs, MaxWork = maxWork, MaxStorage = maxStorage
            };
            using var shaped = ParagraphShaping.Compose(text, fonts, styles, ends, settings,
                Charge, Reserve, Release, Check);
            // The fixed allowance covers one result, one lifetime, six guarded
            // views and its builder-only release delegate. Array element sizes
            // come from their actual managed record layouts, with full overlap.
            var resultStorage = 1024L + ArrayStorage(text.Length + 1, sizeof(char))
                + ArrayStorage(shaped.Lines.Length, Unsafe.SizeOf<PdfShapedParagraphLine>())
                + ArrayStorage(shaped.Runs.Length, Unsafe.SizeOf<PdfParagraphRun>())
                + ArrayStorage(shaped.Glyphs.Length, Unsafe.SizeOf<PdfParagraphGlyph>())
                + ArrayStorage(shaped.ScalarUtf16Starts.Length, sizeof(int))
                + ArrayStorage(shaped.ResolvedLevels.Length, sizeof(byte))
                + ArrayStorage(shaped.VisualRunIndices.Length, sizeof(int));
            Reserve(resultStorage);
            var lines = new PdfShapedParagraphLine[shaped.Lines.Length];
            var runs = new PdfParagraphRun[shaped.Runs.Length];
            var glyphs = new PdfParagraphGlyph[shaped.Glyphs.Length];
            var starts = new int[shaped.ScalarUtf16Starts.Length];
            var levels = new byte[shaped.ResolvedLevels.Length];
            var visual = new int[shaped.VisualRunIndices.Length];
            for (var i = 0; i < lines.Length; i++)
            {
                Charge(1); var line = shaped.Lines[i];
                lines[i] = new(line.Utf16Start, line.Utf16Length, line.BaseLevel,
                    line.FirstVisualRun, line.RunCount, line.Advance, line.Ascent, line.Descent);
            }
            for (var i = 0; i < runs.Length; i++)
            {
                Charge(1); var run = shaped.Runs[i];
                runs[i] = new(run.Utf16Start, run.Utf16Length, run.LineIndex, run.Level,
                    (PdfParagraphTextProfile)run.Profile, declared[run.FontIndex],
                    run.FontCandidateIndex, run.SelectionReason, run.FirstGlyph, run.GlyphCount, run.X, run.Advance);
            }
            for (var i = 0; i < glyphs.Length; i++)
            {
                Charge(1); var glyph = shaped.Glyphs[i];
                glyphs[i] = new(declared[glyph.FontIndex], glyph.GlyphId, glyph.Utf16Start,
                    glyph.Utf16Length, glyph.Level, glyph.X, glyph.Y, glyph.XAdvance, glyph.YAdvance);
            }
            for (var i = 0; i < starts.Length; i++) { Charge(1); starts[i] = shaped.ScalarUtf16Starts[i]; }
            for (var i = 0; i < levels.Length; i++) { Charge(1); levels[i] = shaped.ResolvedLevels[i]; }
            for (var i = 0; i < visual.Length; i++) { Charge(1); visual[i] = shaped.VisualRunIndices[i]; }
            var logical = string.Create(text.Length, (text, charge: (Action<long>)Charge), static (output, state) =>
            {
                for (var at = 0; at < output.Length; at += 1024)
                {
                    var length = Math.Min(1024, output.Length - at); state.charge(length);
                    state.text.AsSpan(at, length).CopyTo(output.Slice(at, length));
                }
            });
            Check();
            var result = new PdfShapedParagraph(this, logical, lines, runs, glyphs, starts, levels,
                visual, ReleaseParagraphResultStorage, resultStorage);
            lifetimeTextUnits += text.Length; retained = resultStorage;
            return result;
        }
        finally
        {
            try
            {
                if (temporaryFonts is not null)
                    foreach (var font in temporaryFonts) font?.Dispose();
            }
            finally { liveStorage -= storage - retained; ExitOperation(); }
        }

        void ValidateHandle(PdfFont font)
        {
            Charge(1);
            if (!ReferenceEquals(font.Owner, this)) throw new ArgumentException("Font belongs to a different builder.", nameof(spans));
            _ = font.Program;
        }
        void Check() => CheckBoundary(cancellationToken, started,
            deadline < this.options.Deadline ? deadline : this.options.Deadline, operation);
        void Charge(long amount)
        {
            while (amount > 0)
            {
                Check(); var step = Math.Min(1024, amount);
                if (step > maxWork - work) throw Limit("MaxWork");
                ChargeContentWork(step, ref work, operation); amount -= step;
            }
        }
        void Reserve(long amount)
        {
            Check();
            if (amount < 0 || amount > maxStorage - storage || amount > this.options.MaxAccountedStorageBytes - liveStorage)
                throw Limit("MaxAccountedStorageBytes");
            storage += amount; liveStorage += amount;
        }
        void Release(long amount) { storage -= amount; liveStorage -= amount; }
        PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-013");
    }

    public PdfShapedParagraphMeasurement MeasureShapedParagraph(PdfShapedParagraph paragraph,
        decimal fontSize, decimal lineHeight, CancellationToken cancellationToken = default)
    {
        const string operation = "MeasureShapedParagraph";
        ArgumentNullException.ThrowIfNull(paragraph);
        ShapedScalar(fontSize, nameof(fontSize), true); ShapedScalar(lineHeight, nameof(lineHeight), true);
        EnterOperation(access: AuthorizationAccess.Facts); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); Check(); paragraph.EnsureAlive();
            if (!ReferenceEquals(paragraph.Owner, this)) throw new ArgumentException("Result belongs to a different builder.", nameof(paragraph));
            var lines = paragraph.LineSpan;
            var ascent = lines[0].Ascent * fontSize / 1000m;
            var descent = lines[0].Descent * fontSize / 1000m;
            var width = lines[0].Advance * fontSize / 1000m;
            for (var i = 0; i < lines.Length; i++)
            {
                Check(); ChargeContentWork(16, ref work, operation); var line = lines[i];
                if (lineHeight < (line.Ascent - line.Descent) * fontSize / 1000m)
                    throw new ArgumentOutOfRangeException(nameof(lineHeight), "Line height must accommodate every line's metrics.");
                width = Math.Max(width, line.Advance * fontSize / 1000m);
                descent = Math.Min(descent, line.Descent * fontSize / 1000m - i * lineHeight);
            }
            Check(); return new(width, ascent - descent, ascent, descent, lines.Length);
        }
        finally { ExitOperation(); }
        void Check() => CheckBoundary(cancellationToken, started, options.Deadline, operation);
    }

    private void ReleaseParagraphResultStorage(long amount) { if (!disposed) liveStorage -= amount; }
    private readonly record struct ParagraphSpanSnapshot(int Start, int Length, PdfFont Font,
        PdfParagraphTextProfile Profile, PdfFont[] Fallbacks);
}
