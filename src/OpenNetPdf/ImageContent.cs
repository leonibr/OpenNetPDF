using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class ImageUse(PdfImage image, int id)
    {
        internal readonly PdfImage Image = image;
        internal int Id = id;
        internal ImageUse? Next;
    }
    private sealed class PageImage(ImageUse use, string? resourceKey = null)
    {
        internal readonly ImageUse Use = use;
        internal readonly string? ResourceKey = resourceKey;
        internal PageImage? Next;
        internal int NativeOccurrences;
        internal bool PreserveUnused;
    }
    private ImageUse? usedImages, lastUsedImage;
    private int usedImageCount, usedImageObjectCount;

    internal void AppendImage(object identity, PdfImage image, decimal x, decimal y, decimal width, decimal height, CancellationToken token)
    {
        EnterOperation("DrawImage", AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed();
            var surface = ResolveDrawingSurface(identity); RequireColoredSurface(surface);
            ArgumentNullException.ThrowIfNull(image);
            if (!ReferenceEquals(image.Owner, this)) throw new ArgumentException("Image belongs to a different builder.", nameof(image));
            RequireStructureObjectPlacement(surface,image,Charge,"DrawImage");
            Validate(x, nameof(x), false); Validate(y, nameof(y), false);
            Validate(width, nameof(width), true); Validate(height, nameof(height), true);
            Charge(1);
            var content = surface.Content;
            if (content?.HasPath == true) throw new InvalidOperationException("Image placement requires a terminated path.");
            if ((content?.Depth ?? 0) + (surface is Page page ? PageOriginalWrapperDepth(page) : 0) >= options.MaxGraphicsStateDepth) throw ImageLimit("MaxGraphicsStateDepth");
            if (DrawingCommandCount(surface) + 4 > options.MaxContentCommandsPerPage) throw ImageLimit("MaxContentCommandsPerPage");
            ImageUse? use = null;
            for (var entry = usedImages; entry is not null; entry = entry.Next)
            { Charge(1); if (ReferenceEquals(entry.Image, image)) { use = entry; break; } }
            PageImage? lastPage = null; PageImage? existingMembership = null; var pageHasImage = false;
            for (var entry = surface.Images; entry is not null; entry = entry.Next)
            { Charge(1); lastPage = entry; if (ReferenceEquals(entry.Use.Image, image)) { pageHasImage = true; existingMembership = entry; } }
            var newGlobal = use is null; var newPage = !pageHasImage;
            var needsChunk = content?.Last is null || content.Last.Count == 32;
            var objects = 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount
                + (content is null ? 1 : 0) + usedFontObjectCount + usedImageObjectCount + (newGlobal ? image.ObjectCount : 0) + copiedObjectCount + ScaleObjectCount;
            if (objects > options.MaxIndirectObjects) throw ImageLimit("MaxIndirectObjects");
            var reservation = (content is null ? 512 : 0) + (needsChunk ? 8192 : 0) + (newGlobal ? 256 : 0) + (newPage ? 512 : 0);
            Charge(1);
            if (reservation > options.MaxAccountedStorageBytes - liveStorage) throw ImageLimit("MaxAccountedStorageBytes");
            liveStorage += reservation;
            ImageUse? nextUse = null; PageImage? pageUse = null; PageContent? next = null; CommandChunk? chunk = null;
            var committed = false;
            try
            {
                Charge(1); nextUse = use ?? new ImageUse(image, usedImageCount + 1);
                var key = newPage && surface is Page copiedPage && copiedPage.Copied is not null ? UniqueTransparencyResourceKey(copiedPage, "XObject", "Im", nextUse.Id, Charge)
                    : newPage && surface is PatternDefinition ? PatternImageKey(surface, Charge) : existingMembership?.ResourceKey;
                pageUse = newPage ? new PageImage(nextUse, key) : null;
                next = content ?? new PageContent(); chunk = needsChunk ? new CommandChunk() : next.Last!;
                Charge(1);
                var candidate = new VectorCommand(VectorOperator.Image, x, y, default, width, height, 0, 0, Image: nextUse, ResourceKey: key);
                candidate = PreparePatternCommand(surface, candidate, Charge, "DrawImage");
                AdmitAuthoredPatternAppend(surface, candidate, Charge, "DrawImage");
                using var revisions=StageStructureContentRevision(surface,Charge,()=>CheckBoundary(token,started,options.Deadline,"DrawImage"),"DrawImage");
                chunk.Commands[chunk.Count] = candidate;
                chunk.Count++;
                if (needsChunk) { if (next.Last is null) next.First = chunk; else next.Last.Next = chunk; next.Last = chunk; }
                next.Count++; next.NativeExtraCommands += 3;
                next.MaximumDepth = Math.Max(next.MaximumDepth, next.Depth + 1); // Image placement emits q/cm/Do/Q.
                if (newGlobal) { if (lastUsedImage is null) usedImages = nextUse; else lastUsedImage.Next = nextUse; lastUsedImage = nextUse; usedImageCount++; usedImageObjectCount += image.ObjectCount; }
                if (newPage) { if (lastPage is null) surface.Images = pageUse; else lastPage.Next = pageUse; }
                if (content is null && surface is Page) contentPageCount++;
                surface.Content = next; CommitPatternCellData(surface, candidate);
                revisions?.Apply();
                if (image.ColorSpaceIdentity is not null) transparencyPageDeclared = true;
                committed = true;
            }
            finally
            {
                nextUse = null; pageUse = null; next = null; chunk = null;
                if (!committed) liveStorage -= reservation;
            }
        }
        finally { ExitOperation(); }

        void Charge(long amount)
        {
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) >= options.Deadline) throw ImageLimit("Deadline");
            if (amount > options.MaxWorkPerOperation - work) throw ImageLimit("MaxWorkPerOperation");
            if (amount > options.MaxLifetimeWork - lifetimeWork) throw ImageLimit("MaxLifetimeWork");
            work = checked(work + amount); lifetimeWork = checked(lifetimeWork + amount);
        }
        PdfException ImageLimit(string name) => new("ResourceLimitExceeded", "DrawImage", name, "PDF-080");
        static void Validate(decimal value, string name, bool positive)
        {
            if ((positive && value <= 0) || value < -1_000_000m || value > 1_000_000m || decimal.Round(value, 6) != value)
                throw new ArgumentOutOfRangeException(name);
        }
    }
}
