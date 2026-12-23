namespace PdfLibrary;

public sealed partial class PdfDocument
{
    internal void SetFormImportLimits(FormResourceLimits limits) => budget.ImportFormLimits=limits;
    public PdfForm? GetForm(CancellationToken cancellationToken=default)
    {
        Enter();ValueTask<PdfForm?> pending;
        try{pending=ReadFormCore(false,cancellationToken);}catch{Exit();throw;}
        if(!pending.IsCompleted)throw new InvalidOperationException("Synchronous form reading suspended.");
        return pending.GetAwaiter().GetResult();
    }
    public Task<PdfForm?> GetFormAsync(CancellationToken cancellationToken=default)
    {
        Enter();ValueTask<PdfForm?> pending;
        try{pending=ReadFormCore(true,cancellationToken);}catch{Exit();throw;}
        return pending.AsTask();
    }
    private async ValueTask<PdfForm?> ReadFormCore(bool asynchronous,CancellationToken token)
    {
        var retained=budget.StorageCheckpoint;BlankPageParser? parser=null;Exception? primary=null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed,this);budget.Begin(token,asynchronous?"GetFormAsync":"GetForm");budget.Storage(18_432);
            parser=new BlankPageParser(budget,asynchronous,asynchronous?"GetFormAsync":"GetForm",fixedHeadersReserved:true)
                {Recovery=recovery is {Records.Length:>0}?recovery:null};
            parser.SelectFormInventory();
            if(asynchronous)await parser.ParseAsync().ConfigureAwait(false);else parser.Parse();
            var result=parser.DetachFormInventory();budget.Check();return result;
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            try
            {
                if(asynchronous&&parser is not null)
                {
                    try{await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false);}
                    catch(Exception) when(primary is not null){MarkCleanupFailed(primary);}
                }
            }
            finally{parser?.ClearOptionalContentInventory();parser=null;budget.RestoreStorage(retained);try{if(primary is null)budget.Check();}finally{Exit();}}
        }
    }
}
