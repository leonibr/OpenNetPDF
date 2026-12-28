namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct AuthoredStructureMarkerRoleEdit(
        CommandChunk Chunk, int Index, VectorCommand Command, bool Found);

    /// <summary>Changes the caller-supplied role of one live authored structure element.</summary>
    public void SetStructureElementRole(PdfStructureElement element, string role,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(SetStructureElementRole),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(role);

        var state = authoredStructure ?? throw new ArgumentException(
            "The element is not a live element of this builder.", nameof(element));
        if (!ReferenceEquals(element.Owner, this) || element.Identity is not AuthoredStructureNode node
            || !ReferenceEquals(node.State, state))
            throw new ArgumentException("The element is not a live element of this builder.", nameof(element));

        bool found = false;
        for (var current = state.FirstElement; current is not null; current = current.NextElement)
        {
            operation.Charge(1);
            if (ReferenceEquals(current, node)) { found = true; break; }
        }
        if (!found)
            throw new ArgumentException("The element is not a live element of this builder.", nameof(element));

        string resolvedRole = ResolveAuthoredStructureRole(operation, role);

        var previous = node.Metadata;
        if (string.Equals(previous.Role, role, StringComparison.Ordinal))
        {
            operation.Check();
            return;
        }
        if (previous.ResolvedRole == "Form" || resolvedRole == "Form")
            throw new InvalidOperationException("Changing to or from the authored Form role is unsupported.");
        if (node.Attributes?.Entries.Any(entry => entry.AttributeObject is PdfStructureTableAttributesInfo table
            && (previous.ResolvedRole == "TH" && table.Scope is not null || previous.ResolvedRole == "TD" && table.Headers is not null
                || previous.ResolvedRole == "Table" && table.Summary is not null
                || (previous.ResolvedRole is "TH" or "TD") && (table.RowSpan is not null || table.ColSpan is not null))) == true)
            throw new InvalidOperationException("A table element with role-dependent attributes cannot change role.");

        var markerIndexes = new Dictionary<DrawingSurface, Dictionary<int, int>>(
            ReferenceEqualityComparer.Instance);
        int markerCount = 0;
        for (var child = node.FirstChild; child is not null; child = child.Next)
        {
            operation.Charge(1);
            if (child is AuthoredStructureObjectItem)
                throw new InvalidOperationException("An element with direct whole-object items cannot change role.");
            if (child is not AuthoredStructureMarkedItem marked) continue;

            var surface = marked.Stream as DrawingSurface ?? marked.Page;
            if (!markerIndexes.TryGetValue(surface, out var indexes))
            {
                operation.Reserve(256);
                indexes = new Dictionary<int, int>();
                markerIndexes.Add(surface, indexes);
            }
            if (indexes.ContainsKey(marked.Mcid))
                throw new InvalidOperationException("The element contains duplicate marked-content associations.");
            operation.Reserve(96);
            indexes.Add(marked.Mcid, markerCount++);
        }

        AuthoredStructureMarkerRoleEdit[] markerEdits = [];
        if (markerCount != 0)
        {
            operation.Reserve(checked(256L + 64L * markerCount));
            markerEdits = new AuthoredStructureMarkerRoleEdit[markerCount];
            foreach (var surface in markerIndexes)
            {
                var content = surface.Key.Content;
                for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
                {
                    for (int index = 0; index < chunk.Count; index++)
                    {
                        operation.Charge(1);
                        var command = chunk.Commands[index];
                        if (command.Operator != VectorOperator.StructureBegin
                            || !surface.Value.TryGetValue(command.StructureMcid, out int editIndex))
                            continue;
                        if (markerEdits[editIndex].Found
                            || !string.Equals(command.StructureRole, previous.Role, StringComparison.Ordinal))
                            throw new InvalidOperationException("The retained marked-content role mapping is inconsistent.");
                        markerEdits[editIndex] = new(chunk, index,
                            command with { StructureRole = role }, true);
                    }
                }
            }
            for (int i = 0; i < markerEdits.Length; i++)
            {
                operation.Charge(1);
                if (!markerEdits[i].Found)
                    throw new InvalidOperationException("The retained marked-content role mapping is incomplete.");
            }
        }

        if (resolvedRole == "Figure" && (previous.AlternateDescription is null
            || IsStructureRoleWhitespace(operation, previous.AlternateDescription)))
            throw new InvalidOperationException("An authored Figure requires caller-supplied alternate text.");

        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        long previousRoleBytes = StructureElementRoleTextBytes(operation, previous.Role);
        long nextRoleBytes = StructureElementRoleTextBytes(operation, role);
        if (previousRoleBytes > previous.TextBytes || previousRoleBytes > state.TextBytes)
            throw new InvalidOperationException("The retained structure element role accounting is inconsistent.");

        long nextMetadataTextBytes = checked(previous.TextBytes - previousRoleBytes + nextRoleBytes);
        long nextTextBytes = checked(state.TextBytes - previousRoleBytes + nextRoleBytes);
        RequireCapacity(limits.MaxStructureTextBytes, nextTextBytes, "MaxStructureTextBytes", operation.Name);

        var meaningMatches = CreateStructureRoleMeaningValidator(limits, state.RoleMap,
            operation.Reserve, operation.Charge, operation.Check, operation.Name);
        if (!meaningMatches(role, resolvedRole))
            throw new InvalidOperationException("The retained role map changes the requested structure role.");

        long retainedStorage = checked(256L + 64L + 2L * role.Length);
        long previousStorage = checked(256L + 64L + 2L * previous.Role.Length);
        if (previousStorage > liveStorage)
            throw new InvalidOperationException("The retained structure element role storage is inconsistent.");
        operation.Reserve(retainedStorage);
        var updated = previous with
        {
            Role = role,
            ResolvedRole = resolvedRole,
            TextBytes = nextMetadataTextBytes
        };
        operation.Check();
        operation.CommitRetained(retainedStorage);

        foreach (var edit in markerEdits)
            edit.Chunk.Commands[edit.Index] = edit.Command;
        liveStorage -= previousStorage;
        node.Metadata = updated;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;
    }

    private static long StructureElementRoleTextBytes(PatternOperation operation, string value)
    {
        long bytes = 0;
        for (int i = 0; i < value.Length; i++)
        {
            operation.Charge(1);
            int scalar = value[i];
            if (char.IsHighSurrogate(value[i]))
            {
                operation.Charge(1);
                if (++i >= value.Length || !char.IsLowSurrogate(value[i]))
                    throw new InvalidOperationException("The retained structure element role contains invalid Unicode.");
                scalar = 65536;
            }
            else if (char.IsLowSurrogate(value[i]))
                throw new InvalidOperationException("The retained structure element role contains invalid Unicode.");

            bytes = checked(bytes + (scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4));
        }
        return bytes;
    }

    private static bool IsStructureRoleWhitespace(PatternOperation operation, string value)
    {
        foreach (char character in value)
        {
            operation.Charge(1);
            if (!char.IsWhiteSpace(character)) return false;
        }
        return true;
    }
}
