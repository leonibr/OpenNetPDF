namespace OpenNetPdf;

// Closed standard-property machinery shared by native and destination planners.
// It handles typed metadata only; it neither traverses COS nor acquires resources.
internal static partial class StructureAttributeResolution
{
    internal const int PropertyCount = (int)PdfStructureAttributeProperty.Summary + 1;
    internal static PdfStructureAttributeOwner Owner(PdfStructureAttributeProperty property) => property switch {
        PdfStructureAttributeProperty.ListNumbering => PdfStructureAttributeOwner.List,
        >= PdfStructureAttributeProperty.RowSpan => PdfStructureAttributeOwner.Table,
        _ => PdfStructureAttributeOwner.Layout
    };
    internal static bool Inherits(PdfStructureAttributeProperty property) => property is
        PdfStructureAttributeProperty.WritingMode or PdfStructureAttributeProperty.BorderColor or PdfStructureAttributeProperty.BorderThickness
        or PdfStructureAttributeProperty.Color or PdfStructureAttributeProperty.StartIndent or PdfStructureAttributeProperty.EndIndent
        or PdfStructureAttributeProperty.TextIndent or PdfStructureAttributeProperty.TextAlign or PdfStructureAttributeProperty.BlockAlign
        or PdfStructureAttributeProperty.InlineAlign or PdfStructureAttributeProperty.TBorderStyle or PdfStructureAttributeProperty.TPadding
        or PdfStructureAttributeProperty.LineHeight or PdfStructureAttributeProperty.TextDecorationColor or PdfStructureAttributeProperty.TextDecorationThickness
        or PdfStructureAttributeProperty.RubyAlign or PdfStructureAttributeProperty.RubyPosition or PdfStructureAttributeProperty.GlyphOrientationVertical
        or PdfStructureAttributeProperty.ListNumbering;

    // Caller reserves boxing/temporary storage before calling this closed switch.
    internal static object? Stored(PdfStructureAttributeObjectInfo attributes, PdfStructureAttributeProperty property)
    {
        if (attributes is PdfStructureLayoutAttributesInfo value) return property switch {
            PdfStructureAttributeProperty.Placement => value.Placement, PdfStructureAttributeProperty.WritingMode => value.WritingMode,
            PdfStructureAttributeProperty.BackgroundColor => value.BackgroundColor, PdfStructureAttributeProperty.BorderColor => value.BorderColor,
            PdfStructureAttributeProperty.BorderStyle => value.BorderStyle, PdfStructureAttributeProperty.BorderThickness => value.BorderThickness,
            PdfStructureAttributeProperty.Padding => value.Padding, PdfStructureAttributeProperty.Color => value.Color,
            PdfStructureAttributeProperty.SpaceBefore => value.SpaceBefore, PdfStructureAttributeProperty.SpaceAfter => value.SpaceAfter,
            PdfStructureAttributeProperty.StartIndent => value.StartIndent, PdfStructureAttributeProperty.EndIndent => value.EndIndent,
            PdfStructureAttributeProperty.TextIndent => value.TextIndent, PdfStructureAttributeProperty.TextAlign => value.TextAlign,
            PdfStructureAttributeProperty.BBox => value.BBox, PdfStructureAttributeProperty.Width => value.Width,
            PdfStructureAttributeProperty.Height => value.Height, PdfStructureAttributeProperty.BlockAlign => value.BlockAlign,
            PdfStructureAttributeProperty.InlineAlign => value.InlineAlign, PdfStructureAttributeProperty.TBorderStyle => value.TBorderStyle,
            PdfStructureAttributeProperty.TPadding => value.TPadding, PdfStructureAttributeProperty.BaselineShift => value.BaselineShift,
            PdfStructureAttributeProperty.LineHeight => value.LineHeight, PdfStructureAttributeProperty.TextDecorationColor => value.TextDecorationColor,
            PdfStructureAttributeProperty.TextDecorationThickness => value.TextDecorationThickness, PdfStructureAttributeProperty.TextDecorationType => value.TextDecorationType,
            PdfStructureAttributeProperty.RubyAlign => value.RubyAlign, PdfStructureAttributeProperty.RubyPosition => value.RubyPosition,
            PdfStructureAttributeProperty.GlyphOrientationVertical => value.GlyphOrientationVertical, PdfStructureAttributeProperty.ColumnCount => value.ColumnCount,
            PdfStructureAttributeProperty.ColumnGap => value.ColumnGap, PdfStructureAttributeProperty.ColumnWidths => value.ColumnWidths,
            _ => null
        };
        if (attributes is PdfStructureListAttributesInfo list) return property == PdfStructureAttributeProperty.ListNumbering ? list.ListNumberingName : null;
        if (attributes is PdfStructureTableAttributesInfo table) return property switch {
            PdfStructureAttributeProperty.RowSpan => table.RowSpan, PdfStructureAttributeProperty.ColSpan => table.ColSpan,
            PdfStructureAttributeProperty.Headers => table.Headers, PdfStructureAttributeProperty.Scope => table.Scope,
            PdfStructureAttributeProperty.Summary => table.Summary, _ => null
        };
        throw new InvalidOperationException("Unknown retained structure attribute owner.");
    }

