using System.Runtime.CompilerServices;
using System.Globalization;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private readonly ReaderBudget budget;
    private readonly PdfLexer lexer;
    private readonly string metadataOperation;
    private readonly bool structuralSourceAdmission;
    private SortedDictionary<long, Entry> index = new();
    private HashSet<long> resolving = new();
    private SortedDictionary<long, Value> resolved = new();
    private List<Reference>? sanitizationPageMetadataReferences;
    private long sanitizationPageMetadataStorage;
    private int sanitizationPageMetadataOwnerOccurrences;
    private long eof;
    private enum EntryKind { Free, Ordinary, Null, Compressed }
    private readonly record struct Entry(long Offset, int Generation, EntryKind Kind, long MemberIndex = 0)
    {
        internal bool InUse => Kind == EntryKind.Ordinary;
    }
    internal abstract record Value;
    private sealed record Number(double Value, long? Integer, string? SourceToken = null, PdfException? ProfileError = null) : Value
    {
        // Integral syntax can outgrow the Int64 label profile before a consumer
        // asks for a floating fact. Never expose a fabricated finite value.
        internal double Real => ProfileError is null ? Value : throw ProfileError;
    }
    private static class SmallIntegers
    {
        private static readonly Number?[] values = new Number?[PdfSyntaxAtoms.SmallIntegerLimit];

        internal static Number Get(int integer, string canonical)
        {
            ref var slot = ref values[integer];
            if (Volatile.Read(ref slot) is { } known) return known;
            var number = new Number(integer, integer, canonical);
            return Interlocked.CompareExchange(ref slot, number, null) ?? number;
        }
    }
    private sealed record Name(byte[] Bytes) : Value
    {
        internal bool Escaped { get; init; }
    }
    private static class BuiltInNames
    {
        internal static readonly Dictionary<string, Name> Values = CreateValues();

        private static Dictionary<string, Name> CreateValues()
        {
            var names = new Dictionary<string, Name>(PdfSyntaxAtoms.NameTokens.Length, StringComparer.Ordinal);
            // Parsed names and dictionary keys are immutable. Each fixed name
            // owns its bytes, and escaped spellings take the normal decoding path.
            foreach (var token in PdfSyntaxAtoms.NameTokens)
                names.Add(token, new Name(System.Text.Encoding.ASCII.GetBytes(token[1..])));
            return names;
        }
    }
    private sealed record Reference(long Object, int Generation) : Value;
    private sealed record Array(List<Value> Items) : Value;
    internal sealed record Dictionary(IReadOnlyDictionary<byte[], Value> Items) : Value
    {
        internal Dictionary(SortedDictionary<byte[], Value> items) : this((IReadOnlyDictionary<byte[], Value>)items) { }

        internal SortedDictionary<byte[], Value> MutableItems => (SortedDictionary<byte[], Value>)Items;
        internal IComparer<byte[]> Comparer => Items is CompactSyntaxMap fields ? fields.Comparer : MutableItems.Comparer;
        internal HashSet<byte[]>? EscapedKeys { get; init; }
        internal byte[]? AsyncFilterKey { get; init; }
    }
    private sealed record Null : Value;
    private sealed record Boolean(bool IsTrue) : Value;
    private sealed record Text(byte[] RawBytes) : Value
    {
        internal TextSource? Source { get; init; }
        internal long? LexicalStart { get; init; }
        internal long? LexicalEnd { get; init; }
        internal bool LexicalHex { get; init; }
        internal bool SignatureContentsRole { get; init; }
        internal BlankPageParser? SecurityOwner { get; init; }
        internal long SecurityOrigin { get; init; }
        private byte[]? plaintext;
        // Framing does not identify a signature byte role. Decrypt before the
        // first semantic byte access, after the actual owner has been admitted.
        // This callback and the COS object never escape a detached snapshot.
        internal byte[] Bytes => !SignatureContentsRole && SecurityOwner is { } owner
            ? plaintext ??= owner.DecryptSecurityText(RawBytes, SecurityOrigin) : RawBytes;
    }
    private sealed record TextSource(long? Object, int? Generation, long? Anchor, bool Mixed);

    internal bool GeometryOnly { get; init; }

    private Frame PreviewLeaf(Reference reference, int depth, Frame? parent)
    {
        budget.Storage(512);
        return new Frame(reference, depth, parent, null, 1, null, null, null, null) { Descendants = 1 };
    }

    internal BlankPageParser(ReaderBudget budget, bool asynchronous = false, string? asyncOperation = null,
        bool fixedHeadersReserved = false,bool structuralSourceAdmission = false)
    {
        this.budget = budget;
        this.structuralSourceAdmission=structuralSourceAdmission;
        if (budget.SanitizationSource || budget.SanitizationActions || budget.SanitizationMetadata)
            ConfigureSanitization(removeDocumentMetadata: budget.SanitizationMetadata,
                removeAttachmentsAndPortfolio: budget.SanitizationSource,
                removeActionsAndScripts: budget.SanitizationActions);
        if (budget.SanitizationMetadata) sanitizationAttachmentPassThrough = false;
        metadataOperation = asyncOperation ?? (asynchronous ? "OpenAsync" : "Open");
        if (!fixedHeadersReserved) budget.Storage(512); // Reparse16384 may already own these fixed headers.
        lexer = asynchronous ? null! : new PdfLexer(budget);
    }

    internal (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) Parse(bool revisionEnvelope = false)
    {
        try { return ParseCore(revisionEnvelope); }
        finally
        {
            if (budget.FilePreview) lexer.ReleasePreviewBuffer();
            ClearSourceMarkerState(textProgram);
            // Import completion still needs the admitted graph and native bindings.
            // Its owning operation clears them after FinishImportCopy, also on failure.
            if (!retainOptionalContentInventory && importCopier is null) ResetSourceOptionalContent();
        }
    }

    private (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) ParseCore(bool revisionEnvelope)
    {
        retainRevisionSections = revisionEnvelope;
        if (LazySource is { } source)
        {
            var selection = ReadSelectedPageAsync(source, false);
            if (!selection.IsCompleted) throw new InvalidOperationException("Synchronous page execution suspended.");
            return (selection.GetAwaiter().GetResult(), null, 0);
        }
        ReadEditionHeader();
        eof = lexer.FindBackward("%%EOF", budget.Length);
        lexer.Position = eof + 5;
        lexer.End = budget.Length;
        if (lexer.Next().Text.Length != 0) throw budget.Malformed(lexer.Position);
        var start = lexer.FindBackward("startxref", eof);
        lexer.Position = start;
        lexer.End = eof;
        Expect("startxref");
        var xrefToken = lexer.Next();
        var declaredXref = Unsigned(xrefToken);
        var xref = RecoveryXref(xrefToken, declaredXref);
        if (lexer.Next().Text.Length != 0) throw budget.Malformed(lexer.Position);
        if (xref >= start || xref < 0)
        {
            if (RecoveryProbeCase == PdfRecoveryCase.StartXrefWithin64Bytes) throw new RecoverySeamException(xrefToken.Offset);
            throw budget.Malformed(xrefToken.Offset);
        }
        lexer.Position = xref;
        var representation = lexer.Next();
        if (representation.Offset != xref)
        {
            if (RecoveryProbeCase == PdfRecoveryCase.StartXrefWithin64Bytes) throw new RecoverySeamException(xrefToken.Offset);
            throw budget.Malformed(xref);
        }
        Dictionary trailer;
        long highest;
        long physicalRows = 0;
        var revisionMode = false;
        if (representation.Text != "xref")
        {
            var header = ReadXrefStreamHeader(representation);
            var objectNumber = header.Number; var generation = header.Generation;
            var streamDictionary = header.Dictionary;
            Expect("stream");
            trailer = ReadXrefStream(streamDictionary, objectNumber, (int)generation, xref, start,
                index, ref physicalRows, out highest, out var previous);
            revisionMode = previous is not null;
        }
        else
        {
            trailer = ReadClassicSection(index, xref, ref physicalRows, out highest, out var previous, out var supplement);
            revisionMode = previous is not null || supplement is not null;
        }
        revisionStream = representation.Text != "xref";
        revisionHybrid = TryGet(trailer, "XRefStm", out var editionSupplement) && editionSupplement is not Null;
        RecoveryTrailer(trailer, xref, representation.Text != "xref");
        var hasZero = index.TryGetValue(0, out var zero);
        if (!revisionMode && (index.Count == 0 || !hasZero && representation.Text == "xref")
            || hasZero && (zero.Kind != EntryKind.Free || zero.Generation != 65535))
            throw budget.Malformed(xref);
        var size = RequiredInteger(trailer, "Size");
        if (size <= 0 || highest == long.MaxValue || !revisionMode && size != highest + 1)
            throw budget.Malformed(xref);
        var rootRef = RequiredReference(trailer, "Root");
        Expect("startxref");
        if (Unsigned(lexer.Next()) != RecoveryTailValue(xref) || lexer.Next().Text.Length != 0) throw budget.Malformed(lexer.Position);
        if (revisionMode) ReadRevisions(trailer, xref, size, physicalRows, representation.Text != "xref", start);

        if (!revisionEnvelope || budget.Security is not null||budget.SecurityOpening is not null)
        {
            var security = BootstrapSecurity(trailer, false,xref);
            if (!security.IsCompleted) throw new InvalidOperationException("Synchronous security bootstrap suspended.");
            security.GetAwaiter().GetResult();
        }

        if (retainNavigationInspection || sanitizationMetadataSelected)
            CaptureRevisionEnvelope(trailer, xref, representation.Text != "xref");
        if (revisionEnvelope)
        {
            RefuseUnkeyedSecurityEnvelope(trailer);
            CaptureRevisionEnvelope(trailer, xref, representation.Text != "xref");
            return ([], null, 0);
        }

        var catalog = RequireDictionary(Resolve(rootRef, 0));
        if (GeometryOnly)
        {
            RequireName(catalog, "Type", "Catalog");
            if (LazyPages)
            {
                lazyCatalog = rootRef;
                var pageRoot = RequiredReference(catalog, "Pages");
                StartLazyPages(pageRoot, Resolve(pageRoot, 1));
                return ([], null, 0);
            }
            return (ReadPages(RequiredReference(catalog, "Pages"), rootRef.Object), null, 0);
        }
        AdmitEdition(catalog);
        RefuseUnknownExtensions(catalog);
        RequireRedactionCatalogProfile(catalog);
        RefuseSourceAttachmentAssociations(catalog, AttachmentOwnerOrigin(rootRef, xref, false), allowSanitizationCatalogAf: true);
        if (sanitizationMetadataSelected)
        {
            CaptureSanitizationCatalogPieceInfo(catalog, AttachmentOwnerOrigin(rootRef, xref, false));
            Allowed(catalog, "Type", "Pages", "Version", "Extensions", "OutputIntents", "Metadata", "Dests", "Names", "Outlines", "PageLabels", "OpenAction", "AA", "URI", "Collection", "AF", "AFRelationship", "OCProperties", "AcroForm", "Perms", "StructTreeRoot", "MarkInfo", "Lang", "PieceInfo");
        }
        else AllowPageReaderCatalog(catalog);
        RequireName(catalog, "Type", "Catalog");
        ReadSourceOptionalContentCatalog(catalog, AttachmentOwnerOrigin(rootRef, xref, false));
        if (extractionPage >= 0 && extractionLimits.OptionalContentMode == PdfOptionalContentMode.VisibleOnly)
            _ = ExtractOptionalMembership(null, AttachmentOwnerOrigin(rootRef, xref, false));
        if (!sanitizationMetadataSelected && !sanitizationAttachmentsSelected)
            ValidateSourceCatalogXmp(catalog, index[rootRef.Object].Offset);
        using var catalogIntents = TryGet(catalog, "OutputIntents", out var rawIntents) && rawIntents is not Null
            ? ReadSourceOutputIntents(catalog, index[rootRef.Object].Offset) : null;
        sourceCatalogOutputIntents = catalogIntents;
        if (catalogIntents is { Items.Length: > 0 } && importCopier is not null && importLimits!.OutputIntents == PdfOutputIntentImportMode.PreserveCompatible)
        {
            if (importLimits.OutputIntentComparison is { } compare)
                CompareSourceOutputIntents(catalogIntents, compare, index[rootRef.Object].Offset);
            else importCopier.CaptureOutputIntents(catalogIntents);
        }
        var pagesRef = RequiredReference(catalog, "Pages");
        var structureStart = BeginStructureAcquisition(catalog, index[rootRef.Object].Offset, false);
        if (!structureStart.IsCompleted) throw new InvalidOperationException("Synchronous structure admission suspended.");
        using var structureAcquisition = structureStart.GetAwaiter().GetResult();
        if (pagesRef.Object == rootRef.Object) throw budget.Malformed(index[rootRef.Object].Offset);
        var pages = ReadPages(pagesRef, rootRef.Object);
        var forms = ValidateSourceCatalogForm(catalog, index[rootRef.Object].Offset, false);
        if (!forms.IsCompleted) throw new InvalidOperationException("Synchronous form admission suspended.");
        forms.GetAwaiter().GetResult();
        var attachments = ValidateSourceAttachmentInventory(catalog, AttachmentOwnerOrigin(rootRef, xref, false), false);
        if (!attachments.IsCompleted) throw new InvalidOperationException("Synchronous attachment admission suspended.");
        attachments.GetAwaiter().GetResult();
        var navigation = ValidateSourceCatalogNavigation(catalog, index[rootRef.Object].Offset, false);
        if (!navigation.IsCompleted) throw new InvalidOperationException("Synchronous navigation admission suspended.");
        try { navigation.GetAwaiter().GetResult(); }
        catch (PdfException error) when (DeferStructureRefusalOnOpen(error)) { }
        FinishStructureAcquisition();
        if (!TryGet(trailer, "Info", out var infoValue) || infoValue is Null) return (pages, null, compatibilityReportStorage);
        if (infoValue is not Reference infoReference) throw budget.Malformed();
        budget.Work(1);
        if (revisionMode && (!index.TryGetValue(infoReference.Object, out var latestInfo)
            || latestInfo.Generation != infoReference.Generation
            || latestInfo.Kind is EntryKind.Free or EntryKind.Null)) return (pages, null, compatibilityReportStorage);
        if (index.TryGetValue(infoReference.Object, out var infoEntry) && infoEntry.Kind == EntryKind.Null)
            return (pages, null, compatibilityReportStorage);
        var info = ReadInfo(RequireDictionary(ResolveInfoReference(infoReference)), out var retained);
        return (pages, info, checked(retained + compatibilityReportStorage));
    }

    private PdfDocumentInfo ReadInfo(Dictionary dictionary, out long retained)
    {
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1);
            if (pair.Value is Null) continue;
            var key = pair.Key;
            if (!Matches(key, "Title") && !Matches(key, "Author") && !Matches(key, "Subject")
                && !Matches(key, "Keywords") && !Matches(key, "Creator") && !Matches(key, "Producer")
                && !Matches(key, "CreationDate") && !Matches(key, "ModDate"))
                throw new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-022");
        }
        budget.Storage(256);
        long storage = 256;
        long aggregate = 0, decodedAggregate = 0;
        var info = new PdfDocumentInfo { Title = Field("Title"), Author = Field("Author"), Subject = Field("Subject"),
            Keywords = Field("Keywords"), Creator = Field("Creator"), Producer = Field("Producer"),
            CreationDate = Field("CreationDate", true), ModificationDate = Field("ModDate", true) };
        retained = storage;
        return info;

        string? Field(string key, bool date = false)
        {
            budget.Work(1);
            if (!TryGet(dictionary, key, out var value) || value is Null) return null;
            if (value is not Text text) throw budget.Malformed();
            var bytes = text.Bytes;
            aggregate = checked(aggregate + bytes.Length);
            if (aggregate > budget.Limits.MaxDocumentInfoBytes) throw budget.Limit("MaxDocumentInfoBytes");
            var utf8 = VersionInfo?.EffectiveVersion == new PdfVersion(2, 0)
                && bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
            bool utf16 = bytes.Length >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff;
            if (date || (!utf16 && !utf8))
            {
                // PDF dates are ASCII strings. Text without a Unicode marker uses PDFDocEncoding.
                if (date && (bytes.Length is < 6 or > 23 || !bytes.AsSpan().StartsWith("D:"u8)))
                    throw new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-022");
                if (!utf8 && bytes.AsSpan().StartsWith("\uFEFF"u8)) throw EditionUnsupported();
                decodedAggregate = checked(decodedAggregate + 2L * bytes.Length);
                if (decodedAggregate > budget.Limits.MaxDocumentInfoBytes) throw budget.Limit("MaxDocumentInfoBytes");
                var cost = 128L + 2L * bytes.Length;
                budget.Storage(cost);
                storage += cost;
                var decoded = string.Create(bytes.Length, (Owner: this, Bytes: bytes), static (span, state) =>
                {
                    for (int i = 0; i < span.Length; i++)
                    {
                        state.Owner.budget.Work(2);
                        if (!PdfDocEncodingData.TryDecode(state.Bytes[i], out span[i])) throw state.Owner.EditionUnsupported();
                    }
                });
                if (date && !AttachmentMetadataData.ValidDate(decoded, amount => budget.Work(amount))) throw budget.Malformed();
                return decoded;
            }
            var start = utf8 ? 3 : 2;
            var units = 0;
            for (var cursor = start; cursor < bytes.Length;)
            {
                var scalar = InfoScalar(bytes, ref cursor, utf8);
                units = checked(units + (scalar > 0xffff ? 2 : 1));
            }
            decodedAggregate = checked(decodedAggregate + 2L * units);
            if (decodedAggregate > budget.Limits.MaxDocumentInfoBytes) throw budget.Limit("MaxDocumentInfoBytes");
            var retainedField = 128L + 2L * units;
            budget.Storage(retainedField); storage += retainedField;
            var result = string.Create(units, (Owner: this, Bytes: bytes, Start: start, Utf8: utf8), static (destination, state) =>
            {
                var output = 0;
                for (var cursor = state.Start; cursor < state.Bytes.Length;)
                {
                    var scalar = state.Owner.InfoScalar(state.Bytes, ref cursor, state.Utf8);
                    state.Owner.budget.Work(scalar > 0xffff ? 2 : 1);
                    if (scalar <= 0xffff) destination[output++] = (char)scalar;
                    else
                    {
                        scalar -= 0x10000;
                        destination[output++] = (char)(0xd800 + (scalar >> 10));
                        destination[output++] = (char)(0xdc00 + (scalar & 1023));
                    }
                }
            });
            return result;
        }
    }

    private sealed class Frame(Reference reference, int depth, Frame? parent, Array? kids, long declaredCount,
        Value? box, Value? resources, Value? rotation, Value? crop)
    {
        internal Reference Reference { get; } = reference;
        internal int Depth { get; } = depth;
        internal Frame? Parent { get; } = parent;
        internal Array? Kids { get; } = kids;
        internal long DeclaredCount { get; } = declaredCount;
        internal Value? Box { get; } = box;
        internal Value? Resources { get; } = resources;
        internal Value? Rotation { get; } = rotation;
        internal Value? Crop { get; } = crop;
        internal int NextChild;
        internal long Descendants;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private PdfPageGeometry[] ReadPages(Reference root, long catalogObject)
    {
        var visited = new SortedSet<long>(); // Fixed headers covered by parser/workspace reservation.
        PdfPageGeometry[] boxes = [];
        var count = 0;
        Frame? current = Visit(root, 1, null);
        while (current is not null)
        {
            budget.Work(1); // Child/completion visit.
            if (LazySource is { } selection)
            {
                if (current.Kids is null)
                {
                    if (current.Depth != selection.lazyPath!.Count + 1) throw budget.Malformed();
                    budget.ReleaseStorage(512L * current.Depth);
                    break;
                }
                if (current.Depth > selection.lazyPath!.Count) throw budget.Malformed();
                var selected = selection.lazyPath[current.Depth - 1];
                current = Visit(selected, checked(current.Depth + 1), current);
                continue;
            }
            if (current.Kids is not null && current.NextChild < current.Kids.Items.Count)
            {
                var child = current.Kids.Items[current.NextChild++];
                if (child is not Reference reference) throw budget.Malformed();
                current = Visit(reference, checked(current.Depth + 1), current);
                continue;
            }
            budget.Work(1); // Completed descendant-count check.
            if (current.Descendants != current.DeclaredCount) throw budget.Malformed();
            var completed = current.Descendants;
            current = current.Parent;
            budget.ReleaseStorage(512);
            if (current is not null) current.Descendants = checked(current.Descendants + completed);
        }
        if (count == 0) throw budget.Unsupported();
        if (count == boxes.Length) return boxes;
        var exact = new PdfPageGeometry[count]; // Same256/page reservation covers old/new arrays.
        for (var i = 0; i < count; i++) { budget.Work(1); exact[i] = boxes[i]; }
        return exact;

        Frame Visit(Reference reference, int depth, Frame? parent)
        {
            budget.Work(1); // Page-tree identity/node visit.
            if (reference.Object == catalogObject || visited.Contains(reference.Object)) throw budget.Malformed();
            budget.Storage(256);
            visited.Add(reference.Object);
            var node = LazySource is { } retained
                ? RequireDictionary(retained.resolved[reference.Object])
                : RequireDictionary(Resolve(reference, depth));
            if (parent is null)
            {
                if (TryGet(node, "Parent", out var rootParent) && rootParent is not Null) throw budget.Malformed();
                RequireName(node, "Type", "Pages");
            }
            else
            {
                budget.Work(1); // Immediate parent backlink, without traversing it.
                if (RequiredReference(node, "Parent") != parent.Reference) throw budget.Malformed();
                if ((long)depth + 1 > budget.Limits.MaxReferenceTraversalDepth)
                    throw budget.Limit("MaxReferenceTraversalDepth");
            }
            if (Required(node, "Type") is not Name type) throw budget.Malformed();
            var isPages = Matches(type.Bytes, "Pages");
            var isPage = Matches(type.Bytes, "Page");
            if (!isPages && !isPage) throw budget.Malformed();
            if (parent is null && !isPages) throw budget.Malformed();
            budget.Work(3); // Declared inheritable-field visits, independently nearest.
            var boxValue = parent?.Box;
            var resourceValue = parent?.Resources;
            var rotationValue = parent?.Rotation;
            var cropValue = parent?.Crop;
            if (TryGet(node, "CropBox", out var declaredCrop) && declaredCrop is not Null)
            {
                if (declaredCrop is not Array cropArray || cropArray.Items.Count != 4) throw budget.Malformed();
                foreach (var coordinate in cropArray.Items)
                { budget.Work(1); if (coordinate is not Number) throw budget.Malformed(); }
                cropValue = declaredCrop;
            }
            if (TryGet(node, "MediaBox", out var declaredBox) && declaredBox is not Null)
            {
                if (declaredBox is not Array boxArray || boxArray.Items.Count != 4) throw budget.Malformed();
                for (var i = 0; i < 4; i++)
                {
                    budget.Work(1);
                    if (boxArray.Items[i] is not Number) throw budget.Malformed();
                }
                boxValue = declaredBox;
            }
            if (TryGet(node, "Resources", out var declaredResources) && declaredResources is not Null)
            {
                if (declaredResources is not Dictionary and not Reference) throw budget.Malformed();
                resourceValue = declaredResources;
            }
            if (TryGet(node, "Rotate", out var declaredRotation) && declaredRotation is not Null)
            {
                if (declaredRotation is not Number { Integer: not null } rotate || rotate.Integer % 90 != 0)
                    throw budget.Malformed();
                rotationValue = declaredRotation;
            }
            Array? kids = null;
            long declared = 1;
            if (isPages)
            {
                RefuseSourceAttachmentAssociations(node, AttachmentOwnerOrigin(reference, 0, false), allowSanitizationPageAf: true);
                var pageTreeAf = CaptureSanitizationPageTreeAf(node, AttachmentOwnerOrigin(reference, 0, false), asynchronous: false);
                if (!pageTreeAf.IsCompleted) throw new InvalidOperationException("Synchronous page-tree attachment admission suspended.");
                pageTreeAf.GetAwaiter().GetResult();
                CaptureSanitizationPageMetadata(node, AttachmentOwnerOrigin(reference, 0, false));
                CaptureSanitizationPageTreeAdditionalActions(node, reference, asynchronous: false);
                if (sanitizationActionsSelected && sanitizationMetadataSelected)
                    Allowed(node, "Type", "Parent", "Count", "Kids", "MediaBox", "CropBox", "Resources", "Rotate", "AF", "AFRelationship", "AA", "Metadata");
                else if (sanitizationActionsSelected)
                    Allowed(node, "Type", "Parent", "Count", "Kids", "MediaBox", "CropBox", "Resources", "Rotate", "AF", "AFRelationship", "AA");
                else if (sanitizationMetadataSelected)
                    Allowed(node, "Type", "Parent", "Count", "Kids", "MediaBox", "CropBox", "Resources", "Rotate", "AF", "AFRelationship", "Metadata");
                else
                    Allowed(node, "Type", "Parent", "Count", "Kids", "MediaBox", "CropBox", "Resources", "Rotate", "AF", "AFRelationship");
                declared = RequiredInteger(node, "Count");
                if (declared < 0 || Required(node, "Kids") is not Array array) throw budget.Malformed();
                kids = array;
            }
            else
            {
                RefuseSourceAttachmentAssociations(node, AttachmentOwnerOrigin(reference, 0, false), allowSanitizationPageAf: true);
                var pageAf = CaptureSanitizationPageAf(node, reference, AttachmentOwnerOrigin(reference, 0, false), asynchronous: false);
                if (!pageAf.IsCompleted) throw new InvalidOperationException("Synchronous page attachment admission suspended.");
                pageAf.GetAwaiter().GetResult();
                CaptureSanitizationPageMetadata(node, AttachmentOwnerOrigin(reference, 0, false));
                CaptureSanitizationPageAdditionalActions(node, reference, asynchronous: false);
                CaptureSanitizationPagePieceInfo(node, AttachmentOwnerOrigin(reference, 0, false));
                if (sanitizationMetadataSelected && sanitizationActionsSelected)
                    Allowed(node, "Type", "Parent", "MediaBox", "CropBox", "Resources", "Rotate", "Contents", "BleedBox", "TrimBox", "ArtBox", "Group", "Annots", "AF", "AFRelationship", "StructParents", "StructParent", "AA", "Metadata", "PieceInfo");
                else if (sanitizationMetadataSelected)
                    Allowed(node, "Type", "Parent", "MediaBox", "CropBox", "Resources", "Rotate", "Contents", "BleedBox", "TrimBox", "ArtBox", "Group", "Annots", "AF", "AFRelationship", "StructParents", "StructParent", "Metadata", "PieceInfo");
                else if (sanitizationActionsSelected)
                    Allowed(node, "Type", "Parent", "MediaBox", "CropBox", "Resources", "Rotate", "Contents", "BleedBox", "TrimBox", "ArtBox", "Group", "Annots", "AF", "AFRelationship", "StructParents", "StructParent", "AA");
                else
                    Allowed(node, "Type", "Parent", "MediaBox", "CropBox", "Resources", "Rotate", "Contents", "BleedBox", "TrimBox", "ArtBox", "Group", "Annots", "AF", "AFRelationship", "StructParents", "StructParent");
                if (!GeometryOnly && sourceStructure is null) RequireNoRootStructureParent(node);
                if (TryGet(node, "Annots", out var annotations) && annotations is not Null) sourcePageAnnotations = true;
                if (count >= budget.Limits.MaxPages) throw budget.Limit("MaxPages");
                budget.Storage(768); // Detached geometry/boxes and amortized array old/new capacity.
                if (count == boxes.Length)
                {
                    var capacity = (int)Math.Min(int.MaxValue, Math.Max(1L, 2L * boxes.Length));
                    var grown = new PdfPageGeometry[capacity];
                    for (var i = 0; i < count; i++) { budget.Work(1); grown[i] = boxes[i]; }
                    boxes = grown;
                }
                if (GeometryOnly)
                {
                    boxes[count++] = ReadPageGeometry(node, boxValue, cropValue, rotationValue);
                    return PreviewLeaf(reference, depth, parent);
                }
                sourceInertOptionalContent = false;
                ClearSourceMarkerState(textProgram); textProgram = null; ResetColorResources(); ResetPatternResources(); ResetTransparencyResourceGraph(); patternDecodedDataBytes = 0;
                TryGet(node, "Contents", out var contents);
                int pageNumber = SelectedPage ?? count;
                BeginInlineSourcePage(pageNumber, contents);
                SeedCatalogOutputIntentProfiles();
                if (importSelection is not null)
                    ProjectBlankPage(pageNumber, reference, depth, parent, catalogObject, node,
                        resourceValue, ReadPageGeometry(node, boxValue, cropValue, rotationValue));
                boxes[count++] = ReadPageBox(node, boxValue, cropValue, resourceValue, rotationValue);
                rootTextResources = textResources = ReadTextResources(resourceValue);
                if (TryGet(node, "Group", out var pageGroup)) boxes[count - 1] = boxes[count - 1] with { SourceTransparencyGroup = ReadPageTransparencyGroup(pageGroup, index[reference.Object].Offset) };
                transparencyInvocations = maskTextDepth = 0;
                extractCurrentPage = pageNumber == extractionPage;
                AssetBeginPage(pageNumber, pageGroup);
                RenderingBeginPage(pageNumber,boxes[count-1],textResources,TryGet(node,"Group",out var renderingGroup)?renderingGroup:null);
                ClearSourceMarkerState(textProgram); textProgram = null;
                if (contents is not null and not Null)
                { structureWitnessPage = pageNumber; ReadContents(contents); }
                structureWitnessPage = null;
                if (sourceStructure is { } structured) CompleteSourceStructurePage(structured, pageNumber);
                var editionPreflight = PreflightEditionResources(resourceValue, contents, false);
                if (!editionPreflight.IsCompleted) throw new InvalidOperationException("Synchronous edition preflight suspended.");
                editionPreflight.GetAwaiter().GetResult();
                FinishTextProgram();
                if(renderingCurrent)FinishRenderingExecution();
                ValidateQueuedTransparencyResources();
                boxes[count - 1] = boxes[count - 1] with { CompatibilityReport = FinishCompatibility(pageNumber) };
                FinishImportedPage(pageNumber, boxes[count - 1].CompatibilityReport);
                renderingCurrent=false;
            }
            budget.Storage(512); // Reserve active explicit frame before allocation.
            var frame = new Frame(reference, depth, parent, kids, declared, boxValue, resourceValue, rotationValue, cropValue);
            if (isPage) frame.Descendants = 1;
            return frame;
        }
    }

    private PdfPageGeometry ReadPageBox(Dictionary node, Value? boxValue, Value? cropValue, Value? resourceValue, Value? rotation)
    {
        budget.Work(3); // Effective required fields/rotation visits.
        _ = ReadTextResources(resourceValue);
        return ReadPageGeometry(node, boxValue, cropValue, rotation);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private PdfPageGeometry ReadPageGeometry(Dictionary node, Value? boxValue, Value? cropValue, Value? rotation)
    {
        var degrees = 0;
        if (rotation is not null and not Null)
        {
            if (rotation is not Number { Integer: not null } rotate) throw budget.Malformed();
            if (rotate.Integer % 90 != 0) throw budget.Malformed();
            degrees = (int)((rotate.Integer.Value % 360 + 360) % 360);
        }
        var media = Box(boxValue);
        var crop = cropValue is null or Null ? null : Box(cropValue);
        return new(media, crop, degrees, Optional("BleedBox"), Optional("TrimBox"), Optional("ArtBox"));

        PdfPageBox? Optional(string key)
        {
            budget.Work(1);
            return !TryGet(node, key, out var value) || value is Null ? null : Box(value);
        }
        PdfPageBox Box(Value? value)
        {
            if (value is not Array box || box.Items.Count != 4) throw budget.Malformed();
            Span<double> coordinates = stackalloc double[4];
            for (var i = 0; i < 4; i++)
            {
                budget.Work(1);
                if (box.Items[i] is not Number number) throw budget.Malformed();
                coordinates[i] = number.Real;
                if (!double.IsFinite(coordinates[i]) || coordinates[i] is < -14400 or > 14400)
                    throw budget.Unsupported();
            }
            if (coordinates[2] <= coordinates[0] || coordinates[3] <= coordinates[1]) throw budget.Unsupported();
            budget.Check();
            return new(coordinates[0], coordinates[1], coordinates[2], coordinates[3]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Value Resolve(Reference reference, int depth, bool allowStreamHeader = false)
    {
        budget.Work(2); // Reference edge and object resolution, including cache hits.
        if (depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
        if (!index.TryGetValue(reference.Object, out var entry) || entry.Generation != reference.Generation)
            throw budget.Malformed();
        if (entry.Kind == EntryKind.Compressed) return ResolveCompressed(reference, entry, depth);
        if (!entry.InUse) throw budget.Malformed();
        if (resolved.TryGetValue(reference.Object, out var cached)) return cached;
        budget.Storage(256, entry.Offset); // Admit resolved cache/set capacity before insertion.
        if (!resolving.Add(reference.Object)) throw budget.Malformed(entry.Offset);
        var saved = lexer.Position;
        var savedObjectEnd = lexer.End;
        if (historicalSections is not null) lexer.End = HistoricalObjectEnd(reference.Object);
        lexer.Position = entry.Offset;
        try
        {
            if (Unsigned(lexer.Next()) != reference.Object || Unsigned(lexer.Next()) != reference.Generation)
                throw budget.Malformed(entry.Offset);
            Expect("obj");
            budget.Storage(64, entry.Offset);
            var value = ReadValue(0);
            var end = lexer.Next();
            if (end.Text == "stream")
            {
                if ((revisionGraphHeaders || allowStreamHeader) && value is Dictionary) return value;
                throw budget.Unsupported(end.Offset);
            }
            if (end.Text != "endobj") throw budget.Malformed(end.Offset);
            resolved.Add(reference.Object, value);
            return value;
        }
        finally { resolving.Remove(reference.Object); lexer.End = savedObjectEnd; lexer.Position = saved; }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Value ReadValue(int depth)
    {
        var decrypt = depth == 0 && securityObjectPending && objectCursor is null &&
            !securityBootstrap && !securitySyntaxOnly && budget.Security is not null;
        var origin = securityObjectOrigin;
        if (depth == 0) securityObjectPending = false;
        if (decrypt) securityOrdinaryValueDepth++;
        try
        {
            var value = ReadValueCore(depth);
            return decrypt ? DecryptSecurityValue(value, 0, origin) : value;
        }
        finally { if (decrypt) securityOrdinaryValueDepth--; }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Value ReadValueCore(int depth)
    {
        var token = ObjectNext();
        if (token.Text == "<<")
        {
            if (depth >= budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting", token.Offset);
            budget.Storage(128, token.Offset);
            var comparer = GeometryOnly ? (syntaxComparer ??= new ByteComparer(budget)) : new ByteComparer(budget);
            var dictionary = new SortedDictionary<byte[], Value>(comparer);
            HashSet<byte[]>? escapedKeys = null;
            while (ObjectPeek().Text != ">>")
            {
                if (dictionary.Count >= budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", ObjectPosition);
                var key = ReadName(ObjectNext(), reuseKnownName: GeometryOnly);
                if (dictionary.ContainsKey(key.Bytes)) throw budget.Malformed(ObjectPosition);
                if (key.Escaped)
                {
                    if (escapedKeys is null) { budget.Storage(256, ObjectPosition); escapedKeys = new(); }
                    budget.Storage(128, ObjectPosition); budget.Work(1, ObjectPosition); escapedKeys.Add(key.Bytes);
                }
                budget.Storage(96, ObjectPosition);
                dictionary.Add(key.Bytes,securitySyntaxOnly&&budget.SecurityDictionaryStart is null&&Matches(key.Bytes,"Encrypt")
                    ?ReadDirectSecurityValue(depth+1):ReadValue(depth+1));
            }
            ObjectExpect(">>");
            return new Dictionary(dictionary) { EscapedKeys = escapedKeys };
        }
        if (token.Text == "[")
        {
            if (depth >= budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting", token.Offset);
            budget.Storage(128, token.Offset);
            var values = new List<Value>();
            while (ObjectPeek().Text != "]")
            {
                if (values.Count >= budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", ObjectPosition);
                if (values.Count == values.Capacity)
                {
                    var capacity = values.Capacity == 0 ? 4 : (int)Math.Min((long)values.Capacity * 2, budget.Limits.MaxCollectionEntries);
                    budget.Storage((capacity - values.Capacity) * 32L, ObjectPosition);
                    var grown = new List<Value>(capacity);
                    for (var i = 0; i < values.Count; i++)
                    {
                        budget.Work(1, ObjectPosition);
                        grown.Add(values[i]);
                    }
                    values = grown;
                }
                values.Add(ReadValue(depth + 1));
            }
            ObjectExpect("]");
            return new Array(values);
        }
        if (token.Text.StartsWith('/')) return ReadName(token, reuseKnownName: GeometryOnly);
        if (token.Text == "null") { budget.Storage(32); return new Null(); }
        if (token.Text is "<" or "(")
        {
            var alreadyPlain = SecurityAlreadyPlainText;
            budget.Storage(alreadyPlain ? 128 : 64, token.Offset);
            var rawSecurity = budget.SecurityDictionaryStart is not null;
            if (rawSecurity) budget.Storage(64, token.Offset);
            var bytes = objectCursor is not null ? objectCursor.ReadText(token.Text == "<")
                : token.Text == "<" ? lexer.ReadHexText(token.Offset) : lexer.ReadLiteralText(token.Offset);
            TrackSignatureText(bytes);
            if (alreadyPlain) budget.OwnSecurityPlaintext(bytes);
            if (rawSecurity) rawSecurityText = new(bytes, rawSecurityText);
            TextSource? origin = null;
            if (textProgram is not null && mappingConsumer is null && objectCursor is not null)
            {
                budget.Storage(64, token.Offset);
                var mixed = token.SourceObject is not null && objectCursor.Provenance.Object != token.SourceObject;
                origin = new(mixed ? null : token.SourceObject, mixed ? null : token.SourceGeneration,
                    mixed ? null : token.Offset, mixed);
            }
            return new Text(bytes) { Source = origin,
                LexicalStart = objectCursor is null && lexer.HasSourceOffsets ? token.Offset : null,
                LexicalEnd = objectCursor is null && lexer.HasSourceOffsets ? lexer.Position : null, LexicalHex = token.Text == "<" };
        }
        if (token.Text is "true" or "false")
        {
            budget.Storage(32, token.Offset);
            return new Boolean(token.Text == "true");
        }
        var numeric = ReadNumber(token);
        if (numeric.Integer is >= 0 && IsUnsignedInteger(ObjectPeek().Text))
        {
            var generation = ObjectNext();
            var ending = ObjectNext();
            if (ending.Text == "R")
            {
                var value = Unsigned(generation);
                if (numeric.Integer == 0 || value > 65535) throw budget.Malformed(token.Offset);
                budget.Storage(32, token.Offset);
                return new Reference(numeric.Integer.Value, (int)value);
            }
            ObjectPush(ending); ObjectPush(generation);
        }
        return numeric;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Name ReadName(PdfLexer.Token token, long? decodedAnchor = null, bool reuseKnownName = false)
    {
        if (reuseKnownName && FindBuiltInName(token, decodedAnchor) is { } known) return known;
        var (bytes, escaped) = ReadNameBytes(token, decodedAnchor);
        return new Name(bytes) { Escaped = escaped };
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private (byte[] Bytes, bool Escaped) ReadNameBytes(PdfLexer.Token token, long? decodedAnchor = null, bool reuseKnownName = false)
    {
        if (reuseKnownName && FindBuiltInName(token, decodedAnchor) is { } known) return (known.Bytes, false);
        if (!token.Text.StartsWith('/')) throw budget.Malformed(token.Offset);
        budget.Storage(64 + token.Text.Length, token.Offset);
        var bytes = new byte[token.Text.Length - 1];
        var count = 0;
        bool escaped = false;
        for (var i = 1; i < token.Text.Length; i++)
        {
            budget.Work(1, (decodedAnchor ?? ObjectOffset(token.Offset, i)));
            var value = (byte)token.Text[i];
            if (value == '#')
            {
                escaped = true;
                if (i + 2 >= token.Text.Length) throw budget.Malformed((decodedAnchor ?? ObjectOffset(token.Offset, i)));
                i++; budget.Work(1, (decodedAnchor ?? ObjectOffset(token.Offset, i)));
                var high = Hex(token.Text[i], token.Offset);
                i++; budget.Work(1, (decodedAnchor ?? ObjectOffset(token.Offset, i)));
                value = (byte)(high * 16 + Hex(token.Text[i], token.Offset));
            }
            if (value == 0) throw budget.Malformed(token.Offset);
            bytes[count++] = value;
        }
        // Keep capacity already reserved; keys compare only the actual decoded byte sequence.
        if (count != bytes.Length)
        {
            budget.Storage(count, token.Offset);
            var decoded = new byte[count];
            for (var i = 0; i < count; i++)
            {
                budget.Work(1, token.Offset);
                decoded[i] = bytes[i];
            }
            bytes = decoded;
        }
        return (bytes, escaped);
    }

    private Name? FindBuiltInName(PdfLexer.Token token, long? decodedAnchor)
    {
        if (token.Text.Length > 32 || !BuiltInNames.Values.TryGetValue(token.Text, out var known)) return null;
        budget.Storage(64 + token.Text.Length, token.Offset);
        for (var i = 1; i < token.Text.Length; i++)
            budget.Work(1, decodedAnchor ?? ObjectOffset(token.Offset, i));
        return known;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Number ReadNumber(PdfLexer.Token token, long? decodedAnchor = null)
    {
        var text = token.Text;
        var digitCount = 0;
        var dots = 0;
        for (var i = 0; i < text.Length; i++)
        {
            budget.Work(1, (decodedAnchor ?? ObjectOffset(token.Offset, i)));
            if (text[i] is >= '0' and <= '9') digitCount++;
            else if (text[i] == '.') dots++;
            else if (i != 0 || text[i] is not ('+' or '-')) throw budget.Malformed(token.Offset);
        }
        if (digitCount == 0 || dots > 1) throw budget.Malformed(token.Offset);
        budget.Storage(48, token.Offset);
        if (dots == 0)
        {
            if (TryInteger(token, out var integer, decodedAnchor))
            {
                if (integer is >= 0 and < PdfSyntaxAtoms.SmallIntegerLimit)
                {
                    var canonical = PdfSyntaxAtoms.GetSmallInteger((int)integer);
                    if (text == canonical) return SmallIntegers.Get((int)integer, canonical);
                }
                return new(integer, integer, text);
            }
            budget.Storage(512, token.Offset); // A retained deferred numeric-profile failure, if needed.
            try
            {
                var real = ReadReal(token, decodedAnchor); budget.ReleaseStorage(512);
                return new(real, null, text);
            }
            catch (PdfException error) when (error.Code == "MalformedInput")
            { return new(0, null, text, error); }
        }
        return new(ReadReal(token, decodedAnchor), null, text);
    }

    private double ReadReal(PdfLexer.Token token, long? decodedAnchor = null)
    {
        // v10.0.12 retains 768 significant digits plus a nonzero-tail flag.
        // The architect-reviewed representation recreates that state, not a
        // truncated rational approximation. Validate the full source first.
        var text = token.Text;
        budget.Work(1, token.Offset);
        var negative = text[0] == '-';
        var first = text[0] is '+' or '-' ? 1 : 0;
        budget.Storage(64 + 768 * 2, token.Offset);
        Span<char> normalized = stackalloc char[776];
        var signLength = negative ? 1 : 0;
        var prefixLength = 0;
        var integralDigits = 0;
        var digitIndex = 0;
        var firstSignificant = -1;
        var fractional = false;
        var sticky = false;
        for (var i = first; i < text.Length; i++)
        {
            budget.Work(1, decodedAnchor ?? ObjectOffset(token.Offset, i));
            var character = text[i];
            if (character == '.') { fractional = true; continue; }
            if (!fractional) integralDigits = checked(integralDigits + 1);
            if (firstSignificant < 0 && character != '0') firstSignificant = digitIndex;
            if (firstSignificant >= 0)
            {
                if (prefixLength < 768) normalized[signLength + prefixLength++] = character;
                else if (character != '0') sticky = true;
            }
            digitIndex = checked(digitIndex + 1);
        }
        var signedZero = negative ? BitConverter.Int64BitsToDouble(long.MinValue) : 0d;
        if (firstSignificant < 0) return signedZero;
        var scale = checked(integralDigits - firstSignificant);
        if (scale <= -324) return signedZero;
        if (scale >= 310) throw budget.Malformed(token.Offset);

        budget.Storage(64 + 776 * 2, token.Offset);
        if (negative) { budget.Work(1, token.Offset); normalized[0] = '-'; }
        for (var i = 0; i < prefixLength; i++) budget.Work(1, token.Offset);
        var length = signLength + prefixLength;
        if (sticky) normalized[length++] = '1';
        normalized[length++] = 'E';
        var exponent = scale - prefixLength - (sticky ? 1 : 0);
        // Fixed bounded exponent formatting; source exponent syntax is never accepted.
        budget.Work(5, token.Offset);
        if (!exponent.TryFormat(normalized[length..], out var exponentLength, provider: CultureInfo.InvariantCulture))
            throw new InvalidOperationException("The bounded real-number exponent exceeded its format buffer.");
        budget.Check(token.Offset);
        budget.Work(exponentLength, token.Offset);
        length += exponentLength;
        budget.Storage(24 + length * 2L, token.Offset);
        budget.Work(length, token.Offset);
        budget.Check(token.Offset);
        budget.Work(length, token.Offset);
        var parsed = double.TryParse(normalized[..length], NumberStyles.AllowLeadingSign | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out var result);
        budget.Check(token.Offset);
        if (!parsed || !double.IsFinite(result)) throw budget.Malformed(token.Offset);
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private long Unsigned(PdfLexer.Token token, long? decodedAnchor = null)
    {
        if (!IsUnsignedInteger(token.Text) || !TryInteger(token, out var value, decodedAnchor)) throw budget.Malformed(token.Offset);
        return value;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool IsUnsignedInteger(string text)
    {
        if (text.Length == 0) return false;
        var first = 0;
        budget.Work(1);
        if (text[0] == '+') first = 1;
        if (first == text.Length) return false;
        for (var i = first; i < text.Length; i++)
        {
            budget.Work(1);
            if (text[i] is not (>= '0' and <= '9')) return false;
        }
        return true;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool TryInteger(PdfLexer.Token token, out long value, long? decodedAnchor = null)
    {
        value = 0;
        var text = token.Text;
        if (text.Length == 0) return false;
        budget.Work(1, token.Offset);
        var negative = text[0] == '-';
        var first = text[0] is '+' or '-' ? 1 : 0;
        if (first == text.Length) return false;
        ulong magnitude = 0;
        var limit = negative ? 9223372036854775808UL : 9223372036854775807UL;
        for (var i = first; i < text.Length; i++)
        {
            budget.Work(1, decodedAnchor ?? ObjectOffset(token.Offset, i));
            if (text[i] is not (>= '0' and <= '9')) return false;
            var digit = (uint)(text[i] - '0');
            if (magnitude > (limit - digit) / 10) return false;
            magnitude = magnitude * 10 + digit;
        }
        value = negative ? magnitude == 9223372036854775808UL ? long.MinValue : -(long)magnitude : (long)magnitude;
        return true;
    }
    private void Expect(string text)
    {
        var token = lexer.Next();
        if (token.Text != text) throw budget.Malformed(token.Offset);
        if (text == "obj") { securityObjectPending = true; securityObjectOrigin = token.Offset; }
    }
    private Dictionary RequireDictionary(Value value) => value as Dictionary ?? throw budget.Malformed();
    private Value Required(Dictionary dictionary, string key)
        => TryGet(dictionary, key, out var value) && value is not Null ? value : throw budget.Malformed();
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool TryGet(Dictionary dictionary, string key, out Value value)
    {
        // Small fixed ASCII contract keys; no source-controlled allocation in lookup.
        if (dictionary.Items is CompactSyntaxMap compact)
        {
            foreach (var pair in compact.Entries)
                if (Matches(pair.Key, key)) { value = pair.Value; return true; }
        }
        else
        {
            foreach (var pair in (SortedDictionary<byte[], Value>)dictionary.Items)
                if (Matches(pair.Key, key)) { value = pair.Value; return true; }
        }
        value = null!; return false;
    }
    private long RequiredInteger(Dictionary dictionary, string key)
        => Required(dictionary, key) is Number { Integer: not null } number ? number.Integer.Value : throw budget.Malformed();
    private Reference RequiredReference(Dictionary dictionary, string key)
        => Required(dictionary, key) as Reference ?? throw budget.Malformed();
    private void RequireName(Dictionary dictionary, string key, string expected)
    {
        if (Required(dictionary, key) is not Name name || !Matches(name.Bytes, expected))
            throw budget.Malformed();
    }
    private void AllowPageReaderCatalog(Dictionary catalog)
        => Allowed(catalog, true, "Type", "Pages", "Version", "Extensions", "OutputIntents", "Metadata",
            "Dests", "Names", "Outlines", "PageLabels", "OpenAction", "AA", "URI", "Collection", "AF",
            "AFRelationship", "OCProperties", "AcroForm", "Perms", "StructTreeRoot", "MarkInfo", "Lang");

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Allowed(Dictionary dictionary, params string[] keys)
        => Allowed(dictionary, false, keys);

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Allowed(Dictionary dictionary, bool allowCatalogProducerInfo, params string[] keys)
    {
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1);
            if (pair.Value is Null) continue;
            var name = pair.Key;
            var allowed = false;
            foreach (var key in keys)
            {
                if (!Matches(name, key)) continue;
                allowed = true;
                break;
            }
            if (allowed) continue;

            // MuPDF can put its producer marker in the catalog. Document Info comes from the trailer.
            if (allowCatalogProducerInfo && Matches(name, "Info") && pair.Value is Dictionary { Items.Count: 1 } info
                && TryGet(info, "Producer", out var producer) && producer is Text) continue;
            if (Matches(name, "Metadata"))
                throw new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-022");
            throw budget.Unsupported();
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool Matches(byte[] bytes, string expected)
    {
        if (GeometryOnly && expected.Length <= 64)
        {
            int matched = 0;
            while (matched < Math.Min(bytes.Length, expected.Length) && bytes[matched] == expected[matched]) matched++;
            // One charge per matching byte plus the mismatch or length check.
            // Replay individually if either work limit could be hit.
            if (budget.TryWorkWithinLimits(matched + 1, null))
                return matched == expected.Length && matched == bytes.Length;
        }
        for (var i = 0; i < Math.Min(bytes.Length, expected.Length); i++)
        {
            budget.Work(1);
            if (bytes[i] != expected[i]) return false;
        }
        budget.Work(1);
        return bytes.Length == expected.Length;
    }
    private int Digit(byte value, long offset) => value is >= (byte)'0' and <= (byte)'9' ? value - '0' : throw budget.Malformed(offset);
    private int Hex(char value, long offset)
        => value is >= '0' and <= '9' ? value - '0' : value is >= 'a' and <= 'f' ? value - 'a' + 10
            : value is >= 'A' and <= 'F' ? value - 'A' + 10 : throw budget.Malformed(offset);
    private sealed class ByteComparer(ReaderBudget budget) : IComparer<byte[]>
    {
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public int Compare(byte[]? left, byte[]? right)
        {
            var leftLength = left?.Length ?? 0;
            var rightLength = right?.Length ?? 0;
            for (var i = 0; i < Math.Min(leftLength, rightLength); i++)
            {
                budget.Work(1);
                var comparison = left![i].CompareTo(right![i]);
                if (comparison != 0) return comparison;
            }
            budget.Work(1);
            return leftLength.CompareTo(rightLength);
        }
    }
}
