using System.Diagnostics;

namespace OpenNetPdf;

internal sealed class SvgExportBudget(PdfSvgExportLimits limits, CancellationToken token, string operation) : IPdfRenderBudget,IPdfRenderImageAcquisitionBudget
{
    private readonly long started = Stopwatch.GetTimestamp();
    private long work, storage, decoded, commands, segments, glyphs, points, fonts, invocations, functions, elements,imagePixels;
    private int resources;
    internal PdfSvgExportLimits Limits { get; } = limits;
    internal CancellationToken Token => token;
    internal string Operation => operation;
    public int MaxResourceDepth => Limits.MaxResourceDepth;
    public int MaxGroupDepth => Limits.MaxGroupDepth;
    public long RemainingFontProgramBytes => Limits.MaxFontProgramBytes - fonts;
    public void Check()
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= Limits.Deadline) throw Limit("Deadline");
    }
    public void Work(long count)
    {
        if (count < 0) throw new InvalidOperationException("Invalid SVG work charge.");
        while (count != 0)
        { Check(); long step = Math.Min(count, 1024); Admit(ref work, step, Limits.MaxWork, "MaxWork"); count -= step; }
    }
    public void Reserve(long bytes) { Check(); Admit(ref storage, bytes, Limits.MaxAccountedStorageBytes, "MaxAccountedStorageBytes"); }
    public void Release(long bytes)
    { if (bytes < 0 || bytes > storage) throw new InvalidOperationException("Invalid SVG storage release."); storage -= bytes; }
    public void Decoded(long count) { Check(); Admit(ref decoded, count, Limits.MaxDecodedBytes, "MaxDecodedBytes"); }
    public void Command() { Check(); Admit(ref commands, 1, Limits.MaxCommands, "MaxCommands"); }
    public void PathSegments(long count) { Check(); Admit(ref segments, count, Limits.MaxPathSegments, "MaxPathSegments"); }
    public void Glyphs(long count) { Check(); Admit(ref glyphs, count, Limits.MaxGlyphs, "MaxGlyphs"); }
    public void GlyphPoints(long count) { Check(); Admit(ref points, count, Limits.MaxGlyphPoints, "MaxGlyphPoints"); }
    public void FontProgram(long count) { Check(); Admit(ref fonts, count, Limits.MaxFontProgramBytes, "MaxFontProgramBytes"); }
    public void FunctionEvaluation() { Check(); Admit(ref functions, 1, Limits.MaxFunctionEvaluations, "MaxFunctionEvaluations"); }
    public void ResourceInvocation(int depth)
    { Check(); if (depth < 0 || depth > MaxResourceDepth) throw Limit("MaxResourceDepth"); Admit(ref invocations, 1, Limits.MaxResourceInvocations, "MaxResourceInvocations"); }
    internal void Element() { Check(); Admit(ref elements, 1, Limits.MaxXmlElements, "MaxXmlElements"); }
    void IPdfRenderImageAcquisitionBudget.ImagePixels(long width,long height,PdfRenderSource source)
    {
        Check();
        if(width<=0||height<=0)throw Unsupported("I47-image-sample-profile",source);
        if(width>Limits.MaxImagePixels/height)throw Limit("MaxImagePixels");
        Admit(ref imagePixels,width*height,Limits.MaxImagePixels,"MaxImagePixels");
    }
    internal int Resource()
    { Check(); if (resources >= Limits.MaxResources) throw Limit("MaxResources"); return ++resources; }
    public PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
    public PdfException Unsupported(string reason, PdfRenderSource source = default)
    {
        var error = new PdfException("UnsupportedFeature", operation, featureId: "PDF-070", sourceOffset: source.Offset);
        error.Data["PdfLibrary.SvgExportReason"] = reason;
        if (source.ObjectNumber is { } number) error.Data["PdfLibrary.SourceObject"] = number;
        if (source.Generation is { } generation) error.Data["PdfLibrary.SourceGeneration"] = generation;
        return error;
    }
    private void Admit(ref long current, long amount, long maximum, string name)
    { if (amount < 0) throw new InvalidOperationException("Invalid SVG charge."); if (amount > maximum - current) throw Limit(name); current += amount; }
}

