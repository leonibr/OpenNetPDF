namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private struct DeviceNAttributeCursor { internal int Phase, Index; }

    // One bounded fragment at a time, shared by count, synchronous emission and
    // actual asynchronous writes. No dictionary-sized string or iterator is retained.
    private int FormatDeviceNAttributeFragment(DeviceNAttributesDefinition value,
        ref DeviceNAttributeCursor cursor, Span<char> buffer, long? origin = null)
    {
        while (true)
        {
            var n = 0;
            switch (cursor.Phase)
            {
                case 0:
                    cursor.Phase++;
                    return Append(buffer, 0, value.Subtype == PdfDeviceNSubtype.NChannel ? " << /Subtype /NChannel" : " << /Subtype /DeviceN");
                case 1:
                    cursor.Phase++; cursor.Index = 0;
                    if (value.Colorants.Length != 0) return Append(buffer, 0, " /Colorants <<");
                    cursor.Phase = 4; continue;
                case 2:
                    if (cursor.Index == value.Colorants.Length) { cursor.Phase++; continue; }
                    n = Append(buffer, 0, " "); n = FormatColorantName(value.ColorantNames[cursor.Index], buffer, n);
                    n = Append(buffer, n, " "); n = FormatColorPatternSpace(value.Colorants[cursor.Index++], buffer, n, origin); return n;
                case 3: cursor.Phase++; return Append(buffer, 0, " >>");
                case 4:
                    cursor.Phase++; cursor.Index = 0;
                    if (value.Process is null) { cursor.Phase = 7; continue; }
                    n = Append(buffer, 0, " /Process << /ColorSpace "); n = FormatColorPatternSpace(value.Process, buffer, n, origin);
                    return Append(buffer, n, " /Components [");
                case 5:
                    if (cursor.Index == value.ProcessNames.Length) { cursor.Phase++; continue; }
                    n = Append(buffer, 0, " "); return FormatColorantName(value.ProcessNames[cursor.Index++], buffer, n);
                case 6: cursor.Phase++; return Append(buffer, 0, " ] >>");
                case 7:
                    cursor.Phase++;
                    if (value.HasMixingHints) return Append(buffer, 0, " /MixingHints <<");
                    cursor.Phase = 18; continue;
                case 8:
                    cursor.Phase++; cursor.Index = 0;
                    if (value.Solidities.Length != 0) return Append(buffer, 0, " /Solidities <<");
                    cursor.Phase = 11; continue;
                case 9:
                    if (cursor.Index == value.Solidities.Length) { cursor.Phase++; continue; }
                    n = Append(buffer, 0, " "); n = FormatColorantName(value.SolidityNames[cursor.Index], buffer, n);
                    n = Append(buffer, n, " "); return n + FormatPatternNumber(value.Solidities[cursor.Index++], buffer[n..]);
                case 10: cursor.Phase++; return Append(buffer, 0, " >>");
                case 11:
                    cursor.Phase++; cursor.Index = 0;
                    if (value.PrintingOrder.Length != 0) return Append(buffer, 0, " /PrintingOrder [");
                    cursor.Phase = 14; continue;
                case 12:
                    if (cursor.Index == value.PrintingOrder.Length) { cursor.Phase++; continue; }
                    n = Append(buffer, 0, " "); return FormatColorantName(value.PrintingOrder[cursor.Index++], buffer, n);
                case 13: cursor.Phase++; return Append(buffer, 0, " ]");
                case 14:
                    cursor.Phase++; cursor.Index = 0;
                    if (value.DotGain.Length != 0) return Append(buffer, 0, " /DotGain <<");
                    cursor.Phase = 17; continue;
                case 15:
                    if (cursor.Index == value.DotGain.Length) { cursor.Phase++; continue; }
                    n = Append(buffer, 0, " "); n = FormatColorantName(value.DotGainNames[cursor.Index], buffer, n);
                    n = Append(buffer, n, " "); n = FormatColorPatternReference(buffer, n, value.DotGain[cursor.Index++].Object, origin);
                    return Append(buffer, n, " 0 R");
                case 16: cursor.Phase++; return Append(buffer, 0, " >>");
                case 17: cursor.Phase++; return Append(buffer, 0, " >>");
                case 18: cursor.Phase++; return Append(buffer, 0, " >>");
                default: return 0;
            }
        }
    }

    private void EmitDeviceNAttributes(DeviceNAttributesDefinition value, TextFragment emit, Action<long> charge, bool record = false)
    {
        Span<char> buffer = stackalloc char[512]; var cursor = new DeviceNAttributeCursor();
        while (true)
        {
            charge(1); var length = FormatDeviceNAttributeFragment(value, ref cursor, buffer, ColorPatternEmissionOrigin(record));
            if (length == 0) return;
            charge(length); emit(buffer[..length]);
        }
    }

    private async ValueTask WriteDeviceNAttributesAsync(DeviceNAttributesDefinition value, BlankAsyncWriter writer)
    {
        var cursor = new DeviceNAttributeCursor();
        while (true)
        {
            writer.ChargeGeometry(1);
            var length = FormatDeviceNAttributeFragment(value, ref cursor, writer.Characters!, writer.BytesWritten);
            if (length == 0) return;
            writer.ChargeGeometry(length);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
    }
}
