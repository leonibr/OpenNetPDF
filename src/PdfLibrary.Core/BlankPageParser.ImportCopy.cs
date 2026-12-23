namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private ImportCopier? importCopier;
    private bool importCurrentPage;
    private int importMaximumGraphicsDepth, importContentCommands;

    private void RecordImportedOperator(long offset)
    {
        if (!importCurrentPage) return;
        budget.Work(1, offset);
        if (importContentCommands >= budget.Limits.MaxContentOperatorsPerPage)
            throw budget.Limit("MaxContentOperatorsPerPage", offset);
        importContentCommands++;
    }

    internal void StartImportCopy(PdfImportOptions limits, Action<long> retain,
        Action<long> releaseRetention, Action<long> workspace, Action<long> releaseWorkspace,
        Action<long> payload, Action<long> charge, Action<long, int, int> identity, Action<long> decoded, Action imageAdded,
        bool retainStampAnnotations = false)
    {
        importCopier = new(this, limits, retain, releaseRetention, workspace, releaseWorkspace, payload, charge, identity, decoded, imageAdded, retainStampAnnotations);
        importCopier.StartPlaintext();
    }

    internal CopiedPdfBatch FinishImportCopy() { importCopier!.CaptureOptionalContent(); return importCopier.Finish(); }
    internal ValueTask<CopiedPdfBatch> FinishImportCopyAsync() { importCopier!.CaptureOptionalContent(); return importCopier.FinishAsync(); }

    internal void ClearImportCopy()
    {
        importCopier?.Clear(); importCopier = null;
        importSelection = null; importLimits = null; importStage = null; importIdentity = null;
        importCheckpoint = null; importPageDepth = null; importTransparencyBounds = null; importCurrentPage = false;
        importMaximumGraphicsDepth = 0; importContentCommands = 0;
    }

    private sealed partial class ImportCopier(BlankPageParser owner, PdfImportOptions limits,
        Action<long> retain, Action<long> releaseRetention, Action<long> workspace,
        Action<long> releaseWorkspace, Action<long> payload, Action<long> charge,
        Action<long, int, int> identity, Action<long> decoded, Action imageAdded, bool retainStampAnnotations)
    {
        private readonly record struct Work(Reference Source, CopiedPdfObject Target, int Depth, Dictionary? OptionalDirect = null);
        private readonly record struct FontWork(Dictionary Original, CopiedPdfValue Font, int Maximum, bool LegacyExplicitProfile);
        private Work[] pending = [];
        private int count, completed;
        private Reference? sanitizationFormXmpObject;
        private Reference? sanitizationImageXmpObject;
        private Reference? sanitizationIccXmpObject;
        private FontWork[] fonts = [];
        private int fontCount;
        private sealed record PatternPayloadFact(Reference Reference, long Length, int MeshRecords, PatternPayloadFact? Next);
        private PatternPayloadFact? patternPayloadFacts;
        private PatternPayloadFact? iccPayloadFacts;
        private PatternPayloadFact? indexedLookupFacts;
        private sealed record ColorPageFact(int Page, int Mask, bool InertOptionalContent, ColorPageFact? Next);
        private ColorPageFact? colorPageFacts;
        private int colorPageFactCount;
        private CopiedPdfOutputIntent[] outputIntentProjection = [];
        private long outputIntentEncodedText, outputIntentDecodedText;

        internal void CaptureOutputIntents(SourceOutputIntentList list)
        {
            outputIntentProjection = owner.CopyCatalogOutputIntents(this, list, retain, charge, payload);
            outputIntentEncodedText = list.EncodedTextBytes; outputIntentDecodedText = list.DecodedTextBytes;
        }
        private long patternFactStorage;
        private int patternMaximumDepth;
        private long patternInvocations;
        internal void ObservePatternTraversal(int depth, int invocations, int copies)
        { charge(1); patternMaximumDepth = Math.Max(patternMaximumDepth, depth); patternInvocations = checked(patternInvocations + (long)invocations * copies); }
        internal void RecordPatternPayload(Reference reference, long length, int meshRecords = 0)
        {
            for (var item = patternPayloadFacts; item is not null; item = item.Next)
            { charge(1); if (item.Reference == reference) { if (item.Length != length || item.MeshRecords != meshRecords) throw owner.budget.Malformed(); return; } }
            retain(256); patternFactStorage += 256; charge(1);
            patternPayloadFacts = new(reference, length, meshRecords, patternPayloadFacts);
        }
        internal void RecordIccProfilePayload(Reference reference, long length)
        {
            for (var item = iccPayloadFacts; item is not null; item = item.Next)
            { charge(1); if (item.Reference == reference) { if (item.Length != length) throw owner.budget.Malformed(); return; } }
            retain(256); patternFactStorage += 256; charge(1);
            iccPayloadFacts = new(reference, length, 0, iccPayloadFacts);
        }
        internal void RecordPageColorDevices(int page, int mask)
        {
            retain(128); patternFactStorage += 128; charge(1);
            colorPageFacts = new(page, mask, owner.sourceInertOptionalContent, colorPageFacts); colorPageFactCount++;
        }
        internal void RecordIndexedLookupPayload(Reference reference, long length)
        {
            for (var item = indexedLookupFacts; item is not null; item = item.Next)
            { charge(1); if (item.Reference == reference) { if (item.Length != length) throw owner.budget.Malformed(); return; } }
            retain(256); patternFactStorage += 256; charge(1);
            indexedLookupFacts = new(reference, length, 0, indexedLookupFacts);
        }
        private long IndexedLookupLength(Reference reference)
        {
            for (var item = indexedLookupFacts; item is not null; item = item.Next)
            { charge(1); if (item.Reference == reference) return item.Length; }
            throw new InvalidOperationException("A copied palette stream has no admitted payload length.");
        }
        private long IccPayloadLength(Reference reference)
        {
            for (var item = iccPayloadFacts; item is not null; item = item.Next)
            { charge(1); if (item.Reference == reference) return item.Length; }
            throw new InvalidOperationException("A copied ICC stream has no admitted payload length.");
        }
        private void AdmitPatternFacts()
        {
            for (var item = owner.sourcePatternDefinitions; item is not null; item = item.Next)
            { charge(1); if (item.Complete && item.Stream is { } stream) RecordPatternPayload(stream, item.PayloadLength, item.MeshRecordCount); }
        }
        private PatternPayloadFact PatternPayloadLength(Reference reference)
        {
            for (var item = patternPayloadFacts; item is not null; item = item.Next)
            { charge(1); if (item.Reference == reference) return item; }
            throw new InvalidOperationException("A copied numeric stream has no admitted payload length.");
        }
        internal void DecodedImageBytes(long amount) => decoded(amount);
        internal void Clear() { ClearPlaintext(); structureProjection = null; ClearNavigation(); ClearOptionalContentCopy(); outputIntentProjection = []; pending = []; fonts = []; patternPayloadFacts = iccPayloadFacts = indexedLookupFacts = null; colorPageFacts = null; colorPageFactCount = 0; patternFactStorage = 0; sanitizationFormXmpObject = sanitizationImageXmpObject = sanitizationIccXmpObject = null; count = completed = fontCount = 0; }

        internal void RecordCode(Dictionary font, int code)
        {
            for (var i = 0; i < fontCount; i++)
            {
                charge(1);
                if (ReferenceEquals(fonts[i].Original, font))
                { if (code > fonts[i].Maximum) fonts[i] = fonts[i] with { Maximum = code }; return; }
            }
            throw owner.budget.Malformed();
        }

        internal void SelectSanitizationFormXmp(Reference form)
        {
            if (sanitizationFormXmpObject is not null && sanitizationFormXmpObject != form)
                throw owner.UnsupportedFormXmp();
            sanitizationFormXmpObject = form;
        }

        internal void SelectSanitizationImageXmp(Reference image)
        {
            if (sanitizationImageXmpObject is not null && sanitizationImageXmpObject != image)
                throw owner.budget.Malformed();
            sanitizationImageXmpObject = image;
        }

        internal void SelectSanitizationIccXmp(Reference profile)
        {
            if (sanitizationIccXmpObject is not null && sanitizationIccXmpObject != profile)
                throw owner.budget.Malformed();
            sanitizationIccXmpObject = profile;
        }

        internal void AdmitFonts(Dictionary? resources)
        {
            if (resources is null) return;
            AdmitPatternFacts();
            foreach (var entry in resources.Items)
            {
                owner.budget.Work(1);
                if (entry.Value is Null) continue;
                if (owner.Matches(entry.Key, "XObject"))
                {
                    var images = owner.RequireDictionary(owner.ResolveTextValue(entry.Value));
                    foreach (var image in images.Items)
                    {
                        owner.budget.Work(1);
                        if (image.Value is not Reference reference) throw owner.budget.Malformed();
                        var header = owner.ReadImportObject(reference);
                        if (!header.Stream) throw owner.budget.Malformed();
                        var imageHeader = owner.RequireDictionary(header.Value);
                        if (!owner.ReadTextXObjectKind(imageHeader, header.Start))
                        { _ = Clone(reference, 0, CopiedPdfStreamKind.Form); owner.QueueTransparencyResource(reference, resources, false, header.Start); continue; }
                        var copied = Clone(reference, 0, CopiedPdfStreamKind.Image);
                        if (!copied.Target!.BaseImage)
                        {
                            imageAdded();
                            owner.ValidateImportImage(reference);
                            owner.MarkTransparencyResourceValidated(reference, header.Start);
                            copied.Target.ImageValidated = true;
                            copied.Target.BaseImage = true;
                        }
                    }
                    continue;
                }
                if (owner.Matches(entry.Key, "ProcSet"))
                {
                    if (owner.ResolveTextValue(entry.Value) is not Array names) throw owner.budget.Malformed();
                    foreach (var item in names.Items)
                    {
                        owner.budget.Work(1);
                        if (item is not Name name) throw owner.budget.Malformed();
                        if (!owner.Matches(name.Bytes, "PDF") && !owner.Matches(name.Bytes, "Text")
                            && !owner.Matches(name.Bytes, "ImageB") && !owner.Matches(name.Bytes, "ImageC")
                            && !owner.Matches(name.Bytes, "ImageI"))
                            throw Unsupported();
                    }
                    continue;
                }
                if (owner.Matches(entry.Key, "Properties")) { _ = Clone(entry.Value, 0, owner.sourceOptionalContent is { Active: true } ? CopiedPdfStreamKind.OptionalMetadata : CopiedPdfStreamKind.None); continue; }
                if (owner.Matches(entry.Key, "ExtGState") || owner.Matches(entry.Key, "ColorSpace") || owner.Matches(entry.Key, "Pattern") || owner.Matches(entry.Key, "Shading")) { _ = Clone(entry.Value, 0, CopiedPdfStreamKind.None); continue; }
                if (!owner.Matches(entry.Key, "Font")) throw Unsupported();
                var dictionary = owner.RequireDictionary(owner.ResolveTextValue(entry.Value));
                foreach (var entryFont in dictionary.Items)
                {
                    owner.budget.Work(1);
                    var original = owner.RequireDictionary(owner.ResolveTextValue(entryFont.Value));
                    var existing = false;
                    for (var i = 0; i < fontCount; i++)
                    { charge(1); if (ReferenceEquals(fonts[i].Original, original)) { existing = true; break; } }
                    if (existing) continue;
                    var admitted = owner.ReadSimpleTextFont(original); // Unused entries receive the same map/width admission.
                    GrowFonts();
                    fonts[fontCount++] = new FontWork(original, Clone(entryFont.Value, 0, CopiedPdfStreamKind.None), -1, admitted.Unicode is { LegacyProfile: true });
                }
            }
        }

        internal async ValueTask AdmitFontsAsync(Dictionary? resources)
        {
            if (resources is null) return;
            AdmitPatternFacts();
            owner.budget.Storage(512);
            try
            {
            foreach (var entry in resources.Items)
            {
                owner.budget.Work(1);
                if (entry.Value is Null) continue;
                if (owner.Matches(entry.Key, "XObject"))
                {
                    var images = owner.RequireDictionary(await owner.ResolveAsyncResourceValue(entry.Value).ConfigureAwait(false));
                    foreach (var image in images.Items)
                    {
                        owner.budget.Work(1);
                        if (image.Value is not Reference reference) throw owner.budget.Malformed();
                        var header = await owner.ReadImportObjectAsync(reference).ConfigureAwait(false);
                        if (!header.Stream) throw owner.budget.Malformed();
                        var imageHeader = owner.RequireDictionary(header.Value);
                        if (!owner.ReadTextXObjectKind(imageHeader, header.Start))
                        { _ = Clone(reference, 0, CopiedPdfStreamKind.Form); owner.QueueTransparencyResource(reference, resources, false, header.Start); continue; }
                        var copied = Clone(reference, 0, CopiedPdfStreamKind.Image);
                        if (!copied.Target!.BaseImage)
                        {
                            imageAdded();
                            await owner.ValidateImportImageAsync(reference).ConfigureAwait(false);
                            owner.MarkTransparencyResourceValidated(reference, header.Start);
                            copied.Target.ImageValidated = true;
                            copied.Target.BaseImage = true;
                        }
                    }
                    continue;
                }
                if (owner.Matches(entry.Key, "ProcSet"))
                {
                    if (await owner.ResolveAsyncResourceValue(entry.Value).ConfigureAwait(false) is not Array names)
                        throw owner.budget.Malformed();
                    foreach (var item in names.Items)
                    {
                        owner.budget.Work(1);
                        if (item is not Name name) throw owner.budget.Malformed();
                        if (!owner.Matches(name.Bytes, "PDF") && !owner.Matches(name.Bytes, "Text")
                            && !owner.Matches(name.Bytes, "ImageB") && !owner.Matches(name.Bytes, "ImageC")
                            && !owner.Matches(name.Bytes, "ImageI")) throw Unsupported();
                    }
                    continue;
                }
                if (owner.Matches(entry.Key, "ExtGState") || owner.Matches(entry.Key, "ColorSpace") || owner.Matches(entry.Key, "Pattern") || owner.Matches(entry.Key, "Shading")) { _ = Clone(entry.Value, 0, CopiedPdfStreamKind.None); continue; }
                if (owner.Matches(entry.Key, "Properties")) { _ = Clone(entry.Value, 0, owner.sourceOptionalContent is { Active: true } ? CopiedPdfStreamKind.OptionalMetadata : CopiedPdfStreamKind.None); continue; }
                if (!owner.Matches(entry.Key, "Font")) throw Unsupported();
                var dictionary = owner.RequireDictionary(await owner.ResolveAsyncResourceValue(entry.Value).ConfigureAwait(false));
                foreach (var entryFont in dictionary.Items)
                {
                    owner.budget.Work(1);
                    var original = owner.RequireDictionary(await owner.ResolveAsyncResourceValue(entryFont.Value).ConfigureAwait(false));
                    var existing = false;
                    for (var i = 0; i < fontCount; i++)
                    { charge(1); if (ReferenceEquals(fonts[i].Original, original)) { existing = true; break; } }
                    if (existing) continue;
                    // Unused fonts receive the same async width/ToUnicode admission as shown fonts.
                    var dispatcher = owner.CreateAsyncReplayDispatcher();
                    Exception? primary = null;
                    TextFont? admitted = null;
                    try { admitted = await owner.ReadAsyncSimpleTextFont(original, dispatcher).ConfigureAwait(false); }
                    catch (Exception error) { primary = error; throw; }
                    finally
                    {
                        try { await dispatcher.CloseAsync(primary).ConfigureAwait(false); }
                        catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
                    }
                    GrowFonts();
                    fonts[fontCount++] = new FontWork(original, Clone(entryFont.Value, 0, CopiedPdfStreamKind.None), -1, admitted!.Unicode is { LegacyProfile: true });
                }
            }
            }
            finally { resources = null; owner.budget.ReleaseStorage(512); }
        }

        private void GrowFonts()
        {
            if (fontCount != fonts.Length) return;
            var capacity = (int)Math.Min(System.Array.MaxLength, Math.Max(4L, 2L * fontCount));
            var storage = Storage(capacity, 32); owner.budget.ImportWorkspace(storage, workspace);
            charge(capacity); var grown = new FontWork[capacity];
            for (var i = 0; i < fontCount; i++) { charge(1); grown[i] = fonts[i]; }
            var previous = fonts.Length == 0 ? 0 : Storage(fonts.Length, 32);
            fonts = grown;
            if (previous != 0) { releaseWorkspace(previous); owner.budget.ReleaseStorage(previous); }
        }

        internal CopiedPdfValue Clone(Value? value, int depth, CopiedPdfStreamKind kind,
            Reference? sourceStream = null)
        {
            owner.budget.Work(1); charge(1);
            if (kind == CopiedPdfStreamKind.OptionalMetadata) OptionalNativeCopyCost(1, value is Name nativeName ? nativeName.Bytes.LongLength : 0);
            if (depth > owner.budget.Limits.MaxDirectNesting) throw owner.budget.Limit("MaxDirectNesting");
            if (value is Dictionary optionalDictionary && TryCloneOptionalDirect(optionalDictionary, depth, out var optionalCopy)) return optionalCopy;
            if (value is Reference reference)
            {
                if (kind == CopiedPdfStreamKind.None)
                    for (var fact = iccPayloadFacts; fact is not null; fact = fact.Next)
                    { charge(1); if (fact.Reference == reference) { kind = CopiedPdfStreamKind.IccProfile; break; } }
                if (kind == CopiedPdfStreamKind.None)
                    for (var fact = indexedLookupFacts; fact is not null; fact = fact.Next)
                    { charge(1); if (fact.Reference == reference) { kind = CopiedPdfStreamKind.IndexedLookup; break; } }
                identity(reference.Object, reference.Generation, 0);
                for (var i = 0; i < count; i++)
                {
                    charge(1);
                    if (pending[i].Source != reference || IsScopedNavigationAppearance(pending[i].Target)) continue;
                    if (kind == CopiedPdfStreamKind.OptionalMetadata) pending[i].Target.OptionalMetadata = true;
                    if (kind == CopiedPdfStreamKind.OptionalMetadata && pending[i].Target.StreamKind is not (CopiedPdfStreamKind.None or CopiedPdfStreamKind.OptionalMetadata))
                        throw owner.OptionalUnsupported(owner.sourceOptionalContent?.Origin ?? 0);
                    if (pending[i].Target.StreamKind == CopiedPdfStreamKind.None && kind != CopiedPdfStreamKind.None)
                    { if (kind != CopiedPdfStreamKind.OptionalMetadata || pending[i].Target.Value is null) pending[i].Target.StreamKind = kind; }
                    else if (pending[i].Target.StreamKind is CopiedPdfStreamKind.Content or CopiedPdfStreamKind.ContentRoot
                        && kind is CopiedPdfStreamKind.Content or CopiedPdfStreamKind.ContentRoot)
                    {
                        if (kind == CopiedPdfStreamKind.Content) pending[i].Target.StreamKind = kind;
                    }
                    else if (pending[i].Target.StreamKind is CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance
                        && kind is CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance) pending[i].Target.StreamKind = CopiedPdfStreamKind.Form;
                    else if (pending[i].Target.StreamKind != kind && kind is not (CopiedPdfStreamKind.None or CopiedPdfStreamKind.OptionalMetadata)) throw Unsupported();
                    retain(128); return new(CopiedPdfKind.Reference, target: pending[i].Target);
                }
                if (count == pending.Length)
                {
                    var capacity = (int)Math.Min(Math.Min(limits.MaxClosureObjects, System.Array.MaxLength), Math.Max(4L, 2L * count));
                    if (capacity <= count) throw owner.budget.Limit("MaxClosureObjects");
                    var storage = Storage(capacity, 48); owner.budget.ImportWorkspace(storage, workspace);
                    charge(capacity); var grown = new Work[capacity];
                    for (var i = 0; i < count; i++) { charge(1); grown[i] = pending[i]; }
                    var previous = pending.Length == 0 ? 0 : Storage(pending.Length, 48);
                    pending = grown;
                    if (previous != 0) { releaseWorkspace(previous); owner.budget.ReleaseStorage(previous); }
                }
                retain(128 + 128);
                var target = new CopiedPdfObject(count, kind) { SourceObject = reference.Object, SourceGeneration = reference.Generation,
                    OptionalMetadata = kind == CopiedPdfStreamKind.OptionalMetadata };
                pending[count++] = new(reference, target, depth);
                return new(CopiedPdfKind.Reference, target: target);
            }
            retain(128);
            switch (value)
            {
                case null or Null: return new(CopiedPdfKind.Null);
                case Boolean boolean: return new(CopiedPdfKind.Boolean, integer: boolean.IsTrue ? 1 : 0);
                case Number number:
                    if (!double.IsFinite(number.Real)) throw owner.budget.Malformed();
                    return new(CopiedPdfKind.Number, integer: number.Integer, real: number.Real,
                        bytes: number.Integer is null && number.SourceToken is { } token ? NumericBytes(token) : null);
                case Name name: return new(CopiedPdfKind.Name, bytes: Bytes(name.Bytes));
                case Text text: return new(CopiedPdfKind.String, bytes: Bytes(text.Bytes));
                case Array array:
                {
                    retain(Storage(array.Items.Count, 8)); charge(array.Items.Count);
                    var items = new CopiedPdfValue[array.Items.Count];
                    var iccBinding = array.Items.Count == 2 && array.Items[0] is Name colorName && owner.Matches(colorName.Bytes, "ICCBased");
                    for (var i = 0; i < items.Length; i++) items[i] = Clone(array.Items[i], depth + 1,
                        kind == CopiedPdfStreamKind.OptionalMetadata ? kind : iccBinding && i == 1 ? CopiedPdfStreamKind.IccProfile : kind == CopiedPdfStreamKind.ContentRoot ? CopiedPdfStreamKind.Content : kind);
                    return new(CopiedPdfKind.Array, items: items);
                }
                case Dictionary dictionary:
                {
                    var isDescriptor = owner.TryGet(dictionary, "Type", out var type)
                        && type is Name typeName && owner.Matches(typeName.Bytes, "FontDescriptor");
                    var isFont = type is Name fontType && owner.Matches(fontType.Bytes, "Font");
                    var isMask = owner.TryGet(dictionary, "S", out var maskSubtype) && maskSubtype is Name maskKind
                        && (owner.Matches(maskKind.Bytes, "Alpha") || owner.Matches(maskKind.Bytes, "Luminosity"));
                    var isImage = owner.TryGet(dictionary, "Subtype", out var subtype)
                        && subtype is Name subtypeName && owner.Matches(subtypeName.Bytes, "Image");
                    bool removeFormXmpOwner = sourceStream is { } formOwner && formOwner == sanitizationFormXmpObject;
                    bool removeImageXmpOwner = sourceStream is { } imageOwner && imageOwner == sanitizationImageXmpObject;
                    bool removeIccXmpOwner = sourceStream is { } iccOwner && iccOwner == sanitizationIccXmpObject;
                    int entryCount = dictionary.Items.Count;
                    if (removeFormXmpOwner || removeImageXmpOwner || removeIccXmpOwner)
                        foreach (var entry in dictionary.Items)
                        { charge(1); if (owner.Matches(entry.Key, "Metadata")) entryCount--; }
                    retain(Storage(entryCount, 16)); charge(entryCount);
                    var entries = new CopiedPdfEntry[entryCount]; var i = 0;
                    foreach (var entry in dictionary.Items)
                    {
                        if ((removeFormXmpOwner || removeImageXmpOwner || removeIccXmpOwner)
                            && owner.Matches(entry.Key, "Metadata")) continue;
                        var childKind = kind == CopiedPdfStreamKind.OptionalMetadata ? CopiedPdfStreamKind.OptionalMetadata
                            : owner.sourceOptionalContent is { Active: true } && (owner.Matches(entry.Key, "OC") || owner.Matches(entry.Key, "Properties")) ? CopiedPdfStreamKind.OptionalMetadata
                            : isDescriptor && (owner.Matches(entry.Key, "FontFile2") || owner.Matches(entry.Key, "FontFile3")) ? CopiedPdfStreamKind.FontProgram
                            : isFont && owner.Matches(entry.Key, "CIDToGIDMap") ? CopiedPdfStreamKind.GlyphMap
                            : isFont && owner.Matches(entry.Key, "ToUnicode") ? CopiedPdfStreamKind.UnicodeMap
                            : isMask && owner.Matches(entry.Key, "G") ? CopiedPdfStreamKind.Form
                            : isImage && owner.Matches(entry.Key, "SMask") ? CopiedPdfStreamKind.Image
                            : owner.Matches(entry.Key, "JBIG2Globals") ? CopiedPdfStreamKind.ImageGlobals
                            : kind == CopiedPdfStreamKind.IccProfile && owner.Matches(entry.Key, "Metadata") ? CopiedPdfStreamKind.IccMetadata
                            : CopiedPdfStreamKind.None;
                        if (kind == CopiedPdfStreamKind.OptionalMetadata) OptionalNativeCopyCost(1, entry.Key.LongLength);
                        var copied = Clone(entry.Value, depth + 1, childKind);
                        if (isImage && owner.Matches(entry.Key, "SMask") && copied.Kind == CopiedPdfKind.Reference)
                            copied.Target!.MaskImage = true;
                        entries[i++] = new(Bytes(entry.Key), copied);
                    }
                    return new(CopiedPdfKind.Dictionary, entries: entries);
                }
                default: throw owner.budget.Malformed();
            }
        }

        private byte[] Bytes(byte[] original)
        {
            payload(original.Length); retain(Storage(original.Length)); charge(original.Length);
            var copy = new byte[original.Length];
            plaintext?.Own(copy, retain);
            for (var at = 0; at < copy.Length; at += 1024)
            {
                var length = Math.Min(1024, copy.Length - at); charge(length);
                original.AsSpan(at, length).CopyTo(copy.AsSpan(at));
            }
            return copy;
        }

        private byte[] NumericBytes(string original)
        {
            payload(original.Length); retain(Storage(original.Length)); charge(original.Length);
            var copy = new byte[original.Length];
            plaintext?.Own(copy, retain);
            for (var i = 0; i < copy.Length; i++) { charge(1); copy[i] = (byte)original[i]; }
            return copy;
        }

        internal CopiedPdfBatch Finish()
        {
        FinishOptionalPending:
            while (completed < count)
            {
                var work = pending[completed++];
                if (work.OptionalDirect is { } optionalDirect)
                { work.Target.Value = CloneOptionalDirectBody(optionalDirect); continue; }
                var (value, streamStart, streamLength, stream) = owner.ReadImportObject(work.Source);
                if (!stream)
                {
                    if (work.Target.StreamKind == CopiedPdfStreamKind.OptionalMetadata)
                    { work.Target.Value = Clone(value, 0, CopiedPdfStreamKind.OptionalMetadata); work.Target.StreamKind = CopiedPdfStreamKind.None; continue; }
                    if (work.Target.StreamKind == CopiedPdfStreamKind.IccMetadata && value is Null) work.Target.StreamKind = CopiedPdfStreamKind.None;
                    if (work.Target.StreamKind == CopiedPdfStreamKind.ContentRoot)
                    {
                        if (value is not Array) throw owner.budget.Malformed();
                        work.Target.StreamKind = CopiedPdfStreamKind.None;
                        work.Target.Value = Clone(value, 0, CopiedPdfStreamKind.Content);
                    }
                    else
                    {
                        if (work.Target.StreamKind != CopiedPdfStreamKind.None) throw owner.budget.Malformed();
                        var navigationValue = CloneNavigationAppearanceValueAsync(value, work.Target, false);
                        if (!navigationValue.IsCompleted) throw new InvalidOperationException("Synchronous appearance copying suspended.");
                        work.Target.Value = navigationValue.GetAwaiter().GetResult() ?? Clone(value, 0, CopiedPdfStreamKind.None);
                    }
                    continue;
                }
                var dictionary = owner.RequireDictionary(value);
                if (work.Target.StreamKind == CopiedPdfStreamKind.OptionalMetadata) throw owner.OptionalUnsupported(streamStart);
                if (work.Target.StreamKind == CopiedPdfStreamKind.ContentRoot) work.Target.StreamKind = CopiedPdfStreamKind.Content;
                if (work.Target.StreamKind == CopiedPdfStreamKind.Appearance) work.Target.StreamKind = CopiedPdfStreamKind.Form;
                if (work.Target.StreamKind == CopiedPdfStreamKind.None)
                {
                    if (owner.TryGet(dictionary, "PatternType", out var pt) && owner.ResolveTextValue(pt) is Number { Integer: 1 }) work.Target.StreamKind = CopiedPdfStreamKind.TilingPattern;
                    else if (owner.TryGet(dictionary, "ShadingType", out var st) && owner.ResolveTextValue(st) is Number { Integer: >= 4 and <= 7 }) work.Target.StreamKind = CopiedPdfStreamKind.MeshShading;
                    else if (owner.TryGet(dictionary, "FunctionType", out var ft) && owner.ResolveTextValue(ft) is Number { Integer: 0 }) work.Target.StreamKind = CopiedPdfStreamKind.SampledFunction;
                    else throw Unsupported();
                }
                if (work.Target.StreamKind is CopiedPdfStreamKind.TilingPattern or CopiedPdfStreamKind.MeshShading or CopiedPdfStreamKind.SampledFunction)
                {
                    var fact = PatternPayloadLength(work.Source); work.Target.PatternDecodedBytes = fact.Length; work.Target.PatternMeshRecords = fact.MeshRecords;
                }
                if (work.Target.StreamKind == CopiedPdfStreamKind.IccProfile) work.Target.IccDecodedBytes = IccPayloadLength(work.Source);
                if (work.Target.StreamKind == CopiedPdfStreamKind.IndexedLookup) work.Target.IndexedLookupBytes = IndexedLookupLength(work.Source);
                if (work.Target.StreamKind == CopiedPdfStreamKind.Form)
                {
                    if (owner.ReadTextXObjectKind(dictionary, streamStart)) throw owner.budget.Malformed(streamStart);
                    var definition = owner.ReadTextFormDefinition(dictionary, owner.index.TryGetValue(work.Source.Object, out var formEntry) ? formEntry.Offset : streamStart, work.Source);
                    AdmitFonts(definition.Resources);
                }
                if(work.Target.StreamKind==CopiedPdfStreamKind.Image&&owner.redactionOperation is IPdfImageRedactionOperation)
                {
                    var admission=owner.AdmitImageRedactionCopy(work.Source,dictionary,streamLength,false);
                    if(!admission.IsCompleted)throw new InvalidOperationException("Synchronous image admission suspended.");
                    admission.GetAwaiter().GetResult();
                }
                if (work.Target.StreamKind == CopiedPdfStreamKind.Image && work.Target.BaseImage && !work.Target.ImageValidated)
                    owner.ValidateImportImage(work.Source);
                if (work.Target.StreamKind == CopiedPdfStreamKind.ImageGlobals)
                    owner.ValidateImageCodecGlobalsHeader(dictionary, true, streamLength, streamStart);
                if (work.Target.StreamKind is CopiedPdfStreamKind.FontProgram or CopiedPdfStreamKind.GlyphMap)
                {
                    if (work.Target.StreamKind == CopiedPdfStreamKind.FontProgram)
                        owner.Allowed(dictionary, "Length", "Length1", "Subtype", "Filter", "DecodeParms");
                    else owner.Allowed(dictionary, "Length", "Filter", "DecodeParms");
                    work.Target.DecodedValidation = Decoded(work.Source, work.Target.StreamKind == CopiedPdfStreamKind.FontProgram ? 33_554_432 : 4_194_304,redactionFont:true);
                    plaintext?.Own(work.Target.DecodedValidation, retain);
                    if (work.Target.StreamKind == CopiedPdfStreamKind.FontProgram
                        && owner.TryGet(dictionary, "Length1", out var declared) && declared is not Null
                        && (declared is not Number { Integer: { } declaredLength } || declaredLength != work.Target.DecodedValidation.Length))
                        throw owner.budget.Malformed(streamStart);
                }
                {
                    var encodedLimit = work.Target.StreamKind is CopiedPdfStreamKind.Image or CopiedPdfStreamKind.ImageGlobals
                        ? owner.ImageCodecEncodedLimit : owner.budget.Limits.MaxInputBytes;
                    if (streamLength > System.Array.MaxLength || streamLength > encodedLimit)
                        throw owner.budget.Limit(work.Target.StreamKind is CopiedPdfStreamKind.Image or CopiedPdfStreamKind.ImageGlobals
                            ? "MaxImageEncodedBytes" : "MaxInputBytes", streamStart);
                    byte[] bytes;
                    if (work.Target.DecodedValidation is not null && Unfiltered(dictionary))
                    {
                        bytes = work.Target.DecodedValidation;
                        work.Target.DecodedValidation = null;
                    }
                    else
                    {
                        if(work.Target.StreamKind is CopiedPdfStreamKind.FontProgram or CopiedPdfStreamKind.GlyphMap or CopiedPdfStreamKind.UnicodeMap)
                            (owner.redactionOperation as IPdfTextRedactionOperation)?.FontBytes(streamLength);
                        var copied = owner.CopyAuthorizedImportStream(dictionary, streamStart, streamLength, false, retain, charge, payload, plaintext);
                        if (!copied.IsCompleted) throw new InvalidOperationException("Synchronous stream copying suspended.");
                        bytes = copied.GetAwaiter().GetResult();
                    }
                    work.Target.Stream = bytes;
                    work.Target.Value = IsScopedNavigationAppearance(work.Target) ? CloneNavigationAppearanceDictionary(dictionary, work.Target)
                        : Clone(dictionary, 0, work.Target.StreamKind == CopiedPdfStreamKind.IccProfile ? CopiedPdfStreamKind.IccProfile : CopiedPdfStreamKind.None, work.Source);
                    for (var slot = 0; slot < work.Target.Value.Entries.Length; slot++)
                    {
                        var entry = work.Target.Value.Entries[slot];
                        if (!owner.Matches(entry.Name, "Length")) continue;
                        work.Target.Value.Entries[slot] = new(entry.Name, Number(bytes.Length));
                        releaseRetention(128); // Replaced the independently cloned numeric value.
                        break;
                    }
                }
            }
            CaptureOptionalContent();
            if (completed < count) goto FinishOptionalPending;
            return FinishBatch();
        }

        private CopiedPdfBatch FinishBatch()
        {
            retain(Storage(count, 8)); charge(count); var objects = new CopiedPdfObject[count];
            for (var i = 0; i < count; i++) { charge(1); objects[i] = pending[i].Target; }
            retain(Storage(fontCount, 16)); charge(fontCount); var copiedFonts = new CopiedPdfFontUse[fontCount];
            for (var i = 0; i < fontCount; i++) { charge(1); copiedFonts[i] = new(fonts[i].Font, fonts[i].Maximum, fonts[i].LegacyExplicitProfile); }
            retain(128);
            var batch = new CopiedPdfBatch(objects, copiedFonts) { PatternDepth = patternMaximumDepth, PatternInvocations = patternInvocations };
            TransferForm(batch);
            batch.OutputIntents = outputIntentProjection;
            batch.OutputIntentTextBytes = outputIntentEncodedText; batch.OutputIntentDecodedTextBytes = outputIntentDecodedText;
            for (var i = 0; i < outputIntentProjection.Length; i++)
            {
                charge(1); var bytes = outputIntentProjection[i].ProfileBytes; var shared = false;
                for (var j = 0; j < i; j++) { charge(1); if (ReferenceEquals(bytes, outputIntentProjection[j].ProfileBytes)) { shared = true; break; } }
                if (!shared) batch.OutputIntentSnapshotBytes = checked(batch.OutputIntentSnapshotBytes + bytes.LongLength);
            }
            if (colorPageFactCount != 0)
            {
                retain(Storage(colorPageFactCount, 16)); charge(colorPageFactCount);
                batch.ImportColorDevices = new (int, int, bool)[colorPageFactCount]; var at = 0;
                for (var item = colorPageFacts; item is not null; item = item.Next)
                { charge(1); batch.ImportColorDevices[at++] = (item.Page, item.Mask, item.InertOptionalContent); batch.ColorDeviceMask |= item.Mask; }
            }
            foreach (var obj in objects)
            { charge(1); if (obj.BaseImage) batch.BaseImageCount++; if (obj.MaskImage) batch.MaskImageCount++; }
            patternPayloadFacts = iccPayloadFacts = null; colorPageFacts = null; colorPageFactCount = 0; releaseRetention(patternFactStorage); patternFactStorage = 0;
            AttachNavigation(batch);
            AttachOptionalContent(batch);
            batch.Structure = structureProjection; structureProjection = null;
            batch.Plaintext = plaintext; plaintextTransferred = true;
            return batch;
        }

        internal async ValueTask<CopiedPdfBatch> FinishAsync()
        {
            owner.budget.Storage(512);
            try
            {
        FinishOptionalPendingAsync:
            while (completed < count)
            {
                charge(1);
                var work = pending[completed++];
                if (work.OptionalDirect is { } optionalDirect)
                { work.Target.Value = CloneOptionalDirectBody(optionalDirect); continue; }
                var (value, streamStart, streamLength, stream) = await owner.ReadImportObjectAsync(work.Source).ConfigureAwait(false);
                if (!stream)
                {
                    if (work.Target.StreamKind == CopiedPdfStreamKind.OptionalMetadata)
                    { work.Target.Value = Clone(value, 0, CopiedPdfStreamKind.OptionalMetadata); work.Target.StreamKind = CopiedPdfStreamKind.None; continue; }
                    if (work.Target.StreamKind == CopiedPdfStreamKind.IccMetadata && value is Null) work.Target.StreamKind = CopiedPdfStreamKind.None;
                    if (work.Target.StreamKind == CopiedPdfStreamKind.ContentRoot)
                    {
                        if (value is not Array) throw owner.budget.Malformed();
                        work.Target.StreamKind = CopiedPdfStreamKind.None;
                        work.Target.Value = Clone(value, 0, CopiedPdfStreamKind.Content);
                    }
                    else
                    {
                        if (work.Target.StreamKind != CopiedPdfStreamKind.None) throw owner.budget.Malformed();
                        work.Target.Value = await CloneNavigationAppearanceValueAsync(value, work.Target, true).ConfigureAwait(false)
                            ?? Clone(value, 0, CopiedPdfStreamKind.None);
                    }
                    continue;
                }
                var dictionary = owner.RequireDictionary(value);
                if (work.Target.StreamKind == CopiedPdfStreamKind.OptionalMetadata) throw owner.OptionalUnsupported(streamStart);
                if (work.Target.StreamKind == CopiedPdfStreamKind.ContentRoot) work.Target.StreamKind = CopiedPdfStreamKind.Content;
                if (work.Target.StreamKind == CopiedPdfStreamKind.Appearance) work.Target.StreamKind = CopiedPdfStreamKind.Form;
                if (work.Target.StreamKind == CopiedPdfStreamKind.None)
                {
                    if (owner.TryGet(dictionary, "PatternType", out var pt) && await owner.ResolveAsyncResourceValue(pt).ConfigureAwait(false) is Number { Integer: 1 }) work.Target.StreamKind = CopiedPdfStreamKind.TilingPattern;
                    else if (owner.TryGet(dictionary, "ShadingType", out var st) && await owner.ResolveAsyncResourceValue(st).ConfigureAwait(false) is Number { Integer: >= 4 and <= 7 }) work.Target.StreamKind = CopiedPdfStreamKind.MeshShading;
                    else if (owner.TryGet(dictionary, "FunctionType", out var ft) && await owner.ResolveAsyncResourceValue(ft).ConfigureAwait(false) is Number { Integer: 0 }) work.Target.StreamKind = CopiedPdfStreamKind.SampledFunction;
                    else throw Unsupported();
                }
                if (work.Target.StreamKind is CopiedPdfStreamKind.TilingPattern or CopiedPdfStreamKind.MeshShading or CopiedPdfStreamKind.SampledFunction)
                {
                    var fact = PatternPayloadLength(work.Source); work.Target.PatternDecodedBytes = fact.Length; work.Target.PatternMeshRecords = fact.MeshRecords;
                }
                if (work.Target.StreamKind == CopiedPdfStreamKind.IccProfile) work.Target.IccDecodedBytes = IccPayloadLength(work.Source);
                if (work.Target.StreamKind == CopiedPdfStreamKind.IndexedLookup) work.Target.IndexedLookupBytes = IndexedLookupLength(work.Source);
                if (work.Target.StreamKind == CopiedPdfStreamKind.Form)
                {
                    if (owner.ReadTextXObjectKind(dictionary, streamStart)) throw owner.budget.Malformed(streamStart);
                    var definition = await owner.ReadAsyncFormDefinition(dictionary, owner.TryAsyncEntry(work.Source.Object, out var formEntry) ? formEntry.Offset : streamStart, commonValidated: true, identity: work.Source).ConfigureAwait(false);
                    await AdmitFontsAsync(definition.Resources).ConfigureAwait(false);
                }
                if(work.Target.StreamKind==CopiedPdfStreamKind.Image&&owner.redactionOperation is IPdfImageRedactionOperation)
                    await owner.AdmitImageRedactionCopy(work.Source,dictionary,streamLength,true).ConfigureAwait(false);
                if (work.Target.StreamKind == CopiedPdfStreamKind.Image && work.Target.BaseImage && !work.Target.ImageValidated)
                    await owner.ValidateImportImageAsync(work.Source).ConfigureAwait(false);
                if (work.Target.StreamKind == CopiedPdfStreamKind.ImageGlobals)
                    owner.ValidateImageCodecGlobalsHeader(dictionary, true, streamLength, streamStart);
                if (work.Target.StreamKind is CopiedPdfStreamKind.FontProgram or CopiedPdfStreamKind.GlyphMap)
                {
                    if (work.Target.StreamKind == CopiedPdfStreamKind.FontProgram)
                        owner.Allowed(dictionary, "Length", "Length1", "Subtype", "Filter", "DecodeParms");
                    else owner.Allowed(dictionary, "Length", "Filter", "DecodeParms");
                    work.Target.DecodedValidation = await DecodedAsync(work.Source, work.Target.StreamKind == CopiedPdfStreamKind.FontProgram ? 33_554_432 : 4_194_304,redactionFont:true).ConfigureAwait(false);
                    plaintext?.Own(work.Target.DecodedValidation, retain);
                    if (work.Target.StreamKind == CopiedPdfStreamKind.FontProgram
                        && owner.TryGet(dictionary, "Length1", out var declared) && declared is not Null
                        && (declared is not Number { Integer: { } declaredLength } || declaredLength != work.Target.DecodedValidation.Length))
                        throw owner.budget.Malformed(streamStart);
                }
                {
                    var encodedLimit = work.Target.StreamKind is CopiedPdfStreamKind.Image or CopiedPdfStreamKind.ImageGlobals
                        ? owner.ImageCodecEncodedLimit : owner.budget.Limits.MaxInputBytes;
                    if (streamLength > System.Array.MaxLength || streamLength > encodedLimit)
                        throw owner.budget.Limit(work.Target.StreamKind is CopiedPdfStreamKind.Image or CopiedPdfStreamKind.ImageGlobals
                            ? "MaxImageEncodedBytes" : "MaxInputBytes", streamStart);
                    byte[] bytes;
                    if (work.Target.DecodedValidation is not null && Unfiltered(dictionary))
                    {
                        bytes = work.Target.DecodedValidation;
                        work.Target.DecodedValidation = null;
                    }
                    else
                    {
                        if(work.Target.StreamKind is CopiedPdfStreamKind.FontProgram or CopiedPdfStreamKind.GlyphMap or CopiedPdfStreamKind.UnicodeMap)
                            (owner.redactionOperation as IPdfTextRedactionOperation)?.FontBytes(streamLength);
                        bytes = await owner.CopyAuthorizedImportStream(dictionary, streamStart, streamLength, true,
                            retain, charge, payload, plaintext).ConfigureAwait(false);
                    }
                    work.Target.Stream = bytes;
                    work.Target.Value = IsScopedNavigationAppearance(work.Target) ? CloneNavigationAppearanceDictionary(dictionary, work.Target)
                        : Clone(dictionary, 0, work.Target.StreamKind == CopiedPdfStreamKind.IccProfile ? CopiedPdfStreamKind.IccProfile : CopiedPdfStreamKind.None, work.Source);
                    for (var slot = 0; slot < work.Target.Value.Entries.Length; slot++)
                    {
                        var entry = work.Target.Value.Entries[slot];
                        if (!owner.Matches(entry.Name, "Length")) continue;
                        work.Target.Value.Entries[slot] = new(entry.Name, Number(bytes.Length));
                        releaseRetention(128);
                        break;
                    }
                }
            }
            CaptureOptionalContent();
            if (completed < count) goto FinishOptionalPendingAsync;
            return FinishBatch();
            }
            finally { owner.budget.ReleaseStorage(512); }
        }

        private CopiedPdfValue Number(int number)
        { retain(128); return new(CopiedPdfKind.Number, integer: number, real: number); }

        private bool Unfiltered(Dictionary dictionary)
            => !owner.TryGet(dictionary, "Filter", out var filter) || filter is Null or Array { Items.Count: 0 };

        internal byte[] Decoded(Reference reference, int maximumBytes = 4_194_304,bool redactionFont=false)
        {
            var fontBudget=redactionFont?owner.redactionOperation as IPdfTextRedactionOperation:null;
            if(fontBudget is not null)maximumBytes=(int)Math.Min(maximumBytes,fontBudget.RemainingFontBytes);
            ContentLease? lease = null; Exception? primary = null;
            byte[] bytes = []; var length = 0;
            byte[]? candidate = null; var complete = false;
            try
            {
                lease = new ContentLease(owner, reference, opaqueImport: true);
                while (true)
                {
                    var next = lease.ReadByte(); if (next < 0) break;
                    if (length >= maximumBytes) throw fontBudget?.Limit("MaxFontBytes")??owner.budget.Limit(maximumBytes == 4_194_304 ? "MaxInputBytes" : "MaxFontProgramBytes");
                    fontBudget?.FontBytes(1);
                    payload(1);
                    if (length == bytes.Length)
                    {
                        var capacity = Math.Min(maximumBytes, Math.Max(1024, checked(bytes.Length * 2)));
                        retain(Storage(capacity)); charge(capacity); var grown = candidate = new byte[capacity];
                        for (var at = 0; at < length; at += 1024)
                        { var size = Math.Min(1024, length - at); charge(size); bytes.AsSpan(at, size).CopyTo(grown.AsSpan(at)); }
                        var old = bytes.Length == 0 ? 0 : Storage(bytes.Length);
                        RetireDecoded(bytes); bytes = grown; candidate = null;
                        if (old != 0) releaseRetention(old);
                    }
                    charge(1); bytes[length++] = (byte)next;
                }
                lease.Close(null, seal: true);
                if (length == bytes.Length) { complete = true; return bytes; }
                retain(Storage(length)); charge(length); var exact = candidate = new byte[length];
                for (var at = 0; at < length; at += 1024)
                { var size = Math.Min(1024, length - at); charge(size); bytes.AsSpan(at, size).CopyTo(exact.AsSpan(at)); }
                RetireDecoded(bytes);
                if (bytes.Length != 0) releaseRetention(Storage(bytes.Length));
                complete = true; candidate = null; return exact;
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                if (!complete) { RetireDecoded(bytes); RetireDecoded(candidate); }
                lease?.Close(primary, seal: false);
            }
        }

        internal async ValueTask<byte[]> DecodedAsync(Reference reference, int maximumBytes = 4_194_304,bool redactionFont=false)
        {
            var fontBudget=redactionFont?owner.redactionOperation as IPdfTextRedactionOperation:null;
            if(fontBudget is not null)maximumBytes=(int)Math.Min(maximumBytes,fontBudget.RemainingFontBytes);
            owner.budget.Storage(512);
            AsyncRawVectorLease? lease = null; Exception? primary = null;
            byte[] bytes = []; var length = 0;
            byte[]? candidate = null; var complete = false;
            try
            {
                lease = await owner.OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true,
                    allowFlate: true, allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true,
                    allowUpstreamNative: true, allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true,
                    allowThreeUpstream: true, allowActualNativeCount: true, allowChainPrediction: true,
                    allowChainPng: true, opaqueImport: true).ConfigureAwait(false);
                while (true)
                {
                    var next = await ByteAsync().ConfigureAwait(false); if (next < 0) break;
                    if (length >= maximumBytes) throw fontBudget?.Limit("MaxFontBytes")??owner.budget.Limit(maximumBytes == 4_194_304 ? "MaxInputBytes" : "MaxFontProgramBytes");
                    fontBudget?.FontBytes(1);
                    payload(1);
                    if (length == bytes.Length)
                    {
                        var capacity = Math.Min(maximumBytes, Math.Max(1024, checked(bytes.Length * 2)));
                        retain(Storage(capacity)); charge(capacity); var grown = candidate = new byte[capacity];
                        for (var at = 0; at < length; at += 1024)
                        { var size = Math.Min(1024, length - at); charge(size); bytes.AsSpan(at, size).CopyTo(grown.AsSpan(at)); }
                        var old = bytes.Length == 0 ? 0 : Storage(bytes.Length);
                        RetireDecoded(bytes); bytes = grown; candidate = null;
                        if (old != 0) releaseRetention(old);
                    }
                    charge(1); bytes[length++] = (byte)next;
                }
                await lease.SealAsync().ConfigureAwait(false); lease = null;
                if (length == bytes.Length) { complete = true; return bytes; }
                retain(Storage(length)); charge(length); var exact = candidate = new byte[length];
                for (var at = 0; at < length; at += 1024)
                { var size = Math.Min(1024, length - at); charge(size); bytes.AsSpan(at, size).CopyTo(exact.AsSpan(at)); }
                RetireDecoded(bytes);
                if (bytes.Length != 0) releaseRetention(Storage(bytes.Length));
                complete = true; candidate = null; return exact;
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                if (!complete) { RetireDecoded(bytes); RetireDecoded(candidate); }
                try { if (lease is not null && !lease.IsClosed) await lease.CloseAsync(true, primary).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
                finally { lease = null; owner.budget.ReleaseStorage(512); }
            }

            async ValueTask<int> ByteAsync()
            {
                if (lease!.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
                if (lease.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
                if (lease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
                if (lease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
                owner.budget.Work(1, lease.Start);
                if (lease.Consumed == lease.Length) return -1;
                var result = await owner.asyncLexer!.AtAsync(lease.Start + lease.Consumed).ConfigureAwait(false);
                lease.Consumed++; return result;
            }
        }

        private void RetireDecoded(byte[]? bytes)
        {
            if(bytes is null)return;
            if(owner.redactionOperation is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
            else owner.RetireSecurityPayload(bytes);
        }
        private static long Storage(int capacity, int size = 1) => checked((64L + (long)capacity * size + 7) & ~7L);
        private static PdfException Unsupported() => new("UnsupportedFeature", "ImportPages", featureId: "PDF-020");
    }

    private (Value Value, long Start, long Length, bool Stream) ReadImportObject(Reference reference)
    {
        budget.Work(1);
        if (!index.TryGetValue(reference.Object, out var entry) || entry.Generation != reference.Generation
            || entry.Kind is EntryKind.Free or EntryKind.Null) throw budget.Malformed();
        if (entry.Kind == EntryKind.Compressed) return (Resolve(reference, 0), 0, 0, false);
        var savedPosition = lexer.Position; var savedEnd = lexer.End; var savedCursor = objectCursor;
        try
        {
            objectCursor = null;
            lexer.Position = entry.Offset; lexer.End = historicalSections is null ? eof : HistoricalObjectEnd(reference.Object);
            if (Unsigned(lexer.Next()) != reference.Object || Unsigned(lexer.Next()) != reference.Generation) throw budget.Malformed(entry.Offset);
            Expect("obj"); var value = ReadValue(0); var next = lexer.Next();
            if (next.Text != "stream")
            {
                if (next.Text != "endobj") throw budget.Malformed(next.Offset);
                return (Resolve(reference, 0), 0, 0, false);
            }
            var dictionary = RequireDictionary(value);
            var length = ResolveTextValue(Required(dictionary, "Length")) is Number { Integer: { } count }
                ? count : throw budget.Malformed(next.Offset);
            if (length < 0) throw budget.Malformed(next.Offset);
            var start = lexer.Position;
            if (lexer.At(start) == 10) start++;
            else if (lexer.At(start) == 13 && lexer.At(start + 1) == 10) start += 2;
            else throw budget.Malformed(start);
            if (start > lexer.End || length > lexer.End - start) throw budget.Malformed(start);
            lexer.Position = start + length;
            if (lexer.At(lexer.Position) == 10) lexer.Position++;
            else if (lexer.At(lexer.Position) == 13) { lexer.Position++; if (lexer.At(lexer.Position) == 10) lexer.Position++; }
            Expect("endstream"); Expect("endobj");
            dictionary=CanonicalOptionalObjectDictionary(dictionary, reference);
            var securityHeader=ValidateSecurityStreamFilters(dictionary,false,IsSecurityEmbeddedFile(reference));
            if(!securityHeader.IsCompleted)throw new InvalidOperationException("Synchronous security filter acquisition suspended.");
            return (securityHeader.GetAwaiter().GetResult(), start, length, true);
        }
        finally { lexer.Position = savedPosition; lexer.End = savedEnd; objectCursor = savedCursor; }
    }

    private async ValueTask<(Value Value, long Start, long Length, bool Stream)> ReadImportObjectAsync(Reference reference)
    {
        budget.Storage(512);
        var input = asyncLexer!;
        var savedPosition = input.Position; var savedEnd = input.End;
        try
        {
            budget.Work(1);
            if (!TryAsyncEntry(reference.Object, out var entry) || entry.Generation != reference.Generation
                || entry.Kind is EntryKind.Free or EntryKind.Null) throw budget.Malformed();
            if (entry.Kind == EntryKind.Compressed)
                return (await ResolveAsync(reference, 0).ConfigureAwait(false), 0, 0, false);
            input.End = AsyncObjectEnd(reference.Object); input.Position = entry.Offset;
            if (Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Object
                || Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Generation)
                throw budget.Malformed(entry.Offset);
            await ExpectAsync("obj").ConfigureAwait(false);
            var value = await ReadValueAsync(0).ConfigureAwait(false);
            var next = await input.NextAsync().ConfigureAwait(false);
            if (next.Text != "stream")
            {
                if (next.Text != "endobj") throw budget.Malformed(next.Offset);
                return (await ResolveAsync(reference, 0).ConfigureAwait(false), 0, 0, false);
            }
            var dictionary = RequireDictionary(value);
            var length = await ResolveAsyncResourceValue(Required(dictionary, "Length")).ConfigureAwait(false)
                is Number { Integer: { } count } ? count : throw budget.Malformed(next.Offset);
            if (length < 0) throw budget.Malformed(next.Offset);
            var start = input.Position;
            var first = await input.AtAsync(start).ConfigureAwait(false);
            if (first == 10) start++;
            else if (first == 13 && await input.AtAsync(start + 1).ConfigureAwait(false) == 10) start += 2;
            else throw budget.Malformed(start);
            if (start > input.End || length > input.End - start) throw budget.Malformed(start);
            input.Position = start + length;
            first = await input.AtAsync(input.Position).ConfigureAwait(false);
            if (first == 10) input.Position++;
            else if (first == 13)
            { input.Position++; if (await input.AtAsync(input.Position).ConfigureAwait(false) == 10) input.Position++; }
            await ExpectAsync("endstream").ConfigureAwait(false); await ExpectAsync("endobj").ConfigureAwait(false);
            dictionary=CanonicalOptionalObjectDictionary(dictionary, reference);
            return (await ValidateSecurityStreamFilters(dictionary,true,IsSecurityEmbeddedFile(reference)).ConfigureAwait(false), start, length, true);
        }
        finally { input.End = savedEnd; input.Position = savedPosition; budget.ReleaseStorage(512); }
    }
}