internal sealed record SvgExportSettings(bool LeaveOpen, PdfRenderPageBox Box, PdfPageBox? Region,
    int Rotation, PdfRgba32? Background, double Dpi, PdfSvgExportLimits Limits,IReadOnlyList<PdfRenderFontBinding> Bindings,PdfSvgExportMode Mode)
{
    internal PdfOptionalContentState? OptionalContentState {get;init;}
    internal PdfSvgAppearanceMode Appearances {get;init;}
    internal static SvgExportSettings Snapshot(PdfSvgExportOptions? input,string operation)
    {
        input ??= new(); var x = input.Limits ?? throw new ArgumentException("SVG limits are required.", "options");
        var limits = new PdfSvgExportLimits {
            MaxOutputBytes=x.MaxOutputBytes, MaxAccountedStorageBytes=x.MaxAccountedStorageBytes, MaxDecodedBytes=x.MaxDecodedBytes,
            MaxWork=x.MaxWork, MaxCommands=x.MaxCommands, MaxPathSegments=x.MaxPathSegments, MaxGlyphs=x.MaxGlyphs,
            MaxGlyphPoints=x.MaxGlyphPoints, MaxFontProgramBytes=x.MaxFontProgramBytes, MaxResources=x.MaxResources,
            MaxXmlElements=x.MaxXmlElements, MaxResourceDepth=x.MaxResourceDepth, MaxGroupDepth=x.MaxGroupDepth,
            MaxResourceInvocations=x.MaxResourceInvocations, MaxFunctionEvaluations=x.MaxFunctionEvaluations,
            MaxImagePixels=x.MaxImagePixels, MaxRasterPixels=x.MaxRasterPixels, MaxRasterWidth=x.MaxRasterWidth,
            MaxRasterHeight=x.MaxRasterHeight, MaxDiagnostics=x.MaxDiagnostics, Deadline=x.Deadline
        };
        if (limits.MaxOutputBytes<=0 || limits.MaxAccountedStorageBytes<=0 || limits.MaxDecodedBytes<=0 || limits.MaxWork<=0
            || limits.MaxCommands<=0 || limits.MaxPathSegments<=0 || limits.MaxGlyphs<=0 || limits.MaxGlyphPoints<=0
            || limits.MaxFontProgramBytes<=0 || limits.MaxResources<=0 || limits.MaxXmlElements<=0 || limits.MaxResourceDepth<=0
            || limits.MaxGroupDepth<=0 || limits.MaxResourceInvocations<=0 || limits.MaxFunctionEvaluations<=0
            || limits.MaxImagePixels<=0 || limits.MaxRasterPixels<=0 || limits.MaxRasterWidth<=0 || limits.MaxRasterHeight<=0
            || limits.MaxDiagnostics<=0 || limits.Deadline<=TimeSpan.Zero || limits.Deadline==Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException("options", "Positive finite SVG limits are required.");
        if (!Enum.IsDefined(input.Mode) || !Enum.IsDefined(input.Appearances) || !Enum.IsDefined(input.PageBox)
            || !double.IsFinite(input.Dpi) || input.Dpi<=0 || input.Dpi>2400 || input.AdditionalRotation is not(0 or 90 or 180 or 270))
            throw new ArgumentOutOfRangeException("options");
        if (input.FontBindings is null) throw new ArgumentException("Font bindings are required.", "options");
        PdfPageBox? region = input.Region is { } raw ? new(raw.Left,raw.Bottom,raw.Right,raw.Top) : null;
        if (region is not null && !Valid(region)) throw new ArgumentException("A finite positive SVG region is required.", "options");
        return new(input.LeaveOpen,input.PageBox,region,input.AdditionalRotation,input.Background,input.Dpi,limits,input.FontBindings,input.Mode)
            {OptionalContentState=input.OptionalContentState,Appearances=input.Appearances};
    }
    internal static bool Valid(PdfPageBox box) => double.IsFinite(box.Left) && double.IsFinite(box.Bottom)
        && double.IsFinite(box.Right) && double.IsFinite(box.Top) && box.Right>box.Left && box.Top>box.Bottom;
}
