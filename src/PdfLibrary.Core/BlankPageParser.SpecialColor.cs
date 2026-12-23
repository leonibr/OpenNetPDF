namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class SourceColorName(byte[] bytes, SourceColorName? next)
    {
        internal readonly byte[] Bytes = bytes;
        internal readonly SourceColorName? Next = next;
    }
    private SourceColorName? sourceSpecialColorNames;
    private void ResetSpecialColorResources() => sourceSpecialColorNames = null;

    private byte[] SpecialColorName(byte[] bytes, long origin)
    {
        var limits = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits);
        if (bytes.Length == 0) throw MalformedColor(origin);
        if (bytes.Length > limits.MaxColorantNameBytes) throw budget.Limit("MaxColorantNameBytes", origin);
        foreach (byte value in bytes)
        { budget.Work(1, origin); if (value == 0) throw MalformedColor(origin); }
        // The lexer owns these exact source bytes. Keep aliases, not UTF8-decoded
        // replacements; separately allocated equal source names still cost bytes.
        for (var item = sourceSpecialColorNames; item is not null; item = item.Next)
        { budget.Work(1, origin); if (ReferenceEquals(item.Bytes, bytes)) return bytes; }
        if (bytes.LongLength > limits.MaxColorDataBytes - sourceColorDataBytes)
            throw budget.Limit("MaxColorDataBytes", origin);
        ColorDefinitionStorage(128, origin);
        sourceSpecialColorNames = new(bytes, sourceSpecialColorNames);
        sourceColorDataBytes = checked(sourceColorDataBytes + bytes.LongLength);
        return bytes;
    }

    private bool SameSpecialName(byte[] first, byte[] second, long origin)
    {
        budget.Work(1, origin);
        if (first.Length != second.Length) return false;
        for (int i = 0; i < first.Length; i++)
        { budget.Work(1, origin); if (first[i] != second[i]) return false; }
        return true;
    }

    private int FindSpecialName(byte[][] names, byte[] name, long origin)
    {
        for (int i = 0; i < names.Length; i++)
            if (SameSpecialName(names[i], name, origin)) return i;
        return -1;
    }

    private void SpecialNameDuplicates(byte[][] names, bool repeatedNone, long origin)
    {
        for (int i = 0; i < names.Length; i++)
        {
            budget.Work(1, origin);
            if (repeatedNone && Matches(names[i], "None")) continue;
            for (int j = 0; j < i; j++)
                if (SameSpecialName(names[i], names[j], origin)) throw MalformedColor(origin);
        }
    }

    private sealed class SpecialColorAttributesState : IDisposable
    {
        private BlankPageParser? owner;
        internal int Entries;
        internal bool NChannel;
        internal Dictionary? Colorants;
        internal SourceColorSpaceDefinition? Process;
        internal byte[][] ProcessNames = [];
        private long storage = 512;
        internal SpecialColorAttributesState(BlankPageParser parser) => owner = parser;
        internal byte[][] Names(int count, long origin)
        {
            long amount = checked(64L + (long)IntPtr.Size * count);
            owner!.budget.Check(origin); owner.budget.Storage(amount, origin);
            storage = checked(storage + amount);
            owner.budget.Work(count, origin);
            return new byte[count][];
        }
        public void Dispose()
        {
            var parser = owner; owner = null;
            Colorants = null; Process = null; ProcessNames = [];
            parser?.budget.ReleaseStorage(storage);
        }
    }

    private SpecialColorAttributesState SpecialAttributesState(long origin)
    {
        budget.Check(origin); budget.Storage(512, origin);
        try { return new SpecialColorAttributesState(this); }
        catch { budget.ReleaseStorage(512); throw; }
    }

    private void SpecialAttributeEntries(SpecialColorAttributesState state, int count, long origin)
    {
        budget.Work(1, origin);
        int maximum = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorantDefinitions;
        if (count > maximum - state.Entries) throw budget.Limit("MaxColorantDefinitions", origin);
        state.Entries += count;
    }

    private void SpecialTintShape(SourcePatternDefinition function, int inputs, int outputs, long origin)
    {
        if (function.FunctionArray || function.Kind != 3 || !function.Complete
            || function.Shape.Inputs != inputs || function.Shape.Outputs != outputs) throw MalformedColor(origin);
        if ((long)sourceColorDepth + function.Depth > ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
            throw budget.Limit("MaxColorSpaceDepth", origin);
    }

    private void SpecialDependencyDepth(SourceColorSpaceDefinition node, int childDepth, int edges, long origin)
    {
        long depth = (long)childDepth + edges;
        if (depth > ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
            throw budget.Limit("MaxColorSpaceDepth", origin);
        node.Depth = Math.Max(node.Depth, (int)depth);
    }

    private void SpecialTintDomain(double[] domain, int inputs, long origin)
    {
        if (domain.Length != 2 * inputs) throw MalformedColor(origin);
        for (int i = 0; i < domain.Length; i += 2)
        { budget.Work(1, origin); if (domain[i] > 0 || domain[i + 1] < 1) throw UnsupportedColor(origin); }
    }

    private void SpecialAlternate(SourceColorSpaceDefinition node, SourceColorSpaceDefinition alternate, long origin)
    {
        if (alternate.Kind > SourceColorSpaceKind.IccBased) throw MalformedColor(origin);
        node.Alternate = alternate;
    }

    private void SpecialProcessShape(SpecialColorAttributesState state, SourceColorSpaceDefinition node, long origin)
    {
        var process = state.Process;
        if (process is null) return;
        if (process.Kind > SourceColorSpaceKind.IccBased || state.ProcessNames.Length != process.Components)
            throw MalformedColor(origin);
        if (SpecialCmykProcess(process))
        {
            for (int i = 0; i < 4; i++)
            {
                budget.Work(1, origin);
                int slot = SpecialReservedSlot(state.ProcessNames[i]);
                if (state.NChannel && slot >= 0 && slot != i)
                    throw MalformedColor(origin);
            }
        }
        else
        {
            if (state.NChannel)
                foreach (var name in node.Colorants)
                { budget.Work(1, origin); if (SpecialReservedSlot(name) >= 0) throw MalformedColor(origin); }
            int first = FindSpecialName(node.Colorants, state.ProcessNames[0], origin);
            if (first < 0)
            {
                foreach (var component in state.ProcessNames)
                    if (FindSpecialName(node.Colorants, component, origin) >= 0) throw UnsupportedColor(origin);
                return; // A declared but unused process remains fully validated.
            }
            if (first + state.ProcessNames.Length > node.Colorants.Length) throw UnsupportedColor(origin);
            for (int i = 0; i < state.ProcessNames.Length; i++)
                if (!SameSpecialName(node.Colorants[first + i], state.ProcessNames[i], origin)) throw UnsupportedColor(origin);
        }
    }

    private static bool SpecialCmykProcess(SourceColorSpaceDefinition process)
        // Selected ICC admission proves only GRAY/RGB/CMYK data-space signatures;
        // its validated four-component facts therefore identify actual ICC CMYK.
        => process.Kind == SourceColorSpaceKind.Cmyk
            || process.Kind == SourceColorSpaceKind.IccBased && process.ProfileFacts.Components == 4;

    private int SpecialReservedSlot(byte[] name)
        => Matches(name, "Cyan") ? 0 : Matches(name, "Magenta") ? 1
            : Matches(name, "Yellow") ? 2 : Matches(name, "Black") ? 3 : -1;

    private bool SpecialDictionaryHasName(Dictionary dictionary, byte[] name, long origin)
    {
        foreach (var pair in dictionary.Items)
            if (SameSpecialName(pair.Key, name, origin)) return true;
        return false;
    }

    private void SpecialNChannelShape(SpecialColorAttributesState state, SourceColorSpaceDefinition node, long origin)
    {
        if (!state.NChannel) return;
        foreach (var name in node.Colorants)
        {
            budget.Work(1, origin);
            if (Matches(name, "None")) throw MalformedColor(origin);
            if (SpecialReservedSlot(name) >= 0)
            {
                if (state.Process is null || !SpecialCmykProcess(state.Process)) throw MalformedColor(origin);
                continue;
            }
            if (FindSpecialName(state.ProcessNames, name, origin) >= 0) continue;
            if (state.Colorants is null || !SpecialDictionaryHasName(state.Colorants, name, origin)) throw MalformedColor(origin);
        }
    }

    private void SpecialPrintingOrder(byte[][] order, SourceColorSpaceDefinition node, long origin)
    {
        SpecialNameDuplicates(order, false, origin);
        foreach (var name in node.Colorants)
            if (FindSpecialName(order, name, origin) < 0) throw MalformedColor(origin);
    }
}
