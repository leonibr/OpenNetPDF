namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    internal async ValueTask ExecuteRendering(int pageIndex,IPdfPageExecutionSink sink,IPdfRenderBudget renderer,
        PdfRenderFontProgramBinding[] bindings,TimeSpan deadline,bool asynchronous,CancellationToken token,
        string? operationOverride=null,Action? validated=null,Func<ValueTask>? completed=null,
        Func<Exception?,ValueTask>? cleanup=null,PdfOptionalContentState? optionalState=null,
        bool includeAppearances=true,Action<PdfRenderSource>? appearanceExcluded=null,int additionalRotation=0)
    {
        Enter();long checkpoint=budget.StorageCheckpoint,initialStorage=0;bool attached=false,initialReserved=false;
        BlankPageParser? parser=null;Exception? primary=null;
        string operation=operationOverride??(asynchronous?"RenderAsync":"Render");
        try
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            if((uint)pageIndex>=(uint)(lazyIndex?.LazyPageCount ?? pages.Length))throw new ArgumentOutOfRangeException(nameof(pageIndex));
            budget.Begin(token,operation,deadline);
            if(optionalState is not null&&(!ReferenceEquals(optionalContentIdentity,optionalState.IdentityToken)||optionalState.Event!=PdfOptionalContentEvent.View))
                throw new ArgumentException("A rendering layer state must belong to this document and use View.","options");
            if(optionalContentIdentity is null)
            {
                budget.Storage(24);budget.Work(1);var identity=new object();
                optionalContentIdentity=identity;budget.KeepOptionalContentIdentity();
            }
            validated?.Invoke();
            if(recovery is { Records.Length:>0 })throw RecoveryInterpretation.Failure(budget,PdfRecoveryFailureReason.UnsupportedSourceVariant);
            for(int i=0;i<bindings.Length;i++){renderer.Work(1);var binding=bindings[i];var asset=binding.SourceFont;
                if(asset.Kind!=PdfAssetKind.Font||!ReferenceEquals(asset.Binding.Owner,this))throw new ArgumentException("A font binding must reference a live font asset from this document.","options");
                if(asset.Font?.IsEmbedded==true)throw new ArgumentException("An embedded font cannot be replaced by a render binding.","options");
                if(asset.SourceObjectNumber is null||asset.SourceGeneration is null)throw renderer.Unsupported("I47-direct-font-binding");
                for(int j=0;j<i;j++){renderer.Work(1);if(asset.SourceObjectNumber==bindings[j].SourceFont.SourceObjectNumber&&asset.SourceGeneration==bindings[j].SourceFont.SourceGeneration)throw new ArgumentException("Duplicate source font binding.","options");}}
            initialStorage=budget.TotalStorage;renderer.Reserve(initialStorage);initialReserved=true;
            budget.AttachOwnedBudget(renderer.Work,Storage,renderer.Decoded);attached=true;
            budget.Storage(20480);parser=new BlankPageParser(budget,asynchronous,operation,fixedHeadersReserved:true,structuralSourceAdmission:true) { ReuseUnicodeFontMetadata = true };
            parser.LazySource = lazyIndex;
            parser.SelectRenderingPage(pageIndex,sink,renderer,bindings);
            parser.SelectRenderingOptionalContent(optionalContentIdentity!,optionalState);
            parser.SelectRenderingAppearances(includeAppearances,appearanceExcluded,additionalRotation);
            var parsed=asynchronous?await parser.ParseAsync().ConfigureAwait(false):parser.Parse();
            CheckExecutedPage(parsed.Pages, pageIndex);
            parsed=default;parser.FinishRenderingExecution();
            if(asynchronous)await parser.ClearAsyncParsingAsync(null).ConfigureAwait(false);else parser.ClearAsyncParsing();
            parser.ClearRendering();parser=null;budget.Check();renderer.Check();sink.CompletePage();
            if(completed is not null)await completed().ConfigureAwait(false);
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            try
            {
                if(parser is not null)
                {
                    try{if(asynchronous)await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false);else parser.ClearAsyncParsing();}
                    catch when(primary is not null){MarkCleanupFailed(primary);}
                    finally{parser.ClearRendering();parser=null;}
                }
            }
            finally
            {
                try{if(attached)budget.RestoreStorage(checkpoint);}
                catch when(primary is not null){MarkCleanupFailed(primary);}
                finally
                {
                    try
                    {
                        if(attached)budget.DetachOwnedBudget();if(initialReserved)renderer.Release(initialStorage);
                        if(cleanup is not null)await cleanup(primary).ConfigureAwait(false);
                    }
                    catch when(primary is not null){MarkCleanupFailed(primary);}
                    finally{Exit();}
                }
            }
        }
        void Storage(long delta){if(delta>=0)renderer.Reserve(delta);else renderer.Release(-delta);}
    }
}
