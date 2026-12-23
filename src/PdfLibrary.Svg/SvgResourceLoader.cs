namespace PdfLibrary;

internal sealed partial class SvgResourceLoader
{
    private sealed record RequestEntry(string? Referrer,string Reference,PdfSvgResourceKind Kind,SvgResourceBytes Resource,RequestEntry? Next);
    private sealed record IdentityEntry(SvgResourceBytes Resource,IdentityEntry? Next);
    private sealed record ActiveEntry(string Identity,ActiveEntry? Previous);
    private RequestEntry? requests;
    private IdentityEntry? identities;
    private ActiveEntry? active;
    private long resourceBytes;
    private int requestCount,activeDepth,serial;
    internal int ResourceCount=>requestCount;
    internal long ResourceBytes=>resourceBytes;

    internal partial void Enter(string identity)
    {
        ValidateIdentity(identity);budget.Work(1);
        for(var entry=active;entry is not null;entry=entry.Previous)
            if(Same(entry.Identity,identity))throw budget.Malformed("SvgResourceCycle");
        if(activeDepth>=budget.Options.MaxReferenceDepth)throw budget.Limit("MaxReferenceDepth");
        budget.Reserve(64);active=new(identity,active);activeDepth++;
    }
    internal partial void Exit(string identity)
    {
        // Scope cleanup must work after cancellation, deadline and quota failure.
        if(active is not { } entry||!string.Equals(entry.Identity,identity,StringComparison.Ordinal))
            throw new InvalidOperationException("SVG resource scopes must unwind in order.");
        active=entry.Previous;activeDepth--;budget.Release(64);
    }

    internal partial async ValueTask<SvgResourceBytes> Load(string reference,string? referringResource,PdfSvgResourceKind kind)
    {
        budget.Check();
        if(string.IsNullOrEmpty(reference))throw budget.Malformed("SvgResourceReference");
        if(referringResource is not null)ValidateIdentity(referringResource);
        bool data=reference.StartsWith("data:",StringComparison.OrdinalIgnoreCase);
        if(!data&&reference.Length>budget.Options.MaxTokenCharacters)throw budget.Limit("MaxTokenCharacters");
        long encodedMaximum=checked(3L*budget.Options.MaxResourceBytesPerItem+budget.Options.MaxTokenCharacters+6);
        if(data&&reference.Length>encodedMaximum)throw budget.Limit("MaxResourceBytesPerItem");
        budget.Work(reference.Length+16L);
        for(var old=requests;old is not null;old=old.Next)
        {
            budget.Work(1);
            if(old.Kind==kind&&Same(old.Referrer,referringResource)&&Same(old.Reference,reference))return old.Resource;
        }
        if(requestCount>=budget.Options.MaxResources)throw budget.Limit("MaxResources");
        long maximum=Math.Min(budget.Options.MaxResourceBytesPerItem,budget.Options.MaxResourceBytes-resourceBytes);
        if(maximum<=0)throw budget.Limit("MaxResourceBytes");
        budget.Reserve(256); // Request, descriptor and asynchronous continuation.
        long dataStorage=0;
        try
        {
            PdfSvgResource supplied;
            if(data)
            {
                var decoded=Data(reference,maximum,kind);dataStorage=64L+decoded.Bytes.Length;
                // A data identity is local to this loader. The full URI is never
                // placed in identity diagnostics or delegated to the resolver.
                supplied=new("data:svg-resource-"+(++serial).ToString(System.Globalization.CultureInfo.InvariantCulture),decoded.Media,decoded.Bytes);
            }
            else
            {
                var resolver=budget.Options.ResourceResolver;
                if(resolver is null)throw budget.Unsupported("SvgResourceResolverRequired");
                var request=new PdfSvgResourceRequest(reference,referringResource,kind,maximum);
                budget.Check();
                try
                {
                    supplied=asynchronous?await resolver.ResolveAsync(request,budget.Token).ConfigureAwait(false)
                        :resolver.Resolve(request,budget.Token);
                }
                catch(Exception error)
                {
                    try{error.Data["PdfLibrary.SvgResourceKind"]=kind.ToString();}
                    catch(Exception){ }
                    throw;
                }
                budget.Check();
            }
            return Snapshot(supplied,reference,referringResource,kind);
        }
        finally
        {
            if(dataStorage!=0)budget.Release(dataStorage);
            budget.Release(256);
        }
    }

