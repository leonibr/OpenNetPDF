namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private static readonly byte[] sanitizationHiddenModeThreeTextProgram =
        "BT /F1 12 Tf 3 Tr 1 0 0 1 12 20 Tm (Hidden mode-three text) Tj ET"u8.ToArray();
    private static readonly byte[] sanitizationHiddenModeSevenTextProgram =
        "BT /F1 12 Tf 7 Tr 1 0 0 1 12 20 Tm (Hidden mode-seven text) Tj ET"u8.ToArray();
    private static readonly byte[] sanitizationHiddenOffPageTextProgram =
        "BT /F1 12 Tf 0 Tr 1 0 0 1 300 300 Tm (Off-page text) Tj ET"u8.ToArray();
    private static readonly byte[] sanitizationHiddenZeroAlphaTextProgram =
        "q /GS0 gs BT /F1 12 Tf 0 Tr 1 0 0 1 12 20 Tm (Transparent text) Tj ET Q"u8.ToArray();
    private static readonly byte[] sanitizationHiddenZeroAlphaStrokeTextProgram =
        "q /GS0 gs BT /F1 12 Tf 1 Tr 1 0 0 1 12 20 Tm (Transparent stroke text) Tj ET Q"u8.ToArray();
    private static readonly byte[] sanitizationHiddenZeroAlphaFillStrokeTextProgram =
        "q /GS0 gs BT /F1 12 Tf 2 Tr 1 0 0 1 12 20 Tm (Transparent fill-stroke text) Tj ET Q"u8.ToArray();
    private static readonly byte[] sanitizationHiddenZeroAlphaFillClipTextProgram =
        "q /GS0 gs BT /F1 12 Tf 4 Tr 1 0 0 1 12 20 Tm (Transparent fill-clip text) Tj ET Q"u8.ToArray();
    private static readonly byte[] sanitizationHiddenZeroAlphaStrokeClipTextProgram =
        "q /GS0 gs BT /F1 12 Tf 5 Tr 1 0 0 1 12 20 Tm (Transparent stroke-clip text) Tj ET Q"u8.ToArray();
    private static readonly byte[] sanitizationHiddenZeroAlphaFillStrokeClipTextProgram =
        "q /GS0 gs BT /F1 12 Tf 6 Tr 1 0 0 1 12 20 Tm (Transparent fill-stroke-clip text) Tj ET Q"u8.ToArray();
    private static readonly byte[] sanitizationHiddenOptionalContentTextProgram =
        "/OC /OC0 BDC BT /F1 12 Tf 1 0 0 1 12 20 Tm (Hidden optional-content text) Tj ET EMC"u8.ToArray();

    private bool AdmitSanitizationHiddenPageText(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || !TryGet(page, "Contents", out var rawContents)) return false;
        bool optionalContentProfile = TryGet(page, "Resources", out var candidateResourcesValue)
            && candidateResourcesValue is Dictionary candidateResources
            && TryGet(candidateResources, "Properties", out _);
        Array? contentArray = rawContents as Array;
        Reference? contentsArrayIdentity = null;
        Reference? companionContentIdentity = null;
        (Value Value, long Start, long Length, bool Stream)? validatedContent = null;
        var validatedHiddenText = false;
        var validatedOffPageText = false;
        string? validatedZeroAlphaKey = null;
        if (rawContents is Reference contentsReference)
        {
            var resolvedContents = ReadImportObject(contentsReference);
            if (resolvedContents.Stream) validatedContent = resolvedContents;
            else if (resolvedContents.Value is Array indirectArray)
            {
                contentArray = indirectArray;
                contentsArrayIdentity = contentsReference;
            }
            else throw UnsupportedHiddenPageText();
        }
        if (contentArray is { Items.Count: 0 }) return false;

        Reference contentReference;
        if (rawContents is Reference directContent && validatedContent is not null)
            contentReference = directContent;
        else if (contentArray is { Items.Count: 1 }
            && contentArray.Items[0] is Reference arrayContent) contentReference = arrayContent;
        else if (contentArray is { Items.Count: 2 } companionArray)
        {
            Reference? hiddenContent = null;
            var emptyStreams = 0;
            foreach (var item in companionArray.Items)
            {
                if (item is not Reference streamReference) throw UnsupportedHiddenPageText();
                var candidate = ReadImportObject(streamReference);
                if (!candidate.Stream || candidate.Value is not Dictionary candidateDictionary
                    || !SanitizationHiddenPageTextStreamHeader(candidateDictionary)) throw UnsupportedHiddenPageText();
                if (candidate.Length == 0)
                {
                    if (candidateDictionary.Items.Count != 1
                        || !SanitizationStreamBodyMatches(candidate.Start, candidate.Length, [])) throw UnsupportedHiddenPageText();
                    emptyStreams++;
                    companionContentIdentity = streamReference;
                }
                else if (hiddenContent is null)
                {
                    var match = SanitizationHiddenPageTextStreamMatchesCandidate(streamReference, candidate,
                        optionalContentProfile, allowFilteredAlphaProfile: true);
                    if (!match.Matches) throw UnsupportedHiddenPageText();
                    hiddenContent = streamReference;
                    validatedContent = candidate;
                    validatedHiddenText = true;
                    validatedOffPageText = match.OffPage;
                    validatedZeroAlphaKey = match.AlphaKey;
                }
                else throw UnsupportedHiddenPageText();
            }
            if (hiddenContent is null || emptyStreams != 1) throw UnsupportedHiddenPageText();
            contentReference = hiddenContent;
        }
        else throw UnsupportedHiddenPageText();

        var content = validatedContent ?? ReadImportObject(contentReference);
        if (!content.Stream || !SanitizationHiddenPageTextStreamHeader(content.Value)) throw UnsupportedHiddenPageText();
        if (content.Length == 0)
        {
            if (((Dictionary)content.Value).Items.Count != 1) throw UnsupportedHiddenPageText();
            if (!SanitizationStreamBodyMatches(content.Start, content.Length, [])) throw UnsupportedHiddenPageText();
            return false;
        }
        if (!validatedHiddenText)
        {
            var match = SanitizationHiddenPageTextStreamMatchesCandidate(contentReference, content,
                optionalContentProfile, allowFilteredAlphaProfile: contentArray is null or { Items.Count: 1 });
            if (!match.Matches) throw UnsupportedHiddenPageText();
            validatedOffPageText = match.OffPage;
            validatedZeroAlphaKey = match.AlphaKey;
        }
        if (!sanitizationHiddenContentSelected || sanitizationMetadataSelected || sanitizationAttachmentsSelected
            || sanitizationActionsSelected || pageIndex != 0 || importSelection is not { Length: 1 }
            || validatedZeroAlphaKey is not null && contentArray is { Items.Count: not (1 or 2) }
            || depth != 1 || parent is null || parent.Parent is not null
            || validatedOffPageText && parent.Crop is not null || page.Items.Count != 5
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)) throw UnsupportedHiddenPageText();

        Reference? descendantFontReference = null;
        Reference[]? fontClosure = null;
        if (!TryGet(resources, "Font", out var rawFonts) || rawFonts is not Dictionary fonts
            || fonts.Items.Count != 1 || !TryGet(fonts, "F1", out var rawFont)
            || rawFont is not Reference fontReference || fontReference == contentReference
            || fontReference == pageParent
            || !SanitizationHiddenFont(fontReference, validatedOffPageText, depth, out descendantFontReference, out fontClosure)
            || descendantFontReference == contentReference || descendantFontReference == pageParent
            || descendantFontReference == fontReference
            || fontClosure?.Any(owner => owner == contentReference || owner == pageParent || owner == fontReference
                || owner == descendantFontReference) == true)
            throw UnsupportedHiddenPageText();
        if (validatedZeroAlphaKey is { } zeroAlphaKey)
        {
            if (resources.Items.Count != 2 || !TryGet(resources, "ExtGState", out var rawGraphicsStates)
                || rawGraphicsStates is not Dictionary graphicsStates || graphicsStates.Items.Count != 1
                || !TryGet(graphicsStates, "GS0", out var rawGraphicsState) || rawGraphicsState is not Reference graphicsStateReference
                || graphicsStateReference == contentReference || graphicsStateReference == fontReference
                || graphicsStateReference == pageParent || !SanitizationHiddenZeroAlphaGraphicsState(graphicsStateReference, zeroAlphaKey))
                throw UnsupportedHiddenPageText();
        }
        else if (optionalContentProfile)
        {
            if (resources.Items.Count != 2 || !TryGet(resources, "Properties", out var rawProperties)
                || rawProperties is not Dictionary propertyResources || propertyResources.Items.Count != 1
                || !TryGet(propertyResources, "OC0", out var rawMembership) || rawMembership is not Reference membershipReference)
                throw UnsupportedHiddenPageText();
            var optionalContext = sourceOptionalContent;
            Reference? expectedGroupReference = null;
            PdfOptionalContentPolicy? exactPageTextMembershipPolicy = null;
            if (optionalContext is { Active: true, Groups.Count: > 0 } singleGroupContext)
            {
                expectedGroupReference = singleGroupContext.Groups[0].Identity;
                if (OptionalFindGroup(singleGroupContext, membershipReference) is null
                    && singleGroupContext.Members.Count == 1
                    && singleGroupContext.Members[0].Identity == membershipReference)
                    exactPageTextMembershipPolicy = singleGroupContext.Members[0].Membership.Policy;
            }
            if (membershipReference == contentReference || membershipReference == fontReference
                || membershipReference == pageParent
                || !IsHiddenOptionalContentMembership(membershipReference,
                    "I65-hidden-optional-content-page-text-unsupported",
                    "I65-hidden-optional-content-page-text-visible-unsupported",
                    () => budget.Work(1, content.Start),
                    allowAllGroupsOffBaseState: exactPageTextMembershipPolicy is PdfOptionalContentPolicy.AnyOn
                        or PdfOptionalContentPolicy.AllOn,
                    expectedGroupReference: expectedGroupReference,
                    allowExactFormMembershipDictionary: exactPageTextMembershipPolicy is not null,
                    allowAllOnMembership: exactPageTextMembershipPolicy == PdfOptionalContentPolicy.AllOn,
                    allowAnyOffAllOffMembership: exactPageTextMembershipPolicy is PdfOptionalContentPolicy.AnyOff
                        or PdfOptionalContentPolicy.AllOff,
                    allowMultipleGroupOffPolicyMembership: exactPageTextMembershipPolicy is not null,
                    allowIndirectMultiGroupMembershipArray: exactPageTextMembershipPolicy is not null,
                    exactPageTextMembershipPolicy: exactPageTextMembershipPolicy)
                    .GetAwaiter().GetResult())
                throw UnsupportedHiddenPageText();
        }
        else if (resources.Items.Count != 1) throw UnsupportedHiddenPageText();

        CaptureSanitizationHiddenPageText(contentReference, fontReference, descendantFontReference, fontClosure,
            contentsArrayIdentity, companionContentIdentity);
        return true;
    }

    private async ValueTask<bool> AdmitSanitizationHiddenPageTextAsync(int pageIndex, int depth,
        Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || !TryGet(page, "Contents", out var rawContents)) return false;
        bool optionalContentProfile = TryGet(page, "Resources", out var candidateResourcesValue)
            && candidateResourcesValue is Dictionary candidateResources
            && TryGet(candidateResources, "Properties", out _);
        Array? contentArray = rawContents as Array;
        Reference? contentsArrayIdentity = null;
        Reference? companionContentIdentity = null;
        (Value Value, long Start, long Length, bool Stream)? validatedContent = null;
        var validatedHiddenText = false;
        var validatedOffPageText = false;
        string? validatedZeroAlphaKey = null;
        if (rawContents is Reference contentsReference)
        {
            var resolvedContents = await ReadImportObjectAsync(contentsReference).ConfigureAwait(false);
            if (resolvedContents.Stream) validatedContent = resolvedContents;
            else if (resolvedContents.Value is Array indirectArray)
            {
                contentArray = indirectArray;
                contentsArrayIdentity = contentsReference;
            }
            else throw UnsupportedHiddenPageText();
        }
        if (contentArray is { Items.Count: 0 }) return false;

        Reference contentReference;
        if (rawContents is Reference directContent && validatedContent is not null)
            contentReference = directContent;
        else if (contentArray is { Items.Count: 1 }
            && contentArray.Items[0] is Reference arrayContent) contentReference = arrayContent;
        else if (contentArray is { Items.Count: 2 } companionArray)
        {
            Reference? hiddenContent = null;
            var emptyStreams = 0;
            foreach (var item in companionArray.Items)
            {
                if (item is not Reference streamReference) throw UnsupportedHiddenPageText();
                var candidate = await ReadImportObjectAsync(streamReference).ConfigureAwait(false);
                if (!candidate.Stream || candidate.Value is not Dictionary candidateDictionary
                    || !SanitizationHiddenPageTextStreamHeader(candidateDictionary)) throw UnsupportedHiddenPageText();
                if (candidate.Length == 0)
                {
                    if (candidateDictionary.Items.Count != 1
                        || !await SanitizationStreamBodyMatchesAsync(candidate.Start, candidate.Length, []).ConfigureAwait(false))
                        throw UnsupportedHiddenPageText();
                    emptyStreams++;
                    companionContentIdentity = streamReference;
                }
                else if (hiddenContent is null)
                {
                    var match = await SanitizationHiddenPageTextStreamMatchesCandidateAsync(streamReference, candidate,
                        optionalContentProfile, allowFilteredAlphaProfile: true).ConfigureAwait(false);
                    if (!match.Matches) throw UnsupportedHiddenPageText();
                    hiddenContent = streamReference;
                    validatedContent = candidate;
                    validatedHiddenText = true;
                    validatedOffPageText = match.OffPage;
                    validatedZeroAlphaKey = match.AlphaKey;
                }
                else throw UnsupportedHiddenPageText();
            }
            if (hiddenContent is null || emptyStreams != 1) throw UnsupportedHiddenPageText();
            contentReference = hiddenContent;
        }
        else throw UnsupportedHiddenPageText();

        var content = validatedContent ?? await ReadImportObjectAsync(contentReference).ConfigureAwait(false);
        if (!content.Stream || !SanitizationHiddenPageTextStreamHeader(content.Value)) throw UnsupportedHiddenPageText();
        if (content.Length == 0)
        {
            if (((Dictionary)content.Value).Items.Count != 1) throw UnsupportedHiddenPageText();
            if (!await SanitizationStreamBodyMatchesAsync(content.Start, content.Length, []).ConfigureAwait(false))
                throw UnsupportedHiddenPageText();
            return false;
        }
        if (!validatedHiddenText)
        {
            var match = await SanitizationHiddenPageTextStreamMatchesCandidateAsync(contentReference, content,
                optionalContentProfile, allowFilteredAlphaProfile: contentArray is null or { Items.Count: 1 }).ConfigureAwait(false);
            if (!match.Matches) throw UnsupportedHiddenPageText();
            validatedOffPageText = match.OffPage;
            validatedZeroAlphaKey = match.AlphaKey;
        }
        if (sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1
            || validatedZeroAlphaKey is not null && contentArray is { Items.Count: not (1 or 2) }
            || parent is null || parent.Parent is not null
            || validatedOffPageText && parent.Crop is not null || page.Items.Count != 5
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _))
            throw UnsupportedHiddenPageText();

        Reference? descendantFontReference = null;
        Reference[]? fontClosure = null;
        if (!TryGet(resources, "Font", out var rawFonts) || rawFonts is not Dictionary fonts
            || fonts.Items.Count != 1 || !TryGet(fonts, "F1", out var rawFont)
            || rawFont is not Reference fontReference || fontReference == contentReference
            || fontReference == pageParent
            || !await SanitizationHiddenFontAsync(fontReference, validatedOffPageText, depth,
                (value, closure) => { descendantFontReference = value; fontClosure = closure; }).ConfigureAwait(false)
            || descendantFontReference == contentReference || descendantFontReference == pageParent
            || descendantFontReference == fontReference
            || fontClosure?.Any(owner => owner == contentReference || owner == pageParent || owner == fontReference
                || owner == descendantFontReference) == true)
            throw UnsupportedHiddenPageText();
        if (validatedZeroAlphaKey is { } zeroAlphaKey)
        {
            if (resources.Items.Count != 2 || !TryGet(resources, "ExtGState", out var rawGraphicsStates)
                || rawGraphicsStates is not Dictionary graphicsStates || graphicsStates.Items.Count != 1
                || !TryGet(graphicsStates, "GS0", out var rawGraphicsState) || rawGraphicsState is not Reference graphicsStateReference
                || graphicsStateReference == contentReference || graphicsStateReference == fontReference
                || graphicsStateReference == pageParent
                || !await SanitizationHiddenZeroAlphaGraphicsStateAsync(graphicsStateReference, zeroAlphaKey).ConfigureAwait(false))
                throw UnsupportedHiddenPageText();
        }
        else if (optionalContentProfile)
        {
            if (resources.Items.Count != 2 || !TryGet(resources, "Properties", out var rawProperties)
                || rawProperties is not Dictionary propertyResources || propertyResources.Items.Count != 1
                || !TryGet(propertyResources, "OC0", out var rawMembership) || rawMembership is not Reference membershipReference)
                throw UnsupportedHiddenPageText();
            var optionalContext = sourceOptionalContent;
            Reference? expectedGroupReference = null;
            PdfOptionalContentPolicy? exactPageTextMembershipPolicy = null;
            if (optionalContext is { Active: true, Groups.Count: > 0 } singleGroupContext)
            {
                expectedGroupReference = singleGroupContext.Groups[0].Identity;
                if (OptionalFindGroup(singleGroupContext, membershipReference) is null
                    && singleGroupContext.Members.Count == 1
                    && singleGroupContext.Members[0].Identity == membershipReference)
                    exactPageTextMembershipPolicy = singleGroupContext.Members[0].Membership.Policy;
            }
            if (membershipReference == contentReference || membershipReference == fontReference
                || membershipReference == pageParent
                || !await IsHiddenOptionalContentMembership(membershipReference,
                    "I65-hidden-optional-content-page-text-unsupported",
                    "I65-hidden-optional-content-page-text-visible-unsupported",
                    () => budget.Work(1, content.Start),
                    allowAllGroupsOffBaseState: exactPageTextMembershipPolicy is PdfOptionalContentPolicy.AnyOn
                        or PdfOptionalContentPolicy.AllOn,
                    expectedGroupReference: expectedGroupReference,
                    allowExactFormMembershipDictionary: exactPageTextMembershipPolicy is not null,
                    allowAllOnMembership: exactPageTextMembershipPolicy == PdfOptionalContentPolicy.AllOn,
                    allowAnyOffAllOffMembership: exactPageTextMembershipPolicy is PdfOptionalContentPolicy.AnyOff
                        or PdfOptionalContentPolicy.AllOff,
                    allowMultipleGroupOffPolicyMembership: exactPageTextMembershipPolicy is not null,
                    allowIndirectMultiGroupMembershipArray: exactPageTextMembershipPolicy is not null,
                    exactPageTextMembershipPolicy: exactPageTextMembershipPolicy)
                    .ConfigureAwait(false))
                throw UnsupportedHiddenPageText();
        }
        else if (resources.Items.Count != 1) throw UnsupportedHiddenPageText();

        CaptureSanitizationHiddenPageText(contentReference, fontReference, descendantFontReference, fontClosure,
            contentsArrayIdentity, companionContentIdentity);
        return true;
    }

    private bool SanitizationHiddenTypeOneFont(Reference reference, bool visibleOffPage)
    {
        var font = ReadImportObject(reference);
        return !font.Stream && font.Value is Dictionary dictionary && dictionary.Items.Count == 3
            && TryGet(dictionary, "Type", out var type) && type is Name typeName && Matches(typeName.Bytes, "Font")
            && TryGet(dictionary, "Subtype", out var subtype) && subtype is Name subtypeName && Matches(subtypeName.Bytes, "Type1")
            && TryGet(dictionary, "BaseFont", out var baseFont) && baseFont is Name baseFontName
            && (visibleOffPage ? Matches(baseFontName.Bytes, "Helvetica") : SanitizationStandardBase14Font(baseFontName));
    }

    private bool SanitizationHiddenFont(Reference reference, bool visibleOffPage, int depth, out Reference? descendant,
        out Reference[]? closure)
    {
        descendant = null;
        closure = null;
        if (SanitizationHiddenTypeOneFont(reference, visibleOffPage)) return true;
        if (visibleOffPage) return false;
        var font = ReadImportObject(reference);
        if (font.Stream || font.Value is not Dictionary dictionary) return false;
        budget.Work(dictionary.Items.Count + 1L, font.Start);
        if (dictionary.Items.Count is < 5 or > 6
            || !TryGet(dictionary, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Font")
            || !TryGet(dictionary, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "Type0")
            || !TryGet(dictionary, "BaseFont", out var baseFont) || baseFont is not Name { Bytes.Length: > 0 }
            || !TryGet(dictionary, "Encoding", out var encoding) || encoding is not Name encodingName || !Matches(encodingName.Bytes, "Identity-H")
            || !TryGet(dictionary, "DescendantFonts", out var descendants) || descendants is not Array { Items.Count: 1 } array
            || array.Items[0] is not Reference descendantReference) return false;
        foreach (var entry in dictionary.Items)
            if (!Matches(entry.Key, "Type") && !Matches(entry.Key, "Subtype") && !Matches(entry.Key, "BaseFont")
                && !Matches(entry.Key, "Encoding") && !Matches(entry.Key, "DescendantFonts")
                && !Matches(entry.Key, "ToUnicode")) return false;
        var closureOwners = new List<Reference>(4);
        if (TryGet(dictionary, "ToUnicode", out var toUnicodeValue))
        {
            if (toUnicodeValue is not Reference toUnicode || toUnicode == reference || toUnicode == descendantReference) return false;
            if (depth + 2 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceDepth", font.Start);
            var unicode = ReadImportObject(toUnicode);
            if (!unicode.Stream) return false;
            closureOwners.Add(toUnicode);
        }
        budget.Work(1, font.Start);
        if (depth + 2 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceDepth", font.Start);
        if (descendantReference == reference) return false;
        var cidFont = ReadImportObject(descendantReference);
        if (cidFont.Stream || cidFont.Value is not Dictionary cidDictionary) return false;
        budget.Work(cidDictionary.Items.Count + 1L, cidFont.Start);
        if (cidDictionary.Items.Count < 4 || cidDictionary.Items.Count > 8
            || !TryGet(cidDictionary, "Type", out var cidType) || cidType is not Name cidTypeName || !Matches(cidTypeName.Bytes, "Font")
            || !TryGet(cidDictionary, "Subtype", out var cidSubtype) || cidSubtype is not Name cidSubtypeName
                || !(Matches(cidSubtypeName.Bytes, "CIDFontType0") || Matches(cidSubtypeName.Bytes, "CIDFontType2"))
            || !TryGet(cidDictionary, "BaseFont", out var cidBaseFont) || cidBaseFont is not Name { Bytes.Length: > 0 }
            || !TryGet(cidDictionary, "CIDSystemInfo", out var systemInfo) || systemInfo is not Dictionary info
            || info.Items.Count != 3) return false;
        budget.Work(info.Items.Count, cidFont.Start);
        if (!TryGet(info, "Registry", out var registry) || registry is not Text { Bytes: [0x41, 0x64, 0x6f, 0x62, 0x65] }
            || !TryGet(info, "Ordering", out var ordering) || ordering is not Text { Bytes: [0x49, 0x64, 0x65, 0x6e, 0x74, 0x69, 0x74, 0x79] }
            || !TryGet(info, "Supplement", out var supplement) || supplement is not Number { Integer: 0 }) return false;
        foreach (var entry in cidDictionary.Items)
        {
            if (Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype") || Matches(entry.Key, "BaseFont") || Matches(entry.Key, "CIDSystemInfo")) continue;
            if (Matches(entry.Key, "W"))
            {
                if (entry.Value is not Array widths) return false;
                budget.Work(widths.Items.Count, cidFont.Start);
            }
            else if (Matches(entry.Key, "DW"))
            {
                if (entry.Value is not Number width || !double.IsFinite(width.Real)) return false;
            }
            else if (Matches(entry.Key, "CIDToGIDMap"))
            {
                if (!Matches(cidSubtypeName.Bytes, "CIDFontType2")) return false;
                if (entry.Value is Name mapName)
                { if (!Matches(mapName.Bytes, "Identity")) return false; }
                else if (entry.Value is Reference map)
                {
                    if (map == reference || map == descendantReference || closureOwners.Contains(map)
                        || depth + 3 > budget.Limits.MaxReferenceTraversalDepth
                        || !ReadImportObject(map).Stream) return false;
                    closureOwners.Add(map);
                }
                else return false;
            }
            else if (Matches(entry.Key, "FontDescriptor"))
            {
                if (entry.Value is not Reference descriptor || descriptor == reference || descriptor == descendantReference
                    || closureOwners.Contains(descriptor)) return false;
                if (depth + 3 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceDepth", cidFont.Start);
                var descriptorObject = ReadImportObject(descriptor);
                if (descriptorObject.Stream || descriptorObject.Value is not Dictionary descriptorDictionary) return false;
                budget.Work(descriptorDictionary.Items.Count + 1L, descriptorObject.Start);
                Reference? program = null;
                foreach (var descriptorEntry in descriptorDictionary.Items)
                {
                    if (Matches(descriptorEntry.Key, "FontFile2") || Matches(descriptorEntry.Key, "FontFile3"))
                    {
                        if (program is not null || descriptorEntry.Value is not Reference programReference
                            || closureOwners.Contains(programReference)
                            || Matches(descriptorEntry.Key, "FontFile2") && !Matches(cidSubtypeName.Bytes, "CIDFontType2")) return false;
                        if (depth + 4 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceDepth", descriptorObject.Start);
                        var programObject = ReadImportObject(programReference);
                        if (!SanitizationHiddenFontProgramCompatible(programObject, cidSubtypeName.Bytes,
                            Matches(descriptorEntry.Key, "FontFile2"))) return false;
                        program = programReference;
                    }
                    else if (!SanitizationHiddenFontDescriptorKey(descriptorEntry.Key)
                        || !SanitizationHiddenFontDescriptorValue(descriptorEntry.Key, descriptorEntry.Value)) return false;
                }
                closureOwners.Add(descriptor);
                if (program is { } programOwner) closureOwners.Add(programOwner);
            }
            else return false;
        }
        if (closureOwners.Count > 4 || closureOwners.Contains(reference) || closureOwners.Contains(descendantReference)) return false;
        descendant = descendantReference;
        closure = closureOwners.Count == 0 ? null : [.. closureOwners];
        return true;
    }

    private async ValueTask<bool> SanitizationHiddenFontAsync(Reference reference, bool visibleOffPage, int depth,
        Action<Reference?, Reference[]?> captureDescendant)
    {
        if (await SanitizationHiddenTypeOneFontAsync(reference, visibleOffPage).ConfigureAwait(false))
        { captureDescendant(null, null); return true; }
        if (visibleOffPage) return false;
        var font = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        if (font.Stream || font.Value is not Dictionary dictionary) return false;
        budget.Work(dictionary.Items.Count + 1L, font.Start);
        if (dictionary.Items.Count is < 5 or > 6
            || !TryGet(dictionary, "Type", out var type) || type is not Name typeName || !Matches(typeName.Bytes, "Font")
            || !TryGet(dictionary, "Subtype", out var subtype) || subtype is not Name subtypeName || !Matches(subtypeName.Bytes, "Type0")
            || !TryGet(dictionary, "BaseFont", out var baseFont) || baseFont is not Name { Bytes.Length: > 0 }
            || !TryGet(dictionary, "Encoding", out var encoding) || encoding is not Name encodingName || !Matches(encodingName.Bytes, "Identity-H")
            || !TryGet(dictionary, "DescendantFonts", out var descendants) || descendants is not Array { Items.Count: 1 } array
            || array.Items[0] is not Reference descendantReference) return false;
        foreach (var entry in dictionary.Items)
            if (!Matches(entry.Key, "Type") && !Matches(entry.Key, "Subtype") && !Matches(entry.Key, "BaseFont")
                && !Matches(entry.Key, "Encoding") && !Matches(entry.Key, "DescendantFonts")
                && !Matches(entry.Key, "ToUnicode")) return false;
        var closureOwners = new List<Reference>(4);
        if (TryGet(dictionary, "ToUnicode", out var toUnicodeValue))
        {
            if (toUnicodeValue is not Reference toUnicode || toUnicode == reference || toUnicode == descendantReference) return false;
            if (depth + 2 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceDepth", font.Start);
            var unicode = await ReadImportObjectAsync(toUnicode).ConfigureAwait(false);
            if (!unicode.Stream) return false;
            closureOwners.Add(toUnicode);
        }
        budget.Work(1, font.Start);
        if (depth + 2 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceDepth", font.Start);
        if (descendantReference == reference) return false;
        var cidFont = await ReadImportObjectAsync(descendantReference).ConfigureAwait(false);
        if (cidFont.Stream || cidFont.Value is not Dictionary cidDictionary) return false;
        budget.Work(cidDictionary.Items.Count + 1L, cidFont.Start);
        if (cidDictionary.Items.Count < 4 || cidDictionary.Items.Count > 8
            || !TryGet(cidDictionary, "Type", out var cidType) || cidType is not Name cidTypeName || !Matches(cidTypeName.Bytes, "Font")
            || !TryGet(cidDictionary, "Subtype", out var cidSubtype) || cidSubtype is not Name cidSubtypeName
                || !(Matches(cidSubtypeName.Bytes, "CIDFontType0") || Matches(cidSubtypeName.Bytes, "CIDFontType2"))
            || !TryGet(cidDictionary, "BaseFont", out var cidBaseFont) || cidBaseFont is not Name { Bytes.Length: > 0 }
            || !TryGet(cidDictionary, "CIDSystemInfo", out var systemInfo) || systemInfo is not Dictionary info
            || info.Items.Count != 3) return false;
        budget.Work(info.Items.Count, cidFont.Start);
        if (!TryGet(info, "Registry", out var registry) || registry is not Text { Bytes: [0x41, 0x64, 0x6f, 0x62, 0x65] }
            || !TryGet(info, "Ordering", out var ordering) || ordering is not Text { Bytes: [0x49, 0x64, 0x65, 0x6e, 0x74, 0x69, 0x74, 0x79] }
            || !TryGet(info, "Supplement", out var supplement) || supplement is not Number { Integer: 0 }) return false;
        foreach (var entry in cidDictionary.Items)
        {
            if (Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype") || Matches(entry.Key, "BaseFont") || Matches(entry.Key, "CIDSystemInfo")) continue;
            if (Matches(entry.Key, "W"))
            {
                if (entry.Value is not Array widths) return false;
                budget.Work(widths.Items.Count, cidFont.Start);
            }
            else if (Matches(entry.Key, "DW"))
            {
                if (entry.Value is not Number width || !double.IsFinite(width.Real)) return false;
            }
            else if (Matches(entry.Key, "CIDToGIDMap"))
            {
                if (!Matches(cidSubtypeName.Bytes, "CIDFontType2")) return false;
                if (entry.Value is Name mapName)
                { if (!Matches(mapName.Bytes, "Identity")) return false; }
                else if (entry.Value is Reference map)
                {
                    if (map == reference || map == descendantReference || closureOwners.Contains(map)
                        || depth + 3 > budget.Limits.MaxReferenceTraversalDepth
                        || !(await ReadImportObjectAsync(map).ConfigureAwait(false)).Stream) return false;
                    closureOwners.Add(map);
                }
                else return false;
            }
            else if (Matches(entry.Key, "FontDescriptor"))
            {
                if (entry.Value is not Reference descriptor || descriptor == reference || descriptor == descendantReference
                    || closureOwners.Contains(descriptor)) return false;
                if (depth + 3 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceDepth", cidFont.Start);
                var descriptorObject = await ReadImportObjectAsync(descriptor).ConfigureAwait(false);
                if (descriptorObject.Stream || descriptorObject.Value is not Dictionary descriptorDictionary) return false;
                budget.Work(descriptorDictionary.Items.Count + 1L, descriptorObject.Start);
                Reference? program = null;
                foreach (var descriptorEntry in descriptorDictionary.Items)
                {
                    if (Matches(descriptorEntry.Key, "FontFile2") || Matches(descriptorEntry.Key, "FontFile3"))
                    {
                        if (program is not null || descriptorEntry.Value is not Reference programReference
                            || closureOwners.Contains(programReference)
                            || Matches(descriptorEntry.Key, "FontFile2") && !Matches(cidSubtypeName.Bytes, "CIDFontType2")) return false;
                        if (depth + 4 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceDepth", descriptorObject.Start);
                        var programObject = await ReadImportObjectAsync(programReference).ConfigureAwait(false);
                        if (!SanitizationHiddenFontProgramCompatible(programObject, cidSubtypeName.Bytes,
                            Matches(descriptorEntry.Key, "FontFile2"))) return false;
                        program = programReference;
                    }
                    else if (!SanitizationHiddenFontDescriptorKey(descriptorEntry.Key)
                        || !SanitizationHiddenFontDescriptorValue(descriptorEntry.Key, descriptorEntry.Value)) return false;
                }
                closureOwners.Add(descriptor);
                if (program is { } programOwner) closureOwners.Add(programOwner);
            }
            else return false;
        }
        if (closureOwners.Count > 4 || closureOwners.Contains(reference) || closureOwners.Contains(descendantReference)) return false;
        captureDescendant(descendantReference, closureOwners.Count == 0 ? null : [.. closureOwners]);
        return true;
    }

    private bool SanitizationHiddenFontDescriptorKey(byte[] key)
        => Matches(key, "Type") || Matches(key, "FontName") || Matches(key, "Flags")
            || Matches(key, "FontBBox") || Matches(key, "ItalicAngle") || Matches(key, "Ascent")
            || Matches(key, "Descent") || Matches(key, "Leading") || Matches(key, "CapHeight")
            || Matches(key, "XHeight") || Matches(key, "StemV") || Matches(key, "StemH")
            || Matches(key, "AvgWidth") || Matches(key, "MaxWidth") || Matches(key, "MissingWidth")
            || Matches(key, "FontWeight") || Matches(key, "FontStretch");

    private bool SanitizationHiddenFontDescriptorValue(byte[] key, Value value)
    {
        if (Matches(key, "Type")) return value is Name type && Matches(type.Bytes, "FontDescriptor");
        if (Matches(key, "FontName") || Matches(key, "FontStretch")) return value is Name;
        if (Matches(key, "FontBBox")) return value is Array bounds
            && bounds.Items.Count == 4 && bounds.Items.All(item => item is Number number && double.IsFinite(number.Real));
        return value is Number numeric && double.IsFinite(numeric.Real);
    }

    private bool SanitizationHiddenFontProgramCompatible((Value Value, long Start, long Length, bool Stream) source,
        byte[] cidSubtype, bool fontFile2)
    {
        if (!source.Stream || source.Value is not Dictionary dictionary) return false;
        if (fontFile2) return Matches(cidSubtype, "CIDFontType2");
        if (!TryGet(dictionary, "Subtype", out var subtype) || subtype is not Name subtypeName) return false;
        return Matches(cidSubtype, "CIDFontType2")
            ? Matches(subtypeName.Bytes, "OpenType")
            : Matches(cidSubtype, "CIDFontType0")
                && (Matches(subtypeName.Bytes, "CIDFontType0C") || Matches(subtypeName.Bytes, "OpenType"));
    }

    private async ValueTask<bool> SanitizationHiddenTypeOneFontAsync(Reference reference, bool visibleOffPage)
    {
        var font = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        return !font.Stream && font.Value is Dictionary dictionary && dictionary.Items.Count == 3
            && TryGet(dictionary, "Type", out var type) && type is Name typeName && Matches(typeName.Bytes, "Font")
            && TryGet(dictionary, "Subtype", out var subtype) && subtype is Name subtypeName && Matches(subtypeName.Bytes, "Type1")
            && TryGet(dictionary, "BaseFont", out var baseFont) && baseFont is Name baseFontName
            && (visibleOffPage ? Matches(baseFontName.Bytes, "Helvetica") : SanitizationStandardBase14Font(baseFontName));
    }

    private bool SanitizationStandardBase14Font(Name name)
        => Matches(name.Bytes, "Times-Roman") || Matches(name.Bytes, "Times-Bold")
            || Matches(name.Bytes, "Times-Italic") || Matches(name.Bytes, "Times-BoldItalic")
            || Matches(name.Bytes, "Helvetica") || Matches(name.Bytes, "Helvetica-Bold")
            || Matches(name.Bytes, "Helvetica-Oblique") || Matches(name.Bytes, "Helvetica-BoldOblique")
            || Matches(name.Bytes, "Courier") || Matches(name.Bytes, "Courier-Bold")
            || Matches(name.Bytes, "Courier-Oblique") || Matches(name.Bytes, "Courier-BoldOblique")
            || Matches(name.Bytes, "Symbol") || Matches(name.Bytes, "ZapfDingbats");

    private bool SanitizationHiddenPageTextStreamHeader(Value value)
    {
        if (value is not Dictionary dictionary || !TryGet(dictionary, "Length", out var length)
            || length is not Number { Integer: >= 0 }) return false;
        if (dictionary.Items.Count == 1) return true;
        return dictionary.Items.Count == 2 && TryGet(dictionary, "Filter", out var rawFilter)
            && rawFilter is Name filter && Matches(filter.Bytes, "FlateDecode");
    }

    private bool SanitizationHiddenPageTextStreamMatches(Reference reference,
        (Value Value, long Start, long Length, bool Stream) source, byte[] expectedProgram)
    {
        if (!SanitizationHiddenPageTextStreamHeader(source.Value) || !source.Stream) return false;
        var dictionary = (Dictionary)source.Value;
        if (!TryGet(dictionary, "Filter", out _))
            return source.Length == expectedProgram.Length
                && SanitizationStreamBodyMatches(source.Start, source.Length, expectedProgram);

        ContentLease? lease = null;
        Exception? primary = null;
        try
        {
            lease = new ContentLease(this, reference);
            foreach (var expected in expectedProgram)
            {
                budget.Work(1, source.Start);
                if (lease.ReadByte() != expected) return false;
            }
            if (lease.ReadByte() != -1) return false;
            lease.Close(null, seal: true);
            lease = null;
            return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally { lease?.Close(primary, seal: false); }
    }

    private (bool Matches, bool OffPage, string? AlphaKey) SanitizationHiddenPageTextStreamMatchesCandidate(Reference reference,
        (Value Value, long Start, long Length, bool Stream) source, bool optionalContentProfile,
        bool allowFilteredAlphaProfile)
    {
        if (optionalContentProfile)
            return (SanitizationHiddenPageTextStreamMatches(reference, source,
                sanitizationHiddenOptionalContentTextProgram), false, null);
        if (SanitizationHiddenPageTextStreamMatches(reference, source,
            sanitizationHiddenModeThreeTextProgram)) return (true, false, null);
        if (SanitizationHiddenPageTextStreamMatches(reference, source,
            sanitizationHiddenModeSevenTextProgram)) return (true, false, null);
        if (source.Value is Dictionary dictionary && !TryGet(dictionary, "Filter", out _)
            && SanitizationHiddenPageTextStreamMatches(reference, source,
                sanitizationHiddenOffPageTextProgram)) return (true, true, null);
        if (source.Value is Dictionary alphaDictionary && (allowFilteredAlphaProfile || !TryGet(alphaDictionary, "Filter", out _))
            && SanitizationHiddenPageTextStreamMatches(reference, source,
                sanitizationHiddenZeroAlphaTextProgram)) return (true, false, "ca");
        if (source.Value is Dictionary fillStrokeAlphaDictionary && (allowFilteredAlphaProfile || !TryGet(fillStrokeAlphaDictionary, "Filter", out _))
            && SanitizationHiddenPageTextStreamMatches(reference, source,
                sanitizationHiddenZeroAlphaFillStrokeTextProgram)) return (true, false, "ca+CA");
        if (source.Value is Dictionary fillClipAlphaDictionary && (allowFilteredAlphaProfile || !TryGet(fillClipAlphaDictionary, "Filter", out _))
            && SanitizationHiddenPageTextStreamMatches(reference, source,
                sanitizationHiddenZeroAlphaFillClipTextProgram)) return (true, false, "ca");
        if (source.Value is Dictionary strokeClipAlphaDictionary && (allowFilteredAlphaProfile || !TryGet(strokeClipAlphaDictionary, "Filter", out _))
            && SanitizationHiddenPageTextStreamMatches(reference, source,
                sanitizationHiddenZeroAlphaStrokeClipTextProgram)) return (true, false, "CA");
        if (source.Value is Dictionary fillStrokeClipAlphaDictionary && (allowFilteredAlphaProfile || !TryGet(fillStrokeClipAlphaDictionary, "Filter", out _))
            && SanitizationHiddenPageTextStreamMatches(reference, source,
                sanitizationHiddenZeroAlphaFillStrokeClipTextProgram)) return (true, false, "ca+CA");
        return (source.Value is Dictionary strokeAlphaDictionary
            && (allowFilteredAlphaProfile || !TryGet(strokeAlphaDictionary, "Filter", out _))
            && SanitizationHiddenPageTextStreamMatches(reference, source,
                sanitizationHiddenZeroAlphaStrokeTextProgram), false, "CA");
    }

    private bool SanitizationHiddenZeroAlphaGraphicsState(Reference reference, string alphaKey)
    {
        var graphicsState = ReadImportObject(reference);
        if (graphicsState.Stream || graphicsState.Value is not Dictionary dictionary
            || !TryGet(dictionary, "Type", out var type) || type is not Name typeName
            || !Matches(typeName.Bytes, "ExtGState")) return false;
        var hasBlendMode = TryGet(dictionary, "BM", out var blendMode);
        if (dictionary.Items.Count != (alphaKey == "ca+CA" ? 3 : 2) + (hasBlendMode ? 1 : 0)
            || hasBlendMode && !SanitizationHiddenZeroAlphaBlendMode(blendMode))
            return false;
        if (alphaKey == "ca+CA")
            return TryGet(dictionary, "ca", out var combinedFillAlpha) && combinedFillAlpha is Number { Integer: 0 }
                && TryGet(dictionary, "CA", out var combinedStrokeAlpha) && combinedStrokeAlpha is Number { Integer: 0 };
        if (alphaKey == "ca")
            return TryGet(dictionary, "ca", out var fillAlpha) && fillAlpha is Number { Integer: 0 };
        return alphaKey == "CA" && TryGet(dictionary, "CA", out var strokeAlpha)
            && strokeAlpha is Number { Integer: 0 };
    }

    private async ValueTask<bool> SanitizationHiddenZeroAlphaGraphicsStateAsync(Reference reference, string alphaKey)
    {
        var graphicsState = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        if (graphicsState.Stream || graphicsState.Value is not Dictionary dictionary
            || !TryGet(dictionary, "Type", out var type) || type is not Name typeName
            || !Matches(typeName.Bytes, "ExtGState")) return false;
        var hasBlendMode = TryGet(dictionary, "BM", out var blendMode);
        if (dictionary.Items.Count != (alphaKey == "ca+CA" ? 3 : 2) + (hasBlendMode ? 1 : 0)
            || hasBlendMode && !SanitizationHiddenZeroAlphaBlendMode(blendMode))
            return false;
        if (alphaKey == "ca+CA")
            return TryGet(dictionary, "ca", out var combinedFillAlpha) && combinedFillAlpha is Number { Integer: 0 }
                && TryGet(dictionary, "CA", out var combinedStrokeAlpha) && combinedStrokeAlpha is Number { Integer: 0 };
        if (alphaKey == "ca")
            return TryGet(dictionary, "ca", out var fillAlpha) && fillAlpha is Number { Integer: 0 };
        return alphaKey == "CA" && TryGet(dictionary, "CA", out var strokeAlpha)
            && strokeAlpha is Number { Integer: 0 };
    }

    private bool SanitizationHiddenZeroAlphaBlendMode(Value value)
    {
        if (value is Name blendMode) return SanitizationKnownHiddenZeroAlphaBlendMode(blendMode);
        if (value is not Array { Items.Count: > 0 and <= 17 } blendModes) return false;
        for (int index = 0; index < blendModes.Items.Count; index++)
        {
            budget.Work(1);
            if (blendModes.Items[index] is not Name candidate
                || !SanitizationKnownHiddenZeroAlphaBlendMode(candidate)) return false;
            for (int previous = 0; previous < index; previous++)
            {
                budget.Work(1);
                if (blendModes.Items[previous] is Name prior
                    && candidate.Bytes.AsSpan().SequenceEqual(prior.Bytes)) return false;
            }
        }
        return true;
    }

    private bool SanitizationKnownHiddenZeroAlphaBlendMode(Name blendMode)
        => Matches(blendMode.Bytes, "Normal") || Matches(blendMode.Bytes, "Compatible")
            || Matches(blendMode.Bytes, "Multiply") || Matches(blendMode.Bytes, "Screen")
            || Matches(blendMode.Bytes, "Overlay") || Matches(blendMode.Bytes, "Darken")
            || Matches(blendMode.Bytes, "Lighten") || Matches(blendMode.Bytes, "ColorDodge")
            || Matches(blendMode.Bytes, "ColorBurn") || Matches(blendMode.Bytes, "HardLight")
            || Matches(blendMode.Bytes, "SoftLight") || Matches(blendMode.Bytes, "Difference")
            || Matches(blendMode.Bytes, "Exclusion") || Matches(blendMode.Bytes, "Hue")
            || Matches(blendMode.Bytes, "Saturation") || Matches(blendMode.Bytes, "Color")
            || Matches(blendMode.Bytes, "Luminosity");

    private async ValueTask<bool> SanitizationHiddenPageTextStreamMatchesAsync(Reference reference,
        (Value Value, long Start, long Length, bool Stream) source, byte[] expectedProgram)
    {
        if (!SanitizationHiddenPageTextStreamHeader(source.Value) || !source.Stream) return false;
        var dictionary = (Dictionary)source.Value;
        if (!TryGet(dictionary, "Filter", out _))
            return source.Length == expectedProgram.Length
                && await SanitizationStreamBodyMatchesAsync(source.Start, source.Length,
                    expectedProgram).ConfigureAwait(false);

        AsyncRawVectorLease? lease = null;
        Exception? primary = null;
        try
        {
            lease = await OpenAsyncVectorLease(reference, allowFlate: true).ConfigureAwait(false);
            if (lease.Flate is not { } flate) return false;
            foreach (var expected in expectedProgram)
            {
                budget.Work(1, source.Start);
                if (await flate.ReadByteAsync().ConfigureAwait(false) != expected) return false;
            }
            if (await flate.ReadByteAsync().ConfigureAwait(false) != -1) return false;
            await lease.SealAsync().ConfigureAwait(false);
            lease = null;
            return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (lease is not null && !lease.IsClosed)
                await lease.CloseAsync(true, primary).ConfigureAwait(false);
        }
    }

    private async ValueTask<(bool Matches, bool OffPage, string? AlphaKey)> SanitizationHiddenPageTextStreamMatchesCandidateAsync(Reference reference,
        (Value Value, long Start, long Length, bool Stream) source, bool optionalContentProfile,
        bool allowFilteredAlphaProfile)
    {
        if (optionalContentProfile)
            return (await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
                sanitizationHiddenOptionalContentTextProgram).ConfigureAwait(false), false, null);
        if (await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
            sanitizationHiddenModeThreeTextProgram).ConfigureAwait(false)) return (true, false, null);
        if (await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
            sanitizationHiddenModeSevenTextProgram).ConfigureAwait(false)) return (true, false, null);
        if (source.Value is Dictionary dictionary && !TryGet(dictionary, "Filter", out _)
            && await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
                sanitizationHiddenOffPageTextProgram).ConfigureAwait(false)) return (true, true, null);
        if (source.Value is Dictionary alphaDictionary && (allowFilteredAlphaProfile || !TryGet(alphaDictionary, "Filter", out _))
            && await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
                sanitizationHiddenZeroAlphaTextProgram).ConfigureAwait(false)) return (true, false, "ca");
        if (source.Value is Dictionary fillStrokeAlphaDictionary && (allowFilteredAlphaProfile || !TryGet(fillStrokeAlphaDictionary, "Filter", out _))
            && await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
                sanitizationHiddenZeroAlphaFillStrokeTextProgram).ConfigureAwait(false)) return (true, false, "ca+CA");
        if (source.Value is Dictionary fillClipAlphaDictionary && (allowFilteredAlphaProfile || !TryGet(fillClipAlphaDictionary, "Filter", out _))
            && await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
                sanitizationHiddenZeroAlphaFillClipTextProgram).ConfigureAwait(false)) return (true, false, "ca");
        if (source.Value is Dictionary strokeClipAlphaDictionary && (allowFilteredAlphaProfile || !TryGet(strokeClipAlphaDictionary, "Filter", out _))
            && await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
                sanitizationHiddenZeroAlphaStrokeClipTextProgram).ConfigureAwait(false)) return (true, false, "CA");
        if (source.Value is Dictionary fillStrokeClipAlphaDictionary && (allowFilteredAlphaProfile || !TryGet(fillStrokeClipAlphaDictionary, "Filter", out _))
            && await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
                sanitizationHiddenZeroAlphaFillStrokeClipTextProgram).ConfigureAwait(false)) return (true, false, "ca+CA");
        return (source.Value is Dictionary strokeAlphaDictionary
            && (allowFilteredAlphaProfile || !TryGet(strokeAlphaDictionary, "Filter", out _))
            && await SanitizationHiddenPageTextStreamMatchesAsync(reference, source,
                sanitizationHiddenZeroAlphaStrokeTextProgram).ConfigureAwait(false), false, "CA");
    }

    private void CaptureSanitizationHiddenPageText(Reference content, Reference font, Reference? descendantFont,
        Reference[]? fontClosure, Reference? contentsArray, Reference? companionContent)
    {
        if (sanitizationHiddenPageText is not null || sanitizationHiddenPageTextStorage != 0)
            throw UnsupportedHiddenPageText();
        var storage = 64 + (descendantFont is null ? 0 : 64) + 64L * (fontClosure?.Length ?? 0)
            + (contentsArray is null ? 0 : 64) + (companionContent is null ? 0 : 64);
        budget.Storage(storage);
        sanitizationHiddenPageText = content;
        sanitizationHiddenPageTextFont = font;
        sanitizationHiddenPageTextDescendantFont = descendantFont;
        sanitizationHiddenPageTextFontClosure = fontClosure;
        sanitizationHiddenPageTextCompanion = companionContent;
        sanitizationHiddenPageTextContentsArray = contentsArray;
        sanitizationHiddenPageTextStorage = storage;
    }

    private PdfException UnsupportedHiddenPageText()
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization("I65-hidden-page-text-unsupported")
            : new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-054");
}
