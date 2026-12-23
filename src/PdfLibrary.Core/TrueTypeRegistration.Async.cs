using System.Diagnostics;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private const long AsyncFontTemporaryStorage = 2048 + 72;

    public Task<PdfFont> EmbedTrueTypeFontAsync(Stream source, PdfFontOptions? options = null,
        CancellationToken cancellationToken = default)
        => RegisterFontAsync(source, options, cancellationToken);

    private Task<PdfFont> RegisterFontAsync(Stream source, PdfFontOptions? options, CancellationToken cancellationToken,
        bool openType = false, int faceIndex = -1, PdfFontCollectionOptions? collection = null, string operation = "EmbedTrueTypeFontAsync")
    {
        ArgumentNullException.ThrowIfNull(source);
        options = SnapshotFontOptions(options ?? new PdfFontOptions());
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxInputBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTables);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxGlyphs);
        var inputLimit = collection?.MaxInputBytes ?? options.MaxInputBytes;
        var tableLimit = options.MaxTables;
        var glyphLimit = options.MaxGlyphs;
        var leaveOpen = options.LeaveOpen;
        EnterOperation(operation, AuthorizationAccess.General);
        try { return RegisterTrueTypeAsync(source, inputLimit, tableLimit, glyphLimit, leaveOpen, options, cancellationToken, openType, faceIndex, collection, operation); }
        catch (Exception primary)
        {
            // The private async method has not acquired the source if startup itself fails.
            ExitOperation();
            return Task.FromException<PdfFont>(primary);
        }
    }

    private async Task<PdfFont> RegisterTrueTypeAsync(Stream source, long inputLimit,
        int tableLimit, int glyphLimit, bool leaveOpen, PdfFontOptions registrationOptions, CancellationToken token, bool openType, int faceIndex,
        PdfFontCollectionOptions? collection, string operation)
    {
        long started = 0, work = 0, retained = 0, slotStorage = 0, asyncStorage = 0;
        var acquired = false;
        var disposalAttempted = false;
        var committed = false;
        Exception? primary = null;
        byte[] program = [];
        byte[]? probe = null;
        PdfFont? font = null;
        FontMetrics? metrics = null;
        UnicodeTrueTypeValidationResult? unicode = null;
        PdfFont[]? nextFonts = null;
        PdfFontOptions? snapshot = null;
        try
        {
            started = Stopwatch.GetTimestamp();
            ThrowIfDisposed(); Check();
            if (!source.CanRead) throw new ArgumentException("Font source must be readable.", nameof(source));
            acquired = true;
            Check();
            if (fonts.Length + copiedFontCount >= options.MaxFonts) throw FontLimit("MaxFonts");
            Reserve(8192 + 64); retained = 8192 + 64;
            Reserve(AsyncFontTemporaryStorage); asyncStorage = AsyncFontTemporaryStorage;
            probe = new byte[1];
            snapshot = registrationOptions;
            var length = 0;
            while (true)
            {
                Check();
                if (length == inputLimit)
                {
                    Charge(1);
                    var extra = await source.ReadAsync(probe.AsMemory(0, 1), token).ConfigureAwait(false);
                    Check();
                    if (extra is < 0 or > 1) throw new IOException("Invalid font source read count.");
                    if (extra != 0) throw FontLimit("MaxInputBytes");
                    break;
                }
                if (length == program.Length)
                {
                    var capacity = (int)Math.Min(Math.Min(inputLimit, Array.MaxLength), Math.Max(1024L, 2L * program.Length));
                    if (capacity <= program.Length) throw FontLimit("MaxInputBytes");
                    var nextStorage = ArrayStorage(capacity);
                    Reserve(nextStorage);
                    byte[]? next = null;
                    try
                    {
                        next = new byte[capacity];
                        for (var at = 0; at < length; at += 1024)
                        {
                            var count = Math.Min(1024, length - at);
                            Check(); Charge(count);
                            program.AsSpan(at, count).CopyTo(next.AsSpan(at));
                        }
                        var previousStorage = program.Length == 0 ? 0 : ArrayStorage(program.Length);
                        program = next; next = null;
                        liveStorage -= previousStorage;
                        retained += nextStorage - previousStorage;
                    }
                    catch { next = null; liveStorage -= nextStorage; throw; }
                }
                var requested = (int)Math.Min(Math.Min(1024, program.Length - length), inputLimit - length);
                Charge(requested);
                var read = await source.ReadAsync(program.AsMemory(length, requested), token).ConfigureAwait(false);
                Check();
                if (read < 0 || read > requested) throw new IOException("Invalid font source read count.");
                if (read == 0) break;
                length += read;
            }
            if (collection is not null)
            {
                var selected = ExtractCollectionFont(program, length, faceIndex, collection, Charge, Reserve, amount => liveStorage -= amount, operation);
                var oldStorage = ArrayStorage(program.Length);
                program = selected; length = selected.Length;
                liveStorage -= oldStorage; retained += ArrayStorage(length) - oldStorage;
            }
            long metricsStorage;
            metrics = openType && length >= 4 && FontU32(program, 0) == 0x00010000
                ? ValidateUnicodeFontProgram(program, length, snapshot, token, started, ref work, out metricsStorage, out unicode, operation)
                : ValidateFontProgram(program, length, snapshot, token, started, ref work, out metricsStorage, operation, openType);
            retained += metricsStorage;
            if (unicode is null && snapshot.EmbeddingMode == PdfFontEmbeddingMode.Subset) ValidateSubsetProfile(program, length, token, started, ref work, operation);
            font = new PdfFont(this, program, length) { Metrics = metrics, Options = snapshot, Unicode = unicode };
            unicode = null;
            metrics = null;
            var nextSlotStorage = ArrayStorage(fonts.Length + 1, 8);
            Reserve(nextSlotStorage); slotStorage = nextSlotStorage;
            nextFonts = new PdfFont[fonts.Length + 1];
            for (var index = 0; index < fonts.Length; index++) { Check(); Charge(1); nextFonts[index] = fonts[index]; }
            nextFonts[^1] = font;
            if (!leaveOpen)
            {
                disposalAttempted = true;
                await source.DisposeAsync().ConfigureAwait(false);
            }
            Check();
            var oldSlotStorage = fonts.Length == 0 ? 0 : ArrayStorage(fonts.Length, 8);
            fonts = nextFonts;
            liveStorage -= oldSlotStorage + 64;
            retained = slotStorage = 0;
            committed = true;
            return font;
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            try
            {
                if (acquired && !leaveOpen && !disposalAttempted)
                {
                    disposalAttempted = true;
                    try { await source.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception) when (primary is not null)
                    {
                        try { primary.Data["PdfLibrary.CleanupFailed"] = true; }
                        catch (Exception) { /* Optional diagnostics cannot replace the primary error. */ }
                    }
                }
            }
            finally
            {
                if (!committed) font?.Release();
                unicode?.Dispose(); unicode = null;
                font = null; metrics = null; nextFonts = null; program = []; probe = null; snapshot = null; source = null!;
                liveStorage -= retained + slotStorage + asyncStorage;
                ExitOperation();
            }
        }

        void Check() => CheckBoundary(token, started, options.Deadline, operation);
        void Charge(long amount) => ChargeFontWork(amount, ref work, token, started, operation);
        void Reserve(long amount)
        {
            Check();
            if (amount > options.MaxAccountedStorageBytes - liveStorage) throw FontLimit("MaxAccountedStorageBytes");
            liveStorage += amount;
        }
        PdfException FontLimit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
    }
}
