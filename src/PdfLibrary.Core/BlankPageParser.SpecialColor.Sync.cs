namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private void ReadSourceSpecialColor(SourceColorSpaceDefinition node, Array array, long origin)
    {
        RequireEdition(node.Kind == SourceColorSpaceKind.Separation ? 2 : 3, origin);
        if (node.Kind == SourceColorSpaceKind.Separation)
        {
            if (PatternResolve(array.Items[1]) is not Name name) throw MalformedColor(origin);
            ColorComponents(node, 1, origin); ColorDefinitionStorage(64L + IntPtr.Size, origin);
            node.Colorants = new byte[1][];
            node.Colorants[0] = SpecialColorName(name.Bytes, origin);
        }
        else
        {
            if (PatternResolve(array.Items[1]) is not Array names || names.Items.Count == 0) throw MalformedColor(origin);
            ColorComponents(node, names.Items.Count, origin);
            if (names.Items.Count > 16) throw UnsupportedColor(origin);
            ColorDefinitionStorage(checked(64L + (long)IntPtr.Size * names.Items.Count), origin);
            budget.Work(names.Items.Count, origin);
            node.Colorants = new byte[names.Items.Count][];
            for (int i = 0; i < names.Items.Count; i++)
            {
                budget.Work(1, origin);
                if (PatternResolve(names.Items[i]) is not Name name) throw MalformedColor(origin);
                node.Colorants[i] = SpecialColorName(name.Bytes, origin);
                if (Matches(name.Bytes, "All")) throw MalformedColor(origin);
            }
            SpecialNameDuplicates(node.Colorants, true, origin);
        }
        SpecialAlternate(node, ReadSourceColorSpace(array.Items[2], origin), origin);
        node.Tint = ReadSourceFunction(array.Items[3], origin);
        ReadSpecialTintDomain(node.Tint, node.Components, node.Alternate!.Components, origin);
        if (array.Items.Count == 5)
        {
            RequireEdition(6, origin);
            node.Attributes = SourceColorDictionary(array.Items[4], origin, stream: false);
            ReadSpecialAttributes(node, node.Attributes, origin);
        }
    }

    private void ReadSpecialTintDomain(SourcePatternDefinition function, int inputs, int outputs, long origin)
    {
        SpecialTintShape(function, inputs, outputs, origin);
        using var scratch = new PatternSourceScratch(this, origin);
        var domain = PatternNumbers(function.Dictionary, "Domain", origin, scratch, true, 32);
        SpecialTintDomain(domain, inputs, origin);
    }

    private Dictionary? OptionalSpecialDictionary(Dictionary parent, string key, long origin)
    {
        budget.Work(1, origin);
        if (!TryGet(parent, key, out var raw) || PatternResolve(raw) is Null) return null;
        return SourceColorDictionary(raw, origin, stream: false);
    }

    private byte[][] ReadSpecialNames(Value raw, SpecialColorAttributesState state, long origin)
    {
        if (PatternResolve(raw) is not Array array) throw MalformedColor(origin);
        SpecialAttributeEntries(state, array.Items.Count, origin);
        var names = state.Names(array.Items.Count, origin);
        for (int i = 0; i < names.Length; i++)
        {
            budget.Work(1, origin);
            if (PatternResolve(array.Items[i]) is not Name name) throw MalformedColor(origin);
            names[i] = SpecialColorName(name.Bytes, origin);
        }
        SpecialNameDuplicates(names, false, origin);
        return names;
    }

    private void ReadSpecialAttributes(SourceColorSpaceDefinition node, Dictionary dictionary, long origin)
    {
        ColorEnter(origin);
        try
        {
            using var state = SpecialAttributesState(origin);
            ColorKeys(dictionary, "Subtype|Colorants|Process|MixingHints", origin);
            if (TryGet(dictionary, "Subtype", out var subtype) && PatternResolve(subtype) is not Null)
            {
                RequireEdition(6, origin);
                if (PatternResolve(subtype) is not Name name) throw MalformedColor(origin);
                state.NChannel = Matches(name.Bytes, "NChannel");
                if (!state.NChannel && !Matches(name.Bytes, "DeviceN")) throw UnsupportedColor(origin);
            }
            state.Colorants = OptionalSpecialDictionary(dictionary, "Colorants", origin);
            if (state.Colorants is not null) ReadSpecialColorants(state, node, origin);
            var process = OptionalSpecialDictionary(dictionary, "Process", origin);
            if (process is not null) ReadSpecialProcess(state, node, process, origin);
            var hints = OptionalSpecialDictionary(dictionary, "MixingHints", origin);
            if (hints is not null) ReadSpecialMixingHints(state, node, hints, origin);
            SpecialNChannelShape(state, node, origin);
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }

    private void ReadSpecialColorants(SpecialColorAttributesState state, SourceColorSpaceDefinition node, long origin)
    {
        ColorEnter(origin);
        try
        {
            var dictionary = state.Colorants!;
            SpecialAttributeEntries(state, dictionary.Items.Count, origin);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin); SpecialColorName(pair.Key, origin);
                var color = ReadSourceColorSpace(pair.Value, origin);
                if (color.Kind != SourceColorSpaceKind.Separation || color.Colorants.Length != 1
                    || !SameSpecialName(pair.Key, color.Colorants[0], origin)) throw MalformedColor(origin);
                SpecialDependencyDepth(node, color.Depth, 3, origin);
            }
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }

    private void ReadSpecialProcess(SpecialColorAttributesState state, SourceColorSpaceDefinition node,
        Dictionary dictionary, long origin)
    {
        RequireEdition(6, origin); ColorEnter(origin);
        try
        {
            ColorKeys(dictionary, "ColorSpace|Components", origin);
            state.Process = ReadSourceColorSpace(Required(dictionary, "ColorSpace"), origin);
            state.ProcessNames = ReadSpecialNames(Required(dictionary, "Components"), state, origin);
            SpecialProcessShape(state, node, origin);
            SpecialDependencyDepth(node, state.Process.Depth, 3, origin);
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }

    private void ReadSpecialMixingHints(SpecialColorAttributesState state, SourceColorSpaceDefinition node,
        Dictionary dictionary, long origin)
    {
        RequireEdition(6, origin); ColorEnter(origin);
        try
        {
            ColorKeys(dictionary, "Solidities|PrintingOrder|DotGain", origin);
            var solidities = OptionalSpecialDictionary(dictionary, "Solidities", origin);
            if (solidities is not null)
            {
                SpecialAttributeEntries(state, solidities.Items.Count, origin);
                foreach (var pair in solidities.Items)
                {
                    budget.Work(1, origin); SpecialColorName(pair.Key, origin);
                    double value = ColorNumber(pair.Value, origin);
                    if (value < 0 || value > 1) throw MalformedColor(origin);
                }
                // Default is a native fallback name. When absent, the normative
                // unspecified solidity is zero; never insert a synthetic entry.
            }
            if (TryGet(dictionary, "PrintingOrder", out var order) && PatternResolve(order) is not Null)
                SpecialPrintingOrder(ReadSpecialNames(order, state, origin), node, origin);
            else if (solidities is { Items.Count: > 0 }) throw MalformedColor(origin);
            var dotGain = OptionalSpecialDictionary(dictionary, "DotGain", origin);
            if (dotGain is not null)
            {
                SpecialAttributeEntries(state, dotGain.Items.Count, origin);
                foreach (var pair in dotGain.Items)
                {
                    budget.Work(1, origin); SpecialColorName(pair.Key, origin);
                    var function = ReadSourceFunction(pair.Value, origin);
                    ReadSpecialTintDomain(function, 1, 1, origin);
                    SpecialDependencyDepth(node, function.Depth, 4, origin);
                    using var scratch = new PatternSourceScratch(this, origin);
                    var range = PatternNumbers(function.Dictionary, "Range", origin, scratch, true, 2);
                    if (range.Length != 2 || range[0] < 0 || range[1] > 1) throw MalformedColor(origin);
                }
            }
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }
}
