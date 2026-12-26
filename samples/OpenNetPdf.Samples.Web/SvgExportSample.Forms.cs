using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SvgExportSample
{
    internal const string FormsStatus="Implemented — verification deferred";
    internal static readonly string[] FormRecipes=["form-object-alpha","form-combined-alpha","form-ordinary",
        "form-bbox","form-isolated-rgb","form-inherited-rgb","form-text-knockout-on","form-text-fill-stroke"];
    private static readonly string[] LayerCases=["default-on","default-off","override-on","override-off","alternate",
        "any-on","all-on","any-off","all-off","expression","hidden-state","hidden-path","hidden-clip",
        "visible-form","hidden-pattern","text-hidden-fillclip"];
    private static readonly string[] AppearanceCases=["native-annots-order","native-bbox-origin","native-matrix-skew",
        "native-ap-initial-state","native-state-on","native-state-off","native-widget-state","native-nozoom-norotate",
        "native-additional-rotation","native-oc-off","native-hidden","native-content-only","native-content-only-missing",
        "native-nested-form","native-group-opacity","native-image-resource",
        "annotation-note","annotation-link","annotation-line","annotation-ink","annotation-square","annotation-circle",
        "annotation-polygon","annotation-polyline","annotation-underline","annotation-strikeout",
        "annotation-squiggly","annotation-stamp-image","form-checkbox","form-radio","form-choice","form-text",
        "lifecycle-import-replay"];
    internal static readonly string[] LayerRecipes=[..LayerCases.Select(x=>"layer-"+x)];
    internal static readonly string[] AppearanceRecipes=[..AppearanceCases.Select(x=>"appearance-"+x)];
    internal static readonly string[] SelectionRasterRecipes=["raster-layer-override-on","raster-layer-alternate",
        "raster-appearance-native-state-off","raster-appearance-native-content-only-missing","raster-appearance-annotation-highlight"];
    private static readonly string[] FormControls=["form-unequal-alpha","form-non-normal","form-text-knockout-off",
        "form-nonisolated","form-knockout","form-cmyk-group","form-ais","appearance-missing-ap",
        "appearance-missing-state","layer-foreign-state","layer-non-view-state"];
    private static bool SelectionRecipe(string recipe)=>PaintServerRecipe(recipe)||recipe.StartsWith("form-",StringComparison.Ordinal)
        ||recipe.StartsWith("layer-",StringComparison.Ordinal)||recipe.StartsWith("appearance-",StringComparison.Ordinal)
        ||recipe.StartsWith("raster-layer-",StringComparison.Ordinal)||recipe.StartsWith("raster-appearance-",StringComparison.Ordinal);
    private static string SelectionName(string recipe)=>IsRaster(recipe)?recipe[7..]:recipe;

    private static async Task<byte[]> SelectionSource(string recipe,bool asynchronous,CancellationToken token)
    {
        string name=SelectionName(recipe);
        if(name.StartsWith("layer-",StringComparison.Ordinal))
            return LayerRenderSample.Source(name is "layer-foreign-state" or "layer-non-view-state"?"default-on":name[6..],token);
        if(name.StartsWith("appearance-",StringComparison.Ordinal))
            return await AppearanceRenderSample.Source(name switch{
                "appearance-missing-ap"=>"native-missing-ap","appearance-missing-state"=>"native-missing-state",_=>name[11..]},asynchronous,token).ConfigureAwait(false);
        if(name.StartsWith("form-text-",StringComparison.Ordinal))
            return(await RasterTransparencySample.Source(name[5..],asynchronous,token).ConfigureAwait(false)).Pdf;
        return FormSource(name,token);
    }

    private static async Task<PdfOptionalContentState?> SelectionState(PdfDocument document,string recipe,bool asynchronous,CancellationToken token)
    {
        string name=SelectionName(recipe);
        if(name=="layer-foreign-state")return LayerAuthoringSample.Graph().Evaluate(cancellationToken:token);
        if(name is not("layer-override-on" or "layer-override-off" or "layer-alternate" or "layer-non-view-state"))return null;
        var graph=asynchronous?await document.GetOptionalContentAsync(token).ConfigureAwait(false):document.GetOptionalContent(token);
        PdfOptionalContentOverride[] overrides=name is "layer-override-on" or "layer-override-off"
            ?new[]{new PdfOptionalContentOverride(graph.Groups[name=="layer-override-on"?1:0].Id,name=="layer-override-on")}:[];
        return graph.Evaluate(new PdfOptionalContentEvaluationOptions{
            ConfigurationId=name=="layer-alternate"?graph.Configurations[0].Id:null,
            Event=name=="layer-non-view-state"?PdfOptionalContentEvent.Print:PdfOptionalContentEvent.View,
            Overrides=overrides,MaxWork=100000,MaxAccountedStorageBytes=1048576,Deadline=TimeSpan.FromSeconds(30)
        },token);
    }

    private static byte[] FormSource(string recipe,CancellationToken token)
    {
        // Original, fontless fixed source. The same source Form is invoked twice;
        // its path/clip changes must not consume the caller's pending path.
        bool group=recipe is "form-isolated-rgb" or "form-inherited-rgb" or "form-nonisolated" or "form-knockout" or "form-cmyk-group";
        bool invoke=group||recipe is "form-ordinary" or "form-bbox";
        string state=recipe switch{
            "form-unequal-alpha"=>"/ca .35 /CA .7 /BM /Normal",
            "form-non-normal"=>"/ca .5 /CA .5 /BM /Multiply",
            "form-ais"=>"/ca .5 /CA .5 /AIS true /BM /Normal",_=>"/ca .5 /CA .5 /BM /Normal"};
        string content=invoke
            ?".1 .2 .8 rg 15 15 210 150 re f /A gs 18 25 m 210 25 l q 1 0 0 1 25 30 cm /F Do Q q 1 0 0 1 115 60 cm /F Do Q .1 .4 .2 RG 4 w S\n"
            :".1 .2 .8 rg 15 15 210 150 re f /A gs .9 .2 .1 rg .1 .8 .3 RG 12 w 45 40 140 95 re "+(recipe=="form-object-alpha"?"f":"B")+"\n";
        string groupInfo=group?" /Group << /S /Transparency /I "+(recipe=="form-nonisolated"?"false":"true")+
            " /K "+(recipe=="form-knockout"?"true":"false")+(recipe=="form-inherited-rgb"?"":" /CS /"+(recipe=="form-cmyk-group"?"DeviceCMYK":"DeviceRGB"))+" >>":"";
        string box=recipe=="form-bbox"?"[10 20 80 90]":"[0 0 90 100]";
        const string art=".9 .2 .1 rg -15 -15 120 100 re f .1 .8 .3 rg 25 25 80 100 re f 5 5 70 70 re W n\n";
        using var output=new MemoryStream(new byte[65536],true);output.SetLength(0);
        var offsets=new List<long>(8){0};Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << /ExtGState << /A 5 0 R >> /XObject << /F 6 0 R >> >> /Contents 4 0 R >>");
        Stream("",content);Object("<< /Type /ExtGState "+state+" >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox "+box+" /Matrix [1 .1 .15 1 0 0] /Resources << >>"+groupInfo,art);
        long start=output.Position;Write("xref\n0 "+N(offsets.Count)+"\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Write("trailer\n<< /Size "+N(offsets.Count)+" /Root 1 0 R >>\nstartxref\n"+N(start)+"\n%%EOF\n");return output.ToArray();
        static string N(long n)=>n.ToString(CultureInfo.InvariantCulture);
        void Write(string text){token.ThrowIfCancellationRequested();var bytes=Encoding.ASCII.GetBytes(text);try{output.Write(bytes);}finally{Array.Clear(bytes);}}
        void Object(string text){offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n"+text+"\nendobj\n");}
        void Stream(string header,string text){Object("<< "+header+" /Length "+N(Encoding.ASCII.GetByteCount(text))+" >>\nstream\n"+text+"endstream");}
    }

    private static async Task<object> SelectionControl(string control,bool asynchronous,CancellationToken token)
    {
        byte[] source=await Source(control,asynchronous,token).ConfigureAwait(false);
        await using var input=new Input(source,asynchronous);
        var document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(control),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(control),token);
        var destination=new Destination(asynchronous);Exception? primary=null;object? refusal=null;
        string? reason=control switch{
            "form-unequal-alpha"=>"SvgUnequalObjectAlpha","form-non-normal" or "form-ais"=>"SvgTransparencyUnavailable",
            "form-text-knockout-off"=>"SvgTextKnockoutUnavailable",
            "form-nonisolated" or "form-knockout" or "form-cmyk-group"=>"SvgGroupCompositingUnavailable",
            "appearance-missing-ap" or "appearance-missing-state"=>"I48-appearance-required",_=>null};
        try
        {
            try
            {
                var state=await SelectionState(document,control,asynchronous,token).ConfigureAwait(false);
                var options=Options(control,state:state);
                try
                {
                    if(asynchronous)await PdfSvgExporter.ExportAsync(document,0,destination,options,token).ConfigureAwait(false);
                    else PdfSvgExporter.Export(document,0,destination,options,token);
                }
                catch(PdfException error)when(reason is not null&&error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-070"
                    &&error.Operation==(asynchronous?"ExportSvgAsync":"ExportSvg")&&(error.Data["PdfLibrary.SvgExportReason"] as string)==reason)
                {refusal=new{error.Code,error.FeatureId,error.Operation,reason};}
                catch(ArgumentException error)when((control is "layer-foreign-state" or "layer-non-view-state")&&error.ParamName=="options")
                {refusal=new{code="ArgumentException",error.ParamName};}
                if(refusal is null)throw new InvalidOperationException("The fixed SVG selection/profile control unexpectedly succeeded.");
            }
            catch(Exception error){primary=error;throw;}
            finally{await Close(document,asynchronous,primary).ConfigureAwait(false);}
            token.ThrowIfCancellationRequested();
            return new{status=FormsStatus,control,asynchronous,refusal,sourceClosed=input.Closed,input.AsyncReads,input.AsyncDisposed,
                destinationBytes=destination.Count,destinationUntouched=destination.Count==0,destinationClosed=destination.Closed,
                qualification="Source Open and state acquisition precede the exact export catch. Foreign/non-View state fails before destination ownership. Actual observations only; no source, export or control has run."};
        }
        finally{try{if(asynchronous)await destination.DisposeAsync().ConfigureAwait(false);else destination.Dispose();}finally{destination.Release();}}
    }
}
