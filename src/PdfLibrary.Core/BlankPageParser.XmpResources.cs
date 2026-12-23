namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // A nonnull result owns exactly ImageCodecArrayStorage(result.Length) on
    // budget. The caller transfers that lease or clears the result before refund.
    private byte[]? ReadSourceXmpMetadata(Dictionary catalog, long origin)
        => ReadSourceXmpMetadataCore(catalog, origin, false).GetAwaiter().GetResult();

    private ValueTask<byte[]?> ReadSourceXmpMetadataAsync(Dictionary catalog, long origin)
        => ReadSourceXmpMetadataCore(catalog, origin, true);

    private async ValueTask<byte[]?> ReadSourceXmpMetadataCore(
        Dictionary catalog, long origin, bool asynchronous)
    {
        // Includes continuation, limit records, delegates and validation budget.
        budget.Storage(2048, origin);
        byte[]? packet = null;
        Dictionary? dictionary = null;
        Reference? reference = null;
        NavigationResourceLimits? limits = null;
        XmpPacketBudget? validation = null;
        long held = 0;
        try
        {
            budget.Check(origin);
            if (!TryGet(catalog, "Metadata", out var raw) || raw is Null) return null;
            if (raw is not Reference selected) throw XmpSourceMalformed(origin);
            reference = selected;
            var header = asynchronous
                ? await ReadImportObjectAsync(reference).ConfigureAwait(false)
                : ReadImportObject(reference);
            if (!header.Stream && header.Value is Null) return null;
            if (!header.Stream || header.Value is not Dictionary metadata)
                throw XmpSourceMalformed(origin);
            dictionary = metadata;
            RequireEdition(4, origin);
            foreach (var entry in dictionary.Items)
            {
                budget.Work(1, origin);
                if (Matches(entry.Key, "Type") || Matches(entry.Key, "Subtype")
                    || Matches(entry.Key, "Length") || Matches(entry.Key, "Filter")
                    || Matches(entry.Key, "DecodeParms") || Matches(entry.Key, "DL")) continue;
                // Never follow an external stream locator or silently discard
                // a meaningful field outside the selected metadata contract.
                if (await Resolve(entry.Value).ConfigureAwait(false) is not Null)
                    throw new PdfException("UnsupportedFeature", budget.OperationName,
                        featureId: "PDF-022", sourceOffset: origin);
            }
            if (!TryGet(dictionary, "Type", out var type)
                || await Resolve(type).ConfigureAwait(false) is not Name typeName
                || !Matches(typeName.Bytes, "Metadata")) throw XmpSourceMalformed(origin);
            if (!TryGet(dictionary, "Subtype", out var subtype)
                || await Resolve(subtype).ConfigureAwait(false) is not Name subtypeName
                || !Matches(subtypeName.Bytes, "XML")) throw XmpSourceMalformed(origin);

            limits = NavigationResourceLimits.From(budget.Limits, budget.ImportNavigationLimits);
            packet = asynchronous
                ? await ReadImageCodecPayloadAsync(reference, origin, terminal: false,
                    maximumBytes: limits.MaxXmpBytes, useImageLimit: false,
                    limitName: "MaxXmpBytes").ConfigureAwait(false)
                : ReadImageCodecPayload(reference, origin, terminal: false,
                    maximumBytes: limits.MaxXmpBytes, useImageLimit: false,
                    limitName: "MaxXmpBytes");
            held = ImageCodecArrayStorage(packet.Length);
            validation = new XmpPacketBudget(new XmpPacketLimits
            {
                MaxXmpBytes = limits.MaxXmpBytes,
                MaxXmpCharacters = limits.MaxXmpCharacters,
                MaxXmpDepth = limits.MaxXmpDepth,
                MaxXmpNodes = limits.MaxXmpNodes,
                MaxXmpAttributes = limits.MaxXmpAttributes
            }, amount => budget.Work(amount, origin), () => budget.Check(origin),
                amount =>
                {
                    if (amount >= 0) budget.Storage(amount, origin);
                    else budget.ReleaseStorage(-amount);
                }, budget.OperationName, origin);
            XmpPacketData.Validate(packet, validation);
            budget.Check(origin);
            var result = packet;
            packet = null; held = 0;
            return result;
        }
        catch (PdfException error) when (error.FeatureId is not ("PDF-022" or "PDF-050")
            && error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            throw new PdfException(error.Code, budget.OperationName,
                featureId: "PDF-022", sourceOffset: origin);
        }
        finally
        {
            RetireSecurityPayload(packet); packet = null; dictionary = null; reference = null; catalog = null!;
            validation = null; limits = null;
            budget.ReleaseStorage(held + 2048);
        }

        ValueTask<Value> Resolve(Value value) => asynchronous
            ? PatternResolveAsync(value) : ValueTask.FromResult(PatternResolve(value));
    }

    private PdfException XmpSourceMalformed(long origin)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-022", sourceOffset: origin);
}
