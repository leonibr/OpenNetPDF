using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder : IAsyncDisposable
{
    // Source-only selected blank/vector variants: None, optional Info, no used resources.
    // The fixed allowance includes bounded async state/context; it is not a CLR-size claim.
    private long AsyncWriterStorage => WriterStorage + 2048 + 576 + 320 + (HasTransparency ? 4096 : 0);

    public Task<PdfSaveReport> SaveAsync(Stream destination, PdfSaveOptions? options = null,
        CancellationToken cancellationToken = default)
        => SaveCoreAsync(destination, options, cancellationToken);

    private Task<PdfSaveReport> SaveCoreAsync(Stream destination, PdfSaveOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        options ??= new PdfSaveOptions();
        if (options.ContentCompression is not PdfContentCompression.None and not PdfContentCompression.Flate)
            throw new ArgumentOutOfRangeException(nameof(options.ContentCompression));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOutputBytes);
        if (options.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options.Deadline));
        var outputLimit = options.MaxOutputBytes;
        var deadline = options.Deadline;
        var leaveOpen = options.LeaveOpen;
        var compression = options.ContentCompression;
        var imageCompression = options.ImageCompression;
        var cleartextOutput = options.CleartextOutput;
        ValidateCleartextOutputPolicy(cleartextOutput);
        var encryptionOptions=options.Encryption;
        var encryptionSettings=EncryptionSettings.Snapshot(encryptionOptions,cleartextOutput);
        var optimization=OptimizationSettings.Snapshot(options.Optimization,"SaveAsync");
        var lossy=LossyImageSettings.Snapshot(options.LossyImages);
        var combinedOptimization=OptimizationSettings.Combine(optimization,lossy);
        var linearization = PdfLinearizationSettings.Snapshot(options.Linearization, asynchronous: true);
        if (imageCompression is not PdfContentCompression.None and not PdfContentCompression.Flate) throw new ArgumentOutOfRangeException(nameof(options.ImageCompression));
        EnterOperation(access: AuthorizationAccess.Facts);
        saveOptimization=combinedOptimization;saveLosslessRequested=optimization is not null;saveLossyImages=lossy;
        saveLinearization = linearization;
        AsyncEncryptionOperation? encryptionOperation=null;
        bool credentialsPrepared=false;
        try {
            if(encryptionSettings is { } selected)
            {
                encryptionOperation=AsyncEncryptionOperation.Create(this,cancellationToken,deadline);
                encryptionOperation.Context=PdfEncryptionContext.Prepare(encryptionOptions!,selected,encryptionOperation.Accounting,"SaveAsync");
            }
            credentialsPrepared=true;
            return linearization is not null || encryptionOperation is not null || combinedOptimization is not null || paragraphCommandCount != 0 || HasTransparency || usedFontObjectCount != 6L * usedFontCount || usedImageCount > 0 || copiedBatches is not null || scaledPageCount > 0 || stampedPageCount > 0
            ? SaveImagesAsync(destination, outputLimit, deadline, leaveOpen, compression, imageCompression, cleartextOutput, cancellationToken,
                encryptionOperation,encryptionSettings,encryptionOptions?.OwnerPassword is not null)
            : SaveBlankAsync(destination, outputLimit, deadline, leaveOpen, compression, cleartextOutput, cancellationToken); }
        catch (Exception primary)
        {
            try{encryptionOperation?.Dispose();}
            catch(Exception){MarkAsyncCleanupFailure(primary);}
            ReleaseOptimization();
            saveLinearization = null; saveLinearizationCapture = null; saveLinearizationDryRun = false;
            if(!credentialsPrepared){ExitOperation();throw;}
            // Includes a failure constructing/starting the private async operation.
            return CompleteAsyncStartFailure(destination, leaveOpen, primary);
        }
    }

    // One funded parent adapter follows the operation from credential snapshot
    // through preparation into writer.Work; neither work nor deadline restarts.
    private sealed class AsyncEncryptionOperation:IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        private readonly CancellationToken token;
        private readonly TimeSpan deadline;
        internal readonly long Started;
        internal readonly PdfSecurityWork Accounting;
        internal long Work;
        private long storage=512;
        internal Action<long>? Charge;
        internal PdfEncryptionContext? Context;
        private AsyncEncryptionOperation(PdfDocumentBuilder owner,CancellationToken token,TimeSpan deadline,long started,long work)
        {this.owner=owner;this.token=token;this.deadline=deadline;Started=started;Work=work;Accounting=new(Consume,Reserve,Release,Check,Limit);}
        internal static AsyncEncryptionOperation Create(PdfDocumentBuilder owner,CancellationToken token,TimeSpan deadline)
        {
            long started=Stopwatch.GetTimestamp(),work=0;owner.ThrowIfDisposed();CheckBoundary(token,started,deadline,"SaveAsync");
            owner.ChargeWork(128,ref work,"SaveAsync");RequireCapacity(owner.options.MaxAccountedStorageBytes-owner.liveStorage,512,"MaxAccountedStorageBytes","SaveAsync");
            owner.liveStorage+=512;
            try{return new(owner,token,deadline,started,work);}catch{owner.liveStorage-=512;throw;}
        }
        private void Check()=>CheckBoundary(token,Started,deadline,"SaveAsync");
        private PdfException Limit(string name)=>new("ResourceLimitExceeded","SaveAsync",name,"PDF-080");
        private void Consume(long amount){Check();if(Charge is { } callback)callback(amount);else owner.ChargeContentWork(amount,ref Work,"SaveAsync");}
        private void Reserve(long amount){RequireCapacity(owner.options.MaxAccountedStorageBytes-owner.liveStorage,amount,"MaxAccountedStorageBytes","SaveAsync");owner.liveStorage+=amount;storage=checked(storage+amount);}
        private void Release(long amount){if(amount<0||amount>storage)throw new InvalidOperationException("Invalid async encryption storage release.");owner.liveStorage-=amount;storage-=amount;}
        public void Dispose(){try{Context?.Dispose();}finally{Context=null;Charge=null;owner.liveStorage-=storage;storage=0;}}
    }

    private sealed class BlankAsyncWriter(PdfDocumentBuilder owner, Stream destination,
        long outputLimit, long started, TimeSpan deadline, CancellationToken token, long work)
    {
        internal readonly PdfDocumentBuilder Owner = owner;
        internal Stream? Destination = destination;
        internal long OutputLimit => Destination is PdfLinearizationSpool ? uint.MaxValue : outputLimit;
        internal readonly long Started = started;
        internal readonly TimeSpan Deadline = deadline;
        internal readonly CancellationToken Token = token;
        internal long Work = work, BytesWritten;
        internal char[]? Characters;
        internal byte[]? Bytes;
        internal void Check() => CheckBoundary(Token, Started, Deadline, "SaveAsync");
        internal void ChargeGeometry(long amount)
        { Check(); Owner.ChargeWork(amount, ref Work, "SaveAsync"); }
    }

    private async Task<PdfSaveReport> SaveBlankAsync(Stream destination, long outputLimit,
        TimeSpan deadline, bool leaveOpen, PdfContentCompression compression, PdfCleartextOutputPolicy cleartextOutput, CancellationToken token)
    {
        long started = 0;
        long work = 0;
        var reserved = false;
        long offsetStorage = 0;
        long contentStorage = 0;
        long lengthStorage = 0;
        long trailerStorage = 0;
        uint[]? compressedTrailers = null;
        long fontStorage = 0;
        long rawStorage = 0;
        long fontTotalStorage = 0;
        long fontEpochStorage = 0;
        long[]? fontTotals = null;
        int[]? fontEpochs = null;
        var savedFontCount = 0;
        SavedFont[]? fontInventory = null;
        byte[]? rawBuffer = null;
        long[]? offsets = null;
        long[]? contentLengths = null;
        var savedContentPageCount = 0;
        var savedPageCount = 1;
        PdfDocumentInfo? savedInfo = null;
        PageContent? savedContent = null;
        BlankAsyncWriter? writer = null;
        Exception? primary = null;
        PdfSaveReport? report = null;
        PdfCleartextSaveInfo? securityInfo=null;
        long securityStorage=0;
        var finished = false;
        try
        {
            started = Stopwatch.GetTimestamp();
            ThrowIfDisposed();
            CheckBoundary(token, started, deadline, "SaveAsync");
            ChargeWork(1, ref work, "SaveAsync");
            securityInfo=CreatePdfCleartextSaveInfo(cleartextOutput,"SaveAsync",amount=>{
                RequireCapacity(this.options.MaxAccountedStorageBytes-liveStorage,amount,"MaxAccountedStorageBytes","SaveAsync");
                liveStorage+=amount;securityStorage+=amount;
            });
            if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
            if (destination.CanSeek && (destination.Position != 0 || destination.Length != 0))
                throw new ArgumentException("Destination must be empty at position zero.", nameof(destination));
            var textVariant = pageCount == 1 && documentInfo is null && contentPageCount == 1 &&
                pages[0].Content is { Count: > 0 } && usedFontCount == 1 && usedImageCount == 0 &&
                pages[0].Fonts is not null && pages[0].Images is null;
            var textPagesVariant = contentPageCount > 0 && (pageCount > 1 || documentInfo is not null) &&
                usedFontCount == 1 && usedImageCount == 0;
            var multipleFontsVariant = contentPageCount > 0 && usedFontCount >= 2 && usedImageCount == 0;
            var vectorVariant = pageCount == 1 && documentInfo is null && contentPageCount == 1 &&
                pages[0].Content is { Count: > 0 } && pages[0].Fonts is null && pages[0].Images is null;
            var vectorPagesVariant = contentPageCount > 0 && (pageCount > 1 || documentInfo is not null);
            var vectorFlateVariant = compression == PdfContentCompression.Flate && vectorVariant && usedFontCount == 0 && usedImageCount == 0;
            var vectorFlatePagesVariant = compression == PdfContentCompression.Flate && vectorPagesVariant && usedFontCount == 0 && usedImageCount == 0;
            var textFlateVariant = compression == PdfContentCompression.Flate && textVariant;
            var textFlatePagesVariant = compression == PdfContentCompression.Flate && textPagesVariant;
            var multipleFontsFlateVariant = compression == PdfContentCompression.Flate && multipleFontsVariant;
            if ((compression != PdfContentCompression.None && !vectorFlateVariant && !vectorFlatePagesVariant && !textFlateVariant && !textFlatePagesVariant && !multipleFontsFlateVariant) || pageCount < 1 ||
                (!textVariant && !textPagesVariant && !multipleFontsVariant && !vectorVariant && !vectorPagesVariant && (contentPageCount != 0 || pages[0].Content is not null)) ||
                (!textVariant && !textPagesVariant && !multipleFontsVariant && usedFontCount != 0) || usedImageCount != 0)
                throw Unsupported("SaveAsync");
            PrepareSubsets(token, started, deadline, ref work, "SaveAsync");
            // Registered but unused fonts/images are deliberately not inspected.
            savedPageCount = pageCount;
            savedInfo = documentInfo;
            if (vectorFlateVariant || vectorFlatePagesVariant || textFlateVariant || textFlatePagesVariant || multipleFontsFlateVariant) CheckAsyncFlateHost(token, started, deadline);
            if (multipleFontsVariant)
            {
                savedFontCount = usedFontCount;
                if (savedFontCount > this.options.MaxFonts) throw ContentLimit("MaxFonts", "SaveAsync");
                savedContentPageCount = CountAsyncMultipleFontPages(savedPageCount, token, started, deadline, ref work);
                if (savedContentPageCount != contentPageCount)
                    throw new InvalidOperationException("Content page inventory mismatch.");
            }
            else if (textPagesVariant)
            {
                savedContentPageCount = ValidateAsyncTextPages(savedPageCount, token, started, deadline, ref work);
                if (savedContentPageCount != contentPageCount)
                    throw new InvalidOperationException("Content page inventory mismatch.");
            }
            else if (textVariant)
            {
                savedContent = pages[0].Content!;
                ValidateAsyncTextContent(savedContent, token, started, deadline, ref work);
            }
            else if (vectorVariant)
            {
                savedContent = pages[0].Content!;
                ValidateAsyncVectorContent(savedContent, token, started, deadline, ref work);
            }
            long offsetCount = 0;
            if (multipleFontsVariant)
            {
                var infoCount = savedInfo is null ? 0 : 1;
                RequireCapacity(this.options.MaxIndirectObjects, checked(2L + savedPageCount + infoCount + savedContentPageCount + 6L * savedFontCount), "MaxIndirectObjects", "SaveAsync");
                offsetCount = checked(3L + savedPageCount + infoCount + savedContentPageCount + 6L * savedFontCount);
                if (offsetCount > Array.MaxLength || savedPageCount > Array.MaxLength || savedFontCount > Array.MaxLength)
                    throw Unsupported("SaveAsync");
                if (ContentScratch > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += ContentScratch; contentStorage = ContentScratch;
                var requiredFont = checked(8192L + ArrayStorage(savedFontCount, 16));
                if (requiredFont > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += requiredFont; fontStorage = requiredFont;
                const long requiredRaw = 1088;
                if (requiredRaw > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += requiredRaw; rawStorage = requiredRaw;
                var requiredTotals = ArrayStorage(savedFontCount, 8);
                if (requiredTotals > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += requiredTotals; fontTotalStorage = requiredTotals;
                var requiredEpochs = ArrayStorage(savedFontCount, 4);
                if (requiredEpochs > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += requiredEpochs; fontEpochStorage = requiredEpochs;
            }
            else if (textPagesVariant)
            {
                var infoCount = savedInfo is null ? 0 : 1;
                RequireCapacity(this.options.MaxIndirectObjects, checked(2L + savedPageCount + infoCount + savedContentPageCount + 6), "MaxIndirectObjects", "SaveAsync");
                offsetCount = checked(3L + savedPageCount + infoCount + savedContentPageCount + 6);
                if (offsetCount > Array.MaxLength || savedPageCount > Array.MaxLength) throw Unsupported("SaveAsync");
                if (ContentScratch > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += ContentScratch; contentStorage = ContentScratch;
                const long requiredFont = 8272;
                if (requiredFont > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += requiredFont; fontStorage = requiredFont;
                const long requiredRaw = 1088;
                if (requiredRaw > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += requiredRaw; rawStorage = requiredRaw;
            }
            else if (textVariant)
            {
                RequireCapacity(this.options.MaxIndirectObjects, 10, "MaxIndirectObjects", "SaveAsync");
                offsetCount = 11;
                if (ContentScratch > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += ContentScratch; contentStorage = ContentScratch;
                const long requiredFont = 8272;
                if (requiredFont > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += requiredFont; fontStorage = requiredFont;
                const long requiredRaw = 1088;
                if (requiredRaw > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += requiredRaw; rawStorage = requiredRaw;
            }
            else if (vectorPagesVariant)
            {
                for (var i = 0; i < savedPageCount; i++)
                {
                    CheckBoundary(token, started, deadline, "SaveAsync");
                    ChargeContentWork(1, ref work, "SaveAsync");
                    if (pages[i].Fonts is not null || pages[i].Images is not null) throw Unsupported("SaveAsync");
                    if (pages[i].Content is not { } content) continue;
                    if (content.Count <= 0) throw Unsupported("SaveAsync");
                    ValidateAsyncVectorContent(content, token, started, deadline, ref work);
                    savedContentPageCount = checked(savedContentPageCount + 1);
                }
                if (savedContentPageCount != contentPageCount)
                    throw new InvalidOperationException("Content page inventory mismatch.");
                var infoCount = savedInfo is null ? 0 : 1;
                RequireCapacity(this.options.MaxIndirectObjects, checked(2L + savedPageCount + infoCount + savedContentPageCount), "MaxIndirectObjects", "SaveAsync");
                offsetCount = checked(3L + savedPageCount + infoCount + savedContentPageCount);
                if (offsetCount > Array.MaxLength || savedPageCount > Array.MaxLength) throw Unsupported("SaveAsync");
                if (ContentScratch > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += ContentScratch; contentStorage = ContentScratch;
            }
            else if (savedContent is not null)
            {
                RequireCapacity(this.options.MaxIndirectObjects, 4, "MaxIndirectObjects", "SaveAsync");
                offsetCount = 5;
                if (ContentScratch > this.options.MaxAccountedStorageBytes - liveStorage)
                    throw ContentLimit("MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += ContentScratch; contentStorage = ContentScratch;
            }
            else if (savedPageCount > 1 || savedInfo is not null)
            {
                RequireCapacity(this.options.MaxIndirectObjects, checked(2L + savedPageCount + (savedInfo is null ? 0 : 1)), "MaxIndirectObjects", "SaveAsync");
                offsetCount = checked(3L + savedPageCount + (savedInfo is null ? 0 : 1));
                if (offsetCount > Array.MaxLength) throw Unsupported("SaveAsync");
                for (var i = 0; i < savedPageCount; i++)
                {
                    CheckBoundary(token, started, deadline, "SaveAsync");
                    ChargeWork(1, ref work, "SaveAsync");
                    if (pages[i].Content is not null || pages[i].Fonts is not null || pages[i].Images is not null)
                        throw Unsupported("SaveAsync");
                }
            }
            var width = pages[0].Width;
            var height = pages[0].Height;
            RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage,
                AsyncWriterStorage, "MaxAccountedStorageBytes", "SaveAsync");
            liveStorage += AsyncWriterStorage; reserved = true;
            if (savedPageCount > 1 || savedInfo is not null || savedContent is not null || multipleFontsVariant)
            {
                var required = checked(32L + 8L * offsetCount);
                RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, required, "MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += required; offsetStorage = required;
            }
            if ((vectorPagesVariant || multipleFontsVariant) && !textVariant)
            {
                var required = checked(64L + 8L * savedPageCount);
                RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, required, "MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += required; lengthStorage = required;
            }
            if (vectorFlatePagesVariant || textFlatePagesVariant || multipleFontsFlateVariant)
            {
                var required = ArrayStorage(savedPageCount, 4);
                RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, required, "MaxAccountedStorageBytes", "SaveAsync");
                liveStorage += required; trailerStorage = required;
            }
            writer = new BlankAsyncWriter(this, destination, outputLimit, started, deadline, token, work);
            writer.Characters = new char[FormattingCapacity];
            writer.Bytes = new byte[FormattingCapacity];
            if (savedPageCount > 1 || savedInfo is not null || savedContent is not null || multipleFontsVariant) offsets = new long[(int)offsetCount];
            if (vectorFlatePagesVariant)
            {
                writer.Check(); ChargeContentWork(1L + savedPageCount, ref writer.Work, "SaveAsync");
                contentLengths = new long[savedPageCount];
                writer.Check(); ChargeContentWork(1L + savedPageCount, ref writer.Work, "SaveAsync");
                compressedTrailers = new uint[savedPageCount];
                for (var i = 0; i < savedPageCount; i++)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    if (pages[i].Content is not { } content) continue;
                    var counted = EncodeContent(content, null, outputLimit, ref writer.Work, token, started, deadline, "SaveAsync");
                    if (counted.Bytes <= 0) throw new InvalidOperationException("Compressed content length mismatch.");
                    contentLengths[i] = counted.Bytes; compressedTrailers[i] = counted.Trailer;
                }
                await WriteAsyncFlateVectorPagesDocument(writer, offsets!, contentLengths, compressedTrailers,
                    savedPageCount, savedInfo).ConfigureAwait(false);
            }
            else if (vectorFlateVariant)
            {
                var counted = EncodeContent(savedContent!, null, outputLimit, ref writer.Work, token, started, deadline, "SaveAsync");
                await WriteAsyncFlateVectorDocument(writer, savedContent!, offsets!, width, height, counted).ConfigureAwait(false);
            }
            else if (multipleFontsVariant)
            {
                writer.Check(); ChargeContentWork(1L + savedFontCount, ref writer.Work, "SaveAsync");
                fontInventory = new SavedFont[savedFontCount];
                PopulateAsyncFontInventory(writer, fontInventory, checked(3 + savedPageCount + (savedInfo is null ? 0 : 1) + savedContentPageCount));
                writer.Check(); ChargeContentWork(1L + savedFontCount, ref writer.Work, "SaveAsync");
                fontTotals = new long[savedFontCount];
                writer.Check(); ChargeContentWork(1L + savedFontCount, ref writer.Work, "SaveAsync");
                fontEpochs = new int[savedFontCount];
                ValidateAsyncMultipleFontMembership(writer, fontInventory, fontEpochs, fontTotals, savedPageCount);
                writer.Check(); ChargeContentWork(1025, ref writer.Work, "SaveAsync");
                rawBuffer = new byte[1024];
                writer.Check(); ChargeContentWork(1L + savedPageCount, ref writer.Work, "SaveAsync");
                contentLengths = new long[savedPageCount];
                if (multipleFontsFlateVariant)
                {
                    writer.Check(); ChargeContentWork(1L + savedPageCount, ref writer.Work, "SaveAsync");
                    compressedTrailers = new uint[savedPageCount];
                }
                for (var i = 0; i < savedPageCount; i++)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    if (pages[i].Content is not { } content) continue;
                    if (multipleFontsFlateVariant)
                    {
                        var counted = EncodeContent(content, null, outputLimit, ref writer.Work, token, started, deadline, "SaveAsync");
                        if (counted.Bytes <= 0) throw new InvalidOperationException("Content formatting length mismatch.");
                        contentLengths[i] = counted.Bytes; compressedTrailers![i] = counted.Trailer;
                    }
                    else
                    {
                        var counted = CountAsyncTextContent(writer, content);
                        if (counted <= 0) throw new InvalidOperationException("Content formatting length mismatch.");
                        contentLengths[i] = counted;
                    }
                }
                for (var i = 0; i < fontInventory.Length; i++)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    fontTotals[i] = CountAsyncFontObjects(writer, fontInventory[i]);
                    if (fontTotals[i] <= 0) throw new InvalidOperationException("Font formatting length mismatch.");
                }
                if (multipleFontsFlateVariant)
                    await WriteAsyncFlateMultipleFontsDocument(writer, offsets!, contentLengths, compressedTrailers!, savedPageCount, savedInfo,
                        fontInventory, rawBuffer, fontTotals).ConfigureAwait(false);
                else
                    await WriteAsyncMultipleFontsDocument(writer, offsets!, contentLengths, savedPageCount, savedInfo,
                        fontInventory, rawBuffer, fontTotals).ConfigureAwait(false);
            }
            else if (textPagesVariant)
            {
                writer.Check(); ChargeContentWork(2, ref writer.Work, "SaveAsync");
                fontInventory = new SavedFont[1];
                fontInventory[0] = new SavedFont(usedFonts!, checked(3 + savedPageCount + (savedInfo is null ? 0 : 1) + savedContentPageCount));
                writer.Check(); ChargeContentWork(1025, ref writer.Work, "SaveAsync");
                rawBuffer = new byte[1024];
                writer.Check(); ChargeContentWork(1L + savedPageCount, ref writer.Work, "SaveAsync");
                contentLengths = new long[savedPageCount];
                if (textFlatePagesVariant)
                {
                    writer.Check(); ChargeContentWork(1L + savedPageCount, ref writer.Work, "SaveAsync");
                    compressedTrailers = new uint[savedPageCount];
                }
                for (var i = 0; i < savedPageCount; i++)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    if (pages[i].Content is not { } content) continue;
                    if (textFlatePagesVariant)
                    {
                        var counted = EncodeContent(content, null, outputLimit, ref writer.Work, token, started, deadline, "SaveAsync");
                        if (counted.Bytes <= 0) throw new InvalidOperationException("Content formatting length mismatch.");
                        contentLengths[i] = counted.Bytes; compressedTrailers![i] = counted.Trailer;
                    }
                    else
                    {
                        var counted = CountAsyncTextContent(writer, content);
                        if (counted <= 0) throw new InvalidOperationException("Content formatting length mismatch.");
                        contentLengths[i] = counted;
                    }
                }
                var fontLength = CountAsyncFontObjects(writer, fontInventory[0]);
                if (textFlatePagesVariant)
                    await WriteAsyncFlateTextPagesDocument(writer, offsets!, contentLengths, compressedTrailers!, savedPageCount, savedInfo,
                        fontInventory[0], rawBuffer, fontLength).ConfigureAwait(false);
                else
                    await WriteAsyncTextPagesDocument(writer, offsets!, contentLengths, savedPageCount, savedInfo,
                        fontInventory[0], rawBuffer, fontLength).ConfigureAwait(false);
            }
            else if (textVariant)
            {
                writer.Check(); ChargeContentWork(2, ref writer.Work, "SaveAsync");
                fontInventory = new SavedFont[1];
                fontInventory[0] = new SavedFont(usedFonts!, 5);
                writer.Check(); ChargeContentWork(1025, ref writer.Work, "SaveAsync");
                rawBuffer = new byte[1024];
                if (textFlateVariant)
                {
                    var counted = EncodeContent(savedContent!, null, outputLimit, ref writer.Work, token, started, deadline, "SaveAsync");
                    var fontLength = CountAsyncFontObjects(writer, fontInventory[0]);
                    await WriteAsyncFlateTextDocument(writer, savedContent!, fontInventory[0], offsets!, rawBuffer,
                        width, height, counted, fontLength).ConfigureAwait(false);
                }
                else
                {
                    var contentLength = CountAsyncTextContent(writer, savedContent!);
                    var fontLength = CountAsyncFontObjects(writer, fontInventory[0]);
                    await WriteAsyncTextDocument(writer, savedContent!, fontInventory[0], offsets!, rawBuffer,
                        width, height, contentLength, fontLength).ConfigureAwait(false);
                }
            }
            else if (vectorPagesVariant)
            {
                writer.Check();
                ChargeContentWork(1L + savedPageCount, ref writer.Work, "SaveAsync");
                contentLengths = new long[savedPageCount];
                for (var i = 0; i < savedPageCount; i++)
                {
                    writer.Check();
                    ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    if (pages[i].Content is { } content)
                    {
                        var counted = CountAsyncVectorContent(writer, content);
                        if (counted <= 0) throw new InvalidOperationException("Content formatting length mismatch.");
                        contentLengths[i] = counted;
                    }
                }
                await WriteAsyncVectorPagesDocument(writer, offsets!, contentLengths, savedPageCount, savedInfo).ConfigureAwait(false);
            }
            else if (savedContent is not null)
            {
                var contentLength = CountAsyncVectorContent(writer, savedContent);
                await WriteAsyncVectorDocument(writer, savedContent, offsets!, width, height, contentLength).ConfigureAwait(false);
            }
            else if (savedPageCount == 1 && savedInfo is null)
            {
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "%PDF-1.7\n")).ConfigureAwait(false);
            var catalogOffset = writer.BytesWritten;
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n", 1)).ConfigureAwait(false);
            var pagesOffset = writer.BytesWritten;
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n", 1)).ConfigureAwait(false);
            var pageOffset = writer.BytesWritten;
            var length = FormatAsyncPage(writer.Characters!, pages[0], writer.ChargeGeometry);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            var xrefOffset = writer.BytesWritten;
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "xref\n0 4\n")).ConfigureAwait(false);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "0000000000 65535 f \n", 1)).ConfigureAwait(false);
            length = FormatAsyncOffset(writer.Characters!, catalogOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            length = FormatAsyncOffset(writer.Characters!, pagesOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            length = FormatAsyncOffset(writer.Characters!, pageOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            length = FormatAsyncTrailer(writer.Characters!, xrefOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            }
            else
            {
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "%PDF-1.7\n")).ConfigureAwait(false);
                offsets![1] = writer.BytesWritten;
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n", 1)).ConfigureAwait(false);
                offsets[2] = writer.BytesWritten;
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "2 0 obj\n<< /Type /Pages /Kids [", 1)).ConfigureAwait(false);
                for (var i = 0; i < savedPageCount; i++)
                {
                    var length = AppendNumber(writer.Characters!, 0, 3L + i);
                    length = Append(writer.Characters!, length, i == savedPageCount - 1 ? " 0 R" : " 0 R ");
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                }
                var tailLength = Append(writer.Characters!, 0, "] /Count ");
                tailLength = AppendNumber(writer.Characters!, tailLength, savedPageCount);
                tailLength = Append(writer.Characters!, tailLength, " >>\nendobj\n");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, tailLength))).ConfigureAwait(false);
                for (var i = 0; i < savedPageCount; i++)
                {
                    offsets[i + 3] = writer.BytesWritten;
                    var length = FormatAsyncMultiPage(writer.Characters!, 3L + i, pages[i], writer.ChargeGeometry);
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
                }
                if (savedInfo is not null)
                {
                    offsets[3 + savedPageCount] = writer.BytesWritten;
                    var infoLength = AppendNumber(writer.Characters!, 0, 3L + savedPageCount);
                    infoLength = Append(writer.Characters!, infoLength, " 0 obj\n<<");
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, infoLength), 1)).ConfigureAwait(false);
                    await WriteAsyncInfoFields(writer, savedInfo).ConfigureAwait(false);
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, " >>\nendobj\n")).ConfigureAwait(false);
                }
                var xrefOffset = writer.BytesWritten;
                var headerLength = Append(writer.Characters!, 0, "xref\n0 ");
                headerLength = AppendNumber(writer.Characters!, headerLength, offsets.Length);
                headerLength = Append(writer.Characters!, headerLength, "\n");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, headerLength))).ConfigureAwait(false);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "0000000000 65535 f \n", 1)).ConfigureAwait(false);
                for (var i = 1; i < offsets.Length; i++)
                {
                    if (offsets[i] > 9_999_999_999L) throw Unsupported("SaveAsync");
                    var length = FormatAsyncOffset(writer.Characters!, offsets[i]);
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
                }
                var trailerLength = savedInfo is null
                    ? FormatAsyncMultiTrailer(writer.Characters!, offsets.Length, xrefOffset)
                    : FormatAsyncInfoTrailer(writer.Characters!, offsets.Length, 3L + savedPageCount, xrefOffset);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, trailerLength), 1)).ConfigureAwait(false);
            }
            writer.Check();
            await destination.FlushAsync(token).ConfigureAwait(false);
            writer.Check();
            finished = true;
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            var written = writer?.BytesWritten ?? 0;
            var cleanupFailed = false;
            try
            {
                if (!leaveOpen)
                {
                    try { await destination.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception)
                    {
                        cleanupFailed = true;
                        if (primary is not null) MarkAsyncCleanupFailure(primary);
                    }
                }
            }
            finally
            {
                if (writer is not null)
                {
                    writer.Characters = null; writer.Bytes = null; writer.Destination = null;
                }
                writer = null; destination = null!;
                offsets = null; contentLengths = null; savedInfo = null; savedContent = null;
                compressedTrailers = null;
                if (trailerStorage != 0) liveStorage -= trailerStorage;
                fontInventory = null; rawBuffer = null;
                ReleaseSubsets();
                fontTotals = null; fontEpochs = null;
                if (fontEpochStorage != 0) liveStorage -= fontEpochStorage;
                if (fontTotalStorage != 0) liveStorage -= fontTotalStorage;
                if (rawStorage != 0) liveStorage -= rawStorage;
                if (fontStorage != 0) liveStorage -= fontStorage;
                if (lengthStorage != 0) liveStorage -= lengthStorage;
                if (contentStorage != 0) liveStorage -= contentStorage;
                if (offsetStorage != 0) liveStorage -= offsetStorage;
                if (reserved) liveStorage -= AsyncWriterStorage;
                liveStorage-=securityStorage;
                try
                {
                    // Detached snapshot is constructed while the guard is still held.
                    if (finished) report = new PdfSaveReport(written, savedPageCount, cleanupFailed){Security=securityInfo!};
                }
                finally { ExitOperation(); }
            }
        }
        return report!;
    }

    private static int PrepareAsyncWrite(BlankAsyncWriter writer, ReadOnlySpan<char> text, int visits = 0)
    {
        writer.Check();
        RequireCapacity(writer.OutputLimit - writer.BytesWritten, text.Length, "MaxOutputBytes", "SaveAsync");
        writer.Owner.ChargeWork(text.Length + visits, ref writer.Work, "SaveAsync");
        for (var offset = 0; offset < text.Length; offset += 1024)
        {
            writer.Check();
            var count = Math.Min(1024, text.Length - offset);
            if (Encoding.ASCII.GetBytes(text.Slice(offset, count), writer.Bytes!.AsSpan(offset, count)) != count)
                throw new InvalidOperationException("Invalid writer fragment.");
        }
        return text.Length;
    }

    private static async ValueTask WritePreparedAsync(BlankAsyncWriter writer, int count)
    {
        for (var offset = 0; offset < count; offset += 1024)
        {
            writer.Check();
            var chunk = Math.Min(1024, count - offset);
            await writer.Destination!.WriteAsync(writer.Bytes!.AsMemory(offset, chunk), writer.Token).ConfigureAwait(false);
            writer.BytesWritten = checked(writer.BytesWritten + chunk);
        }
        writer.Check();
    }

    private static int FormatAsyncPage(char[] buffer, Page page, Action<long> charge)
    {
        var length = Append(buffer, 0, "3 0 obj\n<< /Type /Page /Parent 2 0 R ");
        length = AppendPageGeometry(buffer, length, page, charge);
        return Append(buffer, length, " /Resources << >> >>\nendobj\n");
    }

    private static int FormatAsyncOffset(char[] buffer, long offset)
    {
        var length = AppendNumber(buffer, 0, offset, "D10");
        return Append(buffer, length, " 00000 n \n");
    }

    private static int FormatAsyncTrailer(char[] buffer, long offset)
    {
        var length = Append(buffer, 0, "trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n");
        length = AppendNumber(buffer, length, offset);
        return Append(buffer, length, "\n%%EOF\n");
    }

    private static int FormatAsyncMultiPage(char[] buffer, long number, Page page, Action<long> charge)
    {
        var length = AppendNumber(buffer, 0, number);
        length = Append(buffer, length, " 0 obj\n<< /Type /Page /Parent 2 0 R ");
        length = AppendPageGeometry(buffer, length, page, charge);
        return Append(buffer, length, " /Resources << >> >>\nendobj\n");
    }

    private static int FormatAsyncMultiTrailer(char[] buffer, int count, long offset)
    {
        var length = Append(buffer, 0, "trailer\n<< /Size ");
        length = AppendNumber(buffer, length, count);
        length = Append(buffer, length, " /Root 1 0 R >>\nstartxref\n");
        length = AppendNumber(buffer, length, offset);
        return Append(buffer, length, "\n%%EOF\n");
    }

    private static int FormatAsyncInfoTrailer(char[] buffer, int count, long infoNumber, long offset)
    {
        var length = Append(buffer, 0, "trailer\n<< /Size ");
        length = AppendNumber(buffer, length, count);
        length = Append(buffer, length, " /Root 1 0 R /Info ");
        length = AppendNumber(buffer, length, infoNumber);
        length = Append(buffer, length, " 0 R >>\nstartxref\n");
        length = AppendNumber(buffer, length, offset);
        return Append(buffer, length, "\n%%EOF\n");
    }

    private static async ValueTask WriteAsyncInfoFields(BlankAsyncWriter writer, PdfDocumentInfo info)
    {
        await WriteAsyncInfoField(writer, "Title", info.Title).ConfigureAwait(false);
        await WriteAsyncInfoField(writer, "Author", info.Author).ConfigureAwait(false);
        await WriteAsyncInfoField(writer, "Subject", info.Subject).ConfigureAwait(false);
        await WriteAsyncInfoField(writer, "Keywords", info.Keywords).ConfigureAwait(false);
        await WriteAsyncInfoField(writer, "Creator", info.Creator).ConfigureAwait(false);
        await WriteAsyncInfoField(writer, "Producer", info.Producer).ConfigureAwait(false);
        if (info.CreationDate is { } created)
        {
            await WriteAsyncLiteral(writer, " /CreationDate ").ConfigureAwait(false);
            await writer.Owner.WriteNavigationTextAsync(created, true, writer).ConfigureAwait(false);
        }
        if (info.ModificationDate is { } modified)
        {
            await WriteAsyncLiteral(writer, " /ModDate ").ConfigureAwait(false);
            await writer.Owner.WriteNavigationTextAsync(modified, true, writer).ConfigureAwait(false);
        }
    }

    private static async ValueTask WriteAsyncInfoField(BlankAsyncWriter writer, string key, string? value)
    {
        try
        {
            if (value is null) return;
            if(writer.Owner.saveEncryption is not null&&!writer.Owner.saveEncryptionPlaintext)
            {
                int prefix=Append(writer.Characters!,0," /");prefix=Append(writer.Characters!,prefix,key);prefix=Append(writer.Characters!,prefix," ");
                await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,prefix))).ConfigureAwait(false);
                if(!await writer.Owner.TryWriteEncryptedTextAsync(value,false,writer).ConfigureAwait(false))
                    throw new InvalidOperationException("An ordinary Info value bypassed its protected string producer.");
                return;
            }
            var length = Append(writer.Characters!, 0, " /");
            length = Append(writer.Characters!, length, key);
            length = Append(writer.Characters!, length, " <FEFF");
            for (var i = 0; i < value.Length; i++)
            {
                writer.Check();
                writer.Owner.ChargeWork(1, ref writer.Work, "SaveAsync");
                if (length > 252)
                {
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                    length = 0;
                }
                length = FormatAsyncInfoUnit(writer.Characters!, length, value[i]);
            }
            if (length == 256)
            {
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                length = 0;
            }
            writer.Characters![length++] = '>';
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        finally { value = null; key = null!; writer = null!; }
    }

    private static int FormatAsyncInfoUnit(char[] buffer, int length, char unit)
    {
        if (!((ushort)unit).TryFormat(buffer.AsSpan(length), out var written, "X4", System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Invalid text formatting capacity.");
        return length + written;
    }

    private async Task<PdfSaveReport> CompleteAsyncStartFailure(Stream destination, bool leaveOpen, Exception primary)
    {
        try
        {
            if (!leaveOpen)
                try { await destination.DisposeAsync().ConfigureAwait(false); }
                catch (Exception) { MarkAsyncCleanupFailure(primary); }
        }
        finally { destination = null!; ExitOperation(); }
        ExceptionDispatchInfo.Capture(primary).Throw();
        return null!; // Unreachable; preserves the original exception object/dispatch information.
    }

    private static void MarkAsyncCleanupFailure(Exception primary)
    {
        try { primary.Data["PdfLibrary.CleanupFailed"] = true; }
        catch (Exception) { /* Optional diagnostics cannot replace the primary error. */ }
    }

    public ValueTask DisposeAsync()
    {
        // Only managed state is retained by this variant; no external destination is kept.
        Dispose();
        return ValueTask.CompletedTask;
    }
}
