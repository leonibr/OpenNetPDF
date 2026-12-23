namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private int savedOrdinaryContentPages, savedCopiedObjects;
    private bool copiedSaveInventoryPrepared;

    private void PreparePatternSaveInventory(Action<long> charge, string operation)
    {
        savedOrdinaryContentPages = 0;
        for (var i = 0; i < pageCount; i++)
        { charge(1); if (pages[i].Content is not null && !UsePatternPageScope(pages[i])) savedOrdinaryContentPages++; }
        savedCopiedObjects = copiedObjectCount;
        if (copiedBatches is null) return;
        // Embedded original-page Forms consume the old content bytes privately.
        // Only references from emitted scopes/resources enter this output inventory.
        var storage = 256 + ImportArrayStorage(copiedObjectCount, IntPtr.Size) + ImportArrayStorage(CopiedEmitFrameCapacity, 32);
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation); liveStorage += storage;
        CopiedPdfObject[]? pending = null; CopiedTransparencyFrame[]? frames = null;
        var queued = 0;
        try
        {
            charge(checked(storage + 2L * copiedObjectCount));
            pending = new CopiedPdfObject[copiedObjectCount]; frames = new CopiedTransparencyFrame[CopiedEmitFrameCapacity];
            copiedSaveInventoryPrepared = true;
            for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var item in batch.Objects) { charge(1); item.SaveObject = 0; item.SaveReachable = false; }
            for (var intent = outputIntents; intent is not null; intent = intent.Next)
            { charge(1); if (intent.Native is { } native) Visit(native); }
            foreach (var definition in nativeOptionalDefinitions) { charge(1); Visit(definition.Value); }
            foreach (var catalog in nativeOptionalCatalogs) { charge(1); Visit(catalog); }
            for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            { charge(1); if (batch.FormRoot is { } form) Visit(form); }
            for(var binding=authoredStructure?.FirstObject;binding is not null;binding=binding.Next)
            {charge(1);if(binding.Target is CopiedPdfObject obj)Visit(new(CopiedPdfKind.Reference,target:obj));}
            for(var scope=authoredStructure?.FirstPage;scope is not null;scope=scope.Next)
            {charge(1);if(scope.Stream is CopiedPdfObject obj)Visit(new(CopiedPdfKind.Reference,target:obj));}
            for (var links = navigationLinks; links is not null; links = links.Next)
            foreach (var link in links.Links) { charge(1); if (link.Native is { } native) Visit(native); }
            for (var i = 0; i < pageCount; i++)
            {
                charge(1); var page = pages[i];
                foreach (var slot in page.AnnotationOrder) { charge(1); if (slot.Annotation is { } annotation) Visit(annotation.Reference); }
                for (var image = page.Images; image is not null; image = image.Next)
                { charge(1); if (image.Use.Image.OptionalContentIdentity is NativeImageOptionalBinding binding) Visit(binding.Reference); }
                for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
                { charge(1); if (stamp.FlattenPaint is { } paint) { Visit(paint.AppearanceReference); if (paint.Membership is { } membership) Visit(membership); } }
                if (page.Copied is not { } copied) continue;
                Visit(copied.Resources);
                if (!UsePatternPageScope(page)) Visit(CopiedContentsRoot(copied.Contents, charge));
                if (page.Geometry?.ImportedTransparencyGroup is { } group) Visit(group);
            }
            for (var at = 0; at < queued; at++) { charge(1); Visit(pending[at].FormOutputValue??pending[at].Value); }
            savedCopiedObjects = 0;
            for (int at = 0; at < queued; at++)
            { charge(1); if (pending[at].ContentEditImage is null && pending[at].FormFont is null) savedCopiedObjects++; }
        }
        finally { pending = null; frames = null; liveStorage -= storage; }

        void Visit(CopiedPdfValue root)
        {
            var depth = 1; frames![0] = new() { Value = root };
            try
            {
                while (depth != 0)
                {
                    charge(1); ref var frame = ref frames[depth - 1]; var value = frame.Value;
                    if(frame.Next==0){value=OptimizationValue(value);frame.Value=value;}
                    if (frame.Next == 0 && value.Kind == CopiedPdfKind.Reference)
                    {
                        var target = value.Target ?? throw new InvalidOperationException("Unbound copied reference.");
                        if (target.SaveObject == 0 && !target.SaveReachable)
                        {
                            if (queued == pending!.Length) throw new InvalidOperationException("Copied closure exceeds its admitted object capacity.");
                            target.SaveReachable = true; pending[queued++] = target;
                        }
                    }
                    CopiedPdfValue? child = value.Kind switch
                    {
                        CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                        CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                        _ => null
                    };
                    if (child is null) { frames[--depth] = default; continue; }
                    if (depth == frames.Length) throw new InvalidOperationException("Copied direct depth exceeds its admitted profile.");
                    frames[depth++] = new() { Value = child };
                }
            }
            finally { if (depth != 0) Array.Clear(frames, 0, depth); }
        }
    }

    private void NumberCopiedSaveInventory(int first, Action<long> charge)
    {
        if (!copiedSaveInventoryPrepared) return;
        var next = first;
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        foreach (var item in batch.Objects)
        {
            charge(1); if (!item.SaveReachable) continue;
            if (item.FormFont is { } formFont)
            {
                int formNumber=checked(first-usedImageObjectCount-usedFontObjectCount);bool formFound=false;
                for(var use=usedFonts;use is not null;use=use.Next)
                {
                    charge(1);if(use.Id<=0)continue;
                    if(use.Shaped==item.FormFontShaped&&ReferenceEquals(use.Font,formFont)){item.SaveObject=formNumber;formFound=true;break;}
                    formNumber=checked(formNumber+FontObjectCount(use.Font));
                }
                if(!formFound)throw new InvalidOperationException("A form font is missing from the output inventory.");
                continue;
            }
            if (item.ContentEditImage is not { } image) { item.SaveObject = next++; continue; }
            int number = checked(first - usedImageObjectCount);
            bool found = false;
            for (var use = usedImages; use is not null; use = use.Next)
            {
                charge(1); if (use.Id <= 0) continue;
                if (ReferenceEquals(use.Image, image)) { item.SaveObject = number; found = true; break; }
                number = checked(number + use.Image.ObjectCount);
            }
            if (!found) throw new InvalidOperationException("A scoped edited image is missing from the output inventory.");
        }
        if (next - first != savedCopiedObjects) throw new InvalidOperationException("Copied output inventory mismatch.");
        ApplyOptimizationCopiedAliases();
    }

    private void ReleaseCopiedSaveInventory()
    {
        if (copiedSaveInventoryPrepared)
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        foreach (var item in batch.Objects) { item.SaveObject = -1; item.SaveReachable = false; }
        copiedSaveInventoryPrepared = false; savedOrdinaryContentPages = savedCopiedObjects = 0;
    }

    private static int CopiedOutputNumber(CopiedPdfObject item, int objectBase)
    {
        if (item.AnnotationPageIdentity is Page page) return checked(3 + page.Index);
        if (item.AnnotationOptionalIdentity is OptionalContentBinding binding && binding.Object > 0) return binding.Object;
        if (item.SaveObject == 0) throw new InvalidOperationException("An unreachable copied object cannot be emitted.");
        return item.SaveObject > 0 ? item.SaveObject : checked(objectBase + item.Index);
    }
}
