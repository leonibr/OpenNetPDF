namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static bool IsAuthoredStructureRole(string role) => role is
        "Document" or "Part" or "Art" or "Sect" or "Div" or "BlockQuote" or "Caption" or "TOC" or "TOCI" or "Index" or "NonStruct" or "Private"
        or "P" or "H" or "H1" or "H2" or "H3" or "H4" or "H5" or "H6"
        or "L" or "LI" or "Lbl" or "LBody" or "Table" or "TR" or "TH" or "TD" or "THead" or "TBody" or "TFoot"
        or "Span" or "Quote" or "Note" or "Reference" or "BibEntry" or "Code" or "Link" or "Annot"
        or "Ruby" or "RB" or "RT" or "RP" or "Warichu" or "WT" or "WP" or "Figure" or "Formula" or "Form";

    private sealed record AuthoredStructureMetadata(string Role, string ResolvedRole, string? Title, string? Language,
        string? AlternateDescription, string? ActualText, string? ExpandedText, byte[]? ElementId,
        PdfStructureAttributeTableScope? TableScope, byte[][]? TableHeaders, long? RowSpan, long? ColumnSpan,
        string? TableSummary, long Nodes, long TextBytes);

    private AuthoredStructureMetadata CaptureStructureMetadata(PatternOperation operation,
        StructureResourceLimits limits, PdfStructureElementDefinition definition, string resolvedRole,
        bool root, long priorNodes, long priorText)
    {
        string role = definition.Role;
        long bytes = 0, nodes = 0;
        string? title = Text(definition.Title), language = Text(definition.Language), alternate = Text(definition.AlternateDescription),
            actual = Text(definition.ActualText), expanded = Text(definition.ExpandedText);
        string? tableSummary = Text(definition.TableSummary);
        var tableScope = definition.TableScope;
        var rowSpan = definition.RowSpan;
        var columnSpan = definition.ColumnSpan;
        int tableAttributePropertyCount = (tableScope is null ? 0 : 1) + (definition.TableHeaders is null ? 0 : 1)
            + (rowSpan is null ? 0 : 1) + (columnSpan is null ? 0 : 1);
        if (tableSummary is not null) tableAttributePropertyCount++;
        long tableAttributeNodes = tableAttributePropertyCount == 0 ? 0 : checked(9L + 2L * (tableAttributePropertyCount - 1));
        if (definition.TableSummary is not null && resolvedRole != "Table")
            throw new ArgumentException("A table summary applies only to an authored Table element.", nameof(definition));
        if ((rowSpan is not null || columnSpan is not null) && resolvedRole is not ("TH" or "TD"))
            throw new ArgumentException("Table spans apply only to an authored TH or TD element.", nameof(definition));
        if (rowSpan is <= 0 || columnSpan is <= 0)
            throw new ArgumentOutOfRangeException(nameof(definition), "Table span values must be positive.");
        if (tableScope is { } scope)
        {
            if (resolvedRole != "TH")
                throw new ArgumentException("Table scope applies only to an authored TH element.", nameof(definition));
            if (scope is not (PdfStructureAttributeTableScope.Row or PdfStructureAttributeTableScope.Column or PdfStructureAttributeTableScope.Both))
                throw new ArgumentOutOfRangeException(nameof(definition), "The table scope value is not supported.");
            RequireCapacity(limits.MaxStructureNodes, checked(priorNodes + nodes + tableAttributeNodes), "MaxStructureNodes", operation.Name);
        }
        byte[][]? tableHeaders = null;
        if (definition.TableHeaders is { } suppliedHeaders)
        {
            if (resolvedRole != "TD")
                throw new ArgumentException("Table header references apply only to an authored TD element.", nameof(definition));
            if (suppliedHeaders.Count == 0)
                throw new ArgumentException("At least one table header ID is required.", nameof(definition));
            long retainedHeaderNodes = checked(2L * suppliedHeaders.Count);
            RequireCapacity(limits.MaxStructureNodes, checked(priorNodes + nodes + retainedHeaderNodes + tableAttributeNodes), "MaxStructureNodes", operation.Name);
            operation.Reserve(checked(128L + 16L * suppliedHeaders.Count));
            tableHeaders = new byte[suppliedHeaders.Count][];
            long headerBytes = 0;
            for (int i = 0; i < tableHeaders.Length; i++)
            {
                operation.Charge(1);
                ReadOnlyMemory<byte> headerId = suppliedHeaders[i];
                bool found = false;
                for (var candidate = authoredStructure?.FirstElement; candidate is not null; candidate = candidate.NextElement)
                {
                    operation.Charge(1);
                    if (candidate.Metadata.ResolvedRole == "TH" && candidate.Metadata.ElementId is { } headerElementId
                        && EqualStructureId(operation, headerElementId, headerId.Span)) { found = true; break; }
                }
                if (!found)
                    throw new ArgumentException("Each table header ID must identify a previously authored TH element.", nameof(definition));
                for (int previous = 0; previous < i; previous++)
                {
                    operation.Charge(1);
                    if (EqualStructureId(operation, tableHeaders[previous], headerId.Span))
                        throw new ArgumentException("A table header ID cannot be repeated.", nameof(definition));
                }
                headerBytes = checked(headerBytes + headerId.Length);
                RequireCapacity(limits.MaxStructureTextBytes, checked(priorText + bytes + headerBytes), "MaxStructureTextBytes", operation.Name);
                tableHeaders[i] = operation.Copy(headerId);
                nodes = checked(nodes + 2);
                RequireCapacity(limits.MaxStructureNodes, checked(priorNodes + nodes + tableAttributeNodes), "MaxStructureNodes", operation.Name);
            }
            bytes = checked(bytes + headerBytes);
        }
        nodes = checked(nodes + tableAttributeNodes);
        RequireCapacity(limits.MaxStructureNodes, checked(priorNodes + nodes), "MaxStructureNodes", operation.Name);
        Text(role);
        if (root && language is null)
            throw new ArgumentException("An authored structure root requires an explicit language.", nameof(definition));
        if (language is not null) ValidateStructureLanguage(operation, language, nameof(definition));
        if (resolvedRole == "Figure" && (alternate is null || White(alternate)))
            throw new ArgumentException("An authored Figure requires caller-supplied alternate text.", nameof(definition));
        byte[]? id = null;
        if (definition.ElementId is { } input)
        {
            nodes++; bytes = checked(bytes + input.Length);
            RequireCapacity(limits.MaxStructureNodes, checked(priorNodes + nodes), "MaxStructureNodes", operation.Name);
            RequireCapacity(limits.MaxStructureTextBytes, checked(priorText + bytes), "MaxStructureTextBytes", operation.Name);
            id = operation.Copy(input);
        }
        operation.Reserve(256 + (tableAttributePropertyCount == 0 ? 0 : 1152)); operation.Check();
        return new(role, resolvedRole, title, language, alternate, actual, expanded, id, tableScope, tableHeaders,
            rowSpan, columnSpan, tableSummary, nodes, bytes);

        string? Text(string? value)
        {
            if (value is null) return null;
            nodes++;
            RequireCapacity(limits.MaxStructureNodes, checked(priorNodes + nodes), "MaxStructureNodes", operation.Name);
            for (int i = 0; i < value.Length; i++)
            {
                operation.Charge(1); int scalar = value[i];
                if (char.IsHighSurrogate(value[i]))
                {
                    operation.Charge(1);
                    if (++i >= value.Length || !char.IsLowSurrogate(value[i]))
                        throw new ArgumentException("Structure text contains an invalid Unicode scalar.", nameof(definition));
                    scalar = 65536;
                }
                else if (char.IsLowSurrogate(value[i]))
                    throw new ArgumentException("Structure text contains an invalid Unicode scalar.", nameof(definition));
                bytes = checked(bytes + (scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4));
                RequireCapacity(limits.MaxStructureTextBytes, checked(priorText + bytes), "MaxStructureTextBytes", operation.Name);
            }
            // Strings are immutable; fund their retained UTF16 floor without an
            // unnecessary second string copy. Identifier buffers are copied.
            operation.Reserve(checked(64L + 2L * value.Length));
            return value;
        }

        bool White(string value)
        {
            foreach (char ch in value) { operation.Charge(1); if (!char.IsWhiteSpace(ch)) return false; }
            return true;
        }
    }

    private static void ValidateStructureLanguage(PatternOperation operation, string value, string parameterName)
    {
        if (value.Length == 0)
            throw new ArgumentException("The language identifier must not be empty.", parameterName);
        int subtag = 0;
        foreach (char ch in value)
        {
            operation.Charge(1);
            if (ch == '-')
            {
                if (subtag == 0) throw new ArgumentException("The language identifier has an empty subtag.", parameterName);
                subtag = 0;
            }
            else if (ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (++subtag > 8) throw new ArgumentException("The language subtag is too long.", parameterName);
            }
            else throw new ArgumentException("The language identifier is outside the selected syntax.", parameterName);
        }
        if (subtag == 0) throw new ArgumentException("The language identifier has an empty subtag.", parameterName);
    }
}
