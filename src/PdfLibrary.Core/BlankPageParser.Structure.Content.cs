namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Shared marked-content dispatch supplies its already-resolved property
    // dictionary. A null page denotes a separate mask/pattern/AP program, never
    // a page-content witness. Do not invoke this as a second content traversal.
    private async ValueTask<bool> BeginSourceStructureMarker(SourceStructureData data,int? pageIndex,int formDepth,
        Dictionary? properties,bool artifact,bool point=false,Reference? streamIdentity=null,bool executing=true,bool appearanceExecuting=false)
    {
        var c=data.Context;c.Node();
        Value? raw=properties is null?null:await c.Get(properties,"MCID").ConfigureAwait(false);
        bool structural=raw is not null;
        int stream=streamIdentity is not null&&data.StreamIndex.TryGetValue(streamIdentity,out int streamIndex)?streamIndex:-1;
        if(appearanceExecuting&&stream>=0&&data.Streams[stream].Appearance is not null)
        {pageIndex=data.Streams[stream].Page;executing=true;}
        if(!executing||pageIndex is null)
        {
            if(structural && (artifact||point||stream<0))throw StructureUnsupported(c.Origin);
            return structural;
        }
        var domain=stream<0?StructureContentPage(data,pageIndex.Value):data.Streams[stream].Domain;
        if(structural)
        {
            if(artifact)throw StructureUnsupported(c.Origin);
            if(raw is not Number {Integer:>=0 and <=int.MaxValue} number)throw StructureMalformed(c.Origin);
            if(point||formDepth!=0&&stream<0)throw StructureUnsupported(c.Origin);
            int mcid=(int)number.Integer!.Value;
            if(domain.Active)throw StructureMalformed(c.Origin);
            if(stream>=0)
            {
                if(data.Pages[pageIndex.Value].Active)throw SourceObjectBoundary("I46-stream-rendering-domain",c.Origin);
                foreach(var other in data.Streams){c.Node();if(other.Domain.Active)throw SourceObjectBoundary("I46-stream-rendering-domain",c.Origin);}
            }
            c.Reserve(96);c.Node();
            if(!domain.ActualMcids.Add(mcid))
            {
                if(stream>=0&&data.Streams[stream].Appearance is not null)throw StructureMalformed(c.Origin);
                var error=StructureMalformed(c.Origin);
                var finding=new PdfStructureInspectionFinding(
                    PdfStructureInspectionFindingCode.DuplicateObservedMarkedContentId,
                    pageIndex.Value,mcid,StreamIndex:stream<0?null:stream);
                ReportContentStructureFinding(c,finding,stream<0?0:1,
                    stream<0?pageIndex.Value:stream,domain.DiagnosticOrder++,error);
                domain.Active=true;
                c.Depth(domain.Markers.Count+1);
                c.Add(domain.Markers,new SourceStructureMarker(formDepth,structural));
                return structural;
            }
            if(!data.Associations.TryGetValue((stream<0?pageIndex.Value:~stream,mcid),out var association))
            {
                var error=StructureUnsupported(c.Origin);
                var finding=stream<0
                    ?new PdfStructureInspectionFinding(PdfStructureInspectionFindingCode.UnassociatedPageMarkedContent,pageIndex.Value,mcid)
                    :new PdfStructureInspectionFinding(PdfStructureInspectionFindingCode.UnassociatedStreamMarkedContent,MarkedContentId:mcid);
                if(StructureInspectionDiagnostics is null){error.StructureInspectionFinding=finding;throw error;}
                StructureInspectionDiagnostics!.AddContent(c,finding,stream<0?0:1,stream<0?pageIndex.Value:stream,domain.DiagnosticOrder++);
                domain.Active=true;
                c.Depth(domain.Markers.Count+1);
                c.Add(domain.Markers,new SourceStructureMarker(formDepth,structural));return structural;
            }
            if(!association.Inverse||association.Observed)throw StructureMalformed(c.Origin);
            association.Observed=true;domain.Active=true;
        }
        if(point||pageIndex is null)return structural;
        c.Depth(domain.Markers.Count+1);
        c.Add(domain.Markers,new SourceStructureMarker(formDepth,structural));return structural;
    }

    private SourceStructurePage StructureContentPage(SourceStructureData data,int page)
    {
        data.Context.Work();if(data.Completed||(uint)page>=(uint)data.Pages.Count||data.Pages[page].Complete)
            throw StructureMalformed(data.Context.Origin);return data.Pages[page];
    }

    private void EndSourceStructureMarker(SourceStructureData data,int? pageIndex,int formDepth,Reference? streamIdentity=null,bool executing=true,bool appearanceExecuting=false)
    {
        if(appearanceExecuting&&streamIdentity is not null&&data.StreamIndex.TryGetValue(streamIdentity,out int appearance)&&data.Streams[appearance].Appearance is not null)
        {pageIndex=data.Streams[appearance].Page;executing=true;}
        var c=data.Context;c.Node();if(pageIndex is null||!executing)return;
        var page=streamIdentity is not null&&data.StreamIndex.TryGetValue(streamIdentity,out int stream)?data.Streams[stream].Domain:StructureContentPage(data,pageIndex.Value);
        if(page.Markers.Count==0||page.Markers[^1].FormDepth!=formDepth)throw StructureMalformed(c.Origin);
        var marker=page.Markers[^1];page.Markers.RemoveAt(page.Markers.Count-1);if(marker.Structural)page.Active=false;
    }

    private void CompleteSourceStructurePage(SourceStructureData data,int pageIndex)
    {
        var page=StructureContentPage(data,pageIndex);data.Context.Node();
        if(page.Active||page.Markers.Count!=0)throw StructureMalformed(data.Context.Origin);page.Complete=true;
    }

    private PdfStructure? CompleteSourceStructure(SourceStructureData data)
    {
        var c=data.Context;if(data.Completed)throw new InvalidOperationException("Structure acquisition is already complete.");
        foreach(var page in data.Pages)
        {c.Node();if(!page.Complete||page.Active||page.Markers.Count!=0)throw StructureMalformed(c.Origin);}
        foreach(var pair in data.Associations)
        {
            c.Node();var association=pair.Value;
            if(!association.Inverse)throw StructureMalformed(c.Origin);
            if(association.Observed)continue;
            // Page-domain keys are nonnegative; stream domains use ~stream.
            if(pair.Key.Page>=0)
            {
                ReportContentStructureFinding(c,new PdfStructureInspectionFinding(
                    PdfStructureInspectionFindingCode.UnobservedPageMcr,association.Page,association.Mcid),
                    0,association.Page,data.Pages[association.Page].DiagnosticOrder++,StructureMalformed(c.Origin));
                continue;
            }
            var stream=data.Streams[~pair.Key.Page];
            if(stream.Appearance is null&&stream.Invocations==1)
            {
                ReportContentStructureFinding(c,new PdfStructureInspectionFinding(
                    PdfStructureInspectionFindingCode.UnobservedStreamMcr,
                    MarkedContentId:association.Mcid,ExpectedElementIndex:association.Element),
                    1,~pair.Key.Page,stream.Domain.DiagnosticOrder++,StructureMalformed(c.Origin));
                continue;
            }
            throw StructureMalformed(c.Origin);
        }
        foreach(var stream in data.Streams)
        {
            c.Node();if(stream.Appearance is null){if(stream.Invocations!=1)throw SourceObjectBoundary("I46-stream-rendering-domain",c.Origin);}
            else if(!stream.AppearanceAdmitted||!stream.AppearanceWitnessed)throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
            if(stream.Domain.Active||stream.Domain.Markers.Count!=0)throw StructureMalformed(c.Origin);
        }
        foreach(var target in data.Objects){c.Node();if(!target.Inverse)throw StructureMalformed(c.Origin);if(target.Observed.Count!=target.Pages.Count)throw SourceObjectBoundary("I46-object-rendering-domain",c.Origin);}
        if(data.HasUnresolvedRole)
        {data.Completed=true;return null;}
        var elements=c.Array<PdfStructureElementInfo>(data.Elements.Count);
        // Elements were acquired in preorder. Reverse iteration freezes every
        // child first without a recursive CLR walk or mutable public back edge.
        for(int index=data.Elements.Count-1;index>=0;index--)
        {
            c.Node();var source=data.Elements[index];var children=c.Array<PdfStructureItem>(source.Children.Count);
            for(int i=0;i<children.Length;i++)
            {
                c.Node();var item=source.Children[i];
                if(item.IsElement)children[i]=elements[item.Element];
                else if(item.IsObject){var target=data.Objects[item.Object];c.Reserve(96);children[i]=new PdfStructureObjectReferenceInfo(item.Page,target.Kind,target.Kind==PdfStructureObjectKind.Annotation?target.Pages[item.Page]:null,item.Object);}
                else
                {
                    var appearance=item.Stream<0?null:data.Streams[item.Stream].Appearance;
                    c.Reserve(128);children[i]=new PdfStructureMarkedContentInfo(item.Page,item.Mcid,item.Stream<0?PdfStructureStreamScope.Page:appearance is null?PdfStructureStreamScope.FormXObject:PdfStructureStreamScope.AnnotationAppearance,
                        item.Stream<0?null:item.Stream,appearance?.Annotation,appearance?.Kind,appearance?.State is { } state?StructureBytes(c,state):null,item.StreamOwner);
                }
            }
            c.Reserve(256);byte[]? id=source.Id is null?null:StructureBytes(c,source.Id);
            var attributes=data.Attributes!.Elements[index];var effective=data.AttributeViews![index];
            c.Reserve(128);elements[index]=new PdfStructureElementInfo(index,source.Role,source.ResolvedRole!,source.Title,source.Language,
                source.Alternate,source.Actual,source.Expanded,id,children,source.StoredPage,attributes.Revision,attributes.Attributes,attributes.Classes,
                effective.Effective,effective.HeaderElementIndices);
        }
        var roots=c.Array<PdfStructureElementInfo>(data.Roots.Count);
        for(int i=0;i<roots.Length;i++){c.Node();roots[i]=elements[data.Roots[i]];}
        c.Reserve(192);var snapshot=new PdfStructure(data.Language,data.MarkInfo,roots,c.Freeze(data.Roles),data.Attributes!.ClassMap);
        budget.Check(c.Origin);data.Snapshot=snapshot;data.Completed=true;return snapshot;
    }

    private void ReportContentStructureFinding(StructureContext context,PdfStructureInspectionFinding finding,
        int phase,int owner,int order,PdfException refusal)
    {
        if(StructureInspectionDiagnostics is { } diagnostics)
        {diagnostics.AddContent(context,finding,phase,owner,order);return;}
        refusal.StructureInspectionFinding=finding;throw refusal;
    }
}
