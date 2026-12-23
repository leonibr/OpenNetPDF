namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Replaces the caller-authored text-flow properties on a live structure element.</summary>
    public void SetStructureElementTextFlowAttributes(PdfStructureElement element,
        PdfStructureTextFlowAttributes attributes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        EditStructureElementTextFlowAttributes(element, attributes, false, cancellationToken);
    }

    /// <summary>Clears direct text-flow properties from a live structure element.</summary>
    public void ClearStructureElementTextFlowAttributes(PdfStructureElement element,
        CancellationToken cancellationToken = default)
        => EditStructureElementTextFlowAttributes(element, null, true, cancellationToken);

    private void EditStructureElementTextFlowAttributes(PdfStructureElement element,
        PdfStructureTextFlowAttributes? attributes, bool clear, CancellationToken cancellationToken)
    {
        string name = clear ? nameof(ClearStructureElementTextFlowAttributes)
            : nameof(SetStructureElementTextFlowAttributes);
        using var operation = PatternOperation.Begin(this, name, cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        var state = authoredStructure ?? throw new ArgumentException(
            "The element is not live in this builder.", nameof(element));
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, state))
            throw new ArgumentException("The element is not live in this builder.", nameof(element));

        bool found = false;
        long elementCount = 0;
        for (var current = state.FirstElement; current is not null; current = current.NextElement)
        {
            operation.Charge(1);
            if (elementCount++ >= state.Elements)
                throw new InvalidOperationException("The owned structure element chain is inconsistent.");
            if (ReferenceEquals(current, node)) found = true;
        }
        if (elementCount != state.Elements || !found)
            throw new ArgumentException("The element is not live in this builder.", nameof(element));

        ValidateTextFlowAttributes(operation, attributes, node.Metadata.ResolvedRole);
        var previous = node.Metadata;
        var attachments = node.Attributes;
        var layout = FindDirectLayoutAttributes(operation, attachments);
        int previousFlowProperties = TextFlowPropertyCount(operation, layout);
        bool hasOtherProperties = HasOtherLayoutProperties(operation, layout);
        int nextFlowProperties = clear ? 0 : TextFlowPropertyCount(operation, attributes);
        if (previousFlowProperties == nextFlowProperties
            && TextFlowEquals(operation, layout, clear ? null : attributes)
            && !(clear && layout is not null && !hasOtherProperties))
        {
            operation.Check(); operation.Commit(); return;
        }

        const long layoutAttributeNodes = 7;
        if (layout is not null)
        {
            long retainedLayoutNodes = checked(layoutAttributeNodes + 2L * TotalLayoutPropertyCount(operation, layout));
            if (retainedLayoutNodes > previous.Nodes || retainedLayoutNodes > state.Nodes)
                throw new InvalidOperationException("The retained Layout attribute node accounting is inconsistent.");
        }

        bool nextHasOtherProperties = hasOtherProperties;
        bool nextHasLayout = nextFlowProperties != 0 || nextHasOtherProperties;
        long nodeDelta = checked(2L * (nextFlowProperties - previousFlowProperties));
        if (layout is null && nextHasLayout) nodeDelta = checked(nodeDelta + layoutAttributeNodes);
        else if (layout is not null && !nextHasLayout) nodeDelta = checked(nodeDelta - layoutAttributeNodes);
        long nextNodes = checked(state.Nodes + nodeDelta);
        long nextMetadataNodes = checked(previous.Nodes + nodeDelta);
        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", name);

        PdfStructureAttributeAttachmentsInfo? updatedAttachments;
        if (!nextHasLayout)
            updatedAttachments = RemoveDirectLayoutAttributes(operation, attachments, layout);
        else
        {
            operation.Reserve(256);
            var updatedLayout = CopyLayoutWithTextFlow(operation, layout, attributes);
            updatedAttachments = ReplaceDirectLayoutAttributes(operation, attachments, updatedLayout);
        }

        long previousBlockStorage = layout is null ? 0 : 1024;
        long nextBlockStorage = nextHasLayout ? previousBlockStorage == 0 ? 1024 : previousBlockStorage : 0;
        if (previousBlockStorage > liveStorage)
            throw new InvalidOperationException("The retained Layout attribute storage is inconsistent.");
        if (previousBlockStorage == 0 && nextBlockStorage != 0) operation.Reserve(nextBlockStorage);
        operation.Check();
        operation.CommitRetained(previousBlockStorage == 0 ? nextBlockStorage : 0);
        if (previousBlockStorage != 0 && nextBlockStorage == 0) liveStorage -= previousBlockStorage;
        node.Attributes = updatedAttachments;
        node.Metadata = previous with { Nodes = nextMetadataNodes };
        state.Nodes = nextNodes;
        state.Snapshot = null;
    }

    private static void ValidateTextFlowAttributes(PatternOperation operation,
        PdfStructureTextFlowAttributes? attributes, string role)
    {
        if (attributes is null) return;
        int count = TextFlowPropertyCount(operation, attributes);
        if (count == 0) throw new ArgumentException("At least one text-flow property must be supplied.", nameof(attributes));
        ValidateEnum(attributes.Placement, nameof(attributes.Placement));
        ValidateEnum(attributes.WritingMode, nameof(attributes.WritingMode));
        ValidateEnum(attributes.TextAlign, nameof(attributes.TextAlign));
        ValidateEnum(attributes.BlockAlign, nameof(attributes.BlockAlign));
        ValidateEnum(attributes.InlineAlign, nameof(attributes.InlineAlign));
        if ((attributes.BlockAlign is not null || attributes.InlineAlign is not null)
            && role is not ("TH" or "TD"))
            throw new InvalidOperationException("Block and inline alignment can be edited only on TH or TD elements.");
        ValidateNumber(attributes.SpaceBefore, nameof(attributes.SpaceBefore));
        ValidateNumber(attributes.SpaceAfter, nameof(attributes.SpaceAfter));
        ValidateNumber(attributes.StartIndent, nameof(attributes.StartIndent));
        ValidateNumber(attributes.EndIndent, nameof(attributes.EndIndent));
        ValidateNumber(attributes.TextIndent, nameof(attributes.TextIndent));
        if (attributes.LineHeightKind is { } kind)
        {
            if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(attributes.LineHeightKind));
            if (kind == PdfStructureAttributeLineHeightKind.Number)
            {
                if (attributes.LineHeightNumber is not { } number)
                    throw new ArgumentException("Numeric line height requires a value.", nameof(attributes.LineHeightNumber));
                ValidateNumber(number, nameof(attributes.LineHeightNumber));
            }
            else if (attributes.LineHeightNumber is not null)
                throw new ArgumentException("Normal and Auto line heights do not take a numeric value.", nameof(attributes.LineHeightNumber));
        }
        else if (attributes.LineHeightNumber is not null)
            throw new ArgumentException("A line-height number requires the Number kind.", nameof(attributes.LineHeightNumber));

        void ValidateEnum<T>(T? value, string parameter) where T : struct, Enum
        {
            operation.Charge(1);
            if (value is { } actual && !Enum.IsDefined(actual)) throw new ArgumentOutOfRangeException(parameter);
        }
        void ValidateNumber(double? value, string parameter)
        {
            operation.Charge(1);
            if (value is { } actual && !double.IsFinite(actual)) throw new ArgumentOutOfRangeException(parameter);
        }
    }

    private static int TextFlowPropertyCount(PatternOperation operation, PdfStructureLayoutAttributesInfo? value)
    {
        if (value is null) return 0;
        int count = 0;
        count += Count(value.Placement is not null); count += Count(value.WritingMode is not null);
        count += Count(value.SpaceBefore is not null); count += Count(value.SpaceAfter is not null);
        count += Count(value.StartIndent is not null); count += Count(value.EndIndent is not null);
        count += Count(value.TextIndent is not null); count += Count(value.TextAlign is not null);
        count += Count(value.BlockAlign is not null); count += Count(value.InlineAlign is not null);
        count += Count(value.LineHeight is not null);
        return count;
        int Count(bool present) { operation.Charge(1); return present ? 1 : 0; }
    }

    private static int TextFlowPropertyCount(PatternOperation operation, PdfStructureTextFlowAttributes? value)
    {
        if (value is null) return 0;
        int count = 0;
        count += Count(value.Placement is not null); count += Count(value.WritingMode is not null);
        count += Count(value.SpaceBefore is not null); count += Count(value.SpaceAfter is not null);
        count += Count(value.StartIndent is not null); count += Count(value.EndIndent is not null);
        count += Count(value.TextIndent is not null); count += Count(value.TextAlign is not null);
        count += Count(value.BlockAlign is not null); count += Count(value.InlineAlign is not null);
        count += Count(value.LineHeightKind is not null);
        return count;
        int Count(bool present) { operation.Charge(1); return present ? 1 : 0; }
    }

    private static bool TextFlowEquals(PatternOperation operation, PdfStructureLayoutAttributesInfo? current,
        PdfStructureTextFlowAttributes? requested)
    {
        operation.Charge(11);
        if (requested is null)
            return TextFlowPropertyCount(operation, current) == 0;
        return current?.Placement == requested.Placement
            && current?.WritingMode == requested.WritingMode
            && current?.SpaceBefore == requested.SpaceBefore
            && current?.SpaceAfter == requested.SpaceAfter
            && current?.StartIndent == requested.StartIndent
            && current?.EndIndent == requested.EndIndent
            && current?.TextIndent == requested.TextIndent
            && current?.TextAlign == requested.TextAlign
            && current?.BlockAlign == requested.BlockAlign
            && current?.InlineAlign == requested.InlineAlign
            && current?.LineHeight?.Kind == requested.LineHeightKind
            && current?.LineHeight?.Number == requested.LineHeightNumber;
    }

    private static PdfStructureLayoutAttributesInfo? FindDirectLayoutAttributes(PatternOperation operation,
        PdfStructureAttributeAttachmentsInfo? source)
    {
        PdfStructureLayoutAttributesInfo? layout = null;
        if (source is null) return null;
        foreach (var entry in source.Entries)
        {
            operation.Charge(1);
            if (entry.AttributeObject is not PdfStructureLayoutAttributesInfo candidate) continue;
            if (layout is not null) throw new InvalidOperationException("The authored element has duplicate direct Layout attributes.");
            layout = candidate;
        }
        return layout;
    }

    private static int TotalLayoutPropertyCount(PatternOperation operation, PdfStructureLayoutAttributesInfo value)
    {
        int count = 0;
        count += Count(value.Placement is not null); count += Count(value.WritingMode is not null);
        count += Count(value.BackgroundColor is not null); count += Count(value.BorderColor is not null);
        count += Count(value.BorderStyle is not null); count += Count(value.BorderThickness is not null);
        count += Count(value.Padding is not null); count += Count(value.Color is not null);
        count += Count(value.SpaceBefore is not null); count += Count(value.SpaceAfter is not null);
        count += Count(value.StartIndent is not null); count += Count(value.EndIndent is not null);
        count += Count(value.TextIndent is not null); count += Count(value.TextAlign is not null);
        count += Count(value.BBox is not null); count += Count(value.Width is not null);
        count += Count(value.Height is not null); count += Count(value.BlockAlign is not null);
        count += Count(value.InlineAlign is not null); count += Count(value.TBorderStyle is not null);
        count += Count(value.TPadding is not null); count += Count(value.BaselineShift is not null);
        count += Count(value.LineHeight is not null); count += Count(value.TextDecorationColor is not null);
        count += Count(value.TextDecorationThickness is not null); count += Count(value.TextDecorationType is not null);
        count += Count(value.RubyAlign is not null); count += Count(value.RubyPosition is not null);
        count += Count(value.GlyphOrientationVertical is not null); count += Count(value.ColumnCount is not null);
        count += Count(value.ColumnGap is not null); count += Count(value.ColumnWidths is not null);
        return count;
        int Count(bool present) { operation.Charge(1); return present ? 1 : 0; }
    }

    private static bool HasOtherLayoutProperties(PatternOperation operation, PdfStructureLayoutAttributesInfo? value)
    {
        if (value is null) return false;
        int allProperties = TotalLayoutPropertyCount(operation, value);
        int textFlowProperties = TextFlowPropertyCount(operation, value);
        return allProperties > textFlowProperties;
    }

    private static PdfStructureLayoutAttributesInfo CopyLayoutWithTextFlow(PatternOperation operation,
        PdfStructureLayoutAttributesInfo? source, PdfStructureTextFlowAttributes? flow)
    {
        var layout = new PdfStructureLayoutAttributesInfo(source?.Index)
        {
            Placement = flow?.Placement,
            WritingMode = flow?.WritingMode,
            BackgroundColor = source?.BackgroundColor,
            BorderColor = source?.BorderColor,
            BorderStyle = source?.BorderStyle,
            BorderThickness = source?.BorderThickness,
            Padding = source?.Padding,
            Color = source?.Color,
            SpaceBefore = flow?.SpaceBefore,
            SpaceAfter = flow?.SpaceAfter,
            StartIndent = flow?.StartIndent,
            EndIndent = flow?.EndIndent,
            TextIndent = flow?.TextIndent,
            TextAlign = flow?.TextAlign,
            BBox = source?.BBox,
            Width = source?.Width,
            Height = source?.Height,
            BlockAlign = flow?.BlockAlign,
            InlineAlign = flow?.InlineAlign,
            TBorderStyle = source?.TBorderStyle,
            TPadding = source?.TPadding,
            BaselineShift = source?.BaselineShift,
            LineHeight = flow is not null && flow.LineHeightKind is { } kind
                ? new(kind, flow.LineHeightNumber) : null,
            TextDecorationColor = source?.TextDecorationColor,
            TextDecorationThickness = source?.TextDecorationThickness,
            TextDecorationType = source?.TextDecorationType,
            RubyAlign = source?.RubyAlign,
            RubyPosition = source?.RubyPosition,
            GlyphOrientationVertical = source?.GlyphOrientationVertical,
            ColumnCount = source?.ColumnCount,
            ColumnGap = source?.ColumnGap,
            ColumnWidths = source?.ColumnWidths
        };
        operation.Charge(32);
        return layout;
    }

    private static PdfStructureAttributeAttachmentsInfo ReplaceDirectLayoutAttributes(PatternOperation operation,
        PdfStructureAttributeAttachmentsInfo? source, PdfStructureLayoutAttributesInfo replacement)
    {
        int count = source?.Entries.Count ?? 0, layoutIndex = -1;
        if (source is not null)
        {
            for (int i = 0; i < count; i++)
            {
                operation.Charge(1);
                if (source.Entries[i].AttributeObject is not PdfStructureLayoutAttributesInfo) continue;
                if (layoutIndex >= 0) throw new InvalidOperationException("The authored element has duplicate direct Layout attributes.");
                layoutIndex = i;
            }
        }
        int length = layoutIndex >= 0 ? count : checked(count + 1);
        operation.Reserve(checked(128L + 32L * length));
        var entries = new PdfStructureAttributeBindingInfo[length];
        for (int i = 0; i < count; i++)
        {
            operation.Charge(1);
            var old = source!.Entries[i];
            entries[i] = i == layoutIndex ? new(replacement, old.Revision) : old;
        }
        if (layoutIndex < 0) entries[^1] = new(replacement, null);
        return new(source?.IsArray ?? false, entries);
    }

    private static PdfStructureAttributeAttachmentsInfo? RemoveDirectLayoutAttributes(PatternOperation operation,
        PdfStructureAttributeAttachmentsInfo? source, PdfStructureLayoutAttributesInfo? layout)
    {
        if (source is null || layout is null) return source;
        int count = source.Entries.Count, layoutIndex = -1;
        for (int i = 0; i < count; i++)
        {
            operation.Charge(1);
            if (!ReferenceEquals(source.Entries[i].AttributeObject, layout)) continue;
            if (layoutIndex >= 0) throw new InvalidOperationException("The authored element has duplicate direct Layout attributes.");
            layoutIndex = i;
        }
        if (layoutIndex < 0) throw new InvalidOperationException("The retained Layout attribute binding is missing.");
        if (count == 1) return null;
        operation.Reserve(checked(128L + 32L * (count - 1)));
        var entries = new PdfStructureAttributeBindingInfo[count - 1];
        for (int old = 0, next = 0; old < count; old++)
        {
            operation.Charge(1);
            if (old == layoutIndex) continue;
            entries[next++] = source.Entries[old];
        }
        return new(source.IsArray, entries);
    }
}
