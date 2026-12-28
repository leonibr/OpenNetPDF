using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class CodecRenderSample
{
    private static async Task<byte[]> InlineSource(string recipe,bool asynchronous,CancellationToken token,string? control=null)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        byte[] payload=[0,85,170,255];
        string entries="/W 4 /H 1 /BPC 8 /CS /G";
        try
        {
            switch(recipe)
            {
                case "inline-rgb":entries="/W 4 /H 1 /BPC 8 /CS /RGB";
                    payload=[255,30,20,20,220,60,30,60,255,255,230,20];break;
                case "inline-gray2":entries="/W 4 /H 1 /BPC 2 /CS /G";payload=[0x1B];break;
                case "inline-gray16":entries="/W 4 /H 1 /BPC 16 /CS /G";payload=[0,0,85,85,170,170,255,255];break;
                case "inline-indexed":entries="/W 4 /H 1 /BPC 2 /CS [/I /RGB 3 <000000FF000000FF00FFFFFF>]";
                    payload=[0x1B];break;
                case "inline-stencil":entries="/W 8 /H 1 /BPC 1 /IM true /D [0 1]";payload=[0xAA];break;
                case "inline-decode":entries+=" /D [1 0]";break;
                case "inline-ei-bytes":entries="/W 4 /H 1 /BPC 8 /CS /RGB";
                    payload=[32,69,73,32,255,0,0,0,255,255,255,255];break;
                case "inline-asciihex":entries+=" /F /AHx";payload=Encoding.ASCII.GetBytes("0055AAFF>");break;
                case "inline-ascii85":entries+=" /F /A85";payload=Encoding.ASCII.GetBytes("z~>");break;
                case "inline-runlength":entries+=" /F /RL";payload=[3,0,85,170,255,128];break;
                case "inline-flate":
                    entries+=" /F /Fl";
                    using(var encoded=new MemoryStream(new byte[128],true))
                    {
                        encoded.SetLength(0);
                        using(var compressor=new ZLibStream(encoded,CompressionLevel.SmallestSize,true))compressor.Write(payload);
                        Array.Clear(payload);payload=encoded.ToArray();
                    }
                    break;
                case "inline-lzw":
                    entries+=" /F /LZW";
                    // Fixed original literal codes, not a general LZW encoder.
                    // Clear + four literals + EOD fit the initial nine-bit width.
                    ushort[] codes=[256,0,85,170,255,257];
                    payload=new byte[7];uint pending=0;int bits=0,at=0;
                    foreach(ushort code in codes)
                    {
                        pending=(pending<<9)|code;bits+=9;
                        while(bits>=8){bits-=8;payload[at++]=(byte)((pending>>bits)&255);}
                    }
                    if(bits!=0)payload[at]=(byte)((pending<<(8-bits))&255);
                    break;
                case "inline-named-color":entries="/W 4 /H 1 /BPC 8 /CS /SampleGray";break;
                case "inline-full-keys":entries="/Width 4 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray /Interpolate true";break;
                case "inline-unknown-keys":entries+=" /Type /Image /Subtype /Image /Length 0 /Ignored [1 2 (EI)]";break;
                case "inline-fax-1d":
                case "inline-fax-mixed":
                case "inline-fax-group4":
                    string fax=recipe=="inline-fax-1d"?"fax-1d":recipe=="inline-fax-mixed"?"fax-mixed":"fax-2d";
                    entries="/W 8 /H 2 /BPC 1 /CS /G /F /CCF /DP << /Columns 8 /Rows 2 /EndOfBlock false /K "
                        +(recipe=="inline-fax-1d"?"0":recipe=="inline-fax-mixed"?"1":"-1")
                        +(recipe=="inline-fax-mixed"?" /EndOfLine true":"")+" >>";
                    using(var asset=typeof(CodecRenderSample).Assembly.GetManifestResourceStream("sample-codec/"+fax+".bin")
                        ??throw new InvalidOperationException("The original inline fax sample is missing."))
                    {
                        if(asset.Length is <=0 or >30000)throw new InvalidOperationException("The inline fax source exceeds its bound.");
                        payload=new byte[checked((int)asset.Length)];
                        if(asynchronous)await asset.ReadExactlyAsync(payload,token).ConfigureAwait(false);
                        else asset.ReadExactly(payload);
                    }
                    break;
                case "inline-jpeg-gray":
                case "inline-jpeg-rgb":
                    bool gray=recipe=="inline-jpeg-gray";
                    entries="/W 64 /H 64 /BPC 8 /CS /"+(gray?"G":"RGB")+" /F /DCT";
                    using(var asset=typeof(CodecRenderSample).Assembly.GetManifestResourceStream(gray?"sample-jpeg-gray.jpg":"sample-jpeg-rgb.jpg")
                        ??throw new InvalidOperationException("The licensed inline JPEG sample is missing."))
                    {
                        if(asset.Length is <=0 or >30000)throw new InvalidOperationException("The inline JPEG source exceeds its bound.");
                        payload=new byte[checked((int)asset.Length)];
                        if(asynchronous)await asset.ReadExactlyAsync(payload,token).ConfigureAwait(false);
                        else asset.ReadExactly(payload);
                    }
                    break;
                case "inline-gray":break;
                case "inline-crlf":break;
                case "inline-leading-lf":payload=[10,85,170,255];break;
                default:throw new ArgumentOutOfRangeException(nameof(recipe));
            }
            if(control is not null)
            {
                switch(control)
                {
                    case "inline-malformed-raw":entries="/W 4 /H 1 /BPC 3 /CS /G";break;
                    case "inline-truncated-raw":entries="/W 64 /H 64 /BPC 8 /CS /G";break;
                    case "inline-missing-ei":case "inline-undelimited-ei":case "inline-invalid-id-separator":break;
                    case "inline-alias-type":entries="/W (4) /H 1 /BPC 8 /CS /G";break;
                    case "inline-missing-eod":entries+=" /F /AHx";Array.Clear(payload);payload=Encoding.ASCII.GetBytes("0055AAFF");break;
                    case "inline-forbidden-jpx":entries+=" /F /JPXDecode";break;
                    case "inline-forbidden-jbig2":entries+=" /F /JBIG2Decode";break;
                    case "inline-unknown-filter":entries+=" /F /UnsupportedInlineFilter";break;
                    default:throw new ArgumentOutOfRangeException(nameof(control));
                }
            }
            using var program=new MemoryStream(new byte[131072],true);program.SetLength(0);
            Paint("q .85 .2 .3 rg 80 0 0 90 15 35 cm\n");
            Paint("q .15 .65 .3 rg 80 0 0 90 105 35 cm\n");
            using var output=new MemoryStream(new byte[SourceLimit],true);output.SetLength(0);
            var offsets=new long[5];Write("%PDF-1.7\n");
            Object(1,"<< /Type /Catalog /Pages 2 0 R >>");
            Object(2,"<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Object(3,"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Resources << /ColorSpace << /SampleGray /DeviceGray >> >> /Contents 4 0 R >>");
            offsets[4]=output.Position;
            Write("4 0 obj\n<< /Length "+N(program.Length)+" >>\nstream\n");
            program.Position=0;program.CopyTo(output);Write("\nendstream\nendobj\n");
            long xref=output.Position;Write("xref\n0 5\n0000000000 65535 f \n");
            for(int i=1;i<5;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
            Write("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"+N(xref)+"\n%%EOF\n");
            token.ThrowIfCancellationRequested();return output.ToArray();
            void Paint(string transform)
            {
                string separator=control=="inline-invalid-id-separator"?"/":recipe=="inline-crlf"?"\r\n":recipe=="inline-leading-lf"?" ":"\n";
                string end=control=="inline-missing-ei"?"\nQ\n":control=="inline-undelimited-ei"?"\nEIx Q\n":"\nEI Q\n";
                token.ThrowIfCancellationRequested();program.Write(Encoding.ASCII.GetBytes(transform+"BI "+entries+" ID"+separator));
                program.Write(payload);program.Write(Encoding.ASCII.GetBytes(end));
            }
            void Object(int number,string value){offsets[number]=output.Position;Write(N(number)+" 0 obj\n"+value+"\nendobj\n");}
            void Write(string value){token.ThrowIfCancellationRequested();output.Write(Encoding.ASCII.GetBytes(value));}
            static string N(long value)=>value.ToString(CultureInfo.InvariantCulture);
        }
        finally{Array.Clear(payload);}
    }
}
