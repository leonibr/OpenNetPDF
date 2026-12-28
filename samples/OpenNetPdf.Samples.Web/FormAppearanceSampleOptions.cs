namespace OpenNetPdf.Samples.Web;

internal static class FormAppearanceSampleOptions
{
    // Source Sans Full programs are about 335–344 KB. The ordinary inventory
    // sample's 128 KB stream ceiling is unsuitable for these fixed form inputs.
    internal static PdfOpenOptions Open() => new()
    {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit,
        MaxPages = 2, MaxIndirectObjects = 1024, MaxTokenBytes = 16384,
        MaxCollectionEntries = 4096, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 32,
        MaxFormFields = 64, MaxFormWidgets = 64, MaxFormDepth = 24, MaxFormOptions = 256,
        MaxFormTextBytes = 262144, MaxFormAppearanceBytes = 524288, MaxFormNodes = 16384,
        MaxContentOperatorsPerPage = 8192, MaxGraphicsStateDepth = 32,
        MaxContentBytesPerStream = 1048576, MaxLifetimeContentBytes = 8388608,
        MaxOptionalContentGroups = 8, MaxOptionalContentMemberships = 8,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 2048,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 8192,
        MaxPatterns = 4, MaxPatternDepth = 8, MaxPatternInvocations = 64, MaxPatternDataBytes = 65536,
        MaxTransparencyGroups = 4, MaxSoftMasks = 4, MaxTransparencyDepth = 8, MaxTransparencyInvocations = 64,
        MaxAccountedStorageBytes = 268435456, MaxWorkPerOperation = 300000000,
        MaxLifetimeWork = 2000000000, Deadline = TimeSpan.FromSeconds(60)
    };
}
