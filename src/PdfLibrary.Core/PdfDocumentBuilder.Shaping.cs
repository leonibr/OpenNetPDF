using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public PdfShapedTextRun ShapeText(PdfFont font, string text, PdfShapingOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(font); ArgumentNullException.ThrowIfNull(text); ArgumentNullException.ThrowIfNull(options);
        var script = options.Script; var direction = options.Direction; var language = options.Language;
        if (!Enum.IsDefined(script) || !Enum.IsDefined(direction) || !Enum.IsDefined(language)) throw new ArgumentOutOfRangeException(nameof(options));
        var settings = new ShapingEngineSettings
        {
            Arabic = script == PdfShapingScript.Arabic, ExplicitLanguage = language != PdfShapingLanguage.Default,
            StandardLigatures = options.StandardLigatures, Kerning = options.Kerning,
            MaxInputCodeUnits = this.options.MaxTextCodeUnitsPerRun, MaxOutputGlyphs = options.MaxOutputGlyphs,
            MaxLookupApplications = options.MaxLookupApplications, MaxContextGlyphs = options.MaxContextGlyphs,
            MaxContextDepth = options.MaxContextDepth, MaxMarksPerCluster = options.MaxMarksPerCluster,
            MaxWork = options.MaxWork, MaxAccountedStorageBytes = options.MaxAccountedStorageBytes
        };
        var deadline = options.Deadline;
        if (settings.MaxOutputGlyphs is <= 0 or > 8192 || settings.MaxLookupApplications is <= 0 or > 256 ||
            settings.MaxContextGlyphs is <= 0 or > 64 || settings.MaxContextDepth is <= 0 or > 16 || settings.MaxMarksPerCluster is <= 0 or > 64 ||
            settings.MaxWork is <= 0 or > 10_000_000 || settings.MaxAccountedStorageBytes is <= 0 or > 16_777_216)
            throw new ArgumentOutOfRangeException(nameof(options));
        if (deadline <= TimeSpan.Zero || deadline > TimeSpan.FromSeconds(30)) throw new ArgumentOutOfRangeException(nameof(options.Deadline));
        EnterOperation(access: AuthorizationAccess.Facts); var started = Stopwatch.GetTimestamp(); long work = 0, storage = 0, retained = 0;
        UnicodeTrueTypeValidationResult? transient = null;
        try
        {
            ThrowIfDisposed(); Check();
            if (!ReferenceEquals(font.Owner, this)) throw new ArgumentException("Font belongs to a different builder.", nameof(font));
            if (text.Length > this.options.MaxTextCodeUnitsPerRun) throw ContentLimit("MaxTextCodeUnitsPerRun", "ShapeText");
            for (var i = 0; i < text.Length; i++)
            {
                Charge(1); var c = text[i];
                if (char.IsHighSurrogate(c))
                { if (++i >= text.Length || !char.IsLowSurrogate(text[i])) throw new ArgumentException("Ill-formed UTF16.", nameof(text)); }
                else if (char.IsLowSurrogate(c)) throw new ArgumentException("Ill-formed UTF16.", nameof(text));
            }
            if (font.Metrics is null || font.Metrics.IsCff || (script == PdfShapingScript.Latin && (direction != PdfShapingDirection.LeftToRight || language == PdfShapingLanguage.Arabic)) ||
                (script == PdfShapingScript.Arabic && (direction != PdfShapingDirection.RightToLeft || language == PdfShapingLanguage.English)))
                throw new PdfException("UnsupportedFeature", "ShapeText", featureId: "PDF-013");
            if (font.Length > 33_554_432) throw ContentLimit("MaxFontProgramBytes", "ShapeText");
            if (font.Unicode is null)
                transient = UnicodeTrueTypeValidation.Validate(font.ProgramBytes, font.Length, font.Options,
                    "ShapeText", Charge, Reserve, Release, Check);
            if (text.Length > this.options.MaxLifetimeTextCodeUnits - lifetimeTextUnits) throw ContentLimit("MaxLifetimeTextCodeUnits", "ShapeText");
            using var shaped = ShapingEngine.Shape(font.ProgramBytes, text, settings, Charge, Reserve, Release, Check);
            var resultStorage = 512 + ArrayStorage(shaped.Glyphs.Length, Unsafe.SizeOf<PdfShapedGlyph>()) + ArrayStorage(text.Length + 1, 2);
            Reserve(resultStorage);
            var glyphs = new PdfShapedGlyph[shaped.Glyphs.Length];
            for (var i = 0; i < glyphs.Length; i++)
            {
                Charge(1); var g = shaped.Glyphs[i];
                glyphs[i] = new(g.GlyphId, g.Utf16Start, g.Utf16Length, g.XAdvance, g.YAdvance, g.XOffset, g.YOffset);
            }
            Charge(text.Length); var logical = new string(text.AsSpan()); Check();
            var result = new PdfShapedTextRun(this, font, logical, script, direction, language,
                shaped.UnitsPerEm, glyphs, shaped.Advance, ReleaseShapedStorage, resultStorage);
            lifetimeTextUnits += text.Length; retained = resultStorage;
            return result;
        }
        finally { transient?.Dispose(); liveStorage -= storage - retained; ExitOperation(); }
        void Check() => CheckBoundary(cancellationToken, started, deadline < this.options.Deadline ? deadline : this.options.Deadline, "ShapeText");
        void Charge(long amount)
        {
            while (amount > 0)
            {
                Check(); var step = Math.Min(1024, amount);
                if (step > settings.MaxWork - work) throw ContentLimit("MaxWork", "ShapeText");
                ChargeContentWork(step, ref work, "ShapeText"); amount -= step;
            }
        }
        void Reserve(long amount)
        {
            Check();
            if (amount > settings.MaxAccountedStorageBytes - storage) throw ContentLimit("MaxAccountedStorageBytes", "ShapeText");
            if (amount > this.options.MaxAccountedStorageBytes - liveStorage) throw ContentLimit("MaxAccountedStorageBytes", "ShapeText");
            storage += amount; liveStorage += amount;
        }
        void Release(long amount) { storage -= amount; liveStorage -= amount; }
    }

    public PdfTextMeasurement MeasureShapedText(PdfShapedTextRun run, decimal fontSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run); ShapedScalar(fontSize, nameof(fontSize), true);
        EnterOperation(access: AuthorizationAccess.Facts); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(cancellationToken, started, options.Deadline, "MeasureShapedText");
            run.EnsureAlive(); if (!ReferenceEquals(run.Owner, this)) throw new ArgumentException("Result belongs to a different builder.", nameof(run));
            ChargeContentWork(128, ref work, "MeasureShapedText");
            var m = run.Font.Metrics!;
            return new(run.Advance * fontSize / run.UnitsPerEm,
                decimal.Ceiling(m.Ascent * fontSize / 1000m * 1_000_000m) / 1_000_000m,
                decimal.Floor(m.Descent * fontSize / 1000m * 1_000_000m) / 1_000_000m);
        }
        finally { ExitOperation(); }
    }

    private static void ShapedScalar(decimal value, string name, bool positive = false)
    {
        if (value < -1_000_000 || value > 1_000_000 || decimal.Round(value, 6) != value || positive && value <= 0)
            throw new ArgumentOutOfRangeException(name);
    }

    private void ReleaseShapedStorage(long amount) { if (!disposed) liveStorage -= amount; }
}
