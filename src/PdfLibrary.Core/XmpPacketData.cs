using System.Text;
using System.Xml;

namespace PdfLibrary;

// Syntax/envelope admission only. Never interprets an RDF property, follows a URI,
// normalizes bytes, or retains the borrowed packet after Validate returns.
internal static partial class XmpPacketData
{
    private const string RdfNamespace = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private const string MetaNamespace = "adobe:ns:meta/";

    internal static void Validate(ReadOnlyMemory<byte> packet, XmpPacketBudget budget)
    {
        budget.Check();
        if (packet.Length > budget.Limits.MaxXmpBytes) throw budget.Limit("MaxXmpBytes");
        if (packet.IsEmpty) throw budget.Malformed();
        // Strict decoder state and the fixed stack/value-chunk buffers are charged
        // before constructing anything which can allocate from hostile input.
        const long preflightStorage = 2048;
        budget.Reserve(preflightStorage);
        try
        {
            var (encoding, markup, hasBom) = Preflight(packet.Span, budget);
            // .NET 10 XmlTextReaderImpl owns byte/char buffers (including growth
            // overlap), StringBuilder/value strings, NodeData and duplicate-attr
            // arrays; XmlNamespaceManager owns scope/declaration arrays and maps.
            // With DTDs disabled, raw packet characters bound text and atomized
            // names; '<' and '=' bound element/attribute allocations even BEFORE
            // the reader exposes a node. This conservative envelope additionally
            // covers our bounded NameTable entries and bucket array. It is not a
            // measured footprint and must remain charged until all aliases die.
            var parserStorage = checked(65_536L + 32L * packet.Length + 512L * markup);
            budget.Reserve(parserStorage);
            try { Parse(packet, encoding, hasBom, budget); }
            finally { budget.Release(parserStorage); }
        }
        catch (DecoderFallbackException) { throw budget.Malformed(); }
        catch (XmlException) { throw budget.Malformed(); }
        finally { budget.Release(preflightStorage); }
    }

    private enum PacketEncoding { Utf8, Utf16LittleEndian, Utf16BigEndian }

    private static (PacketEncoding Encoding, long Markup, bool HasBom) Preflight(ReadOnlySpan<byte> bytes, XmpPacketBudget budget)
    {
        var kind = PacketEncoding.Utf8;
        var offset = 0;
        if (bytes.Length >= 4 && (bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 254 && bytes[3] == 255
            || bytes[0] == 255 && bytes[1] == 254 && bytes[2] == 0 && bytes[3] == 0
            || bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 60
            || bytes[0] == 60 && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0))
            throw budget.Unsupported();
        if (bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191) offset = 3;
        else if (bytes.Length >= 2 && bytes[0] == 255 && bytes[1] == 254)
        { kind = PacketEncoding.Utf16LittleEndian; offset = 2; }
        else if (bytes.Length >= 2 && bytes[0] == 254 && bytes[1] == 255)
        { kind = PacketEncoding.Utf16BigEndian; offset = 2; }
        else if (bytes.Length >= 2 && bytes[0] == 60 && bytes[1] == 0) kind = PacketEncoding.Utf16LittleEndian;
        else if (bytes.Length >= 2 && bytes[0] == 0 && bytes[1] == 60) kind = PacketEncoding.Utf16BigEndian;
        var hasBom = offset != 0;
        var encoding = StrictEncoding(kind);
        var decoder = encoding.GetDecoder();
        Span<char> decoded = stackalloc char[256];
        long characters = 0, markup = 0;
        var complete = false;
        while (!complete)
        {
            var count = Math.Min(256, bytes.Length - offset);
            var flush = offset + count == bytes.Length;
            budget.Check();
            decoder.Convert(bytes.Slice(offset, count), decoded, flush,
                out var consumed, out var written, out var converted);
            budget.Work(consumed + written);
            offset += consumed;
            if (written > budget.Limits.MaxXmpCharacters - characters) throw budget.Limit("MaxXmpCharacters");
            characters += written;
            for (var i = 0; i < written; i++) if (decoded[i] is '<' or '=') markup++;
            complete = flush && converted;
        }
        return (kind, markup, hasBom);
    }

    private static Encoding StrictEncoding(PacketEncoding kind) => kind switch
    {
        PacketEncoding.Utf16LittleEndian => new UnicodeEncoding(false, true, true),
        PacketEncoding.Utf16BigEndian => new UnicodeEncoding(true, true, true),
        _ => new UTF8Encoding(true, true)
    };

