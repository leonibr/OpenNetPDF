namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record StructureTreeEntry(Value Key,Value Entry);
    private sealed class StructureTreeFrame(Dictionary dictionary,Array? kids,int depth,int start)
    {
        internal readonly Dictionary Dictionary=dictionary;
        internal readonly Array? Kids=kids;
        internal readonly int Depth=depth,Start=start;
        internal int Next;
    }
    private async ValueTask<List<StructureTreeEntry>> StructureTree(StructureContext c,Value raw,bool names)
    {
        c.Reserve(256);var result=new List<StructureTreeEntry>();var frames=new List<StructureTreeFrame>();
        var visited=new HashSet<Dictionary>(ReferenceEqualityComparer.Instance);
        await Enter(raw,1).ConfigureAwait(false);
        while(frames.Count!=0)
        {
            c.Node();var frame=frames[^1];
            if(frame.Kids is { } kids&&frame.Next<kids.Items.Count)
            {
                var child=kids.Items[frame.Next++];if(child is not Reference)throw StructureMalformed(c.Origin);
                await Enter(child,frame.Depth+1).ConfigureAwait(false);continue;
            }
            var bounds=await c.Get(frame.Dictionary,"Limits").ConfigureAwait(false);
            if(bounds is not null)
            {
                if(bounds is not Array {Items.Count:2} limits||result.Count==frame.Start)throw StructureMalformed(c.Origin);
                var low=await c.Resolve(limits.Items[0]).ConfigureAwait(false);var high=await c.Resolve(limits.Items[1]).ConfigureAwait(false);
                if(Compare(low,result[frame.Start].Key)!=0||Compare(high,result[^1].Key)!=0)throw StructureMalformed(c.Origin);
            }
            else if(frame.Depth!=1)throw StructureMalformed(c.Origin);
            if(result.Count==frame.Start&&frame.Depth!=1)throw StructureMalformed(c.Origin);
            frames.RemoveAt(frames.Count-1);
        }
        return result;

        int Compare(Value left,Value right)
        {
            c.Work();if(names)
            {if(left is not Text a||right is not Text b)throw StructureMalformed(c.Origin);return StructureCompare(c,a.Bytes,b.Bytes);}
            if(left is not Number {Integer:>=0 and <=int.MaxValue} x||right is not Number {Integer:>=0 and <=int.MaxValue} y)throw StructureMalformed(c.Origin);
            return x.Integer!.Value.CompareTo(y.Integer!.Value);
        }
        async ValueTask Enter(Value value,int depth)
        {
            c.Depth(depth);c.Node();c.Reserve(256);
            if(await c.Resolve(value).ConfigureAwait(false) is not Dictionary dictionary||!visited.Add(dictionary))throw StructureMalformed(c.Origin);
            await c.Closed(dictionary,"Kids",names?"Names":"Nums","Limits").ConfigureAwait(false);
            var children=await c.Get(dictionary,"Kids").ConfigureAwait(false);
            var pairs=await c.Get(dictionary,names?"Names":"Nums").ConfigureAwait(false);
            if((children is null)==(pairs is null))throw StructureMalformed(c.Origin);
            Array? kids=null;
            if(children is not null)
            {if(children is not Array {Items.Count:>0} array)throw StructureMalformed(c.Origin);kids=array;}
            int start=result.Count;
            if(pairs is not null)
            {
                if(pairs is not Array array||(array.Items.Count&1)!=0)throw StructureMalformed(c.Origin);
                for(int at=0;at<array.Items.Count;at+=2)
                {
                    c.Node(2);var key=await c.Resolve(array.Items[at]).ConfigureAwait(false);Compare(key,key);
                    if(result.Count!=0)
                    {
                        int order=Compare(result[^1].Key,key);
                        if(order>0||order==0&&!names)throw StructureMalformed(c.Origin);
                    }
                    if(key is Text text)c.Text(text.Bytes.Length);
                    if(!names)c.Parent();c.Reserve(64);c.Add(result,new StructureTreeEntry(key,array.Items[at+1]));
                }
            }
            c.Reserve(64);c.Add(frames,new StructureTreeFrame(dictionary,kids,depth,start));
        }
    }

    private async ValueTask StructureInverse(SourceStructureData data)
    {
        var c=data.Context;HashSet<int>? invalidDomains=null;
        var raw=await c.Get(data.Root,"ParentTree").ConfigureAwait(false);
        if(raw is null&&(data.Associations.Count!=0||data.Objects.Count!=0))throw StructureMalformed(c.Origin);
        var entries=raw is null?new List<StructureTreeEntry>():await StructureTree(c,raw,false).ConfigureAwait(false);int greatest=-1;
        foreach(var entry in entries)
        {
            c.Node();int key=(int)((Number)entry.Key).Integer!.Value;greatest=key;
            if(data.StreamKeys.ContainsKey(key) && (data.PageKeys.ContainsKey(key)||data.ObjectKeys.ContainsKey(key)))throw StructureMalformed(c.Origin);
            var value=await c.Resolve(entry.Entry).ConfigureAwait(false);
            if(data.ObjectKeys.TryGetValue(key,out int objectIndex))
            {
                c.Parent(); var target=data.Objects[objectIndex];
                if(entry.Entry is not Reference owner || !data.ElementIndex.TryGetValue(owner,out int parent) || target.Inverse)
                    throw StructureMalformed(c.Origin);
                if(parent!=target.Element)
                {
                    ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.ObjrParentTreeElementMismatch,
                        ExpectedElementIndex:target.Element,ActualElementIndex:parent),key,-1);
                }
                target.Inverse=true;continue;
            }
            if(value is not Array array)
            {
                if((value is Null or Boolean or Number or Name or Text)
                    &&data.PageKeys.TryGetValue(key,out int invalidPage))
                {
                    ReportInvalidDomainValue(key,invalidPage,data.Pages[invalidPage],invalidPage, null);
                    continue;
                }
                if((value is Null or Boolean or Number or Name or Text)
                    &&data.StreamKeys.TryGetValue(key,out int invalidStream))
                {
                    ReportInvalidDomainValue(key,~invalidStream,data.Streams[invalidStream].Domain,null,invalidStream);
                    continue;
                }
                throw StructureMalformed(c.Origin);
            }
            // Charge every sparse slot before interpreting an unchecked MCID as
            // an index. No allocation is sized by a source integer.
            c.Parent(array.Items.Count);
            int domainKey;SourceStructurePage domain;
            if(data.PageKeys.TryGetValue(key,out int page)){domain=data.Pages[page];domainKey=page;}
            else if(data.StreamKeys.TryGetValue(key,out int stream)){domain=data.Streams[stream].Domain;domainKey=~stream;}
            else throw SourceObjectBoundary("I46-stream-inverse-without-association",c.Origin);
            domain.InversePresent=true;
            domain.ParentArrayLength=array.Items.Count;
            for(int mcid=0;mcid<array.Items.Count;mcid++)
            {
                c.Node();var slot=array.Items[mcid];if(await c.Resolve(slot).ConfigureAwait(false) is Null)continue;
                if(slot is not Reference owner||!data.ElementIndex.TryGetValue(owner,out int element))throw StructureMalformed(c.Origin);
                if(!data.Associations.TryGetValue((domainKey,mcid),out var association))
                {
                    if(domainKey>=0)
                    {
                        ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                            PdfStructureInspectionFindingCode.OrphanPageParentTreeEntry,domainKey,mcid),key,mcid);
                        continue;
                    }
                    ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.OrphanStreamParentTreeEntry,
                        MarkedContentId:mcid,ActualElementIndex:element),key,mcid);
                    continue;
                }
                if(association.Inverse)throw StructureMalformed(c.Origin);
                if(association.Element!=element)
                {
                    if(domainKey>=0)
                    {
                        ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                            PdfStructureInspectionFindingCode.PageParentTreeElementMismatch,domainKey,mcid),key,mcid);
                        association.Inverse=true;
                        continue;
                    }
                    ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.StreamParentTreeElementMismatch,
                        MarkedContentId:mcid,ExpectedElementIndex:association.Element,ActualElementIndex:element),key,mcid);
                    association.Inverse=true;
                    continue;
                }
                association.Inverse=true;
            }
        }
        foreach(var pair in data.Associations)
        {
            c.Node();if(invalidDomains?.Contains(pair.Key.Page)==true)continue;var association=pair.Value;
            if(!association.Inverse)
            {
                // A present page array with no accepted inverse at this admitted
                // MCID means its slot is null or beyond the bounded array length.
                if(pair.Key.Page>=0&&data.Pages[pair.Key.Page].InversePresent)
                {
                    int key=data.Pages[pair.Key.Page].ParentKey ?? throw StructureMalformed(c.Origin);
                    ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.MissingPageParentTreeEntry,pair.Key.Page,pair.Key.Mcid),key,pair.Key.Mcid);
                    association.Inverse=true;
                    continue;
                }
                if(pair.Key.Page<0&&data.Streams[~pair.Key.Page].Domain.InversePresent)
                {
                    int key=data.Streams[~pair.Key.Page].Domain.ParentKey ?? throw StructureMalformed(c.Origin);
                    ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.MissingStreamParentTreeEntry,
                        MarkedContentId:pair.Key.Mcid,ExpectedElementIndex:association.Element),key,pair.Key.Mcid);
                    association.Inverse=true;
                    continue;
                }
                if(pair.Key.Page<0)
                {
                    int key=data.Streams[~pair.Key.Page].Domain.ParentKey ?? throw StructureMalformed(c.Origin);
                    ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                        PdfStructureInspectionFindingCode.MissingStreamParentTreeArray,
                        MarkedContentId:pair.Key.Mcid,ExpectedElementIndex:association.Element),key,pair.Key.Mcid);
                    association.Inverse=true;
                    continue;
                }
                throw StructureMalformed(c.Origin);
            }
        }
        foreach(var target in data.Objects)
        {
            c.Node();if(target.Inverse)continue;
            ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                PdfStructureInspectionFindingCode.MissingObjrParentTreeEntry,
                ExpectedElementIndex:target.Element),target.Key,-1);
            target.Inverse=true;
        }
        foreach(var pair in data.PageKeys){c.Node();greatest=Math.Max(greatest,pair.Key);if(!data.Pages[pair.Value].InversePresent)throw StructureMalformed(c.Origin);}
        foreach(var pair in data.StreamKeys){c.Node();greatest=Math.Max(greatest,pair.Key);if(!data.Streams[pair.Value].Domain.InversePresent)throw StructureMalformed(c.Origin);}
        if(await c.Get(data.Root,"ParentTreeNextKey").ConfigureAwait(false) is { } next)
        {
            if(next is not Number {Integer:>=0 and <=int.MaxValue} number)throw StructureMalformed(c.Origin);
            if(number.Integer!.Value<=greatest)
                ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                    PdfStructureInspectionFindingCode.ParentTreeNextKeyNotGreaterThanExistingKey),greatest,int.MaxValue);
        }

        void ReportInvalidDomainValue(int key,int domainKey,SourceStructurePage domain,
            int? pageIndex,int? streamIndex)
        {
            c.Work();
            domain.InversePresent=true;
            if(invalidDomains is null){c.Reserve(48);invalidDomains=new HashSet<int>();}
            if(!invalidDomains.Contains(domainKey)){c.Reserve(32);invalidDomains.Add(domainKey);}
            ReportParentTreeFinding(c,new PdfStructureInspectionFinding(
                PdfStructureInspectionFindingCode.InvalidParentTreeValue,
                PageIndex:pageIndex,StreamIndex:streamIndex),key,-1);
        }
    }

    private sealed class StructureByteComparer(BlankPageParser owner,StructureContext context) : IComparer<byte[]>
    {public int Compare(byte[]? left,byte[]? right)=>left is null?right is null?0:-1:right is null?1:owner.StructureCompare(context,left,right);}

    private async ValueTask StructureIds(SourceStructureData data)
    {
        var c=data.Context;c.Reserve(128);var ids=new SortedDictionary<byte[],int>(new StructureByteComparer(this,c));
        for(int i=0;i<data.Elements.Count;i++)
        {
            c.Node();if(data.Elements[i].Id is not { } id)continue;c.Reserve(128);
            if(!ids.TryAdd(id,i))
            {
                if(!ids.TryGetValue(id,out int firstElement))throw StructureMalformed(c.Origin);
                ReportIdTreeFinding(c,PdfStructureInspectionFindingCode.DuplicateStructureIdentifier,
                    expectedElementIndex:firstElement,actualElementIndex:i);
            }
        }
        var raw=await c.Get(data.Root,"IDTree").ConfigureAwait(false);
        if(raw is null)
        {
            foreach(var pair in ids)
            {
                c.Node();
                ReportIdTreeFinding(c,PdfStructureInspectionFindingCode.MissingIdTreeEntry,
                    expectedElementIndex:pair.Value);
            }
            return;
        }
        var entries=await StructureTree(c,raw,true).ConfigureAwait(false);
        c.Reserve(64L+32L*entries.Count);
        var uniqueEntries=new List<StructureTreeEntry>(entries.Count);
        for(int i=0;i<entries.Count;)
        {
            int end=i+1;
            var key=((Text)entries[i].Key).Bytes;
            while(end<entries.Count&&StructureCompare(c,key,((Text)entries[end].Key).Bytes)==0)end++;
            if(end-i>1)
            {
                int? firstTarget=null;
                for(int duplicate=i;duplicate<end;duplicate++)
                {
                    c.Node();var value=entries[duplicate].Entry;
                    if(value is not Reference target||!data.ElementIndex.TryGetValue(target,out int targetElement))
                        throw StructureMalformed(c.Origin);
                    if(firstTarget is null)firstTarget=targetElement;
                    else if(firstTarget.Value!=targetElement)throw StructureMalformed(c.Origin);
                }
                ReportIdTreeFinding(c,PdfStructureInspectionFindingCode.DuplicateStructureIdentifier,
                    expectedElementIndex:firstTarget,actualElementIndex:firstTarget);
            }
            c.Reserve(32);c.Add(uniqueEntries,entries[i]);i=end;
        }
        if(uniqueEntries.Count>ids.Count)throw StructureMalformed(c.Origin);
        bool missingEntry=uniqueEntries.Count<ids.Count;
        foreach(var entry in uniqueEntries)
        {
            c.Node();var key=((Text)entry.Key).Bytes;
            if(entry.Entry is not Reference reference)throw StructureMalformed(c.Origin);
            if(!data.ElementIndex.TryGetValue(reference,out int actualElement))
            {
                bool admittedNonElement=data.PageIndex.ContainsKey(reference)
                    ||data.ObjectIndex.ContainsKey(reference)
                    ||data.StreamIndex.ContainsKey(reference)
                    ||data.RootReference is { } rootReference&&reference.Equals(rootReference);
                int expectedNonElementIndex=-1;
                bool matchingAdmittedId=!missingEntry&&ids.TryGetValue(key,out expectedNonElementIndex);
                if(matchingAdmittedId&&admittedNonElement)
                {
                    ReportIdTreeFinding(c,PdfStructureInspectionFindingCode.IdTreeValueNotElement,
                        expectedElementIndex:expectedNonElementIndex);
                    continue;
                }
                var resolvedTarget=await c.Resolve(entry.Entry).ConfigureAwait(false);
                if(matchingAdmittedId&&resolvedTarget is Null or Boolean or Number or Name or Text)
                {
                    ReportIdTreeFinding(c,PdfStructureInspectionFindingCode.IdTreeValueNotElement,
                        expectedElementIndex:expectedNonElementIndex);
                    continue;
                }
                throw StructureMalformed(c.Origin);
            }
            if(!ids.TryGetValue(key,out int expectedElement))
            {
                if(missingEntry)throw StructureMalformed(c.Origin);
                ReportIdTreeFinding(c,PdfStructureInspectionFindingCode.IdTreeKeyWithoutElementId,
                    actualElementIndex:actualElement);
                continue;
            }
            if(actualElement!=expectedElement)
            {
                if(missingEntry)throw StructureMalformed(c.Origin);
                ReportIdTreeFinding(c,PdfStructureInspectionFindingCode.IdTreeElementMismatch,
                    expectedElementIndex:expectedElement,actualElementIndex:actualElement);
            }
        }
        if(missingEntry)
        {
            int entryIndex=0;
            foreach(var pair in ids)
            {
                c.Node();
                if(entryIndex>=uniqueEntries.Count
                    ||StructureCompare(c,pair.Key,((Text)uniqueEntries[entryIndex].Key).Bytes)!=0)
                {
                    ReportIdTreeFinding(c,PdfStructureInspectionFindingCode.MissingIdTreeEntry,
                        expectedElementIndex:pair.Value);
                    continue;
                }
                entryIndex++;
            }
        }
    }

    private void ReportIdTreeFinding(StructureContext context,PdfStructureInspectionFindingCode code,
        int? expectedElementIndex=null,int? actualElementIndex=null)
    {
        var finding=new PdfStructureInspectionFinding(code,ExpectedElementIndex:expectedElementIndex,
            ActualElementIndex:actualElementIndex);
        if(StructureInspectionDiagnostics is { } diagnostics)
        {diagnostics.Add(context,finding);return;}
        var error=StructureMalformed(context.Origin);error.StructureInspectionFinding=finding;throw error;
    }

    private void ReportParentTreeFinding(StructureContext context,PdfStructureInspectionFinding finding,
        int parentTreeKey,int arrayIndex)
    {
        if(StructureInspectionDiagnostics is { } diagnostics)
        {diagnostics.AddParentTree(context,finding,parentTreeKey,arrayIndex);return;}
        var error=StructureMalformed(context.Origin);error.StructureInspectionFinding=finding;throw error;
    }
}
