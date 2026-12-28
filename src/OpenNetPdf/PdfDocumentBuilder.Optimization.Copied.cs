namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class OptimizationNode(CopiedPdfObject value)
    {
        internal readonly CopiedPdfObject Object=value;
        internal readonly List<(int Node,int Weight)> Children=[];
        internal int DirectDepth;
        internal int Height;
        internal byte State;
        internal bool Cycle;
    }
    private struct OptimizationValuePair(CopiedPdfValue a,CopiedPdfValue b)
    {internal CopiedPdfValue A=a,B=b;internal int Next;internal bool Started;}

    private void StageOptimizationCopied(OptimizationPlan plan)
    {
        plan.Reserve(2048);
        var nodes=new List<OptimizationNode>();
        var indices=new Dictionary<CopiedPdfObject,int>(ReferenceEqualityComparer.Instance);
        var held=new HashSet<object>(ReferenceEqualityComparer.Instance);
        try
        {
            for(var binding=authoredStructure?.FirstObject;binding is not null;binding=binding.Next)
            {plan.Work(1);plan.Reserve(128);held.Add(binding.Target);}
            for(var scope=authoredStructure?.FirstPage;scope is not null;scope=scope.Next)
            {plan.Work(1);if(scope.Stream is { } stream){plan.Reserve(128);held.Add(stream);}}
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            foreach(var obj in batch.Objects)
            {
                plan.Work(1);if(!obj.SaveReachable||obj.ContentEditImage is not null||obj.FormFont is not null)continue;
                plan.Object();
                if(held.Contains(obj)||obj.AnnotationPageIdentity is not null||obj.AnnotationOptionalIdentity is not null
                    ||obj.FormOutputValue is not null||obj.FormParagraphRecipe is not null||IdentityKeys(obj.Value,plan))
                {plan.Notice(PdfOptimizationReason.IdentityPreserved);continue;}
                if(obj.StreamKind is CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.TilingPattern)
                {plan.Notice(PdfOptimizationReason.ExecutableResourcePreserved);continue;}
                if(!Role(obj))continue;
                if(OptimizationStream(obj) is {Length:var size}&&size>plan.Limits.Stream)throw plan.Limit("MaxOptimizationStreamBytes");
                plan.Reserve(384);indices.Add(obj,nodes.Count);nodes.Add(new(obj));
            }
            // Direct values already belong to bounded independent copied owners;
            // only source-free graph indices and traversal state are allocated.
            if(nodes.Count==0)return;
            int depth=(int)Math.Min(plan.Limits.Depth,Math.Max(1L,copiedObjectCount)*CopiedEmitFrameCapacity);
            if(depth>Array.MaxLength/2)throw plan.Limit("MaxOptimizationAccountedStorageBytes");
            long frameStorage=checked(256L+64L*depth+8L*depth);plan.Reserve(frameStorage);
            CopiedPdfValue[]? values=null;int[]? next=null;int[]? stack=null;int[]? childAt=null;int[]? pathDepth=null;
            try
            {
                plan.Work(10L*depth);values=new CopiedPdfValue[depth];next=new int[depth];stack=new int[depth];childAt=new int[depth];pathDepth=new int[depth];
                for(int i=0;i<nodes.Count;i++)Gather(nodes[i]);
                for(int root=0;root<nodes.Count;root++)
                {
                    plan.Work(1);if(nodes[root].State!=0)continue;
                    int used=1;stack[0]=root;childAt[0]=0;pathDepth[0]=0;nodes[root].State=1;
                    while(used!=0)
                    {
                        plan.Work(1);int current=stack[used-1];var node=nodes[current];
                        if(childAt[used-1]==node.Children.Count)
                        {
                            long height=node.DirectDepth;
                            if(!node.Cycle)foreach(var dependency in node.Children)
                            {
                                plan.Work(1);if(nodes[dependency.Node].Cycle)continue;
                                height=Math.Max(height,(long)dependency.Weight+nodes[dependency.Node].Height);
                            }
                            if(height>depth)throw plan.Limit("MaxOptimizationDepth");
                            node.Height=(int)height;node.State=2;stack[--used]=0;continue;
                        }
                        var edge=node.Children[childAt[used-1]++];int child=edge.Node;plan.Edge();
                        if(nodes[child].State==1)
                        {
                            for(int at=used-1;at>=0;at--)
                            {plan.Work(1);nodes[stack[at]].Cycle=true;if(stack[at]==child)break;}
                            continue;
                        }
                        long offset=(long)pathDepth[used-1]+edge.Weight;
                        if(nodes[child].State==2)
                        {if(offset+nodes[child].Height>depth)throw plan.Limit("MaxOptimizationDepth");continue;}
                        if(offset+nodes[child].DirectDepth>depth)throw plan.Limit("MaxOptimizationDepth");
                        if(used==depth)throw plan.Limit("MaxOptimizationDepth");
                        pathDepth[used]=(int)offset;stack[used]=child;childAt[used++]=0;nodes[child].State=1;
                    }
                }
                for(int i=0;i<nodes.Count;i++)
                {
                    var current=nodes[i];plan.Work(1);
                    if(current.Cycle){plan.Notice(PdfOptimizationReason.CyclicResourcePreserved);continue;}
                    CopiedPdfObject? representative=null;
                    for(int j=0;j<nodes.Count;j++)
                    {
                        plan.Edge();var previous=nodes[j];if(previous.Cycle||plan.CopiedAliases.ContainsKey(previous.Object))continue;
                        if(previous.Object.SaveObject>=current.Object.SaveObject
                            ||representative is not null&&previous.Object.SaveObject>=representative.SaveObject)continue;
                        if(!SameObject(current.Object,previous.Object))continue;
                        representative=previous.Object;
                    }
                    if(representative is null)continue;
                    plan.Alias(current.Object.SaveObject,representative.SaveObject,1);
                    plan.Reserve(192);plan.CopiedAliases.Add(current.Object,representative);
                }
                void Gather(OptimizationNode node)
                {
                    plan.Work(depth); // Failure-safe clearing of the reusable reference frame.
                    int used=1;values![0]=OptimizationValue(node.Object.FormOutputValue??node.Object.Value);next![0]=0;
                    try
                    {
                        while(used!=0)
                        {
                            plan.Work(1);node.DirectDepth=Math.Max(node.DirectDepth,used);var value=OptimizationValue(values[used-1]);int cursor=next[used-1];
                            if(cursor==0&&value.Kind==CopiedPdfKind.Reference&&value.Target is { } target)
                            {
                                if(!indices.TryGetValue(target,out int child)&&target.SaveReachable&&!held.Contains(target)
                                    &&target.StreamKind==CopiedPdfStreamKind.None&&target.AnnotationPageIdentity is null
                                    &&target.AnnotationOptionalIdentity is null&&target.FormOutputValue is null
                                    &&target.Value.Kind is CopiedPdfKind.Number or CopiedPdfKind.Boolean or CopiedPdfKind.Name or CopiedPdfKind.String or CopiedPdfKind.Array)
                                {plan.Reserve(384);child=nodes.Count;indices.Add(target,child);nodes.Add(new(target));}
                                if(indices.TryGetValue(target,out child)){plan.Edge();plan.Reserve(32);node.Children.Add((child,used));}
                            }
                            CopiedPdfValue? sub=value.Kind switch
                            {CopiedPdfKind.Array=>cursor<value.Items.Length?value.Items[cursor]:null,
                                CopiedPdfKind.Dictionary=>cursor<value.Entries.Length?value.Entries[cursor].Value:null,_=>null};
                            if(sub is null){values[--used]=null!;continue;}
                            next[used-1]++;
                            if(used==depth)throw plan.Limit("MaxOptimizationDepth");
                            plan.Edge();values[used]=sub;next[used++]=0;
                        }
                    }
                    finally{Array.Clear(values);}
                }
                bool SameObject(CopiedPdfObject a,CopiedPdfObject b)
                {
                    plan.Work(1);if(a.StreamKind!=b.StreamKind||a.Value.Kind!=b.Value.Kind||(OptimizationStream(a) is null)!=(OptimizationStream(b) is null))return false;
                    if(OptimizationStream(a) is { } bytes&&!plan.Bytes(bytes,OptimizationStream(b)!))return false;
                    long required=checked(128L+48L*depth);plan.Reserve(required);
                    OptimizationValuePair[]? pairs=null;
                    try
                    {
                        plan.Work(2L*depth);pairs=new OptimizationValuePair[depth];int used=1;pairs[0]=new(OptimizationValue(a.FormOutputValue??a.Value),OptimizationValue(b.FormOutputValue??b.Value));
                        while(used!=0)
                        {
                            var pair=pairs[used-1];plan.Edge();
                            var left=OptimizationValue(pair.A);var right=OptimizationValue(pair.B);
                            if(!pair.Started)
                            {
                                if(ReferenceEquals(left,right)){pairs[--used]=default;continue;}
                                if(left.Kind!=right.Kind||left.Integer!=right.Integer
                                    ||BitConverter.DoubleToInt64Bits(left.Real)!=BitConverter.DoubleToInt64Bits(right.Real)
                                    ||left.Items.Length!=right.Items.Length||left.Entries.Length!=right.Entries.Length
                                    ||!plan.Bytes(left.Bytes,right.Bytes))return false;
                                pairs[used-1].Started=true;
                            }
                            if(left.Kind==CopiedPdfKind.Reference&&pair.Next==0)
                            {
                                pairs[used-1].Next=1;
                                if(ReferenceEquals(left.Target,right.Target)){pairs[--used]=default;continue;}
                                if(left.Target is not { } lt||right.Target is not { } rt
                                    ||!indices.TryGetValue(lt,out int li)||!indices.TryGetValue(rt,out int ri)
                                    ||nodes[li].Cycle||nodes[ri].Cycle||lt.StreamKind!=rt.StreamKind||(OptimizationStream(lt) is null)!=(OptimizationStream(rt) is null))return false;
                                if(OptimizationStream(lt) is { } lb&&!plan.Bytes(lb,OptimizationStream(rt)!))return false;
                                Push(OptimizationValue(lt.FormOutputValue??lt.Value),OptimizationValue(rt.FormOutputValue??rt.Value));continue;
                            }
                            // One child per depth frame: wide arrays are not
                            // mistaken for deeply nested objects.
                            if(pair.Next<left.Entries.Length)
                            {
                                int at=pair.Next;pairs[used-1].Next++;
                                if(!plan.Bytes(left.Entries[at].Name,right.Entries[at].Name))return false;
                                Push(left.Entries[at].Value,right.Entries[at].Value);continue;
                            }
                            if(pair.Next<left.Items.Length)
                            {int at=pair.Next;pairs[used-1].Next++;Push(left.Items[at],right.Items[at]);continue;}
                            pairs[--used]=default;
                        }
                        return true;
                        void Push(CopiedPdfValue left,CopiedPdfValue right)
                        {
                            if(used==pairs.Length)throw plan.Limit("MaxOptimizationDepth");
                            pairs[used++]=new(left,right);
                        }
                    }
                    finally{if(pairs is not null)Array.Clear(pairs);pairs=null;plan.Release(required);}
                }
            }
            finally
            {
                if(values is not null)Array.Clear(values);if(next is not null)Array.Clear(next);
                if(stack is not null)Array.Clear(stack);if(childAt is not null)Array.Clear(childAt);
                if(pathDepth is not null)Array.Clear(pathDepth);
                values=null;next=stack=childAt=pathDepth=null;plan.Release(frameStorage);
            }
        }
        finally{foreach(var node in nodes)node.Children.Clear();nodes.Clear();indices.Clear();held.Clear();}
        bool Role(CopiedPdfObject obj)=>obj.StreamKind is CopiedPdfStreamKind.Image or CopiedPdfStreamKind.ImageGlobals
            or CopiedPdfStreamKind.IccProfile or CopiedPdfStreamKind.IndexedLookup or CopiedPdfStreamKind.FontProgram
            or CopiedPdfStreamKind.UnicodeMap or CopiedPdfStreamKind.GlyphMap or CopiedPdfStreamKind.SampledFunction or CopiedPdfStreamKind.MeshShading
            ||obj.StreamKind==CopiedPdfStreamKind.None&&FontDictionary(obj.Value);
        bool FontDictionary(CopiedPdfValue value)
        {
            if(value.Kind!=CopiedPdfKind.Dictionary)return false;
            foreach(var entry in value.Entries)
            {
                plan.Edge();
                if(entry.Name.AsSpan().SequenceEqual("Type"u8)&&entry.Value.Kind==CopiedPdfKind.Name)
                    return entry.Value.Bytes.AsSpan().SequenceEqual("Font"u8)||entry.Value.Bytes.AsSpan().SequenceEqual("FontDescriptor"u8);
            }
            return false;
        }
    }
    private static bool IdentityKeys(CopiedPdfValue value,OptimizationPlan plan)
    {
        if(value.Kind!=CopiedPdfKind.Dictionary)return false;
        foreach(var entry in value.Entries)
        {
            plan.Edge();var name=entry.Name.AsSpan();
            if(name.SequenceEqual("StructParent"u8)||name.SequenceEqual("StructParents"u8)||name.SequenceEqual("OC"u8)
                ||name.SequenceEqual("ID"u8)||name.SequenceEqual("Parent"u8)||name.SequenceEqual("Kids"u8)
                ||name.SequenceEqual("Pg"u8)||name.SequenceEqual("Metadata"u8)||name.SequenceEqual("PieceInfo"u8)
                ||name.SequenceEqual("A"u8)||name.SequenceEqual("AA"u8)||name.SequenceEqual("Dest"u8))return true;
        }
        return false;
    }
    private void ApplyOptimizationCopiedAliases()
    {
        if(optimizationPlan is not { } plan)return;
        foreach(var pair in plan.CopiedAliases)
        {plan.Work(1);pair.Key.SaveObject=plan.Canonical(pair.Value.SaveObject);}
        for(var batch=copiedBatches;batch is not null;batch=batch.Next)
        foreach(var obj in batch.Objects)
        {
            plan.Work(1);
            if(obj.SaveReachable&&(obj.ContentEditImage is not null||obj.FormFont is not null))obj.SaveObject=plan.Canonical(obj.SaveObject);
        }
    }
}
