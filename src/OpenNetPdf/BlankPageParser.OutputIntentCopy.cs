namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private SourceOutputIntentList? sourceCatalogOutputIntents;

    private void SeedCatalogOutputIntentProfiles()
    {
        if (sourceCatalogOutputIntents is not { } list) return;
        var limit = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorDataBytes;
        foreach (var item in list.Items)
        {
            budget.Work(1);
            if (item.ProfileReference is not { } reference) continue;
            var profile = SourceProfileNode(reference, 0);
            if (profile.Complete) continue;
            if (item.ProfileBytes.LongLength > limit - sourceColorDataBytes) throw budget.Limit("MaxColorDataBytes");
            profile.Facts = item.ProfileFacts; profile.DecodedLength = item.ProfileBytes.LongLength; profile.Complete = true;
            sourceColorDataBytes += item.ProfileBytes.LongLength;
        }
    }

    private CopiedPdfOutputIntent[] CopyCatalogOutputIntents(ImportCopier copier, SourceOutputIntentList list,
        Action<long> retain, Action<long> charge, Action<long> payload)
    {
        if (list.Items.Length == 0) return [];
        retain(ImportCopyArrayStorage(list.Items.Length, IntPtr.Size)); charge(list.Items.Length);
        var result = new CopiedPdfOutputIntent[list.Items.Length];
        for (var i = 0; i < result.Length; i++)
        {
            charge(1); var original = list.Items[i]; retain(256);
            var item = new CopiedPdfOutputIntent { Subtype = original.Subtype, OwnedStorage = 256 };
            result[i] = item;
            item.Identifier = CopyText(original.Identifier)!; item.Condition = CopyText(original.Condition);
            item.Registry = CopyText(original.Registry); item.Info = CopyText(original.Info);
            if (original.ProfileReference is { } profile)
            {
                copier.RecordIccProfilePayload(profile, original.ProfileBytes.LongLength);
                item.Profile = copier.Clone(profile, 0, CopiedPdfStreamKind.IccProfile);
                for (var previous = 0; previous < i; previous++)
                {
                    charge(1);
                    if (list.Items[previous].ProfileReference == profile) { item.ProfileBytes = result[previous].ProfileBytes; break; }
                }
                if (item.ProfileBytes.Length == 0)
                {
                    var bytes = original.ProfileBytes; var storage = ImportCopyArrayStorage(bytes.Length, 1);
                    payload(bytes.Length); retain(storage); item.OwnedStorage += storage;
                    item.ProfileBytes = new byte[bytes.Length];
                    copier.OwnCopiedPlaintext(item.ProfileBytes);
                    for (var at = 0; at < bytes.Length;)
                    {
                        var count = Math.Min(1024, bytes.Length - at); charge(count);
                        bytes.AsSpan(at, count).CopyTo(item.ProfileBytes.AsSpan(at)); at += count;
                    }
                }
            }
            item.Native = copier.Clone(original.Original, 0, CopiedPdfStreamKind.None);
            original.ProfileAlternate = null;
            string? CopyText(string? value)
            {
                if (value is null || value.Length == 0) return value;
                var storage = checked(128L + 2L * value.Length); retain(storage); item.OwnedStorage += storage;
                return string.Create(value.Length, (Value: value, Charge: charge), static (span, state) =>
                {
                    for (var at = 0; at < span.Length;)
                    {
                        var count = Math.Min(1024, span.Length - at); state.Charge(count);
                        state.Value.AsSpan(at, count).CopyTo(span[at..]); at += count;
                    }
                });
            }
        }
        return result;
    }

    private static long ImportCopyArrayStorage(int count, int width) => checked((64L + (long)count * width + 7) & ~7L);
}
