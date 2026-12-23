using System.Text;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public PdfColorSpace AddSeparation(string colorant, PdfColorSpace alternate, PdfFunction tintTransform,
        CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(AddSeparation), cancellationToken, AuthorizationAccess.General);
        var basis = RequireColorSpace(alternate); var tint = RequireFunction(tintTransform);
        ValidateTintBinding(basis, tint, 1, op);
        AdmitColorDefinition(1, op);
        op.Reserve(512 + ImportArrayStorage(1, IntPtr.Size)); op.Charge(1);
        var definition = new ColorSpaceDefinition { Id = colorSpaceCount + 1, Kind = ColorSpaceKind.Separation,
            Components = 1, Alternate = basis, Tint = tint, Colorants = new byte[1][], Depth = Math.Max(basis.Depth, tint.Depth) + 1 };
        var published = false;
        try
        {
            definition.Colorants[0] = ColorantName(colorant, op);
            var length = definition.Colorants[0].Length;
            RequireCapacity(options.MaxColorDataBytes, colorDataBytes + copiedColorDataBytes + length, "MaxColorDataBytes", op.Name);
            var handle = new PdfColorSpace(this, definition); definition.Handle = handle;
            op.Commit(); definition.Next = colorSpaces; colorSpaces = definition; colorSpaceCount++; nonDeviceColorSpaceCount++;
            colorDataBytes += length; published = true; return handle;
        }
        finally { if (!published) DropColorCandidate(definition); }
    }

    private void ValidateTintBinding(ColorSpaceDefinition basis, FunctionDefinition tint, int inputs, PatternOperation op)
    {
        if (basis.Kind > ColorSpaceKind.IccBased) throw new ArgumentException("A tint alternate must be a device or CIE color space.", "alternate");
        if (tint.Shape.Inputs != inputs || tint.Shape.Outputs != basis.Components)
            throw new ArgumentException("Tint function dimensions do not match the color space.", "tintTransform");
        for (var i = 0; i < inputs; i++)
        { op.Charge(1); if (tint.Domain[2 * i] > 0 || tint.Domain[2 * i + 1] < 1) throw new ArgumentException("Tint function domain must cover the unit interval.", "tintTransform"); }
        RequireCapacity(options.MaxColorSpaceDepth, tint.Depth + 1L, "MaxColorSpaceDepth", op.Name);
        op.Charge(1); RequireCapacity(options.MaxColorSpaceDepth, basis.Depth + 1L, "MaxColorSpaceDepth", op.Name);
    }

    public PdfColorSpace AddDeviceN(ReadOnlyMemory<string> colorants, PdfColorSpace alternate,
        PdfFunction tintTransform, PdfDeviceNAttributes? attributes = null, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(AddDeviceN), cancellationToken, AuthorizationAccess.General);
        var basis = RequireColorSpace(alternate); var tint = RequireFunction(tintTransform);
        if (colorants.IsEmpty) throw new ArgumentException("At least one colorant is required.", nameof(colorants));
        AdmitColorDefinition(colorants.Length, op);
        ValidateTintBinding(basis, tint, colorants.Length, op);
        op.Reserve(512 + ImportArrayStorage(colorants.Length, IntPtr.Size)); op.Charge(colorants.Length);
        var definition = new ColorSpaceDefinition { Id = colorSpaceCount + 1, Kind = ColorSpaceKind.DeviceN,
            Components = colorants.Length, Alternate = basis, Tint = tint, Colorants = new byte[colorants.Length][], Depth = Math.Max(basis.Depth, tint.Depth) + 1 };
        var published = false; long data = 0;
        try
        {
            for (var i = 0; i < definition.Colorants.Length; i++)
            {
                var name = colorants.Span[i];
                ArgumentException.ThrowIfNullOrEmpty(name);
                op.Charge(Math.Min(name.Length, 128));
                if (name.Length > 127) throw new ArgumentOutOfRangeException(nameof(colorants));
                var bytes = Encoding.UTF8.GetByteCount(name);
                RequireCapacity(options.MaxColorDataBytes - colorDataBytes - copiedColorDataBytes, data + bytes, "MaxColorDataBytes", op.Name);
                definition.Colorants[i] = ColorantName(name, op); data += bytes;
                if (ColorantIs(definition.Colorants[i], "All", op.Charge)) throw new ArgumentException("All is not a DeviceN colorant.", nameof(colorants));
                for (var j = 0; j < i; j++)
                    if (SameColorantName(definition.Colorants[i], definition.Colorants[j], op.Charge)
                        && !ColorantIs(definition.Colorants[i], "None", op.Charge))
                        throw new ArgumentException("Colorants must be unique except repeated None.", nameof(colorants));
            }
            definition.Attributes = SnapshotDeviceNAttributes(attributes, definition.Colorants, op);
            if (definition.Attributes is { } snapshot)
            {
                RequireCapacity(options.MaxColorSpaceDepth, snapshot.Depth, "MaxColorSpaceDepth", op.Name);
                definition.Depth = Math.Max(definition.Depth, snapshot.Depth);
                data = checked(data + snapshot.DataBytes);
            }
            RequireCapacity(options.MaxColorDataBytes - colorDataBytes - copiedColorDataBytes, data, "MaxColorDataBytes", op.Name);
            var handle = new PdfColorSpace(this, definition); definition.Handle = handle;
            op.Commit(); definition.Next = colorSpaces; colorSpaces = definition; colorSpaceCount++; nonDeviceColorSpaceCount++;
            colorDataBytes += data; published = true; return handle;
        }
        finally { if (!published) DropColorCandidate(definition); }
    }

    private static bool SameColorantName(byte[] first, byte[] second, Action<long> charge)
    {
        charge(1); if (first.Length != second.Length) return false;
        for (var i = 0; i < first.Length; i++) { charge(1); if (first[i] != second[i]) return false; }
        return true;
    }

    private static bool ColorantIs(byte[] name, string text, Action<long> charge)
    {
        charge(1); if (name.Length != text.Length) return false;
        for (var i = 0; i < name.Length; i++) { charge(1); if (name[i] != text[i]) return false; }
        return true;
    }

    private byte[] ColorantName(string name, PatternOperation op)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (name.Length > options.MaxColorantNameBytes) throw ContentLimit("MaxColorantNameBytes", op.Name);
        if (name.Length > 127) throw new ArgumentOutOfRangeException(nameof(name));
        for (var i = 0; i < name.Length; i++)
        {
            op.Charge(1); var value = name[i];
            if (value == 0 || char.IsLowSurrogate(value)) throw new ArgumentException("Colorant names require valid Unicode scalars without NUL.", nameof(name));
            if (char.IsHighSurrogate(value))
            { if (++i == name.Length || !char.IsLowSurrogate(name[i])) throw new ArgumentException("Colorant names require valid Unicode scalars.", nameof(name)); }
        }
        op.Charge(name.Length); var length = Encoding.UTF8.GetByteCount(name);
        RequireCapacity(options.MaxColorantNameBytes, length, "MaxColorantNameBytes", op.Name);
        if (length > 127) throw new ArgumentOutOfRangeException(nameof(name));
        RequireCapacity(options.MaxColorDataBytes, colorDataBytes + copiedColorDataBytes + length, "MaxColorDataBytes", op.Name);
        op.Reserve(ImportArrayStorage(length, 1)); op.Charge(length);
        var bytes = new byte[length]; Encoding.UTF8.GetBytes(name, bytes); return bytes;
    }

    private static int FormatColorantName(byte[] name, Span<char> buffer, int length = 0)
    {
        length = Append(buffer, length, "/");
        foreach (var value in name)
        {
            if (value >= 33 && value <= 126 && value != '(' && value != ')' && value != '<' && value != '>'
                && value != '[' && value != ']' && value != '{' && value != '}' && value != '/' && value != '%' && value != '#') buffer[length++] = (char)value;
            else { buffer[length++] = '#'; buffer[length++] = "0123456789ABCDEF"[value >> 4]; buffer[length++] = "0123456789ABCDEF"[value & 15]; }
        }
        return length;
    }
}
