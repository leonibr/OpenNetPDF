using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

public sealed partial class PdfPageBuilder
{
    public void DrawShapedParagraph(PdfShapedParagraph paragraph, decimal x, decimal y,
        decimal fontSize, decimal lineHeight, CancellationToken cancellationToken = default)
        => owner.AppendShapedParagraph(identity, paragraph, x, y, fontSize, lineHeight, cancellationToken);

    public void DrawShapedParagraphLines(PdfShapedParagraph paragraph, int firstLine, int lineCount,
        decimal x, decimal y, decimal fontSize, decimal lineHeight, CancellationToken cancellationToken = default)
        => owner.AppendShapedParagraphLines(identity, paragraph, firstLine, lineCount, x, y, fontSize, lineHeight, cancellationToken);
}

public sealed partial class PdfDocumentBuilder
{
    private sealed record ParagraphStampPlacement(int PageIndex, PdfStampLayer Layer,
        decimal X, decimal Y, decimal Cosine, decimal Sine, decimal Red, decimal Green, decimal Blue);
    private struct ParagraphFontStage
    {
        internal PdfFont Font;
        internal FontUse? Use;
        internal PageFont? Member;
        internal bool NewGlobal, NewMember;
    }

    internal void AppendShapedParagraph(object identity, PdfShapedParagraph paragraph,
        decimal x, decimal y, decimal size, decimal lineHeight, CancellationToken token)
        => AppendParagraph(identity, paragraph, x, y, size, lineHeight, null, token);

    internal void AppendShapedParagraphLines(object identity, PdfShapedParagraph paragraph,
        int firstLine, int lineCount, decimal x, decimal y, decimal size, decimal lineHeight, CancellationToken token)
        => AppendParagraph(identity, paragraph, x, y, size, lineHeight, null, token, firstLine, lineCount);