    internal static bool Same(object? left, object? right, Action<long> work)
    {
        work(1); if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null || left.GetType() != right.GetType()) return false;
        if (left is string text && right is string other) {
            if (text.Length != other.Length) return false;
            for (int i = 0; i < text.Length; i++) { work(1); if (text[i] != other[i]) return false; } return true;
        }
        if (left is PdfStructureAttributeEdges<double> numbers && right is PdfStructureAttributeEdges<double> otherNumbers) return Edges(numbers, otherNumbers);
        if (left is PdfStructureAttributeEdges<PdfStructureAttributeRgb> colors && right is PdfStructureAttributeEdges<PdfStructureAttributeRgb> otherColors) return Edges(colors, otherColors);
        if (left is PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle> styles && right is PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle> otherStyles) return Edges(styles, otherStyles);
        if (left is PdfStructureAttributeDimension dimension && right is PdfStructureAttributeDimension otherDimension) return dimension.Number == otherDimension.Number;
        if (left is PdfStructureAttributeLineHeight line && right is PdfStructureAttributeLineHeight otherLine) return line.Kind == otherLine.Kind && line.Number == otherLine.Number;
        if (left is PdfStructureAttributeOrientation orientation && right is PdfStructureAttributeOrientation otherOrientation) return orientation.Angle == otherOrientation.Angle;
        if (left is PdfStructureAttributeNumericSequence sequence && right is PdfStructureAttributeNumericSequence otherSequence) {
            if (sequence.IsArray != otherSequence.IsArray || sequence.Number != otherSequence.Number) return false;
            if (sequence.Values is not { } values) return true;
            if (otherSequence.Values is not { } otherValues || values.Count != otherValues.Count) return false;
            for (int i = 0; i < values.Count; i++) { work(1); if (values[i] != otherValues[i]) return false; } return true;
        }
        if (left is IReadOnlyList<IReadOnlyList<byte>> headers && right is IReadOnlyList<IReadOnlyList<byte>> otherHeaders) {
            if (headers.Count != otherHeaders.Count) return false;
            for (int i = 0; i < headers.Count; i++) {
                work(1); if (headers[i].Count != otherHeaders[i].Count) return false;
                for (int j = 0; j < headers[i].Count; j++) { work(1); if (headers[i][j] != otherHeaders[i][j]) return false; }
            }
            return true;
        }
        // Only closed scalar enums, finite numerics and immutable RGB/rectangle
        // structs can reach this final value equality, never arbitrary metadata.
        return left.Equals(right);
        bool Edges<T>(PdfStructureAttributeEdges<T> first, PdfStructureAttributeEdges<T> second) where T : struct
        {
            if (first.IsUniform != second.IsUniform || first.IsUniformValueUnresolved != second.IsUniformValueUnresolved
                || !EqualityComparer<T?>.Default.Equals(first.UniformValue, second.UniformValue)) return false;
            if (first.Edges is not { } edges) return true;
            if (second.Edges is not { } others || edges.Count != others.Count) return false;
            for (int i = 0; i < edges.Count; i++) { work(1); if (!EqualityComparer<T?>.Default.Equals(edges[i], others[i])
                || (first.UnresolvedEdges?[i] ?? false) != (second.UnresolvedEdges?[i] ?? false)) return false; } return true;
        }
    }

    internal static PdfStructureLayoutAttributesInfo Layout(object?[] values, int? index = null)
    {
        T? Scalar<T>(PdfStructureAttributeProperty key) where T : struct => values[(int)key] is { } value ? (T)value : null;
        T? Reference<T>(PdfStructureAttributeProperty key) where T : class => (T?)values[(int)key];
        return new(index) {
            Placement = Scalar<PdfStructureAttributePlacement>(PdfStructureAttributeProperty.Placement), WritingMode = Scalar<PdfStructureAttributeWritingMode>(PdfStructureAttributeProperty.WritingMode),
            BackgroundColor = Scalar<PdfStructureAttributeRgb>(PdfStructureAttributeProperty.BackgroundColor), BorderColor = Reference<PdfStructureAttributeEdges<PdfStructureAttributeRgb>>(PdfStructureAttributeProperty.BorderColor),
            BorderStyle = Reference<PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle>>(PdfStructureAttributeProperty.BorderStyle), BorderThickness = Reference<PdfStructureAttributeEdges<double>>(PdfStructureAttributeProperty.BorderThickness),
            Padding = Reference<PdfStructureAttributeEdges<double>>(PdfStructureAttributeProperty.Padding), Color = Scalar<PdfStructureAttributeRgb>(PdfStructureAttributeProperty.Color),
            SpaceBefore = Scalar<double>(PdfStructureAttributeProperty.SpaceBefore), SpaceAfter = Scalar<double>(PdfStructureAttributeProperty.SpaceAfter),
            StartIndent = Scalar<double>(PdfStructureAttributeProperty.StartIndent), EndIndent = Scalar<double>(PdfStructureAttributeProperty.EndIndent), TextIndent = Scalar<double>(PdfStructureAttributeProperty.TextIndent),
            TextAlign = Scalar<PdfStructureAttributeTextAlign>(PdfStructureAttributeProperty.TextAlign), BBox = Scalar<PdfStructureAttributeRectangle>(PdfStructureAttributeProperty.BBox),
            Width = Reference<PdfStructureAttributeDimension>(PdfStructureAttributeProperty.Width), Height = Reference<PdfStructureAttributeDimension>(PdfStructureAttributeProperty.Height),
            BlockAlign = Scalar<PdfStructureAttributeBlockAlign>(PdfStructureAttributeProperty.BlockAlign), InlineAlign = Scalar<PdfStructureAttributeInlineAlign>(PdfStructureAttributeProperty.InlineAlign),
            TBorderStyle = Reference<PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle>>(PdfStructureAttributeProperty.TBorderStyle), TPadding = Reference<PdfStructureAttributeEdges<double>>(PdfStructureAttributeProperty.TPadding),
            BaselineShift = Scalar<double>(PdfStructureAttributeProperty.BaselineShift), LineHeight = Reference<PdfStructureAttributeLineHeight>(PdfStructureAttributeProperty.LineHeight),
            TextDecorationColor = Scalar<PdfStructureAttributeRgb>(PdfStructureAttributeProperty.TextDecorationColor), TextDecorationThickness = Scalar<double>(PdfStructureAttributeProperty.TextDecorationThickness),
            TextDecorationType = Scalar<PdfStructureAttributeTextDecoration>(PdfStructureAttributeProperty.TextDecorationType), RubyAlign = Scalar<PdfStructureAttributeRubyAlign>(PdfStructureAttributeProperty.RubyAlign),
            RubyPosition = Scalar<PdfStructureAttributeRubyPosition>(PdfStructureAttributeProperty.RubyPosition), GlyphOrientationVertical = Reference<PdfStructureAttributeOrientation>(PdfStructureAttributeProperty.GlyphOrientationVertical),
            ColumnCount = Scalar<long>(PdfStructureAttributeProperty.ColumnCount), ColumnGap = Reference<PdfStructureAttributeNumericSequence>(PdfStructureAttributeProperty.ColumnGap),
            ColumnWidths = Reference<PdfStructureAttributeNumericSequence>(PdfStructureAttributeProperty.ColumnWidths)
        };
    }
}
