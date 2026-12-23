namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Replaces one painted path occurrence in its paint-time local coordinate system.</summary>
    public PdfContentEditReport ReplacePath(PdfContentElement element, PdfPathGeometry geometry,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(ReplacePath), cancellationToken, AuthorizationAccess.General);
        var key = RequireContentSelection(element, PdfContentElementKind.Path, operation);
        ArgumentNullException.ThrowIfNull(geometry);
        return EditSelectedPath(operation, key, element, geometry, cancellationToken);
    }

    /// <summary>Removes one path occurrence's paint, retaining construction needed for clipping.</summary>
    public PdfContentEditReport RemovePath(PdfContentElement element, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(RemovePath), cancellationToken, AuthorizationAccess.General);
        var key = RequireContentSelection(element, PdfContentElementKind.Path, operation);
        return EditSelectedPath(operation, key, element, null, cancellationToken);
    }

    private PdfContentEditReport EditSelectedPath(PatternOperation operation, ContentSelectionKey key,
        PdfContentElement element, PdfPathGeometry? geometry, CancellationToken token)
    {
        using var context = new ContentInventoryContext(this, operation, key.Page, token);
        if (element.InvocationPath.Count != key.RootScopeDepth + 1)
            return EditNestedContent(operation, key, element, null, null, geometry, token);
        var construction = geometry is null ? null : CopyPathEditGeometry(context, geometry);
        long generation = checked(key.Page.EditGeneration + 1);
        operation.Reserve(128);
        var report = new PdfContentEditReport(key.Page.Index, 1);
        if (key.AuthoredChunk is not null)
        {
            var plan = StageAuthoredPathEdit(context, key, construction);
            construction = null;
            context.Dispose();
            operation.CommitRetained(plan.Storage);
            key.Page.Content = plan.Content;
            key.Page.EditGeneration = generation;
            liveStorage -= plan.ReplacedStorage;
            return report;
        }
        if (key.Page.Copied is not { } copied || !ReferenceEquals(key.Program, copied.Contents)) throw context.Unsupported();
        var native = StageCopiedPathEdit(context, key, construction);
        construction = null;
        context.Dispose();
        var plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
            changedPage:key.Page,candidateCopied:native.Page);
        operation.CommitRetained(native.Storage+(plaintext?.Storage??0));
        copied.Batch.Objects = native.Objects;
        key.Page.Copied = native.Page;
        key.Page.EditGeneration = generation;
        copiedObjectCount++;
        liveStorage -= native.ReplacedStorage;
        plaintext?.Apply();
        return report;
    }

    private VectorCommand[] CopyPathEditGeometry(ContentInventoryContext context, PdfPathGeometry geometry)
    {
        int count = geometry.Segments.Count;
        if (count == 0) throw new ArgumentException("A nonempty path is required.", nameof(geometry));
        context.Segment(count);
        context.Storage(ImportArrayStorage(count, System.Runtime.CompilerServices.Unsafe.SizeOf<VectorCommand>()));
        var commands = new VectorCommand[count];
        bool current = false;
        for (int i = 0; i < count; i++)
        {
            context.Work();
            commands[i] = geometry.Segments[i] switch
            {
                PdfPathMoveTo p => Point(VectorOperator.Move, p.X, p.Y),
                PdfPathLineTo p when current => Point(VectorOperator.Line, p.X, p.Y),
                PdfPathCurveTo p when current => Curve(p),
                PdfPathClose when current => new(VectorOperator.Close, 0, 0, default, 0, 0, 0, 0),
                _ => throw new ArgumentException("Invalid path segment or ordering.", nameof(geometry))
            };
            current = true;
        }
        return commands;

        VectorCommand Point(VectorOperator kind, decimal x, decimal y)
        { Validate(x); Validate(y); return new(kind, x, y, default, 0, 0, 0, 0); }
        VectorCommand Curve(PdfPathCurveTo p)
        {
            Validate(p.X1); Validate(p.Y1); Validate(p.X2); Validate(p.Y2); Validate(p.X3); Validate(p.Y3);
            return new(VectorOperator.Curve, p.X1, p.Y1, default, p.X2, p.Y2, p.X3, p.Y3);
        }
        void Validate(decimal value)
        {
            context.Work();
            if (value < -1_000_000m || value > 1_000_000m || decimal.Round(value, 6) != value)
                throw new ArgumentOutOfRangeException(nameof(geometry));
        }
    }

    private readonly record struct AuthoredPathEdit(PageContent Content, long Storage, long ReplacedStorage);

    private AuthoredPathEdit StageAuthoredPathEdit(ContentInventoryContext context, ContentSelectionKey key,
        VectorCommand[]? construction, PathEditMatrix? inheritedMatrix = null)
    {
        var old = key.Page.Content ?? throw context.Malformed();
        context.Storage(256);
        var selected = new List<int>();
        var matrices = new List<PathEditMatrix>();
        var matrix = inheritedMatrix ?? (key.Page.Copied is { } original ? ReadRootPathFinalMatrix(context, original) : PathEditMatrix.Identity);
        PageContent? candidate = null;
        long retained = 0, retired = 512;
        int ordinal = 0, paintIndex = -1;
        VectorCommand paint = default;
        try
        {
            for (var chunk = old.First; chunk is not null; chunk = chunk.Next)
            {
                retired = checked(retired + 8192);
                for (int i = 0; i < chunk.Count; i++, ordinal++)
                {
                    context.Work(); var command = chunk.Commands[i];
                    switch (command.Operator)
                    {
                        case VectorOperator.SaveState:
                            context.Grow(matrices, matrices.Count + 1); matrices.Add(matrix); break;
                        case VectorOperator.RestoreState:
                            if (matrices.Count == 0) throw context.Malformed();
                            matrix = matrices[^1]; matrices.RemoveAt(matrices.Count - 1); break;
                        case VectorOperator.Transform:
                            matrix = new PathEditMatrix((double)command.X, (double)command.Y,
                                (double)command.X2, (double)command.Y2, (double)command.X3, (double)command.Y3).Then(matrix);
                            break;
                    }
                    if (command.Operator is VectorOperator.Move or VectorOperator.Line or VectorOperator.Curve or VectorOperator.Close)
                    { context.Segment(); context.Grow(selected, selected.Count + 1); selected.Add(ordinal); }
                    if (ReferenceEquals(chunk, key.AuthoredChunk) && i == key.AuthoredIndex)
                    {
                        if (command.Operator is not VectorOperator.Fill and not VectorOperator.Stroke || selected.Count == 0)
                            throw context.Malformed();
                        paintIndex = ordinal; paint = command;
                        ValidatePathEditPoints(context, construction, matrix);
                        // Keep scanning chunks for their retained structural footprint, not later paths.
                    }
                    if (paintIndex < 0 && command.Operator is VectorOperator.Fill or VectorOperator.Stroke or VectorOperator.Clip or VectorOperator.End)
                        selected.Clear();
                }
            }
            if (paintIndex < 0) throw new InvalidOperationException("The selected path changed.");
            // The selected construction ends at its paint; discard later construction indices.
            while (selected.Count != 0 && selected[^1] > paintIndex) selected.RemoveAt(selected.Count - 1);
            long generated = PathEditConstructionBytes(context, construction) + (construction is null ? 2 : CommandPaintBytes(paint));
            RequireCapacity(options.MaxContentEditReplacementBytes, generated, "MaxContentEditReplacementBytes", context.Operation.Name);
            RequireCapacity(options.MaxContentCommandsPerPage,
                checked(DrawingCommandCount(key.Page) - selected.Count + (construction?.Length ?? 0)),
                "MaxContentCommandsPerPage", context.Operation.Name);
            context.Storage(512); retained = 512;
            candidate = new PageContent { NativeExtraCommands = old.NativeExtraCommands,
                ExecutedGroupCommands = old.ExecutedGroupCommands, TransparencyInvocations = old.TransparencyInvocations,
                TransparencyDepth = old.TransparencyDepth, Depth = old.Depth, MaximumDepth = old.MaximumDepth };
            int sourceIndex = 0, skip = 0;
            for (var chunk = old.First; chunk is not null; chunk = chunk.Next)
            for (int i = 0; i < chunk.Count; i++, sourceIndex++)
            {
                context.Work();
                if (skip < selected.Count && selected[skip] == sourceIndex) { skip++; continue; }
                if (sourceIndex == paintIndex)
                {
                    if (construction is not null) foreach (var command in construction) Append(command);
                    Append(construction is null ? new(VectorOperator.End, 0, 0, default, 0, 0, 0, 0) : paint);
                }
                else Append(chunk.Commands[i]);
            }
            long bytes = CountTextEditAuthoredBytes(context, null, null, candidateContent: candidate);
            if (UsePatternPageScope(key.Page) && key.Page.Copied is { } copied)
                bytes = checked(bytes + ReadContentInventoryProgram(context, copied.Contents).Length);
            RequireCapacity(options.MaxContentBytesPerStream, bytes, "MaxContentBytesPerStream", context.Operation.Name);
            return new(candidate, retained, retired);
        }
        finally { candidate = null; selected.Clear(); selected.Capacity = 0; matrices.Clear(); matrices.Capacity = 0; }

        void Append(VectorCommand command)
        {
            context.Work();
            if (candidate!.Last is null || candidate.Last.Count == 32)
            {
                context.Storage(8192); retained = checked(retained + 8192);
                var next = new CommandChunk();
                if (candidate.Last is null) candidate.First = next; else candidate.Last.Next = next;
                candidate.Last = next;
            }
            candidate.Last.Commands[candidate.Last.Count++] = command; candidate.Count++;
        }
    }

    private static int CommandPaintBytes(VectorCommand paint)
        => paint.Operator == VectorOperator.Stroke || paint.Rule == PdfFillRule.Nonzero ? 2 : 3;

    private static long PathEditConstructionBytes(ContentInventoryContext context, VectorCommand[]? construction)
    {
        long bytes = 0; Span<char> buffer = stackalloc char[256];
        if (construction is not null) foreach (var command in construction)
        { context.Work(); bytes = checked(bytes + FormatCommand(command, buffer)); }
        return bytes;
    }

    private static void ValidatePathEditPoints(ContentInventoryContext context, VectorCommand[]? construction, PathEditMatrix matrix)
    {
        if (construction is null) return;
        foreach (var command in construction)
        {
            context.Work();
            if (command.Operator == VectorOperator.Close) continue;
            Check(command.X, command.Y);
            if (command.Operator == VectorOperator.Curve) { Check(command.X2, command.Y2); Check(command.X3, command.Y3); }
        }
        void Check(decimal x, decimal y)
        {
            context.Work();
            double px = matrix.A * (double)x + matrix.C * (double)y + matrix.E;
            double py = matrix.B * (double)x + matrix.D * (double)y + matrix.F;
            if (!double.IsFinite(px) || !double.IsFinite(py)) throw context.Unsupported();
        }
    }

    private CopiedTextEdit StageCopiedPathEdit(ContentInventoryContext context, ContentSelectionKey key,
        VectorCommand[]? construction)
    {
        var copied = key.Page.Copied!;
        int initial = 0;
        if (!UsePatternPageScope(key.Page))
        {
            if (key.Page.HasScale) { context.Command(); context.Command(); initial = 2; }
            initial = ReadStampContentInventory(context, key.Page, initial, PdfStampLayer.Underlay);
            if (key.Page.Stamps is not null) { context.Command(); initial++; }
        }
        var invocation = ReadRootPathInvocation(context, copied, key.Ordinal, initial);
        if (construction is not null && invocation.Clip) throw context.Unsupported();
        ValidatePathEditPoints(context, construction, invocation.Matrix);
        bool retainConstruction = construction is null && invocation.Clip;
        long removed = 0;
        if (!retainConstruction) foreach (var span in invocation.Construction)
        { context.Work(); removed = checked(removed + span.End - span.Start); }
        long inserted = checked(PathEditConstructionBytes(context, construction)
            + (construction is null ? 2 : invocation.Paint.Length + 1)
            + (retainConstruction ? 0 : invocation.Construction.Length));
        RequireCapacity(options.MaxContentEditReplacementBytes, inserted, "MaxContentEditReplacementBytes", context.Operation.Name);
        long length = checked(invocation.Program.Length - removed - (invocation.PaintEnd - invocation.PaintStart) + inserted);
        RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", context.Operation.Name);
        if (length > Array.MaxLength) throw ContentLimit("MaxContentBytesPerStream", context.Operation.Name);
        if (UsePatternPageScope(key.Page))
            RequireCapacity(options.MaxContentBytesPerStream, checked(length + CountTextEditAuthoredBytes(context, null, null)),
                "MaxContentBytesPerStream", context.Operation.Name);
        int extra = checked((construction?.Length ?? 0) - (retainConstruction ? 0 : invocation.Construction.Length));
        RequireCapacity(options.MaxContentCommandsPerPage, checked(DrawingCommandCount(key.Page) + extra),
            "MaxContentCommandsPerPage", context.Operation.Name);
        RequireCapacity(options.MaxIndirectObjects, 3L + pageCount + (documentInfo is null ? 0 : 1)
            + contentPageCount + usedFontObjectCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount,
            "MaxIndirectObjects", context.Operation.Name);
        if (copied.Batch.Objects.Length >= Array.MaxLength) throw ContentLimit("MaxIndirectObjects", context.Operation.Name);
        int count = copied.Batch.Objects.Length + 1;
        long direct = checked(384L + ImportArrayStorage(1, 16) + ImportArrayStorage(6, 1));
        long retained = checked(ImportArrayStorage(count, IntPtr.Size) + 128 + direct + ImportArrayStorage((int)length, 1));
        context.Storage(retained);
        byte[] bytes = new byte[(int)length];
        context.Operation.OwnPlaintext(bytes);
        int sourceAt = 0, outputAt = 0;
        if (!retainConstruction) foreach (var span in invocation.Construction)
        {
            Copy(span.Start); bytes[outputAt++] = (byte)'\n'; sourceAt = span.End;
        }
        Copy(invocation.PaintStart);
        Span<char> buffer = stackalloc char[256];
        if (construction is not null) foreach (var command in construction)
        {
            context.Work(); int n = FormatCommand(command, buffer);
            for (int i = 0; i < n; i++) { context.Work(); bytes[outputAt++] = checked((byte)buffer[i]); }
        }
        string paint = construction is null ? "n" : invocation.Paint;
        foreach (char c in paint) { context.Work(); bytes[outputAt++] = checked((byte)c); }
        bytes[outputAt++] = (byte)'\n'; sourceAt = invocation.PaintEnd;
        Copy(invocation.Program.Length);
        if (outputAt != bytes.Length) throw new InvalidOperationException("Path program length mismatch.");
        var node = new CopiedPdfObject(count - 1, CopiedPdfStreamKind.Content)
        {
            Value = new(CopiedPdfKind.Dictionary, entries:
                [new("Length"u8.ToArray(), new(CopiedPdfKind.Number, length, length))]),
            Stream = bytes, ContentEditStorage = direct
        };
        var objects = new CopiedPdfObject[count];
        for (int i = 0; i < count - 1; i++) { context.Work(); objects[i] = copied.Batch.Objects[i]; }
        objects[^1] = node;
        var page = copied with { Contents = new(CopiedPdfKind.Reference, target: node),
            ContentCommands = checked(copied.ContentCommands + extra) };
        return new(objects, page, retained, ImportArrayStorage(count - 1, IntPtr.Size));

        void Copy(int until)
        {
            while (sourceAt < until)
            {
                int n = Math.Min(1024, until - sourceAt); context.Work(n);
                invocation.Program.AsSpan(sourceAt, n).CopyTo(bytes.AsSpan(outputAt)); sourceAt += n; outputAt += n;
            }
        }
    }
}
