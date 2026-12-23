namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Slots 0..2 are the optional tree roots; remaining slots follow the frozen
    // bookmark preorder and page-link order. Facts belong only to this save.
    private long[] navigationObjectBytes = [];
    private long navigationObjectFactStorage;

    private void ReleaseNavigationObjectFacts()
    {
        navigationObjectBytes = [];
        liveStorage -= navigationObjectFactStorage;
        navigationObjectFactStorage = 0;
    }

    private int NavigationOutputObject(int slot) => slot switch
    {
        0 => navigationNamesObject,
        1 => navigationLabelsObject,
        2 => navigationOutlineObject,
        _ => slot - 3 < savedNavigationBookmarks.Length
            ? savedNavigationBookmarks[slot - 3].Object
            : savedNavigationLinks[slot - 3 - savedNavigationBookmarks.Length].Object
    };

    private void PreflightNavigationObjects(CopiedEmitFrame[] frames, Action<long> charge, string operation)
    {
        ReleaseNavigationObjectFacts();
        if (!HasNavigation) return;
        var count = checked(3 + savedNavigationBookmarks.Length + savedNavigationLinks.Length);
        var storage = ImportArrayStorage(count, sizeof(long));
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
        liveStorage += storage; navigationObjectFactStorage = storage;
        charge(count); navigationObjectBytes = new long[count];
        ReservePatternWriter(operation);
        try
        {
            for (var slot = 0; slot < count; slot++)
            {
                charge(1); if (NavigationOutputObject(slot) == 0) continue;
                long bytes = 0;
                bool dryRun = saveLinearizationDryRun; saveLinearizationDryRun = true;
                try { EmitNavigationObject(slot, frames, Count, charge); }
                finally { saveLinearizationDryRun = dryRun; }
                navigationObjectBytes[slot] = bytes;
                void Count(ReadOnlySpan<char> fragment)
                { charge(fragment.Length); bytes = checked(bytes + fragment.Length); }
            }
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private void EmitNavigationObjects(long[] offsets, Func<long> position, TextFragment emit,
        CopiedEmitFrame[] frames, Action<long> charge)
    {
        EmitStructureObjects(savedStructurePlan, offsets, position, emit, charge);
        if (navigationObjectBytes.Length == 0) return;
        ReservePatternWriter("Save");
        try
        {
            for (var slot = 0; slot < navigationObjectBytes.Length; slot++)
            {
                charge(1); var number = NavigationOutputObject(slot); if (number == 0) continue;
                offsets[number] = position();
                EmitNavigationObject(slot, frames, emit, charge);
                if (position() - offsets[number] != navigationObjectBytes[slot])
                    throw new InvalidOperationException("Navigation object inventory mismatch.");
            }
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private void EmitNavigationObject(int slot, CopiedEmitFrame[] frames, TextFragment emit, Action<long> charge)
    {
        Span<char> header = stackalloc char[32]; charge(32);
        int headerLength = FormatColorPatternObject(header, 0, NavigationOutputObject(slot), saveLinearizationCapture?.Spool.Position);
        emit(header[..headerLength]); emit(" 0 obj\n<<");
        switch (slot)
        {
            case 0:
                emit(" /Names [");
                foreach (var item in navigationNames)
                {
                    charge(1); emit(" "); EmitNavigationText(item.Name, false, emit, charge); emit(" ");
                    EmitNavigationDestination(item.Destination, checked(3 + ResolvePage(item.Destination.Page)), emit, charge);
                }
                emit(" ]"); break;
            case 1:
                emit(" /Nums [");
                foreach (var range in savedNavigationLabelRanges)
                {
                    charge(1); emit(" "); EmitNavigationInteger(range.StartPageIndex, emit, charge); emit(" <<");
                    if (NavigationLabelStyleName(range.Style) is { } style) { emit(" /S "); emit(style); }
                    emit(" /P "); EmitNavigationText(range.Prefix, false, emit, charge);
                    if (range.Style != PdfPageLabelStyle.None) { emit(" /St "); EmitNavigationInteger(range.StartNumber, emit, charge); }
                    emit(" >>");
                }
                emit(" ]"); break;
            case 2:
                emit(" /Type /Outlines");
                EmitNavigationReferenceField(" /First ", navigationBookmarks[0].Object, emit, charge);
                EmitNavigationReferenceField(" /Last ", navigationBookmarks[^1].Object, emit, charge);
                emit(" /Count "); EmitNavigationInteger(savedNavigationVisibleCount, emit, charge); break;
            default:
                var index = slot - 3;
                if (index < savedNavigationBookmarks.Length)
                {
                    var item = savedNavigationBookmarks[index];
                    emit(" /Title "); EmitNavigationText(item.Title, false, emit, charge);
                    EmitNavigationReferenceField(" /Parent ", item.ParentObject, emit, charge);
                    EmitNavigationReferenceField(" /Prev ", item.PreviousObject, emit, charge);
                    EmitNavigationReferenceField(" /Next ", item.NextObject, emit, charge);
                    if (item.Children.Length != 0)
                    {
                        EmitNavigationReferenceField(" /First ", item.Children[0].Object, emit, charge);
                        EmitNavigationReferenceField(" /Last ", item.Children[^1].Object, emit, charge);
                        emit(" /Count "); EmitNavigationInteger(item.Expanded ? item.VisibleDescendants : -item.VisibleDescendants, emit, charge);
                    }
                    if (item.Bold || item.Italic) { emit(" /F "); EmitNavigationInteger((item.Italic ? 1 : 0) | (item.Bold ? 2 : 0), emit, charge); }
                    if (item.Color is { } color)
                    {
                        emit(" /C [ "); EmitNavigationReal(color.Red, emit, charge); emit(" ");
                        EmitNavigationReal(color.Green, emit, charge); emit(" "); EmitNavigationReal(color.Blue, emit, charge); emit(" ]");
                    }
                    if (item.Target is { } target) EmitNavigationTarget(target, emit, charge);
                }
                else
                {
                    var link = savedNavigationLinks[index - savedNavigationBookmarks.Length];
                    emit(" /Type /Annot /Subtype /Link");
                    EmitNavigationLinkFields(link, frames, emit, charge);
                    if (link.Target.Destination is not null || link.Target.Name is not null || link.Target.Uri is not null)
                        EmitNavigationTarget(link.Target, emit, charge);
                }
                break;
        }
        emit(" >>\nendobj\n");
    }

    private static string? NavigationLabelStyleName(PdfPageLabelStyle style) => style switch
    {
        PdfPageLabelStyle.None => null, PdfPageLabelStyle.Decimal => "/D",
        PdfPageLabelStyle.UpperRoman => "/R", PdfPageLabelStyle.LowerRoman => "/r",
        PdfPageLabelStyle.UpperLetters => "/A", PdfPageLabelStyle.LowerLetters => "/a",
        _ => throw new InvalidOperationException("Navigation label style was not admitted.")
    };

    private void EmitNavigationInteger(long number, TextFragment emit, Action<long> charge)
    {
        Span<char> buffer = stackalloc char[32]; charge(buffer.Length);
        var length = AppendNumber(buffer, 0, number); emit(buffer[..length]);
    }

    private void EmitNavigationReal(double number, TextFragment emit, Action<long> charge)
    {
        Span<char> buffer = stackalloc char[350];
        var length = NavigationNumberData.Format(number, buffer, charge); emit(buffer[..length]);
    }

    private void EmitNavigationReferenceField(string key, int number, TextFragment emit, Action<long> charge)
    {
        if (number == 0) return;
        emit(key); EmitLinearizationCursorReference(number, emit, charge); emit(" 0 R");
    }

    private void EmitNavigationTarget(NavigationTarget target, TextFragment emit, Action<long> charge)
    {
        charge(1);
        if (target.Destination is { } destination)
        {
            emit(" /Dest ");
            EmitNavigationDestination(destination, checked(3 + ResolvePage(destination.Page)), emit, charge);
        }
        else if (target.Name is { } name) { emit(" /Dest "); EmitNavigationText(name, false, emit, charge); }
        else if (target.Uri is { } uri) { emit(" /A << /S /URI /URI "); EmitNavigationText(uri, true, emit, charge); emit(" >>"); }
        else throw new InvalidOperationException("Navigation target was not admitted.");
    }

    private async ValueTask WriteNavigationObjectsAsync(BlankAsyncWriter writer, long[] offsets, CopiedEmitFrame[] frames)
    {
        await WriteStructureObjectsAsync(savedStructurePlan, offsets, writer).ConfigureAwait(false);
        if (navigationObjectBytes.Length == 0) return;
        var reserved = false;
        try
        {
            ReservePatternWriter("SaveAsync"); reserved = true;
            for (var slot = 0; slot < navigationObjectBytes.Length; slot++)
            {
                writer.ChargeGeometry(1); var number = NavigationOutputObject(slot); if (number == 0) continue;
                offsets[number] = writer.BytesWritten;
                await WriteNavigationObjectAsync(slot, writer, frames).ConfigureAwait(false);
                if (writer.BytesWritten - offsets[number] != navigationObjectBytes[slot])
                    throw new InvalidOperationException("Navigation object inventory mismatch.");
            }
        }
        finally
        {
            writer = null!; offsets = null!; frames = null!;
            if (reserved) liveStorage -= PatternWriterScratch;
        }
    }

    private async ValueTask WriteNavigationObjectAsync(int slot, BlankAsyncWriter writer, CopiedEmitFrame[] frames)
    {
        NavigationBookmark? item = null; NavigationLink? link = null;
        NavigationName? name = null; PdfPageLabelRange? range = null;
        try
        {
            int headerLength = FormatColorPatternObject(writer.Characters!, 0, NavigationOutputObject(slot), writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, headerLength))).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 obj\n<<").ConfigureAwait(false);
            switch (slot)
            {
                case 0:
                    await WriteAsyncLiteral(writer, " /Names [").ConfigureAwait(false);
                    for (var at = 0; at < navigationNames.Length; at++)
                    {
                        writer.ChargeGeometry(1); name = navigationNames[at];
                        await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                        await WriteNavigationTextAsync(name.Name, false, writer).ConfigureAwait(false);
                        await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                        await WriteNavigationDestinationAsync(name.Destination, checked(3 + ResolvePage(name.Destination.Page)), writer).ConfigureAwait(false);
                        name = null;
                    }
                    await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false); break;
                case 1:
                    await WriteAsyncLiteral(writer, " /Nums [").ConfigureAwait(false);
                    for (var at = 0; at < savedNavigationLabelRanges.Length; at++)
                    {
                        writer.ChargeGeometry(1); range = savedNavigationLabelRanges[at];
                        await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                        await WriteNavigationIntegerAsync(range.StartPageIndex, writer).ConfigureAwait(false);
                        await WriteAsyncLiteral(writer, " <<").ConfigureAwait(false);
                        if (NavigationLabelStyleName(range.Style) is { } style)
                        { await WriteAsyncLiteral(writer, " /S ").ConfigureAwait(false); await WriteAsyncLiteral(writer, style).ConfigureAwait(false); }
                        await WriteAsyncLiteral(writer, " /P ").ConfigureAwait(false);
                        await WriteNavigationTextAsync(range.Prefix, false, writer).ConfigureAwait(false);
                        if (range.Style != PdfPageLabelStyle.None)
                        {
                            await WriteAsyncLiteral(writer, " /St ").ConfigureAwait(false);
                            await WriteNavigationIntegerAsync(range.StartNumber, writer).ConfigureAwait(false);
                        }
                        await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false); range = null;
                    }
                    await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false); break;
                case 2:
                    await WriteAsyncLiteral(writer, " /Type /Outlines").ConfigureAwait(false);
                    await WriteNavigationReferenceFieldAsync(" /First ", navigationBookmarks[0].Object, writer).ConfigureAwait(false);
                    await WriteNavigationReferenceFieldAsync(" /Last ", navigationBookmarks[^1].Object, writer).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " /Count ").ConfigureAwait(false);
                    await WriteNavigationIntegerAsync(savedNavigationVisibleCount, writer).ConfigureAwait(false); break;
                default:
                    var index = slot - 3;
                    if (index < savedNavigationBookmarks.Length)
                    {
                        item = savedNavigationBookmarks[index];
                        await WriteAsyncLiteral(writer, " /Title ").ConfigureAwait(false);
                        await WriteNavigationTextAsync(item.Title, false, writer).ConfigureAwait(false);
                        await WriteNavigationReferenceFieldAsync(" /Parent ", item.ParentObject, writer).ConfigureAwait(false);
                        await WriteNavigationReferenceFieldAsync(" /Prev ", item.PreviousObject, writer).ConfigureAwait(false);
                        await WriteNavigationReferenceFieldAsync(" /Next ", item.NextObject, writer).ConfigureAwait(false);
                        if (item.Children.Length != 0)
                        {
                            await WriteNavigationReferenceFieldAsync(" /First ", item.Children[0].Object, writer).ConfigureAwait(false);
                            await WriteNavigationReferenceFieldAsync(" /Last ", item.Children[^1].Object, writer).ConfigureAwait(false);
                            await WriteAsyncLiteral(writer, " /Count ").ConfigureAwait(false);
                            await WriteNavigationIntegerAsync(item.Expanded ? item.VisibleDescendants : -item.VisibleDescendants, writer).ConfigureAwait(false);
                        }
                        if (item.Bold || item.Italic)
                        {
                            await WriteAsyncLiteral(writer, " /F ").ConfigureAwait(false);
                            await WriteNavigationIntegerAsync((item.Italic ? 1 : 0) | (item.Bold ? 2 : 0), writer).ConfigureAwait(false);
                        }
                        if (item.Color is { } color)
                        {
                            await WriteAsyncLiteral(writer, " /C [ ").ConfigureAwait(false);
                            await WriteNavigationRealAsync(color.Red, writer).ConfigureAwait(false);
                            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                            await WriteNavigationRealAsync(color.Green, writer).ConfigureAwait(false);
                            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                            await WriteNavigationRealAsync(color.Blue, writer).ConfigureAwait(false);
                            await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false);
                        }
                        if (item.Target is not null) await WriteNavigationTargetAsync(item.Target, writer).ConfigureAwait(false);
                    }
                    else
                    {
                        link = savedNavigationLinks[index - savedNavigationBookmarks.Length];
                        await WriteAsyncLiteral(writer, " /Type /Annot /Subtype /Link").ConfigureAwait(false);
                        await WriteNavigationLinkFieldsAsync(link, frames, writer).ConfigureAwait(false);
                        if (link.Target.Destination is not null || link.Target.Name is not null || link.Target.Uri is not null)
                            await WriteNavigationTargetAsync(link.Target, writer).ConfigureAwait(false);
                    }
                    break;
            }
            await WriteAsyncLiteral(writer, " >>\nendobj\n").ConfigureAwait(false);
        }
        finally { item = null; link = null; name = null; range = null; writer = null!; frames = null!; }
    }

    private async ValueTask WriteNavigationIntegerAsync(long number, BlankAsyncWriter writer)
    {
        try
        {
            writer.ChargeGeometry(32); var length = AppendNumber(writer.Characters!, 0, number);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        finally { writer = null!; }
    }

    private async ValueTask WriteNavigationRealAsync(double number, BlankAsyncWriter writer)
    {
        try
        {
            var length = NavigationNumberData.Format(number, writer.Characters!, writer.ChargeGeometry);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        finally { writer = null!; }
    }

    private async ValueTask WriteNavigationReferenceFieldAsync(string key, int number, BlankAsyncWriter writer)
    {
        try
        {
            if (number == 0) return;
            await WriteAsyncLiteral(writer, key).ConfigureAwait(false);
            await WriteLinearizationReferenceAsync(writer, number).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 R").ConfigureAwait(false);
        }
        finally { key = null!; writer = null!; }
    }

    private async ValueTask WriteNavigationTargetAsync(NavigationTarget target, BlankAsyncWriter writer)
    {
        NavigationDestination? destination = null; string? text = null;
        try
        {
            writer.ChargeGeometry(1);
            if (target.Destination is not null)
            {
                destination = target.Destination;
                await WriteAsyncLiteral(writer, " /Dest ").ConfigureAwait(false);
                await WriteNavigationDestinationAsync(destination, checked(3 + ResolvePage(destination.Page)), writer).ConfigureAwait(false);
            }
            else if (target.Name is not null)
            {
                text = target.Name; await WriteAsyncLiteral(writer, " /Dest ").ConfigureAwait(false);
                await WriteNavigationTextAsync(text, false, writer).ConfigureAwait(false);
            }
            else if (target.Uri is not null)
            {
                text = target.Uri; await WriteAsyncLiteral(writer, " /A << /S /URI /URI ").ConfigureAwait(false);
                await WriteNavigationTextAsync(text, true, writer).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
            }
            else throw new InvalidOperationException("Navigation target was not admitted.");
        }
        finally { destination = null; text = null; target = null!; writer = null!; }
    }
}
