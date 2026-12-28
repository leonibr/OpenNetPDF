namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct AnnotationRectangleResize(CopiedPdfObject? Target,
        CopiedPdfValue? Value, CopiedPdfValue? Output);

    private readonly record struct AnnotationLinkResize(NavigationLink? Target,CopiedPdfValue? Native);

    private sealed class AnnotationResizePlan
    {
        internal long Storage;
        internal Page? Page;
        internal AnnotationSlot[] Slots = [];
        internal AnnotationRectangleResize[] Replacements = [];
        internal AnnotationLinkResize[] Links = [];

        // Staging charges these loops; publication has no callbacks or allocations.
        internal void Apply()
        {
            foreach (var item in Replacements)
            {
                if (item.Target is not { } target) continue;
                target.Value = item.Value!; target.FormOutputValue = item.Output;
            }
            foreach(var link in Links)if(link.Target is { } target)target.Native=link.Native;
            Page!.AnnotationOrder = Slots;
        }

        // Storage belongs to the enclosing resize reservation, not this holder.
        internal void Clear() { Page = null; Slots = []; Replacements = []; Links = []; }
    }

    private AnnotationResizePlan StageAnnotationResize(Page page, PageScale scale,
        Action<long> work, Action<long> reserve, Action<long> release, string operation)
    {
        using var borrowed = PatternOperation.Borrow(this, operation, work, reserve, release, () => work(1));
        var c = new AnnotationCandidate(this, borrowed);
        c.Reserve(256); var plan = new AnnotationResizePlan { Page = page };
        try
        {
            var old = CurrentAnnotationSlots(c, page);
            plan.Slots = c.Array<AnnotationSlot>(old.Length, IntPtr.Size);
            plan.Replacements = c.Array<AnnotationRectangleResize>(old.Length, 24);
            plan.Links=c.Array<AnnotationLinkResize>(old.Length,16);
            for (int i = 0; i < old.Length; i++)
            {
                c.Work(); var slot = old[i]; plan.Slots[i] = slot;
                if (slot.Annotation is not { } owned)
                {
                    if (!scale.IsIdentity) GuardNonNote(slot);
                    if(slot.Link is { } link)
                    {var changed=StageAnnotationLinkResize(c,page,old,i,scale);c.Reserve(128);plan.Slots[i]=new(link,null,null,changed.Info);plan.Links[i]=new(link,changed.Native);}
                    continue; // Link/widget geometry has its own owner.
                }
                if (!scale.IsIdentity && (owned.Info.Flags & (PdfAnnotationFlags.Locked | PdfAnnotationFlags.LockedContents)) != 0)
                    throw new InvalidOperationException("Locked annotation geometry cannot be resized.");
                if (!scale.IsIdentity && (owned.Info.Flags & PdfAnnotationFlags.ToggleNoView) != 0) throw c.Unsupported();
                var quads=AnnotationMarkupMetadata.Quads(owned.Info);
                if(quads is not null||owned.Info is PdfInkAnnotationInfo or PdfLineAnnotationInfo or PdfSquareAnnotationInfo or PdfPolygonAnnotationInfo or PdfPolyLineAnnotationInfo or PdfStampAnnotationInfo or PdfCircleAnnotationInfo)
                {
                    if(!scale.IsIdentity&&(owned.Info.Flags&(PdfAnnotationFlags.NoZoom|PdfAnnotationFlags.NoRotate))!=0)throw c.Unsupported();
                    var changed=ResizePaintedMarkupAnnotation(c,owned,owned.Info,quads,scale,i);
                    plan.Slots[i]=new(slot.Link,slot.Widget,changed.Owner,slot.Source);
                    plan.Replacements[i]=new(owned.Native,changed.Body,changed.Output);continue;
                }
                if (owned.Info is not PdfTextAnnotationInfo and not PdfPopupAnnotationInfo) throw c.Unsupported();
                var box = FixedViewBox(owned.Info.Rectangle);
                var rectangle = c.Rectangle(box);
                var body = AnnotationReplaceEntry(c, owned.Native.Value, "Rect", rectangle);
                var output = owned.Native.FormOutputValue is { } existing
                    ? AnnotationReplaceEntry(c, existing, "Rect", rectangle) : null;
                // Common record + with copy, typed projection, owned reference and slot.
                c.Node(); c.Reserve(1280);
                var common = AnnotationCommon(owned.Info, i) with { Rectangle = box };
                var info = AnnotationSnapshots.WithCommon(owned.Info, common);
                var next = new OwnedAnnotation(owned.Batch, owned.Native, info, owned.Optional, owned.InertOptionalContent);
                plan.Slots[i] = new(slot.Link, slot.Widget, next, slot.Source);
                plan.Replacements[i] = new(owned.Native, body, output);
            }
            // Count rewritten metadata against all surviving pages, and combine
            // their AP executions with the page's actual new frame commands.
            c.Reserve(512);c.Work(32);var framed=page with{Scale=page.Scale.Then(scale)};
            long futureCommands=PageCommandCount(framed);
            using(var quota=PatternOperation.Borrow(this,operation,c.Work,c.Reserve,c.Release,borrowed.Check))
                MeasureAnnotationCandidate(new(this,quota),page,plan.Slots,valueResolver:CandidateValue,linkResolver:CandidateLink,
                    commandBaseline:owner=>ReferenceEquals(owner,page)?futureCommands:PageCommandCount(owner));
            c.Work(checked(1L + 2L*old.Length)); borrowed.Check();
            plan.Storage = c.Storage; borrowed.Commit(); return plan;
        }
        catch { plan.Clear(); throw; }

        CopiedPdfValue? CandidateLink(NavigationLink target)
        {foreach(var item in plan.Links){c.Work();if(ReferenceEquals(item.Target,target))return item.Native;}return target.Native;}

        CopiedPdfValue CandidateValue(CopiedPdfObject target)
        {
            foreach(var replacement in plan.Replacements)
            {c.Work();if(ReferenceEquals(replacement.Target,target))return replacement.Value!;}
            return target.Value;
        }

        void GuardNonNote(AnnotationSlot slot)
        {
            c.Work(); PdfAnnotationFlags flags;
            if (slot.Source is { } source) flags = source.Flags;
            else
            {
                var dictionary = slot.Widget is { } widget ? widget.FormOutputValue ?? widget.Value : Resolve(slot.Link?.Native);
                var value = dictionary is null ? null : Entry(dictionary, "F");
                if (value is null) flags = 0;
                else
                {
                    double number = Number(value);
                    if (!double.IsFinite(number) || number < 0 || number > 1023 || number != Math.Truncate(number)) throw c.Unsupported();
                    flags = (PdfAnnotationFlags)(uint)number;
                }
            }
            if ((flags & (PdfAnnotationFlags.Locked | PdfAnnotationFlags.LockedContents)) != 0)
                throw new InvalidOperationException("Locked annotation geometry cannot be resized.");
            if ((flags & (PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate | PdfAnnotationFlags.ToggleNoView)) != 0)
                throw slot.Widget is not null
                    ? new PdfException("UnsupportedFeature", operation, featureId: "PDF-041")
                    : c.Unsupported();

        }

        double Number(CopiedPdfValue value)
        {
            c.Work(); if (value is null || value.Kind != CopiedPdfKind.Number) throw c.Unsupported();
            double number = value.Integer is { } integer ? integer : value.Real;
            if (!double.IsFinite(number)) throw c.Unsupported(); return number;
        }

        CopiedPdfValue? Entry(CopiedPdfValue dictionary, string key)
        {
            c.Work(checked(8L * dictionary.Entries.Length + 1));
            return Resolve(FormEntry(dictionary, key));
        }

        CopiedPdfValue? Resolve(CopiedPdfValue? value)
        {
            int depth = 0;
            while (value?.Kind == CopiedPdfKind.Reference)
            {
                c.Work(); if (++depth > options.MaxAnnotationDepth) throw ContentLimit("MaxAnnotationDepth", operation);
                value = value.Target?.Value ?? throw c.Unsupported();
            }
            return value?.Kind == CopiedPdfKind.Null ? null : value;
        }

        PdfPageBox FixedViewBox(PdfPageBox old)
        {
            c.Work(24); c.Point(4);
            if (!double.IsFinite(scale.X) || !double.IsFinite(scale.Y) || scale.X <= 0 || scale.Y <= 0
                || !double.IsFinite(scale.TranslateX) || !double.IsFinite(scale.TranslateY)) throw c.Unsupported();
            if (!Valid(old.Left, old.Bottom, old.Right, old.Top)) throw c.Unsupported();
            double left = scale.X * old.Left + scale.TranslateX;
            double top = scale.Y * old.Top + scale.TranslateY;
            double right = left + (old.Right - old.Left);
            double bottom = top - (old.Top - old.Bottom);
            if (!Valid(left, bottom, right, top)) throw c.Unsupported();
            c.Reserve(128); return new(left, bottom, right, top);
        }

        static bool Valid(double left, double bottom, double right, double top) =>
            double.IsFinite(left) && double.IsFinite(bottom) && double.IsFinite(right) && double.IsFinite(top)
            && left >= -1_000_000 && bottom >= -1_000_000 && right <= 1_000_000 && top <= 1_000_000
            && right > left && top > bottom;
    }
}
