namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static ReadOnlySpan<byte> WidgetNormalStructurePrefix => "/Form <</MCID 0>> BDC\n"u8;
    private static ReadOnlySpan<byte> WidgetNormalStructureSuffix => "\nEMC\n"u8;
    private static ReadOnlySpan<byte> LinkNormalStructurePrefix => "/Link <</MCID 0>> BDC\n"u8;
    private static ReadOnlySpan<byte> LinkNormalStructureSuffix => "\nEMC\n"u8;
    private static ReadOnlySpan<byte> MarkupNormalStructurePrefix => "/Annot <</MCID 0>> BDC\n"u8;
    private static ReadOnlySpan<byte> MarkupNormalStructureSuffix => "\nEMC\n"u8;
    private readonly record struct StructureAppearanceRemap(AuthoredStructurePage Scope, CopiedPdfObject Stream);

    public void AssociateStructureWidgetNormalAppearance(PdfStructureElement element, int pageIndex,
        int annotationIndex, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(AssociateStructureWidgetNormalAppearance),
            cancellationToken, AuthorizationAccess.General | AuthorizationAccess.Annotation);
        ArgumentNullException.ThrowIfNull(element);
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, authoredStructure))
            throw new ArgumentException("The element is not live in this builder.", nameof(element));
        if (node.Metadata.Role != "Form" || node.Metadata.ResolvedRole != "Form")
            throw new ArgumentException("The structure element must have the Form role.", nameof(element));
        var page = PageAt(pageIndex);
        var annotationCandidate = new AnnotationCandidate(this, operation);
        var slots = CurrentAnnotationSlots(annotationCandidate, page);
        if ((uint)annotationIndex >= (uint)slots.Length) throw new ArgumentOutOfRangeException(nameof(annotationIndex));
        var slot = slots[annotationIndex];
        if (slot.Widget is not { } widget)
            throw new ArgumentException("The selected annotation is not a widget.", nameof(annotationIndex));
        bool multiWidgetField=IsAdmittedAuthoredMultiWidgetField(operation,widget,out var part,out int field);
        bool textField=multiWidgetField&&part.Snapshot.Fields[field] is PdfTextFieldInfo;
        _ = SnapshotAnnotation(annotationCandidate, slots, annotationIndex);

        int widgetReferences=0;AuthoredStructureObjectItem? selectedObject=null;
        for(var child=node.FirstChild;child is not null;child=child.Next)
        {
            operation.Charge(1);
            if(child is AuthoredStructureObjectItem objectItem)
            {
                if(!ReferenceEquals(objectItem.Binding.Owner,node)||objectItem.Binding.Target is not CopiedPdfObject target)
                    throw new InvalidOperationException("The Form element contains a foreign widget reference.");
                if(multiWidgetField&&(!IsAdmittedAuthoredMultiWidgetField(operation,target,out var targetPart,out int targetField)
                    ||!ReferenceEquals(targetPart,part)||targetField!=field))
                    throw new InvalidOperationException("The Form element contains a foreign or mixed-field widget reference.");
                for(var earlier=node.FirstChild;!ReferenceEquals(earlier,child);earlier=earlier!.Next)
                {
                    operation.Charge(1);
                    if(earlier is AuthoredStructureObjectItem prior&&ReferenceEquals(prior.Binding.Target,target))
                        throw new InvalidOperationException("A widget can occur only once in a Form element.");
                }
                widgetReferences++;
                if(ReferenceEquals(target,widget))selectedObject=objectItem;
            }
            else if(child is not AuthoredStructureMarkedItem marked||!marked.GeneratedWidgetNormalAppearance)
                throw new InvalidOperationException("The Form element contains an unsupported child.");
        }
        int requiredWidgets=0;
        if(multiWidgetField)foreach(var formWidget in part.Widgets)
        {
            operation.Charge(1);
            if(formWidget.Field!=field)continue;
            requiredWidgets++;int matches=0;
            for(var child=node.FirstChild;child is not null;child=child.Next)
            {
                operation.Charge(1);
                if(child is AuthoredStructureObjectItem objectItem&&ReferenceEquals(objectItem.Binding.Target,formWidget.Native))matches++;
            }
            if(matches!=1)throw new InvalidOperationException("Every widget in the authored button field must have one structure object reference before appearance association.");
        }
        if(multiWidgetField)
        {
            if(widgetReferences!=requiredWidgets||selectedObject is null||!ReferenceEquals(selectedObject.Page,page))
                throw new InvalidOperationException("The Form element does not have the complete widget membership for this field.");
        }
        else if(widgetReferences!=1||selectedObject is null||!ReferenceEquals(selectedObject.Page,page))
            throw new InvalidOperationException("The Form element must already own exactly the selected widget object reference.");

        long currentAppearanceMcrs = 0;
        for (var scope = authoredStructure!.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (scope.GeneratedWidgetNormalAppearance || scope.GeneratedWidgetAlternateAppearance)
            {
                currentAppearanceMcrs++;
                if (scope.GeneratedWidgetNormalAppearance && ReferenceEquals(scope.AppearanceOwner, widget))
                    throw new InvalidOperationException("This widget normal appearance is already structurally associated.");
            }
        }

        var appearanceCandidate = new FormAppearanceCandidate(this, operation);
        var streams = ReadGeneratedNormalAppearances(appearanceCandidate, widget.FormOutputValue ?? widget.Value,
            nameof(AssociateStructureWidgetNormalAppearance));
        if (streams.Length == 0) throw new InvalidOperationException("The widget has no generated normal appearance stream.");
        if (textField && (streams.Length != 1 || streams[0].StateName is not null))
            throw new InvalidOperationException("A builder-authored text widget must have one direct generated normal appearance stream.");
        RequireCapacity(options.MaxAnnotationNodes, checked(currentAppearanceMcrs + streams.Length), "MaxAnnotationNodes", operation.Name);

        long contentItems = checked(authoredStructure.ContentItems + streams.Length);
        long parentEntries = checked(authoredStructure.ParentTreeEntries + 2L * streams.Length);
        long nodes = checked(authoredStructure.Nodes + 5L * streams.Length);
        RequireCapacity(options.MaxStructureContentItems, contentItems, "MaxStructureContentItems", operation.Name);
        RequireCapacity(options.MaxStructureParentTreeEntries, parentEntries, "MaxStructureParentTreeEntries", operation.Name);
        RequireCapacity(options.MaxStructureNodes, nodes, "MaxStructureNodes", operation.Name);

        long wrapperBytes = 0;
        foreach (var appearance in streams)
        {
            operation.Charge(1);
            for (var binding = authoredStructure.FirstObject; binding is not null; binding = binding.Next)
            {
                operation.Charge(1);
                if (ReferenceEquals(binding.Target, appearance.Stream))
                    throw new InvalidOperationException("An appearance stream already has a whole-object structure relationship.");
            }
            for (var existing = authoredStructure.FirstPage; existing is not null; existing = existing.Next)
            {
                operation.Charge(1);
                if (ReferenceEquals(existing.Stream, appearance.Stream))
                    throw new InvalidOperationException("An appearance stream is already structurally associated.");
            }
            long wrappedLength = checked((long)appearance.Stream.Stream!.Length + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
            RequireCapacity(options.MaxContentBytesPerStream, wrappedLength, "MaxContentBytesPerStream", operation.Name);
            RequireCapacity(options.MaxAnnotationAppearanceBytes, wrappedLength, "MaxAnnotationAppearanceBytes", operation.Name);
            wrapperBytes = checked(wrapperBytes + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
        }
        long totalAppearanceBytes = checked(GetFormAppearanceBytes(operation) + wrapperBytes);
        RequireCapacity(options.MaxFormAppearanceBytes, totalAppearanceBytes, "MaxFormAppearanceBytes", operation.Name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes, totalAppearanceBytes, "MaxAnnotationAppearanceBytes", operation.Name);

        long scopeStorage = checked(256L + 224L * streams.Length);
        long retained = scopeStorage;
        foreach (var stream in streams)
            if (stream.StateName is { } stateName) retained = checked(retained + ImportArrayStorage(stateName.Length, 1));
        operation.Reserve(scopeStorage);
        var scopes = new AuthoredStructurePage[streams.Length];
        var items = new AuthoredStructureMarkedItem[streams.Length];
        for (int i = 0; i < streams.Length; i++)
        {
            operation.Charge(1);
            var stream = streams[i];
            var newScope = new AuthoredStructurePage(page, 1, true, stream.Stream)
            {
                AppearanceOwner = widget,
                AppearanceKind = PdfStructureAppearanceKind.Normal,
                AppearanceStateName = stream.StateName,
                GeneratedWidgetNormalAppearance = true
            };
            var item = new AuthoredStructureMarkedItem(page, 0, stream.Stream, streamOwner: true)
            { GeneratedWidgetNormalAppearance = true };
            newScope.AppearanceItem = item;
            scopes[i] = newScope; items[i] = item;
        }
        appearanceCandidate.Release(ImportArrayStorage(streams.Length, IntPtr.Size));
        var revisions = StageStructureAttributeRevisions(operation, node, nodes);
        operation.Check(); operation.CommitRetained(retained);
        for (int i = 0; i < scopes.Length; i++)
        {
            if (authoredStructure.LastPage is null) authoredStructure.FirstPage = scopes[i];
            else authoredStructure.LastPage.Next = scopes[i];
            authoredStructure.LastPage = scopes[i];
            node.LastChild!.Next = items[i]; node.LastChild = items[i];
        }
        authoredStructure.ContentItems = contentItems;
        authoredStructure.ParentTreeEntries = parentEntries;
        authoredStructure.Nodes = nodes;
        revisions?.Apply();
        InvalidateStructureAuthoringClaim();
    }

    public void AssociateStructureWidgetAlternateAppearance(PdfStructureElement element, int pageIndex,
        int annotationIndex, PdfStructureAppearanceKind appearanceKind, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(AssociateStructureWidgetAlternateAppearance),
            cancellationToken, AuthorizationAccess.General | AuthorizationAccess.Annotation);
        ArgumentNullException.ThrowIfNull(element);
        if (appearanceKind is not (PdfStructureAppearanceKind.Rollover or PdfStructureAppearanceKind.Down))
            throw new ArgumentOutOfRangeException(nameof(appearanceKind));
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, authoredStructure))
            throw new ArgumentException("The element is not live in this builder.", nameof(element));
        if (node.Metadata.ResolvedRole != "Form")
            throw new ArgumentException("The structure element must have the Form role.", nameof(element));

        AuthoredStructureObjectItem? widgetObject = null;
        int objectChildren = 0;
        for (var child = node.FirstChild; child is not null; child = child.Next)
        {
            operation.Charge(1);
            if (child is AuthoredStructureObjectItem objectItem)
            {
                if (!ReferenceEquals(objectItem.Binding.Owner, node) || ++objectChildren != 1)
                    throw new InvalidOperationException("The Form element must already own exactly one widget object reference.");
                widgetObject = objectItem;
            }
            else if (child is not AuthoredStructureMarkedItem marked
                || !(marked.GeneratedWidgetNormalAppearance || marked.GeneratedWidgetAlternateAppearance))
                throw new InvalidOperationException("The Form element must already own exactly one widget object reference.");
        }
        if (widgetObject is null || !ReferenceEquals(node.FirstChild, widgetObject))
            throw new InvalidOperationException("The Form element must already own exactly one widget object reference.");

        var page = PageAt(pageIndex);
        var annotationCandidate = new AnnotationCandidate(this, operation);
        var slots = CurrentAnnotationSlots(annotationCandidate, page);
        if ((uint)annotationIndex >= (uint)slots.Length) throw new ArgumentOutOfRangeException(nameof(annotationIndex));
        var slot = slots[annotationIndex];
        if (slot.Widget is not { } widget || !ReferenceEquals(widgetObject.Binding.Target, widget))
            throw new ArgumentException("The selected annotation is not the widget owned by this Form element.", nameof(annotationIndex));
        if (widgetObject.Binding.Kind != PdfStructureObjectKind.Annotation || !ReferenceEquals(widgetObject.Page, page))
            throw new InvalidOperationException("The Form element must already own exactly one widget object reference.");
        var snapshot = SnapshotAnnotation(annotationCandidate, slots, annotationIndex);
        if (snapshot.Appearance.AppearanceState is not null)
            throw StructureBoundary(operation.Name, "I66-110-widget-alternate-appearance-profile");

        string key = appearanceKind == PdfStructureAppearanceKind.Rollover ? "R" : "D";
        var appearanceCandidate = new FormAppearanceCandidate(this, operation);
        appearanceCandidate.Node(3);
        var native = widget.FormOutputValue ?? widget.Value;
        var fieldValue = FormEntry(native, "Parent")?.Target?.Value ?? native;
        var fieldType = FormEntry(fieldValue, "FT");
        var fieldFlags = FormEntry(fieldValue, "Ff");
        if (fieldType is not { Kind: CopiedPdfKind.Name } || !fieldType.Bytes.AsSpan().SequenceEqual("Btn"u8)
            || fieldFlags is not { Kind: CopiedPdfKind.Number, Integer: { } flags } || (flags & (1L << 16)) == 0)
            throw StructureBoundary(operation.Name, "I66-110-widget-alternate-appearance-profile");
        var appearanceDictionary = FormEntry(native, "AP");
        if (appearanceDictionary is not { Kind: CopiedPdfKind.Dictionary })
            throw StructureBoundary(operation.Name, "I66-110-widget-alternate-appearance-profile");
        var rawAppearance = FormEntry(appearanceDictionary, key);
        if (rawAppearance is not { Kind: CopiedPdfKind.Reference, Target: { } appearance }
            || appearance.SourceObject is not null || appearance.StreamKind != CopiedPdfStreamKind.Appearance
            || appearance.Stream is null || !appearance.FormAppearanceCurrent || !appearance.FormAppearanceCanonical
            || appearance.FormAppearanceStorage <= 0 || FormEntry(appearance.Value, "Filter") is not null
            || FormEntry(appearance.Value, "DecodeParms") is not null)
            throw StructureBoundary(operation.Name, "I66-110-widget-alternate-appearance-profile");

        for (int ownerPage = 0; ownerPage < pageCount; ownerPage++)
        {
            var ownerSlots = ReferenceEquals(pages[ownerPage], page)
                ? slots : CurrentAnnotationSlots(annotationCandidate, pages[ownerPage]);
            foreach (var ownerSlot in ownerSlots)
            {
                operation.Charge(1);
                if (ownerSlot.Widget is not { } other) continue;
                var otherDictionary = FormEntry(other.FormOutputValue ?? other.Value, "AP");
                if (otherDictionary?.Kind != CopiedPdfKind.Dictionary) continue;
                for (int aliasIndex = 0; aliasIndex < 3; aliasIndex++)
                {
                    operation.Charge(1);
                    string aliasKey = aliasIndex == 0 ? "N" : aliasIndex == 1 ? "R" : "D";
                    if (ReferenceEquals(other, widget) && aliasKey == key) continue;
                    var alias = FormEntry(otherDictionary, aliasKey);
                    if (ReferencesAppearance(alias, appearance))
                        throw StructureBoundary(operation.Name, "I66-110-widget-alternate-appearance-profile");
                }
            }
        }
        for (var scope = authoredStructure!.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if ((scope.GeneratedWidgetNormalAppearance || scope.GeneratedWidgetAlternateAppearance)
                && ReferenceEquals(scope.AppearanceOwner, widget) && scope.AppearanceKind == appearanceKind)
                throw new InvalidOperationException("This widget appearance kind is already structurally associated.");
            if (ReferenceEquals(scope.Stream, appearance))
                throw new InvalidOperationException("This widget appearance stream is already structurally associated.");
        }
        for (var binding = authoredStructure.FirstObject; binding is not null; binding = binding.Next)
        {
            operation.Charge(1);
            if (ReferenceEquals(binding.Target, appearance))
                throw new InvalidOperationException("This widget appearance stream already has a whole-object structure relationship.");
        }

        long appearanceMcrs = 0;
        for (var scope = authoredStructure.FirstPage; scope is not null; scope = scope.Next)
        { operation.Charge(1); if (scope.GeneratedWidgetNormalAppearance || scope.GeneratedWidgetAlternateAppearance) appearanceMcrs++; }
        RequireCapacity(options.MaxAnnotationNodes, checked(appearanceMcrs + 1), "MaxAnnotationNodes", operation.Name);
        long contentItems = checked(authoredStructure.ContentItems + 1);
        long parentEntries = checked(authoredStructure.ParentTreeEntries + 2);
        long nodes = checked(authoredStructure.Nodes + 5);
        RequireCapacity(options.MaxStructureContentItems, contentItems, "MaxStructureContentItems", operation.Name);
        RequireCapacity(options.MaxStructureParentTreeEntries, parentEntries, "MaxStructureParentTreeEntries", operation.Name);
        RequireCapacity(options.MaxStructureNodes, nodes, "MaxStructureNodes", operation.Name);
        long wrappedLength = checked((long)appearance.Stream.Length + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
        RequireCapacity(options.MaxContentBytesPerStream, wrappedLength, "MaxContentBytesPerStream", operation.Name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes, wrappedLength, "MaxAnnotationAppearanceBytes", operation.Name);
        long totalAppearanceBytes = checked(GetFormAppearanceBytes(operation) + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
        RequireCapacity(options.MaxFormAppearanceBytes, totalAppearanceBytes, "MaxFormAppearanceBytes", operation.Name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes, totalAppearanceBytes, "MaxAnnotationAppearanceBytes", operation.Name);
        long originalCommands = appearance.AnnotationCommands;
        long taggedCommands = checked(originalCommands + 2);
        try
        {
            appearance.AnnotationCommands = taggedCommands;
            MeasureAnnotationCandidate(annotationCandidate, page, slots, token: cancellationToken);
        }
        finally { appearance.AnnotationCommands = originalCommands; }

        const long retained = 480;
        operation.Reserve(retained);
        var newScope = new AuthoredStructurePage(page, 1, true, appearance)
        {
            AppearanceOwner = widget,
            AppearanceKind = appearanceKind,
            GeneratedWidgetAlternateAppearance = true
        };
        var item = new AuthoredStructureMarkedItem(page, 0, appearance, streamOwner: true)
        { GeneratedWidgetAlternateAppearance = true };
        newScope.AppearanceItem = item;
        operation.Check();
        operation.CommitRetained(retained);
        if (authoredStructure.LastPage is null) authoredStructure.FirstPage = newScope;
        else authoredStructure.LastPage.Next = newScope;
        authoredStructure.LastPage = newScope;
        node.LastChild!.Next = item;
        node.LastChild = item;
        authoredStructure.ContentItems = contentItems;
        authoredStructure.ParentTreeEntries = parentEntries;
        authoredStructure.Nodes = nodes;
        appearance.AnnotationCommands = taggedCommands;
        InvalidateStructureAuthoringClaim();

        bool ReferencesAppearance(CopiedPdfValue? value, CopiedPdfObject target)
        {
            if (value is { Kind: CopiedPdfKind.Reference } && ReferenceEquals(value.Target, target)) return true;
            if (value?.Kind != CopiedPdfKind.Dictionary) return false;
            foreach (var entry in value.Entries)
            {
                operation.Charge(1);
                if (entry.Value.Kind == CopiedPdfKind.Reference && ReferenceEquals(entry.Value.Target, target)) return true;
            }
            return false;
        }
    }

    public void AssociateStructureLinkNormalAppearance(PdfStructureElement element, int pageIndex,
        int annotationIndex, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(AssociateStructureLinkNormalAppearance),
            cancellationToken, AuthorizationAccess.General | AuthorizationAccess.Annotation);
        ArgumentNullException.ThrowIfNull(element);
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, authoredStructure))
            throw new ArgumentException("The element is not live in this builder.", nameof(element));
        if (node.Metadata.ResolvedRole != "Link")
            throw new ArgumentException("The structure element must have the Link role.", nameof(element));

        var page = PageAt(pageIndex);
        var annotationCandidate = new AnnotationCandidate(this, operation);
        var slots = CurrentAnnotationSlots(annotationCandidate, page);
        if ((uint)annotationIndex >= (uint)slots.Length) throw new ArgumentOutOfRangeException(nameof(annotationIndex));
        var slot = slots[annotationIndex];
        if (slot.Link is not { } link)
            throw new ArgumentException("The selected annotation is not a Link annotation.", nameof(annotationIndex));
        var info = SnapshotAnnotation(annotationCandidate, slots, annotationIndex);
        if ((info.Flags & (PdfAnnotationFlags.Locked | PdfAnnotationFlags.LockedContents)) != 0)
            throw new InvalidOperationException("A locked Link cannot acquire a new structure association.");

        var state = authoredStructure!;
        object linkIdentity = link.StructureIdentity ?? link;
        StructureObjectBinding? binding = null;
        for (var current = state.FirstObject; current is not null; current = current.Next)
        {
            operation.Charge(1);
            if (!ReferenceEquals(current.Target, linkIdentity)) continue;
            if (binding is not null) throw StructureBoundary(operation.Name, "I66-83-link-appearance-owner");
            binding = current;
        }
        if (binding is null || binding.Kind != PdfStructureObjectKind.Annotation
            || !ReferenceEquals(binding.Owner, node))
            throw new InvalidOperationException("The Link element must already own exactly one object reference to this annotation.");
        int objectChildren = 0;
        for (var child = node.FirstChild; child is not null; child = child.Next)
        {
            operation.Charge(1);
            if (child is AuthoredStructureObjectItem objectItem && ReferenceEquals(objectItem.Binding, binding))
            {
                if (!ReferenceEquals(objectItem.Page, page) || ++objectChildren != 1)
                    throw StructureBoundary(operation.Name, "I66-83-link-appearance-owner");
            }
        }
        if (objectChildren != 1)
            throw new InvalidOperationException("The Link element must already own exactly one object reference to this annotation.");

        var appearanceCandidate = new FormAppearanceCandidate(this, operation);
        var native = link.Native;
        annotationCandidate.Node(3);
        appearanceCandidate.Node(3);
        var appearanceDictionary = native is null ? null : FormEntry(native, "AP");
        if (appearanceDictionary is not { Kind: CopiedPdfKind.Dictionary }
            || FormEntry(appearanceDictionary, "R") is not null
            || FormEntry(appearanceDictionary, "D") is not null)
            throw StructureBoundary(operation.Name, "I66-83-link-normal-appearance-profile");
        var normal = FormEntry(appearanceDictionary, "N");
        if (normal is not { Kind: CopiedPdfKind.Reference, Target: { } appearance })
            throw StructureBoundary(operation.Name, "I66-83-link-normal-appearance-profile");
        bool batchOwned = false;
        if (link.Batch is { } batch)
            foreach (var candidate in batch.Objects)
            {
                appearanceCandidate.Work();
                if (ReferenceEquals(candidate, appearance)) { batchOwned = true; break; }
            }
        if (!batchOwned || appearance.SourceObject is not null
            || appearance.StreamKind != CopiedPdfStreamKind.Appearance || appearance.Stream is null
            || !appearance.FormAppearanceCurrent || !appearance.FormAppearanceCanonical
            || appearance.FormAppearanceStorage <= 0
            || FormEntry(appearance.Value, "Filter") is not null
            || FormEntry(appearance.Value, "DecodeParms") is not null)
            throw StructureBoundary(operation.Name, "I66-83-link-normal-appearance-profile");
        for (int pageNumber = 0; pageNumber < pageCount; pageNumber++)
        {
            operation.Charge(1);
            var ownerPage = pages[pageNumber];
            var ownerSlots = ReferenceEquals(ownerPage, page)
                ? slots : CurrentAnnotationSlots(annotationCandidate, ownerPage);
            foreach (var ownerSlot in ownerSlots)
            {
                operation.Charge(1);
                if (ownerSlot.Link is not { } otherLink || ReferenceEquals(otherLink, link)
                    || otherLink.Native is not { } otherNative) continue;
                var otherAppearanceDictionary = FormEntry(otherNative, "AP");
                var otherNormal = otherAppearanceDictionary?.Kind == CopiedPdfKind.Dictionary
                    ? FormEntry(otherAppearanceDictionary, "N") : null;
                if (otherNormal is { Kind: CopiedPdfKind.Reference }
                    && ReferenceEquals(otherNormal.Target, appearance))
                    throw StructureBoundary(operation.Name, "I66-83-link-appearance-owner");
            }
        }

        long currentMcrs = 0;
        for (var currentScope = state.FirstPage; currentScope is not null; currentScope = currentScope.Next)
        {
            operation.Charge(1);
            if (ReferenceEquals(currentScope.Stream, appearance))
                throw new InvalidOperationException("This Link appearance stream is already structurally associated.");
            if (currentScope.AppearanceOwner is not null && currentScope.Stream is not null) currentMcrs++;
        }
        for (var current = state.FirstObject; current is not null; current = current.Next)
        {
            operation.Charge(1);
            if (ReferenceEquals(current.Target, appearance))
                throw new InvalidOperationException("This Link appearance stream already has a whole-object structure relationship.");
        }

        RequireCapacity(options.MaxAnnotationNodes, checked(currentMcrs + 1), "MaxAnnotationNodes", operation.Name);
        long contentItems = checked(state.ContentItems + 1);
        long parentEntries = checked(state.ParentTreeEntries + 2);
        long nodes = checked(state.Nodes + 5);
        RequireCapacity(options.MaxStructureContentItems, contentItems, "MaxStructureContentItems", operation.Name);
        RequireCapacity(options.MaxStructureParentTreeEntries, parentEntries, "MaxStructureParentTreeEntries", operation.Name);
        RequireCapacity(options.MaxStructureNodes, nodes, "MaxStructureNodes", operation.Name);

        long wrappedLength = checked((long)appearance.Stream.Length
            + LinkNormalStructurePrefix.Length + LinkNormalStructureSuffix.Length);
        RequireCapacity(options.MaxContentBytesPerStream, wrappedLength, "MaxContentBytesPerStream", operation.Name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes, wrappedLength, "MaxAnnotationAppearanceBytes", operation.Name);
        long totalAppearanceBytes = checked(GetFormAppearanceBytes(operation) + wrappedLength);
        RequireCapacity(options.MaxFormAppearanceBytes, totalAppearanceBytes, "MaxFormAppearanceBytes", operation.Name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes, totalAppearanceBytes, "MaxAnnotationAppearanceBytes", operation.Name);
        long originalCommands = appearance.AnnotationCommands;
        long taggedCommands = checked(originalCommands + 2);
        try
        {
            appearance.AnnotationCommands = taggedCommands;
            MeasureAnnotationCandidate(annotationCandidate, page, slots, token: cancellationToken);
        }
        finally { appearance.AnnotationCommands = originalCommands; }

        const long retained = 480;
        operation.Reserve(retained);
        var scope = new AuthoredStructurePage(page, 1, true, appearance)
        {
            AppearanceOwner = linkIdentity,
            AppearanceKind = PdfStructureAppearanceKind.Normal,
            GeneratedLinkNormalAppearance = true
        };
        var item = new AuthoredStructureMarkedItem(page, 0, appearance, streamOwner: true)
        { GeneratedLinkNormalAppearance = true };
        scope.AppearanceItem = item;
        var revisions = StageStructureAttributeRevisions(operation, node, nodes);
        operation.Check();
        operation.CommitRetained(retained);
        if (state.LastPage is null) state.FirstPage = scope;
        else state.LastPage.Next = scope;
        state.LastPage = scope;
        node.LastChild!.Next = item;
        node.LastChild = item;
        state.ContentItems = contentItems;
        state.ParentTreeEntries = parentEntries;
        state.Nodes = nodes;
        appearance.AnnotationCommands = taggedCommands;
        revisions?.Apply();
        InvalidateStructureAuthoringClaim();
    }

    public void AssociateStructureAnnotationNormalAppearance(PdfStructureElement element, int pageIndex,
        int annotationIndex, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(AssociateStructureAnnotationNormalAppearance),
            cancellationToken, AuthorizationAccess.General | AuthorizationAccess.Annotation);
        ArgumentNullException.ThrowIfNull(element);
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, authoredStructure))
            throw new ArgumentException("The element is not live in this builder.", nameof(element));
        if (node.Metadata.ResolvedRole != "Annot")
            throw new ArgumentException("The structure element must have the Annot role.", nameof(element));

        var page = PageAt(pageIndex);
        var annotationCandidate = new AnnotationCandidate(this, operation);
        var slots = CurrentAnnotationSlots(annotationCandidate, page);
        if ((uint)annotationIndex >= (uint)slots.Length) throw new ArgumentOutOfRangeException(nameof(annotationIndex));
        var slot = slots[annotationIndex];
        if (slot.Annotation is not { } annotation || !AnnotationMarkupMetadata.IsMarkup(annotation.Info))
            throw new ArgumentException("The selected annotation is not a supported markup annotation.", nameof(annotationIndex));
        var info = SnapshotAnnotation(annotationCandidate, slots, annotationIndex);
        if ((info.Flags & (PdfAnnotationFlags.Locked | PdfAnnotationFlags.LockedContents)) != 0)
            throw new InvalidOperationException("A locked annotation cannot acquire a new structure association.");

        var state = authoredStructure!;
        var native = annotation.Native;
        StructureObjectBinding? binding = null;
        for (var current = state.FirstObject; current is not null; current = current.Next)
        {
            operation.Charge(1);
            if (!ReferenceEquals(current.Target, native)) continue;
            if (binding is not null) throw StructureBoundary(operation.Name, "I66-84-markup-appearance-owner");
            binding = current;
        }
        if (binding is null || binding.Kind != PdfStructureObjectKind.Annotation
            || !ReferenceEquals(binding.Owner, node))
            throw new InvalidOperationException("The Annot element must already own exactly one object reference to this annotation.");
        int objectChildren = 0;
        for (var child = node.FirstChild; child is not null; child = child.Next)
        {
            operation.Charge(1);
            if (child is AuthoredStructureObjectItem objectItem && ReferenceEquals(objectItem.Binding, binding))
            {
                if (!ReferenceEquals(objectItem.Page, page) || ++objectChildren != 1)
                    throw StructureBoundary(operation.Name, "I66-84-markup-appearance-owner");
            }
        }
        if (objectChildren != 1)
            throw new InvalidOperationException("The Annot element must already own exactly one object reference to this annotation.");

        var appearanceCandidate = new FormAppearanceCandidate(this, operation);
        annotationCandidate.Node(3);
        appearanceCandidate.Node(3);
        var appearanceDictionary = FormEntry(native.Value, "AP");
        if (appearanceDictionary is not { Kind: CopiedPdfKind.Dictionary }
            || appearanceDictionary.Entries.Length != 1
            || FormEntry(appearanceDictionary, "R") is not null
            || FormEntry(appearanceDictionary, "D") is not null)
            throw StructureBoundary(operation.Name, "I66-84-markup-normal-appearance-profile");
        var normal = FormEntry(appearanceDictionary, "N");
        if (normal is not { Kind: CopiedPdfKind.Reference, Target: { } appearance })
            throw StructureBoundary(operation.Name, "I66-84-markup-normal-appearance-profile");
        bool batchOwned = false;
        foreach (var candidate in annotation.Batch.Objects)
        {
            appearanceCandidate.Work();
            if (ReferenceEquals(candidate, appearance)) { batchOwned = true; break; }
        }
        if (!batchOwned || native.SourceObject is not null || appearance.SourceObject is not null
            || appearance.StreamKind != CopiedPdfStreamKind.Appearance || appearance.Stream is null
            || !appearance.FormAppearanceCurrent || !appearance.FormAppearanceCanonical
            || appearance.FormAppearanceStorage <= 0
            || FormEntry(appearance.Value, "Filter") is not null
            || FormEntry(appearance.Value, "DecodeParms") is not null)
            throw StructureBoundary(operation.Name, "I66-84-markup-normal-appearance-profile");

        for (int pageNumber = 0; pageNumber < pageCount; pageNumber++)
        {
            operation.Charge(1);
            var ownerPage = pages[pageNumber];
            var ownerSlots = ReferenceEquals(ownerPage, page)
                ? slots : CurrentAnnotationSlots(annotationCandidate, ownerPage);
            foreach (var ownerSlot in ownerSlots)
            {
                operation.Charge(1);
                var ownerNative = ownerSlot.Annotation?.Native.Value ?? ownerSlot.Link?.Native;
                if (ownerNative is null || ReferenceEquals(ownerSlot.Annotation?.Native, native)) continue;
                var otherAp = FormEntry(ownerNative, "AP");
                var otherNormal = otherAp?.Kind == CopiedPdfKind.Dictionary ? FormEntry(otherAp, "N") : null;
                if (otherNormal is { Kind: CopiedPdfKind.Reference }
                    && ReferenceEquals(otherNormal.Target, appearance))
                    throw StructureBoundary(operation.Name, "I66-84-markup-appearance-owner");
            }
        }

        long currentMcrs = 0;
        for (var currentScope = state.FirstPage; currentScope is not null; currentScope = currentScope.Next)
        {
            operation.Charge(1);
            if (ReferenceEquals(currentScope.Stream, appearance))
                throw new InvalidOperationException("This annotation appearance stream is already structurally associated.");
            if (currentScope.AppearanceOwner is not null && currentScope.Stream is not null) currentMcrs++;
        }
        for (var current = state.FirstObject; current is not null; current = current.Next)
        {
            operation.Charge(1);
            if (ReferenceEquals(current.Target, appearance))
                throw new InvalidOperationException("This annotation appearance stream already has a whole-object structure relationship.");
        }

        RequireCapacity(options.MaxAnnotationNodes, checked(currentMcrs + 1), "MaxAnnotationNodes", operation.Name);
        long contentItems = checked(state.ContentItems + 1);
        long parentEntries = checked(state.ParentTreeEntries + 2);
        long nodes = checked(state.Nodes + 5);
        RequireCapacity(options.MaxStructureContentItems, contentItems, "MaxStructureContentItems", operation.Name);
        RequireCapacity(options.MaxStructureParentTreeEntries, parentEntries, "MaxStructureParentTreeEntries", operation.Name);
        RequireCapacity(options.MaxStructureNodes, nodes, "MaxStructureNodes", operation.Name);

        long wrappedLength = checked((long)appearance.Stream.Length
            + MarkupNormalStructurePrefix.Length + MarkupNormalStructureSuffix.Length);
        RequireCapacity(options.MaxContentBytesPerStream, wrappedLength, "MaxContentBytesPerStream", operation.Name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes, wrappedLength, "MaxAnnotationAppearanceBytes", operation.Name);
        long totalAppearanceBytes = checked(GetFormAppearanceBytes(operation) + wrappedLength);
        RequireCapacity(options.MaxFormAppearanceBytes, totalAppearanceBytes, "MaxFormAppearanceBytes", operation.Name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes, totalAppearanceBytes, "MaxAnnotationAppearanceBytes", operation.Name);
        long originalCommands = appearance.AnnotationCommands;
        long taggedCommands = checked(originalCommands + 2);
        try
        {
            appearance.AnnotationCommands = taggedCommands;
            MeasureAnnotationCandidate(annotationCandidate, page, slots, token: cancellationToken);
        }
        finally { appearance.AnnotationCommands = originalCommands; }

        const long retained = 480;
        operation.Reserve(retained);
        var scope = new AuthoredStructurePage(page, 1, true, appearance)
        {
            AppearanceOwner = native,
            AppearanceKind = PdfStructureAppearanceKind.Normal,
            GeneratedMarkupNormalAppearance = true
        };
        var item = new AuthoredStructureMarkedItem(page, 0, appearance, streamOwner: true)
        { GeneratedMarkupNormalAppearance = true };
        scope.AppearanceItem = item;
        var revisions = StageStructureAttributeRevisions(operation, node, nodes);
        operation.Check();
        operation.CommitRetained(retained);
        if (state.LastPage is null) state.FirstPage = scope;
        else state.LastPage.Next = scope;
        state.LastPage = scope;
        node.LastChild!.Next = item;
        node.LastChild = item;
        state.ContentItems = contentItems;
        state.ParentTreeEntries = parentEntries;
        state.Nodes = nodes;
        appearance.AnnotationCommands = taggedCommands;
        revisions?.Apply();
        InvalidateStructureAuthoringClaim();
    }

    private readonly record struct GeneratedNormalAppearance(CopiedPdfObject Stream, byte[]? StateName);

    private GeneratedNormalAppearance[] ReadGeneratedNormalAppearances(FormAppearanceCandidate candidate,
        CopiedPdfValue widget, string operation)
    {
        var apValue = FormEntry(widget, "AP") ?? throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-055");
        var ap = FormAppearanceResolve(candidate, apValue);
        if (ap.Kind != CopiedPdfKind.Dictionary) throw candidate.Unsupported();
        var normalValue = FormEntry(ap, "N") ?? throw candidate.Unsupported();
        if (normalValue.Kind == CopiedPdfKind.Reference && normalValue.Target is { } direct)
        {
            var single = candidate.Array<GeneratedNormalAppearance>(1, IntPtr.Size);
            single[0] = RequireAppearance(direct);
            return single;
        }
        var states = FormAppearanceResolve(candidate, normalValue);
        if (states.Kind != CopiedPdfKind.Dictionary || states.Entries.Length == 0) throw candidate.Unsupported();
        var result = candidate.Array<GeneratedNormalAppearance>(states.Entries.Length, IntPtr.Size);
        for (int i = 0; i < result.Length; i++)
        {
            candidate.Node();
            var entry = states.Entries[i];
            candidate.Work(entry.Name.Length);
            if (entry.Name.Length == 0 || entry.Value.Kind != CopiedPdfKind.Reference || entry.Value.Target is not { } target)
                throw candidate.Unsupported();
            for (int prior = 0; prior < i; prior++)
            {
                candidate.Work(entry.Name.Length + 1L);
                if (result[prior].StateName!.AsSpan().SequenceEqual(entry.Name)) throw candidate.Malformed();
                if (ReferenceEquals(result[prior].Stream, target)) throw candidate.Unsupported();
            }
            candidate.Reserve(ImportArrayStorage(entry.Name.Length, 1));
            var name = new byte[entry.Name.Length]; entry.Name.CopyTo(name, 0);
            result[i] = new(RequireAppearance(target).Stream, name);
        }
        return result;

        GeneratedNormalAppearance RequireAppearance(CopiedPdfObject stream)
        {
            candidate.Node();
            if (stream.StreamKind != CopiedPdfStreamKind.Appearance || stream.Stream is null
                || !stream.FormAppearanceCurrent || stream.SourceObject is not null
                || FormEntry(stream.Value, "Filter") is not null || FormEntry(stream.Value, "DecodeParms") is not null)
                throw candidate.Unsupported();
            return new(stream, null);
        }
    }

    private long GetFormAppearanceBytes(PatternOperation operation)
    {
        long total = 0;
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        {
            operation.Charge(1);
            total = checked(total + batch.FormAppearanceBytes);
        }
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (!(scope.GeneratedWidgetNormalAppearance || scope.GeneratedWidgetAlternateAppearance)) continue;
            if (scope.Stream is not CopiedPdfObject stream || stream.Stream is null)
                throw new InvalidOperationException("A tagged widget appearance lost its stream bytes.");
            total = checked(total + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
        }
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (!scope.GeneratedLinkNormalAppearance) continue;
            if (scope.Stream is not CopiedPdfObject stream || stream.Stream is null)
                throw new InvalidOperationException("A tagged Link appearance lost its stream bytes.");
            total = checked(total + stream.Stream.LongLength
                + LinkNormalStructurePrefix.Length + LinkNormalStructureSuffix.Length);
        }
        for (var scope = authoredStructure?.FirstPage; scope is not null; scope = scope.Next)
        {
            operation.Charge(1);
            if (!scope.GeneratedMarkupNormalAppearance) continue;
            if (scope.Stream is not CopiedPdfObject stream || stream.Stream is null)
                throw new InvalidOperationException("A tagged markup appearance lost its stream bytes.");
            total = checked(total + stream.Stream.LongLength
                + MarkupNormalStructurePrefix.Length + MarkupNormalStructureSuffix.Length);
        }
        return total;
    }

    private StructureAppearanceRemap[] StageGeneratedWidgetNormalAppearanceRemaps(
        FormAppearanceCandidate candidate, Func<CopiedPdfObject, CopiedPdfValue> output,
        string operation, CancellationToken token, ref long retainedAppearance)
    {
        if (authoredStructure is null) return [];
        int scopeCount = 0;
        for (var scope = authoredStructure.FirstPage; scope is not null; scope = scope.Next)
        {
            candidate.Node();
            if (scope.GeneratedWidgetNormalAppearance) scopeCount = checked(scopeCount + 1);
        }
        if (scopeCount == 0) return [];
        RequireCapacity(options.MaxAnnotationNodes, scopeCount, "MaxAnnotationNodes", operation);
        candidate.Reserve(ImportArrayStorage(scopeCount, IntPtr.Size));
        candidate.Reserve(ImportArrayStorage(scopeCount, 24));
        var scopes = new List<AuthoredStructurePage>(scopeCount);
        for (var scope = authoredStructure.FirstPage; scope is not null; scope = scope.Next)
        {
            candidate.Work();
            if (scope.GeneratedWidgetNormalAppearance) scopes.Add(scope);
        }
        var remaps = new List<StructureAppearanceRemap>(scopes.Count);
        for (int i = 0; i < scopes.Count; i++)
        {
            candidate.Work();
            var scope = scopes[i];
            if (scope.AppearanceOwner is not CopiedPdfObject widget)
                throw new InvalidOperationException("A generated appearance association lost its widget owner.");
            if (scope.AppearanceItem is not { GeneratedWidgetNormalAppearance: true, StreamOwner: true } item
                || !ReferenceEquals(item.Stream, scope.Stream)
                || scope.AppearanceKind != PdfStructureAppearanceKind.Normal)
                throw new InvalidOperationException("A generated appearance association lost its MCR binding.");
            bool firstForWidget = true;
            for (int prior = 0; prior < i; prior++)
            {
                candidate.Work();
                if (ReferenceEquals(scopes[prior].AppearanceOwner, widget)) { firstForWidget = false; break; }
            }
            if (!firstForWidget) continue;
            token.ThrowIfCancellationRequested();

            int expectedCount = 0;
            foreach (var candidateScope in scopes)
            {
                candidate.Work();
                if (ReferenceEquals(candidateScope.AppearanceOwner, widget)) expectedCount++;
            }
            var actual = ReadGeneratedNormalAppearances(candidate, output(widget), operation);
            try
            {
                if (actual.Length != expectedCount) throw candidate.Unsupported();
                int state = 0;
                foreach (var expected in scopes)
                {
                    candidate.Work();
                    if (!ReferenceEquals(expected.AppearanceOwner, widget)) continue;
                    var expectedName = expected.AppearanceStateName;
                    var actualName = actual[state].StateName;
                    if (expectedName is null ? actualName is not null
                        : actualName is null || !expectedName.AsSpan().SequenceEqual(actualName))
                        throw candidate.Unsupported();
                    var stream = actual[state].Stream;
                    long wrappedLength = checked((long)(stream.Stream?.Length ?? throw candidate.Unsupported())
                        + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
                    RequireCapacity(options.MaxContentBytesPerStream, wrappedLength, "MaxContentBytesPerStream", operation);
                    RequireCapacity(options.MaxAnnotationAppearanceBytes, wrappedLength, "MaxAnnotationAppearanceBytes", operation);
                    retainedAppearance = checked(retainedAppearance + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
                    remaps.Add(new(expected, stream));
                    state++;
                }
            }
            finally
            {
                candidate.Release(ImportArrayStorage(actual.Length, IntPtr.Size));
                foreach (var appearance in actual)
                    if (appearance.StateName is { } name) candidate.Release(ImportArrayStorage(name.Length, 1));
            }
        }
        candidate.Operation.Check();
        RequireCapacity(options.MaxAnnotationAppearanceBytes, retainedAppearance, "MaxAnnotationAppearanceBytes", operation);
        var staged = candidate.Array<StructureAppearanceRemap>(remaps.Count, 24);
        for (int i = 0; i < staged.Length; i++) { candidate.Work(); staged[i] = remaps[i]; }
        return staged;
    }

    private StructureAppearanceRemap[] StageGeneratedWidgetAlternateAppearanceRemaps(
        FormAppearanceCandidate candidate, Func<CopiedPdfObject, CopiedPdfValue> output,
        string operation, CancellationToken token, ref long retainedAppearance)
    {
        if (authoredStructure is null) return [];
        int scopeCount = 0;
        for (var scope = authoredStructure.FirstPage; scope is not null; scope = scope.Next)
        {
            candidate.Node();
            if (scope.GeneratedWidgetAlternateAppearance) scopeCount = checked(scopeCount + 1);
        }
        if (scopeCount == 0) return [];
        RequireCapacity(options.MaxAnnotationNodes, scopeCount, "MaxAnnotationNodes", operation);
        candidate.Reserve(ImportArrayStorage(scopeCount, IntPtr.Size));
        candidate.Reserve(ImportArrayStorage(scopeCount, 24));
        var remaps = new List<StructureAppearanceRemap>(scopeCount);
        for (var scope = authoredStructure.FirstPage; scope is not null; scope = scope.Next)
        {
            candidate.Work();
            if (!scope.GeneratedWidgetAlternateAppearance) continue;
            token.ThrowIfCancellationRequested();
            if (scope.AppearanceOwner is not CopiedPdfObject widget
                || scope.AppearanceKind is not (PdfStructureAppearanceKind.Rollover or PdfStructureAppearanceKind.Down)
                || scope.AppearanceItem is not { GeneratedWidgetAlternateAppearance: true, StreamOwner: true } item
                || !ReferenceEquals(item.Stream, scope.Stream))
                throw new InvalidOperationException("A generated alternate appearance association lost its owner or MCR binding.");
            string key = scope.AppearanceKind == PdfStructureAppearanceKind.Rollover ? "R" : "D";
            var native = output(widget);
            var ap = FormEntry(native, "AP");
            var raw = ap?.Kind == CopiedPdfKind.Dictionary ? FormEntry(ap, key) : null;
            if (raw is not { Kind: CopiedPdfKind.Reference, Target: { } stream }
                || stream.SourceObject is not null || stream.StreamKind != CopiedPdfStreamKind.Appearance
                || stream.Stream is null || !stream.FormAppearanceCurrent || !stream.FormAppearanceCanonical
                || FormEntry(stream.Value, "Filter") is not null || FormEntry(stream.Value, "DecodeParms") is not null)
                throw StructureBoundary(operation, "I66-110-widget-alternate-appearance-profile");
            foreach (var prior in remaps)
            {
                candidate.Work();
                if (ReferenceEquals(prior.Stream, stream))
                    throw StructureBoundary(operation, "I66-110-widget-alternate-appearance-profile");
            }
            for (var candidateScope = authoredStructure.FirstPage; candidateScope is not null; candidateScope = candidateScope.Next)
            {
                candidate.Work();
                if (!candidateScope.GeneratedWidgetAlternateAppearance
                    || !ReferenceEquals(candidateScope.AppearanceOwner, widget) || candidateScope.AppearanceKind != scope.AppearanceKind)
                    continue;
                if (!ReferenceEquals(candidateScope, scope))
                    throw new InvalidOperationException("A widget appearance kind is associated more than once.");
            }
            long wrappedLength = checked((long)stream.Stream.Length
                + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
            RequireCapacity(options.MaxContentBytesPerStream, wrappedLength, "MaxContentBytesPerStream", operation);
            RequireCapacity(options.MaxAnnotationAppearanceBytes, wrappedLength, "MaxAnnotationAppearanceBytes", operation);
            retainedAppearance = checked(retainedAppearance + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
            remaps.Add(new(scope, stream));
        }
        candidate.Operation.Check();
        RequireCapacity(options.MaxAnnotationAppearanceBytes, retainedAppearance, "MaxAnnotationAppearanceBytes", operation);
        var staged = candidate.Array<StructureAppearanceRemap>(remaps.Count, 24);
        for (int i = 0; i < staged.Length; i++) { candidate.Work(); staged[i] = remaps[i]; }
        return staged;
    }
}
