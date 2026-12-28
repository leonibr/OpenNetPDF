namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private PdfImage[] StageUnusedImageEditAliases(Page[] candidate, Action<long> charge,
        Action<long> reserve, out int count,CopiedPdfObject[]? painted=null,int paintedCount=0)
    {
        reserve(ImportArrayStorage(images.Length, IntPtr.Size)); charge(images.Length);
        var unused = new PdfImage[images.Length]; count = 0;
        foreach (var image in images)
        {
            charge(1);
            if (image.ContentEditSource is null) continue;
            bool found = painted is not null&&AnnotationClosureUsesImage(painted,paintedCount,image,charge);
            foreach (var page in candidate)
            {
                charge(1);
                for (var entry = page.Images; entry is not null; entry = entry.Next)
                {
                    charge(1);
                    if (ReferenceEquals(entry.Use.Image, image)) { found = true; break; }
                }
                if (found) break;
            }
            // Completed groups and patterns remain registered independently of
            // page removal. Their copied-on-write image memberships are owners
            // just like page memberships, including groups used by soft masks.
            for (var group = transparencyGroups; !found && group is not null; group = group.Next)
            {
                charge(1);
                for (var entry = group.Images; entry is not null; entry = entry.Next)
                { charge(1); if (ReferenceEquals(entry.Use.Image, image)) { found = true; break; } }
            }
            for (var pattern = patterns; !found && pattern is not null; pattern = pattern.Next)
            {
                charge(1);
                for (var entry = pattern.Images; entry is not null; entry = entry.Next)
                { charge(1); if (ReferenceEquals(entry.Use.Image, image)) { found = true; break; } }
            }
            if (!found) unused[count++] = image;
        }
        return unused;
    }

    private PdfImage[] StageImageEditRegistrations(PdfImage[] unused, int unusedCount,
        Action<long> charge, Action<long> reserve, out long storage)
    {
        int count = images.Length - unusedCount;
        storage = count == 0 ? 0 : ArrayStorage(count, IntPtr.Size);
        reserve(storage); charge(count);
        PdfImage[] retained = count == 0 ? [] : new PdfImage[count]; int at = 0;
        foreach (var image in images)
        {
            bool remove = false;
            for (int i = 0; i < unusedCount; i++)
            { charge(1); if (ReferenceEquals(image, unused[i])) { remove = true; break; } }
            if (!remove) { charge(1); retained[at++] = image; }
        }
        if (at != count) throw new InvalidOperationException("Private image registration inventory mismatch.");
        return retained;
    }
}
