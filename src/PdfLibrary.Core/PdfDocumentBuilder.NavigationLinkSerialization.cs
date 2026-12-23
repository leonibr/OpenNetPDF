namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void EmitNavigationLinkFields(NavigationLink link, CopiedEmitFrame[] frames, TextFragment emit, Action<long> charge)
    {
        Span<char> structure=stackalloc char[64];int structureLength=AppendStructureObjectParent(structure,0,link.StructureIdentity??link);emit(structure[..structureLength]);
        if (link.OptionalContent is { } binding)
        {
            charge(96); Span<char> buffer = stackalloc char[96];
            int n = AppendOptionalObjectReference(buffer, 0, binding); emit(buffer[..n]);
        }
        if (link.Native is { } native)
        {
            var dictionary = CopiedDereference(native, charge);
            foreach (var entry in dictionary.Entries)
            {
                charge(1); if (NavigationLinkTopologyKey(entry.Name, charge) || link.OptionalContent is not null && CopiedKey(entry.Name, "OC", charge)
                    || redactionParent is IPdfSanitizationOperation { RemoveDocumentMetadata: true } && CopiedKey(entry.Name, "Metadata", charge)
                    || link.GeometryChanged && CopiedKey(entry.Name, "Rect", charge)
                    || link.QuadPoints is not null && CopiedKey(entry.Name, "QuadPoints", charge)) continue;
                emit(" "); EmitCopiedName(entry.Name, emit, charge); emit(" "); EmitCopiedValue(entry.Value, 0, emit, charge, frames);
            }
            if (link.GeometryChanged) Rectangle();
            if (link.QuadPoints is { } points) Quads(points);
            return;
        }
        Rectangle(); emit(link.Print ? " /F 4 /Border [0 0 0] /H /N" : " /F 0 /Border [0 0 0] /H /N");
        if (link.Contents is { } contents) { emit(" /Contents "); EmitNavigationText(contents, false, emit, charge); }

        void Rectangle()
        {
            emit(" /Rect [ "); Span<char> buffer = stackalloc char[350];
            for (var i = 0; i < 4; i++)
            {
                var value = i == 0 ? link.Rectangle.Left : i == 1 ? link.Rectangle.Bottom : i == 2 ? link.Rectangle.Right : link.Rectangle.Top;
                var n = NavigationNumberData.Format(value, buffer, charge); emit(buffer[..n]); emit(" ");
            }
            emit("]");
        }
        void Quads(double[] points)
        {
            emit(" /QuadPoints [ "); Span<char> buffer = stackalloc char[350];
            foreach (var value in points) { var n = NavigationNumberData.Format(value, buffer, charge); emit(buffer[..n]); emit(" "); }
            emit("]");
        }
    }
    private static bool NavigationLinkTopologyKey(byte[] name, Action<long> charge)
        => CopiedKey(name, "Type", charge) || CopiedKey(name, "Subtype", charge) || CopiedKey(name, "P", charge)
            || CopiedKey(name, "A", charge) || CopiedKey(name, "Dest", charge) || CopiedKey(name,"StructParent",charge);

    private async ValueTask WriteNavigationLinkFieldsAsync(NavigationLink link, CopiedEmitFrame[] frames, BlankAsyncWriter writer)
    {
        CopiedPdfValue? dictionary = null;
        try
        {
            writer.ChargeGeometry(64);int structureLength=AppendStructureObjectParent(writer.Characters!,0,link.StructureIdentity??link);
            if(structureLength!=0)await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,structureLength))).ConfigureAwait(false);
            if (link.OptionalContent is { } binding)
            {
                writer.ChargeGeometry(96);
                int n = AppendOptionalObjectReference(writer.Characters!, 0, binding);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
            }
            if (link.Native is { } native)
            {
                dictionary = CopiedDereference(native, writer.ChargeGeometry);
                foreach (var entry in dictionary.Entries)
                {
                    writer.ChargeGeometry(1);
                    if (NavigationLinkTopologyKey(entry.Name, writer.ChargeGeometry) || link.OptionalContent is not null && CopiedKey(entry.Name, "OC", writer.ChargeGeometry)
                        || redactionParent is IPdfSanitizationOperation { RemoveDocumentMetadata: true } && CopiedKey(entry.Name, "Metadata", writer.ChargeGeometry)
                        || link.GeometryChanged && CopiedKey(entry.Name, "Rect", writer.ChargeGeometry)
                        || link.QuadPoints is not null && CopiedKey(entry.Name, "QuadPoints", writer.ChargeGeometry)) continue;
                    await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                    await WriteCopiedNameAsync(writer, entry.Name).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                    await WriteCopiedValueAsync(writer, entry.Value, 0, frames, writer.ChargeGeometry).ConfigureAwait(false);
                }
                if (link.GeometryChanged) await WriteNavigationLinkRectangleAsync(link, writer).ConfigureAwait(false);
                if (link.QuadPoints is { } points) await WriteNavigationLinkQuadsAsync(points, writer).ConfigureAwait(false);
                return;
            }
            await WriteNavigationLinkRectangleAsync(link, writer).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, link.Print ? " /F 4 /Border [0 0 0] /H /N" : " /F 0 /Border [0 0 0] /H /N").ConfigureAwait(false);
            if (link.Contents is { } contents)
            { await WriteAsyncLiteral(writer, " /Contents ").ConfigureAwait(false); await WriteNavigationTextAsync(contents, false, writer).ConfigureAwait(false); }
        }
        finally { dictionary = null; link = null!; frames = null!; writer = null!; }
    }
    private async ValueTask WriteNavigationLinkRectangleAsync(NavigationLink link, BlankAsyncWriter writer)
    {
        try
        {
            await WriteAsyncLiteral(writer, " /Rect [ ").ConfigureAwait(false);
            for (var i = 0; i < 4; i++)
            {
                var value = i == 0 ? link.Rectangle.Left : i == 1 ? link.Rectangle.Bottom : i == 2 ? link.Rectangle.Right : link.Rectangle.Top;
                var n = NavigationNumberData.Format(value, writer.Characters!, writer.ChargeGeometry);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
            }
            await WriteAsyncLiteral(writer, "]").ConfigureAwait(false);
        }
        finally { link = null!; writer = null!; }
    }
    private async ValueTask WriteNavigationLinkQuadsAsync(double[] points, BlankAsyncWriter writer)
    {
        try
        {
            await WriteAsyncLiteral(writer, " /QuadPoints [ ").ConfigureAwait(false);
            foreach (var value in points)
            {
                var n = NavigationNumberData.Format(value, writer.Characters!, writer.ChargeGeometry);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
            }
            await WriteAsyncLiteral(writer, "]").ConfigureAwait(false);
        }
        finally { points = null!; writer = null!; }
    }
}
