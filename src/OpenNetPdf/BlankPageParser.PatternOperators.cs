namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private SourceTransparency ReadPatternTransparency(Value value, long origin)
    {
        patternTransparencyExtraDepth++;
        try { return ReadTransparencyState(value, SourceTransparency.Initial, TextMatrix.Identity, origin); }
        finally { patternTransparencyExtraDepth--; }
    }
    private async ValueTask<SourceTransparency> ReadPatternTransparencyAsync(Value value, long origin)
    {
        budget.Storage(512, origin); patternTransparencyExtraDepth++;
        try { return await ReadTransparencyStateAsync(value, SourceTransparency.Initial, TextMatrix.Identity, origin).ConfigureAwait(false); }
        finally { patternTransparencyExtraDepth--; budget.ReleaseStorage(512); }
    }

    private readonly record struct SourcePatternPaint(int FillModel, int StrokeModel,
        SourcePatternDefinition? Fill = null, SourcePatternDefinition? Stroke = null);

    private Value FindPatternNamedResource(Name name, Dictionary? resources, string family, long origin)
    {
        budget.Check(); budget.Work(1, origin);
        if (resources is null || !TryGet(resources, family, out var raw)) throw budget.Malformed(origin);
        var definitions = RequireDictionary(ResolveTextValue(raw)); budget.Work(1, origin);
        if (!definitions.Items.TryGetValue(name.Bytes, out var selected)) throw budget.Malformed(origin);
        return selected;
    }

    private async ValueTask<Value> FindPatternNamedResourceAsync(Name name, Dictionary? resources, string family, long origin)
    {
        budget.Check(); budget.Storage(512, origin);
        try
        {
            budget.Work(1, origin);
            if (resources is null || !TryGet(resources, family, out var raw)) throw budget.Malformed(origin);
            var definitions = RequireDictionary(await ResolveAsyncResourceValue(raw).ConfigureAwait(false)); budget.Work(1, origin);
            if (!definitions.Items.TryGetValue(name.Bytes, out var selected)) throw budget.Malformed(origin);
            return selected;
        }
        finally { budget.ReleaseStorage(512); }
    }

    private bool IsBuiltinPatternSpace(Name name)
        => Matches(name.Bytes, "DeviceGray") || Matches(name.Bytes, "DeviceRGB") || Matches(name.Bytes, "DeviceCMYK") || Matches(name.Bytes, "Pattern");

    private void SelectPatternColorSpace(TextProgram state, Name name, Dictionary? resources, bool stroke, long origin)
    {
        var value = IsBuiltinPatternSpace(name) ? name : FindPatternNamedResource(name, resources, "ColorSpace", origin);
        var model = ReadPatternColorSpace(value, origin);
        AdmitPatternColorDefaults(value, resources, origin);
        state.PatternPaint = stroke ? state.PatternPaint with { StrokeModel = model, Stroke = null }
            : state.PatternPaint with { FillModel = model, Fill = null };
    }

    private async ValueTask SelectPatternColorSpaceAsync(TextProgram state, Name name, Dictionary? resources, bool stroke, long origin)
    {
        budget.Check(); budget.Storage(512, origin);
        try
        {
            var value = IsBuiltinPatternSpace(name) ? name : await FindPatternNamedResourceAsync(name, resources, "ColorSpace", origin).ConfigureAwait(false);
            var model = await ReadPatternColorSpaceAsync(value, origin).ConfigureAwait(false);
            await AdmitPatternColorDefaultsAsync(value, resources, origin).ConfigureAwait(false);
            state.PatternPaint = stroke ? state.PatternPaint with { StrokeModel = model, Stroke = null }
                : state.PatternPaint with { FillModel = model, Fill = null };
        }
        finally { budget.ReleaseStorage(512); }
    }

    private void AdmitPatternColorDefaults(Value raw, Dictionary? resources, long origin)
    {
        var value = PatternResolve(raw);
        if (value is Name name && Matches(name.Bytes, "Pattern")) return;
        if (value is Array { Items.Count: > 0 } array && PatternResolve(array.Items[0]) is Name head && Matches(head.Bytes, "Pattern"))
        { if (array.Items.Count != 2) throw MalformedColor(origin); raw = array.Items[1]; }
        AdmitSourceColorDefaults(ReadSourceColorSpace(raw, origin), resources, origin);
    }

    private async ValueTask AdmitPatternColorDefaultsAsync(Value raw, Dictionary? resources, long origin)
    {
        budget.Storage(512, origin);
        try
        {
            var value = await PatternResolveAsync(raw).ConfigureAwait(false);
            if (value is Name name && Matches(name.Bytes, "Pattern")) return;
            if (value is Array { Items.Count: > 0 } array && await PatternResolveAsync(array.Items[0]).ConfigureAwait(false) is Name head && Matches(head.Bytes, "Pattern"))
            { if (array.Items.Count != 2) throw MalformedColor(origin); raw = array.Items[1]; }
            var color = await ReadSourceColorSpaceAsync(raw, origin).ConfigureAwait(false);
            await AdmitSourceColorDefaultsAsync(color, resources, origin).ConfigureAwait(false);
        }
        finally { raw = null!; resources = null; budget.ReleaseStorage(512); }
    }

    private Name? PatternColorOperands(TextProgram state, Value?[] operands, int count, bool stroke, bool allowPattern, long origin)
    {
        var model = stroke ? state.PatternPaint.StrokeModel : state.PatternPaint.FillModel;
        if (model == 0) model = 1;
        var components = model > 0 ? model : model == -1 ? 0 : ~model;
        if (model < 0 && !allowPattern || count != components + (model < 0 ? 1 : 0)) throw budget.Malformed(origin);
        for (var i = 0; i < components; i++)
        { budget.Work(1, origin); if (operands[i] is not Number number || !double.IsFinite(number.Real)) throw budget.Malformed(origin); }
        if (model > 0) return null;
        return operands[components] as Name ?? throw budget.Malformed(origin);
    }

    private void SelectPatternColor(TextProgram state, Value?[] operands, int count, Dictionary? resources, bool stroke, bool allowPattern, long origin)
    {
        var name = PatternColorOperands(state, operands, count, stroke, allowPattern, origin);
        if (name is null) return;
        var definition = ReadSourcePattern(FindPatternNamedResource(name, resources, "Pattern", origin), origin);
        AdmitSelectedPattern(state, definition, stroke, origin);
    }

    private async ValueTask SelectPatternColorAsync(TextProgram state, Value?[] operands, int count,
        Dictionary? resources, bool stroke, bool allowPattern, long origin)
    {
        budget.Check(); budget.Storage(512, origin);
        try
        {
            var name = PatternColorOperands(state, operands, count, stroke, allowPattern, origin); if (name is null) return;
            var raw = await FindPatternNamedResourceAsync(name, resources, "Pattern", origin).ConfigureAwait(false);
            var definition = await ReadSourcePatternAsync(raw, origin).ConfigureAwait(false);
            AdmitSelectedPattern(state, definition, stroke, origin);
        }
        finally { budget.ReleaseStorage(512); }
    }

    private void AdmitSelectedPattern(TextProgram state, SourcePatternDefinition definition, bool stroke, long origin)
    {
        var model = stroke ? state.PatternPaint.StrokeModel : state.PatternPaint.FillModel;
        if (definition.PaintType == 2 ? model == -1 : model != -1) throw budget.Malformed(origin);
        state.PatternPaint = stroke ? state.PatternPaint with { Stroke = definition } : state.PatternPaint with { Fill = definition };
    }

    private void SourcePatternPaints(TextProgram state, string op, int renderingMode, long origin)
    {
        if (op is "f" or "F" or "f*" or "B" or "B*" or "b" or "b*" || op is "Tj" or "TJ" or "'" or "\"" && renderingMode is 0 or 2 or 4 or 6)
            Paint(state.PatternPaint.FillModel, state.PatternPaint.Fill);
        if (op is "S" or "s" or "B" or "B*" or "b" or "b*" || op is "Tj" or "TJ" or "'" or "\"" && renderingMode is 1 or 2 or 5 or 6)
            Paint(state.PatternPaint.StrokeModel, state.PatternPaint.Stroke);
        void Paint(int model, SourcePatternDefinition? pattern)
        {
            budget.Work(1, origin); if (model >= 0) return;
            if (pattern is null) throw budget.Malformed(origin);
            if (redactionOperation is not null && op is ("Tj" or "TJ" or "'" or "\""))
                throw redactionOperation.Unsupported("I64-image-pattern-closure");
            ValidateRedactionPatternDefinition(pattern, origin);
            PatternInvocation(origin);
        }
    }

    private void SourceUncoloredOperator(TextProgram state, string op, long origin)
    {
        if (!state.UncoloredPattern) return;
        if (op is "g" or "G" or "rg" or "RG" or "k" or "K" or "cs" or "CS" or "sc" or "SC" or "scn" or "SCN" or "sh" or "ri")
            throw state.UncoloredMask ? UnsupportedTransparency(origin) : budget.Malformed(origin);
    }

    private void UncoloredStateKeys(TextProgram state, Dictionary dictionary, long origin)
    {
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin);
            if (Matches(pair.Key, "BG") || Matches(pair.Key, "BG2") || Matches(pair.Key, "UCR") || Matches(pair.Key, "UCR2")
                || Matches(pair.Key, "TR") || Matches(pair.Key, "TR2") || Matches(pair.Key, "HT"))
                throw state.UncoloredMask ? UnsupportedTransparency(origin) : budget.Malformed(origin);
        }
    }

    private void SourceUncoloredState(TextProgram state, Value raw, long origin)
    {
        if (!state.UncoloredPattern) return;
        var dictionary = RequireDictionary(ResolveTextValue(raw)); UncoloredStateKeys(state, dictionary, origin);
        foreach (var pair in dictionary.Items)
        { budget.Work(1, origin); if (IsColorGraphicsStateKey(pair.Key) && ResolveTextValue(pair.Value) is not Null) throw state.UncoloredMask ? UnsupportedColor(origin) : MalformedColor(origin); }
    }

    private async ValueTask SourceUncoloredStateAsync(TextProgram state, Value raw, long origin)
    {
        if (!state.UncoloredPattern) return;
        budget.Storage(512, origin);
        try
        {
            var dictionary = RequireDictionary(await ResolveAsyncResourceValue(raw).ConfigureAwait(false)); UncoloredStateKeys(state, dictionary, origin);
            foreach (var pair in dictionary.Items)
            { budget.Work(1, origin); if (IsColorGraphicsStateKey(pair.Key) && await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false) is not Null) throw state.UncoloredMask ? UnsupportedColor(origin) : MalformedColor(origin); }
        }
        finally { budget.ReleaseStorage(512); }
    }
}
