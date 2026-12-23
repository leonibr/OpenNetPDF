namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class SourceStructureObject(Reference reference, Dictionary dictionary, PdfStructureObjectKind kind, int key, int element)
    {
        internal readonly Reference Reference = reference;
        internal readonly Dictionary Dictionary = dictionary;
        internal readonly PdfStructureObjectKind Kind = kind;
        internal readonly int Key = key, Element = element;
        internal bool Inverse;
        internal readonly System.Collections.Generic.Dictionary<int,int> Pages = new();
        internal readonly HashSet<int> Observed = new();
    }

    private async ValueTask AddSourceStructureObject(SourceStructureData data, int element, int page, Dictionary objr)
    {
        var c = data.Context;
        if (element < 0) throw StructureMalformed(c.Origin);
        await c.Closed(objr, "Type", "Pg", "Obj").ConfigureAwait(false);
        if (!TryGet(objr, "Obj", out var raw) || raw is not Reference identity) throw StructureMalformed(c.Origin);
        int index;
        if (data.ObjectIndex.TryGetValue(identity, out index))
        { if (data.Objects[index].Element != element) throw StructureMalformed(c.Origin); }
        else
        {
            var header = c.Asynchronous ? await ReadImportObjectAsync(identity).ConfigureAwait(false) : ReadImportObject(identity);
            if (header.Value is not Dictionary dictionary) throw StructureUnsupported(c.Origin);
            var subtype = await c.Get(dictionary, "Subtype").ConfigureAwait(false) as Name ?? throw StructureMalformed(c.Origin);
            PdfStructureObjectKind kind;
            if (header.Stream)
                kind = Matches(subtype.Bytes, "Image") ? PdfStructureObjectKind.ImageXObject : Matches(subtype.Bytes, "Form") ? PdfStructureObjectKind.FormXObject : throw StructureUnsupported(c.Origin);
            else kind = PdfStructureObjectKind.Annotation;
            if (await c.Get(dictionary, "StructParents").ConfigureAwait(false) is not null) throw StructureMalformed(c.Origin);
            if (await c.Get(dictionary, "StructParent").ConfigureAwait(false) is not Number { Integer: >= 0 and <= int.MaxValue } number) throw StructureMalformed(c.Origin);
            int key = (int)number.Integer!.Value;
            if (data.PageKeys.ContainsKey(key) || data.ObjectKeys.ContainsKey(key) || data.StreamKeys.ContainsKey(key)) throw StructureMalformed(c.Origin);
            c.Reserve(512); c.Node(); index = data.Objects.Count;
            data.ObjectIndex.Add(identity,index); data.ObjectKeys.Add(key,index);
            c.Add(data.Objects,new SourceStructureObject(identity,dictionary,kind,key,element));
        }
        var target = data.Objects[index]; int annotation = -1;
        c.Reserve(192);
        if (target.Kind == PdfStructureObjectKind.Annotation)
        {
            if (await c.Get(data.Pages[page].Dictionary,"Annots").ConfigureAwait(false) is not Array annots) throw StructureMalformed(c.Origin);
            for (int i=0;i<annots.Items.Count;i++)
            { c.Node(); if (annots.Items[i] is Reference actual && actual == identity) { if(annotation>=0)throw StructureMalformed(c.Origin); annotation=i; } }
            if (annotation<0) throw StructureMalformed(c.Origin);
            target.Observed.Add(page);
        }
        if (!target.Pages.TryAdd(page,annotation)) throw SourceObjectBoundary("I46-object-duplicate-page-reference",c.Origin);
        c.Content(); c.Reserve(160); c.Add(data.Elements[element].Children,new SourceStructureItem(-1,page,-1,index));
    }

    private PdfException SourceObjectBoundary(string boundary,long? origin=null)
    { var failure=new PdfException("UnsupportedFeature",budget.OperationName,featureId:"PDF-055",sourceOffset:origin??sourceStructure?.Context.Origin); failure.Data["PdfLibrary.UnsupportedBoundary"]=boundary; return failure; }

    private async ValueTask AdmitSourceStructureObjectParent(Dictionary dictionary, Reference? identity, bool asynchronous)
    {
        if(sourceStructure is { } objects)
            for(int slot=0;slot<2;slot++)
            {string key=slot==0?"SMask":"Mask";objects.Context.Node();if(TryGet(dictionary,key,out var child)&&child is Reference reference)RefuseSourceStructureNonordinaryTarget(reference);}
        if (!TryGet(dictionary,"StructParent",out var raw)) return;
        var resolved = asynchronous ? await PatternResolveAsync(raw).ConfigureAwait(false) : PatternResolve(raw);
        if (resolved is Null) return;
        if (sourceStructure is not { } data)
        {
            if (CanDeferStructureAdmissionOnOpen) return;
            throw SourceObjectBoundary("I46-structure-parent-without-root");
        }
        var c=data.Context; c.Node();
        if (resolved is not Number {Integer:>=0 and <=int.MaxValue} number)throw StructureMalformed(c.Origin);
        if(identity is null || !data.ObjectIndex.TryGetValue(identity,out int index) || data.Objects[index].Key != number.Integer)throw StructureMalformed(c.Origin);
        if(data.Objects[index].Kind!=PdfStructureObjectKind.Annotation && (structureNonordinaryResourceDepth!=0||formAppearanceContext is not null||annotationGeometryObserver is not null||currentTransparencyResource?.MaskSource==true))
            throw SourceObjectBoundary("I46-object-rendering-domain");
    }

    private void AdmitSourceStructureObjectParent(Dictionary dictionary, Reference? identity)
    {
        var pending=AdmitSourceStructureObjectParent(dictionary,identity,false);
        if(!pending.IsCompleted)throw new InvalidOperationException("Synchronous structure object admission suspended.");
        pending.GetAwaiter().GetResult();
    }

    private bool ObserveSourceStructureObject(Reference identity, bool nonordinary, bool executing=true)
    {
        if(sourceStructure is not { } data) return false;
        var c=data.Context;c.Node();
        if(!data.ObjectIndex.TryGetValue(identity,out int index))return false;
        var target=data.Objects[index];
        if(target.Kind==PdfStructureObjectKind.Annotation)throw StructureMalformed(c.Origin);
        if(nonordinary||structureNonordinaryResourceDepth!=0||formAppearanceContext is not null||currentTransparencyResource?.MaskSource==true)throw SourceObjectBoundary("I46-object-rendering-domain");
        if(!executing || structureWitnessPage is not { } page || data.Completed)return false;
        if(!target.Pages.ContainsKey(page))throw SourceObjectBoundary("I46-object-rendering-domain");
        if(data.Pages[page].Active)throw SourceObjectBoundary("I46-object-overlap");
        foreach(var stream in data.Streams){c.Node();if(stream.Domain.Active)throw SourceObjectBoundary("I46-object-overlap",c.Origin);}
        if(!target.Observed.Contains(page)){c.Reserve(128);target.Observed.Add(page);}
        return true;
    }
    private int structureNonordinaryResourceDepth;
    private void RefuseSourceStructureNonordinaryTarget(Reference identity)
    {if(sourceStructure is { } data){data.Context.Node();if(data.ObjectIndex.ContainsKey(identity))throw SourceObjectBoundary("I46-object-rendering-domain");if(data.StreamIndex.ContainsKey(identity))throw SourceObjectBoundary("I46-stream-rendering-domain");}}

    private bool IsSourceStructurePatternRoot(Reference? identity)
    {
        if(identity is null)return false;
        for(var pattern=sourcePatternDefinitions;pattern is not null;pattern=pattern.Next)
        {budget.Work(1);if(pattern.Kind==1&&pattern.Type==1&&(pattern.Stream==identity||pattern.Identity is Reference reference&&reference==identity))return true;}
        return false;
    }
    private void RequireSourceStructureObjectAncestor(Reference ancestor)
    {
        if(sourceStructure is not { } data)return;
        data.Context.Node();if(data.ObjectIndex.ContainsKey(ancestor))throw SourceObjectBoundary("I46-object-overlap");
        if(IsSourceStructurePatternRoot(ancestor))throw SourceObjectBoundary("I46-object-rendering-domain");
    }
}
