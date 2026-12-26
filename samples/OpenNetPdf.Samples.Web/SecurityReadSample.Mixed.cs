using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityReadSample
{
    private static async Task<object> ObserveInspections(byte[] source,string recipe,bool asynchronous,CancellationToken token)
    {
        // Independent static consumers run sequentially before the live document
        // opens. Each owns its source and security context; no guard reentry.
        await using(var input=new Input(source.ToArray(),asynchronous))
        {
            if(asynchronous)await PdfDocument.InspectVersionAsync(input,Options(recipe),token).ConfigureAwait(false);
            else PdfDocument.InspectVersion(input,Options(recipe),token);
        }
        await using(var input=new Input(source.ToArray(),asynchronous))
        {
            if(asynchronous)await PdfDocument.InspectDocumentInfoAsync(input,Options(recipe),token).ConfigureAwait(false);
            else PdfDocument.InspectDocumentInfo(input,Options(recipe),token);
        }
        await using(var input=new Input(source.ToArray(),asynchronous))
        {
            var limits=new PdfStreamFeatureInspectionOptions{MaxStreams=32,MaxExtensions=4,MaxResultBytes=32768,Deadline=TimeSpan.FromSeconds(30)};
            if(asynchronous)await PdfDocument.InspectStreamFeaturesAsync(input,limits,Options(recipe),token).ConfigureAwait(false);
            else PdfDocument.InspectStreamFeatures(input,limits,Options(recipe),token);
        }
        token.ThrowIfCancellationRequested();
        return new{versionInspected=true,documentInfoInspected=true,streamFeaturesInspected=true,
            qualification="Three independent keyed static consumers precede live Open sequentially; returned protected strings are not reported. No operation has run."};
    }

    private static async Task<object> ObserveMixed(PdfDocument document,string recipe,bool asynchronous,CancellationToken token)
    {
        byte[]? packet=null;byte[] copied=new byte[8192];
        try
        {
            packet=asynchronous?await document.GetXmpMetadataAsync(token).ConfigureAwait(false):document.GetXmpMetadata(token);
            var attachments=asynchronous?await document.GetAttachmentsAsync(token).ConfigureAwait(false):document.GetAttachments(token);
            long bytes=0;
            if(recipe is "mixed-eff-identity" or "mixed-eff-aes" or "mixed-efopen")
            {
                using var destination=new MemoryStream(copied,true);destination.SetLength(0);
                var result=asynchronous?await document.CopyAttachmentToAsync("file",destination,token).ConfigureAwait(false)
                    :document.CopyAttachmentTo("file",destination,token);
                bytes=result.BytesWritten;
            }
            token.ThrowIfCancellationRequested();
            return new {xmpBytes=packet?.Length??0,attachmentCount=attachments.Count,copiedAttachmentBytes=bytes,
                qualification="Actual metadata/attachment readers and bounded copy destination; decrypted values are omitted. EFF-only files still authenticate at Open. No consumer has run."};
        }
        finally
        {
            if(packet is not null)CryptographicOperations.ZeroMemory(packet);
            CryptographicOperations.ZeroMemory(copied);
        }
    }

    private static byte[] MixedSource(string recipe,int revision,Func<string,string> encryptionDictionary,Func<byte[],byte,byte[]> encrypt,
        Action<long> work,CancellationToken token)
    {
        bool metadataClear=recipe=="mixed-metadata-clear";
        bool identityStrings=recipe is "mixed-identity-strings" or "mixed-identity-defaults" or "mixed-efopen";
        bool identityStreams=recipe is "mixed-identity-streams" or "mixed-identity-defaults" or "mixed-eff-aes" or "mixed-efopen";
        bool explicitIdentity=recipe is "mixed-crypt-identity" or "mixed-crypt-default";
        bool explicitAes=recipe is "mixed-crypt-aes" or "mixed-identity-defaults";
        bool attachment=recipe is "mixed-eff-identity" or "mixed-eff-aes" or "mixed-efopen";
        bool metadata=recipe is "mixed-metadata-clear" or "mixed-metadata-encrypted";
        string pageFilter=revision==5?"StdCF":"PageCF",fileFilter=revision==5?"StdCF":"FileCF";
        string defaults=recipe=="mixed-identity-defaults"?"":" /StmF /"+(identityStreams?"Identity":pageFilter)+" /StrF /"+(identityStrings?"Identity":pageFilter);
        string filters=revision==5?" /CF << /StdCF << /CFM /AESV3 /Length 32 /AuthEvent /DocOpen >> /Identity null >>"
            :" /CF << /PageCF << /CFM /AESV3 /Length 32 /AuthEvent /DocOpen >>"
            +" /FileCF << /CFM /AESV3 /Length 32 /AuthEvent /"+(recipe=="mixed-efopen"?"EFOpen":"DocOpen")+" >> >>";
        string encryption=encryptionDictionary(filters+defaults+(attachment?" /EFF /"+(recipe=="mixed-eff-identity"?"Identity":fileFilter):""));
        const string paint=".15 .4 .85 rg 10 10 220 160 re f\n";
        const string extra=".9 .2 .1 rg 50 40 140 100 re f\n";
        const string embedded="Fixed embedded teaching content.\n";
        const string packet="<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" /></rdf:RDF></x:xmpmeta>";
        byte[] content=[],title=[],xmp=[],file=[],tail=[],key=[],filename=[];
        try
        {
            work(16384);
            content=Bytes(paint+ (recipe=="mixed-content-array"?"":extra),(!identityStreams||explicitAes)&&!explicitIdentity,96);
            title=Bytes("Fixed mixed encrypted teaching page",!identityStrings,112);
            xmp=Bytes(packet,metadata&&!metadataClear&&!identityStreams,128);
            file=Bytes(embedded,attachment&&recipe!="mixed-eff-identity",144);
            tail=Bytes(extra,false,160);
            key=Bytes("file",!identityStrings,176);filename=Bytes("teaching.txt",!identityStrings,192);
            using var output=new MemoryStream(new byte[131072],true);output.SetLength(0);
            var offsets=new long[11];
            Write("%PDF-1.7\n");
            Object(1,"<< /Type /Catalog /Pages 2 0 R /Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel "+N(revision==5?3:8)+" >> >>"
                +(metadata?" /Metadata 7 0 R":"")
                +(attachment?" /Names << /EmbeddedFiles << /Names [<"+Convert.ToHexString(key)+"> 8 0 R] >> >>":"")+" >>");
            Object(2,"<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Object(3,"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << >> /Contents "
                +(recipe=="mixed-content-array"?"[4 0 R 10 0 R]":"4 0 R")+" >>");
            string crypt=explicitIdentity?recipe=="mixed-crypt-default"?" /Filter /Crypt":" /Filter /Crypt /DecodeParms << /Name /Identity >>"
                :explicitAes?" /Filter /Crypt /DecodeParms << /Name /"+pageFilter+" >>":"";
            Stream(4,crypt,content);Object(5,encryption);Object(6,"<< /Title <"+Convert.ToHexString(title)+"> >>");
            if(metadata)Stream(7,"/Type /Metadata /Subtype /XML",xmp);else Object(7,"null");
            if(attachment)
            {
                Object(8,"<< /Type /Filespec /F <"+Convert.ToHexString(filename)+"> /EF << /F 9 0 R >> >>");
                // Type is optional: the EF binding, not a guessed dictionary name,
                // proves that this stream uses the actual EFF selection.
                Stream(9,"/Subtype /text#2Fplain /Params << /Size "+N(embedded.Length)+" >>",file);
            }
            else {Object(8,"null");Object(9,"null");}
            if(recipe=="mixed-content-array")Stream(10,"/Filter /Crypt /DecodeParms << /Name /Identity >>",tail);
            else Object(10,"null");
            long xref=output.Position;
            Write("xref\n0 11\n0000000000 65535 f \n");
            for(int i=1;i<11;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
            Trailer(xref,null);
            if(recipe=="mixed-incremental")
            {
                // Same context/descriptor and object generation; only encrypted
                // Info is rewritten in an ordinary bounded incremental section.
                Object(6,"<< /Title <"+Convert.ToHexString(title)+"> >>");
                long next=output.Position;
                Write("xref\n6 1\n"+offsets[6].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
                Trailer(next,xref);
            }
            token.ThrowIfCancellationRequested();return output.ToArray();
            void Object(int identity,string body){Begin(identity);Write(body+"\nendobj\n");}
            void Begin(int identity){offsets[identity]=output.Position;Write(N(identity)+" 0 obj\n");}
            void Stream(int identity,string entries,byte[] bytes)
            {Begin(identity);Write("<< "+entries+" /Length "+N(bytes.Length)+" >>\nstream\n");output.Write(bytes);Write("\nendstream\nendobj\n");}
            void Write(string value){token.ThrowIfCancellationRequested();output.Write(Encoding.ASCII.GetBytes(value));}
            void Trailer(long start,long? previous)
            {Write("trailer\n<< /Size 11 /Root 1 0 R /Info 6 0 R /Encrypt 5 0 R"
                +" /ID [<00112233445566778899AABBCCDDEEFF><00112233445566778899AABBCCDDEEFF>]"
                +(previous.HasValue?" /Prev "+N(previous.Value):"")+" >>\nstartxref\n"+N(start)+"\n%%EOF\n");}
        }
        finally
        {
            foreach(var bytes in new[]{content,title,xmp,file,tail,key,filename})CryptographicOperations.ZeroMemory(bytes);
        }
        byte[] Bytes(string value,bool encrypted,byte seed)
        {
            byte[] clear=Encoding.ASCII.GetBytes(value);
            if(!encrypted)return clear;
            try{return encrypt(clear,seed);}
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        static string N(long value)=>value.ToString(CultureInfo.InvariantCulture);
    }
}