    private static void Parse(ReadOnlyMemory<byte> packet, PacketEncoding encoding, bool hasBom, XmpPacketBudget budget)
    {
        using var names = new PacketNames(budget);
        using var stream = new PacketStream(packet, budget);
        // Text input prevents XmlReader from switching to a declaration-selected
        // code page. The explicitly selected strict decoder consumes only its own
        // matching BOM; declaration consistency is checked below, not ignored.
        using var text = new StreamReader(stream, StrictEncoding(encoding),
            detectEncodingFromByteOrderMarks: false, bufferSize: 128, leaveOpen: true);
        using var boundedText = new PacketText(text, budget);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
            ValidationType = ValidationType.None, ConformanceLevel = ConformanceLevel.Document,
            CheckCharacters = true, CloseInput = false,
            IgnoreComments = false, IgnoreProcessingInstructions = false, IgnoreWhitespace = false,
            MaxCharactersInDocument = budget.Limits.MaxXmpCharacters,
            MaxCharactersFromEntities = budget.Limits.MaxXmpCharacters, NameTable = names
        };
        using var reader = XmlReader.Create(boundedText, settings);
        var wrapped = false; var root = false; var graphs = 0; var declaredEncoding = false;
        long nodes = 0, attributes = 0, characters = 0;
        var chunk = new char[256];
        while (reader.Read())
        {
            budget.Work();
            Node();
            // Root element is level one; its text/attributes do not introduce
            // another element nesting level.
            if (reader.Depth > budget.Limits.MaxXmpDepth
                || reader.NodeType == XmlNodeType.Element && reader.Depth >= budget.Limits.MaxXmpDepth)
                throw budget.Limit("MaxXmpDepth");
            if (reader.NodeType == XmlNodeType.Element)
            {
                if (!root)
                {
                    root = true;
                    wrapped = reader.LocalName == "xmpmeta" && reader.NamespaceURI == MetaNamespace;
                    if (!wrapped && !Rdf()) throw budget.Malformed();
                }
                else if (wrapped && reader.Depth == 1 && !Rdf()) throw budget.Malformed();
                if (Rdf())
                {
                    if (++graphs != 1 || reader.Depth != (wrapped ? 1 : 0)) throw budget.Malformed();
                }
                Name(reader.LocalName); Name(reader.Prefix);
                var count = reader.AttributeCount;
                if (count > budget.Limits.MaxXmpAttributes - attributes) throw budget.Limit("MaxXmpAttributes");
                attributes += count;
                for (var i = 0; i < count; i++)
                {
                    budget.Work(); Node(); reader.MoveToAttribute(i);
                    Name(reader.LocalName); Name(reader.Prefix); Value();
                }
                reader.MoveToElement();
            }
            else if (reader.NodeType == XmlNodeType.XmlDeclaration)
            {
                var declared = reader.GetAttribute("encoding");
                if (declared is not null)
                {
                    declaredEncoding = true;
                    var utf8 = declared.Equals("utf-8", StringComparison.OrdinalIgnoreCase);
                    var utf16 = declared.Equals("utf-16", StringComparison.OrdinalIgnoreCase);
                    var little = declared.Equals("utf-16le", StringComparison.OrdinalIgnoreCase);
                    var big = declared.Equals("utf-16be", StringComparison.OrdinalIgnoreCase);
                    if (!utf8 && !utf16 && !little && !big) throw budget.Unsupported();
                    if (encoding == PacketEncoding.Utf8 ? !utf8
                        : encoding == PacketEncoding.Utf16LittleEndian ? !utf16 && !little : !utf16 && !big)
                        throw budget.Malformed();
                    if (utf16 && !hasBom) throw budget.Malformed();
                }
                Value();
            }
            else if (reader.NodeType is XmlNodeType.DocumentType or XmlNodeType.EntityReference)
                throw budget.Malformed();
            else if (reader.NodeType != XmlNodeType.EndElement)
            {
                Name(reader.Name);
                var wrapperText = wrapped && reader.Depth == 1 && reader.NodeType is
                    XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace;
                Value(wrapperText);
            }
        }
        if (!root || graphs != 1 || encoding != PacketEncoding.Utf8 && !hasBom && !declaredEncoding)
            throw budget.Malformed();
        budget.Check();

        bool Rdf() => reader.LocalName == "RDF" && reader.NamespaceURI == RdfNamespace;
        void Node()
        {
            if (nodes >= budget.Limits.MaxXmpNodes) throw budget.Limit("MaxXmpNodes");
            nodes++;
        }
        void Name(string name)
        {
            if (name.Length > budget.Limits.MaxXmpCharacters - characters) throw budget.Limit("MaxXmpCharacters");
            characters += name.Length; budget.Work(name.Length);
        }
        void Value(bool whitespaceOnly = false)
        {
            if (!reader.HasValue) return;
            if (!reader.CanReadValueChunk || reader.NodeType is not (XmlNodeType.Attribute
                or XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace))
            {
                var value = reader.Value;
                Name(value);
                if (whitespaceOnly) Whitespace(value.AsSpan());
                return;
            }
            int read;
            while ((read = reader.ReadValueChunk(chunk, 0, chunk.Length)) != 0)
            {
                if (read > budget.Limits.MaxXmpCharacters - characters) throw budget.Limit("MaxXmpCharacters");
                characters += read; budget.Work(read);
                if (whitespaceOnly) Whitespace(chunk.AsSpan(0, read));
            }
        }
        void Whitespace(ReadOnlySpan<char> value)
        {
            foreach (var c in value) if (c is not (' ' or '\t' or '\r' or '\n')) throw budget.Malformed();
        }
    }
}
