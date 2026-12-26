namespace OpenNetPdf;

internal sealed partial class PdfRedactionCandidate
{
    internal PdfRedactionSourceIdentity[] PruneImages(PdfRedactionSourceIdentity[] identities)
        => builder.PruneImageRedactionResources(identities);
    internal void PreflightImageSoftMaskOwnership((PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] pairs)
        =>builder.PreflightImageSoftMaskOwnership(pairs);
    internal (PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] PreflightImageSoftMaskRemovalOwnership(
        PdfRedactionSourceIdentity[] parents)
        =>builder.PreflightImageSoftMaskRemovalOwnership(parents);
    internal void PreflightImageHardMaskOwnership((PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] pairs)
        =>builder.PreflightImageHardMaskOwnership(pairs);
    internal void PreflightImageHardMaskRemovalOwnership((PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] pairs)
        =>builder.PreflightImageHardMaskRemovalOwnership(pairs);
}

public sealed partial class PdfDocumentBuilder
{
    internal void PreflightImageSoftMaskOwnership((PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] pairs)
        =>PreflightImageSoftMaskOwnership(pairs,false);

    internal (PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] PreflightImageSoftMaskRemovalOwnership(
        PdfRedactionSourceIdentity[] parents)
    {
        var operation=redactionParent!;operation.Reserve(checked(128L+64L*parents.Length));
        var pairs=new (PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[parents.Length];
        for(int i=0;i<parents.Length;i++)
        {
            operation.Work(1);CopiedPdfObject? parent=null;int matches=0;
            foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects)
            {
                operation.Work(1);
                if(obj.SourceObject==parents[i].Object&&obj.SourceGeneration==parents[i].Generation){parent=obj;matches++;}
            }
            if(matches!=1||parent is null)throw operation.Unsupported("I64-image-mask-shared");
            if(parent.StreamKind!=CopiedPdfStreamKind.Image||parent.Value.Kind!=CopiedPdfKind.Dictionary)
                throw operation.Unsupported("I64-image-mask");
            CopiedPdfValue? edge=null;
            foreach(var entry in parent.Value.Entries)
            {operation.Work(entry.Name.Length+1);if(entry.Name.AsSpan().SequenceEqual("SMask"u8))edge=entry.Value;}
            if(edge is not{Kind:CopiedPdfKind.Reference,Target:{StreamKind:CopiedPdfStreamKind.Image,MaskImage:true,BaseImage:false} mask}
                ||mask.SourceObject is not{ } maskObject)
                throw operation.Unsupported("I64-image-mask");
            var parentWidth=ImageDimension(parent.Value,"Width"u8);var parentHeight=ImageDimension(parent.Value,"Height"u8);
            var maskWidth=ImageDimension(mask.Value,"Width"u8);var maskHeight=ImageDimension(mask.Value,"Height"u8);
            if(parentWidth!=maskWidth||parentHeight!=maskHeight)throw operation.Unsupported("I64-image-mask");
            ValidateCopiedImageSoftMaskRemovalProfile(mask);
            pairs[i]=(parents[i],new(maskObject,mask.SourceGeneration));
        }
        PreflightImageSoftMaskOwnership(pairs,true);
        var imageOperation=redactionParent as IPdfImageRedactionOperation
            ??throw operation.Unsupported("I63-image-required");
        foreach(var pair in pairs)
        {
            operation.Work(1);CopiedPdfObject? mask=null;
            foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects)
            {operation.Work(1);if(obj.SourceObject==pair.Mask.Object&&obj.SourceGeneration==pair.Mask.Generation)mask=obj;}
            if(mask is null||mask.Stream is not{ } encoded)throw operation.Unsupported("I64-image-mask");
            var width=ImageDimension(mask.Value,"Width"u8);var height=ImageDimension(mask.Value,"Height"u8);
            imageOperation.AdmitImage(width,height,1,8,encoded.LongLength);
        }
        return pairs;

