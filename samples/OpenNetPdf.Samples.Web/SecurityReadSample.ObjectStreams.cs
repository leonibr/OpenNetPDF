using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityReadSample
{
    private static byte[] ObjectStreamSource(byte[] content,string encryption,int revision,
        Func<string,byte,byte[]> encrypt,Action<long> work,CancellationToken token)
    {
        const string page="<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << >> /Contents 4 0 R >>";
        const string info="<< /Title (Fixed encrypted teaching page) >>";
        // Member strings are plaintext inside the once-encrypted object stream.
        string header="3 0 6 "+Number(page.Length+1)+" ";
        work(8192);
        byte[] objects=encrypt(header+page+" "+info,128),xref=[];
        try
        {
            using var output=new MemoryStream(new byte[65536],true);output.SetLength(0);
            long[] offsets=new long[9];
            Write("%PDF-1.7\n");output.Write([37,226,227,207,211,10]);
            Object(1,"<< /Type /Catalog /Pages 2 0 R /Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel "+Number(revision==5?3:8)+" >> >> >>");
            Object(2,"<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Stream(4,"",content);Object(5,encryption);
            Stream(7,"/Type /ObjStm /N 2 /First "+Number(header.Length),objects);
            long xrefOffset=output.Position;offsets[8]=xrefOffset;
            // Xref streams and their dictionaries are not encrypted.
            xref=new byte[9*7];
            Entry(0,0,0,65535);
            for(int i=1;i<9;i++)
            {
                if(i==3)Entry(i,2,7,0);
                else if(i==6)Entry(i,2,7,1);
                else Entry(i,1,checked((uint)offsets[i]),0);
            }
            Stream(8,"/Type /XRef /Size 9 /W [1 4 2] /Index [0 9] /Root 1 0 R /Info 6 0 R /Encrypt 5 0 R"
                +" /ID [<00112233445566778899AABBCCDDEEFF><00112233445566778899AABBCCDDEEFF>]",xref);
            Write("startxref\n"+Number(xrefOffset)+"\n%%EOF\n");
            token.ThrowIfCancellationRequested();return output.ToArray();

            void Entry(int index,byte type,uint field,ushort generation)
            {
                token.ThrowIfCancellationRequested();int at=index*7;xref[at]=type;
                BinaryPrimitives.WriteUInt32BigEndian(xref.AsSpan(at+1,4),field);
                BinaryPrimitives.WriteUInt16BigEndian(xref.AsSpan(at+5,2),generation);
            }
            void Begin(int identity){token.ThrowIfCancellationRequested();offsets[identity]=output.Position;Write(Number(identity)+" 0 obj\n");}
            void Object(int identity,string body){Begin(identity);Write(body+"\nendobj\n");}
            void Stream(int identity,string entries,byte[] bytes)
            {
                Begin(identity);Write("<< "+entries+" /Length "+Number(bytes.Length)+" >>\nstream\n");
                token.ThrowIfCancellationRequested();output.Write(bytes);Write("\nendstream\nendobj\n");
            }
            void Write(string value){token.ThrowIfCancellationRequested();work(value.Length);output.Write(Encoding.ASCII.GetBytes(value));}
        }
        finally{CryptographicOperations.ZeroMemory(objects);CryptographicOperations.ZeroMemory(xref);}
        static string Number(long value)=>value.ToString(CultureInfo.InvariantCulture);
    }
}
