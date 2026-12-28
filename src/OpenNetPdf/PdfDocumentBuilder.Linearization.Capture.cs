namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private enum LinearizationObjectKind { Ordinary, Catalog, PageTree, Page, Content, Info }
    private sealed class LinearizationNumberSlot(long offset, int target, bool header, bool optional)
    {
        internal readonly long Offset = offset;
        internal int Target = target;
        internal readonly bool Header = header, Optional = optional;
        internal int Width => Optional ? 15 : 10;
        internal LinearizationNumberSlot? Next;
    }
    private sealed class LinearizationObject(int original, long offset)
    {
        internal readonly int Original = original;
        internal readonly long Offset = offset;
        internal long Length, OutputOffset;
        internal int Number, Page = -1, Uses, FirstPage = -1, VisitedPage = -1, ContentOrder = int.MaxValue,
            ContentPage = int.MaxValue, SharedIdentifier = -1;
        internal LinearizationObjectKind Kind;
        internal bool CatalogFront;
        internal ulong HintFamilies;
        internal int HintFamily = -1;
        internal bool AnnotationRoot;
        internal byte WalkNumerator;
        internal int HintReferenceIndex;
        internal int OutlineOrder = -1;
        internal LinearizationNumberSlot? Slots, LastSlot;
        internal LinearizationNumberSlot? Anchor;
    }
    private sealed record LinearizationContentMark(int Target, int Page, int Order, LinearizationContentMark? Next);
    private sealed record LinearizationFamilySeed(string Key, int Target, LinearizationFamilySeed? Next);
    private sealed class LinearizationCapture : IDisposable
    {
        internal readonly PdfLinearizationBudget Budget;
        internal readonly PdfDocumentBuilder Owner;
        internal readonly LinearizationObject?[] Objects;
        internal readonly int[] PageObjects;
        internal readonly PdfLinearizationSpool Spool;
        internal readonly int OriginalSlots;
        private long held, references;
        private int count;
        private LinearizationObject? current;
        private LinearizationContentMark? contentMarks;
        private bool frozen;
        internal int ObjectCount => count;
        internal LinearizationFamilySeed? Families { get; private set; }
        internal LinearizationProtection? Protection;
        internal void OwnMetadata(long bytes)
        { Budget.Reserve(bytes, wipe: true); held = checked(held + bytes); }
        internal void Family(string key, int target)
        {
            if (target == 0) return;
            Budget.Work(1); _ = Require(target);
            Budget.Reserve(64); held += 64;
            Families = new(key, target, Families);
        }

        internal LinearizationCapture(PdfDocumentBuilder owner, PdfLinearizationBudget budget, PdfLinearizationSpool spool, int originalSlots, int pageCount)
        {
            Owner = owner; Budget = budget; Spool = spool; OriginalSlots = originalSlots;
            if (pageCount <= 0 || pageCount > budget.Settings.Pages) throw budget.Limit("MaxLinearizationPages");
            if (originalSlots <= 0 || originalSlots > Array.MaxLength - pageCount)
                throw budget.Limit("MaxLinearizationObjects");
            if (originalSlots - 1 > budget.Settings.Objects) throw budget.Limit("MaxLinearizationObjects");
            long bytes = checked(384L + 8L * (originalSlots + pageCount) + 4L * pageCount);
            budget.Reserve(bytes, wipe: true); held = bytes;
            try
            {
                budget.Work(originalSlots + 2L * pageCount);
                Objects = new LinearizationObject?[originalSlots + pageCount]; PageObjects = new int[pageCount];
            }
            catch { budget.Release(held); held = 0; throw; }
        }

        internal LinearizationObject Require(int original)
        {
            Budget.Work(1);
            if ((uint)original >= Objects.Length || Objects[original] is not { } value)
                throw new InvalidOperationException("A typed output reference has no retained object producer.");
            return value;
        }
        internal void Begin(int original, long offset)
        {
            if (frozen) throw new InvalidOperationException("Linearized staging is frozen.");
            End(offset);
            if (original <= 0 || original >= Objects.Length || Objects[original] is not null)
                throw new InvalidOperationException("A typed output object was staged twice or outside its map.");
            if (count == Budget.Settings.Objects) throw Budget.Limit("MaxLinearizationObjects");
            if (offset != Spool.Position) throw new InvalidOperationException("Typed object boundary is not at its producer position.");
            Budget.Reserve(192); held += 192; Budget.Work(1);
            current = new LinearizationObject(original, offset); Objects[original] = current; count++;
            Number(original, offset, header: true);
        }
        internal void Number(int target, long offset, bool header = false, bool optional = false)
        {
            if (frozen || current is null) throw new InvalidOperationException("A typed number requires an active object producer.");
            if (offset < Spool.Position || current.LastSlot is { } prior && offset < prior.Offset + prior.Width)
                throw new InvalidOperationException("Typed number slots overlap or do not match their producer.");
            if (!header)
            {
                if (references == Budget.Settings.References) throw Budget.Limit("MaxLinearizationReferences");
                references++;
            }
            Budget.Reserve(64); held += 64; Budget.Work(1);
            var slot = new LinearizationNumberSlot(offset, target, header, optional);
            if (current.LastSlot is null) current.Slots = slot; else current.LastSlot.Next = slot;
            current.LastSlot = slot;
            if (optional)
            {
                if (current.Anchor is not null) throw new InvalidOperationException("A page has multiple anchor slots.");
                current.Anchor = slot;
            }
        }
        internal void End(long offset)
        {
            if (current is null) return;
            if (offset != Spool.Position || offset <= current.Offset
                || current.LastSlot is { } last && last.Offset + last.Width > offset)
                throw new InvalidOperationException("Invalid typed object extent.");
            current.Length = offset - current.Offset; current = null;
        }
        internal void DefinePage(int pageIndex, int original)
        {
            if ((uint)pageIndex >= PageObjects.Length || PageObjects[pageIndex] != 0)
                throw new InvalidOperationException("A page output identity was assigned twice.");
            var node = Require(original); node.Kind = LinearizationObjectKind.Page; node.Page = pageIndex;
            PageObjects[pageIndex] = original;
        }
        internal void Content(int original, int page, int order)
        {
            var node = Require(original);
            if (node.Kind is not LinearizationObjectKind.Ordinary and not LinearizationObjectKind.Content)
                throw new InvalidOperationException("A content stream has a conflicting typed role.");
            node.Kind = LinearizationObjectKind.Content;
            if (page < node.ContentPage) { node.ContentPage = page; node.ContentOrder = order; }
            else if (page == node.ContentPage) node.ContentOrder = Math.Min(node.ContentOrder, order);
        }
        internal void MarkContent(int original, int page, int order)
        {
            Budget.Reserve(48); held += 48; Budget.Work(1);
            contentMarks = new(original, page, order, contentMarks);
        }
        internal void ApplyContentMarks()
        {
            for (var mark = contentMarks; mark is not null; mark = mark.Next)
            { Budget.Work(1); Content(mark.Target, mark.Page, mark.Order); }
        }
        internal void Freeze()
        {
            End(Spool.Position);
            foreach (var node in Objects)
            {
                Budget.Work(1); if (node is null) continue;
                for (var slot = node.Slots; slot is not null; slot = slot.Next)
                { Budget.Work(1); if (!slot.Optional || slot.Target != 0) _ = Require(slot.Target); }
            }
            foreach (int page in PageObjects) { Budget.Work(1); if (page == 0) throw new InvalidOperationException("A staged page is missing."); }
            frozen = true;
        }
        public void Dispose()
        {
            if (held == 0) return;
            foreach (var node in Objects)
            {
                if (node is null) continue;
                node.Slots = node.LastSlot = node.Anchor = null;
            }
            Array.Clear(Objects); Array.Clear(PageObjects); current = null; contentMarks = null; Families = null; Protection = null;
            Budget.Release(held); held = 0;
        }
    }
}
