namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Replaces one selected text occurrence using its existing font and placement.</summary>
    public PdfContentEditReport ReplaceText(PdfContentElement element, string text, CancellationToken cancellationToken = default)
        => EditSelectedText(element, text, nameof(ReplaceText), cancellationToken);

    /// <summary>Removes one selected text occurrence while retaining its text advancement.</summary>
    public PdfContentEditReport RemoveText(PdfContentElement element, CancellationToken cancellationToken = default)
        => EditSelectedText(element, "", nameof(RemoveText), cancellationToken);

    private PdfContentEditReport EditSelectedText(PdfContentElement element, string text, string name, CancellationToken token)
    {
        using var operation = PatternOperation.Begin(this, name, token, AuthorizationAccess.General);
        var key = RequireContentSelection(element, PdfContentElementKind.Text, operation);
        ArgumentNullException.ThrowIfNull(text);
        RequireCapacity(options.MaxTextCodeUnitsPerRun, text.Length, "MaxTextCodeUnitsPerRun", name);
        RequireCapacity(options.MaxLifetimeTextCodeUnits - lifetimeTextUnits, text.Length, "MaxLifetimeTextCodeUnits", name);
        for (int i = 0; i < text.Length; i++)
        {
            operation.Charge(1);
            if (text[i] is < ' ' or > '~') throw new PdfException("UnsupportedFeature", name, featureId: "PDF-024");
        }
        lifetimeTextUnits += text.Length;
        if (key.Program is TextStamp stamp)
            return EditSelectedStampText(operation, key, stamp, text, token);
        if (element.InvocationPath.Count != key.RootScopeDepth + 1)
            return EditNestedContent(operation, key, element, text, null, null, token);
        long nextGeneration = checked(key.Page.EditGeneration + 1);
        operation.Reserve(128);
        var report = new PdfContentEditReport(key.Page.Index, 1);
        if (key.AuthoredText is not null)
        {
            var plan = StageAuthoredTextEdit(operation, key, text, token);
            operation.CommitRetained(plan.Storage);
            plan.Chunk.Commands[plan.Index] = plan.Chunk.Commands[plan.Index] with { Text = plan.Run };
            key.Page.Content!.Bytes = 0; key.Page.Content.EncodedTrailer = 0;
            key.Page.EditGeneration = nextGeneration;
            liveStorage -= plan.ReplacedStorage;
            return report;
        }
        if (key.Page.Copied is not { } copied || !ReferenceEquals(key.Program, copied.Contents))
            throw new PdfException("UnsupportedFeature", name, featureId: "PDF-024");
        var native = StageCopiedTextEdit(operation, key, text, token);
        var plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
            changedPage:key.Page,candidateCopied:native.Page);
        operation.CommitRetained(native.Storage+(plaintext?.Storage??0));
        copied.Batch.Objects = native.Objects;
        key.Page.Copied = native.Page;
        key.Page.EditGeneration = nextGeneration;
        copiedObjectCount++;
        liveStorage -= native.ReplacedStorage;
        plaintext?.Apply();
        return report;
    }

    private readonly record struct CopiedTextEdit(CopiedPdfObject[] Objects, CopiedPdfPage Page, long Storage, long ReplacedStorage);

    private CopiedTextEdit StageCopiedTextEdit(PatternOperation operation, ContentSelectionKey key, string replacement, CancellationToken token)
    {
        using var context = new ContentInventoryContext(this, operation, key.Page, token);
        var copied = key.Page.Copied!;
        int initial = 0;
        if (!UsePatternPageScope(key.Page))
        {
            if (key.Page.HasScale) { context.Command(); context.Command(); initial = 2; }
            initial = ReadStampContentInventory(context, key.Page, initial, PdfStampLayer.Underlay);
            if (key.Page.Stamps is not null) { context.Command(); initial++; }
        }
        RootTextRewrite rewrite;
        try
        {
            rewrite = RewriteCopiedRootText(context, copied, key.Ordinal, replacement, initial, out _,
                selectedStructureMcid: key.StructureOwner is null ? null : key.AuthoredMcid)
                ?? throw new InvalidOperationException("The selected text show is no longer present.");
        }
        catch (PdfException error) when (key.StructureAssociatedPage && context.SelectedAssociatedText
            && error.FeatureId == "PDF-024" && error.Code == "UnsupportedFeature")
        { throw StructureBoundary(operation.Name, "I46-structure-content-edit"); }
        long length = checked((long)rewrite.Start + rewrite.Show.Length + rewrite.Program.Length - rewrite.End);
        RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", operation.Name);
        if (length > Array.MaxLength) throw ContentLimit("MaxContentBytesPerStream", operation.Name);
        if (UsePatternPageScope(key.Page))
            RequireCapacity(options.MaxContentBytesPerStream,
                checked(length + CountTextEditAuthoredBytes(context, null, null)), "MaxContentBytesPerStream", operation.Name);
        int extra = ContentInventoryOperatorCount(context, rewrite.Show) - 1;
        RequireCapacity(options.MaxContentCommandsPerPage, DrawingCommandCount(key.Page) + extra,
            "MaxContentCommandsPerPage", operation.Name);
        RequireCapacity(options.MaxIndirectObjects, 3L + pageCount + (documentInfo is null ? 0 : 1)
            + contentPageCount + usedFontObjectCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount,
            "MaxIndirectObjects", operation.Name);
        if (copied.Batch.Objects.Length >= Array.MaxLength) throw ContentLimit("MaxIndirectObjects", operation.Name);
        int count = copied.Batch.Objects.Length + 1;
        long arrayStorage = ImportArrayStorage(count, IntPtr.Size);
        long directStorage = checked(384L + ImportArrayStorage(1, 16) + ImportArrayStorage(6, 1));
        long retained = checked(arrayStorage + 128 + directStorage + ImportArrayStorage((int)length, 1));
        operation.Reserve(retained);
        operation.Charge(checked(length + count + 64L));
        byte[] bytes = new byte[(int)length];
        operation.OwnPlaintext(bytes);
        Copy(rewrite.Program.AsSpan(0, rewrite.Start), bytes);
        for (int i = 0; i < rewrite.Show.Length; i++) { operation.Charge(1); bytes[rewrite.Start + i] = checked((byte)rewrite.Show[i]); }
        Copy(rewrite.Program.AsSpan(rewrite.End), bytes.AsSpan(rewrite.Start + rewrite.Show.Length));
        var value = new CopiedPdfValue(CopiedPdfKind.Dictionary, entries:
            [new("Length"u8.ToArray(), new(CopiedPdfKind.Number, length, length))]);
        var node = new CopiedPdfObject(count - 1, CopiedPdfStreamKind.Content)
        { Value = value, Stream = bytes, ContentEditStorage = directStorage };
        var objects = new CopiedPdfObject[count];
        for (int i = 0; i < count - 1; i++) { operation.Charge(1); objects[i] = copied.Batch.Objects[i]; }
        objects[^1] = node;
        var page = copied with { Contents = new(CopiedPdfKind.Reference, target: node), ContentCommands = checked(copied.ContentCommands + extra) };
        return new(objects, page, retained, ImportArrayStorage(count - 1, IntPtr.Size));

        void Copy(ReadOnlySpan<byte> source, Span<byte> destination)
        {
            for (int at = 0; at < source.Length; at += 1024)
            { int n = Math.Min(1024, source.Length - at); operation.Charge(n); source.Slice(at, n).CopyTo(destination[at..]); }
        }
    }

    private readonly record struct AuthoredTextEdit(CommandChunk Chunk, int Index, TextRun Run, long Storage, long ReplacedStorage);

    private AuthoredTextEdit StageAuthoredTextEdit(PatternOperation operation, ContentSelectionKey key, string replacement, CancellationToken token,
        EditTextState? inherited = null)
    {
        using var context = new ContentInventoryContext(this, operation, key.Page, token);
        var old = key.AuthoredText!;
        if (old.Shaped is not null) throw context.Unsupported();
        for (var chunk = key.Page.Content?.First; chunk is not null; chunk = chunk.Next)
        {
            for (int i = 0; i < chunk.Count; i++)
            {
                context.Work(); var command = chunk.Commands[i];
                if (!ReferenceEquals(command.Text, old)) continue;
                var state = inherited ?? new EditTextState(null, Scale: 1, Matrix: EditTextMatrix.Identity, LineMatrix: EditTextMatrix.Identity);
                if (key.Page.Copied is { } copied) _ = RewriteCopiedRootText(context, copied, null, "", 0, out state);
                if (state.Rendering >= 4) throw context.Unsupported();
                state = state with { Size = (double)SerializedMetric(old.Size),
                    Matrix = new(1, 0, 0, 1, (double)SerializedMetric(command.X), (double)SerializedMetric(command.Y)),
                    LineMatrix = new(1, 0, 0, 1, (double)SerializedMetric(command.X), (double)SerializedMetric(command.Y)) };
                var metrics = old.Use.Font.Metrics ?? throw context.Unsupported();
                int width = metrics.IsCff ? 1 : 2;
                long encodedLength = checked((long)replacement.Length * width);
                RequireCapacity(options.MaxContentEditReplacementBytes, encodedLength,
                    "MaxContentEditReplacementBytes", operation.Name);
                if (encodedLength > Array.MaxLength || (long)old.Codes.Length * width > Array.MaxLength)
                    throw ContentLimit("MaxContentEditReplacementBytes", operation.Name);
                context.Storage(checked(ImportArrayStorage(replacement.Length * width, 1) + ImportArrayStorage(old.Codes.Length * width, 1)));
                context.Work(checked(encodedLength + (long)old.Codes.Length * width));
                var bytes = new byte[replacement.Length * width]; var originalBytes = new byte[old.Codes.Length * width];
                for (int j = 0; j < replacement.Length; j++)
                {
                    context.Work(); int code = replacement[j]; if (metrics.Glyphs[code - 32] == 0) throw context.Unsupported();
                    if (width == 1) bytes[j] = (byte)code; else { bytes[2 * j] = (byte)(code >> 8); bytes[2 * j + 1] = (byte)code; }
                }
                for (int j = 0; j < old.Codes.Length; j++)
                { context.Work(); int code = old.Codes[j]; if (width == 1) originalBytes[j] = (byte)code; else { originalBytes[2 * j] = (byte)(code >> 8); originalBytes[2 * j + 1] = (byte)code; } }
                CopiedPdfValue sequence = new(CopiedPdfKind.String, bytes: originalBytes); string op = "Tj";
                if (old.EditShow is { } previous)
                {
                    context.Storage(ImportArrayStorage(previous.Length, 1)); var previousBytes = new byte[previous.Length];
                    for (int j = 0; j < previous.Length; j++) { context.Work(); previousBytes[j] = checked((byte)previous[j]); }
                    using var lexer = new ContentInventoryTokens(context, previousBytes);
                    sequence = lexer.Read(lexer.Next()); if (lexer.Next().Text != "TJ" || lexer.Next().Text.Length != 0) throw context.Malformed(); op = "TJ";
                }
                string show = BuildCompensatedShow(context, null, sequence, op, state, bytes,
                    code => code is >= 32 and <= 126 && metrics.Glyphs[code - 32] != 0
                        ? (double)SerializedMetric(metrics.Widths[code - 32]) : throw context.Unsupported(), width);
                long editStorage = checked(256L + 2L * (show.Length + replacement.Length));
                long retained = checked(128L + ArrayStorage(replacement.Length, 2) + editStorage);
                // The formatter already owns and funds the retained show string.
                operation.Reserve(retained - (128L + 2L * show.Length));
                context.Work(replacement.Length);
                var codes = new ushort[replacement.Length];
                for (int j = 0; j < codes.Length; j++) { context.Work(); codes[j] = replacement[j]; }
                string ownedText = string.Create(replacement.Length, (replacement, context), static (output, data) =>
                { for (int j = 0; j < output.Length; j++) { data.context.Work(); output[j] = data.replacement[j]; } });
                var run = new TextRun(old.Use, codes, old.Size, old.ResourceKey)
                { EditShow = show, EditedText = ownedText, EditStorage = editStorage };
                long authoredBytes = CountTextEditAuthoredBytes(context, old, run);
                if (UsePatternPageScope(key.Page) && key.Page.Copied is { } original)
                    authoredBytes = checked(authoredBytes + ReadContentInventoryProgram(context, original.Contents).Length);
                RequireCapacity(options.MaxContentBytesPerStream, authoredBytes, "MaxContentBytesPerStream", operation.Name);
                return new(chunk, i, run, retained, checked(128L + ArrayStorage(old.Codes.Length, 2) + old.EditStorage));
            }
        }
        throw new InvalidOperationException("The selected text show is no longer present.");
    }

    private long CountTextEditAuthoredBytes(ContentInventoryContext context, TextRun? previous, TextRun? replacement,
        CommandChunk? selectedChunk = null, int selectedIndex = 0, VectorCommand? replacementCommand = null,
        PageContent? candidateContent = null)
    {
        // Reuse the actual fragment formatter with one unpublished command at a
        // time, so candidate counting never changes a live command or save plan.
        context.Storage(10_240);
        context.Work(10_240);
        var chunk = new CommandChunk { Count = 1 };
        var content = new PageContent { First = chunk, Last = chunk, Count = 1 };
        long bytes = 0;
        try
        {
            for (var source = (candidateContent ?? context.Page.Content)?.First; source is not null; source = source.Next)
            for (int i = 0; i < source.Count; i++)
            {
                context.Work(); var command = source.Commands[i];
                if (ReferenceEquals(source, selectedChunk) && i == selectedIndex && replacementCommand is { } selected) command = selected;
                else if (previous is not null && ReferenceEquals(command.Text, previous)) command = command with { Text = replacement };
                chunk.Commands[0] = command;
                foreach (var fragment in PatternScopeAuthoredFragments(content, context.Work))
                {
                    context.Work(fragment.Length);
                    bytes = checked(bytes + fragment.Length);
                    RequireCapacity(options.MaxContentBytesPerStream, bytes, "MaxContentBytesPerStream", context.Operation.Name);
                }
                chunk.Commands[0] = default;
            }
            return bytes;
        }
        finally { chunk.Commands[0] = default; content.First = content.Last = null; context.Storage(-10_240); }
    }
}
