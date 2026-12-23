namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class StructureKFrame(List<Value> items,int owner,int depth)
    {
        internal readonly List<Value> Items=items;
        internal readonly int Owner=owner,Depth=depth;
        internal int Next;
    }

    // Integration calls this before the ordinary content pass and retains the
    // returned source-private owner until CompleteSourceStructure has witnessed
    // the actual page programs. It deliberately publishes no reader snapshot.
    private async ValueTask<SourceStructureData?> ReadSourceStructure(Dictionary catalog,long origin,bool asynchronous,StructureResourceLimits limits)
    {
        var c=new StructureContext(this,origin,asynchronous,limits);var data=new SourceStructureData(c);
        try
        {
            data.Language=await StructureOptionalText(c,catalog,"Lang").ConfigureAwait(false);
            if(await c.Get(catalog,"MarkInfo").ConfigureAwait(false) is { } mark)
            {
                if(mark is not Dictionary dictionary)throw StructureMalformed(origin);
                await c.Closed(dictionary,"Marked","Suspects","UserProperties").ConfigureAwait(false);
                bool? marked=await Flag("Marked").ConfigureAwait(false),suspects=await Flag("Suspects").ConfigureAwait(false),properties=await Flag("UserProperties").ConfigureAwait(false);
                if(properties==true)throw StructureUnsupported(origin);c.Reserve(64);data.MarkInfo=new(marked,suspects,properties);
                async ValueTask<bool?> Flag(string key)
                {var value=await c.Get(dictionary,key).ConfigureAwait(false);return value is null?null:value is Boolean b?b.IsTrue:throw StructureMalformed(origin);}
            }
            if(!TryGet(catalog,"StructTreeRoot",out var raw)||await c.Resolve(raw).ConfigureAwait(false) is Null)
            {
                if(data.Language is not null||data.MarkInfo is not null)
                {var error=StructureUnsupported(origin);error.Data["PdfLibrary.UnsupportedBoundary"]="I46-structure-catalog-metadata-without-root";throw error;}
                data.Dispose();return null;
            }
            if(await c.Resolve(raw).ConfigureAwait(false) is not Dictionary root)throw StructureMalformed(origin);
            RequireEdition(3,origin);data.Root=root;data.RootReference=raw as Reference;
            await c.Closed(root,"Type","K","IDTree","ParentTree","ParentTreeNextKey","RoleMap","ClassMap").ConfigureAwait(false);
            if(await c.Get(root,"Type").ConfigureAwait(false) is not Name type||!Matches(type.Bytes,"StructTreeRoot"))throw StructureMalformed(origin);
            using(var pageData=new SourceNavigationData(this,origin))
            {
                var pages=new SourceNavigationContext(this,pageData,origin,asynchronous);
                try
                {
                    await SourceNavigationPages(pages,catalog).ConfigureAwait(false);
                    foreach(var page in pages.Pages)
                    {
                        c.Node();c.Reserve(384);var owned=new SourceStructurePage(page.Reference,page.Dictionary);
                        if(await c.Get(page.Dictionary,"StructParent").ConfigureAwait(false) is not null)
                        {
                            if(await c.Get(page.Dictionary,"StructParents").ConfigureAwait(false) is not null)throw StructureMalformed(origin);
                            throw StructureUnsupported(origin);
                        }
                        if(await c.Get(page.Dictionary,"StructParents").ConfigureAwait(false) is { } key)
                        {
                            if(key is not Number {Integer:>=0 and <=int.MaxValue} number)throw StructureMalformed(origin);
                            owned.ParentKey=(int)number.Integer!.Value;c.Reserve(128);c.Node();
                            if(!data.PageKeys.TryAdd(owned.ParentKey.Value,data.Pages.Count))throw StructureMalformed(origin);
                        }
                        c.Reserve(128);data.PageIndex.Add(page.Reference,data.Pages.Count);c.Add(data.Pages,owned);
                    }
                }
                finally{pages.Clear();}
            }
            await StructureRoles(data).ConfigureAwait(false);
            await StructureHierarchy(data).ConfigureAwait(false);
            await StructureIds(data).ConfigureAwait(false);
            data.Attributes=await ReadSourceStructureAttributes(data).ConfigureAwait(false);
            if(data.HasUnresolvedRole)
                data.AttributeViews=System.Array.Empty<SourceStructureResolvedAttributes>();
            else data.AttributeViews=ResolveSourceStructureAttributes(data,data.Attributes);
            await StructureInverse(data).ConfigureAwait(false);
            budget.Check(origin);return data;
        }
        catch(PdfException error)when(error.FeatureId=="PDF-001"&&error.Code is "MalformedInput" or "UnsupportedFeature")
        {data.Dispose();throw new PdfException(error.Code,budget.OperationName,featureId:"PDF-055",sourceOffset:error.SourceOffset??origin);}
        catch{data.Dispose();throw;}
    }

    private async ValueTask StructureHierarchy(SourceStructureData data)
    {
        var c=data.Context;c.Reserve(128);var frames=new List<StructureKFrame>();
        c.Reserve(32);var mcrAssociations=new HashSet<(int Domain,int Mcid)>();
        await Push(data.Root,-1,0).ConfigureAwait(false);
        while(frames.Count!=0)
        {
            c.Node();var frame=frames[^1];if(frame.Next==frame.Items.Count){frames.RemoveAt(frames.Count-1);continue;}
            c.Depth(frame.Depth+1);int childIndex=frame.Next;Value raw=frame.Items[frame.Next++];Value value=await c.Resolve(raw).ConfigureAwait(false);
            if(value is Null)
            {
                if(raw is Reference)
                {
                    if(StructureInspectionDiagnostics is { } diagnostics)
                        diagnostics.Add(c,new PdfStructureInspectionFinding(
                            PdfStructureInspectionFindingCode.BrokenStructureChildReference,
                            StructureParentElementIndex:frame.Owner<0?null:frame.Owner,StructureChildIndex:childIndex));
                    else throw StructureMalformed(c.Origin);
                }
                else if(StructureInspectionDiagnostics is { } directDiagnostics)
                    directDiagnostics.Add(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.NullStructureChild,
                        StructureParentElementIndex:frame.Owner<0?null:frame.Owner,StructureChildIndex:childIndex));
                else throw StructureMalformed(c.Origin);
                continue;
            }
            if(value is Number number)
            {
                if(frame.Owner<0)ReportRootContentChild(childIndex,number);
                else AddContent(frame.Owner,Page(frame.Owner,null),Integer(number));
                continue;
            }
            if(value is Name or Text or Boolean)
            {
                if(StructureInspectionDiagnostics is not { } diagnostics)throw StructureMalformed(c.Origin);
                diagnostics.Add(c,new PdfStructureInspectionFinding(
                    PdfStructureInspectionFindingCode.InvalidStructureChildValue,
                    StructureParentElementIndex:frame.Owner<0?null:frame.Owner,StructureChildIndex:childIndex));
                continue;
            }
            if(value is not Dictionary dictionary)throw StructureMalformed(c.Origin);
            var type=await c.Get(dictionary,"Type").ConfigureAwait(false);
            if(type is Name kind&&Matches(kind.Bytes,"MCR"))
            {
                if(frame.Owner<0){ReportRootContentChild(childIndex);continue;}
                await c.Closed(dictionary,"Type","Pg","MCID","Stm","StmOwn").ConfigureAwait(false);
                int mcid;
                if(await c.Get(dictionary,"MCID").ConfigureAwait(false) is Number rawMcid
                    &&rawMcid.Integer is >=0 and <=int.MaxValue)
                    mcid=(int)rawMcid.Integer.Value;
                else
                {
                    if(StructureInspectionDiagnostics is not { } diagnostics)throw StructureMalformed(c.Origin);
                    diagnostics.Add(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.InvalidMarkedContentReference,
                        StructureParentElementIndex:frame.Owner,StructureChildIndex:childIndex));
                    continue;
                }
                Reference? rawPage=null;
                if(TryGet(dictionary,"Pg",out var rawPageValue)&&rawPageValue is not Null)
                {
                    if(rawPageValue is not Reference pageReference)
                    {ReportInvalidMcrAssociation(frame.Owner,childIndex);continue;}
                    rawPage=pageReference;
                }
                int effectivePage=Page(frame.Owner,rawPage);
                int stream=-1;
                bool hasStream=TryGet(dictionary,"Stm",out var rawStream);
                if(hasStream&&rawStream is not Reference)
                {ReportInvalidMcrAssociation(frame.Owner,childIndex);continue;}
                if(hasStream)
                    stream=await ReadSourceStructureStream(data,dictionary,effectivePage).ConfigureAwait(false);
                bool streamOwner=await c.Get(dictionary,"StmOwn").ConfigureAwait(false) is not null;
                if(stream<0&&streamOwner)throw StructureMalformed(c.Origin);
                AddContent(frame.Owner,effectivePage,mcid,stream,streamOwner,childIndex,isMcr:true);continue;
            }
            if(type is Name objectKind&&Matches(objectKind.Bytes,"OBJR"))
            {
                if(frame.Owner<0){ReportRootContentChild(childIndex);continue;}
                await AddSourceStructureObject(data,frame.Owner,Page(frame.Owner,RawPage(dictionary)),dictionary).ConfigureAwait(false);continue;
            }
            if(type is Name unsupportedKind&&!Matches(unsupportedKind.Bytes,"StructElem"))
            {
                if(StructureInspectionDiagnostics is { } diagnostics)
                    diagnostics.Add(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.UnsupportedStructureChildProfile,
                        StructureParentElementIndex:frame.Owner<0?null:frame.Owner,StructureChildIndex:childIndex));
                else throw StructureUnsupported(c.Origin);
                continue;
            }
            if(type is not null&&type is not Name)throw StructureMalformed(c.Origin);
            if(raw is not Reference reference)throw StructureMalformed(c.Origin);
            if(data.ElementIndex.TryGetValue(reference,out int firstIndex))
            {
                if(StructureInspectionDiagnostics is not { } diagnostics)throw StructureMalformed(c.Origin);
                diagnostics.Add(c,new PdfStructureInspectionFinding(
                    PdfStructureInspectionFindingCode.RepeatedStructureElementReference,
                    ExpectedElementIndex:firstIndex,
                    StructureParentElementIndex:frame.Owner<0?null:frame.Owner,
                    StructureChildIndex:childIndex));
                continue;
            }
            c.Depth(frame.Depth+1);c.Element();c.Reserve(640);
            int index=data.Elements.Count;
            if(!data.ElementIndex.TryAdd(reference,index))throw StructureMalformed(c.Origin);
            await c.Closed(dictionary,"Type","S","P","ID","Pg","K","T","Lang","Alt","E","ActualText","A","C","R").ConfigureAwait(false);
            Reference? parent=frame.Owner<0?data.RootReference:data.Elements[frame.Owner].Reference;
            bool brokenParentBacklink=false;
            if(parent is null)throw StructureMalformed(c.Origin);
            if(!TryGet(dictionary,"P",out var backlink))
            {
                if(frame.Owner<0&&StructureInspectionDiagnostics is null)throw StructureMalformed(c.Origin);
                brokenParentBacklink=true;
            }
            else if(backlink is not Reference actual)
            {
                if(frame.Owner<0&&StructureInspectionDiagnostics is null)throw StructureMalformed(c.Origin);
                brokenParentBacklink=true;
            }
            else if(frame.Owner<0&&actual!=parent)
            {
                if(StructureInspectionDiagnostics is null)throw StructureMalformed(c.Origin);
                brokenParentBacklink=true;
            }
            else if(await c.Resolve(actual).ConfigureAwait(false) is Null)
            {
                if(frame.Owner<0&&StructureInspectionDiagnostics is null)throw StructureMalformed(c.Origin);
                brokenParentBacklink=true;
            }
            if(await c.Get(dictionary,"S").ConfigureAwait(false) is not Name role)throw StructureMalformed(c.Origin);
            var node=new SourceStructureNode(reference,dictionary,frame.Owner,frame.Depth+1)
            {
                StoredParent=backlink as Reference,
                BrokenParentBacklink=brokenParentBacklink,
                Role=StructureName(c,role),ResolvedRole=StructureResolveRole(data,role,index),
                Title=await StructureOptionalText(c,dictionary,"T").ConfigureAwait(false),
                Language=await StructureOptionalText(c,dictionary,"Lang").ConfigureAwait(false),
                Alternate=await StructureOptionalText(c,dictionary,"Alt").ConfigureAwait(false),
                Actual=await StructureOptionalText(c,dictionary,"ActualText").ConfigureAwait(false),
                Expanded=await StructureOptionalText(c,dictionary,"E").ConfigureAwait(false)
            };
            Reference? page=RawPage(dictionary);node.StoredPage=page is null?null:FindPage(page);
            node.Page=node.StoredPage??(frame.Owner<0?null:data.Elements[frame.Owner].Page);
            if(await c.Get(dictionary,"ID").ConfigureAwait(false) is { } id)
            {if(id is not Text text)throw StructureMalformed(c.Origin);node.Id=StructureBytes(c,text.Bytes);}
            c.Add(data.Elements,node);
            if(frame.Owner<0)c.Add(data.Roots,index);else c.Add(data.Elements[frame.Owner].Children,new SourceStructureItem(index,-1,-1));
            await Push(dictionary,index,node.Depth).ConfigureAwait(false);
        }
        for(int index=0;index<data.Elements.Count;index++)
        {
            c.Node();var node=data.Elements[index];
            if(node.BrokenParentBacklink)
            {
                var broken=new PdfStructureInspectionFinding(PdfStructureInspectionFindingCode.BrokenStructureParentBacklink,
                    ExpectedElementIndex:index);
                if(StructureInspectionDiagnostics is { } brokenDiagnostics)
                {brokenDiagnostics.Add(c,broken);continue;}
                var brokenRefusal=StructureMalformed(c.Origin);brokenRefusal.StructureInspectionFinding=broken;throw brokenRefusal;
            }
            if(node.Parent<0)continue;
            if(node.StoredParent is not { } actual||!data.ElementIndex.TryGetValue(actual,out int actualIndex))
            {
                if(StructureInspectionDiagnostics is null)throw StructureMalformed(c.Origin);
                var broken=new PdfStructureInspectionFinding(PdfStructureInspectionFindingCode.BrokenStructureParentBacklink,
                    ExpectedElementIndex:index);
                StructureInspectionDiagnostics.Add(c,broken);continue;
            }
            if(actualIndex==node.Parent)continue;
            var finding=new PdfStructureInspectionFinding(PdfStructureInspectionFindingCode.ElementParentMismatch,
                ExpectedElementIndex:node.Parent,ActualElementIndex:actualIndex);
            if(StructureInspectionDiagnostics is { } mismatchDiagnostics)
            {mismatchDiagnostics.Add(c,finding);continue;}
            var mismatchRefusal=StructureMalformed(c.Origin);mismatchRefusal.StructureInspectionFinding=finding;throw mismatchRefusal;
        }
        int Integer(Number number)=>number.Integer is >=0 and <=int.MaxValue?(int)number.Integer.Value:throw StructureMalformed(c.Origin);
        void ReportRootContentChild(int childIndex,Number? integer=null)
        {
            if(StructureInspectionDiagnostics is not { } diagnostics)throw StructureMalformed(c.Origin);
            if(integer is not null)_=Integer(integer);
            c.Content();
            diagnostics.Add(c,new PdfStructureInspectionFinding(
                PdfStructureInspectionFindingCode.RootStructureContentChild,
                StructureParentElementIndex:null,StructureChildIndex:childIndex));
        }
        void ReportInvalidMcrAssociation(int owner,int childIndex)
        {
            if(StructureInspectionDiagnostics is not { } diagnostics)throw StructureMalformed(c.Origin);
            diagnostics.Add(c,new PdfStructureInspectionFinding(
                PdfStructureInspectionFindingCode.InvalidMarkedContentReference,
                StructureParentElementIndex:owner,StructureChildIndex:childIndex));
        }
        int FindPage(Reference reference)
        {c.Node();return data.PageIndex.TryGetValue(reference,out int page)?page:throw StructureMalformed(c.Origin);}
        Reference? RawPage(Dictionary dictionary)
        {c.Node();if(!TryGet(dictionary,"Pg",out var raw)||raw is Null)return null;return raw as Reference??throw StructureMalformed(c.Origin);}
        int Page(int owner,Reference? overridden)
        {if(owner<0)throw StructureMalformed(c.Origin);return overridden is null?data.Elements[owner].Page??throw StructureMalformed(c.Origin):FindPage(overridden);}
        void AddContent(int owner,int page,int mcid,int stream=-1,bool streamOwner=false,int childIndex=-1,bool isMcr=false)
        {
            c.Content();c.Reserve(192);var association=new SourceStructureAssociation(owner,page,mcid);
            var key=(stream<0?page:~stream,mcid);
            if(data.Associations.TryGetValue(key,out var existing))
            {
                if(!isMcr||!mcrAssociations.Contains(key)||childIndex<0||StructureInspectionDiagnostics is not { } diagnostics)
                    throw StructureMalformed(c.Origin);
                if(existing.Element!=owner)
                {
                    diagnostics.Add(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.DuplicateMcrAssociationAcrossOwners,
                        PageIndex:stream<0?page:null,MarkedContentId:mcid,
                        ExpectedElementIndex:existing.Element,ActualElementIndex:owner,
                        StructureParentElementIndex:owner,StructureChildIndex:childIndex,
                        StreamIndex:stream<0?null:stream));
                    return;
                }
                diagnostics.Add(c,new PdfStructureInspectionFinding(
                    PdfStructureInspectionFindingCode.DuplicateSameOwnerMcrAssociation,
                    PageIndex:stream<0?page:null,MarkedContentId:mcid,
                    StructureParentElementIndex:owner,StructureChildIndex:childIndex,
                    StreamIndex:stream<0?null:stream));
                return;
            }
            if(!data.Associations.TryAdd(key,association))throw StructureMalformed(c.Origin);
            if(isMcr){c.Reserve(32);mcrAssociations.Add(key);}
            c.Add(data.Elements[owner].Children,new SourceStructureItem(-1,page,mcid,Stream:stream,StreamOwner:streamOwner));
        }
        async ValueTask Push(Dictionary dictionary,int owner,int depth)
        {
            c.Node();if(!TryGet(dictionary,"K",out var raw))return;
            var resolved=await c.Resolve(raw).ConfigureAwait(false);if(resolved is Null)return;
            List<Value> items;
            if(resolved is Array array)items=array.Items;
            else{c.Reserve(128);items=new List<Value>(1){raw};}
            c.Reserve(64);c.Add(frames,new StructureKFrame(items,owner,depth));
        }
    }
}
