using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SvgExportSample
{
    internal static async Task<byte[]> Source(string recipe,bool asynchronous,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] source;
        if(PaintServerRecipe(recipe))source=PaintServerSource(recipe,token);
        else if(SelectionRecipe(recipe))source=await SelectionSource(recipe,asynchronous,token).ConfigureAwait(false);
        else if(IsRaster(recipe))source=await RasterSource(recipe,asynchronous,token).ConfigureAwait(false);
        else if(recipe.StartsWith("image-",StringComparison.Ordinal))source=await ImageSource(recipe,asynchronous,token).ConfigureAwait(false);
        else if(recipe=="font-rights")source=RasterTextSample.OutlineRightsSource(token);
        else if(recipe.StartsWith("text-",StringComparison.Ordinal))source=await RasterTextSample.Source(recipe[5..],asynchronous,token).ConfigureAwait(false);
        else if(recipe is "mixed-ctm" or "reflection" or "hairline" or "unsupported-shading")source=Original(recipe,token);
        else
        {
            string existing=recipe switch{"region"=>"fill-rules","additional-rotation"=>"curves",_=>recipe};
            source=await RasterPathsSample.Source(existing,asynchronous,token).ConfigureAwait(false);
        }
        if(source.Length>(SelectionRecipe(recipe)?4194304:SourceLimit)){Array.Clear(source);throw new InvalidOperationException("The fixed SVG source exceeded its bound.");}
        token.ThrowIfCancellationRequested();return source;
    }
    private static byte[] Original(string recipe,CancellationToken token)
    {
        // Original small path/shading inputs, authored only when explicitly requested.
        // No generation or export is executed during implementation.
        string program=recipe switch{
            "mixed-ctm"=>".12 .4 .7 RG 5 w 20 25 m 1 .2 .3 1 10 5 cm 180 25 l 160 100 80 130 20 80 c S\n",
            "reflection"=>"q -1 0 .15 1 225 0 cm .15 .5 .7 rg 20 20 m 180 35 l 90 135 l h f .8 .2 .1 RG 7 w 25 135 m 185 135 l S Q\n",
            "hairline"=>".1 .2 .5 RG 0 w 15 20 m 225 35 l S q 1 .2 .4 1 0 5 cm 25 65 m 190 115 l S Q\n",
            "unsupported-shading"=>"/S1 sh\n",
            _=>throw new ArgumentOutOfRangeException(nameof(recipe))};
        bool shading=recipe=="unsupported-shading";
        using var output=new MemoryStream(new byte[65536],true);output.SetLength(0);
        var offsets=new List<long>(8){0};
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources "
            +(shading?"<< /Shading << /S1 5 0 R >> >>":"<< >>")+" /Contents 4 0 R >>");
        Object("<< /Length "+Encoding.ASCII.GetByteCount(program).ToString(CultureInfo.InvariantCulture)+" >>\nstream\n"+program+"endstream");
        if(shading)
        {
            Object("<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 240 0] /Domain [0 1] /Function 6 0 R /Extend [true true] >>");
            Object("<< /FunctionType 2 /Domain [0 1] /C0 [0 0 1] /C1 [1 0 0] /N 2 >>");
        }
        long xref=output.Position;
        Write("xref\n0 "+offsets.Count.ToString(CultureInfo.InvariantCulture)+"\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Count;i++){token.ThrowIfCancellationRequested();Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");}
        Write("trailer\n<< /Size "+offsets.Count.ToString(CultureInfo.InvariantCulture)+" /Root 1 0 R >>\nstartxref\n"
            +xref.ToString(CultureInfo.InvariantCulture)+"\n%%EOF\n");
        token.ThrowIfCancellationRequested();return output.ToArray();
        void Object(string body)
        {offsets.Add(output.Position);Write((offsets.Count-1).ToString(CultureInfo.InvariantCulture)+" 0 obj\n"+body+"\nendobj\n");}
        void Write(string value){token.ThrowIfCancellationRequested();output.Write(Encoding.ASCII.GetBytes(value));}
    }
}
