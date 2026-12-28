using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private async Task<PdfSaveReport> SaveImagesAsync(Stream destination, long outputLimit,
        TimeSpan deadline, bool leaveOpen, PdfContentCompression compression, PdfContentCompression imageCompression,
        PdfCleartextOutputPolicy cleartextOutput, CancellationToken token,
        AsyncEncryptionOperation? encryptionOperation=null,EncryptionSettings? encryptionSettings=null,bool suppliedOwner=false)
    {
        long storage = 0;
        BlankAsyncWriter? writer = null;
        long[]? offsets = null, lengths = null, fontTotals = null, imageTotals = null;
        int[]? fontEpochs = null, imageEpochs = null;
        uint[]? trailers = null;
        SavedFont[]? fonts = null;
        SavedImage[]? images = null;
        byte[]? raw = null;
        CopiedEmitFrame[]? copiedFrames = null;
        PdfDocumentInfo? info = null;
        Exception? primary = null;
        PdfSaveReport? report = null;
        PdfOptimizationReport? optimizationReport=null;
        PdfLossyImageOptimizationReport? lossyReport=null;
        PdfCleartextSaveInfo? securityInfo=null;
        PdfEncryptedSaveInfo? encryptedInfo=null;
        PdfLinearizationReport? linearizationReport = null;
        PdfLinearizationBudget? linearizationBudget = null;
        PdfLinearizationSpool? linearizationSpool = null;
        LinearizationCapture? linearizationCapture = null;
        LinearizationLayout? linearizationLayout = null;
        long linearizationStorage = 0;
        Exception? linearizationCleanupError = null;
        long securityStorage=0;
        var finished = false;
        var savedPages = 0;
        try
        {
            var started = encryptionOperation?.Started??Stopwatch.GetTimestamp(); long work = encryptionOperation?.Work??0;
            if(encryptionOperation is not null)encryptionOperation.Charge=ScaleCharge;
            ThrowIfDisposed(); CheckBoundary(token, started, deadline, "SaveAsync"); ChargeWork(1, ref work, "SaveAsync");
            if(encryptionOperation is not null)
            {
                saveEncryption=encryptionOperation.Context!;saveEncryptionPlaintext=true;saveEncryptionCounting=false;
                saveEncryptionAuthorization=PrepareEncryptionAuthorization(encryptionSettings!.Value,suppliedOwner,saveEncryption,"SaveAsync");
                saveEncryption.GenerateDescriptor(saveEncryptionAuthorization.RawPermissions);
            }
            else securityInfo=CreatePdfCleartextSaveInfo(cleartextOutput,"SaveAsync",amount=>{
                RequireCapacity(options.MaxAccountedStorageBytes-liveStorage,amount,"MaxAccountedStorageBytes","SaveAsync");
                liveStorage+=amount;securityStorage+=amount;
            });
            if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
            if (destination.CanSeek && (destination.Position != 0 || destination.Length != 0))
                throw new ArgumentException("Destination must be empty at position zero.", nameof(destination));
            savedPages = pageCount; info = documentInfo;
            if (saveLinearization is { } linearization)
            {
                if (linearization.Storage < 512) throw Limit("MaxLinearizationAccountedStorageBytes", "SaveAsync");
                LinearReserve(512); linearizationStorage = 512;
                linearizationBudget = new(linearization, "SaveAsync", LinearCharge, LinearReserve, LinearRelease,
                    () => CheckBoundary(token, started, deadline, "SaveAsync"), token);
                RequireLinearizationProfile(linearizationBudget);
            }
            void LinearCharge(long amount) { if (writer is null) ScaleCharge(amount); else writer.ChargeGeometry(amount); }
            void LinearReserve(long amount)
            { RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", "SaveAsync"); liveStorage += amount; }
            void LinearRelease(long amount) { liveStorage -= amount; }
            PreparePatternSaveInventory(ScaleCharge, "SaveAsync");
            AuditRedactionSaveInventory();
            PrepareOptimizationBaseline(ScaleCharge,compression,imageCompression,outputLimit,token,started,deadline,ref work,"SaveAsync",linearizationBudget);
            PrepareOptimizationResourceUse(ScaleCharge,"SaveAsync",token,started,deadline);
            PrepareTransparencySave(checked((int)(3L + savedPages + (info is null ? 0 : 1) + savedOrdinaryContentPages + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects + ScaleObjectCount + PatternScopeObjectCount)), compression, outputLimit, token, started, deadline, ref work, "SaveAsync");
            var k = usedFontCount; var j = usedImageCount;
            if (savedPages < 1 || savedPages > Array.MaxLength || k < 0 || k > Array.MaxLength || j < 0 || j > Array.MaxLength)
                throw Unsupported("SaveAsync");
            RequireCapacity(options.MaxFonts, (long)k + copiedFontCount, "MaxFonts", "SaveAsync");
            RequireCapacity(options.MaxImages, (long)j + copiedImageCount, "MaxImages", "SaveAsync");
            if (compression == PdfContentCompression.Flate && savedOrdinaryContentPages > 0) CheckAsyncFlateHost(token, started, deadline);
            PrepareSubsets(token, started, deadline, ref work, "SaveAsync");
            void ScaleCharge(long amount) { CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(amount, ref work, "SaveAsync"); }
            PreparePageScaleSave(ScaleCharge, "SaveAsync");
            var c = 0;
            for (var page = 0; page < savedPages; page++)
            {
                CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(1, ref work, "SaveAsync");
                if (pages[page].Content is not { } content) continue;
                if (content.Count <= 0) throw Unsupported("SaveAsync");
                if (content.HasPath || content.Depth != 0)
                    throw new InvalidOperationException("Content must have terminated paths and balanced graphics state.");
                if (!UsePatternPageScope(pages[page])) c = checked(c + 1);
            }
            if (c != savedOrdinaryContentPages) throw new InvalidOperationException("Content page inventory mismatch.");
            var firstContent = checked(3L + savedPages + (info is null ? 0 : 1));
            var firstFont = checked(firstContent + c);
            var firstImage = checked(firstFont + usedFontObjectCount);
            var firstCopied = checked(firstImage + usedImageObjectCount);
            var x = checked(firstCopied + savedCopiedObjects + ScaleObjectCount + PatternScopeObjectCount + transparencyObjectCount);
            if(saveEncryption is not null){saveEncryptionObject=checked((int)x);x=checked(x+1);}
            RequireCapacity(options.MaxIndirectObjects, x - 1, "MaxIndirectObjects", "SaveAsync");
            if (x > Array.MaxLength) throw Unsupported("SaveAsync");
            // Copied dictionaries need room for the largest finite number even
            // when an empty/widgetless form has no page geometry or painted content.
            var formattingCapacity = copiedBatches is not null || PatternScopeObjectCount != 0
                ? Math.Max(FormattingCapacity, 384) : FormattingCapacity;
            var needed = checked(AsyncWriterStorage + ContentScratch + 8192 + 2048
                + 3L * (formattingCapacity - FormattingCapacity)
                + ArrayStorage(j, 48) + ArrayStorage(j, 4) + ArrayStorage(j, 8)
                + ArrayStorage(savedPages, 8) + 32 + 8 * x + ArrayStorage(1024));
            if (copiedBatches is not null || PatternScopeObjectCount != 0) needed = checked(needed + ImportArrayStorage(CopiedEmitFrameCapacity, 64));
            if (k > 0) needed = checked(needed + 8192 + ArrayStorage(k, 16) + ArrayStorage(k, 4) + ArrayStorage(k, 8));
            if (compression == PdfContentCompression.Flate) needed = checked(needed + ArrayStorage(savedPages, 4));
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, needed, "MaxAccountedStorageBytes", "SaveAsync");
            liveStorage += needed; storage = needed;
            writer = new BlankAsyncWriter(this, destination, outputLimit, started, deadline, token, work);
            if(encryptionOperation is not null)encryptionOperation.Charge=ImageCharge;
            // These three arrays are private producer staging, unlike the live
            // font/image/XMP payloads borrowed by individual serializers. Pay
            // their full retirement before any can receive plaintext.
            if(encryptionOperation is not null || redactionParent is not null)ImageCharge(checked(3L*formattingCapacity+1024));
            writer.Characters = new char[formattingCapacity]; writer.Bytes = new byte[formattingCapacity];
            writer.Check(); ChargeContentWork(checked(x + savedPages + 3L * j + 3L * k + 1025), ref writer.Work, "SaveAsync");
            offsets = new long[(int)x]; lengths = new long[savedPages]; raw = new byte[1024];
            images = new SavedImage[j]; imageEpochs = new int[j]; imageTotals = new long[j];
            if (copiedBatches is not null || PatternScopeObjectCount != 0)
            { ChargeContentWork(CopiedEmitFrameCapacity, ref writer.Work, "SaveAsync"); copiedFrames = new CopiedEmitFrame[CopiedEmitFrameCapacity]; }
            fonts = k == 0 ? [] : new SavedFont[k]; fontEpochs = k == 0 ? [] : new int[k]; fontTotals = k == 0 ? [] : new long[k];
            PopulateAsyncFontInventory(writer, fonts, (int)firstFont);
            PopulateAsyncImageInventory(writer, images, (int)firstImage);
            ValidateAsyncImageMembership(writer, fonts, fontEpochs, fontTotals, images, imageEpochs, imageTotals, savedPages);
            if (compression == PdfContentCompression.Flate)
            {
                writer.Check(); ChargeContentWork(savedPages + 1L, ref writer.Work, "SaveAsync");
                trailers = new uint[savedPages];
            }
            for (var page = 0; page < savedPages; page++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                if (UsePatternPageScope(pages[page]) || pages[page].Content is not { } content) continue;
                if (compression == PdfContentCompression.Flate)
                {
                    var counted = EncodeContent(content, null, outputLimit, ref writer.Work, token, started, deadline, "SaveAsync");
                    lengths[page] = counted.Bytes; trailers![page] = counted.Trailer;
                }
                else lengths[page] = CountAsyncImageContent(writer, content);
                if (lengths[page] <= 0) throw new InvalidOperationException("Content formatting length mismatch.");
            }
            for (var slot = 0; slot < j; slot++)
            {
                images[slot] = PrepareImage(images[slot], imageCompression, ImageCharge, "SaveAsync");
            }
            optimizationReport=StageOptimization(fonts,images,offsets.Length,ImageCharge,"SaveAsync",token,started,deadline,lengths);
            lossyReport=saveLossyReport;
            saveEncryptionPlaintext=false;saveEncryptionCounting=true;
            for (var slot = 0; slot < k; slot++) fontTotals[slot] = CountAsyncFontObjects(writer, fonts[slot]);
            for (var slot = 0; slot < j; slot++)
            {
                imageTotals[slot] = CountAsyncImageObject(writer, images[slot]);
            }
            void ImageCharge(long amount) { writer.Check(); ChargeContentWork(amount, ref writer.Work, "SaveAsync"); }
            PreflightTransparencyResources(fonts, images, (int)firstCopied, copiedFrames, compression, ImageCharge, "SaveAsync");
            PreflightCatalogOutputIntents(copiedFrames, ImageCharge);
            PreflightNavigationObjects(copiedFrames ?? [], ImageCharge, "SaveAsync");
            PreflightAttachmentObjects(ImageCharge, "SaveAsync");
            PreflightPortfolioObject(ImageCharge, "SaveAsync");
            PreflightOptionalContentObjects(ImageCharge, "SaveAsync");
            PreflightPatternPageScopeObjects(fonts, images, compression, copiedFrames!, ImageCharge, "SaveAsync");
            RequireCapacity(outputLimit,CountEncryptionDescriptor(ImageCharge),"MaxOutputBytes","SaveAsync");
            if(saveEncryption is { } protectedOutput&&info is not null)
            {
                MeasureInfo(info.Title);MeasureInfo(info.Author);MeasureInfo(info.Subject);
                MeasureInfo(info.Keywords);MeasureInfo(info.Creator);MeasureInfo(info.Producer);
                MeasureInfo(info.CreationDate, true); MeasureInfo(info.ModificationDate, true);
                void MeasureInfo(string? text, bool ascii = false){if(text is not null){protectedOutput.Work(8);protectedOutput.MeasureValue(ascii ? text.Length : checked(2L+2L*text.Length),false);}}
            }
            // Count actual page stream extents even when no optimization census
            // was requested. Counting never generates ciphertext or random IVs.
            foreach(long length in lengths){ImageCharge(1);if(length!=0)_=EncryptedStreamLength(length);}
            saveEncryptionCounting=false;
            if (linearizationBudget is not null)
            {
                RequireLinearizationProfile(linearizationBudget);
                linearizationSpool = await PdfLinearizationSpool.CreateAsync(linearizationBudget, destination).ConfigureAwait(false);
                linearizationBudget.Reserve(64);
                try { linearizationCapture = new(this, linearizationBudget, linearizationSpool, offsets.Length, savedPages); }
                finally { linearizationBudget.Release(64); }
                BindLinearizationProtection(linearizationCapture, counting: false);
                saveLinearizationCapture = linearizationCapture; writer.Destination = linearizationSpool;
            }
            await WriteAsyncImagesDocument(writer, offsets, lengths, trailers, savedPages, info, fonts, fontTotals,
                images, imageTotals, raw, copiedFrames, (int)firstCopied, compression).ConfigureAwait(false);
            if (linearizationCapture is not null)
            {
                DescribeLinearizationObjects(linearizationCapture);
                linearizationLayout = await PlanLinearizationLayout(linearizationCapture, asynchronous: true).ConfigureAwait(false);
                CompleteLinearizationCensus(linearizationLayout, ref optimizationReport, ref lossyReport);
                RequireCapacity(options.MaxIndirectObjects, linearizationLayout.Numbers.Length + 2L, "MaxIndirectObjects", "SaveAsync");
                RequireCapacity(outputLimit, linearizationLayout.FileLength, "MaxOutputBytes", "SaveAsync");
                await linearizationSpool!.FlushAsync(token).ConfigureAwait(false);
                await PreflightLinearizationScratchAsync(linearizationSpool, linearizationBudget!).ConfigureAwait(false);
                bool external = linearizationSpool.UsedExternalScratch;
                saveLinearizationCapture = null; writer.Destination = destination; writer.BytesWritten = 0;
                await WriteLinearizedDocumentAsync(linearizationLayout, writer, raw).ConfigureAwait(false);
                if (writer.BytesWritten != linearizationLayout.FileLength) throw new InvalidOperationException("Linearized output extent mismatch.");
                await linearizationSpool.CloseWithPrimaryAsync(null).ConfigureAwait(false); linearizationSpool = null;
                linearizationReport = LinearizationReport(linearizationLayout, external);
            }
            writer.Check(); await destination.FlushAsync(token).ConfigureAwait(false); writer.Check();
            encryptedInfo=CreateEncryptedSaveInfo();finished = true;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (linearizationSpool is not null) await linearizationSpool.CloseWithPrimaryAsync(primary).ConfigureAwait(false); }
            catch (Exception error) { linearizationCleanupError = error; }
            finally
            {
                linearizationLayout?.Dispose(); linearizationCapture?.Dispose(); liveStorage -= linearizationStorage;
                saveLinearization = null; saveLinearizationCapture = null; saveLinearizationDryRun = false; saveLinearizationBaseline = null;
            }
            var written = writer?.BytesWritten ?? 0; var cleanupFailed = false;
            try
            {
                if (!leaveOpen)
                {
                    try { await destination.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception) { cleanupFailed = true; if (primary is not null) MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                if(encryptionOperation is not null || redactionParent is not null)
                {
                    if(writer?.Bytes is { } stagedBytes)System.Security.Cryptography.CryptographicOperations.ZeroMemory(stagedBytes);
                    if(writer?.Characters is { } stagedCharacters)System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(stagedCharacters.AsSpan()));
                    if(raw is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(raw);
                }
                if (writer is not null) { writer.Destination = null; writer.Characters = null; writer.Bytes = null; }
                writer = null; destination = null!; offsets = null; lengths = null; raw = null; info = null;
                fonts = null; fontEpochs = null; fontTotals = null; images = null; imageEpochs = null; imageTotals = null; trailers = null;
                copiedFrames = null;
                liveStorage -= storage;
                liveStorage-=securityStorage;
                ReleaseOptionalInventoryAnchors(); ReleaseOptionalContentPlan(); ReleasePortfolioPlan(); ReleaseAttachmentPlan(); ReleaseNavigationObjectFacts(); ReleaseNavigationPlan(); ReleaseOutputIntentStreams(); ReleasePatternPageScopes(); ReleaseCopiedSaveInventory();
                ReleaseSubsets();
                try { if (finished) report = new PdfSaveReport(written, savedPages, cleanupFailed){Optimization=optimizationReport,LossyImages=lossyReport,Security=securityInfo,EncryptedSecurity=encryptedInfo,Linearization=linearizationReport}; }
                finally
                {
                    try{encryptionOperation?.Dispose();}
                    catch(Exception)when(primary is not null){MarkAsyncCleanupFailure(primary);}
                    finally{saveEncryption=null;saveEncryptionAuthorization=null;saveEncryptionObject=0;saveEncryptionPlaintext=true;saveEncryptionCounting=false;saveEncryptionStreamDepth=0;saveEncryptionCompressionContext=null;ReleaseOptimization();ExitOperation();}
                }
            }
        }
        if (linearizationCleanupError is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(linearizationCleanupError).Throw();
        return report!;
    }

    private long CountAsyncImageContent(BlankAsyncWriter writer, PageContent content)
    {
        long length = 0;
        for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
        for (var index = 0; index < chunk.Count; index++)
        {
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            var command = chunk.Commands[index];
            if (command.Operator is VectorOperator.Text or VectorOperator.Paragraph) EmitTextCommand(command, CountText, ref writer.Work, "SaveAsync");
            else if (command.Operator == VectorOperator.Image) EmitImageCommand(command, CountText, ref writer.Work, "SaveAsync");
            else
            {
                var expected = CommandLength(command, ref writer.Work, "SaveAsync");
                var count = FormatCommand(command, writer.Characters!);
                if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                CountText(writer.Characters.AsSpan(0, count));
            }
        }
        AdmitAsyncRawLifetime(length); return length;
        void CountText(ReadOnlySpan<char> fragment)
        {
            writer.Check(); ChargeContentWork(fragment.Length, ref writer.Work, "SaveAsync");
            if (fragment.Length > options.MaxContentBytesPerStream - length) throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
            length = checked(length + fragment.Length);
        }
    }

    private long CountAsyncImageObject(BlankAsyncWriter writer, SavedImage saved)
    {
        long total = 0;
        EmitImageObject(saved, null, () => total, Text, Raw, Charge, "SaveAsync");
        return total;
        void Charge(long amount) { writer.Check(); ChargeContentWork(amount, ref writer.Work, "SaveAsync"); }
        void Text(ReadOnlySpan<char> fragment) { Charge(fragment.Length); total = checked(total + fragment.Length); }
        void Raw(ReadOnlySpan<byte> fragment) { Charge(fragment.Length); if (!saved.Compressed) AdmitAsyncRawLifetime(fragment.Length); total = checked(total + fragment.Length); }
    }
}
