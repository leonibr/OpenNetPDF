namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // The owning frozen save plan supplies actual output object identities.
    // All boxing/scratch is funded by that operation before count or emission.
    private void EmitStructureAttributeMetadata(long? revision, PdfStructureAttributeAttachmentsInfo? attributes,
        PdfStructureAttributeClassAttachmentsInfo? classes, Func<PdfStructureAttributeObjectInfo, int> objectNumber,
        TextFragment emit, Action<int> reference, Action<long> work, Action<long> reserve,Action<long>? node=null)
    {
        reserve(128);
        if (revision is { } current) { node?.Invoke(2);emit(" /R "); EmitNavigationInteger(current, emit, work); }
        if (attributes is not null) {
            node?.Invoke(2);emit(" /A "); if (attributes.IsArray) emit("[");
            foreach (var binding in attributes.Entries) {
                work(1);node?.Invoke(1); Object(binding.AttributeObject);
                if (binding.Revision is { } value) { node?.Invoke(1);emit(" "); EmitNavigationInteger(value, emit, work); }
                emit(" ");
            }
            if (attributes.IsArray) emit("]");
        }
        if (classes is not null) {
            node?.Invoke(2);emit(" /C "); if (classes.IsArray) emit("[");
            foreach (var binding in classes.Entries) {
                work(1);node?.Invoke(1); EmitStructureName(binding.ClassName, emit, work);
                if (binding.Revision is { } value) { node?.Invoke(1);emit(" "); EmitNavigationInteger(value, emit, work); }
                emit(" ");
            }
            if (classes.IsArray) emit("]");
        }
        void Object(PdfStructureAttributeObjectInfo value) {
            work(1); int number = objectNumber(value);
            if (number <= 0) throw new InvalidOperationException("A stored attribute has no frozen output identity.");
            reference(number); emit(" 0 R");
        }
    }

    private void EmitStructureAttributeClassMap(IReadOnlyList<PdfStructureAttributeClassInfo>? classes,
        Func<PdfStructureAttributeObjectInfo, int> objectNumber, TextFragment emit, Action<int> reference, Action<long> work,Action<long>? node=null)
    {
        if (classes is null) return;node?.Invoke(2); emit(" /ClassMap <<");
        foreach (var definition in classes) {
            work(1);node?.Invoke(2); emit(" "); EmitStructureName(definition.ClassName, emit, work); emit(" ");
            if (definition.IsArray) emit("[");
            foreach (var attribute in definition.AttributeObjects) {
                work(1);node?.Invoke(1); int number = objectNumber(attribute);
                if (number <= 0) throw new InvalidOperationException("A class attribute has no frozen output identity.");
                reference(number); emit(" 0 R ");
            }
            if (definition.IsArray) emit("]");
        }
        emit(" >>");
    }

    private void EmitStructureStandardAttributeObject(PdfStructureAttributeObjectInfo attribute,
        TextFragment emit, Action<string,bool> textString,Action<IReadOnlyList<byte>> byteString,
        Action<long> work, Action<long> reserve,Action<long>? node=null)
    {
        if (attribute.Index is null) throw new InvalidOperationException("A computed attribute view is not stored metadata.");
        reserve(1024);node?.Invoke(3); emit("<< /O ");
        emit(attribute.Owner switch { PdfStructureAttributeOwner.Layout => "/Layout", PdfStructureAttributeOwner.List => "/List", PdfStructureAttributeOwner.Table => "/Table", _ => throw new InvalidOperationException("Unknown attribute owner.") });
        for (int slot = 0; slot < StructureAttributeResolution.PropertyCount; slot++) {
            work(1); var key = (PdfStructureAttributeProperty)slot;
            if (StructureAttributeResolution.Owner(key) != attribute.Owner) continue;
            reserve(64); object? value = StructureAttributeResolution.Stored(attribute, key); if (value is null) continue;
            node?.Invoke(2);emit(" /"); Key(key); emit(" "); Value(value);
        }
        emit(" >>");
        void Number(double value) {
            if(value==0&&double.IsNegative(value)){work(1);emit("-0.0");return;}
            Span<char> buffer = stackalloc char[350]; int length = NavigationNumberData.Format(value, buffer, work); emit(buffer[..length]);
        }
        void EnumName<T>(T value) where T : struct, Enum {
            Span<char> name = stackalloc char[32]; work(32);
            if (!Enum.TryFormat(value, name, out int length)) throw new InvalidOperationException("Invalid retained attribute name.");
            emit("/"); emit(name[..length]);
        }
        void Value(object value) {
            work(1);
            switch (value) {
                case double number: Number(number); break;
                case long integer: EmitNavigationInteger(integer, emit, work); break;
                case string text when attribute.Owner == PdfStructureAttributeOwner.List: EmitStructureName(text, emit, work); break;
                case string text: textString(text,false); break;
                case PdfStructureAttributePlacement v: EnumName(v); break;
                case PdfStructureAttributeWritingMode v: EnumName(v); break;
                case PdfStructureAttributeTextAlign v: EnumName(v); break;
                case PdfStructureAttributeBlockAlign v: EnumName(v); break;
                case PdfStructureAttributeInlineAlign v: EnumName(v); break;
                case PdfStructureAttributeTextDecoration v: EnumName(v); break;
                case PdfStructureAttributeRubyAlign v: EnumName(v); break;
                case PdfStructureAttributeRubyPosition v: EnumName(v); break;
                case PdfStructureAttributeTableScope v: EnumName(v); break;
                case PdfStructureAttributeRgb color: Rgb(color); break;
                case PdfStructureAttributeRectangle rectangle:
                    node?.Invoke(4);emit("["); Number(rectangle.Left); emit(" "); Number(rectangle.Bottom); emit(" "); Number(rectangle.Right); emit(" "); Number(rectangle.Top); emit("]"); break;
                case PdfStructureAttributeEdges<double> edges: Edges(edges, Number); break;
                case PdfStructureAttributeEdges<PdfStructureAttributeRgb> edges: Edges(edges, Rgb); break;
                case PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle> edges: Edges(edges, EnumName<PdfStructureAttributeBorderStyle>); break;
                case PdfStructureAttributeDimension dimension: if (dimension.Number is { } dimensionNumber) Number(dimensionNumber); else emit("/Auto"); break;
                case PdfStructureAttributeLineHeight line: if (line.Number is { } lineNumber) Number(lineNumber); else emit(line.Kind == PdfStructureAttributeLineHeightKind.Normal ? "/Normal" : "/Auto"); break;
                case PdfStructureAttributeOrientation orientation: if (orientation.Angle is { } angle) EmitNavigationInteger(angle, emit, work); else emit("/Auto"); break;
                case PdfStructureAttributeNumericSequence sequence:
                    if (sequence.Number is { } sequenceNumber) Number(sequenceNumber);
                    else { emit("["); foreach (double item in sequence.Values!) { work(1);node?.Invoke(1); Number(item); emit(" "); } emit("]"); } break;
                case IReadOnlyList<IReadOnlyList<byte>> headers:
                    emit("["); foreach (var id in headers) { work(1);node?.Invoke(1); byteString(id); emit(" "); } emit("]"); break;
                default: throw new InvalidOperationException("Unknown typed structure attribute value.");
            }
        }
        void Rgb(PdfStructureAttributeRgb color) { node?.Invoke(3);emit("["); Number(color.Red); emit(" "); Number(color.Green); emit(" "); Number(color.Blue); emit("]"); }
        void Edges<T>(PdfStructureAttributeEdges<T> value, Action<T> emitValue) where T : struct {
            if (value.IsUniformValueUnresolved || value.UnresolvedEdges is not null) throw new InvalidOperationException("Computed attributes cannot be serialized as stored metadata.");
            if (value.IsUniform) { emitValue(value.UniformValue!.Value); return; }
            emit("["); foreach (var edge in value.Edges!) { work(1);node?.Invoke(1); if (edge is { } item) emitValue(item); else emit("null"); emit(" "); } emit("]");
        }
        void Key(PdfStructureAttributeProperty property) {
            // TryFormat writes the closed enum's exact standard spelling with
            // no temporary string or public dynamic dictionary representation.
            Span<char> key = stackalloc char[32]; work(32);
            if (!Enum.TryFormat(property, key, out int length)) throw new InvalidOperationException("Invalid retained attribute property.");
            emit(key[..length]);
        }
    }
}
