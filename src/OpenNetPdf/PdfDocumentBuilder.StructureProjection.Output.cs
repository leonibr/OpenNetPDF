namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct StructureProjectionOutput(CopiedPdfObject Target,CopiedPdfValue Value,CopiedPdfValue? Output);
    private sealed class StructureProjectionOutputPlan
    {
        internal StructureProjectionOutput[] Values=[];
        internal GroupRecording[] RetiredGroups=[];
        internal long Storage;
        internal CopiedPdfValue ValueFor(CopiedPdfObject target,Action<long> work)
        {foreach(var item in Values){work(1);if(ReferenceEquals(item.Target,target))return item.Value;}return target.Value;}
        internal void Apply()
        {foreach(var item in Values){item.Target.Value=item.Value;item.Target.FormOutputValue=item.Output;}foreach(var group in RetiredGroups)group.RetiredStructure=true;}
        internal void Clear(){Values=[];RetiredGroups=[];}
    }

    private StructureProjectionOutputPlan StageStructureProjectionOutput(StructureProjectionRemovalPlan semantic,Page[] candidate,
        StructureResourceLimits limits,Action<long> reserve,Action<long> release,Action<long> work,Action check,string operation,
        Func<CopiedPdfObject,CopiedPdfValue> value,Func<CopiedPdfObject,CopiedPdfValue?> output)
    {
        var c=new StructureImportContext(limits,reserve,work,check,operation);c.Reserve(128);
        var plan=new StructureProjectionOutputPlan();int nativeCount=0,groupCount=0;
        foreach(var binding in semantic.RetiredObjects){c.Work();if(binding.Target is CopiedPdfObject)nativeCount++;}
        foreach(var domain in semantic.RetiredDomains){c.Work();if(domain.Stream is GroupRecording)groupCount++;}
        plan.Values=c.Array<StructureProjectionOutput>(nativeCount,24);plan.RetiredGroups=c.Array<GroupRecording>(groupCount,IntPtr.Size);int at=0,g=0;
        foreach(var binding in semantic.RetiredObjects)
        {
            c.Work();
            if(binding.Kind!=PdfStructureObjectKind.Annotation)
            {
                if(binding.Target is CopiedPdfObject native)
                {
                    foreach(var page in candidate)foreach(var use in page.Copied?.StructureResourceUses??[])
                    {c.Work();if(ReferenceEquals(use,native))throw c.Unsupported("I46-object-resource-component-cut");}
                }
                else
                {
                    using var borrowed=PatternOperation.Borrow(this,operation,c.Work,c.Reserve,n=>{release(n);c.Storage-=n;},check);
                    var actual=CollectStructureRenderingPages(binding.Target,borrowed);
                    if(actual.Nonordinary||actual.Overlap)throw c.Unsupported("I46-object-resource-component-cut");
                    foreach(var page in candidate)foreach(var used in actual.Pages)
                    {c.Work();if(ReferenceEquals(page,used))throw c.Unsupported("I46-object-resource-component-cut");}
                }
            }
            if(binding.Target is CopiedPdfObject target)
            {
                var body=Strip(value(target));var visual=output(target);
                plan.Values[at++]=new(target,body,visual is null?null:Strip(visual));
            }
        }
        foreach(var domain in semantic.RetiredDomains)
        {
            c.Work();if(domain.Stream is not GroupRecording group)continue;
            foreach(var page in candidate)
            {c.Work();if(CountStructureStreamCalls(page,group,c.Work,operation)!=0)throw c.Unsupported("I46-object-resource-component-cut");}
            plan.RetiredGroups[g++]=group;
        }
        c.Work(checked(1L+nativeCount+groupCount));c.Check();plan.Storage=c.Storage;return plan;

        CopiedPdfValue Strip(CopiedPdfValue body)
        {
            if(body.Kind!=CopiedPdfKind.Dictionary)throw new InvalidOperationException("A retired structure target has no dictionary.");int count=0;
            foreach(var entry in body.Entries){c.Work();if(!CopiedKey(entry.Name,"StructParent",c.Work))count++;}
            var entries=c.Array<CopiedPdfEntry>(count,24);int index=0;
            foreach(var entry in body.Entries){c.Work();if(!CopiedKey(entry.Name,"StructParent",c.Work))entries[index++]=entry;}
            c.Reserve(128);return new(CopiedPdfKind.Dictionary,entries:entries);
        }
    }
}
