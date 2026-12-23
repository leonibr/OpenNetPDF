namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class AttachmentOwnedDecoder : IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        private readonly Action<long> charge;
        private readonly string operation;
        private readonly Action<long>? signedStorage;
        private readonly Action<long>? decoded;
        private Action<long, bool, long>? production;
        private ReaderBudget? budget;
        private MemoryStream? source;
        private FilterChainContentCursor? cursor;
        private byte[]? raw;
        private int position;
        private long observedStorage, wrapperStorage;
        private bool ended;

        internal AttachmentOwnedDecoder(PdfDocumentBuilder owner, CopiedPdfObject content,
            Action<long> charge, CancellationToken token, long started, TimeSpan deadline, string operation,
            Action<long, bool, long> production, Action<long>? signedStorage = null,
            Action<long>? decoded = null,long? perStreamLimit=null)
        {
            this.owner = owner; this.charge = charge; this.operation = operation; this.production = production;
            this.signedStorage = signedStorage; this.decoded = decoded;
            Charge(1);
            const long initialStorage = 20_480, wrapper = 1024;
            RequireCapacity(owner.options.MaxAccountedStorageBytes - owner.liveStorage,
                initialStorage + wrapper, "MaxAccountedStorageBytes", operation);
            ChangeStorage(initialStorage + wrapper);
            observedStorage = initialStorage; wrapperStorage = wrapper;
            try
            {
                raw = content.Stream ?? throw new InvalidOperationException("An admitted copied content stream is missing.");
                if (content.StreamKind != CopiedPdfStreamKind.EmbeddedFile)
                    throw new InvalidOperationException("An admitted embedded file payload is required.");
                Charge(initialStorage + wrapper);
                source = new MemoryStream(raw, false);
                var filters = Optional(content.Value, "Filter");
                var parameters = Optional(content.Value, "DecodeParms");
                if (filters is not null) filters = Resolve(filters);
                // These immutable headers were admitted before import. Reuse their
                // actual chain extent rather than imposing lower reader defaults.
                var filterCount = filters?.Kind == CopiedPdfKind.Array ? filters.Items.Length : 1;
                budget = new ReaderBudget(new PdfOpenOptions
                {
                    LeaveOpen = true, MaxInputBytes = Math.Max(1L, raw.Length),
                    MaxFilterChainLength = Math.Max(1, filterCount),
                    MaxPredictorRowBytes = (int)Math.Min(int.MaxValue, owner.options.MaxAccountedStorageBytes),
                    MaxContentBytesPerStream = perStreamLimit??owner.options.MaxContentBytesPerStream,
                    MaxLifetimeContentBytes = owner.options.MaxLifetimeContentBytes,
                    MaxAccountedStorageBytes = owner.options.MaxAccountedStorageBytes,
                    MaxWorkPerOperation = owner.options.MaxWorkPerOperation,
                    MaxLifetimeWork = owner.options.MaxLifetimeWork, Deadline = deadline
                }, source, raw.Length, token, started, operationName: operation);
                budget.AttachOwnedBudget(Charge, Storage, Decoded);
                if (filters is null || Resolve(filters).Kind == CopiedPdfKind.Null)
                {
                    RequireCapacity(perStreamLimit??owner.options.MaxContentBytesPerStream, raw.Length, "MaxContentBytesPerStream", operation);
                    budget.AttachmentProduction = production;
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
                budget.AttachmentProduction = production;
            }
            catch (Exception primary)
            {
                try { Dispose(); }
                catch { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
                if (primary is PdfException pdf) throw Diagnostic(pdf);
                throw;
            }
        }

        internal int Read(Span<byte> destination)
        {
            ObjectDisposedException.ThrowIf(budget is null, this);
            if (destination.Length > 1024) throw new ArgumentOutOfRangeException(nameof(destination));
            try
            {
                Charge(1);
                if (ended || destination.IsEmpty) return 0;
                if (cursor is null)
                {
                    var count = Math.Min(destination.Length, raw!.Length - position);
                    if (count == 0) { ended = true; return 0; }
                    raw.AsSpan(position, count).CopyTo(destination); position += count;
                    // Report real copied bytes before a subsequent quota or cancel
                    // failure; this does not precharge a declared encoded Length.
                    production!(position, true, 0);
                    budget.Work(count); Decoded(count);
                    return count;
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
            catch (PdfException error) { throw Diagnostic(error); }
        }

        private PdfException Diagnostic(PdfException error)
        {
            // This is already-owned memory, without a source-file byte offset.
            var result = new PdfException(error.Code, operation, error.LimitName,
                error.Code == "ResourceLimitExceeded" ? "PDF-080" : "PDF-023");
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) result.Data["PdfLibrary.CleanupFailed"] = true;
            return result;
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
            var next = checked(observedStorage + amount);
            ChangeStorage(amount); observedStorage = next;
        }
        private void ChangeStorage(long amount)
        {
            if (signedStorage is not null) signedStorage(amount);
            else owner.liveStorage += amount;
        }
        private void Decoded(long amount)
        {
            Charge(1);
            if (decoded is not null) { decoded(amount); return; }
            RequireCapacity(owner.options.MaxLifetimeContentBytes - owner.lifetimeContentBytes,
                amount, "MaxLifetimeContentBytes", operation);
            owner.lifetimeContentBytes += amount;
        }
        private CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            for (var depth = 0; value.Kind == CopiedPdfKind.Reference; depth++)
            {
                Charge(1);
                if (depth >= owner.options.MaxIndirectObjects) throw new InvalidOperationException("An admitted copied resource contains a reference cycle.");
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
                else if (CopiedKey(entry.Name, "Colors", Charge)) colors = number;
                else if (CopiedKey(entry.Name, "BitsPerComponent", Charge)) bits = number;
                else if (CopiedKey(entry.Name, "Columns", Charge)) columns = number;
                else Unsupported();
            }
            if (predictor is not (1 or 2 or >= 10 and <= 15)) Unsupported();
            if (predictor == 1) return null;
            if (bits is not (1 or 2 or 4 or 8 or 16)) Unsupported();
            var maxBits = (long)budget!.Limits.MaxPredictorRowBytes * 8;
            if (colors > maxBits / bits || columns > maxBits / bits / colors)
                throw ContentLimit("MaxPredictorRowBytes", operation);
            var samples = checked(colors * columns); var rowBits = checked(samples * bits); var pixelBits = checked(colors * bits);
            return new((int)bits, colors, samples, checked((int)((rowBits + 7) / 8)),
                (int)predictor, checked((int)((pixelBits + 7) / 8)));
        }
        private void Unsupported() => throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-023");

        public void Dispose()
        {
            var reader = budget; if (reader is null && wrapperStorage == 0) return;
            try { var current = cursor; cursor = null; current?.Dispose(); }
            finally
            {
                raw = null; production = null;
                if (reader is not null) reader.AttachmentProduction = null;
                try
                {
                    if (reader is not null) reader.ReleaseAllStorage();
                    else { ChangeStorage(-observedStorage); observedStorage = 0; }
                }
                finally
                {
                    reader?.DetachOwnedBudget(); budget = null;
                    source?.Dispose(); source = null;
                    ChangeStorage(-wrapperStorage); wrapperStorage = 0;
                }
            }
        }
    }
}
