namespace OpenNetPdf;

internal sealed record StructureAttributeNodeInput(int Parent, int Depth, string ResolvedRole, long? Revision,
    PdfStructureAttributeAttachmentsInfo? Attributes, PdfStructureAttributeClassAttachmentsInfo? Classes);

internal sealed class StructureAttributeResolvedInfo(object?[] values, PdfStructureLayoutAttributesInfo layout,
    PdfStructureListAttributesInfo list, PdfStructureTableAttributesInfo table, PdfStructureAttributeResolutionInfo[] resolutions, bool hasInherited,
    PdfStructureAttributeEdges<double>? selectedBorderThickness)
{
    internal readonly object?[] Values = values;
    // Inheritance consumes the selected declaration, before this element's
    // local None/Hidden/null-edge computation. All edge values are immutable.
    internal readonly PdfStructureAttributeEdges<double>? SelectedBorderThickness = selectedBorderThickness;
    internal readonly PdfStructureLayoutAttributesInfo Layout = layout;
    internal readonly PdfStructureListAttributesInfo List = list;
    internal readonly PdfStructureTableAttributesInfo Table = table;
    internal readonly PdfStructureAttributeResolutionInfo[] Resolutions = resolutions;
    internal readonly bool HasSpecifiedInherited = hasInherited;
    // Planner-only immutable sharing token, fixed before the result escapes.
    internal object? InheritanceIdentity;
}

