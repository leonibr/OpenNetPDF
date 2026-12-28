namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private AuthoredStructureState? authoredStructure;

    private sealed class AuthoredStructureState
    {
        internal AuthoredStructureItem? FirstRoot, LastRoot;
        internal AuthoredStructureNode? FirstElement, LastElement;
        internal long Elements, Nodes, TextBytes, ContentItems, ParentTreeEntries;
        internal long MarkInfoNodes, MarkInfoStorage;
        internal AuthoredStructurePage? FirstPage, LastPage;
        internal StructureObjectBinding? FirstObject,LastObject;
        internal string? DocumentLanguage;
        internal PdfStructureMarkInfo? MarkInfo;
        internal PdfStructureMarkInfo? MarkInfoAfterAuthoring;
        internal PdfStructureRoleMapping[] RoleMap = [];
        internal PdfStructure? Snapshot;
        internal PdfStructureAttributeClassInfo[]? ClassMap;
    }

    // The same K sequence will also hold actual marked-content associations.
    // A node's place in K is independent of its place in the ID lookup walk.
    private abstract class AuthoredStructureItem
    {
        internal AuthoredStructureItem? Next;
    }

    private sealed class AuthoredStructureNode(AuthoredStructureState state,
        AuthoredStructureMetadata metadata, AuthoredStructureNode? parent, int depth) : AuthoredStructureItem
    {
        internal readonly AuthoredStructureState State = state;
        internal AuthoredStructureMetadata Metadata = metadata;
        internal AuthoredStructureNode? Parent = parent;
        internal int Depth = depth;
        internal AuthoredStructureItem? FirstChild, LastChild;
        internal AuthoredStructureNode? NextElement;
        internal Page? StoredPage;
        internal long? Revision;
        internal PdfStructureAttributeAttachmentsInfo? Attributes;
        internal PdfStructureAttributeClassAttachmentsInfo? AttributeClasses;
    }

    private readonly record struct StructureOtherUsage(long Elements, long Nodes, long TextBytes,
        long ContentItems, long ParentTreeEntries);

    private sealed record AuthoredStructureAddition(AuthoredStructureState State,
        AuthoredStructureNode Node, AuthoredStructureNode? Parent, PdfStructureElement Handle,
        long Elements, long Nodes, long TextBytes, PdfStructureMarkInfo? MarkInfo,
        long MarkInfoNodes, long MarkInfoStorage, long MarkInfoStorageRelease);

    // Private preparation only: public activation must also wire actual content,
    // native aggregation, save/import/page ownership and detached snapshots.
    private AuthoredStructureAddition StageStructureElement(PatternOperation operation,
        StructureResourceLimits limits, StructureOtherUsage other,
        PdfStructureElementDefinition definition, PdfStructureElement? parent,
        Func<ReadOnlyMemory<byte>, bool> externalIdExists, Func<string, string, bool> roleMeaningMatches)
    {
        ArgumentNullException.ThrowIfNull(definition);
        operation.Check();
        AuthoredStructureNode? parentNode = null;
        if (parent is not null)
        {
            if (!ReferenceEquals(parent.Owner, this) || parent.Identity is not AuthoredStructureNode found
                || !ReferenceEquals(found.State, authoredStructure))
                throw new ArgumentException("The parent is not a live element of this builder.", nameof(parent));
            parentNode = found;
        }
        if(parentNode?.Metadata.ResolvedRole=="Form")throw new InvalidOperationException("An authored Form element has only its widget object child.");
        int depth = checked((parentNode?.Depth ?? 0) + 1);
        RequireCapacity(limits.MaxStructureDepth, depth, "MaxStructureDepth", operation.Name);
        long elements = checked((authoredStructure?.Elements ?? 0) + 1);
        long priorNodes = checked(other.Nodes + (authoredStructure?.Nodes ?? 1) + 2);
        long priorText = checked(other.TextBytes + (authoredStructure?.TextBytes ?? 0));
        RequireCapacity(limits.MaxStructureElements, checked(other.Elements + elements), "MaxStructureElements", operation.Name);
        RequireCapacity(limits.MaxStructureNodes, priorNodes, "MaxStructureNodes", operation.Name);
        string resolvedRole = ResolveAuthoredStructureRole(operation, definition.Role, nameof(definition));
        var metadata = CaptureStructureMetadata(operation, limits, definition, resolvedRole,
            parentNode is null, priorNodes, priorText);
        if (!roleMeaningMatches(metadata.Role, metadata.ResolvedRole))
            throw new InvalidOperationException("The retained role map changes the requested structure role.");
        if (metadata.ElementId is { } id)
        {
            for (var element = authoredStructure?.FirstElement; element is not null; element = element.NextElement)
            {
                operation.Charge(1);
                if (element.Metadata.ElementId is { } existing && EqualStructureId(operation, id, existing))
                    throw new ArgumentException("The structure identifier is already in use.", nameof(definition));
            }
            if (externalIdExists(id))
                throw new ArgumentException("The structure identifier is already in use.", nameof(definition));
        }
        long nodes = checked((authoredStructure?.Nodes ?? 1) + metadata.Nodes + 2);
        long textBytes = checked((authoredStructure?.TextBytes ?? 0) + metadata.TextBytes);
        var markInfo = authoredStructure?.MarkInfo;
        bool copyMarkInfo = false;
        long markInfoNodes = authoredStructure?.MarkInfoNodes ?? 0;
        long markInfoStorage = authoredStructure?.MarkInfoStorage ?? 0;
        long markInfoStorageRelease = 0;
        if (markInfo?.Marked == true)
        {
            var fallback = authoredStructure!.MarkInfoAfterAuthoring;
            if (fallback is { Marked: false } && fallback.Suspects == markInfo.Suspects
                && fallback.UserProperties == markInfo.UserProperties)
            {
                markInfo = fallback;
                nodes = checked(nodes - 4);
                markInfoNodes = checked(markInfoNodes - 4);
                markInfoStorage = checked(markInfoStorage - 96);
                markInfoStorageRelease = 96;
            }
            else
            {
                copyMarkInfo = true;
                markInfoStorageRelease = 96;
            }
        }
        RequireCapacity(limits.MaxStructureElements, checked(other.Elements + elements), "MaxStructureElements", operation.Name);
        RequireCapacity(limits.MaxStructureNodes, checked(other.Nodes + nodes), "MaxStructureNodes", operation.Name);
        RequireCapacity(limits.MaxStructureTextBytes, checked(other.TextBytes + textBytes), "MaxStructureTextBytes", operation.Name);
        operation.Reserve(checked(512L + (metadata.TableScope is null && metadata.TableHeaders is null
            && metadata.RowSpan is null && metadata.ColumnSpan is null && metadata.TableSummary is null
            ? 0 : 1024) + (authoredStructure is null ? 128 : 0)));
        if (copyMarkInfo) operation.Reserve(96);
        var state = authoredStructure ?? new AuthoredStructureState();
        if (copyMarkInfo) markInfo = new(false, markInfo!.Suspects, markInfo.UserProperties);
        var node = new AuthoredStructureNode(state, metadata, parentNode, depth);
        if (metadata.TableScope is not null || metadata.TableHeaders is not null
            || metadata.RowSpan is not null || metadata.ColumnSpan is not null || metadata.TableSummary is not null)
        {
            var attribute = new PdfStructureTableAttributesInfo(0, metadata.RowSpan, metadata.ColumnSpan,
                metadata.TableHeaders, metadata.TableScope, metadata.TableSummary);
            node.Attributes = new(false, [new PdfStructureAttributeBindingInfo(attribute, null)]);
        }
        var handle = new PdfStructureElement(this, node);
        operation.Check();
        return new(state, node, parentNode, handle, elements, nodes, textBytes, markInfo,
            markInfoNodes, markInfoStorage, markInfoStorageRelease);
    }

    // Called only after the outer operation's final checks/Commit. Every link,
    // counter, node and returned handle was allocated and checked while staging.
    private void PublishStructureElement(AuthoredStructureAddition addition)
    {
        var state = addition.State;
        if (addition.Parent is { } parent)
        {
            if (parent.LastChild is null) parent.FirstChild = addition.Node;
            else parent.LastChild.Next = addition.Node;
            parent.LastChild = addition.Node;
        }
        else
        {
            if (state.LastRoot is null) state.FirstRoot = addition.Node;
            else state.LastRoot.Next = addition.Node;
            state.LastRoot = addition.Node;
        }
        if (state.LastElement is null) state.FirstElement = addition.Node;
        else state.LastElement.NextElement = addition.Node;
        state.LastElement = addition.Node;
        state.Elements = addition.Elements; state.Nodes = addition.Nodes; state.TextBytes = addition.TextBytes;
        state.MarkInfoNodes = addition.MarkInfoNodes; state.MarkInfoStorage = addition.MarkInfoStorage;
        liveStorage -= addition.MarkInfoStorageRelease;
        state.MarkInfo = addition.MarkInfo;
        state.Snapshot = null;
        authoredStructure = state;
    }

    private static bool EqualStructureId(PatternOperation operation, byte[] left, byte[] right)
    {
        operation.Charge(1); if (left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++)
        { operation.Charge(1); if (left[i] != right[i]) return false; }
        return true;
    }

    private static bool EqualStructureId(PatternOperation operation, byte[] left, ReadOnlySpan<byte> right)
    {
        operation.Charge(1); if (left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++)
        { operation.Charge(1); if (left[i] != right[i]) return false; }
        return true;
    }
}
