using System.Text;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<string> FormText(FormContext c,Value raw,bool name=false,bool streamAllowed=false)
    {
        byte[]? payload=null;long held=0;
        try
        {
            if(raw is Reference reference)
            {
                var header=c.Asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
                if(header.Stream)
                {
                    if(name || !streamAllowed || header.Value is not Dictionary stream)throw FormMalformed(c.Origin);
                    await c.Closed(stream,"Length","Filter","DecodeParms","DL").ConfigureAwait(false);
                    payload=c.Asynchronous?await ReadImageCodecPayloadAsync(reference,c.Origin,terminal:false,maximumBytes:c.Limits.MaxFormTextBytes-c.TextBytes,useImageLimit:false,limitName:"MaxFormTextBytes").ConfigureAwait(false)
                        :ReadImageCodecPayload(reference,c.Origin,terminal:false,maximumBytes:c.Limits.MaxFormTextBytes-c.TextBytes,useImageLimit:false,limitName:"MaxFormTextBytes");
                    held=ImageCodecArrayStorage(payload.Length);raw=new Text(payload);
                }
                else raw=header.Value;
            }
            else raw=await c.Resolve(raw).ConfigureAwait(false);
            byte[] bytes=raw switch { Text t when !name=>t.Bytes,Name n when name=>n.Bytes,_=>throw FormMalformed(c.Origin) };
            bool unicode=!name && bytes.Length>=2 && bytes[0]==254 && bytes[1]==255;
            int units=0;long encoded=0;
            for(int at=unicode?2:0;at<bytes.Length;)
            {
                int scalar=Scalar(ref at);units+=scalar>65535?2:1;
                encoded+=scalar<128?1:scalar<2048?2:scalar<65536?3:4;
                if(encoded>c.Limits.MaxFormTextBytes-c.TextBytes)throw budget.Limit("MaxFormTextBytes",c.Origin);
            }
            c.Text(encoded);c.Reserve(128L+2L*units);
            var result=new char[units];c.Reserve(64L+2L*units);int write=0;
            for(int at=unicode?2:0;at<bytes.Length;)
            {
                int scalar=Scalar(ref at);
                if(scalar<=65535)result[write++]=(char)scalar;
                else {scalar-=65536;result[write++]=(char)(0xd800+(scalar>>10));result[write++]=(char)(0xdc00+(scalar&1023));}
            }
            try { return new string(result); }
            finally { if(budget.Security is not null)System.Array.Clear(result); }
            int Scalar(ref int at)
            {
                c.Work();int scalar;
                if(!unicode)
                {
                    if(!PdfDocEncodingData.TryDecode(bytes[at++],out char ch))throw FormUnsupported(c.Origin);
                    if(name && (ch<32||ch==127||ch is >= '\u0080' and <= '\u009f'))throw FormUnsupported(c.Origin);return ch;
                }
                if(at>bytes.Length-2)throw FormMalformed(c.Origin);int first=(bytes[at]<<8)|bytes[at+1];at+=2;
                if(first is >=0xdc00 and <=0xdfff)throw FormMalformed(c.Origin);
                if(first is <0xd800 or >0xdbff)return first;
                if(at>bytes.Length-2)throw FormMalformed(c.Origin);int second=(bytes[at]<<8)|bytes[at+1];at+=2;
                if(second is <0xdc00 or >0xdfff)throw FormMalformed(c.Origin);return 65536+((first-0xd800)<<10)+second-0xdc00;
            }
        }
        finally {RetireSecurityPayload(payload);payload=null;budget.ReleaseStorage(held);}
    }
    private async ValueTask<string?> FormOptionalText(FormContext c,Dictionary dictionary,string key)
    {if(!TryGet(dictionary,key,out var raw) || raw is Null)return null; if(raw is Reference r){var h=c.Asynchronous?await ReadImportObjectAsync(r).ConfigureAwait(false):ReadImportObject(r);if(!h.Stream && h.Value is Null)return null;}return await FormText(c,raw).ConfigureAwait(false);}

    private void FormRichText(FormContext c,PdfFormRichText rich)
    {
        c.Reserve(1024);RequireEdition(5,c.Origin);
        FormRichTextValidation.Validate(rich,c.Limits.MaxFormTextBytes,c.Limits.MaxFormDepth,VersionInfo?.EffectiveVersion?.Minor??7,
            amount=>c.Reserve(amount),amount=>c.Work(amount),()=>c.Node(),()=>FormUnsupported(c.Origin),()=>FormMalformed(c.Origin),name=>budget.Limit(name,c.Origin));
    }
    private void FormStyle(FormContext c,string style)
    {
        c.Reserve(512);FormRichTextValidation.ValidateStyle(style,amount=>c.Reserve(amount),amount=>c.Work(amount),()=>FormUnsupported(c.Origin));
    }
}
