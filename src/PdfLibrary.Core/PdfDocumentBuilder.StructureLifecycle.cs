namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private bool HasStructureContent(Page page, Action<long> work)
    {
        for (var node = authoredStructure?.FirstElement; node is not null; node = node.NextElement)
            for (var child = node.FirstChild; child is not null; child = child.Next)
            { work(1); if (child is AuthoredStructureMarkedItem marked && ReferenceEquals(marked.Page, page)) return true; }
        return false;
    }

    private bool HasStructureObjectContent(Page page,Action<long> work)
    {for(var node=authoredStructure?.FirstElement;node is not null;node=node.NextElement)for(var child=node.FirstChild;child is not null;child=child.Next){work(1);if(child is AuthoredStructureObjectItem item&&ReferenceEquals(item.Page,page))return true;}return false;}

    private PdfException StructureBoundary(string operation, string boundary)
    { var error = new PdfException("UnsupportedFeature", operation, featureId: "PDF-055"); error.Data["PdfLibrary.UnsupportedBoundary"] = boundary; return error; }

    private void RequireStructurePageRemoval(Page page, Action<long> work, string operation)
    {
        for (var node = authoredStructure?.FirstElement; node is not null; node = node.NextElement)
        { work(1); if (ReferenceEquals(node.StoredPage, page)) throw StructureBoundary(operation, "I46-structure-page-removal"); }
        for(var node=authoredStructure?.FirstElement;node is not null;node=node.NextElement)
            for(var item=node.FirstChild;item is not null;item=item.Next){work(1);if(item is AuthoredStructureObjectItem obj&&ReferenceEquals(obj.Page,page))throw StructureBoundary(operation,"I46-structure-page-removal");}
        if (HasStructureContent(page, work)) throw StructureBoundary(operation, "I46-structure-page-removal");
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next) work(1);
    }

    private void PublishStructurePageRemoval(Page page)
    {
        if (authoredStructure is not { } state) return;
        AuthoredStructurePage? previous = null;
        for (var scope = state.FirstPage; scope is not null; scope = scope.Next)
        {
            if (!ReferenceEquals(scope.Page, page)) { previous = scope; continue; }
            if (previous is null) state.FirstPage = scope.Next; else previous.Next = scope.Next;
            if (ReferenceEquals(state.LastPage, scope)) state.LastPage = previous;
            if (scope.HasParentKey) state.ParentTreeEntries -= 1L + scope.NextMcid;
            scope.Next = null; break;
        }
        state.Snapshot = null;
    }

    private void RequireStructureStreamLocation(Page page, bool framed, bool patterns, Action<long> work, string operation)
    {
        if(!framed||!patterns)return;
        for(var node=authoredStructure?.FirstElement;node is not null;node=node.NextElement)
            for(var item=node.FirstChild;item is not null;item=item.Next)
            {work(1);if(item is AuthoredStructureMarkedItem {Stream:null} marked&&ReferenceEquals(marked.Page,page))throw StructureBoundary(operation,"I46-structure-stream-relocation");}
    }

    private void RequireStructurePatternAddition(Action<long> work, string operation)
    { for (int p = 0; p < pageCount; p++) { work(1); RequireStructureStreamLocation(pages[p], pages[p].HasFrame, true, work, operation); } }
}
