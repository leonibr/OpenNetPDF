namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfPageLinks[]> SourceNavigationLinks(SourceNavigationContext context)
    {
        var pages = new List<PdfPageLinks>();
        var ownedAnnotations = new HashSet<Dictionary>(ReferenceEqualityComparer.Instance);
        context.Reserve(checked(128L + 16L * context.Pages.Count));
        context.Data.OriginalPageLinks = new Value[context.Pages.Count][];
        context.Reserve(checked(128L + 16L * context.Pages.Count));
        context.Data.OriginalPageResources = new Dictionary?[context.Pages.Count];
        if (importCopier is not null)
        {
            context.Reserve(checked(128L + 16L * context.Pages.Count));
            context.Data.OriginalPageInertOptionalContent = new bool[context.Pages.Count][];
        }
        try
        {
            for (int page = 0; page < context.Pages.Count; page++)
            {
                budget.Work(1, context.Origin);
                var source = context.Pages[page];
                context.Data.OriginalPageResources[page] = source.Resources;
                var annotations = await SourceNavigationOptional(context, source.Dictionary, "Annots").ConfigureAwait(false);
                if (annotations is null) { context.Data.OriginalPageLinks[page] = []; continue; }
                if (annotations is not Array array) throw NavigationMalformed(context.Origin);
                context.Reserve(checked(128L + 16L * array.Items.Count));
                var originals = new Value[array.Items.Count]; context.Data.OriginalPageLinks[page] = originals;
                bool[]? inertFlags = null;
                if (importCopier is not null)
                {
                    context.Reserve(checked(128L + array.Items.Count));
                    inertFlags = new bool[array.Items.Count];
                    context.Data.OriginalPageInertOptionalContent[page] = inertFlags;
                }
                var links = new List<PdfLinkAnnotation>();
                for (int i = 0; i < array.Items.Count; i++)
                {
                    context.Node(); context.Reserve(256);
                    var raw = array.Items[i];
                    if (await context.Resolve(raw).ConfigureAwait(false) is not Dictionary link || !ownedAnnotations.Add(link))
                        throw NavigationMalformed(context.Origin);
                    if (context.Asynchronous) await RefuseSourceAttachmentAssociationsAsync(link, context.Origin).ConfigureAwait(false);
                    else RefuseSourceAttachmentAssociations(link, context.Origin);
                    if (await SourceNavigationOptional(context, link, "Subtype").ConfigureAwait(false) is not Name subtype)
                        throw NavigationMalformed(context.Origin);
                    bool isLink = Matches(subtype.Bytes, "Link");
                    bool hasPrimaryAction = TryGet(link, "A", out var rawAction) && rawAction is not Null;
                    if (sanitizationActionsSelected && hasPrimaryAction && !Matches(subtype.Bytes, "Widget") && !isLink)
                        throw NavigationUnsupported(context.Origin);
                    if (Matches(subtype.Bytes, "Widget")) continue; // AcroForm owns widgets and their topology.
                    if (Matches(subtype.Bytes, "Text") || Matches(subtype.Bytes, "Popup") || Matches(subtype.Bytes,"Highlight") || Matches(subtype.Bytes,"Underline") || Matches(subtype.Bytes,"StrikeOut") || Matches(subtype.Bytes,"Squiggly") || Matches(subtype.Bytes,"Ink") || Matches(subtype.Bytes,"Line") || Matches(subtype.Bytes,"Square") || Matches(subtype.Bytes,"Polygon") || Matches(subtype.Bytes,"PolyLine") || Matches(subtype.Bytes,"Stamp") || Matches(subtype.Bytes,"Circle")) continue; // I45 semantic owner, never a link ordinal.
                    if (Matches(subtype.Bytes, "FileAttachment") && sanitizationAttachmentsSelected
                        && sanitizationFileAttachmentAnnotations is { Count: > 0 }) continue;
                    if (links.Count >= context.Limits.MaxLinksPerPage) throw budget.Limit("MaxLinksPerPage", context.Origin);
                    originals[links.Count] = raw;
                    if (!isLink)
                    {
                        if (Matches(subtype.Bytes, "FileAttachment")) throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: context.Origin);
                        throw AnnotationUnsupported(context.Origin);
                    }
                    var type = await SourceNavigationOptional(context, link, "Type").ConfigureAwait(false);
                    if (type is not null && (type is not Name typeName || !Matches(typeName.Bytes, "Annot")))
                        throw NavigationMalformed(context.Origin);
                    if (TryGet(link, "P", out var parent) && parent is not Null
                        && (parent is not Reference parentRef || parentRef != source.Reference)) throw NavigationMalformed(context.Origin);
                    await AdmitSourceStructureObjectParent(link,raw as Reference,context.Asynchronous).ConfigureAwait(false);
                    if (sanitizationActionsSelected)
                        await SourceNavigationReject(context, link, "AF", "AAPL:AKAnnotationID").ConfigureAwait(false);
                    else
                        await SourceNavigationReject(context, link, "AA", "AF", "AAPL:AKAnnotationID").ConfigureAwait(false);
                    if (context.Asynchronous) await ReadOptionalObjectMembershipAsync(link, context.Origin).ConfigureAwait(false);
                    else ReadOptionalObjectMembership(link, context.Origin);
                    foreach (var pair in link.Items)
                    {
                        budget.Work(1, context.Origin);
                        if (SourceNavigationLinkKey(pair.Key)) continue;
                        if (await context.Resolve(pair.Value).ConfigureAwait(false) is not Null) throw NavigationUnsupported(context.Origin);
                    }
                    if (await SourceNavigationOptional(context, link, "Rect").ConfigureAwait(false) is not Array { Items.Count: 4 } rectangle)
                        throw NavigationMalformed(context.Origin);
                    double left = await Coordinate(rectangle.Items[0]).ConfigureAwait(false);
                    double bottom = await Coordinate(rectangle.Items[1]).ConfigureAwait(false);
                    double right = await Coordinate(rectangle.Items[2]).ConfigureAwait(false);
                    double top = await Coordinate(rectangle.Items[3]).ConfigureAwait(false);
                    if (left >= right || bottom >= top) throw NavigationMalformed(context.Origin);
                    string? contents = null;
                    if (await SourceNavigationOptional(context, link, "Contents").ConfigureAwait(false) is { } text)
                        contents = SourceNavigationText(context, text);
                    long flags = 0;
                    if (await SourceNavigationOptional(context, link, "F").ConfigureAwait(false) is { } flagsValue)
                    {
                        if (flagsValue is not Number { Integer: >= 0 and <= int.MaxValue } bits) throw NavigationMalformed(context.Origin);
                        flags = bits.Integer!.Value;
                    }
                    bool inertAppearance = await SourceNavigationLinkStyle(context, link, source.Resources, page,raw as Reference).ConfigureAwait(false);
                    if (inertFlags is not null)
                        inertFlags[links.Count] = inertAppearance || sourceOptionalContent is not { Active: true }
                            && TryGet(link, "OC", out var rawMembership)
                            && await context.Resolve(rawMembership).ConfigureAwait(false) is not Null;
                    PdfNavigationTarget? target;
                    if (sanitizationActionsSelected && hasPrimaryAction)
                    {
                        if (TryGet(link, "Dest", out _))
                            throw NavigationUnsupported(context.Origin);
                        CaptureSanitizationLinkPrimaryAction(context.Origin);
                        target = null;
                    }
                    else target = await SourceNavigationReadTarget(context, link, true).ConfigureAwait(false);
                    context.Reserve(256, true);
                    string? membership = null;
                    if (TryGet(link, "OC", out var optional) && await context.Resolve(optional).ConfigureAwait(false) is not Null)
                    {
                        var id = context.Asynchronous ? await ReadSourceOptionalMembershipAsync(optional, context.Origin).ConfigureAwait(false)
                            : ReadSourceOptionalMembership(optional, context.Origin);
                        if (id is not null)
                        {
                            if (id.Length > context.Limits.MaxNavigationTextBytes - context.TextBytes)
                                throw budget.Limit("MaxNavigationTextBytes", context.Origin);
                            context.Reserve(checked(128L + 2L * id.Length), true);
                            membership = string.Create(id.Length, (Id: id, Context: context), static (output, state) =>
                            {
                                for (int at = 0; at < output.Length; at++)
                                { state.Context.Owner.budget.Work(1, state.Context.Origin); output[at] = state.Id[at]; }
                            });
                            context.TextBytes += id.Length;
                        }
                    }
                    var value = new PdfLinkAnnotation(new(left, bottom, right, top), target, contents, (flags & 4) != 0)
                    { OptionalContentMembershipId = membership };
                    context.Add(links, value, context.Limits.MaxLinksPerPage);
                }
                // Native style indexes follow the public link projection, never
                // the original mixed Widget/Link annotation offsets.
                context.Reserve(128L + 16L * links.Count);
                var compact = new Value[links.Count];
                for (int i = 0; i < compact.Length; i++) { budget.Work(1, context.Origin); compact[i] = originals[i]; }
                context.Data.OriginalPageLinks[page] = compact;
                if (inertFlags is not null)
                {
                    context.Reserve(128L + links.Count);
                    var compactFlags = new bool[links.Count];
                    for (int i = 0; i < compactFlags.Length; i++) { budget.Work(1, context.Origin); compactFlags[i] = inertFlags[i]; }
                    context.Data.OriginalPageInertOptionalContent[page] = compactFlags;
                }
                context.Reserve(128, true);
                context.Add(pages, new(page, context.Snapshot(links), true), context.Limits.MaxNavigationNodes);
                links.Clear();
            }
            return context.Snapshot(pages);
        }
        finally { pages.Clear(); ownedAnnotations.Clear(); }

        async ValueTask<double> Coordinate(Value raw)
        {
            var resolved = await context.Resolve(raw).ConfigureAwait(false);
            return resolved is Number number && double.IsFinite(number.Real) ? number.Real : throw NavigationMalformed(context.Origin);
        }
    }

    private bool SourceNavigationLinkKey(byte[] key)
        => Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "Rect") || Matches(key, "Contents")
        || Matches(key, "P") || Matches(key, "NM") || Matches(key, "M") || Matches(key, "F")
        || Matches(key, "AP") || Matches(key, "AS") || Matches(key, "Border") || Matches(key, "C")
        || Matches(key, "H") || Matches(key, "QuadPoints") || Matches(key, "BS") || Matches(key, "A") || Matches(key, "Dest")
        || Matches(key, "AF") || Matches(key, "AFRelationship") || Matches(key, "OC") || Matches(key,"StructParent") || Matches(key, "AA")
        || sanitizationMetadataSelected && Matches(key, "Metadata");

    private async ValueTask<bool> SourceNavigationLinkStyle(SourceNavigationContext context, Dictionary link, Dictionary? pageResources, int pageIndex,Reference? sourceOwner=null)
    {
        for (int textIndex = 0; textIndex < 2; textIndex++)
        {
            string textKey = textIndex == 0 ? "NM" : "M";
            if (await SourceNavigationOptional(context, link, textKey).ConfigureAwait(false) is { } value && value is not Text)
                throw NavigationMalformed(context.Origin);
        }
        if (await SourceNavigationOptional(context, link, "H").ConfigureAwait(false) is { } highlight)
        {
            RequireEdition(2, context.Origin);
            if (highlight is not Name name || !(Matches(name.Bytes, "N") || Matches(name.Bytes, "I")
                || Matches(name.Bytes, "O") || Matches(name.Bytes, "P"))) throw NavigationMalformed(context.Origin);
        }
        if (await SourceNavigationOptional(context, link, "AS").ConfigureAwait(false) is { } state && state is not Name)
            throw NavigationMalformed(context.Origin);
        if (await SourceNavigationOptional(context, link, "C").ConfigureAwait(false) is { } color)
        {
            RequireEdition(1, context.Origin);
            if (color is not Array colors || colors.Items.Count is not (0 or 1 or 3 or 4)) throw NavigationMalformed(context.Origin);
            foreach (var item in colors.Items)
            {
                var number = await context.Resolve(item).ConfigureAwait(false);
                if (number is not Number n || !double.IsFinite(n.Real) || n.Real is < 0 or > 1) throw NavigationMalformed(context.Origin);
            }
        }
        if (await SourceNavigationOptional(context, link, "Border").ConfigureAwait(false) is { } border)
        {
            if (border is not Array a || a.Items.Count is not (3 or 4)) throw NavigationMalformed(context.Origin);
            for (int i = 0; i < 3; i++) await Nonnegative(a.Items[i]).ConfigureAwait(false);
            if (a.Items.Count == 4) await Dash(a.Items[3]).ConfigureAwait(false);
        }
        if (await SourceNavigationOptional(context, link, "BS").ConfigureAwait(false) is { } borderStyle)
        {
            RequireEdition(2, context.Origin);
            if (borderStyle is not Dictionary style) throw NavigationMalformed(context.Origin);
            foreach (var pair in style.Items)
            {
                budget.Work(1, context.Origin);
                if (Matches(pair.Key, "Type") || Matches(pair.Key, "W") || Matches(pair.Key, "S") || Matches(pair.Key, "D")) continue;
                if (await context.Resolve(pair.Value).ConfigureAwait(false) is not Null) throw NavigationUnsupported(context.Origin);
            }
            if (await SourceNavigationOptional(context, style, "Type").ConfigureAwait(false) is { } type
                && (type is not Name n || !Matches(n.Bytes, "Border"))) throw NavigationMalformed(context.Origin);
            if (await SourceNavigationOptional(context, style, "W").ConfigureAwait(false) is { } width) await Nonnegative(width).ConfigureAwait(false);
            if (await SourceNavigationOptional(context, style, "D").ConfigureAwait(false) is { } dash) await Dash(dash).ConfigureAwait(false);
            if (await SourceNavigationOptional(context, style, "S").ConfigureAwait(false) is { } styleName
                && (styleName is not Name s || !(Matches(s.Bytes, "S") || Matches(s.Bytes, "D") || Matches(s.Bytes, "B")
                    || Matches(s.Bytes, "I") || Matches(s.Bytes, "U")))) throw NavigationMalformed(context.Origin);
        }
        if (await SourceNavigationOptional(context, link, "QuadPoints").ConfigureAwait(false) is { } quad)
        {
            RequireEdition(6, context.Origin);
            if (quad is not Array points || points.Items.Count == 0 || points.Items.Count % 8 != 0)
                throw NavigationMalformed(context.Origin);
            foreach (var point in points.Items)
                if (await context.Resolve(point).ConfigureAwait(false) is not Number number || !double.IsFinite(number.Real))
                    throw NavigationMalformed(context.Origin);
        }
        // AP is kept as a native alias. The Core copier must admit its Form and
        // resource closure before copying it; this semantic projection does not
        // turn an appearance dictionary into an arbitrary resource bypass.
        if (await SourceNavigationOptional(context, link, "AP").ConfigureAwait(false) is { } appearance)
        {
            if (context.AppearancePage != pageIndex)
            {
                // Resource quotas and lexical caches belong to this page, not
                // the last page visited by the ordinary content traversal.
                ResetAsyncTextProgram(); ResetColorResources(); ResetPatternResources(); ResetTransparencyResourceGraph();
                patternDecodedDataBytes = 0; SeedCatalogOutputIntentProfiles();
                transparencyInvocations = maskTextDepth = 0;
                if (context.Asynchronous) _ = await ReadAsyncTextResources(pageResources).ConfigureAwait(false);
                else _ = ReadTextResources(pageResources);
                context.AppearancePage = pageIndex;
            }
            RequireEdition(2, context.Origin);
            if (appearance is not Dictionary ap) throw NavigationMalformed(context.Origin);
            foreach (var pair in ap.Items)
            {
                budget.Work(1, context.Origin);
                if (!Matches(pair.Key, "N") && !Matches(pair.Key, "R") && !Matches(pair.Key, "D"))
                    throw NavigationUnsupported(context.Origin);
                if (pair.Value is Null) continue;
                await Appearance(pair.Value).ConfigureAwait(false);
            }
            // Finish page-resource traversal before annotation geometry and AP
            // ownership scopes are installed. These queued page resources are
            // independent of this link's appearance owner.
            if(context.Asynchronous)await ValidateQueuedTransparencyResourcesAsync().ConfigureAwait(false);
            else ValidateQueuedTransparencyResources();
            var previousGeometry=annotationGeometryObserver;var previousCommands=annotationCommandObserver;
            long firstPassPoints=0,firstPassCommands=0;
            if(previousGeometry is null)annotationGeometryObserver=n=>
            {context.Node();firstPassPoints=checked(firstPassPoints+n);if(firstPassPoints>context.Limits.Annotations.MaxAnnotationPoints)throw budget.Limit("MaxAnnotationPoints",context.Origin);};
            if(previousCommands is null)annotationCommandObserver=n=>
            {budget.Work(n,context.Origin);firstPassCommands=checked(firstPassCommands+n);if(firstPassCommands>budget.Limits.MaxContentOperatorsPerPage)throw budget.Limit("MaxContentOperatorsPerPage",context.Origin);};
            try{await ReadSourceLinkAppearancesCore(link,pageResources,context.Origin,context.Asynchronous,false,sourceOwner).ConfigureAwait(false);}
            finally{annotationGeometryObserver=previousGeometry;annotationCommandObserver=previousCommands;}
            if (importCopier is not null && sourceOptionalContent is not { Active: true })
                return await SourceLinkAppearanceHasInertOptionalContent(context, ap, pageResources).ConfigureAwait(false);
        }
        return false;

        async ValueTask<double> Nonnegative(Value raw)
        {
            var value = await context.Resolve(raw).ConfigureAwait(false);
            return value is Number n && double.IsFinite(n.Real) && n.Real >= 0 ? n.Real : throw NavigationMalformed(context.Origin);
        }
        async ValueTask Dash(Value raw)
        {
            if (await context.Resolve(raw).ConfigureAwait(false) is not Array dash) throw NavigationMalformed(context.Origin);
            bool positive = false;
            foreach (var item in dash.Items) if (await Nonnegative(item).ConfigureAwait(false) > 0) positive = true;
            if (dash.Items.Count != 0 && !positive) throw NavigationMalformed(context.Origin);
        }
        async ValueTask Appearance(Value raw)
        {
            context.Node();
            Dictionary? states = null;
            if (raw is Reference reference)
            {
                var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                if (!header.Stream && header.Value is Null) return;
                if (header.Stream)
                {
                    if (header.Value is not Dictionary form
                        || await SourceNavigationOptional(context, form, "Subtype").ConfigureAwait(false) is not Name subtype
                        || !Matches(subtype.Bytes, "Form")) throw NavigationMalformed(context.Origin);
                    return;
                }
                states = header.Value as Dictionary;
            }
            else states = raw as Dictionary;
            if (states is null) throw NavigationMalformed(context.Origin);
            foreach (var pair in states.Items)
            {
                budget.Work(1, context.Origin);
                if (pair.Value is not Reference) throw NavigationMalformed(context.Origin);
                await AppearanceStream(pair.Value).ConfigureAwait(false);
            }
        }
        async ValueTask AppearanceStream(Value raw)
        {
            // Exactly one state dictionary layer; no recursive AP graph walk.
            context.Node();
            if (raw is not Reference reference) throw NavigationMalformed(context.Origin);
            var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            if (!header.Stream || header.Value is not Dictionary form
                || await SourceNavigationOptional(context, form, "Subtype").ConfigureAwait(false) is not Name subtype
                || !Matches(subtype.Bytes, "Form")) throw NavigationMalformed(context.Origin);
        }
    }
}
