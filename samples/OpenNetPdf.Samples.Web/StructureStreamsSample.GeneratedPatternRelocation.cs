namespace OpenNetPdf.Samples.Web;

internal static partial class StructureStreamsSample
{
    private static async Task<Result> RunGeneratedPatternPageMcidRelocation(bool asynchronous, CancellationToken token)
    {
        using var output=ContentInventorySample.Slab();using var repeated=ContentInventorySample.Slab();
        using(var builder=Builder())
        {
            var page=builder.AddPage(PdfPageSize.Letter);
            var patternBuilder=builder.BeginTilingPattern(new(){Bounds=new(0,0,12,12),XStep=12,YStep=12},token);
            patternBuilder.SetFillRgb(.1m,.35m,.8m,token);patternBuilder.MoveTo(0,0,token);patternBuilder.LineTo(12,12,token);patternBuilder.Stroke(token);
            var pattern=patternBuilder.Complete(token);
            page.SetFillPattern(pattern,cancellationToken:token);page.MoveTo(20,20,token);page.LineTo(90,90,token);page.Stroke(token);
            builder.ResizePage(0,new(620,800),PdfPageResizeMode.ScaleContent,token);
            var root=builder.AddStructureElement(new("Document"){Language="en-GB"},null,token);
            var first=builder.AddStructureElement(new("P"),root,token);var second=builder.AddStructureElement(new("P"),root,token);
            page.BeginStructure(first,token);page.MoveTo(30,30,token);page.LineTo(110,30,token);page.Stroke(token);page.EndStructure(token);
            page.BeginStructure(second,token);page.MoveTo(30,50,token);page.LineTo(110,50,token);page.Stroke(token);page.EndStructure(token);
            var before=StructureFoundationSample.Project(builder.GetStructure(token));
            await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder,repeated,asynchronous,token).ConfigureAwait(false);
            var after=StructureFoundationSample.Project(builder.GetStructure(token));
            var reopened=await Reopen(output,asynchronous,token).ConfigureAwait(false);
            var repeatedReopened=await Reopen(repeated,asynchronous,token).ConfigureAwait(false);
            object? refusal=null;
            using(var refused=Builder())
            {
                var current=refused.AddPage(PdfPageSize.Letter);
                var candidate=refused.BeginTilingPattern(new(),token).Complete(token);
                current.SetFillPattern(candidate,cancellationToken:token);
                var refuseRoot=refused.AddStructureElement(new("Document"){Language="en-GB"},null,token);
                var paragraph=refused.AddStructureElement(new("P"),refuseRoot,token);
                current.BeginStructure(paragraph,token);current.MoveTo(20,20,token);current.LineTo(40,20,token);
                current.Stroke(token);current.EndStructure(token);
                try{refused.ResizePage(0,new(620,800),PdfPageResizeMode.ScaleContent,token);}
                catch(PdfException error)when(error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-055"&&error.LimitName is null)
                {refusal=new{error.Code,error.Operation,error.FeatureId,reason="late-frame-after-page-structure-authoring"};}
                if(refusal is null)throw new InvalidOperationException("The late-frame structure control unexpectedly succeeded.");
            }
            return new(output.ToArray(),new{status="Implemented — verification deferred",recipe="generated-pattern-page-mcid-relocation",asynchronous,before,after,reopened,repeatedReopened,refusal,
                qualification="The fixed reachable order is page and admitted pattern, frame, then page MCIDs. Reopened reports use the generated Form stream scope. Multiple tagged pages use the separate multi-page journey; adding a frame after structure authoring remains refused. Reports are detached observations, not independent-reader or visual verification."});
        }
    }
}