        int ImageDimension(CopiedPdfValue dictionary,ReadOnlySpan<byte> name)
        {
            CopiedPdfValue? value=null;
            foreach(var entry in dictionary.Entries)
            {operation.Work(1);if(entry.Name.AsSpan().SequenceEqual(name))value=entry.Value;}
            int depth=0;
            while(value is{Kind:CopiedPdfKind.Reference})
            {operation.Work(1);if(++depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");value=value.Target?.Value;}
            if(value is not{Kind:CopiedPdfKind.Number,Integer:>0 and <=int.MaxValue} number)
                throw operation.Unsupported("I64-image-mask");
            return (int)number.Integer!.Value;
        }
    }

    private void ValidateCopiedImageSoftMaskRemovalProfile(CopiedPdfObject image)
    {
        var operation=redactionParent!;var dictionary=image.Value;
        ValidateCopiedImageSoftMask(image);
        CopiedPdfValue? Field(ReadOnlySpan<byte> name)
        {
            CopiedPdfValue? result=null;
            foreach(var entry in dictionary.Entries)
            {operation.Work(1);if(entry.Name.AsSpan().SequenceEqual(name))result=Resolve(entry.Value);}
            return result;
        }
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth=0;
            while(value.Kind==CopiedPdfKind.Reference)
            {operation.Work(1);if(++depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");value=value.Target?.Value??throw operation.Unsupported("I64-image-mask");}
            return value;
        }
        var width=Field("Width"u8);var bits=Field("BitsPerComponent"u8);
        if(width is not{Kind:CopiedPdfKind.Number,Integer:>0 and <=int.MaxValue}
            ||bits is not{Kind:CopiedPdfKind.Number,Integer:8})throw operation.Unsupported("I64-image-mask");
        var interpolation=Field("Interpolate"u8);
        if(interpolation is not null and not{Kind:CopiedPdfKind.Null}
            &&interpolation is not{Kind:CopiedPdfKind.Boolean,Integer:0})
            throw operation.Unsupported("I64-image-mask");
        var decode=Field("Decode"u8);
        if(decode is not null and not{Kind:CopiedPdfKind.Null})
        {
            if(decode is not{Kind:CopiedPdfKind.Array,Items.Length:2})throw operation.Unsupported("I64-image-mask");
            var low=Resolve(decode.Items[0]);var high=Resolve(decode.Items[1]);
            if(low.Kind!=CopiedPdfKind.Number||high.Kind!=CopiedPdfKind.Number
                ||!double.IsFinite(low.Real)||!double.IsFinite(high.Real)
                ||!(low.Real==0&&high.Real==1||low.Real==1&&high.Real==0))
                throw operation.Unsupported("I64-image-mask");
        }
        var filters=Field("Filter"u8);var parameters=Field("DecodeParms"u8);
        if(filters is null||filters.Kind==CopiedPdfKind.Null)
        {
            if(parameters is not null&&parameters.Kind!=CopiedPdfKind.Null)throw operation.Unsupported("I64-image-mask");
            return;
        }
        bool filterArray=filters.Kind==CopiedPdfKind.Array;
        CopiedPdfValue[] chain=filters.Kind switch
        {
            CopiedPdfKind.Name=>[filters],
            CopiedPdfKind.Array=>filters.Items,
            _=>throw operation.Unsupported("I64-image-mask")
        };
        if(chain.Length==0)throw operation.Unsupported("I64-image-mask");
        operation.Work(chain.Length);
        CopiedPdfValue?[] slots=new CopiedPdfValue?[chain.Length];
        if(parameters is not null&&parameters.Kind!=CopiedPdfKind.Null)
        {
            if(!filterArray&&chain.Length==1&&parameters.Kind==CopiedPdfKind.Dictionary)slots[0]=parameters;
            else if(parameters.Kind==CopiedPdfKind.Array&&parameters.Items.Length==chain.Length)
            {for(int i=0;i<chain.Length;i++){operation.Work(1);slots[i]=Resolve(parameters.Items[i]);}}
            else throw operation.Unsupported("I64-image-mask");
        }
        for(int i=0;i<chain.Length;i++)
        {
            operation.Work(1);var filter=Resolve(chain[i]);
            if(filter.Kind!=CopiedPdfKind.Name)throw operation.Unsupported("I64-image-mask");
            var name=filter.Bytes.AsSpan();bool terminal=name.SequenceEqual("DCTDecode"u8)||name.SequenceEqual("CCITTFaxDecode"u8)
                ||name.SequenceEqual("JBIG2Decode"u8)||name.SequenceEqual("JPXDecode"u8);
            bool upstream=name.SequenceEqual("ASCIIHexDecode"u8)||name.SequenceEqual("ASCII85Decode"u8)
                ||name.SequenceEqual("FlateDecode"u8)||name.SequenceEqual("LZWDecode"u8)||name.SequenceEqual("RunLengthDecode"u8);
            if(!terminal&&!upstream||terminal&&i!=chain.Length-1)throw operation.Unsupported("I64-image-mask");
            var slot=slots[i];if(slot is null||slot.Kind==CopiedPdfKind.Null)continue;
            if(slot.Kind!=CopiedPdfKind.Dictionary)throw operation.Unsupported("I64-image-mask");
            bool rowParametersSpecified=false;long predictorValue=1;
            foreach(var parameter in slot.Entries)
            {
                operation.Work(parameter.Name.Length+1);var key=parameter.Name.AsSpan();var value=Resolve(parameter.Value);
                if(name.SequenceEqual("DCTDecode"u8))
                {
                    if(!key.SequenceEqual("ColorTransform"u8)||value.Kind!=CopiedPdfKind.Number||value.Integer is not(0 or 1))
                        throw operation.Unsupported("I64-image-mask");
                }
                else if(name.SequenceEqual("FlateDecode"u8)||name.SequenceEqual("LZWDecode"u8))
                {
                    if(key.SequenceEqual("Predictor"u8))
                    {if(value.Kind!=CopiedPdfKind.Number||value.Integer is not(1 or 2 or >=10 and <=15))throw operation.Unsupported("I64-image-mask");predictorValue=value.Integer!.Value;}
                    else if(key.SequenceEqual("Colors"u8))
                    {if(value.Kind!=CopiedPdfKind.Number||value.Integer!=1)throw operation.Unsupported("I64-image-mask");rowParametersSpecified=true;}
                    else if(key.SequenceEqual("BitsPerComponent"u8))
                    {if(value.Kind!=CopiedPdfKind.Number||value.Integer!=8)throw operation.Unsupported("I64-image-mask");rowParametersSpecified=true;}
                    else if(key.SequenceEqual("Columns"u8))
                    {if(value.Kind!=CopiedPdfKind.Number||value.Integer!=width.Integer)throw operation.Unsupported("I64-image-mask");rowParametersSpecified=true;}
                    else if(!name.SequenceEqual("LZWDecode"u8)||!key.SequenceEqual("EarlyChange"u8)
                        ||value.Kind!=CopiedPdfKind.Number||value.Integer is not(0 or 1))throw operation.Unsupported("I64-image-mask");
                }
                else throw operation.Unsupported("I64-image-mask");
            }
            if(predictorValue==1&&rowParametersSpecified)
                throw operation.Unsupported("I64-image-mask");
        }
    }

    private void PreflightImageSoftMaskOwnership((PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] pairs,bool removal)
    {
        var operation=redactionParent!;operation.Reserve(checked(384L+256L*pairs.Length));
        var permitted=new Dictionary<CopiedPdfObject,CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var maskOwners=new Dictionary<CopiedPdfObject,CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        var masks=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        var groupMaskEdges=new Dictionary<CopiedPdfObject,CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var permittedEdgeUses=new Dictionary<CopiedPdfValue,int>(ReferenceEqualityComparer.Instance);
        foreach(var pair in pairs)
        {
            operation.Work(1);CopiedPdfObject? parent=null;CopiedPdfObject? mask=null;int parents=0,matches=0;
            foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects)
            {
                operation.Work(1);
                if(obj.SourceObject==pair.Parent.Object&&obj.SourceGeneration==pair.Parent.Generation){parent=obj;parents++;}
                if(obj.SourceObject==pair.Mask.Object&&obj.SourceGeneration==pair.Mask.Generation){mask=obj;matches++;}
            }
            if(parents!=1||matches!=1||parent is null||mask is null)
                throw operation.Unsupported(removal?"I64-image-mask-shared":"I64-image-mask");
            if(parent.StreamKind!=CopiedPdfStreamKind.Image||mask.StreamKind!=CopiedPdfStreamKind.Image
                ||!mask.MaskImage||mask.BaseImage||parent.Value.Kind!=CopiedPdfKind.Dictionary)
                throw operation.Unsupported("I64-image-mask");
            CopiedPdfValue? edge=null;
            foreach(var entry in parent.Value.Entries)
            {operation.Work(1);if(entry.Name.AsSpan().SequenceEqual("SMask"u8))edge=entry.Value;}
            if(edge is not {Kind:CopiedPdfKind.Reference}||!ReferenceEquals(edge.Target,mask))throw operation.Unsupported("I64-image-mask");
            if(permitted.TryGetValue(parent,out var prior)&&!ReferenceEquals(prior,edge))throw operation.Unsupported(removal?"I64-image-mask-shared":"I64-image-mask");
            if(maskOwners.TryGetValue(mask,out var priorParent)&&!ReferenceEquals(priorParent,parent))throw operation.Unsupported(removal?"I64-image-mask-shared":"I64-image-mask");
            permitted[parent]=edge;masks.Add(mask);
            permittedEdgeUses[edge]=0;
            maskOwners[mask]=parent;
            if(removal&&FindGroupSoftMaskBinding(parent,mask) is { } groupMaskEdge)
            {if(ReferenceEquals(edge,groupMaskEdge))throw operation.Unsupported("I64-image-mask-shared");operation.Reserve(96);groupMaskEdges.Add(mask,groupMaskEdge);permittedEdgeUses[groupMaskEdge]=0;}
        }
        var seen=new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);var pending=new List<(CopiedPdfValue Value,int Depth)>();
        foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects){operation.Work(1);pending.Add((obj.Value,0));}
        foreach(var page in pages){operation.Work(1);pending.Add((page.Copied!.Resources,0));pending.Add((page.Copied.Contents,0));}
        for(int at=0;at<pending.Count;at++)
        {
            operation.Work(1);var (value,depth)=pending[at];if(depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");
            if(value.Kind==CopiedPdfKind.Reference&&value.Target is { } target&&masks.Contains(target))
            {
                bool allowed=false;foreach(var edge in permitted.Values){operation.Work(1);if(ReferenceEquals(value,edge)){allowed=true;permittedEdgeUses[edge]=checked(permittedEdgeUses[edge]+1);break;}}
                if(!allowed&&groupMaskEdges.TryGetValue(target,out var groupEdge)&&ReferenceEquals(value,groupEdge))
                {allowed=true;permittedEdgeUses[groupEdge]=checked(permittedEdgeUses[groupEdge]+1);}
                if(!allowed)throw operation.Unsupported(removal?"I64-image-mask-shared":"I64-image-mask");
            }
            if(!seen.Add(value))continue;
            if(seen.Count>operation.MaximumObjects)throw operation.Limit("MaxProgramObjects");
            operation.Edge(checked((long)value.Items.Length+value.Entries.Length+(value.Target is null?0:1)));
            operation.Reserve(checked(128L+24L*(value.Items.Length+value.Entries.Length)));
            if(value.Target is { } reference)pending.Add((reference.Value,checked(depth+1)));
            foreach(var item in value.Items){operation.Work(1);pending.Add((item,checked(depth+1)));}
            foreach(var entry in value.Entries){operation.Work(1);pending.Add((entry.Value,checked(depth+1)));}
        }
        foreach(var edge in permittedEdgeUses)
        {operation.Work(1);if(edge.Value!=1)throw operation.Unsupported(removal?"I64-image-mask-shared":"I64-image-mask");}
        seen.Clear();pending.Clear();permitted.Clear();maskOwners.Clear();masks.Clear();
        groupMaskEdges.Clear();permittedEdgeUses.Clear();

        CopiedPdfValue? FindGroupSoftMaskBinding(CopiedPdfObject parent,CopiedPdfObject mask)
        {
            CopiedPdfValue? found=null;int groups=0;
            foreach(var batch in RedactionBatches())foreach(var form in batch.Objects)
            {
                operation.Work(1);
                if(form.StreamKind!=CopiedPdfStreamKind.Form||form.Value.Kind!=CopiedPdfKind.Dictionary
                    ||Field(form.Value,"Group") is null)continue;
                var resources=Field(form.Value,"Resources");if(resources is null)continue;
                resources=Resolve(resources);if(resources.Kind!=CopiedPdfKind.Dictionary)continue;
                var xobjectValue=Field(resources,"XObject");if(xobjectValue is null)continue;
                var xobjects=Resolve(xobjectValue);if(xobjects.Kind!=CopiedPdfKind.Dictionary)continue;
                CopiedPdfValue? parentEdge=null;CopiedPdfValue? maskEdge=null;
                foreach(var entry in xobjects.Entries)
                {
                    operation.Work(1);
                    if(entry.Value is not{Kind:CopiedPdfKind.Reference,Target:{ } target})continue;
                    if(ReferenceEquals(target,parent)){if(parentEdge is not null)throw operation.Unsupported("I64-image-group-closure");parentEdge=entry.Value;}
                    if(ReferenceEquals(target,mask)){if(maskEdge is not null)throw operation.Unsupported("I64-image-mask-shared");maskEdge=entry.Value;}
                }
                if(parentEdge is null||maskEdge is null)continue;
                if(xobjects.Entries.Length!=2)throw operation.Unsupported("I64-image-group-closure");
                if(++groups>1)throw operation.Unsupported("I64-image-mask-shared");
                found=maskEdge;
            }
            return found;
        }

        CopiedPdfValue? Field(CopiedPdfValue dictionary,string name)
        {foreach(var entry in dictionary.Entries){operation.Work(1);if(entry.Name.Length!=name.Length)continue;bool equal=true;for(int i=0;i<name.Length;i++){operation.Work(1);if(entry.Name[i]!=(byte)name[i]){equal=false;break;}}if(equal)return entry.Value;}return null;}

        CopiedPdfValue Resolve(CopiedPdfValue value)
        {int depth=0;while(value.Kind==CopiedPdfKind.Reference){operation.Work(1);if(++depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");value=value.Target?.Value??throw operation.Unsupported("I64-image-mask-shared");}return value;}
    }

    internal void PreflightImageHardMaskOwnership((PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] pairs)
        =>PreflightImageHardMaskOwnership(pairs,false);

    internal void PreflightImageHardMaskRemovalOwnership((PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] pairs)
        =>PreflightImageHardMaskOwnership(pairs,true);

    private void PreflightImageHardMaskOwnership((PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] pairs,bool allowGroupBinding)
    {
        var operation=redactionParent!;operation.Reserve(checked(256L+160L*pairs.Length));
        var owners=new Dictionary<CopiedPdfObject,(CopiedPdfObject Parent,CopiedPdfValue Edge,CopiedPdfObject? Group,CopiedPdfValue? GroupDictionary,CopiedPdfValue? GroupEdge)>(ReferenceEqualityComparer.Instance);
        var parentMasks=new Dictionary<CopiedPdfObject,CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        var edgeUses=new Dictionary<CopiedPdfObject,int>(ReferenceEqualityComparer.Instance);
        foreach(var pair in pairs)
        {
            operation.Work(1);CopiedPdfObject? parent=null;CopiedPdfObject? mask=null;int parentMatches=0,maskMatches=0;
            foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects)
            {
                operation.Work(1);
                if(obj.SourceObject==pair.Parent.Object&&obj.SourceGeneration==pair.Parent.Generation){parent=obj;parentMatches++;}
                if(obj.SourceObject==pair.Mask.Object&&obj.SourceGeneration==pair.Mask.Generation){mask=obj;maskMatches++;}
            }
            if(parentMatches!=1||maskMatches!=1||parent is null||mask is null
                ||parent.StreamKind!=CopiedPdfStreamKind.Image||mask.StreamKind!=CopiedPdfStreamKind.Image
                ||!mask.MaskImage||mask.BaseImage||parent.Value.Kind!=CopiedPdfKind.Dictionary)
                throw operation.Unsupported("I64-image-mask-shared");
            CopiedPdfValue? maskEdge=null;bool hasSoftMask=false;
            foreach(var entry in parent.Value.Entries)
            {
                operation.Work(1);
                if(entry.Name.AsSpan().SequenceEqual("Mask"u8))maskEdge=entry.Value;
                if(entry.Name.AsSpan().SequenceEqual("SMask"u8)&&entry.Value.Kind!=CopiedPdfKind.Null)hasSoftMask=true;
            }
            if(hasSoftMask||maskEdge is not{Kind:CopiedPdfKind.Reference}||!ReferenceEquals(maskEdge.Target,mask))
                throw operation.Unsupported("I64-image-mask-shared");
            if(parentMasks.ContainsKey(parent)||owners.ContainsKey(mask))throw operation.Unsupported("I64-image-mask-shared");
            CopiedPdfObject? owningGroup=null;CopiedPdfValue? owningGroupDictionary=null;CopiedPdfValue? groupEdge=null;
            if(allowGroupBinding)
            {
                int groupBindings=0;
                foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects)
                {
                    operation.Work(1);
                    if(obj.StreamKind!=CopiedPdfStreamKind.Form||obj.Value.Kind!=CopiedPdfKind.Dictionary
                        ||FindField(obj.Value,"Group") is null)continue;
                    var resources=FindField(obj.Value,"Resources");if(resources is null)continue;
                    var resourceDictionary=ResolveValue(resources);var xobjectsValue=FindField(resourceDictionary,"XObject");
                    if(xobjectsValue is null)continue;
                    var xobjects=ResolveValue(xobjectsValue);if(xobjects.Kind!=CopiedPdfKind.Dictionary)continue;
                    bool containsParent=false;
                    foreach(var entry in xobjects.Entries)
                    {
                        operation.Work(1);
                        if(entry.Value.Kind==CopiedPdfKind.Reference&&ReferenceEquals(entry.Value.Target,parent))
                            containsParent=true;
                        if(entry.Value.Kind!=CopiedPdfKind.Reference||!ReferenceEquals(entry.Value.Target,mask))continue;
                        if(owningGroup is not null)throw operation.Unsupported("I64-image-mask-shared");
                        owningGroup=obj;owningGroupDictionary=xobjects;groupEdge=entry.Value;groupBindings++;
                    }
                    if(ReferenceEquals(owningGroup,obj)&&!containsParent)
                        throw operation.Unsupported("I64-image-mask-shared");
                }
                if(groupBindings>1)throw operation.Unsupported("I64-image-mask-shared");
            }
            owners.Add(mask,(parent,maskEdge,owningGroup,owningGroupDictionary,groupEdge));parentMasks.Add(parent,mask);edgeUses.Add(mask,0);
        }

        var seen=new HashSet<(CopiedPdfValue Value,CopiedPdfObject? Owner)>();
        var pending=new List<(CopiedPdfValue Value,int Depth,CopiedPdfObject? Owner,bool DirectMaskEdge)>();
        foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects)
        {operation.Work(1);operation.Reserve(32);pending.Add((obj.Value,0,obj,false));}
        foreach(var page in pages)
        {operation.Work(1);operation.Reserve(64);pending.Add((page.Copied!.Resources,0,null,false));pending.Add((page.Copied.Contents,0,null,false));}
        for(int at=0;at<pending.Count;at++)
        {
            operation.Work(1);var (value,depth,owner,directMaskEdge)=pending[at];
            if(depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");
            if(value.Kind==CopiedPdfKind.Reference&&value.Target is { } target&&owners.TryGetValue(target,out var expectedOwner))
            {
                bool parentEdge=directMaskEdge&&ReferenceEquals(owner,expectedOwner.Parent)&&ReferenceEquals(value,expectedOwner.Edge);
                bool groupEdgeUse=directMaskEdge&&expectedOwner.Group is not null&&ReferenceEquals(owner,expectedOwner.Group)
                    &&ReferenceEquals(value,expectedOwner.GroupEdge);
                if(!parentEdge&&!groupEdgeUse)
                    throw operation.Unsupported("I64-image-mask-shared");
                edgeUses[target]=checked(edgeUses[target]+1);
            }
            if(!seen.Add((value,owner)))continue;
            if(seen.Count>operation.MaximumObjects)throw operation.Limit("MaxProgramObjects");
            operation.Edge(checked((long)value.Items.Length+value.Entries.Length));
            operation.Reserve(checked(64L+24L*(value.Items.Length+value.Entries.Length)));
            foreach(var item in value.Items)
            {operation.Work(1);operation.Reserve(32);pending.Add((item,checked(depth+1),owner,false));}
            foreach(var entry in value.Entries)
            {
                operation.Work(1);operation.Reserve(32);
                bool direct=owner is not null&&ReferenceEquals(value,owner.Value)
                    &&entry.Name.AsSpan().SequenceEqual("Mask"u8);
                if(!direct&&owner is not null)
                    foreach(var expectedGroup in owners.Values)
                    {
                        operation.Work(1);
                        if(ReferenceEquals(owner,expectedGroup.Group)&&ReferenceEquals(value,expectedGroup.GroupDictionary)
                            &&ReferenceEquals(entry.Value,expectedGroup.GroupEdge)){direct=true;break;}
                    }
                pending.Add((entry.Value,checked(depth+1),owner,direct));
            }
        }
        foreach(var pair in edgeUses)
        {
            operation.Work(1);
            var expectedEdgeUses=owners[pair.Key].Group is null?1:2;
            if(pair.Value!=expectedEdgeUses)throw operation.Unsupported("I64-image-mask-shared");
        }
        seen.Clear();pending.Clear();owners.Clear();parentMasks.Clear();edgeUses.Clear();

        CopiedPdfValue? FindField(CopiedPdfValue dictionary,string key)
        {
            foreach(var entry in dictionary.Entries)
            {
                operation.Work(1);
                if(entry.Name.Length!=key.Length)continue;
                bool matches=true;
                for(int i=0;i<key.Length;i++)
                {
                    operation.Work(1);
                    if(entry.Name[i]!=(byte)key[i]){matches=false;break;}
                }
                if(matches)return entry.Value;
            }
            return null;
        }
        CopiedPdfValue ResolveValue(CopiedPdfValue value)
        {
            int depth=0;
            while(value.Kind==CopiedPdfKind.Reference)
            {
                operation.Work(1);
                if(++depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");
                value=value.Target?.Value??throw operation.Unsupported("I64-image-mask-shared");
            }
            return value;
        }
    }

    // This is the unpublished candidate only. Replace each page's resource root
    // independently; do not mutate source/import dictionary or alias owners.
    internal PdfRedactionSourceIdentity[] PruneImageRedactionResources(PdfRedactionSourceIdentity[] identities)
    {
        var b = redactionParent!;
        b.Reserve(checked(256L + 128L * identities.Length));
        var retired = new HashSet<PdfRedactionSourceIdentity>();
        foreach (var identity in identities) { b.Work(1); retired.Add(identity); }
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            b.Work(1);
            if (!Selected(obj)) continue;
            if (obj.StreamKind != CopiedPdfStreamKind.Image) throw b.Unsupported("I64-image-closure");
            // Encoded shared codec auxiliaries may contain selected pixel
            // representatives. Retire their complete physical identity too;
            // the final serializer audit refuses any remaining outside use.
            b.Reserve(256); var pending = new List<CopiedPdfValue>(); var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
            pending.Add(obj.Value);
            for (int at = 0; at < pending.Count; at++)
            {
                b.Work(1); var value = pending[at]; if (!seen.Add(value)) continue;
                b.Reserve(checked(192L + 32L * (value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1))));
                b.Edge(checked((long)value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1)));
                foreach (var child in value.Items) { b.Work(1); pending.Add(child); }
                foreach (var child in value.Entries) { b.Work(1); pending.Add(child.Value); }
                if (value.Target is { } target)
                {
                    if (target.StreamKind == CopiedPdfStreamKind.ImageGlobals)
                    {
                        if (target.SourceObject is not { } source) throw b.Unsupported("I64-image-closure");
                        b.Reserve(128); retired.Add(new(source, target.SourceGeneration));
                    }
                    if (seen.Add(target)) pending.Add(target.Value);
                }
            }
            pending.Clear(); seen.Clear();
        }
        for (int page = 0; page < pageCount; page++)
        {
            b.Work(1); var old = pages[page].Copied!;
            var resources = Resolve(old.Resources);
            if (resources.Kind == CopiedPdfKind.Null) continue;
            if (resources.Kind != CopiedPdfKind.Dictionary) throw b.Unsupported("I64-image-closure");
            int index = -1;
            for (int i = 0; i < resources.Entries.Length; i++)
            { b.Work(1); if (resources.Entries[i].Name.AsSpan().SequenceEqual("XObject"u8)) index = i; }
            if (index < 0) continue;
            var xobjects = Resolve(resources.Entries[index].Value);
            if (xobjects.Kind == CopiedPdfKind.Null) continue;
            if (xobjects.Kind != CopiedPdfKind.Dictionary) throw b.Unsupported("I64-image-closure");
            int keep = 0;
            foreach (var entry in xobjects.Entries) { b.Work(1); if (!Removed(entry.Value)) keep++; }
            if (keep == xobjects.Entries.Length) continue;
            b.Reserve(checked(256L + 32L * (keep + resources.Entries.Length))); b.Work(keep + resources.Entries.Length);
            var retained = new CopiedPdfEntry[keep]; int next = 0;
            foreach (var entry in xobjects.Entries) { b.Work(1); if (!Removed(entry.Value)) retained[next++] = entry; }
            var rootEntries = (CopiedPdfEntry[])resources.Entries.Clone();
            rootEntries[index] = new(rootEntries[index].Name, new(CopiedPdfKind.Dictionary, entries: retained));
            var replacement = new CopiedPdfValue(CopiedPdfKind.Dictionary, entries: rootEntries);
            pages[page].Copied = old with { Resources = replacement };
            redactionResources![page] = replacement;
        }
        foreach(var batch in RedactionBatches())foreach(var form in batch.Objects)
        {
            b.Work(1);if(form.StreamKind!=CopiedPdfStreamKind.Form||form.Value.Kind!=CopiedPdfKind.Dictionary)continue;
            int resourcesIndex=-1;
            for(int i=0;i<form.Value.Entries.Length;i++)
            {b.Work(1);if(form.Value.Entries[i].Name.AsSpan().SequenceEqual("Resources"u8))resourcesIndex=i;}
            if(resourcesIndex<0)continue;
            var resources=Resolve(form.Value.Entries[resourcesIndex].Value);
            if(resources.Kind==CopiedPdfKind.Null)continue;
            if(resources.Kind!=CopiedPdfKind.Dictionary)throw b.Unsupported("I64-image-form-profile");
            int xobjectIndex=-1;
            for(int i=0;i<resources.Entries.Length;i++)
            {b.Work(1);if(resources.Entries[i].Name.AsSpan().SequenceEqual("XObject"u8))xobjectIndex=i;}
            if(xobjectIndex<0)continue;
            var xobjects=Resolve(resources.Entries[xobjectIndex].Value);
            if(xobjects.Kind==CopiedPdfKind.Null)continue;
            if(xobjects.Kind!=CopiedPdfKind.Dictionary)throw b.Unsupported("I64-image-form-profile");
            int keep=0;
            foreach(var entry in xobjects.Entries){b.Work(1);if(!Removed(entry.Value))keep++;}
            if(keep==xobjects.Entries.Length)continue;
            b.Reserve(checked(256L+32L*(keep+resources.Entries.Length+form.Value.Entries.Length)));b.Work(keep+resources.Entries.Length+form.Value.Entries.Length);
            var retained=new CopiedPdfEntry[keep];int next=0;
            foreach(var entry in xobjects.Entries){b.Work(1);if(!Removed(entry.Value))retained[next++]=entry;}
            var resourceEntries=(CopiedPdfEntry[])resources.Entries.Clone();
            resourceEntries[xobjectIndex]=new(resourceEntries[xobjectIndex].Name,new(CopiedPdfKind.Dictionary,entries:retained));
            var replacementResources=new CopiedPdfValue(CopiedPdfKind.Dictionary,entries:resourceEntries);
            var formEntries=(CopiedPdfEntry[])form.Value.Entries.Clone();
            formEntries[resourcesIndex]=new(formEntries[resourcesIndex].Name,replacementResources);
            form.Value=new(CopiedPdfKind.Dictionary,entries:formEntries);
        }
        b.Reserve(checked(64L + 16L * retired.Count)); b.Work(retired.Count);
        var result = retired.ToArray(); retired.Clear(); return result;

