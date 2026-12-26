namespace OpenNetPdf;

internal enum CopiedPdfKind { Null, Boolean, Number, Name, String, Array, Dictionary, Reference }
internal enum CopiedPdfStreamKind { None, Content, ContentRoot, UnicodeMap, FontProgram, GlyphMap, Image, ImageGlobals, IccProfile, IccMetadata, IndexedLookup, Form, Appearance, TilingPattern, MeshShading, SampledFunction, EmbeddedFile, OptionalMetadata }
internal readonly record struct CopiedPdfEntry(byte[] Name, CopiedPdfValue Value);
internal readonly record struct CopiedPdfFontUse(CopiedPdfValue Font, int MaximumShownCode, bool LegacyExplicitProfile = false);

// Closed, independently owned values for the admitted page/resource closure.
// Object placeholders are populated only during one unpublished import transaction.
internal sealed class CopiedPdfValue(CopiedPdfKind kind, long? integer = null, double real = 0,
    byte[]? bytes = null, CopiedPdfValue[]? items = null, CopiedPdfEntry[]? entries = null,
    CopiedPdfObject? target = null)
{
    internal long OptionalInlineNodes, OptionalInlineTextBytes;
    internal readonly CopiedPdfKind Kind = kind;
    internal readonly long? Integer = integer;
    internal readonly double Real = real;
    internal readonly byte[] Bytes = bytes ?? [];
    internal readonly CopiedPdfValue[] Items = items ?? [];
    internal readonly CopiedPdfEntry[] Entries = entries ?? [];
    internal readonly CopiedPdfObject? Target = target;
}

internal sealed class CopiedPdfObject(int index, CopiedPdfStreamKind streamKind)
{
    internal long? SourceObject;
    internal int SourceGeneration;
    internal int Index = index;
    internal CopiedPdfStreamKind StreamKind = streamKind;
    internal CopiedPdfValue Value = null!;
    // Semantic form backlinks are output-only, outside the resource DAG.
    internal CopiedPdfValue? FormOutputValue;
    internal PdfFont? FormFont;
    internal bool FormFontShaped;
    // The builder retains the typed paragraph recipe privately. Save-local CID
    // bytes never mutate the committed appearance or its value snapshot.
    internal object? FormParagraphRecipe;
    internal object? AnnotationPageIdentity;
    internal object? AnnotationOptionalIdentity;
    internal long AnnotationPoints, AnnotationCommands;
    internal long AnnotationDecodedBytes;
    internal int AnnotationDepth;
    internal byte[]? FormSaveStream;
    // Owned generated artwork only; source import never confers value currency.
    internal bool FormAppearanceCurrent;
    internal bool FormAppearanceCanonical;
    internal long FormAppearanceStorage;
    // A scoped content-edit image reference aliases its independently owned
    // authored image; it is not emitted as a duplicate copied stream.
    internal PdfImage? ContentEditImage;
    internal byte[]? Stream;
    // Import-only rendering admission. Never serialized and dropped before commit.
    internal byte[]? DecodedValidation;
    internal bool BaseImage, MaskImage, ImageValidated;
    internal long PatternDecodedBytes;
    internal long IccDecodedBytes;
    internal long IndexedLookupBytes;
    internal long ContentEditStorage;
    internal bool ContentEditOwnsNumericStorage;
    internal bool OptionalMetadata;
    internal int PatternMeshRecords;
    internal int SaveObject = -1;
    internal bool SaveReachable;
}

