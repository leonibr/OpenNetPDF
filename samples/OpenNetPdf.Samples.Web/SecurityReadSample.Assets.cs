using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityReadSample
{
    private static byte[] FontImageSource(string encryption,byte[] title,int revision,Func<byte[],byte,byte[]> encrypt,
        Action<long> work,CancellationToken token,bool importFriendly=false)
    {
        token.ThrowIfCancellationRequested();
        using var resource=typeof(SecurityReadSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ??throw new InvalidOperationException("The fixed licensed font is missing.");
        if(resource.Length>65536)throw new InvalidOperationException("The fixed font exceeds its allowance.");
        byte[] font=new byte[checked((int)resource.Length)],fontCipher=[],contentCipher=[],imageCipher=[],unicode=[],unicodeCipher=[];
        byte[] image=[255,32,32,32,255,32,32,32,255,255,255,255];
        byte[] content=Encoding.ASCII.GetBytes(".15 .4 .85 rg 10 10 220 160 re f\n1 1 1 rg BT /F1 38 Tf 1 0 0 1 30 115 Tm (AAA) Tj ET\nq 100 0 0 70 70 25 cm /Im0 Do Q\n");
        try
        {
            work(checked(3L*font.Length+8192));resource.ReadExactly(font);token.ThrowIfCancellationRequested();
            fontCipher=encrypt(font,144);contentCipher=encrypt(content,160);imageCipher=encrypt(image,176);
            if(importFriendly)
            {
                unicode=Encoding.ASCII.GetBytes("/CIDInit /ProcSet findresource begin 12 dict begin begincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /ImportA def /CMapType 2 def\n1 begincodespacerange <00> <FF> endcodespacerange\n1 beginbfchar <41> <0041> endbfchar\nendcmap CMapName currentdict /CMap defineresource pop end end\n");
                unicodeCipher=encrypt(unicode,192);
            }
            using var output=new MemoryStream(new byte[131072],true);output.SetLength(0);
            var offsets=new List<long>(12){0};
            Write("%PDF-1.7\n");output.Write([37,226,227,207,211,10]);
            Object("<< /Type /Catalog /Pages 2 0 R /Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel "+Number(revision==5?3:8)+" >> >> >>");
            Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << /Font << /F1 8 0 R >> /XObject << /Im0 7 0 R >> >> /Contents 4 0 R >>");
            Stream("",contentCipher);Object(encryption);
            Object("<< /Title <"+Convert.ToHexString(title)+"> >>");
            Stream("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8",imageCipher);
            Object("<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 9 0 R"
                +(importFriendly?" /ToUnicode 11 0 R":"")+" >>");
            Object("<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 32 /FontBBox [-1000 -1000 2000 2000] /Ascent 1000 /Descent -300 /CapHeight 700 /StemV 80 /FontFile2 10 0 R >>");
            Stream("/Length1 "+Number(font.Length),fontCipher);
            if(importFriendly)Stream("",unicodeCipher);
            long xref=output.Position;
            Write("xref\n0 "+Number(offsets.Count)+"\n0000000000 65535 f \n");
            for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
            Write("trailer\n<< /Size "+Number(offsets.Count)+" /Root 1 0 R /Info 6 0 R /Encrypt 5 0 R /ID [<00112233445566778899AABBCCDDEEFF><00112233445566778899AABBCCDDEEFF>] >>\nstartxref\n"+Number(xref)+"\n%%EOF\n");
            token.ThrowIfCancellationRequested();return output.ToArray();

            void Begin(){token.ThrowIfCancellationRequested();offsets.Add(output.Position);Write(Number(offsets.Count-1)+" 0 obj\n");}
            void Object(string body){Begin();Write(body+"\nendobj\n");}
            void Stream(string entries,byte[] bytes)
            {
                Begin();Write("<< "+entries+" /Length "+Number(bytes.Length)+" >>\nstream\n");
                for(int i=0;i<bytes.Length;i+=1024){token.ThrowIfCancellationRequested();int count=Math.Min(1024,bytes.Length-i);work(count);output.Write(bytes,i,count);}
                Write("\nendstream\nendobj\n");
            }
            void Write(string value){token.ThrowIfCancellationRequested();work(value.Length);output.Write(Encoding.ASCII.GetBytes(value));}
        }
        finally
        {
            foreach(var bytes in new[]{font,fontCipher,contentCipher,imageCipher,image,content,unicode,unicodeCipher})CryptographicOperations.ZeroMemory(bytes);
        }
        static string Number(long value)=>value.ToString(CultureInfo.InvariantCulture);
    }
}
