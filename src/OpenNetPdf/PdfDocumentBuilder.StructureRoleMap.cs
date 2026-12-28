namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Installs direct custom-to-standard role mappings on an owned structure.</summary>
    public void SetStructureRoleMap(IReadOnlyDictionary<string, string> roleMap,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(SetStructureRoleMap),
            cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(roleMap);
        var state = authoredStructure ?? throw new InvalidOperationException("An owned structure must exist before setting its role map.");
        if (state.RoleMap.Length != 0)
            throw new InvalidOperationException("A nonempty structure role map cannot be replaced.");
        int count = roleMap.Count;
        if (count == 0)
            throw new ArgumentException("At least one custom role mapping is required.", nameof(roleMap));

        var limits = StructureResourceLimits.From(options);
        limits.Validate();
        long nextNodes = checked(state.Nodes + 3L * count);
        long nextTextBytes = state.TextBytes;
        RequireCapacity(limits.MaxStructureNodes, nextNodes, "MaxStructureNodes", operation.Name);

        operation.Reserve(checked(256L + IntPtr.Size * (long)count));
        var entries = new KeyValuePair<string, string>[count];
        int entryCount = 0;
        long mappingBytes = 0;
        long retainedStorage = checked(256L + IntPtr.Size * (long)count);
        foreach (var entry in roleMap)
        {
            operation.Charge(1);
            if (entryCount >= entries.Length)
                throw new ArgumentException("The role map changed while it was being read.", nameof(roleMap));
            string role = entry.Key ?? throw new ArgumentException("Role names cannot be null.", nameof(roleMap));
            string mappedRole = entry.Value ?? throw new ArgumentException("Mapped roles cannot be null.", nameof(roleMap));
            ValidateRoleName(role, nameof(roleMap));
            ValidateRoleName(mappedRole, nameof(roleMap));
            if (IsAuthoredStructureRole(role))
                throw new ArgumentException("Role-map keys must be custom role names.", nameof(roleMap));
            if (!IsAuthoredStructureRole(mappedRole))
                throw new ArgumentException("Each custom role must map directly to a recognized standard role.", nameof(roleMap));

            long roleBytes = StructureElementRoleTextBytes(operation, role);
            long mappedBytes = StructureElementRoleTextBytes(operation, mappedRole);
            mappingBytes = checked(mappingBytes + roleBytes + mappedBytes);
            retainedStorage = checked(retainedStorage + 352L + 2L * role.Length + 2L * mappedRole.Length);
            entries[entryCount++] = new(role, mappedRole);
        }
        if (entryCount != count)
            throw new InvalidOperationException("The role map changed while it was being read.");
        nextTextBytes = checked(nextTextBytes + mappingBytes);
        RequireCapacity(limits.MaxStructureTextBytes, nextTextBytes, "MaxStructureTextBytes", operation.Name);
        operation.Reserve(retainedStorage);

        Array.Sort(entries, new RoleNameComparer(operation));
        for (int i = 1; i < entries.Length; i++)
        {
            operation.Charge(1);
            if (CompareRoleNames(operation, entries[i - 1].Key, entries[i].Key) == 0)
                throw new ArgumentException("Role-map keys must be unique.", nameof(roleMap));
        }
        var mappings = new PdfStructureRoleMapping[count];
        for (int i = 0; i < mappings.Length; i++)
        {
            operation.Charge(1);
            mappings[i] = new(entries[i].Key, entries[i].Value);
        }
        operation.Check();
        operation.CommitRetained(retainedStorage);

        state.RoleMap = mappings;
        state.Nodes = nextNodes;
        state.TextBytes = nextTextBytes;
        state.Snapshot = null;

        void ValidateRoleName(string value, string parameterName)
        {
            if (value.Length == 0)
                throw new ArgumentException("A role-map name cannot be empty.", parameterName);
            foreach (char character in value)
            {
                operation.Charge(1);
                if (character > 255)
                    throw new ArgumentException("Role-map names must be representable by the current PDF name writer.", parameterName);
            }
        }
    }

    private string ResolveAuthoredStructureRole(PatternOperation operation, string role,
        string parameterName = "role")
    {
        ArgumentNullException.ThrowIfNull(role, parameterName);
        var map = authoredStructure?.RoleMap ?? [];
        string current = role;
        for (int depth = 0; depth <= map.Length; depth++)
        {
            operation.Charge(1);
            int low = 0, high = map.Length - 1;
            bool found = false;
            while (low <= high)
            {
                operation.Charge(1);
                int middle = low + ((high - low) >> 1);
                int comparison = CompareRoleNames(operation, map[middle].Role, current);
                if (comparison == 0)
                {
                    current = map[middle].MappedRole;
                    found = true;
                    break;
                }
                if (comparison < 0) low = middle + 1;
                else high = middle - 1;
            }
            if (found) continue;
            if (IsAuthoredStructureRole(current)) return current;
            throw new ArgumentException("The structure role is not standard or mapped by this builder.", parameterName);
        }
        throw new InvalidOperationException("The retained structure role map contains a cycle.");
    }

    private static int CompareRoleNames(PatternOperation operation, string left, string right)
    {
        int length = Math.Min(left.Length, right.Length);
        for (int i = 0; i < length; i++)
        {
            operation.Charge(1);
            int comparison = left[i].CompareTo(right[i]);
            if (comparison != 0) return comparison;
        }
        return left.Length.CompareTo(right.Length);
    }

    private sealed class RoleNameComparer(PatternOperation operation) : IComparer<KeyValuePair<string, string>>
    {
        public int Compare(KeyValuePair<string, string> left, KeyValuePair<string, string> right)
            => CompareRoleNames(operation, left.Key, right.Key);
    }
}
