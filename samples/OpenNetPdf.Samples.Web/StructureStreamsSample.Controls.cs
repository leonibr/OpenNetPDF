namespace OpenNetPdf.Samples.Web;

internal static partial class StructureStreamsSample
{
    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        if(control is "missing-inverse" or "orphan-inverse" or "stream-owner-mismatch" or "missing-inverse-array" or "unobserved-mcr" or "unassociated-mcid")
        {
            using var input=new MemoryStream(NativeInput(control),false);var source=await Open(input,asynchronous,token).ConfigureAwait(false);
            try
            {
                var inspection=asynchronous?await source.ValidateStructureAsync(token).ConfigureAwait(false):source.ValidateStructure(token);
                string expectedCode=control switch {
                    "missing-inverse"=>"MissingStreamParentTreeEntry",
                    "orphan-inverse"=>"OrphanStreamParentTreeEntry",
                    "missing-inverse-array"=>"MissingStreamParentTreeArray",
                    "unobserved-mcr"=>"UnobservedStreamMcr",
                    "unassociated-mcid"=>"UnassociatedStreamMarkedContent",
                    _=>"StreamParentTreeElementMismatch"
                };
                if(inspection.Issue?.Code!=expectedCode)
                    throw new InvalidOperationException("The fixed stream inverse control returned an unexpected inspection result.");
                var issue=inspection.Issue!;
                return new{status="Implemented — verification deferred",control,asynchronous,
                    structurePresent=inspection.Structure is not null,issueCode=issue.Code,
                    markedContentId=issue.MarkedContentId,expectedElementIndex=issue.ExpectedElementIndex,actualElementIndex=issue.ActualElementIndex,
                    qualification="The stream identity and ParentTree key are not exposed; the finding reports only bounded MCID and element indices."};
            }
            finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
        }
        if(control is "native-second-do" or "inverse-owner")
        {
            using var input=new MemoryStream(NativeInput(control),false);PdfDocument? source=null;object? diagnostic=null;
            try{source=await Open(input,asynchronous,token).ConfigureAwait(false);}
            catch(PdfException error)when(error.Operation==(asynchronous?"OpenAsync":"Open")&&error.FeatureId=="PDF-055"&&error.LimitName is null
                &&error.Code==(control=="inverse-owner"?"MalformedInput":"UnsupportedFeature")
                &&(control=="inverse-owner"||error.Data["PdfLibrary.UnsupportedBoundary"] as string=="I46-stream-rendering-domain"))
            {diagnostic=new{error.Code,error.Operation,error.FeatureId};}
            finally{if(source is not null)await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            if(diagnostic is null)throw new InvalidOperationException("The native stream control unexpectedly succeeded.");
            return new{status="Implemented — verification deferred",control,asynchronous,diagnostic};
        }
        using var builder=Builder();object? refusal=null;
        if(control=="unbalanced")
        {
            var page=builder.AddPage(PdfPageSize.Letter);var root=builder.AddStructureElement(new("Document"){Language="en-GB"},null,token);
            var element=builder.AddStructureElement(new("P"),root,token);var recording=builder.BeginTransparencyGroup(new(),token);
            recording.BeginStructure(element,0,token);
            try{recording.Complete(token);}
            catch(InvalidOperationException error)when(error.GetType()==typeof(InvalidOperationException)){refusal=new{exception=error.GetType().Name,operation="Complete"};}
            recording.EndStructure(token);page.DrawTransparencyGroup(recording.Complete(token),1,0,0,1,0,0,token);
        }
        else
        {
            var authored=Author(builder,false,false,token,control!="unplaced");
            var second=builder.AddPage(PdfPageSize.Letter);
            if(control=="overlap")authored.Page.BeginStructure(authored.Element,token);
            try
            {
                if(control=="unplaced")builder.GetStructure(token);
                else if(control=="remove-page")builder.RemovePage(0,token);
                else (control=="wrong-page"?second:authored.Page).DrawTransparencyGroup(authored.Group,1,0,0,1,200,500,token);
            }
            catch(InvalidOperationException error)when(control=="unplaced"&&error.GetType()==typeof(InvalidOperationException))
            {refusal=new{exception=error.GetType().Name,operation="GetStructure"};}
            catch(PdfException error)when(control is "second-do" or "wrong-page" or "overlap" or "remove-page"
                &&error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-055"&&error.LimitName is null
                &&error.Operation==(control=="remove-page"?"RemovePage":"DrawTransparencyGroup")
                &&error.Data["PdfLibrary.UnsupportedBoundary"] as string==(control=="remove-page"?"I46-structure-page-removal":"I46-stream-rendering-domain"))
            {refusal=new{error.Code,error.Operation,error.FeatureId};}
            if(control=="overlap")authored.Page.EndStructure(token);
            if(control=="unplaced")authored.Page.DrawTransparencyGroup(authored.Group,1,0,0,1,50,500,token);
        }
        if(refusal is null)throw new InvalidOperationException("The stream control unexpectedly succeeded.");
        return new{status="Implemented — verification deferred",control,asynchronous,diagnostic=refusal,
            after=StructureFoundationSample.Project(builder.GetStructure(token)),qualification="Fixed valid setup is outside the narrow catch; authoring is synchronous. Snapshot observations are not rollback assertions or output verification."};
    }
}
