namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask ReadSourceSpecialColorAsync(SourceColorSpaceDefinition node, Array array, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        RequireEdition(node.Kind == SourceColorSpaceKind.Separation ? 2 : 3, origin);
        if (node.Kind == SourceColorSpaceKind.Separation)
        {
            if ((await PatternResolveAsync(array.Items[1]).ConfigureAwait(false)) is not Name name) throw MalformedColor(origin);
            ColorComponents(node, 1, origin); ColorDefinitionStorage(64L + IntPtr.Size, origin);
            node.Colorants = new byte[1][];
            node.Colorants[0] = SpecialColorName(name.Bytes, origin);
        }
        else
        {
            if ((await PatternResolveAsync(array.Items[1]).ConfigureAwait(false)) is not Array names || names.Items.Count == 0) throw MalformedColor(origin);
            ColorComponents(node, names.Items.Count, origin);
            if (names.Items.Count > 16) throw UnsupportedColor(origin);
            ColorDefinitionStorage(checked(64L + (long)IntPtr.Size * names.Items.Count), origin);
            budget.Work(names.Items.Count, origin);
            node.Colorants = new byte[names.Items.Count][];
            for (int i = 0; i < names.Items.Count; i++)
            {
                budget.Work(1, origin);
                if ((await PatternResolveAsync(names.Items[i]).ConfigureAwait(false)) is not Name name) throw MalformedColor(origin);
                node.Colorants[i] = SpecialColorName(name.Bytes, origin);
                if (Matches(name.Bytes, "All")) throw MalformedColor(origin);
            }
            SpecialNameDuplicates(node.Colorants, true, origin);
        }
        SpecialAlternate(node, (await ReadSourceColorSpaceAsync(array.Items[2], origin).ConfigureAwait(false)), origin);
        node.Tint = (await ReadSourceFunctionAsync(array.Items[3], origin).ConfigureAwait(false));
        await ReadSpecialTintDomainAsync(node.Tint, node.Components, node.Alternate!.Components, origin).ConfigureAwait(false);
        if (array.Items.Count == 5)
        {
            RequireEdition(6, origin);
            node.Attributes = (await SourceColorDictionaryAsync(array.Items[4], origin, stream: false).ConfigureAwait(false));
            await ReadSpecialAttributesAsync(node, node.Attributes, origin).ConfigureAwait(false);
        }
    }

    private async ValueTask ReadSpecialTintDomainAsync(SourcePatternDefinition function, int inputs, int outputs, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        SpecialTintShape(function, inputs, outputs, origin);
        using var scratch = new PatternSourceScratch(this, origin);
        var domain = (await PatternNumbersAsync(function.Dictionary, "Domain", origin, scratch, true, 32).ConfigureAwait(false));
        SpecialTintDomain(domain, inputs, origin);
    }

    private async ValueTask<Dictionary?> OptionalSpecialDictionaryAsync(Dictionary parent, string key, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        budget.Work(1, origin);
        if (!TryGet(parent, key, out var raw) || (await PatternResolveAsync(raw).ConfigureAwait(false)) is Null) return null;
        return (await SourceColorDictionaryAsync(raw, origin, stream: false).ConfigureAwait(false));
    }

    private async ValueTask<byte[][]> ReadSpecialNamesAsync(Value raw, SpecialColorAttributesState state, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if ((await PatternResolveAsync(raw).ConfigureAwait(false)) is not Array array) throw MalformedColor(origin);
        SpecialAttributeEntries(state, array.Items.Count, origin);
        var names = state.Names(array.Items.Count, origin);
        for (int i = 0; i < names.Length; i++)
        {
            budget.Work(1, origin);
            if ((await PatternResolveAsync(array.Items[i]).ConfigureAwait(false)) is not Name name) throw MalformedColor(origin);
            names[i] = SpecialColorName(name.Bytes, origin);
        }
        SpecialNameDuplicates(names, false, origin);
        return names;
    }

    private async ValueTask ReadSpecialAttributesAsync(SourceColorSpaceDefinition node, Dictionary dictionary, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        ColorEnter(origin);
        try
        {
            using var state = SpecialAttributesState(origin);
            ColorKeys(dictionary, "Subtype|Colorants|Process|MixingHints", origin);
            if (TryGet(dictionary, "Subtype", out var subtype) && (await PatternResolveAsync(subtype).ConfigureAwait(false)) is not Null)
            {
                RequireEdition(6, origin);
                if ((await PatternResolveAsync(subtype).ConfigureAwait(false)) is not Name name) throw MalformedColor(origin);
                state.NChannel = Matches(name.Bytes, "NChannel");
                if (!state.NChannel && !Matches(name.Bytes, "DeviceN")) throw UnsupportedColor(origin);
            }
            state.Colorants = (await OptionalSpecialDictionaryAsync(dictionary, "Colorants", origin).ConfigureAwait(false));
            if (state.Colorants is not null) await ReadSpecialColorantsAsync(state, node, origin).ConfigureAwait(false);
            var process = (await OptionalSpecialDictionaryAsync(dictionary, "Process", origin).ConfigureAwait(false));
            if (process is not null) await ReadSpecialProcessAsync(state, node, process, origin).ConfigureAwait(false);
            var hints = (await OptionalSpecialDictionaryAsync(dictionary, "MixingHints", origin).ConfigureAwait(false));
            if (hints is not null) await ReadSpecialMixingHintsAsync(state, node, hints, origin).ConfigureAwait(false);
            SpecialNChannelShape(state, node, origin);
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }

    private async ValueTask ReadSpecialColorantsAsync(SpecialColorAttributesState state, SourceColorSpaceDefinition node, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        ColorEnter(origin);
        try
        {
            var dictionary = state.Colorants!;
            SpecialAttributeEntries(state, dictionary.Items.Count, origin);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin); SpecialColorName(pair.Key, origin);
                var color = (await ReadSourceColorSpaceAsync(pair.Value, origin).ConfigureAwait(false));
                if (color.Kind != SourceColorSpaceKind.Separation || color.Colorants.Length != 1
                    || !SameSpecialName(pair.Key, color.Colorants[0], origin)) throw MalformedColor(origin);
                SpecialDependencyDepth(node, color.Depth, 3, origin);
            }
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }

    private async ValueTask ReadSpecialProcessAsync(SpecialColorAttributesState state, SourceColorSpaceDefinition node,
        Dictionary dictionary, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        RequireEdition(6, origin); ColorEnter(origin);
        try
        {
            ColorKeys(dictionary, "ColorSpace|Components", origin);
            state.Process = (await ReadSourceColorSpaceAsync(Required(dictionary, "ColorSpace"), origin).ConfigureAwait(false));
            state.ProcessNames = (await ReadSpecialNamesAsync(Required(dictionary, "Components"), state, origin).ConfigureAwait(false));
            SpecialProcessShape(state, node, origin);
            SpecialDependencyDepth(node, state.Process.Depth, 3, origin);
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }

    private async ValueTask ReadSpecialMixingHintsAsync(SpecialColorAttributesState state, SourceColorSpaceDefinition node,
        Dictionary dictionary, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        RequireEdition(6, origin); ColorEnter(origin);
        try
        {
            ColorKeys(dictionary, "Solidities|PrintingOrder|DotGain", origin);
            var solidities = (await OptionalSpecialDictionaryAsync(dictionary, "Solidities", origin).ConfigureAwait(false));
            if (solidities is not null)
            {
                SpecialAttributeEntries(state, solidities.Items.Count, origin);
                foreach (var pair in solidities.Items)
                {
                    budget.Work(1, origin); SpecialColorName(pair.Key, origin);
                    double value = (await ColorNumberAsync(pair.Value, origin).ConfigureAwait(false));
                    if (value < 0 || value > 1) throw MalformedColor(origin);
                }
                // Default is a native fallback name. When absent, the normative
                // unspecified solidity is zero; never insert a synthetic entry.
            }
            if (TryGet(dictionary, "PrintingOrder", out var order) && (await PatternResolveAsync(order).ConfigureAwait(false)) is not Null)
                SpecialPrintingOrder((await ReadSpecialNamesAsync(order, state, origin).ConfigureAwait(false)), node, origin);
            else if (solidities is { Items.Count: > 0 }) throw MalformedColor(origin);
            var dotGain = (await OptionalSpecialDictionaryAsync(dictionary, "DotGain", origin).ConfigureAwait(false));
            if (dotGain is not null)
            {
                SpecialAttributeEntries(state, dotGain.Items.Count, origin);
                foreach (var pair in dotGain.Items)
                {
                    budget.Work(1, origin); SpecialColorName(pair.Key, origin);
                    var function = (await ReadSourceFunctionAsync(pair.Value, origin).ConfigureAwait(false));
                    await ReadSpecialTintDomainAsync(function, 1, 1, origin).ConfigureAwait(false);
                    SpecialDependencyDepth(node, function.Depth, 4, origin);
                    using var scratch = new PatternSourceScratch(this, origin);
                    var range = (await PatternNumbersAsync(function.Dictionary, "Range", origin, scratch, true, 2).ConfigureAwait(false));
                    if (range.Length != 2 || range[0] < 0 || range[1] > 1) throw MalformedColor(origin);
                }
            }
        }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }
}
