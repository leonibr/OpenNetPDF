namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private CopiedEmitFrame[]? optionalNativeFrames;
    private int optionalNativeDepth = -1;

    private void PrepareOptionalNativeOutput(Action<long> charge, string operation)
    {
        if (nativeOptionalDefinitions.Length == 0 && nativeOptionalCatalogs.Length == 0
            && nativeOptionalConfigurations.Length == 0) return;
        long bytes = ImportArrayStorage(CopiedEmitFrameCapacity,
            System.Runtime.CompilerServices.Unsafe.SizeOf<CopiedEmitFrame>());
        ReserveOptionalOutput(bytes, operation); charge(CopiedEmitFrameCapacity);
        optionalNativeFrames = new CopiedEmitFrame[CopiedEmitFrameCapacity];
    }

    private void ClearOptionalNativeOutput()
    {
        while (optionalNativeDepth >= 0) optionalNativeFrames![optionalNativeDepth--] = default;
    }

    private OptionalOutputFrame OptionalModelOutput(int modelSlot, Action<long> charge)
    {
        var graph = savedOptionalContent!;
        if (modelSlot == 0) return OptionalValue(OptionalOutputKind.Catalog, graph);
        OptionalOutputFrame result;
        string id;
        if (modelSlot <= graph.Groups.Count)
        {
            var group = graph.Groups[modelSlot - 1]; id = group.Id;
            result = OptionalValue(OptionalOutputKind.Group, group);
        }
        else
        {
            var membership = graph.Memberships[modelSlot - graph.Groups.Count - 1]; id = membership.Id;
            result = OptionalValue(OptionalOutputKind.Membership, membership);
        }
        result.Native = FindNativeOptionalDefinition(id, charge);
        if (result.Native is { } native && PreserveNativeOptionalDefinition(id, charge))
            return OptionalValue(OptionalOutputKind.NativeValue,
                native.Kind == CopiedPdfKind.Reference ? native.Target!.Value : native);
        return result;
    }

    private static CopiedPdfValue? OptionalNativeDictionary(CopiedPdfValue? value, Action<long> charge)
    {
        // Only follow the admitted root reference. Dictionary children retain
        // their own identity; this never recursively walks an arbitrary graph.
        charge(1);
        if (value?.Kind == CopiedPdfKind.Reference) value = CopiedDereference(value, charge);
        return value?.Kind == CopiedPdfKind.Dictionary ? value : null;
    }

    private static bool OptionalNativeNameEquals(byte[] name, ReadOnlySpan<char> expected, Action<long> charge)
    {
        charge(1);
        if (name.Length != expected.Length) return false;
        for (int i = 0; i < name.Length; i++) { charge(1); if (name[i] != expected[i]) return false; }
        return true;
    }

    private static CopiedPdfValue? OptionalNativeField(CopiedPdfValue? value, ReadOnlySpan<char> name, Action<long> charge)
    {
        var dictionary = OptionalNativeDictionary(value, charge);
        if (dictionary is null) return null;
        foreach (var entry in dictionary.Entries)
        { if (OptionalNativeNameEquals(entry.Name, name, charge)) return entry.Value; }
        return null;
    }

    private void BindOptionalNativeChild(OptionalOutputFrame parent, string key,
        ref OptionalOutputFrame child, Action<long> charge)
    {
        if (child.Kind == OptionalOutputKind.Configuration)
        {
            child.Native = FindNativeOptionalConfiguration(((PdfOptionalContentConfiguration)child.Data!).Id, charge);
            return;
        }
        child.Native = OptionalNativeField(parent.Native, key.AsSpan(2, key.Length - 3), charge);
    }

    private void BindOptionalNativeListItem(OptionalOutputFrame parent, int index,
        ref OptionalOutputFrame child, Action<long> charge)
    {
        if (child.Kind == OptionalOutputKind.Configuration)
        {
            child.Native = FindNativeOptionalConfiguration(((PdfOptionalContentConfiguration)child.Data!).Id, charge);
            return;
        }
        if (child.Kind == OptionalOutputKind.Application)
        {
            var native = FindNativeOptionalApplication((PdfOptionalContentUsageApplication)child.Data!, charge);
            if (native is not null)
            {
                if (PreserveNativeOptionalApplication((PdfOptionalContentUsageApplication)child.Data!, charge))
                    child = OptionalValue(OptionalOutputKind.NativeValue, native);
                else child.Native = native;
            }
            return;
        }
        var value = parent.Native;
        charge(1);
        if (value?.Kind == CopiedPdfKind.Reference) value = value.Target!.Value;
        if (value?.Kind == CopiedPdfKind.Array && index < value.Items.Length) child.Native = value.Items[index];
    }

    private bool NextOptionalNativeExtra(ref OptionalOutputFrame frame, Action<long> charge, out CopiedPdfEntry extra)
    {
        extra = default;
        while (true)
        {
            CopiedPdfValue? template = frame.Native;
            int sourceCount = 1;
            if (frame.Kind == OptionalOutputKind.Catalog)
            {
                sourceCount = nativeOptionalCatalogs.Length;
                template = frame.SourceIndex < sourceCount ? nativeOptionalCatalogs[frame.SourceIndex] : null;
            }
            else if (frame.Kind == OptionalOutputKind.Configuration)
            {
                sourceCount = nativeOptionalConfigurations.Length;
                template = frame.SourceIndex < sourceCount
                    && CompareOptionalOutputIds(nativeOptionalConfigurations[frame.SourceIndex].Id,
                        ((PdfOptionalContentConfiguration)frame.Data!).Id, charge) == 0
                    ? nativeOptionalConfigurations[frame.SourceIndex].Value : null;
            }
            var dictionary = OptionalNativeDictionary(template, charge);
            if (dictionary is not null)
            {
                while (frame.ExtraIndex < dictionary.Entries.Length)
                {
                    var candidate = dictionary.Entries[frame.ExtraIndex++]; charge(1);
                    if (OptionalNativeKnownField(frame.Kind, candidate.Name, charge)) continue;
                    if (OptionalNativeExtraSeen(frame, candidate.Name, charge)) continue;
                    extra = candidate; return true;
                }
            }
            if (++frame.SourceIndex >= sourceCount) return false;
            frame.ExtraIndex = 0;
        }
    }

    private bool OptionalNativeExtraSeen(OptionalOutputFrame frame, byte[] name, Action<long> charge)
    {
        for (int i = 0; i < frame.SourceIndex; i++)
        {
            charge(1); CopiedPdfValue? native;
            if (frame.Kind == OptionalOutputKind.Catalog) native = nativeOptionalCatalogs[i];
            else if (frame.Kind == OptionalOutputKind.Configuration)
            {
                var candidate = nativeOptionalConfigurations[i];
                if (CompareOptionalOutputIds(candidate.Id, ((PdfOptionalContentConfiguration)frame.Data!).Id, charge) != 0) continue;
                native = candidate.Value;
            }
            else return false;
            var dictionary = OptionalNativeDictionary(native, charge);
            if (dictionary is null) continue;
            foreach (var entry in dictionary.Entries)
            {
                charge(1);
                if (entry.Name.Length != name.Length) continue;
                bool equal = true;
                for (int at = 0; at < name.Length; at++) { charge(1); if (entry.Name[at] != name[at]) { equal = false; break; } }
                if (equal) return true; // Import already proved duplicate values equal.
            }
        }
        return false;
    }

    private bool TryPreservedOptionalConfigurationField(OptionalOutputFrame frame, int field,
        Action<long> charge, out string key, out OptionalOutputFrame child)
    {
        child = default; key = "";
        if (frame.Kind != OptionalOutputKind.Configuration || frame.Native is null) return false;
        string name = field switch
        {
            0 => "Name", 1 => "Creator", 2 => "BaseState", 3 => "ON", 4 => "OFF", 5 => "Intent",
            6 => "AS", 7 => "Order", 8 => "RBGroups", 9 => "Locked", 10 => "ListMode",
            _ => throw new InvalidOperationException("Unknown optional-content configuration field.")
        };
        if (!PreserveNativeOptionalConfigurationField(((PdfOptionalContentConfiguration)frame.Data!).Id, name, charge)) return false;
        key = field switch
        {
            0 => " /Name ", 1 => " /Creator ", 2 => " /BaseState ", 3 => " /ON ", 4 => " /OFF ", 5 => " /Intent ",
            6 => " /AS ", 7 => " /Order ", 8 => " /RBGroups ", 9 => " /Locked ", 10 => " /ListMode ",
            _ => ""
        };
        var raw = OptionalNativeField(frame.Native, name, charge);
        if (raw is not null) child = OptionalValue(OptionalOutputKind.NativeValue, raw);
        return true;
    }

    private static bool OptionalNativeKnownField(OptionalOutputKind kind, byte[] name, Action<long> charge)
    {
        // Check the schema, including absent optional fields. An explicit edit
        // must not resurrect an old known value as an unknown extra entry.
        return kind switch
        {
            OptionalOutputKind.Catalog => Is("OCGs") || Is("D") || Is("Configs"),
            OptionalOutputKind.Group => Is("Type") || Is("Name") || Is("Intent") || Is("Usage"),
            OptionalOutputKind.Membership => Is("Type") || Is("OCGs") || Is("P") || Is("VE"),
            OptionalOutputKind.Configuration => Is("Name") || Is("Creator") || Is("BaseState") || Is("ON") || Is("OFF")
                || Is("Intent") || Is("AS") || Is("Order") || Is("RBGroups") || Is("Locked") || Is("ListMode"),
            OptionalOutputKind.Usage => Is("CreatorInfo") || Is("Language") || Is("Export") || Is("View")
                || Is("Print") || Is("Zoom") || Is("User") || Is("PageElement"),
            OptionalOutputKind.Application => Is("Event") || Is("OCGs") || Is("Category"),
            OptionalOutputKind.Creator => Is("Creator") || Is("Subtype"),
            OptionalOutputKind.Language => Is("Lang") || Is("Preferred"),
            OptionalOutputKind.Export => Is("ExportState"),
            OptionalOutputKind.View => Is("ViewState"),
            OptionalOutputKind.Print => Is("PrintState") || Is("Subtype"),
            OptionalOutputKind.Zoom => Is("min") || Is("max"),
            OptionalOutputKind.User => Is("Type") || Is("Name"),
            OptionalOutputKind.PageElement => Is("Subtype"),
            _ => false
        };
        bool Is(string expected) => OptionalNativeNameEquals(name, expected, charge);
    }

    private bool TryStartNativeOptionalBody(CopiedPdfObject obj, Action<long> charge, string operation)
    {
        if (savedOptionalContent is null) return false;
        foreach (var definition in nativeOptionalDefinitions)
        {
            charge(1);
            if (definition.Value.Kind != CopiedPdfKind.Reference || !ReferenceEquals(definition.Value.Target, obj)) continue;
            var graph = savedOptionalContent;
            int count = definition.Group ? graph.Groups.Count : graph.Memberships.Count;
            for (int i = 0; i < count; i++)
            {
                string id = definition.Group ? graph.Groups[i].Id : graph.Memberships[i].Id;
                if (CompareOptionalOutputIds(id, definition.Id, charge) != 0) continue;
                ClearOptionalOutputFrames();
                int modelSlot = 1 + i + (definition.Group ? 0 : graph.Groups.Count);
                PushOptionalOutput(OptionalModelOutput(modelSlot, charge), charge, operation);
                return true;
            }
        }
        return false;
    }

    private long? CountNativeOptionalBody(CopiedPdfObject obj, Action<long> charge, string operation)
    {
        if (!TryStartNativeOptionalBody(obj, charge, operation)) return null;
        bool previousDryRun = saveLinearizationDryRun; saveLinearizationDryRun = true;
        try
        {
            Span<char> buffer = stackalloc char[384]; long bytes = 0;
            for (int n = NextOptionalOutput(buffer, charge, operation); n != 0; n = NextOptionalOutput(buffer, charge, operation))
            { if (n < 0) bytes = checked(bytes + CountSaveString(TakeSaveString(ref optionalOutputString), charge));
                  else { charge(n); bytes = checked(bytes + n); } }
            return bytes;
        }
        finally { try { ClearOptionalOutputFrames(); } finally { saveLinearizationDryRun = previousDryRun; } }
    }

    private bool EmitNativeOptionalBody(CopiedPdfObject obj, TextFragment emit, Action<long> charge, string operation)
    {
        if (!TryStartNativeOptionalBody(obj, charge, operation)) return false;
        try
        {
            Span<char> buffer = stackalloc char[384];
            for (int n = NextOptionalOutput(buffer, charge, operation); n != 0; n = NextOptionalOutput(buffer, charge, operation))
            { EmitSaveFragment(n, buffer, TakeSaveString(ref optionalOutputString), emit, charge); }
            return true;
        }
        finally { ClearOptionalOutputFrames(); }
    }

    private async ValueTask<bool> WriteNativeOptionalBodyAsync(BlankAsyncWriter writer, CopiedPdfObject obj, Action<long> charge)
    {
        if (!TryStartNativeOptionalBody(obj, charge, "SaveAsync")) return false;
        try
        {
            for (int n = NextOptionalOutput(writer.Characters!, charge, "SaveAsync"); n != 0;
                n = NextOptionalOutput(writer.Characters!, charge, "SaveAsync"))
            {
                await WriteSaveFragmentAsync(n, TakeSaveString(ref optionalOutputString), writer).ConfigureAwait(false);
            }
            return true;
        }
        finally { ClearOptionalOutputFrames(); writer = null!; obj = null!; charge = null!; }
    }

    private void PreflightNativeOptionalBodies(Action<long> charge, string operation)
    {
        foreach (var definition in nativeOptionalDefinitions)
        {
            charge(1);
            if (definition.Value.Kind == CopiedPdfKind.Reference)
                _ = CountNativeOptionalBody(definition.Value.Target!, charge, operation);
        }
    }
}
