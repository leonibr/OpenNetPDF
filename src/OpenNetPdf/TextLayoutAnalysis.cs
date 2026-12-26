using System.Diagnostics;

namespace OpenNetPdf;

internal static partial class TextLayoutAnalysis
{
    internal static PdfTextLayout Analyze(PdfPageText source, PdfTextLayoutOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var settings = new Settings(options);
        settings.Validate();
        var budget = new LayoutBudget(settings, cancellationToken);
        return AnalyzeCore(source, settings, budget);
    }

    internal static Settings SnapshotForDocument(PdfTextLayoutOptions? options, PdfPageInfo pageInfo)
    {
        var settings = new Settings(options, pageInfo, "layoutOptions");
        settings.Validate(); return settings;
    }

    internal static PdfTextLayout AnalyzeForOwner(PdfPageText source, Settings settings,
        CancellationToken cancellationToken, Action<long> ownerWork,
        Action<long> ownerStorage, Action ownerCheck)
    {
        var budget = new LayoutBudget(settings, cancellationToken, ownerWork, ownerStorage, ownerCheck);
        return AnalyzeCore(source, settings, budget);
    }

    private static PdfTextLayout AnalyzeCore(PdfPageText source, Settings settings, LayoutBudget budget)
    {
        budget.Check();
        var coordinates = new Coordinates(settings, budget);
        var data = AnalyzeFragments(source, settings, coordinates, budget);
        var words = Array.Empty<PdfTextWord>(); var lines = Array.Empty<PdfTextLine>(); var issues = data.Issues;
        var heights = Array.Empty<double>();
        var blocks = Array.Empty<PdfTextBlock>(); var order = Array.Empty<int>();
        if ((uint)settings.Stage >= (uint)PdfTextLayoutStage.Words)
        {
            var wordData = AnalyzeWords(source, data.Fragments, issues, settings, coordinates, budget);
            words = wordData.Words; lines = wordData.Lines; issues = wordData.Issues; heights = wordData.LineHeights;
            wordData = default;
        }
        if (settings.Stage == PdfTextLayoutStage.ReadingOrder)
        {
            var reading = AnalyzeReadingOrder(source, data.Fragments, lines, issues, heights, settings, budget);
            blocks = reading.Blocks; order = reading.Order; issues = reading.Issues;
            int heightCount = heights.Length; heights = [];
            budget.Release(LayoutBudget.ArrayBytes(heightCount, 8));
        }
        budget.Storage(320); budget.Work(16); budget.Check();
        return new(source, settings.Stage, settings.CoordinateSpace, settings.PageInfo,
            data.Fragments, words, lines, blocks, order, issues);
    }

    private static PdfException Unsupported()
        => new("UnsupportedFeature", "AnalyzeLayout", featureId: "PDF-031");

    private static InvalidOperationException InvalidSource()
        => new("The extracted text has inconsistent UTF16, glyph ranges or finite geometry.");

