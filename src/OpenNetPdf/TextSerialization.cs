using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private delegate void TextFragment(ReadOnlySpan<char> fragment);
    private delegate void ByteFragment(ReadOnlySpan<byte> fragment);
    private readonly record struct SavedFont(FontUse Use, int FirstObject);
    private const string CmapStart = "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /AM-Latin-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n95 beginbfchar\n";
    private const string CmapEnd = "endbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n";

    private void EmitTextCommand(VectorCommand command, TextFragment emit, ref long work, string operation = "Save")
    {
        if (command.Paragraph is { } paragraph)
        {
            var charged = work;
            try { foreach (var fragment in ParagraphCommandFragments(paragraph, amount => ChargeContentWork(amount, ref charged, operation))) { ChargeContentWork(fragment.Length, ref charged, operation); emit(fragment); } }
            finally { work = charged; }
            return;
        }
        var run = command.Text!;
        if (run.EditShow is not null)
        { EmitEditedTextCommand(command, emit, ref work, operation); return; }
        if (run.Shaped is not null)
        {
            var charged = work;
            try { EmitShapedTextCommand(command, emit, amount => ChargeContentWork(amount, ref charged, operation)); }
            finally { work = charged; }
            return;
        }
        bool clearScratch=saveEncryption is not null;
        if(clearScratch)ChargeContentWork(512,ref work,operation);
        Span<char> buffer = stackalloc char[256];
        try
        {
        ChargeContentWork(192, ref work, operation);
        var length = Append(buffer, 0, "q\nBT\n/");
        if (run.ResourceKey is { } resourceKey) length = Append(buffer, length, resourceKey);
        else { length = Append(buffer, length, "F"); length = AppendNumber(buffer, length, run.Use.Id); }
        length = Append(buffer, length, " "); length += Scalar(run.Size, buffer[length..]);
        length = Append(buffer, length, " Tf\n1 0 0 1 "); length += Scalar(command.X, buffer[length..]);
        length = Append(buffer, length, " "); length += Scalar(command.Y, buffer[length..]);
        length = Append(buffer, length, " Tm\n<"); emit(buffer[..length]); length = 0;
        for (var i = 0; i < run.Codes.Length; i++)
        {
            ChargeContentWork(1, ref work, operation);
            if (length == buffer.Length) { emit(buffer); length = 0; }
            run.Codes[i].TryFormat(buffer[length..], out var count, run.Use.Font.Metrics!.IsCff ? "X2" : "X4", CultureInfo.InvariantCulture);
            length += count;
        }
        if (length != 0) emit(buffer[..length]);
        emit("> Tj\nET\nQ\n");
        }
        finally{if(clearScratch)System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(buffer));}
    }

    private void EmitFontObjects(SavedFont saved, long[]? offsets, Func<long> position,
        TextFragment emit, ByteFragment raw, Action<long> charge, string operation = "Save")
    {
        if(OptimizationFontAlias(saved))return;
        if (saved.Use.Shaped || saved.Use.Font.Unicode is not null) { EmitUnicodeFontObjects(saved, offsets, position, emit, raw, charge, operation); return; }
        if (saved.Use.Font.Metrics!.IsCff) { EmitCffFontObjects(saved, offsets, position, emit, raw, charge, operation); return; }
        var font = saved.Use.Font; var metrics = font.Metrics!; var first = saved.FirstObject;
        var subset = FindSubset(font); var fontName = subset?.Name ?? metrics.Name;
        var programLength = subset?.Bytes.Length ?? font.Length;
        var cmapLength = CmapStart.Length + 95 * 14 + CmapEnd.Length;
        if (254 > options.MaxContentBytesPerStream || cmapLength > options.MaxContentBytesPerStream)
            throw ContentLimit("MaxContentBytesPerStream", operation);
        bool clearScratch=saveEncryption is not null;
        if(clearScratch)charge(1536);
        Span<char> buffer = stackalloc char[256];
        Span<byte> bytes = stackalloc byte[1024];
        void Text(string text) => emit(text);
        void Number(decimal value)
        {
            Span<char> scalar = stackalloc char[32];
            charge(clearScratch?96:32);
            try{var count = Scalar(value, scalar); emit(scalar[..count]);}
            finally{if(clearScratch)System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(scalar));}
        }
        void Name()
        {
            emit("/");
            if(clearScratch)charge(6);
            Span<char> character = stackalloc char[3];
            try
            {
            for (var i = 0; i < fontName.Length; i++)
            {
                charge(1);
                var c = fontName[i];
                if (c == '#') { character[0] = '#'; character[1] = '2'; character[2] = '3'; emit(character); }
                else { character[0] = c; emit(character[..1]); }
            }
            }
            finally{if(clearScratch)System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(character));}
        }
        void Start(int id)
        {
            EmitLinearizationObjectStart(id, offsets, position, emit, charge);
        }
        void Reference(int id) => EmitLinearizationReference(id, position, emit, charge, record: offsets is not null);
        EncryptedStreamScope? encrypted = null;
        Exception? primary = null;
        try
        {
        Start(first); Text("<< /Type /Font /Subtype /Type0 /BaseFont "); Name();
        Text(" /Encoding /Identity-H /DescendantFonts ["); Reference(first + 1); Text(" 0 R] /ToUnicode "); Reference(first + 5); Text(" 0 R >>\nendobj\n");
        Start(first + 1); Text("<< /Type /Font /Subtype /CIDFontType2 /BaseFont "); Name();
        Text(" /CIDSystemInfo << /Registry "); EmitNavigationText("Adobe", true, emit, charge);
        Text(" /Ordering "); EmitNavigationText("Identity", true, emit, charge);
        Text(" /Supplement 0 >> /FontDescriptor "); Reference(first + 2);
        Text(" 0 R /CIDToGIDMap "); Reference(first + 4); Text(" 0 R /DW 1000 /W [32 [");
        for (var i = 0; i < 95; i++) { charge(1); if (i != 0) Text(" "); Number(metrics.Widths[i]); }
        Text("]] >>\nendobj\n");
        Start(first + 2); Text("<< /Type /FontDescriptor /FontName "); Name(); Text(" /Flags "); Number(metrics.Flags);
        Text(" /FontBBox ["); Number(metrics.XMin); Text(" "); Number(metrics.YMin); Text(" "); Number(metrics.XMax); Text(" "); Number(metrics.YMax);
        Text("] /ItalicAngle "); Number(metrics.ItalicAngle); Text(" /Ascent "); Number(metrics.Ascent); Text(" /Descent "); Number(metrics.Descent);
        Text(" /CapHeight "); Number(metrics.CapHeight); Text(" /StemV "); Number(metrics.StemV); Text(" /FontFile2 "); Reference(first + 3); Text(" 0 R >>\nendobj\n");
            Start(first + 3); Text("<< /Length "); Number(EncryptedStreamLength(programLength)); Text(" /Length1 "); Number(programLength); Text(" >>\nstream\n");
            encrypted = BeginEncryptedStream(programLength, raw);
            ReadOnlySpan<byte> program = subset is null ? font.Program[..font.Length] : subset.Bytes;
            for (var at = 0; at < program.Length; at += 1024)
            {
                var count = Math.Min(1024, program.Length - at);
                charge(count); program.Slice(at, count).CopyTo(bytes);
                if (encrypted is null) raw(bytes[..count]); else encrypted.Write(bytes[..count]);
            }
            encrypted?.Complete(); encrypted?.Dispose(); encrypted = null;
            Text("\nendstream\nendobj\n");
            Start(first + 4); Text("<< /Length "); Number(EncryptedStreamLength(254)); Text(" >>\nstream\n");
            encrypted = BeginEncryptedStream(254, raw);
            charge(254); bytes[..254].Clear();
            for (var i = 0; i < 95; i++)
            {
                charge(1);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.Slice(2 * (i + 32), 2), metrics.Glyphs[i]);
            }
            if (encrypted is null) raw(bytes[..254]); else encrypted.Write(bytes[..254]);
            encrypted?.Complete(); encrypted?.Dispose(); encrypted = null;
            Text("\nendstream\nendobj\n");
            void MapText(ReadOnlySpan<char> fragment)
            {
                Span<byte> mapBytes = stackalloc byte[256];
                charge(256);
                try
                {
                    while (!fragment.IsEmpty)
                    {
                        int length = Math.Min(mapBytes.Length, fragment.Length); charge(length);
                        int count = System.Text.Encoding.ASCII.GetBytes(fragment[..length], mapBytes);
                        if (encrypted is null) raw(mapBytes[..count]); else encrypted.Write(mapBytes[..count]);
                        fragment = fragment[length..];
                    }
                }
                finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(mapBytes); }
            }
            Start(first + 5); Text("<< /Length "); Number(EncryptedStreamLength(cmapLength)); Text(" >>\nstream\n");
            encrypted = BeginEncryptedStream(cmapLength, raw); MapText(CmapStart);
            for (var code = 32; code <= 126; code++)
            {
                charge(1);
                var length = Append(buffer, 0, "<"); code.TryFormat(buffer[length..], out var n, "X4", CultureInfo.InvariantCulture); length += n;
                length = Append(buffer, length, "> <"); code.TryFormat(buffer[length..], out n, "X4", CultureInfo.InvariantCulture); length += n;
                length = Append(buffer, length, ">\n"); MapText(buffer[..length]);
            }
            MapText(CmapEnd); encrypted?.Complete(); encrypted?.Dispose(); encrypted = null;
            Text("\nendstream\nendobj\n");
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try{encrypted?.Dispose(primary);}
            finally
            {
                if(clearScratch)
                {
                    System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                    System.Security.Cryptography.CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(buffer));
                }
            }
        }
    }
}
