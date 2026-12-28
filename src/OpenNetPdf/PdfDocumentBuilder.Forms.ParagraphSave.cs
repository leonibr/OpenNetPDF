namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record FormParagraphAppearance(ParagraphPaint Paint, int[] CodeOffsets);

    private IEnumerable<CopiedPdfObject> FormParagraphAppearances(Action<long> work)
    {
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var obj in batch.Objects)
            {
                work(1);
                if (obj.FormParagraphRecipe is FormParagraphAppearance && (!copiedSaveInventoryPrepared || obj.SaveReachable)) yield return obj;
            }
    }

    private void PrepareFormParagraphStreams(Action<long> work, Action<long> reserve, Action checkpoint)
    {
        foreach (var obj in FormParagraphAppearances(work))
        {
            var recipe = (FormParagraphAppearance)obj.FormParagraphRecipe!;
            var source = obj.Stream ?? throw new InvalidOperationException("An appearance recipe lost its template.");
            var codes = ParagraphCodesFor(recipe.Paint, work);
            if (codes.Length != recipe.CodeOffsets.Length) throw new InvalidOperationException("Appearance glyph count differs.");
            reserve(ImportArrayStorage(source.Length, 1)); var bytes = new byte[source.Length];
            for (int at = 0; at < bytes.Length; at += 1024)
            { int count = Math.Min(1024, bytes.Length - at); work(count); checkpoint(); source.AsSpan(at, count).CopyTo(bytes.AsSpan(at, count)); }
            for (int i = 0; i < codes.Length; i++)
            {
                work(8); int at = recipe.CodeOffsets[i]; ushort code = codes[i];
                if (at < 0 || at > bytes.Length - 4) throw new InvalidOperationException("Appearance code offset differs.");
                bytes[at] = Hex(code >> 12); bytes[at + 1] = Hex((code >> 8) & 15);
                bytes[at + 2] = Hex((code >> 4) & 15); bytes[at + 3] = Hex(code & 15);
            }
            checkpoint(); obj.FormSaveStream = bytes;
        }
        if (authoredStructure is { } structure)
        {
            for (var scope = structure.FirstPage; scope is not null; scope = scope.Next)
            {
                work(1);
                if (!(scope.GeneratedWidgetNormalAppearance || scope.GeneratedWidgetAlternateAppearance)
                    || scope.Stream is not CopiedPdfObject appearance)
                    continue;
                var source = appearance.FormSaveStream ?? appearance.Stream
                    ?? throw new InvalidOperationException("A tagged widget appearance lost its stream bytes.");
                long length = checked((long)source.Length + WidgetNormalStructurePrefix.Length + WidgetNormalStructureSuffix.Length);
                if (length > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "Save");
                if (length > options.MaxAnnotationAppearanceBytes) throw ContentLimit("MaxAnnotationAppearanceBytes", "Save");
                if (length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", "Save");
                reserve(ImportArrayStorage((int)length, 1));
                var wrapped = new byte[(int)length];
                int prefix = WidgetNormalStructurePrefix.Length;
                WidgetNormalStructurePrefix.CopyTo(wrapped);
                for (int at = 0; at < source.Length; at += 1024)
                {
                    int count = Math.Min(1024, source.Length - at);
                    work(count); checkpoint(); source.AsSpan(at, count).CopyTo(wrapped.AsSpan(prefix + at, count));
                }
                checkpoint(); WidgetNormalStructureSuffix.CopyTo(wrapped.AsSpan(prefix + source.Length));
                appearance.FormSaveStream = wrapped;
            }
            for (var scope = structure.FirstPage; scope is not null; scope = scope.Next)
            {
                work(1);
                if (!scope.GeneratedLinkNormalAppearance || scope.Stream is not CopiedPdfObject appearance)
                    continue;
                var source = appearance.Stream
                    ?? throw new InvalidOperationException("A tagged Link appearance lost its stream bytes.");
                long length = checked((long)source.Length + LinkNormalStructurePrefix.Length + LinkNormalStructureSuffix.Length);
                if (length > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "Save");
                if (length > options.MaxAnnotationAppearanceBytes) throw ContentLimit("MaxAnnotationAppearanceBytes", "Save");
                if (length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", "Save");
                reserve(ImportArrayStorage((int)length, 1));
                var wrapped = new byte[(int)length];
                int prefix = LinkNormalStructurePrefix.Length;
                LinkNormalStructurePrefix.CopyTo(wrapped);
                for (int at = 0; at < source.Length; at += 1024)
                {
                    int count = Math.Min(1024, source.Length - at);
                    work(count); checkpoint(); source.AsSpan(at, count).CopyTo(wrapped.AsSpan(prefix + at, count));
                }
                checkpoint(); LinkNormalStructureSuffix.CopyTo(wrapped.AsSpan(prefix + source.Length));
                appearance.FormSaveStream = wrapped;
            }
            for (var scope = structure.FirstPage; scope is not null; scope = scope.Next)
            {
                work(1);
                if (!scope.GeneratedMarkupNormalAppearance || scope.Stream is not CopiedPdfObject appearance)
                    continue;
                var source = appearance.Stream
                    ?? throw new InvalidOperationException("A tagged markup appearance lost its stream bytes.");
                long length = checked((long)source.Length + MarkupNormalStructurePrefix.Length + MarkupNormalStructureSuffix.Length);
                if (length > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "Save");
                if (length > options.MaxAnnotationAppearanceBytes) throw ContentLimit("MaxAnnotationAppearanceBytes", "Save");
                if (length > options.MaxFormAppearanceBytes) throw ContentLimit("MaxFormAppearanceBytes", "Save");
                if (length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", "Save");
                reserve(ImportArrayStorage((int)length, 1));
                var wrapped = new byte[(int)length];
                int prefix = MarkupNormalStructurePrefix.Length;
                MarkupNormalStructurePrefix.CopyTo(wrapped);
                for (int at = 0; at < source.Length; at += 1024)
                {
                    int count = Math.Min(1024, source.Length - at);
                    work(count); checkpoint(); source.AsSpan(at, count).CopyTo(wrapped.AsSpan(prefix + at, count));
                }
                checkpoint(); MarkupNormalStructureSuffix.CopyTo(wrapped.AsSpan(prefix + source.Length));
                appearance.FormSaveStream = wrapped;
            }
        }
        static byte Hex(int value) => (byte)(value < 10 ? '0' + value : 'A' + value - 10);
    }
}
