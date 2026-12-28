namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed record DirectSecurityDescriptor(Dictionary Value,long Bytes,DirectSecurityDescriptor? Next);
    private DirectSecurityDescriptor? directSecurityDescriptors;
    private long DirectSecuritySize(Dictionary value)
    {
        for(var item=directSecurityDescriptors;item is not null;item=item.Next)
        {budget.Work(1);if(ReferenceEquals(value,item.Value))return item.Bytes;}
        throw PdfSecurityCrypto.Malformed(budget);
    }
    private Value ReadDirectSecurityValue(int depth)
    {
        var pending=ReadDirectSecurityValueCore(depth,false);
        if(!pending.IsCompleted)throw new InvalidOperationException("Synchronous encryption descriptor read suspended.");
        return pending.GetAwaiter().GetResult();
    }
    private ValueTask<Value> ReadDirectSecurityValueAsync(int depth)=>ReadDirectSecurityValueCore(depth,true);
    private async ValueTask<Value> ReadDirectSecurityValueCore(int depth,bool asynchronous)
    {
        budget.Storage(512);
        long start=asynchronous?asyncLexer!.Position:lexer.Position;
        var previousStart=budget.SecurityDictionaryStart;var previousEnd=budget.SecurityDictionaryEnd;
        var previousText=rawSecurityText;rawSecurityText=null;
        bool complete=false;
        budget.SecurityDictionaryStart=start;
        budget.SecurityDictionaryEnd=checked(start+Math.Min(budget.Limits.MaxEncryptionDictionaryBytes,budget.Length-start));
        try
        {
            var value=asynchronous?await ReadValueAsync(depth).ConfigureAwait(false):ReadValue(depth);
            long end=asynchronous?asyncLexer!.Position:lexer.Position;
            if(value is Dictionary dictionary)
            {
                budget.Storage(64,start);directSecurityDescriptors=new(dictionary,end-start,directSecurityDescriptors);
                // These trailer-owned raw strings survive revision comparison
                // until bootstrap. The operation owner clears them on every exit,
                // including failures before authentication is reached.
            }
            for(var text=rawSecurityText;text is not null;text=text.Next)
            {budget.Storage(64,start);budget.OwnSecurityPlaintext(text.Bytes);}
            complete=true;return value;
        }
        finally
        {
            if(!complete)for(var text=rawSecurityText;text is not null;text=text.Next)
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(text.Bytes);
            rawSecurityText=previousText;
            budget.SecurityDictionaryStart=previousStart;budget.SecurityDictionaryEnd=previousEnd;
            budget.ReleaseStorage(512);
        }
    }
}
