using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class DeviceNAttributesDefinition
    {
        internal PdfDeviceNSubtype Subtype;
        internal byte[][] ColorantNames = [], ProcessNames = [], SolidityNames = [], PrintingOrder = [], DotGainNames = [];
        internal ColorSpaceDefinition[] Colorants = [];
        internal ColorSpaceDefinition? Process;
        internal decimal[] Solidities = [];
        internal FunctionDefinition[] DotGain = [];
        internal bool HasMixingHints;
        internal long DataBytes;
        internal int Depth = 2;
    }

    private DeviceNAttributesDefinition? SnapshotDeviceNAttributes(PdfDeviceNAttributes? input,
        byte[][] names, PatternOperation op)
    {
        if (input is null) return null;
        if (input.Subtype is < PdfDeviceNSubtype.DeviceN or > PdfDeviceNSubtype.NChannel)
            throw new ArgumentOutOfRangeException(nameof(input.Subtype));
        var colorants = input.Colorants; var process = input.Process; var hints = input.MixingHints;
        var components = process?.Components ?? default;
        var solidities = hints?.Solidities ?? default; var order = hints?.PrintingOrder ?? default;
        var gains = hints?.DotGain ?? default;
        var entries = checked((long)colorants.Length + components.Length + solidities.Length + order.Length + gains.Length);
        RequireCapacity(options.MaxColorantDefinitions, entries, "MaxColorantDefinitions", op.Name);
        op.Reserve(256); op.Charge(1);
        DeviceNAttributesDefinition? result = new() { Subtype = input.Subtype, HasMixingHints = hints is not null };
        try
        {
            AttributeDepth(result, 2, op);
            long mainBytes = 0;
            foreach (var name in names) { op.Charge(1); mainBytes = checked(mainBytes + name.Length); }
            result.ColorantNames = AttributeNames(colorants.Length, op);
            op.Reserve(ImportArrayStorage(colorants.Length, IntPtr.Size)); result.Colorants = new ColorSpaceDefinition[colorants.Length];
            for (var i = 0; i < colorants.Length; i++)
            {
                op.Charge(1); var entry = colorants.Span[i]; ArgumentNullException.ThrowIfNull(entry);
                result.ColorantNames[i] = SnapshotAttributeName(entry.Name, result, mainBytes, op); UniqueAttributeName(result.ColorantNames, i, op);
                var color = RequireColorSpace(entry.Separation);
                if (color.Kind != ColorSpaceKind.Separation || !SameColorantName(result.ColorantNames[i], color.Colorants[0], op.Charge))
                    throw new ArgumentException("A Colorants entry must reference a Separation with the same name.", "attributes");
                result.Colorants[i] = color; AttributeDepth(result, checked(color.Depth + 3), op);
            }
            if (process is not null)
            {
                var color = RequireColorSpace(process.ColorSpace);
                if (color.Kind > ColorSpaceKind.IccBased || color.Kind == ColorSpaceKind.IccBased && !color.Profile!.SourceCapability)
                    throw new ArgumentException("The process requires a selected device or CIE source color space.", "attributes");
                if (components.Length != color.Components)
                    throw new ArgumentException("Process components must cover the full process model.", "attributes");
                result.Process = color; result.ProcessNames = AttributeNames(components.Length, op); AttributeDepth(result, checked(color.Depth + 3), op);
                for (var i = 0; i < components.Length; i++)
                { result.ProcessNames[i] = SnapshotAttributeName(components.Span[i], result, mainBytes, op); UniqueAttributeName(result.ProcessNames, i, op); }
            }
            result.SolidityNames = AttributeNames(solidities.Length, op);
            op.Reserve(ImportArrayStorage(solidities.Length, sizeof(decimal))); result.Solidities = new decimal[solidities.Length];
            for (var i = 0; i < solidities.Length; i++)
            {
                op.Charge(1); var entry = solidities.Span[i]; ArgumentNullException.ThrowIfNull(entry);
                result.SolidityNames[i] = SnapshotAttributeName(entry.Name, result, mainBytes, op); UniqueAttributeName(result.SolidityNames, i, op);
                PatternNumber(entry.Value, "attributes");
                if (entry.Value < 0 || entry.Value > 1) throw new ArgumentOutOfRangeException("attributes");
                result.Solidities[i] = entry.Value;
            }
            result.PrintingOrder = AttributeNames(order.Length, op);
            for (var i = 0; i < order.Length; i++)
            { result.PrintingOrder[i] = SnapshotAttributeName(order.Span[i], result, mainBytes, op); UniqueAttributeName(result.PrintingOrder, i, op); }
            if (!solidities.IsEmpty)
                foreach (var name in names)
                    if (FindAttributeName(result.PrintingOrder, name, op) < 0)
                        throw new ArgumentException("PrintingOrder must include every DeviceN component when Solidities is present.", "attributes");
            result.DotGainNames = AttributeNames(gains.Length, op);
            op.Reserve(ImportArrayStorage(gains.Length, IntPtr.Size)); result.DotGain = new FunctionDefinition[gains.Length];
            for (var i = 0; i < gains.Length; i++)
            {
                op.Charge(1); var entry = gains.Span[i]; ArgumentNullException.ThrowIfNull(entry);
                result.DotGainNames[i] = SnapshotAttributeName(entry.Name, result, mainBytes, op); UniqueAttributeName(result.DotGainNames, i, op);
                var function = RequireFunction(entry.Function);
                if (function.Shape.Inputs != 1 || function.Shape.Outputs != 1 || function.Domain[0] > 0 || function.Domain[1] < 1
                    || function.Range.Length != 2 || function.Range[0] < 0 || function.Range[1] > 1)
                    throw new ArgumentException("DotGain requires a unit-interval one-input one-output function with an explicit compatible range.", "attributes");
                result.DotGain[i] = function; AttributeDepth(result, checked(function.Depth + 4), op);
            }
            if (result.HasMixingHints) AttributeDepth(result, 3, op);
            if (solidities.Length != 0 || order.Length != 0 || gains.Length != 0) AttributeDepth(result, 4, op);
            if (result.Subtype == PdfDeviceNSubtype.NChannel) ValidateNChannelAttributes(result, names, op);
            var complete = result; result = null; return complete;
        }
        finally { if (result is not null) DropDeviceNAttributes(result); }
    }

    private static byte[][] AttributeNames(int count, PatternOperation op)
    { op.Reserve(ImportArrayStorage(count, IntPtr.Size)); op.Charge(count + 1L); return new byte[count][]; }

    private byte[] SnapshotAttributeName(string value, DeviceNAttributesDefinition result, long mainBytes, PatternOperation op)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        if (value.Length > 127) throw new ArgumentOutOfRangeException("attributes");
        op.Charge(value.Length); var bytes = Encoding.UTF8.GetByteCount(value);
        RequireCapacity(options.MaxColorDataBytes - colorDataBytes - copiedColorDataBytes,
            checked(mainBytes + result.DataBytes + bytes), "MaxColorDataBytes", op.Name);
        var copy = ColorantName(value, op); result.DataBytes = checked(result.DataBytes + copy.Length); return copy;
    }

    private static void UniqueAttributeName(byte[][] values, int current, PatternOperation op)
    {
        for (var i = 0; i < current; i++)
            if (SameColorantName(values[i], values[current], op.Charge))
                throw new ArgumentException("Attribute names must be unique within their collection.", "attributes");
    }

    private static int FindAttributeName(byte[][] values, byte[] name, PatternOperation op)
    { for (var i = 0; i < values.Length; i++) if (SameColorantName(values[i], name, op.Charge)) return i; return -1; }

    private void AttributeDepth(DeviceNAttributesDefinition result, int depth, PatternOperation op)
    { RequireCapacity(options.MaxColorSpaceDepth, depth, "MaxColorSpaceDepth", op.Name); result.Depth = Math.Max(result.Depth, depth); }

    private static int ReservedCmykColorant(byte[] name, Action<long> charge)
        => ColorantIs(name, "Cyan", charge) ? 0 : ColorantIs(name, "Magenta", charge) ? 1
            : ColorantIs(name, "Yellow", charge) ? 2 : ColorantIs(name, "Black", charge) ? 3 : -1;

    private static void ValidateNChannelAttributes(DeviceNAttributesDefinition value, byte[][] names, PatternOperation op)
    {
        var process = value.Process;
        var cmyk = process is not null && (process.Kind == ColorSpaceKind.Cmyk
            || process.Kind == ColorSpaceKind.IccBased && process.Profile!.Components == 4);
        for (var i = 0; i < value.ProcessNames.Length; i++)
        {
            var reserved = ReservedCmykColorant(value.ProcessNames[i], op.Charge);
            if (reserved >= 0 && (!cmyk || reserved != i))
                throw new ArgumentException("A reserved CMYK process name cannot be assigned to a different process slot.", "attributes");
        }
        var firstProcess = -1; var actualProcessCount = 0;
        for (var i = 0; i < names.Length; i++)
        {
            op.Charge(1); var name = names[i];
            if (ColorantIs(name, "None", op.Charge)) throw new ArgumentException("None is not an NChannel component.", "attributes");
            var reserved = ReservedCmykColorant(name, op.Charge);
            if (reserved >= 0 && !cmyk) throw new ArgumentException("Reserved CMYK components require a CMYK Process dictionary.", "attributes");
            var slot = FindAttributeName(value.ProcessNames, name, op);
            if (reserved >= 0 || slot >= 0)
            {
                if (firstProcess < 0) firstProcess = i;
                actualProcessCount++;
                if (!cmyk && slot != i - firstProcess) throw new PdfException("UnsupportedFeature", op.Name, featureId: "PDF-016");
            }
            else if (FindAttributeName(value.ColorantNames, name, op) < 0)
                throw new ArgumentException("Every actual NChannel spot requires a matching Colorants definition.", "attributes");
        }
        if (!cmyk && actualProcessCount != 0 && actualProcessCount != value.ProcessNames.Length)
            throw new PdfException("UnsupportedFeature", op.Name, featureId: "PDF-016");
    }

    private static void DropDeviceNAttributes(DeviceNAttributesDefinition value)
    {
        value.ColorantNames = value.ProcessNames = value.SolidityNames = value.PrintingOrder = value.DotGainNames = [];
        value.Colorants = []; value.Process = null; value.Solidities = []; value.DotGain = [];
    }

    private static void MarkDeviceNAttributes(DeviceNAttributesDefinition value, Action<long> charge)
    {
        foreach (var color in value.Colorants) { charge(1); color.Used = true; }
        if (value.Process is { } process) { charge(1); process.Used = true; }
        foreach (var function in value.DotGain) { charge(1); function.Used = true; }
    }
}
