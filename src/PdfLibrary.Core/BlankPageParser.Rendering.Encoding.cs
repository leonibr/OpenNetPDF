namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<ushort[]> ReadRenderingSimpleGlyphs(Dictionary font,Dictionary descriptor,
        UnicodeTrueTypeValidationResult program,long origin,bool asynchronous)
    {
        var limits=renderingBudget!;var source=new PdfRenderSource(Offset:origin);
        budget.Storage(512,origin);
        if(await Get(descriptor,"Flags").ConfigureAwait(false) is not Number{Integer:{ } flags})throw budget.Malformed(origin);
        if((flags&4)!=0)throw limits.Unsupported("I47-font-encoding",source);
        var encoding=await Get(font,"Encoding").ConfigureAwait(false);Array? differences=null;Name? basis=encoding as Name;
        if(encoding is Dictionary dictionary)
        {
            foreach(var field in dictionary.Items)
            {limits.Work(1);if(!Matches(field.Key,"Type")&&!Matches(field.Key,"BaseEncoding")&&!Matches(field.Key,"Differences"))throw limits.Unsupported("I47-font-encoding",source);}
            if(await Get(dictionary,"Type").ConfigureAwait(false) is { } type&&(type is not Name name||!Matches(name.Bytes,"Encoding")))throw budget.Malformed(origin);
            basis=await Get(dictionary,"BaseEncoding").ConfigureAwait(false) as Name;
            if(await Get(dictionary,"Differences").ConfigureAwait(false) is { } raw)
                differences=raw as Array??throw budget.Malformed(origin);
        }
        if(basis is null)throw limits.Unsupported("I47-font-encoding",source);
        int kind=Matches(basis.Bytes,"WinAnsiEncoding")?0:Matches(basis.Bytes,"MacRomanEncoding")?1:-1;
        if(kind<0)throw limits.Unsupported("I47-font-encoding",source);
        const long temporary=96+256*4;budget.Storage(temporary,origin);limits.Work(512);
        int[]? scalars=null;ushort[]? result=null;bool transferred=false;
        try
        {
            scalars=new int[256];
            for(int code=0;code<256;code++){limits.Work(1);scalars[code]=PdfDocumentBuilder.ImportedEncodingScalar(kind,code);}
            if(differences is not null)
            {
                int at=-1;
                foreach(var raw in differences.Items)
                {
                    limits.Work(1);var value=await Resolve(raw).ConfigureAwait(false);
                    if(value is Number{Integer:>=0 and <=255} restart)at=(int)restart.Integer!.Value;
                    else if(value is Name glyph&&at is >=0 and <=255)
                        scalars[at++]=PdfDocumentBuilder.ImportedGlyphScalar(glyph.Bytes,limits.Work);
                    else throw budget.Malformed(origin);
                }
            }
            budget.Storage(96+256*2,origin);limits.Work(512);result=new ushort[256];
            for(int code=0;code<256;code++)
            {limits.Work(1);if(scalars[code]>=0)result[code]=program.GlyphForScalar(scalars[code],limits.Work,limits.Check);}
            transferred=true;return result;
        }
        finally
        {
            if(scalars is not null)System.Array.Clear(scalars);
            if(!transferred&&result is not null)System.Array.Clear(result);
            budget.ReleaseStorage(temporary);
        }
        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<Value?> Get(Dictionary dictionary,string key)
        {if(!TryGet(dictionary,key,out var value))return null;var actual=await Resolve(value).ConfigureAwait(false);return actual is Null?null:actual;}
    }
}
