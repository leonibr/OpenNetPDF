namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // These snapshots own only decoded scalar strings/profile bytes. Native copy
    // uses Original; this projection neither normalizes nor changes its graph.
    private sealed class SourceOutputIntent
    {
        internal Value? Original;
        internal Dictionary? Dictionary;
        internal PdfOutputIntentSubtype Subtype;
        internal string Identifier = null!;
        internal string? Condition, Registry, Info;
        internal Reference? ProfileReference;
        internal Dictionary? ProfileDictionary;
        internal SourceColorSpaceDefinition? ProfileAlternate;
        internal IccProfileFacts ProfileFacts;
        internal byte[] ProfileBytes = [];

        internal void Clear()
        {
            Original = null; Dictionary = ProfileDictionary = null;
            Identifier = null!; Condition = Registry = Info = null;
            ProfileReference = null; ProfileAlternate = null; ProfileBytes = [];
        }
    }

    private sealed class SourceOutputIntentList : IDisposable
    {
        private BlankPageParser? owner;
        private long storage;
        internal Value? Original;
        internal SourceOutputIntent[] Items = [];
        internal long EncodedTextBytes, DecodedTextBytes;

        internal SourceOutputIntentList(BlankPageParser owner, long origin)
        {
            owner.budget.Storage(512, origin); this.owner = owner; storage = 512;
        }

        internal void Reserve(long bytes, long origin)
        {
            owner!.budget.Storage(bytes, origin); storage = checked(storage + bytes);
        }

        // The existing stream loader has already charged the returned exact array.
        internal void AdoptProfile(byte[] bytes) => storage = checked(storage + ImageCodecArrayStorage(bytes.Length));

        public void Dispose()
        {
            var parser = owner; if (parser is null) return;
            if (ReferenceEquals(parser.sourceCatalogOutputIntents, this)) parser.sourceCatalogOutputIntents = null;
            foreach (var item in Items)
            { if(item is not null) { parser.RetireSecurityPayload(item.ProfileBytes); item.Clear(); } }
            Items = []; Original = null; owner = null;
            var released = storage; storage = 0;
            parser.budget.ReleaseStorage(released);
        }
    }

    private SourceOutputIntentList ReadSourceOutputIntents(Dictionary catalog, long origin)
        => ReadSourceOutputIntentsCore(catalog, origin, false).GetAwaiter().GetResult();

    private ValueTask<SourceOutputIntentList> ReadSourceOutputIntentsAsync(Dictionary catalog, long origin)
        => ReadSourceOutputIntentsCore(catalog, origin, true);

    private PdfOutputIntentSubtype SourceOutputSubtype(Value value, long origin)
    {
        if (value is not Name name) throw MalformedColor(origin);
        if (Matches(name.Bytes, "GTS_PDFX")) return PdfOutputIntentSubtype.PdfX;
        if (Matches(name.Bytes, "GTS_PDFA1")) return PdfOutputIntentSubtype.PdfA1;
        if (Matches(name.Bytes, "ISO_PDFE1")) return PdfOutputIntentSubtype.PdfE1;
        throw UnsupportedColor(origin);
    }

    private void CompleteSourceOutputIntent(SourceOutputIntent item, long origin)
    {
        bool nonblank = false;
        foreach (var value in item.Identifier)
        { budget.Work(1, origin); if (!char.IsWhiteSpace(value)) nonblank = true; }
        if (!nonblank) throw UnsupportedColor(origin);
        // A registry is never queried or inferred. The selected literal custom
        // designation is known; every other identifier remains opaque data.
        if (string.Equals(item.Identifier, "Custom", StringComparison.Ordinal)
            && (item.Info is null || item.ProfileReference is null)) throw MalformedColor(origin);
    }
}
