using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record FormFlattenPagePlan(Page Page, TextStamp? Head, TextStamp? Tail, int Count,
        long ExtraCommands, TransparencyState Reset, long Bytes, long Generation);

    private FormFlattenPagePlan[] StageFormFlattenPages(FormAppearanceCandidate c, FormFlattenPaint[] paints,
        Func<CopiedPdfObject, CopiedPdfValue> value, CancellationToken token)
    {
        c.Reserve(64); var result = new List<FormFlattenPagePlan>(); int newStates = 0;
        long newBytes = 0, newObjects = 0;
        for (int pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            c.Node(); var page = pages[pageIndex]; int count = 0;
            foreach (var paint in paints) { c.Work(); if (ReferenceEquals(paint.Widget.Page, page)) count++; }
            if (count == 0) continue;
            var ordinaryInvocations = MeasureFormFlattenOrdinaryPage(c, page);
            var nativeInvocations = MeasureFormFlattenNativePage(c, page, value, token);
            FormFlattenInvocationCounts nativePreviously = default;
            for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
            { c.Work(); if (stamp.FlattenPaint is { } old) nativePreviously = nativePreviously.Add(old.NativeBaseline); }
            var nativeAdditional = new FormFlattenInvocationCounts(Math.Max(0, nativeInvocations.Forms - nativePreviously.Forms),
                Math.Max(0, nativeInvocations.Patterns - nativePreviously.Patterns), Math.Max(0, nativeInvocations.Transparency - nativePreviously.Transparency));
            var allInvocations = ordinaryInvocations.Add(nativeAdditional);
            ValidateLayerBoundary(page, c.Operation.Name); AdmitStampPatternScope(page, c.Work, c.Operation.Name);
            RequireCapacity(options.MaxStampsPerPage, checked((long)page.StampCount + count), "MaxStampsPerPage", c.Operation.Name);
            var reset = page.StampTransparency;
            if (reset is null)
            {
                newStates++; RequireCapacity(options.MaxTransparencyStates, (long)transparencyStateCount + copiedTransparencyStates + newStates,
                    "MaxTransparencyStates", c.Operation.Name);
                c.Reserve(768); int identity = checked(transparencyStateCount + newStates);
                reset = new TransparencyState { Id = identity, Stroke = 1, Fill = 1, Blend = PdfBlendMode.Normal,
                    Shape = false, TextKnockout = true, StampReset = true,
                    ResourceKey = page.Copied is null ? "TrStamp" + identity.ToString(CultureInfo.InvariantCulture)
                        : UniqueTransparencyResourceKey(page, "ExtGState", "TrStamp", identity, c.Work) };
            }
            TextStamp? head = null, tail = null;
            for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
            {
                c.Work(); c.Reserve(StampStorage);
                Append(new TextStamp(stamp.Font, stamp.Transparency, stamp.Codes, stamp.Layer, stamp.X, stamp.Y, stamp.Size,
                    stamp.Cosine, stamp.Sine, stamp.Red, stamp.Green, stamp.Blue) {
                    ShapedRun = stamp.ShapedRun, Paragraph = stamp.Paragraph, ParagraphOwner = stamp.ParagraphOwner,
                    FlattenPaint = stamp.FlattenPaint, EditShow = stamp.EditShow, EditedText = stamp.EditedText, EditStorage = stamp.EditStorage });
            }
            long extraCommands = page.ShapedStampCommands, maximumDepth = 0;
            var candidate = page with { Stamps = head, LastStamp = tail, StampTransparency = reset };
            int serial = page.StampCount;
            foreach (var paint in paints)
            {
                c.Work(); if (!ReferenceEquals(paint.Widget.Page, page)) continue;
                var metrics = MeasureFormFlattenExecution(c, page, paint.Appearance, value, token);
                extraCommands = checked(extraCommands + metrics.Commands);
                maximumDepth = Math.Max(maximumDepth, metrics.Depth + 1L + (page.HasScale ? 1 : 0));
                string xKey = FlattenKey("XObject", "AMFlattenX", serial++);
                string? ocKey = paint.Membership is null ? null : FlattenKey("Properties", "AMFlattenOC", serial);
                string content = FlattenContent(paint, xKey, ocKey);
                c.Reserve(256); var reference = new CopiedPdfValue(CopiedPdfKind.Reference, target: paint.Appearance);
                c.Reserve(384 + StampStorage);
                var invocations = new FormFlattenInvocationCounts(metrics.Forms, metrics.Patterns, metrics.Transparency);
                allInvocations = allInvocations.Add(invocations);
                RequireCapacity(options.MaxContentEditInvocations, allInvocations.Forms, "MaxContentEditInvocations", c.Operation.Name);
                RequireCapacity(options.MaxPatternInvocations, allInvocations.Patterns, "MaxPatternInvocations", c.Operation.Name);
                RequireCapacity(options.MaxTransparencyInvocations, allInvocations.Transparency, "MaxTransparencyInvocations", c.Operation.Name);
                var owned = new FormFlattenStampPaint(paint.Appearance, reference, paint.Membership, xKey, ocKey, content, metrics.Depth, invocations, nativeAdditional);
                nativeAdditional = default; // The page baseline is retained once, not per AP.
                Append(new TextStamp(null, reset, [], PdfStampLayer.Overlay, 0, 0, 0, 1, 0, 0, 0, 0) { FlattenPaint = owned });
                candidate.Stamps = head; candidate.LastStamp = tail;
            }
            candidate.StampCount = checked(page.StampCount + count); candidate.ShapedStampCommands = extraCommands;
            candidate.UsesTransparency = true;
            RequireCapacity(options.MaxContentCommandsPerPage, PageCommandCount(candidate), "MaxContentCommandsPerPage", c.Operation.Name);
            long originalDepth = Math.Max(page.Content?.MaximumDepth ?? 0, page.Copied?.MaximumGraphicsStateDepth ?? 0) + PageOriginalWrapperDepth(candidate);
            RequireCapacity(options.MaxGraphicsStateDepth, Math.Max(maximumDepth, originalDepth), "MaxGraphicsStateDepth", c.Operation.Name);
            long before = page.HasFrame ? CountPageFrame(page, true, c.Work) + CountPageFrame(page, false, c.Work) : 0, after = 0;
            for (int side = 0; side < 2; side++)
            {
                long bytes = CountPageFrame(candidate, side == 0, c.Work);
                RequireCapacity(options.MaxContentBytesPerStream, bytes, "MaxContentBytesPerStream", c.Operation.Name); after = checked(after + bytes);
            }
            long addedBytes = checked(after - before); if (addedBytes < 0) throw new InvalidOperationException("Flattening cannot shorten an existing frame.");
            newBytes = checked(newBytes + addedBytes);
            RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, newBytes, "MaxLifetimeContentBytes", c.Operation.Name);
            newObjects = checked(newObjects + (page.HasFrame ? 0 : 2) + AddedStampScopeObjects(page));
            c.Reserve(256); Add(new(page, head, tail, candidate.StampCount, extraCommands, reset, addedBytes, checked(page.EditGeneration + 1)));

            void Append(TextStamp stamp) { if (tail is null) head = stamp; else tail.Next = stamp; tail = stamp; }
            string FlattenKey(string family, string prefix, int first)
            {
                CopiedPdfEntry[] entries = page.Copied is null ? [] : CopiedResourceEntries(page.Copied.Resources, family, c.Work);
                for (int suffix = first; ; suffix = checked(suffix + 1))
                {
                    c.Reserve(192); c.Work(96); string key = prefix + suffix.ToString(CultureInfo.InvariantCulture); bool exists = false;
                    foreach (var entry in entries) { c.Work(); if (CopiedKey(entry.Name, key, c.Work)) exists = true; }
                    for (var stamp = head; stamp is not null; stamp = stamp.Next)
                    { c.Work(); if (stamp.FlattenPaint is { } old && (old.XObjectKey == key || old.MembershipKey == key)) exists = true; }
                    // Authored resource families use fixed disjoint prefixes;
                    // imported arbitrary names and all prior flatten bindings
                    // are compared above rather than trusting object ordinals.
                    if (!exists) return key;
                }
            }
            string FlattenContent(FormFlattenPaint paint, string xKey, string? ocKey)
            {
                const int capacity = 8192; c.Reserve(128 + 2L * capacity); var buffer = new char[capacity]; int at = 0;
                var scale = page.Scale;
                if (!double.IsFinite(scale.X) || !double.IsFinite(scale.Y) || scale.X == 0 || scale.Y == 0) throw c.Unsupported();
                double ix = 1 / scale.X, iy = 1 / scale.Y, tx = -scale.TranslateX / scale.X, ty = -scale.TranslateY / scale.Y;
                Literal("q\n/"); Literal(reset.ResourceKey!); Literal(" gs\n");
                Number(ix); Number(0); Number(0); Number(iy); Number(tx); Number(ty); Literal("cm\n");
                var m = paint.Mapping;
                Number(m.Left); Number(m.Bottom); Number(m.Right - m.Left); Number(m.Top - m.Bottom); Literal("re W n\n");
                if (ocKey is not null) { Literal("/OC /"); Literal(ocKey); Literal(" BDC\n"); }
                Number(m.Placement.A); Number(m.Placement.B); Number(m.Placement.C); Number(m.Placement.D); Number(m.Placement.E); Number(m.Placement.F); Literal("cm\n/");
                Literal(xKey); Literal(" Do\n"); if (ocKey is not null) Literal("EMC\n"); Literal("Q\n");
                c.Reserve(64 + 2L * at); c.Work(at); string text = new(buffer, 0, at);
                c.Release(128 + 2L * capacity); return text;
                void Literal(string text) { c.Work(text.Length); if (text.Length > buffer.Length - at) throw c.Unsupported(); text.AsSpan().CopyTo(buffer.AsSpan(at)); at += text.Length; }
                void Number(double number)
                {
                    if (!double.IsFinite(number) || buffer.Length - at < 350) throw c.Unsupported();
                    at += NavigationNumberData.Format(number, buffer.AsSpan(at), c.Work); Literal(" ");
                }
            }
        }
        RequireCapacity(options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount
            + usedFontObjectCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount + newObjects + newStates,
            "MaxIndirectObjects", c.Operation.Name);
        var array = c.Array<FormFlattenPagePlan>(result.Count, IntPtr.Size);
        for (int i = 0; i < array.Length; i++) { c.Work(); array[i] = result[i]; } return array;
        void Add(FormFlattenPagePlan item)
        { if (result.Count == result.Capacity) { int capacity = checked(Math.Max(4, result.Capacity * 2)); c.Reserve(ImportArrayStorage(capacity, IntPtr.Size)); result.Capacity = capacity; } c.Work(); result.Add(item); }
    }

    private void CommitFormFlattenPages(FormFlattenPagePlan[] plan)
    {
        foreach (var item in plan)
        {
            var page = item.Page;
            if (page.StampTransparency is null)
            { item.Reset.Next = transparencyStates; transparencyStates = item.Reset; transparencyStateCount++; page.StampTransparency = item.Reset; }
            if (page.Stamps is null) { stampedPageCount++; if (page.HasScale) scaledStampedPageCount++; }
            page.Stamps = item.Head; page.LastStamp = item.Tail; page.StampCount = item.Count; page.ShapedStampCommands = item.ExtraCommands;
            page.UsesTransparency = true; page.EditGeneration = item.Generation; lifetimeContentBytes += item.Bytes;
        }
    }
}
