namespace OpenNetPdf;

// Offsets are absolute in the independently owned font program. The container
// parser owns and accounts the descriptor arrays before invoking this engine.
internal readonly record struct CffType2Range(int Offset, int Length);

internal sealed class CffType2Input
{
    internal required byte[] Program { get; init; }
    internal required int ProgramLength { get; init; }
    internal required CffType2Range[] Glyphs { get; init; }
    internal required CffType2Range[] LocalSubroutines { get; init; }
    internal required CffType2Range[] GlobalSubroutines { get; init; }
    internal required ushort[] HorizontalAdvances { get; init; }
    // Exactly 256 entries: resolve StandardEncoding names against the unique
    // charset names, with -1 for an absent/undefined name. This is NOT cmap.
    internal required int[] StandardEncodingGlyphs { get; init; }
    internal double DefaultWidth { get; init; }
    internal double NominalWidth { get; init; }
}

// These callbacks are the registration/import owner's existing budget. Charge
// must charge operation AND lifetime work and check that owner's deadline;
// Reserve/Release must account simultaneous live storage, without work refunds.
internal sealed class CffType2Budget
{
    internal required Action<long> Charge { get; init; }
    internal required Action<long> Reserve { get; init; }
    internal required Action<long> Release { get; init; }
    internal required Action Boundary { get; init; }
    internal required string Operation { get; init; }
    internal required long MaxStepsPerGlyph { get; init; }
    internal CancellationToken CancellationToken { get; init; }
}
