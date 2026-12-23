namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void ResetColorInventory(Action<long> charge)
    {
        for (var item = colorSpaces; item is not null; item = item.Next)
        { charge(1); item.Used = false; item.Object = item.IccStreamObject = 0; item.IccStreamOwner = null;
            item.ObjectBytes = item.IccObjectBytes = item.IccEncodedBytes = 0; item.IccEncodedTrailer = 0; }
        for (var item = iccProfiles; item is not null; item = item.Next) { charge(1); item.Used = item.OutputIntentUsed = false; item.Object = 0; }
    }

    private int NumberColorInventory(int next, Action<long> charge, string operation)
    {
        for (var item = colorSpaces; item is not null; item = item.Next)
        {
            charge(1); if (!item.Used || item.Kind <= ColorSpaceKind.Cmyk) continue;
            if (item.Alternate is { } basis) basis.Used = true;
            item.Object = checked(next++);
            if (item.Profile is { } profile)
            {
                profile.Used = true; if (item.Alternate is { } alternate) alternate.Used = true;
                for (var previous = colorSpaces; !ReferenceEquals(previous, item); previous = previous!.Next)
                {
                    charge(1);
                    if (previous!.IccStreamObject != 0 && ReferenceEquals(previous.Profile, profile)
                        && SameColorAlternate(previous.Alternate, item.Alternate, item.Components))
                    { item.IccStreamObject = previous.IccStreamObject; item.IccStreamOwner = previous.IccStreamOwner ?? previous; break; }
                }
                if (item.IccStreamObject == 0) item.IccStreamObject = checked(next++);
                if (SameColorAlternate(null, item.Alternate, item.Components)) profile.Object = item.IccStreamObject;
            }
        }
        for (var profile = iccProfiles; profile is not null; profile = profile.Next)
        {
            charge(1); if (!profile.OutputIntentUsed || profile.Object != 0) continue;
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, 512, "MaxAccountedStorageBytes", operation);
            charge(512); liveStorage += 512;
            try
            {
                // Stream-only representative: no registered handle or array object.
                var stream = new ColorSpaceDefinition { Id = 0, Components = profile.Components, Kind = ColorSpaceKind.IccBased,
                    Profile = profile, Used = true, IccStreamObject = checked(next++) };
                profile.IntentStream = stream; profile.Object = stream.IccStreamObject;
            }
            catch { liveStorage -= 512; throw; }
        }
        return next;
    }

    private static bool SameColorAlternate(ColorSpaceDefinition? first, ColorSpaceDefinition? second, int components)
    {
        if (ReferenceEquals(first, second)) return true;
        var device = components == 1 ? ColorSpaceKind.Gray : components == 3 ? ColorSpaceKind.Rgb : ColorSpaceKind.Cmyk;
        return (first is null || first.Kind == device) && (second is null || second.Kind == device);
    }

    private void PrepareColorStreams(PdfContentCompression compression, Action<long> charge, string operation)
    {
        for (var item = colorSpaces; item is not null; item = item.Next)
        {
            charge(1); if (!item.Used || item.IccStreamOwner is not null || item.Profile is not { } profile) continue;
            PrepareIccStream(item, compression, charge, operation);
        }
        for (var profile = iccProfiles; profile is not null; profile = profile.Next)
        { charge(1); if (profile.IntentStream is { } stream) PrepareIccStream(stream, compression, charge, operation); }
    }

    private static int ColorArray(Span<char> buffer, int length, string key, decimal[] values)
    {
        length = Append(buffer, length, key); length = Append(buffer, length, " [");
        for (var i = 0; i < values.Length; i++)
        { if (i != 0) length = Append(buffer, length, " "); length += FormatPatternNumber(values[i], buffer[length..]); }
        return Append(buffer, length, "]");
    }

    private int FormatColorObject(ColorSpaceDefinition item, Span<char> buffer, long? origin = null)
    {
        var length = FormatColorPatternObject(buffer, 0, item.Object, origin); length = Append(buffer, length, " 0 obj\n");
        if (item.Kind == ColorSpaceKind.DeviceN) return Append(buffer, length, "[/DeviceN [");
        if (item.Kind == ColorSpaceKind.Separation)
        {
            length = Append(buffer, length, "[/Separation "); length = FormatColorantName(item.Colorants[0], buffer, length);
            length = Append(buffer, length, " "); length = FormatColorPatternSpace(item.Alternate!, buffer, length, origin);
            length = Append(buffer, length, " "); length = FormatColorPatternReference(buffer, length, item.Tint!.Object, origin);
            return Append(buffer, length, " 0 R]\nendobj\n");
        }
        if (item.Kind == ColorSpaceKind.Indexed)
        {
            length = Append(buffer, length, "[/Indexed ");
            length = FormatColorPatternSpace(item.Alternate!, buffer, length, origin);
            length = Append(buffer, length, " "); length = AppendNumber(buffer, length, item.HighestIndex);
            return Append(buffer, length, " ");
        }
        if (item.Kind == ColorSpaceKind.IccBased)
        {
            length = Append(buffer, length, "[/ICCBased "); length = FormatColorPatternReference(buffer, length, item.IccStreamObject, origin);
            return Append(buffer, length, " 0 R]\nendobj\n");
        }
        length = Append(buffer, length, item.Kind == ColorSpaceKind.CalGray ? "[/CalGray <<" : item.Kind == ColorSpaceKind.CalRgb ? "[/CalRGB <<" : "[/Lab <<");
        length = ColorArray(buffer, length, " /WhitePoint", item.WhitePoint);
        length = ColorArray(buffer, length, " /BlackPoint", item.BlackPoint);
        if (item.Kind == ColorSpaceKind.CalGray)
        { length = Append(buffer, length, " /Gamma "); length += FormatPatternNumber(item.Gamma[0], buffer[length..]); }
        if (item.Kind == ColorSpaceKind.CalRgb)
        { length = ColorArray(buffer, length, " /Gamma", item.Gamma); length = ColorArray(buffer, length, " /Matrix", item.Matrix); }
        if (item.Kind == ColorSpaceKind.Lab) length = ColorArray(buffer, length, " /Range", item.Range);
        return Append(buffer, length, " >>]\nendobj\n");
    }

    private int MarkColorDependencies(Action<long> charge)
    {
        var count = 0;
        for (var item = colorSpaces; item is not null; item = item.Next)
        {
            charge(1); if (!item.Used) continue; count++;
            if (item.Alternate is { } basis) basis.Used = true;
            if (item.Tint is { } tint) tint.Used = true;
            if (item.Attributes is { } attributes) MarkDeviceNAttributes(attributes, charge);
        }
        return count;
    }

    private static int FormatColorReference(ColorSpaceDefinition item, Span<char> buffer, int length)
    {
        if (item.Kind <= ColorSpaceKind.Cmyk)
            return Append(buffer, length, item.Kind == ColorSpaceKind.Gray ? "/DeviceGray" : item.Kind == ColorSpaceKind.Rgb ? "/DeviceRGB" : "/DeviceCMYK");
        length = AppendNumber(buffer, length, item.Object); length = Append(buffer, length, " 0 R");
        return length;
    }

    private static VectorCommand? ScopeColorCommand(PageContent? content, ColorSpaceDefinition definition, Action<long> charge)
    {
        for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        { charge(1); var command = chunk.Commands[i]; if (command.Operator is VectorOperator.FillColor or VectorOperator.StrokeColor && ReferenceEquals(command.ColorSpace, definition)) return command; }
        return null;
    }

    private int FormatColorResource(ColorSpaceDefinition item, VectorCommand command, Span<char> buffer, long? origin = null)
    {
        var length = Append(buffer, 0, " /"); length = Append(buffer, length, command.ResourceKey!);
        length = Append(buffer, length, " ");
        length = FormatColorPatternReference(buffer, length, item.Object, origin); length = Append(buffer, length, " 0 R");
        return length;
    }

    private void EmitColorResources(DrawingSurface surface, TextFragment emit, Action<long> charge, bool record = false)
    {
        Span<char> buffer = stackalloc char[128];
        for (var item = colorSpaces; item is not null; item = item.Next)
        { charge(1); if (ScopeColorCommand(surface.Content, item, charge) is { } command) { charge(128); emit(buffer[..FormatColorResource(item, command, buffer, ColorPatternEmissionOrigin(record))]); } }
    }

    private async ValueTask WriteColorResourcesAsync(BlankAsyncWriter writer, DrawingSurface surface)
    {
        for (var item = colorSpaces; item is not null; item = item.Next)
        {
            writer.ChargeGeometry(1); if (ScopeColorCommand(surface.Content, item, writer.ChargeGeometry) is not { } command) continue;
            writer.ChargeGeometry(128); var length = FormatColorResource(item, command, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
    }

    private void PreflightColorObjects(PdfContentCompression compression, Action<long> charge)
    {
        Span<char> buffer = stackalloc char[1024];
        for (var item = colorSpaces; item is not null; item = item.Next)
        {
            charge(1); if (!item.Used || item.Object == 0) continue;
            charge(1024); var bytes = (long)FormatColorObject(item, buffer);
            if (item.Kind == ColorSpaceKind.Indexed)
            { bytes = checked(bytes + CountSaveString(new(Bytes: item.Lookup), charge) + "]\nendobj\n".Length); }
            if (item.Kind == ColorSpaceKind.DeviceN) EmitDeviceNBody(item, Count, charge);
            item.ObjectBytes = bytes;
            if (item.Profile is not null && item.IccStreamOwner is null) PreflightIccStream(item, compression, charge);
            void Count(ReadOnlySpan<char> fragment) { charge(fragment.Length); bytes = checked(bytes + fragment.Length); }
        }
        for (var profile = iccProfiles; profile is not null; profile = profile.Next)
        { charge(1); if (profile.IntentStream is { } stream) PreflightIccStream(stream, compression, charge); }
    }

    private void EmitColorObjects(long[] offsets, Func<long> position, TextFragment emit, ByteFragment raw, PdfContentCompression compression, Action<long> charge)
    {
        Span<char> header = stackalloc char[1024];
        for (var item = colorSpaces; item is not null; item = item.Next)
        {
            charge(1); if (!item.Used || item.Object == 0) continue;
            offsets[item.Object] = position(); charge(1024); emit(header[..FormatColorObject(item, header, position())]);
            if (item.Kind == ColorSpaceKind.DeviceN) EmitDeviceNBody(item, emit, charge, record: true);
            if (item.Kind == ColorSpaceKind.Indexed)
            {
                EmitStructureBytes(item.Lookup, emit, charge);
                emit("]\nendobj\n");
            }
            if (position() - offsets[item.Object] != item.ObjectBytes) throw new InvalidOperationException("Color resource inventory mismatch.");
            if (item.Profile is not null && item.IccStreamOwner is null) EmitIccStream(item, offsets, position, emit, raw, compression, charge);
        }
        for (var profile = iccProfiles; profile is not null; profile = profile.Next)
        { charge(1); if (profile.IntentStream is { } stream) EmitIccStream(stream, offsets, position, emit, raw, compression, charge); }
    }

    private async ValueTask WriteColorObjectsAsync(BlankAsyncWriter writer, long[] offsets, PdfContentCompression compression)
    {
        for (var item = colorSpaces; item is not null; item = item.Next)
        {
            writer.ChargeGeometry(1); if (!item.Used || item.Object == 0) continue;
            offsets[item.Object] = writer.BytesWritten; writer.ChargeGeometry(1024);
            var length = FormatColorObject(item, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            if (item.Kind == ColorSpaceKind.DeviceN) await WriteDeviceNBodyAsync(item, writer).ConfigureAwait(false);
            if (item.Kind == ColorSpaceKind.Indexed)
            {
                await WriteStructureBytesAsync(item.Lookup, writer).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, "]\nendobj\n").ConfigureAwait(false);
            }
            if (writer.BytesWritten - offsets[item.Object] != item.ObjectBytes) throw new InvalidOperationException("Color resource inventory mismatch.");
            if (item.Profile is not null && item.IccStreamOwner is null) await WriteIccStreamAsync(item, writer, offsets, compression).ConfigureAwait(false);
        }
        for (var profile = iccProfiles; profile is not null; profile = profile.Next)
        { writer.ChargeGeometry(1); if (profile.IntentStream is { } stream) await WriteIccStreamAsync(stream, writer, offsets, compression).ConfigureAwait(false); }
    }

    private int FormatDeviceNPostNames(ColorSpaceDefinition item, Span<char> buffer, long? origin = null)
    {
        var length = Append(buffer, 0, "] "); length = FormatColorPatternSpace(item.Alternate!, buffer, length, origin);
        length = Append(buffer, length, " "); length = FormatColorPatternReference(buffer, length, item.Tint!.Object, origin);
        return Append(buffer, length, " 0 R");
    }

    private void EmitDeviceNBody(ColorSpaceDefinition item, TextFragment emit, Action<long> charge, bool record = false)
    {
        Span<char> buffer = stackalloc char[512];
        for (var i = 0; i < item.Colorants.Length; i++)
        {
            charge(item.Colorants[i].Length + 1L); var length = 0;
            if (i != 0) buffer[length++] = ' ';
            length = FormatColorantName(item.Colorants[i], buffer, length); emit(buffer[..length]);
        }
        charge(128); emit(buffer[..FormatDeviceNPostNames(item, buffer, ColorPatternEmissionOrigin(record))]);
        if (item.Attributes is { } attributes) EmitDeviceNAttributes(attributes, emit, charge, record);
        emit("]\nendobj\n");
    }

    private async ValueTask WriteDeviceNBodyAsync(ColorSpaceDefinition item, BlankAsyncWriter writer)
    {
        for (var i = 0; i < item.Colorants.Length; i++)
        {
            writer.ChargeGeometry(item.Colorants[i].Length + 1L); var length = 0;
            if (i != 0) writer.Characters![length++] = ' ';
            length = FormatColorantName(item.Colorants[i], writer.Characters!, length);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        writer.ChargeGeometry(128); var tail = FormatDeviceNPostNames(item, writer.Characters!, writer.BytesWritten);
        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, tail))).ConfigureAwait(false);
        if (item.Attributes is { } attributes) await WriteDeviceNAttributesAsync(attributes, writer).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, "]\nendobj\n").ConfigureAwait(false);
    }
}
