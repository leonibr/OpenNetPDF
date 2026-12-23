namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record PlaintextRetirementEntry(PdfImportPlaintext Owner, PdfImportPlaintext.Retirement Retirement,
        CopiedPdfBatch? Pages, CopiedAttachmentImport? Attachments);
    private sealed class PlaintextRetirementPlan(PdfDocumentBuilder owner, PlaintextRetirementEntry[] entries, long storage)
    {
        internal long Storage => storage;
        internal void Apply()
        {
            foreach (var entry in entries)
            {
                long released=entry.Retirement.Apply();
                owner.liveStorage -= released;
                if(entry.Attachments is { } attachmentOwner)attachmentOwner.Storage-=released;
                if (!entry.Owner.IsEmpty) continue;
                if (entry.Pages is { } pages) pages.Plaintext = null;
                if (entry.Attachments is { } attachments) attachments.Plaintext = null;
                if(entry.Pages is null&&entry.Attachments is null)owner.generatedPlaintext=null;
                if(entry.Attachments is { } finalAttachment)finalAttachment.Storage-=128;
                owner.liveStorage -= 128;
            }
            entries = []; owner.liveStorage -= storage;
        }
    }

    // A view of the current supported roots with the particular edit's unpublished
    // replacements. Resource/annotation survivor plans remain the source of truth.
    private PlaintextRetirementPlan? StagePlaintextRetirement(Action<long> reserve, Action<long> release, Action<long> work,
        Page[]? candidatePages = null, Page? changedPage = null, CopiedPdfPage? candidateCopied = null,
        AnnotationSlot[]? candidateAnnotations = null,
        Func<Page,AnnotationSlot[]?>? annotationsFor = null,
        Func<NavigationLink,CopiedPdfValue?>? linkFor = null,
        Func<CopiedPdfObject,CopiedPdfValue?>? valueFor = null,
        Func<CopiedPdfObject,CopiedPdfValue?>? outputFor = null,
        Func<CopiedPdfBatch,CopiedPdfValue?>? formRootFor = null,
        Action<Action<CopiedPdfValue>,Action<byte[]>>? extraRoots = null,
        Func<AttachmentDefinition,bool>? keepAttachment = null, CopiedPdfValue? candidatePortfolio = null,
        bool replacePortfolio = false, NativeOptionalDefinition[]? candidateOptionalDefinitions = null,
        CopiedPdfValue[]? candidateOptionalCatalogs = null, bool keepImportedOptionalCatalogs = true)
    {
        if (retainedAuthorization is null) return null;
        long scratch=0, retained=0; Scratch(1024);
        var bytes=new HashSet<byte[]>(ReferenceEqualityComparer.Instance);
        var objects=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        var pending=new List<CopiedPdfObject>();var plans=new List<PlaintextRetirementEntry>();
        Scratch(ImportArrayStorage(CopiedEmitFrameCapacity,16));work(CopiedEmitFrameCapacity);
        var frames=new RemovalFrame[CopiedEmitFrameCapacity];
        try
        {
            var selected=candidatePages??pages;int count=candidatePages?.Length??pageCount;
            for(int p=0;p<count;p++)
            {
                work(1);var page=selected[p];
                var nextAnnotations=annotationsFor?.Invoke(page)??(ReferenceEquals(page,changedPage)?candidateAnnotations:null);
                if(nextAnnotations is not null)
                    foreach(var slot in nextAnnotations)Slot(slot);
                else VisitPageAnnotations(page,formLifecycle?.Parts??[],(widget,link,note)=>
                {if(widget is not null)Root(widget.Native);if(link is not null&&(linkFor is null?link.Native:linkFor(link)) is { } native)Visit(native);if(note is not null)Root(note.Native);},work);
                var copied=ReferenceEquals(page,changedPage)&&candidateCopied is not null?candidateCopied:page.Copied;
                if(copied is not null){Visit(copied.Resources);Visit(copied.Contents);}
                if(page.Geometry?.ImportedTransparencyGroup is { } group)Visit(group);
                for(var stamp=page.Stamps;stamp is not null;stamp=stamp.Next)
                {work(1);if(stamp.FlattenPaint is { } paint){Visit(paint.AppearanceReference);if(paint.Membership is { } membership)Visit(membership);}}
                Surface(page);
            }
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            {
                work(1);var form=formRootFor is null?batch.FormRoot:formRootFor(batch);if(form is not null)Visit(form);
                if(keepImportedOptionalCatalogs&&nativeOptionalCatalogActive&&batch.OptionalCatalog is { } catalog)Visit(catalog);
            }
            foreach(var definition in candidateOptionalDefinitions??nativeOptionalDefinitions)Visit(definition.Value);
            foreach(var root in candidateOptionalCatalogs??nativeOptionalCatalogs)Visit(root);
            for(var intent=outputIntents;intent is not null;intent=intent.Next)
            {work(1);if(intent.Native is { } root)Visit(root);if(intent.CopiedProjection is { } projection)Bytes(projection.ProfileBytes);}
            for(var group=navigationLinks;group is not null;group=group.Next)
            {
                work(1);bool live=false;for(int p=0;p<count;p++){work(1);if(ReferenceEquals(selected[p],group.Page)){live=true;break;}}
                if(!live||annotationsFor?.Invoke(group.Page) is not null||ReferenceEquals(group.Page,changedPage)&&candidateAnnotations is not null)continue;
                foreach(var link in group.Links){work(1);if(link.Native is { } root)Visit(root);}
            }
            for(var group=transparencyGroups;group is not null;group=group.Next)Surface(group);
            for(var pattern=patterns;pattern is not null;pattern=pattern.Next)Surface(pattern);
            for(var item=attachments;item is not null;item=item.Next)
            {work(1);if(keepAttachment?.Invoke(item)==false)continue;if(item.Native is { } root)Visit(root);}
            if((replacePortfolio?candidatePortfolio:portfolio?.Native) is { } collection)Visit(collection);
            extraRoots?.Invoke(Visit,Bytes);
            for(int at=0;at<pending.Count;at++)
            {
                work(1);var obj=pending[at];
                var value=valueFor is null?obj.Value:valueFor(obj);
                if(value is not null&&obj.AnnotationPageIdentity is null&&obj.AnnotationOptionalIdentity is null)Visit(value);
                var output=outputFor is null?obj.FormOutputValue:outputFor(obj);if(output is not null&&!ReferenceEquals(output,value))Visit(output);
                if(obj.Stream is { } stream)Bytes(stream);if(obj.FormSaveStream is { } saved)Bytes(saved);
                if(obj.DecodedValidation is { } decoded)Bytes(decoded);
            }
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
                if(batch.Plaintext is { } owner)AddPlan(owner,batch,null);
            for(var batch=attachmentImports;batch is not null;batch=batch.Next)
                if(batch.Plaintext is { } owner)AddPlan(owner,null,batch);
            if(generatedPlaintext is { } generated)AddPlan(generated,null,null);
            Hold(checked(128L+ImportArrayStorage(plans.Count,IntPtr.Size)));work(plans.Count);
            var result=new PlaintextRetirementEntry[plans.Count];for(int i=0;i<result.Length;i++)result[i]=plans[i];
            return new(this,result,retained);
        }
        finally{Array.Clear(frames);pending.Clear();objects.Clear();bytes.Clear();plans.Clear();release(scratch);}

        void Slot(AnnotationSlot slot)
        {work(1);if(slot.Annotation is { } annotation)Root(annotation.Native);if(slot.Widget is { } widget)Root(widget);if(slot.Link is { } link&&(linkFor is null?link.Native:linkFor(link)) is { } root)Visit(root);}
        void Surface(DrawingSurface surface)
        {for(var image=surface.Images;image is not null;image=image.Next){work(1);if(image.Use.Image.OptionalContentIdentity is NativeImageOptionalBinding binding)Visit(binding.Reference);}}
        void Bytes(byte[] value)
        {work(1);if(value.Length==0||bytes.Contains(value))return;Scratch(96);bytes.Add(value);}
        void Root(CopiedPdfObject value)
        {work(1);if(objects.Contains(value))return;Scratch(96);objects.Add(value);Grow(pending);pending.Add(value);}
        void Visit(CopiedPdfValue root)
        {
            int depth=1;frames[0]=new(){Value=root};
            while(depth!=0)
            {
                work(1);ref var frame=ref frames[depth-1];var value=frame.Value;
                if(frame.Next==0)
                {Bytes(value.Bytes);if(value.Kind==CopiedPdfKind.Reference&&value.Target is { } target)Root(target);}
                CopiedPdfValue? child=null;
                if(value.Kind==CopiedPdfKind.Array&&frame.Next<value.Items.Length)child=value.Items[frame.Next++];
                else if(value.Kind==CopiedPdfKind.Dictionary&&frame.Next<value.Entries.Length)
                {var entry=value.Entries[frame.Next++];Bytes(entry.Name);child=entry.Value;}
                if(child is null){frames[--depth]=default;continue;}
                if(depth==frames.Length)throw ContentLimit("MaxReferenceTraversalDepth","RetireImportedPlaintext");
                frames[depth++]=new(){Value=child};
            }
        }
        void AddPlan(PdfImportPlaintext owner,CopiedPdfBatch? pageBatch,CopiedAttachmentImport? attachmentBatch)
        {var retirement=owner.StageRetirement(bytes,Hold,work);Hold(128);Grow(plans);plans.Add(new(owner,retirement,pageBatch,attachmentBatch));}
        void Grow<T>(List<T> list)
        {if(list.Count<list.Capacity)return;int capacity=checked(Math.Max(4,list.Capacity*2));Scratch(ImportArrayStorage(capacity,32));work(capacity);list.Capacity=capacity;}
        void Scratch(long value){reserve(value);scratch=checked(scratch+value);}
        void Hold(long value){reserve(value);retained=checked(retained+value);}
    }
}
