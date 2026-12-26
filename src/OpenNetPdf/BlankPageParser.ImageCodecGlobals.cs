namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private byte[] ReadImageCodecGlobals(Reference reference, long origin, long remainingRaw, long remainingPayload)
    {
        var source = ReadImportObject(reference);
        ValidateImageCodecGlobalsHeader(source.Value, source.Stream, source.Length, origin);
        if (source.Length > remainingRaw) throw budget.Limit("MaxImageEncodedBytes", origin);
        return ReadImageCodecPayload(reference, origin, terminal: false, maximumBytes: remainingPayload);
    }

    private async ValueTask<byte[]> ReadImageCodecGlobalsAsync(Reference reference, long origin, long remainingRaw, long remainingPayload)
    {
        budget.Storage(512, origin);
        try
        {
            var source = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            ValidateImageCodecGlobalsHeader(source.Value, source.Stream, source.Length, origin);
            if (source.Length > remainingRaw) throw budget.Limit("MaxImageEncodedBytes", origin);
            return await ReadImageCodecPayloadAsync(reference, origin, terminal: false, maximumBytes: remainingPayload).ConfigureAwait(false);
        }
        finally { reference = null!; budget.ReleaseStorage(512); }
    }

    private void ValidateImageCodecGlobalsHeader(Value value, bool stream, long length, long origin)
    {
        if (!stream || value is not Dictionary dictionary) throw budget.Malformed(origin);
        foreach (var entry in dictionary.Items)
        {
            budget.Work(1, origin);
            if (!Matches(entry.Key, "Length") && !Matches(entry.Key, "Filter") && !Matches(entry.Key, "DecodeParms"))
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-015", sourceOffset: origin);
        }
        if (length > ImageCodecEncodedLimit) throw budget.Limit("MaxImageEncodedBytes", origin);
    }
}
