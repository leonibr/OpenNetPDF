namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void ResetPatternInventory(Action<long> charge)
    {
        for (var p = patterns; p is not null; p = p.Next) { charge(1); p.Used = false; p.Object = 0; }
        for (var s = patternShadings; s is not null; s = s.Next) { charge(1); s.Used = false; s.Object = 0; }
        for (var f = patternFunctions; f is not null; f = f.Next) { charge(1); f.Used = false; f.Object = 0; }
    }

    private void MarkPatternClosure(Action<PageContent?> mark, Action<long> charge, string operation)
    {
        var previous = -1;
        for (long pass = 0; ; pass++)
        {
            charge(1); var count = 0;
            for (var p = patterns; p is not null; p = p.Next)
            {
                charge(1); if (!p.Used) continue; count++;
                if (p.Handle is null) throw new InvalidOperationException("An unfinished pattern cannot be emitted.");
                mark(p.Content); MarkDefaultColors(p.DefaultColors, charge);
                if (p.Shading is { } shading) shading.Used = true;
                if (p.Override is { } state)
                { state.Used = true; if (state.Mask is { } mask) { mask.Used = true; mask.Group.Used = true; } }
            }
            for (var g = transparencyGroups; g is not null; g = g.Next) { charge(1); if (g.Used) { count++; mark(g.Content); MarkDefaultColors(g.DefaultColors, charge); } }
            for (var s = patternShadings; s is not null; s = s.Next)
            { charge(1); if (s.Used) { count++; if (s.Function is { } function) function.Used = true; if (s.ColorSpaceHandle is { } color) color.Used = true; } }
            count += MarkColorDependencies(charge);
            for (var f = patternFunctions; f is not null; f = f.Next)
            {
                charge(1); if (!f.Used) continue; count++;
                foreach (var child in f.Children) { charge(1); child.Used = true; }
            }
            if (count == previous) return;
            if (pass > (long)options.MaxPatternDepth + options.MaxTransparencyDepth) throw ContentLimit("MaxPatternDepth", operation);
            previous = count;
        }
    }

    private int NumberPatternInventory(int next, Action<long> charge)
    {
        for (var p = patterns; p is not null; p = p.Next) { charge(1); if (p.Used) p.Object = checked(next++); }
        for (var s = patternShadings; s is not null; s = s.Next) { charge(1); if (s.Used) s.Object = checked(next++); }
        for (var f = patternFunctions; f is not null; f = f.Next) { charge(1); if (f.Used) f.Object = checked(next++); }
        return next;
    }

    private void PreparePatternStreams(PdfContentCompression compression, long outputLimit,
        CancellationToken token, long started, TimeSpan deadline, ref long work, string operation)
    {
        var charged = work;
        try
        {
            for (var p = patterns; p is not null; p = p.Next)
            {
                Charge(1); if (!p.Used || p.Shading is not null || p.Content is not { } content) continue;
                if (content.HasPath || content.Depth != 0) throw new InvalidOperationException("Pattern content must be balanced.");
                if (compression == PdfContentCompression.Flate)
                {
                    var encoded = EncodeContent(content, null, outputLimit, ref charged, token, started, deadline, operation);
                    content.Bytes = encoded.Bytes; content.EncodedTrailer = encoded.Trailer;
                }
                else
                {
                    long bytes = 0;
                    EmitTransparencyContent(content, part => { Charge(part.Length); bytes = checked(bytes + part.Length); }, ref charged, operation);
                    RequireCapacity(options.MaxContentBytesPerStream, bytes, "MaxContentBytesPerStream", operation);
                    RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, bytes, "MaxLifetimeContentBytes", operation);
                    lifetimeContentBytes += bytes; content.Bytes = bytes;
                }
            }
            for (var f = patternFunctions; f is not null; f = f.Next)
            {
                Charge(1); if (!f.Used || f.Type is not(0 or 4)) continue;
                var encoded = PreparePayload(f.Payload); f.EncodedBytes = encoded.Bytes; f.EncodedTrailer = encoded.Trailer;
            }
            for (var s = patternShadings; s is not null; s = s.Next)
            {
                Charge(1); if (!s.Used || s.Type < 4) continue;
                var encoded = PreparePayload(s.Payload); s.EncodedBytes = encoded.Bytes; s.EncodedTrailer = encoded.Trailer;
            }
        }
        finally { work = charged; }
        void Charge(long amount)
        {
            while (amount > 0) { CheckBoundary(token, started, deadline, operation); var n = Math.Min(1024, amount); ChargeContentWork(n, ref charged, operation); amount -= n; }
        }
        EncodedContent PreparePayload(byte[] bytes)
        {
            if (compression == PdfContentCompression.Flate) return EncodeImagePlane(bytes, null, Charge, operation);
            RequireCapacity(options.MaxContentBytesPerStream, bytes.Length, "MaxContentBytesPerStream", operation);
            RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, bytes.Length, "MaxLifetimeContentBytes", operation);
            lifetimeContentBytes += bytes.Length; Charge(bytes.Length); return new(bytes.Length, 0);
        }
    }

    private readonly record struct PatternToken(string? Literal, decimal Number = 0, int ReferenceId = 0, int ObjectId = 0);
    private static IEnumerable<PatternToken> PatternArray(string label, decimal[] values)
    {
        yield return new(label); yield return new(" [");
        foreach (var number in values) { yield return new(null, number); yield return new(" "); }
        yield return new("]");
    }
    private static IEnumerable<PatternToken> PatternReference(string label, int number)
    { yield return new(label); yield return new(null, ReferenceId: number); yield return new(" 0 R"); }

    private IEnumerable<PatternToken> PatternStreamLength(long bytes, PdfContentCompression compression)
    {
        yield return new(" /Length "); yield return new(null, EncryptedStreamLength(bytes));
        if (compression == PdfContentCompression.Flate) yield return new(" /Filter /FlateDecode");
    }

    private IEnumerable<PatternToken> FunctionHeader(FunctionDefinition f, PdfContentCompression compression)
    {
        yield return new(null, ObjectId: f.Object); yield return new("<< /FunctionType "); yield return new(null, f.Type);
        foreach (var part in PatternArray(" /Domain", f.Domain)) yield return part;
        if (f.Range.Length != 0) foreach (var part in PatternArray(" /Range", f.Range)) yield return part;
        if (f.Type == 0)
        {
            yield return new(" /Size ["); foreach (var size in f.Size) { yield return new(null, size); yield return new(" "); } yield return new("]");
            yield return new(" /BitsPerSample "); yield return new(null, f.Bits);
            yield return new(" /Order "); yield return new(null, f.Order);
            if (f.Encode.Length != 0) foreach (var part in PatternArray(" /Encode", f.Encode)) yield return part;
            if (f.Decode.Length != 0) foreach (var part in PatternArray(" /Decode", f.Decode)) yield return part;
            foreach (var part in PatternStreamLength(f.EncodedBytes, compression)) yield return part;
        }
        else if(f.Type==4)
        {foreach(var part in PatternStreamLength(f.EncodedBytes,compression))yield return part;}
        else if (f.Type == 2)
        {
            if (f.C0.Length != 0) foreach (var part in PatternArray(" /C0", f.C0)) yield return part;
            if (f.C1.Length != 0) foreach (var part in PatternArray(" /C1", f.C1)) yield return part;
            yield return new(" /N "); yield return new(null, f.Exponent);
        }
        else
        {
            yield return new(" /Functions [");
            foreach (var child in f.Children) { yield return new(null, ReferenceId: child.Object); yield return new(" 0 R "); }
            yield return new("]");
            foreach (var part in PatternArray(" /Bounds", f.Bounds)) yield return part;
            foreach (var part in PatternArray(" /Encode", f.Encode)) yield return part;
        }
        yield return new(f.Type is 0 or 4 ? " >>\nstream\n" : " >>\nendobj\n");
    }

    private IEnumerable<PatternToken> ShadingHeader(ShadingDefinition s, PdfContentCompression compression)
    {
        yield return new(null, ObjectId: s.Object); yield return new("<< /ShadingType "); yield return new(null, s.Type);
        if (s.ColorSpaceHandle is { } color)
        {
            if (color.Kind <= ColorSpaceKind.Cmyk) yield return new(color.Kind == ColorSpaceKind.Gray ? " /ColorSpace /DeviceGray" : color.Kind == ColorSpaceKind.Rgb ? " /ColorSpace /DeviceRGB" : " /ColorSpace /DeviceCMYK");
            else foreach (var part in PatternReference(" /ColorSpace ", color.Object)) yield return part;
        }
        else yield return new(s.Space == PdfPatternColorSpace.DeviceGray ? " /ColorSpace /DeviceGray" : s.Space == PdfPatternColorSpace.DeviceRgb ? " /ColorSpace /DeviceRGB" : " /ColorSpace /DeviceCMYK");
        foreach (var part in PatternArray(" /BBox", s.Bounds)) yield return part;
        if (s.Background.Length != 0) foreach (var part in PatternArray(" /Background", s.Background)) yield return part;
        yield return new(s.AntiAlias ? " /AntiAlias true" : " /AntiAlias false");
        if (s.Function is { } function) foreach (var part in PatternReference(" /Function ", function.Object)) yield return part;
        if (s.Type <= 3)
        {
            foreach (var part in PatternArray(" /Domain", s.Domain)) yield return part;
            if (s.Type == 1) { foreach (var part in PatternArray(" /Matrix", s.Matrix)) yield return part; }
            else
            {
                foreach (var part in PatternArray(" /Coords", s.Coordinates)) yield return part;
                yield return new(s.ExtendStart ? " /Extend [true " : " /Extend [false "); yield return new(s.ExtendEnd ? "true]" : "false]");
            }
        }
        else
        {
            yield return new(" /BitsPerCoordinate "); yield return new(null, s.BitsCoordinate);
            yield return new(" /BitsPerComponent "); yield return new(null, s.BitsComponent);
            if (s.Type == 5) { yield return new(" /VerticesPerRow "); yield return new(null, s.VerticesPerRow); }
            else { yield return new(" /BitsPerFlag "); yield return new(null, s.BitsFlag); }
            foreach (var part in PatternArray(" /Decode", s.Decode)) yield return part;
            foreach (var part in PatternStreamLength(s.EncodedBytes, compression)) yield return part;
        }
        yield return new(s.Type >= 4 ? " >>\nstream\n" : " >>\nendobj\n");
    }

    private IEnumerable<PatternToken> TilingHeader(PatternDefinition p, PdfContentCompression compression)
    {
        yield return new(null, ObjectId: p.Object); yield return new("<< /Type /Pattern /PatternType "); yield return new(null, p.Shading is null ? 1 : 2);
        foreach (var part in PatternArray(" /Matrix", p.Matrix)) yield return part;
        if (p.Shading is { } shading)
        {
            foreach (var part in PatternReference(" /Shading ", shading.Object)) yield return part;
            if (p.Override is { } state) foreach (var part in PatternReference(" /ExtGState ", state.Object)) yield return part;
            yield return new(" >>\nendobj\n");
        }
        else
        {
            yield return new(" /PaintType "); yield return new(null, (int)p.PaintType);
            yield return new(" /TilingType "); yield return new(null, (int)p.TilingType);
            foreach (var part in PatternArray(" /BBox", p.Bounds)) yield return part;
            yield return new(" /XStep "); yield return new(null, p.XStep); yield return new(" /YStep "); yield return new(null, p.YStep);
            foreach (var part in PatternStreamLength(p.Content?.Bytes ?? 0, compression)) yield return part;
            yield return new(" /Resources ");
        }
    }

    private static int FormatPatternNumber(decimal number, Span<char> output)
    {
        if (!number.TryFormat(output, out var written, "0.############################", System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Numeric resource formatting capacity exceeded.");
        return written;
    }

    private void EmitPatternTokens(IEnumerable<PatternToken> parts, TextFragment emit, Action<long> charge, bool record = false)
    {
        Span<char> number = stackalloc char[32];
        foreach (var part in parts)
        {
            charge(1);
            if (part.Literal is { } text) { charge(text.Length); emit(text); }
            else if (part.ObjectId != 0)
            {
                charge(32); var n = FormatColorPatternObject(number, 0, part.ObjectId, ColorPatternEmissionOrigin(record));
                emit(number[..n]); charge(7); emit(" 0 obj\n");
            }
            else if (part.ReferenceId != 0)
            {
                charge(32); var n = FormatColorPatternReference(number, 0, part.ReferenceId, ColorPatternEmissionOrigin(record));
                emit(number[..n]);
            }
            else { charge(32); var n = FormatPatternNumber(part.Number, number); emit(number[..n]); }
        }
    }

    private async ValueTask WritePatternTokensAsync(BlankAsyncWriter writer, IEnumerable<PatternToken> parts)
    {
        foreach (var part in parts)
        {
            writer.Check(); writer.ChargeGeometry(1);
            if (part.Literal is { } text) await WriteAsyncLiteral(writer, text).ConfigureAwait(false);
            else if (part.ObjectId != 0)
            {
                writer.ChargeGeometry(32);
                var n = FormatColorPatternObject(writer.Characters!, 0, part.ObjectId, writer.BytesWritten);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " 0 obj\n").ConfigureAwait(false);
            }
            else if (part.ReferenceId != 0)
            {
                writer.ChargeGeometry(32);
                var n = FormatColorPatternReference(writer.Characters!, 0, part.ReferenceId, writer.BytesWritten);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
            }
            else
            {
                writer.ChargeGeometry(32); var n = FormatPatternNumber(part.Number, writer.Characters!);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
            }
        }
    }
}
