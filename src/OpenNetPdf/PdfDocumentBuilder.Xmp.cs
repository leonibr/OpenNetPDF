namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private byte[]? xmpPacket;
    private long xmpPacketStorage;
    private int xmpObject;
    private long xmpEncodedBytes, xmpObjectBytes;
    private uint xmpEncodedTrailer;

    public void SetXmpMetadata(ReadOnlyMemory<byte>? packet, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(SetXmpMetadata), cancellationToken, AuthorizationAccess.General);
        byte[]? candidate = null; XmpPacketBudget? validation = null; XmpPacketLimits? limits = null;
        var previousStorage = xmpPacketStorage;
        try
        {
            if (packet is { } supplied)
            {
                RequireCapacity(options.MaxXmpBytes, supplied.Length, "MaxXmpBytes", op.Name);
                candidate = op.Copy(supplied);
                op.Reserve(1024);
                try
                {
                    limits = new XmpPacketLimits { MaxXmpBytes = options.MaxXmpBytes, MaxXmpCharacters = options.MaxXmpCharacters,
                        MaxXmpDepth = options.MaxXmpDepth, MaxXmpNodes = options.MaxXmpNodes, MaxXmpAttributes = options.MaxXmpAttributes };
                    validation = new(limits, op.Charge, op.Check,
                        amount => { if (amount >= 0) op.Reserve(amount); else op.Release(-amount); }, op.Name);
                    XmpPacketData.Validate(candidate, validation);
                }
                finally { validation = null; limits = null; op.Release(1024); }
            }
            op.Commit(); xmpPacket = candidate;
            xmpPacketStorage = candidate is null ? 0 : ImportArrayStorage(candidate.Length, 1);
            liveStorage -= previousStorage;
        }
        finally { candidate = null; validation = null; limits = null; packet = null; }
    }

    private void ReleaseXmpMetadata()
    { xmpPacket = null; xmpPacketStorage = 0; xmpObject = 0; xmpEncodedBytes = xmpObjectBytes = 0; xmpEncodedTrailer = 0; }

    private void EmitCatalogXmpMetadata(TextFragment emit, Action<long> charge)
    {
        if (xmpObject == 0) return;
        Span<char> buffer = stackalloc char[64]; charge(64);
        var length = Append(buffer, 0, " /Metadata "); length = AppendLinearizationObjectReference(buffer, length, xmpObject); emit(buffer[..length]);
    }

    private async ValueTask WriteCatalogXmpMetadataAsync(BlankAsyncWriter writer)
    {
        if (xmpObject == 0) return;
        writer.ChargeGeometry(64);
        var length = Append(writer.Characters!, 0, " /Metadata "); length = AppendLinearizationObjectReference(writer.Characters!, length, xmpObject);
        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
    }
}
