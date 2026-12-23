namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private readonly record struct SourceTransparency(double Stroke, double Fill, PdfBlendMode Blend,
        bool Shape, bool TextKnockout, Reference? MaskGroup, TextMatrix MaskCtm, bool EstablishesMask = false,
        bool StrokeOverprint = false, bool FillOverprint = false, int OverprintMode = 0,
        PdfRenderingIntent Intent = PdfRenderingIntent.RelativeColorimetric,
        Value? MaskDefinition=null,PdfRenderSoftMask? RenderMask=null)
    {
        internal static SourceTransparency Initial => new(1, 1, PdfBlendMode.Normal, false, true, null, TextMatrix.Identity);
        internal SourceTransparency EnterGroup() => this with { Stroke = 1, Fill = 1, Blend = PdfBlendMode.Normal, MaskGroup = null, MaskCtm = TextMatrix.Identity, EstablishesMask = false,MaskDefinition=null,RenderMask=null };
    }
    private sealed record TransparencyDefinition(Value Identity, int Kind, long Origin, TransparencyDefinition? Next);
    private TransparencyDefinition? admittedTransparency;
    private int admittedTransparencyStates, admittedTransparencyGroups, admittedSoftMasks, transparencyInvocations;
    private int maskTextDepth;

    private PdfException UnsupportedTransparency(long? origin = null)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-015", sourceOffset: origin);

    private void AdmitTransparencyDefinition(Value identity, int kind, long origin)
    {
        for (var item = admittedTransparency; item is not null; item = item.Next)
        {
            budget.Work(1, origin);
            if (item.Kind == kind && (ReferenceEquals(identity, item.Identity) || identity is Reference left && item.Identity is Reference right && left == right)) return;
        }
        var count = kind == 0 ? admittedTransparencyStates : kind == 1 ? admittedTransparencyGroups : admittedSoftMasks;
        var limit = kind == 0 ? budget.Limits.MaxTransparencyStates : kind == 1 ? budget.Limits.MaxTransparencyGroups : budget.Limits.MaxSoftMasks;
        if (count >= limit) throw budget.Limit(kind == 0 ? "MaxTransparencyStates" : kind == 1 ? "MaxTransparencyGroups" : "MaxSoftMasks", origin);
        budget.Check(); budget.Storage(kind == 1 ? 512 : 256, origin); budget.Work(1, origin);
        admittedTransparency = new(identity, kind, origin, admittedTransparency);
        if (kind == 0) admittedTransparencyStates++; else if (kind == 1) admittedTransparencyGroups++; else admittedSoftMasks++;
        RequireEdition(kind == 0 ? 2 : 4, origin);
    }

    private SourceTransparency ReadTransparencyState(Value raw, SourceTransparency current, TextMatrix ctm, long origin, Value? definitionIdentity = null,bool insideText=false)
    {
        current = current with { EstablishesMask = false };
        var identity = definitionIdentity ?? raw;
        AdmitTransparencyDefinition(identity, 0, origin);
        var dictionary = RequireDictionary(ResolveTextValue(raw));
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin); if (IsColorGraphicsStateKey(pair.Key)) continue;
            if (IsSourceLineStateKey(pair.Key))
            { ValidateSourceLineState(pair.Key, pair.Value, origin, false).GetAwaiter().GetResult(); continue; }
            var value = ResolveTextValue(pair.Value);
            if (!Matches(pair.Key, "Type")) RequireEdition(4, origin);
            if (Matches(pair.Key, "Type")) { if (value is not Name type || !Matches(type.Bytes, "ExtGState")) throw budget.Malformed(origin); }
            else if (Matches(pair.Key, "CA")) current = current with { Stroke = TransparencyAlpha(value, origin) };
            else if (Matches(pair.Key, "ca")) current = current with { Fill = TransparencyAlpha(value, origin) };
            else if (Matches(pair.Key, "AIS")) current = current with { Shape = TransparencyBoolean(value, origin) };
            else if (Matches(pair.Key, "TK")) { if(insideText)throw budget.Malformed(origin);current = current with { TextKnockout = TransparencyBoolean(value, origin) }; }
            else if (Matches(pair.Key, "BM")) current = current with { Blend = ReadSourceBlend(value, origin) };
            else if (Matches(pair.Key, "SMask")) current = current with { MaskGroup = ReadSourceMask(pair.Value is Reference ? pair.Value : identity, value, origin), MaskCtm = ctm, EstablishesMask = true,MaskDefinition=value is Dictionary?value:null,RenderMask=null };
            else throw UnsupportedTransparency(origin);
        }
        return ReadSourceColorGraphicsState(dictionary, current, origin);
    }

    private async ValueTask<SourceTransparency> ReadTransparencyStateAsync(Value raw, SourceTransparency current, TextMatrix ctm, long origin, Value? definitionIdentity = null,bool insideText=false)
    {
        budget.Check(); budget.Storage(1024, origin);
        Dictionary? dictionary = null;
        try
        {
            current = current with { EstablishesMask = false };
            var identity = definitionIdentity ?? raw;
            AdmitTransparencyDefinition(identity, 0, origin);
            dictionary = RequireDictionary(await ResolveAsyncResourceValue(raw).ConfigureAwait(false));
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin); if (IsColorGraphicsStateKey(pair.Key)) continue;
                if (IsSourceLineStateKey(pair.Key))
                { await ValidateSourceLineState(pair.Key, pair.Value, origin, true).ConfigureAwait(false); continue; }
                var value = await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false);
                if (!Matches(pair.Key, "Type")) RequireEdition(4, origin);
                if (Matches(pair.Key, "Type")) { if (value is not Name type || !Matches(type.Bytes, "ExtGState")) throw budget.Malformed(origin); }
                else if (Matches(pair.Key, "CA")) current = current with { Stroke = TransparencyAlpha(value, origin) };
                else if (Matches(pair.Key, "ca")) current = current with { Fill = TransparencyAlpha(value, origin) };
                else if (Matches(pair.Key, "AIS")) current = current with { Shape = TransparencyBoolean(value, origin) };
                else if (Matches(pair.Key, "TK")) { if(insideText)throw budget.Malformed(origin);current = current with { TextKnockout = TransparencyBoolean(value, origin) }; }
                else if (Matches(pair.Key, "BM")) current = current with { Blend = ReadSourceBlend(value, origin) };
                else if (Matches(pair.Key, "SMask")) current = current with { MaskGroup = await ReadSourceMaskAsync(pair.Value is Reference ? pair.Value : identity, value, origin).ConfigureAwait(false), MaskCtm = ctm, EstablishesMask = true,MaskDefinition=value is Dictionary?value:null,RenderMask=null };
                else throw UnsupportedTransparency(origin);
            }
            return await ReadSourceColorGraphicsStateAsync(dictionary, current, origin).ConfigureAwait(false);
        }
        finally { raw = null!; dictionary = null; budget.ReleaseStorage(1024); }
    }

    private double TransparencyAlpha(Value value, long origin)
    {
        budget.Work(1, origin);
        return value is Number number && double.IsFinite(number.Real) && number.Real >= 0 && number.Real <= 1 ? number.Real : throw budget.Malformed(origin);
    }

    private bool TransparencyBoolean(Value value, long origin)
    {
        budget.Work(1, origin);
        return value is Boolean boolean ? boolean.IsTrue : throw budget.Malformed(origin);
    }

    private PdfBlendMode ReadSourceBlend(Value value, long origin)
    {
        if (value is Name scalar) return SourceBlendName(scalar, origin) ?? throw UnsupportedTransparency(origin);
        if (value is not Array sequence) throw budget.Malformed(origin);
        PdfBlendMode? selected = null;
        foreach (var item in sequence.Items)
        {
            budget.Work(1, origin); if (item is not Name name) throw budget.Malformed(origin);
            var mode = SourceBlendName(name, origin); selected ??= mode;
        }
        return selected ?? PdfBlendMode.Normal;
    }

    private PdfBlendMode? SourceBlendName(Name name, long origin)
    {
        budget.Work(1, origin); if (Matches(name.Bytes, "Compatible")) return PdfBlendMode.Normal;
        for (var mode = PdfBlendMode.Normal; mode <= PdfBlendMode.Luminosity; mode++)
        {
            budget.Work(1, origin);
            var expected = mode switch
            {
                PdfBlendMode.Normal => "Normal", PdfBlendMode.Multiply => "Multiply", PdfBlendMode.Screen => "Screen", PdfBlendMode.Overlay => "Overlay",
                PdfBlendMode.Darken => "Darken", PdfBlendMode.Lighten => "Lighten", PdfBlendMode.ColorDodge => "ColorDodge", PdfBlendMode.ColorBurn => "ColorBurn",
                PdfBlendMode.HardLight => "HardLight", PdfBlendMode.SoftLight => "SoftLight", PdfBlendMode.Difference => "Difference", PdfBlendMode.Exclusion => "Exclusion",
                PdfBlendMode.Hue => "Hue", PdfBlendMode.Saturation => "Saturation", PdfBlendMode.Color => "Color", _ => "Luminosity"
            };
            if (Matches(name.Bytes, expected)) return mode;
        }
        return null;
    }

    private Reference? ReadSourceMask(Value identity, Value value, long origin)
    {
        if (value is Name name) { if (!Matches(name.Bytes, "None")) throw budget.Malformed(origin); return null; }
        var dictionary = RequireDictionary(value); AdmitTransparencyDefinition(identity, 2, origin);
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin);
            if (!Matches(pair.Key, "Type") && !Matches(pair.Key, "S") && !Matches(pair.Key, "G") && !Matches(pair.Key, "BC") && !Matches(pair.Key, "TR")) throw UnsupportedTransparency(origin);
        }
        if (TryGet(dictionary, "Type", out var type) && (ResolveTextValue(type) is not Name typeName || !Matches(typeName.Bytes, "Mask"))) throw budget.Malformed(origin);
        if (!TryGet(dictionary, "S", out var subtype) || ResolveTextValue(subtype) is not Name kind) throw budget.Malformed(origin);
        if (!Matches(kind.Bytes, "Alpha") && !Matches(kind.Bytes, "Luminosity")) throw budget.Malformed(origin);
        if (!TryGet(dictionary, "G", out var source) || source is not Reference group) throw budget.Malformed(origin);
        if (TryGet(dictionary, "TR", out var transfer))
            ValidateMaskTransfer(transfer, origin);
        int? components = null;
        if (TryGet(dictionary, "BC", out var backdrop)) components = ValidateMaskBackdrop(ResolveTextValue(backdrop), origin);
        var header = ReadImportObject(group);
        if (!header.Stream) throw budget.Malformed(origin);
        var groupOrigin = index.TryGetValue(group.Object, out var groupEntry) ? groupEntry.Offset : origin;
        ValidateMaskSourceHeader(RequireDictionary(header.Value), Matches(kind.Bytes, "Luminosity"), components, groupOrigin);
        QueueTransparencyResource(group, textResources, true, origin);
        return group;
    }

    private async ValueTask<Reference?> ReadSourceMaskAsync(Value identity, Value value, long origin)
    {
        budget.Check(); budget.Storage(1024, origin);
        Dictionary? dictionary = null;
        try
        {
            if (value is Name name) { if (!Matches(name.Bytes, "None")) throw budget.Malformed(origin); return null; }
            dictionary = RequireDictionary(value); AdmitTransparencyDefinition(identity, 2, origin);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                if (!Matches(pair.Key, "Type") && !Matches(pair.Key, "S") && !Matches(pair.Key, "G") && !Matches(pair.Key, "BC") && !Matches(pair.Key, "TR")) throw UnsupportedTransparency(origin);
            }
            if (TryGet(dictionary, "Type", out var type) && (await ResolveAsyncResourceValue(type).ConfigureAwait(false) is not Name typeName || !Matches(typeName.Bytes, "Mask"))) throw budget.Malformed(origin);
            if (!TryGet(dictionary, "S", out var subtype) || await ResolveAsyncResourceValue(subtype).ConfigureAwait(false) is not Name kind) throw budget.Malformed(origin);
            if (!Matches(kind.Bytes, "Alpha") && !Matches(kind.Bytes, "Luminosity")) throw budget.Malformed(origin);
            if (!TryGet(dictionary, "G", out var source) || source is not Reference group) throw budget.Malformed(origin);
            if (TryGet(dictionary, "TR", out var transfer))
                await ValidateMaskTransferAsync(transfer, origin).ConfigureAwait(false);
            int? components = null;
            if (TryGet(dictionary, "BC", out var backdrop)) components = await ValidateMaskBackdropAsync(await ResolveAsyncResourceValue(backdrop).ConfigureAwait(false), origin).ConfigureAwait(false);
            var header = await ReadImportObjectAsync(group).ConfigureAwait(false);
            if (!header.Stream) throw budget.Malformed(origin);
            await ValidateMaskSourceHeaderAsync(RequireDictionary(header.Value), Matches(kind.Bytes, "Luminosity"), components, TryAsyncEntry(group.Object, out var groupEntry) ? groupEntry.Offset : origin).ConfigureAwait(false);
            QueueTransparencyResource(group, textResources, true, origin);
            return group;
        }
        finally { identity = value = null!; dictionary = null; budget.ReleaseStorage(1024); }
    }

    private int ValidateMaskBackdrop(Value value, long origin)
    {
        if (value is not Array array || array.Items.Count is not (1 or 3 or 4)) throw budget.Malformed(origin);
        foreach (var item in array.Items) { budget.Work(1, origin); _ = TransparencyAlpha(ResolveTextValue(item), origin); }
        return array.Items.Count;
    }

    private async ValueTask<int> ValidateMaskBackdropAsync(Value value, long origin)
    {
        budget.Check(); budget.Storage(512, origin);
        try
        {
            if (value is not Array array || array.Items.Count is not (1 or 3 or 4)) throw budget.Malformed(origin);
            foreach (var item in array.Items) { budget.Work(1, origin); _ = TransparencyAlpha(await ResolveAsyncResourceValue(item).ConfigureAwait(false), origin); }
            return array.Items.Count;
        }
        finally { value = null!; budget.ReleaseStorage(512); }
    }

    private bool SourceTransparencyFunctionAdmission=>(RenderingObserving||structuralSourceAdmission)
        &&formAppearanceContext is null
        &&!extractCurrentPage&&!importCurrentPage&&!AssetObserving;
    private void ValidateMaskTransfer(Value value,long origin)
    {
        var task=ValidateMaskTransferCore(value,origin,false);
        if(!task.IsCompleted)throw new InvalidOperationException("Synchronous mask transfer admission suspended.");
        task.GetAwaiter().GetResult();
    }
    private ValueTask ValidateMaskTransferAsync(Value value,long origin)=>ValidateMaskTransferCore(value,origin,true);
    private async ValueTask ValidateMaskTransferCore(Value value,long origin,bool asynchronous)
    {
        budget.Work(1,origin);
        var resolved=asynchronous?await ResolveAsyncResourceValue(value).ConfigureAwait(false):ResolveTextValue(value);
        if(resolved is Name name)
        {if(Matches(name.Bytes,"Identity"))return;throw UnsupportedTransparency(origin);}
        if(SourceTransparencyFunctionAdmission)
        {
            var function=asynchronous?await ReadSourceFunctionAsync(value,origin).ConfigureAwait(false):ReadSourceFunction(value,origin);
            if(function.Shape.Inputs!=1||function.Shape.Outputs!=1)throw budget.Malformed(origin);
            return;
        }
        if(resolved is Dictionary dictionary&&TryGet(dictionary,"FunctionType",out var raw))
        {
            var kind=asynchronous?await ResolveAsyncResourceValue(raw).ConfigureAwait(false):ResolveTextValue(raw);
            if(kind is Number {Integer:0 or 2 or 3 or 4})throw UnsupportedTransparency(origin);
        }
        throw budget.Malformed(origin);
    }

    private void ReadTransparencyColorResources(Dictionary dictionary, Dictionary resources, long origin)
    {
        foreach (var entry in dictionary.Items)
        {
            budget.Work(1, origin);
            if (Matches(entry.Key, "DefaultGray") || Matches(entry.Key, "DefaultRGB") || Matches(entry.Key, "DefaultCMYK"))
                continue;
            else { _ = ReadPatternColorSpace(entry.Value, origin); AdmitPatternColorDefaults(entry.Value, resources, origin); }
        }
    }

    private async ValueTask ReadTransparencyColorResourcesAsync(Dictionary dictionary, Dictionary resources, long origin)
    {
        budget.Check(); budget.Storage(512, origin);
        try
        {
            foreach (var entry in dictionary.Items)
            {
                budget.Work(1, origin);
                if (Matches(entry.Key, "DefaultGray") || Matches(entry.Key, "DefaultRGB") || Matches(entry.Key, "DefaultCMYK"))
                    continue;
                else
                {
                    _ = await ReadPatternColorSpaceAsync(entry.Value, origin).ConfigureAwait(false);
                    await AdmitPatternColorDefaultsAsync(entry.Value, resources, origin).ConfigureAwait(false);
                }
            }
        }
        finally { dictionary = resources = null!; budget.ReleaseStorage(512); }
    }

    private void ValidateTransparencyColorResource(byte[] key, Value value, long origin)
    {
        if (!Matches(key, "DefaultGray") && !Matches(key, "DefaultRGB") && !Matches(key, "DefaultCMYK")) { _ = ReadPatternColorSpace(value, origin); return; }
        if (value is not Name name) throw value is Array ? UnsupportedTransparency(origin) : budget.Malformed(origin);
        if (Matches(key, "DefaultGray") && Matches(name.Bytes, "DeviceGray")) { AdmitSourceDeviceColor(1, origin); return; }
        if (Matches(key, "DefaultRGB") && Matches(name.Bytes, "DeviceRGB")) { AdmitSourceDeviceColor(3, origin); return; }
        if (Matches(key, "DefaultCMYK") && Matches(name.Bytes, "DeviceCMYK")) { AdmitSourceDeviceColor(4, origin); return; }
        throw UnsupportedTransparency(origin);
    }

    private void ValidateMaskSourceHeader(Dictionary header, bool luminosity, int? components, long origin)
    {
        if (ReadTextXObjectKind(header, origin) || !TryGet(header, "Group", out var raw)) throw budget.Malformed(origin);
        var group = RequireDictionary(ResolveTextValue(raw)); _ = ReadTransparencyGroup(raw, origin, true);
        if (!TryGet(group, "CS", out var space)) throw budget.Malformed(origin);
        ValidateMaskColorSpace(ResolveTextValue(space), components, origin);
    }

    private async ValueTask ValidateMaskSourceHeaderAsync(Dictionary header, bool luminosity, int? components, long origin)
    {
        budget.Check(); budget.Storage(512, origin);
        try
        {
            if (ReadTextXObjectKind(header, origin) || !TryGet(header, "Group", out var raw)) throw budget.Malformed(origin);
            var group = RequireDictionary(await ResolveAsyncResourceValue(raw).ConfigureAwait(false));
            _ = await ReadTransparencyGroupAsync(raw, origin, true).ConfigureAwait(false);
            if (!TryGet(group, "CS", out var space)) throw budget.Malformed(origin);
            var count = await SourceBlendingComponentsAsync(space, origin).ConfigureAwait(false);
            if (components is { } declared && count != declared) throw budget.Malformed(origin);
        }
        finally { header = null!; budget.ReleaseStorage(512); }
    }

    private void ValidateMaskColorSpace(Value value, int? components, long origin)
    {
        var count = SourceBlendingComponents(value, origin);
        if (components is { } declared && count != declared) throw budget.Malformed(origin);
    }

    private bool IsParentlessMaskGroup(Reference? identity, long origin)
    {
        if (identity is null) return false;
        for (var node = transparencyResourceNodes; node is not null; node = node.Next)
        {
            budget.Work(1, origin);
            if (node.Identity == identity && node.MaskSource) return true;
        }
        return false;
    }

    private bool ReadTransparencyGroup(Value raw, long origin, bool allowNonisolatedColorSpace = false)
    {
        RequireEdition(4, origin);
        var dictionary = RequireDictionary(ResolveTextValue(raw));
        if (!TryGet(dictionary, "S", out var subtype)) throw budget.Malformed(origin);
        ValidateTransparencyGroupEntry("S", ResolveTextValue(subtype), origin);
        foreach (var pair in dictionary.Items)
        { budget.Work(1, origin); ValidateTransparencyGroupEntry(pair.Key, ResolveTextValue(pair.Value), origin); }
        var isolated = TryGet(dictionary, "I", out var isolation) && TransparencyBoolean(ResolveTextValue(isolation), origin);
        var hasSpace = TryGet(dictionary, "CS", out _);
        if (!allowNonisolatedColorSpace && (hasSpace && !isolated || isolated && !hasSpace)) throw budget.Malformed(origin);
        return true;
    }

    private async ValueTask<bool> ReadTransparencyGroupAsync(Value raw, long origin, bool allowNonisolatedColorSpace = false)
    {
        budget.Check(); budget.Storage(1024, origin);
        Dictionary? dictionary = null;
        try
        {
            RequireEdition(4, origin);
            dictionary = RequireDictionary(await ResolveAsyncResourceValue(raw).ConfigureAwait(false));
            if (!TryGet(dictionary, "S", out var subtype)) throw budget.Malformed(origin);
            ValidateTransparencyGroupEntry("S", await ResolveAsyncResourceValue(subtype).ConfigureAwait(false), origin);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                if (Matches(pair.Key, "CS")) _ = await ReadSourceBlendingColorSpaceAsync(pair.Value, origin).ConfigureAwait(false);
                else ValidateTransparencyGroupEntry(pair.Key, await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false), origin);
            }
            var isolated = TryGet(dictionary, "I", out var isolation) && TransparencyBoolean(await ResolveAsyncResourceValue(isolation).ConfigureAwait(false), origin);
            var hasSpace = TryGet(dictionary, "CS", out _);
            if (!allowNonisolatedColorSpace && (hasSpace && !isolated || isolated && !hasSpace)) throw budget.Malformed(origin);
            return true;
        }
        finally { raw = null!; dictionary = null; budget.ReleaseStorage(1024); }
    }

    private void ValidateTransparencyGroupEntry(byte[] key, Value value, long origin)
    {
        if (Matches(key, "Type"))
        {
            if (value is not Name name || !Matches(name.Bytes, "Group")) throw budget.Malformed(origin);
            return;
        }
        if (Matches(key, "S")) { ValidateTransparencyGroupEntry("S", value, origin); return; }
        if (Matches(key, "I") || Matches(key, "K")) { _ = TransparencyBoolean(value, origin); return; }
        if (Matches(key, "CS")) { ValidateMaskColorSpace(value, null, origin); return; }
        throw UnsupportedTransparency(origin);
    }

    private void ValidateTransparencyGroupEntry(string key, Value value, long origin)
    {
        if (value is not Name name) throw budget.Malformed(origin);
        if (!Matches(name.Bytes, "Transparency")) throw UnsupportedTransparency(origin);
    }

    private Value FindTransparencyState(Name name, Dictionary? resources, long origin, out Value identity)
    {
        if (resources is null || !TryGet(resources, "ExtGState", out var raw)) throw budget.Malformed(origin);
        var dictionary = RequireDictionary(ResolveTextValue(raw)); budget.Work(1, origin);
        if (!dictionary.Items.TryGetValue(name.Bytes, out var state)) throw budget.Malformed(origin);
        identity = TransparencyStateIdentity(state, resources, name.Bytes, origin, raw);
        return state;
    }

    private async ValueTask<(Value Raw, Value Identity)> FindTransparencyStateAsync(Name name, Dictionary? resources, long origin)
    {
        budget.Check(); budget.Storage(512, origin);
        try
        {
            if (resources is null || !TryGet(resources, "ExtGState", out var raw)) throw budget.Malformed(origin);
            var dictionary = RequireDictionary(await ResolveAsyncResourceValue(raw).ConfigureAwait(false)); budget.Work(1, origin);
            if (!dictionary.Items.TryGetValue(name.Bytes, out var state)) throw budget.Malformed(origin);
            return (state, TransparencyStateIdentity(state, resources, name.Bytes, origin, raw));
        }
        finally { name = null!; resources = null; budget.ReleaseStorage(512); }
    }
}
