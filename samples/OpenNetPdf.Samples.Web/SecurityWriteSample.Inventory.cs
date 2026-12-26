namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityWriteSample
{
    private static async Task<object> Reopen(byte[] bytes,int length,ReadOnlyMemory<char> credential,bool asynchronous,CancellationToken token)
    {
        // The reader borrows the independently owned encrypted output; closing
        // it drops its view, never wipes a sibling output or a later download.
        var input=new Input(bytes,length,asynchronous,false);PdfDocument? document=null;Exception? primary=null;
        try
        {
            document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(credential),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(credential),token);
            var security=asynchronous?await document.GetSecurityInfoAsync(token).ConfigureAwait(false):document.GetSecurityInfo(token);
            var info=document.GetDocumentInfo(token);byte[]? xmp=asynchronous?await document.GetXmpMetadataAsync(token).ConfigureAwait(false):document.GetXmpMetadata(token);
            bool hasXmp=xmp is not null;int xmpBytes=xmp?.Length??0;if(xmp is not null)Array.Clear(xmp);
            var navigation=asynchronous?await document.GetNavigationAsync(token).ConfigureAwait(false):document.GetNavigation(token);
            var graph=asynchronous?await document.GetOptionalContentAsync(token).ConfigureAwait(false):document.GetOptionalContent(token);
            var form=asynchronous?await document.GetFormAsync(token).ConfigureAwait(false):document.GetForm(token);
            var structure=asynchronous?await document.GetStructureAsync(token).ConfigureAwait(false):document.GetStructure(token);
            var portfolio=asynchronous?await document.GetPortfolioAsync(token).ConfigureAwait(false):document.GetPortfolio(token);
            var attachments=asynchronous?await document.GetAttachmentsAsync(token).ConfigureAwait(false):document.GetAttachments(token);
            int attachmentCount=attachments.Count;long declaredAttachmentBytes=0,copiedAttachmentBytes=0;
            try
            {
                foreach(var item in attachments)
                {
                    declaredAttachmentBytes+=item.DeclaredDecodedBytes??0;
                    var payload=new Destination(asynchronous);
                    try
                    {
                        var copied=asynchronous?await document.CopyAttachmentToAsync(item.Name,payload,token).ConfigureAwait(false):document.CopyAttachmentTo(item.Name,payload,token);
                        copiedAttachmentBytes+=copied.BytesWritten;
                    }
                    finally{try{await Close(payload,asynchronous).ConfigureAwait(false);}finally{payload.Release();}}
                }
            }
            finally{foreach(var item in attachments)if(item.OriginalFileNameBytes is { } name)Array.Clear(name);}
            var pages=new object[document.PageCount];
            for(int page=0;page<pages.Length;page++)
            {
                token.ThrowIfCancellationRequested();
                var annotations=asynchronous?await document.GetAnnotationsAsync(page,token).ConfigureAwait(false):document.GetAnnotations(page,token);
                var options=new PdfAssetExtractionOptions{Kinds=PdfAssetKinds.Image|PdfAssetKinds.Font,MaxAssets=128,MaxOccurrences=2048,
                    MaxMetadataNodes=131072,MaxMetadataDepth=64,MaxFormDepth=32,MaxFormInvocations=4096,
                    MaxEncodedBytes=16777216,MaxDecodedBytes=16777216,MaxWork=100000000,MaxAccountedStorageBytes=134217728,Deadline=TimeSpan.FromSeconds(60)};
                var assets=asynchronous?await document.GetPageAssetsAsync(page,options,token).ConfigureAwait(false):document.GetPageAssets(page,options,token);
                pages[page]=new{page,annotationKinds=annotations.Items.GroupBy(x=>x.GetType().Name).Select(g=>new{kind=g.Key,count=g.Count()}).ToArray(),
                    normalAppearances=annotations.Items.Count(x=>x.Appearance.HasNormal),fonts=assets.Assets.Count(x=>x.Kind==PdfAssetKind.Font),
                    images=assets.Assets.Count(x=>x.Kind==PdfAssetKind.Image),occurrences=assets.Occurrences.Count};
            }
            int elements=0,ids=0,attributes=0,classBindings=0,marked=0,objects=0;
            if(structure is not null)
            {
                var pending=new Stack<PdfStructureItem>(structure.RootElements.Reverse());
                while(pending.Count!=0)
                {
                    token.ThrowIfCancellationRequested();var item=pending.Pop();
                    if(item is PdfStructureElementInfo element)
                    {elements++;if(element.ElementId is not null)ids++;attributes+=element.Attributes?.Entries.Count??0;classBindings+=element.AttributeClasses?.Entries.Count??0;for(int i=element.Children.Count-1;i>=0;i--)pending.Push(element.Children[i]);}
                    else if(item is PdfStructureMarkedContentInfo)marked++;else if(item is PdfStructureObjectReferenceInfo)objects++;
                }
            }
            var observed=new{security,pageCount=document.PageCount,metadata=new{hasInfo=info is not null,hasTitle=info?.Title is not null,hasXmp,xmpBytes},
                navigation=new{namedDestinations=navigation.NamedDestinations.Count,bookmarks=navigation.Bookmarks.Count,links=navigation.PageLinks.Sum(p=>p.Links.Count)},
                optionalContent=new{groups=graph.Groups.Count,memberships=graph.Memberships.Count,configurations=graph.Configurations.Count},
                form=new{fields=form?.Fields.Count??0},structure=new{elements,ids,attributes,classBindings,marked,objects,classDefinitions=structure?.ClassMap?.Count??0},
                attachments=new{count=attachmentCount,declaredAttachmentBytes,copiedAttachmentBytes},portfolio=new{present=portfolio is not null,fields=portfolio?.Fields.Count??0,items=portfolio?.Items.Count??0},pages};
            await Close(document,input,asynchronous,null).ConfigureAwait(false);document=null;
            return new{observed,input.Closed,input.AsyncReads,input.AsyncDisposed,
                qualification="Actual typed APIs after authenticated reopen; counts/presence only, no decrypted names/text or passwords. No independent cryptographic oracle or content equality assertion."};
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
    }
}
