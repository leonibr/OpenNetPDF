namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public PdfColorSpace AddIndexed(PdfColorSpace baseSpace, int highestIndex,
        ReadOnlyMemory<byte> lookup, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(AddIndexed), cancellationToken, AuthorizationAccess.General);
        var basis = RequireColorSpace(baseSpace);
        if (basis.Kind == ColorSpaceKind.Indexed) throw new ArgumentException("Indexed cannot be an Indexed base.", nameof(baseSpace));
        if ((uint)highestIndex > 255) throw new ArgumentOutOfRangeException(nameof(highestIndex));
        var length = checked((highestIndex + 1) * basis.Components);
        if (lookup.Length != length) throw new ArgumentException("Lookup length does not match the palette.", nameof(lookup));
        AdmitColorDefinition(1, op);
        var depth = basis.Depth + 1L; op.Charge(1);
        RequireCapacity(options.MaxColorSpaceDepth, depth, "MaxColorSpaceDepth", op.Name);
        RequireCapacity(options.MaxColorDataBytes, colorDataBytes + copiedColorDataBytes + length, "MaxColorDataBytes", op.Name);
        op.Reserve(512 + ImportArrayStorage(length, 1)); op.Charge(length);
        var definition = new ColorSpaceDefinition { Id = colorSpaceCount + 1, Components = 1,
            Kind = ColorSpaceKind.Indexed, HighestIndex = highestIndex, Alternate = basis, Lookup = new byte[length], Depth = (int)depth };
        var published = false;
        try
        {
            for (var at = 0; at < length; at += 1024)
            { var count = Math.Min(1024, length - at); op.Charge(count); lookup.Span.Slice(at, count).CopyTo(definition.Lookup.AsSpan(at, count)); }
            var handle = new PdfColorSpace(this, definition); definition.Handle = handle;
            op.Commit(); definition.Next = colorSpaces; colorSpaces = definition; colorSpaceCount++; nonDeviceColorSpaceCount++;
            colorDataBytes += length; published = true; return handle;
        }
        finally { if (!published) DropColorCandidate(definition); }
    }
}
