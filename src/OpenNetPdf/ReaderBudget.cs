using System.Runtime.CompilerServices;
using System.Diagnostics;

namespace OpenNetPdf;

internal sealed partial class ReaderBudget(PdfOpenOptions limits, Stream source, long length,
    CancellationToken token, long started, bool preparingScratch = false, string operationName = "Open")
{
    internal bool SanitizationSource => Limits.SanitizationSource;
    internal bool SanitizationActions => Limits.SanitizationActions;
    internal bool SanitizationMetadata => Limits.SanitizationMetadata;
    internal PdfOpenOptions Limits { get; } = limits;
    internal PdfVersionInfo? SourceVersionInfo { get; set; }
    internal long? InfoEncodedRemaining { get; set; }
    internal void AdmitInfoEncodedBytes(long count, long? offset = null)
    {
        if (InfoEncodedRemaining is not { } remaining) return;
        if (count > remaining) throw Limit("MaxDocumentInfoBytes", offset);
        InfoEncodedRemaining = remaining - count;
    }
    internal RecoveryScan? ActiveRecoveryScan { get; set; }
    internal void ScanByte(long offset) => ActiveRecoveryScan?.Byte(this, offset);
    internal void SetRecoveryDeadline(TimeSpan deadline)
    { if (deadline < operationDeadline) operationDeadline = deadline; Check(); }
    internal Stream Source { get; private set; } = source;
    internal long Length { get; private set; } = length;
    private bool preparingScratch = preparingScratch;
    private readonly long scratchOwnerStorage = preparingScratch ? 2048 : 0;
    internal bool FilePreview { get; init; }
    private int previewChecks;
    private long lifetimeWork;
    private long operationWork;
    private long revisionWorkLimit = long.MaxValue, revisionStorageLimit = long.MaxValue;
    internal void SetRevisionLimits(PdfRevisionSaveOptions options)
    {
        revisionWorkLimit = options.MaxWorkPerOperation;
        revisionStorageLimit = options.MaxAccountedStorageBytes;
        if (options.Deadline < operationDeadline) operationDeadline = options.Deadline;
        Check();
        if (storage > revisionStorageLimit) throw Limit("MaxAccountedStorageBytes");
    }
    private long storage = preparingScratch ? 7232 : 20_480;
    private (long Object, int Generation)[] images = [];
    private int imageCount;
    private long imageStorage;
    private (long Object,int Generation,long Position)[] inlineImages=[];
    private int inlineImageCount;
    private long inlineImageStorage;
    private (long Object, int Generation)[] imageMasks = [];
    private int imageMaskCount;
    private long imageMaskStorage;
    private CancellationToken token = token;
    private long started = started;
    private string operation = operationName;
    internal string OperationName => operation;
    internal CancellationToken Token => token;
    private Action<long, bool>? importObserver;
    private Action<long>? ownedWork, ownedStorage, ownedDecoded;
    // Internal decoding of already-owned bytes joins the builder's actual budget.
    // The caller precharges this budget's initial workspace and detaches only
    // after decoder cleanup and ReleaseAllStorage have completed.
    internal void AttachOwnedBudget(Action<long> work, Action<long> storage, Action<long> decoded)
    {
        ArgumentNullException.ThrowIfNull(work); ArgumentNullException.ThrowIfNull(storage); ArgumentNullException.ThrowIfNull(decoded);
        if (ImportOperation is not null || ownedWork is not null) throw new InvalidOperationException("A decoder budget is already attached.");
        ownedWork = work; ownedStorage = storage; ownedDecoded = decoded;
    }
    internal void DetachOwnedBudget() { ownedWork = ownedStorage = ownedDecoded = null; }
    internal ImageCodecLimits? ImportImageLimits { get; set; }
    internal ColorResourceLimits? ImportColorLimits { get; set; }
    internal NavigationResourceLimits? ImportNavigationLimits { get; set; }
    internal FormResourceLimits? ImportFormLimits { get; set; }
    internal StructureResourceLimits? ImportStructureLimits { get; set; }
    internal AttachmentResourceLimits? ImportAttachmentLimits { get; set; }
    internal OptionalContentResourceLimits? ImportOptionalContentLimits { get; set; }
    internal ImportOperationBudget? ImportOperation { get; private set; }
    internal void AttachImport(ImportOperationBudget context, Action<long, bool> observer)
    { ImportOperation = context; importObserver = observer; }
    internal void DetachImport() { importObserver = null; ImportOperation = null; ImportImageLimits = null; ImportColorLimits = null; ImportNavigationLimits = null; ImportAttachmentLimits = null; ImportOptionalContentLimits = null; ImportFormLimits = null; ImportStructureLimits = null; }
    internal long TotalStorage => storage;
    internal long DecodeAllowance(long ownerAllowance) => ImportOperation?.DecodeAllowance(ownerAllowance) ?? ownerAllowance;
    internal void AcceptDecoded(long amount, long? offset = null)
    { ImportOperation?.Decoded(amount, offset); ownedDecoded?.Invoke(amount); }
    internal Action<long, bool, long>? AttachmentProduction;
    internal void AttachmentProduced(long prefix, bool final, long origin)
        => AttachmentProduction?.Invoke(prefix, final, origin);
    internal void AdmitPixels(long amount, long? offset = null) => ImportOperation?.Pixels(amount, offset);
    internal PdfException DecodeLimit(string ownerLimit, long ownerAllowance, long offset)
        => ownerAllowance > 0 && ImportOperation?.RemainingDecoded == 0
            ? ImportOperation.Limit("AggregateDecodedBytes", offset) : Limit(ownerLimit, offset);
    private TimeSpan operationDeadline = limits.Deadline;
    internal long LifetimeContentBytes { get; set; }
    private long lifetimeImageDecodedBytes;
    internal void ImageDecoded(long amount, long? origin = null)
    {
        var remaining = Limits.MaxLifetimeImageDecodedBytes - lifetimeImageDecodedBytes;
        lifetimeImageDecodedBytes += Math.Min(amount, remaining); Check(origin);
        if (amount > remaining) throw Limit("MaxLifetimeImageDecodedBytes", origin);
    }

    private long optionalContentIdentityStorage;
    private long assetStorage;
    internal Action<long>? AssetEncoded;
    internal void KeepAssetStorage(long amount) => assetStorage = checked(assetStorage + amount);
    internal void KeepOptionalContentIdentity() => optionalContentIdentityStorage = 24;
    internal long StorageCheckpoint => storage - imageStorage - inlineImageStorage - imageMaskStorage - attachmentStorage - optionalContentIdentityStorage - assetStorage - securityStorage;
    internal void RestoreStorage(long checkpoint)
    {
        RetireSecurityPlaintext();
        ResetStorage(checked(checkpoint + imageStorage + inlineImageStorage + imageMaskStorage + attachmentStorage + optionalContentIdentityStorage + assetStorage + securityStorage));
    }
    private void ResetStorage(long total)
    { ImportOperation?.ChangeStorage(total - storage); ownedStorage?.Invoke(total - storage); storage = total; }

    internal void Begin(CancellationToken cancellationToken, string operationName, TimeSpan? deadline = null)
    {
        token = cancellationToken;
        started = Stopwatch.GetTimestamp();
        operation = operationName;
        operationWork = 0;
        fileChecksRemaining = 0;
        operationDecryptedBytes = 0;
        operationDeadline = deadline is { } requested && requested < Limits.Deadline ? requested : Limits.Deadline;
        Check();
        Security?.RequireOperation(operationName);
    }

    private int fileChecksRemaining;

    internal bool CanBufferTextExtraction => operation == "GetPageTextAsync" && Security is null
        && SecurityDictionaryStart is null && ActiveRecoveryScan is null && AssetEncoded is null
        && !SanitizationSource && !SanitizationActions && !SanitizationMetadata;

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void CheckBuffered(long? offset = null)
    {
        // Ordinary files have no user callbacks. Poll length at bounded intervals
        // during CPU work, and unconditionally around refills and at publication.
        bool extraction = CanBufferTextExtraction;
        if (Source.GetType() == typeof(FileStream) && (operation is "Open" or "OpenAsync" || extraction))
        {
            if (fileChecksRemaining > 0)
            {
                fileChecksRemaining--;
                CheckCompletion(offset);
                return;
            }
            fileChecksRemaining = extraction ? 255 : 1023;
        }
        Check(offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Check(long? offset = null)
    {
        CheckCompletion(offset);
        if (!preparingScratch && Source.Length != Length) throw Malformed(offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void CheckCompletion(long? offset = null)
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= operationDeadline) throw Limit("Deadline", offset);
        ImportOperation?.Check(offset);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Work(long amount, long? offset = null)
    {
        if (FilePreview)
        {
            token.ThrowIfCancellationRequested();
            // Preview has its own reader budget. Sample the clock during bounded
            // parsing work and perform full checks around I/O and before publication.
            if ((previewChecks++ & 63) == 0) CheckBuffered(offset);
            if (amount > Limits.MaxWorkPerOperation - operationWork) throw Limit("MaxWorkPerOperation", offset);
            if (amount > Limits.MaxLifetimeWork - lifetimeWork) throw Limit("MaxLifetimeWork", offset);
            operationWork += amount;
            lifetimeWork += amount;
            return;
        }
        CheckBuffered(offset);
        if (signingOperationLimits is { } signing && amount > signing.Work - operationWork) throw Limit("MaxSigningWork", offset);
        if (amount > Math.Min(Limits.MaxWorkPerOperation, revisionWorkLimit) - operationWork) throw Limit("MaxWorkPerOperation", offset);
        if (amount > Limits.MaxLifetimeWork - lifetimeWork) throw Limit("MaxLifetimeWork", offset);
        importObserver?.Invoke(amount, false);
        ImportOperation?.PreflightWork(amount, offset);
        ownedWork?.Invoke(amount);
        importObserver?.Invoke(amount, true);
        ImportOperation?.CommitWork(amount);
        operationWork += amount;
        lifetimeWork += amount;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal bool TryWorkWithinLimits(long amount, long? offset)
    {
        if (ownedWork is not null) return false;
        try { Work(amount, offset); return true; }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" &&
            error.LimitName is "MaxWorkPerOperation" or "MaxLifetimeWork" or "AggregateWork")
        { return false; }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void Storage(long amount, long? offset = null)
    {
        if (ImportOperation is not null) Check(offset);
        if (signingOperationLimits is { } signing && amount > signing.Storage - storage) throw Limit("MaxSigningAccountedStorageBytes", offset);
        if (amount > Math.Min(Limits.MaxAccountedStorageBytes, revisionStorageLimit) - storage) throw Limit("MaxAccountedStorageBytes", offset);
        ImportOperation?.PreflightStorage(amount, offset);
        ownedStorage?.Invoke(amount);
        ImportOperation?.ChangeStorage(amount);
        storage += amount;
    }

    internal void ImportWorkspace(long amount, Action<long> workspace)
    {
        Check();
        if (amount > Limits.MaxAccountedStorageBytes - storage) throw Limit("MaxAccountedStorageBytes");
        ImportOperation!.PreflightWorkspace(amount);
        workspace(amount);
        Storage(amount);
    }

    internal void ReleaseParsingStorage(long retained, long continuationStorage = 0)
    {
        RetireSecurityPlaintext();
        ResetStorage(checked(4096 + retained + (SourceVersionInfo is null ? 0 : 128) + imageStorage + inlineImageStorage + imageMaskStorage + attachmentStorage + optionalContentIdentityStorage + assetStorage + scratchOwnerStorage + securityStorage + continuationStorage));
    }
    internal void StartScratchParsing(Stream scratch, long copiedLength)
    {
        Source = scratch; Length = copiedLength; preparingScratch = false;
        Check();
        Storage(20_480);
    }
    // The private signing scratch is intentionally extended, without starting a
    // new operation or resetting its work/storage/deadline/security ownership.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void BeginSignatureStaging() { Check(); preparingScratch = true; }
    internal void CompleteSignatureStaging(long stagedLength)
    { Length = stagedLength; preparingScratch = false; Check(); }
    internal void ClearForScratchDisposal()
    {
        ReleaseAllStorage(); ResetStorage(scratchOwnerStorage);
    }
    internal void ReleaseStorage(long amount) { ImportOperation?.ChangeStorage(-amount); ownedStorage?.Invoke(-amount); storage -= amount; }
    internal void ReleaseAllStorage() { ClearSecurity(); images = []; inlineImages=[]; imageMasks = []; imageCount = inlineImageCount = imageMaskCount = 0; imageStorage = inlineImageStorage = imageMaskStorage = optionalContentIdentityStorage = assetStorage = 0; ClearAttachmentDecoding(); ResetStorage(0); }

    internal void CheckImageMask(long number, int generation, long origin)
    {
        for (var i = 0; i < imageMaskCount; i++)
        { Work(1, origin); if (imageMasks[i] == (number, generation)) return; }
        if (imageMaskCount >= Limits.MaxImageMaskResources) throw Limit("MaxImageMaskResources", origin);
    }

    internal void AdmitImageMask(long number, int generation, long origin)
    {
        for(var i=0;i<imageMaskCount;i++) {Work(1,origin);if(imageMasks[i]==(number,generation)) return;}
        if(imageMaskCount>=Limits.MaxImageMaskResources) throw Limit("MaxImageMaskResources",origin);
        if(imageMaskCount==imageMasks.Length)
        {
            var capacity=(int)Math.Min(Math.Min(Limits.MaxImageMaskResources,System.Array.MaxLength),Math.Max(4L,2L*imageMasks.Length));
            if(capacity<=imageMasks.Length) throw Limit("MaxImageMaskResources",origin);
            var required=(64L+16L*capacity+7)&~7L;Storage(required,origin);
            try {Work(capacity,origin);var next=new (long,int)[capacity];for(var i=0;i<imageMaskCount;i++){Work(1,origin);next[i]=imageMasks[i];}imageMasks=next;ReleaseStorage(imageMaskStorage);imageMaskStorage=required;}
            catch {ReleaseStorage(required);throw;}
        }
        Work(1,origin);imageMasks[imageMaskCount++]=(number,generation);
    }

    internal void CheckImageResource(long number, int generation, long origin)
    {
        for (var i = 0; i < imageCount; i++)
        {
            Work(1, origin);
            if (images[i] == (number, generation)) return;
        }
        if ((long)imageCount+inlineImageCount >= Limits.MaxImageResources) throw Limit("MaxImageResources", origin);
    }

    internal void CheckInlineImageResource(long number,int generation,long position,long origin)
    {
        if(number<=0||generation<0||position<0)throw Malformed(origin);
        for(int i=0;i<inlineImageCount;i++)
        {Work(1,origin);if(inlineImages[i]==(number,generation,position))return;}
        if((long)imageCount+inlineImageCount>=Limits.MaxImageResources)throw Limit("MaxImageResources",origin);
    }
    internal void AdmitInlineImageResource(long number,int generation,long position,long origin)
    {
        CheckInlineImageResource(number,generation,position,origin);
        for(int i=0;i<inlineImageCount;i++)
        {Work(1,origin);if(inlineImages[i]==(number,generation,position))return;}
        if(inlineImageCount==inlineImages.Length)
        {
            int capacity=(int)Math.Min(Math.Min(Limits.MaxImageResources,System.Array.MaxLength),Math.Max(4L,2L*inlineImages.Length));
            long held=64L+24L*capacity;Storage(held,origin);
            try
            {
                Work(2L*capacity+inlineImageCount,origin);var next=new(long,int,long)[capacity];
                inlineImages.AsSpan(0,inlineImageCount).CopyTo(next);System.Array.Clear(inlineImages);
                long old=inlineImageStorage;inlineImages=next;inlineImageStorage=held;if(old!=0)ReleaseStorage(old);
            }
            catch{ReleaseStorage(held);throw;}
        }
        Work(1,origin);inlineImages[inlineImageCount++]=(number,generation,position);
    }

    internal void AdmitImage(long number, int generation, long origin)
    {
        CheckImageResource(number, generation, origin);
        for (var i = 0; i < imageCount; i++) { Work(1, origin); if (images[i] == (number, generation)) return; }
        if (imageCount == images.Length)
        {
            var capacity = (int)Math.Min(Math.Min(Limits.MaxImageResources, System.Array.MaxLength), Math.Max(4L, 2L * images.Length));
            if (capacity <= images.Length) throw Limit("MaxImageResources", origin);
            var required = (64L + 16L * capacity + 7) & ~7L;
            Storage(required, origin);
            (long Object, int Generation)[]? next = null;
            try
            {
                Work(capacity, origin); next = new (long, int)[capacity];
                for (var i = 0; i < imageCount; i++) { Work(1, origin); next[i] = images[i]; }
                Work(1, origin); next[imageCount] = (number, generation);
                var previous = imageStorage;
                images = next; next = null; imageStorage = required; imageCount++;
                ReleaseStorage(previous);
                return;
            }
            catch { next = null; ReleaseStorage(required); throw; }
        }
        Work(1, origin); images[imageCount++] = (number, generation);
    }
    internal PdfException Limit(string name, long? offset = null)
        => new("ResourceLimitExceeded", operation, name, "PDF-080", SecurityOrigin(offset));
    internal PdfException Malformed(long? offset = null)
        => new("MalformedInput", operation, featureId: "PDF-001", sourceOffset: SecurityOrigin(offset));
    internal PdfException Unsupported(long? offset = null)
        => new("UnsupportedFeature", operation, featureId: "PDF-001", sourceOffset: SecurityOrigin(offset));

    internal static PdfOpenOptions CopyOptions(PdfOpenOptions options, TimeSpan? maximumDeadline = null,
        bool sanitizationSource = false, bool sanitizationActions = false, bool sanitizationMetadata = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPasswordCodeUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxEncryptionDictionaryBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCryptFilters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPasswordHashRounds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxDecryptedBytesPerOperation);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeDecryptedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageCodecRecords);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageCodecDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageRowBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageCodecScratchBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTiffDirectories);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTiffBlocks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJbig2Segments);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJbig2Symbols);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJbig2SymbolPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJpxTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJpxTileParts);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJpxCodeBlocks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJpxPackets);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJpxLayers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJpxDecompositionLevels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxJpegScans);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxColorSpaces);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxColorComponents);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxColorSpaceDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxColorDataBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIccProfiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIccProfileBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIccTags);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIccCurveSamples);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIccTableEntries);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxColorantNameBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxColorantDefinitions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOutputIntents);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOutputIntentTextBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxXmpBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxXmpCharacters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxXmpDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxXmpNodes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxXmpAttributes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxNavigationNodes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxNavigationDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxNavigationTextBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormFields);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormWidgets);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormOptions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormTextBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormAppearanceBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormNodes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAnnotationsPerPage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAnnotationNodes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAnnotationPoints);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAnnotationTextBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAnnotationAppearanceBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAnnotationDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStructureElements);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStructureNodes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStructureDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStructureContentItems);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStructureTextBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStructureParentTreeEntries);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStructureInspectionIssues);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLinksPerPage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttachments);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttachmentEncodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttachmentAggregateEncodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttachmentDecodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttachmentAggregateBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeAttachmentDecodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttachmentCompressionRatio);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttachmentTextBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttachmentTreeDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPortfolioFields);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPortfolioValues);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOptionalContentGroups);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOptionalContentMemberships);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOptionalContentConfigurations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOptionalContentNodes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOptionalContentDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOptionalContentTextBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeImageDecodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPatterns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxShadings);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFunctions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxGradientStops);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPatternDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPatternInvocations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxMeshRecords);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFunctionSamples);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCalculatorProgramBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCalculatorInstructions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCalculatorStack);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCalculatorDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPatternDataBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTransparencyStates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTransparencyGroups);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxSoftMasks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTransparencyDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTransparencyInvocations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxScratchBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageEncodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageDimension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImagePixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageMarkers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageResources);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageMaskResources);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageDecodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFilterChainLength);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentOperatorsPerPage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCompatibilityDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCompatibilityOperands);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCompatibilityDiagnostics);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxGraphicsStateDepth);
        if (options.MaxGraphicsStateDepth > 64) throw new ArgumentOutOfRangeException(nameof(options.MaxGraphicsStateDepth));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentBytesPerStream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeContentBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPredictorRowBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxDocumentInfoBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxInputBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIndirectObjects);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxDirectNesting);
        if (options.MaxDirectNesting > 64)
            throw new ArgumentOutOfRangeException(nameof(options.MaxDirectNesting));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxReferenceTraversalDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTokenBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCollectionEntries);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAccountedStorageBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxWorkPerOperation);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeWork);
        if (options.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options.Deadline));
        return new()
        {
            // Credentials are prepared separately before taking source ownership.
            // Never retain caller-owned password memory in the reader limits.
            AllowRevision5 = options.AllowRevision5,
            MaxPasswordCodeUnits = options.MaxPasswordCodeUnits,
            MaxEncryptionDictionaryBytes = options.MaxEncryptionDictionaryBytes,
            MaxCryptFilters = options.MaxCryptFilters,
            MaxPasswordHashRounds = options.MaxPasswordHashRounds,
            MaxDecryptedBytesPerOperation = options.MaxDecryptedBytesPerOperation,
            MaxLifetimeDecryptedBytes = options.MaxLifetimeDecryptedBytes,
            MaxImageCodecRecords = options.MaxImageCodecRecords,
            MaxImageCodecDepth = options.MaxImageCodecDepth,
            MaxImageRowBytes = options.MaxImageRowBytes,
            MaxImageCodecScratchBytes = options.MaxImageCodecScratchBytes,
            MaxTiffDirectories = options.MaxTiffDirectories,
            MaxTiffBlocks = options.MaxTiffBlocks,
            MaxJbig2Segments = options.MaxJbig2Segments,
            MaxJbig2Symbols = options.MaxJbig2Symbols,
            MaxJbig2SymbolPixels = options.MaxJbig2SymbolPixels,
            MaxJpxTiles = options.MaxJpxTiles,
            MaxJpxTileParts = options.MaxJpxTileParts,
            MaxJpxCodeBlocks = options.MaxJpxCodeBlocks,
            MaxJpxPackets = options.MaxJpxPackets,
            MaxJpxLayers = options.MaxJpxLayers,
            MaxJpxDecompositionLevels = options.MaxJpxDecompositionLevels,
            MaxJpegScans = options.MaxJpegScans,
            MaxColorSpaces = options.MaxColorSpaces,
            MaxColorComponents = options.MaxColorComponents,
            MaxColorSpaceDepth = options.MaxColorSpaceDepth,
            MaxColorDataBytes = options.MaxColorDataBytes,
            MaxIccProfiles = options.MaxIccProfiles,
            MaxIccProfileBytes = options.MaxIccProfileBytes,
            MaxIccTags = options.MaxIccTags,
            MaxIccCurveSamples = options.MaxIccCurveSamples,
            MaxIccTableEntries = options.MaxIccTableEntries,
            MaxColorantNameBytes = options.MaxColorantNameBytes,
            MaxColorantDefinitions = options.MaxColorantDefinitions,
            MaxOutputIntents = options.MaxOutputIntents,
            MaxOutputIntentTextBytes = options.MaxOutputIntentTextBytes,
            MaxXmpBytes = options.MaxXmpBytes,
            MaxXmpCharacters = options.MaxXmpCharacters,
            MaxXmpDepth = options.MaxXmpDepth,
            MaxXmpNodes = options.MaxXmpNodes,
            MaxXmpAttributes = options.MaxXmpAttributes,
            MaxNavigationNodes = options.MaxNavigationNodes,
            MaxNavigationDepth = options.MaxNavigationDepth,
            MaxNavigationTextBytes = options.MaxNavigationTextBytes,
            MaxFormFields = options.MaxFormFields,
            MaxFormWidgets = options.MaxFormWidgets,
            MaxFormDepth = options.MaxFormDepth,
            MaxFormOptions = options.MaxFormOptions,
            MaxFormTextBytes = options.MaxFormTextBytes,
            MaxFormAppearanceBytes = options.MaxFormAppearanceBytes,
            MaxFormNodes = options.MaxFormNodes,
            MaxAnnotationsPerPage = options.MaxAnnotationsPerPage,
            MaxAnnotationNodes = options.MaxAnnotationNodes,
            MaxAnnotationPoints = options.MaxAnnotationPoints,
            MaxAnnotationTextBytes = options.MaxAnnotationTextBytes,
            MaxAnnotationAppearanceBytes = options.MaxAnnotationAppearanceBytes,
            MaxAnnotationDepth = options.MaxAnnotationDepth,
            MaxStructureElements = options.MaxStructureElements,
            MaxStructureNodes = options.MaxStructureNodes,
            MaxStructureDepth = options.MaxStructureDepth,
            MaxStructureContentItems = options.MaxStructureContentItems,
            MaxStructureTextBytes = options.MaxStructureTextBytes,
            MaxStructureParentTreeEntries = options.MaxStructureParentTreeEntries,
            MaxStructureInspectionIssues = options.MaxStructureInspectionIssues,
            MaxLinksPerPage = options.MaxLinksPerPage,
            MaxAttachments = options.MaxAttachments,
            MaxAttachmentEncodedBytes = options.MaxAttachmentEncodedBytes,
            MaxAttachmentAggregateEncodedBytes = options.MaxAttachmentAggregateEncodedBytes,
            MaxAttachmentDecodedBytes = options.MaxAttachmentDecodedBytes,
            MaxAttachmentAggregateBytes = options.MaxAttachmentAggregateBytes,
            MaxLifetimeAttachmentDecodedBytes = options.MaxLifetimeAttachmentDecodedBytes,
            MaxAttachmentCompressionRatio = options.MaxAttachmentCompressionRatio,
            MaxAttachmentTextBytes = options.MaxAttachmentTextBytes,
            MaxAttachmentTreeDepth = options.MaxAttachmentTreeDepth,
            MaxPortfolioFields = options.MaxPortfolioFields,
            MaxPortfolioValues = options.MaxPortfolioValues,
            MaxOptionalContentGroups = options.MaxOptionalContentGroups,
            MaxOptionalContentMemberships = options.MaxOptionalContentMemberships,
            MaxOptionalContentConfigurations = options.MaxOptionalContentConfigurations,
            MaxOptionalContentNodes = options.MaxOptionalContentNodes,
            MaxOptionalContentDepth = options.MaxOptionalContentDepth,
            MaxOptionalContentTextBytes = options.MaxOptionalContentTextBytes,
            MaxLifetimeImageDecodedBytes = options.MaxLifetimeImageDecodedBytes,
            MaxPatterns = options.MaxPatterns,
            MaxShadings = options.MaxShadings,
            MaxFunctions = options.MaxFunctions,
            MaxGradientStops = options.MaxGradientStops,
            MaxPatternDepth = options.MaxPatternDepth,
            MaxPatternInvocations = options.MaxPatternInvocations,
            MaxMeshRecords = options.MaxMeshRecords,
            MaxFunctionSamples = options.MaxFunctionSamples,
            MaxCalculatorProgramBytes = options.MaxCalculatorProgramBytes,
            MaxCalculatorInstructions = options.MaxCalculatorInstructions,
            MaxCalculatorStack = options.MaxCalculatorStack,
            MaxCalculatorDepth = options.MaxCalculatorDepth,
            MaxPatternDataBytes = options.MaxPatternDataBytes,
            MaxTransparencyStates = options.MaxTransparencyStates,
            MaxTransparencyGroups = options.MaxTransparencyGroups,
            MaxSoftMasks = options.MaxSoftMasks,
            MaxTransparencyDepth = options.MaxTransparencyDepth,
            MaxTransparencyInvocations = options.MaxTransparencyInvocations,
            ScratchFactory = options.ScratchFactory, AsyncScratchFactory = options.AsyncScratchFactory,
            MaxScratchBytes = options.MaxScratchBytes,
            MaxImageEncodedBytes = options.MaxImageEncodedBytes,
            MaxImageDimension = options.MaxImageDimension,
            MaxImagePixels = options.MaxImagePixels,
            MaxImageMarkers = options.MaxImageMarkers,
            MaxImageResources = options.MaxImageResources,
            MaxImageMaskResources = options.MaxImageMaskResources,
            MaxImageDecodedBytes = options.MaxImageDecodedBytes,
            MaxFilterChainLength = options.MaxFilterChainLength,
            MaxContentOperatorsPerPage = options.MaxContentOperatorsPerPage,
            MaxCompatibilityDepth = options.MaxCompatibilityDepth, MaxCompatibilityOperands = options.MaxCompatibilityOperands,
            MaxCompatibilityDiagnostics = options.MaxCompatibilityDiagnostics,
            MaxGraphicsStateDepth = options.MaxGraphicsStateDepth,
            MaxContentBytesPerStream = options.MaxContentBytesPerStream,
            MaxLifetimeContentBytes = options.MaxLifetimeContentBytes,
            MaxPredictorRowBytes = options.MaxPredictorRowBytes,
            MaxDocumentInfoBytes = options.MaxDocumentInfoBytes,
            LeaveOpen = options.LeaveOpen, SanitizationSource = sanitizationSource || options.SanitizationSource,
            SanitizationActions = sanitizationActions || options.SanitizationActions,
            SanitizationMetadata = sanitizationMetadata || options.SanitizationMetadata,
            MaxInputBytes = options.MaxInputBytes,
            MaxIndirectObjects = options.MaxIndirectObjects, MaxPages = options.MaxPages,
            MaxDirectNesting = options.MaxDirectNesting, MaxReferenceTraversalDepth = options.MaxReferenceTraversalDepth,
            MaxTokenBytes = options.MaxTokenBytes, MaxCollectionEntries = options.MaxCollectionEntries,
            MaxAccountedStorageBytes = options.MaxAccountedStorageBytes,
            MaxWorkPerOperation = options.MaxWorkPerOperation, MaxLifetimeWork = options.MaxLifetimeWork,
            Deadline = maximumDeadline is { } maximum && maximum < options.Deadline ? maximum : options.Deadline
        };
    }
}
