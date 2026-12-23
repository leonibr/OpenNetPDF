using System.Diagnostics;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private int scaledPageCount;
    private long ScaleObjectCount => 2L * ((long)scaledPageCount + stampedPageCount - scaledStampedPageCount);

    public void ResizePage(int pageIndex, PdfPageSize size, PdfPageResizeMode mode = PdfPageResizeMode.BoxOnly,
        CancellationToken cancellationToken = default)
    {
        const string operation = "ResizePage";
        EnterOperation(access: AuthorizationAccess.Assembly); var started = Stopwatch.GetTimestamp(); long work = 0, reserved = 0;
        Page? candidate = null;
        NavigationResizePlan? navigationPlan = null;
        FormLifecycle? formPlan=null;
        AnnotationResizePlan? annotationPlan = null;
        PatternOperation? ownedBytes = null;
        try
        {
            ThrowIfDisposed(); Charge(1);
            var page = PageAt(pageIndex);
            ArgumentNullException.ThrowIfNull(size);
            if (mode is not PdfPageResizeMode.BoxOnly and not PdfPageResizeMode.ScaleContent)
                throw new ArgumentOutOfRangeException(nameof(mode));
            if (mode == PdfPageResizeMode.ScaleContent)
            {
                RequireAuthorization(AuthorizationAccess.General, operation);
                VisitPageAnnotations(page, formLifecycle?.Parts ?? [], (_, _, _) =>
                    RequireAuthorization(AuthorizationAccess.Annotation, operation), Charge);
            }
            ValidateSize(size.Width, nameof(size.Width)); ValidateSize(size.Height, nameof(size.Height));
            if(retainedAuthorization is not null)
            {
                ReserveNavigation(512);
                ownedBytes=PatternOperation.BorrowForPlaintext(this,operation,Charge,ReserveNavigation,ReleaseNavigationStorage,
                    ()=>CheckBoundary(cancellationToken,started,options.Deadline,operation));
            }
            var needed = 768L + 128 + 576 + (page.Stamps is null ? 4096 : 8192); // Geometry, candidate page/bounds and bounded formatting overlap.
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, needed, "MaxAccountedStorageBytes", operation);
            liveStorage += needed; reserved = needed; Charge(128);
            var old = page.Geometry;
            var media = old?.MediaBox ?? new PdfPageBox(0, 0, page.Width, page.Height);
            var nextMedia = new PdfPageBox(media.Left, media.Bottom, media.Left + size.Width, media.Bottom + size.Height);
            if (!PageScale.ValidBox(nextMedia)) throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-020");
            var transform = page.Scale;
            var crop = old?.ExplicitCropBox; var bleed = old?.ExplicitBleedBox;
            var trim = old?.ExplicitTrimBox; var art = old?.ExplicitArtBox;
            if (mode == PdfPageResizeMode.ScaleContent)
            {
                if (page.Content is { } content && (content.Depth != 0 || content.HasPath))
                    throw new InvalidOperationException("Scaling requires terminated paths and balanced graphics state.");
                var step = PageScale.Create(media, size.Width, size.Height);
                if (!step.IsIdentity)
                {
                    using var annotationOperation = PatternOperation.Borrow(this, operation, Charge, ReserveNavigation,
                        ReleaseNavigationStorage, () => CheckBoundary(cancellationToken, started, options.Deadline, operation));
                    RequireGeneratedMarkupAppearanceGeometryCompatibility(annotationOperation, page);
                    RequireGeneratedWidgetAppearanceGeometryCompatibility(annotationOperation,page);
                }
                if (HasNavigation || formLifecycle is not null) annotationPlan = StageAnnotationResize(page, step, Charge, ReserveNavigation, ReleaseNavigationStorage, operation);
                if(formLifecycle is not null){ReserveNavigation(128L+8L*pageCount);var formPages=new Page[pageCount];for(int i=0;i<pageCount;i++){Charge(1);formPages[i]=pages[i];}formPlan=StageFormLifecycle(formLifecycle.Parts,formPages,ReserveNavigation,Charge,operation,resized:page,scale:step);}
                if (HasNavigation) navigationPlan = StageNavigationResize(page, step, Charge, ReserveNavigation, ReleaseNavigationStorage, operation);
                transform = transform.Then(step);
                crop = Map(crop); bleed = Map(bleed); trim = Map(trim); art = Map(art);
                PdfPageBox? Map(PdfPageBox? box) { Charge(16); return box is null ? null : step.Map(box); }
            }
            var effectiveCrop = crop ?? nextMedia;
            if (Math.Max(effectiveCrop.Left, nextMedia.Left) >= Math.Min(effectiveCrop.Right, nextMedia.Right)
                || Math.Max(effectiveCrop.Bottom, nextMedia.Bottom) >= Math.Min(effectiveCrop.Top, nextMedia.Top))
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-020");
            var next = new PdfPageGeometry(nextMedia, crop, old?.Rotation ?? 0, bleed, trim, art) { CompatibilityReport = old?.CompatibilityReport, ImportedTransparencyGroup = old?.ImportedTransparencyGroup };
            bool structureChanged=nextMedia.Right!=media.Right||nextMedia.Top!=media.Top;
            using var revisions=StageStructureAttributeRevisionScope(Charge,()=>CheckBoundary(cancellationToken,started,options.Deadline,operation),operation,
                node=>structureChanged&&StructureAttributeNodeTouchesPage(node,page,Charge));
            var scaled = !transform.IsIdentity;
            candidate = page with { Geometry = next, Scale = transform };
            RequireStructureStreamLocation(page, candidate.HasFrame, patternCount != 0 || copiedPatternCount != 0, Charge, operation);
            if (UsePatternPageScope(candidate))
            {
                RequireCapacity(options.MaxPatternDepth, (long)(page.Copied?.PatternDepth ?? 0) + 1, "MaxPatternDepth", operation);
                PatternScopeBounds(nextMedia, transform, Charge, operation);
            }
            if (candidate.HasFrame)
            {
                var peak = Math.Max(page.Content?.MaximumDepth ?? 0, page.Copied?.MaximumGraphicsStateDepth ?? 0)
                    + PageOriginalWrapperDepth(candidate);
                peak = Math.Max(peak, FormFlattenPageDepth(candidate, Charge));
                RequireCapacity(options.MaxGraphicsStateDepth, peak, "MaxGraphicsStateDepth", operation);
                RequireCapacity(options.MaxContentCommandsPerPage, PageCommandCount(candidate), "MaxContentCommandsPerPage", operation);
                var prefixBytes = CountPageFrame(candidate, true, Charge);
                var suffixBytes = CountPageFrame(candidate, false, Charge);
                RequireCapacity(options.MaxContentBytesPerStream, prefixBytes, "MaxContentBytesPerStream", operation);
                RequireCapacity(options.MaxContentBytesPerStream, suffixBytes, "MaxContentBytesPerStream", operation);
            }
            var nextScaled = scaledPageCount + (scaled ? 1 : 0) - (page.HasScale ? 1 : 0);
            var nextScaledStamped = scaledStampedPageCount + (page.Stamps is null ? 0 : (scaled ? 1 : 0) - (page.HasScale ? 1 : 0));
            var nextFramed = (long)nextScaled + stampedPageCount - nextScaledStamped;
            RequireCapacity(options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1)
                + contentPageCount + usedFontObjectCount + usedImageObjectCount + copiedObjectCount
                + 2L * nextFramed + (patternCount != 0 || copiedPatternCount != 0 ? nextFramed : 0),
                "MaxIndirectObjects", operation);
            Charge(1);
            var plaintext=StagePlaintextRetirement(ReserveNavigation,ReleaseNavigationStorage,Charge,
                changedPage:page,candidateAnnotations:annotationPlan?.Slots,valueFor:Value,outputFor:Output,
                linkFor:link=>{if(annotationPlan is not null)foreach(var item in annotationPlan.Links){Charge(1);if(ReferenceEquals(item.Target,link))return item.Native;}return link.Native;});
            ownedBytes?.Commit();reserved-=ownedBytes?.PlaintextStorage??0;
            reserved-=plaintext?.Storage??0;
            candidate = null;
            if(formPlan is not null){PublishFormLifecycle(formPlan);reserved-=formPlan.Storage;formPlan=null;}
            if (old is not null) liveStorage -= 768; else geometryPageCount++;
            if (page.HasScale) liveStorage -= 128;
            if (page.Stamps is not null) scaledStampedPageCount += (scaled ? 1 : 0) - (page.HasScale ? 1 : 0);
            page.Geometry = next; page.Scale = transform; scaledPageCount = nextScaled;
            if (navigationPlan is { } navigation)
            {
                navigation.Apply(); reserved -= navigation.Storage; liveStorage -= navigation.ReplacedStorage;
                navigation.Clear(); navigationPlan = null;
            }
            if (annotationPlan is { } annotations)
            { annotations.Apply(); reserved -= annotations.Storage; annotations.Clear(); annotationPlan = null; }
            reserved -= 768 + (scaled ? 128 : 0);
            revisions?.Apply();
            plaintext?.Apply();
        }
        finally { ownedBytes?.Dispose();ownedBytes=null;annotationPlan?.Clear(); annotationPlan = null; navigationPlan?.Clear(); navigationPlan = null; candidate = null; liveStorage -= reserved; ExitOperation(); }

        CopiedPdfValue? Value(CopiedPdfObject obj)
        {if(annotationPlan is not null)foreach(var item in annotationPlan.Replacements){Charge(1);if(ReferenceEquals(item.Target,obj))return item.Value;}return formPlan?.ValueFor(obj,Charge)??obj.Value;}
        CopiedPdfValue? Output(CopiedPdfObject obj)
        {if(annotationPlan is not null)foreach(var item in annotationPlan.Replacements){Charge(1);if(ReferenceEquals(item.Target,obj))return item.Output;}if(formPlan is not null)foreach(var item in formPlan.Outputs){Charge(1);if(ReferenceEquals(item.Object,obj))return item.Output;}return obj.FormOutputValue;}

        void Charge(long amount) => EditBoundary(operation, cancellationToken, started, ref work, amount);
        void ReserveNavigation(long amount)
        { Charge(1); RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", operation); liveStorage += amount; reserved += amount; }
        void ReleaseNavigationStorage(long amount) { liveStorage -= amount; reserved -= amount; }
        static void ValidateSize(double value, string name)
        { if (!double.IsFinite(value) || value <= 0 || value > 14400) throw new ArgumentOutOfRangeException(name); }
    }

    private static int FormatPageScale(Span<char> buffer, PageScale scale, Action<long> charge)
    {
        var length = Append(buffer, 0, "q\n");
        length = AppendCoordinate(buffer, length, scale.X, charge);
        length = Append(buffer, length, " 0 0 ");
        length = AppendCoordinate(buffer, length, scale.Y, charge);
        length = Append(buffer, length, " ");
        length = AppendCoordinate(buffer, length, scale.TranslateX, charge);
        length = Append(buffer, length, " ");
        length = AppendCoordinate(buffer, length, scale.TranslateY, charge);
        return Append(buffer, length, " cm\n");
    }

    private static int AppendObjectReference(Span<char> buffer, int offset, int number)
    {
        offset = AppendNumber(buffer, offset, number);
        return Append(buffer, offset, " 0 R ");
    }

    private void PreparePageScaleSave(Action<long> charge, string operation)
    {
        RequireClosedArtifactContent(operation);
        if (ScaleObjectCount == 0) return;
        var scratch = stampedPageCount == 0 ? 4096 : 8192;
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, scratch, "MaxAccountedStorageBytes", operation);
        liveStorage += scratch;
        try
        {
            foreach (var page in pages.AsSpan(0, pageCount))
            {
                charge(1); if (!page.HasFrame) continue;
                if (page.Stamps is not null) ValidateLayerBoundary(page, operation);
                RequireCapacity(options.MaxContentCommandsPerPage, PageCommandCount(page), "MaxContentCommandsPerPage", operation);
                var originalDepth = Math.Max(page.Content?.MaximumDepth ?? 0, page.Copied?.MaximumGraphicsStateDepth ?? 0);
                var depth = originalDepth + PageOriginalWrapperDepth(page);
                depth = Math.Max(depth, FormFlattenPageDepth(page, charge));
                RequireCapacity(options.MaxGraphicsStateDepth, depth, "MaxGraphicsStateDepth", operation);
                for (var side = 0; side < 2; side++)
                {
                    var length = CountPageFrame(page, side == 0, charge);
                    RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", operation);
                    RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, length, "MaxLifetimeContentBytes", operation);
                    lifetimeContentBytes += length;
                }
            }
        }
        finally { liveStorage -= scratch; }
    }

    private long CountPageFrame(Page page, bool prefix, Action<long> charge)
    {
        long length = 0;
        // This counts stream syntax, including literal strings within that stream.
        saveEncryptionStreamDepth++;
        try { EmitPageFrame(page, prefix, text => { charge(text.Length); length = checked(length + text.Length); }, charge); }
        finally { saveEncryptionStreamDepth--; }
        return length;
    }

    private void EmitPageFrame(Page page, bool prefix, TextFragment emit, Action<long> charge)
    {
        var scoped = UsePatternPageScope(page);
        if (prefix && page.HasScale)
        {
            Span<char> buffer = stackalloc char[1600];
            var length = FormatPageScale(buffer, page.Scale, charge); emit(buffer[..length]);
        }
        if (!prefix && page.Stamps is not null && !scoped) emit("Q\n");
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        {
            charge(1);
            if ((stamp.Layer == PdfStampLayer.Underlay) == prefix) EmitStamp(stamp, emit, charge);
        }
        if (prefix && scoped) emit("/" + PatternScopeResourceName + " Do\n");
        else if (prefix && page.Stamps is not null) emit("q\n");
        if (!prefix && page.HasScale) emit("Q\n");
    }

    private void EmitPageScaleObjects(int first, long[] offsets, Func<long> position,
        TextFragment emit, Action<long> charge, ByteFragment? raw = null)
    {
        Span<char> header = stackalloc char[96];
        foreach (var page in pages.AsSpan(0, pageCount))
        {
            charge(1); if (!page.HasFrame) continue;
            for (var side = 0; side < 2; side++)
            {
                var length = CountPageFrame(page, side == 0, charge);
                offsets[first] = position();
                int count;
                if (saveLinearization is not null)
                { EmitLinearizationObjectStart(first++, offsets, position, emit, charge); count = Append(header, 0, "<< /Length "); }
                else { count = AppendNumber(header, 0, first++); count = Append(header, count, " 0 obj\n<< /Length "); }
                count = AppendNumber(header, count, EncryptedStreamLength(length));
                count = Append(header, count, " >>\nstream\n"); emit(header[..count]);
                var start = position();
                EncryptedStreamScope? encrypted = null; Exception? primary = null;
                try
                {
                    encrypted = BeginEncryptedStream(length, bytes =>
                    {
                        if (raw is null) throw new InvalidOperationException("Protected page frames require a byte destination.");
                        raw(bytes);
                    });
                    EmitPageFrame(page, side == 0, encrypted is null ? emit : encrypted.Text, charge);
                    encrypted?.Complete();
                }
                catch (Exception error) { primary = error; throw; }
                finally { encrypted?.Dispose(primary); }
                if (position() - start != EncryptedStreamLength(length)) throw new InvalidOperationException("Page frame length mismatch.");
                emit("\nendstream\nendobj\n");
            }
        }
    }

    private async ValueTask WritePageScaleObjectsAsync(BlankAsyncWriter writer, int first, long[] offsets)
    {
        for (var i = 0; i < pageCount; i++)
        {
            writer.ChargeGeometry(1); var page = pages[i]; if (!page.HasFrame) continue;
            for (var side = 0; side < 2; side++)
            {
                var length = CountPageFrame(page, side == 0, writer.ChargeGeometry);
                await StartAsyncFontObject(writer, offsets, first++).ConfigureAwait(false);
                var count = Append(writer.Characters!, 0, "<< /Length "); count = AppendNumber(writer.Characters!, count, EncryptedStreamLength(length));
                count = Append(writer.Characters!, count, " >>\nstream\n");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
                var start = writer.BytesWritten;
                AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
                try
                {
                    encrypted = await BeginEncryptedStreamAsync(length, writer).ConfigureAwait(false);
                    await WritePageFrameAsync(writer, page, side == 0, encrypted).ConfigureAwait(false);
                    if (encrypted is not null) await encrypted.CompleteAsync().ConfigureAwait(false);
                }
                catch (Exception error) { primary = error; throw; }
                finally { encrypted?.Dispose(primary); }
                if (writer.BytesWritten - start != EncryptedStreamLength(length)) throw new InvalidOperationException("Page frame length mismatch.");
                await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            }
        }
    }

    private async ValueTask WritePageFrameAsync(BlankAsyncWriter writer, Page page, bool prefix, AsyncEncryptedStreamScope? output = null)
    {
        var scoped = UsePatternPageScope(page);
        if (prefix && page.HasScale)
        {
            var length = FormatPageScale(writer.Characters!, page.Scale, writer.ChargeGeometry);
            await Prepared(length).ConfigureAwait(false);
        }
        if (!prefix && page.Stamps is not null && !scoped) await Text("Q\n").ConfigureAwait(false);
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        {
            writer.ChargeGeometry(1);
            if ((stamp.Layer == PdfStampLayer.Underlay) != prefix) continue;
            if (stamp.FlattenPaint is { } flattened)
            {
                if (output is null) await WriteFormFlattenStampAsync(writer, flattened).ConfigureAwait(false);
                else for (int at = 0; at < flattened.Content.Length; at += 1024)
                {
                    int count = Math.Min(1024, flattened.Content.Length - at); writer.ChargeGeometry(count);
                    await output.TextAsync(flattened.Content.AsMemory(at, count)).ConfigureAwait(false);
                }
                continue;
            }
            if (stamp.Paragraph is not null)
            {
                foreach (var fragment in stamp.ParagraphOwner!.ParagraphStampFragments(stamp, writer.ChargeGeometry))
                    await Text(fragment).ConfigureAwait(false);
                continue;
            }
            if (stamp.ShapedRun is not null)
            {
                foreach (var fragment in stamp.Font!.Use.Font.Owner.ShapedStampFragments(stamp, writer.ChargeGeometry))
                    await Text(fragment).ConfigureAwait(false);
                continue;
            }
            var length = FormatStampStart(stamp, writer.Characters!, writer.ChargeGeometry);
            await Prepared(length).ConfigureAwait(false);
            for (var at = 0; at < stamp.Codes.Length;)
            {
                length = 0;
                while (at < stamp.Codes.Length && length < 768)
                {
                    writer.ChargeGeometry(4);
                    stamp.Codes[at++].TryFormat(writer.Characters.AsSpan(length), out var count, stamp.Font!.Use.Font.Metrics!.IsCff ? "X2" : "X4", System.Globalization.CultureInfo.InvariantCulture);
                    length += count;
                }
                await Prepared(length).ConfigureAwait(false);
            }
            await Text("> Tj\nET\nQ\n").ConfigureAwait(false);
        }
        if (prefix && scoped) await Text("/" + PatternScopeResourceName + " Do\n").ConfigureAwait(false);
        else if (prefix && page.Stamps is not null) await Text("q\n").ConfigureAwait(false);
        if (!prefix && page.HasScale) await Text("Q\n").ConfigureAwait(false);

        ValueTask Text(string text) => output is null ? WriteAsyncLiteral(writer, text) : output.TextAsync(text.AsMemory());
        ValueTask Prepared(int count) => output is null
            ? WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count)))
            : output.TextAsync(writer.Characters.AsMemory(0, count));
    }
}
