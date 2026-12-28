using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RegionRenderSample
{
    internal static async Task<byte[]> Source(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        byte[] bytes=recipe switch{
            "paths"=>await RasterPathsSample.Source("curves",asynchronous,token).ConfigureAwait(false),
            "text" or "thumbnail-text"=>await RasterTextSample.Source("composite",asynchronous,token).ConfigureAwait(false),
            "image"=>await RasterImagesSample.Source("matte-interpolate",asynchronous,token).ConfigureAwait(false),
            "codec-fax"=>await CodecRenderSample.Source("fax-group4",asynchronous,token).ConfigureAwait(false),
            "codec-jbig2"=>await CodecRenderSample.Source("jbig2-text-retained-context",asynchronous,token).ConfigureAwait(false),
            "codec-jpx"=>await CodecRenderSample.Source("jp2-alpha",asynchronous,token).ConfigureAwait(false),
            "codec-progressive"=>await CodecRenderSample.Source("jpeg-progressive-rgb",asynchronous,token).ConfigureAwait(false),
            "inline"=>await CodecRenderSample.Source("inline-rgb",asynchronous,token).ConfigureAwait(false),
            "calculator"=>CalculatorRenderSample.Source("piecewise-branch",token),
            "shading"=>ShadingRenderSample.Source("radial-growing",token),
            "mesh"=>ShadingRenderSample.Source("mesh-coons",token),
            "tiling" or "thumbnail-tiling"=>TilingRenderSample.Source("no-distortion",token),
            "transparency"=>(await RasterTransparencySample.Source("groups",asynchronous,token).ConfigureAwait(false)).Pdf,
            "layers-default"=>LayerRenderSample.Source("default-off",token),
            "layers-override"=>LayerRenderSample.Source("override-on",token),
            "appearances"=>await AppearanceRenderSample.Source("native-annots-order",asynchronous,token).ConfigureAwait(false),
            "appearances-content-only"=>await AppearanceRenderSample.Source("native-content-only",asynchronous,token).ConfigureAwait(false),
            "thumbnail-appearances"=>await AppearanceRenderSample.Source("form-text",asynchronous,token).ConfigureAwait(false),
            _=>GeometrySource(recipe,token)
        };
        if(bytes.Length>SourceLimit){Array.Clear(bytes);throw new InvalidOperationException("The fixed region source exceeds its allowance.");}
        if(token.IsCancellationRequested){Array.Clear(bytes);token.ThrowIfCancellationRequested();}
        return bytes;
    }

    private static byte[] GeometrySource(string recipe,CancellationToken token)
    {
        int rotation=recipe switch{"source-rotate-90" or "combined-rotation"=>90,"source-rotate-180"=>180,"source-rotate-270"=>270,_=>0};
        const string program=".9 .9 .9 rg 10 20 240 180 re f .1 .3 .8 rg 30 40 200 140 re f .8 .2 .1 rg 40 50 180 120 re f .2 .7 .3 rg 55 60 150 100 re f 0 0 0 RG 2 w 10 20 m 250 200 l S\n";
        string[] objects=[
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [10 20 250 200] /CropBox [30 40 230 180] /BleedBox [25 35 235 185] /TrimBox [40 50 220 170] /ArtBox [55 60 205 160] /Rotate "+rotation.ToString(CultureInfo.InvariantCulture)+" /Resources << >> /Contents 4 0 R >>",
            "<< /Length "+Encoding.ASCII.GetByteCount(program).ToString(CultureInfo.InvariantCulture)+" >>\nstream\n"+program+"endstream"
        ];
        var output=new StringBuilder(2048);var offsets=new int[objects.Length+1];output.Append("%PDF-1.7\n");
        for(int i=0;i<objects.Length;i++){token.ThrowIfCancellationRequested();offsets[i+1]=output.Length;output.Append((i+1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");}
        int xref=output.Length;output.Append("xref\n0 5\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Length;i++)output.Append(offsets[i].ToString("D10",CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        output.Append("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(output.ToString());
    }
}