internal sealed class CopiedPdfBatch(CopiedPdfObject[] objects, CopiedPdfFontUse[] fonts)
{
    internal PdfImportPlaintext? Plaintext;
    internal StructureImportData? Structure;
    internal CopiedPdfValue? FormRoot;
    internal (int Page, CopiedPdfValue Widget)[] FormWidgets = [];
    internal PdfForm? FormSnapshot;
    internal int[] FormWidgetFields=[];
    internal bool[] FormWidgetMergedFields=[];
    internal CopiedPdfObject[] FormHierarchyObjects=[];
    internal long FormTextBytes,FormAppearanceBytes;
    internal int FormNodes,FormOptions;
    internal bool FormInertOptionalContent;
    internal bool AuthoredForm;
    internal PdfOptionalContent? OptionalContent;
    internal long OptionalContentStorage;
    internal CopiedPdfValue[] OptionalGroups = [], OptionalMemberships = [], OptionalConfigurations = [];
    internal CopiedPdfValue? OptionalCatalog, OptionalDefault;
    internal CopiedOptionalInlineBinding[] OptionalInlineBindings = [];
    internal long OptionalInlineBindingStorage;
    internal long OptionalInlineNodes, OptionalInlineTextBytes;
    internal int OptionalInlineMaxDirectNesting;
    internal long OptionalInlineSourceNodes, OptionalInlineSourceTextBytes;
    internal long OptionalNativeNodes, OptionalNativeTextBytes;
    internal long OptionalInlineSnapshotNativeNodes, OptionalInlineSnapshotNativeTextBytes;
    internal PdfNavigation? Navigation;
    internal long NavigationStorage;
    internal CopiedPdfNavigationLinks[] NavigationLinks = [];
    internal CopiedPdfOutputIntent[] OutputIntents = [];
    internal long OutputIntentTextBytes, OutputIntentDecodedTextBytes, OutputIntentSnapshotBytes;
    internal CopiedPdfObject[] Objects = objects;
    internal CopiedPdfFontUse[] Fonts = fonts;
    internal int BaseImageCount, MaskImageCount;
    internal int TransparencyStates, TransparencyGroups, SoftMasks;
    internal int Patterns, Shadings, Functions;
    internal int ColorSpaces, IccProfiles, ColorDeviceMask;
    internal long ColorDataBytes;
    internal (int Page, int Mask, bool InertOptionalContent)[] ImportColorDevices = [];
    internal long PatternDataBytes, PatternInvocations;
    internal int PatternDepth;
    internal CopiedPdfBatch? Next;
    // Exact imported Annots order, independent of hierarchy and link grouping.
    internal CopiedFormAnnotationOrder[] FormAnnotationOrder = [];
    internal CopiedAnnotationSlot[] AnnotationSlots = [];
}
internal sealed record CopiedAnnotationSlot(int Occurrence, int SourcePage, int Ordinal, int LinkIndex,
    CopiedPdfObject? Annotation, PdfAnnotationInfo Info, bool InertOptionalContent,
    long? SourceObject = null, int? SourceGeneration = null);

internal sealed record CopiedPdfNavigationLinks(int SourcePageIndex, CopiedPdfValue[] Links, bool[] InertOptionalContent);
internal sealed record CopiedOptionalInlineBinding(int SourcePageIndex, CopiedPdfValue Program,
    CopiedPdfValue Resources, int Ordinal, CopiedPdfValue Membership);

internal sealed class CopiedPdfOutputIntent
{
    internal PdfOutputIntentSubtype Subtype;
    internal string Identifier = null!;
    internal string? Condition, Registry, Info;
    internal CopiedPdfValue Native = null!;
    internal CopiedPdfValue? Profile;
    internal byte[] ProfileBytes = [];
    internal long OwnedStorage;
}

internal sealed record CopiedPdfPage(CopiedPdfBatch Batch, CopiedPdfValue Resources,
    CopiedPdfValue Contents, int MaximumGraphicsStateDepth, int ContentCommands, int PatternDepth = 0, int ColorDeviceMask = 0, bool HasInertOptionalContent = false)
{
    internal CopiedPdfObject[] StructureResourceUses=[];
}

internal readonly record struct CopiedFormAnnotationOrder(int OccurrencePage, int SourcePage, int Ordinal,
    CopiedPdfObject? Widget, int LinkIndex);
