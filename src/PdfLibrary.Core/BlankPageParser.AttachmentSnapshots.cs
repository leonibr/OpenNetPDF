namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<bool> AdmitMixedWidgetedCheckboxAssociatedFiles(FormContext context,
        Dictionary catalog, Dictionary form, Array roots, SourceNavigationContext pages)
    {
        if (!sanitizationAttachmentsSelected || sourceStructure is not null || roots.Items.Count != 2
            || context.Nodes.Count != 3 || context.Widgets.Count != 2 || pages.Pages.Count != 1
            || roots.Items[0] is not Reference firstRoot || roots.Items[1] is not Reference secondRoot
            || !TryRoot(firstRoot, out var first) || !TryRoot(secondRoot, out var second)) return false;
        FormNode? flat = null, hierarchy = null;
        if (first.Children.Count == 0 && second.Children.Count == 1) { flat = first; hierarchy = second; }
        else if (second.Children.Count == 0 && first.Children.Count == 1) { flat = second; hierarchy = first; }
        if (flat is null || hierarchy is null || flat.Terminal == false || hierarchy.Terminal
            || hierarchy.Children.Count != 1) return false;
        var terminal = context.Nodes[hierarchy.Children[0]];
        if (!terminal.Terminal || terminal.Children.Count != 0 || terminal.Parent != hierarchy.Index
            || terminal.Widgets.Count != 1 || flat.Widgets.Count != 1 || context.Widgets.Count != 2
            || flat.Parent is not null || flat.Widgets[0].Page != 0 || terminal.Widgets[0].Page != 0
            || flat.Reference == hierarchy.Reference || flat.Reference == terminal.Reference
            || hierarchy.Reference == terminal.Reference) return false;

        if (!CheckboxNode(flat, true) || !CheckboxNode(hierarchy, false) || !CheckboxNode(terminal, false)
            || !UniqueNames(flat, hierarchy, terminal)
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields
            || fields.Items.Count != 2 || !fields.Items.Contains(flat.Reference) || !fields.Items.Contains(hierarchy.Reference)
            || !TryGet(hierarchy.Dictionary, "Kids", out var rawHierarchyKids) || rawHierarchyKids is not Array hierarchyKids
            || hierarchyKids.Items.Count != 1 || hierarchyKids.Items[0] is not Reference child || child != terminal.Reference
            || !TryGet(terminal.Dictionary, "Parent", out var rawTerminalParent)
            || rawTerminalParent is not Reference terminalParent || terminalParent != hierarchy.Reference
            || !TryGet(flat.Dictionary, "Kids", out var rawFlatKids) || rawFlatKids is not Array flatKids
            || flatKids.Items.Count != 1 || flatKids.Items[0] is not Reference flatWidgetRef
            || flatWidgetRef != flat.Widgets[0].Reference
            || !TryGet(terminal.Dictionary, "Kids", out var rawTerminalKids) || rawTerminalKids is not Array terminalKids
            || terminalKids.Items.Count != 1 || terminalKids.Items[0] is not Reference terminalWidgetRef
            || terminalWidgetRef != terminal.Widgets[0].Reference
            || !TryGet(flat.Dictionary, "AF", out var flatAf) || flatAf is not Array flatFiles || flatFiles.Items.Count < 1
            || !TryGet(hierarchy.Dictionary, "AF", out _) && !TryGet(terminal.Dictionary, "AF", out _)
            || TryGet(hierarchy.Dictionary, "AF", out _) && TryGet(terminal.Dictionary, "AF", out _)
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm", "Names") || !OnlyKeys(form, "Fields")) return false;

        var hierarchyOwner = TryGet(hierarchy.Dictionary, "AF", out _) ? hierarchy : terminal;
        if (!TryGet(hierarchyOwner.Dictionary, "AF", out var hierarchyAf) || hierarchyAf is not Array hierarchyFiles
            || hierarchyFiles.Items.Count < 1 || TryGet(flat.Dictionary, "AFRelationship", out _)
            || TryGet(hierarchyOwner.Dictionary, "AFRelationship", out _)
            || !OnlyKeys(flat.Dictionary, "FT", "T", "TU", "TM", "V", "Ff", "Kids", "AF")
            || !OnlyKeys(hierarchy.Dictionary, "FT", "T", "TU", "TM", "Ff", "Kids", "AF")
            || !OnlyKeys(terminal.Dictionary, "Parent", "T", "TU", "TM", "V", "DV", "Ff", "Kids", "AF")
            || !ValidateOptionalAlternate(flat.Dictionary) || !ValidateOptionalAlternate(hierarchy.Dictionary)
            || !ValidateOptionalAlternate(terminal.Dictionary)) return false;

        var allFiles = new List<Reference>();
        foreach (var filesArray in new[] { flatFiles, hierarchyFiles })
            foreach (var item in filesArray.Items)
            {
                context.Work();
                if (item is not Reference reference || allFiles.Contains(reference)) return false;
                allFiles.Add(reference);
                if (allFiles.Count > budget.Limits.MaxAttachments) return false;
            }

        var page = pages.Pages[0];
        if (!ExactPage(page.Dictionary) || !await ExactPageTree(page).ConfigureAwait(false)
            || !OnlyKeys(page.Dictionary, "Type", "Parent", "MediaBox", "Resources", "Contents", "Annots")
            || !TryGet(page.Dictionary, "Resources", out var rawResources) || rawResources is not Dictionary { Items.Count: 0 }
            || !TryGet(page.Dictionary, "Annots", out var rawAnnots) || rawAnnots is not Array annots
            || annots.Items.Count != 2 || !annots.Items.Contains(flat.Widgets[0].Reference)
            || !annots.Items.Contains(terminal.Widgets[0].Reference)
            || !await WidgetFacts(flat.Widgets[0], flat, page.Reference, true).ConfigureAwait(false)
            || !await WidgetFacts(terminal.Widgets[0], terminal, page.Reference, false).ConfigureAwait(false)
            || !TryGet(page.Dictionary, "Contents", out var rawContent) || rawContent is not Reference contentReference
            || allFiles.Contains(contentReference) || !await EmptyContents(contentReference).ConfigureAwait(false)
            || UsesAppearance(contentReference, flat.Widgets[0]) || UsesAppearance(contentReference, terminal.Widgets[0])) return false;
        return true;

        bool TryRoot(Reference reference, out FormNode node)
        {
            foreach (var candidate in context.Nodes)
                if (candidate.Parent is null && candidate.Reference == reference) { node = candidate; return true; }
            node = null!; return false;
        }
        bool CheckboxNode(FormNode node, bool flatNode)
        {
            if (!TryGet(node.Dictionary, "FT", out var rawFt) || rawFt is not Name ft || !Matches(ft.Bytes, "Btn")
                || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text
                || TryGet(node.Dictionary, "Ff", out var rawFlags) && rawFlags is not Number { Integer: 0 }) return false;
            if (flatNode)
                return TryGet(node.Dictionary, "V", out var rawValue) && rawValue is Name value && Matches(value.Bytes, "Off")
                    && !TryGet(node.Dictionary, "DV", out _);
            if (ReferenceEquals(node, hierarchy))
                return !TryGet(node.Dictionary, "V", out _) && !TryGet(node.Dictionary, "DV", out _);
            return TryGet(node.Dictionary, "V", out var terminalValue) && terminalValue is Name terminalName
                && Matches(terminalName.Bytes, "Yes")
                && (!TryGet(node.Dictionary, "DV", out var rawDefault)
                    || rawDefault is Name defaultValue && (Matches(defaultValue.Bytes, "Off") || Matches(defaultValue.Bytes, "Yes")));
        }
        bool UniqueNames(params FormNode[] nodes)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                if (!TryGet(nodes[i].Dictionary, "T", out var left) || left is not Text leftText) return false;
                for (int j = 0; j < i; j++)
                {
                    context.Work();
                    if (!TryGet(nodes[j].Dictionary, "T", out var right) || right is not Text rightText
                        || leftText.Bytes.AsSpan().SequenceEqual(rightText.Bytes)) return false;
                }
            }
            return true;
        }
        bool ValidateOptionalAlternate(Dictionary dictionary)
            => (!TryGet(dictionary, "TU", out var tu) || tu is Text)
                && (!TryGet(dictionary, "TM", out var tm) || tm is Text);
        bool OnlyKeys(Dictionary dictionary, params string[] keys)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                context.Work(); bool found = false;
                foreach (var key in keys) if (Matches(entry.Key, key)) { found = true; break; }
                if (!found) return false;
                for (int previous = 0; previous < i; previous++)
                {
                    context.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
            }
            return true;
        }
        bool ExactPage(Dictionary dictionary)
            => TryGet(dictionary, "Type", out var type) && type is Name pageType && Matches(pageType.Bytes, "Page")
                && TryGet(dictionary, "MediaBox", out var boxValue) && boxValue is Array box && box.Items.Count == 4
                && box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawPages)
                || rawPages is not Reference || await context.Resolve(rawPages).ConfigureAwait(false) is not Dictionary pageTree
                || !OnlyKeys(pageTree, "Type", "Kids", "Count")
                || !TryGet(pageTree, "Type", out var type) || type is not Name pagesType || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(pageTree, "Count", out var count) || count is not Number { Integer: 1 }
                || !TryGet(pageTree, "Kids", out var kidsValue) || kidsValue is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference child || child != sourcePage.Reference) return false;
            return true;
        }
        async ValueTask<bool> WidgetFacts(FormWidget widget, FormNode field, Reference pageReference, bool flatWidget)
        {
            var dictionary = widget.Dictionary;
            var expectedLeft = flatWidget ? 20 : 100;
            if (!OnlyKeys(dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F", "AS", "AP")
                || !TryGet(dictionary, "Type", out var type) || type is not Name annot || !Matches(annot.Bytes, "Annot")
                || !TryGet(dictionary, "Subtype", out var subtypeValue) || subtypeValue is not Name subtype || !Matches(subtype.Bytes, "Widget")
                || !TryGet(dictionary, "Parent", out var parentValue) || parentValue is not Reference parent || parent != field.Reference
                || !TryGet(dictionary, "P", out var pageValue) || pageValue is not Reference pageRef || pageRef != pageReference
                || !TryGet(dictionary, "F", out var flags) || flags is not Number { Integer: 4 }
                || !TryGet(dictionary, "AS", out var asValue) || asValue is not Name appearanceState
                || !TryGet(field.Dictionary, "V", out var value) || value is not Name fieldValue
                || !appearanceState.Bytes.AsSpan().SequenceEqual(fieldValue.Bytes)
                || !TryGet(dictionary, "Rect", out var rectValue) || rectValue is not Array rect || rect.Items.Count != 4
                || rect.Items[0] is not Number { } left || left.Value != expectedLeft
                || rect.Items[1] is not Number { Value: 20 } || rect.Items[2] is not Number { } right || right.Value != expectedLeft + 30
                || rect.Items[3] is not Number { Value: 50 }
                || !TryGet(dictionary, "AP", out var apValue) || apValue is not Dictionary ap || !OnlyKeys(ap, "N")
                || !TryGet(ap, "N", out var normalValue) || normalValue is not Dictionary normal || normal.Items.Count != 2
                || !OnlyKeys(normal, "Off", "Yes")
                || !TryGet(normal, "Off", out var offValue) || offValue is not Reference off
                || !TryGet(normal, "Yes", out var yesValue) || yesValue is not Reference yes || off == yes) return false;
            if (off == yes || allFiles.Contains(off) || allFiles.Contains(yes)) return false;
            foreach (var other in context.Widgets)
            {
                context.Work();
                if (ReferenceEquals(other, widget)) continue;
                if (TryGet(other.Dictionary, "AP", out var otherApValue) && otherApValue is Dictionary otherAp
                    && TryGet(otherAp, "N", out var otherNormalValue) && otherNormalValue is Dictionary otherNormal)
                    foreach (var entry in otherNormal.Items)
                    {
                        context.Work();
                        if (entry.Value is Reference otherStream && (otherStream == off || otherStream == yes)) return false;
                    }
            }
            foreach (var stream in new[] { off, yes })
            {
                context.Work();
                var header = context.Asynchronous ? await ReadImportObjectAsync(stream).ConfigureAwait(false) : ReadImportObject(stream);
                if (!header.Stream || header.Value is not Dictionary streamDictionary
                    || !TryGet(streamDictionary, "Subtype", out var sub) || sub is not Name formName || !Matches(formName.Bytes, "Form")) return false;
            }
            return true;
        }
        async ValueTask<bool> EmptyContents(Reference reference)
        {
            var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            return header.Stream && header.Length == 0 && header.Value is Dictionary streamDictionary
                && streamDictionary.Items.Count == 1 && TryGet(streamDictionary, "Length", out var length)
                && length is Number { Integer: 0 };
        }
        bool UsesAppearance(Reference reference, FormWidget widget)
        {
            if (!TryGet(widget.Dictionary, "AP", out var apValue) || apValue is not Dictionary ap
                || !TryGet(ap, "N", out var normalValue) || normalValue is not Dictionary normal) return true;
            foreach (var entry in normal.Items)
            {
                context.Work();
                if (entry.Value is Reference stream && stream == reference) return true;
            }
            return false;
        }
    }

    private async ValueTask<bool> AdmitWidgetedCheckboxAssociatedFile(FormContext context, FormNode owner,
        Dictionary catalog, Dictionary form, Array roots, SourceNavigationContext pages)
    {
        if (!sanitizationAttachmentsSelected || sourceStructure is not null || roots.Items.Count != 1
            || context.Nodes.Count is not (1 or 2) || context.Widgets.Count != 1 || pages.Pages.Count != 1)
            return false;

        bool hierarchy = context.Nodes.Count == 2;
        var rootNode = context.Nodes[0];
        var node = hierarchy ? context.Nodes[1] : rootNode;
        var widget = node.Widgets.Count == 1 ? node.Widgets[0] : null;
        int associatedFileOwners = 0;
        foreach (var fieldNode in context.Nodes)
        {
            context.Work();
            if (TryGet(fieldNode.Dictionary, "AF", out _))
                associatedFileOwners++;
        }
        if (!ReferenceEquals(node, owner) && !ReferenceEquals(rootNode, owner)
            || associatedFileOwners != 1 || hierarchy && rootNode.Reference == node.Reference
            || rootNode.Parent is not null || hierarchy && rootNode.Terminal || !hierarchy && !rootNode.Terminal
            || rootNode.Children.Count != (hierarchy ? 1 : 0)
            || hierarchy && rootNode.Children[0] != node.Index
            || hierarchy && node.Parent != rootNode.Index || !hierarchy && node.Parent is not null
            || node.Children.Count != 0 || !node.Terminal
            || widget is null || widget.Page != 0 || roots.Items[0] is not Reference root || root != rootNode.Reference
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields
            || fields.Items.Count != 1 || fields.Items[0] is not Reference field || field != rootNode.Reference
            || !TryGet(rootNode.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
            || !Matches(fieldType.Bytes, "Btn")
            || !TryGet(rootNode.Dictionary, "T", out var rawRootName) || rawRootName is not Text
            || hierarchy && TryGet(rootNode.Dictionary, "V", out _)
            || hierarchy && TryGet(rootNode.Dictionary, "DV", out _)
            || !TryGet(rootNode.Dictionary, "Kids", out var rawRootKids) || rawRootKids is not Array rootKids
            || rootKids.Items.Count != 1 || rootKids.Items[0] is not Reference childReference
            || childReference != (hierarchy ? node.Reference : widget.Reference)
            || TryGet(rootNode.Dictionary, "Ff", out var rawRootFieldFlags) && rawRootFieldFlags is not Number { Integer: 0 }
            || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text
            || !TryGet(node.Dictionary, "V", out var rawValue) || rawValue is not Name value
            || !Matches(value.Bytes, "Off") && !Matches(value.Bytes, "Yes")
            || TryGet(node.Dictionary, "Ff", out var rawFieldFlags) && rawFieldFlags is not Number { Integer: 0 }
            || !hierarchy && TryGet(node.Dictionary, "DV", out _)
            || hierarchy && TryGet(node.Dictionary, "DV", out var rawDefaultValue)
                && (rawDefaultValue is not Name defaultValue || !Matches(defaultValue.Bytes, "Off") && !Matches(defaultValue.Bytes, "Yes"))
            || !TryGet(node.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
            || kids.Items.Count != 1 || kids.Items[0] is not Reference widgetReference
            || widgetReference != widget.Reference
            || !TryGet(owner.Dictionary, "AF", out var rawAssociatedFiles) || rawAssociatedFiles is not Array
            || TryGet(rootNode.Dictionary, "AFRelationship", out _) || TryGet(node.Dictionary, "AFRelationship", out _)
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm", "Names")
            || !OnlyKeys(form, "Fields")
            || !OnlyKeys(rootNode.Dictionary, hierarchy
                ? new[] { "FT", "T", "TU", "TM", "Ff", "Kids", "AF" }
                : new[] { "FT", "T", "V", "Ff", "Kids", "AF" })
            || hierarchy && !OnlyKeys(node.Dictionary, "Parent", "T", "TU", "TM", "V", "DV", "Ff", "Kids", "AF")
            || !hierarchy && !OnlyKeys(node.Dictionary, "FT", "T", "V", "Ff", "Kids", "AF")
            || !OnlyKeys(widget.Dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F", "AS", "AP")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources", "Contents", "Annots")
            || hierarchy && (!ValidateOptionalAlternateName(rootNode.Dictionary, "TU") || !ValidateOptionalAlternateName(rootNode.Dictionary, "TM")
                || !ValidateOptionalAlternateName(node.Dictionary, "TU") || !ValidateOptionalAlternateName(node.Dictionary, "TM"))
            || !ExactPage(pages.Pages[0].Dictionary)
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary { Items.Count: 0 }
            || !TryGet(pages.Pages[0].Dictionary, "Annots", out var rawAnnotations)
            || rawAnnotations is not Array annotations || annotations.Items.Count != 1
            || annotations.Items[0] is not Reference annotation || annotation != widget.Reference
            || !TryGet(widget.Dictionary, "Type", out var rawWidgetType) || rawWidgetType is not Name widgetType
            || !Matches(widgetType.Bytes, "Annot")
            || !TryGet(widget.Dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
            || !Matches(subtype.Bytes, "Widget")
            || !TryGet(widget.Dictionary, "Parent", out var rawParent) || rawParent is not Reference parent
            || parent != node.Reference
            || !TryGet(widget.Dictionary, "P", out var rawPage) || rawPage is not Reference page
            || page != pages.Pages[0].Reference
            || !ExactCheckboxWidgetRect(widget.Dictionary)
            || !TryGet(widget.Dictionary, "F", out var rawWidgetFlags) || rawWidgetFlags is not Number { Integer: 4 }
            || !TryGet(widget.Dictionary, "AS", out var rawAppearanceState) || rawAppearanceState is not Name appearanceState
            || !value.Bytes.AsSpan().SequenceEqual(appearanceState.Bytes))
            return false;

        if (!TryGet(widget.Dictionary, "AP", out var rawAppearance) || rawAppearance is not Dictionary appearance
            || !OnlyKeys(appearance, "N") || !TryGet(appearance, "N", out var rawNormal)
            || rawNormal is not Dictionary normal || normal.Items.Count != 2
            || !TryGet(normal, "Off", out var rawOff) || rawOff is not Reference offStream
            || !TryGet(normal, "Yes", out var rawYes) || rawYes is not Reference yesStream
            || offStream == yesStream)
            return false;

        var offHeader = context.Asynchronous
            ? await ReadImportObjectAsync(offStream).ConfigureAwait(false)
            : ReadImportObject(offStream);
        var yesHeader = context.Asynchronous
            ? await ReadImportObjectAsync(yesStream).ConfigureAwait(false)
            : ReadImportObject(yesStream);
        if (!offHeader.Stream || !yesHeader.Stream
            || offHeader.Value is not Dictionary offDictionary
            || yesHeader.Value is not Dictionary yesDictionary
            || !TryGet(offDictionary, "Subtype", out var offSubtype) || offSubtype is not Name offForm
            || !Matches(offForm.Bytes, "Form")
            || !TryGet(yesDictionary, "Subtype", out var yesSubtype) || yesSubtype is not Name yesForm
            || !Matches(yesForm.Bytes, "Form"))
            return false;

        if (!TryGet(pages.Pages[0].Dictionary, "Contents", out var rawContents)
            || rawContents is not Reference contentReference)
            return false;
        if (contentReference == offStream || contentReference == yesStream) return false;
        foreach (var item in ((Array)rawAssociatedFiles).Items)
        {
            context.Work();
            if (item is not Reference fileReference || fileReference == contentReference
                || fileReference == offStream || fileReference == yesStream)
                return false;
        }
        var content = context.Asynchronous
            ? await ReadImportObjectAsync(contentReference).ConfigureAwait(false)
            : ReadImportObject(contentReference);
        if (!content.Stream || content.Length != 0
            || content.Value is not Dictionary { Items.Count: 1 } contentDictionary
            || !TryGet(contentDictionary, "Length", out var rawLength)
            || rawLength is not Number { Integer: 0 })
            return false;

        return true;

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                context.Work();
                var entry = dictionary.Items.ElementAt(i);
                for (int previous = 0; previous < i; previous++)
                {
                    context.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    context.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
            => TryGet(dictionary, "Type", out var rawType) && rawType is Name pageType
                && Matches(pageType.Bytes, "Page")
                && TryGet(dictionary, "MediaBox", out var rawBox) && rawBox is Array box && box.Items.Count == 4
                && box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };

        bool ExactCheckboxWidgetRect(Dictionary dictionary)
            => TryGet(dictionary, "Rect", out var rawRect) && rawRect is Array rect && rect.Items.Count == 4
                && rect.Items[0] is Number { Value: 20 } && rect.Items[1] is Number { Value: 20 }
                && rect.Items[2] is Number { Value: 50 } && rect.Items[3] is Number { Value: 50 };

        bool ValidateOptionalAlternateName(Dictionary dictionary, string key)
            => !TryGet(dictionary, key, out var value) || value is Text;

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawPages)
                || rawPages is not Reference || await context.Resolve(rawPages).ConfigureAwait(false) is not Dictionary pageTree
                || !OnlyKeys(pageTree, "Type", "Kids", "Count")
                || !TryGet(pageTree, "Type", out var rawPagesType) || rawPagesType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(pageTree, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(pageTree, "Kids", out var rawPageKids) || rawPageKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child
                || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private void CaptureSanitizationMixedWidgetedCheckboxAssociatedFiles(FormContext context, Array roots, long origin)
    {
        int expectedRoots = roots.Items.Count;
        int expectedNodes = expectedRoots == 1 || expectedRoots == 2 ? 3 : expectedRoots == 3 ? 5 : 0;
        int expectedWidgets = expectedRoots == 1 ? 2 : expectedRoots;
        if (sanitizationWidgetedTextFieldAfOwnerOccurrences != 0 || expectedNodes == 0
            || context.Nodes.Count != expectedNodes || context.Widgets.Count != expectedWidgets)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        int ownerCount = 0, fileCount = 0;
        foreach (var node in context.Nodes)
        {
            budget.Work(1, origin);
            if (!TryGet(node.Dictionary, "AF", out var raw) || raw is Null) continue;
            if (raw is not Array associatedFiles || associatedFiles.Items.Count == 0
                || associatedFiles.Items.Count > budget.Limits.MaxAttachments - fileCount)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            ownerCount++;
            fileCount += associatedFiles.Items.Count;
        }
        int expectedOwnerCount = expectedRoots == 1 ? ownerCount : expectedRoots;
        if (ownerCount != expectedOwnerCount || expectedOwnerCount is < 1 or > 3 || fileCount == 0)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        long fileStorage = checked(64L + 16L * fileCount);
        budget.Storage(fileStorage, origin);
        sanitizationWidgetedTextFieldAfFileStorage = fileStorage;
        var owners = new List<FormNode>(Math.Max(1, expectedOwnerCount));
        var files = new List<Reference>(fileCount);
        foreach (var node in context.Nodes)
        {
            budget.Work(1, origin);
            if (!TryGet(node.Dictionary, "AF", out var raw) || raw is Null) continue;
            if (raw is not Array associatedFiles || associatedFiles.Items.Count == 0)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            owners.Add(node);
            foreach (var item in associatedFiles.Items)
            {
                budget.Work(1, origin);
                if (item is not Reference file || files.Contains(file))
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                files.Add(file);
            }
        }
        if (owners.Count != expectedOwnerCount || files.Count == 0)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        sanitizationWidgetedTextFieldAfFileReferences = files.ToArray();

        long retainedStorage = checked(64L + 16L * context.Nodes.Count + 16L * context.Widgets.Count + 16L * (owners.Count - 1));
        budget.Storage(retainedStorage, origin);
        var fieldIdentities = new PdfRedactionSourceIdentity[context.Nodes.Count];
        var widgetIdentities = new PdfRedactionSourceIdentity[context.Widgets.Count];
        for (int i = 0; i < context.Nodes.Count; i++)
        {
            budget.Work(1, origin);
            fieldIdentities[i] = new(context.Nodes[i].Reference.Object, context.Nodes[i].Reference.Generation);
        }
        for (int i = 0; i < context.Widgets.Count; i++)
        {
            budget.Work(1, origin);
            widgetIdentities[i] = new(context.Widgets[i].Reference.Object, context.Widgets[i].Reference.Generation);
        }
        var ownerIdentities = new PdfRedactionSourceIdentity[owners.Count];
        for (int i = 0; i < owners.Count; i++)
        {
            budget.Work(1, origin);
            ownerIdentities[i] = new(owners[i].Reference.Object, owners[i].Reference.Generation);
        }
        sanitizationWidgetedTextFieldAfOwnerOccurrences = 1;
        sanitizationWidgetedTextFieldAfRetainedIdentity = new(ownerIdentities[0], fieldIdentities,
            widgetIdentities, retainedStorage, ownerIdentities);
    }

    private async ValueTask<bool> AdmitWidgetedCheckboxBranchAssociatedFile(FormContext context,
        Dictionary catalog, Dictionary form, Array roots, SourceNavigationContext pages)
    {
        if (!sanitizationAttachmentsSelected || sourceStructure is not null || roots.Items.Count != 1
            || context.Nodes.Count != 3 || context.Widgets.Count != 2 || pages.Pages.Count != 1
            || roots.Items[0] is not Reference rootReference || !TryNode(rootReference, out var root)
            || root.Parent is not null || root.Terminal || root.Children.Count != 2 || root.Widgets.Count != 0
            || root.Children[0] == root.Children[1]) return false;

        var first = context.Nodes[root.Children[0]];
        var second = context.Nodes[root.Children[1]];
        if (!Terminal(first, root) || !Terminal(second, root) || first.Reference == second.Reference
            || first.Reference == root.Reference || second.Reference == root.Reference
            || !UniqueNames(root, first, second) || !UniqueFieldReferences()
            || !TryGet(form, "Fields", out var fieldsValue) || fieldsValue is not Array fields
            || fields.Items.Count != 1 || fields.Items[0] is not Reference onlyRoot || onlyRoot != root.Reference
            || !TryGet(root.Dictionary, "Kids", out var rootKidsValue) || rootKidsValue is not Array rootKids
            || rootKids.Items.Count != 2 || rootKids.Items[0] is not Reference firstChild || firstChild != first.Reference
            || rootKids.Items[1] is not Reference secondChild || secondChild != second.Reference
            || !TryGet(root.Dictionary, "FT", out var rootTypeValue) || rootTypeValue is not Name rootType || !Matches(rootType.Bytes, "Btn")
            || !TryGet(root.Dictionary, "T", out var rootName) || rootName is not Text
            || TryGet(root.Dictionary, "V", out _) || TryGet(root.Dictionary, "DV", out _)
            || !ZeroFlags(root.Dictionary)
            || !TerminalValue(first, "Off") || !TerminalValue(second, "Yes")
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm", "Names") || !OnlyKeys(form, "Fields")
            || !OnlyKeys(root.Dictionary, "FT", "T", "Ff", "Kids", "AF")
            || !OnlyKeys(first.Dictionary, "Parent", "T", "V", "Ff", "Kids", "AF")
            || !OnlyKeys(second.Dictionary, "Parent", "T", "V", "Ff", "Kids", "AF")) return false;

        int ownerCount = 0;
        var fileReferences = new List<Reference>();
        foreach (var node in new[] { root, first, second })
        {
            context.Work();
            if (!TryGet(node.Dictionary, "AF", out var rawAf) || rawAf is Null) continue;
            if (rawAf is not Array af || af.Items.Count == 0) return false;
            ownerCount++;
            foreach (var item in af.Items)
            {
                context.Work();
                if (item is not Reference file || fileReferences.Contains(file)
                    || fileReferences.Count >= budget.Limits.MaxAttachments) return false;
                foreach (var field in context.Nodes)
                {
                    context.Work();
                    if (field.Reference == file) return false;
                }
                foreach (var widget in context.Widgets)
                {
                    context.Work();
                    if (widget.Reference == file) return false;
                }
                fileReferences.Add(file);
            }
        }
        if (ownerCount is < 2 or > 3 || fileReferences.Count == 0
            || TryGet(root.Dictionary, "AFRelationship", out _)
            || TryGet(first.Dictionary, "AFRelationship", out _) || TryGet(second.Dictionary, "AFRelationship", out _)) return false;

        var widgets = new[] { first.Widgets[0], second.Widgets[0] };
        foreach (var widget in widgets)
        foreach (var node in context.Nodes)
        {
            context.Work();
            if (widget.Reference == node.Reference) return false;
        }
        if (widgets[0].Reference == widgets[1].Reference) return false;
        var page = pages.Pages[0];
        if (!ExactPage(page.Dictionary) || !await ExactPageTree(page).ConfigureAwait(false)
            || !OnlyKeys(page.Dictionary, "Type", "Parent", "MediaBox", "Resources", "Contents", "Annots")
            || !TryGet(page.Dictionary, "Resources", out var resourcesValue) || resourcesValue is not Dictionary { Items.Count: 0 }
            || !TryGet(page.Dictionary, "Annots", out var annotsValue) || annotsValue is not Array annots
            || annots.Items.Count != 2 || !annots.Items.Contains(widgets[0].Reference) || !annots.Items.Contains(widgets[1].Reference)
            || !await WidgetFacts(widgets[0], first, page.Reference, 20).ConfigureAwait(false)
            || !await WidgetFacts(widgets[1], second, page.Reference, 100).ConfigureAwait(false)
            || !TryGet(page.Dictionary, "Contents", out var contentsValue) || contentsValue is not Reference contents
            || fileReferences.Contains(contents) || UsesAppearance(contents, widgets[0]) || UsesAppearance(contents, widgets[1])
            || !await EmptyContents(contents).ConfigureAwait(false)) return false;
        return true;

        bool TryNode(Reference reference, out FormNode node)
        {
            foreach (var candidate in context.Nodes)
                if (candidate.Parent is null && candidate.Reference == reference) { node = candidate; return true; }
            node = null!; return false;
        }
        bool Terminal(FormNode node, FormNode parent)
            => node.Parent == parent.Index && node.Terminal && node.Children.Count == 0 && node.Widgets.Count == 1
                && node.Widgets[0].Page == 0
                && TryGet(node.Dictionary, "Parent", out var rawParent) && rawParent is Reference parentReference
                && parentReference == parent.Reference
                && TryGet(node.Dictionary, "Kids", out var rawKids) && rawKids is Array kids && kids.Items.Count == 1
                && kids.Items[0] is Reference widgetReference && widgetReference == node.Widgets[0].Reference;
        bool ZeroFlags(Dictionary dictionary)
            => !TryGet(dictionary, "Ff", out var flags) || flags is Number { Integer: 0 };
        bool TerminalValue(FormNode node, string expected)
            => TryGet(node.Dictionary, "T", out var name) && name is Text
                && TryGet(node.Dictionary, "V", out var value) && value is Name state && Matches(state.Bytes, expected)
                && !TryGet(node.Dictionary, "DV", out _) && ZeroFlags(node.Dictionary);
        bool UniqueNames(params FormNode[] nodes)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                if (!TryGet(nodes[i].Dictionary, "T", out var leftValue) || leftValue is not Text left) return false;
                for (int j = 0; j < i; j++)
                {
                    context.Work();
                    if (!TryGet(nodes[j].Dictionary, "T", out var rightValue) || rightValue is not Text right
                        || left.Bytes.AsSpan().SequenceEqual(right.Bytes)) return false;
                }
            }
            return true;
        }
        bool UniqueFieldReferences()
        {
            for (int i = 0; i < context.Nodes.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    context.Work();
                    if (context.Nodes[i].Reference == context.Nodes[j].Reference) return false;
                }
            return true;
        }
        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i); context.Work(); bool found = false;
                foreach (var key in allowed) if (Matches(entry.Key, key)) { found = true; break; }
                if (!found) return false;
                for (int previous = 0; previous < i; previous++)
                {
                    context.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
            }
            return true;
        }
        bool ExactPage(Dictionary dictionary)
            => TryGet(dictionary, "Type", out var typeValue) && typeValue is Name pageType && Matches(pageType.Bytes, "Page")
                && TryGet(dictionary, "MediaBox", out var boxValue) && boxValue is Array box && box.Items.Count == 4
                && box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawPages)
                || rawPages is not Reference || await context.Resolve(rawPages).ConfigureAwait(false) is not Dictionary tree
                || !OnlyKeys(tree, "Type", "Kids", "Count")
                || !TryGet(tree, "Type", out var typeValue) || typeValue is not Name type || !Matches(type.Bytes, "Pages")
                || !TryGet(tree, "Count", out var count) || count is not Number { Integer: 1 }
                || !TryGet(tree, "Kids", out var kidsValue) || kidsValue is not Array kids || kids.Items.Count != 1
                || kids.Items[0] is not Reference child || child != sourcePage.Reference) return false;
            return true;
        }
        async ValueTask<bool> WidgetFacts(FormWidget widget, FormNode field, Reference pageReference, int left)
        {
            var dictionary = widget.Dictionary;
            if (!OnlyKeys(dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F", "AS", "AP")
                || !TryGet(dictionary, "Type", out var typeValue) || typeValue is not Name annot || !Matches(annot.Bytes, "Annot")
                || !TryGet(dictionary, "Subtype", out var subtypeValue) || subtypeValue is not Name subtype || !Matches(subtype.Bytes, "Widget")
                || !TryGet(dictionary, "Parent", out var parentValue) || parentValue is not Reference parent || parent != field.Reference
                || !TryGet(dictionary, "P", out var pageValue) || pageValue is not Reference pageRef || pageRef != pageReference
                || !TryGet(dictionary, "F", out var flags) || flags is not Number { Integer: 4 }
                || !TryGet(dictionary, "AS", out var stateValue) || stateValue is not Name state
                || !TryGet(field.Dictionary, "V", out var fieldValue) || fieldValue is not Name value
                || !state.Bytes.AsSpan().SequenceEqual(value.Bytes)
                || !TryGet(dictionary, "Rect", out var rectValue) || rectValue is not Array rect || rect.Items.Count != 4
                || rect.Items[0] is not Number { } x || x.Value != left || rect.Items[1] is not Number { Value: 20 }
                || rect.Items[2] is not Number { } right || right.Value != left + 30 || rect.Items[3] is not Number { Value: 50 }
                || !TryGet(dictionary, "AP", out var apValue) || apValue is not Dictionary ap || !OnlyKeys(ap, "N")
                || !TryGet(ap, "N", out var normalValue) || normalValue is not Dictionary normal || normal.Items.Count != 2
                || !OnlyKeys(normal, "Off", "Yes") || !TryGet(normal, "Off", out var offValue) || offValue is not Reference off
                || !TryGet(normal, "Yes", out var yesValue) || yesValue is not Reference yes || off == yes
                || fileReferences.Contains(off) || fileReferences.Contains(yes)) return false;
            foreach (var other in context.Widgets)
            {
                context.Work(); if (ReferenceEquals(other, widget)) continue;
                if (TryGet(other.Dictionary, "AP", out var otherApValue) && otherApValue is Dictionary otherAp
                    && TryGet(otherAp, "N", out var otherNormalValue) && otherNormalValue is Dictionary otherNormal)
                    foreach (var entry in otherNormal.Items)
                    {
                        context.Work();
                        if (entry.Value is Reference otherStream && (otherStream == off || otherStream == yes)) return false;
                    }
            }
            foreach (var stream in new[] { off, yes })
            {
                context.Work();
                var header = context.Asynchronous ? await ReadImportObjectAsync(stream).ConfigureAwait(false) : ReadImportObject(stream);
                if (!header.Stream || header.Value is not Dictionary streamDictionary
                    || !TryGet(streamDictionary, "Subtype", out var subtypeItem) || subtypeItem is not Name formType
                    || !Matches(formType.Bytes, "Form")) return false;
            }
            return true;
        }
        async ValueTask<bool> EmptyContents(Reference reference)
        {
            var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            return header.Stream && header.Length == 0 && header.Value is Dictionary streamDictionary
                && streamDictionary.Items.Count == 1 && TryGet(streamDictionary, "Length", out var length)
                && length is Number { Integer: 0 };
        }
        bool UsesAppearance(Reference reference, FormWidget widget)
        {
            if (!TryGet(widget.Dictionary, "AP", out var apValue) || apValue is not Dictionary ap
                || !TryGet(ap, "N", out var normalValue) || normalValue is not Dictionary normal) return true;
            foreach (var entry in normal.Items)
            {
                context.Work();
                if (entry.Value is Reference stream && stream == reference) return true;
            }
            return false;
        }
    }

    private async ValueTask<bool> AdmitThreeWidgetedCheckboxAssociatedFileRoots(FormContext context,
        Dictionary catalog, Dictionary form, Array roots, SourceNavigationContext pages)
    {
        if (!sanitizationAttachmentsSelected || sourceStructure is not null || roots.Items.Count != 3
            || context.Nodes.Count != 5 || context.Widgets.Count != 3 || pages.Pages.Count != 1
            || roots.Items[0] is not Reference flatReference || roots.Items[1] is not Reference firstReference
            || roots.Items[2] is not Reference secondReference || !TryRoot(flatReference, out var flat)
            || !TryRoot(firstReference, out var firstRoot) || !TryRoot(secondReference, out var secondRoot)) return false;
        if (flat.Parent is not null || !flat.Terminal || flat.Children.Count != 0 || flat.Widgets.Count != 1
            || firstRoot.Parent is not null || firstRoot.Terminal || firstRoot.Children.Count != 1 || firstRoot.Widgets.Count != 0
            || secondRoot.Parent is not null || secondRoot.Terminal || secondRoot.Children.Count != 1 || secondRoot.Widgets.Count != 0)
            return false;
        if (flat.Reference == firstRoot.Reference || flat.Reference == secondRoot.Reference || firstRoot.Reference == secondRoot.Reference)
            return false;
        var firstTerminal = context.Nodes[firstRoot.Children[0]];
        var secondTerminal = context.Nodes[secondRoot.Children[0]];
        if (!ValidTerminal(firstTerminal, firstRoot) || !ValidTerminal(secondTerminal, secondRoot)
            || !UniqueNames(flat, firstRoot, firstTerminal, secondRoot, secondTerminal) || !UniqueReferences()
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields || fields.Items.Count != 3
            || !fields.Items.Contains(flat.Reference) || !fields.Items.Contains(firstRoot.Reference) || !fields.Items.Contains(secondRoot.Reference)
            || !TryWidgetChild(flat, flat.Widgets[0]) || !TryFieldChild(firstRoot, firstTerminal)
            || !TryFieldChild(secondRoot, secondTerminal)
            || !TryGet(flat.Dictionary, "AF", out var rawFlatFiles) || rawFlatFiles is not Array flatFiles || flatFiles.Items.Count == 0
            || !TryOwner(firstRoot, firstTerminal, out var firstOwner, out var firstFiles)
            || !TryOwner(secondRoot, secondTerminal, out var secondOwner, out var secondFiles)
            || TryGet(flat.Dictionary, "AFRelationship", out _) || TryGet(firstOwner.Dictionary, "AFRelationship", out _)
            || TryGet(secondOwner.Dictionary, "AFRelationship", out _)
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm", "Names") || !OnlyKeys(form, "Fields")) return false;
        if (!ValidFlat(flat) || !ValidHierarchyRoot(firstRoot) || !ValidHierarchyRoot(secondRoot)
            || !ValidTerminalValue(firstTerminal, "Off") || !ValidTerminalValue(secondTerminal, "Yes")
            || !OnlyKeys(flat.Dictionary, "FT", "T", "TU", "TM", "V", "Ff", "Kids", "AF")
            || !OnlyKeys(firstRoot.Dictionary, "FT", "T", "TU", "TM", "Ff", "Kids", "AF")
            || !OnlyKeys(firstTerminal.Dictionary, "Parent", "T", "TU", "TM", "V", "DV", "Ff", "Kids", "AF")
            || !OnlyKeys(secondRoot.Dictionary, "FT", "T", "TU", "TM", "Ff", "Kids", "AF")
            || !OnlyKeys(secondTerminal.Dictionary, "Parent", "T", "TU", "TM", "V", "DV", "Ff", "Kids", "AF")
            || !ValidateAlternate(flat.Dictionary) || !ValidateAlternate(firstRoot.Dictionary)
            || !ValidateAlternate(firstTerminal.Dictionary) || !ValidateAlternate(secondRoot.Dictionary)
            || !ValidateAlternate(secondTerminal.Dictionary)) return false;

        var allFiles = new List<Reference>();
        foreach (var filesArray in new[] { flatFiles, firstFiles, secondFiles })
        foreach (var item in filesArray.Items)
        {
            context.Work();
            if (item is not Reference file || allFiles.Contains(file)) return false;
            allFiles.Add(file);
            if (allFiles.Count > budget.Limits.MaxAttachments) return false;
        }
        var page = pages.Pages[0];
        var widgets = new[] { flat.Widgets[0], firstTerminal.Widgets[0], secondTerminal.Widgets[0] };
        foreach (var widget in widgets)
        foreach (var node in context.Nodes)
        {
            context.Work();
            if (node.Reference == widget.Reference) return false;
        }
        if (!ExactPage(page.Dictionary) || !await ExactPageTree(page).ConfigureAwait(false)
            || !OnlyKeys(page.Dictionary, "Type", "Parent", "MediaBox", "Resources", "Contents", "Annots")
            || !TryGet(page.Dictionary, "Resources", out var rawResources) || rawResources is not Dictionary { Items.Count: 0 }
            || !TryGet(page.Dictionary, "Annots", out var rawAnnots) || rawAnnots is not Array annots || annots.Items.Count != 3
            || widgets[0].Reference == widgets[1].Reference || widgets[0].Reference == widgets[2].Reference
            || widgets[1].Reference == widgets[2].Reference
            || widgets.Any(widget => !annots.Items.Contains(widget.Reference))
            || !await WidgetFacts(widgets[0], flat, page.Reference, 20).ConfigureAwait(false)
            || !await WidgetFacts(widgets[1], firstTerminal, page.Reference, 80).ConfigureAwait(false)
            || !await WidgetFacts(widgets[2], secondTerminal, page.Reference, 140).ConfigureAwait(false)
            || !TryGet(page.Dictionary, "Contents", out var rawContents) || rawContents is not Reference contents
            || allFiles.Contains(contents) || !await EmptyContents(contents).ConfigureAwait(false)
            || widgets.Any(widget => UsesAppearance(contents, widget))) return false;
        return true;

        bool TryRoot(Reference reference, out FormNode node)
        {
            foreach (var candidate in context.Nodes)
                if (candidate.Parent is null && candidate.Reference == reference) { node = candidate; return true; }
            node = null!; return false;
        }
        bool ValidTerminal(FormNode node, FormNode parent)
            => node.Terminal && node.Children.Count == 0 && node.Parent == parent.Index && node.Widgets.Count == 1
                && node.Widgets[0].Page == 0;
        bool TryWidgetChild(FormNode parent, FormWidget widget)
            => TryGet(parent.Dictionary, "Kids", out var raw) && raw is Array kids && kids.Items.Count == 1
                && kids.Items[0] is Reference child && child == widget.Reference;
        bool TryFieldChild(FormNode parent, FormNode child)
            => TryGet(parent.Dictionary, "Kids", out var raw) && raw is Array kids && kids.Items.Count == 1
                && kids.Items[0] is Reference reference && reference == child.Reference
                && TryGet(child.Dictionary, "Parent", out var rawParent) && rawParent is Reference parentReference
                && parentReference == parent.Reference
                && TryGet(child.Dictionary, "Kids", out var rawKids) && rawKids is Array kids2
                && kids2.Items.Count == 1 && kids2.Items[0] is Reference widget && widget == child.Widgets[0].Reference;
        bool TryOwner(FormNode parent, FormNode terminal, out FormNode owner, out Array files)
        {
            bool parentHas = TryGet(parent.Dictionary, "AF", out var parentValue);
            bool terminalHas = TryGet(terminal.Dictionary, "AF", out var terminalValue);
            owner = parentHas ? parent : terminal;
            var value = parentHas ? parentValue : terminalValue;
            files = value as Array ?? null!;
            return parentHas != terminalHas && value is Array { Items.Count: > 0 };
        }
        bool ValidFlat(FormNode node)
            => TryGet(node.Dictionary, "FT", out var typeValue) && typeValue is Name type && Matches(type.Bytes, "Btn")
                && TryGet(node.Dictionary, "T", out var name) && name is Text
                && TryGet(node.Dictionary, "V", out var value) && value is Name state && Matches(state.Bytes, "Off")
                && (!TryGet(node.Dictionary, "Ff", out var flags) || flags is Number { Integer: 0 });
        bool ValidHierarchyRoot(FormNode node)
            => TryGet(node.Dictionary, "FT", out var typeValue) && typeValue is Name type && Matches(type.Bytes, "Btn")
                && TryGet(node.Dictionary, "T", out var name) && name is Text
                && !TryGet(node.Dictionary, "V", out _) && !TryGet(node.Dictionary, "DV", out _)
                && (!TryGet(node.Dictionary, "Ff", out var flags) || flags is Number { Integer: 0 });
        bool ValidTerminalValue(FormNode node, string expected)
            => TryGet(node.Dictionary, "T", out var name) && name is Text
                && TryGet(node.Dictionary, "V", out var value) && value is Name state && Matches(state.Bytes, expected)
                && (!TryGet(node.Dictionary, "DV", out var defaultValue)
                    || defaultValue is Name defaultName && (Matches(defaultName.Bytes, "Off") || Matches(defaultName.Bytes, "Yes")))
                && (!TryGet(node.Dictionary, "Ff", out var flags) || flags is Number { Integer: 0 });
        bool UniqueNames(params FormNode[] nodes)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                if (!TryGet(nodes[i].Dictionary, "T", out var left) || left is not Text leftText) return false;
                for (int j = 0; j < i; j++)
                {
                    context.Work();
                    if (!TryGet(nodes[j].Dictionary, "T", out var right) || right is not Text rightText
                        || leftText.Bytes.AsSpan().SequenceEqual(rightText.Bytes)) return false;
                }
            }
            return true;
        }
        bool UniqueReferences()
        {
            for (int i = 0; i < context.Nodes.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    context.Work();
                    if (context.Nodes[i].Reference == context.Nodes[j].Reference) return false;
                }
            return true;
        }
        bool ValidateAlternate(Dictionary dictionary)
            => (!TryGet(dictionary, "TU", out var tu) || tu is Text) && (!TryGet(dictionary, "TM", out var tm) || tm is Text);
        bool OnlyKeys(Dictionary dictionary, params string[] keys)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i); context.Work(); bool found = false;
                foreach (var key in keys) if (Matches(entry.Key, key)) { found = true; break; }
                if (!found) return false;
                for (int previous = 0; previous < i; previous++)
                {
                    context.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
            }
            return true;
        }
        bool ExactPage(Dictionary dictionary)
            => TryGet(dictionary, "Type", out var type) && type is Name pageType && Matches(pageType.Bytes, "Page")
                && TryGet(dictionary, "MediaBox", out var boxValue) && boxValue is Array box && box.Items.Count == 4
                && box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawPages)
                || rawPages is not Reference || await context.Resolve(rawPages).ConfigureAwait(false) is not Dictionary pageTree
                || !OnlyKeys(pageTree, "Type", "Kids", "Count")
                || !TryGet(pageTree, "Type", out var type) || type is not Name pagesType || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(pageTree, "Count", out var count) || count is not Number { Integer: 1 }
                || !TryGet(pageTree, "Kids", out var kidsValue) || kidsValue is not Array kids || kids.Items.Count != 1
                || kids.Items[0] is not Reference child || child != sourcePage.Reference) return false;
            return true;
        }
        async ValueTask<bool> WidgetFacts(FormWidget widget, FormNode field, Reference pageReference, int leftEdge)
        {
            var dictionary = widget.Dictionary;
            if (!OnlyKeys(dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F", "AS", "AP")
                || !TryGet(dictionary, "Type", out var type) || type is not Name annot || !Matches(annot.Bytes, "Annot")
                || !TryGet(dictionary, "Subtype", out var subtypeValue) || subtypeValue is not Name subtype || !Matches(subtype.Bytes, "Widget")
                || !TryGet(dictionary, "Parent", out var parentValue) || parentValue is not Reference parent || parent != field.Reference
                || !TryGet(dictionary, "P", out var pageValue) || pageValue is not Reference pageRef || pageRef != pageReference
                || !TryGet(dictionary, "F", out var flags) || flags is not Number { Integer: 4 }
                || !TryGet(dictionary, "AS", out var asValue) || asValue is not Name appearanceState
                || !TryGet(field.Dictionary, "V", out var value) || value is not Name fieldValue
                || !appearanceState.Bytes.AsSpan().SequenceEqual(fieldValue.Bytes)
                || !TryGet(dictionary, "Rect", out var rectValue) || rectValue is not Array rect || rect.Items.Count != 4
                || rect.Items[0] is not Number { } left || left.Value != leftEdge
                || rect.Items[1] is not Number { Value: 20 } || rect.Items[2] is not Number { } right || right.Value != leftEdge + 30
                || rect.Items[3] is not Number { Value: 50 }
                || !TryGet(dictionary, "AP", out var apValue) || apValue is not Dictionary ap || !OnlyKeys(ap, "N")
                || !TryGet(ap, "N", out var normalValue) || normalValue is not Dictionary normal || normal.Items.Count != 2
                || !OnlyKeys(normal, "Off", "Yes") || !TryGet(normal, "Off", out var offValue) || offValue is not Reference off
                || !TryGet(normal, "Yes", out var yesValue) || yesValue is not Reference yes || off == yes
                || allFiles.Contains(off) || allFiles.Contains(yes)) return false;
            foreach (var other in context.Widgets)
            {
                context.Work(); if (ReferenceEquals(other, widget)) continue;
                if (TryGet(other.Dictionary, "AP", out var otherApValue) && otherApValue is Dictionary otherAp
                    && TryGet(otherAp, "N", out var otherNormalValue) && otherNormalValue is Dictionary otherNormal)
                    foreach (var entry in otherNormal.Items)
                    {
                        context.Work();
                        if (entry.Value is Reference otherStream && (otherStream == off || otherStream == yes)) return false;
                    }
            }
            foreach (var stream in new[] { off, yes })
            {
                context.Work();
                var header = context.Asynchronous ? await ReadImportObjectAsync(stream).ConfigureAwait(false) : ReadImportObject(stream);
                if (!header.Stream || header.Value is not Dictionary streamDictionary
                    || !TryGet(streamDictionary, "Subtype", out var sub) || sub is not Name formName || !Matches(formName.Bytes, "Form")) return false;
            }
            return true;
        }
        async ValueTask<bool> EmptyContents(Reference reference)
        {
            var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            return header.Stream && header.Length == 0 && header.Value is Dictionary streamDictionary
                && streamDictionary.Items.Count == 1 && TryGet(streamDictionary, "Length", out var length)
                && length is Number { Integer: 0 };
        }
        bool UsesAppearance(Reference reference, FormWidget widget)
        {
            if (!TryGet(widget.Dictionary, "AP", out var apValue) || apValue is not Dictionary ap
                || !TryGet(ap, "N", out var normalValue) || normalValue is not Dictionary normal) return true;
            foreach (var entry in normal.Items)
            {
                context.Work(); if (entry.Value is Reference stream && stream == reference) return true;
            }
            return false;
        }
    }

    private async ValueTask<bool> AdmitWidgetedChoiceAssociatedFile(FormContext context, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages, bool nonEditableDropdown = false,
        bool editableCombo = false, bool widgetAssociatedFileOwner = false,
        bool fieldAndWidgetAssociatedFileOwners = false)
    {
        bool choiceDaFontProfile = await ValidateWidgetedChoiceDaFontProfile(context, form, roots, pages).ConfigureAwait(false);
        RejectUnsupportedChoiceQuaddingOwners(context, form, choiceDaFontProfile);
        if (sanitizationAttachmentsSelected && context.Widgets.Exists(widget =>
                TryGet(widget.Dictionary, "I", out _) || TryGet(widget.Dictionary, "TI", out _)))
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        Value dualFieldAfValue = new Null();
        if (!sanitizationAttachmentsSelected || sourceStructure is not null || roots.Items.Count != 1
            || context.Nodes.Count != 1 || context.Widgets.Count != 1 || pages.Pages.Count != 1
            || roots.Items[0] is not Reference rootReference || context.Nodes[0].Reference != rootReference
            || context.Nodes[0].Parent is not null || !context.Nodes[0].Terminal || context.Nodes[0].Children.Count != 0
            || context.Nodes[0].Widgets.Count != 1 || context.Nodes[0].Widgets[0].Page != 0
            || !TryGet(catalog, "Type", out var catalogTypeValue) || catalogTypeValue is not Name catalogType || !Matches(catalogType.Bytes, "Catalog")
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm", "Names")
            || !TryGet(form, "Fields", out var fieldsValue) || fieldsValue is not Array fields
            || fields.Items.Count != 1 || fields.Items[0] is not Reference formRoot || formRoot != rootReference
            || !(choiceDaFontProfile ? OnlyKeys(form, "Fields", "DA", "DR") : OnlyKeys(form, "Fields"))
            || !TryGet(context.Nodes[0].Dictionary, "FT", out var fieldTypeValue)
            || fieldTypeValue is not Name fieldType || !Matches(fieldType.Bytes, "Ch")
            || !TryGet(context.Nodes[0].Dictionary, "T", out var nameValue) || nameValue is not Text name
            || !TryGet(context.Nodes[0].Dictionary, "V", out var fieldValue) || fieldValue is not Text selectedValue
            || TryGet(context.Nodes[0].Dictionary, "DV", out var defaultValue) && defaultValue is not Text
            || !TryGet(context.Nodes[0].Dictionary, "Opt", out var optionsValue)
            || optionsValue is not Array options || options.Items.Count == 0
            || !TryGet(context.Nodes[0].Dictionary, "Kids", out var kidsValue) || kidsValue is not Array kids
            || kids.Items.Count != 1 || kids.Items[0] is not Reference widgetReference
            || widgetReference != context.Nodes[0].Widgets[0].Reference
            || fieldAndWidgetAssociatedFileOwners && (!widgetAssociatedFileOwner
                || !TryGet(context.Nodes[0].Dictionary, "AF", out dualFieldAfValue)
                || dualFieldAfValue is not Array dualFieldFiles
                || dualFieldFiles.Items.Count < 1
                || TryGet(context.Nodes[0].Dictionary, "AFRelationship", out _))
            || !fieldAndWidgetAssociatedFileOwners && widgetAssociatedFileOwner
                && (TryGet(context.Nodes[0].Dictionary, "AF", out _)
                    || TryGet(context.Nodes[0].Dictionary, "AFRelationship", out _))
            || !TryGet(widgetAssociatedFileOwner ? context.Nodes[0].Widgets[0].Dictionary : context.Nodes[0].Dictionary,
                "AF", out var afValue) || afValue is not Array fileArray
            || fileArray.Items.Count < 1
            || fileArray.Items.Count > budget.Limits.MaxAttachments
            || !widgetAssociatedFileOwner && TryGet(context.Nodes[0].Dictionary, "AFRelationship", out _)
            || !PlainChoiceAttachmentFlagsMatch(context.Nodes[0].Dictionary,
                nonEditableDropdown ? 131072u : editableCombo ? 393216u : 0u,
                allowAbsent: !nonEditableDropdown && !editableCombo, context)
            || !OnlyKeys(context.Nodes[0].Dictionary, widgetAssociatedFileOwner && !fieldAndWidgetAssociatedFileOwners
                ? choiceDaFontProfile
                    ? ["FT", "T", "TU", "TM", "V", "DV", "DA", "I", "TI", "Q", "Opt", "Ff", "Kids"]
                    : ["FT", "T", "TU", "TM", "V", "DV", "I", "TI", "Q", "Opt", "Ff", "Kids"]
                : choiceDaFontProfile
                    ? ["FT", "T", "TU", "TM", "V", "DV", "DA", "I", "TI", "Q", "Opt", "Ff", "Kids", "AF"]
                    : ["FT", "T", "TU", "TM", "V", "DV", "I", "TI", "Q", "Opt", "Ff", "Kids", "AF"])) return false;

        await PlainChoiceRetainedNames(context.Nodes[0].Dictionary, context).ConfigureAwait(false);
        _ = PlainChoiceRetainedQuadding(context.Nodes[0].Dictionary, context);

        if (options.Items.Count > context.Limits.MaxFormOptions)
            throw budget.Limit("MaxFormOptions", context.Origin);

        var dualFieldArray = fieldAndWidgetAssociatedFileOwners ? (Array)dualFieldAfValue : null;
        int fileReferenceCount;
        if (fieldAndWidgetAssociatedFileOwners)
        {
            fileReferenceCount = checked(dualFieldArray!.Items.Count + fileArray.Items.Count);
        }
        else
        {
            fileReferenceCount = fileArray.Items.Count;
        }
        if (fileReferenceCount > budget.Limits.MaxAttachments) return false;

        if (!await PlainChoiceOptionsMatch(options, name, selectedValue, editableCombo, context).ConfigureAwait(false)) return false;
        if (TryGet(context.Nodes[0].Dictionary, "DV", out var singleDefault)
            && (singleDefault is not Text defaultText
                || !await PlainChoiceDefaultMatches(options, defaultText, editableCombo, context).ConfigureAwait(false)))
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        if (!await PlainChoiceListIndexMatches(context.Nodes[0].Dictionary, options, selectedValue,
                !editableCombo && !nonEditableDropdown, context).ConfigureAwait(false)) return false;
        if (!await PlainChoiceListTopIndexMatches(context.Nodes[0].Dictionary,
                !editableCombo && !nonEditableDropdown, context).ConfigureAwait(false)) return false;

        var root = context.Nodes[0];
        var widget = root.Widgets[0];
        if (!TryGet(widget.Dictionary, "Type", out var widgetTypeValue) || widgetTypeValue is not Name widgetType || !Matches(widgetType.Bytes, "Annot")
            || !TryGet(widget.Dictionary, "Subtype", out var subtypeValue) || subtypeValue is not Name subtype || !Matches(subtype.Bytes, "Widget")
            || !TryGet(widget.Dictionary, "Parent", out var parentValue) || parentValue is not Reference parent || parent != root.Reference
            || !TryGet(widget.Dictionary, "P", out var pageValue) || pageValue is not Reference pageReference || pageReference != pages.Pages[0].Reference
            || !TryGet(widget.Dictionary, "F", out var widgetFlags) || widgetFlags is not Number { Integer: 4 }
            || !TryGet(widget.Dictionary, "Rect", out var rectangleValue) || rectangleValue is not Array rectangle || rectangle.Items.Count != 4
            || rectangle.Items[0] is not Number { Value: 20 } || rectangle.Items[1] is not Number { Value: 20 }
            || rectangle.Items[2] is not Number { Value: 50 } || rectangle.Items[3] is not Number { Value: 50 }
            || !TryGet(widget.Dictionary, "AP", out var appearanceValue) || appearanceValue is not Dictionary appearance
            || !OnlyKeys(appearance, "N") || !TryGet(appearance, "N", out var normalValue) || normalValue is not Reference appearanceReference
            || appearanceReference == root.Reference || appearanceReference == widget.Reference
            || !OnlyKeys(widget.Dictionary, widgetAssociatedFileOwner
                ? ["Type", "Subtype", "Parent", "P", "F", "Rect", "AP", "AF"]
                : ["Type", "Subtype", "Parent", "P", "F", "Rect", "AP"])) return false;

        var page = pages.Pages[0];
        if (!TryGet(page.Dictionary, "Type", out var pageTypeValue) || pageTypeValue is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page.Dictionary, "MediaBox", out var boxValue) || boxValue is not Array box || box.Items.Count != 4
            || box.Items[0] is not Number { Value: 0 } || box.Items[1] is not Number { Value: 0 }
            || box.Items[2] is not Number { Value: 200 } || box.Items[3] is not Number { Value: 100 }
            || !TryGet(page.Dictionary, "Resources", out var resourcesValue) || resourcesValue is not Dictionary { Items.Count: 0 }
            || !TryGet(page.Dictionary, "Contents", out var contentsValue) || contentsValue is not Reference contentsReference
            || contentsReference == root.Reference || contentsReference == widget.Reference || contentsReference == appearanceReference
            || !TryGet(page.Dictionary, "Annots", out var annotationsValue) || annotationsValue is not Array annotations
            || annotations.Items.Count != 1 || annotations.Items[0] is not Reference annotation || annotation != widget.Reference
            || !OnlyKeys(page.Dictionary, "Type", "Parent", "MediaBox", "Resources", "Contents", "Annots")
            || !await ExactPageTree(page).ConfigureAwait(false)
            || !await EmptyContents(contentsReference).ConfigureAwait(false)) return false;

        for (int fileIndex = 0; fileIndex < fileReferenceCount; fileIndex++)
        {
            context.Work();
            Reference file;
            if (fieldAndWidgetAssociatedFileOwners)
            {
                var fileValue = fileIndex < dualFieldArray!.Items.Count
                    ? dualFieldArray.Items[fileIndex]
                    : fileArray.Items[fileIndex - dualFieldArray.Items.Count];
                if (fileValue is not Reference dualFile) return false;
                file = dualFile;
            }
            else
            {
                if (fileArray.Items[fileIndex] is not Reference singleFile) return false;
                file = singleFile;
            }
            if (file == root.Reference || file == widget.Reference
                || file == contentsReference || file == appearanceReference || file.Object < 0) return false;
            for (int previous = 0; previous < fileIndex; previous++)
            {
                context.Work();
                Reference prior;
                if (fieldAndWidgetAssociatedFileOwners)
                {
                    var priorValue = previous < dualFieldArray!.Items.Count
                        ? dualFieldArray.Items[previous]
                    : fileArray.Items[previous - dualFieldArray.Items.Count];
                    if (priorValue is not Reference priorDualFile) return false;
                    prior = priorDualFile;
                }
                else
                {
                    if (fileArray.Items[previous] is not Reference priorSingleFile) return false;
                    prior = priorSingleFile;
                }
                if (prior == file) return false;
            }
        }
        var appearanceHeader = context.Asynchronous
            ? await ReadImportObjectAsync(appearanceReference).ConfigureAwait(false)
            : ReadImportObject(appearanceReference);
        if (!appearanceHeader.Stream || appearanceHeader.Length < 0
            || appearanceHeader.Value is not Dictionary appearanceDictionary
            || !TryGet(appearanceDictionary, "Subtype", out var appearanceSubtypeValue)
            || appearanceSubtypeValue is not Name appearanceSubtype || !Matches(appearanceSubtype.Bytes, "Form")) return false;
        context.Appearance(appearanceHeader.Length);
        budget.Storage(80, context.Origin);
        sanitizationWidgetedChoiceAppearanceStorage = 80;
        sanitizationWidgetedChoiceAppearanceReferences = [appearanceReference];
        return true;

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i); context.Work(); bool found = false;
                foreach (var key in allowed) if (Matches(entry.Key, key)) { found = true; break; }
                if (!found) return false;
                for (int previous = 0; previous < i; previous++)
                {
                    context.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
            }
            return true;
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var parentValue) || parentValue is not Reference
                || await context.Resolve(parentValue).ConfigureAwait(false) is not Dictionary pageTree
                || !OnlyKeys(pageTree, "Type", "Kids", "Count")
                || !TryGet(pageTree, "Type", out var typeValue) || typeValue is not Name type || !Matches(type.Bytes, "Pages")
                || !TryGet(pageTree, "Count", out var count) || count is not Number { Integer: 1 }
                || !TryGet(pageTree, "Kids", out var kidsValue) || kidsValue is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child || child != sourcePage.Reference) return false;
            return true;
        }

        async ValueTask<bool> EmptyContents(Reference reference)
        {
            var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            return header.Stream && header.Length == 0 && header.Value is Dictionary streamDictionary
                && streamDictionary.Items.Count == 1 && TryGet(streamDictionary, "Length", out var length)
                && length is Number { Integer: 0 };
        }
    }

    private void CaptureSanitizationWidgetedChoiceWidgetAssociatedFile(FormContext context, long origin)
    {
        if (context.Nodes.Count != 1 || context.Widgets.Count != 1
            || !TryGet(context.Widgets[0].Dictionary, "AF", out var raw) || raw is not Array files
            || files.Items.Count < 1 || files.Items.Count > budget.Limits.MaxAttachments
            || sanitizationWidgetedTextFieldAfOwnerOccurrences != 0)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);

        long fileStorage = checked(64L + 16L * files.Items.Count);
        budget.Storage(fileStorage, origin);
        sanitizationWidgetedTextFieldAfFileStorage = fileStorage;
        var fileReferences = new Reference[files.Items.Count];
        for (int i = 0; i < files.Items.Count; i++)
        {
            budget.Work(1, origin);
            if (files.Items[i] is not Reference file)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            for (int previous = 0; previous < i; previous++)
            {
                budget.Work(1, origin);
                if (fileReferences[previous] == file)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            }
            fileReferences[i] = file;
        }
        sanitizationWidgetedTextFieldAfFileReferences = fileReferences;
        var field = context.Nodes[0].Reference;
        var widget = context.Widgets[0].Reference;
        var appearances = sanitizationWidgetedChoiceAppearanceReferences ?? [];
        long retainedStorage = checked(64L + 16L * (2 + appearances.Length));
        budget.Storage(retainedStorage, origin);
        var fieldIdentity = new PdfRedactionSourceIdentity(field.Object, field.Generation);
        var widgetIdentity = new PdfRedactionSourceIdentity(widget.Object, widget.Generation);
        var appearanceIdentities = new PdfRedactionSourceIdentity[appearances.Length];
        for (int i = 0; i < appearances.Length; i++)
        {
            budget.Work(1, origin);
            appearanceIdentities[i] = new(appearances[i].Object, appearances[i].Generation);
        }
        sanitizationWidgetedTextFieldAfOwnerOccurrences = 1;
        sanitizationWidgetedTextFieldAfRetainedIdentity = new(fieldIdentity, [fieldIdentity], [widgetIdentity],
            retainedStorage, [widgetIdentity], appearanceIdentities);
    }

    private void CaptureSanitizationWidgetedChoiceFieldAndWidgetAssociatedFiles(FormContext context, long origin)
    {
        if (context.Nodes.Count != 1 || context.Widgets.Count != 1
            || !TryGet(context.Nodes[0].Dictionary, "AF", out var fieldRaw) || fieldRaw is not Array fieldFiles
            || fieldFiles.Items.Count < 1
            || !TryGet(context.Widgets[0].Dictionary, "AF", out var widgetRaw) || widgetRaw is not Array widgetFiles
            || widgetFiles.Items.Count < 1
            || sanitizationWidgetedTextFieldAfOwnerOccurrences != 0)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);

        int fileCount = checked(fieldFiles.Items.Count + widgetFiles.Items.Count);
        if (fileCount > budget.Limits.MaxAttachments)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        long fileStorage = checked(64L + 16L * fileCount);
        budget.Storage(fileStorage, origin);
        sanitizationWidgetedTextFieldAfFileStorage = fileStorage;
        var fileReferences = new Reference[fileCount];
        int fileIndex = 0;
        foreach (var fieldFileValue in fieldFiles.Items)
        {
            budget.Work(1, origin);
            if (fieldFileValue is not Reference fieldFile)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            for (int previous = 0; previous < fileIndex; previous++)
            {
                budget.Work(1, origin);
                if (fileReferences[previous] == fieldFile)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            }
            fileReferences[fileIndex++] = fieldFile;
        }
        foreach (var widgetFileValue in widgetFiles.Items)
        {
            budget.Work(1, origin);
            if (widgetFileValue is not Reference widgetFile)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            for (int previous = 0; previous < fileIndex; previous++)
            {
                budget.Work(1, origin);
                if (fileReferences[previous] == widgetFile)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            }
            fileReferences[fileIndex++] = widgetFile;
        }
        sanitizationWidgetedTextFieldAfFileReferences = fileReferences;
        var fieldIdentity = new PdfRedactionSourceIdentity(context.Nodes[0].Reference.Object,
            context.Nodes[0].Reference.Generation);
        var widgetIdentity = new PdfRedactionSourceIdentity(context.Widgets[0].Reference.Object,
            context.Widgets[0].Reference.Generation);
        var owners = new[] { fieldIdentity, widgetIdentity };
        var appearances = sanitizationWidgetedChoiceAppearanceReferences ?? [];
        long retainedStorage = checked(64L + 16L * (2 + owners.Length - 1 + appearances.Length));
        budget.Storage(retainedStorage, origin);
        var appearanceIdentities = new PdfRedactionSourceIdentity[appearances.Length];
        for (int i = 0; i < appearances.Length; i++)
        {
            budget.Work(1, origin);
            appearanceIdentities[i] = new(appearances[i].Object, appearances[i].Generation);
        }
        sanitizationWidgetedTextFieldAfOwnerOccurrences = 1;
        sanitizationWidgetedTextFieldAfRetainedIdentity = new(fieldIdentity, [fieldIdentity], [widgetIdentity],
            retainedStorage, owners, appearanceIdentities);
    }

    private async ValueTask<bool> AdmitWidgetedChoiceAssociatedFiles(FormContext context, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages, int expectedRoots = 2,
        bool mixedFieldWidgetOwnerLocations = false, bool widgetWidgetOwnerLocations = false,
        bool dualFieldWidgetOwnerLocations = false, bool threeWidgetOwnerLocations = false,
        bool threeMixedOwnerLocations = false, int? threeRootFieldOwnerMask = null,
        bool threeRootDualOwnerLocations = false, bool variableRootOwnerArrays = false)
    {
        bool choiceDaFontProfile = await ValidateWidgetedChoiceDaFontProfile(context, form, roots, pages).ConfigureAwait(false);
        RejectUnsupportedChoiceQuaddingOwners(context, form, choiceDaFontProfile);
        if (sanitizationAttachmentsSelected && context.Widgets.Exists(widget => TryGet(widget.Dictionary, "I", out _)))
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        if (expectedRoots is not (2 or 3) || !sanitizationAttachmentsSelected || sourceStructure is not null
            || !variableRootOwnerArrays && ((mixedFieldWidgetOwnerLocations || widgetWidgetOwnerLocations || dualFieldWidgetOwnerLocations) && expectedRoots != 2
                || (threeWidgetOwnerLocations || threeMixedOwnerLocations || threeRootDualOwnerLocations) && expectedRoots != 3)
            || roots.Items.Count != expectedRoots || context.Nodes.Count != expectedRoots
            || context.Widgets.Count != expectedRoots || pages.Pages.Count != 1
            || !TryGet(catalog, "Type", out var catalogTypeValue) || catalogTypeValue is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog") || !OnlyKeys(catalog, "Type", "Pages", "AcroForm", "Names")
            || !TryGet(form, "Fields", out var fieldsValue) || fieldsValue is not Array fields
            || fields.Items.Count != expectedRoots
            || !(choiceDaFontProfile ? OnlyKeys(form, "Fields", "DA", "DR") : OnlyKeys(form, "Fields"))) return false;

        var nodes = new FormNode[expectedRoots];
        for (int i = 0; i < expectedRoots; i++)
        {
            context.Work();
            if (roots.Items[i] is not Reference rootReference || fields.Items[i] is not Reference fieldReference
                || fieldReference != rootReference || !FindNode(rootReference, out var root) || root.Parent is not null
                || !root.Terminal || root.Children.Count != 0 || root.Widgets.Count != 1 || root.Widgets[0].Page != 0)
                return false;
            for (int prior = 0; prior < i; prior++)
            { context.Work(); if (ReferenceEquals(nodes[prior], root) || nodes[prior].Widgets[0].Reference == root.Widgets[0].Reference) return false; }
            nodes[i] = root;
        }
        int aggregateOptionCount = 0;
        foreach (var node in nodes)
        {
            context.Work();
            if (!TryGet(node.Dictionary, "Opt", out var rawOptions) || rawOptions is not Array optionArray
                || optionArray.Items.Count == 0) return false;
            aggregateOptionCount = checked(aggregateOptionCount + optionArray.Items.Count);
            if (aggregateOptionCount > context.Limits.MaxFormOptions)
                throw budget.Limit("MaxFormOptions", context.Origin);
        }
        var ownersPerRoot = dualFieldWidgetOwnerLocations || threeRootDualOwnerLocations ? 2 : 1;
        int fileReferenceCount = checked(expectedRoots * ownersPerRoot);
        int ownerIdentityCount = fileReferenceCount;
        if (variableRootOwnerArrays)
        {
            fileReferenceCount = 0;
            ownerIdentityCount = 0;
            foreach (var node in nodes)
            {
                context.Work();
                bool hasFieldOwner = TryGet(node.Dictionary, "AF", out var fieldOwnerValue);
                bool hasWidgetOwner = TryGet(node.Widgets[0].Dictionary, "AF", out var widgetOwnerValue);
                if (!hasFieldOwner && !hasWidgetOwner) return false;
                if (hasFieldOwner)
                {
                    if (fieldOwnerValue is not Array fieldOwnerArray || fieldOwnerArray.Items.Count < 1) return false;
                    fileReferenceCount = checked(fileReferenceCount + fieldOwnerArray.Items.Count);
                    ownerIdentityCount = checked(ownerIdentityCount + 1);
                }
                if (hasWidgetOwner)
                {
                    if (widgetOwnerValue is not Array widgetOwnerArray || widgetOwnerArray.Items.Count < 1) return false;
                    fileReferenceCount = checked(fileReferenceCount + widgetOwnerArray.Items.Count);
                    ownerIdentityCount = checked(ownerIdentityCount + 1);
                }
                if (fileReferenceCount > budget.Limits.MaxAttachments) return false;
            }
        }
        budget.Storage(checked(64L + 16L * fileReferenceCount), context.Origin);
        var files = new Reference[fileReferenceCount];
        var appearances = new Reference[expectedRoots];
        var names = new Text[expectedRoots];
        int fileCursor = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            context.Work(); var node = nodes[i];
            var widget = node.Widgets[0];
            bool fieldOwner = variableRootOwnerArrays
                ? TryGet(node.Dictionary, "AF", out _)
                : threeRootDualOwnerLocations
                ? true
                : threeRootFieldOwnerMask is int ownerMask
                    ? (ownerMask & (1 << i)) != 0
                    : dualFieldWidgetOwnerLocations
                        || (threeMixedOwnerLocations ? i == 0
                            : !threeWidgetOwnerLocations && !widgetWidgetOwnerLocations && (!mixedFieldWidgetOwnerLocations || i == 0));
            bool widgetOwner = variableRootOwnerArrays
                ? TryGet(widget.Dictionary, "AF", out _)
                : threeRootDualOwnerLocations
                ? true
                : threeRootFieldOwnerMask is int widgetOwnerMask
                    ? (widgetOwnerMask & (1 << i)) == 0
                    : dualFieldWidgetOwnerLocations || threeWidgetOwnerLocations
                        || (threeMixedOwnerLocations ? i is 1 or 2
                            : widgetWidgetOwnerLocations || mixedFieldWidgetOwnerLocations && i == 1);
            Value fieldAfValue = null!;
            Value widgetAfValue = null!;
            if (fieldOwner)
            {
                if (!TryGet(node.Dictionary, "AF", out fieldAfValue)) return false;
            }
            else if (TryGet(node.Dictionary, "AF", out _)) return false;
            if (widgetOwner)
            {
                if (!TryGet(widget.Dictionary, "AF", out widgetAfValue)) return false;
            }
            else if (TryGet(widget.Dictionary, "AF", out _)) return false;
            if (!TryGet(node.Dictionary, "FT", out var ftValue) || ftValue is not Name ft || !Matches(ft.Bytes, "Ch")
                || !TryGet(node.Dictionary, "T", out var tValue) || tValue is not Text fieldName
                || !TryGet(node.Dictionary, "V", out var vValue) || vValue is not Text selectedValue
                || !TryGet(node.Dictionary, "Opt", out var optValue) || optValue is not Array options || options.Items.Count == 0
                || !ModeFlagsMatch(node.Dictionary, i)
                || !TryGet(node.Dictionary, "Kids", out var kidsValue) || kidsValue is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference widgetChild || widgetChild != node.Widgets[0].Reference
                || fieldOwner && (fieldAfValue is not Array fieldAf || fieldAf.Items.Count < 1
                    || !variableRootOwnerArrays && fieldAf.Items.Count != 1)
                || widgetOwner && (widgetAfValue is not Array widgetAf || widgetAf.Items.Count < 1
                    || !variableRootOwnerArrays && widgetAf.Items.Count != 1)
                || TryGet(node.Dictionary, "AFRelationship", out _)
                || !OnlyKeys(node.Dictionary, fieldOwner
                    ? choiceDaFontProfile
                        ? ["FT", "T", "TU", "TM", "V", "DV", "DA", "I", "TI", "Q", "Opt", "Ff", "Kids", "AF"]
                        : ["FT", "T", "TU", "TM", "V", "DV", "I", "TI", "Q", "Opt", "Ff", "Kids", "AF"]
                    : choiceDaFontProfile
                        ? ["FT", "T", "TU", "TM", "V", "DV", "DA", "I", "TI", "Q", "Opt", "Ff", "Kids"]
                        : ["FT", "T", "TU", "TM", "V", "DV", "I", "TI", "Q", "Opt", "Ff", "Kids"])) return false;
            await PlainChoiceRetainedNames(node.Dictionary, context).ConfigureAwait(false);
            _ = PlainChoiceRetainedQuadding(node.Dictionary, context);
            if (TryGet(node.Dictionary, "DV", out var defaultRaw) && defaultRaw is not Text) return false;
            if (!await PlainChoiceOptionsMatch(options, fieldName, selectedValue, expectedRoots == 3 && i == 2, context).ConfigureAwait(false)) return false;
            if (TryGet(node.Dictionary, "DV", out var rootDefault)
                && (rootDefault is not Text defaultText
                    || !await PlainChoiceDefaultMatches(options, defaultText, expectedRoots == 3 && i == 2, context).ConfigureAwait(false)))
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
            if (!await PlainChoiceListIndexMatches(node.Dictionary, options, selectedValue,
                    !(expectedRoots == 3 && i == 2), context).ConfigureAwait(false)) return false;
            if (!await PlainChoiceListTopIndexMatches(node.Dictionary,
                    expectedRoots != 3 || i == 0, context).ConfigureAwait(false)) return false;
            names[i] = fieldName;
            for (int prior = 0; prior < i; prior++)
            {
                context.Work(fieldName.RawBytes.Length + names[prior].RawBytes.Length);
                if (fieldName.RawBytes.AsSpan().SequenceEqual(names[prior].RawBytes)) return false;
            }
            if (fieldOwner)
            {
                if (!AppendOwnerFiles(fieldAfValue)) return false;
            }
            if (widgetOwner)
            {
                if (!AppendOwnerFiles(widgetAfValue)) return false;
            }

            double left = i switch { 0 => 20, 1 => 80, _ => 140 };
            double right = left + 30;
            if (!TryGet(widget.Dictionary, "Type", out var typeValue) || typeValue is not Name widgetType || !Matches(widgetType.Bytes, "Annot")
                || !TryGet(widget.Dictionary, "Subtype", out var subtypeValue) || subtypeValue is not Name subtype || !Matches(subtype.Bytes, "Widget")
                || !TryGet(widget.Dictionary, "Parent", out var parentValue) || parentValue is not Reference parent || parent != node.Reference
                || !TryGet(widget.Dictionary, "P", out var pValue) || pValue is not Reference pageReference || pageReference != pages.Pages[0].Reference
                || !TryGet(widget.Dictionary, "F", out var widgetFlags) || widgetFlags is not Number { Integer: 4 }
                || !TryGet(widget.Dictionary, "Rect", out var rectValue) || rectValue is not Array rect || rect.Items.Count != 4
                || rect.Items[0] is not Number x0 || x0.Value != left || rect.Items[1] is not Number { Value: 20 }
                || rect.Items[2] is not Number x1 || x1.Value != right || rect.Items[3] is not Number { Value: 50 }
                || !TryGet(widget.Dictionary, "AP", out var apValue) || apValue is not Dictionary ap
                || !OnlyKeys(ap, "N") || !TryGet(ap, "N", out var normalValue) || normalValue is not Reference appearance
                || !OnlyKeys(widget.Dictionary, widgetOwner
                    ? ["Type", "Subtype", "Parent", "P", "F", "Rect", "AP", "AF"]
                    : ["Type", "Subtype", "Parent", "P", "F", "Rect", "AP"])) return false;
            for (int prior = 0; prior < i; prior++)
            { context.Work(); if (appearances[prior] == appearance) return false; }
            appearances[i] = appearance;
        }

        if (fileCursor != files.Length || variableRootOwnerArrays && ownerIdentityCount < expectedRoots) return false;

        var page = pages.Pages[0];
        if (!TryGet(page.Dictionary, "Type", out var pageTypeValue) || pageTypeValue is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page.Dictionary, "MediaBox", out var mediaValue) || mediaValue is not Array media || media.Items.Count != 4
            || media.Items[0] is not Number { Value: 0 } || media.Items[1] is not Number { Value: 0 }
            || media.Items[2] is not Number { Value: 200 } || media.Items[3] is not Number { Value: 100 }
            || !TryGet(page.Dictionary, "Resources", out var resourcesValue) || resourcesValue is not Dictionary { Items.Count: 0 }
            || !TryGet(page.Dictionary, "Contents", out var contentsValue) || contentsValue is not Reference contents
            || !TryGet(page.Dictionary, "Annots", out var annotsValue) || annotsValue is not Array annots
            || annots.Items.Count != expectedRoots
            || !OnlyKeys(page.Dictionary, "Type", "Parent", "MediaBox", "Resources", "Contents", "Annots")
            || !await ExactPageTree(page).ConfigureAwait(false) || !await EmptyContents(contents).ConfigureAwait(false)) return false;
        for (int i = 0; i < expectedRoots; i++)
        { context.Work(); if (annots.Items[i] is not Reference annotation || annotation != nodes[i].Widgets[0].Reference) return false; }
        foreach (var appearance in appearances)
        {
            context.Work();
            if (appearance == contents || FilesContain(appearance)) return false;
            for (int i = 0; i < expectedRoots; i++)
            { context.Work(); if (appearance == nodes[i].Reference || appearance == nodes[i].Widgets[0].Reference) return false; }
        }
        if (FilesContain(contents) || files.Length > budget.Limits.MaxAttachments) return false;
        foreach (var file in files)
        {
            context.Work();
            if (file == contents) return false;
            for (int i = 0; i < expectedRoots; i++)
            { context.Work(); if (file == nodes[i].Reference || file == nodes[i].Widgets[0].Reference) return false; }
        }
        for (int i = 0; i < appearances.Length; i++)
        {
            var header = context.Asynchronous ? await ReadImportObjectAsync(appearances[i]).ConfigureAwait(false) : ReadImportObject(appearances[i]);
            if (!header.Stream || header.Length < 0 || header.Value is not Dictionary stream
                || !TryGet(stream, "Subtype", out var subtypeValue) || subtypeValue is not Name streamSubtype
                || !Matches(streamSubtype.Bytes, "Form")) return false;
            context.Appearance(header.Length);
        }
        budget.Storage(checked(64L + 16L * appearances.Length), context.Origin);
        sanitizationWidgetedChoiceAppearanceStorage = checked(64L + 16L * appearances.Length);
        sanitizationWidgetedChoiceAppearanceReferences = appearances;
        return true;

        bool AppendOwnerFiles(Value rawOwner)
        {
            if (rawOwner is not Array ownerArray || ownerArray.Items.Count < 1
                || !variableRootOwnerArrays && ownerArray.Items.Count != 1) return false;
            foreach (var item in ownerArray.Items)
            {
                context.Work();
                if (item is not Reference file || fileCursor >= files.Length) return false;
                for (int prior = 0; prior < fileCursor; prior++)
                { context.Work(); if (files[prior] == file) return false; }
                files[fileCursor++] = file;
            }
            return true;
        }

        bool FilesContain(Reference candidate)
        {
            for (int fileIndex = 0; fileIndex < files.Length; fileIndex++)
            { context.Work(); if (files[fileIndex] == candidate) return true; }
            return false;
        }

        bool FindNode(Reference reference, out FormNode result)
        {
            foreach (var candidate in context.Nodes)
            { context.Work(); if (candidate.Reference == reference) { result = candidate; return true; } }
            result = null!; return false;
        }

        bool ModeFlagsMatch(Dictionary dictionary, int index)
        {
            uint mode = expectedRoots == 3 && index == 1 ? 131072u
                : expectedRoots == 3 && index == 2 ? 393216u : 0u;
            return PlainChoiceAttachmentFlagsMatch(dictionary, mode, allowAbsent: mode == 0, context);
        }

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i); context.Work(); bool found = false;
                foreach (var key in allowed) if (Matches(entry.Key, key)) { found = true; break; }
                if (!found) return false;
                for (int prior = 0; prior < i; prior++)
                { context.Work(entry.Key.Length + dictionary.Items.ElementAt(prior).Key.Length); if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(prior).Key)) return false; }
            }
            return true;
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var parentValue) || parentValue is not Reference
                || await context.Resolve(parentValue).ConfigureAwait(false) is not Dictionary tree
                || !OnlyKeys(tree, "Type", "Kids", "Count")
                || !TryGet(tree, "Type", out var typeValue) || typeValue is not Name type || !Matches(type.Bytes, "Pages")
                || !TryGet(tree, "Count", out var count) || count is not Number { Integer: 1 }
                || !TryGet(tree, "Kids", out var kidsValue) || kidsValue is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child || child != sourcePage.Reference) return false;
            return true;
        }

        async ValueTask<bool> EmptyContents(Reference reference)
        {
            var header = context.Asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            return header.Stream && header.Length == 0 && header.Value is Dictionary stream
                && stream.Items.Count == 1 && TryGet(stream, "Length", out var length) && length is Number { Integer: 0 };
        }
    }

    private async ValueTask<bool> PlainChoiceOptionsMatch(Array options, Text fieldName, Text selectedValue, bool editable,
        FormContext context)
    {
        context.Work(fieldName.RawBytes.Length + selectedValue.RawBytes.Length);
        int selectedMatches = 0, selectedIndex = -1, decodedSelectedMatches = 0, decodedSelectedIndex = -1;
        bool hasPairs = false;
        for (int optionIndex = 0; optionIndex < options.Items.Count; optionIndex++)
        {
            context.Work();
            Text option;
            if (options.Items[optionIndex] is Text scalar)
                option = scalar;
            else if (options.Items[optionIndex] is Array { Items.Count: 2 } pair
                && pair.Items[0] is Text && pair.Items[1] is Text display)
            {
                hasPairs = true;
                option = display;
            }
            else return false;
            context.Work(selectedValue.RawBytes.Length + option.RawBytes.Length);
            if (selectedValue.RawBytes.AsSpan().SequenceEqual(option.RawBytes)) { selectedMatches++; selectedIndex = optionIndex; }
            for (int previous = 0; previous < optionIndex; previous++)
            {
                context.Work(option.RawBytes.Length);
                Text prior;
                if (options.Items[previous] is Text priorScalar)
                    prior = priorScalar;
                else if (options.Items[previous] is Array { Items.Count: 2 } priorPair
                    && priorPair.Items[0] is Text && priorPair.Items[1] is Text priorDisplay)
                    prior = priorDisplay;
                else return false;
                context.Work(prior.RawBytes.Length);
                if (option.RawBytes.AsSpan().SequenceEqual(prior.RawBytes)) return false;
            }
        }
        if (!hasPairs) return editable ? selectedMatches == 0 : selectedMatches == 1;
        string decodedValue = await FormText(context, selectedValue).ConfigureAwait(false);
        context.Reserve(64L + 16L * options.Items.Count);
        var decodedDisplays = new List<string>(options.Items.Count);
        for (int optionIndex = 0; optionIndex < options.Items.Count; optionIndex++)
        {
            context.Work();
            Text display = options.Items[optionIndex] is Text scalar ? scalar : (Text)((Array)options.Items[optionIndex]).Items[1];
            var decodedDisplay = await FormText(context, display).ConfigureAwait(false);
            for (int previous = 0; previous < decodedDisplays.Count; previous++)
            {
                context.Work(decodedDisplay.Length + decodedDisplays[previous].Length);
                if (string.Equals(decodedDisplay, decodedDisplays[previous], StringComparison.Ordinal)) return false;
            }
            context.Work(decodedValue.Length + decodedDisplay.Length);
            if (string.Equals(decodedValue, decodedDisplay, StringComparison.Ordinal)) { decodedSelectedMatches++; decodedSelectedIndex = optionIndex; }
            context.Reserve(64L + 2L * decodedDisplay.Length);
            decodedDisplays.Add(decodedDisplay);
        }
        return editable ? selectedMatches == 0 && decodedSelectedMatches == 0
            : selectedMatches == 1 && decodedSelectedMatches == 1 && selectedIndex == decodedSelectedIndex;
    }

    private async ValueTask<bool> PlainChoiceDefaultMatches(Array options, Text defaultValue, bool editable,
        FormContext context)
    {
        if (editable)
        {
            _ = await FormText(context, defaultValue).ConfigureAwait(false);
            return true;
        }

        string decodedDefault = await FormText(context, defaultValue).ConfigureAwait(false);
        context.Reserve(64L + 16L * options.Items.Count);
        int rawMatches = 0, rawIndex = -1, decodedMatches = 0, decodedIndex = -1;
        var displays = new List<string>(options.Items.Count);
        for (int index = 0; index < options.Items.Count; index++)
        {
            context.Work();
            Text display;
            if (options.Items[index] is Text scalar) display = scalar;
            else if (options.Items[index] is Array { Items.Count: 2 } pair
                && pair.Items[0] is Text && pair.Items[1] is Text pairDisplay) display = pairDisplay;
            else return false;

            context.Work(defaultValue.RawBytes.Length + display.RawBytes.Length);
            if (defaultValue.RawBytes.AsSpan().SequenceEqual(display.RawBytes)) { rawMatches++; rawIndex = index; }
            string decodedDisplay = await FormText(context, display).ConfigureAwait(false);
            for (int previous = 0; previous < displays.Count; previous++)
            {
                context.Work(decodedDisplay.Length + displays[previous].Length);
                if (string.Equals(decodedDisplay, displays[previous], StringComparison.Ordinal)) return false;
            }
            context.Reserve(64L + 2L * decodedDisplay.Length);
            displays.Add(decodedDisplay);
            context.Work(decodedDefault.Length + decodedDisplay.Length);
            if (string.Equals(decodedDefault, decodedDisplay, StringComparison.Ordinal)) { decodedMatches++; decodedIndex = index; }
        }

        return rawMatches == 1 && decodedMatches == 1 && rawIndex == decodedIndex;
    }

    private async ValueTask<bool> PlainChoiceListIndexMatches(Dictionary field, Array options, Text selectedValue,
        bool listField, FormContext context)
    {
        if (!TryGet(field, "I", out var rawIndexValue)) return true;
        if (!listField || rawIndexValue is Null or Reference)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        if (rawIndexValue is not Array indexes) return true;
        if (indexes.Items.Count == 0)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        if (indexes.Items.Count != 1) return true;
        if (indexes.Items[0] is Reference)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        if (indexes.Items[0] is not Number { Integer: >= 0 and <= int.MaxValue } number) return true;
        int expectedIndex = (int)number.Integer!.Value;
        if (expectedIndex >= options.Items.Count) return true;

        int rawMatches = 0, rawIndex = -1, decodedMatches = 0, decodedIndex = -1;
        context.Reserve(64L + 16L * options.Items.Count);
        var decodedDisplays = new List<string>(options.Items.Count);
        string decodedValue = await FormText(context, selectedValue).ConfigureAwait(false);
        for (int index = 0; index < options.Items.Count; index++)
        {
            context.Work();
            Text display;
            if (options.Items[index] is Text scalar) display = scalar;
            else if (options.Items[index] is Array { Items.Count: 2 } pair
                && pair.Items[0] is Text && pair.Items[1] is Text pairDisplay) display = pairDisplay;
            else return false;
            context.Work(selectedValue.RawBytes.Length + display.RawBytes.Length);
            if (selectedValue.RawBytes.AsSpan().SequenceEqual(display.RawBytes)) { rawMatches++; rawIndex = index; }
            string decodedDisplay = await FormText(context, display).ConfigureAwait(false);
            for (int prior = 0; prior < decodedDisplays.Count; prior++)
            {
                context.Work(decodedDisplay.Length + decodedDisplays[prior].Length);
                if (string.Equals(decodedDisplay, decodedDisplays[prior], StringComparison.Ordinal)) return false;
            }
            context.Reserve(64L + 2L * decodedDisplay.Length);
            decodedDisplays.Add(decodedDisplay);
            context.Work(decodedValue.Length + decodedDisplay.Length);
            if (string.Equals(decodedValue, decodedDisplay, StringComparison.Ordinal)) { decodedMatches++; decodedIndex = index; }
        }
        if (rawMatches == 1 && rawIndex == expectedIndex && decodedMatches == 1 && decodedIndex == expectedIndex)
            return true;
        throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
    }

    private ValueTask<bool> PlainChoiceListTopIndexMatches(Dictionary field, bool listField,
        FormContext context)
    {
        if (!TryGet(field, "TI", out var rawTopIndex)) return ValueTask.FromResult(true);
        if (!listField || rawTopIndex is Null or Reference)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        context.Work();
        // Native FormUnsigned owns direct type/range diagnostics and checks before narrowing.
        return ValueTask.FromResult(true);
    }

    private async ValueTask PlainChoiceRetainedNames(Dictionary field, FormContext context)
    {
        foreach (string key in new[] { "TU", "TM" })
        {
            if (!TryGet(field, key, out var raw)) continue;
            if (raw is Null)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
            if (raw is Reference reference)
            {
                _ = context.Asynchronous
                    ? await ReadImportObjectAsync(reference).ConfigureAwait(false)
                    : ReadImportObject(reference);
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
            }
            if (raw is not Text text) throw FormMalformed(context.Origin);
            _ = await FormText(context, text).ConfigureAwait(false);
            RequireEdition(3, context.Origin);
        }
    }

    private int? PlainChoiceRetainedQuadding(Dictionary field, FormContext context)
    {
        context.Work();
        if (!TryGet(field, "Q", out var raw)) return null;
        if (raw is Null or Reference)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        if (raw is Number { Integer: 0 or 1 or 2 } number) return (int)number.Integer!.Value;
        throw FormMalformed(context.Origin);
    }

    private bool PlainChoiceAttachmentFlagsMatch(Dictionary field, uint mode, bool allowAbsent, FormContext context)
    {
        context.Work();
        if (!TryGet(field, "Ff", out var raw)) return allowAbsent;
        if (raw is Null or Reference)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
        if (raw is not Number { Integer: >= 0 and <= uint.MaxValue } number)
            throw FormMalformed(context.Origin);
        uint flags = (uint)number.Integer!.Value;
        return flags >= mode && flags <= mode + 7 && (flags & ~7u) == mode;
    }

    private async ValueTask<bool> ValidateWidgetedChoiceDaFontProfile(FormContext context, Dictionary form,
        Array roots, SourceNavigationContext pages)
    {
        bool formDa = TryGet(form, "DA", out var rawDa);
        bool formDr = TryGet(form, "DR", out var rawDr);
        bool attempted = formDa || formDr
            || context.Nodes.Exists(node => TryGet(node.Dictionary, "DA", out _) || TryGet(node.Dictionary, "DR", out _))
            || context.Widgets.Exists(widget => TryGet(widget.Dictionary, "DA", out _) || TryGet(widget.Dictionary, "DR", out _));
        if (!attempted) return false;
        if (roots.Items.Count is not (1 or 2 or 3) || context.Nodes.Count != roots.Items.Count)
            throw FormUnsupported(context.Origin);

        if (context.Widgets.Exists(widget => TryGet(widget.Dictionary, "DA", out _) || TryGet(widget.Dictionary, "DR", out _))
            || context.Nodes.Exists(node => TryGet(node.Dictionary, "DR", out _)))
            throw FormUnsupported(context.Origin);
        if (!formDa || !formDr || rawDr is Null) throw FormMalformed(context.Origin);
        if (rawDa is Null or Reference) throw FormUnsupported(context.Origin);
        if (rawDa is not Text) throw FormMalformed(context.Origin);
        if (rawDr is Reference) throw FormUnsupported(context.Origin);
        if (rawDr is not Dictionary dr) throw FormMalformed(context.Origin);
        if (dr.Items.Count > 1) throw FormUnsupported(context.Origin);
        if (!TryGet(dr, "Font", out var rawFonts)) throw FormMalformed(context.Origin);
        if (rawFonts is not Dictionary fonts)
        {
            if (rawFonts is Reference) throw FormUnsupported(context.Origin);
            throw FormMalformed(context.Origin);
        }
        if (fonts.Items.Count == 0) throw FormMalformed(context.Origin);
        if (fonts.Items.Count != 1) throw FormUnsupported(context.Origin);
        context.Node();
        if (await FormText(context, new Name(fonts.Items.ElementAt(0).Key), true).ConfigureAwait(false) != "F0")
            throw FormUnsupported(context.Origin);
        if (fonts.Items.ElementAt(0).Value is not Reference fontReference) throw FormUnsupported(context.Origin);
        foreach (var node in context.Nodes)
        {
            context.Work();
            if (node.Reference == fontReference) throw FormMalformed(context.Origin);
            if (TryGet(node.Dictionary, "DA", out var fieldDa))
            {
                if (fieldDa is Null or Reference) throw FormUnsupported(context.Origin);
                if (fieldDa is not Text) throw FormMalformed(context.Origin);
            }
            foreach (var widget in node.Widgets)
            {
                context.Work();
                if (widget.Reference == fontReference) throw FormMalformed(context.Origin);
                if (TryGet(widget.Dictionary, "AP", out var rawAp) && rawAp is Dictionary ap
                    && TryGet(ap, "N", out var normal) && normal is Reference appearance && appearance == fontReference)
                    throw FormMalformed(context.Origin);
            }
            if (TryGet(node.Dictionary, "AF", out var rawFieldAf) && rawFieldAf is Array fieldFiles)
            {
                foreach (var file in fieldFiles.Items)
                { context.Work(); if (file is Reference fileReference && fileReference == fontReference) throw FormMalformed(context.Origin); }
            }
            foreach (var widget in node.Widgets)
            {
                context.Work();
                if (TryGet(widget.Dictionary, "AF", out var rawWidgetAf) && rawWidgetAf is Array widgetFiles)
                    foreach (var file in widgetFiles.Items)
                    { context.Work(); if (file is Reference fileReference && fileReference == fontReference) throw FormMalformed(context.Origin); }
            }
        }
        foreach (var page in pages.Pages)
        {
            context.Work();
            if (page.Reference == fontReference) throw FormMalformed(context.Origin);
            if (TryGet(page.Dictionary, "Contents", out var contents) && contents is Reference contentsReference
                && contentsReference == fontReference) throw FormMalformed(context.Origin);
        }

        var fontHeader = context.Asynchronous
            ? await ReadImportObjectAsync(fontReference).ConfigureAwait(false)
            : ReadImportObject(fontReference);
        if (fontHeader.Stream || fontHeader.Value is not Dictionary font) throw FormMalformed(context.Origin);
        var required = new[] { "Type", "Subtype", "BaseFont" };
        foreach (string key in required)
        {
            context.Work();
            if (!TryGet(font, key, out var value)) throw FormMalformed(context.Origin);
            if (value is not Name name) throw FormMalformed(context.Origin);
        }
        if (!TryGet(font, "Type", out var rawFontType) || rawFontType is not Name fontType
            || !Matches(fontType.Bytes, "Font")) throw FormMalformed(context.Origin);
        if (!TryGet(font, "Subtype", out var rawFontSubtype) || rawFontSubtype is not Name fontSubtype)
            throw FormMalformed(context.Origin);
        if (!Matches(fontSubtype.Bytes, "Type1")) throw FormUnsupported(context.Origin);
        if (!FormStandardFont(context, font)) throw FormUnsupported(context.Origin);
        if (!ExactKeys(form, "Fields", "DA", "DR")) throw FormUnsupported(context.Origin);
        return true;

        bool ExactKeys(Dictionary dictionary, params string[] keys)
        {
            foreach (var entry in dictionary.Items)
            {
                context.Work(entry.Key.Length);
                if (!keys.Any(key => Matches(entry.Key, key))) return false;
            }
            return dictionary.Items.Count == keys.Length;
        }
    }

    private void RejectUnsupportedChoiceQuaddingOwners(FormContext context, Dictionary form, bool choiceDaFontProfile = false)
    {
        bool fieldQuadding = context.Nodes.Exists(node => TryGet(node.Dictionary, "Q", out _));
        if (TryGet(form, "Q", out _) || context.Widgets.Exists(widget => TryGet(widget.Dictionary, "Q", out _))
            || fieldQuadding && (TryGet(form, "DS", out _) || !choiceDaFontProfile && (TryGet(form, "DA", out _) || TryGet(form, "DR", out _))
                || context.Nodes.Exists(node => TryGet(node.Dictionary, "DA", out _)
                    && !choiceDaFontProfile || TryGet(node.Dictionary, "DS", out _) || TryGet(node.Dictionary, "DR", out _))
                || context.Widgets.Exists(widget => TryGet(widget.Dictionary, "DA", out _)
                    || TryGet(widget.Dictionary, "DS", out _) || TryGet(widget.Dictionary, "DR", out _))))
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: context.Origin);
    }

    private void CaptureSanitizationWidgetedChoiceAssociatedFiles(FormContext context, Array roots, long origin,
        bool mixedFieldWidgetOwnerLocations = false, bool widgetWidgetOwnerLocations = false,
        bool dualFieldWidgetOwnerLocations = false, bool threeWidgetOwnerLocations = false,
        bool threeMixedOwnerLocations = false, int? threeRootFieldOwnerMask = null,
        bool threeRootDualOwnerLocations = false, bool variableRootOwnerArrays = false)
    {
        if (roots.Items.Count is not (2 or 3) || context.Nodes.Count != roots.Items.Count || context.Widgets.Count != roots.Items.Count
            || sanitizationWidgetedTextFieldAfOwnerOccurrences != 0)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        if (variableRootOwnerArrays)
        {
            int fileCount = 0, ownerCount = 0;
            foreach (var node in context.Nodes)
            {
                budget.Work(1, origin);
                bool fieldOwner = TryGet(node.Dictionary, "AF", out var fieldRaw);
                bool widgetOwner = TryGet(node.Widgets[0].Dictionary, "AF", out var widgetRaw);
                if (!fieldOwner && !widgetOwner)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                if (fieldOwner)
                {
                    if (fieldRaw is not Array fieldArray || fieldArray.Items.Count < 1)
                        throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                    fileCount = checked(fileCount + fieldArray.Items.Count); ownerCount = checked(ownerCount + 1);
                }
                if (widgetOwner)
                {
                    if (widgetRaw is not Array widgetArray || widgetArray.Items.Count < 1)
                        throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                    fileCount = checked(fileCount + widgetArray.Items.Count); ownerCount = checked(ownerCount + 1);
                }
                if (fileCount > budget.Limits.MaxAttachments)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            }

            long fileStorageVariable = checked(64L + 16L * fileCount);
            long retainedStorageVariable = checked(64L + 16L * context.Nodes.Count + 16L * context.Widgets.Count
                + 16L * (ownerCount - 1) + 16L * (sanitizationWidgetedChoiceAppearanceReferences?.Length ?? 0)
                + 16L * ownerCount + 4L * ownerCount);
            budget.Storage(fileStorageVariable, origin);
            budget.Storage(retainedStorageVariable, origin);
            var variableFiles = new Reference[fileCount];
            var variableOwners = new PdfRedactionSourceIdentity[ownerCount];
            var ownerRoots = new PdfRedactionSourceIdentity[ownerCount];
            var ownerFileCounts = new int[ownerCount];
            int fileIndex = 0, ownerIndex = 0;
            foreach (var node in context.Nodes)
            {
                budget.Work(1, origin);
                var rootIdentity = new PdfRedactionSourceIdentity(node.Reference.Object, node.Reference.Generation);
                if (TryGet(node.Dictionary, "AF", out var fieldValue))
                    CaptureOwner(fieldValue, rootIdentity, new(node.Reference.Object, node.Reference.Generation));
                if (TryGet(node.Widgets[0].Dictionary, "AF", out var widgetValue))
                {
                    var widget = node.Widgets[0].Reference;
                    CaptureOwner(widgetValue, rootIdentity, new(widget.Object, widget.Generation));
                }
            }
            if (fileIndex != fileCount || ownerIndex != ownerCount)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            sanitizationWidgetedTextFieldAfFileStorage = fileStorageVariable;
            sanitizationWidgetedTextFieldAfFileReferences = variableFiles;
            var fieldIdentitiesVariable = new PdfRedactionSourceIdentity[context.Nodes.Count];
            var widgetIdentitiesVariable = new PdfRedactionSourceIdentity[context.Nodes.Count];
            for (int i = 0; i < context.Nodes.Count; i++)
            {
                budget.Work(1, origin);
                var node = context.Nodes[i]; var widget = node.Widgets[0].Reference;
                fieldIdentitiesVariable[i] = new(node.Reference.Object, node.Reference.Generation);
                widgetIdentitiesVariable[i] = new(widget.Object, widget.Generation);
            }
            var variableAppearances = sanitizationWidgetedChoiceAppearanceReferences ?? [];
            var appearanceIdentitiesVariable = new PdfRedactionSourceIdentity[variableAppearances.Length];
            for (int i = 0; i < variableAppearances.Length; i++)
            { budget.Work(1, origin); appearanceIdentitiesVariable[i] = new(variableAppearances[i].Object, variableAppearances[i].Generation); }
            sanitizationWidgetedTextFieldAfOwnerOccurrences = 1;
            sanitizationWidgetedTextFieldAfRetainedIdentity = new(fieldIdentitiesVariable[0], fieldIdentitiesVariable,
                widgetIdentitiesVariable, retainedStorageVariable, variableOwners, appearanceIdentitiesVariable,
                ownerRoots, ownerFileCounts);
            return;

            void CaptureOwner(Value rawOwner, PdfRedactionSourceIdentity rootIdentity, PdfRedactionSourceIdentity ownerIdentity)
            {
                if (rawOwner is not Array ownerArray || ownerArray.Items.Count < 1 || ownerIndex >= ownerCount)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                variableOwners[ownerIndex] = ownerIdentity;
                ownerRoots[ownerIndex] = rootIdentity;
                ownerFileCounts[ownerIndex] = ownerArray.Items.Count;
                ownerIndex++;
                foreach (var item in ownerArray.Items)
                {
                    budget.Work(1, origin);
                    if (item is not Reference file || fileIndex >= fileCount)
                        throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                    for (int prior = 0; prior < fileIndex; prior++)
                    { budget.Work(1, origin); if (variableFiles[prior] == file) throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin); }
                    variableFiles[fileIndex++] = file;
                }
            }
        }
        int ownersPerRoot = dualFieldWidgetOwnerLocations || threeRootDualOwnerLocations ? 2 : 1;
        var files = new Reference[checked(context.Nodes.Count * ownersPerRoot)];
        var owners = new PdfRedactionSourceIdentity[files.Length];
        for (int i = 0; i < context.Nodes.Count; i++)
        {
            budget.Work(1, origin); var node = context.Nodes[i];
            bool fieldOwner = threeRootDualOwnerLocations
                ? true
                : threeRootFieldOwnerMask is int ownerMask
                    ? (ownerMask & (1 << i)) != 0
                    : dualFieldWidgetOwnerLocations
                        || (threeMixedOwnerLocations ? i == 0
                            : !threeWidgetOwnerLocations && !widgetWidgetOwnerLocations && (!mixedFieldWidgetOwnerLocations || i == 0));
            bool widgetOwner = threeRootDualOwnerLocations
                ? true
                : threeRootFieldOwnerMask is int widgetOwnerMask
                    ? (widgetOwnerMask & (1 << i)) == 0
                    : dualFieldWidgetOwnerLocations || threeWidgetOwnerLocations
                        || (threeMixedOwnerLocations ? i is 1 or 2
                            : widgetWidgetOwnerLocations || mixedFieldWidgetOwnerLocations && i == 1);
            int slot = i * ownersPerRoot;
            if (fieldOwner)
            {
                if (!TryGet(node.Dictionary, "AF", out var fieldRaw) || fieldRaw is not Array fieldAf || fieldAf.Items.Count != 1
                    || fieldAf.Items[0] is not Reference fieldFile)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                for (int prior = 0; prior < slot; prior++)
                { budget.Work(1, origin); if (files[prior] == fieldFile) throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin); }
                files[slot] = fieldFile;
                owners[slot] = new(node.Reference.Object, node.Reference.Generation);
            }
            if (widgetOwner)
            {
                if (!TryGet(node.Widgets[0].Dictionary, "AF", out var widgetRaw) || widgetRaw is not Array widgetAf || widgetAf.Items.Count != 1
                    || widgetAf.Items[0] is not Reference widgetFile)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                int widgetSlot = slot + (fieldOwner ? 1 : 0);
                for (int prior = 0; prior < widgetSlot; prior++)
                { budget.Work(1, origin); if (files[prior] == widgetFile) throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin); }
                files[widgetSlot] = widgetFile;
                var widget = node.Widgets[0].Reference;
                owners[widgetSlot] = new(widget.Object, widget.Generation);
            }
        }
        long fileStorage = 64L + 16L * files.Length;
        budget.Storage(fileStorage, origin); sanitizationWidgetedTextFieldAfFileStorage = fileStorage;
        sanitizationWidgetedTextFieldAfFileReferences = files;
        long retainedStorage = checked(64L + 16L * context.Nodes.Count + 16L * context.Widgets.Count
            + 16L * (owners.Length - 1) + 16L * (sanitizationWidgetedChoiceAppearanceReferences?.Length ?? 0));
        budget.Storage(retainedStorage, origin);
        var fieldIdentities = new PdfRedactionSourceIdentity[context.Nodes.Count];
        var widgetIdentities = new PdfRedactionSourceIdentity[context.Nodes.Count];
        for (int i = 0; i < context.Nodes.Count; i++)
        {
            budget.Work(1, origin);
            var node = context.Nodes[i];
            var widget = node.Widgets[0].Reference;
            fieldIdentities[i] = new(node.Reference.Object, node.Reference.Generation);
            widgetIdentities[i] = new(widget.Object, widget.Generation);
        }
        var appearances = sanitizationWidgetedChoiceAppearanceReferences ?? [];
        var appearanceIdentities = new PdfRedactionSourceIdentity[appearances.Length];
        for (int i = 0; i < appearances.Length; i++)
        { budget.Work(1, origin); appearanceIdentities[i] = new(appearances[i].Object, appearances[i].Generation); }
        sanitizationWidgetedTextFieldAfOwnerOccurrences = 1;
        sanitizationWidgetedTextFieldAfRetainedIdentity = new(owners[0], fieldIdentities, widgetIdentities,
            retainedStorage, owners, appearanceIdentities);
    }

    private void CaptureSanitizationWidgetedTextFieldAssociatedFile(FormContext context, FormNode owner,
        bool supportedFieldProfile, long origin, Reference[]? appearances = null)
    {
        bool hasAssociatedFiles = TryGet(owner.Dictionary, "AF", out var rawAssociatedFiles) && rawAssociatedFiles is not Null;
        bool hasRelationship = TryGet(owner.Dictionary, "AFRelationship", out _);
        if (hasRelationship)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        if (!hasAssociatedFiles) return;
        if (!sanitizationAttachmentsSelected || !supportedFieldProfile
            || sanitizationWidgetedTextFieldAfOwnerOccurrences != 0
            || rawAssociatedFiles is not Array associatedFiles
            || associatedFiles.Items.Count is < 1
            || associatedFiles.Items.Count > budget.Limits.MaxAttachments)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);

        long fileStorage = checked(64L + 16L * associatedFiles.Items.Count);
        budget.Storage(fileStorage, origin);
        sanitizationWidgetedTextFieldAfFileStorage = fileStorage;
        var fileSpecifications = new Reference[associatedFiles.Items.Count];
        sanitizationWidgetedTextFieldAfFileReferences = fileSpecifications;
        for (int i = 0; i < associatedFiles.Items.Count; i++)
        {
            budget.Work(1, origin);
            if (associatedFiles.Items[i] is not Reference fileSpecification)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            for (int previous = 0; previous < i; previous++)
            {
                budget.Work(1, origin);
                if (fileSpecifications[previous] == fileSpecification)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            }
            fileSpecifications[i] = fileSpecification;
        }

        int rootIndex = owner.Index;
        while (context.Nodes[rootIndex].Parent is { } parent)
        {
            budget.Work(1, origin);
            rootIndex = parent;
        }
        int fieldCount = 0, widgetCount = 0;
        foreach (var node in context.Nodes)
        {
            budget.Work(1, origin);
            int nodeRoot = node.Index;
            while (context.Nodes[nodeRoot].Parent is { } parent)
            {
                budget.Work(1, origin);
                nodeRoot = parent;
            }
            if (nodeRoot != rootIndex) continue;
            fieldCount = checked(fieldCount + 1);
            widgetCount = checked(widgetCount + node.Widgets.Count);
        }
        if (widgetCount == 0) throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);

        if (appearances is { Length: > 0 } && appearances.Length > widgetCount)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        long retainedStorage = checked(64L + 16L * fieldCount + 16L * widgetCount + 16L * (appearances?.Length ?? 0));
        budget.Storage(retainedStorage, origin);
        var fieldIdentities = new PdfRedactionSourceIdentity[fieldCount];
        var widgetIdentities = new PdfRedactionSourceIdentity[widgetCount];
        var appearanceIdentities = appearances is { Length: > 0 } ? new PdfRedactionSourceIdentity[appearances.Length] : null;
        int fieldIndex = 0, widgetIndex = 0;
        foreach (var node in context.Nodes)
        {
            budget.Work(1, origin);
            int nodeRoot = node.Index;
            while (context.Nodes[nodeRoot].Parent is { } parent)
            {
                budget.Work(1, origin);
                nodeRoot = parent;
            }
            if (nodeRoot != rootIndex) continue;
            fieldIdentities[fieldIndex++] = new(node.Reference.Object, node.Reference.Generation);
            foreach (var widget in node.Widgets)
            {
                budget.Work(1, origin);
                widgetIdentities[widgetIndex++] = new(widget.Reference.Object, widget.Reference.Generation);
            }
        }
        if (appearances is not null)
            for (int i = 0; i < appearances.Length; i++)
            {
                budget.Work(1, origin);
                appearanceIdentities![i] = new(appearances[i].Object, appearances[i].Generation);
            }
        sanitizationWidgetedTextFieldAfOwnerOccurrences = 1;
        sanitizationWidgetedTextFieldAfRetainedIdentity = new(
            new(owner.Reference.Object, owner.Reference.Generation), fieldIdentities, widgetIdentities, retainedStorage,
            Appearances: appearanceIdentities);
    }

    private long AttachmentOwnerOrigin(Reference reference, long fallback, bool asynchronous)
    {
        budget.Work(1, fallback);
        var found = asynchronous ? TryAsyncEntry(reference.Object, out var entry) : index.TryGetValue(reference.Object, out entry);
        if (!found) return fallback;
        if (entry.Kind == EntryKind.Ordinary) return entry.Offset;
        if (entry.Kind == EntryKind.Compressed)
        {
            budget.Work(1, fallback);
            var container = asynchronous ? TryAsyncEntry(entry.Offset, out var owner) : index.TryGetValue(entry.Offset, out owner);
            if (container && owner.Kind == EntryKind.Ordinary) return owner.Offset;
        }
        return fallback;
    }
    internal async ValueTask<IReadOnlyList<PdfAttachmentInfo>> InspectAttachments(bool asynchronous)
    {
        budget.Storage(1024); Dictionary? catalog = null; SourceAttachmentInventory? inventory = null;
        try
        {
            var root = RequiredReference(revisionTrailer, "Root");
            catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RefuseUnknownExtensions(catalog); RequireName(catalog, "Type", "Catalog");
            inventory = asynchronous ? await ReadSourceAttachmentsAsync(catalog, revisionXref).ConfigureAwait(false)
                : ReadSourceAttachments(catalog, revisionXref);
            budget.Check(); return inventory.DetachInfos();
        }
        finally { inventory?.Dispose(); inventory = null; catalog = null; budget.ReleaseStorage(1024); }
    }

    private async ValueTask ValidateSourceAttachmentInventory(Dictionary catalog, long origin, bool asynchronous)
    {
        if (!TryGet(catalog, "Names", out _) && !TryGet(catalog, "Collection", out _)
            && !TryGet(catalog, "AF", out _) && !TryGet(catalog, "AFRelationship", out _)
            && !(sanitizationAttachmentsSelected && (sanitizationPageAfOwnerOccurrences != 0
                || sanitizationFileAttachmentOwnerOccurrences != 0
                || sanitizationWidgetedTextFieldAfOwnerOccurrences != 0))) return;
        SourceAttachmentInventory? inventory = null;
        try
        {
            inventory = asynchronous ? await ReadSourceAttachmentsAsync(catalog, origin).ConfigureAwait(false)
                : ReadSourceAttachments(catalog, origin);
        }
        finally { inventory?.Dispose(); inventory = null; catalog = null!; }
    }

    private void RefuseSourceAttachmentAssociations(Dictionary owner, long origin,
        bool allowSanitizationCatalogAf = false, bool allowSanitizationPageAf = false)
    {
        foreach (var field in owner.Items)
        {
            budget.Work(1, origin);
            bool associatedFiles = Matches(field.Key, "AF")
                && !((allowSanitizationCatalogAf || allowSanitizationPageAf) && sanitizationAttachmentsSelected);
            if ((associatedFiles || Matches(field.Key, "AFRelationship")) && PatternResolve(field.Value) is not Null)
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
        }
    }
    private async ValueTask RefuseSourceAttachmentAssociationsAsync(Dictionary owner, long origin,
        bool allowSanitizationCatalogAf = false, bool allowSanitizationPageAf = false)
    {
        budget.Storage(512, origin);
        try
        {
            foreach (var field in owner.Items)
            {
                budget.Work(1, origin);
                bool associatedFiles = Matches(field.Key, "AF")
                    && !((allowSanitizationCatalogAf || allowSanitizationPageAf) && sanitizationAttachmentsSelected);
                if ((associatedFiles || Matches(field.Key, "AFRelationship"))
                    && await PatternResolveAsync(field.Value).ConfigureAwait(false) is not Null)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            }
        }
        finally { owner = null!; budget.ReleaseStorage(512); }
    }
}
