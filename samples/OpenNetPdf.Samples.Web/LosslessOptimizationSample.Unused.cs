namespace OpenNetPdf.Samples.Web;

internal static partial class LosslessOptimizationSample
{
    private static async Task<Setup> PopulateUnused(PdfDocumentBuilder builder,string recipe,bool asynchronous,CancellationToken token)
    {
        Action? reuse=null;int authored=0;
        if(recipe=="unused-old-handle")
        {
            var image=await Image(builder,false,asynchronous,token).ConfigureAwait(false);
            var page=builder.AddPage(new(300,240));authored=1;
            page.DrawImage(image,20,100,80,80,token);
            reuse=()=>page.DrawImage(image,150,100,80,80,token);
        }
        int copies=recipe=="unused-combined"?2:1;
        var observations=new object[copies];
        for(int i=0;i<copies;i++)
        {
            byte[] bytes=recipe switch{
                "unused-layer" or "unused-old-handle" or "unused-decoded-cap" or "unused-stream-cap" or "unused-edges-cap"
                    =>LayerRenderSample.Source("default-on",token),
                "unused-combined"=>LayerRenderSample.Source("text-hidden-advance",token),
                "unused-hidden-image"=>LayerRenderSample.Source("hidden-image",token),
                "unused-hidden-form"=>LayerRenderSample.Source("hidden-form",token),
                "unused-hidden-pattern"=>LayerRenderSample.Source("hidden-pattern",token),
                "unused-mask"=>LayerRenderSample.Source("hidden-mask-state",token),
                "unused-inline"=>LayerRenderSample.Source("hidden-inline",token),
                "unused-opaque"=>VersionSample.OptimizationSource(token),
                "unused-ap-states"=>await AppearanceRenderSample.Source("native-state-on",asynchronous,token).ConfigureAwait(false),
                "unused-ap-hidden"=>await AppearanceRenderSample.Source("native-hidden",asynchronous,token).ConfigureAwait(false),
                "unused-ap-nested"=>await AppearanceRenderSample.Source("native-nested-form",asynchronous,token).ConfigureAwait(false),
                "unused-default-colors"=>RasterColorSample.Source("default-rgb",token),
                "unused-form-dr"=>await AppearanceRenderSample.Source("form-text",asynchronous,token).ConfigureAwait(false),
                "unused-nested-pattern"=>TilingRenderSample.Source("nested-pattern",token),
                "unused-pattern-mask"=>TilingRenderSample.Source("cell-soft-mask",token),
                _=>throw new ArgumentOutOfRangeException(nameof(recipe))
            };
            observations[i]=await Import(builder,bytes,asynchronous,token).ConfigureAwait(false);
        }
        return new(copies+authored,observations,reuse);
    }

    // Opaque/inline controls must reach Save. Do not run an unrelated content
    // interpreter first just to manufacture a before/after inventory.
    private static object ResourceProfileFacts(PdfDocumentBuilder builder,int selectedPages,CancellationToken token)=>new{
        selectedImportedPages=selectedPages,authorization=builder.GetAuthorizationInfo(token),
        optionalContent=builder.GetOptionalContent(token),form=FormInventorySample.Project(builder.GetForm(token)),
        annotationCounts=Enumerable.Range(0,selectedPages).Select(p=>builder.GetAnnotations(p,token).Items.Count).ToArray(),
        contentInventory="Not requested: the attempted optimization owns resource-use profile admission."
    };
}
