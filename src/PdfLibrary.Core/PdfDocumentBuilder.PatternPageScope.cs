namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private const string PatternScopeResourceName = "AMOriginalScope";
    private sealed class PatternPageScopePlan(Page page, int number, PdfPageBox bounds, int copiedBase)
    {
        internal readonly Page Page = page;
        internal readonly int Object = number, CopiedBase = copiedBase;
        internal readonly PdfPageBox Bounds = bounds;
        internal PatternScopeEncoding Encoding;
        internal long ObjectBytes;
    }
    private PatternPageScopePlan?[]? patternPageScopes;
    private long patternPageScopeStorage;
    private bool UsePatternPageScope(Page page) => page.HasFrame && (patternCount != 0 || copiedPatternCount != 0);
    private long PatternScopeObjectCount => patternCount != 0 || copiedPatternCount != 0 ? ScaleObjectCount / 2 : 0;

    private void ReleasePatternPageScopes()
    {
        var plans = patternPageScopes; patternPageScopes = null;
        // Cleanup work was paid before allocation and must complete after cancellation.
        if (plans is not null) for (var i = 0; i < plans.Length; i++) plans[i] = null;
        liveStorage -= patternPageScopeStorage; patternPageScopeStorage = 0;
    }
    private PatternPageScopePlan PatternPageScopeFor(Page page)
    {
        if (patternPageScopes is not { } plans || (uint)page.Index >= (uint)plans.Length
            || plans[page.Index] is not { } plan || !ReferenceEquals(plan.Page, page))
            throw new InvalidOperationException("Original page scope inventory is missing.");
        return plan;
    }

    private void PreparePatternPageScopes(int firstFormObject, PdfContentCompression compression, long outputLimit,
        CancellationToken token, long started, TimeSpan deadline, ref long work, string operation)
    {
        CheckBoundary(token, started, deadline, operation); ChargeContentWork(1, ref work, operation);
        if (PatternScopeObjectCount == 0) { ReleasePatternPageScopes(); return; }
        const long planningScratch = 512;
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, planningScratch, "MaxAccountedStorageBytes", operation);
        liveStorage += planningScratch;
        CompressionContext? context = null;
        PatternPageScopePlan?[]? candidate = null;
        var storage = checked(ImportArrayStorage(pageCount, IntPtr.Size) + 512L * PatternScopeObjectCount);
        var committed = false;
        try
        {
            context = new CompressionContext(this, work, token, started, deadline, operation);
            context.Check(); context.Charge(1);
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
            liveStorage += storage;
            try
            {
                context.Charge(checked(storage * 2)); candidate = new PatternPageScopePlan?[pageCount];
                var next = firstFormObject;
                var firstCopied = checked((int)(firstFormObject - savedCopiedObjects - ScaleObjectCount));
                for (var i = 0; i < pageCount; i++)
                {
                    context.Charge(1); var page = pages[i]; if (!UsePatternPageScope(page)) continue;
                    RequireCapacity(options.MaxPatternDepth, (long)(page.Copied?.PatternDepth ?? 0) + 1, "MaxPatternDepth", operation);
                    var bounds = PatternScopeBounds(page.Geometry?.MediaBox ?? new PdfPageBox(0, 0, page.Width, page.Height),
                        page.Scale, context.Charge, operation);
                    var objectBase = page.Copied is { } copied ? CopiedObjectBase(copied.Batch, firstCopied, context.Charge) : 0;
                    var plan = new PatternPageScopePlan(page, next++, bounds, objectBase);
                    PatternScopeContentSource? source = null; Exception? primary = null;
                    try
                    {
                        source = OpenPatternScopeContent(page, context.Charge, token, started, deadline, operation);
                        plan.Encoding = EncodePatternScopeStream(context, source.Read, null, compression, outputLimit);
                    }
                    catch (Exception error) { primary = error; throw; }
                    finally { ClosePatternScopeContent(source, primary); }
                    candidate[i] = plan;
                }
                if (next - firstFormObject != PatternScopeObjectCount)
                    throw new InvalidOperationException("Original page scope count mismatch.");
                context.Check(); ReleasePatternPageScopes();
                patternPageScopes = candidate; candidate = null; patternPageScopeStorage = storage; committed = true;
            }
            finally
            {
                if (!committed)
                { if (candidate is not null) for (var i = 0; i < candidate.Length; i++) candidate[i] = null; liveStorage -= storage; }
            }
        }
        finally { if (context is not null) work = context.Work; liveStorage -= planningScratch; }
    }

    // The Form adds no clip inside the current outer page clip. Invert only the
    // admitted positive page scale, retaining binary64 geometry and outward bounds.
    // ResizePage can call this with its candidate media/scale before committing.
    private static PdfPageBox PatternScopeBounds(PdfPageBox media, PageScale scale, Action<long> charge, string operation)
    {
        charge(32);
        var left = Inverse(media.Left, scale.X, scale.TranslateX, false);
        var right = Inverse(media.Right, scale.X, scale.TranslateX, true);
        var bottom = Inverse(media.Bottom, scale.Y, scale.TranslateY, false);
        var top = Inverse(media.Top, scale.Y, scale.TranslateY, true);
        if (right <= left || top <= bottom) throw Failure();
        return new(left, bottom, right, top);
        double Inverse(double edge, double factor, double offset, bool upper)
        {
            if (!double.IsFinite(factor) || factor <= 0) throw Failure();
            var value = (edge - offset) / factor;
            for (var i = 0; i < 4; i++)
            {
                charge(1);
                if (!double.IsFinite(value) || value < -1_000_000 || value > 1_000_000) throw Failure();
                var mapped = value * factor + offset;
                if (upper ? mapped >= edge : mapped <= edge) return value;
                value = upper ? Math.BitIncrement(value) : Math.BitDecrement(value);
            }
            throw Failure();
        }
        PdfException Failure() => new("UnsupportedFeature", operation,
            featureId: operation == "ResizePage" ? "PDF-020" : "PDF-015");
    }

    private void PreflightPatternPageScopeObjects(SavedFont[]? fonts, SavedImage[]? images,
        PdfContentCompression compression, CopiedEmitFrame[] frames, Action<long> charge, string operation)
    {
        if (patternPageScopes is not { } plans) return;
        ReservePatternWriter(operation);
        try
        {
            foreach (var plan in plans)
            {
                charge(1); if (plan is null) continue;
                long bytes = 0;
                PatternScopeHeader(plan, compression, Count, charge);
                EmitTransparencyResources(plan.Page, fonts, images, Count, charge, plan.CopiedBase, frames);
                bytes = checked(bytes + " >>\nstream\n".Length + EncryptedStreamLength(plan.Encoding.Bytes) + "\nendstream\nendobj\n".Length);
                plan.ObjectBytes = bytes;
                void Count(ReadOnlySpan<char> text) { charge(text.Length); bytes = checked(bytes + text.Length); }
            }
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private void PatternScopeHeader(PatternPageScopePlan plan, PdfContentCompression compression,
        TextFragment emit, Action<long> charge, long? origin = null)
    {
        Span<char> buffer = stackalloc char[1600]; charge(512);
        var count = FormatColorPatternObject(buffer, 0, plan.Object, origin);
        count = Append(buffer, count, " 0 obj\n<< /Type /XObject /Subtype /Form /FormType 1 /BBox [");
        count = AppendCoordinate(buffer, count, plan.Bounds.Left, charge); count = Append(buffer, count, " ");
        count = AppendCoordinate(buffer, count, plan.Bounds.Bottom, charge); count = Append(buffer, count, " ");
        count = AppendCoordinate(buffer, count, plan.Bounds.Right, charge); count = Append(buffer, count, " ");
        count = AppendCoordinate(buffer, count, plan.Bounds.Top, charge);
        count = Append(buffer, count, "] /Matrix [1 0 0 1 0 0] /Length "); count = AppendNumber(buffer, count, EncryptedStreamLength(plan.Encoding.Bytes));
        if (compression == PdfContentCompression.Flate) count = Append(buffer, count, " /Filter /FlateDecode");
        if (PatternScopeStructureKey(plan.Page, charge) is { } structureKey)
        { count = Append(buffer, count, " /StructParents "); count = AppendNumber(buffer, count, structureKey); }
        count = Append(buffer, count, " /Resources "); emit(buffer[..count]);
    }

    private int? PatternScopeStructureKey(Page page, Action<long> charge)
    {
        if (savedStructurePlan is not { } structure) return null;
        foreach (var domain in structure.Pages)
        {
            charge(1);
            if (domain.GeneratedPatternScope && ReferenceEquals(domain.PageTarget, page)) return domain.Key;
        }
        return null;
    }

    private void EmitPatternPageScopeObjects(long[] offsets, Func<long> position, TextFragment emit,
        Stream destination, PdfContentCompression compression, long outputLimit, SavedFont[]? fonts,
        SavedImage[]? images, CopiedEmitFrame[] frames, Action<long> charge, Action<long> advance,
        CancellationToken token, long started, TimeSpan deadline, ref long work)
    {
        if (patternPageScopes is not { } plans) return;
        ReservePatternWriter("Save");
        try
        {
            foreach (var plan in plans)
            {
                charge(1); if (plan is null) continue; offsets[plan.Object] = position();
                PatternScopeHeader(plan, compression, emit, charge, position());
                EmitTransparencyResources(plan.Page, fonts, images, emit, charge, plan.CopiedBase, frames, record: true);
                emit(" >>\nstream\n");
                var context = new CompressionContext(this, work, token, started, deadline, borrowedCharge: charge);
                PatternScopeContentSource? source = null; Exception? primary = null;
                EncryptedStreamScope? encrypted = null;
                bool adapterReserved = false;
                try
                {
                    encrypted = BeginEncryptedStream(plan.Encoding.Bytes, Ciphertext);
                    if (encrypted is not null)
                    {
                        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, 256, "MaxAccountedStorageBytes", "Save");
                        liveStorage += 256; adapterReserved = true; context.Charge(256);
                    }
                    using var protectedOutput = encrypted is null ? null : new EncryptedStreamAdapter(encrypted);
                    source = OpenPatternScopeContent(plan.Page, context.Charge, token, started, deadline, "Save");
                    var encoding = EncodePatternScopeStream(context, source.Read, protectedOutput ?? destination, compression, outputLimit - position());
                    if (encrypted is null) advance(encoding.Bytes);
                    if (encoding != plan.Encoding) throw new InvalidOperationException("Original page stream plan mismatch.");
                    encrypted?.Complete();
                }
                catch (Exception error) { primary = error; throw; }
                finally { try { ClosePatternScopeContent(source, primary); } finally { try { encrypted?.Dispose(primary); } finally { if (adapterReserved) liveStorage -= 256; } } }
                emit("\nendstream\nendobj\n");
                if (position() - offsets[plan.Object] != plan.ObjectBytes)
                    throw new InvalidOperationException("Original page object plan mismatch.");
                void Ciphertext(ReadOnlySpan<byte> bytes)
                {
                    context.Charge(bytes.Length);
                    if (bytes.Length > outputLimit - position()) throw ContentLimit("MaxOutputBytes", "Save");
                    if (bytes.Length > options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "Save");
                    lifetimeContentBytes += bytes.Length; destination.Write(bytes); advance(bytes.Length);
                }
            }
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private async ValueTask WritePatternPageScopeObjectsAsync(BlankAsyncWriter writer, long[] offsets,
        PdfContentCompression compression, SavedFont[] fonts, SavedImage[] images, CopiedEmitFrame[] frames)
    {
        if (patternPageScopes is not { } plans) return;
        ReservePatternWriter("SaveAsync");
        try
        {
            foreach (var plan in plans)
            {
                writer.ChargeGeometry(1); if (plan is null) continue; offsets[plan.Object] = writer.BytesWritten;
                // The header is fixed-size; resources use the existing genuinely
                // awaited writer and preserve exact copied numeric representations.
                var text = string.Empty;
                PatternScopeHeader(plan, compression, part => text = new string(part), writer.ChargeGeometry, writer.BytesWritten);
                await WriteAsyncLiteral(writer, text).ConfigureAwait(false); text = string.Empty;
                await WriteTransparencyResourcesAsync(writer, plan.Page, fonts, images, plan.CopiedBase, frames).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " >>\nstream\n").ConfigureAwait(false);
                PatternScopeContentSource? source = null; Exception? primary = null;
                AsyncEncryptedStreamScope? encrypted = null;
                try
                {
                    encrypted = await BeginEncryptedStreamAsync(plan.Encoding.Bytes, writer).ConfigureAwait(false);
                    source = OpenPatternScopeContent(plan.Page, writer.ChargeGeometry, writer.Token,
                        writer.Started, writer.Deadline, "SaveAsync");
                    var encoding = await WritePatternScopeStreamAsync(writer, source.Read, compression,
                        writer.OutputLimit - writer.BytesWritten, output: encrypted).ConfigureAwait(false);
                    if (encoding != plan.Encoding) throw new InvalidOperationException("Original page stream plan mismatch.");
                    if (encrypted is not null) await encrypted.CompleteAsync().ConfigureAwait(false);
                }
                catch (Exception error) { primary = error; throw; }
                finally { try { ClosePatternScopeContent(source, primary); } finally { encrypted?.Dispose(primary); } }
                await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
                if (writer.BytesWritten - offsets[plan.Object] != plan.ObjectBytes)
                    throw new InvalidOperationException("Original page object plan mismatch.");
            }
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private void EmitPatternScopePageResources(Page page, SavedFont[]? fonts, TextFragment emit,
        Action<long> charge, CopiedEmitFrame[] frames, bool record = false)
    {
        var plan = PatternPageScopeFor(page); Span<char> buffer = stackalloc char[128];
        emit("<< /XObject << /" + PatternScopeResourceName + " ");
        var count = FormatColorPatternReference(buffer, 0, plan.Object, ColorPatternEmissionOrigin(record)); count = Append(buffer, count, " 0 R"); emit(buffer[..count]); emit(">> /Font <<");
        for (var font = page.Fonts; font is not null; font = font.Next)
        {
            charge(128); count = FormatColorPatternResource("F", font.Use.Id, font.ResourceKey, fonts![font.Use.Id - 1].FirstObject, buffer, ColorPatternEmissionOrigin(record));
            emit(buffer[..count]);
        }
        emit(" >> /ExtGState <<");
        if (page.StampTransparency is { } state)
        { charge(128); count = FormatColorPatternResource("TrS", state.Id, state.ResourceKey, state.Object, buffer, ColorPatternEmissionOrigin(record)); emit(buffer[..count]); }
        emit(" >> /ColorSpace <<");
        if (page.Copied is { } copied)
        foreach (var entry in CopiedResourceEntries(copied.Resources, "ColorSpace", charge))
        {
            charge(1);
            if (!CopiedKey(entry.Name, "DefaultGray", charge) && !CopiedKey(entry.Name, "DefaultRGB", charge)
                && !CopiedKey(entry.Name, "DefaultCMYK", charge)) continue;
            emit(" "); EmitCopiedName(entry.Name, emit, charge); emit(" ");
            EmitCopiedValue(entry.Value, 0, emit, charge, frames);
        }
        EmitDefaultColorResources(page, emit, charge, record);
        emit(" >>");
        if (HasOptionalInventoryAnchors(page, true))
        { emit(" /Properties <<"); EmitOptionalInventoryAnchorEntries(page, true, emit, charge); emit(" >>"); }
        emit(" >>");
    }
    private async ValueTask WritePatternScopePageResourcesAsync(BlankAsyncWriter writer, Page page,
        SavedFont[] fonts, CopiedEmitFrame[] frames)
    {
        var plan = PatternPageScopeFor(page);
        await WriteAsyncLiteral(writer, "<< /XObject << /" + PatternScopeResourceName + " ").ConfigureAwait(false);
        var count = FormatColorPatternReference(writer.Characters!, 0, plan.Object, writer.BytesWritten); count = Append(writer.Characters!, count, " 0 R");
        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, ">> /Font <<").ConfigureAwait(false);
        for (var font = page.Fonts; font is not null; font = font.Next)
        {
            writer.ChargeGeometry(128); count = FormatColorPatternResource("F", font.Use.Id, font.ResourceKey, fonts[font.Use.Id - 1].FirstObject, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >> /ExtGState <<").ConfigureAwait(false);
        if (page.StampTransparency is { } state)
        {
            writer.ChargeGeometry(128); count = FormatColorPatternResource("TrS", state.Id, state.ResourceKey, state.Object, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >> /ColorSpace <<").ConfigureAwait(false);
        if (page.Copied is { } copied)
        foreach (var entry in CopiedResourceEntries(copied.Resources, "ColorSpace", writer.ChargeGeometry))
        {
            writer.ChargeGeometry(1);
            if (!CopiedKey(entry.Name, "DefaultGray", writer.ChargeGeometry) && !CopiedKey(entry.Name, "DefaultRGB", writer.ChargeGeometry)
                && !CopiedKey(entry.Name, "DefaultCMYK", writer.ChargeGeometry)) continue;
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
            await WriteCopiedNameAsync(writer, entry.Name).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
            await WriteCopiedValueAsync(writer, entry.Value, 0, frames, writer.ChargeGeometry).ConfigureAwait(false);
        }
        await WriteDefaultColorResourcesAsync(writer, page).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
        if (HasOptionalInventoryAnchors(page, true))
        {
            await WriteAsyncLiteral(writer, " /Properties <<").ConfigureAwait(false);
            await WriteOptionalInventoryAnchorEntriesAsync(writer, page, true).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
    }

    private PatternScopeContentSource OpenPatternScopeContent(Page page, Action<long> charge,
        CancellationToken token, long started, TimeSpan deadline, string operation)
    {
        charge(1); RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, 8192, "MaxAccountedStorageBytes", operation);
        liveStorage += 8192;
        try { charge(8192); return new PatternScopeContentSource(this, page, charge, token, started, deadline, operation); }
        catch { liveStorage -= 8192; throw; }
    }
    private static void ClosePatternScopeContent(PatternScopeContentSource? source, Exception? primary)
    {
        try { source?.Dispose(); }
        catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
    }
    private sealed class PatternScopeContentSource(PdfDocumentBuilder owner, Page page, Action<long> charge,
        CancellationToken token, long started, TimeSpan deadline, string operation) : IDisposable
    {
        private PatternScopeDecoder? decoder;
        private IEnumerator<string>? fragments;
        private string? fragment;
        private int fragmentAt, streamIndex;
        private bool originalDone, separated, disposed;
        internal int Read(Memory<byte> memory)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var destination = memory.Span; if (destination.Length > 1024) throw new ArgumentOutOfRangeException(nameof(memory));
            if (destination.IsEmpty) return 0;
            while (!originalDone)
            {
                charge(1);
                if (decoder is null)
                {
                    var contents = page.Copied is { } copied
                        ? owner.CopiedContentsRoot(copied.Contents, charge) : null;
                    CopiedPdfValue? item = null;
                    if (contents is { Kind: CopiedPdfKind.Array })
                    { if (streamIndex < contents.Items.Length) item = contents.Items[streamIndex++]; }
                    else if (streamIndex++ == 0 && contents?.Kind != CopiedPdfKind.Null) item = contents;
                    if (item is null) { originalDone = true; break; }
                    for (var itemDepth = 0; item is { Kind: CopiedPdfKind.Reference, Target: { Stream: null } itemTarget }; itemDepth++)
                    {
                        charge(1);
                        if (itemDepth >= owner.copiedObjectCount) throw new InvalidOperationException("An admitted content reference contains a cycle.");
                        item = itemTarget.Value;
                    }
                    if (item.Kind != CopiedPdfKind.Reference || item.Target is not { Stream: not null } target)
                        throw new InvalidOperationException("An admitted original page content reference is missing.");
                    decoder = new PatternScopeDecoder(owner, target, charge, token, started, deadline, operation);
                }
                var count = decoder.Read(destination); if (count != 0) return count;
                var completed = decoder; decoder = null; completed.Dispose();
                // No separator between original streams: tokens, strings and state
                // have the same exact concatenation as the admitted source cursor.
            }
            if (!separated) { charge(1); separated = true; destination[0] = (byte)'\n'; return 1; }
            fragments ??= owner.PatternScopeAuthoredFragments(page.Content, charge).GetEnumerator();
            var written = 0;
            while (written < destination.Length)
            {
                charge(1);
                if (fragment is null || fragmentAt == fragment.Length)
                {
                    fragment = null; fragmentAt = 0;
                    if (!fragments.MoveNext()) break;
                    fragment = fragments.Current;
                }
                var count = Math.Min(destination.Length - written, fragment.Length - fragmentAt);
                charge(count);
                for (var i = 0; i < count; i++)
                {
                    var unit = fragment[fragmentAt++];
                    if (unit > 127) throw new InvalidOperationException("Authored PDF operators must use ASCII syntax.");
                    destination[written++] = (byte)unit;
                }
            }
            return written;
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            try { var current = decoder; decoder = null; current?.Dispose(); }
            finally
            {
                try { fragments?.Dispose(); }
                finally { fragments = null; fragment = null; owner.liveStorage -= 8192; }
            }
        }
    }

    private IEnumerable<string> PatternScopeAuthoredFragments(PageContent? content, Action<long> charge)
    {
        for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            charge(1); var command = chunk.Commands[i];
            if (command.Paragraph is { } paragraph)
            { foreach (var part in ParagraphCommandFragments(paragraph, charge)) yield return part; }
            else if (command.Text is { Shaped: not null })
            { foreach (var part in ShapedCommandFragments(command, charge)) yield return part; }
            else if (command.Text is { } run)
            {
                if (run.EditShow is { } editedShow)
                {
                    yield return EditedTextStart(command, charge);
                    charge(editedShow.Length); yield return editedShow;
                    yield return "ET\nQ\n";
                    continue;
                }
                yield return PatternScopeTextStart(command, charge);
                for (var code = 0; code < run.Codes.Length; code++)
                { charge(16); yield return run.Codes[code].ToString(run.Use.Font.Metrics!.IsCff ? "X2" : "X4", System.Globalization.CultureInfo.InvariantCulture); }
                yield return "> Tj\nET\nQ\n";
            }
            else yield return PatternScopeVector(command, charge);
        }
    }
    private static string PatternScopeTextStart(VectorCommand command, Action<long> charge)
    {
        charge(1024); Span<char> buffer = stackalloc char[512]; var run = command.Text!;
        var count = Append(buffer, 0, "q\nBT\n/");
        if (run.ResourceKey is { } key) count = Append(buffer, count, key);
        else { count = Append(buffer, count, "F"); count = AppendNumber(buffer, count, run.Use.Id); }
        count = Append(buffer, count, " "); count += Scalar(run.Size, buffer[count..]);
        count = Append(buffer, count, " Tf\n1 0 0 1 "); count += Scalar(command.X, buffer[count..]);
        count = Append(buffer, count, " "); count += Scalar(command.Y, buffer[count..]);
        count = Append(buffer, count, " Tm\n<"); return new string(buffer[..count]);
    }
    private static string PatternScopeVector(VectorCommand command, Action<long> charge)
    {
        charge(1024); Span<char> buffer = stackalloc char[512];
        var count = command.Operator == VectorOperator.Image ? FormatImageCommand(command, buffer) : FormatCommand(command, buffer);
        return new string(buffer[..count]);
    }

    // A borrowed copied payload is decoded with the existing bounded filter driver.
    // Only owned memory is read/seeked here; caller output I/O belongs to the writer.
    // The page-scope planner/writer consumes this cursor in <=1024-byte chunks.
    private sealed class PatternScopeDecoder : IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        private readonly Action<long> charge;
        private readonly string operation;
        private ReaderBudget? budget;
        private MemoryStream? source;
        private FilterChainContentCursor? cursor;
        private byte[]? raw;
        private int position;
        private long observedStorage, wrapperStorage;
        private bool ended;

        internal PatternScopeDecoder(PdfDocumentBuilder owner, CopiedPdfObject content,
            Action<long> charge, CancellationToken token, long started, TimeSpan deadline, string operation)
        {
            this.owner = owner; this.charge = charge; this.operation = operation;
            Charge(1);
            const long initialStorage = 20_480, wrapper = 1024;
            RequireCapacity(owner.options.MaxAccountedStorageBytes - owner.liveStorage,
                initialStorage + wrapper, "MaxAccountedStorageBytes", operation);
            owner.liveStorage += initialStorage + wrapper;
            observedStorage = initialStorage; wrapperStorage = wrapper;
            try
            {
                raw = content.Stream ?? throw new InvalidOperationException("An admitted copied content stream is missing.");
                if (content.StreamKind != CopiedPdfStreamKind.Content)
                    throw new InvalidOperationException("A page content payload is required.");
                Charge(initialStorage + wrapper);
                source = new MemoryStream(raw, false);
                var declaredFilters = Optional(content.Value, "Filter");
                var resolvedFilters = declaredFilters is null ? null : Resolve(declaredFilters);
                int admittedFilterCount = resolvedFilters?.Kind == CopiedPdfKind.Array ? resolvedFilters.Items.Length : 1;
                budget = new ReaderBudget(new PdfOpenOptions
                {
                    LeaveOpen = true, MaxInputBytes = Math.Max(1L, raw.Length),
                    MaxContentBytesPerStream = owner.options.MaxContentBytesPerStream,
                    MaxLifetimeContentBytes = owner.options.MaxLifetimeContentBytes,
                    MaxAccountedStorageBytes = owner.options.MaxAccountedStorageBytes,
                    MaxWorkPerOperation = owner.options.MaxWorkPerOperation,
                    MaxLifetimeWork = owner.options.MaxLifetimeWork, Deadline = deadline,
                    MaxFilterChainLength = Math.Max(1, admittedFilterCount),
                    MaxPredictorRowBytes = (int)Math.Min(int.MaxValue, owner.options.MaxAccountedStorageBytes)
                }, source, raw.Length, token, started, operationName: operation);
                budget.AttachOwnedBudget(Charge, Storage, Decoded);
                var filters = Optional(content.Value, "Filter");
                var parameters = Optional(content.Value, "DecodeParms");
                if (filters is null || Resolve(filters).Kind == CopiedPdfKind.Null)
                {
                    RequireCapacity(owner.options.MaxContentBytesPerStream, raw.Length, "MaxContentBytesPerStream", operation);
                    return;
                }
                filters = Resolve(filters);
                var count = filters.Kind == CopiedPdfKind.Array ? filters.Items.Length : 1;
                if (count == 0 || count > budget.Limits.MaxFilterChainLength)
                    throw ContentLimit("MaxFilterChainLength", operation);
                var arrayStorage = checked(ImportArrayStorage(count, sizeof(byte))
                    + ImportArrayStorage(count, System.Runtime.CompilerServices.Unsafe.SizeOf<TiffPrediction?>()));
                budget.Storage(arrayStorage);
                Charge(arrayStorage);
                var kinds = new byte[count]; var predictions = new TiffPrediction?[count];
                var aligned = parameters is null ? null : Resolve(parameters);
                if (aligned?.Kind == CopiedPdfKind.Null) aligned = null;
                if (filters.Kind == CopiedPdfKind.Array && aligned is not null
                    && (aligned.Kind != CopiedPdfKind.Array || aligned.Items.Length != count)) Unsupported();
                var natives = 0; long rows = 0;
                for (var i = 0; i < count; i++)
                {
                    Charge(1);
                    var filter = Resolve(filters.Kind == CopiedPdfKind.Array ? filters.Items[i] : filters);
                    if (filter.Kind != CopiedPdfKind.Name) Unsupported();
                    var kind = Kind(filter.Bytes);
                    var slot = aligned is null ? null : filters.Kind == CopiedPdfKind.Array ? aligned.Items[i] : aligned;
                    predictions[i] = Prediction(slot, ref kind);
                    kinds[i] = kind;
                    if (kind == 1)
                    {
                        natives++;
                        if (predictions[i] is { } prediction) rows = checked(rows + 64L + 2L * prediction.RowBytes);
                    }
                }
                var storage = checked(FilterChainContentCursor.Storage(count, natives) + rows);
                budget.Storage(storage); Charge(storage);
                var lexer = new PdfLexer(budget);
                cursor = new FilterChainContentCursor(budget, lexer, 0, raw.Length,
                    owner.options.MaxLifetimeContentBytes - owner.lifetimeContentBytes, kinds, predictions);
            }
            catch (Exception primary)
            {
                try { Dispose(); }
                catch { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
                throw;
            }
        }

        internal int Read(Span<byte> destination)
        {
            ObjectDisposedException.ThrowIf(budget is null, this);
            if (destination.Length > 1024) throw new ArgumentOutOfRangeException(nameof(destination));
            Charge(1);
            if (ended || destination.IsEmpty) return 0;
            if (cursor is null)
            {
                var count = Math.Min(destination.Length, raw!.Length - position);
                if (count == 0) { ended = true; return 0; }
                budget.Work(count); Decoded(count);
                raw.AsSpan(position, count).CopyTo(destination); position += count; return count;
            }
            var written = 0;
            while (written < destination.Length)
            {
                Charge(1); var value = cursor.ReadByte();
                if (value < 0) { cursor.RequireExactEnd(); ended = true; break; }
                destination[written++] = (byte)value;
            }
            return written;
        }

        private void Charge(long amount)
        {
            while (amount > 0) { var step = Math.Min(amount, 1024); charge(step); amount -= step; }
        }
        private void Storage(long amount)
        {
            if (amount > 0)
            {
                Charge(1);
                RequireCapacity(owner.options.MaxAccountedStorageBytes - owner.liveStorage,
                    amount, "MaxAccountedStorageBytes", operation);
            }
            observedStorage = checked(observedStorage + amount); owner.liveStorage += amount;
        }
        private void Decoded(long amount)
        {
            Charge(1);
            RequireCapacity(owner.options.MaxLifetimeContentBytes - owner.lifetimeContentBytes,
                amount, "MaxLifetimeContentBytes", operation);
            owner.lifetimeContentBytes += amount;
        }
        private CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            for (var depth = 0; value.Kind == CopiedPdfKind.Reference; depth++)
            {
                Charge(1);
                if (depth >= owner.copiedObjectCount) throw new InvalidOperationException("An admitted copied resource contains a reference cycle.");
                if (value.Target is not { Stream: null } target) Unsupported();
                value = value.Target!.Value;
            }
            return value;
        }
        private CopiedPdfValue? Optional(CopiedPdfValue dictionary, string name)
        {
            dictionary = Resolve(dictionary);
            if (dictionary.Kind != CopiedPdfKind.Dictionary) Unsupported();
            foreach (var entry in dictionary.Entries)
            { Charge(1); if (CopiedKey(entry.Name, name, Charge)) return entry.Value; }
            return null;
        }
        private byte Kind(byte[] name)
        {
            if (CopiedKey(name, "ASCIIHexDecode", Charge)) return 0;
            if (CopiedKey(name, "FlateDecode", Charge)) return 1;
            if (CopiedKey(name, "ASCII85Decode", Charge)) return 2;
            if (CopiedKey(name, "RunLengthDecode", Charge)) return 3;
            if (CopiedKey(name, "LZWDecode", Charge)) return 4;
            Unsupported(); return 0;
        }
        private TiffPrediction? Prediction(CopiedPdfValue? parameters, ref byte kind)
        {
            if (parameters is null) return null;
            parameters = Resolve(parameters);
            if (parameters.Kind == CopiedPdfKind.Null) return null;
            if (parameters.Kind != CopiedPdfKind.Dictionary) Unsupported();
            if (kind == 3)
            { if (parameters.Entries.Length != 0) Unsupported(); return null; }
            if (kind is 0 or 2)
            { if (parameters.Entries.Length != 0) Unsupported(); return null; }
            long predictor = 1, colors = 1, bits = 8, columns = 1;
            var rowParameters = false;
            foreach (var entry in parameters.Entries)
            {
                Charge(1); var value = Resolve(entry.Value);
                if (value.Kind == CopiedPdfKind.Null) continue;
                if (CopiedKey(entry.Name, "EarlyChange", Charge) && kind is 4 or 5)
                {
                    if (value.Kind != CopiedPdfKind.Number || value.Integer is not (0 or 1)) Unsupported();
                    kind = value.Integer == 0 ? (byte)5 : (byte)4; continue;
                }
                if (value.Kind != CopiedPdfKind.Number || value.Integer is not > 0) Unsupported();
                var number = value.Integer!.Value;
                if (CopiedKey(entry.Name, "Predictor", Charge)) predictor = number;
                else if (CopiedKey(entry.Name, "Colors", Charge)) { colors = number; rowParameters = true; }
                else if (CopiedKey(entry.Name, "BitsPerComponent", Charge)) { bits = number; rowParameters = true; }
                else if (CopiedKey(entry.Name, "Columns", Charge)) { columns = number; rowParameters = true; }
                else Unsupported();
            }
            if (predictor == 1 && rowParameters || predictor is not (1 or 2 or >= 10 and <= 15)) Unsupported();
            if (predictor == 1) return null;
            if (bits is not (1 or 2 or 4 or 8 or 16)) Unsupported();
            var maxBits = (long)budget!.Limits.MaxPredictorRowBytes * 8;
            if (colors > maxBits / bits || columns > maxBits / bits / colors)
                throw ContentLimit("MaxPredictorRowBytes", operation);
            var samples = checked(colors * columns); var rowBits = checked(samples * bits); var pixelBits = checked(colors * bits);
            return new((int)bits, colors, samples, checked((int)((rowBits + 7) / 8)),
                (int)predictor, checked((int)((pixelBits + 7) / 8)));
        }
        private void Unsupported() => throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-015");

        public void Dispose()
        {
            var reader = budget; if (reader is null && wrapperStorage == 0) return;
            try { var current = cursor; cursor = null; current?.Dispose(); }
            finally
            {
                raw = null;
                try
                {
                    if (reader is not null) reader.ReleaseAllStorage();
                    else { owner.liveStorage -= observedStorage; observedStorage = 0; }
                }
                finally
                {
                    reader?.DetachOwnedBudget(); budget = null;
                    source?.Dispose(); source = null;
                    owner.liveStorage -= wrapperStorage; wrapperStorage = 0;
                }
            }
        }
    }
}
