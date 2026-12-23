namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed partial class SourceStructureAttributeReader
    {
        private async ValueTask<T?> EnumName<T>(Dictionary dictionary, string key) where T : struct, Enum
        {
            var raw = await Get(dictionary, key).ConfigureAwait(false); if (raw is null) return null;
            if (raw is not Name name) throw Malformed();
            return ParseEnum<T>(owner.StructureName(c, name)) ?? throw Unsupported("I46-structure-attribute-value");
        }
        private T? ParseEnum<T>(string name) where T : struct, Enum
        {
            c.Work(name.Length + 1L); c.Reserve(128);
            return Enum.TryParse<T>(name, false, out var parsed) && Enum.IsDefined(parsed)
                && string.Equals(Enum.GetName(parsed), name, StringComparison.Ordinal) ? parsed : null;
        }
        private async ValueTask<double?> OptionalNumber(Dictionary dictionary, string key, bool nonnegative = false)
        { var raw = await Get(dictionary, key).ConfigureAwait(false); return raw is null ? null : Real(raw, nonnegative); }
        private async ValueTask<long?> PositiveInteger(Dictionary dictionary, string key)
        { var raw = await Get(dictionary, key).ConfigureAwait(false); return raw is null ? null : Integer(raw, true); }
        private async ValueTask<PdfStructureAttributeRgb?> Color(Dictionary dictionary, string key)
        { var raw = await Get(dictionary, key).ConfigureAwait(false); return raw is null ? null : await Rgb(raw).ConfigureAwait(false); }
        private async ValueTask<PdfStructureAttributeRgb> Rgb(Value raw, int relativeDepth = 1)
        {
            AttributeDepth(relativeDepth); var resolved = await Resolve(raw).ConfigureAwait(false);
            if (resolved is not Array { Items.Count: 3 } array) throw Malformed();
            double red = Real(await Resolve(array.Items[0]).ConfigureAwait(false));
            double green = Real(await Resolve(array.Items[1]).ConfigureAwait(false));
            double blue = Real(await Resolve(array.Items[2]).ConfigureAwait(false));
            if (red < 0 || red > 1 || green < 0 || green > 1 || blue < 0 || blue > 1) throw Malformed();
            return new(red, green, blue);
        }
        private async ValueTask<PdfStructureAttributeEdges<PdfStructureAttributeRgb>?> BorderColor(Dictionary dictionary)
        {
            var raw = await Get(dictionary, "BorderColor").ConfigureAwait(false); if (raw is null) return null;
            AttributeDepth(1); c.Reserve(128);
            if (raw is not Array array) throw Malformed();
            if (array.Items.Count == 3) return new(await Rgb(raw).ConfigureAwait(false));
            if (array.Items.Count != 4) throw Malformed();
            var edges = c.Array<PdfStructureAttributeRgb?>(4, 32);
            for (int i = 0; i < 4; i++) {
                var edge = await Resolve(array.Items[i]).ConfigureAwait(false);
                edges[i] = edge is Null ? null : await Rgb(edge, 2).ConfigureAwait(false);
            }
            return new(edges);
        }
        private async ValueTask<PdfStructureAttributeEdges<double>?> NumberEdges(Dictionary dictionary, string key, bool nulls, bool nonnegative)
        {
            var raw = await Get(dictionary, key).ConfigureAwait(false); if (raw is null) return null;
            if (raw is Array) AttributeDepth(1); c.Reserve(128);
            if (raw is Number) return new(Real(raw, nonnegative));
            if (raw is not Array { Items.Count: 4 } array) throw Malformed();
            var edges = c.Array<double?>(4, 16);
            for (int i = 0; i < 4; i++) {
                var edge = await Resolve(array.Items[i]).ConfigureAwait(false);
                edges[i] = edge is Null && nulls ? null : Real(edge, nonnegative);
            }
            return new(edges);
        }
        private async ValueTask<PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle>?> StyleEdges(Dictionary dictionary, string key)
        {
            var raw = await Get(dictionary, key).ConfigureAwait(false); if (raw is null) return null;
            if (raw is Array) AttributeDepth(1); c.Reserve(128);
            PdfStructureAttributeBorderStyle Style(Value value) => value is Name name
                ? ParseEnum<PdfStructureAttributeBorderStyle>(owner.StructureName(c, name)) ?? throw Unsupported("I46-structure-attribute-value") : throw Malformed();
            if (raw is Name) return new(Style(raw));
            if (raw is not Array { Items.Count: 4 } array) throw Malformed();
            var edges = c.Array<PdfStructureAttributeBorderStyle?>(4, 8);
            for (int i = 0; i < 4; i++) {
                var edge = await Resolve(array.Items[i]).ConfigureAwait(false); edges[i] = edge is Null ? null : Style(edge);
            }
            return new(edges);
        }
        private async ValueTask<PdfStructureAttributeRectangle?> Rectangle(Dictionary dictionary)
        {
            var raw = await Get(dictionary, "BBox").ConfigureAwait(false); if (raw is null) return null;
            AttributeDepth(1); if (raw is not Array { Items.Count: 4 } array) throw Malformed();
            return new(Real(await Resolve(array.Items[0]).ConfigureAwait(false)), Real(await Resolve(array.Items[1]).ConfigureAwait(false)),
                Real(await Resolve(array.Items[2]).ConfigureAwait(false)), Real(await Resolve(array.Items[3]).ConfigureAwait(false)));
        }
        private async ValueTask<PdfStructureAttributeDimension?> Dimension(Dictionary dictionary, string key)
        {
            var raw = await Get(dictionary, key).ConfigureAwait(false); if (raw is null) return null; c.Reserve(64);
            if (raw is Number) return new(Real(raw));
            if (raw is not Name name) throw Malformed(); owner.StructureName(c, name);
            if (!owner.Matches(name.Bytes, "Auto")) throw Unsupported("I46-structure-attribute-value"); return new(null);
        }
        private async ValueTask<PdfStructureAttributeLineHeight?> LineHeight(Dictionary dictionary)
        {
            var raw = await Get(dictionary, "LineHeight").ConfigureAwait(false); if (raw is null) return null; c.Reserve(64);
            if (raw is Number) return new(PdfStructureAttributeLineHeightKind.Number, Real(raw));
            if (raw is not Name name) throw Malformed(); string text = owner.StructureName(c, name);
            return text switch { "Normal" => new(PdfStructureAttributeLineHeightKind.Normal), "Auto" => new(PdfStructureAttributeLineHeightKind.Auto),
                _ => throw Unsupported("I46-structure-attribute-value") };
        }
        private async ValueTask<PdfStructureAttributeOrientation?> Orientation(Dictionary dictionary)
        {
            var raw = await Get(dictionary, "GlyphOrientationVertical").ConfigureAwait(false); if (raw is null) return null; c.Reserve(64);
            if (raw is Number) {
                double number = Real(raw);
                if (number < -180 || number > 360 || number % 90 != 0) throw Malformed(); return new((int)number);
            }
            if (raw is not Name name) throw Malformed(); owner.StructureName(c, name);
            if (!owner.Matches(name.Bytes, "Auto")) throw Unsupported("I46-structure-attribute-value"); return new(null);
        }
        private async ValueTask<PdfStructureAttributeNumericSequence?> Sequence(Dictionary dictionary, string key)
        {
            var raw = await Get(dictionary, key).ConfigureAwait(false); if (raw is null) return null; c.Reserve(96);
            if (raw is Number) return new(Real(raw)); if (raw is not Array array) throw Malformed(); AttributeDepth(1);
            var numbers = c.Array<double>(array.Items.Count, sizeof(double));
            for (int i = 0; i < numbers.Length; i++) numbers[i] = Real(await Resolve(array.Items[i]).ConfigureAwait(false));
            return new(numbers);
        }
        private async ValueTask<PdfStructureLayoutAttributesInfo> ReadLayoutInfo(int index, Dictionary dictionary) => new(index) {
            Placement = await EnumName<PdfStructureAttributePlacement>(dictionary, "Placement").ConfigureAwait(false),
            WritingMode = await EnumName<PdfStructureAttributeWritingMode>(dictionary, "WritingMode").ConfigureAwait(false),
            BackgroundColor = await Color(dictionary, "BackgroundColor").ConfigureAwait(false),
            BorderColor = await BorderColor(dictionary).ConfigureAwait(false),
            BorderStyle = await StyleEdges(dictionary, "BorderStyle").ConfigureAwait(false),
            BorderThickness = await NumberEdges(dictionary, "BorderThickness", true, true).ConfigureAwait(false),
            Padding = await NumberEdges(dictionary, "Padding", false, false).ConfigureAwait(false),
            Color = await Color(dictionary, "Color").ConfigureAwait(false),
            SpaceBefore = await OptionalNumber(dictionary, "SpaceBefore").ConfigureAwait(false), SpaceAfter = await OptionalNumber(dictionary, "SpaceAfter").ConfigureAwait(false),
            StartIndent = await OptionalNumber(dictionary, "StartIndent").ConfigureAwait(false), EndIndent = await OptionalNumber(dictionary, "EndIndent").ConfigureAwait(false),
            TextIndent = await OptionalNumber(dictionary, "TextIndent").ConfigureAwait(false),
            TextAlign = await EnumName<PdfStructureAttributeTextAlign>(dictionary, "TextAlign").ConfigureAwait(false),
            BBox = await Rectangle(dictionary).ConfigureAwait(false), Width = await Dimension(dictionary, "Width").ConfigureAwait(false), Height = await Dimension(dictionary, "Height").ConfigureAwait(false),
            BlockAlign = await EnumName<PdfStructureAttributeBlockAlign>(dictionary, "BlockAlign").ConfigureAwait(false),
            InlineAlign = await EnumName<PdfStructureAttributeInlineAlign>(dictionary, "InlineAlign").ConfigureAwait(false),
            TBorderStyle = await StyleEdges(dictionary, "TBorderStyle").ConfigureAwait(false), TPadding = await NumberEdges(dictionary, "TPadding", false, false).ConfigureAwait(false),
            BaselineShift = await OptionalNumber(dictionary, "BaselineShift").ConfigureAwait(false), LineHeight = await LineHeight(dictionary).ConfigureAwait(false),
            TextDecorationColor = await Color(dictionary, "TextDecorationColor").ConfigureAwait(false), TextDecorationThickness = await OptionalNumber(dictionary, "TextDecorationThickness", true).ConfigureAwait(false),
            TextDecorationType = await EnumName<PdfStructureAttributeTextDecoration>(dictionary, "TextDecorationType").ConfigureAwait(false),
            RubyAlign = await EnumName<PdfStructureAttributeRubyAlign>(dictionary, "RubyAlign").ConfigureAwait(false), RubyPosition = await EnumName<PdfStructureAttributeRubyPosition>(dictionary, "RubyPosition").ConfigureAwait(false),
            GlyphOrientationVertical = await Orientation(dictionary).ConfigureAwait(false), ColumnCount = await PositiveInteger(dictionary, "ColumnCount").ConfigureAwait(false),
            ColumnGap = await Sequence(dictionary, "ColumnGap").ConfigureAwait(false), ColumnWidths = await Sequence(dictionary, "ColumnWidths").ConfigureAwait(false)
        };
        private async ValueTask<PdfStructureListAttributesInfo> ReadListInfo(int index, Dictionary dictionary)
        {
            var raw = await Get(dictionary, "ListNumbering").ConfigureAwait(false); if (raw is null) return new(index, null, null);
            if (raw is not Name name) throw Malformed(); string decoded = owner.StructureName(c, name);
            return new(index, decoded, ParseEnum<PdfStructureAttributeListNumbering>(decoded));
        }
        private async ValueTask<PdfStructureTableAttributesInfo> ReadTableInfo(int index, Dictionary dictionary)
        {
            long? rows = await PositiveInteger(dictionary, "RowSpan").ConfigureAwait(false), columns = await PositiveInteger(dictionary, "ColSpan").ConfigureAwait(false);
            var raw = await Get(dictionary, "Headers").ConfigureAwait(false); IReadOnlyList<byte>[]? headers = null;
            if (raw is not null) {
                if (raw is not Array array) throw Malformed(); AttributeDepth(1); headers = c.Array<IReadOnlyList<byte>>(array.Items.Count, IntPtr.Size);
                for (int i = 0; i < headers.Length; i++) {
                    if (await Resolve(array.Items[i]).ConfigureAwait(false) is not Text text) throw Malformed();
                    c.Reserve(64); headers[i] = System.Array.AsReadOnly(owner.StructureBytes(c, text.Bytes));
                }
            }
            var scope = await EnumName<PdfStructureAttributeTableScope>(dictionary, "Scope").ConfigureAwait(false);
            var summary = await Get(dictionary, "Summary").ConfigureAwait(false); string? decodedSummary = null;
            if (summary is not null) { if (summary is not Text text) throw Malformed(); decodedSummary = owner.StructureText(c, text.Bytes); }
            return new(index, rows, columns, headers, scope, decodedSummary);
        }
    }
}
