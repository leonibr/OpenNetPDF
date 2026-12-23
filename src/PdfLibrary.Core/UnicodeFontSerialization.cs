using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct FontObjectFragment(int ObjectId = 0, string? Text = null,
        ReadOnlyMemory<byte> Bytes = default, long? StreamLength = null, bool EndStream = false,
        bool StreamText = false, bool TextString = false, int ReferenceId = 0);

    private IEnumerable<FontObjectFragment> UnicodeFontFragments(SavedFont saved, Action<long> charge, string operation)
    {
        var font = saved.Use.Font; var subset = FindSubset(font, saved.Use.Shaped);
        var admitted = ShapedAdmissionFor(saved.Use, charge); var facts = admitted.Facts; var units = facts.UnitsPerEm;
        var metrics = ShapedMetricsFor(saved.Use, charge);
        var encoding = ShapedEncodingFor(saved.Use, charge); var first = saved.FirstObject;
        var name = subset?.Name ?? metrics.Name; charge(name.Length + 256);
        var pdfName = "/" + name.Replace("#", "#23", StringComparison.Ordinal);
        var program = subset is null ? font.ProgramBytes.AsMemory(0, font.Length) : subset.Bytes.AsMemory();
        var map = encoding.CidToGidMap; var unicode = encoding.ToUnicode;
        if (program.Length > options.MaxContentBytesPerStream || map.Length > options.MaxContentBytesPerStream || unicode.Length > options.MaxContentBytesPerStream)
            throw ContentLimit("MaxContentBytesPerStream", operation);
        string N(decimal value) { charge(64); return decimal.Round(value, 6, MidpointRounding.ToEven).ToString("0.######", CultureInfo.InvariantCulture); }
        yield return new(first);
        yield return new(Text: "<< /Type /Font /Subtype /Type0 /BaseFont " + pdfName + " /Encoding /Identity-H /DescendantFonts [");
        yield return new(ReferenceId: first + 1); yield return new(Text: " 0 R] /ToUnicode ");
        yield return new(ReferenceId: first + 5); yield return new(Text: " 0 R >>\nendobj\n");
        yield return new(first + 1);
        yield return new(Text: "<< /Type /Font /Subtype /CIDFontType2 /BaseFont " + pdfName + " /CIDSystemInfo << /Registry ");
        yield return new(Text: "Adobe", TextString: true);
        yield return new(Text: " /Ordering ");
        yield return new(Text: "Identity", TextString: true);
        yield return new(Text: " /Supplement 0 >> /FontDescriptor "); yield return new(ReferenceId: first + 2);
        yield return new(Text: " 0 R /CIDToGIDMap "); yield return new(ReferenceId: first + 4);
        yield return new(Text: " 0 R /DW 1000 /W [0 [");
        for (var code = 0; code <= encoding.CharacterCodeCount; code++)
        { charge(1); yield return new(Text: (code == 0 ? "" : " ") + N(encoding.NominalWidth((ushort)code))); }
        yield return new(Text: "]] >>\nendobj\n");
        var scale = 1000m / units;
        var bounds = subset?.Bounds;
        yield return new(first + 2);
        yield return new(Text: "<< /Type /FontDescriptor /FontName " + pdfName + " /Flags " + N(metrics.Flags) + " /FontBBox [");
        yield return new(Text: N(bounds is { } b1 ? b1.XMin * scale : metrics.XMin) + " " + N(bounds is { } b2 ? b2.YMin * scale : metrics.YMin) + " " + N(bounds is { } b3 ? b3.XMax * scale : metrics.XMax) + " " + N(bounds is { } b4 ? b4.YMax * scale : metrics.YMax));
        yield return new(Text: "] /ItalicAngle " + N(metrics.ItalicAngle) + " /Ascent " + N(metrics.Ascent) + " /Descent " + N(metrics.Descent) + " /CapHeight " + N(metrics.CapHeight) + " /StemV " + N(metrics.StemV) + " /FontFile2 ");
        yield return new(ReferenceId: first + 3); yield return new(Text: " 0 R >>\nendobj\n");
        yield return new(first + 3); yield return new(Text: "<< /Length " + N(EncryptedStreamLength(program.Length)) + " /Length1 " + N(program.Length) + " >>\nstream\n");
        yield return new(StreamLength: program.Length);
        for (var at = 0; at < program.Length; at += 1024) { var count = Math.Min(1024, program.Length - at); charge(count); yield return new(Bytes: program.Slice(at, count)); }
        yield return new(EndStream: true);
        yield return new(Text: "\nendstream\nendobj\n");
        yield return new(first + 4); yield return new(Text: "<< /Length " + N(EncryptedStreamLength(map.Length)) + " >>\nstream\n");
        yield return new(StreamLength: map.Length);
        for (var at = 0; at < map.Length; at += 1024) { var count = Math.Min(1024, map.Length - at); charge(count); yield return new(Bytes: map.Slice(at, count)); }
        yield return new(EndStream: true);
        yield return new(Text: "\nendstream\nendobj\n");
        yield return new(first + 5); yield return new(Text: "<< /Length " + N(EncryptedStreamLength(unicode.Length)) + " >>\nstream\n");
        yield return new(StreamLength: unicode.Length);
        for (var at = 0; at < unicode.Length; at += 1024) { var count = Math.Min(1024, unicode.Length - at); charge(count); yield return new(Bytes: unicode.Slice(at, count)); }
        yield return new(EndStream: true);
        yield return new(Text: "\nendstream\nendobj\n");
    }

    private void EmitUnicodeFontObjects(SavedFont saved, long[]? offsets, Func<long> position,
        TextFragment emit, ByteFragment raw, Action<long> charge, string operation)
        => EmitFontFragments(UnicodeFontFragments(saved, charge, operation), offsets, position, emit, raw, charge);

    private void EmitFontFragments(IEnumerable<FontObjectFragment> fragments, long[]? offsets, Func<long> position,
        TextFragment emit, ByteFragment raw, Action<long> charge)
    {
        EncryptedStreamScope? stream = null;
        Exception? primary = null;
        try
        {
            foreach (var part in fragments)
            {
                if (part.StreamLength is { } length) stream = BeginEncryptedStream(length, raw);
                else if (part.EndStream) { stream?.Complete(); stream?.Dispose(); stream = null; }
                else if (part.ObjectId != 0) EmitLinearizationObjectStart(part.ObjectId, offsets, position, emit, charge);
                else if (part.ReferenceId != 0) EmitLinearizationReference(part.ReferenceId, position, emit, charge, record: offsets is not null);
                else if (part.TextString) EmitNavigationText(part.Text!, true, emit, charge);
                else if (part.Text is { } text)
                {
                    charge(text.Length);
                    if (part.StreamText && stream is not null) stream.Text(text); else emit(text);
                }
                else if (stream is not null) stream.Write(part.Bytes.Span);
                else raw(part.Bytes.Span);
            }
        }
        catch (Exception error) { primary = error; throw; }
        finally { stream?.Dispose(primary); }
    }

    private async ValueTask WriteAsyncUnicodeFontObjects(BlankAsyncWriter writer, SavedFont saved, long[] offsets, byte[] raw)
    {
        try
        {
            void Charge(long amount) { writer.Check(); ChargeContentWork(amount, ref writer.Work, "SaveAsync"); }
            await WriteAsyncFontFragments(writer, UnicodeFontFragments(saved, Charge, "SaveAsync"), offsets, raw).ConfigureAwait(false);
        }
        finally { writer = null!; saved = default; offsets = null!; raw = null!; }
    }

    private async ValueTask WriteAsyncFontFragments(BlankAsyncWriter writer, IEnumerable<FontObjectFragment> fragments,
        long[] offsets, byte[] raw)
    {
        PdfEncryptionCipher? cipher = null;
        Exception? primary = null;
        try
        {
            foreach (var part in fragments)
            {
                if (part.StreamLength is { } length) cipher = await BeginAsyncFontStream(writer, length).ConfigureAwait(false);
                else if (part.EndStream)
                {
                    if (cipher is not null)
                    {
                        await WriteEncryptedCiphertextAsync(writer, cipher.Finish()).ConfigureAwait(false);
                        cipher.Dispose(); cipher = null;
                    }
                }
                else if (part.ObjectId != 0) await StartAsyncFontObject(writer, offsets, part.ObjectId).ConfigureAwait(false);
                else if (part.ReferenceId != 0) await WriteLinearizationReferenceAsync(writer, part.ReferenceId).ConfigureAwait(false);
                else if (part.TextString) await WriteNavigationTextAsync(part.Text!, true, writer).ConfigureAwait(false);
                else if (part.Text is { } text)
                {
                    for (var at = 0; at < text.Length; at += 256)
                    {
                        int count = Math.Min(256, text.Length - at);
                        if (part.StreamText)
                        {
                            int bytes = PrepareAsyncMap(writer, text.AsSpan(at, count), raw);
                            await WriteAsyncFontStreamBytes(writer, cipher, raw, bytes).ConfigureAwait(false);
                        }
                        else await WritePreparedAsync(writer, PrepareAsyncWrite(writer, text.AsSpan(at, count))).ConfigureAwait(false);
                    }
                }
                else
                {
                    part.Bytes.Span.CopyTo(raw);
                    await WriteAsyncFontStreamBytes(writer, cipher, raw, part.Bytes.Length).ConfigureAwait(false);
                }
            }
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { cipher?.Dispose(primary); }
            finally { cipher = null; fragments = null!; offsets = null!; raw = null!; writer = null!; }
        }
    }
}
