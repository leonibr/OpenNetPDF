namespace PdfLibrary;

public sealed partial class PdfDocument
{
    internal async ValueTask ExecuteRedaction(IPdfRedactionOperation operation, int[] requestedPages,
        Stream destination, Action<PdfRedactionOperator> observe,
        Func<PdfRedactionCandidate, ValueTask> consume, bool asynchronous, Action validated,
        Func<Exception?,ValueTask> cleanup,
        Action<PdfSanitizationSourceSnapshot>? observeSanitization = null,
        int? maximumMetadataReferences = null, long? maximumMetadataBytes = null)
    {
        Enter(); BlankPageParser? parser = null; PdfRedactionCandidate? candidate = null;
        Exception? primary = null; long checkpoint = budget.StorageCheckpoint; bool attached = false;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (ReferenceEquals(destination, source) || ReferenceEquals(destination, budget.Source))
                throw new ArgumentException("Source and destination must be distinct.", nameof(destination));
            if (!destination.CanWrite || destination.CanSeek && (destination.Position != 0 || destination.Length != 0))
                throw new ArgumentException("Destination must be writable and empty.", nameof(destination));
            foreach (int page in requestedPages)
            { operation.Work(1); if ((uint)page >= (uint)pages.Length) throw new ArgumentException("Invalid region page.", "options"); }
            validated();
            if (budget.Security is not null) throw operation.Unsupported("I63-security-profile");
            if (recovery is { Records.Length: > 0 }) throw operation.Unsupported("I63-content-profile");
            if (pages.Length > operation.MaximumPages) throw operation.Limit("MaxPages");
            operation.Check(); budget.Begin(operation.Token, operation.Operation, operation.Deadline);
            operation.ConstrainStorage(budget.Limits.MaxAccountedStorageBytes);
            operation.Reserve(budget.TotalStorage);
            budget.AttachOwnedBudget(operation.Work, Storage, operation.Decoded); attached = true;
            var importBudget = new ImportOperationBudget(operation.Operation, operation.Token,
                System.Diagnostics.Stopwatch.GetTimestamp(), operation.Deadline,
                amount => { operation.Check(); if (amount > operation.StorageAvailable) throw operation.Limit("MaxAccountedStorageBytes"); });
            importBudget.AdmitEntry(budget.TotalStorage, 0, scratchOwnership?.MaximumBytes ?? 0);
            budget.AttachImport(importBudget, static (_, _) => { });
            operation.Reserve(checked(512L + 4L * pages.Length)); operation.Work(pages.Length);
            var selection = new int[pages.Length]; for (int i = 0; i < selection.Length; i++) selection[i] = i;
            candidate = new PdfRedactionCandidate(operation, pages.Length, documentInfo, source, budget.Source, destination);
            var limits = new PdfImportOptions { MaxPagesPerImport = operation.MaximumPages,
                MaxClosureObjects = operation.MaximumObjects, MaxReferenceDepth = operation.MaximumDepth,
                MaxCopiedBytes = operation.MaximumDecodedBytes, Deadline = operation.Deadline };
            budget.Storage(20480);
            parser = new BlankPageParser(budget, asynchronous, operation.Operation, fixedHeadersReserved: true);
            if (observeSanitization is not null)
            {
                if (operation is IPdfSanitizationOperation sanitization)
                    parser.ConfigureSanitization(sanitization.RemoveDocumentMetadata,
                        sanitization.RemoveAttachmentsAndPortfolio,
                        sanitization.RemoveActionsAndScripts,
                        sanitization.RemoveHiddenContent);
                else parser.ConfigureSanitization(removeDocumentMetadata: true, removeAttachmentsAndPortfolio: false);
            }
            parser.SelectRedaction(operation, observe);
            parser.SelectBlankImport(selection, limits,
                (page, geometry, resources, contents) => { parser.RedactionPage(page); candidate.StagePage(page, geometry, resources, contents); },
                (_, _, depth) => { operation.Work(1); if (depth > operation.MaximumDepth) throw operation.Limit("MaxDepth"); }, operation.Check,
                candidate.PageDepth, (_, _) => operation.Work(1));
            parser.StartImportCopy(limits, Retain, operation.Release, operation.Reserve, operation.Release,
                operation.Work, operation.Work, (_, _, _) => operation.Work(1), operation.Decoded,
                () => operation.Work(1), retainStampAnnotations: operation is IPdfImageRedactionOperation
                    { ImageRemovalRequestCount: > 0 });
            (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed;
            try { parsed = asynchronous ? await parser.ParseAsync().ConfigureAwait(false) : parser.Parse(); }
            catch (PdfException error) when (operation is IPdfSanitizationOperation sanitization
                && error.Code == "UnsupportedFeature" && error.FeatureId is "PDF-023" or "PDF-041")
            { throw sanitization.UnsupportedSanitization(sanitization.RemoveAttachmentsAndPortfolio
                || sanitization.RemoveDocumentMetadata && !sanitization.RemoveActionsAndScripts
                ? "I65-attachments-unsupported" : "I65-actions-unsupported"); }
            if (observeSanitization is not null)
            {
                var metadata = await parser.InspectSanitizationMetadata(asynchronous,
                    maximumMetadataReferences ?? operation.MaximumObjects, operation.MaximumDepth,
                    maximumMetadataBytes ?? operation.MaximumDecodedBytes).ConfigureAwait(false);
                observeSanitization(metadata);
            }
            if (parsed.Pages.Length != pages.Length) throw budget.Malformed();
            for (int i = 0; i < pages.Length; i++)
            { operation.Work(1); if (!SamePageGeometry(parsed.Pages[i], pages[i])) throw budget.Malformed(); }
            var batch = asynchronous ? await parser.FinishImportCopyAsync().ConfigureAwait(false) : parser.FinishImportCopy();
            candidate.Attach(batch, limits);
            parser.ReleaseRedactionObservation();
            if (asynchronous) await parser.ClearAsyncParsingAsync(null).ConfigureAwait(false); else parser.ClearAsyncParsing();
            parser.ClearImportCopy(); parser = null; operation.Check();
            budget.RestoreStorage(checkpoint); budget.DetachImport(); budget.DetachOwnedBudget(); attached=false;
            // Subsequent canonical planning, Save, audit, staging and copying
            // debit this same reader operation/lifetime, without callback recursion.
            operation.SetSourceWork(amount=>budget.Work(amount));
            await consume(candidate).ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? finalFailure=primary;
            try
            {
              try
              {
                if (parser is not null)
                {
                    parser.ClearSanitizationState();
                    parser.ReleaseRedactionObservation();
                    try { if (asynchronous) await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); else parser.ClearAsyncParsing(); }
                    catch when (primary is not null) { MarkCleanupFailed(primary); }
                    finally { parser.ClearImportCopy(); }
                }
              }
              finally
              {
                try { candidate?.Dispose(); }
                catch when (primary is not null) { MarkCleanupFailed(primary); }
                finally
                {
                    if (attached)
                    {
                        try{budget.RestoreStorage(checkpoint);}
                        finally{budget.DetachImport();budget.DetachOwnedBudget();}
                    }
                }
              }
            }
            catch(Exception error){finalFailure=primary??error;throw;}
            finally
            {
                operation.SetSourceWork(null);
                try{await cleanup(finalFailure).ConfigureAwait(false);}
                catch when(finalFailure is not null){MarkCleanupFailed(finalFailure);}
                finally{Exit();}
            }
        }
        void Storage(long delta) { if (delta >= 0) operation.Reserve(delta); else operation.Release(-delta); }
        void Retain(long amount) { operation.Work(amount); operation.Reserve(amount); }
    }
}
