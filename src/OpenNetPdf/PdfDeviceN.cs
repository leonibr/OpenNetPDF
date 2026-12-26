namespace OpenNetPdf;

public enum PdfDeviceNSubtype { DeviceN = 0, NChannel = 1 }
public sealed record PdfColorantDefinition(string Name, PdfColorSpace Separation);
public sealed record PdfColorantSolidity(string Name, decimal Value);
public sealed record PdfColorantDotGain(string Name, PdfFunction Function);

public sealed class PdfDeviceNProcess
{
    public PdfColorSpace ColorSpace { get; init; } = null!;
    public ReadOnlyMemory<string> Components { get; init; }
}

public sealed class PdfDeviceNMixingHints
{
    public ReadOnlyMemory<PdfColorantSolidity> Solidities { get; init; }
    public ReadOnlyMemory<string> PrintingOrder { get; init; }
    public ReadOnlyMemory<PdfColorantDotGain> DotGain { get; init; }
}

public sealed class PdfDeviceNAttributes
{
    public PdfDeviceNSubtype Subtype { get; init; } = PdfDeviceNSubtype.DeviceN;
    public ReadOnlyMemory<PdfColorantDefinition> Colorants { get; init; }
    public PdfDeviceNProcess? Process { get; init; }
    public PdfDeviceNMixingHints? MixingHints { get; init; }
}
