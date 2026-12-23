using PdfLibrary;

// Dormant I14 preparation definitions, not collector rows or an assigned record schema.
internal static class JpegProfileDefinitions
{
    internal enum Color { Gray, Rgb }
    internal sealed record Domain(string Id, Color Color, int Width, int Height)
    {
        internal int Components => Color == JpegProfileDefinitions.Color.Gray ? 1 : 3;
        internal long Pixels => (long)Width * Height;
        internal long SourceSamples => Pixels * Components;
        internal byte ExpectedSample(int x, int y, int channel)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height || channel < 0 || channel >= Components)
                throw new ArgumentOutOfRangeException();
            if (Color == JpegProfileDefinitions.Color.Gray)
                return (byte)(x / (Width / 4) switch { 0 => 16, 1 => 80, 2 => 160, _ => 240 });
            var quadrant = (y < Height / 2 ? 0 : 2) + (x < Width / 2 ? 0 : 1);
            return (byte)((quadrant, channel) switch
            {
                (0, 0) or (1, 1) or (2, 2) or (3, 0) or (3, 1) => 240,
                _ => 16
            });
        }
    }
    internal readonly record struct Placement(decimal X, decimal Y, decimal Width, decimal Height);
    internal sealed record Profile(string Id, Domain Source, bool RegistrationOnly, bool Reuse,
        PdfContentCompression? Compression)
    {
        internal int PageCount => RegistrationOnly ? 0 : Reuse ? 2 : 1;
        internal int PlacementCount => RegistrationOnly ? 0 : Reuse ? 4 : 1;
        internal int? OutputCapacity => RegistrationOnly ? null : 262144;
        internal string? OutputReason => RegistrationOnly ? "RegistrationOnly" : null;
        internal IReadOnlyList<Placement> PlacementsPerPage => RegistrationOnly ? Array.Empty<Placement>() :
            Reuse ? Array.AsReadOnly(new[] { new Placement(40, 400, 128, 128), new Placement(220, 400, 128, 128) }) :
            Array.AsReadOnly(new[] { new Placement(40, 400, 256, 256) });
        internal IReadOnlyList<string> ApplicablePhases => Array.AsReadOnly(RegistrationOnly ?
            new[] { "create", "register", "cleanup" } :
            new[] { "create", "register", "add-page", "draw-image", "save", "read-metadata", "cleanup" });
        internal string? PhaseAbsenceReason(string phase) => ApplicablePhases.Contains(phase) ? null :
            RegistrationOnly && phase is "add-page" or "draw-image" or "save" or "read-metadata" ?
                "RegistrationOnly" : throw new ArgumentOutOfRangeException(nameof(phase));
        // Caller wrappers are prepared before counters and disposed after them; builder/reader cleanup is timed.
        internal PdfBuildOptions BuildOptions() => new();
        internal PdfJpegOptions JpegOptions() => new() { LeaveOpen = true };
        internal PdfOpenOptions OpenOptions() => new() { LeaveOpen = true };
        internal PdfSaveOptions? SaveOptions() => RegistrationOnly ? null : new()
            { LeaveOpen = true, MaxOutputBytes = 262144, ContentCompression = Compression!.Value };
    }

    internal static readonly IReadOnlyList<Domain> Domains = Array.AsReadOnly(new[]
    {
        new Domain("gray-small", Color.Gray, 64, 64), new Domain("rgb-small", Color.Rgb, 64, 64),
        new Domain("gray-large", Color.Gray, 1024, 1024), new Domain("rgb-large", Color.Rgb, 1024, 1024)
    });
    internal static readonly IReadOnlyList<Profile> Profiles = Array.AsReadOnly(new[]
    {
        Define("gray-register", "gray-small", null), Define("rgb-register", "rgb-small", null),
        Define("gray-small-none", "gray-small", PdfContentCompression.None), Define("gray-small-flate", "gray-small", PdfContentCompression.Flate),
        Define("rgb-small-none", "rgb-small", PdfContentCompression.None), Define("rgb-small-flate", "rgb-small", PdfContentCompression.Flate),
        Define("gray-large-none", "gray-large", PdfContentCompression.None), Define("gray-large-flate", "gray-large", PdfContentCompression.Flate),
        Define("rgb-large-none", "rgb-large", PdfContentCompression.None), Define("rgb-large-flate", "rgb-large", PdfContentCompression.Flate),
        Define("rgb-reuse-none", "rgb-small", PdfContentCompression.None, true), Define("rgb-reuse-flate", "rgb-small", PdfContentCompression.Flate, true)
    });
    private static Profile Define(string id, string domain, PdfContentCompression? compression, bool reuse = false)
        => new(id, Domains.Single(value => value.Id == domain), compression is null, reuse, compression);
    internal static Profile Get(string id) => Profiles.SingleOrDefault(value => value.Id == id)
        ?? throw new InvalidDataException("Unknown fixed JPEG profile.");
    internal static readonly IReadOnlyList<string> HeapStages = Array.AsReadOnly(new[]
        { "before-create", "after-register", "after-draw", "after-save", "after-metadata-read", "after-cleanup" });
    internal static string? HeapAbsenceReason(Profile profile, string stage) => !HeapStages.Contains(stage)
        ? throw new ArgumentOutOfRangeException(nameof(stage)) : profile.RegistrationOnly &&
            stage is "after-draw" or "after-save" or "after-metadata-read" ? "RegistrationOnly" : null;
    internal const string TimingHeapReason = "TimingRun";
    internal const string HeapTimingReason = "HeapInstrumentedRun";
    internal const string UnavailableReachedHeapReason = "ManagedEstimateUnavailable";
    internal const string PhaseCounterReason = "NotInstrumented";
    internal const string UnavailableProcessProbeReason = "ProbeUnavailable";
    // No Core DCT pixels, exact native heap or physical peak is instrumented by this model.
    internal const string NativeOrExactPeakReason = "NotInstrumented";
    internal const string HostReason = "HostInformationUnavailable";
    internal const string MissingFixtureReason = "FixtureNotProduced";
    internal const string CapacityReason = "FixtureAdmissionUnproved";
    internal const int PageWidth = 612, PageHeight = 792;
    internal const int ChildrenPerGroup = 15, WarmCalls = 35, Warmups = 5, RetainedWarmCalls = 30;
    internal const int PlannedTimingRows = 2160, PlannedHeapRows = 60, PlannedHeapSlots = 360;
    internal const int PlannedApplicableHeapSlots = 330, PlannedRegistrationOnlyHeapSlots = 30;
    internal const int PlannedPhaseExtents = 13680, PlannedWholeExtents = 2160;
}
