namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Detached records only. Integration retains their storage floor with the
    // completed structure owner; no parser/COS handle escapes this acquisition.
    private sealed record SourceStructureElementAttributes(long? Revision,
        PdfStructureAttributeAttachmentsInfo? Attributes, PdfStructureAttributeClassAttachmentsInfo? Classes);
    private sealed record SourceStructureAttributeData(PdfStructureAttributeClassInfo[]? ClassMap,
        SourceStructureElementAttributes[] Elements);

    private PdfException StructureAttributeUnsupported(StructureContext c, string boundary)
    { var error = StructureUnsupported(c.Origin); error.Data["PdfLibrary.UnsupportedBoundary"] = boundary; return error; }

    private async ValueTask<SourceStructureAttributeData> ReadSourceStructureAttributes(SourceStructureData data)
    {
        var c = data.Context; c.Reserve(384);
        var reader = new SourceStructureAttributeReader(this, c);
        var classes = await reader.Classes(data.Root).ConfigureAwait(false);
        var elements = c.Array<SourceStructureElementAttributes>(data.Elements.Count, IntPtr.Size);
        bool hasAttachedAttributes=false;
        for (int i = 0; i < elements.Length; i++) {
            c.Node(); var dictionary = data.Elements[i].Dictionary;
            long? revision = await reader.Revision(dictionary, "R").ConfigureAwait(false);
            var direct = await reader.Attachments(dictionary).ConfigureAwait(false);
            var references = await reader.ClassAttachments(dictionary, classes).ConfigureAwait(false);
            hasAttachedAttributes|=direct is not null||references is not null;
            c.Reserve(96); elements[i] = new(revision, direct, references);
        }
        if(data.HasUnresolvedRole&&hasAttachedAttributes)throw StructureUnsupported(c.Origin);
        c.Reserve(96); return new(classes, elements);
    }

    private sealed partial class SourceStructureAttributeReader(BlankPageParser owner, StructureContext c)
    {
        private readonly System.Collections.Generic.Dictionary<Dictionary, (PdfStructureAttributeObjectInfo Attribute, int RelativeDepth)> objects = new(ReferenceEqualityComparer.Instance);
        private int nextIndex;
        private int objectDepth, maximumObjectDepth;
        private void AttributeDepth(int relative)
        { int actual = checked(objectDepth + relative); c.Depth(actual); maximumObjectDepth = Math.Max(maximumObjectDepth, actual); }

        private PdfException Malformed() => owner.StructureMalformed(c.Origin);
        private PdfException Unsupported(string boundary) => owner.StructureAttributeUnsupported(c, boundary);
        private async ValueTask<Value> Resolve(Value raw)
        {
            c.Node();
            if (raw is Reference reference) {
                var header = c.Asynchronous ? await owner.ReadImportObjectAsync(reference).ConfigureAwait(false) : owner.ReadImportObject(reference);
                if (header.Stream) throw Unsupported("I46-structure-attribute-stream");
                return header.Value;
            }
            return await c.Resolve(raw).ConfigureAwait(false);
        }
        private async ValueTask<Value?> Get(Dictionary dictionary, string key)
        {
            c.Node(); if (!owner.TryGet(dictionary, key, out var raw)) return null;
            var value = await Resolve(raw).ConfigureAwait(false); return value is Null ? null : value;
        }
        internal async ValueTask<long?> Revision(Dictionary dictionary, string key)
        { var value = await Get(dictionary, key).ConfigureAwait(false); return value is null ? null : Integer(value, positive: false); }
        private long Integer(Value value, bool positive)
        { c.Node();if(value is Number {ProfileError.Code:"UnsupportedFeature"})throw Unsupported("I46-structure-attribute-value");return value is Number { Integer: { } number } && number >= (positive ? 1 : 0) ? number : throw Malformed(); }
        private double Real(Value value, bool nonnegative = false)
        {
            c.Node(); if (value is not Number number) throw Malformed();
            // Preserve the existing lexical numeric profile; never turn a
            // failed integer conversion into its fabricated floating fallback.
            double result;
            if(number.ProfileError is not null){
                if(number.SourceToken is not { } token)throw Malformed();c.Work(token.Length);c.Reserve(128);
                if(!double.TryParse(token,System.Globalization.NumberStyles.AllowLeadingSign|System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture,out result))throw Malformed();
            }else result = number.Real;
            if (!double.IsFinite(result) || nonnegative && result < 0) throw Malformed();
            return result;
        }
        private static bool EqualName(StructureContext context, string left, string right)
        {
            context.Work(); if (left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) { context.Work(); if (left[i] != right[i]) return false; }
            return true;
        }
        internal async ValueTask<PdfStructureAttributeClassInfo[]?> Classes(Dictionary root)
        {
            var raw = await Get(root, "ClassMap").ConfigureAwait(false); if (raw is null) return null;
            if (raw is not Dictionary map) throw Malformed(); c.Depth(1);
            c.Reserve(96); var entries = new List<PdfStructureAttributeClassInfo>();
            foreach (var pair in map.Items) {
                var value = await Resolve(pair.Value).ConfigureAwait(false);
                if (value is Null) continue;
                c.Node(); string name = owner.StructureName(c, new Name(pair.Key));
                PdfStructureAttributeObjectInfo[] attributes;
                if (value is Array array) {
                    c.Depth(2); attributes = c.Array<PdfStructureAttributeObjectInfo>(array.Items.Count, IntPtr.Size);
                    for (int i = 0; i < attributes.Length; i++) { c.Node(); attributes[i] = await Object(array.Items[i], 3).ConfigureAwait(false); }
                }
                else { attributes = c.Array<PdfStructureAttributeObjectInfo>(1, IntPtr.Size); attributes[0] = await Object(value, 2).ConfigureAwait(false); }
                c.Reserve(128); c.Add(entries, new(name, value is Array, attributes));
            }
            return c.Freeze(entries);
        }
        internal async ValueTask<PdfStructureAttributeAttachmentsInfo?> Attachments(Dictionary element)
        {
            var value = await Get(element, "A").ConfigureAwait(false); if (value is null) return null;
            c.Reserve(96); var entries = new List<PdfStructureAttributeBindingInfo>();
            if (value is Array array) {
                c.Depth(1);
                for (int i = 0; i < array.Items.Count; i++) {
                    var attribute = await Object(array.Items[i], 2).ConfigureAwait(false); long? revision = null;
                    if (i + 1 < array.Items.Count && await Resolve(array.Items[i + 1]).ConfigureAwait(false) is Number number) {
                        revision = Integer(number, false); i++;
                    }
                    c.Reserve(80); c.Add(entries, new(attribute, revision));
                }
            }
            else { c.Reserve(80); c.Add(entries, new(await Object(value).ConfigureAwait(false), null)); }
            c.Reserve(96); return new(value is Array, c.Freeze(entries));
        }
        internal async ValueTask<PdfStructureAttributeClassAttachmentsInfo?> ClassAttachments(Dictionary element, PdfStructureAttributeClassInfo[]? classes)
        {
            var value = await Get(element, "C").ConfigureAwait(false); if (value is null) return null;
            c.Reserve(96); var entries = new List<PdfStructureAttributeClassBindingInfo>();
            if (value is Array array) {
                c.Depth(1);
                for (int i = 0; i < array.Items.Count; i++) {
                    var name = await Resolve(array.Items[i]).ConfigureAwait(false); long? revision = null;
                    if (i + 1 < array.Items.Count && await Resolve(array.Items[i + 1]).ConfigureAwait(false) is Number number) {
                        revision = Integer(number, false); i++;
                    }
                    Add(name, revision);
                }
            }
            else Add(value, null);
            c.Reserve(96); return new(value is Array, c.Freeze(entries));
            void Add(Value raw, long? revision)
            {
                if (raw is not Name name) throw Malformed(); string decoded = owner.StructureName(c, name);
                if (classes is not null) foreach (var definition in classes) {
                    c.Node(); if (!EqualName(c, decoded, definition.ClassName)) continue;
                    c.Reserve(80); c.Add(entries, new(definition, revision)); return;
                }
                throw Malformed();
            }
        }
        private async ValueTask<PdfStructureAttributeObjectInfo> Object(Value raw, int depth = 1)
        {
            var value = await Resolve(raw).ConfigureAwait(false); if (value is not Dictionary dictionary) throw Malformed();
            c.Depth(depth); c.Node();
            if (objects.TryGetValue(dictionary, out var previous)) { c.Depth(checked(depth + previous.RelativeDepth)); return previous.Attribute; }
            int savedDepth = objectDepth, savedMaximum = maximumObjectDepth; objectDepth = maximumObjectDepth = depth;
            try {
            if (await Get(dictionary, "O").ConfigureAwait(false) is not Name ownerName) throw Malformed();
            string name = owner.StructureName(c, ownerName); int index = nextIndex;
            PdfStructureAttributeOwner attributeOwner = name switch {
                "Layout" => PdfStructureAttributeOwner.Layout, "List" => PdfStructureAttributeOwner.List,
                "Table" => PdfStructureAttributeOwner.Table, _ => throw Unsupported("I46-structure-attribute-owner")
            };
            owner.RequireEdition(4, c.Origin);
            foreach (var pair in dictionary.Items) {
                c.Node(); string key = owner.StructureName(c, new Name(pair.Key)); if (key == "O") continue;
                if (await Resolve(pair.Value).ConfigureAwait(false) is Null) continue;
                if (!Known(attributeOwner, key)) throw Unsupported("I46-structure-attribute-property");
                owner.RequireEdition(Edition(attributeOwner, key), c.Origin);
            }
            c.Reserve(512);
            PdfStructureAttributeObjectInfo result = attributeOwner switch {
                PdfStructureAttributeOwner.Layout => await ReadLayoutInfo(index, dictionary).ConfigureAwait(false),
                PdfStructureAttributeOwner.List => await ReadListInfo(index, dictionary).ConfigureAwait(false),
                _ => await ReadTableInfo(index, dictionary).ConfigureAwait(false)
            };
            c.Reserve(160); objects.Add(dictionary, (result, maximumObjectDepth - depth)); nextIndex = checked(nextIndex + 1); return result;
            }
            finally { objectDepth = savedDepth; maximumObjectDepth = savedMaximum; }
        }
        private static bool Known(PdfStructureAttributeOwner owner, string key) => owner switch {
            PdfStructureAttributeOwner.List => key == "ListNumbering",
            PdfStructureAttributeOwner.Table => key is "RowSpan" or "ColSpan" or "Headers" or "Scope" or "Summary",
            _ => key is "Placement" or "WritingMode" or "BackgroundColor" or "BorderColor" or "BorderStyle" or "BorderThickness" or "Padding" or "Color"
                or "SpaceBefore" or "SpaceAfter" or "StartIndent" or "EndIndent" or "TextIndent" or "TextAlign" or "BBox" or "Width" or "Height"
                or "BlockAlign" or "InlineAlign" or "TBorderStyle" or "TPadding" or "BaselineShift" or "LineHeight" or "TextDecorationColor"
                or "TextDecorationThickness" or "TextDecorationType" or "RubyAlign" or "RubyPosition" or "GlyphOrientationVertical"
                or "ColumnCount" or "ColumnGap" or "ColumnWidths"
        };
        private static int Edition(PdfStructureAttributeOwner owner, string key) => key switch {
            "Summary" when owner == PdfStructureAttributeOwner.Table => 7,
            "ColumnCount" or "ColumnGap" or "ColumnWidths" => 6,
            "BackgroundColor" or "BorderColor" or "BorderStyle" or "BorderThickness" or "Padding" or "Color" or "TBorderStyle" or "TPadding"
                or "TextDecorationColor" or "TextDecorationThickness" or "RubyAlign" or "RubyPosition" or "GlyphOrientationVertical" or "Headers" or "Scope" => 5,
            _ => 4
        };
    }
}
