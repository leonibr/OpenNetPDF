namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class StructureObjectBinding(object target, PdfStructureObjectKind kind, AuthoredStructureNode owner)
    {
        internal object Target=target;
        internal readonly PdfStructureObjectKind Kind=kind;
        internal readonly AuthoredStructureNode Owner=owner;
        internal StructureObjectBinding? Next;
    }
    private sealed class AuthoredStructureObjectItem(Page page,StructureObjectBinding binding):AuthoredStructureItem
    { internal readonly Page Page=page;internal readonly StructureObjectBinding Binding=binding; }

    public void AssociateStructureAnnotation(PdfStructureElement element,int pageIndex,int annotationIndex,CancellationToken cancellationToken=default)
    {
        using var operation=PatternOperation.Begin(this,nameof(AssociateStructureAnnotation),cancellationToken, AuthorizationAccess.General | AuthorizationAccess.Annotation);
        ArgumentNullException.ThrowIfNull(element);
        var page=PageAt(pageIndex);var c=new AnnotationCandidate(this,operation);var slots=CurrentAnnotationSlots(c,page);
        if((uint)annotationIndex>=(uint)slots.Length)throw new ArgumentOutOfRangeException(nameof(annotationIndex));
        var slot=slots[annotationIndex];
        var info=SnapshotAnnotation(c,slots,annotationIndex);
        if((info.Flags&(PdfAnnotationFlags.Locked|PdfAnnotationFlags.LockedContents))!=0)throw new InvalidOperationException("A locked annotation cannot acquire a new structure association.");
        object target;string role;
        if(slot.Link is { } link){target=link.StructureIdentity??link;role="Link";}
        else if(slot.Widget is { } widget){target=widget;role="Form";}
        else if(slot.Annotation is { } annotation)
        {
            if(annotation.Info is PdfPopupAnnotationInfo)throw StructureBoundary(operation.Name,"I46-object-popup-authoring");
            target=annotation.Native;role="Annot";
        }
        else throw new ArgumentException("The annotation is not live.",nameof(annotationIndex));
        operation.Reserve(96);StageAndPublishStructureObject(operation,element,target,PdfStructureObjectKind.Annotation,[page],role);
    }

    public void AssociateStructureImage(PdfStructureElement element,PdfImage image,IReadOnlyList<int> pageIndexes,CancellationToken cancellationToken=default)
    {
        using var operation=PatternOperation.Begin(this,nameof(AssociateStructureImage),cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(image);
        bool registered=false;foreach(var owned in images){operation.Charge(1);if(ReferenceEquals(owned,image))registered=true;}
        if(!ReferenceEquals(image.Owner,this)||!registered)throw new ArgumentException("The image is not registered with this builder.",nameof(image));
        AssociateRenderedStructureObject(operation,element,image,PdfStructureObjectKind.ImageXObject,pageIndexes);
    }
    public void AssociateStructureTransparencyGroup(PdfStructureElement element,PdfTransparencyGroup group,IReadOnlyList<int> pageIndexes,CancellationToken cancellationToken=default)
    {
        using var operation=PatternOperation.Begin(this,nameof(AssociateStructureTransparencyGroup),cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        var target=RequireGroup(group);
        AssociateRenderedStructureObject(operation,element,target,PdfStructureObjectKind.FormXObject,pageIndexes);
    }
    private void AssociateRenderedStructureObject(PatternOperation operation,PdfStructureElement element,object target,PdfStructureObjectKind kind,IReadOnlyList<int> pageIndexes)
    {
        ArgumentNullException.ThrowIfNull(pageIndexes);
        int count=pageIndexes.Count;
        if(count<=0)throw new ArgumentException("At least one rendering page is required.",nameof(pageIndexes));
        RequireCapacity(Math.Min(options.MaxPages,Array.MaxLength),count,"MaxPages",operation.Name);
        operation.Reserve(ImportArrayStorage(count,IntPtr.Size));var selected=new Page[count];
        for(int i=0;i<selected.Length;i++)
        {
            operation.Charge(1);int p=pageIndexes[i];if((uint)p>=(uint)pageCount)throw new ArgumentOutOfRangeException(nameof(pageIndexes));selected[i]=pages[p];
            for(int j=0;j<i;j++){operation.Charge(1);if(ReferenceEquals(selected[j],selected[i]))throw new ArgumentException("Rendering pages must be distinct.",nameof(pageIndexes));}
        }
        var rendered=CollectStructureRenderingPages(target,operation);
        if(rendered.Nonordinary)throw StructureBoundary(operation.Name,"I46-object-rendering-domain");
        if(rendered.Overlap)throw StructureBoundary(operation.Name,"I46-object-overlap");
        if(rendered.Pages.Length!=selected.Length)throw new ArgumentException("Pages must cover the object's complete rendering domain.",nameof(pageIndexes));
        foreach(var page in selected){bool found=false;foreach(var actual in rendered.Pages){operation.Charge(1);if(ReferenceEquals(actual,page))found=true;}if(!found)throw new ArgumentException("Pages must cover the object's complete rendering domain.",nameof(pageIndexes));}
        StageAndPublishStructureObject(operation,element,target,kind,selected,"Figure");
    }
    private void StageAndPublishStructureObject(PatternOperation operation,PdfStructureElement element,object target,PdfStructureObjectKind kind,Page[] pages,string role)
    {
        ArgumentNullException.ThrowIfNull(element);
        if(!ReferenceEquals(element.Owner,this)||element.Identity is not AuthoredStructureNode node||!ReferenceEquals(node.State,authoredStructure))throw new ArgumentException("The element is not live in this builder.",nameof(element));
        if(node.Metadata.ResolvedRole!=role)throw new ArgumentException("The element role does not match the target kind.",nameof(element));
        var state=node.State;
        RequireNoWholeObjectOverlap(target,operation);
        for(var binding=state.FirstObject;binding is not null;binding=binding.Next){operation.Charge(1);if(ReferenceEquals(binding.Target,target))throw new InvalidOperationException("This object already has a structure association.");}
        if(role is "Annot" or "Form" or "Link")
            for(var child=node.FirstChild;child is not null;child=child.Next)
            {
                operation.Charge(1);
                if(role!="Form"&&child is AuthoredStructureObjectItem)throw new InvalidOperationException("This element already contains an incompatible child.");
                if(role=="Form"&&(!IsAdmittedAuthoredMultiWidgetField(operation,target,out var incomingPart,out int incomingField)
                    ||child is not AuthoredStructureObjectItem existingItem
                    ||existingItem.Binding.Target is not CopiedPdfObject existingWidget
                    ||!IsAdmittedAuthoredMultiWidgetField(operation,existingWidget,out var existingPart,out int existingField)
                    ||!ReferenceEquals(incomingPart,existingPart)||incomingField!=existingField
                    ||!ReferenceEquals(existingItem.Binding.Owner,node)))
                    throw new InvalidOperationException("A Form element can contain only widgets from one admitted builder-authored field.");
            }
        if(role=="Form"&&node.FirstChild is not null)
        {
            bool admitted=IsAdmittedAuthoredMultiWidgetField(operation,target,out var formPart,out int formField);
            bool pageMatches=false;
            if(admitted&&pages.Length==1)foreach(var widget in formPart.Widgets)
            {operation.Charge(1);if(widget.Field==formField&&ReferenceEquals(widget.Native,target)&&ReferenceEquals(widget.Page,pages[0]))pageMatches=true;}
            if(!admitted||!pageMatches)
                throw new InvalidOperationException("A multi-widget Form element requires widgets from one admitted builder-authored field.");
        }
        long items=checked(state.ContentItems+pages.Length),parents=checked(state.ParentTreeEntries+2),nodes=checked(state.Nodes+6L*pages.Length+2);
        RequireCapacity(options.MaxStructureContentItems,items,"MaxStructureContentItems",operation.Name);
        RequireCapacity(options.MaxStructureParentTreeEntries,parents,"MaxStructureParentTreeEntries",operation.Name);
        RequireCapacity(options.MaxStructureNodes,nodes,"MaxStructureNodes",operation.Name);
        operation.Reserve(256+ImportArrayStorage(pages.Length,96));var owned=new StructureObjectBinding(target,kind,node);var staged=new AuthoredStructureObjectItem[pages.Length];
        for(int i=0;i<staged.Length;i++){operation.Charge(1);staged[i]=new(pages[i],owned);}
        var revisions=StageStructureAttributeRevisions(operation,node,nodes);
        operation.Commit();
        if(state.LastObject is null)state.FirstObject=owned;else state.LastObject.Next=owned;state.LastObject=owned;
        foreach(var item in staged){if(node.LastChild is null)node.FirstChild=item;else node.LastChild.Next=item;node.LastChild=item;}
        state.ContentItems=items;state.ParentTreeEntries=parents;state.Nodes=nodes;revisions?.Apply();InvalidateStructureAuthoringClaim();
    }
    private bool IsAdmittedAuthoredMultiWidgetField(PatternOperation operation,object target,out OwnedFormPart part,out int field)
    {
        foreach(var candidate in formLifecycle?.Parts??[])
        {
            operation.Charge(1);
            if(!candidate.Batch.AuthoredForm)continue;
            foreach(var widget in candidate.Widgets)
            {
                operation.Charge(1);
                if(!ReferenceEquals(widget.Native,target))continue;
                if(widget.Field<0||widget.Field>=candidate.Snapshot.Fields.Count)break;
                var info=candidate.Snapshot.Fields[widget.Field];
                if(info.Widgets.Count<2||info is not (PdfTextFieldInfo or PdfCheckBoxFieldInfo or PdfRadioFieldInfo))break;
                part=candidate;field=widget.Field;return true;
            }
        }
        part=null!;field=-1;return false;
    }
    private int StructureAnnotationIndex(AnnotationCandidate c,Page page,object target)
    {
        var slots=CurrentAnnotationSlots(c,page);
        for(int i=0;i<slots.Length;i++){c.Work();var s=slots[i];if(s.Link is { } link && ReferenceEquals(link.StructureIdentity??link,target)||ReferenceEquals(s.Widget,target)||ReferenceEquals(s.Annotation?.Native,target))return i;}
        throw new InvalidOperationException("The associated annotation lost its page owner.");
    }
}
