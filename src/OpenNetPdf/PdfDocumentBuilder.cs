using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder : IDisposable
{
    private const long BuilderStorage = 4_096;
    private const long PageStorage = 512;
    private long WriterStorage => 16_384 + (ScaleObjectCount == 0 ? 0 : 4096) + (stampedPageCount == 0 ? 0 : 8192) + (geometryPageCount == 0 ? 0 : 3L * GeometryFormatCapacity);
    private readonly PdfBuildOptions options;
    private long lifetimeWork = 2;
    private long liveStorage = BuilderStorage;
    private abstract record DrawingSurface
    {
        internal PageContent? Content;
        internal PageFont? Fonts;
        internal PageImage? Images;
        internal bool UsesTransparency;
        internal bool UsesOptionalContent;
        internal DefaultColorMap? DefaultColors;
        internal long ShapedStampCommands;
        internal int OptionalContentDepth;
    }
    private sealed record Page(int Width, int Height) : DrawingSurface { public int Index { get; set; } = -1; public PageScale Scale { get; set; } = PageScale.Identity; public bool HasScale => !Scale.IsIdentity; public bool HasFrame => HasScale || Stamps is not null; public TextStamp? Stamps, LastStamp; public TransparencyState? StampTransparency; public int StampCount; public PdfPageGeometry? Geometry { get; set; } public CopiedPdfPage? Copied { get; set; } public PdfBlendingColorSpace BlendingColorSpace = PdfBlendingColorSpace.DeviceRgb; internal ColorSpaceDefinition? BlendingColorSpaceHandle; internal long EditGeneration; internal AnnotationSlot[] AnnotationOrder = []; }
    private Page[] pages = [];
    private int pageCount;
    private PdfDocumentInfo? documentInfo;
    private long documentInfoStorage;
    private bool disposed;
    private int operationActive;

    private PdfDocumentBuilder(PdfBuildOptions options) => this.options = options;

    public static PdfDocumentBuilder Create(PdfBuildOptions? options = null)
    {
        options ??= new PdfBuildOptions();
        ValidateBuildOptions(options);
        RequireCapacity(options.MaxIndirectObjects, 2, "MaxIndirectObjects", "Create");
        RequireCapacity(options.MaxAccountedStorageBytes, BuilderStorage, "MaxAccountedStorageBytes", "Create");
        RequireCapacity(options.MaxWorkPerOperation, 2, "MaxWorkPerOperation", "Create");
        RequireCapacity(options.MaxLifetimeWork, 2, "MaxLifetimeWork", "Create");
        return new PdfDocumentBuilder(new PdfBuildOptions
        {
            MaxImageEncodedBytes = options.MaxImageEncodedBytes,
            MaxImageDimension = options.MaxImageDimension,
            MaxImagePixels = options.MaxImagePixels,
            MaxImageDecodedBytes = options.MaxImageDecodedBytes,
            MaxImageMarkers = options.MaxImageMarkers,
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
            MaxContentEditElements = options.MaxContentEditElements,
            MaxContentEditFormDepth = options.MaxContentEditFormDepth,
            MaxContentEditInvocations = options.MaxContentEditInvocations,
            MaxContentEditPathSegments = options.MaxContentEditPathSegments,
            MaxContentEditReplacementBytes = options.MaxContentEditReplacementBytes,
            MaxPatterns = options.MaxPatterns,
            MaxShadings = options.MaxShadings,
            MaxFunctions = options.MaxFunctions,
            MaxGradientStops = options.MaxGradientStops,
            MaxPatternDepth = options.MaxPatternDepth,
            MaxPatternInvocations = options.MaxPatternInvocations,
            MaxMeshRecords = options.MaxMeshRecords,
            MaxFunctionSamples = options.MaxFunctionSamples,
            MaxPatternDataBytes = options.MaxPatternDataBytes,
            MaxTransparencyStates = options.MaxTransparencyStates,
            MaxTransparencyGroups = options.MaxTransparencyGroups,
            MaxSoftMasks = options.MaxSoftMasks,
            MaxTransparencyDepth = options.MaxTransparencyDepth,
            MaxTransparencyInvocations = options.MaxTransparencyInvocations,
            MaxImages = options.MaxImages,
            MaxLifetimeImageDecodedBytes = options.MaxLifetimeImageDecodedBytes,
            MaxFonts = options.MaxFonts,
            MaxStampsPerPage = options.MaxStampsPerPage,
            MaxTextCodeUnitsPerRun = options.MaxTextCodeUnitsPerRun,
            MaxLifetimeTextCodeUnits = options.MaxLifetimeTextCodeUnits,
            MaxContentCommandsPerPage = options.MaxContentCommandsPerPage,
            MaxGraphicsStateDepth = options.MaxGraphicsStateDepth,
            MaxContentBytesPerStream = options.MaxContentBytesPerStream,
            MaxLifetimeContentBytes = options.MaxLifetimeContentBytes,
            MaxDocumentInfoBytes = options.MaxDocumentInfoBytes,
            MaxPages = options.MaxPages,
            MaxIndirectObjects = options.MaxIndirectObjects,
            MaxAccountedStorageBytes = options.MaxAccountedStorageBytes,
            MaxWorkPerOperation = options.MaxWorkPerOperation,
            DeferDirectShadingGeometryValidation = options.DeferDirectShadingGeometryValidation,
            MaxLifetimeWork = options.MaxLifetimeWork,
            Deadline = options.Deadline
        });
    }

    public PdfPageBuilder AddPage(PdfPageSize size)
    {
        EnterOperation(access: AuthorizationAccess.Assembly);
        var started = Stopwatch.GetTimestamp();
        long work = 0;
        try
        {
            ThrowIfDisposed();
            CheckBoundary(default, started, options.Deadline, "AddPage");
            ChargeWork(1, ref work, "AddPage");
            ArgumentNullException.ThrowIfNull(size);
            ValidateDimension(size.Width, nameof(size.Width));
            ValidateDimension(size.Height, nameof(size.Height));
            var nextCount = checked(pageCount + 1);
            RequireCapacity(options.MaxPages, nextCount, "MaxPages", "AddPage");
            RequireCapacity(options.MaxIndirectObjects, 2L + nextCount + (documentInfo is null ? 0 : 1) + (contentPageCount + usedFontObjectCount + usedImageObjectCount) + copiedObjectCount + ScaleObjectCount, "MaxIndirectObjects", "AddPage");
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage,
                PageStorage, "MaxAccountedStorageBytes", "AddPage");
            ChargeWork(1, ref work, "AddPage");
            liveStorage += PageStorage;
            long candidateArrayStorage = 0;
            try
            {
                var nextPages = pages;
                if (nextCount > pages.Length)
                {
                    var capacity = (int)Math.Min(int.MaxValue, Math.Max(1L, 2L * pages.Length));
                    var neededArrayStorage = ImportArrayStorage(capacity, 8);
                    RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, neededArrayStorage, "MaxAccountedStorageBytes", "AddPage");
                    liveStorage += neededArrayStorage;
                    candidateArrayStorage = neededArrayStorage;
                    nextPages = new Page[capacity];
                    for (var i = 0; i < pageCount; i++)
                    {
                        CheckBoundary(default, started, options.Deadline, "AddPage");
                        ChargeWork(1, ref work, "AddPage");
                        nextPages[i] = pages[i];
                    }
                }
                var page = new Page((int)size.Width, (int)size.Height) { Index = pageCount };
                var handle = new PdfPageBuilder(this, page);
                nextPages[pageCount] = page;
                if (candidateArrayStorage != 0)
                {
                    liveStorage -= pageInventoryStorage;
                    pageInventoryStorage = candidateArrayStorage;
                    candidateArrayStorage = 0;
                }
                pages = nextPages;
                pageCount = nextCount;
                InvalidateStructureAuthoringClaim();
                return handle;
            }
            catch { liveStorage -= PageStorage + candidateArrayStorage; throw; }
        }
        finally { ExitOperation(); }
    }

    public void SetDocumentInfo(PdfDocumentInfo? info, CancellationToken cancellationToken = default)
    {
        EnterOperation(access: AuthorizationAccess.General);
        var started = Stopwatch.GetTimestamp();
        long work = 0;
        try
        {
            ThrowIfDisposed();
            CheckBoundary(cancellationToken, started, options.Deadline, "SetDocumentInfo");
            ChargeWork(1, ref work, "SetDocumentInfo");
            var title = info?.Title; var author = info?.Author; var subject = info?.Subject;
            var keywords = info?.Keywords; var creator = info?.Creator; var producer = info?.Producer;
            long bytes = 0;
            long retained = info is null ? 0 : 256;
            Validate(title); Validate(author); Validate(subject); Validate(keywords); Validate(creator); Validate(producer);
            ValidateDate(info?.CreationDate);
            ValidateDate(info?.ModificationDate);
            void ValidateDate(string? date)
            {
                if (date is null) return;
                if (!AttachmentMetadataData.ValidDate(date, amount => ChargeWork(amount, ref work, "SetDocumentInfo")))
                    throw new ArgumentException("Invalid PDF date.", nameof(info));
                bytes += date.Length;
                retained += 128L + 2L * date.Length;
            }
            if (bytes > options.MaxDocumentInfoBytes)
                throw new PdfException("ResourceLimitExceeded", "SetDocumentInfo", "MaxDocumentInfoBytes", "PDF-080");
            RequireCapacity(options.MaxIndirectObjects, 2L + pageCount + (info is null ? 0 : 1) + (contentPageCount + usedFontObjectCount + usedImageObjectCount) + copiedObjectCount + ScaleObjectCount, "MaxIndirectObjects", "SetDocumentInfo");
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, retained, "MaxAccountedStorageBytes", "SetDocumentInfo");
            liveStorage += retained;
            PdfDocumentInfo? next;
            try
            {
                next = info is null ? null : new PdfDocumentInfo
                { Title = title, Author = author, Subject = subject, Keywords = keywords, Creator = creator, Producer = producer,
                  CreationDate = info?.CreationDate, ModificationDate = info?.ModificationDate };
            }
            catch { liveStorage -= retained; throw; }
            documentInfo = next;
            liveStorage -= documentInfoStorage;
            documentInfoStorage = retained;

            void Validate(string? value)
            {
                if (value is null) return;
                for (var i = 0; i < value.Length; i++)
                {
                    CheckBoundary(cancellationToken, started, options.Deadline, "SetDocumentInfo");
                    ChargeWork(1, ref work, "SetDocumentInfo");
                    if (char.IsHighSurrogate(value[i]))
                    {
                        if (++i >= value.Length)
                            throw new ArgumentException("Invalid UTF-16 document information.", nameof(info));
                        CheckBoundary(cancellationToken, started, options.Deadline, "SetDocumentInfo");
                        ChargeWork(1, ref work, "SetDocumentInfo");
                        if (!char.IsLowSurrogate(value[i]))
                            throw new ArgumentException("Invalid UTF-16 document information.", nameof(info));
                    }
                    else if (char.IsLowSurrogate(value[i]))
                        throw new ArgumentException("Invalid UTF-16 document information.", nameof(info));
                }
                bytes = checked(bytes + 2 + 2L * value.Length);
                retained = checked(retained + 128 + 2L * value.Length);
            }
        }
        finally { ExitOperation(); }
    }

    public PdfSaveReport Save(Stream destination, PdfSaveOptions? options = null,
        CancellationToken cancellationToken = default)
        => SaveCore(destination, options, cancellationToken);

    private PdfSaveReport SaveCore(Stream destination, PdfSaveOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        options ??= new PdfSaveOptions();
        if (options.ContentCompression is not PdfContentCompression.None and not PdfContentCompression.Flate)
            throw new ArgumentOutOfRangeException(nameof(options.ContentCompression));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxOutputBytes);
        if (options.Deadline <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options.Deadline));
        var outputLimit = options.MaxOutputBytes;
        var deadline = options.Deadline;
        var leaveOpen = options.LeaveOpen;
        var compression = options.ContentCompression;
        var imageCompression = options.ImageCompression;
        var cleartextOutput = options.CleartextOutput;
        ValidateCleartextOutputPolicy(cleartextOutput);
        var optimization=OptimizationSettings.Snapshot(options.Optimization,"Save");
        var lossy=LossyImageSettings.Snapshot(options.LossyImages);
        var combinedOptimization=OptimizationSettings.Combine(optimization,lossy);
        var linearization = PdfLinearizationSettings.Snapshot(options.Linearization, asynchronous: false);
        var encryptionOptions=options.Encryption;
        var encryption=EncryptionSettings.Snapshot(encryptionOptions,cleartextOutput);
        if (imageCompression is not PdfContentCompression.None and not PdfContentCompression.Flate) throw new ArgumentOutOfRangeException(nameof(options.ImageCompression));
        EnterOperation(access: AuthorizationAccess.Facts);
        saveOptimization=combinedOptimization;saveLosslessRequested=optimization is not null;saveLossyImages=lossy;
        saveLinearization = linearization;
        var started = Stopwatch.GetTimestamp();
        Exception? primaryError = null;
        var cleanupFailed = false;
        var storageReserved = false;
        long offsetStorage = 0;
        long contentStorage = 0;
        long fontStorage = 0;
        SavedFont[]? fontInventory = null;
        long imageStorage = 0;
        long copiedScratch = 0;
        CopiedEmitFrame[]? copiedFrames = null;
        SavedImage[]? imageInventory = null;
        var savedPageCount = 0;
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
        var originalDestination = destination;
        Exception? encryptionCleanupError=null;
        long securityStorage=0;
        var ownsDestination=encryption is null;
        long bytesWritten = 0;
        long work = 0;
        Span<char> formatted = stackalloc char[FormattingCapacity];
        Span<char> commandText = stackalloc char[256];
        bool clearSaveScratch=false;
        try
        {
            ThrowIfDisposed();
            CheckBoundary(cancellationToken, started, deadline, "Save");
            ChargeWork(1, ref work, "Save");
            if(encryption is { } selected)
            {
                // Fund fixed callback/accounting state before constructing it.
                SecurityReserve(1024);securityStorage=1024;FontCharge(128);
                var accounting=new PdfSecurityWork(FontCharge,SecurityReserve,SecurityRelease,
                    ()=>CheckBoundary(cancellationToken,started,deadline,"Save"),name=>Limit(name,"Save"));
                saveEncryption=PdfEncryptionContext.Prepare(encryptionOptions!,selected,accounting,"Save");
                ownsDestination=true;
                saveEncryptionAuthorization=PrepareEncryptionAuthorization(selected,encryptionOptions!.OwnerPassword is not null,saveEncryption,"Save");
                saveEncryption.GenerateDescriptor(saveEncryptionAuthorization.RawPermissions);
            }
            else securityInfo=CreatePdfCleartextSaveInfo(cleartextOutput,"Save",amount=>{
                SecurityReserve(amount);securityStorage+=amount;
            });
            if (!destination.CanWrite)
                throw new ArgumentException("Destination must be writable.", nameof(destination));
            if (destination.CanSeek && (destination.Position != 0 || destination.Length != 0))
                throw new ArgumentException("Destination must be empty at position zero.", nameof(destination));
            if (pageCount == 0) throw Unsupported("Save");
            savedPageCount = pageCount;
            var minimalBlankSave = saveLinearization is null && saveEncryption is null && redactionParent is null
                && pageCount == 1 && documentInfo is null && contentPageCount == 0 && copiedBatches is null
                && ScaleObjectCount == 0 && outputIntents is null && xmpPacket is null && !HasNavigation
                && attachments is null && portfolio is null && optionalContent is null && !HasTransparency
                && pages[0].DefaultColors is null && pages[0].Content is null
                && pages[0].Images is null && pages[0].Stamps is null && pages[0].Geometry is null;
            if (linearization is not null)
            {
                if (linearization.Storage < 512) throw Limit("MaxLinearizationAccountedStorageBytes", "Save");
                SecurityReserve(512); linearizationStorage = 512;
                linearizationBudget = new(linearization, "Save", FontCharge, SecurityReserve, SecurityRelease,
                    () => CheckBoundary(cancellationToken, started, deadline, "Save"), cancellationToken);
                RequireLinearizationProfile(linearizationBudget);
            }
            if(saveEncryption is not null || redactionParent is not null)
            {
                FontCharge(checked(2L*(FormattingCapacity+256)));
                clearSaveScratch=true;
            }
            var contentPages = minimalBlankSave ? 0 : savedOrdinaryContentPages;
            if (!minimalBlankSave)
            {
                PreparePatternSaveInventory(FontCharge, "Save");
                AuditRedactionSaveInventory();
                PrepareOptimizationBaseline(FontCharge,compression,imageCompression,outputLimit,cancellationToken,started,deadline,ref work,"Save",linearizationBudget);
                PrepareOptimizationResourceUse(FontCharge,"Save",cancellationToken,started,deadline);
                contentPages = savedOrdinaryContentPages;
                for (var i = 0; i < pageCount; i++)
                {
                    CheckBoundary(cancellationToken, started, deadline, "Save");
                    ChargeContentWork(1, ref work, "Save");
                    if (pages[i].Content is not { } content) continue;
                    if (pages[i].Stamps is not null) ValidateLayerBoundary(pages[i], "Save");
                    if (content.HasPath || content.Depth != 0) throw new InvalidOperationException("An unfinished path or graphics state cannot be saved.");
                }
                PrepareTransparencySave(checked((int)(3L + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects + ScaleObjectCount + PatternScopeObjectCount)), compression, outputLimit, cancellationToken, started, deadline, ref work, "Save");
                PrepareSubsets(cancellationToken, started, deadline, ref work, "Save");
                PreparePageScaleSave(FontCharge, "Save");
            }
            if (usedFontCount != 0)
            {
                CheckBoundary(cancellationToken, started, deadline, "Save");
                RequireCapacity(this.options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects + ScaleObjectCount, "MaxIndirectObjects", "Save");
                var required = 8192 + ArrayStorage(usedFontCount, 16);
                RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, required, "MaxAccountedStorageBytes", "Save");
                liveStorage += required; fontStorage = required;
                ChargeContentWork(usedFontCount, ref work, "Save");
                fontInventory = new SavedFont[usedFontCount];
                var firstFontObject = 3 + pageCount + (documentInfo is null ? 0 : 1) + contentPages;
                for (var use = usedFonts; use is not null; use = use.Next)
                {
                    CheckBoundary(cancellationToken, started, deadline, "Save"); ChargeContentWork(1, ref work, "Save");
                    if (use.Id == 0) continue;
                    fontInventory[use.Id - 1] = new SavedFont(use, firstFontObject);
                    firstFontObject += FontObjectCount(use.Font);
                }
            }
            if (usedImageCount != 0)
            {
                CheckBoundary(cancellationToken, started, deadline, "Save");
                RequireCapacity(this.options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects + ScaleObjectCount, "MaxIndirectObjects", "Save");
                var required = 8192 + ArrayStorage(usedImageCount, 48);
                RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, required, "MaxAccountedStorageBytes", "Save");
                liveStorage += required; imageStorage = required;
                ChargeContentWork(usedImageCount, ref work, "Save");
                imageInventory = new SavedImage[usedImageCount];
                var firstImageObject = 3 + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount;
                for (var use = usedImages; use is not null; use = use.Next)
                {
                    CheckBoundary(cancellationToken, started, deadline, "Save"); ChargeContentWork(1, ref work, "Save");
                    if (use.Id == 0) continue;
                    imageInventory[use.Id - 1] = PrepareImage(new SavedImage(use, firstImageObject), imageCompression, FontCharge);
                    firstImageObject += use.Image.ObjectCount;
                }
            }
            if (!minimalBlankSave && contentPages != 0)
            {
                RequireCapacity(this.options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects + ScaleObjectCount, "MaxIndirectObjects", "Save");
                if (ContentScratch > this.options.MaxAccountedStorageBytes - liveStorage) throw ContentLimit("MaxAccountedStorageBytes", "Save");
                liveStorage += ContentScratch;
                contentStorage = ContentScratch;
                for (var i = 0; i < pageCount; i++)
                {
                    CheckBoundary(cancellationToken, started, deadline, "Save");
                    ChargeContentWork(1, ref work, "Save");
                    if (UsePatternPageScope(pages[i]) || pages[i].Content is not { } content) continue;
                    if (compression == PdfContentCompression.Flate)
                    {
                        var encoded = EncodeContent(content, null, outputLimit, ref work, cancellationToken, started, deadline);
                        content.Bytes = encoded.Bytes; content.EncodedTrailer = encoded.Trailer;
                        continue;
                    }
                    long length = 0;
                    for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
                    for (var j = 0; j < chunk.Count; j++)
                    {
                        CheckBoundary(cancellationToken, started, deadline, "Save");
                        ChargeContentWork(1, ref work, "Save");
                        if (chunk.Commands[j].Operator is VectorOperator.Text or VectorOperator.Paragraph)
                        {
                            EmitTextCommand(chunk.Commands[j], CountText, ref work);
                            continue;
                        }
                        if (chunk.Commands[j].Operator == VectorOperator.Image)
                        {
                            EmitImageCommand(chunk.Commands[j], CountText, ref work);
                            continue;
                        }
                        var expected = CommandLength(chunk.Commands[j], ref work);
                        ChargeContentWork(expected, ref work, "Save");
                        var count = FormatCommand(chunk.Commands[j], commandText);
                        if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                        length = checked(length + count);
                    }
                    void CountText(ReadOnlySpan<char> fragment)
                    {
                        CheckBoundary(cancellationToken, started, deadline, "Save"); ChargeContentWork(fragment.Length, ref work, "Save");
                        length = checked(length + fragment.Length);
                        if (length > this.options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "Save");
                    }
                    if (length > this.options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "Save");
                    if (length > this.options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "Save");
                    lifetimeContentBytes += length;
                    content.Bytes = length;
                }
            }
            RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage,
                WriterStorage, "MaxAccountedStorageBytes", "Save");
            liveStorage += WriterStorage;
            storageReserved = true;
            if (copiedBatches is not null || PatternScopeObjectCount != 0)
            {
                var neededCopiedScratch = ImportArrayStorage(CopiedEmitFrameCapacity, 64);
                RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, neededCopiedScratch, "MaxAccountedStorageBytes", "Save");
                liveStorage += neededCopiedScratch; copiedScratch = neededCopiedScratch;
                ChargeContentWork(CopiedEmitFrameCapacity, ref work, "Save");
                copiedFrames = new CopiedEmitFrame[CopiedEmitFrameCapacity];
            }
            long[]? offsets = null;
            if (!minimalBlankSave)
            {
                var count = 3L + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects + ScaleObjectCount + PatternScopeObjectCount + transparencyObjectCount;
                if(saveEncryption is not null)
                {
                    if(count>=int.MaxValue)throw Unsupported("Save");
                    saveEncryptionObject=(int)count;count++;
                    RequireCapacity(this.options.MaxIndirectObjects,count-1,"MaxIndirectObjects","Save");
                }
                if (count > int.MaxValue) throw Unsupported("Save");
                var required = checked(32 + 8 * count);
                RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage,
                    required, "MaxAccountedStorageBytes", "Save");
                liveStorage += required;
                offsetStorage = required;
                offsets = new long[(int)count];
            }

            void Write(ReadOnlySpan<char> text, int visits = 0)
            {
                CheckBoundary(cancellationToken, started, deadline, "Save");
                RequireCapacity((destination is PdfLinearizationSpool ? uint.MaxValue : outputLimit) - bytesWritten, text.Length, "MaxOutputBytes", "Save");
                ChargeWork(text.Length + visits, ref work, "Save");
                bool clearConversion=saveEncryption is not null || redactionParent is not null;
                if(clearConversion)ChargeWork(256,ref work,"Save");
                Span<byte> buffer = stackalloc byte[256];
                try
                {
                while (!text.IsEmpty)
                {
                    CheckBoundary(cancellationToken, started, deadline, "Save");
                    var slice = text[..Math.Min(text.Length, buffer.Length)];
                    var count = Encoding.ASCII.GetBytes(slice, buffer);
                    if (count != slice.Length) throw new InvalidOperationException("Invalid writer fragment.");
                    destination.Write(buffer[..count]);
                    bytesWritten = checked(bytesWritten + count);
                    text = text[slice.Length..];
                }
                }
                finally{if(clearConversion)System.Security.Cryptography.CryptographicOperations.ZeroMemory(buffer);}
            }

            void RawFont(ReadOnlySpan<byte> fragment)
            {
                CheckBoundary(cancellationToken, started, deadline, "Save");
                RequireCapacity((destination is PdfLinearizationSpool ? uint.MaxValue : outputLimit) - bytesWritten, fragment.Length, "MaxOutputBytes", "Save");
                FontCharge(fragment.Length);
                if (fragment.Length > this.options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "Save");
                lifetimeContentBytes += fragment.Length;
                destination.Write(fragment); bytesWritten += fragment.Length;
            }
            void FontText(ReadOnlySpan<char> fragment) => Write(fragment);
            void RawCompressedImage(ReadOnlySpan<byte> fragment)
            {
                CheckBoundary(cancellationToken, started, deadline, "Save");
                RequireCapacity((destination is PdfLinearizationSpool ? uint.MaxValue : outputLimit) - bytesWritten, fragment.Length, "MaxOutputBytes", "Save");
                FontCharge(fragment.Length);
                destination.Write(fragment); bytesWritten += fragment.Length;
            }
            void FontCharge(long amount)
            {
                CheckBoundary(cancellationToken,started,deadline,"Save");
                if(saveEncryptionCompressionContext is { } codec)codec.Charge(amount);
                else ChargeContentWork(amount,ref work,"Save");
            }
            void SecurityReserve(long amount)
            {
                RequireCapacity(this.options.MaxAccountedStorageBytes-liveStorage,amount,"MaxAccountedStorageBytes","Save");
                liveStorage+=amount;
            }
            void SecurityRelease(long amount){liveStorage-=amount;}
            optimizationReport=StageOptimization(fontInventory,imageInventory,offsets?.Length??4,FontCharge,"Save",cancellationToken,started,deadline);
            lossyReport=saveLossyReport;
            if(saveEncryption is not null){saveEncryptionPlaintext=false;saveEncryptionCounting=true;}
            if (fontInventory is not null)
            {
                long counted = 0;
                void CountFontText(ReadOnlySpan<char> fragment) { FontCharge(fragment.Length); counted += fragment.Length; }
                void CountFontRaw(ReadOnlySpan<byte> fragment)
                {
                    FontCharge(fragment.Length);
                    if (fragment.Length > this.options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "Save");
                    lifetimeContentBytes += fragment.Length; counted += fragment.Length;
                }
                foreach (var entry in fontInventory)
                {
                    FontCharge(1);
                    if ((FindSubset(entry.Use.Font)?.Bytes.Length ?? entry.Use.Font.Length) > this.options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "Save");
                    EmitFontObjects(entry, null, () => counted, CountFontText, CountFontRaw, FontCharge);
                }
            }
            if (imageInventory is not null)
            {
                long counted = 0;
                var compressedPlane = false;
                void CountImageText(ReadOnlySpan<char> fragment) { FontCharge(fragment.Length); counted += fragment.Length; }
                void CountImageRaw(ReadOnlySpan<byte> fragment)
                {
                    FontCharge(fragment.Length);
                    if (!compressedPlane)
                    {
                        if (fragment.Length > this.options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "Save");
                        lifetimeContentBytes += fragment.Length;
                    }
                    counted += fragment.Length;
                }
                foreach (var entry in imageInventory)
                {
                    FontCharge(1);
                    compressedPlane = entry.Compressed;
                    EmitImageObject(entry, null, () => counted, CountImageText, CountImageRaw, FontCharge);
                }
            }
            if (!minimalBlankSave)
            {
                PreflightTransparencyResources(fontInventory, imageInventory, checked(3 + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount + usedImageObjectCount), copiedFrames, compression, FontCharge, "Save");
                PreflightPatternPageScopeObjects(fontInventory, imageInventory, compression, copiedFrames!, FontCharge, "Save");
                PreflightCatalogOutputIntents(copiedFrames, FontCharge);
                PreflightNavigationObjects(copiedFrames ?? [], FontCharge, "Save");
                PreflightAttachmentObjects(FontCharge, "Save");
                PreflightPortfolioObject(FontCharge, "Save");
                PreflightOptionalContentObjects(FontCharge, "Save");
            }
            if(saveEncryption is { } protectedOutput)
            {
                RequireCapacity(outputLimit,CountEncryptionDescriptor(FontCharge),"MaxOutputBytes","Save");
                if(documentInfo is { } info)
                {
                    MeasureInfo(info.Title);MeasureInfo(info.Author);MeasureInfo(info.Subject);
                    MeasureInfo(info.Keywords);MeasureInfo(info.Creator);MeasureInfo(info.Producer);
                    MeasureInfo(info.CreationDate, true); MeasureInfo(info.ModificationDate, true);
                }
                for(int page=0;page<pageCount;page++)
                {
                    FontCharge(1);
                    if(!UsePatternPageScope(pages[page])&&pages[page].Content is { } content)
                        protectedOutput.MeasureValue(content.Bytes,true);
                }
                saveEncryptionCounting=false;
                void MeasureInfo(string? text, bool ascii = false)
                {if(text is not null){protectedOutput.Work(8);protectedOutput.MeasureValue(ascii ? text.Length : checked(2L+2L*text.Length),false);}}
            }
            if (linearizationBudget is not null)
            {
                RequireLinearizationProfile(linearizationBudget);
                linearizationSpool = PdfLinearizationSpool.Create(linearizationBudget, originalDestination);
                linearizationBudget.Reserve(64);
                try { linearizationCapture = new(this, linearizationBudget, linearizationSpool, offsets!.Length, pageCount); }
                finally { linearizationBudget.Release(64); }
                BindLinearizationProtection(linearizationCapture, counting: false);
                saveLinearizationCapture = linearizationCapture;
                destination = linearizationSpool;
            }
            if (minimalBlankSave)
            {
                Write("%PDF-1.7\n");
                var catalogOffset = bytesWritten;
                Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R", 1);
                var intentStart = bytesWritten; EmitCatalogOutputIntents(FontText, FontCharge, copiedFrames);
                if (bytesWritten - intentStart != outputIntentCatalogBytes) throw new InvalidOperationException("Output intent catalog inventory mismatch.");
                EmitCatalogXmpMetadata(FontText, FontCharge);
                EmitNavigationCatalog(FontText, FontCharge);
                EmitPortfolioCatalog(FontText, FontCharge);
                EmitOptionalContentCatalog(FontText, FontCharge);
                Write(" >>\nendobj\n");
                var pagesOffset = bytesWritten;
                Write("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n", 1);
                var pageOffset = bytesWritten;
                var length = Append(formatted, 0, "3 0 obj\n<< /Type /Page /Parent 2 0 R ");
                length = AppendPageGeometry(formatted, length, pages[0], FontCharge);
                length = Append(formatted, length, " /Resources << >> >>\nendobj\n");
                Write(formatted[..length], 1);
                var xrefOffset = bytesWritten;
                Write("xref\n0 4\n");
                Write(formatted[..FormatOptimizationOffset(formatted,0,0)],1);
                length = AppendNumber(formatted, 0, catalogOffset, "D10");
                length = Append(formatted, length, " 00000 n \n");
                Write(formatted[..length], 1);
                length = AppendNumber(formatted, 0, pagesOffset, "D10");
                length = Append(formatted, length, " 00000 n \n");
                Write(formatted[..length], 1);
                length = AppendNumber(formatted, 0, pageOffset, "D10");
                length = Append(formatted, length, " 00000 n \n");
                Write(formatted[..length], 1);
                length = Append(formatted, 0, "trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n");
                length = AppendNumber(formatted, length, xrefOffset);
                length = Append(formatted, length, "\n%%EOF\n");
                Write(formatted[..length], 1);
            }
            else
            {
                EmitPreparedSaveDocument(destination, linearizationSpool is null ? outputLimit : uint.MaxValue, compression, contentPages,
                    fontInventory, imageInventory, offsets!, copiedFrames, () => bytesWritten,
                    amount => bytesWritten += amount, FontText, RawFont, RawCompressedImage, FontCharge,
                    cancellationToken, started, deadline, ref work, "Save");
            }
            if (linearizationCapture is not null)
            {
                DescribeLinearizationObjects(linearizationCapture);
                var planned = PlanLinearizationLayout(linearizationCapture, asynchronous: false);
                if (!planned.IsCompleted) throw new InvalidOperationException("Synchronous linearization staging suspended.");
                linearizationLayout = planned.GetAwaiter().GetResult();
                CompleteLinearizationCensus(linearizationLayout, ref optimizationReport, ref lossyReport);
                RequireCapacity(this.options.MaxIndirectObjects, linearizationLayout.Numbers.Length + 2L, "MaxIndirectObjects", "Save");
                RequireCapacity(outputLimit, linearizationLayout.FileLength, "MaxOutputBytes", "Save");
                linearizationSpool!.Flush();
                PreflightLinearizationScratch(linearizationSpool, linearizationBudget!);
                bool external = linearizationSpool.UsedExternalScratch;
                saveLinearizationCapture = null;
                destination = originalDestination; bytesWritten = 0;
                EmitLinearizedDocument(linearizationLayout, RawCompressedImage);
                if (bytesWritten != linearizationLayout.FileLength) throw new InvalidOperationException("Linearized output extent mismatch.");
                linearizationSpool.CloseWithPrimary(null); linearizationSpool = null;
                linearizationReport = LinearizationReport(linearizationLayout, external);
            }
            CheckBoundary(cancellationToken, started, deadline, "Save");
            destination.Flush();
            encryptedInfo=CreateEncryptedSaveInfo();
        }
        catch (Exception error)
        {
            primaryError = error;
            throw;
        }
        finally
        {
            try { linearizationSpool?.CloseWithPrimary(primaryError); }
            catch (Exception error) { encryptionCleanupError ??= error; }
            finally
            {
                linearizationLayout?.Dispose(); linearizationCapture?.Dispose();
                destination = originalDestination;
                liveStorage -= linearizationStorage;
                saveLinearization = null; saveLinearizationCapture = null; saveLinearizationDryRun = false; saveLinearizationBaseline = null;
            }
            if(clearSaveScratch)
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(formatted));
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(commandText));
            }
            try{saveEncryption?.Dispose();}
            catch(Exception error)
            {
                if(primaryError is not null)
                {try{primaryError.Data["PdfLibrary.CleanupFailed"]=true;}catch(Exception){}}
                else encryptionCleanupError=error;
            }
            finally
            {
                saveEncryption=null;saveEncryptionAuthorization=null;saveEncryptionObject=0;
                saveEncryptionPlaintext=true;saveEncryptionCounting=false;saveEncryptionStreamDepth=0;
                saveEncryptionCompressionContext=null;
            }
            copiedFrames = null;
            liveStorage-=securityStorage;
            if (copiedScratch != 0) liveStorage -= copiedScratch;
            if (storageReserved) liveStorage -= WriterStorage;
            liveStorage -= offsetStorage;
            liveStorage -= contentStorage;
            imageInventory = null;
            liveStorage -= imageStorage;
            fontInventory = null;
            ReleaseOptionalInventoryAnchors(); ReleaseOptionalContentPlan(); ReleasePortfolioPlan(); ReleaseAttachmentPlan(); ReleaseNavigationObjectFacts(); ReleaseNavigationPlan(); ReleaseOutputIntentStreams(); ReleasePatternPageScopes(); ReleaseCopiedSaveInventory();
            ReleaseSubsets();
            liveStorage -= fontStorage;
            try
            {
                if (ownsDestination&&!leaveOpen)
                {
                    try { destination.Dispose(); }
                    catch (Exception)
                    {
                        cleanupFailed = true;
                        if (primaryError is not null)
                        {
                            try { primaryError.Data["PdfLibrary.CleanupFailed"] = true; }
                            catch (Exception) { /* Optional diagnostics cannot replace the primary error. */ }
                        }
                    }
                }
            }
            finally { ReleaseOptimization();ExitOperation(); }
        }
        if(encryptionCleanupError is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(encryptionCleanupError).Throw();
        return new PdfSaveReport(bytesWritten, savedPageCount, cleanupFailed){Optimization=optimizationReport,LossyImages=lossyReport,Security=securityInfo,EncryptedSecurity=encryptedInfo,Linearization=linearizationReport};
    }

    private static int Append(Span<char> destination, int offset, ReadOnlySpan<char> literal)
    {
        if (!literal.TryCopyTo(destination[offset..]))
            throw new InvalidOperationException("Writer formatting capacity exceeded.");
        return offset + literal.Length;
    }

    private static int AppendNumber(Span<char> destination, int offset, long value,
        ReadOnlySpan<char> format = default)
    {
        if (!value.TryFormat(destination[offset..], out var written, format, CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Writer formatting capacity exceeded.");
        return offset + written;
    }

    public void Dispose()
    {
        EnterOperation(nameof(Dispose), AuthorizationAccess.Facts);
        try
        {
            disposed = true;
            ClearRetainedImportPlaintext();
            retainedAuthorization = null;
            for (var i = 0; i < pageCount; i++)
            {
                var page = pages[i];
                page.Index = -1;
                page.Content = null; page.Fonts = null; page.Images = null;
                page.DefaultColors = null; page.BlendingColorSpaceHandle = null;
                page.Copied = null; page.Geometry = null; page.Scale = PageScale.Identity; page.AnnotationOrder = [];
                page.Stamps = page.LastStamp = null; page.StampCount = 0; page.StampTransparency = null;
            }
            for (var group = transparencyGroups; group is not null;)
            { var next = group.Next; group.Next = null; group.Content = null; group.Fonts = null; group.Images = null; group.DefaultColors = null; group.ColorSpaceHandle = null; group = next; }
            DropSoftMaskColorData();
            for (var mask = softMasks; mask is not null;) { var next = mask.Next; mask.Next = null; mask = next; }
            transparencyGroups = null; transparencyStates = null; softMasks = null;
            ReleasePatternDefinitions();
            transparencyStateCount = transparencyGroupCount = softMaskCount = transparencyObjectCount = 0;
            transparencyPageDeclared = false; copiedTransparencyStates = copiedTransparencyGroups = copiedSoftMasks = 0;
            pages = [];
            pageInventoryStorage = 0;
            pageCount = 0;
            geometryPageCount = 0; scaledPageCount = 0;
            stampedPageCount = scaledStampedPageCount = 0;
            ReleasePatternPageScopes(); ReleaseCopiedSaveInventory();
            copiedBatches = lastCopiedBatch = null; copiedObjectCount = copiedFontCount = copiedImageCount = 0;
            authoredStructure = null;
            annotationAllocations=[];annotationBatchAllocations=[];annotationSlotAllocations=[];annotationRegistryStorage=0;
            formLifecycle=null;formLifecycleStorage=0;authoredFormFontUses=[];authoredFormStorage=0;formFontsRequireResourceSave=false;
            contentPageCount = 0;
            paragraphCommandCount = 0;
            documentInfo = null;
            documentInfoStorage = 0;
            foreach (var font in fonts) font.Release();
            foreach (var image in images) image.Release();
            ReleaseNavigationObjectFacts(); ReleaseNavigationPlan(); ReleaseNavigation();
            ReleasePortfolioPlan(); ReleasePortfolio(); ReleaseAttachmentPlan(); ReleaseAttachments();
            ReleaseOptionalInventoryAnchors(); ReleaseOptionalContentPlan(); ReleaseOptionalContent();
            ReleaseXmpMetadata(); ReleaseOutputIntentStreams(); ReleaseOutputIntents(); ReleaseColorResources();
            optionalContentIdentity = null;
            images = [];
            fonts = [];
            usedFonts = lastUsedFont = null; usedFontCount = usedFontObjectCount = 0;
            usedImages = lastUsedImage = null; usedImageCount = usedImageObjectCount = 0;
            liveStorage = 0;
        }
        finally { ExitOperation(); }
    }

    private void EnterOperation([System.Runtime.CompilerServices.CallerMemberName] string operation = "",
        AuthorizationAccess access = AuthorizationAccess.Unclassified)
    {
        if (Interlocked.CompareExchange(ref operationActive, 1, 0) != 0)
            throw new InvalidOperationException("Builder operations must not overlap.");
        try
        {
            RequireAuthorization(access, operation);
        }
        catch { ExitOperation(); throw; }
    }

    private void ExitOperation() => Volatile.Write(ref operationActive, 0);

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    private static void CheckBoundary(CancellationToken token, long started,
        TimeSpan deadline, string operation)
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= deadline)
            throw Limit("Deadline", operation);
    }

    private void ChargeWork(long amount, ref long operationWork, string operation)
    {
        redactionParent?.Work(amount);
        RequireCapacity(options.MaxWorkPerOperation - operationWork, amount, "MaxWorkPerOperation", operation);
        RequireCapacity(options.MaxLifetimeWork - lifetimeWork, amount, "MaxLifetimeWork", operation);
        operationWork = checked(operationWork + amount);
        lifetimeWork = checked(lifetimeWork + amount);
    }

    private static void RequireCapacity(long available, long requested, string name, string operation)
    {
        if (requested > available) throw Limit(name, operation);
    }

    private static PdfException Limit(string name, string operation)
        => new("ResourceLimitExceeded", operation, name, "PDF-080");

    private static PdfException Unsupported(string operation)
        => new("UnsupportedFeature", operation);

    private static void ValidateBuildOptions(PdfBuildOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageEncodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageDimension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImagePixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageDecodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageMarkers);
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
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentEditElements);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentEditFormDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentEditInvocations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentEditPathSegments);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentEditReplacementBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPatterns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxShadings);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFunctions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxGradientStops);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPatternDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPatternInvocations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxMeshRecords);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFunctionSamples);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPatternDataBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTransparencyStates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTransparencyGroups);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxSoftMasks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTransparencyDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTransparencyInvocations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeImageDecodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFonts);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStampsPerPage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTextCodeUnitsPerRun);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeTextCodeUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentCommandsPerPage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxGraphicsStateDepth);
        if (options.MaxGraphicsStateDepth > 64) throw new ArgumentOutOfRangeException(nameof(options.MaxGraphicsStateDepth));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxContentBytesPerStream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeContentBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxDocumentInfoBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxIndirectObjects);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAccountedStorageBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxWorkPerOperation);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLifetimeWork);
        if (options.Deadline <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options.Deadline));
    }

    private static void ValidateDimension(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0)
            throw new ArgumentOutOfRangeException(name);
        if (value > 14_400 || value != Math.Truncate(value))
            throw Unsupported("AddPage");
    }
}
