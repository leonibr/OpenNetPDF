using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class ContentInventoryTokens : IDisposable
    {
        private readonly ContentInventoryContext context;
        private MemoryStream? stream;
        private ReaderBudget? budget;
        private PdfLexer? lexer;
        private long storage;
        internal ContentInventoryTokens(ContentInventoryContext context, byte[] bytes)
        {
            this.context = context; context.Storage(18432); storage = 18432;
            try
            {
                stream = new(bytes, false);
                var options = context.Owner.options;
                budget = new(new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = Math.Max(1, bytes.Length),
                    MaxDocumentInfoBytes = Math.Max(1, bytes.Length), MaxTokenBytes = Math.Max(1, bytes.Length),
                    MaxCollectionEntries = options.MaxContentCommandsPerPage,
                    MaxDirectNesting = options.MaxContentCommandsPerPage,
                    MaxAccountedStorageBytes = options.MaxAccountedStorageBytes, MaxWorkPerOperation = options.MaxWorkPerOperation,
                    MaxLifetimeWork = options.MaxLifetimeWork, Deadline = options.Deadline },
                    stream, bytes.Length, context.Token, context.Started, operationName: context.Operation.Name);
                budget.AttachOwnedBudget(context.Work, ChangeStorage, static _ => { });
                lexer = new(budget);
            }
            catch { Dispose(); throw; }
        }
        private void ChangeStorage(long delta) { context.Storage(delta); storage += delta; }
        internal PdfLexer.Token Next()
        {
            try { return lexer!.Next(); }
            catch (PdfException error) when (error.SourceOffset is not null) { throw OwnedFailure(error); }
        }
        internal int Position => checked((int)lexer!.Position);
        private PdfException OwnedFailure(PdfException error)
        {
            var result = new PdfException(error.Code, context.Operation.Name, error.LimitName, error.FeatureId);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) result.Data["PdfLibrary.CleanupFailed"] = true;
            return result;
        }
        private sealed class ValueFrame(bool dictionary)
        {
            internal readonly bool Dictionary = dictionary;
            internal readonly List<CopiedPdfValue> Items = new();
            internal readonly List<CopiedPdfEntry> Entries = new();
            internal byte[]? Key;
        }
        internal bool IsValue(PdfLexer.Token token)
            => token.Text is "[" or "<<" or "(" or "<" or "true" or "false" or "null"
                || token.Text.StartsWith('/') || token.Text.Length != 0 && token.Text[0] is >= '0' and <= '9' or '+' or '-' or '.';
        internal CopiedPdfValue Read(PdfLexer.Token first)
        {
            var frames = new List<ValueFrame>(); context.Storage(64);
            var token = first;
            try
            {
                while (true)
                {
                    context.Work(); CopiedPdfValue? value = null;
                    if (token.Text is "[" or "<<")
                    {
                        context.Storage(256); context.Grow(frames, frames.Count + 1);
                        frames.Add(new(token.Text == "<<")); token = Next(); continue;
                    }
                    if (token.Text is "]" or ">>")
                    {
                        if (frames.Count == 0) throw context.Malformed();
                        var frame = frames[^1]; frames.RemoveAt(frames.Count - 1);
                        if ((token.Text == ">>") != frame.Dictionary || frame.Key is not null) throw context.Malformed();
                        context.Storage(128);
                        if (frame.Dictionary)
                        {
                            context.Storage(ImportArrayStorage(frame.Entries.Count, 16));
                            value = new(CopiedPdfKind.Dictionary, entries: frame.Entries.ToArray());
                        }
                        else
                        {
                            context.Storage(ImportArrayStorage(frame.Items.Count, IntPtr.Size));
                            value = new(CopiedPdfKind.Array, items: frame.Items.ToArray());
                        }
                        frame.Items.Clear(); frame.Entries.Clear();
                    }
                    else
                    {
                        context.Storage(128);
                        if (token.Text is "(" or "<") value = new(CopiedPdfKind.String,
                            bytes: token.Text == "(" ? lexer!.ReadLiteralText(token.Offset) : lexer!.ReadHexText(token.Offset));
                        else if (token.Text.StartsWith('/')) value = new(CopiedPdfKind.Name, bytes: NameBytes(token.Text));
                        else if (token.Text == "null") value = new(CopiedPdfKind.Null);
                        else if (token.Text is "true" or "false") value = new(CopiedPdfKind.Boolean, integer: token.Text == "true" ? 1 : 0);
                        else
                        {
                            if (!double.TryParse(token.Text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                                CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number)) throw context.Malformed();
                            long? integer = long.TryParse(token.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole) ? whole : null;
                            value = new(CopiedPdfKind.Number, integer, number);
                        }
                    }
                    if (frames.Count == 0) return value;
                    var parent = frames[^1];
                    if (parent.Dictionary)
                    {
                        if (parent.Key is null) { if (value.Kind != CopiedPdfKind.Name) throw context.Malformed(); parent.Key = value.Bytes; }
                        else
                        {
                            foreach (var entry in parent.Entries)
                            { context.Work(1L + entry.Name.Length + parent.Key.Length); if (entry.Name.AsSpan().SequenceEqual(parent.Key)) throw context.Malformed(); }
                            context.Grow(parent.Entries, parent.Entries.Count + 1); parent.Entries.Add(new(parent.Key, value)); parent.Key = null;
                        }
                    }
                    else { context.Grow(parent.Items, parent.Items.Count + 1); parent.Items.Add(value); }
                    token = Next(); if (token.Text.Length == 0) throw context.Malformed();
                }
            }
            catch (PdfException error) when (error.SourceOffset is not null) { throw OwnedFailure(error); }
            finally { foreach (var frame in frames) { frame.Items.Clear(); frame.Entries.Clear(); frame.Key = null; } frames.Clear(); }
        }
        private byte[] NameBytes(string name)
        {
            int count = 0;
            for (int i = 1; i < name.Length; i++) { context.Work(); if (name[i] == '#') { if (i > name.Length - 3) throw context.Malformed(); Hex(name[++i]); Hex(name[++i]); } count++; }
            context.Storage(ImportArrayStorage(count, 1)); var bytes = new byte[count]; int at = 0;
            for (int i = 1; i < name.Length; i++)
            {
                context.Work(); int value = name[i];
                if (value == '#') value = (Hex(name[++i]) << 4) | Hex(name[++i]);
                if (value is <= 0 or > 255) throw context.Malformed(); bytes[at++] = (byte)value;
            }
            return bytes;
        }
        private int Hex(char value) => value is >= '0' and <= '9' ? value - '0' : value is >= 'A' and <= 'F' ? value - 'A' + 10
            : value is >= 'a' and <= 'f' ? value - 'a' + 10 : throw context.Malformed();
        public void Dispose()
        { lexer = null; budget = null; stream?.Dispose(); stream = null; long held = storage; storage = 0; context.Storage(-held); }
    }

    private int ContentInventoryOperatorCount(ContentInventoryContext context, string text)
    {
        context.Storage(ImportArrayStorage(text.Length, 1)); var bytes = new byte[text.Length];
        for (int i = 0; i < text.Length; i++) { context.Work(); if (text[i] > 127) throw context.Malformed(); bytes[i] = (byte)text[i]; }
        using var tokens = new ContentInventoryTokens(context, bytes); int count = 0;
        while (true)
        {
            var token = tokens.Next(); if (token.Text.Length == 0) break;
            if (tokens.IsValue(token)) _ = tokens.Read(token); else { context.Work(); count++; }
        }
        return count;
    }
}
