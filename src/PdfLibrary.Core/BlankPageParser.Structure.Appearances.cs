namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class SourceStructureAppearanceSlot(Reference? owner,int page,int annotation,
        PdfStructureAppearanceKind kind,byte[]? state)
    {
        internal readonly Reference? Owner=owner;
        internal readonly int Page=page,Annotation=annotation;
        internal readonly PdfStructureAppearanceKind Kind=kind;
        internal readonly byte[]? State=state;
        internal bool Shared;
    }
    private Reference? structureAppearanceAdmissionOwner;

    // Only slot metadata is indexed here. Actual stream/resource/content
    // admission remains the existing all-state appearance traversal.
    private async ValueTask IndexSourceStructureAppearances(SourceStructureData data)
    {
        if(data.AppearanceSlotsIndexed)return;
        var c=data.Context;
        for(int p=0;p<data.Pages.Count;p++)
        {
            if(await c.Get(data.Pages[p].Dictionary,"Annots").ConfigureAwait(false) is not Array annots)continue;
            for(int i=0;i<annots.Items.Count;i++)
            {
                c.Node();var raw=annots.Items[i];if(await c.Resolve(raw).ConfigureAwait(false) is not Dictionary annotation)continue;
                if(await c.Get(annotation,"AP").ConfigureAwait(false) is not Dictionary ap)continue;
                foreach(var pair in ap.Items)
                {
                    c.Node();PdfStructureAppearanceKind kind;
                    if(Matches(pair.Key,"N"))kind=PdfStructureAppearanceKind.Normal;
                    else if(Matches(pair.Key,"R"))kind=PdfStructureAppearanceKind.Rollover;
                    else if(Matches(pair.Key,"D"))kind=PdfStructureAppearanceKind.Down;
                    else continue;
                    if(pair.Value is Reference reference)
                    {
                        var header=c.Asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
                        if(header.Stream){Add(reference,null);continue;}
                    }
                    if(await c.Resolve(pair.Value).ConfigureAwait(false) is not Dictionary states)continue;
                    foreach(var entry in states.Items){c.Node();if(entry.Value is Reference stream)Add(stream,entry.Key);}
                    void Add(Reference stream,byte[]? state)
                    {
                        c.Node();if(data.AppearanceSlots.TryGetValue(stream,out var prior)){prior.Shared=true;return;}
                        c.Reserve(256);data.AppearanceSlots.Add(stream,new(raw as Reference,p,i,kind,state is null?null:StructureBytes(c,state)));
                    }
                }
            }
        }
        data.AppearanceSlotsIndexed=true;
    }

    private void AdmitSourceStructureAppearanceSlot(Reference stream,Reference? owner,PdfStructureAppearanceKind kind,byte[]? state)
    {
        if(sourceStructure is not { } data||!data.StreamIndex.TryGetValue(stream,out int index))return;
        var c=data.Context;c.Node();var domain=data.Streams[index];var slot=domain.Appearance;
        if(slot is null||slot.Shared)throw SourceObjectBoundary("I46-appearance-stream-owner-domain",c.Origin);
        if(owner is null||slot.Owner!=owner||slot.Kind!=kind||!SameState(slot.State,state))throw StructureMalformed(c.Origin);
        domain.AppearanceAdmitted=true;
        bool SameState(byte[]? left,byte[]? right)
        {
            if(left is null||right is null)return left is null&&right is null;
            c.Work(left.Length+right.Length);return left.AsSpan().SequenceEqual(right);
        }
    }

    private void BeginSourceStructureProgram(TextProgram state,Reference? identity,bool formRoot)
    {
        state.StructureAppearanceExecution=false;
        if(!formRoot||identity is null||sourceStructure is not { } data||!data.StreamIndex.TryGetValue(identity,out int index))return;
        var stream=data.Streams[index];if(stream.Appearance is not { } slot)return;
        if(!stream.AppearanceAdmitted||structureAppearanceAdmissionOwner!=slot.Owner)throw SourceObjectBoundary("I46-appearance-stream-owner-domain",data.Context.Origin);
        state.StructureAppearanceExecution=!stream.AppearanceWitnessed;
    }
    private void CompleteSourceStructureProgram(TextProgram state,Reference? identity,bool formRoot)
    {
        if(formRoot&&identity is not null&&sourceStructure is { } data&&data.StreamIndex.TryGetValue(identity,out int index)
            &&data.Streams[index].Appearance is not null)data.Streams[index].AppearanceWitnessed=true;
        state.StructureAppearanceExecution=false;
    }
}
