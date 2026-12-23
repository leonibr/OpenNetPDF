namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    internal PdfStructureInspectionAccumulator? StructureInspectionDiagnostics { get; set; }

    private PdfException StructureMalformed(long origin)=>new("MalformedInput",budget.OperationName,featureId:"PDF-055",sourceOffset:origin);
    private PdfException StructureUnsupported(long origin)=>new("UnsupportedFeature",budget.OperationName,featureId:"PDF-055",sourceOffset:origin);

    internal sealed class StructureContext : IDisposable
    {
        internal readonly BlankPageParser Owner;
        internal readonly long Origin;
        internal readonly bool Asynchronous;
        internal readonly StructureResourceLimits Limits;
        internal long Storage,TextBytes;
        internal int Nodes,Elements,ContentItems,ParentEntries;
        internal StructureContext(BlankPageParser owner,long origin,bool asynchronous,StructureResourceLimits limits)
        {limits.Validate();Owner=owner;Origin=origin;Asynchronous=asynchronous;Limits=limits;Reserve(4096);}
        internal void Work(long n=1)=>Owner.budget.Work(n,Origin);
        internal void Reserve(long n){Owner.budget.Storage(n,Origin);Storage=checked(Storage+n);}
        internal void Release(long n){Owner.budget.ReleaseStorage(n);Storage-=n;}
        internal void Node(int n=1){Work(n);if(n>Limits.MaxStructureNodes-Nodes)throw Owner.budget.Limit("MaxStructureNodes",Origin);Nodes+=n;}
        internal void Element(){Node();if(Elements>=Limits.MaxStructureElements)throw Owner.budget.Limit("MaxStructureElements",Origin);Elements++;}
        internal void Content(){Node();if(ContentItems>=Limits.MaxStructureContentItems)throw Owner.budget.Limit("MaxStructureContentItems",Origin);ContentItems++;}
        internal void Parent(int n=1){Node(n);if(n>Limits.MaxStructureParentTreeEntries-ParentEntries)throw Owner.budget.Limit("MaxStructureParentTreeEntries",Origin);ParentEntries+=n;}
        internal void Depth(int n){Work();if(n>Limits.MaxStructureDepth)throw Owner.budget.Limit("MaxStructureDepth",Origin);}
        internal void Text(long n){Work(n);if(n>Limits.MaxStructureTextBytes-TextBytes)throw Owner.budget.Limit("MaxStructureTextBytes",Origin);TextBytes+=n;}
        internal ValueTask<Value> Resolve(Value value)=>Asynchronous?Owner.PatternResolveAsync(value):ValueTask.FromResult(Owner.PatternResolve(value));
        internal async ValueTask<Value?> Get(Dictionary d,string key)
        {Node();if(!Owner.TryGet(d,key,out var raw))return null;var value=await Resolve(raw).ConfigureAwait(false);return value is Null?null:value;}
        internal async ValueTask Closed(Dictionary dictionary,params string[] keys)
        {
            foreach(var pair in dictionary.Items)
            {
                Node();bool known=false;foreach(string key in keys){Work(pair.Key.Length+key.Length);if(Owner.Matches(pair.Key,key)){known=true;break;}}
                if(!known&&await Resolve(pair.Value).ConfigureAwait(false) is not Null)throw Owner.StructureUnsupported(Origin);
            }
        }
        internal void Add<T>(List<T> list,T value)
        {
            Node();if(list.Count==list.Capacity)
            {int size=(int)Math.Min(System.Array.MaxLength,Math.Max(4L,2L*list.Capacity));if(size<=list.Count)throw Owner.budget.Limit("MaxAccountedStorageBytes",Origin);Reserve(64L+32L*size);list.Capacity=size;}
            list.Add(value);
        }
        internal T[] Array<T>(int count,int size=16)
        {if(count<0||count>System.Array.MaxLength)throw Owner.budget.Limit("MaxAccountedStorageBytes",Origin);Reserve(96L+(long)size*count);Work(count);return new T[count];}
        internal T[] Freeze<T>(List<T> source)
        {var copy=Array<T>(source.Count);for(int i=0;i<copy.Length;i++){Work();copy[i]=source[i];}return copy;}
        public void Dispose(){Owner.budget.ReleaseStorage(Storage);Storage=0;}
    }

    private sealed class SourceStructureNode(Reference reference,Dictionary dictionary,int parent,int depth)
    {
        internal readonly Reference Reference=reference;
        internal readonly Dictionary Dictionary=dictionary;
        internal readonly int Parent=parent,Depth=depth;
        internal Reference? StoredParent;
        internal bool BrokenParentBacklink;
        internal int? Page,StoredPage;
        internal string Role="";
        internal string? ResolvedRole;
        internal string? Title,Language,Alternate,Actual,Expanded;
        internal byte[]? Id;
        internal readonly List<SourceStructureItem> Children=new();
    }
    private readonly record struct SourceStructureItem(int Element,int Page,int Mcid,int Object=-1,int Stream=-1,bool StreamOwner=false)
    {internal bool IsElement=>Element>=0;internal bool IsObject=>Object>=0;}
    private sealed class SourceStructureAssociation(int element,int page,int mcid)
    {
        internal readonly int Element=element,Page=page,Mcid=mcid;
        internal bool Inverse,Observed;
    }
    private readonly record struct SourceStructureMarker(int FormDepth,bool Structural);
    private sealed class SourceStructurePage(Reference reference,Dictionary dictionary)
    {
        internal readonly Reference Reference=reference;
        internal readonly Dictionary Dictionary=dictionary;
        internal int? ParentKey;
        // Null means no inverse owner; zero is an actual admitted empty array.
        // The full validated length includes trailing/null holes and is the
        // source MCID allocation high-water, never an unchecked source MCID.
        internal int? ParentArrayLength;
        internal readonly List<SourceStructureMarker> Markers=new();
        internal readonly HashSet<int> ActualMcids=new();
        internal int DiagnosticOrder;
        internal bool Active,Complete,InversePresent;
    }
    private readonly record struct SourceStructurePageFacts(int PageIndex,int? OriginalParentTreeKey,int? InverseArrayLength)
    {
        internal int NextMcid=>InverseArrayLength??0;
    }

    // A semantic copier may transfer these owned value records before disposing
    // the source acquisition. They hold no source dictionaries/references.
    private SourceStructurePageFacts[] CaptureSourceStructurePageFacts(SourceStructureData data)
    {
        if(!data.Completed)throw new InvalidOperationException("Structure acquisition is not complete.");
        var c=data.Context;var facts=c.Array<SourceStructurePageFacts>(data.Pages.Count,32);
        for(int i=0;i<facts.Length;i++)
        {c.Node();var page=data.Pages[i];facts[i]=new(i,page.ParentKey,page.ParentArrayLength);}
        return facts;
    }
    // Raw aliases below are private to this source acquisition. Only completed
    // detached snapshots cross the public boundary; import must copy/remap these
    // semantic identities before the source owner closes.
    private sealed class SourceStructureData(StructureContext context) : IDisposable
    {
        internal readonly StructureContext Context=context;
        internal Dictionary Root=null!;
        internal Reference? RootReference;
        internal readonly List<SourceStructureNode> Elements=new();
        internal readonly List<SourceStructureObject> Objects=new();
        internal readonly List<SourceStructureStream> Streams=new();
        internal readonly List<StructureImportResourceUse> ResourceUses=new();
        internal readonly System.Collections.Generic.Dictionary<Reference,int> StreamIndex=new();
        internal readonly System.Collections.Generic.Dictionary<int,int> StreamKeys=new();
        internal readonly System.Collections.Generic.Dictionary<Reference,SourceStructureAppearanceSlot> AppearanceSlots=new();
        internal bool AppearanceSlotsIndexed;
        internal readonly System.Collections.Generic.Dictionary<Reference,int> ObjectIndex=new();
        internal readonly System.Collections.Generic.Dictionary<int,int> ObjectKeys=new();
        internal readonly List<int> Roots=new();
        internal readonly List<SourceStructurePage> Pages=new();
        internal readonly System.Collections.Generic.Dictionary<Reference,int> ElementIndex=new(),PageIndex=new();
        internal readonly System.Collections.Generic.Dictionary<(int Page,int Mcid),SourceStructureAssociation> Associations=new();
        internal readonly System.Collections.Generic.Dictionary<int,int> PageKeys=new();
        internal readonly List<PdfStructureRoleMapping> Roles=new();
        internal readonly List<(byte[] Role,byte[] Mapped)> NativeRoles=new();
        internal SortedDictionary<byte[],byte[]> RoleIndex=null!;
        internal string? Language;
        internal PdfStructureMarkInfo? MarkInfo;
        internal PdfStructure? Snapshot;
        internal SourceStructureAttributeData? Attributes;
        internal SourceStructureResolvedAttributes[]? AttributeViews;
        internal bool HasUnresolvedRole;
        internal bool Completed;
        public void Dispose()
        {Snapshot=null;Attributes=null;AttributeViews=null;Root=null!;RootReference=null;Language=null;MarkInfo=null;Elements.Clear();Objects.Clear();ObjectIndex.Clear();ObjectKeys.Clear();Streams.Clear();ResourceUses.Clear();StreamIndex.Clear();StreamKeys.Clear();AppearanceSlots.Clear();Roots.Clear();Pages.Clear();ElementIndex.Clear();PageIndex.Clear();Associations.Clear();PageKeys.Clear();Roles.Clear();NativeRoles.Clear();RoleIndex?.Clear();Context.Dispose();}
    }
}
