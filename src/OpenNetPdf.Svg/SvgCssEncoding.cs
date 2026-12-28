using System.Text;

namespace OpenNetPdf;

internal static class SvgCssEncoding
{
    internal static string? Charset(string media,SvgImportBudget budget)
    {
        string? result=null;int at=media.IndexOf(';');
        while(at>=0&&at<media.Length)
        {
            int end=media.IndexOf(';',at+1);if(end<0)end=media.Length;budget.Work(end-at);
            var part=media.AsSpan(at+1,end-at-1).Trim();int equal=part.IndexOf('=');
            if(equal>=0&&part[..equal].Trim().Equals("charset",StringComparison.OrdinalIgnoreCase))
            {
                var value=part[(equal+1)..].Trim();if(value.Length>=2&&value[0]==value[^1]&&value[0] is '\'' or '"')value=value[1..^1];
                if(value.IsEmpty)throw budget.Malformed("SvgCssEncoding");budget.Reserve(64L+2L*value.Length);string owned=new(value);
                if(result is not null&&!result.Equals(owned,StringComparison.OrdinalIgnoreCase))throw budget.Malformed("SvgCssEncoding");result=owned;
            }
            at=end<media.Length?end:-1;
        }
        return result;
    }
    internal static string Decode(SvgResourceBytes resource,SvgImportBudget budget)
    {
        byte[] bytes=resource.Bytes;budget.Reserve(1536L+4L*bytes.Length);budget.Work(bytes.Length);
        int skip=0;string? name=resource.Charset;
        // CSS byte-order marks take precedence over transport and @charset.
        if(bytes.Length>=3&&bytes[0]==239&&bytes[1]==187&&bytes[2]==191){name="utf-8";skip=3;}
        else if(bytes.Length>=2&&bytes[0]==255&&bytes[1]==254){name="utf-16le";skip=2;}
        else if(bytes.Length>=2&&bytes[0]==254&&bytes[1]==255){name="utf-16be";skip=2;}
        else if(name is null&&bytes.Length>=12)
        {
            const string prefix="@charset \"";bool matches=true;
            for(int i=0;i<prefix.Length;i++){budget.Work(1);if(char.ToLowerInvariant((char)bytes[i])!=prefix[i])matches=false;}
            if(matches)
            {
                int end=prefix.Length;while(end<bytes.Length&&end<1024&&bytes[end]!=34){budget.Work(1);end++;}
                if(end+1<bytes.Length&&end<1024&&bytes[end]==34&&bytes[end+1]==59)
                {budget.Reserve(64L+2L*(end-prefix.Length));name=Encoding.ASCII.GetString(bytes,prefix.Length,end-prefix.Length);}
            }
        }
        name??="utf-8";budget.Work(name.Length);budget.Reserve(64L+2L*name.Length);name=name.ToLowerInvariant();
        Encoding encoding=name switch
        {
            "utf-8" or "utf8"=>new UTF8Encoding(false,true),"utf-16le"=>new UnicodeEncoding(false,false,true),
            "utf-16be"=>new UnicodeEncoding(true,false,true),"us-ascii" or "ascii"=>Encoding.GetEncoding(20127,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback),
            "iso-8859-1" or "latin1"=>Encoding.Latin1,_=>throw budget.Unsupported("SvgCssEncoding")
        };
        var decoder=encoding.GetDecoder();var chars=new char[bytes.Length];int written=0;
        try
        {
            for(int at=skip;at<bytes.Length;)
            {
                int n=Math.Min(1024,bytes.Length-at);budget.Work(n);
                decoder.Convert(bytes.AsSpan(at,n),chars.AsSpan(written),at+n==bytes.Length,out int consumed,out int produced,out _);
                if(consumed!=n)throw budget.Malformed("SvgCssEncoding");written+=produced;at+=consumed;
            }
            budget.Work(written);return string.Create(written,(chars,budget),static(output,state)=>
            {for(int at=0;at<output.Length;at+=1024){int n=Math.Min(1024,output.Length-at);state.budget.Work(n);state.chars.AsSpan(at,n).CopyTo(output.Slice(at,n));}});
        }
        catch(DecoderFallbackException){throw budget.Malformed("SvgCssEncoding");}
        finally{Array.Clear(chars);budget.Release(64L+2L*bytes.Length);}
    }
}
