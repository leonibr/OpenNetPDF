namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class AssociatedObjectRemovalPlan(
        AuthoredStructureState state,StructureObjectBinding binding,StructureObjectBinding? previousBinding,
        AuthoredStructureNode owner,AuthoredStructureItem item,AuthoredStructureItem? previousItem,
        long proposedNodes,AuthoredStructurePage? appearanceScope=null,
        AuthoredStructurePage? previousAppearanceScope=null,AuthoredStructureItem? appearanceItem=null,
        AuthoredStructureItem? previousAppearanceItem=null,bool objectBeforeAppearance=false)
    {
        internal AuthoredStructureNode Owner=>owner;
        internal long ProposedNodes=>proposedNodes;
        internal void Apply(PdfDocumentBuilder builder,PatternOperation operation,StructureAttributeRevisionScope? revisions)
        {
            if(previousBinding is null)state.FirstObject=binding.Next;else previousBinding.Next=binding.Next;
            if(ReferenceEquals(state.LastObject,binding))state.LastObject=previousBinding;
            binding.Next=null;
            if(appearanceScope is not null&&objectBeforeAppearance)RemoveAppearanceItem();
            RemoveObjectItem();
            state.Nodes-=8;state.ContentItems--;state.ParentTreeEntries-=2;
            builder.liveStorage-=256+ImportArrayStorage(1,96);
            if(appearanceScope is not null)
            {
                if(!objectBeforeAppearance)RemoveAppearanceItem();
                state.Nodes-=5;state.ContentItems--;state.ParentTreeEntries-=2;
                builder.liveStorage-=480;
            }
            state.Snapshot=null;revisions?.Apply();
            operation.Release(96);

            void RemoveObjectItem()
            {
                if(previousItem is null)owner.FirstChild=item.Next;else previousItem.Next=item.Next;
                if(ReferenceEquals(owner.LastChild,item))owner.LastChild=previousItem;
                item.Next=null;
            }
            void RemoveAppearanceItem()
            {
                if(previousAppearanceItem is null)owner.FirstChild=appearanceItem!.Next;
                else previousAppearanceItem.Next=appearanceItem!.Next;
                if(ReferenceEquals(owner.LastChild,appearanceItem))owner.LastChild=previousAppearanceItem;
                appearanceItem.Next=null;
                if(previousAppearanceScope is null)state.FirstPage=appearanceScope!.Next;
                else previousAppearanceScope.Next=appearanceScope!.Next;
                if(ReferenceEquals(state.LastPage,appearanceScope))state.LastPage=previousAppearanceScope;
                appearanceScope.Next=null;
            }
        }
    }

    private sealed class AssociatedFormRemovalPlan(PdfDocumentBuilder builder,AssociatedObjectRemovalPlan[] removals,
        AuthoredStructureNode[] owners,long proposedNodes,long scratchStorage,
        AuthoredStructureState? appearanceState=null,AuthoredStructureNode? appearanceOwner=null,
        AuthoredStructurePage[]? appearanceScopes=null,AuthoredStructureItem[]? appearanceItems=null)
    {
        internal StructureAttributeRevisionScope? StageRevisions(PatternOperation operation)
            =>owners.Length==0?null:builder.StageStructureAttributeRevisionScope(operation.Charge,operation.Check,
                operation.Name,node=>
                {
                    foreach(var owner in owners){operation.Charge(1);if(ReferenceEquals(owner,node))return true;}
                    return false;
                },proposedNodes);

        internal void Apply(PdfDocumentBuilder builder,PatternOperation operation,
            StructureAttributeRevisionScope? revisions)
        {
            for(int i=removals.Length-1;i>=0;i--)removals[i].Apply(builder,operation,null);
            if(appearanceScopes is {Length:>0})
            {
                var state=appearanceState!;var owner=appearanceOwner!;
                for(int i=0;i<appearanceItems!.Length;i++)
                {
                    var target=appearanceItems[i];AuthoredStructureItem? previous=null;
                    for(var item=owner.FirstChild;item is not null;)
                    {
                        var next=item.Next;
                        if(ReferenceEquals(item,target))
                        {
                            if(previous is null)owner.FirstChild=next;else previous.Next=next;
                            if(ReferenceEquals(owner.LastChild,item))owner.LastChild=previous;
                            item.Next=null;break;
                        }
                        previous=item;item=next;
                    }
                    var scope=appearanceScopes[i];AuthoredStructurePage? previousScope=null;
                    for(var current=state.FirstPage;current is not null;)
                    {
                        var next=current.Next;
                        if(ReferenceEquals(current,scope))
                        {
                            if(previousScope is null)state.FirstPage=next;else previousScope.Next=next;
                            if(ReferenceEquals(state.LastPage,current))state.LastPage=previousScope;
                            current.Next=null;break;
                        }
                        previousScope=current;current=next;
                    }
                    state.Nodes-=5;state.ContentItems--;state.ParentTreeEntries-=2;
                    builder.liveStorage-=480;
                }
                state.Snapshot=null;
            }
            revisions?.Apply();
            operation.Release(scratchStorage);
        }
    }

    private sealed class AssociatedFormReplacementPlan(PdfDocumentBuilder builder,StructureObjectBinding[] bindings,
        CopiedPdfObject[] targets,long scratchStorage,AuthoredStructureState? appearanceState=null,
        AuthoredStructurePage[]? appearanceScopes=null,AuthoredStructureNode? appearanceOwner=null,
        AuthoredStructureItem[]? appearanceItems=null,
        long proposedNodes=0,long proposedContentItems=0,long proposedParentTreeEntries=0)
    {
        internal void Apply(PatternOperation operation)
        {
            for(int i=0;i<bindings.Length;i++)
                bindings[i].Target=targets[i];
            if(appearanceScopes is { Length: > 0 } scopes)
            {
                var state=appearanceState!;
                var owner=appearanceOwner!;
                var items=appearanceItems!;
                foreach(var item in items)
                {
                    AuthoredStructureItem? previous=null;
                    for(var current=owner.FirstChild;current is not null&&!ReferenceEquals(current,item);current=current.Next)
                        previous=current;
                    if(previous is null)owner.FirstChild=item.Next;else previous.Next=item.Next;
                    if(ReferenceEquals(owner.LastChild,item))owner.LastChild=previous;
                    item.Next=null;
                }
                foreach(var scope in scopes)
                {
                    AuthoredStructurePage? previous=null;
                    for(var current=state.FirstPage;current is not null&&!ReferenceEquals(current,scope);current=current.Next)
                        previous=current;
                    if(previous is null)state.FirstPage=scope.Next;else previous.Next=scope.Next;
                    if(ReferenceEquals(state.LastPage,scope))state.LastPage=previous;
                    scope.AppearanceItem=null;scope.Next=null;
                }
                state.Nodes=proposedNodes;state.ContentItems=proposedContentItems;
                state.ParentTreeEntries=proposedParentTreeEntries;state.Snapshot=null;
                builder.liveStorage-=480L*scopes.Length;
            }
            operation.Release(scratchStorage);
        }
    }

    private void RequireUntaggedAnnotationEdit(PatternOperation operation)
    { if (authoredStructure is not null) throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043"); }
    private void RequireUnassociatedAnnotationEdit(PatternOperation operation, object target)
    {
        RequireAnnotationStructureEditCompatibility(operation);
        RequireUnassociatedAnnotationTarget(operation, target);
    }
    private void RequireAnnotationStructureEditCompatibility(PatternOperation operation)
    {
        if (authoredStructure is not { } state) return;
        for (var element = state.FirstElement; element is not null; element = element.NextElement)
        {
            operation.Charge(1);
            for (var item = element.FirstChild; item is not null; item = item.Next)
            {
                operation.Charge(1);
                if (item is AuthoredStructureMarkedItem
                    { Stream: not null, GeneratedMarkupNormalAppearance: false, GeneratedLinkNormalAppearance: false })
                    throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
            }
        }
    }
    private void RequireLinkListStructureEditCompatibility(PatternOperation operation)
    {
        if(authoredStructure is not { } state)return;
        for(var element=state.FirstElement;element is not null;element=element.NextElement)
        {
            operation.Charge(1);
            for(var item=element.FirstChild;item is not null;item=item.Next)
            {
                operation.Charge(1);
                if(item is not AuthoredStructureMarkedItem { Stream: not null } marked)continue;
                if(marked.GeneratedLinkNormalAppearance)continue;
                if(marked.Stream is GroupRecording or CopiedPdfObject { StreamKind: CopiedPdfStreamKind.Form })continue;
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
            }
        }
    }
    private void RequireUnassociatedAnnotationTarget(PatternOperation operation, object target)
    {
        if (authoredStructure is not { } state) return;
        for (var binding = state.FirstObject; binding is not null; binding = binding.Next)
        {
            operation.Charge(1);
            if (ReferenceEquals(binding.Target, target))
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        }
    }
    private AuthoredStructurePage? StageMarkupAnnotationReplacementCompatibility(
        PatternOperation operation, Page page, OwnedAnnotation annotation)
    {
        if (authoredStructure is not { } state) return null;
        var target = annotation.Native;
        RequireAnnotationStructureEditCompatibility(operation);
        StructureObjectBinding? foundBinding = null;
        for (var currentBinding = state.FirstObject; currentBinding is not null; currentBinding = currentBinding.Next)
        {
            operation.Charge(1);
            if (!ReferenceEquals(currentBinding.Target, target)) continue;
            if (foundBinding is not null || currentBinding.Kind != PdfStructureObjectKind.Annotation
                || currentBinding.Owner.Metadata.ResolvedRole != "Annot")
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
            foundBinding = currentBinding;
        }
        AuthoredStructurePage? appearanceScope = null;
        for (var scope = state.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (!ReferenceEquals(scope.AppearanceOwner, target)) continue;
            if (appearanceScope is not null || !scope.GeneratedMarkupNormalAppearance
                || scope.Stream is not CopiedPdfObject stream
                || scope.AppearanceKind != PdfStructureAppearanceKind.Normal
                || scope.AppearanceStateName is not null
                || scope.AppearanceItem is not { GeneratedMarkupNormalAppearance: true, StreamOwner: true } item
                || !ReferenceEquals(item.Stream, stream) || item.Mcid != 0 || !ReferenceEquals(item.Page, page)
                || !ReferenceEquals(scope.Page, page))
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
            appearanceScope = scope;
        }
        if (appearanceScope is null) return null;
        if (foundBinding is null || !ReferenceEquals(appearanceScope.AppearanceOwner, target))
            throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");

        int objectChildren = 0;
        for (var child = foundBinding.Owner.FirstChild; child is not null; child = child.Next)
        {
            operation.Charge(1);
            if (child is not AuthoredStructureObjectItem objectItem
                || !ReferenceEquals(objectItem.Binding, foundBinding)) continue;
            if (!ReferenceEquals(objectItem.Page, page) || ++objectChildren != 1)
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        }
        if (objectChildren != 1)
            throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        int markedChildren = 0;
        for (var element = state.FirstElement; element is not null; element = element.NextElement)
            for (var child = element.FirstChild; child is not null; child = child.Next)
            {
                operation.Charge(1);
                if (!ReferenceEquals(child, appearanceScope.AppearanceItem)) continue;
                if (!ReferenceEquals(element, foundBinding.Owner) || ++markedChildren != 1)
                    throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
            }
        if (markedChildren != 1)
            throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");

        var appearanceDictionary = FormEntry(target.Value, "AP");
        if (appearanceDictionary is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 }
            || FormEntry(appearanceDictionary, "R") is not null
            || FormEntry(appearanceDictionary, "D") is not null
            || FormEntry(appearanceDictionary, "N") is not { Kind: CopiedPdfKind.Reference, Target: { } appearance }
            || !ReferenceEquals(appearanceScope.Stream, appearance)
            || target.SourceObject is not null || appearance.SourceObject is not null
            || appearance.StreamKind != CopiedPdfStreamKind.Appearance || appearance.Stream is null
            || !appearance.FormAppearanceCurrent || !appearance.FormAppearanceCanonical
            || appearance.FormAppearanceStorage <= 0
            || FormEntry(appearance.Value, "Filter") is not null
            || FormEntry(appearance.Value, "DecodeParms") is not null
            || !IsCurrentCopiedObject(operation, appearance))
            throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        int streamMcrs = 0;
        for (var scope = state.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (!ReferenceEquals(scope.Stream, appearance)) continue;
            if (!ReferenceEquals(scope, appearanceScope) || ++streamMcrs != 1)
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        }
        if (streamMcrs != 1)
            throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        for (var currentBinding = state.FirstObject; currentBinding is not null; currentBinding = currentBinding.Next)
        {
            operation.Charge(1);
            if (ReferenceEquals(currentBinding.Target, appearance))
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        }
        return appearanceScope;

        bool IsCurrentCopiedObject(PatternOperation currentOperation, CopiedPdfObject value)
        {
            bool found = false;
            for (var batch = copiedBatches; batch is not null; batch = batch.Next)
                foreach (var candidate in batch.Objects)
                {
                    currentOperation.Charge(1);
                    if (!ReferenceEquals(candidate, value)) continue;
                    if (found) return false;
                    found = true;
                }
            return found;
        }
    }
    private AuthoredStructurePage? StageMarkupAnnotationRemovalCompatibility(
        PatternOperation operation,Page page,OwnedAnnotation annotation)
    {
        if(authoredStructure is not { } state)return null;
        var target=annotation.Native;
        RequireAnnotationStructureEditCompatibility(operation);
        var appearanceDictionary=FormEntry(target.Value,"AP");
        CopiedPdfObject? appearance=null;
        if(appearanceDictionary is { Kind:CopiedPdfKind.Dictionary,Entries.Length:1 }
            && FormEntry(appearanceDictionary,"R") is null
            && FormEntry(appearanceDictionary,"D") is null
            && FormEntry(appearanceDictionary,"N") is {Kind:CopiedPdfKind.Reference,Target:{ } normal})
        {
            if(normal.SourceObject is not null||normal.StreamKind!=CopiedPdfStreamKind.Appearance||normal.Stream is null
                ||!normal.FormAppearanceCurrent||!normal.FormAppearanceCanonical||normal.FormAppearanceStorage<=0
                ||FormEntry(normal.Value,"Filter") is not null||FormEntry(normal.Value,"DecodeParms") is not null
                ||!IsCurrentCopiedObject(normal))
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
            appearance=normal;
        }

        AuthoredStructurePage? scopeForOwner=null,scopeForStream=null;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            bool owner=ReferenceEquals(scope.AppearanceOwner,target);
            bool stream=appearance is not null&&ReferenceEquals(scope.Stream,appearance);
            if(!owner&&!stream)continue;
            if(owner){if(scopeForOwner is not null)throw Invalid();scopeForOwner=scope;}
            if(stream&&scopeForStream is not null)throw Invalid();
            if(stream)scopeForStream=scope;
        }
        if(scopeForOwner is null&&scopeForStream is null)return null;
        if(appearance is null||!ReferenceEquals(scopeForOwner,scopeForStream))throw Invalid();
        var appearanceScope=scopeForOwner;
        if(appearanceScope is null||!ReferenceEquals(appearanceScope.Page,page)||!appearanceScope.HasParentKey
            ||appearanceScope.NextMcid!=1||!appearanceScope.GeneratedMarkupNormalAppearance
            ||!ReferenceEquals(appearanceScope.AppearanceOwner,target)
            ||appearanceScope.AppearanceKind!=PdfStructureAppearanceKind.Normal
            ||appearanceScope.AppearanceStateName is not null
            ||!ReferenceEquals(appearanceScope.Stream,appearance)
            ||appearanceScope.AppearanceItem is not {GeneratedMarkupNormalAppearance:true,StreamOwner:true} appearanceItem
            ||!ReferenceEquals(appearanceItem.Stream,appearance)||!ReferenceEquals(appearanceItem.Page,page)||appearanceItem.Mcid!=0
            ||state.ContentItems<2||state.ParentTreeEntries<4||state.Nodes<13)
            throw Invalid();

        StructureObjectBinding? binding=null;
        for(var current=state.FirstObject;current is not null;current=current.Next)
        {
            operation.Charge(1);
            if(!ReferenceEquals(current.Target,target))continue;
            if(binding is not null||current.Kind!=PdfStructureObjectKind.Annotation||current.Owner.Metadata.ResolvedRole!="Annot")throw Invalid();
            binding=current;
        }
        if(binding is null)throw Invalid();
        int itemMatches=0,appearanceMatches=0;
        for(var child=binding.Owner.FirstChild;child is not null;child=child.Next)
        {
            operation.Charge(1);
            if(child is AuthoredStructureObjectItem objectItem&&ReferenceEquals(objectItem.Binding,binding))
            {if(++itemMatches!=1||!ReferenceEquals(objectItem.Page,page))throw Invalid();}
            if(ReferenceEquals(child,appearanceScope.AppearanceItem))
            {if(++appearanceMatches!=1)throw Invalid();}
        }
        if(itemMatches!=1||appearanceMatches!=1)throw Invalid();
        int globalObjectItems=0,globalAppearanceItems=0;
        for(var element=state.FirstElement;element is not null;element=element.NextElement)
            for(var child=element.FirstChild;child is not null;child=child.Next)
            {
                operation.Charge(1);
                if(child is AuthoredStructureObjectItem objectItem&&ReferenceEquals(objectItem.Binding,binding))
                {if(!ReferenceEquals(element,binding.Owner)||++globalObjectItems!=1)throw Invalid();}
                if(ReferenceEquals(child,appearanceScope.AppearanceItem))
                {if(!ReferenceEquals(element,binding.Owner)||++globalAppearanceItems!=1)throw Invalid();}
            }
        if(globalObjectItems!=1||globalAppearanceItems!=1)throw Invalid();
        return appearanceScope;

        bool IsCurrentCopiedObject(CopiedPdfObject value)
        {
            bool found=false;
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)foreach(var candidate in batch.Objects)
            {operation.Charge(1);if(!ReferenceEquals(candidate,value))continue;if(found)return false;found=true;}
            return found;
        }
        PdfException Invalid()=>new("UnsupportedFeature",operation.Name,featureId:"PDF-043");
    }
    private bool RequireLinkAnnotationReplacementCompatibility(PatternOperation operation, NavigationLink target)
    {
        if (authoredStructure is not { } state) return false;
        RequireAnnotationStructureEditCompatibility(operation);
        int matches = 0;
        for (var binding = state.FirstObject; binding is not null; binding = binding.Next)
        {
            operation.Charge(1);
            if (!ReferenceEquals(binding.Target, target.StructureIdentity ?? target)) continue;
            if (++matches != 1
                || binding.Kind != PdfStructureObjectKind.Annotation
                || binding.Owner.Metadata.ResolvedRole != "Link"
                || target.StructureIdentity is not null && target.StructureIdentity is not NavigationLink)
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        }
        return matches == 1;
    }
    private AuthoredStructurePage? StageLinkAnnotationAppearanceCompatibility(
        PatternOperation operation,Page page,NavigationLink link,bool allowOrdinaryFormStreamMarkers=false)
    {
        if(authoredStructure is not { } state)return null;
        object identity=link.StructureIdentity??link;
        if(allowOrdinaryFormStreamMarkers)RequireLinkListStructureEditCompatibility(operation);
        else RequireAnnotationStructureEditCompatibility(operation);
        var appearanceDictionary=link.Native is null?null:FormEntry(link.Native,"AP");
        CopiedPdfObject? appearance=null;
        if(appearanceDictionary is {Kind:CopiedPdfKind.Dictionary}
            && FormEntry(appearanceDictionary,"N") is {Kind:CopiedPdfKind.Reference,Target:{ } normal})
            appearance=normal;

        AuthoredStructurePage? scopeForOwner=null,scopeForStream=null;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            bool owner=ReferenceEquals(scope.AppearanceOwner,identity);
            bool stream=appearance is not null&&ReferenceEquals(scope.Stream,appearance);
            if(!owner&&!stream)continue;
            if(owner){if(scopeForOwner is not null)throw Invalid();scopeForOwner=scope;}
            if(stream){if(scopeForStream is not null)throw Invalid();scopeForStream=scope;}
        }
        if(scopeForOwner is null&&scopeForStream is null)return null;
        if(appearance is null||!ReferenceEquals(scopeForOwner,scopeForStream)
            ||appearanceDictionary is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:1}
            ||FormEntry(appearanceDictionary,"R") is not null||FormEntry(appearanceDictionary,"D") is not null
            ||link.Native is not {Kind:CopiedPdfKind.Dictionary}
            ||appearance.SourceObject is not null||appearance.StreamKind!=CopiedPdfStreamKind.Appearance
            ||appearance.Stream is null||!appearance.FormAppearanceCurrent||!appearance.FormAppearanceCanonical
            ||appearance.FormAppearanceStorage<=0||FormEntry(appearance.Value,"Filter") is not null
            ||FormEntry(appearance.Value,"DecodeParms") is not null||!IsCurrentCopiedObject(appearance,link.Batch))
            throw Invalid();

        var appearanceScope=scopeForOwner;
        if(appearanceScope is null||!ReferenceEquals(appearanceScope.Page,page)||!appearanceScope.HasParentKey
            ||appearanceScope.NextMcid!=1||!appearanceScope.GeneratedLinkNormalAppearance
            ||!ReferenceEquals(appearanceScope.AppearanceOwner,identity)
            ||appearanceScope.AppearanceKind!=PdfStructureAppearanceKind.Normal
            ||appearanceScope.AppearanceStateName is not null||!ReferenceEquals(appearanceScope.Stream,appearance)
            ||appearanceScope.AppearanceItem is not {GeneratedLinkNormalAppearance:true,StreamOwner:true} appearanceItem
            ||!ReferenceEquals(appearanceItem.Stream,appearance)||!ReferenceEquals(appearanceItem.Page,page)
            ||appearanceItem.Mcid!=0||state.ContentItems<2||state.ParentTreeEntries<4||state.Nodes<13)
            throw Invalid();

        StructureObjectBinding? binding=null;
        for(var current=state.FirstObject;current is not null;current=current.Next)
        {
            operation.Charge(1);
            if(!ReferenceEquals(current.Target,identity))continue;
            if(binding is not null||current.Kind!=PdfStructureObjectKind.Annotation||current.Owner.Metadata.ResolvedRole!="Link")throw Invalid();
            binding=current;
        }
        if(binding is null)throw Invalid();
        int objectItems=0,appearanceItems=0;
        for(var child=binding.Owner.FirstChild;child is not null;child=child.Next)
        {
            operation.Charge(1);
            if(child is AuthoredStructureObjectItem objectItem&&ReferenceEquals(objectItem.Binding,binding))
            {if(++objectItems!=1||!ReferenceEquals(objectItem.Page,page))throw Invalid();}
            if(ReferenceEquals(child,appearanceScope.AppearanceItem)&&++appearanceItems!=1)throw Invalid();
        }
        if(objectItems!=1||appearanceItems!=1)throw Invalid();
        int globalObjectItems=0,globalAppearanceItems=0;
        for(var element=state.FirstElement;element is not null;element=element.NextElement)
            for(var child=element.FirstChild;child is not null;child=child.Next)
            {
                operation.Charge(1);
                if(child is AuthoredStructureObjectItem objectItem&&ReferenceEquals(objectItem.Binding,binding))
                {if(!ReferenceEquals(element,binding.Owner)||++globalObjectItems!=1)throw Invalid();}
                if(ReferenceEquals(child,appearanceScope.AppearanceItem))
                {if(!ReferenceEquals(element,binding.Owner)||++globalAppearanceItems!=1)throw Invalid();}
            }
        if(globalObjectItems!=1||globalAppearanceItems!=1)throw Invalid();
        int streamScopes=0;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {operation.Charge(1);if(ReferenceEquals(scope.Stream,appearance)&&(!ReferenceEquals(scope,appearanceScope)||++streamScopes!=1))throw Invalid();}
        if(streamScopes!=1)throw Invalid();
        for(var current=state.FirstObject;current is not null;current=current.Next)
        {operation.Charge(1);if(ReferenceEquals(current.Target,appearance))throw Invalid();}
        return appearanceScope;

        bool IsCurrentCopiedObject(CopiedPdfObject value,CopiedPdfBatch? ownerBatch)
        {
            bool inOwner=false,found=false;
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            {
                operation.Charge(1);
                if(ReferenceEquals(batch,ownerBatch))inOwner=true;
                foreach(var candidate in batch.Objects)
                {operation.Charge(1);if(!ReferenceEquals(candidate,value))continue;if(found)return false;found=true;}
            }
            return inOwner&&found;
        }
        PdfException Invalid()=>new("UnsupportedFeature",operation.Name,featureId:"PDF-043");
    }
    private void RequireGeneratedLinkAppearanceGeometryCompatibility(PatternOperation operation,Page page,NavigationLink target)
    {
        _ = StageLinkAnnotationAppearanceCompatibility(operation,page,target);
    }
    private void RequireGeneratedMarkupAppearanceGeometryCompatibility(PatternOperation operation, object target)
    {
        if (authoredStructure is not { } state) return;
        for (var scope = state.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (scope.GeneratedMarkupNormalAppearance && ReferenceEquals(scope.AppearanceOwner, target))
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        }
    }
    private void RequireGeneratedMarkupAppearanceGeometryCompatibility(PatternOperation operation, Page page)
    {
        if (authoredStructure is not { } state) return;
        var parts=formLifecycle?.Parts??[];
        for (var scope = state.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (!scope.GeneratedMarkupNormalAppearance || !ReferenceEquals(scope.Page, page)) continue;
            OwnedAnnotation? annotation=null;int matches=0;
            VisitPageAnnotations(page,parts,(_,_,candidate)=>
            {
                operation.Charge(1);
                if(candidate is null||!ReferenceEquals(candidate.Native,scope.AppearanceOwner))return;
                annotation=candidate;matches++;
            },operation.Charge);
            if(matches!=1||annotation is null
                ||!ReferenceEquals(StageMarkupAnnotationRemovalCompatibility(operation,page,annotation),scope))
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
        }
    }
    private void RequireGeneratedWidgetAppearanceGeometryCompatibility(PatternOperation operation,Page page)
    {
        if(authoredStructure is not { } state)return;
        var parts=formLifecycle?.Parts??[];bool inspect=false;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            if((scope.GeneratedWidgetNormalAppearance||scope.GeneratedWidgetAlternateAppearance)
                &&ReferenceEquals(scope.Page,page))inspect=true;
            foreach(var part in parts)foreach(var candidateWidget in part.Widgets)
            {
                operation.Charge(1);
                if(!ReferenceEquals(candidateWidget.Page,page))continue;
                if(ReferenceEquals(scope.AppearanceOwner,candidateWidget.Native))inspect=true;
                var native=candidateWidget.Native.FormOutputValue??candidateWidget.Native.Value;
                var appearanceDictionary=FormEntry(native,"AP");
                if(appearanceDictionary is {Kind:CopiedPdfKind.Dictionary}
                    &&FormEntry(appearanceDictionary,"N") is {Kind:CopiedPdfKind.Reference,Target:{ } appearance}
                    &&ReferenceEquals(scope.Stream,appearance))inspect=true;
            }
        }
        for(var element=state.FirstElement;element is not null;element=element.NextElement)
            for(var item=element.FirstChild;item is not null;item=item.Next)
            {
                operation.Charge(1);
                if(item is AuthoredStructureMarkedItem marked
                    &&(marked.GeneratedWidgetNormalAppearance||marked.GeneratedWidgetAlternateAppearance)
                    &&ReferenceEquals(marked.Page,page))inspect=true;
            }
        if(!inspect&&parts.Length==1&&parts[0].Widgets.Length>1)
        {
            bool selectedFieldWidget=false,taggedFieldAppearance=false;
            bool buttonField=parts[0].Snapshot.Fields.Count==1
                &&parts[0].Snapshot.Fields[0] is (PdfCheckBoxFieldInfo or PdfRadioFieldInfo);
            foreach(var fieldWidget in parts[0].Widgets)
            {
                operation.Charge(1);
                if(ReferenceEquals(fieldWidget.Page,page))selectedFieldWidget=true;
                if(buttonField)
                    for(var fieldBinding=state.FirstObject;fieldBinding is not null;fieldBinding=fieldBinding.Next)
                    {operation.Charge(1);if(ReferenceEquals(fieldBinding.Target,fieldWidget.Native))taggedFieldAppearance=true;}
                for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
                {
                    operation.Charge(1);
                    if((scope.GeneratedWidgetNormalAppearance||scope.GeneratedWidgetAlternateAppearance)
                        &&ReferenceEquals(scope.AppearanceOwner,fieldWidget.Native))taggedFieldAppearance=true;
                }
            }
            inspect=selectedFieldWidget&&taggedFieldAppearance;
        }
        if(!inspect)return;
        if(parts.Length==1&&parts[0].Widgets.Length>1)
        {
            if(parts[0].Snapshot.Fields.Count==1
                &&parts[0].Snapshot.Fields[0] is (PdfCheckBoxFieldInfo or PdfRadioFieldInfo))
                RequireGeneratedMultiWidgetButtonAppearanceGeometryCompatibility(operation,state,parts[0],page);
            else
                RequireGeneratedMultiWidgetTextAppearanceGeometryCompatibility(operation,state,parts[0],page);
            return;
        }
        if(parts.Length!=1||!parts[0].Batch.AuthoredForm||parts[0].Snapshot.Fields.Count!=1||parts[0].Widgets.Length!=1
            ||!ReferenceEquals(parts[0].Widgets[0].Page,page))
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        var widget=parts[0].Widgets[0];StructureObjectBinding? binding=null;
        for(var current=state.FirstObject;current is not null;current=current.Next)
        {
            operation.Charge(1);
            if(!ReferenceEquals(current.Target,widget.Native))continue;
            if(binding is not null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            binding=current;
        }
        if(binding is null||binding.Kind!=PdfStructureObjectKind.Annotation
            ||binding.Owner.Metadata.ResolvedRole!="Form")
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        long scratch=2*ImportArrayStorage(1,IntPtr.Size);operation.Reserve(scratch);
        try
        {
            var validated=StageGeneratedWidgetFormRemovalScope(operation,state,parts,1,1,[binding],[widget.Page],
                allowAlternateAppearances:true);
            if(validated is null||!ReferenceEquals(validated.Page,page))
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        finally{operation.Release(scratch);}
    }

    private void RequireGeneratedMultiWidgetTextAppearanceGeometryCompatibility(PatternOperation operation,
        AuthoredStructureState state,OwnedFormPart part,Page page)
    {
        var widgets=part.Widgets;
        if(!part.Batch.AuthoredForm||part.Snapshot.Fields.Count!=1
            ||part.Snapshot.Fields[0] is not PdfTextFieldInfo||widgets.Length<2)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

        long scratch=checked(512L+ImportArrayStorage(widgets.Length,384));
        operation.Reserve(scratch);
        try
        {
            var nativeWidgets=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
            var streams=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
            var bindings=new StructureObjectBinding[widgets.Length];
            var appearanceItems=new AuthoredStructureMarkedItem[widgets.Length];
            AuthoredStructureNode? owner=null;

            int selectedWidgetCount=0;
            for(int index=0;index<widgets.Length;index++)
            {
                operation.Charge(1);
                if(ReferenceEquals(widgets[index].Page,page))selectedWidgetCount++;
                if(!nativeWidgets.Add(widgets[index].Native))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            }
            if(selectedWidgetCount==0)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

            for(int index=0;index<widgets.Length;index++)
            {
                operation.Charge(1);
                var widget=widgets[index];

                StructureObjectBinding? binding=null;
                for(var current=state.FirstObject;current is not null;current=current.Next)
                {
                    operation.Charge(1);
                    if(!ReferenceEquals(current.Target,widget.Native))continue;
                    if(binding is not null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    binding=current;
                }
                if(binding is null||binding.Kind!=PdfStructureObjectKind.Annotation
                    ||binding.Owner.Metadata.ResolvedRole!="Form"
                    ||owner is not null&&!ReferenceEquals(owner,binding.Owner))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                owner=binding.Owner;
                bindings[index]=binding;

                var native=widget.Native.FormOutputValue??widget.Native.Value;
                var appearanceDictionary=FormEntry(native,"AP");
                if(appearanceDictionary is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:1}
                    ||FormEntry(appearanceDictionary,"N") is not {Kind:CopiedPdfKind.Reference,Target:{ } appearance}
                    ||appearance.SourceObject is not null||appearance.StreamKind!=CopiedPdfStreamKind.Appearance
                    ||appearance.Stream is null||!appearance.FormAppearanceCurrent||!appearance.FormAppearanceCanonical
                    ||appearance.FormAppearanceStorage<=0||FormEntry(appearance.Value,"Filter") is not null
                    ||FormEntry(appearance.Value,"DecodeParms") is not null||!CurrentWidgetAppearance(appearance)
                    ||!streams.Add(appearance))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

                AuthoredStructurePage? matchedScope=null;
                for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
                {
                    operation.Charge(1);
                    if(!ReferenceEquals(scope.Page,widget.Page)
                        ||!(scope.GeneratedWidgetNormalAppearance||scope.GeneratedWidgetAlternateAppearance))continue;
                    if(scope.AppearanceOwner is not CopiedPdfObject scopeOwner||!nativeWidgets.Contains(scopeOwner))
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    if(!ReferenceEquals(scope.AppearanceOwner,widget.Native))continue;
                    var item=scope.AppearanceItem;
                    if(scope.GeneratedWidgetAlternateAppearance||!scope.GeneratedWidgetNormalAppearance
                        ||!ReferenceEquals(scope.Stream,appearance)||scope.AppearanceKind!=PdfStructureAppearanceKind.Normal
                        ||scope.AppearanceStateName is not null||!scope.HasParentKey||scope.NextMcid!=1
                        ||item is null||!item.GeneratedWidgetNormalAppearance||!item.StreamOwner
                        ||!ReferenceEquals(item.Stream,appearance)||!ReferenceEquals(item.Page,widget.Page)||item.Mcid!=0
                        ||matchedScope is not null)
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    matchedScope=scope;
                    appearanceItems[index]=item;
                }
                if(matchedScope is null)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            }

            for(int index=0;index<widgets.Length;index++)
            {
                operation.Charge(1);
                int objectMatches=0,appearanceMatches=0;
                for(var child=owner!.FirstChild;child is not null;child=child.Next)
                {
                    operation.Charge(1);
                    if(child is AuthoredStructureObjectItem objectItem
                        &&ReferenceEquals(objectItem.Binding,bindings[index])
                        &&ReferenceEquals(objectItem.Page,widgets[index].Page))objectMatches++;
                    if(ReferenceEquals(child,appearanceItems[index]))appearanceMatches++;
                }
                if(objectMatches!=1||appearanceMatches!=1)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            }
        }
        finally{operation.Release(scratch);}

        bool CurrentWidgetAppearance(CopiedPdfObject value)
        {
            bool inOwner=false,found=false;
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            {
                operation.Charge(1);
                if(ReferenceEquals(batch,part.Batch))inOwner=true;
                foreach(var candidate in batch.Objects)
                {
                    operation.Charge(1);
                    if(!ReferenceEquals(candidate,value))continue;
                    if(found)return false;
                    found=true;
                }
            }
            return inOwner&&found;
        }
    }

    private void RequireGeneratedMultiWidgetButtonAppearanceGeometryCompatibility(PatternOperation operation,
        AuthoredStructureState state,OwnedFormPart part,Page page)
    {
        var widgets=part.Widgets;
        if(!part.Batch.AuthoredForm||part.Snapshot.Fields.Count!=1
            ||part.Snapshot.Fields[0] is not (PdfCheckBoxFieldInfo or PdfRadioFieldInfo)||widgets.Length<2)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        long scratch=checked(512L+ImportArrayStorage(widgets.Length,256));
        operation.Reserve(scratch);
        try
        {
            var bindings=new StructureObjectBinding[widgets.Length];
            var pages=new Page[widgets.Length];
            AuthoredStructureNode? owner=null;
            int selectedWidgets=0;
            for(int index=0;index<widgets.Length;index++)
            {
                operation.Charge(1);
                var widget=widgets[index];
                if(ReferenceEquals(widget.Page,page))selectedWidgets++;
                StructureObjectBinding? match=null;
                for(var binding=state.FirstObject;binding is not null;binding=binding.Next)
                {
                    operation.Charge(1);
                    if(!ReferenceEquals(binding.Target,widget.Native))continue;
                    if(match is not null)
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    match=binding;
                }
                if(match is null||match.Kind!=PdfStructureObjectKind.Annotation
                    ||match.Owner.Metadata.ResolvedRole!="Form"
                    ||owner is not null&&!ReferenceEquals(owner,match.Owner))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                owner=match.Owner;
                bindings[index]=match;
                pages[index]=widget.Page;
            }
            if(selectedWidgets==0)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

            var staged=StageGeneratedMultiWidgetButtonFormRemovalScopes(operation,state,part,
                widgets.Length,bindings.Length,bindings,pages,requireNoOtherGeneratedWidgetScopes:false);
            try
            {
                var bindingIndexes=new Dictionary<StructureObjectBinding,int>(bindings.Length,
                    ReferenceEqualityComparer.Instance);
                for(int index=0;index<bindings.Length;index++)
                {operation.Charge(1);bindingIndexes.Add(bindings[index],index);}
                var objectMatches=new int[bindings.Length];
                var appearanceMatches=new int[staged.Scopes.Length];
                for(var element=state.FirstElement;element is not null;element=element.NextElement)
                {
                    operation.Charge(1);
                    for(var item=element.FirstChild;item is not null;item=item.Next)
                    {
                        operation.Charge(1);
                        if(item is AuthoredStructureObjectItem objectItem
                            &&bindingIndexes.TryGetValue(objectItem.Binding,out int objectIndex))
                        {
                            if(!ReferenceEquals(element,owner)
                                ||!ReferenceEquals(objectItem.Page,pages[objectIndex])
                                ||++objectMatches[objectIndex]!=1)
                                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                        }
                        for(int appearanceIndex=0;appearanceIndex<staged.Scopes.Length;appearanceIndex++)
                        {
                            operation.Charge(1);
                            if(!ReferenceEquals(item,staged.Scopes[appearanceIndex].AppearanceItem))continue;
                            if(!ReferenceEquals(element,owner)||++appearanceMatches[appearanceIndex]!=1)
                                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                        }
                    }
                }
                for(int index=0;index<objectMatches.Length;index++)
                {operation.Charge(1);if(objectMatches[index]!=1)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
                for(int index=0;index<appearanceMatches.Length;index++)
                {operation.Charge(1);if(appearanceMatches[index]!=1)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
            }
            finally{operation.Release(staged.Storage);}
        }
        finally{operation.Release(scratch);}
    }

    private void RequireGeneratedMarkupAppearanceGeometryCompatibility(Action<long> work, string operation, Page page)
    {
        if (authoredStructure is not { } state) return;
        for (var scope = state.FirstPage; scope is not null; scope = scope.Next)
        {
            work(1);
            if (scope.GeneratedMarkupNormalAppearance && ReferenceEquals(scope.Page, page))
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-043");
        }
    }
    private AssociatedObjectRemovalPlan? StageAssociatedObjectRemoval(PatternOperation operation,Page page,object target,string role,
        AuthoredStructurePage? appearanceScope=null)
    {
        if(authoredStructure is not { } state)return null;
        RequireAnnotationStructureEditCompatibility(operation);
        if (role == "Annot"&&appearanceScope is null) RequireGeneratedMarkupAppearanceGeometryCompatibility(operation, target);
        if(role!="Annot"&&role!="Link")throw new ArgumentOutOfRangeException(nameof(role));
        if((role=="Link"&&target is not NavigationLink)||(role=="Annot"&&target is not CopiedPdfObject))
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
        StructureObjectBinding? found=null,previousBinding=null,foundPreviousBinding=null;
        for(var binding=state.FirstObject;binding is not null;binding=binding.Next)
        {
            operation.Charge(1);
            if(!ReferenceEquals(binding.Target,target)){previousBinding=binding;continue;}
            if(found is not null||binding.Kind!=PdfStructureObjectKind.Annotation
                ||binding.Owner.Metadata.ResolvedRole!=role)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
            found=binding;foundPreviousBinding=previousBinding;
        }
        if(found is null)return null;
        AuthoredStructureItem? foundItem=null,foundPreviousItem=null,previousItem=null;
        int matches=0;var owner=found.Owner;
        for(var item=owner.FirstChild;item is not null;item=item.Next)
        {
            operation.Charge(1);
            if(item is AuthoredStructureObjectItem objectItem&&ReferenceEquals(objectItem.Binding,found))
            {
                if(++matches!=1||!ReferenceEquals(objectItem.Page,page))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
                foundItem=item;foundPreviousItem=previousItem;
            }
            previousItem=item;
        }
        if(foundItem is null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
        AuthoredStructureItem? appearanceItem=null,previousAppearanceItem=null;
        AuthoredStructurePage? previousAppearanceScope=null;
        bool objectBeforeAppearance=false,foundObjectItem=false;
        if(appearanceScope is not null)
        {
            bool scopeFound=false;
            for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
            {operation.Charge(1);if(ReferenceEquals(scope,appearanceScope)){scopeFound=true;break;}previousAppearanceScope=scope;}
            if(!scopeFound)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
            appearanceItem=appearanceScope.AppearanceItem;
            AuthoredStructureItem? prior=null;int appearances=0;
            for(var child=owner.FirstChild;child is not null;child=child.Next)
            {
                operation.Charge(1);
                if(ReferenceEquals(child,foundItem))foundObjectItem=true;
                if(ReferenceEquals(child,appearanceItem))
                {if(++appearances!=1)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");previousAppearanceItem=prior;objectBeforeAppearance=foundObjectItem;}
                prior=child;
            }
            if(appearances!=1||appearanceItem is null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
        }
        long nodes=checked(state.Nodes-8-(appearanceScope is null?0:5)),contentItems=checked(state.ContentItems-1-(appearanceScope is null?0:1)),parents=checked(state.ParentTreeEntries-2-(appearanceScope is null?0:2));
        if(nodes<0||contentItems<0||parents<0)throw new InvalidOperationException("Invalid structure object accounting.");
        operation.Reserve(96);
        return new(state,found,foundPreviousBinding,owner,foundItem,foundPreviousItem,nodes,appearanceScope,previousAppearanceScope,appearanceItem,previousAppearanceItem,objectBeforeAppearance);
    }
    private AssociatedFormRemovalPlan? StageAssociatedFormRemoval(PatternOperation operation)
    {
        if(authoredStructure is not { } state)return null;
        RequireFormFillStructureCompatibility(operation);
        var parts=formLifecycle?.Parts??[];int widgetCount=0;
        foreach(var part in parts){operation.Charge(1);widgetCount=checked(widgetCount+part.Widgets.Length);}
        bool multiWidgetTextPart=parts.Length==1&&parts[0].Batch.AuthoredForm
            &&parts[0].Snapshot.Fields.Count==1&&parts[0].Snapshot.Fields[0] is PdfTextFieldInfo
            &&parts[0].Widgets.Length>1&&parts[0].Widgets.Length==widgetCount;
        bool multiWidgetButtonPart=parts.Length==1&&parts[0].Batch.AuthoredForm
            &&parts[0].Snapshot.Fields.Count==1
            &&parts[0].Snapshot.Fields[0] is (PdfCheckBoxFieldInfo or PdfRadioFieldInfo)
            &&parts[0].Widgets.Length>1&&parts[0].Widgets.Length==widgetCount;
        long scratchStorage=256+ImportArrayStorage(widgetCount,192)+ImportArrayStorage(3,IntPtr.Size*3+sizeof(int));
        operation.Reserve(scratchStorage);
        var widgetPages=new Dictionary<CopiedPdfObject,Page>(widgetCount,ReferenceEqualityComparer.Instance);
        foreach(var part in parts)
        foreach(var widget in part.Widgets)
        {
            operation.Charge(1);
            if(!widgetPages.TryAdd(widget.Native,widget.Page))throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        var bindings=new StructureObjectBinding[widgetCount];var previousBindings=new StructureObjectBinding?[widgetCount];
        var ownersByBinding=new AuthoredStructureNode[widgetCount];var pages=new Page[widgetCount];
        var matchedWidgets=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        StructureObjectBinding? previousBinding=null;int removalCount=0;
        for(var binding=state.FirstObject;binding is not null;binding=binding.Next)
        {
            operation.Charge(1);
            if(binding.Target is CopiedPdfObject native&&widgetPages.TryGetValue(native,out var page))
            {
                if(binding.Kind!=PdfStructureObjectKind.Annotation||binding.Owner.Metadata.ResolvedRole!="Form"
                    ||!matchedWidgets.Add(native)||removalCount>=widgetCount)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                bindings[removalCount]=binding;previousBindings[removalCount]=previousBinding;
                ownersByBinding[removalCount]=binding.Owner;pages[removalCount]=page;removalCount++;
            }
            else if(binding.Owner.Metadata.ResolvedRole=="Form")
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            previousBinding=binding;
        }
        AuthoredStructurePage[] appearanceScopes;
        if(multiWidgetTextPart)
        {
            var stagedAppearances=StageGeneratedMultiWidgetTextFormRemovalScopes(operation,state,parts[0],widgetCount,
                removalCount,bindings,pages);
            appearanceScopes=stagedAppearances.Scopes;
            scratchStorage=checked(scratchStorage+stagedAppearances.Storage);
        }
        else if(multiWidgetButtonPart)
        {
            var stagedAppearances=StageGeneratedMultiWidgetButtonFormRemovalScopes(operation,state,parts[0],
                widgetCount,removalCount,bindings,pages);
            appearanceScopes=stagedAppearances.Scopes;
            scratchStorage=checked(scratchStorage+stagedAppearances.Storage);
        }
        else
        {
            var appearanceScope=StageGeneratedWidgetFormRemovalScope(operation,state,parts,widgetCount,removalCount,bindings,pages,
                allowAlternateAppearances:parts.Length==1&&parts[0].Batch.AuthoredForm&&widgetCount==1&&removalCount==1);
            appearanceScopes=appearanceScope is null?System.Array.Empty<AuthoredStructurePage>()
                :GeneratedWidgetAppearanceRemovalScopes(operation,state,bindings[0].Target as CopiedPdfObject
                    ?? throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041"),appearanceScope);
        }
        long appearanceRemovalCount=appearanceScopes.Length;
        long nodes=checked(state.Nodes-8L*removalCount-5L*appearanceRemovalCount),contentItems=checked(state.ContentItems-removalCount-appearanceRemovalCount),parents=checked(state.ParentTreeEntries-2L*removalCount-2L*appearanceRemovalCount);
        if(nodes<0||contentItems<0||parents<0)throw new InvalidOperationException("Invalid structure object accounting.");
        if(removalCount==0){operation.Release(scratchStorage);return null;}
        var bindingIndexes=new Dictionary<StructureObjectBinding,int>(removalCount,ReferenceEqualityComparer.Instance);
        for(int i=0;i<removalCount;i++){operation.Charge(1);bindingIndexes.Add(bindings[i],i);}
        var items=new AuthoredStructureItem[removalCount];var previousItems=new AuthoredStructureItem?[removalCount];
        var matches=new int[removalCount];
        var appearanceItems=new AuthoredStructureItem[appearanceScopes.Length];var appearanceItemMatches=new int[appearanceScopes.Length];
        for(var element=state.FirstElement;element is not null;element=element.NextElement)
        {
            operation.Charge(1);AuthoredStructureItem? previousItem=null;
            for(var item=element.FirstChild;item is not null;item=item.Next)
            {
                operation.Charge(1);
                if(item is AuthoredStructureObjectItem objectItem&&bindingIndexes.TryGetValue(objectItem.Binding,out int index))
                {
                    if(++matches[index]!=1||!ReferenceEquals(element,ownersByBinding[index])||!ReferenceEquals(objectItem.Page,pages[index]))
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    items[index]=item;previousItems[index]=previousItem;
                }
                for(int appearanceIndex=0;appearanceIndex<appearanceScopes.Length;appearanceIndex++)
                {
                    operation.Charge(1);var appearanceItem=appearanceScopes[appearanceIndex].AppearanceItem;
                    if(!ReferenceEquals(item,appearanceItem))continue;
                    if(!ReferenceEquals(element,ownersByBinding[0])||++appearanceItemMatches[appearanceIndex]!=1)
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    appearanceItems[appearanceIndex]=item;
                }
                previousItem=item;
            }
        }
        foreach(var matchesForAppearance in appearanceItemMatches)
        {
            operation.Charge(1);if(matchesForAppearance!=1)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        foreach(var targetScope in appearanceScopes)
        {bool found=false;for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
            {operation.Charge(1);if(ReferenceEquals(scope,targetScope)){found=true;break;}}
            if(!found)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
        var removals=new AssociatedObjectRemovalPlan[removalCount];var ownerSet=new HashSet<AuthoredStructureNode>(ReferenceEqualityComparer.Instance);
        foreach(var owner in ownersByBinding){if(owner is not null){operation.Charge(1);ownerSet.Add(owner);}}
        var owners=new AuthoredStructureNode[ownerSet.Count];ownerSet.CopyTo(owners);
        for(int i=0;i<removalCount;i++)
        {
            operation.Charge(1);
            if(matches[i]!=1)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            operation.Reserve(96);
            removals[i]=new(state,bindings[i],previousBindings[i],ownersByBinding[i],items[i],previousItems[i],nodes);
        }
        return new(this,removals,owners,nodes,scratchStorage,appearanceScopes.Length==0?null:state,
            appearanceScopes.Length==0?null:ownersByBinding[0],appearanceScopes.Length==0?null:appearanceScopes,
            appearanceScopes.Length==0?null:appearanceItems);
    }

    private static AuthoredStructurePage[] GeneratedWidgetAppearanceRemovalScopes(PatternOperation operation,
        AuthoredStructureState state,CopiedPdfObject widget,AuthoredStructurePage normalScope)
    {
        var scopes=new AuthoredStructurePage[3];int count=0;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            if(!ReferenceEquals(scope.AppearanceOwner,widget)
                ||!(scope.GeneratedWidgetNormalAppearance||scope.GeneratedWidgetAlternateAppearance))continue;
            if(count==scopes.Length||scope.AppearanceItem is null)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            scopes[count++]=scope;
        }
        if(count==0||!System.Array.Exists(scopes,scope=>ReferenceEquals(scope,normalScope)))
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        if(count==scopes.Length)return scopes;
        var result=new AuthoredStructurePage[count];Array.Copy(scopes,result,count);return result;
    }
    private (AuthoredStructurePage[] Scopes,long Storage) StageGeneratedMultiWidgetTextFormRemovalScopes(PatternOperation operation,
        AuthoredStructureState state,OwnedFormPart part,int widgetCount,int bindingCount,
        StructureObjectBinding[] bindings,Page[] pages,bool allowUnassociatedBindings=false)
    {
        bool hasWidgetAppearanceScope=false,touchesField=false;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            if(scope.GeneratedWidgetNormalAppearance||scope.GeneratedWidgetAlternateAppearance)
                hasWidgetAppearanceScope=true;
            foreach(var widget in part.Widgets)
            {
                operation.Charge(1);
                if(ReferenceEquals(scope.AppearanceOwner,widget.Native))
                {hasWidgetAppearanceScope=true;touchesField=true;}
                var native=widget.Native.FormOutputValue??widget.Native.Value;
                var appearanceDictionary=FormEntry(native,"AP");
                if(appearanceDictionary is {Kind:CopiedPdfKind.Dictionary}
                    &&FormEntry(appearanceDictionary,"N") is {Kind:CopiedPdfKind.Reference,Target:{ } appearance}
                    &&ReferenceEquals(scope.Stream,appearance))
                {hasWidgetAppearanceScope=true;touchesField=true;}
            }
        }
        if(!touchesField)
        {
            if((!allowUnassociatedBindings&&bindingCount!=0)||hasWidgetAppearanceScope)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            return (System.Array.Empty<AuthoredStructurePage>(),0);
        }
        if(bindingCount!=widgetCount)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

        long scratchStorage=checked(512L+ImportArrayStorage(widgetCount,256));
        operation.Reserve(scratchStorage);
        RequireGeneratedMultiWidgetTextAppearanceGeometryCompatibility(operation,state,part,part.Widgets[0].Page);
        var result=new AuthoredStructurePage[widgetCount];
        for(int index=0;index<widgetCount;index++)
        {
            operation.Charge(1);
            var widget=part.Widgets[index];
            AuthoredStructurePage? matched=null;
            for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
            {
                operation.Charge(1);
                if(!ReferenceEquals(scope.AppearanceOwner,widget.Native))continue;
                if(!scope.GeneratedWidgetNormalAppearance||matched is not null)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                matched=scope;
            }
            if(matched is null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            result[index]=matched;
        }
        for(int index=0;index<bindingCount;index++)
        {
            operation.Charge(1);
            var binding=bindings[index];
            if(binding.Target is not CopiedPdfObject target||binding.Kind!=PdfStructureObjectKind.Annotation
                ||binding.Owner.Metadata.ResolvedRole!="Form")
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            int widgetIndex=-1;
            for(int candidate=0;candidate<widgetCount;candidate++)
            {
                operation.Charge(1);
                if(!ReferenceEquals(part.Widgets[candidate].Native,target))continue;
                if(widgetIndex>=0||!ReferenceEquals(pages[index],part.Widgets[candidate].Page))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                widgetIndex=candidate;
            }
            if(widgetIndex<0)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        return (result,scratchStorage);
    }
    private (AuthoredStructurePage[] Scopes,long Storage) StageGeneratedMultiWidgetButtonFormRemovalScopes(
        PatternOperation operation,AuthoredStructureState state,OwnedFormPart part,int widgetCount,int bindingCount,
        StructureObjectBinding[] bindings,Page[] pages,bool requireNoOtherGeneratedWidgetScopes=true)
    {
        bool hasWidgetAppearanceScope=false,touchesField=false;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            if(scope.GeneratedWidgetNormalAppearance||scope.GeneratedWidgetAlternateAppearance)
                hasWidgetAppearanceScope=true;
            foreach(var widget in part.Widgets)
            {
                operation.Charge(1);
                if(ReferenceEquals(scope.AppearanceOwner,widget.Native))
                {hasWidgetAppearanceScope=true;touchesField=true;}
                var native=widget.Native.FormOutputValue??widget.Native.Value;
                var appearanceDictionary=FormEntry(native,"AP");
                var normal=appearanceDictionary is {Kind:CopiedPdfKind.Dictionary}
                    ?FormEntry(appearanceDictionary,"N"):null;
                if(normal is {Kind:CopiedPdfKind.Dictionary})
                    foreach(var stateEntry in normal.Entries)
                    {
                        operation.Charge(1);
                        if(stateEntry.Value is {Kind:CopiedPdfKind.Reference,Target:{ } stream}
                            &&ReferenceEquals(scope.Stream,stream))
                        {hasWidgetAppearanceScope=true;touchesField=true;}
                    }
            }
        }
        if(!touchesField)
        {
            if(bindingCount!=0||hasWidgetAppearanceScope)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            return (System.Array.Empty<AuthoredStructurePage>(),0);
        }
        if(bindingCount!=widgetCount)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

        int appearanceCount=checked(widgetCount*2);
        long scratchStorage=checked(512L+ImportArrayStorage(widgetCount,192)+ImportArrayStorage(appearanceCount,256));
        operation.Reserve(scratchStorage);
        var nativeWidgets=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        var appearanceStreams=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        AuthoredStructureNode? owner=null;
        foreach(var binding in bindings)
        {
            operation.Charge(1);
            if(binding.Target is not CopiedPdfObject target||binding.Kind!=PdfStructureObjectKind.Annotation
                ||binding.Owner.Metadata.ResolvedRole!="Form"
                ||owner is not null&&!ReferenceEquals(owner,binding.Owner))
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            bool belongsToField=false;
            foreach(var widget in part.Widgets)
            {operation.Charge(1);if(ReferenceEquals(widget.Native,target))belongsToField=true;}
            if(!belongsToField)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            owner=binding.Owner;
        }

        var result=new AuthoredStructurePage[appearanceCount];int resultAt=0;
        foreach(var widget in part.Widgets)
        {
            operation.Charge(1);
            if(!nativeWidgets.Add(widget.Native))
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            int widgetBindings=0;
            for(int index=0;index<bindingCount;index++)
            {operation.Charge(1);if(ReferenceEquals(bindings[index].Target,widget.Native)
                    &&ReferenceEquals(pages[index],widget.Page))widgetBindings++;}
            if(widgetBindings!=1)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

            var native=widget.Native.FormOutputValue??widget.Native.Value;
            var appearanceDictionary=FormEntry(native,"AP");
            if(appearanceDictionary is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:1})
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            var normal=FormEntry(appearanceDictionary,"N");
            if(normal is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:2})
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            bool off=false,on=false;
            foreach(var entry in normal.Entries)
            {
                operation.Charge(entry.Name.Length+1L);
                if(entry.Name.Length==0)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                bool offState=entry.Name.AsSpan().SequenceEqual("Off"u8);
                if(offState?off:on)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                if(offState)off=true;else on=true;
                if(entry.Value is not {Kind:CopiedPdfKind.Reference,Target:{ } stream}
                    ||stream.SourceObject is not null||stream.StreamKind!=CopiedPdfStreamKind.Appearance
                    ||stream.Stream is null||!stream.FormAppearanceCurrent||!stream.FormAppearanceCanonical
                    ||stream.FormAppearanceStorage<=0||FormEntry(stream.Value,"Filter") is not null
                    ||FormEntry(stream.Value,"DecodeParms") is not null||!appearanceStreams.Add(stream))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

                AuthoredStructurePage? matched=null;
                for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
                {
                    operation.Charge(1);
                    if(!ReferenceEquals(scope.AppearanceOwner,widget.Native)
                        &&!ReferenceEquals(scope.Stream,stream))continue;
                    if(matched is not null||!ReferenceEquals(scope.AppearanceOwner,widget.Native)
                        ||!ReferenceEquals(scope.Stream,stream)||!ReferenceEquals(scope.Page,widget.Page)
                        ||!scope.GeneratedWidgetNormalAppearance||scope.GeneratedWidgetAlternateAppearance
                        ||scope.AppearanceKind!=PdfStructureAppearanceKind.Normal
                        ||scope.AppearanceStateName is not { } actualState
                        ||!actualState.AsSpan().SequenceEqual(entry.Name)
                        ||!scope.HasParentKey||scope.NextMcid!=1
                        ||scope.AppearanceItem is not {GeneratedWidgetNormalAppearance:true,StreamOwner:true} item
                        ||!ReferenceEquals(item.Stream,stream)||!ReferenceEquals(item.Page,widget.Page)||item.Mcid!=0)
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    matched=scope;
                }
                if(matched is null||resultAt>=result.Length)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                result[resultAt++]=matched;
            }
            if(!off||!on)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        if(resultAt!=appearanceCount)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            if(scope.GeneratedWidgetNormalAppearance||scope.GeneratedWidgetAlternateAppearance)
            {
                bool belongsToRemoval=false;
                foreach(var candidate in result)
                {
                    operation.Charge(1);
                    if(ReferenceEquals(candidate,scope)){belongsToRemoval=true;break;}
                }
                bool belongsToField=scope.AppearanceOwner is CopiedPdfObject scopedWidget
                    &&nativeWidgets.Contains(scopedWidget);
                if(!belongsToRemoval&&(requireNoOtherGeneratedWidgetScopes||belongsToField))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            }
        }
        return (result,scratchStorage);
    }
    private AuthoredStructurePage? StageGeneratedWidgetFormRemovalScope(PatternOperation operation,
        AuthoredStructureState state,OwnedFormPart[] parts,int widgetCount,int bindingCount,
        StructureObjectBinding[] bindings,Page[] pages,bool allowAlternateAppearances=false)
    {
        CopiedPdfObject? normalAppearanceCandidate=null;
        if(parts.Length==1&&parts[0].Widgets.Length==1)
        {
            var candidateNative=parts[0].Widgets[0].Native.FormOutputValue??parts[0].Widgets[0].Native.Value;
            var candidateAppearanceDictionary=FormEntry(candidateNative,"AP");
            if(candidateAppearanceDictionary is {Kind:CopiedPdfKind.Dictionary}
                &&FormEntry(candidateAppearanceDictionary,"N") is {Kind:CopiedPdfKind.Reference,Target:{ } candidate})
                normalAppearanceCandidate=candidate;
        }
        bool hasWidgetAppearanceScope=false;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            if(scope.GeneratedWidgetNormalAppearance
                ||allowAlternateAppearances&&scope.GeneratedWidgetAlternateAppearance)hasWidgetAppearanceScope=true;
            if(normalAppearanceCandidate is not null&&ReferenceEquals(scope.Stream,normalAppearanceCandidate))
                hasWidgetAppearanceScope=true;
            if(scope.AppearanceOwner is CopiedPdfObject owner)
                foreach(var part in parts)foreach(var candidateWidget in part.Widgets)
                {operation.Charge(1);if(ReferenceEquals(candidateWidget.Native,owner))hasWidgetAppearanceScope=true;}
        }
        if(!hasWidgetAppearanceScope)return null;
        if(parts.Length!=1||!parts[0].Batch.AuthoredForm||widgetCount!=1||bindingCount!=1)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

        var widget=parts[0].Widgets[0];
        if(!ReferenceEquals(bindings[0].Target,widget.Native)||!ReferenceEquals(pages[0],widget.Page)
            ||bindings[0].Owner.Metadata.ResolvedRole!="Form")
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        var native=widget.Native.FormOutputValue??widget.Native.Value;
        var appearanceDictionary=FormEntry(native,"AP");
        if(appearanceDictionary is not {Kind:CopiedPdfKind.Dictionary}
            ||FormEntry(appearanceDictionary,"N") is not {Kind:CopiedPdfKind.Reference,Target:{ } appearance}
            ||appearance.SourceObject is not null||appearance.StreamKind!=CopiedPdfStreamKind.Appearance
            ||appearance.Stream is null||!appearance.FormAppearanceCurrent||!appearance.FormAppearanceCanonical
            ||appearance.FormAppearanceStorage<=0||FormEntry(appearance.Value,"Filter") is not null
            ||FormEntry(appearance.Value,"DecodeParms") is not null||!CurrentWidgetAppearance(appearance,parts[0].Batch))
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

        if(!allowAlternateAppearances&&appearanceDictionary.Entries.Length!=1)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        if(allowAlternateAppearances)
            ValidateGeneratedWidgetAlternateAppearanceScopes(widget,appearanceDictionary,appearance);

        AuthoredStructurePage? foundScope=null;
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {
            operation.Charge(1);
            if(scope.GeneratedWidgetAlternateAppearance&&allowAlternateAppearances)
            {
                if(!ReferenceEquals(scope.AppearanceOwner,widget.Native))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                continue;
            }
            bool owner=ReferenceEquals(scope.AppearanceOwner,widget.Native);
            bool stream=ReferenceEquals(scope.Stream,appearance);
            if(scope.GeneratedWidgetNormalAppearance&&!owner
                ||(owner||stream)&&(!scope.GeneratedWidgetNormalAppearance||!owner||!stream))
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            if(!owner&&!stream)continue;
            if(foundScope is not null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            foundScope=scope;
        }
        if(foundScope is null)
        {
            if(allowAlternateAppearances)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            return null;
        }
        var item=foundScope.AppearanceItem;
        if(!ReferenceEquals(foundScope.Page,widget.Page)||!foundScope.HasParentKey||foundScope.NextMcid!=1
            ||foundScope.AppearanceKind!=PdfStructureAppearanceKind.Normal||foundScope.AppearanceStateName is not null
            ||!ReferenceEquals(foundScope.AppearanceOwner,widget.Native)||!ReferenceEquals(foundScope.Stream,appearance)
            ||item is not {GeneratedWidgetNormalAppearance:true,StreamOwner:true}||!ReferenceEquals(item.Stream,appearance)
            ||!ReferenceEquals(item.Page,widget.Page)||item.Mcid!=0
            ||state.ContentItems<2||state.ParentTreeEntries<4||state.Nodes<13)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

        int mcrItems=0,streamScopes=0;
        for(var element=state.FirstElement;element is not null;element=element.NextElement)
            for(var child=element.FirstChild;child is not null;child=child.Next)
            {
                operation.Charge(1);
                if(!ReferenceEquals(child,item))continue;
                if(!ReferenceEquals(element,bindings[0].Owner)||++mcrItems!=1)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            }
        for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
        {operation.Charge(1);if(ReferenceEquals(scope.Stream,appearance)&&(!ReferenceEquals(scope,foundScope)||++streamScopes!=1))throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
        if(mcrItems!=1||streamScopes!=1)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        for(var binding=state.FirstObject;binding is not null;binding=binding.Next)
        {operation.Charge(1);if(ReferenceEquals(binding.Target,appearance))throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
        return foundScope;

        bool CurrentWidgetAppearance(CopiedPdfObject value,CopiedPdfBatch ownerBatch)
        {
            bool inOwner=false,found=false;
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            {
                operation.Charge(1);if(ReferenceEquals(batch,ownerBatch))inOwner=true;
                foreach(var candidate in batch.Objects)
                {operation.Charge(1);if(!ReferenceEquals(candidate,value))continue;if(found)return false;found=true;}
            }
            return inOwner&&found;
        }

        void ValidateGeneratedWidgetAlternateAppearanceScopes(OwnedFormWidget targetWidget,
            CopiedPdfValue appearanceDictionary,CopiedPdfObject normalAppearance)
        {
            int expectedAlternates=0;
            CopiedPdfObject? rolloverStream=null,downStream=null;
            bool normalObserved=false;
            for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
            {
                operation.Charge(1);
                if(scope.GeneratedWidgetAlternateAppearance
                    &&ReferenceEquals(scope.AppearanceOwner,targetWidget.Native)
                    &&(!ReferenceEquals(scope.Page,targetWidget.Page)
                        ||scope.AppearanceKind is not (PdfStructureAppearanceKind.Rollover or PdfStructureAppearanceKind.Down)))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                if(ReferenceEquals(scope.Stream,normalAppearance))
                {
                    if(normalObserved)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    normalObserved=true;
                }
            }
            for(int alternateSlot=0;alternateSlot<2;alternateSlot++)
            {
                operation.Charge(1);
                var kind=alternateSlot==0?PdfStructureAppearanceKind.Rollover:PdfStructureAppearanceKind.Down;
                var raw=FormEntry(appearanceDictionary,alternateSlot==0?"R":"D");
                AuthoredStructurePage? matched=null;
                for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
                {
                    operation.Charge(1);
                    if(!scope.GeneratedWidgetAlternateAppearance
                        ||!ReferenceEquals(scope.AppearanceOwner,targetWidget.Native)||scope.AppearanceKind!=kind)continue;
                    if(matched is not null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    matched=scope;
                }
                if(raw is null)
                {
                    if(matched is not null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    continue;
                }
                expectedAlternates++;
                if(!allowAlternateAppearances||matched is null
                    ||raw is not {Kind:CopiedPdfKind.Reference,Target:{ } stream}
                    ||stream.SourceObject is not null||stream.StreamKind!=CopiedPdfStreamKind.Appearance
                    ||stream.Stream is null||!stream.FormAppearanceCurrent||!stream.FormAppearanceCanonical
                    ||stream.FormAppearanceStorage<=0||FormEntry(stream.Value,"Filter") is not null
                    ||FormEntry(stream.Value,"DecodeParms") is not null
                    ||!CurrentWidgetAppearance(stream,parts[0].Batch)
                    ||ReferenceEquals(stream,normalAppearance)
                    ||kind==PdfStructureAppearanceKind.Rollover&&ReferenceEquals(stream,downStream)
                    ||kind==PdfStructureAppearanceKind.Down&&ReferenceEquals(stream,rolloverStream)
                    ||!ReferenceEquals(matched.Page,targetWidget.Page)||!matched.HasParentKey||matched.NextMcid!=1
                    ||matched.AppearanceStateName is not null||matched.AppearanceKind!=kind
                    ||!ReferenceEquals(matched.Stream,stream)
                    ||matched.AppearanceItem is not {GeneratedWidgetAlternateAppearance:true,StreamOwner:true} item
                    ||!ReferenceEquals(item.Stream,stream)||!ReferenceEquals(item.Page,targetWidget.Page)||item.Mcid!=0)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");

                int mcrItems=0,streamScopes=0;
                for(var element=state.FirstElement;element is not null;element=element.NextElement)
                    for(var child=element.FirstChild;child is not null;child=child.Next)
                    {
                        operation.Charge(1);
                        if(!ReferenceEquals(child,item))continue;
                        if(!ReferenceEquals(element,bindings[0].Owner)||++mcrItems!=1)
                            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    }
                for(var scope=state.FirstPage;scope is not null;scope=scope.Next)
                {
                    operation.Charge(1);
                    if(ReferenceEquals(scope.Stream,stream)
                        &&(!ReferenceEquals(scope,matched)||++streamScopes!=1))
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                }
                if(mcrItems!=1||streamScopes!=1)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                for(var binding=state.FirstObject;binding is not null;binding=binding.Next)
                {operation.Charge(1);if(ReferenceEquals(binding.Target,stream))throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
                if(kind==PdfStructureAppearanceKind.Rollover)rolloverStream=stream;else downStream=stream;
            }
            if(appearanceDictionary.Entries.Length!=1+expectedAlternates
                ||expectedAlternates!=(rolloverStream is null?0:1)+(downStream is null?0:1))
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
    }
    private AssociatedFormReplacementPlan? StageAssociatedFormReplacement(PatternOperation operation,OwnedFormPart[] replacements)
    {
        if(authoredStructure is not { } state)return null;
        var oldParts=formLifecycle?.Parts??[];
        if(oldParts.Length>1||replacements.Length!=1||!replacements[0].Batch.AuthoredForm)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        OwnedFormWidget[] oldWidgets=oldParts.Length==0?System.Array.Empty<OwnedFormWidget>():oldParts[0].Widgets;
        var newPart=replacements[0];var newWidgets=newPart.Widgets;
        bool multiWidgetTextReplacement=oldParts.Length==1&&oldParts[0].Batch.AuthoredForm
            &&oldParts[0].Snapshot.Fields.Count==1&&oldParts[0].Snapshot.Fields[0] is PdfTextFieldInfo
            &&oldWidgets.Length>1&&newPart.Batch.AuthoredForm&&newPart.Snapshot.Fields.Count==1
            &&newPart.Snapshot.Fields[0] is PdfTextFieldInfo&&newWidgets.Length==oldWidgets.Length;
        bool multiWidgetButtonReplacement=oldParts.Length==1&&oldParts[0].Batch.AuthoredForm
            &&oldParts[0].Snapshot.Fields.Count==1
            &&oldParts[0].Snapshot.Fields[0] is (PdfCheckBoxFieldInfo or PdfRadioFieldInfo)
            &&oldWidgets.Length>1&&newPart.Batch.AuthoredForm&&newPart.Snapshot.Fields.Count==1
            &&newPart.Snapshot.Fields[0] is (PdfCheckBoxFieldInfo or PdfRadioFieldInfo)
            &&newWidgets.Length>=oldWidgets.Length;
        bool multiWidgetTaggedReplacement=multiWidgetTextReplacement||multiWidgetButtonReplacement;
        long scratch=512+ImportArrayStorage(oldWidgets.Length,384)+ImportArrayStorage(newWidgets.Length,192);
        operation.Reserve(scratch);
        var oldIndexes=new Dictionary<CopiedPdfObject,int>(oldWidgets.Length,ReferenceEqualityComparer.Instance);
        for(int i=0;i<oldWidgets.Length;i++)
        {
            operation.Charge(1);
            if(!oldIndexes.TryAdd(oldWidgets[i].Native,i))throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        var oldOrdinals=WidgetOrdinals(oldWidgets);var newOrdinals=WidgetOrdinals(newWidgets);
        var newByFieldOrdinal=new Dictionary<(int Field,int Ordinal),int>(newWidgets.Length);
        for(int i=0;i<newWidgets.Length;i++)
        {
            operation.Charge(1);
            if(!newByFieldOrdinal.TryAdd((newWidgets[i].Field,newOrdinals[i]),i))throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        var newFieldsByName=new Dictionary<string,int>(newPart.Snapshot.Fields.Count,StringComparer.Ordinal);
        for(int i=0;i<newPart.Snapshot.Fields.Count;i++)
        {
            operation.Charge(1);
            if(!newFieldsByName.TryAdd(newPart.Snapshot.Fields[i].FullName,i))throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        var associated=new StructureObjectBinding?[oldWidgets.Length];int associatedCount=0;
        for(var binding=state.FirstObject;binding is not null;binding=binding.Next)
        {
            operation.Charge(1);
            if(binding.Target is CopiedPdfObject native&&oldIndexes.TryGetValue(native,out int index))
            {
                if(binding.Kind!=PdfStructureObjectKind.Annotation||binding.Owner.Metadata.ResolvedRole!="Form"||associated[index] is not null)
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                associated[index]=binding;associatedCount++;
            }
            else if(binding.Owner.Metadata.ResolvedRole=="Form")
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        var appearanceBindings=new StructureObjectBinding[associatedCount];
        var appearancePages=new Page[associatedCount];int appearanceBindingAt=0;
        for(int i=0;i<associated.Length;i++)
        {
            if(associated[i] is not { } binding)continue;
            operation.Charge(1);appearanceBindings[appearanceBindingAt]=binding;
            appearancePages[appearanceBindingAt++]=oldWidgets[i].Page;
        }
        bool allowAlternateAppearances=oldParts.Length==1&&oldParts[0].Batch.AuthoredForm
            &&oldParts[0].Snapshot.Fields.Count==1&&oldWidgets.Length==1&&associatedCount==1;
        AuthoredStructurePage[] appearanceScopes;
        if(multiWidgetButtonReplacement&&associatedCount!=0&&associatedCount!=oldWidgets.Length)
            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        if(multiWidgetButtonReplacement&&associatedCount==oldWidgets.Length)
        {
            var stagedAppearances=StageGeneratedMultiWidgetButtonFormRemovalScopes(operation,state,oldParts[0],
                oldWidgets.Length,associatedCount,appearanceBindings,appearancePages);
            appearanceScopes=stagedAppearances.Scopes;
            scratch=checked(scratch+stagedAppearances.Storage);
        }
        else if(multiWidgetTextReplacement)
        {
            var stagedAppearances=StageGeneratedMultiWidgetTextFormRemovalScopes(operation,state,oldParts[0],
                oldWidgets.Length,associatedCount,appearanceBindings,appearancePages,allowUnassociatedBindings:true);
            appearanceScopes=stagedAppearances.Scopes;
            scratch=checked(scratch+stagedAppearances.Storage);
        }
        else
        {
            var appearanceScope=StageGeneratedWidgetFormRemovalScope(operation,state,oldParts,oldWidgets.Length,
                associatedCount,appearanceBindings,appearancePages,allowAlternateAppearances);
            if(appearanceScope is not null)
            {
                long appearancePlanStorage=256+ImportArrayStorage(allowAlternateAppearances?3:1,IntPtr.Size*2+sizeof(int));
                operation.Reserve(appearancePlanStorage);scratch=checked(scratch+appearancePlanStorage);
            }
            appearanceScopes=appearanceScope is null?System.Array.Empty<AuthoredStructurePage>()
                :allowAlternateAppearances?GeneratedWidgetAppearanceRemovalScopes(operation,state,oldWidgets[0].Native,appearanceScope)
                :[appearanceScope];
        }
        if(associatedCount==0)
        {
            operation.Release(scratch);
            if(oldParts.Length==1&&!oldParts[0].Batch.AuthoredForm)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            return null;
        }
        if(appearanceScopes.Length!=0&&!multiWidgetTaggedReplacement)
        {
            if(oldParts.Length!=1||oldParts[0].Snapshot.Fields.Count!=1||oldWidgets.Length!=1
                ||newPart.Snapshot.Fields.Count!=1||newWidgets.Length!=1)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        }
        var associatedFields=new HashSet<int>();
        for(int i=0;i<associated.Length;i++)
        {if(associated[i] is not null){operation.Charge(1);associatedFields.Add(oldWidgets[i].Field);}}
        var retainedWidgetCounts=new Dictionary<int,int>(associatedFields.Count);
        for(int i=0;i<associated.Length;i++)
        {
            if(associated[i] is null)continue;
            operation.Charge(1);int field=oldWidgets[i].Field;int requiredCount=checked(oldOrdinals[i]+1);
            if(!retainedWidgetCounts.TryGetValue(field,out int currentCount)||requiredCount>currentCount)
                retainedWidgetCounts[field]=requiredCount;
        }
        var mappedFields=new Dictionary<int,int>(associatedFields.Count);
        foreach(int oldFieldIndex in associatedFields)
        {
            operation.Charge(1);var oldField=oldParts[0].Snapshot.Fields[oldFieldIndex];
            if(!newFieldsByName.TryGetValue(oldField.FullName,out int newFieldIndex))throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            var newField=newPart.Snapshot.Fields[newFieldIndex];
            if(oldField.GetType()!=newField.GetType()||newField.Widgets.Count<retainedWidgetCounts[oldFieldIndex])
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            mappedFields.Add(oldFieldIndex,newFieldIndex);
        }
        var mappedWidgetIndexes=new int[oldWidgets.Length];Array.Fill(mappedWidgetIndexes,-1);
        for(int i=0;i<oldWidgets.Length;i++)
        {
            operation.Charge(1);if(!retainedWidgetCounts.TryGetValue(oldWidgets[i].Field,out int retainedCount)
                ||oldOrdinals[i]>=retainedCount)continue;
            int newFieldIndex=mappedFields[oldWidgets[i].Field];
            if(!newByFieldOrdinal.TryGetValue((newFieldIndex,oldOrdinals[i]),out int mappedIndex)
                ||!ReferenceEquals(oldWidgets[i].Page,newWidgets[mappedIndex].Page))
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            mappedWidgetIndexes[i]=mappedIndex;
        }
        var bindings=new StructureObjectBinding[associatedCount];var targets=new CopiedPdfObject[associatedCount];
        var pages=new Page[associatedCount];var bindingIndexes=new Dictionary<StructureObjectBinding,int>(associatedCount,ReferenceEqualityComparer.Instance);
        int at=0;
        for(int i=0;i<associated.Length;i++)
        {
            if(associated[i] is not { } binding)continue;
            operation.Charge(1);var oldWidget=oldWidgets[i];int replacementIndex=mappedWidgetIndexes[i];
            if(replacementIndex<0)
                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
            bindings[at]=binding;targets[at]=newWidgets[replacementIndex].Native;pages[at]=oldWidget.Page;bindingIndexes.Add(binding,at++);
        }
        var matches=new int[associatedCount];
        var appearanceItems=new AuthoredStructureItem[appearanceScopes.Length];
        var appearanceItemMatches=new int[appearanceScopes.Length];
        bool replacementObjectPrecedesAppearances=false;int previousAppearanceOrder=-1;
        for(var element=state.FirstElement;element is not null;element=element.NextElement)
        {
            operation.Charge(1);
            for(var item=element.FirstChild;item is not null;item=item.Next)
            {
                operation.Charge(1);
                if(item is AuthoredStructureObjectItem objectItem&&bindingIndexes.TryGetValue(objectItem.Binding,out int index)
                    &&(++matches[index]!=1||!ReferenceEquals(element,bindings[index].Owner)||!ReferenceEquals(objectItem.Page,pages[index])))
                    throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                if(item is AuthoredStructureObjectItem matchedObject&&bindingIndexes.TryGetValue(matchedObject.Binding,out int matchedIndex)
                    &&matchedIndex==0)
                    replacementObjectPrecedesAppearances=true;
                for(int appearanceIndex=0;appearanceIndex<appearanceScopes.Length;appearanceIndex++)
                {
                    operation.Charge(1);var appearanceItem=appearanceScopes[appearanceIndex].AppearanceItem;
                    if(!ReferenceEquals(item,appearanceItem))continue;
                    if((!multiWidgetTaggedReplacement&&!replacementObjectPrecedesAppearances)
                        ||!ReferenceEquals(element,bindings[0].Owner)
                        ||++appearanceItemMatches[appearanceIndex]!=1
                        ||(!multiWidgetTaggedReplacement&&appearanceIndex<=previousAppearanceOrder))
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
                    previousAppearanceOrder=appearanceIndex;
                    appearanceItems[appearanceIndex]=item;
                }
            }
        }
        for(int i=0;i<matches.Length;i++)
        {operation.Charge(1);if(matches[i]!=1)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
        long proposedNodes=0,proposedContentItems=0,proposedParentTreeEntries=0;
        if(appearanceScopes.Length!=0)
        {
            foreach(var count in appearanceItemMatches)
            {operation.Charge(1);if(count!=1)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
            foreach(var scope in appearanceScopes)
            {bool found=false;for(var current=state.FirstPage;current is not null;current=current.Next)
                {operation.Charge(1);if(ReferenceEquals(current,scope)){found=true;break;}}
                if(!found)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
            proposedNodes=checked(state.Nodes-5L*appearanceScopes.Length);
            proposedContentItems=checked(state.ContentItems-appearanceScopes.Length);
            proposedParentTreeEntries=checked(state.ParentTreeEntries-2L*appearanceScopes.Length);
            if(proposedNodes<0||proposedContentItems<0||proposedParentTreeEntries<0)
                throw new InvalidOperationException("Invalid structure appearance accounting.");
        }
        return new(this,bindings,targets,scratch,appearanceScopes.Length==0?null:state,
            appearanceScopes.Length==0?null:appearanceScopes,appearanceScopes.Length==0?null:bindings[0].Owner,
            appearanceScopes.Length==0?null:appearanceItems,proposedNodes,proposedContentItems,
            proposedParentTreeEntries);

        int[] WidgetOrdinals(OwnedFormWidget[] widgets)
        {
            var result=new int[widgets.Length];var counts=new Dictionary<int,int>();
            for(int widgetIndex=0;widgetIndex<widgets.Length;widgetIndex++)
            {
                operation.Charge(1);int field=widgets[widgetIndex].Field;
                counts.TryGetValue(field,out int ordinal);result[widgetIndex]=ordinal;counts[field]=checked(ordinal+1);
            }
            return result;
        }
    }
    private void RequireUntaggedFormEdit(PatternOperation operation)
    { if (authoredStructure is not null) throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-041"); }
    private void RequireFormFillStructureCompatibility(PatternOperation operation)
    {
        if (authoredStructure is not { } state) return;
        for (var element = state.FirstElement; element is not null; element = element.NextElement)
        {
            operation.Charge(1);
            for (var item = element.FirstChild; item is not null; item = item.Next)
            {
                operation.Charge(1);
                if (item is AuthoredStructureMarkedItem { Stream: not null, GeneratedWidgetNormalAppearance: false,
                    GeneratedWidgetAlternateAppearance: false, GeneratedLinkNormalAppearance: false, GeneratedMarkupNormalAppearance: false })
                    throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-041");
            }
        }
    }
    private void RequireFormSetStructureCompatibility(PatternOperation operation)
    {
        if (authoredStructure is null) return;
        if (formLifecycle is { } lifecycle && lifecycle.Parts.Length != 1)
            throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-041");
        RequireFormFillStructureCompatibility(operation);
    }
    private void InvalidateStructureAuthoringClaim()
    {
        if (authoredStructure is not { } state) return;
        if (state.MarkInfoAfterAuthoring is { } mark)
        {
            if (state.MarkInfo is not null && !ReferenceEquals(state.MarkInfo, mark))
            {
                state.Nodes -= 4;
                state.MarkInfoNodes -= 4;
                state.MarkInfoStorage -= 96;
                liveStorage -= 96;
            }
            state.MarkInfo = mark;
        }
        state.Snapshot = null;
    }
}
