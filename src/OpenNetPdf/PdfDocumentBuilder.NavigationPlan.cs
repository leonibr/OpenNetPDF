namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private NavigationBookmark[] savedNavigationBookmarks = [];
    private NavigationLink[] savedNavigationLinks = [];
    private PdfPageLabelRange[] savedNavigationLabelRanges = [];
    private int savedNavigationVisibleCount;
    private long navigationPlanStorage;
    private StructureSavePlan? savedStructurePlan;
    private struct NavigationPlanFrame
    { internal NavigationBookmark[]? Items; internal int Next; internal NavigationBookmark? Owner; }

    private bool HasNavigation => navigationNames.Length != 0 || navigationBookmarks.Length != 0
        || navigationLabels.Length != 0 || navigationLinks is not null || annotationOwnerActive || authoredStructure is not null;

    private int NumberNavigationInventory(int nextObject, int firstPatternFormObject, Action<long> charge, string operation)
    {
        ReleaseNavigationPlan();
        navigationNamesObject = navigationLabelsObject = navigationOutlineObject = 0;
        if (!HasNavigation) return nextObject;
        var capacity = Math.Min(NavigationDepthLimit, NavigationNodeLimit);
        NavigationPlanFrame[]? frames = null; NavigationBookmark[]? temporary = null;
        var scratch = ImportArrayStorage(capacity, 24);
        Reserve(scratch); charge(capacity); frames = new NavigationPlanFrame[capacity];
        try
        {
            var maximum = checked((int)navigationBookmarkNodes);
            var temporaryStorage = ImportArrayStorage(maximum, IntPtr.Size);
            Reserve(temporaryStorage); charge(maximum); temporary = new NavigationBookmark[maximum];
            navigationNamesObject = navigationNames.Length == 0 ? 0 : checked(nextObject++);
            navigationLabelsObject = navigationLabels.Length == 0 ? 0 : checked(nextObject++);
            navigationOutlineObject = navigationBookmarks.Length == 0 ? 0 : checked(nextObject++);
            var count = 0; var depth = 0; frames[0].Items = navigationBookmarks;
            while (depth >= 0)
            {
                charge(1); ref var frame = ref frames[depth];
                if (frame.Next == frame.Items!.Length)
                {
                    var visible = frame.Items.Length;
                    foreach (var child in frame.Items) { charge(1); if (child.Expanded) visible = checked(visible + child.VisibleDescendants); }
                    if (frame.Owner is { } owner) owner.VisibleDescendants = visible; else savedNavigationVisibleCount = visible;
                    frame = default; depth--; continue;
                }
                var item = frame.Items[frame.Next++]; item.Object = checked(nextObject++);
                item.ParentObject = frame.Owner?.Object ?? navigationOutlineObject;
                temporary[count++] = item; item.VisibleDescendants = 0;
                if (item.Children.Length == 0) continue;
                if (++depth >= frames.Length) throw ContentLimit("MaxNavigationDepth", operation);
                frames[depth] = new() { Items = item.Children, Owner = item };
            }
            Reserve(ImportArrayStorage(count, IntPtr.Size)); charge(count); savedNavigationBookmarks = new NavigationBookmark[count];
            for (var i = 0; i < count; i++) { charge(1); savedNavigationBookmarks[i] = temporary[i]; }
            LinkSiblings(navigationBookmarks);
            foreach (var item in savedNavigationBookmarks) { charge(1); LinkSiblings(item.Children); }
            charge(temporary.Length); Array.Clear(temporary); temporary = null; Release(temporaryStorage);

            var links = 0;
            for (var page = navigationLinks; page is not null; page = page.Next)
            { charge(1); if (page.Page.Index >= 0) links = checked(links + page.Links.Length); }
            Reserve(ImportArrayStorage(links, IntPtr.Size)); charge(links); savedNavigationLinks = new NavigationLink[links]; var linkAt = 0;
            for (var page = navigationLinks; page is not null; page = page.Next)
            {
                charge(1); if (page.Page.Index < 0) continue;
                foreach (var link in page.Links) { charge(1); link.Object = checked(nextObject++); savedNavigationLinks[linkAt++] = link; }
            }
            if (navigationLabelsObject != 0)
            {
                Reserve(ImportArrayStorage(pageCount, IntPtr.Size)); charge(pageCount);
                var rangeBuffer = new PdfPageLabelRange[pageCount]; var ranges = 0;
                PdfPageLabelStyle previousStyle = default; string previousPrefix = ""; long previousNumber = 0;
                try
                {
                    for (var i = 0; i < pageCount; i++)
                    {
                        charge(1); var label = NavigationLabelFor(pages[i], charge);
                        var style = label?.Style ?? PdfPageLabelStyle.Decimal; var prefix = label?.Prefix ?? ""; var number = label?.Number ?? i + 1L;
                        var same = i != 0 && style == previousStyle && NavigationTextEquals(prefix, previousPrefix, charge)
                            && (style == PdfPageLabelStyle.None || previousNumber < long.MaxValue && number == previousNumber + 1);
                        if (!same) { Reserve(96); rangeBuffer[ranges++] = new(i, style, prefix, number); }
                        previousStyle = style; previousPrefix = prefix; previousNumber = number;
                    }
                    Reserve(ImportArrayStorage(ranges, IntPtr.Size)); charge(ranges); savedNavigationLabelRanges = new PdfPageLabelRange[ranges];
                    for (var i = 0; i < ranges; i++) { charge(1); savedNavigationLabelRanges[i] = rangeBuffer[i]; }
                }
                finally { charge(rangeBuffer.Length); Array.Clear(rangeBuffer); rangeBuffer = null!; Release(ImportArrayStorage(pageCount, IntPtr.Size)); }
            }
            var nativeNodes = checked(navigationNodes - navigationLabelNodes + navigationLabels.Length + savedNavigationLabelRanges.Length
                + (navigationNamesObject == 0 ? 0 : 1) + (navigationLabelsObject == 0 ? 0 : 1) + (navigationOutlineObject == 0 ? 0 : 1));
            RequireCapacity(NavigationNodeLimit, nativeNodes, "MaxNavigationNodes", operation);
            long meaningStorage = 0;
            try
            {
                var meaning = CreateStructureRoleMeaningValidator(StructureResourceLimits.From(options), authoredStructure?.RoleMap ?? [], n => { Reserve(n); meaningStorage = checked(meaningStorage + n); }, charge, () => charge(1), operation);
                savedStructurePlan = StageStructureSave(nextObject, page => checked(3 + ResolvePage(page)), firstPatternFormObject, Reserve, charge, Release, () => charge(1), operation, meaning);
                if (savedStructurePlan is { } structure) { PreflightStructureObjects(structure, charge); nextObject = structure.NextObject; }
            }
            finally { Release(meaningStorage); }
            RequireCapacity(options.MaxIndirectObjects, (long)nextObject - 1, "MaxIndirectObjects", operation); return nextObject;
        }
        finally
        {
            if (temporary is not null) Array.Clear(temporary); temporary = null;
            if (frames is not null) Array.Clear(frames); frames = null; Release(scratch);
        }
        void Reserve(long bytes)
        { charge(1); RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, bytes, "MaxAccountedStorageBytes", operation); liveStorage += bytes; navigationPlanStorage = checked(navigationPlanStorage + bytes); }
        void Release(long bytes) { liveStorage -= bytes; navigationPlanStorage -= bytes; }
        void LinkSiblings(NavigationBookmark[] items)
        { for (var i = 0; i < items.Length; i++) { charge(1); items[i].PreviousObject = i == 0 ? 0 : items[i - 1].Object; items[i].NextObject = i + 1 == items.Length ? 0 : items[i + 1].Object; } }
    }

    private void ReleaseNavigationPlan()
    {
        savedStructurePlan?.Clear(); savedStructurePlan = null;
        savedNavigationBookmarks = []; savedNavigationLinks = []; savedNavigationLabelRanges = [];
        savedNavigationVisibleCount = 0; liveStorage -= navigationPlanStorage; navigationPlanStorage = 0;
    }

    private void EmitNavigationCatalog(TextFragment emit, Action<long> charge)
    {
        EmitStructureCatalog(savedStructurePlan, emit, charge, record: true);
        EmitFormCatalog(emit, charge);
        if (navigationNamesObject == 0 && attachmentTreeObject == 0
            && navigationLabelsObject == 0 && navigationOutlineObject == 0) return;
        Span<char> buffer = stackalloc char[128]; charge(buffer.Length);
        if (navigationNamesObject != 0 || attachmentTreeObject != 0)
        {
            var n = Append(buffer, 0, " /Names <<");
            if (navigationNamesObject != 0)
            { n = Append(buffer, n, " /Dests "); n = AppendLinearizationObjectReference(buffer, n, navigationNamesObject); }
            if (attachmentTreeObject != 0)
            { n = Append(buffer, n, " /EmbeddedFiles "); n = AppendLinearizationObjectReference(buffer, n, attachmentTreeObject); }
            n = Append(buffer, n, " >>"); emit(buffer[..n]);
        }
        if (navigationLabelsObject != 0) { var n = Append(buffer, 0, " /PageLabels "); n = AppendLinearizationObjectReference(buffer, n, navigationLabelsObject); emit(buffer[..n]); }
        if (navigationOutlineObject != 0) { var n = Append(buffer, 0, " /Outlines "); n = AppendLinearizationObjectReference(buffer, n, navigationOutlineObject); emit(buffer[..n]); }
    }
    private async ValueTask WriteNavigationCatalogAsync(BlankAsyncWriter writer)
    {
        await WriteStructureCatalogAsync(savedStructurePlan, writer).ConfigureAwait(false);
        await WriteFormCatalogAsync(writer).ConfigureAwait(false);
        writer.ChargeGeometry(128);
        if (navigationNamesObject != 0 || attachmentTreeObject != 0)
        {
            var n = Append(writer.Characters!, 0, " /Names <<");
            if (navigationNamesObject != 0)
            { n = Append(writer.Characters!, n, " /Dests "); n = AppendLinearizationObjectReference(writer.Characters!, n, navigationNamesObject); }
            if (attachmentTreeObject != 0)
            { n = Append(writer.Characters!, n, " /EmbeddedFiles "); n = AppendLinearizationObjectReference(writer.Characters!, n, attachmentTreeObject); }
            n = Append(writer.Characters!, n, " >>");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
        }
        if (navigationLabelsObject != 0) { var n = Append(writer.Characters!, 0, " /PageLabels "); n = AppendLinearizationObjectReference(writer.Characters!, n, navigationLabelsObject); await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false); }
        if (navigationOutlineObject != 0) { var n = Append(writer.Characters!, 0, " /Outlines "); n = AppendLinearizationObjectReference(writer.Characters!, n, navigationOutlineObject); await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false); }
    }
    private void EmitNavigationPageLinks(Page page, TextFragment emit, Action<long> charge)
    {
        EmitStructurePage(savedStructurePlan, page, emit, charge);
        var entry = NavigationLinksFor(page, charge); if ((entry is null || entry.Links.Length == 0) && !HasPageAnnotations(page)) return;
        emit(" /Annots [ ");
        EmitOrderedFormAnnotations(page, emit, charge); emit("]");
    }
    private async ValueTask WriteNavigationPageLinksAsync(Page page, BlankAsyncWriter writer)
    {
        await WriteStructurePageAsync(savedStructurePlan, page, writer).ConfigureAwait(false);
        var entry = NavigationLinksFor(page, writer.ChargeGeometry); if ((entry is null || entry.Links.Length == 0) && !HasPageAnnotations(page)) return;
        await WriteAsyncLiteral(writer, " /Annots [ ").ConfigureAwait(false);
        await WriteOrderedFormAnnotationsAsync(page, writer).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, "]").ConfigureAwait(false);
    }
}
