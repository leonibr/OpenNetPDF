using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SvgExportSample
{
    internal const string PaintServerStatus="Implemented — verification deferred";
    private static readonly string[] GradientCases=["axial","axial-extend","axial-start-only","axial-end-only",
        "axial-bbox","axial-domain","axial-array","axial-range","axial-reflection","radial","radial-skew",
        "direct-background","pattern-background","pattern-stroke","pattern-stencil"];
    private static readonly string[] TileCases=["constant-spacing","no-distortion","faster-spacing","uncolored-gray",
        "uncolored-rgb","uncolored-stroke","uncolored-stencil","skew","reflection","negative-x","negative-y",
        "negative-both","bbox-clip","caller-clip","caller-matrix","form-initial","nested-form","nested-image","nested-pattern"];
    internal static readonly string[] PaintServerRecipes=[..GradientCases.Select(x=>"gradient-"+x),
        ..TileCases.Select(x=>"tile-"+x),"tile-opaque-overlap","tile-outer-alpha"];
    private static readonly string[] PaintServerControls=["gradient-nonlinear","gradient-offset-radial","gradient-mesh",
        "tile-cell-alpha","tile-cell-mask","tile-invocation-cap","tile-tiny-step"];
    private static bool PaintServerRecipe(string recipe)=>recipe.StartsWith("gradient-",StringComparison.Ordinal)||recipe.StartsWith("tile-",StringComparison.Ordinal);
    private static byte[] PaintServerSource(string recipe,CancellationToken token)
    {
        if(recipe=="gradient-mesh")return ShadingRenderSample.Source("mesh-free",token);
        if(recipe.StartsWith("tile-",StringComparison.Ordinal)&&recipe is not("tile-opaque-overlap" or "tile-outer-alpha"))
            return TilingRenderSample.Source(recipe switch{"tile-cell-mask"=>"cell-soft-mask","tile-invocation-cap"=>"constant-spacing",_=>recipe[5..]},token);
        bool tiling=recipe.StartsWith("tile-",StringComparison.Ordinal),radial=recipe is "gradient-radial" or "gradient-radial-skew" or "gradient-offset-radial";
        bool pattern=tiling||recipe.StartsWith("gradient-pattern-",StringComparison.Ordinal);
        bool array=recipe=="gradient-axial-array";
        string domain=recipe=="gradient-axial-domain"?"[2 4]":"[0 1]";
        string coords=radial?(recipe=="gradient-offset-radial"?"[85 70 0 120 90 65]":"[100 80 0 100 80 65]"):"[50 80 150 80]";
        string extend=radial||recipe=="gradient-axial-extend"?"[true true]":recipe=="gradient-axial-start-only"?"[true false]":recipe=="gradient-axial-end-only"?"[false true]":"[false false]";
        string matrix=recipe=="gradient-axial-reflection"?"[-1 .15 0 1 200 0]":recipe=="gradient-radial-skew"?"[1 .2 -.15 1 10 0]":"[1 0 0 1 0 0]";
        string content=".15 .25 .55 rg 0 0 200 160 re f\n";
        if(tiling)content+=(recipe=="tile-outer-alpha"?"/Half gs ":"")+"/Pattern cs /P scn 15 15 170 130 re f\n";
        else if(recipe=="gradient-pattern-stroke")content+="/Pattern CS /P SCN 12 w 20 30 m 180 130 l S\n";
        else if(recipe=="gradient-pattern-stencil")content+="/Pattern cs /P scn q 160 0 0 100 20 30 cm /Stencil Do Q\n";
        else if(pattern)content+="/Pattern cs /P scn 20 20 160 120 re f\n";
        else content+="q "+matrix+" cm /S sh Q\n";
        // PDF cm takes six scalar operands, not an array.
        if(!pattern)content=content.Replace(matrix+" cm",matrix[1..^1]+" cm",StringComparison.Ordinal);
        const string cell=".9 .2 .1 rg 0 0 24 12 re f .1 .8 .3 rg 6 8 18 16 re f\n";
        using var output=new MemoryStream(new byte[65536],true);output.SetLength(0);var offsets=new List<long>(12){0};Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Resources << /Shading << /S 5 0 R >> /Pattern << /P 7 0 R >> /ExtGState << /Half 9 0 R >> /XObject << /Stencil 8 0 R >> >> /Contents 4 0 R >>");
        Stream("",content);
        Object("<< /ShadingType "+(radial?"3":"2")+" /ColorSpace /DeviceRGB /Coords "+coords+" /Domain "+domain+" /Function "+(array?"[6 0 R 10 0 R 11 0 R]":"6 0 R")+
            " /Extend "+extend+(recipe=="gradient-axial-bbox"?" /BBox [40 40 160 120]":"")+
            (recipe is "gradient-direct-background" or "gradient-pattern-background"?" /Background [1 .3 .7]":"")+" >>");
        Function(array?"[.1]":"[.1 .3 .9]",array?"[.9]":"[.9 .7 .1]",array?"[0 1]":recipe=="gradient-axial-range"?"[.2 .7 0 1 .3 .8]":"[0 1 0 1 0 1]");
        if(tiling)Stream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 24 24] /XStep 14 /YStep 14 /Matrix [1 .1 -.1 1 0 0] /Resources << >>",cell);
        else Object("<< /Type /Pattern /PatternType 2 /Shading 5 0 R /Matrix [1 .15 -.1 1 5 0] >>");
        Stream("/Type /XObject /Subtype /Image /Width 8 /Height 1 /ImageMask true /BitsPerComponent 1 /Decode [0 1]","\u00aa",latin:true);
        Object("<< /Type /ExtGState /ca .5 /CA .5 /BM /Normal >>");
        if(array){Function("[.8]","[.2]","[0 1]");Function("[.2]","[.7]","[0 1]");}
        long start=output.Position;Write("xref\n0 "+N(offsets.Count)+"\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Write("trailer\n<< /Size "+N(offsets.Count)+" /Root 1 0 R >>\nstartxref\n"+N(start)+"\n%%EOF\n");return output.ToArray();
        static string N(long n)=>n.ToString(CultureInfo.InvariantCulture);
        void Write(string value){token.ThrowIfCancellationRequested();var bytes=Encoding.ASCII.GetBytes(value);try{output.Write(bytes);}finally{Array.Clear(bytes);}}
        void Object(string body){offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n"+body+"\nendobj\n");}
        void Stream(string header,string body,bool latin=false)
        {offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n<< "+header+" /Length "+N(body.Length)+" >>\nstream\n");token.ThrowIfCancellationRequested();var bytes=latin?Encoding.Latin1.GetBytes(body):Encoding.ASCII.GetBytes(body);try{output.Write(bytes);}finally{Array.Clear(bytes);}Write("\nendstream\nendobj\n");}
        void Function(string c0,string c1,string range)=>Object("<< /FunctionType 2 /Domain "+domain+" /Range "+range+" /C0 "+c0+" /C1 "+c1+" /N "+(recipe=="gradient-nonlinear"?"2":"1")+" >>");
    }

    private static async Task<object> PaintServerControl(string control,bool asynchronous,CancellationToken token)
    {
        byte[] source=await Source(control,asynchronous,token).ConfigureAwait(false);await using var input=new Input(source,asynchronous);
        var document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(control),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(control),token);
        var destination=new Destination(asynchronous,capacity:4194304);Exception? primary=null;object? refusal=null;
        string? limit=control switch{"tile-invocation-cap"=>"MaxResourceInvocations","tile-tiny-step"=>"MaxPatternInvocations",_=>null};
        try
        {
            try
            {
                try
                {
                    if(asynchronous)await PdfSvgExporter.ExportAsync(document,0,destination,Options(control,control),token).ConfigureAwait(false);
                    else PdfSvgExporter.Export(document,0,destination,Options(control,control),token);
                }
                catch(PdfException error)when(error.Operation==(asynchronous?"ExportSvgAsync":"ExportSvg")&&(
                    limit is not null&&error.Code=="ResourceLimitExceeded"&&error.FeatureId=="PDF-080"&&error.LimitName==limit
                    ||limit is null&&error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-070"&&(error.Data["PdfLibrary.SvgExportReason"] as string)=="SvgPaintServerProfile"))
                {refusal=new{error.Code,error.FeatureId,error.Operation,error.LimitName,reason=error.Data["PdfLibrary.SvgExportReason"] as string};}
                if(refusal is null)throw new InvalidOperationException("The fixed SVG paint-server control unexpectedly succeeded.");
            }
            catch(Exception error){primary=error;throw;}
            finally{await Close(document,asynchronous,primary).ConfigureAwait(false);}
            token.ThrowIfCancellationRequested();return new{status=PaintServerStatus,control,asynchronous,refusal,sourceClosed=input.Closed,
                destinationBytes=destination.Count,destinationUntouched=destination.Count==0,destinationClosed=destination.Closed,
                qualification="Valid source acquisition precedes the narrow export catch. Both original and adjusted tile ranges are prepaid before cell replay; tiny steps cannot evade the original limit. No source/export/control has run."};
        }
        finally{try{if(asynchronous)await destination.DisposeAsync().ConfigureAwait(false);else destination.Dispose();}finally{destination.Release();}}
    }
}
