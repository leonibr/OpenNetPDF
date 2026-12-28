using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private PdfFont[] fonts = [];

    public PdfFont EmbedTrueTypeFont(Stream source, PdfFontOptions? options = null,
        CancellationToken cancellationToken = default)
        => RegisterFont(source, options, cancellationToken);

    private PdfFont RegisterFont(Stream source, PdfFontOptions? options, CancellationToken cancellationToken,
        bool openType = false, int faceIndex = -1, PdfFontCollectionOptions? collection = null, string operation = "EmbedTrueTypeFont")
    {
        ArgumentNullException.ThrowIfNull(source);
        options = SnapshotFontOptions(options ?? new PdfFontOptions());
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxInputBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTables);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxGlyphs);
        var inputLimit = collection?.MaxInputBytes ?? options.MaxInputBytes;
        EnterOperation(operation, AuthorizationAccess.General);
        var started = Stopwatch.GetTimestamp();
        long work = 0, retained = 0, slotStorage = 0;
        var acquired = false;
        var disposedSource = false;
        Exception? primary = null;
        byte[] program = [];
        PdfFont? font = null;
        UnicodeTrueTypeValidationResult? unicode = null;
        PdfFont[]? nextFonts = null;
        var committed = false;
        try
        {
            ThrowIfDisposed(); Check();
            if (!source.CanRead) throw new ArgumentException("Font source must be readable.", nameof(source));
            acquired = true;
            Check();
            if (fonts.Length + copiedFontCount >= this.options.MaxFonts) throw FontLimit("MaxFonts");
            Reserve(8192 + 64); retained = 8192 + 64;
            var length = 0;
            while (true)
            {
                Check();
                if (length == inputLimit)
                {
                    Span<byte> probe = stackalloc byte[1];
                    Charge(1);
                    var extra = source.Read(probe); Check();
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
                        program = next;
                        next = null;
                        liveStorage -= previousStorage;
                        retained += nextStorage - previousStorage;
                    }
                    catch { next = null; liveStorage -= nextStorage; throw; }
                }
                var requested = (int)Math.Min(Math.Min(1024, program.Length - length), inputLimit - length);
                Charge(requested);
                var read = source.Read(program.AsSpan(length, requested)); Check();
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
            var metrics = openType && length >= 4 && FontU32(program, 0) == 0x00010000
                ? ValidateUnicodeFontProgram(program, length, options, cancellationToken, started, ref work, out metricsStorage, out unicode, operation)
                : ValidateFontProgram(program, length, options, cancellationToken, started, ref work, out metricsStorage, operation, openType);
            retained += metricsStorage;
            if (unicode is null && options.EmbeddingMode == PdfFontEmbeddingMode.Subset) ValidateSubsetProfile(program, length, cancellationToken, started, ref work, operation);
            font = new PdfFont(this, program, length) { Options = options, Unicode = unicode };
            unicode = null;
            font.Metrics = metrics;
            var nextSlotStorage = ArrayStorage(fonts.Length + 1, 8);
            Reserve(nextSlotStorage);
            slotStorage = nextSlotStorage;
            nextFonts = new PdfFont[fonts.Length + 1];
            for (var i = 0; i < fonts.Length; i++) { Check(); Charge(1); nextFonts[i] = fonts[i]; }
            nextFonts[^1] = font;
            if (!options.LeaveOpen)
            {
                disposedSource = true;
                source.Dispose();
            }
            Check();
            var oldSlotStorage = fonts.Length == 0 ? 0 : ArrayStorage(fonts.Length, 8);
            fonts = nextFonts;
            liveStorage -= oldSlotStorage + 64;
            retained = slotStorage = 0;
            committed = true;
            return font;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (!committed) font?.Release();
            unicode?.Dispose(); unicode = null;
            font = null; nextFonts = null; program = [];
            liveStorage -= retained + slotStorage;
            try
            {
                if (acquired && !options.LeaveOpen && !disposedSource)
                {
                    try { source.Dispose(); }
                    catch (Exception) when (primary is not null)
                    { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }
                }
            }
            finally { ExitOperation(); }
        }

        void Check() => CheckBoundary(cancellationToken, started, this.options.Deadline, operation);
        void Charge(long amount) => ChargeFontWork(amount, ref work, cancellationToken, started, operation);
        void Reserve(long amount)
        {
            Check();
            if (amount > this.options.MaxAccountedStorageBytes - liveStorage) throw FontLimit("MaxAccountedStorageBytes");
            liveStorage += amount;
        }
        PdfException FontLimit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
    }

    private static long ArrayStorage(int capacity, int elementBytes = 1) => (64L + (long)capacity * elementBytes + 7) & ~7L;

    private void ChargeFontWork(long amount, ref long work, CancellationToken token, long started,
        string operation = "EmbedTrueTypeFont")
    {
        CheckBoundary(token, started, options.Deadline, operation);
        importOperation?.Check();
        if (amount > options.MaxWorkPerOperation - work)
            throw new PdfException("ResourceLimitExceeded", operation, "MaxWorkPerOperation", "PDF-080");
        if (amount > options.MaxLifetimeWork - lifetimeWork)
            throw new PdfException("ResourceLimitExceeded", operation, "MaxLifetimeWork", "PDF-080");
        importOperation?.PreflightWork(amount);
        importOperation?.CommitWork(amount);
        work = checked(work + amount);
        lifetimeWork = checked(lifetimeWork + amount);
    }
}
