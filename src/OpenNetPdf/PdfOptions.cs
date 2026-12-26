namespace OpenNetPdf;

public sealed class PdfBuildOptions
{
    public long MaxXmpBytes { get; init; } = 4_194_304;
    public long MaxXmpCharacters { get; init; } = 4_194_304;
    public int MaxXmpDepth { get; init; } = 64;
    public int MaxXmpNodes { get; init; } = 100_000;
    public int MaxXmpAttributes { get; init; } = 100_000;
    public int MaxFormFields { get; init; } = 4096;
    public int MaxFormWidgets { get; init; } = 16384;
    public int MaxFormDepth { get; init; } = 64;
    public int MaxFormOptions { get; init; } = 65536;
    public long MaxFormTextBytes { get; init; } = 4_194_304;
    public long MaxFormAppearanceBytes { get; init; } = 16_777_216;
    public int MaxFormNodes { get; init; } = 262144;
    public int MaxAnnotationsPerPage { get; init; } = 4096;
    public int MaxAnnotationNodes { get; init; } = 262144;
    public int MaxAnnotationPoints { get; init; } = 262144;
    public long MaxAnnotationTextBytes { get; init; } = 4_194_304;
    public long MaxAnnotationAppearanceBytes { get; init; } = 16_777_216;
    public int MaxAnnotationDepth { get; init; } = 64;
    public int MaxStructureElements { get; init; } = 65_536;
    public int MaxStructureNodes { get; init; } = 524_288;
    public int MaxStructureDepth { get; init; } = 64;
    public int MaxStructureContentItems { get; init; } = 262_144;
    public long MaxStructureTextBytes { get; init; } = 4_194_304;
    public int MaxStructureParentTreeEntries { get; init; } = 262_144;
    public int MaxNavigationNodes { get; init; } = 100_000;
    public int MaxNavigationDepth { get; init; } = 128;
    public long MaxNavigationTextBytes { get; init; } = 4_194_304;
    public int MaxLinksPerPage { get; init; } = 10_000;
    public int MaxAttachments { get; init; } = 256;
    public long MaxAttachmentEncodedBytes { get; init; } = 16_777_216;
    public long MaxAttachmentAggregateEncodedBytes { get; init; } = 67_108_864;
    public long MaxAttachmentDecodedBytes { get; init; } = 67_108_864;
    public long MaxAttachmentAggregateBytes { get; init; } = 134_217_728;
    public long MaxLifetimeAttachmentDecodedBytes { get; init; } = 536_870_912;
    public long MaxAttachmentCompressionRatio { get; init; } = 1000;
    public long MaxAttachmentTextBytes { get; init; } = 1_048_576;
    public int MaxAttachmentTreeDepth { get; init; } = 64;
    public int MaxPortfolioFields { get; init; } = 128;
    public int MaxPortfolioValues { get; init; } = 32_768;
    public int MaxOptionalContentGroups { get; init; } = 4096;
    public int MaxOptionalContentMemberships { get; init; } = 16_384;
    public int MaxOptionalContentConfigurations { get; init; } = 128;
    public int MaxOptionalContentNodes { get; init; } = 262_144;
    public int MaxOptionalContentDepth { get; init; } = 64;
    public long MaxOptionalContentTextBytes { get; init; } = 1_048_576;
    public int MaxContentEditElements { get; init; } = 100_000;
    public int MaxContentEditFormDepth { get; init; } = 64;
    public int MaxContentEditInvocations { get; init; } = 10_000;
    public int MaxContentEditPathSegments { get; init; } = 100_000;
    public long MaxContentEditReplacementBytes { get; init; } = 16_777_216;
    public long MaxImageEncodedBytes { get; init; } = 16_777_216;
    public int MaxImageDimension { get; init; } = 16_384;
    public long MaxImagePixels { get; init; } = 16_777_216;
    public long MaxImageDecodedBytes { get; init; } = 67_108_864;
    public int MaxImageMarkers { get; init; } = 1024;
    public int MaxImageCodecRecords { get; init; } = 65_536;
    public int MaxImageCodecDepth { get; init; } = 32;
    public int MaxImageRowBytes { get; init; } = 1_048_576;
    public long MaxImageCodecScratchBytes { get; init; } = 67_108_864;
    public int MaxTiffDirectories { get; init; } = 1024;
    public int MaxTiffBlocks { get; init; } = 65_536;
    public int MaxJbig2Segments { get; init; } = 4096;
    public int MaxJbig2Symbols { get; init; } = 65_536;
    public long MaxJbig2SymbolPixels { get; init; } = 16_777_216;
    public int MaxJpxTiles { get; init; } = 1024;
    public int MaxJpxTileParts { get; init; } = 4096;
    public int MaxJpxCodeBlocks { get; init; } = 65_536;
    public int MaxJpxPackets { get; init; } = 262_144;
    public int MaxJpxLayers { get; init; } = 256;
    public int MaxJpxDecompositionLevels { get; init; } = 32;
    public int MaxJpegScans { get; init; } = 256;
    public int MaxColorSpaces { get; init; } = 256;
    public int MaxColorComponents { get; init; } = 16;
    public int MaxColorSpaceDepth { get; init; } = 32;
    public long MaxColorDataBytes { get; init; } = 16_777_216;
    public int MaxIccProfiles { get; init; } = 32;
    public long MaxIccProfileBytes { get; init; } = 4_194_304;
    public int MaxIccTags { get; init; } = 256;
    public int MaxIccCurveSamples { get; init; } = 65_536;
    public int MaxIccTableEntries { get; init; } = 1_048_576;
    public int MaxColorantNameBytes { get; init; } = 127;
    public int MaxColorantDefinitions { get; init; } = 256;
    public int MaxOutputIntents { get; init; } = 16;
    public long MaxOutputIntentTextBytes { get; init; } = 65_536;
    public int MaxPatterns { get; init; } = 128;
    public int MaxShadings { get; init; } = 128;
    public int MaxFunctions { get; init; } = 1024;
    public int MaxGradientStops { get; init; } = 256;
    public int MaxPatternDepth { get; init; } = 32;
    public int MaxPatternInvocations { get; init; } = 10_000;
    public int MaxMeshRecords { get; init; } = 100_000;
    public int MaxFunctionSamples { get; init; } = 1_048_576;
    public long MaxPatternDataBytes { get; init; } = 16_777_216;
    public int MaxTransparencyStates { get; init; } = 256;
    public int MaxTransparencyGroups { get; init; } = 128;
    public int MaxSoftMasks { get; init; } = 128;
    public int MaxTransparencyDepth { get; init; } = 32;
    public int MaxTransparencyInvocations { get; init; } = 10_000;
    public int MaxImages { get; init; } = 64;
    public long MaxLifetimeImageDecodedBytes { get; init; } = 536_870_912;
    public int MaxFonts { get; init; } = 16;
    public int MaxStampsPerPage { get; init; } = 1024;
    public int MaxTextCodeUnitsPerRun { get; init; } = 4096;
    public long MaxLifetimeTextCodeUnits { get; init; } = 1_048_576;
    public int MaxContentCommandsPerPage { get; init; } = 100_000;
    public int MaxGraphicsStateDepth { get; init; } = 64;
    public long MaxContentBytesPerStream { get; init; } = 67_108_864;
    public long MaxLifetimeContentBytes { get; init; } = 536_870_912;
    public long MaxDocumentInfoBytes { get; init; } = 65_536;
    public int MaxPages { get; init; } = 10_000;
    public int MaxIndirectObjects { get; init; } = 250_000;
    public long MaxAccountedStorageBytes { get; init; } = 128L * 1024 * 1024;
    public long MaxWorkPerOperation { get; init; } = 10_000_000;
    /// <summary>
    /// Defers composed-geometry validation for basic drawing commands in authored
    /// documents with shadings and no tiling patterns or imported pages. Shading, group,
    /// and mask placement, resource limits, and drawing-state checks still apply while
    /// authoring. The default validates composed geometry at each append.
    /// </summary>
    public bool DeferDirectShadingGeometryValidation { get; init; }
    public long MaxLifetimeWork { get; init; } = 100_000_000;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

public enum PdfContentCompression { None = 0, Flate = 1 }

public sealed class PdfSaveOptions
{
    /// <summary>Explicit bounded linearized full rewrite; null keeps ordinary output.</summary>
    public PdfLinearizationOptions? Linearization { get; init; }
    /// <summary>Per-call Standard AESV3/R6 output; null preserves ordinary clear-save policy.</summary>
    public PdfEncryptionOptions? Encryption { get; init; }
    /// <summary>Per-call consent for eligible encrypted-origin clear output; restricted effective rights always refuse.</summary>
    public PdfCleartextOutputPolicy CleartextOutput { get; init; } = PdfCleartextOutputPolicy.RefuseEncryptedOrigin;
    public PdfLosslessOptimizationOptions? Optimization { get; init; }
    public PdfLossyImageOptimizationOptions? LossyImages { get; init; }
    public PdfContentCompression ImageCompression { get; init; } = PdfContentCompression.None;
    public PdfContentCompression ContentCompression { get; init; } = PdfContentCompression.None;
    public long MaxOutputBytes { get; init; } = 512L * 1024 * 1024;
    public bool LeaveOpen { get; init; } = true;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}
