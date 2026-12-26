using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

internal static partial class TextPattern
{
    internal static PdfTextPatternResult Find(PdfPageText source, string pattern,
        PdfTextPatternOptions? options, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (pattern.Length == 0) throw InvalidPattern();
        var settings = new Settings(options); settings.Validate();
        var budget = new Budget(settings, token); budget.Check();
        if (source.Text is null || source.Glyphs is null) throw InvalidSource();
        if (pattern.Length > settings.PatternUnits) throw budget.Limit("MaxPatternCodeUnits");
        if (source.Text.Length > settings.TextUnits) throw budget.Limit("MaxTextCodeUnits");
        if (source.Glyphs.Count > settings.Glyphs) throw budget.Limit("MaxGlyphs");
        budget.Storage(2048); // Engine, options projection, callback delegates and scalar coordinator.
        var engine = new Engine(source, pattern, settings, budget);
        return engine.Run();
    }

    private static ArgumentException InvalidPattern()
        => new("The pattern does not follow the selected bounded regular-expression grammar.", "pattern");
    private static InvalidOperationException InvalidSource()
        => new("The extracted text has inconsistent UTF16, glyph ranges or finite geometry.");
    private static PdfException Unsupported()
        => new("UnsupportedFeature", "FindPattern", featureId: "PDF-031");

    private readonly struct Settings
    {
        internal readonly int PatternUnits, Depth, States, TextUnits, Glyphs, Matches;
        internal readonly long Work, Storage;
        internal readonly TimeSpan Deadline;
        internal Settings(PdfTextPatternOptions? value)
        {
            PatternUnits = value?.MaxPatternCodeUnits ?? 4096; Depth = value?.MaxPatternDepth ?? 64;
            States = value?.MaxAutomatonStates ?? 16_384; TextUnits = value?.MaxTextCodeUnits ?? 1_048_576;
            Glyphs = value?.MaxGlyphs ?? 100_000; Matches = value?.MaxMatches ?? 10_000;
            Work = value?.MaxWork ?? 10_000_000; Storage = value?.MaxAccountedStorageBytes ?? 33_554_432;
            Deadline = value?.Deadline ?? TimeSpan.FromSeconds(30);
        }
        internal void Validate()
        {
            if (PatternUnits <= 0 || Depth <= 0 || States <= 0 || TextUnits <= 0 || Glyphs <= 0
                || Matches <= 0 || Work <= 0 || Storage <= 0 || Deadline <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException("options", "Pattern limits and deadline must be positive.");
        }
    }

    private sealed class Budget
    {
        private readonly Settings settings;
        private readonly CancellationToken token;
        private readonly long started = Stopwatch.GetTimestamp();
        private long work, storage;
        private int untilCheck = 1024;
        internal readonly Action<long> Charge, ChangeStorage;
        internal readonly Action Checkpoint;
        internal Budget(Settings settings, CancellationToken token)
        { this.settings = settings; this.token = token; Charge = Work; ChangeStorage = SignedStorage; Checkpoint = Check; }
        internal long RemainingWork => settings.Work - work;
        internal long RemainingStorage => settings.Storage - storage;
        internal CancellationToken Token => token;
        internal void Check()
        { token.ThrowIfCancellationRequested(); if (Stopwatch.GetElapsedTime(started) >= settings.Deadline) throw Limit("Deadline"); }
        internal void Work(long amount)
        {
            if (amount < 0 || amount > settings.Work - work) throw Limit("MaxWork");
            while (amount != 0)
            {
                int part = (int)Math.Min(amount, untilCheck); work += part; amount -= part; untilCheck -= part;
                if (untilCheck == 0) { Check(); untilCheck = 1024; }
            }
        }
        internal void Storage(long amount)
        { Check(); if (amount < 0 || amount > settings.Storage - storage) throw Limit("MaxAccountedStorageBytes"); storage += amount; }
        internal void Release(long amount) => storage -= amount;
        private void SignedStorage(long amount) { if (amount >= 0) Storage(amount); else Release(-amount); }
        internal PdfException Limit(string cap) => new("ResourceLimitExceeded", "FindPattern", cap, "PDF-080");
        internal static long Bytes<T>(int count) => count == 0 ? 0 : checked((64L + (long)count * Unsafe.SizeOf<T>() + 7L) & ~7L);
        internal T[] Allocate<T>(int count)
        {
            if ((uint)count > Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
            if (count == 0) return [];
            Storage(Bytes<T>(count)); Work(count); return new T[count];
        }
        internal void Grow<T>(ref T[] values, int needed)
        {
            if (needed <= values.Length) return;
            int capacity = (int)Math.Min(Array.MaxLength, Math.Max(needed, Math.Max(16L, values.Length * 2L)));
            if (capacity < needed) throw Limit("MaxAccountedStorageBytes");
            var next = Allocate<T>(capacity);
            for (int i = 0; i < values.Length; i++) { Work(1); next[i] = values[i]; }
            long previous = Bytes<T>(values.Length); values = next; next = null!; Release(previous);
        }
        internal void Drop<T>(ref T[] values) { long bytes = Bytes<T>(values.Length); values = []; Release(bytes); }
    }

    private sealed partial class Engine(PdfPageText source, string pattern, Settings settings, Budget budget)
    {
        private readonly PdfPageText source = source;
        private readonly string pattern = pattern;
        private readonly Settings settings = settings;
        private readonly Budget budget = budget;
        private int position;
        private Node[] nodes = [];
        private int nodeCount;
        private Range[] ranges = [];
        private int rangeCount;
        private State[] states = [];
        private Range[] compiledRanges = [];
        private int stateCount, compiledRangeCount, entry;
        private int[] scalars = [], starts = [];
        private bool[] fragmentBoundaries = [];

        internal PdfTextPatternResult Run()
        {
            int root = Parse(); Compile(root);
            budget.Drop(ref nodes); budget.Drop(ref ranges);
            PrepareSource();
            var matches = Scan();
            budget.Drop(ref states); budget.Drop(ref compiledRanges);
            budget.Drop(ref scalars); budget.Drop(ref starts); budget.Drop(ref fragmentBoundaries);
            budget.Storage(96); budget.Check(); return new(source, pattern, matches);
        }
    }
}