        bool Selected(CopiedPdfObject obj)
        {
            if (obj.SourceObject is not { } source) return false;
            foreach (var identity in identities) { b.Work(1); if (identity.Object == source && identity.Generation == obj.SourceGeneration) return true; }
            return false;
        }
        bool Removed(CopiedPdfValue value)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                b.Work(1); if (++depth > b.MaximumDepth) throw b.Limit("MaxDepth");
                var target = value.Target ?? throw b.Unsupported("I64-image-closure");
                if (Selected(target)) return true;
                value = target.Value;
            }
            return false;
        }
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                b.Work(1); if (++depth > b.MaximumDepth) throw b.Limit("MaxDepth");
                value = (value.Target ?? throw b.Unsupported("I64-image-closure")).Value;
            }
            return value;
        }
    }

    // Shared Attach calls this for every copied image, including unused resource
    // bindings. That prevents a hidden mask/alternative role from bypassing the
    // ordinary invocation observer's selected initial profile.
    private void ValidateImageRedactionObject(CopiedPdfObject image)
    {
        var b = redactionParent!;
        var value = image.Value;
        if (value.Kind != CopiedPdfKind.Dictionary) throw b.Unsupported("I64-image-closure");
        if(image.MaskImage)ValidateCopiedImageSoftMask(image);
        bool hasSoftMask=false;
        foreach(var item in value.Entries)
        {b.Work(1);if(item.Name.AsSpan().SequenceEqual("SMask"u8)&&item.Value.Kind==CopiedPdfKind.Reference){hasSoftMask=true;break;}}
        foreach (var entry in value.Entries)
        {
            b.Work(entry.Name.Length + 1);
            var name = entry.Name.AsSpan();
            if(name.SequenceEqual("SMask"u8))
            {
                if(entry.Value.Kind==CopiedPdfKind.Null)continue;
                if(entry.Value.Kind==CopiedPdfKind.Reference&&entry.Value.Target is {StreamKind:CopiedPdfStreamKind.Image,MaskImage:true,BaseImage:false})continue;
                throw b.Unsupported("I64-image-mask");
            }
            if(name.SequenceEqual("Mask"u8)&&entry.Value.Kind==CopiedPdfKind.Reference
                &&entry.Value.Target is {StreamKind:CopiedPdfStreamKind.Image,MaskImage:true,BaseImage:false} hardMask)
            {
                if(hasSoftMask)throw b.Unsupported("I64-image-mask");
                ValidateCopiedImageHardMask(hardMask);continue;
            }
            if(hasSoftMask&&name.SequenceEqual("Mask"u8))throw b.Unsupported("I64-image-mask");
            if(hasSoftMask&&name.SequenceEqual("Matte"u8)&&entry.Value.Kind!=CopiedPdfKind.Null)throw b.Unsupported("I64-image-mask");
            if(hasSoftMask&&name.SequenceEqual("SMaskInData"u8))
            {
                var alpha=entry.Value;int nesting=0;
                while(alpha.Kind==CopiedPdfKind.Reference){b.Work(1);if(++nesting>b.MaximumDepth)throw b.Limit("MaxDepth");alpha=alpha.Target?.Value??throw b.Unsupported("I64-image-mask");}
                if(alpha.Kind!=CopiedPdfKind.Number||alpha.Integer!=0)throw b.Unsupported("I64-image-mask");
            }
            if (name.SequenceEqual("Length"u8) || name.SequenceEqual("Type"u8) || name.SequenceEqual("Subtype"u8)
                || name.SequenceEqual("Width"u8) || name.SequenceEqual("Height"u8) || name.SequenceEqual("BitsPerComponent"u8)
                || name.SequenceEqual("ColorSpace"u8) || name.SequenceEqual("Decode"u8) || name.SequenceEqual("Interpolate"u8)
                || name.SequenceEqual("Intent"u8) || name.SequenceEqual("Filter"u8) || name.SequenceEqual("DecodeParms"u8)) continue;
            var raw = entry.Value;
            int depth = 0;
            while (raw.Kind == CopiedPdfKind.Reference)
            { b.Work(1); if (++depth > b.MaximumDepth) throw b.Limit("MaxDepth"); raw = (raw.Target ?? throw b.Unsupported("I64-image-closure")).Value; }
            if (name.SequenceEqual("ImageMask"u8) && raw.Kind == CopiedPdfKind.Boolean) continue;
            if (name.SequenceEqual("SMaskInData"u8) && raw.Kind == CopiedPdfKind.Number && raw.Integer is 0 or 1) continue;
            if (name.SequenceEqual("Mask"u8) && raw.Kind == CopiedPdfKind.Array)
            { ValidateCopiedImageColorKey(value, raw); continue; }
            if (raw.Kind == CopiedPdfKind.Null && (name.SequenceEqual("Mask"u8) || name.SequenceEqual("SMask"u8)
                || name.SequenceEqual("Matte"u8) || name.SequenceEqual("OC"u8))) continue;
            throw b.Unsupported(name.SequenceEqual("Mask"u8) || name.SequenceEqual("SMask"u8) || name.SequenceEqual("ImageMask"u8)
                || name.SequenceEqual("SMaskInData"u8) || name.SequenceEqual("Matte"u8) ? "I64-image-mask" : "I64-image-closure");
        }
    }

    private void ValidateCopiedImageHardMask(CopiedPdfObject image)
    {
        var b=redactionParent!;var value=image.Value;
        if(image.BaseImage||value.Kind!=CopiedPdfKind.Dictionary)throw b.Unsupported("I64-image-mask");
        CopiedPdfValue? width=null,height=null,bits=null,stencil=null,decode=null;
        foreach(var entry in value.Entries)
        {
            b.Work(entry.Name.Length+1);var name=entry.Name.AsSpan();
            if(name.SequenceEqual("Length"u8)||name.SequenceEqual("Type"u8)||name.SequenceEqual("Subtype"u8)
                ||name.SequenceEqual("Width"u8)||name.SequenceEqual("Height"u8)||name.SequenceEqual("BitsPerComponent"u8)
                ||name.SequenceEqual("ImageMask"u8)||name.SequenceEqual("Decode"u8)||name.SequenceEqual("Interpolate"u8)
                ||name.SequenceEqual("Intent"u8)||name.SequenceEqual("Filter"u8)||name.SequenceEqual("DecodeParms"u8))
            {
                var resolved=Resolve(entry.Value);
                if(name.SequenceEqual("Width"u8))width=resolved;
                else if(name.SequenceEqual("Height"u8))height=resolved;
                else if(name.SequenceEqual("BitsPerComponent"u8))bits=resolved;
                else if(name.SequenceEqual("ImageMask"u8))stencil=resolved;
                else if(name.SequenceEqual("Decode"u8))decode=resolved;
                continue;
            }
            throw b.Unsupported("I64-image-mask");
        }
        if(width is not{Kind:CopiedPdfKind.Number,Integer:>0 and <=int.MaxValue}
            ||height is not{Kind:CopiedPdfKind.Number,Integer:>0 and <=int.MaxValue}
            ||bits is not null&&bits is not{Kind:CopiedPdfKind.Number,Integer:1}
            ||stencil is not{Kind:CopiedPdfKind.Boolean,Integer:1})throw b.Unsupported("I64-image-mask");
        if(decode is not null&&(decode is not{Kind:CopiedPdfKind.Array,Items.Length:2}
            ||decode.Items[0] is not{Kind:CopiedPdfKind.Number} low||decode.Items[1] is not{Kind:CopiedPdfKind.Number} high
            ||!(low.Real==0&&high.Real==1||low.Real==1&&high.Real==0)))throw b.Unsupported("I64-image-mask");

        CopiedPdfValue Resolve(CopiedPdfValue item)
        {
            int depth=0;while(item.Kind==CopiedPdfKind.Reference)
            {b.Work(1);if(++depth>b.MaximumDepth)throw b.Limit("MaxDepth");item=item.Target?.Value??throw b.Unsupported("I64-image-mask");}
            return item;
        }
    }

    private void ValidateCopiedImageSoftMask(CopiedPdfObject image)
    {
        var b=redactionParent!;var value=image.Value;
        if(image.BaseImage||value.Kind!=CopiedPdfKind.Dictionary)throw b.Unsupported("I64-image-mask");
        foreach(var entry in value.Entries)
        {
            b.Work(entry.Name.Length+1);
            if(entry.Name.AsSpan().SequenceEqual("Length"u8)||entry.Name.AsSpan().SequenceEqual("Type"u8)
                ||entry.Name.AsSpan().SequenceEqual("Subtype"u8)||entry.Name.AsSpan().SequenceEqual("Width"u8)
                ||entry.Name.AsSpan().SequenceEqual("Height"u8)||entry.Name.AsSpan().SequenceEqual("BitsPerComponent"u8)
                ||entry.Name.AsSpan().SequenceEqual("ColorSpace"u8)||entry.Name.AsSpan().SequenceEqual("Decode"u8)
                ||entry.Name.AsSpan().SequenceEqual("Interpolate"u8)||entry.Name.AsSpan().SequenceEqual("Filter"u8)
                ||entry.Name.AsSpan().SequenceEqual("DecodeParms"u8))continue;
            throw b.Unsupported("I64-image-mask");
        }
        CopiedPdfValue? Field(ReadOnlySpan<byte> name)
        {
            foreach(var entry in value.Entries){b.Work(1);if(entry.Name.AsSpan().SequenceEqual(name))return Resolve(entry.Value);}
            return null;
        }
        var width=Field("Width"u8);var height=Field("Height"u8);var bits=Field("BitsPerComponent"u8);var color=Field("ColorSpace"u8);
        if(width is not{Kind:CopiedPdfKind.Number,Integer:>0}||height is not{Kind:CopiedPdfKind.Number,Integer:>0}
            ||bits is not{Kind:CopiedPdfKind.Number,Integer:8}
            ||color is not{Kind:CopiedPdfKind.Name} gray||!gray.Bytes.AsSpan().SequenceEqual("DeviceGray"u8))
            throw b.Unsupported("I64-image-mask");
        var interpolate=Field("Interpolate"u8);
        if(interpolate is not null&&interpolate is not{Kind:CopiedPdfKind.Boolean,Integer:0})throw b.Unsupported("I64-image-mask");
        var decode=Field("Decode"u8);
        if(decode is not null)
        {
            if(decode is not{Kind:CopiedPdfKind.Array,Items.Length:2})throw b.Unsupported("I64-image-mask");
            var low=decode.Items[0];var high=decode.Items[1];
            if(low.Kind!=CopiedPdfKind.Number||high.Kind!=CopiedPdfKind.Number
                ||!(low.Real==0&&high.Real==1||low.Real==1&&high.Real==0))throw b.Unsupported("I64-image-mask");
        }
        CopiedPdfValue Resolve(CopiedPdfValue item)
        {
            int depth=0;while(item.Kind==CopiedPdfKind.Reference)
            {b.Work(1);if(++depth>b.MaximumDepth)throw b.Limit("MaxDepth");item=item.Target?.Value??throw b.Unsupported("I64-image-mask");}
            return item;
        }
    }

    private void ValidateCopiedImageColorKey(CopiedPdfValue image, CopiedPdfValue ranges)
    {
        var builder = redactionParent!;
        CopiedPdfValue? Field(string name)
        {
            foreach (var entry in image.Entries)
                if (entry.Name.AsSpan().SequenceEqual(System.Text.Encoding.ASCII.GetBytes(name)))
                {
                    var value = entry.Value; int depth = 0;
                    while (value.Kind == CopiedPdfKind.Reference)
                    { builder.Work(1); if (++depth > builder.MaximumDepth) throw builder.Limit("MaxDepth"); value = (value.Target ?? throw builder.Unsupported("I64-image-mask")).Value; }
                    return value;
                }
            return null;
        }
        var color = Field("ColorSpace");
        int components = color is { Kind: CopiedPdfKind.Name } && color.Bytes.AsSpan().SequenceEqual("DeviceGray"u8) ? 1
            : color is { Kind: CopiedPdfKind.Name } && color.Bytes.AsSpan().SequenceEqual("DeviceRGB"u8) ? 3
            : color is { Kind: CopiedPdfKind.Name } && color.Bytes.AsSpan().SequenceEqual("DeviceCMYK"u8) ? 4 : 0;
        var bits = Field("BitsPerComponent");
        if (components == 0 || bits is not { Kind: CopiedPdfKind.Number, Integer: 1 or 2 or 4 or 8 or 16 }
            || ranges.Items.Length != 2 * components) throw builder.Unsupported("I64-image-mask");
        int maximum = (1 << (int)bits.Integer!.Value) - 1, low = 0;
        for (int i = 0; i < ranges.Items.Length; i++)
        {
            var range = ranges.Items[i];
            builder.Work(1);
            if (range.Kind != CopiedPdfKind.Number || range.Integer is not >= 0 || range.Integer > maximum
                || i % 2 == 1 && range.Integer < low)
                throw builder.Unsupported("I64-image-mask");
            low = (int)range.Integer!.Value;
        }
    }
}
