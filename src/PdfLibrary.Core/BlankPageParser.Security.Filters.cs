namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record SecurityStreamHeader(Dictionary Source,Dictionary Codec,bool Decrypt,bool Embedded,SecurityStreamHeader? Next);
    private SecurityStreamHeader? securityStreamHeaders;
    private sealed record SecurityEmbeddedFile(Reference Reference,SecurityEmbeddedFile? Next);
    private SecurityEmbeddedFile? securityEmbeddedFiles;
    private bool IsSecurityEmbeddedFile(Reference reference)
    {
        for(var item=securityEmbeddedFiles;item is not null;item=item.Next)
        {budget.Work(1);if(item.Reference==reference)return true;}
        return false;
    }
    private void MarkSecurityEmbeddedFile(Reference reference)
    {
        if(budget.Security is null||IsSecurityEmbeddedFile(reference))return;
        budget.Storage(96);securityEmbeddedFiles=new(reference,securityEmbeddedFiles);
    }

    private bool SecurityStreamDecrypts(Dictionary dictionary)
    {
        for(var item=securityStreamHeaders;item is not null;item=item.Next)
        {budget.Work(1);if(ReferenceEquals(dictionary,item.Source)||ReferenceEquals(dictionary,item.Codec))return item.Decrypt;}
        return budget.Security?.DefaultStreamDecrypts??false;
    }

    // Crypt is a byte-security stage, not a compression codec. Retain the source
    // header and create a separate, aligned codec snapshot after selecting it.
    private async ValueTask<Dictionary> PrepareSecurityStreamHeader(Dictionary dictionary,bool asynchronous,bool embeddedFile=false)
    {
        if(securitySyntaxOnly||securityBootstrap||budget.Security is not { } context)return dictionary;
        budget.Storage(768);
        try
        {
            bool embedded=embeddedFile,metadata=false,xref=false;
            if(TryGet(dictionary,"Type",out var rawType)&&await Resolve(rawType).ConfigureAwait(false) is Name type)
            {embedded|=Matches(type.Bytes,"EmbeddedFile");metadata=Matches(type.Bytes,"Metadata");xref=Matches(type.Bytes,"XRef");}
            for(var item=securityStreamHeaders;item is not null;item=item.Next)
            {
                budget.Work(1);
                if(!ReferenceEquals(dictionary,item.Source)&&!ReferenceEquals(dictionary,item.Codec))continue;
                if(item.Embedded==embedded)return item.Codec;
                dictionary=item.Source;break;
            }
            bool decrypt=xref?false:metadata&&context.Info.EncryptMetadata==false?false
                :embedded?context.Info.EmbeddedFileFilter!="Identity":context.DefaultStreamDecrypts;
            Dictionary codec=dictionary;
            if(TryGet(dictionary,"Filter",out var rawFilter)&&rawFilter is not Null)
            {
                var filter=await Resolve(rawFilter).ConfigureAwait(false);
                int count=filter is Array array?array.Items.Count:1;
                if(count>budget.Limits.MaxFilterChainLength)throw budget.Limit("MaxFilterChainLength");
                Value? parameters=null;
                if(TryGet(dictionary,"DecodeParms",out var rawParameters)&&rawParameters is not Null)
                    parameters=await Resolve(rawParameters).ConfigureAwait(false);
                if(filter is Array&&parameters is not(null or Null)
                    &&(parameters is not Array slots||slots.Items.Count!=count))throw PdfSecurityCrypto.Malformed(budget);
                if(filter is not Array&&parameters is Array)throw PdfSecurityCrypto.Malformed(budget);
                int crypt=-1;
                for(int i=0;i<count;i++)
                {
                    budget.Work(1);
                    var stage=await Resolve(filter is Array sequence?sequence.Items[i]:filter).ConfigureAwait(false);
                    if(stage is not Name name)throw PdfSecurityCrypto.Malformed(budget);
                    if(!Matches(name.Bytes,"Crypt"))continue;
                    if(i!=0||crypt>=0||xref)throw PdfSecurityCrypto.Malformed(budget);
                    crypt=i;
                }
                if(crypt==0)
                {
                    budget.Storage(96);var selected="Identity"u8.ToArray();
                    Value? cryptParameters=parameters is Array aligned?aligned.Items[0]:parameters;
                    if(cryptParameters is not null)cryptParameters=await Resolve(cryptParameters).ConfigureAwait(false);
                    if(cryptParameters is not(null or Null))
                    {
                        if(cryptParameters is not Dictionary settings)throw PdfSecurityCrypto.Malformed(budget);
                        foreach(var pair in settings.Items)
                        {
                            budget.Work(1);if(pair.Value is Null)continue;
                            var value=await Resolve(pair.Value).ConfigureAwait(false);
                            if(value is Null)continue;
                            if(Matches(pair.Key,"Type"))
                            {if(value is not Name kind||!Matches(kind.Bytes,"CryptFilterDecodeParms"))throw PdfSecurityCrypto.Malformed(budget);}
                            else if(Matches(pair.Key,"Name"))
                            {if(value is not Name chosen)throw PdfSecurityCrypto.Malformed(budget);selected=chosen.Bytes;}
                            else throw SecurityUnsupported("SecurityCryptDecodeParametersProfile");
                        }
                    }
                    decrypt=context.FilterDecrypts(selected,embedded);
                    // EncryptMetadata=false exempts the actual metadata stream,
                    // including an explicitly named AESV3 stage.
                    if(metadata&&context.Info.EncryptMetadata==false)decrypt=false;
                    budget.Storage(128L+96L*dictionary.Items.Count+256L+64L*count);
                    var values=new SortedDictionary<byte[],Value>(dictionary.Items.Comparer);
                    foreach(var pair in dictionary.Items)
                    {budget.Work(1);if(!Matches(pair.Key,"Filter")&&!Matches(pair.Key,"DecodeParms"))values.Add(pair.Key,pair.Value);}
                    if(count>1)
                    {
                        var filters=new List<Value>(count-1);var arguments=new List<Value>(count-1);
                        for(int i=1;i<count;i++)
                        {
                            budget.Work(1);filters.Add(await Resolve(((Array)filter).Items[i]).ConfigureAwait(false));
                            if(parameters is Array remaining)arguments.Add(await Resolve(remaining.Items[i]).ConfigureAwait(false));
                        }
                        values.Add("Filter"u8.ToArray(),new Array(filters));
                        if(parameters is Array)values.Add("DecodeParms"u8.ToArray(),new Array(arguments));
                    }
                    codec=new Dictionary(values);
                }
            }
            budget.Storage(128);securityStreamHeaders=new(dictionary,codec,decrypt,embedded,securityStreamHeaders);
            return codec;
        }
        finally{budget.ReleaseStorage(768);}

        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):new ValueTask<Value>(ResolveTextValue(value));
    }
}
