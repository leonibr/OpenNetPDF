namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void EmitLinearizationPage(int pageIndex, int contentNumber, int scaleNumber,
        int firstCopied, SavedFont[]? fonts, SavedImage[]? images, long[] offsets,
        Func<long> position, TextFragment emit, Action<long> charge, CopiedEmitFrame[] frames, Span<char> workspace)
    {
        var page = pages[pageIndex]; var capture = saveLinearizationCapture!;
        EmitLinearizationObjectStart(pageIndex + 3, offsets, position, emit, charge);
        capture.DefinePage(pageIndex, pageIndex + 3);
        emit("<< /Type /Page /Parent "); EmitLinearizationReference(2, position, emit, charge); emit(" 0 R ");
        emit(workspace[..AppendPageGeometry(workspace, 0, page, charge, this, position())]);
        int objectBase = page.Copied is { } copied ? CopiedObjectBase(copied.Batch, firstCopied, charge) : 0;
        if (page.Geometry?.ImportedTransparencyGroup is { } group)
        { emit(" /Group "); EmitCopiedValue(group, objectBase, emit, charge, frames); }
        bool scoped = UsePatternPageScope(page);
        emit(" /Resources ");
        if (scoped) EmitPatternScopePageResources(page, fonts, emit, charge, frames, record: true);
        else EmitStampResources(page, fonts, images, objectBase, emit, charge, frames, "Save");
        emit(" /Contents ["); capture.Number(0, position(), optional: true); emit("               ");
        int order = 0;
        if (scaleNumber != 0) Content(scaleNumber);
        if (!scoped && page.Copied is { } source)
        {
            var contents = CopiedContentsRoot(source.Contents, charge);
            if (contents.Kind == CopiedPdfKind.Array)
                foreach (var value in contents.Items) { charge(1); Copied(value); }
            else if (contents.Kind != CopiedPdfKind.Null) Copied(contents);
        }
        if (!scoped && contentNumber != 0) Content(contentNumber);
        if (scaleNumber != 0) Content(scaleNumber + 1);
        emit("]"); EmitNavigationPageLinks(page, emit, charge); emit(" >>\nendobj\n");

        void Content(int number)
        {
            number = optimizationPlan?.Canonical(number) ?? number;
            capture.MarkContent(number, pageIndex, order++);
            EmitLinearizationReference(number, position, emit, charge); emit(" 0 R ");
        }
        void Copied(CopiedPdfValue value)
        {
            if (value.Kind == CopiedPdfKind.Reference)
            {
                int number = CopiedOutputNumber(value.Target!, objectBase);
                capture.MarkContent(number, pageIndex, order++);
            }
            EmitCopiedValue(value, objectBase, emit, charge, frames); emit(" ");
        }
    }

    private async ValueTask WriteLinearizationPageAsync(BlankAsyncWriter writer, int pageIndex,
        int contentNumber, int scaleNumber, int firstCopied, SavedFont[] fonts, SavedImage[] images,
        long[] offsets, CopiedEmitFrame[] frames)
    {
        var page = pages[pageIndex]; var capture = saveLinearizationCapture!;
        await WriteLinearizationObjectStartAsync(writer, offsets, pageIndex + 3).ConfigureAwait(false);
        capture.DefinePage(pageIndex, pageIndex + 3);
        await WriteAsyncLiteral(writer, "<< /Type /Page /Parent ").ConfigureAwait(false);
        await WriteLinearizationReferenceAsync(writer, 2).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, " 0 R ").ConfigureAwait(false);
        int length = AppendPageGeometry(writer.Characters!, 0, page, writer.ChargeGeometry, this, writer.BytesWritten);
        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        int objectBase = page.Copied is { } copied ? CopiedObjectBase(copied.Batch, firstCopied, writer.ChargeGeometry) : 0;
        if (page.Geometry?.ImportedTransparencyGroup is { } group)
        {
            await WriteAsyncLiteral(writer, " /Group ").ConfigureAwait(false);
            await WriteCopiedValueAsync(writer, group, objectBase, frames, writer.ChargeGeometry).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " /Resources ").ConfigureAwait(false);
        bool scoped = UsePatternPageScope(page);
        if (scoped) await WritePatternScopePageResourcesAsync(writer, page, fonts, frames).ConfigureAwait(false);
        else await WriteStampResourcesAsync(writer, page, fonts, images, objectBase, frames).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, " /Contents [").ConfigureAwait(false);
        capture.Number(0, writer.BytesWritten, optional: true);
        await WriteAsyncLiteral(writer, "               ").ConfigureAwait(false);
        int order = 0;
        if (scaleNumber != 0) await Content(scaleNumber).ConfigureAwait(false);
        if (!scoped && page.Copied is { } source)
        {
            var contents = CopiedContentsRoot(source.Contents, writer.ChargeGeometry);
            if (contents.Kind == CopiedPdfKind.Array)
                foreach (var value in contents.Items) { writer.ChargeGeometry(1); await Copied(value).ConfigureAwait(false); }
            else if (contents.Kind != CopiedPdfKind.Null) await Copied(contents).ConfigureAwait(false);
        }
        if (!scoped && contentNumber != 0) await Content(contentNumber).ConfigureAwait(false);
        if (scaleNumber != 0) await Content(scaleNumber + 1).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, "]").ConfigureAwait(false);
        await WriteNavigationPageLinksAsync(page, writer).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, " >>\nendobj\n").ConfigureAwait(false);

        async ValueTask Content(int number)
        {
            number = optimizationPlan?.Canonical(number) ?? number;
            capture.MarkContent(number, pageIndex, order++);
            await WriteLinearizationReferenceAsync(writer, number).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 R ").ConfigureAwait(false);
        }
        async ValueTask Copied(CopiedPdfValue value)
        {
            if (value.Kind == CopiedPdfKind.Reference)
            {
                int number = CopiedOutputNumber(value.Target!, objectBase);
                capture.MarkContent(number, pageIndex, order++);
            }
            await WriteCopiedValueAsync(writer, value, objectBase, frames, writer.ChargeGeometry).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
        }
    }

    private void DescribeLinearizationObjects(LinearizationCapture capture)
    {
        capture.Require(1).Kind = LinearizationObjectKind.Catalog;
        capture.Require(2).Kind = LinearizationObjectKind.PageTree;
        if (saveEncryption is not null) capture.Require(saveEncryptionObject).CatalogFront = true;
        if (documentInfo is not null) capture.Require(pageCount + 3).Kind = LinearizationObjectKind.Info;
        capture.ApplyContentMarks();
        capture.Family("O", navigationOutlineObject);
        DescribeLinearizationOutlineOrder(capture);
        capture.Family("E", navigationNamesObject);
        capture.Family("E", attachmentTreeObject);
        capture.Family("L", navigationLabelsObject);
        capture.Family("C", savedStructurePlan?.RootObject ?? 0);
        capture.Family("OC", optionalOutputRoot);
        capture.Family("Portfolio", portfolioObject);
        capture.Family("XMP", xmpObject);
        for (var intent = outputIntents; intent is not null; intent = intent.Next)
        {
            capture.Budget.Work(1);
            if (intent.Native is { Kind: CopiedPdfKind.Reference, Target: { } target })
                capture.Family("OutputIntent", CopiedOutputNumber(target, 0));
            else if (intent.Profile is { } profile) capture.Family("OutputIntent", profile.Object);
        }
        if (NativeFormBatch?.FormRoot?.Target is { } form)
        {
            capture.Require(CopiedOutputNumber(form, 0)).CatalogFront = true;
            capture.Family("V", CopiedOutputNumber(form, 0));
            var dictionary = CopiedDereference(form.Value, capture.Budget.Work);
            foreach (var entry in dictionary.Entries)
            {
                capture.Budget.Work(1);
                if (!CopiedKey(entry.Name, "Fields", capture.Budget.Work)) continue;
                if (entry.Value.Kind == CopiedPdfKind.Reference)
                    capture.Family("V", CopiedOutputNumber(entry.Value.Target!, 0));
                else if (entry.Value.Kind == CopiedPdfKind.Array)
                    foreach (var field in entry.Value.Items)
                    {
                        capture.Budget.Work(1);
                        if (field.Kind == CopiedPdfKind.Reference) capture.Family("V", CopiedOutputNumber(field.Target!, 0));
                    }
            }
        }
        foreach (var attachment in savedAttachments)
        {
            capture.Budget.Work(1);
            capture.Family("B", attachment.PayloadObject);
        }
        foreach (var attachment in savedNativeAttachments)
        {
            capture.Budget.Work(1);
            if (attachment.Object.Stream is not null) capture.Family("B", attachment.Object.SaveObject);
        }
        capture.Budget.Reserve(256);
        try
        {
            Action<OwnedFormWidget?, NavigationLink?, OwnedAnnotation?> annotationRoot = (widget, link, annotation) =>
            {
                capture.Budget.Work(1);
                int number = annotation is not null ? CopiedOutputNumber(annotation.Native, 0)
                    : widget is not null ? CopiedOutputNumber(widget.Native, 0) : link!.Object;
                capture.Require(number).AnnotationRoot = true;
            };
            foreach (var page in pages.AsSpan(0, pageCount))
            {
                capture.Budget.Work(1);
                VisitFormAnnotationOrder(page, formLifecycle?.Parts ?? [], annotationRoot, capture.Budget.Work);
            }
        }
        finally { capture.Budget.Release(256); }
    }

    private void DescribeLinearizationOutlineOrder(LinearizationCapture capture)
    {
        if (navigationOutlineObject == 0) return;
        var budget = capture.Budget;
        long storage = checked(192L + 8L * savedNavigationBookmarks.Length + 24L * budget.Settings.Depth);
        budget.Reserve(storage, wipe: true);
        NavigationBookmark[][]? deferred = null; NavigationPlanFrame[]? stack = null;
        try
        {
            budget.Work(savedNavigationBookmarks.Length + budget.Settings.Depth);
            deferred = new NavigationBookmark[savedNavigationBookmarks.Length][];
            stack = new NavigationPlanFrame[budget.Settings.Depth];
            int order = 0, deferredCount = 0;
            capture.Require(navigationOutlineObject).OutlineOrder = order++;
            Walk(navigationBookmarks, skipClosed: true);
            // Annex F.3.10: after visible preorder, each skipped subtree is
            // emitted in its complete all-open preorder before the next one.
            for (int i = 0; i < deferredCount; i++) { budget.Work(1); Walk(deferred[i], skipClosed: false); }

            void Walk(NavigationBookmark[] roots, bool skipClosed)
            {
                int depth = 0; stack[0] = new() { Items = roots };
                while (depth >= 0)
                {
                    budget.Work(1); ref var frame = ref stack[depth];
                    if (frame.Next == frame.Items!.Length) { frame = default; depth--; continue; }
                    var item = frame.Items[frame.Next++];
                    capture.Require(item.Object).OutlineOrder = order++;
                    if (item.Children.Length == 0) continue;
                    if (skipClosed && !item.Expanded) { deferred[deferredCount++] = item.Children; continue; }
                    if (depth + 1 >= stack.Length) throw budget.Limit("MaxLinearizationDepth");
                    stack[++depth] = new() { Items = item.Children };
                }
            }
        }
        finally
        {
            if (deferred is not null) Array.Clear(deferred);
            if (stack is not null) Array.Clear(stack);
            budget.Release(storage);
        }
    }
}