internal static partial class StructureAttributeResolution
{
    // Every callback belongs to the surrounding source/builder operation. No
    // public owner reentry, source callback or lazy materialization is retained.
    internal static StructureAttributeResolvedInfo[] Resolve(StructureAttributeNodeInput[] nodes,
        Action<long> reserve, Action<long> work, Action<int> chargeNodes, Action<int> depth,
        Func<string, Exception> unsupported, Func<string, Exception> limit)
    {
        T[] Array<T>(int count, int size) {
            if (count < 0 || count > System.Array.MaxLength) throw limit("MaxAccountedStorageBytes");
            chargeNodes(count); reserve(checked(96L + (long)count * size)); work(count); return new T[count];
        }
        var result = Array<StructureAttributeResolvedInfo>(nodes.Length, IntPtr.Size);
        if (nodes.Length == 0) return result;
        var defaults = Array<StructureAttributeResolvedInfo?>(4, IntPtr.Size);
        reserve(256); var inheritedDefaults = new Dictionary<(object Identity, int Profile), StructureAttributeResolvedInfo>();
        reserve(96); var unspecifiedThickness = new PdfStructureAttributeEdges<double>(null, true);
        var unspecifiedOrigins = Array<PdfStructureAttributeOriginInfo>(1, IntPtr.Size);
        reserve(96); unspecifiedOrigins[0] = new(PdfStructureAttributeOrigin.Unspecified, null, null, null, null);
        var unspecifiedThicknessResolution = Resolution(PdfStructureAttributeProperty.BorderThickness, unspecifiedOrigins, null);
        for (int index = 0; index < nodes.Length; index++) {
            work(1); var input = nodes[index]; depth(input.Depth);
            if (input.Parent >= index || input.Parent < -1) throw new InvalidOperationException("Invalid retained structure attribute parent order.");
            var parent = input.Parent < 0 ? null : result[input.Parent];
            int profile = input.ResolvedRole switch { "TH" or "TD" => 1, "Figure" or "Formula" or "Form" or "Table" => 2, "Art" or "Sect" or "Div" => 3, _ => 0 };
            var baseline = defaults[profile] ??= Default(profile);
            bool attached = input.Attributes?.Entries.Count > 0 || input.Classes?.Entries.Count > 0;
            if (!attached && parent?.HasSpecifiedInherited != true) { result[index] = baseline; continue; }
            object? inheritanceIdentity = !attached && parent is not null ? parent.InheritanceIdentity ?? parent : null;
            if (inheritanceIdentity is not null) {
                work(1); if (inheritedDefaults.TryGetValue((inheritanceIdentity, profile), out var cached)) { result[index] = cached; continue; }
            }
            var values = Array<object?>(PropertyCount, IntPtr.Size);
            var resolutions = Array<PdfStructureAttributeResolutionInfo>(PropertyCount, IntPtr.Size);
            var specified = Array<bool>(PropertyCount, sizeof(bool));
            for (int slot = 0; slot < PropertyCount; slot++) {
                chargeNodes(1); var property = (PdfStructureAttributeProperty)slot;
                values[slot] = baseline.Values[slot]; resolutions[slot] = baseline.Resolutions[slot];
                if (property == PdfStructureAttributeProperty.BorderThickness) { values[slot] = unspecifiedThickness; resolutions[slot] = unspecifiedThicknessResolution; }
                reserve(96); var origins = new List<PdfStructureAttributeOriginInfo>(); object? chosen = null;
                if (input.Attributes is { } direct) foreach (var binding in direct.Entries) {
                    work(1); Select(binding.AttributeObject, binding.Revision, null, PdfStructureAttributeOrigin.Direct);
                }
                if (chosen is null && input.Classes is { } classes) foreach (var binding in classes.Entries)
                    foreach (var attribute in binding.Class.AttributeObjects) {
                        work(1); Select(attribute, binding.Revision, binding.ClassName, PdfStructureAttributeOrigin.Class);
                    }
                if (chosen is not null) {
                    values[slot] = chosen; specified[slot] = true;
                    bool? applicable = Applicability(input.ResolvedRole, property);
                    if (applicable == false && !Inherits(property)) throw unsupported("I46-structure-attribute-applicability");
                    resolutions[slot] = Resolution(property, Freeze(origins), applicable);
                }
                else if (parent is not null && Inherits(property) && IsSpecified(parent.Resolutions[slot], work)) {
                    values[slot] = property == PdfStructureAttributeProperty.BorderThickness
                        ? parent.SelectedBorderThickness : parent.Values[slot]; specified[slot] = true;
                    var inherited = Array<PdfStructureAttributeOriginInfo>(parent.Resolutions[slot].Origins.Count, IntPtr.Size);
                    for (int at = 0; at < inherited.Length; at++) {
                        chargeNodes(1); var origin = parent.Resolutions[slot].Origins[at]; reserve(96);
                        inherited[at] = new(PdfStructureAttributeOrigin.Inherited, origin.ElementIndex, origin.AttributeObjectIndex, origin.ClassName, origin.RevisionIsCurrent);
                    }
                    resolutions[slot] = Resolution(property, inherited, Applicability(input.ResolvedRole, property));
                }
                void Select(PdfStructureAttributeObjectInfo attribute, long? revision, string? className, PdfStructureAttributeOrigin kind) {
                    if (attribute.Owner != Owner(property)) return;
                    reserve(64); object? value = Stored(attribute, property); if (value is null) return;
                    if (chosen is not null && !Same(chosen, value, work)) throw unsupported("I46-structure-attribute-precedence");
                    chosen = value; chargeNodes(1); reserve(96);
                    if (origins.Count == origins.Capacity) {
                        int capacity = (int)Math.Min(System.Array.MaxLength, Math.Max(4L, 2L * origins.Capacity));
                        if (capacity <= origins.Count) throw limit("MaxAccountedStorageBytes");
                        reserve(checked(64L + (long)capacity * IntPtr.Size)); origins.Capacity = capacity;
                    }
                    origins.Add(new(kind, index, attribute.Index, className, (revision ?? 0) == (input.Revision ?? 0)));
                }
            }
            if (input.ResolvedRole is "TH" or "TD") {
                Fallback(PdfStructureAttributeProperty.BorderStyle, PdfStructureAttributeProperty.TBorderStyle);
                Fallback(PdfStructureAttributeProperty.Padding, PdfStructureAttributeProperty.TPadding);
            }
            bool hasInherited = false;
            for (int slot = 0; slot < PropertyCount; slot++) { work(1); if (Inherits((PdfStructureAttributeProperty)slot) && IsSpecified(resolutions[slot], work)) hasInherited = true; }
            result[index] = Build(values, resolutions, hasInherited);
            if (inheritanceIdentity is not null) {
                result[index].InheritanceIdentity = inheritanceIdentity; reserve(192); work(1);
                inheritedDefaults.Add((inheritanceIdentity, profile), result[index]);
            }
            void Fallback(PdfStructureAttributeProperty target, PdfStructureAttributeProperty fallback) {
                work(1); if (specified[(int)target] || !specified[(int)fallback]) return;
                values[(int)target] = values[(int)fallback]; specified[(int)target] = true;
                var existing = resolutions[(int)fallback];
                resolutions[(int)target] = Resolution(target, CopyOrigins(existing.Origins), existing.Applicable);
            }
        }
        return result;

        PdfStructureAttributeOriginInfo[] CopyOrigins(IReadOnlyList<PdfStructureAttributeOriginInfo> source) {
            var copy = Array<PdfStructureAttributeOriginInfo>(source.Count, IntPtr.Size);
            for (int i = 0; i < copy.Length; i++) { work(1); copy[i] = source[i]; } return copy;
        }
        PdfStructureAttributeOriginInfo[] Freeze(List<PdfStructureAttributeOriginInfo> source) => CopyOrigins(source);
        PdfStructureAttributeResolutionInfo Resolution(PdfStructureAttributeProperty property, PdfStructureAttributeOriginInfo[] origins, bool? applicable) {
            chargeNodes(1); reserve(128); return new(property, Owner(property), origins, applicable);
        }
        StructureAttributeResolvedInfo Build(object?[] values, PdfStructureAttributeResolutionInfo[] resolutions, bool hasInherited) {
            chargeNodes(1); reserve(16);
            var selectedThickness = (PdfStructureAttributeEdges<double>?)values[(int)PdfStructureAttributeProperty.BorderThickness];
            ComputeThickness(values);
            reserve(1280); string name = (string?)values[(int)PdfStructureAttributeProperty.ListNumbering] ?? "None";
            work(name.Length); reserve(128);
            PdfStructureAttributeListNumbering? recognized = Enum.TryParse<PdfStructureAttributeListNumbering>(name, false, out var number)
                && Enum.IsDefined(number) && string.Equals(Enum.GetName(number), name, StringComparison.Ordinal) ? number : null;
            var list = new PdfStructureListAttributesInfo(null, recognized is null ? "None" : name, recognized ?? PdfStructureAttributeListNumbering.None);
            IReadOnlyList<byte>[]? headers = null;
            if (values[(int)PdfStructureAttributeProperty.Headers] is IReadOnlyList<IReadOnlyList<byte>> source) {
                headers = Array<IReadOnlyList<byte>>(source.Count, IntPtr.Size);
                for (int i = 0; i < headers.Length; i++) { work(1); headers[i] = source[i]; }
            }
            var table = new PdfStructureTableAttributesInfo(null, (long?)values[(int)PdfStructureAttributeProperty.RowSpan],
                (long?)values[(int)PdfStructureAttributeProperty.ColSpan], headers,
                (PdfStructureAttributeTableScope?)values[(int)PdfStructureAttributeProperty.Scope], (string?)values[(int)PdfStructureAttributeProperty.Summary]);
            return new(values, Layout(values), list, table, resolutions, hasInherited, selectedThickness);
        }
        StructureAttributeResolvedInfo Default(int profile) {
            var values = Array<object?>(PropertyCount, IntPtr.Size); var resolutions = Array<PdfStructureAttributeResolutionInfo>(PropertyCount, IntPtr.Size);
            for (int slot = 0; slot < PropertyCount; slot++) {
                var property = (PdfStructureAttributeProperty)slot; chargeNodes(1); reserve(128);
                object? value = property switch {
                    PdfStructureAttributeProperty.Placement => PdfStructureAttributePlacement.Inline,
                    PdfStructureAttributeProperty.WritingMode => PdfStructureAttributeWritingMode.LrTb,
                    PdfStructureAttributeProperty.BorderStyle or PdfStructureAttributeProperty.TBorderStyle => new PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle>(PdfStructureAttributeBorderStyle.None),
                    PdfStructureAttributeProperty.BorderThickness => unspecifiedThickness,
                    PdfStructureAttributeProperty.Padding or PdfStructureAttributeProperty.TPadding => new PdfStructureAttributeEdges<double>(0),
                    PdfStructureAttributeProperty.SpaceBefore or PdfStructureAttributeProperty.SpaceAfter or PdfStructureAttributeProperty.StartIndent or PdfStructureAttributeProperty.EndIndent or PdfStructureAttributeProperty.TextIndent or PdfStructureAttributeProperty.BaselineShift => 0d,
                    PdfStructureAttributeProperty.TextAlign => PdfStructureAttributeTextAlign.Start,
                    PdfStructureAttributeProperty.Width or PdfStructureAttributeProperty.Height when profile is 1 or 2 => new PdfStructureAttributeDimension(null),
                    PdfStructureAttributeProperty.BlockAlign => PdfStructureAttributeBlockAlign.Before,
                    PdfStructureAttributeProperty.InlineAlign => PdfStructureAttributeInlineAlign.Start,
                    PdfStructureAttributeProperty.LineHeight => new PdfStructureAttributeLineHeight(PdfStructureAttributeLineHeightKind.Normal),
                    PdfStructureAttributeProperty.TextDecorationType => PdfStructureAttributeTextDecoration.None,
                    PdfStructureAttributeProperty.RubyAlign => PdfStructureAttributeRubyAlign.Distribute,
                    PdfStructureAttributeProperty.RubyPosition => PdfStructureAttributeRubyPosition.Before,
                    PdfStructureAttributeProperty.GlyphOrientationVertical => new PdfStructureAttributeOrientation(null),
                    PdfStructureAttributeProperty.ColumnCount when profile == 3 => 1L,
                    PdfStructureAttributeProperty.ListNumbering => "None",
                    PdfStructureAttributeProperty.RowSpan or PdfStructureAttributeProperty.ColSpan when profile == 1 => 1L,
                    _ => null
                };
                values[slot] = value;
                var kind = value is not null || property == PdfStructureAttributeProperty.BackgroundColor ? PdfStructureAttributeOrigin.SpecificationDefault
                    : property is PdfStructureAttributeProperty.BorderColor or PdfStructureAttributeProperty.Color or PdfStructureAttributeProperty.TextDecorationColor or PdfStructureAttributeProperty.TextDecorationThickness
                        ? PdfStructureAttributeOrigin.ContentDependent : PdfStructureAttributeOrigin.Unspecified;
                var origins = Array<PdfStructureAttributeOriginInfo>(1, IntPtr.Size); origins[0] = new(kind, null, null, null, null);
                resolutions[slot] = Resolution(property, origins, null);
            }
            return Build(values, resolutions, false);
        }
        void ComputeThickness(object?[] values) {
            var styles = (PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle>?)values[(int)PdfStructureAttributeProperty.BorderStyle];
            var thickness = (PdfStructureAttributeEdges<double>?)values[(int)PdfStructureAttributeProperty.BorderThickness];
            if (styles is null) return;
            if (styles.IsUniform) {
                if (styles.UniformValue is PdfStructureAttributeBorderStyle.None or PdfStructureAttributeBorderStyle.Hidden) {
                    reserve(96); values[(int)PdfStructureAttributeProperty.BorderThickness] = new PdfStructureAttributeEdges<double>(0);
                }
                return;
            }
            var edges = Array<double?>(4, 16); var unknown = Array<bool>(4, sizeof(bool)); reserve(192);
            for (int i = 0; i < 4; i++) {
                work(1); var style = styles.Edges![i];
                if (style is null) { edges[i] = null; continue; }
                if (style is PdfStructureAttributeBorderStyle.None or PdfStructureAttributeBorderStyle.Hidden) { edges[i] = 0; continue; }
                if (thickness is null) { unknown[i] = true; continue; }
                if (thickness.IsUniform) { edges[i] = thickness.UniformValue; unknown[i] = thickness.IsUniformValueUnresolved; }
                else { edges[i] = thickness.Edges![i]; unknown[i] = thickness.UnresolvedEdges?[i] ?? false; }
            }
            values[(int)PdfStructureAttributeProperty.BorderThickness] = new PdfStructureAttributeEdges<double>(edges, unknown);
        }
    }
    private static bool IsSpecified(PdfStructureAttributeResolutionInfo resolution, Action<long> work) {
        foreach (var origin in resolution.Origins) { work(1); if (origin.Kind is PdfStructureAttributeOrigin.Direct or PdfStructureAttributeOrigin.Class or PdfStructureAttributeOrigin.Inherited) return true; }
        return false;
    }
    private static bool? Applicability(string role, PdfStructureAttributeProperty property) => property switch {
        PdfStructureAttributeProperty.Width or PdfStructureAttributeProperty.Height => role is "Figure" or "Formula" or "Form" or "Table" or "TH" or "TD",
        PdfStructureAttributeProperty.RowSpan or PdfStructureAttributeProperty.ColSpan or PdfStructureAttributeProperty.Headers => role is "TH" or "TD",
        PdfStructureAttributeProperty.Scope => role == "TH", PdfStructureAttributeProperty.Summary => role == "Table",
        PdfStructureAttributeProperty.ColumnCount or PdfStructureAttributeProperty.ColumnGap or PdfStructureAttributeProperty.ColumnWidths => role is "Art" or "Sect" or "Div",
        PdfStructureAttributeProperty.BlockAlign or PdfStructureAttributeProperty.InlineAlign or PdfStructureAttributeProperty.TBorderStyle or PdfStructureAttributeProperty.TPadding => role is "TH" or "TD",
        _ => null
    };
}
