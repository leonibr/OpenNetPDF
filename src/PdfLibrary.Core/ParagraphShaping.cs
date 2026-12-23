using System.Runtime.CompilerServices;

namespace PdfLibrary;

internal sealed partial class ParagraphShaping
{
    private readonly ParagraphShapingSettings settings;
    private readonly Action<long> ownerWork, ownerReserve, ownerRelease;
    private readonly Action checkpoint;
    private long work, storage;
    private int trials, glyphCount, runCount;
    private ParagraphShaping(ParagraphShapingSettings settings, Action<long> work,
        Action<long> reserve, Action<long> release, Action checkpoint)
    { this.settings = settings; ownerWork = work; ownerReserve = reserve; ownerRelease = release; this.checkpoint = checkpoint; }

    // Inputs are caller snapshots; font program storage remains with the builder.
    // Ordered candidates remain borrowed, independently admitted programs.
    internal static ParagraphShapingResult Compose(string text,
        ReadOnlySpan<ParagraphShapingFont> fonts, ReadOnlySpan<ParagraphShapingStyle> styles,
        ReadOnlySpan<int> lineEnds, ParagraphShapingSettings settings,
        Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(text); ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(work); ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(release); ArgumentNullException.ThrowIfNull(checkpoint);
        if (settings.MaxInputCodeUnits <= 0 || settings.MaxSpans is <= 0 or > 256 ||
            settings.MaxLines is <= 0 or > 256 || settings.MaxRuns is <= 0 or > 512 ||
            settings.MaxFontTrials is <= 0 or > 4096 || settings.MaxOutputGlyphs is <= 0 or > 8192 ||
            settings.MaxWork is <= 0 or > 10_000_000 || settings.MaxStorage is <= 0 or > 16_777_216)
            throw new ArgumentOutOfRangeException(nameof(settings));
        checkpoint();
        if (settings.MaxStorage < 256) throw Limit("MaxAccountedStorageBytes");
        reserve(256);
        ParagraphShaping? engine = null; Exception? failure = null;
        try
        {
            engine = new(settings, work, reserve, release, checkpoint) { storage = 256 };
            return engine.Run(text, fonts, styles, lineEnds);
        }
        catch (PdfException error)
        {
            var translated = error.LimitName == "ShapingCoordinateLimit" ? Limit("ParagraphCoordinateLimit") : error.InRecoveryOperation("ShapeParagraph");
            failure = translated; throw translated;
        }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            try { if (engine is null) release(256); else engine.Release(engine.storage); }
            catch when (failure is not null) { failure.Data["PdfLibrary.CleanupFailed"] = true; }
        }
    }

    private ParagraphShapingResult Run(string text, ReadOnlySpan<ParagraphShapingFont> fonts,
        ReadOnlySpan<ParagraphShapingStyle> styles, ReadOnlySpan<int> endpoints)
    {
        if (text.Length > settings.MaxInputCodeUnits) throw Limit("MaxTextCodeUnitsPerRun");
        if (styles.Length > settings.MaxSpans) throw Limit("MaxFontSpans");
        if (text.Length == 0 && !styles.IsEmpty || text.Length != 0 && styles.IsEmpty)
            throw new ArgumentException("Styles must partition the input.", nameof(styles));
        int previous = 0;
        for (int i = 0; i < styles.Length; i++)
        {
            Charge(1); var s = styles[i];
            if (s.Utf16Start != previous || s.Utf16Length <= 0 || s.Utf16Length > text.Length - previous ||
                (uint)s.FontDescriptorIndex >= fonts.Length || s.Profile is < ParagraphShapingProfile.Latin or > ParagraphShapingProfile.Korean)
                throw new ArgumentException("Invalid style partition.", nameof(styles));
            previous += s.Utf16Length;
            if (s.FallbackIndices is { } fallbacks)
            {
                if (fallbacks.Length > 7) throw new ArgumentException("Too many font candidates.", nameof(styles));
                foreach (int index in fallbacks)
                { Charge(1); if ((uint)index >= fonts.Length) throw new ArgumentException("Invalid font candidate.", nameof(styles)); }
            }
        }
        if (previous != text.Length) throw new ArgumentException("Styles must cover the complete input.", nameof(styles));
        long programBytes = 0;
        for (int i = 0; i < fonts.Length; i++)
        {
            Charge(1); var f = fonts[i]; ArgumentNullException.ThrowIfNull(f.Program);
            if (f.UnitsPerEm is < 16 or > 16384) throw new ArgumentException("Invalid owned font metrics.", nameof(fonts));
            if (f.Program.Length > 33_554_432) throw Limit("MaxFontProgramBytes");
            bool seen = false;
            for (int j = 0; j < i; j++) { Charge(1); if (ReferenceEquals(fonts[j].Program, f.Program)) seen = true; }
            if (!seen) { programBytes += f.Program.Length; if (programBytes > 67_108_864) throw Limit("MaxFontProgramBytes"); }
        }
        var bidi = ParagraphBidi.Resolve(text, settings.Direction, endpoints,
            Charge, Reserve, Release, checkpoint, settings.MaxInputCodeUnits, settings.MaxLines,
            settings.MaxWork, settings.MaxStorage);
        Exception? failure = null;
        try { return RunResolved(text, fonts, styles, endpoints, bidi); }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            try { bidi.Dispose(); }
            catch when (failure is not null) { failure.Data["PdfLibrary.CleanupFailed"] = true; }
        }
    }

    private ParagraphShapingResult RunResolved(string text, ReadOnlySpan<ParagraphShapingFont> fonts,
        ReadOnlySpan<ParagraphShapingStyle> styles, ReadOnlySpan<int> endpoints, ParagraphBidiResult bidi)
    {
        int n = bidi.Scalars.Length;
        var boundaries = Allocate<bool>(n + 1);
        ParagraphGrapheme.GetBoundaries(bidi.Scalars, boundaries, Charge, checkpoint);
        var scalarStyles = Allocate<int>(n); var scripts = Allocate<uint>(n);
        var effectiveLevels = Allocate<byte>(n);
        var paragraphLevels = Allocate<byte>(n);
        int style = 0;
        for (int i = 0; i < n; i++)
        {
            Charge(1);
            while (style + 1 < styles.Length && bidi.ScalarUtf16Starts[i] >= styles[style + 1].Utf16Start) { Charge(1); style++; }
            if (bidi.ScalarUtf16Starts[i] == styles[style].Utf16Start) ValidateBoundary(i, bidi, boundaries);
            scalarStyles[i] = style;
            effectiveLevels[i] = bidi.LineLevels[i];
            paragraphLevels[i] = bidi.ResolvedLevels[i];
        }
        for (int s = 0; s < styles.Length; s++)
        {
            bool found = false;
            for (int i = 0; i < n; i++) { Charge(1); if (bidi.ScalarUtf16Starts[i] == styles[s].Utf16Start) { found = true; break; } }
            if (!found) throw new ArgumentException("A style boundary splits a scalar.", nameof(styles));
        }
        for (int i = 0; i < n; i++)
        {
            Charge(1);
            if (effectiveLevels[i] != 255) continue;
            // X9 controls have no placement level, but remain in logical input so
            // joiners affect shaping and other controls separate joining context.
            int j = i - 1;
            while (j >= 0 && bidi.LineLevels[j] == 255) { Charge(1); j--; }
            if (j >= 0 && scalarStyles[j] == scalarStyles[i]) effectiveLevels[i] = effectiveLevels[j];
            else
            {
                j = i + 1;
                while (j < n && bidi.LineLevels[j] == 255) { Charge(1); j++; }
                effectiveLevels[i] = j < n && scalarStyles[j] == scalarStyles[i] ? bidi.LineLevels[j] : bidi.ParagraphBaseLevels[i];
            }
            paragraphLevels[i] = effectiveLevels[i];
        }
        Itemize(bidi, styles, scalarStyles, effectiveLevels, scripts);
        foreach (var line in bidi.Lines) ValidateBoundary(line.ScalarEnd, bidi, boundaries, !endpoints.IsEmpty);
        // Shape unbroken logical units first: a requested soft endpoint must not
        // cut a ligature/source union that final per-line shaping would hide.
        for (int i = 0; i < n;)
        {
            Charge(1);
            if (ParagraphBidi.HardSeparator(bidi.Scalars[i])) { i++; continue; }
            int end = i + 1;
            while (end < n && !ParagraphBidi.HardSeparator(bidi.Scalars[end]) &&
                scalarStyles[end] == scalarStyles[i] && scripts[end] == scripts[i] &&
                paragraphLevels[end] == paragraphLevels[i]) { Charge(1); end++; }
            using var shaped = ShapeUnit(text, i, end, bidi, styles[scalarStyles[i]], fonts,
                scripts[i], paragraphLevels[i], out _, out _, out _);
            foreach (var glyph in shaped.Glyphs)
            {
                int start = bidi.ScalarUtf16Starts[i] + glyph.Utf16Start;
                foreach (var line in bidi.Lines)
                {
                    Charge(1);
                    if (start < line.Utf16End && start + glyph.Utf16Length > line.Utf16End)
                        throw new PdfParagraphLineBreakException(line.Utf16End, PdfParagraphLineBreakFailure.ClusterBoundary);
                }
            }
            i = end;
        }
        var glyphs = Allocate<ParagraphShapingGlyph>(settings.MaxOutputGlyphs);
        var runs = Allocate<ParagraphShapingRun>(settings.MaxRuns);
        var visual = Allocate<int>(settings.MaxRuns);
        var levels = Allocate<byte>(settings.MaxRuns);
        var lines = Allocate<ParagraphShapingLine>(bidi.Lines.Length);
        int lineIndex = 0, unitCount = 0;
        foreach (var line in bidi.Lines)
        {
            int firstRun = runCount; decimal ascent = 0, descent = 0; bool hasMetrics = false;
            for (int i = line.ScalarStart; i < line.ScalarEnd;)
            {
                Charge(1);
                if (ParagraphBidi.HardSeparator(bidi.Scalars[i])) { i++; continue; }
                int end = i + 1;
                while (end < line.ScalarEnd && !ParagraphBidi.HardSeparator(bidi.Scalars[end]) &&
                    scalarStyles[end] == scalarStyles[i] && scripts[end] == scripts[i] &&
                    effectiveLevels[end] == effectiveLevels[i]) { Charge(1); end++; }
                var s = styles[scalarStyles[i]];
                if (++unitCount > settings.MaxRuns) throw Limit("MaxRuns");
                using var shaped = ShapeUnit(text, i, end, bidi, s, fonts, scripts[i], effectiveLevels[i],
                    out int chosen, out int candidate, out var reason);
                var f = fonts[chosen];
                if (!shaped.Glyphs.IsEmpty)
                {
                    if (runCount == settings.MaxRuns) throw Limit("MaxRuns");
                    if (shaped.Glyphs.Length > settings.MaxOutputGlyphs - glyphCount) throw Limit("MaxOutputGlyphs");
                    int firstGlyph = glyphCount; decimal penX = 0, penY = 0;
                    foreach (var g in shaped.Glyphs)
                    {
                        Charge(1);
                        decimal x = Bound(penX + g.XOffset), y = Bound(penY + g.YOffset);
                        glyphs[glyphCount++] = new(f.FontIndex, g.GlyphId,
                            bidi.ScalarUtf16Starts[i] + g.Utf16Start, g.Utf16Length, effectiveLevels[i],
                            Normalize(x, f.UnitsPerEm), Normalize(y, f.UnitsPerEm),
                            Normalize(g.XAdvance, f.UnitsPerEm), Normalize(g.YAdvance, f.UnitsPerEm));
                        penX = Bound(penX + g.XAdvance); penY = Bound(penY + g.YAdvance);
                    }
                    int start = bidi.ScalarUtf16Starts[i], finish = EndUtf16(end, text.Length, bidi);
                    runs[runCount] = new(start, finish - start, lineIndex, effectiveLevels[i], s.Profile,
                        f.FontIndex, firstGlyph, glyphCount - firstGlyph, 0, Normalize(shaped.Advance, f.UnitsPerEm), candidate, reason);
                    levels[runCount++] = effectiveLevels[i];
                    decimal a = Normalize(f.Ascent, f.UnitsPerEm), d = Normalize(f.Descent, f.UnitsPerEm);
                    ascent = hasMetrics ? Math.Max(ascent, a) : a;
                    descent = hasMetrics ? Math.Min(descent, d) : d; hasMetrics = true;
                }
                i = end;
            }
            int count = runCount - firstRun;
            ParagraphBidi.ReorderShapedUnits(levels.AsSpan(firstRun, count), visual.AsSpan(firstRun, count), Charge);
            decimal lineX = 0;
            for (int k = firstRun; k < runCount; k++)
            {
                Charge(1); int index = visual[k] + firstRun; visual[k] = index;
                var r = runs[index]; runs[index] = r with { X = lineX };
                for (int g = r.FirstGlyph; g < r.FirstGlyph + r.GlyphCount; g++)
                { Charge(1); glyphs[g] = glyphs[g] with { X = Bound(glyphs[g].X + lineX) }; }
                lineX = Bound(lineX + r.Advance);
            }
            lines[lineIndex++] = new(line.Utf16Start, line.Utf16End - line.Utf16Start,
                line.BaseLevel, firstRun, count, lineX, ascent, descent);
        }
        var starts = Allocate<int>(n); var resolved = Allocate<byte>(n);
        for (int i = 0; i < n; i++) { Charge(1); starts[i] = bidi.ScalarUtf16Starts[i]; resolved[i] = bidi.ResolvedLevels[i]; }
        Reserve(128);
        long retained = Bytes<ParagraphShapingGlyph>(glyphs.Length) + Bytes<ParagraphShapingRun>(runs.Length) +
            Bytes<int>(visual.Length) + Bytes<ParagraphShapingLine>(lines.Length) + Bytes<int>(n) + Bytes<byte>(n) + 128;
        bidi.Dispose();
        Release(storage - retained);
        checkpoint();
        var result = new ParagraphShapingResult(glyphs, glyphCount, runs, runCount, lines, starts, resolved, visual, retained, ownerRelease);
        storage -= retained;
        return result;
    }

    private ShapingEngineResult ShapeUnit(string text, int start, int end, ParagraphBidiResult bidi,
        ParagraphShapingStyle style, ReadOnlySpan<ParagraphShapingFont> fonts, uint script, byte level,
        out int chosen, out int candidate, out PdfParagraphFontSelectionReason reason)
    {
        chosen = style.FontDescriptorIndex; candidate = 0; reason = PdfParagraphFontSelectionReason.Primary;
        int offset = bidi.ScalarUtf16Starts[start], length = EndUtf16(end, text.Length, bidi) - offset;
        long bytes = checked((24L + length * 2L + 7) / 8 * 8 + 384); // working string, settings and bound callbacks
        Reserve(bytes); Charge(length);
        try
        {
            var input = text.Substring(offset, length);
            int boundaryCount=0;foreach(int boundary in settings.LigatureBoundaries.Span){Charge(1);if(boundary>offset&&boundary<offset+length)boundaryCount++;}
            long boundaryStorage=boundaryCount==0?0:Bytes<int>(boundaryCount);if(boundaryStorage!=0)Reserve(boundaryStorage);
            try
            {
            var boundaries=boundaryCount==0?Array.Empty<int>():new int[boundaryCount];int nextBoundary=0;
            foreach(int boundary in settings.LigatureBoundaries.Span){Charge(1);if(boundary>offset&&boundary<offset+length)boundaries[nextBoundary++]=boundary-offset;}
            ShapingEngine.ValidateParagraphInput(input, style.Profile, (level & 1) != 0, Charge, checkpoint);
            for (candidate = 0; candidate <= (style.FallbackIndices?.Length ?? 0); candidate++)
            {
                Charge(1); settings.ObserveFontTrial?.Invoke(); if (++trials > settings.MaxFontTrials) throw Limit("MaxFontTrials");
                chosen = candidate == 0 ? style.FontDescriptorIndex : style.FallbackIndices![candidate - 1];
                var font = fonts[chosen];
                try
                {
                    var result = ShapingEngine.Shape(font.Program, input, new ShapingEngineSettings
                    {
                        Paragraph = true, ParagraphProfile = style.Profile, ScriptTag = script,
                        RightToLeft = (level & 1) != 0, Arabic = style.Profile == ParagraphShapingProfile.Arabic,
                        ExplicitLanguage = true, StandardLigatures = settings.StandardLigatures, Kerning = style.Kerning??settings.Kerning,
                        LigatureBoundaries=boundaries,
                        MaxInputCodeUnits = settings.MaxInputCodeUnits, MaxOutputGlyphs = settings.MaxOutputGlyphs,
                        MaxWork = settings.MaxWork, MaxAccountedStorageBytes = settings.MaxStorage
                    }, Charge, Reserve, Release, checkpoint);
                    if (result.UnitsPerEm != font.UnitsPerEm)
                    { result.Dispose(); throw new ArgumentException("Owned font metrics disagree with its program.", nameof(fonts)); }
                    return result;
                }
                catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.ShapingFailure != ShapingTrialFailure.None)
                {
                    // Shape releases all failed-trial buffers before this handler.
                    // Work/trials remain charged. Only these explicit engine
                    // signals permit another candidate; every other failure aborts.
                    if (candidate == 0) reason = error.ShapingFailure == ShapingTrialFailure.MissingGlyph
                        ? PdfParagraphFontSelectionReason.PrimaryMissingGlyph : PdfParagraphFontSelectionReason.PrimaryUnsupportedShaping;
                    if (candidate == (style.FallbackIndices?.Length ?? 0)) throw;
                }
            }
            throw Unsupported();
            }
            finally{if(boundaryStorage!=0)Release(boundaryStorage);}
        }
        finally { Release(bytes); }
    }
    private static int EndUtf16(int scalarEnd, int textLength, ParagraphBidiResult bidi)
        => scalarEnd == bidi.Scalars.Length ? textLength : bidi.ScalarUtf16Starts[scalarEnd];
    private decimal Normalize(decimal value, int em) { Charge(1); return Bound(checked(Bound(value) * 1000m / em)); }
    private static decimal Bound(decimal value)
    { if (value is < -16_777_216m or > 16_777_216m) throw Limit("ParagraphCoordinateLimit"); return value; }
    private static PdfException Limit(string name) => new("ResourceLimitExceeded", "ShapeParagraph", name, "PDF-013");
    private static PdfException Unsupported() => new("UnsupportedFeature", "ShapeParagraph", featureId: "PDF-013");
    private void Charge(long amount)
    {
        while (amount > 0)
        {
            long step = Math.Min(amount, 1024); ownerWork(step); checkpoint();
            if (step > settings.MaxWork - work) throw Limit("MaxWork"); work += step; amount -= step;
        }
    }
    private void Reserve(long bytes)
    {
        checkpoint(); if (bytes > settings.MaxStorage - storage) throw Limit("MaxAccountedStorageBytes");
        ownerReserve(bytes); storage += bytes;
    }
    private void Release(long bytes) { if (bytes == 0) return; ownerRelease(bytes); storage -= bytes; }
    private static long Bytes<T>(int n) where T : struct => checked((24L + (long)n * Unsafe.SizeOf<T>() + 7) / 8 * 8);
    private T[] Allocate<T>(int n) where T : struct { Charge(n); Reserve(Bytes<T>(n)); return new T[n]; }
}
