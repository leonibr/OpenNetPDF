namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private byte[] ReadColorProfilePayload(Reference reference, long origin, long? remainingDataBytes = null)
        => ReadImageCodecPayload(reference, origin, terminal: false,
            maximumBytes: Math.Min(ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxIccProfileBytes, remainingDataBytes ?? long.MaxValue),
            useImageLimit: false, limitName: ColorProfilePayloadLimitName(remainingDataBytes),decodedByte:_=>renderingBudget?.Decoded(1));

    private ValueTask<byte[]> ReadColorProfilePayloadAsync(Reference reference, long origin, long? remainingDataBytes = null)
        => ReadImageCodecPayloadAsync(reference, origin, terminal: false,
            maximumBytes: Math.Min(ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxIccProfileBytes, remainingDataBytes ?? long.MaxValue),
            useImageLimit: false, limitName: ColorProfilePayloadLimitName(remainingDataBytes),decodedByte:_=>renderingBudget?.Decoded(1));

    private string ColorProfilePayloadLimitName(long? remaining)
        => remaining is { } count && count < ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxIccProfileBytes
            ? "MaxColorDataBytes" : "MaxIccProfileBytes";
}
