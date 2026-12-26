namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed record SecurityDescriptorObject(Value Value,SecurityDescriptorObject? Next);
    private SecurityDescriptorObject? securityDescriptorObjects;
    private long securityDictionaryGraphBytes;
    private Func<Reference,(Entry Entry,long Bound)?>? securityDescriptorLookup;

    private void ClearSecurityDescriptorObjects()
    {
        while(securityDescriptorObjects is { } current)
        {securityDescriptorObjects=current.Next;ClearRawSecurityDictionary(current.Value);}
    }

    // Encryption strings must be direct. Other clear descriptor values may be
    // ordinary indirect objects; never route them through protected COS caches,
    // encrypted streams or compressed-object decoding before authentication.
    private async ValueTask<Dictionary> NormalizeSecurityDescriptor(Dictionary source,bool asynchronous,long origin)
    {
        budget.Storage(1024,origin);
        try
        {
            var result=Copy(source);
            foreach(var pair in source.Items)
            {
                budget.Work(1,origin);
                if(pair.Value is Null)continue;
                if(Matches(pair.Key,"O")||Matches(pair.Key,"U")||Matches(pair.Key,"OE")||Matches(pair.Key,"UE")||Matches(pair.Key,"Perms"))
                {
                    if(pair.Value is Reference)throw PdfSecurityCrypto.Malformed(budget,origin);
                    if(pair.Value is Text credential)
                    {
                        budget.Storage(192L+credential.RawBytes.Length,origin);
                        PdfSecurityCrypto.Charge(budget,2L*credential.RawBytes.Length,origin);
                        var bytes=new byte[credential.RawBytes.Length];
                        try
                        {
                            for(int at=0;at<bytes.Length;at+=1024)
                            {int count=Math.Min(1024,bytes.Length-at);budget.Work(count,origin);credential.RawBytes.AsSpan(at,count).CopyTo(bytes.AsSpan(at,count));}
                            var owned=new Text(bytes);securityDescriptorObjects=new(owned,securityDescriptorObjects);result.MutableItems[pair.Key]=owned;
                        }
                        catch{System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);throw;}
                    }
                    continue;
                }
                if(Matches(pair.Key,"CF"))
                {
                    var raw=await Resolve(pair.Value).ConfigureAwait(false);
                    if(raw is Null){result.MutableItems[pair.Key]=raw;continue;}
                    if(raw is not Dictionary filters)throw PdfSecurityCrypto.Malformed(budget,origin);
                    if(filters.Items.Count>budget.Limits.MaxCryptFilters)throw budget.Limit("MaxCryptFilters",origin);
                    var owned=Copy(filters);result.MutableItems[pair.Key]=owned;
                    foreach(var filter in filters.Items)
                    {
                        budget.Work(1,origin);
                        if(Matches(filter.Key,"Identity"))continue;
                        if(filter.Value is Null)continue;
                        var value=await Resolve(filter.Value).ConfigureAwait(false);
                        if(value is not Dictionary dictionary)throw PdfSecurityCrypto.Malformed(budget,origin);
                        var entry=Copy(dictionary);owned.MutableItems[filter.Key]=entry;
                        foreach(var item in dictionary.Items)
                        {
                            budget.Work(1,origin);
                            if(item.Value is Null)continue;
                            if(Matches(item.Key,"Type")||Matches(item.Key,"CFM")||Matches(item.Key,"Length")||Matches(item.Key,"AuthEvent"))
                                entry.MutableItems[item.Key]=await Resolve(item.Value).ConfigureAwait(false);
                        }
                    }
                }
                else if(Matches(pair.Key,"Filter")||Matches(pair.Key,"V")||Matches(pair.Key,"R")||Matches(pair.Key,"Length")
                    ||Matches(pair.Key,"P")||Matches(pair.Key,"EncryptMetadata")||Matches(pair.Key,"StmF")||Matches(pair.Key,"StrF")||Matches(pair.Key,"EFF"))
                    result.MutableItems[pair.Key]=await Resolve(pair.Value).ConfigureAwait(false);
            }
            return result;
        }
        finally{budget.ReleaseStorage(1024);}

        Dictionary Copy(Dictionary dictionary)
        {
            budget.Storage(128L+96L*dictionary.Items.Count,origin);
            var items=new SortedDictionary<byte[],Value>(dictionary.Comparer);
            foreach(var pair in dictionary.Items){budget.Work(1,origin);items.Add(pair.Key,pair.Value);}
            return new(items);
        }
        async ValueTask<Value> Resolve(Value raw)
        {
            long held=0;
            budget.Storage(128,origin);held=128;var chain=new List<Reference>();
            try
            {
                while(raw is Reference reference)
                {
                    budget.Work(1,origin);
                    if(chain.Count>=budget.Limits.MaxReferenceTraversalDepth)throw budget.Limit("MaxReferenceTraversalDepth",origin);
                    foreach(var prior in chain){budget.Work(1,origin);if(prior==reference)throw PdfSecurityCrypto.Malformed(budget,origin);}
                    if(chain.Count==chain.Capacity)
                    {int capacity=(int)Math.Min(budget.Limits.MaxReferenceTraversalDepth,Math.Max(4L,2L*chain.Capacity));budget.Storage(64L+8L*capacity,origin);held+=64L+8L*capacity;chain.Capacity=capacity;}
                    chain.Add(reference);
                    Entry entry;long bound;
                    if(securityDescriptorLookup is { } lookup)
                    {var found=lookup(reference)??throw PdfSecurityCrypto.Malformed(budget,origin);entry=found.Entry;bound=found.Bound;}
                    else
                    {if(!RevisionEntry(reference.Object,asynchronous,out entry))throw PdfSecurityCrypto.Malformed(budget,origin);bound=budget.Length;}
                    if(!entry.InUse||entry.Generation!=reference.Generation)throw PdfSecurityCrypto.Malformed(budget,origin);
                    raw=await ReadRawSecurityObject(reference,entry,bound,asynchronous).ConfigureAwait(false);
                    if(raw is Text)throw PdfSecurityCrypto.Malformed(budget,origin);
                }
                return raw;
            }
            finally{budget.ReleaseStorage(held);}
        }
    }
}