    private SvgResourceBytes Snapshot(PdfSvgResource supplied,string reference,string? referrer,PdfSvgResourceKind kind)
    {
        if(supplied is null)throw budget.Malformed("SvgResourceResult");
        ValidateIdentity(supplied.Identity);
        string media=Media(supplied.MediaType,kind);
        string? charset=media=="text/css"?SvgCssEncoding.Charset(supplied.MediaType,budget):null;
        int length=supplied.Bytes.Length;
        if(length>budget.Options.MaxResourceBytesPerItem)throw budget.Limit("MaxResourceBytesPerItem");
        if(length>budget.Options.MaxResourceBytes-resourceBytes)throw budget.Limit("MaxResourceBytes");
        resourceBytes+=length;
        long copyStorage=64L+length;budget.Reserve(copyStorage);
        byte[]? copy=null;bool retained=false;
        try
        {
            budget.Work(length);copy=new byte[length];
            for(int at=0;at<length;at+=1024)
            {
                int count=Math.Min(1024,length-at);budget.Work(count);
                supplied.Bytes.Span.Slice(at,count).CopyTo(copy.AsSpan(at,count));
            }
            budget.Check();
            if(media=="image/png"&&(length<8||copy[0]!=137||copy[1]!=80||copy[2]!=78||copy[3]!=71||copy[4]!=13||copy[5]!=10||copy[6]!=26||copy[7]!=10)
                ||media=="image/jpeg"&&(length<2||copy[0]!=255||copy[1]!=216))throw budget.Malformed("SvgResourceMediaTypeMismatch");
            SvgResourceBytes? original=null;
            for(var entry=identities;entry is not null;entry=entry.Next)
            {
                budget.Work(1);if(!Same(entry.Resource.Identity,supplied.Identity))continue;
                original=entry.Resource;break;
            }
            if(original is not null)
            {
                if(original.MediaType!=media||original.Bytes.Length!=length||!string.Equals(original.Charset,charset,StringComparison.OrdinalIgnoreCase))throw budget.Malformed("SvgResourceIdentityConflict");
                for(int at=0;at<length;at+=1024)
                {
                    int count=Math.Min(1024,length-at);budget.Work(count);
                    if(!original.Bytes.AsSpan(at,count).SequenceEqual(copy.AsSpan(at,count)))throw budget.Malformed("SvgResourceIdentityConflict");
                }
            }
            string ownedReference=Own(reference);
            string? ownedReferrer=referrer is null?null:Own(referrer);
            SvgResourceBytes result;
            if(original is not null)result=original;
            else
            {
                string identity=Own(supplied.Identity);budget.Reserve(192);
                result=new(identity,media,copy,charset);identities=new(result,identities);retained=true;
            }
            budget.Reserve(128);requests=new(ownedReferrer,ownedReference,kind,result,requests);requestCount++;
            return result;
        }
        finally{if(!retained)budget.Release(copyStorage);}
    }

    private void ValidateIdentity(string identity)
    {
        if(string.IsNullOrEmpty(identity))throw budget.Malformed("SvgResourceResult");
        if(identity.Length>budget.Options.MaxTokenCharacters)throw budget.Limit("MaxTokenCharacters");
        budget.Work(identity.Length);
    }
    private string Own(string value)
    {
        budget.Reserve(128L+4L*value.Length);
        try
        {
            budget.Work(value.Length);var characters=new char[value.Length];
            for(int at=0;at<value.Length;at+=1024)
            {int count=Math.Min(1024,value.Length-at);budget.Work(count);value.AsSpan(at,count).CopyTo(characters.AsSpan(at,count));}
            budget.Work(value.Length);return new string(characters);
        }
        finally{budget.Release(64L+2L*value.Length);}
    }
    private bool Same(string? left,string? right)
    {
        budget.Work(1);if(left is null||right is null)return left is null&&right is null;
        if(left.Length!=right.Length)return false;
        for(int at=0;at<left.Length;at+=1024)
        {int count=Math.Min(1024,left.Length-at);budget.Work(count);if(!left.AsSpan(at,count).SequenceEqual(right.AsSpan(at,count)))return false;}
        return true;
    }
    private string Media(string value,PdfSvgResourceKind kind)
    {
        if(string.IsNullOrEmpty(value))throw budget.Malformed("SvgResourceResult");
        if(value.Length>budget.Options.MaxTokenCharacters)throw budget.Limit("MaxTokenCharacters");
        budget.Work(value.Length);int semicolon=value.IndexOf(';');
        var name=(semicolon<0?value.AsSpan():value.AsSpan(0,semicolon)).Trim();
        string media=name.Equals("image/png",StringComparison.OrdinalIgnoreCase)?"image/png"
            :name.Equals("image/jpeg",StringComparison.OrdinalIgnoreCase)?"image/jpeg"
            :name.Equals("image/svg+xml",StringComparison.OrdinalIgnoreCase)?"image/svg+xml"
            :name.Equals("text/css",StringComparison.OrdinalIgnoreCase)?"text/css"
            :throw budget.Unsupported("SvgResourceMediaType");
        if(kind==PdfSvgResourceKind.Svg&&media!="image/svg+xml"||kind==PdfSvgResourceKind.Stylesheet&&media!="text/css"
            ||kind==PdfSvgResourceKind.Image&&media=="text/css")throw budget.Malformed("SvgResourceMediaTypeMismatch");
        return media;
    }