    private void AppendParagraph(object? identity, PdfShapedParagraph paragraph,
        decimal x, decimal y, decimal size, decimal lineHeight, ParagraphStampPlacement? stampPlacement, CancellationToken token, int firstLine = 0, int? selectedLineCount = null)
    {
        var operation = stampPlacement is not null ? "AddShapedParagraphStamp" : selectedLineCount.HasValue ? "DrawShapedParagraphLines" : "DrawShapedParagraph";
        ArgumentNullException.ThrowIfNull(paragraph);
        ShapedScalar(x, nameof(x)); ShapedScalar(y, nameof(y));
        ShapedScalar(size, nameof(size), true); ShapedScalar(lineHeight, nameof(lineHeight), true);
        EnterOperation(operation, AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0, reserved = 0, scratch = 0;
        try
        {
            ThrowIfDisposed(); Check(); paragraph.EnsureAlive();
            if (!ReferenceEquals(paragraph.Owner, this))
                throw new ArgumentException("Result belongs to a different builder.", nameof(paragraph));
            var surface = stampPlacement is null ? ResolveDrawingSurface(identity!) : PageAt(stampPlacement.PageIndex);
            var content = surface.Content;
            if (stampPlacement is null && content?.HasPath == true) throw new InvalidOperationException("Text requires a terminated path.");
            var allLines = paragraph.LineSpan;
            var lineCount = selectedLineCount ?? allLines.Length;
            if (!selectedLineCount.HasValue && allLines.IsEmpty && paragraph.LogicalText.Length == 0) return;
            if (firstLine < 0 || lineCount <= 0 || firstLine > allLines.Length - lineCount)
                throw new ArgumentOutOfRangeException(selectedLineCount.HasValue ? nameof(firstLine) : nameof(paragraph));
            var lines = allLines.Slice(firstLine, lineCount);
            for (var i = 0; i < lines.Length; i++)
            {
                Charge(8);
                if (lineHeight < (lines[i].Ascent - lines[i].Descent) * size / 1000m)
                    throw new ArgumentOutOfRangeException(nameof(lineHeight), "Line height must accommodate every line's metrics.");
                Point(y - i * lineHeight);
            }
            var text = paragraph.LogicalText;
            var textStart = lines[0].Utf16Start;
            var textLength = checked(lines[^1].Utf16Start + lines[^1].Utf16Length - textStart);
            if (textLength == 0) return;
            var placement = stampPlacement is null ? ShapedPlacementMatrix(surface, Charge, operation) : AuthoredMatrix.Identity;
            var stampPage = stampPlacement is null ? null : (Page)surface;
            if (stampPage is not null)
            {
                ValidateLayerBoundary(stampPage, operation);
                RequireCapacity(options.MaxStampsPerPage, stampPage.StampCount + 1L, "MaxStampsPerPage", operation);
                if (stampPage.StampTransparency is null)
                    RequireCapacity(options.MaxTransparencyStates, (long)transparencyStateCount + copiedTransparencyStates + 1,
                        "MaxTransparencyStates", operation);
            }
            RequireCapacity(options.MaxLifetimeTextCodeUnits - lifetimeTextUnits,
                textLength, "MaxLifetimeTextCodeUnits", operation);

            var allGlyphs = paragraph.GlyphSpan;
            var runs = paragraph.RunSpan;
            var firstGlyph = allGlyphs.Length; var lastGlyph = 0;
            foreach (var run in runs)
            {
                Charge(1);
                if (run.LineIndex < firstLine || run.LineIndex >= firstLine + lineCount || run.GlyphCount == 0) continue;
                firstGlyph = Math.Min(firstGlyph, run.FirstGlyph);
                lastGlyph = Math.Max(lastGlyph, checked(run.FirstGlyph + run.GlyphCount));
            }
            var glyphs = lastGlyph == 0 ? ReadOnlySpan<PdfParagraphGlyph>.Empty : allGlyphs.Slice(firstGlyph, lastGlyph - firstGlyph);
            ReserveScratch(2048 + ArrayStorage(glyphs.Length, IntPtr.Size));
            var distinct = new PdfFont[glyphs.Length]; var distinctCount = 0;
            foreach (var glyph in glyphs)
            {
                Charge(1); var seen = false;
                for (var i = 0; i < distinctCount; i++)
                { Charge(1); if (ReferenceEquals(distinct[i], glyph.Font)) { seen = true; break; } }
                if (!seen) distinct[distinctCount++] = glyph.Font;
            }
            ReserveScratch(ArrayStorage(distinctCount, Unsafe.SizeOf<ParagraphFontStage>()));
            var stages = new ParagraphFontStage[distinctCount]; var newGlobalCount = 0; var newMemberCount = 0;
            for (var i = 0; i < distinctCount; i++)
            {
                Charge(1); var font = distinct[i];
                ref var stage = ref stages[i]; stage.Font = font;
                for (var use = usedFonts; use is not null; use = use.Next)
                {
                    Charge(1);
                    if (use.Shaped && ReferenceEquals(use.Font, font)) { stage.Use = use; break; }
                }
                for (var member = surface.Fonts; member is not null; member = member.Next)
                {
                    Charge(1);
                    if (member.Use.Shaped && ReferenceEquals(member.Use.Font, font)) { stage.Member = member; break; }
                }
                stage.NewGlobal = stage.Use is null; stage.NewMember = stage.Member is null;
                if (stage.NewGlobal) newGlobalCount++;
                if (stage.NewMember) newMemberCount++;
            }
            RequireCapacity(options.MaxFonts, usedFontCount + copiedFontCount + (long)newGlobalCount,
                "MaxFonts", operation);
            RequireCapacity(options.MaxIndirectObjects,
                2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount + (stampPage is null && content is null ? 1 : 0)
                + usedFontObjectCount + 6L * newGlobalCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount
                + (stampPage is not null && !stampPage.HasFrame ? 2 : 0)
                + (stampPage is not null ? AddedStampScopeObjects(stampPage) : PatternScopeObjectCount)
                + (stampPage is not null && stampPage.StampTransparency is null ? 1 : 0),
                "MaxIndirectObjects", operation);
            var depth = glyphs.Length == 0 ? 0 : 1;
            RequireCapacity(options.MaxGraphicsStateDepth, stampPage is null ? (content?.Depth ?? 0)
                + (surface is Page page ? PageOriginalWrapperDepth(page) : 0) + depth
                : 2L + Math.Max(content?.MaximumDepth ?? 0, stampPage.Copied?.MaximumGraphicsStateDepth ?? 0) + (stampPage.HasScale ? 1 : 0),
                "MaxGraphicsStateDepth", operation);
            var chunkNeeded = content?.Last is null || content.Last.Count == 32;
            var paintStorage = 512L + ArrayStorage(textLength + 1, sizeof(char))
                + ArrayStorage(glyphs.Length, Unsafe.SizeOf<ParagraphGlyphPaint>())
                + ArrayStorage(distinctCount, IntPtr.Size);
            Reserve(paintStorage + 256L * newGlobalCount + 512L * newMemberCount
                + (stampPage is null ? (content is null ? 512 : 0) + (chunkNeeded ? 8192 : 0)
                    : StampStorage + ArrayStorage(0, sizeof(ushort)) + (stampPage.StampTransparency is null ? 512 : 0)));
            var uses = new FontUse[distinctCount]; var nextId = usedFontCount;
            for (var i = 0; i < stages.Length; i++)
            {
                Charge(1); ref var stage = ref stages[i];
                if (stage.NewGlobal) stage.Use = new FontUse(stage.Font, ++nextId) { Shaped = true };
                if (stage.NewMember)
                {
                    var pendingMembers = 0;
                    for (var prior = 0; prior < i; prior++) { Charge(1); if (stages[prior].NewMember) pendingMembers++; }
                    var key = surface is Page copied && copied.Copied is not null
                        ? ParagraphResourceKey(copied, stages, i) : surface is PatternDefinition ? PatternFontKey(surface, Charge, pendingMembers) : null;
                    stage.Member = new PageFont(stage.Use!, key);
                }
                uses[i] = stage.Use!;
            }
            var painted = new ParagraphGlyphPaint[glyphs.Length]; var paintedAt = 0;
            // The public run array is logical. Emit its actual visual run order,
            // retaining each run's glyph placement order and original source spans.
            foreach (var runIndex in paragraph.VisualRunIndexSpan)
            {
                Charge(1); var run = runs[runIndex];
                if (run.LineIndex < firstLine || run.LineIndex >= firstLine + lineCount) continue;
                var baseline = y - (run.LineIndex - firstLine) * lineHeight;
                for (var i = run.FirstGlyph; i < run.FirstGlyph + run.GlyphCount; i++)
                {
                    Charge(8); var glyph = allGlyphs[i]; var selected = 0;
                    while (!ReferenceEquals(stages[selected].Font, glyph.Font)) { Charge(1); selected++; }
                    var px = x + glyph.X * size / 1000m;
                    var py = baseline + glyph.Y * size / 1000m;
                    Point(px); Point(py);
                    if (stampPlacement is null) AdmitShapedPlacement(placement, px, py, Charge, operation);
                    else
                    {
                        var metrics = glyph.Font.Metrics!;
                        Corner(px + metrics.XMin * size / 1000m, py + metrics.YMin * size / 1000m);
                        Corner(px + metrics.XMax * size / 1000m, py + metrics.YMax * size / 1000m);
                        Corner(px + metrics.XMin * size / 1000m, py + metrics.YMax * size / 1000m);
                        Corner(px + metrics.XMax * size / 1000m, py + metrics.YMin * size / 1000m);
                    }
                    painted[paintedAt++] = new(stages[selected].Use!, stages[selected].Member!.ResourceKey,
                        glyph.GlyphId, glyph.Utf16Start - textStart, glyph.Utf16Length, px, py);
                }
            }
            var logical = string.Create(textLength, (text, textStart, charge: (Action<long>)Charge), static (output, state) =>
            {
                for (var at = 0; at < output.Length; at += 1024)
                {
                    var length = Math.Min(1024, output.Length - at); state.charge(length);
                    state.text.AsSpan(state.textStart + at, length).CopyTo(output.Slice(at, length));
                }
            });
            var paint = new ParagraphPaint(logical, painted, uses, size, paintStorage);
            var nativeCommands = ParagraphNativeCommands(paint);
            RequireCapacity(options.MaxContentCommandsPerPage, DrawingCommandCount(surface) + nativeCommands
                + (stampPage is null ? 0 : 5 + FirstStampFrameCommands(stampPage)),
                "MaxContentCommandsPerPage", operation);
            var next = stampPage is null ? content ?? new PageContent() : null;
            var chunk = stampPage is null ? chunkNeeded ? new CommandChunk() : next!.Last! : null;
            TextStamp? stamp = null; TransparencyState? reset = null; long stampBytes = 0;
            if (stampPage is not null)
            {
                Charge(128); // Fixed rotation/placement state and frame formatting.
                reset = stampPage.StampTransparency ?? new TransparencyState
                {
                    Id = transparencyStateCount + 1, Stroke = 1, Fill = 1, Blend = PdfBlendMode.Normal,
                    Shape = false, TextKnockout = true, StampReset = true,
                    ResourceKey = stampPage.Copied is not null
                        ? UniqueTransparencyResourceKey(stampPage, "ExtGState", "TrStamp", transparencyStateCount + 1, Charge)
                        : "TrStamp" + (transparencyStateCount + 1).ToString(CultureInfo.InvariantCulture)
                };
                stamp = new TextStamp(stages.Length == 0 ? null : stages[0].Member, reset, [], stampPlacement!.Layer,
                    stampPlacement.X, stampPlacement.Y, size, stampPlacement.Cosine, stampPlacement.Sine,
                    stampPlacement.Red, stampPlacement.Green, stampPlacement.Blue) { Paragraph = paint, ParagraphOwner = this };
                foreach (var fragment in ParagraphStampFragments(stamp, Charge, admission: true))
                { Charge(fragment.Length); stampBytes = checked(stampBytes + fragment.Length); }
                for (var side = 0; side < 2; side++)
                    RequireCapacity(options.MaxContentBytesPerStream, CountPageFrame(stampPage, side == 0, Charge)
                        + FirstStampFrameBytes(stampPage, side == 0)
                        + (((stampPlacement.Layer == PdfStampLayer.Underlay) == (side == 0)) ? stampBytes : 0),
                        "MaxContentBytesPerStream", operation);
                AdmitStampPatternScope(stampPage, Charge, operation);
                stampBytes += FirstStampFrameBytes(stampPage, true) + FirstStampFrameBytes(stampPage, false);
                RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, stampBytes, "MaxLifetimeContentBytes", operation);
            }

            var paragraphCommand = new VectorCommand(VectorOperator.Paragraph, 0, 0, default, 0, 0, 0, 0, Paragraph: paint);
            if (stampPage is null)
            {
                paragraphCommand = PreparePatternCommand(surface, paragraphCommand, Charge, operation);
                AdmitAuthoredPatternAppend(surface, paragraphCommand, Charge, operation);
            }
            // All candidates and admission are private. Pay the complete commit
            // loops before publishing any font membership or command.
            using var revisions=stampPage is null?StageStructureContentRevision(surface,Charge,Check,operation):null;
            Charge(2L * stages.Length + 8); Check();
            for (var i = 0; i < stages.Length; i++)
            {
                var stage = stages[i];
                if (stage.NewGlobal)
                {
                    if (lastUsedFont is null) usedFonts = stage.Use; else lastUsedFont.Next = stage.Use;
                    lastUsedFont = stage.Use;
                }
                if (stage.NewMember) { stage.Member!.Next = surface.Fonts; surface.Fonts = stage.Member; }
            }
            usedFontCount += newGlobalCount; usedFontObjectCount += 6 * newGlobalCount;
            if (stampPage is not null)
            {
                if (stampPage.StampTransparency is null)
                { reset!.Next = transparencyStates; transparencyStates = reset; transparencyStateCount++; stampPage.StampTransparency = reset; }
                if (stampPage.Stamps is null)
                { stampPage.Stamps = stamp; stampedPageCount++; if (stampPage.HasScale) scaledStampedPageCount++; }
                else stampPage.LastStamp!.Next = stamp;
                stampPage.LastStamp = stamp; stampPage.StampCount++;
                stampPage.ShapedStampCommands += nativeCommands + 5 - StampCommands;
                stampPage.UsesTransparency = true; lifetimeContentBytes += stampBytes;
                InvalidateStructureAuthoringClaim();
            }
            else
            {
                chunk!.Commands[chunk.Count++] = paragraphCommand;
                if (chunkNeeded)
                {
                    if (next!.Last is null) next.First = chunk; else next.Last.Next = chunk;
                    next.Last = chunk;
                }
                next!.Count++; next.NativeExtraCommands += nativeCommands - 1;
                next.MaximumDepth = Math.Max(next.MaximumDepth, next.Depth + depth);
                if (content is null && surface is Page) contentPageCount++;
                surface.Content = next; CommitPatternCellData(surface, paragraphCommand);
            }
            paragraphCommandCount++;
            lifetimeTextUnits += textLength; reserved = scratch;
            revisions?.Apply();
        }
        finally { liveStorage -= reserved; ExitOperation(); }

        string ParagraphResourceKey(Page page, ParagraphFontStage[] stages, int before)
        {
            var copiedFonts = CopiedFontEntries(page.Copied!.Resources, Charge);
            for (var serial = 0; ; serial++)
            {
                Charge(64); var key = "AMParagraph" + serial.ToString(CultureInfo.InvariantCulture); var found = false;
                foreach (var entry in copiedFonts)
                { Charge(1); if (CopiedKey(entry.Name, key, Charge)) { found = true; break; } }
                for (var entry = page.Fonts; !found && entry is not null; entry = entry.Next)
                { Charge(32); if (entry.ResourceKey == key) found = true; }
                for (var i = 0; !found && i < before; i++)
                { Charge(32); if (stages[i].Member?.ResourceKey == key) found = true; }
                if (!found) return key;
            }
        }
        void Point(decimal value)
        {
            Charge(1);
            if (value < -1_000_000 || value > 1_000_000)
                throw new PdfException("ResourceLimitExceeded", operation, "ParagraphCoordinateLimit", "PDF-013");
        }
        void Corner(decimal a, decimal b)
        {
            Charge(8); Point(checked(stampPlacement!.Cosine * a - stampPlacement.Sine * b + stampPlacement.X));
            Point(checked(stampPlacement.Sine * a + stampPlacement.Cosine * b + stampPlacement.Y));
        }
        void Check() => CheckBoundary(token, started, options.Deadline, operation);
        void Charge(long amount)
        {
            while (amount > 0)
            { Check(); var step = Math.Min(1024, amount); ChargeContentWork(step, ref work, operation); amount -= step; }
        }
        void Reserve(long amount)
        {
            Check(); RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, amount,
                "MaxAccountedStorageBytes", operation);
            liveStorage += amount; reserved += amount;
        }
        void ReserveScratch(long amount) { Reserve(amount); scratch += amount; }
    }
}
