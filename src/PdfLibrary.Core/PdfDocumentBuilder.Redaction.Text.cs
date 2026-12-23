namespace PdfLibrary;

internal sealed partial class PdfRedactionCandidate
{
    internal void PruneFonts(PdfRedactionFontBinding[] bindings)=>builder.PruneRedactionFonts(bindings);
}

public sealed partial class PdfDocumentBuilder
{
    private readonly HashSet<CopiedPdfObject> redactionRetiredFontObjects=[];

    internal void PruneRedactionFonts(PdfRedactionFontBinding[] bindings)
    {
        var operation=redactionParent!;operation.Reserve(256);
        var roots=new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        foreach(var binding in bindings)
        {
            operation.Work(1);var resources=Resolve(pages[binding.Page].Copied!.Resources);
            foreach(var entry in resources.Entries)
            {
                operation.Work(1);if(!entry.Name.AsSpan().SequenceEqual("Font"u8))continue;
                foreach(var font in Resolve(entry.Value).Entries)
                {
                    operation.Work(1);
                    if(!font.Name.AsSpan().SequenceEqual(binding.Name))continue;
                    if(binding.Source is {} source&&(font.Value.Target is not {} target||target.SourceObject!=source.Object||target.SourceGeneration!=source.Generation))
                        throw operation.Unsupported("I63-font-closure");
                    operation.Reserve(128);roots.Add(Resolve(font.Value));
                }
            }
        }
        // Each selected dictionary's complete original object closure must be
        // absent from the physical Save inventory, including shared maps/files.
        var pending=new List<CopiedPdfValue>();var seen=new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        foreach(var root in roots){operation.Reserve(128);pending.Add(root);}
        for(int at=0;at<pending.Count;at++)
        {
            operation.Work(1);var value=pending[at];operation.Reserve(128);if(!seen.Add(value))continue;
            if(value.Target is {} target)
            {operation.Reserve(128);redactionRetiredFontObjects.Add(target);operation.Edge(1);pending.Add(target.Value);}
            foreach(var item in value.Items){operation.Reserve(128);operation.Edge(1);pending.Add(item);}
            foreach(var entry in value.Entries){operation.Reserve(128);operation.Edge(1);pending.Add(entry.Value);}
        }
        foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects)
        {operation.Work(1);if(roots.Contains(obj.Value)){operation.Reserve(128);redactionRetiredFontObjects.Add(obj);}}
        for(int page=0;page<pageCount;page++)
        {
            var copied=pages[page].Copied!;var resources=Resolve(copied.Resources);
            operation.Reserve(128L+32L*resources.Entries.Length);var entries=resources.Entries.ToArray();bool changed=false;
            for(int index=0;index<entries.Length;index++)
            {
                operation.Work(1);if(!entries[index].Name.AsSpan().SequenceEqual("Font"u8))continue;
                var dictionary=Resolve(entries[index].Value);operation.Reserve(128L+32L*dictionary.Entries.Length);
                var retained=new List<CopiedPdfEntry>();
                foreach(var font in dictionary.Entries)
                {operation.Work(1);if(roots.Contains(Resolve(font.Value))){changed=true;continue;}retained.Add(font);}
                operation.Reserve(64L+32L*retained.Count);
                entries[index]=new(entries[index].Name,new(CopiedPdfKind.Dictionary,entries:retained.ToArray()));
            }
            if(changed)pages[page].Copied=copied with {Resources=new(CopiedPdfKind.Dictionary,entries:entries)};
        }
        pending.Clear();seen.Clear();roots.Clear();
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth=0;while(value.Kind==CopiedPdfKind.Reference)
            {operation.Work(1);if(++depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");value=value.Target?.Value??throw operation.Unsupported("I63-font-closure");}
            return value;
        }
    }
    private void AuditRedactionFontInventory(CopiedPdfObject obj)
    {if(redactionRetiredFontObjects.Contains(obj))throw redactionParent!.Unsupported("I63-font-closure");}
}
