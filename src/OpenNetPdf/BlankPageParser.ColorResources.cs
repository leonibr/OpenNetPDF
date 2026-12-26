namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private enum SourceColorSpaceKind { Gray, Rgb, Cmyk, CalGray, CalRgb, Lab, IccBased, Indexed, Separation, DeviceN }

    // These are native admission facts. The original PDF graph remains authoritative
    // for copying; neither the parsed dictionary nor its numbers are rewritten.
    private sealed class SourceColorSpaceDefinition(Value identity, Value resolved,
        SourceColorSpaceKind kind, SourceColorSpaceDefinition? next)
    {
        internal readonly Value Identity = identity;
        internal readonly Value Resolved = resolved;
        internal readonly SourceColorSpaceKind Kind = kind;
        internal readonly SourceColorSpaceDefinition? Next = next;
        internal Dictionary? Dictionary;
        internal int Components;
        internal int Depth = 1;
        internal int HighestIndex;
        internal long LookupBytes;
        internal byte[][] Colorants = [];
        internal SourcePatternDefinition? Tint;
        internal Dictionary? Attributes;
        internal double RangeStartA = -100, RangeEndA = 100, RangeStartB = -100, RangeEndB = 100;
        internal SourceColorSpaceDefinition? Alternate;
        internal Reference? ProfileReference;
        internal IccProfileFacts ProfileFacts;
        internal byte State;
        internal long RenderIdentity;
    }

    private sealed class SourceColorProfile(Reference identity, SourceColorProfile? next)
    {
        internal readonly Reference Identity = identity;
        internal readonly SourceColorProfile? Next = next;
        internal IccProfileFacts Facts;
        internal long DecodedLength;
        internal bool Complete;
    }

    private SourceColorSpaceDefinition? sourceColorDefinitions;
    private SourceColorProfile? sourceColorProfiles;
    private int sourceColorCount, sourceColorProfileCount, sourceColorDepth;
    private long sourceColorStorage, sourceColorDataBytes;

    private PdfException MalformedColor(long origin)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-016", sourceOffset: origin);
    private PdfException UnsupportedColor(long origin)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-016", sourceOffset: origin);

    private PdfException ColorSourceException(PdfException error, long origin)
    {
        var result = new PdfException(error.Code, error.Operation, error.LimitName, "PDF-016",
            error.SourceOffset ?? origin, error.RecoveryFailureReason);
        if (error.Data.Contains("PdfLibrary.CleanupFailed")) result.Data["PdfLibrary.CleanupFailed"] = true;
        return result;
    }

    private void ResetColorResources()
    {
        // Render descriptors own their primitive buffers. Drop only the cache's
        // native graph keys before the per-page source graph releases its floor.
        renderingColors = null; renderingColorCount = 0;
        if (sourceCatalogOutputIntents is { } intents)
            foreach (var item in intents.Items) { budget.Work(1); item.ProfileAlternate = null; }
        ResetDefaultColorResources();
        ResetIndexedColorResources();
        ResetSpecialColorResources();
        sourceColorDefinitions = null; sourceColorProfiles = null;
        sourceColorCount = sourceColorProfileCount = sourceColorDepth = 0;
        sourceColorDataBytes = 0;
        long released = sourceColorStorage; sourceColorStorage = 0;
        budget.ReleaseStorage(released);
    }

    private void ColorDefinitionStorage(long amount, long origin)
    {
        budget.Check(origin); budget.Storage(amount, origin);
        sourceColorStorage = checked(sourceColorStorage + amount);
    }

    private SourceColorSpaceDefinition? FindSourceColor(Value raw, Value value, long origin)
    {
        for (var item = sourceColorDefinitions; item is not null; item = item.Next)
        {
            budget.Work(1, origin);
            if (SamePatternIdentity(item.Identity, raw) || ReferenceEquals(item.Resolved, value)) return item;
        }
        return null;
    }

    private SourceColorSpaceDefinition NewSourceColor(Value raw, Value value, SourceColorSpaceKind kind, long origin)
    {
        var limits = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits);
        if (sourceColorCount >= limits.MaxColorSpaces) throw budget.Limit("MaxColorSpaces", origin);
        ColorDefinitionStorage(512, origin); budget.Work(1, origin);
        var result = new SourceColorSpaceDefinition(raw, value, kind, sourceColorDefinitions);
        sourceColorDefinitions = result; sourceColorCount++;
        return result;
    }

    private void ColorComponents(SourceColorSpaceDefinition node, int count, long origin)
    {
        if (count > ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorComponents)
            throw budget.Limit("MaxColorComponents", origin);
        node.Components = count;
    }

    private void CompleteSourceColor(SourceColorSpaceDefinition node, long origin)
    {
        long depth = node.Depth;
        if (node.Alternate is { } basis) depth = Math.Max(depth, basis.Depth + 1L);
        if (node.ProfileReference is not null) depth = Math.Max(depth, 2);
        if (node.Tint is { } tint) depth = Math.Max(depth, tint.Depth + 1L);
        if (depth + sourceColorDepth - 1 > ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
            throw budget.Limit("MaxColorSpaceDepth", origin);
        node.Depth = (int)depth; node.State = 2;
    }

    private void AdmitCachedColorDepth(SourceColorSpaceDefinition node, long origin)
    {
        if ((long)node.Depth + sourceColorDepth - 1 > ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
            throw budget.Limit("MaxColorSpaceDepth", origin);
    }

    private SourceColorSpaceDefinition SourceDeviceColor(Value raw, Name name, long origin)
    {
        int components = Matches(name.Bytes, "DeviceGray") ? 1
            : Matches(name.Bytes, "DeviceRGB") ? 3
            : Matches(name.Bytes, "DeviceCMYK") ? 4 : throw UnsupportedColor(origin);
        return AdmitSourceDeviceColor(components, origin, raw, name);
    }

    private SourceColorSpaceDefinition AdmitSourceDeviceColor(int components, long origin)
        => AdmitSourceDeviceColor(components, origin, null, null);

    private SourceColorSpaceDefinition AdmitSourceDeviceColor(int components, long origin, Value? raw, Name? name)
    {
        var kind = components == 1 ? SourceColorSpaceKind.Gray : components == 3 ? SourceColorSpaceKind.Rgb
            : components == 4 ? SourceColorSpaceKind.Cmyk : throw new ArgumentOutOfRangeException(nameof(components));
        var limits = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits);
        if (components > limits.MaxColorComponents) throw budget.Limit("MaxColorComponents", origin);
        for (var item = sourceColorDefinitions; item is not null; item = item.Next)
        { budget.Work(1, origin); if (item.Kind == kind) return item; }
        if (sourceColorCount >= limits.MaxColorSpaces) throw budget.Limit("MaxColorSpaces", origin);
        ColorDefinitionStorage(512, origin); budget.Work(1, origin);
        // Direct g/rg/k operators have no source Name object. Allocate their small
        // identity only once per admitted model, after charging its owned storage.
        name ??= new Name(components == 1 ? "DeviceGray"u8.ToArray()
            : components == 3 ? "DeviceRGB"u8.ToArray() : "DeviceCMYK"u8.ToArray());
        var result = new SourceColorSpaceDefinition(raw ?? name, name, kind, sourceColorDefinitions)
        { Components = components };
        sourceColorDefinitions = result; sourceColorCount++;
        result.State = 2; return result;
    }

    private SourceColorSpaceKind ColorKind(Name name, long origin)
        => Matches(name.Bytes, "CalGray") ? SourceColorSpaceKind.CalGray
            : Matches(name.Bytes, "CalRGB") ? SourceColorSpaceKind.CalRgb
            : Matches(name.Bytes, "Lab") ? SourceColorSpaceKind.Lab
            : Matches(name.Bytes, "Indexed") ? SourceColorSpaceKind.Indexed
            : Matches(name.Bytes, "Separation") ? SourceColorSpaceKind.Separation
            : Matches(name.Bytes, "DeviceN") ? SourceColorSpaceKind.DeviceN
            : Matches(name.Bytes, "ICCBased") ? SourceColorSpaceKind.IccBased : throw UnsupportedColor(origin);

    private void ColorEnter(long origin)
    {
        budget.Work(1, origin);
        if (sourceColorDepth >= ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
            throw budget.Limit("MaxColorSpaceDepth", origin);
        budget.Storage(1024, origin);
        sourceColorDepth++;
    }

    private void ColorKeys(Dictionary dictionary, string allowed, long origin)
    {
        // A fixed, small schema: no allocation or expansion of untrusted names.
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin); bool found = false; int start = 0;
            if (pair.Value is Null) continue;
            for (int end = 0; end <= allowed.Length; end++)
            {
                budget.Work(1, origin);
                if (end != allowed.Length && allowed[end] != '|') continue;
                if (end - start == pair.Key.Length)
                {
                    bool equal = true;
                    for (int i = 0; i < pair.Key.Length; i++)
                    { budget.Work(1, origin); if (pair.Key[i] != allowed[start + i]) { equal = false; break; } }
                    if (equal) { found = true; break; }
                }
                start = end + 1;
            }
            if (!found) throw UnsupportedColor(origin);
        }
    }

    private void ValidateCieFacts(SourceColorSpaceDefinition node, double[] white, double[] black,
        double[] gamma, double[] matrix, double[] range, long origin)
    {
        if (white.Length != 3 || white[0] <= 0 || white[1] != 1 || white[2] <= 0) throw MalformedColor(origin);
        if (black.Length != 0 && (black.Length != 3 || black[0] < 0 || black[1] < 0 || black[2] < 0))
            throw MalformedColor(origin);
        if (node.Kind == SourceColorSpaceKind.CalGray)
        { if (gamma.Length != 1 || gamma[0] <= 0) throw MalformedColor(origin); }
        else if (node.Kind == SourceColorSpaceKind.CalRgb)
        {
            if (gamma.Length != 0 && (gamma.Length != 3 || gamma[0] <= 0 || gamma[1] <= 0 || gamma[2] <= 0))
                throw MalformedColor(origin);
            if (matrix.Length != 0 && matrix.Length != 9) throw MalformedColor(origin);
            // A native CalRGB matrix need not be invertible or derive WhitePoint.
        }
        else if (range.Length != 0)
        {
            if (range.Length != 4 || range[0] > range[1] || range[2] > range[3]) throw MalformedColor(origin);
            node.RangeStartA = range[0]; node.RangeEndA = range[1];
            node.RangeStartB = range[2]; node.RangeEndB = range[3];
        }
    }

    private void ValidateIccRange(double[] range, int components, long origin)
    {
        if (range.Length == 0) return;
        if (range.Length != 2 * components) throw MalformedColor(origin);
        for (int i = 0; i < range.Length; i += 2)
        {
            budget.Work(1, origin);
            if (range[i] > range[i + 1]) throw MalformedColor(origin);
            if (range[i] != 0 || range[i + 1] != 1) throw UnsupportedColor(origin);
        }
    }

    private void ValidateIccAlternate(SourceColorSpaceDefinition node, SourceColorSpaceDefinition alternate, long origin)
    {
        if (alternate.Kind > SourceColorSpaceKind.Lab) throw UnsupportedColor(origin);
        if (alternate.Components != node.Components) throw MalformedColor(origin);
        node.Alternate = alternate;
    }

    private SourceColorProfile SourceProfileNode(Reference reference, long origin)
    {
        for (var item = sourceColorProfiles; item is not null; item = item.Next)
        { budget.Work(1, origin); if (item.Identity == reference) return item; }
        if (sourceColorProfileCount >= ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxIccProfiles)
            throw budget.Limit("MaxIccProfiles", origin);
        ColorDefinitionStorage(128, origin); budget.Work(1, origin);
        var result = new SourceColorProfile(reference, sourceColorProfiles);
        sourceColorProfiles = result; sourceColorProfileCount++;
        return result;
    }

    private IccProfileFacts ValidateSourceIcc(byte[] bytes, long origin, bool requireSource = true)
    {
        var limits = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits);
        if (bytes.LongLength > limits.MaxColorDataBytes - sourceColorDataBytes)
            throw budget.Limit("MaxColorDataBytes", origin);
        // The adapter, delegates and validation policy are real temporary objects.
        budget.Storage(1024, origin);
        try
        {
            var iccLimits = new IccProfileLimits
            {
                MaxIccProfileBytes = limits.MaxIccProfileBytes, MaxIccTags = limits.MaxIccTags,
                MaxIccCurveSamples = limits.MaxIccCurveSamples, MaxIccTableEntries = limits.MaxIccTableEntries,
                MaxColorSpaceDepth = limits.MaxColorSpaceDepth
            };
            var iccBudget = new IccProfileBudget(iccLimits, amount => budget.Work(amount, origin),
                () => budget.Check(origin), amount =>
                { if (amount >= 0) budget.Storage(amount, origin); else budget.ReleaseStorage(-amount); }, budget.OperationName, origin);
            var facts = IccProfileData.Validate(bytes, iccBudget);
            // Painting requires a validated forward descriptor. Matrix/TRC and
            // selected LUT models share the same source ownership and byte limits.
            if (requireSource && !facts.SourceCapability) throw UnsupportedColor(origin);
            sourceColorDataBytes = checked(sourceColorDataBytes + bytes.LongLength);
            return facts;
        }
        finally { budget.ReleaseStorage(1024); }
    }
}
