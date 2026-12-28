using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class LosslessOptimizationSample
{
    internal const string RecompressionStatus = "Implemented — verification deferred";

    private static async Task<Setup> PopulateRecompression(PdfDocumentBuilder builder,string recipe,bool asynchronous,CancellationToken token)
    {
        if(recipe=="recompress-census")
        {
            var font=await FormAuthoringSample.Font(builder,asynchronous,token,PdfFontEmbeddingMode.Subset).ConfigureAwait(false);
            var image=await Image(builder,true,asynchronous,token).ConfigureAwait(false);
            var page=builder.AddPage(new(300,240));page.DrawText(font,"Physical stream census",20,200,12,token);page.DrawImage(image,20,70,100,100,token);
            var source=await Import(builder,RasterIccSample.Source("v4-rgb",token),asynchronous,token).ConfigureAwait(false);
            return new(2,[source],()=>page.DrawText(font,"Retained original handle",20,30,12,token));
        }
        var observations=new List<object>();
        observations.Add(await Import(builder,await RecompressionSource(recipe,asynchronous,token).ConfigureAwait(false),asynchronous,token).ConfigureAwait(false));
        if(recipe=="recompress-all-options")
            observations.Add(await Import(builder,LayerRenderSample.Source("default-on",token),asynchronous,token).ConfigureAwait(false));
        return new(observations.Count,observations.ToArray(),null);
    }

    // Small original native image programs. This is fixed sample authoring, not
    // a library codec or a product verification generator; it has not executed.
    private static async Task<byte[]> RecompressionSource(string recipe,bool asynchronous,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(recipe=="recompress-terminal-unchanged")
            return await CodecRenderSample.Source("jbig2-mmr",asynchronous,token).ConfigureAwait(false);
        int width=32,height=32,bits=8;string color="DeviceGray",filter="",parameters="";
        byte[]? payload=null;
        try
        {
            if(recipe is "recompress-jpeg-wrapper" or "recompress-jpx-wrapper" or "recompress-fax-wrapper" or "recompress-jbig2-wrapper")
            {
                string resource,terminal;
                if(recipe=="recompress-jpeg-wrapper"){resource="sample-jpeg-rgb.jpg";terminal="DCTDecode";width=height=64;color="DeviceRGB";}
                else if(recipe=="recompress-jpx-wrapper"){resource="sample-codec/jp2-rgb-lossless.jp2";terminal="JPXDecode";width=height=16;color="DeviceRGB";}
                else
                {
                    width=8;height=2;bits=1;
                    resource=recipe=="recompress-fax-wrapper"?"sample-codec/fax-2d.bin":"sample-codec/jbig2-mmr.bin";
                    terminal=recipe=="recompress-fax-wrapper"?"CCITTFaxDecode":"JBIG2Decode";
                }
                byte[] original=await RecompressionResource(resource,asynchronous,token).ConfigureAwait(false);
                try{payload=Hex(original);}finally{Array.Clear(original);}
                filter=" /Filter [/ASCIIHexDecode /"+terminal+"]";
                if(terminal=="CCITTFaxDecode")parameters=" /DecodeParms [null << /K -1 /Columns 8 /Rows 2 /EndOfBlock false /BlackIs1 false >>]";
            }
            else if(recipe=="recompress-no-gain"){width=height=1;payload=[127];}
            else if(recipe=="recompress-asciihex") {payload=Hex(new byte[1024]);filter=" /Filter /ASCIIHexDecode";}
            else if(recipe=="recompress-ascii85") {payload=Encoding.ASCII.GetBytes(new string('z',256)+"~>");filter=" /Filter /ASCII85Decode";}
            else if(recipe=="recompress-runlength")
            {payload=new byte[17];for(int i=0;i<8;i++)payload[2*i]=129;payload[16]=128;filter=" /Filter /RunLengthDecode";}
            else if(recipe is "recompress-lzw" or "recompress-lzw-predictor")
            {
                var raw=new byte[1024];
                try
                {
                    if(recipe=="recompress-lzw-predictor")
                    {for(int y=0;y<32;y++){raw[y*32]=16;for(int x=1;x<32;x++)raw[y*32+x]=1;}parameters=" /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 32 >>";}
                    payload=LiteralLzw(raw,token);filter=" /Filter /LZWDecode";
                }
                finally{Array.Clear(raw);}
            }
            else if(recipe=="recompress-flate-predictor")
            {
                var rows=new byte[33*32];
                try
                {
                    for(int y=0;y<32;y++){rows[y*33]=2;for(int x=0;x<32;x++)rows[y*33+1+x]=y==0?(byte)(16+x):(byte)0;}
                    using var encoded=new MemoryStream();
                    using(var codec=new ZLibStream(encoded,CompressionLevel.Fastest,true))codec.Write(rows);
                    payload=encoded.ToArray();if(encoded.TryGetBuffer(out var buffer))Array.Clear(buffer.Array!);
                    filter=" /Filter /FlateDecode";parameters=" /DecodeParms << /Predictor 12 /Colors 1 /BitsPerComponent 8 /Columns 32 >>";
                }
                finally{Array.Clear(rows);}
            }
            else payload=new byte[1024];

            using var output=new MemoryStream(new byte[SourceLimit],true);output.SetLength(0);
            try
            {
                var offsets=new long[6];Write("%PDF-1.7\n");
                Object(1,"<< /Type /Catalog /Pages 2 0 R >>");Object(2,"<< /Type /Pages /Count 1 /Kids [3 0 R] >>");
                Object(3,"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 240] /Resources << /XObject << /Im 5 0 R >> >> /Contents 4 0 R >>");
                const string paint="q 200 0 0 160 40 40 cm /Im Do Q\n";
                Object(4,"<< /Length "+paint.Length+" >>\nstream\n"+paint+"endstream");
                offsets[5]=output.Position;
                Write("5 0 obj\n<< /Type /XObject /Subtype /Image /Width "+width+" /Height "+height+" /ColorSpace /"+color+" /BitsPerComponent "+bits+filter+parameters+" /Length "+payload.Length+" >>\nstream\n");
                output.Write(payload);Write("\nendstream\nendobj\n");long xref=output.Position;
                Write("xref\n0 6\n0000000000 65535 f \n");for(int i=1;i<6;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
                Write("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n"+xref.ToString(CultureInfo.InvariantCulture)+"\n%%EOF\n");return output.ToArray();
                void Write(string text){token.ThrowIfCancellationRequested();byte[] bytes=Encoding.ASCII.GetBytes(text);output.Write(bytes);}
                void Object(int id,string body){offsets[id]=output.Position;Write(id.ToString(CultureInfo.InvariantCulture)+" 0 obj\n"+body+"\nendobj\n");}
            }
            finally{if(output.TryGetBuffer(out var buffer))Array.Clear(buffer.Array!);}
        }
        finally{if(payload is not null)Array.Clear(payload);}

        static byte[] Hex(ReadOnlySpan<byte> bytes)
        {
            var result=new byte[checked(2*bytes.Length+1)];const string digits="0123456789ABCDEF";
            for(int i=0;i<bytes.Length;i++){result[2*i]=(byte)digits[bytes[i]>>4];result[2*i+1]=(byte)digits[bytes[i]&15];}result[^1]=(byte)'>';return result;
        }
    }

    private static async Task<byte[]> RecompressionResource(string name,bool asynchronous,CancellationToken token)
    {
        var source=typeof(LosslessOptimizationSample).Assembly.GetManifestResourceStream(name)??throw new InvalidOperationException("A fixed original codec resource is missing.");
        var bytes=new byte[65536];int at=0;Exception? primary=null;byte[]? result=null;
        try
        {
            while(at<bytes.Length)
            {
                token.ThrowIfCancellationRequested();int n=asynchronous?await source.ReadAsync(bytes.AsMemory(at,Math.Min(1024,bytes.Length-at)),token).ConfigureAwait(false):source.Read(bytes,at,Math.Min(1024,bytes.Length-at));
                if(n==0){result=bytes.AsSpan(0,at).ToArray();return result;}at+=n;
            }
            throw new InvalidOperationException("Fixed codec resource exceeds the bounded source allowance.");
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            Array.Clear(bytes);
            try{if(asynchronous)await source.DisposeAsync().ConfigureAwait(false);else source.Dispose();}
            catch(Exception cleanup)
            {
                if(result is not null)Array.Clear(result);
                if(primary is null)throw;
                primary.Data["PdfLibrary.SampleCleanupFailed"]=cleanup.GetType().Name;
            }
        }
    }

    // Clear before each literal keeps every code exactly nine bits. The tiny
    // fixture encodes the specified bytes, not a general LZW authoring API.
    private static byte[] LiteralLzw(byte[] raw,CancellationToken token)
    {
        var result=new byte[(checked(raw.Length*2+1)*9+7)/8];int bit=0;
        foreach(byte value in raw){token.ThrowIfCancellationRequested();Code(256);Code(value);}Code(257);return result;
        void Code(int value){for(int shift=8;shift>=0;shift--){if((value&(1<<shift))!=0)result[bit>>3]|=(byte)(1<<(7-(bit&7)));bit++;}}
    }
}