    internal readonly struct Settings
    {
        internal readonly PdfTextLayoutStage Stage;
        internal readonly PdfTextLayoutCoordinateSpace CoordinateSpace;
        internal readonly PdfTextReadingOrderMode ReadingOrderMode;
        internal readonly PdfParagraphBaseDirection BaseDirection;
        internal readonly PdfPageInfo? PageInfo;
        internal readonly double Angle, BaselineDistance, WordGap, BlockGap;
        internal readonly int MaxTextCodeUnits, MaxGlyphs, MaxFragments, MaxWords,
            MaxLines, MaxBlocks, MaxIssues, MaxLayoutDepth;
        internal readonly long MaxWork, MaxStorage;
        internal readonly TimeSpan Deadline;
        internal readonly string ParameterName;

        internal Settings(PdfTextLayoutOptions? value, PdfPageInfo? documentPage = null,
            string parameterName = "options")
        {
            ParameterName = parameterName;
            Stage = value?.Stage ?? PdfTextLayoutStage.ReadingOrder;
            CoordinateSpace = value?.CoordinateSpace ?? PdfTextLayoutCoordinateSpace.DefaultUserSpace;
            ReadingOrderMode = value?.ReadingOrderMode ?? PdfTextReadingOrderMode.ContentOrder;
            BaseDirection = value?.BaseDirection ?? PdfParagraphBaseDirection.FirstStrong;
            var suppliedPage = value?.PageInfo;
            PageInfo = documentPage ?? suppliedPage;
            Angle = value?.BaselineAngleToleranceDegrees ?? 5;
            BaselineDistance = value?.BaselineDistanceRatio ?? 0.25;
            WordGap = value?.WordGapRatio ?? 0.25;
            BlockGap = value?.BlockGapRatio ?? 1.5;
            MaxTextCodeUnits = value?.MaxTextCodeUnits ?? 1_048_576;
            MaxGlyphs = value?.MaxGlyphs ?? 100_000;
            MaxFragments = value?.MaxFragments ?? 200_000;
            MaxWords = value?.MaxWords ?? 100_000;
            MaxLines = value?.MaxLines ?? 10_000;
            MaxBlocks = value?.MaxBlocks ?? 10_000;
            MaxIssues = value?.MaxIssues ?? 10_000;
            MaxLayoutDepth = value?.MaxLayoutDepth ?? 64;
            MaxWork = value?.MaxWork ?? 10_000_000;
            MaxStorage = value?.MaxAccountedStorageBytes ?? 33_554_432;
            Deadline = value?.Deadline ?? TimeSpan.FromSeconds(30);
            if (documentPage is not null && suppliedPage is not null && !SameLayoutPage(suppliedPage, documentPage))
                throw new ArgumentException("PageInfo does not match the selected document page.", parameterName);
        }

        private static bool SameLayoutPage(PdfPageInfo supplied, PdfPageInfo actual)
            => supplied.PageIndex == actual.PageIndex && supplied.MediaBox == actual.MediaBox
                && supplied.CropBox == actual.CropBox && supplied.Rotation == actual.Rotation
                && supplied.BleedBox == actual.BleedBox && supplied.TrimBox == actual.TrimBox
                && supplied.ArtBox == actual.ArtBox;

        internal void Validate()
        {
            if ((uint)Stage > (uint)PdfTextLayoutStage.ReadingOrder
                || (uint)CoordinateSpace > (uint)PdfTextLayoutCoordinateSpace.DisplaySpace
                || (uint)ReadingOrderMode > (uint)PdfTextReadingOrderMode.Columns
                || (uint)BaseDirection > (uint)PdfParagraphBaseDirection.FirstStrong)
                throw new ArgumentException("A layout enum value is not defined.", ParameterName);
            if (!double.IsFinite(Angle) || Angle < 0 || Angle > 45
                || !double.IsFinite(BaselineDistance) || BaselineDistance < 0
                || !double.IsFinite(WordGap) || WordGap < 0
                || !double.IsFinite(BlockGap) || BlockGap < 0)
                throw new ArgumentException("Layout ratios must be finite and nonnegative; angle tolerance must be in [0,45].", ParameterName);
            if (MaxTextCodeUnits <= 0 || MaxGlyphs <= 0 || MaxFragments <= 0 || MaxWords <= 0
                || MaxLines <= 0 || MaxBlocks <= 0 || MaxIssues <= 0 || MaxLayoutDepth <= 0
                || MaxWork <= 0 || MaxStorage <= 0 || Deadline <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(ParameterName, "Layout limits and deadline must be positive.");
            if (CoordinateSpace == PdfTextLayoutCoordinateSpace.DisplaySpace && PageInfo is null)
                throw new ArgumentException("Display coordinates require PageInfo for the extraction's page.", ParameterName);
        }
    }

    private sealed class LayoutBudget
    {
        private readonly long maxWork, maxStorage, started;
        private readonly TimeSpan deadline;
        private readonly CancellationToken token;
        private readonly Action<long>? ownerWork, ownerStorage;
        private readonly Action? ownerCheck;
        internal readonly Action<long> WorkCallback;
        private long work, storage;
        private int workSinceCheck;

        internal LayoutBudget(Settings settings, CancellationToken token,
            Action<long>? ownerWork = null, Action<long>? ownerStorage = null, Action? ownerCheck = null)
        {
            this.ownerWork = ownerWork; this.ownerStorage = ownerStorage; this.ownerCheck = ownerCheck;
            WorkCallback = Work;
            maxWork = settings.MaxWork; maxStorage = settings.MaxStorage;
            deadline = settings.Deadline; this.token = token;
            started = Stopwatch.GetTimestamp();
            // Operation state, copied settings, callback delegates and bounded
            // stack bookkeeping, rather than unaccounted per-comparison objects.
            Storage(512);
        }

        internal PdfException Limit(string name)
            => new("ResourceLimitExceeded", "AnalyzeLayout", name, "PDF-080");

        internal void Work(long amount)
        {
            if (amount < 0 || amount > maxWork - work) throw Limit("MaxWork");
            while (amount != 0)
            {
                var part = (int)Math.Min(amount, 1024 - workSinceCheck);
                ownerWork?.Invoke(part);
                work += part; amount -= part; workSinceCheck += part;
                if (workSinceCheck == 1024) { Check(); workSinceCheck = 0; }
            }
        }

        internal void Check()
        {
            ownerCheck?.Invoke();
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) > deadline) throw Limit("Deadline");
        }

        internal void Storage(long bytes)
        {
            if (bytes < 0 || bytes > maxStorage - storage) throw Limit("MaxAccountedStorageBytes");
            ownerStorage?.Invoke(bytes);
            storage += bytes;
        }

        internal void Release(long bytes)
        { ownerStorage?.Invoke(-bytes); storage -= bytes; }

        internal T[] Allocate<T>(int count, int elementBytes)
        {
            if ((uint)count > Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
            if (count == 0) return Array.Empty<T>();
            Storage(ArrayBytes(count, elementBytes)); Work(count);
            return new T[count];
        }

        internal static long ArrayBytes(int count, int elementBytes)
            => count == 0 ? 0 : 32L + (long)count * elementBytes;
    }
}
