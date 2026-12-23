namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class OutputIntentDefinition
    {
        internal PdfOutputIntentSubtype Subtype;
        internal string Identifier = null!;
        internal string? Condition, Registry, Info;
        internal IccProfileDefinition? Profile;
        internal CopiedPdfValue? Native;
        internal CopiedPdfOutputIntent? CopiedProjection;
        internal CopiedPdfBatch? CopiedBatch;
        internal OutputIntentDefinition? Next;
        internal long OwnedStorage;
    }

    private OutputIntentDefinition? outputIntents, lastOutputIntent;
    private int outputIntentCount;
    private long outputIntentTextBytes, outputIntentDecodedTextBytes;

    public void AddOutputIntent(PdfOutputIntentOptions options, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(AddOutputIntent), cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(options);
        var subtype = options.Subtype; var identifier = options.OutputConditionIdentifier;
        var condition = options.OutputCondition; var registry = options.RegistryName; var info = options.Info;
        var profile = options.Profile;
        if (subtype is < PdfOutputIntentSubtype.PdfX or > PdfOutputIntentSubtype.PdfE1)
            throw new ArgumentOutOfRangeException(nameof(options.Subtype));
        ArgumentNullException.ThrowIfNull(profile, nameof(options.Profile));
        if (!ReferenceEquals(profile.Owner, this) || profile.Identity is not IccProfileDefinition data)
            throw new ArgumentException("Profile belongs to a different builder.", nameof(options.Profile));
        if (!data.Printer || !data.DestinationCapability)
            throw new PdfException("UnsupportedFeature", op.Name, featureId: "PDF-016");
        RequireCapacity(this.options.MaxOutputIntents, (long)outputIntentCount + 1, "MaxOutputIntents", op.Name);
        long encoded = 0, decoded = 0, storage = 256;
        AdmitOutputIntentText(identifier, true, nameof(options.OutputConditionIdentifier), op, ref encoded, ref decoded, ref storage);
        AdmitOutputIntentText(condition, false, nameof(options.OutputCondition), op, ref encoded, ref decoded, ref storage);
        AdmitOutputIntentText(registry, false, nameof(options.RegistryName), op, ref encoded, ref decoded, ref storage);
        AdmitOutputIntentText(info, true, nameof(options.Info), op, ref encoded, ref decoded, ref storage);
        op.Reserve(storage); op.Charge(1);
        OutputIntentDefinition? candidate = null; var published = false;
        try
        {
            candidate = new() { Subtype = subtype, Profile = data, OwnedStorage = storage };
            candidate.Identifier = CopyOutputIntentText(identifier!, op)!;
            candidate.Condition = CopyOutputIntentText(condition, op);
            candidate.Registry = CopyOutputIntentText(registry, op);
            candidate.Info = CopyOutputIntentText(info, op);
            op.Commit();
            if (lastOutputIntent is null) outputIntents = candidate;
            else lastOutputIntent.Next = candidate;
            lastOutputIntent = candidate; outputIntentCount++;
            outputIntentTextBytes += encoded; outputIntentDecodedTextBytes += decoded;
            published = true;
        }
        finally
        {
            if (!published && candidate is not null) DropOutputIntentCandidate(candidate);
            candidate = null;
        }
    }

    private void AdmitOutputIntentText(string? text, bool required, string parameter, PatternOperation op,
        ref long encoded, ref long decoded, ref long storage)
    {
        if (text is null)
        {
            if (required) throw new ArgumentNullException(parameter);
            return;
        }
        var fieldDecoded = checked(2L * text.Length);
        var fieldEncoded = checked(fieldDecoded + 2); // Native UTF-16BE BOM and code units.
        RequireCapacity(options.MaxOutputIntentTextBytes - outputIntentTextBytes - encoded,
            fieldEncoded, "MaxOutputIntentTextBytes", op.Name);
        RequireCapacity(options.MaxOutputIntentTextBytes - outputIntentDecodedTextBytes - decoded,
            fieldDecoded, "MaxOutputIntentTextBytes", op.Name);
        var nonblank = false;
        for (var i = 0; i < text.Length; i++)
        {
            op.Charge(1); var value = text[i];
            nonblank |= !char.IsWhiteSpace(value);
            if (char.IsHighSurrogate(value))
            {
                op.Charge(1);
                if (++i == text.Length || !char.IsLowSurrogate(text[i]))
                    throw new ArgumentException("Text must contain valid Unicode scalars.", parameter);
            }
            else if (char.IsLowSurrogate(value))
                throw new ArgumentException("Text must contain valid Unicode scalars.", parameter);
        }
        if (required && !nonblank) throw new ArgumentException("Text must be nonblank.", parameter);
        encoded += fieldEncoded; decoded += fieldDecoded;
        if (text.Length != 0) storage = checked(storage + 128 + fieldDecoded);
    }

    private static string? CopyOutputIntentText(string? text, PatternOperation op)
    {
        if (text is null || text.Length == 0) return text;
        return string.Create(text.Length, (Text: text, Operation: op), static (destination, state) =>
        {
            for (var at = 0; at < destination.Length;)
            {
                var count = Math.Min(1024, destination.Length - at); state.Operation.Charge(count);
                state.Text.AsSpan(at, count).CopyTo(destination[at..]); at += count;
            }
        });
    }

    private static void DropOutputIntentCandidate(OutputIntentDefinition item)
    {
        item.Identifier = null!; item.Condition = item.Registry = item.Info = null;
        item.Profile = null; item.Native = null; item.CopiedProjection = null; item.CopiedBatch = null; item.Next = null; item.OwnedStorage = 0;
    }
}
