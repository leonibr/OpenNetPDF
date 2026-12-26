using System.Diagnostics;

namespace OpenNetPdf;

public enum PdfPageResizeMode { BoxOnly = 0, ScaleContent = 1 }

public sealed partial class PdfDocumentBuilder
{
    private int ResolvePage(object identity)
    {
        if (identity is not Page page || page.Index < 0 || page.Index >= pageCount
            || !ReferenceEquals(pages[page.Index], page))
            throw new InvalidOperationException("The page has been removed from this builder.");
        return page.Index;
    }

    private void EditBoundary(string operation, CancellationToken token, long started,
        ref long work, long amount = 1)
    {
        CheckBoundary(token, started, options.Deadline, operation);
        ChargeWork(amount, ref work, operation);
    }

    private Page PageAt(int pageIndex)
    {
        if ((uint)pageIndex >= (uint)pageCount) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        return pages[pageIndex];
    }

    public void ReorderPages(IReadOnlyList<int> pageIndexes, CancellationToken cancellationToken = default)
    {
        const string operation = "ReorderPages";
        EnterOperation(access: AuthorizationAccess.Assembly);
        var started = Stopwatch.GetTimestamp();
        long work = 0, reserved = 0;
        try
        {
            ThrowIfDisposed(); EditBoundary(operation, cancellationToken, started, ref work);
            ArgumentNullException.ThrowIfNull(pageIndexes);
            if (pageIndexes.Count != pageCount)
                throw new ArgumentException("An exact permutation of the current pages is required.", nameof(pageIndexes));
            if (pageCount == 0) return;
            var inventoryStorage = ImportArrayStorage(pageCount, 8);
            var scratchStorage = ImportArrayStorage(pageCount, 1);
            var needed = checked(inventoryStorage + scratchStorage);
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, needed, "MaxAccountedStorageBytes", operation);
            EditBoundary(operation, cancellationToken, started, ref work, pageCount * 2L);
            liveStorage += needed; reserved = needed;
            var candidate = new Page[pageCount];
            var seen = new bool[pageCount];
            for (var i = 0; i < pageCount; i++)
            {
                EditBoundary(operation, cancellationToken, started, ref work, 2);
                var index = pageIndexes[i];
                if ((uint)index >= (uint)pageCount || seen[index])
                    throw new ArgumentException("An exact permutation of the current pages is required.", nameof(pageIndexes));
                seen[index] = true;
                candidate[i] = pages[index];
            }
            EditBoundary(operation, cancellationToken, started, ref work, pageCount);
            FormLifecycle? formPlan=formLifecycle is null?null:StageFormLifecycle(formLifecycle.Parts,candidate,ReserveForms,amount=>EditBoundary(operation,cancellationToken,started,ref work,amount),operation);
            // No user callbacks or fallible work remain in this publication section.
            if(formPlan is not null){PublishFormLifecycle(formPlan);reserved-=formPlan.Storage;}
            for (var i = 0; i < pageCount; i++) candidate[i].Index = i;
            pages = candidate;
            InvalidateStructurePageIndices();
            liveStorage -= pageInventoryStorage;
            pageInventoryStorage = inventoryStorage;
            reserved -= inventoryStorage;
        }
        finally { liveStorage -= reserved; ExitOperation(); }
        void ReserveForms(long amount){RequireCapacity(options.MaxAccountedStorageBytes-liveStorage,amount,"MaxAccountedStorageBytes",operation);EditBoundary(operation,cancellationToken,started,ref work);liveStorage+=amount;reserved+=amount;}
    }

    public PdfPageBuilder InsertPage(int pageIndex, PdfPageSize size, CancellationToken cancellationToken = default)
    {
        const string operation = "InsertPage";
        EnterOperation(access: AuthorizationAccess.Assembly);
        var started = Stopwatch.GetTimestamp();
        long work = 0, reserved = 0;
        try
        {
            ThrowIfDisposed(); EditBoundary(operation, cancellationToken, started, ref work);
            if ((uint)pageIndex > (uint)pageCount) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            ArgumentNullException.ThrowIfNull(size);
            ValidateDimension(size.Width, nameof(size.Width));
            ValidateDimension(size.Height, nameof(size.Height));
            var count = (long)pageCount + 1;
            RequireCapacity(Math.Min(options.MaxPages, Array.MaxLength), count, "MaxPages", operation);
            RequireCapacity(options.MaxIndirectObjects, 2L + count + (documentInfo is null ? 0 : 1)
                + contentPageCount + usedFontObjectCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount,
                "MaxIndirectObjects", operation);
            var storage = ImportArrayStorage((int)count, 8);
            var needed = checked(storage + PageStorage);
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, needed, "MaxAccountedStorageBytes", operation);
            EditBoundary(operation, cancellationToken, started, ref work, count);
            liveStorage += needed; reserved = needed;
            var candidate = new Page[(int)count];
            var page = new Page((int)size.Width, (int)size.Height);
            var handle = new PdfPageBuilder(this, page);
            for (var i = 0; i < count; i++)
            {
                EditBoundary(operation, cancellationToken, started, ref work);
                candidate[i] = i == pageIndex ? page : pages[i < pageIndex ? i : i - 1];
            }
            EditBoundary(operation, cancellationToken, started, ref work, count);
            FormLifecycle? formPlan=formLifecycle is null?null:StageFormLifecycle(formLifecycle.Parts,candidate,ReserveForms,amount=>EditBoundary(operation,cancellationToken,started,ref work,amount),operation);
            if(formPlan is not null){PublishFormLifecycle(formPlan);reserved-=formPlan.Storage;}
            for (var i = 0; i < count; i++) candidate[i].Index = i;
            pages = candidate; pageCount = (int)count;
            InvalidateStructureAuthoringClaim();
            liveStorage -= pageInventoryStorage; pageInventoryStorage = storage;
            reserved = 0;
            return handle;
        }
        finally { liveStorage -= reserved; ExitOperation(); }
        void ReserveForms(long amount){RequireCapacity(options.MaxAccountedStorageBytes-liveStorage,amount,"MaxAccountedStorageBytes",operation);EditBoundary(operation,cancellationToken,started,ref work);liveStorage+=amount;reserved+=amount;}
    }

    public void SetPageRotation(int pageIndex, int degrees, CancellationToken cancellationToken = default)
    {
        const string operation = "SetPageRotation";
        EnterOperation(access: AuthorizationAccess.Assembly); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); EditBoundary(operation, cancellationToken, started, ref work);
            var page = PageAt(pageIndex);
            if (degrees % 90 != 0) throw new ArgumentOutOfRangeException(nameof(degrees));
            var rotation = ((degrees % 360) + 360) % 360;
            PublishGeometry(page, null, rotation, false, operation, cancellationToken, started, ref work);
        }
        finally { ExitOperation(); }
    }

    public void SetPageCropBox(int pageIndex, PdfPageBox? cropBox, CancellationToken cancellationToken = default)
    {
        const string operation = "SetPageCropBox";
        EnterOperation(access: AuthorizationAccess.Assembly); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); EditBoundary(operation, cancellationToken, started, ref work);
            var page = PageAt(pageIndex);
            var media = page.Geometry?.MediaBox;
            var left = media?.Left ?? 0; var bottom = media?.Bottom ?? 0;
            var right = media?.Right ?? page.Width; var top = media?.Top ?? page.Height;
            if (cropBox is { } box && (!PageScale.ValidBox(box) || box.Left < left || box.Bottom < bottom
                || box.Right > right || box.Top > top))
                throw new ArgumentOutOfRangeException(nameof(cropBox));
            PublishGeometry(page, cropBox, 0, true, operation, cancellationToken, started, ref work);
        }
        finally { ExitOperation(); }
    }

    /// <summary>Sets or clears the explicit trim and bleed boxes on a page.</summary>
    /// <remarks>The boxes are in PDF user space and must fit inside the current crop box.
    /// When both are supplied, the bleed box must contain the trim box.</remarks>
    public void SetPagePrintBoxes(int pageIndex, PdfPageBox? trimBox, PdfPageBox? bleedBox,
        CancellationToken cancellationToken = default)
    {
        const string operation = "SetPagePrintBoxes";
        EnterOperation(access: AuthorizationAccess.Assembly);
        var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); EditBoundary(operation, cancellationToken, started, ref work);
            var page = PageAt(pageIndex);
            var crop = page.Geometry?.CropBox ?? new(0, 0, page.Width, page.Height);
            if (bleedBox is { } bleed && (!PageScale.ValidBox(bleed) || !Contains(crop, bleed)))
                throw new ArgumentOutOfRangeException(nameof(bleedBox));
            if (trimBox is { } trim && (!PageScale.ValidBox(trim) || !Contains(bleedBox ?? crop, trim)))
                throw new ArgumentOutOfRangeException(nameof(trimBox));
            PublishGeometry(page, null, 0, false, operation, cancellationToken, started, ref work, new(trimBox, bleedBox));
        }
        finally { ExitOperation(); }

        static bool Contains(PdfPageBox outer, PdfPageBox inner) => inner.Left >= outer.Left
            && inner.Bottom >= outer.Bottom && inner.Right <= outer.Right && inner.Top <= outer.Top;
    }

    private readonly record struct PrintBoxes(PdfPageBox? Trim, PdfPageBox? Bleed);

    private void PublishGeometry(Page page, PdfPageBox? cropBox, int rotation, bool changeCrop,
        string operation, CancellationToken token, long started, ref long work, PrintBoxes? print = null)
    {
        const long storage = 768;
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
        EditBoundary(operation, token, started, ref work, 32);
        liveStorage += storage;
        var committed = false;
        long revisionWork=work;
        try
        {
            var old = page.Geometry;
            var next = new PdfPageGeometry(old?.MediaBox ?? new(0, 0, page.Width, page.Height),
                changeCrop ? (cropBox is null ? null : new(cropBox.Left, cropBox.Bottom, cropBox.Right, cropBox.Top)) : old?.ExplicitCropBox,
                changeCrop || print.HasValue ? old?.Rotation ?? 0 : rotation,
                print.HasValue ? print.Value.Bleed : old?.ExplicitBleedBox,
                print.HasValue ? print.Value.Trim : old?.ExplicitTrimBox,
                old?.ExplicitArtBox)
            {
                CompatibilityReport = old?.CompatibilityReport,
                ImportedTransparencyGroup = old?.ImportedTransparencyGroup,
                SourceTransparencyGroup = old?.SourceTransparencyGroup
            };
            bool changed = !Equals(old?.ExplicitCropBox, next.ExplicitCropBox) || (old?.Rotation ?? 0) != next.Rotation
                || !Equals(old?.ExplicitBleedBox, next.ExplicitBleedBox) || !Equals(old?.ExplicitTrimBox, next.ExplicitTrimBox);
            using var revisions=StageStructureAttributeRevisionScope(RevisionWork,RevisionCheck,operation,
                node=>changed&&StructureAttributeNodeTouchesPage(node,page,RevisionWork));
            work=revisionWork;
            EditBoundary(operation, token, started, ref work);
            page.Geometry = next;
            if (old is null) geometryPageCount++; else liveStorage -= storage;
            committed = true;
            revisions?.Apply();
        }
        finally { work=Math.Max(work,revisionWork);if (!committed) liveStorage -= storage; }
        void RevisionCheck()=>CheckBoundary(token,started,options.Deadline,operation);
        void RevisionWork(long amount)=>EditBoundary(operation,token,started,ref revisionWork,amount);
    }
}