    private (string Media,byte[] Bytes) Data(string reference,long maximum,PdfSvgResourceKind kind)
    {
        int comma=5;
        for(;comma<reference.Length&&reference[comma]!=',';comma++)
        {
            budget.Work(1);
            if(comma-5>=budget.Options.MaxTokenCharacters)throw budget.Limit("MaxTokenCharacters");
        }
        if(comma==reference.Length||comma==5)throw budget.Malformed("SvgDataUri");
        var header=reference.AsSpan(5,comma-5);
        bool base64=header.EndsWith(";base64",StringComparison.OrdinalIgnoreCase);
        if(base64)header=header[..^7];
        long headerStorage=64L+2L*header.Length;budget.Reserve(headerStorage);
        try{budget.Work(header.Length);_=Media(new string(header),kind);}
        finally{budget.Release(headerStorage);}
        int begin=comma+1,payloadLength=reference.Length-begin,capacity;
        if(base64)
        {
            if(payloadLength%4!=0)throw budget.Malformed("SvgDataUri");
            int padding=payloadLength>0&&reference[^1]=='='?payloadLength>1&&reference[^2]=='='?2:1:0;
            long length=(long)payloadLength/4*3-padding;Admit(length);capacity=(int)length;
            if(payloadLength>4L*((maximum+2)/3))throw budget.Limit("MaxResourceBytesPerItem");
            for(int at=begin;at<reference.Length;at++)
            {
                budget.Work(1);char c=reference[at];
                if(!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/' or '='))
                    throw budget.Malformed("SvgDataUri");
            }
        }
        else
        {
            capacity=0;
            for(int at=begin;at<reference.Length;at++)
            {
                budget.Work(1);
                if(reference[at]=='%')
                {
                    if(at+2>=reference.Length||Hex(reference[at+1])<0||Hex(reference[at+2])<0)throw budget.Malformed("SvgDataUri");
                    at+=2;
                }
                else if(reference[at]>127)throw budget.Malformed("SvgDataUri");
                capacity++;Admit(capacity);
            }
        }
        long storage=64L+capacity;budget.Reserve(storage);
        bool completed=false;
        try
        {
            budget.Work(capacity);var bytes=new byte[capacity];
            if(base64)
            {
                int written=0;
                for(int at=begin;at<reference.Length;at+=1024)
                {
                    int count=Math.Min(1024,reference.Length-at);budget.Work(count);
                    // Every chunk ends at a four-character quantum. Padding is
                    // accepted only in the final quantum of the complete URI.
                    var encoded=reference.AsSpan(at,count);
                    if(at+count<reference.Length&&encoded.IndexOf('=')>=0)throw budget.Malformed("SvgDataUri");
                    if(!Convert.TryFromBase64Chars(encoded,bytes.AsSpan(written),out int decoded))throw budget.Malformed("SvgDataUri");
                    budget.Work(decoded);written+=decoded;
                }
                if(written!=capacity)throw budget.Malformed("SvgDataUri");
            }
            else
                for(int at=begin,to=0;at<reference.Length;at++,to++)
                {
                    budget.Work(1);
                    if(reference[at]=='%'){bytes[to]=(byte)(16*Hex(reference[at+1])+Hex(reference[at+2]));at+=2;}
                    else bytes[to]=(byte)reference[at];
                }
            budget.Check();budget.Reserve(64L+2L*header.Length);string declaredMedia=new(header);completed=true;return(declaredMedia,bytes);
        }
        finally{if(!completed)budget.Release(storage);}

        void Admit(long count)
        {
            if(count<0)throw budget.Malformed("SvgDataUri");
            if(count>budget.Options.MaxResourceBytesPerItem)throw budget.Limit("MaxResourceBytesPerItem");
            if(count>maximum)throw budget.Limit("MaxResourceBytes");
        }
        static int Hex(char c)=>c is >= '0' and <= '9'?c-'0':c is >= 'A' and <= 'F'?c-'A'+10:c is >= 'a' and <= 'f'?c-'a'+10:-1;
    }
}
