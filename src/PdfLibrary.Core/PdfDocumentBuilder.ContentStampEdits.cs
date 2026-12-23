namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private PdfContentEditReport EditSelectedStampText(PatternOperation operation, ContentSelectionKey key,
        TextStamp selected, string replacement, CancellationToken token)
    {
        using var context = new ContentInventoryContext(this, operation, key.Page, token);
        if (selected.ShapedRun is not null || selected.Paragraph is not null) throw context.Unsupported();
        var metrics = selected.Font?.Use.Font.Metrics ?? throw context.Unsupported();
        int width = metrics.IsCff ? 1 : 2;
        long encodedLength = checked((long)replacement.Length * width);
        RequireCapacity(options.MaxContentEditReplacementBytes, encodedLength, "MaxContentEditReplacementBytes", operation.Name);
        if (encodedLength > Array.MaxLength || (long)selected.Codes.Length * width > Array.MaxLength)
            throw ContentLimit("MaxContentEditReplacementBytes", operation.Name);
        context.Storage(checked(ImportArrayStorage((int)encodedLength, 1) + ImportArrayStorage(selected.Codes.Length * width, 1)));
        var codes = new byte[(int)encodedLength]; var originalCodes = new byte[selected.Codes.Length * width];
        for (int i = 0; i < replacement.Length; i++)
        {
            context.Work(); int code = replacement[i];
            if (metrics.Glyphs[code - 32] == 0) throw context.Unsupported();
            Put(codes, i, code);
        }
        for (int i = 0; i < selected.Codes.Length; i++)
        { context.Work(); Put(originalCodes, i, selected.Codes[i]); }
        CopiedPdfValue original = new(CopiedPdfKind.String, bytes: originalCodes);
        string op = "Tj";
        if (selected.EditShow is { } previous)
        {
            context.Storage(ImportArrayStorage(previous.Length, 1)); var previousBytes = new byte[previous.Length];
            for (int i = 0; i < previous.Length; i++) { context.Work(); previousBytes[i] = checked((byte)previous[i]); }
            using var tokens = new ContentInventoryTokens(context, previousBytes);
            original = tokens.Read(tokens.Next());
            if (tokens.Next().Text != "TJ" || tokens.Next().Text.Length != 0) throw context.Malformed();
            op = "TJ";
        }
        var matrix = new EditTextMatrix((double)selected.Cosine, (double)selected.Sine,
            -(double)selected.Sine, (double)selected.Cosine, (double)selected.X, (double)selected.Y);
        var state = new EditTextState(null, Size: (double)selected.Size, Scale: 1, Matrix: matrix, LineMatrix: matrix);
        string show = BuildCompensatedShow(context, null, original, op, state, codes,
            code => code is >= 32 and <= 126 && metrics.Glyphs[code - 32] != 0
                ? (double)SerializedMetric(metrics.Widths[code - 32]) : throw context.Unsupported(), width);
        long editStorage = checked(256L + 2L * (show.Length + replacement.Length));
        // BuildCompensatedShow has already reserved its owned show string.
        context.Storage(checked(128L + 2L * replacement.Length + ArrayStorage(replacement.Length, 2)));
        var retainedCodes = new ushort[replacement.Length];
        for (int i = 0; i < replacement.Length; i++) { context.Work(); retainedCodes[i] = replacement[i]; }
        string text = string.Create(replacement.Length, (replacement, context), static (output, data) =>
        { for (int i = 0; i < output.Length; i++) { data.context.Work(); output[i] = data.replacement[i]; } });
        long retained = checked(editStorage + ArrayStorage(retainedCodes.Length, 2));
        TextStamp? head = null, tail = null;
        bool found = false;
        for (var source = key.Page.Stamps; source is not null; source = source.Next)
        {
            context.Work(); context.Storage(StampStorage); retained = checked(retained + StampStorage);
            bool change = ReferenceEquals(source, selected); found |= change;
            var copy = new TextStamp(source.Font, source.Transparency, change ? retainedCodes : source.Codes,
                source.Layer, source.X, source.Y, source.Size, source.Cosine, source.Sine, source.Red, source.Green, source.Blue)
            { ShapedRun = source.ShapedRun, Paragraph = source.Paragraph, ParagraphOwner = source.ParagraphOwner,
                FlattenPaint = source.FlattenPaint,
                EditShow = change ? show : source.EditShow, EditedText = change ? text : source.EditedText,
                EditStorage = change ? editStorage : source.EditStorage };
            if (tail is null) head = copy; else tail.Next = copy; tail = copy;
        }
        if (!found) throw new InvalidOperationException("The selected stamp changed.");
        context.Storage(256);
        var candidate = key.Page with { Stamps = head, LastStamp = tail };
        for (int side = 0; side < 2; side++)
            RequireCapacity(options.MaxContentBytesPerStream, CountPageFrame(candidate, side == 0, context.Work),
                "MaxContentBytesPerStream", operation.Name);
        RequireCapacity(options.MaxContentCommandsPerPage, PageCommandCount(candidate), "MaxContentCommandsPerPage", operation.Name);
        long stampBytes = 0;
        for (var stamp = head; stamp is not null; stamp = stamp.Next)
        {
            context.Work(); if (!ReferenceEquals(stamp.Codes, retainedCodes)) continue;
            EmitStamp(stamp, fragment => { context.Work(fragment.Length); stampBytes = checked(stampBytes + fragment.Length); }, context.Work);
            break;
        }
        RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, stampBytes, "MaxLifetimeContentBytes", operation.Name);
        long generation = checked(key.Page.EditGeneration + 1);
        context.Storage(128); var report = new PdfContentEditReport(key.Page.Index, 1);
        operation.Check();
        operation.CommitRetained(retained);
        key.Page.Stamps = head; key.Page.LastStamp = tail;
        key.Page.EditGeneration = generation;
        lifetimeContentBytes += stampBytes;
        // Old stamp nodes/payloads may remain in stale selections. Their storage
        // stays conservatively accounted until the builder is disposed.
        return report;

        void Put(byte[] bytes, int index, int code)
        { if (width == 1) bytes[index] = checked((byte)code); else { bytes[index * 2] = (byte)(code >> 8); bytes[index * 2 + 1] = (byte)code; } }
    }
}
