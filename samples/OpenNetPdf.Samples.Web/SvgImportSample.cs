using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SvgImportSample
{
    internal static readonly string[] Recipes = ["shapes", "paths", "transforms", "stroke-style", "reuse",
        "viewbox-meet", "viewbox-none", "viewbox-slice", "nested-viewport", "nested-overflow-visible",
        "units-absolute", "percent-diagonal-stroke", "defs-use", "symbol-use", "use-nested", "zero-viewport", "units-em", "units-ex",
        "style-cascade", "style-important", "style-selectors", "style-currentcolor", "style-visibility", "style-colors",
        "style-fill-opacity", "style-stroke-opacity", "style-group-opacity", "style-initial-inherit", "style-use", "style-stroke",
        "style-long-dash", "style-font-keywords", "style-font-family", "style-font-shorthand",
        "paint-linear", "paint-linear-alpha", "paint-hard-stops", "paint-repeat", "paint-reflect", "paint-linear-rgb",
        "paint-radial", "paint-radial-focus", "paint-radial-boundary-repeat", "paint-inherit", "paint-transform", "paint-stroke",
        "paint-pattern-userspace", "paint-pattern-bbox", "paint-markers", "paint-clip-union", "paint-clip-evenodd", "paint-mask",
        "paint-mask-linear-rgb", "paint-marker-degenerate",
        "text-basic", "text-tspan-style", "text-positions", "text-anchor", "text-bidi", "text-rotate",
        "text-space", "text-spacing", "text-length-spacing", "text-length-glyphs", "text-path", "text-path-offset",
        "text-path-closed", "text-path-decoration", "text-decoration", "text-stroke", "text-gradient", "text-opacity", "text-composite",
        "text-japanese", "text-chinese", "text-korean",
        "resource-png", "resource-png-slice", "resource-png-none", "resource-png-transform", "resource-png-opacity",
        "resource-jpeg", "resource-data-png", "resource-nested-svg", "resource-nested-defer", "resource-external-use",
        "resource-external-gradient", "resource-external-clip", "resource-external-path", "resource-css-import",
        "resource-pattern-image", "resource-mask-image"];
    internal static string StatusFor(string recipe) => Status;
    internal static readonly string[] Controls = ["dtd", "script", "event", "css-pseudo-class", "text", "input-limit", "pre-cancel",
        "reference-cycle", "missing-reference", "external-reference", "duplicate-id", "bad-viewbox", "expansion-limit", "reference-depth",
        "text-vertical", "text-baseline", "text-language", "text-path-type",
        "resource-mime", "resource-identity", "resource-cycle", "resource-missing", "resource-denied",
        "resource-item-limit", "resource-total-limit", "resource-count-limit", "resource-reference-depth",
        "resource-pixels-limit", "resource-decoded-limit", "resource-pre-cancel"];
    internal static string ControlStatus(string control) => Status;
    internal sealed record Result(byte[] Pdf, object Description);
    private const string Status = "Implemented — verification deferred";
    private const int OutputLimit = 1048576;

    internal static string Source(string recipe) => recipe switch {
        "viewbox-meet" => Viewport("viewBox='10 20 100 100'", "<rect x='10' y='20' width='100' height='100' fill='teal'/><circle cx='60' cy='70' r='35' fill='white'/>") ,
        "viewbox-none" => Viewport("viewBox='10 20 100 100' preserveAspectRatio='none'", "<circle cx='60' cy='70' r='40' fill='navy'/>") ,
        "viewbox-slice" => Viewport("viewBox='0 0 100 100' preserveAspectRatio='xMaxYMin slice'", "<rect width='100' height='100' fill='teal'/><circle cx='50' cy='50' r='40' fill='purple'/>") ,
        "nested-viewport" => Wrap("<svg x='20%' y='15%' width='60%' height='65%' viewBox='0 0 100 100'><rect x='-20' y='-20' width='140' height='140' fill='teal'/><circle cx='50' cy='50' r='35' fill='white'/></svg>"),
        "nested-overflow-visible" => Wrap("<svg x='60' y='40' width='120' height='80' overflow='visible'><rect x='-25' y='-25' width='170' height='130' fill='purple'/></svg>"),
        "units-absolute" => Wrap("<rect x='5mm' y='5mm' width='1in' height='24pt' fill='teal'/><circle cx='5cm' cy='20mm' r='1pc' fill='navy'/>"),
        "percent-diagonal-stroke" => Wrap("<line x1='10%' y1='20%' x2='90%' y2='80%' stroke='navy' stroke-width='3%'/><circle cx='50%' cy='50%' r='15%' fill='teal'/>"),
        "defs-use" => Wrap("<use href='#tile' x='20' y='20' fill='teal'/><use href='#tile' x='160' y='60' fill='purple'/><defs><g id='tile'><rect width='90' height='60'/><circle cx='45' cy='30' r='15' fill='white'/></g></defs>"),
        "symbol-use" => Wrap("<defs><symbol id='tile' viewBox='0 0 100 100'><circle cx='50' cy='50' r='45' fill='teal'/></symbol></defs><use href='#tile' x='10' y='10' width='120' height='140'/><use href='#tile' x='160' y='40' width='100' height='70'/>"),
        "use-nested" => Wrap("<defs><g id='base'><rect width='45' height='35' fill='teal'/></g><g id='pair'><use href='#base'/><use href='#base' x='55' fill='purple'/></g></defs><use href='#pair' x='30' y='30'/><use href='#pair' x='150' y='90' transform='rotate(-10)'/>"),
        "zero-viewport" => "<svg xmlns='http://www.w3.org/2000/svg' width='0' height='160'><rect width='100' height='100' fill='teal'/></svg>",
        "units-em" => Wrap("<g font-size='20'><rect x='1em' y='1em' width='8em' height='3em' fill='teal'/><circle cx='11em' cy='3em' r='1.2em' fill='navy'/></g>"),
        "units-ex" => Wrap("<g font-family='ABeeZee' font-size='20'><rect x='2ex' y='2ex' width='12ex' height='5ex' fill='teal'/><circle cx='20ex' cy='5ex' r='2ex' fill='navy'/></g>"),
        "style-cascade" => Wrap("<style>rect {fill:navy} .accent {fill:orange} #target {fill:teal}</style><rect id='target' class='accent' x='20' y='20' width='120' height='100' fill='red' style='fill:purple'/><rect class='accent' x='170' y='40' width='100' height='80'/>") ,
        "style-important" => Wrap("<style>rect {fill:navy !important} #target {fill:teal}</style><rect id='target' x='20' y='20' width='120' height='100' style='fill:red'/><rect x='170' y='40' width='100' height='80' style='fill:purple!important'/>") ,
        "style-selectors" => Wrap("<style>* {stroke:black} g > rect[width='80'] {fill:teal} rect + circle {fill:purple} rect ~ ellipse {fill:navy}</style><g><rect x='10' y='20' width='80' height='100'/><circle cx='140' cy='70' r='40'/><ellipse cx='240' cy='70' rx='40' ry='25'/></g>") ,
        "style-currentcolor" => Wrap("<g color='#2878a0' fill='currentColor'><rect x='20' y='20' width='100' height='100'/><circle color='crimson' cx='200' cy='70' r='50'/></g>"),
        "style-visibility" => Wrap("<g visibility='hidden'><rect x='10' y='10' width='100' height='120' fill='red'/><circle visibility='visible' cx='70' cy='70' r='40' fill='teal'/></g><g display='none'><circle visibility='visible' cx='220' cy='70' r='50' fill='purple'/></g>"),
        "style-colors" => Wrap("<rect x='15' y='20' width='80' height='100' fill='rgb(100%,0%,30%)'/><rect x='110' y='20' width='80' height='100' fill='darkorange'/><rect x='205' y='20' width='80' height='100' fill='#336699'/>") ,
        "style-fill-opacity" => Wrap("<rect x='10' y='10' width='220' height='120' fill='navy'/><rect x='60' y='30' width='220' height='120' fill='orange' fill-opacity='.5'/>") ,
        "style-stroke-opacity" => Wrap("<rect x='25' y='25' width='220' height='100' fill='teal' fill-opacity='.25' stroke='purple' stroke-width='16' stroke-opacity='.5'/>") ,
        "style-group-opacity" => Wrap("<g opacity='.5'><rect x='15' y='20' width='170' height='110' fill='teal'/><rect x='100' y='30' width='170' height='110' fill='purple'/></g>"),
        "style-initial-inherit" => Wrap("<g fill='teal' stroke='navy' stroke-width='4'><rect x='10' y='20' width='80' height='100' style='fill:inherit'/><rect x='110' y='20' width='80' height='100' style='fill:initial;stroke:initial'/><rect x='210' y='20' width='80' height='100'/></g>"),
        "style-use" => Wrap("<style>.accent {color:teal} use.warm {color:crimson}</style><defs><g id='tile' fill='currentColor'><rect width='90' height='80'/></g></defs><use class='accent' href='#tile' x='20' y='30'/><use class='warm' href='#tile' x='170' y='30'/>") ,
        "style-stroke" => Wrap("<style>path {fill:none;stroke:navy;stroke-width:8;stroke-linecap:round;stroke-linejoin:bevel;stroke-dasharray:8 4 2;stroke-dashoffset:3}</style><path d='M20 120 L90 30 L160 120 L240 30'/>") ,
        "style-long-dash" => Wrap("<path d='M15 70 H285' fill='none' stroke='navy' stroke-width='10' stroke-dasharray='2 1 3 1 4 1 5 1 6 1 7 1 8 1 9 1'/>"),
        "style-font-keywords" => Wrap("<g font-size='medium' fill='teal'><rect x='1em' y='1em' width='3em' height='4em'/><g font-size='larger'><rect x='5em' y='1em' width='3em' height='4em'/></g><g font-size='smaller'><rect x='12em' y='1em' width='3em' height='4em'/></g></g>"),
        "style-font-family" => Wrap("<g font-family='Missing, &quot;ABeeZee&quot;, sans-serif' font-size='20'><rect x='2ex' y='2ex' width='12ex' height='6ex' fill='teal'/></g>"),
        "style-font-shorthand" => Wrap("<g style='font:normal 20px/1.2 &quot;ABeeZee&quot;, sans-serif;fill:teal'><rect x='1em' y='1em' width='10em' height='4em'/></g>"),
        _ => IsResource(recipe) ? ResourceSource(recipe) : IsText(recipe) ? TextSource(recipe)
            : recipe.StartsWith("paint-", StringComparison.Ordinal) ? PaintSource(recipe) : BasicSource(recipe)
    };
    private static string Viewport(string attributes, string body) => "<svg xmlns='http://www.w3.org/2000/svg' width='300' height='160' " + attributes + ">" + body + "</svg>";
    private static string BasicSource(string recipe) => Wrap(recipe switch {
        "shapes" => "<rect x='8' y='8' width='90' height='60' rx='12' fill='#285fa8'/><circle cx='155' cy='40' r='28' fill='orange'/><ellipse cx='245' cy='40' rx='40' ry='22' fill='teal'/><polygon points='20,140 55,85 90,140' fill='purple'/><polyline points='115,130 145,90 175,130' fill='none' stroke='navy' stroke-width='4'/><line x1='205' y1='100' x2='285' y2='140' stroke='red' stroke-width='5'/>".Replace("orange", "#e78020", StringComparison.Ordinal),
        "paths" => "<path d='M10 40 H60 v30 h-35 V50 L10 40 z m85 0 c10 -40 40 -40 50 0 s40 40 50 0 q20 -35 35 0 t40 0 a20 15 30 0 1 30 30 A20 15 0 0 0 265 100 l-15 10' fill='none' stroke='#204d80' stroke-width='3'/><path d='M25 105 Q55 75 85 105 T145 105 C165 140 190 70 215 110 S250 140 280 110' fill='none' stroke='red' stroke-width='3'/>" ,
        "transforms" => "<g transform='translate(40 40) rotate(12)' fill='teal'><rect width='70' height='45'/><g transform='translate(100 0) scale(1.2 .8) skewX(15)'><rect width='70' height='45' fill='purple'/></g></g><path transform='matrix(1 .1 .2 1 20 100)' d='M0 0 L90 0 L45 40 Z' fill='navy'/>" ,
        "stroke-style" => "<g fill='none' stroke='#244a72' stroke-width='8'><path d='M20 35 L90 35 L90 70' stroke-linecap='round' stroke-linejoin='round'/><path d='M130 35 L170 65 L210 35' stroke-linejoin='bevel'/><path d='M20 120 H280' stroke-dasharray='12 6 3' stroke-dashoffset='5' stroke-linecap='square'/></g>",
        "reuse" => "<rect x='10' y='10' width='280' height='140' rx='20' fill='teal'/><path d='M45 80 L115 120 L255 35' fill='none' stroke='white' stroke-width='12' stroke-linecap='round' stroke-linejoin='round'/>",
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    });
    private static string Wrap(string body) => "<svg xmlns='http://www.w3.org/2000/svg' width='300' height='160'>" + body + "</svg>";
    private static PdfSvgImportOptions Options(bool limited = false, string? control = null,
        ReadOnlyMemory<PdfSvgFontBinding> fonts = default, string? recipe = null) => new() {
        LeaveOpen = false, MaxInputBytes = limited ? 32 : 16384, MaxXmlCharacters = 16384,
        MaxNodes = 256, MaxDepth = 16, MaxAttributesPerElement = 32, MaxTokenCharacters = 4096,
        MaxCommands = 8192, MaxPathSegments = 4096,
        MaxTextCodeUnits = 1024, MaxGlyphs = 2048,
        MaxAccountedStorageBytes = recipe == "text-chinese" ? 134217728 : IsText(recipe) || IsResource(recipe) ? 67108864 : 4194304,
        MaxExpandedInstances = control == "expansion-limit" ? 1 : 100000,
        MaxReferenceDepth = control is "reference-depth" or "resource-reference-depth" ? 1 : 32,
        ResourceResolver = IsResource(recipe) ? ResourceResolver(control) : null,
        MaxResources = control == "resource-count-limit" ? 1 : 32,
        MaxResourceBytes = control == "resource-total-limit" ? 195 : 262144,
        MaxResourceBytesPerItem = control == "resource-item-limit" ? 97 : 65536,
        MaxImagePixels = control == "resource-pixels-limit" ? 8 : 8192,
        MaxImageDecodedBytes = control == "resource-decoded-limit" ? 32 : 65536,
        FontBindings = fonts,
        MaxWork = recipe == "text-chinese" ? 250000000 : IsText(recipe) || IsResource(recipe) ? 100000000 : 20000000,
        Deadline = TimeSpan.FromSeconds(30)
    };
    private static bool IsText(string? recipe) => recipe?.StartsWith("text-", StringComparison.Ordinal) == true;
    private static bool IsResource(string? recipe) => recipe?.StartsWith("resource-", StringComparison.Ordinal) == true;
    private static PdfDocumentBuilder Builder(string? recipe = null) => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 1, MaxIndirectObjects = 128, MaxContentCommandsPerPage = 16384,
        MaxTransparencyGroups = 32, MaxSoftMasks = 32, MaxTransparencyStates = 64,
        MaxPatterns = 32, MaxShadings = 32, MaxFunctions = 64,
        MaxTransparencyDepth = 16,
        MaxAccountedStorageBytes = recipe == "text-chinese" ? 268435456 : IsText(recipe) ? 134217728 : 33554432,
        MaxWorkPerOperation = recipe == "text-chinese" ? 250000000 : IsText(recipe) ? 100000000 : 50000000,
        MaxLifetimeWork = recipe == "text-chinese" ? 1000000000 : IsText(recipe) ? 500000000 : 100000000,
        Deadline = TimeSpan.FromSeconds(30)
    });
    private static async Task<PdfFont> RegisterTextFont(PdfDocumentBuilder builder,
        string resource, int ceiling, bool asynchronous, CancellationToken token)
    {
        await using var source = typeof(SvgImportSample).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("A fixed licensed SVG text font is missing.");
        if (source.Length > ceiling) throw new InvalidOperationException("The fixed font exceeds its recipe ceiling.");
        var options = new PdfFontOptions {
            LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = ceiling, MaxSubsetBytes = ceiling, MaxTables = 64,
            MaxGlyphs = 32768, MaxSubsetDepth = 64, MaxSubsetEdges = 1000000
        };
        return asynchronous
            ? await builder.EmbedOpenTypeFontAsync(source, options, token).ConfigureAwait(false)
            : builder.EmbedOpenTypeFont(source, options, token);
    }
    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        string xml = Source(recipe);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var builder = Builder(recipe);
        PdfFont? metricFont = null;
        var bindings = new List<PdfSvgFontBinding>();
        if (recipe is "units-ex" or "style-font-family") {
            await using var fontInput = typeof(SvgImportSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
                ?? throw new InvalidOperationException("The licensed fixed metric font is missing.");
            var fontOptions = new PdfFontOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxTables = 32, MaxGlyphs = 512 };
            metricFont = asynchronous ? await builder.EmbedTrueTypeFontAsync(fontInput, fontOptions, token).ConfigureAwait(false)
                : builder.EmbedTrueTypeFont(fontInput, fontOptions, token);
            bindings.Add(new("ABeeZee", 400, false, metricFont));
        }
        if(recipe=="resource-external-path")
            bindings.Add(new("ABeeZee",400,false,
                await RegisterTextFont(builder,"sample-abeezee.ttf",65536,asynchronous,token).ConfigureAwait(false)));
        if (IsText(recipe))
            foreach (var spec in TextFonts(recipe))
                bindings.Add(new(spec.Family, 400, false,
                    await RegisterTextFont(builder, spec.Resource, spec.MaxInputBytes, asynchronous, token).ConfigureAwait(false)));
        await using var input = new Input(Encoding.UTF8.GetBytes(xml), asynchronous);
        var drawing = asynchronous
            ? await PdfSvgImporter.ImportAsync(builder, input, Options(fonts: bindings.ToArray(), recipe: recipe), token).ConfigureAwait(false)
            : PdfSvgImporter.Import(builder, input, Options(fonts: bindings.ToArray(), recipe: recipe), token);
        var page = builder.AddPage(new PdfPageSize(360, 300));
        drawing.Draw(page, new PdfPageBox(20, 140, 340, 280), token);
        if (recipe == "reuse") drawing.Draw(page, new PdfPageBox(90, 20, 270, 110), token);
        using var output = new MemoryStream(new byte[OutputLimit], true); output.SetLength(0);
        var save = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, save, token).ConfigureAwait(false);
        else builder.Save(output, save, token);
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new {
            status = StatusFor(recipe), recipe, asynchronous, drawing.Width, drawing.Height, drawing.Report,
            sourceDisposed = input.Closed, input.AsyncReads, input.AsyncDisposed,
            placements = recipe == "reuse" ? 2 : 1,
            metricFamily = metricFont is null ? null : "ABeeZee",
            fontFamilies = bindings.Select(binding => binding.Family).ToArray(),
            qualification = "Fixed original SVG becomes native reusable PDF drawing commands. Async SVG input rejects synchronous reads/disposal and is nonseekable. Font registration separately reads existing bundled resources; text uses explicit licensed subset fonts, and ex uses actual bound metrics. No host font discovery or fetching. No import, PDF generation, rendering or performance check has run."
        });
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        string xml = control switch {
            "dtd" => "<!DOCTYPE svg [<!ENTITY x 'forbidden'>]>" + Wrap("<rect width='10' height='10'/>"),
            "script" => Wrap("<script>forbidden()</script>"),
            "event" => Wrap("<rect width='10' height='10' onclick='forbidden()'/>"),
            "css-pseudo-class" => Wrap("<style>rect:hover {fill:red}</style><rect width='10' height='10'/>"),
            "text" => Wrap("<text x='10' y='20'>Explicit fonts required</text>"),
            "text-vertical" => Wrap("<text x='20' y='60' font-family='ABeeZee' writing-mode='tb'>Vertical</text>"),
            "text-baseline" => Wrap("<text x='20' y='60' font-family='ABeeZee' dominant-baseline='mathematical'>Metrics</text>"),
            "text-language" => Wrap("<text x='20' y='60' font-family='ABeeZee' xml:lang='zh-Hant'>漢</text>"),
            "text-path-type" => Wrap("<defs><rect id='notpath' width='30' height='20'/></defs><text font-family='ABeeZee'><textPath href='#notpath'>Type</textPath></text>"),
            "reference-cycle" => Wrap("<defs><g id='cycle'><use href='#cycle'/></g></defs><use href='#cycle'/>"),
            "missing-reference" => Wrap("<use href='#missing'/>"),
            "external-reference" => Wrap("<use href='https://example.invalid/never-fetched.svg#shape'/>"),
            "duplicate-id" => Wrap("<g id='same'/><g id='same'/>"),
            "bad-viewbox" => Viewport("viewBox='0 0 -1 100'", "<rect width='10' height='10'/>"),
            "expansion-limit" => Source("defs-use"), "reference-depth" => Source("use-nested"),
            _ => IsResource(control) ? ResourceSource(control) : Source("shapes")
        };
        string expected = control switch {
            "dtd" => "SvgXml", "script" => "SvgActiveContent", "event" => "SvgEventAttribute",
            "css-pseudo-class" => "SvgCssSelectorUnsupported", "text" => "SvgFontBindingRequired",
            "text-vertical" => "SvgVerticalText", "text-baseline" => "SvgTextBaselineMetrics",
            "text-language" => "SvgTextLanguageProfile", "text-path-type" => "SvgTextPathReferenceType",
            "reference-cycle" => "SvgReferenceCycle", "missing-reference" => "SvgMissingReference",
            "external-reference" => "SvgResourceResolverRequired", "duplicate-id" => "DuplicateSvgId",
            "resource-mime" => "SvgResourceMediaTypeMismatch", "resource-identity" => "SvgResourceIdentityConflict",
            "resource-cycle" => "SvgResourceCycle", "resource-missing" => "SvgMissingReference",
            "resource-denied" => "SvgResourceResolverRequired",
            "bad-viewbox" => "SvgViewBox", _ => ""
        };
        string? limit = control switch {
            "input-limit" => "MaxInputBytes", "expansion-limit" => "MaxExpandedInstances",
            "reference-depth" or "resource-reference-depth" => "MaxReferenceDepth",
            "resource-item-limit" => "MaxResourceBytesPerItem", "resource-total-limit" => "MaxResourceBytes",
            "resource-count-limit" => "MaxResources", "resource-pixels-limit" => "MaxImagePixels",
            "resource-decoded-limit" => "MaxImageDecodedBytes", _ => null
        };
        using var builder = Builder(control);
        PdfSvgFontBinding[] bindings = [];
        if (IsText(control))
            bindings = [new("ABeeZee", 400, false,
                await RegisterTextFont(builder, "sample-abeezee.ttf", 65536, asynchronous, token).ConfigureAwait(false))];
        await using var input = new Input(Encoding.UTF8.GetBytes(xml), asynchronous);
        using var cancelled = new CancellationTokenSource();
        if (control is "pre-cancel" or "resource-pre-cancel") cancelled.Cancel();
        CancellationToken attempt = control is "pre-cancel" or "resource-pre-cancel" ? cancelled.Token : token;
        object? refusal = null;
        try {
            _ = asynchronous ? await PdfSvgImporter.ImportAsync(builder, input,
                    Options(control == "input-limit", control, bindings, control), attempt).ConfigureAwait(false)
                : PdfSvgImporter.Import(builder, input, Options(control == "input-limit", control, bindings, control), attempt);
        }
        catch (PdfException error) when (error.Operation == (asynchronous ? "ImportSvgAsync" : "ImportSvg") &&
            ((error.FeatureId == "PDF-070" && expected.Length > 0 && error.Data["PdfLibrary.SvgReason"] is string reason && reason == expected)
            || (limit is not null && error.FeatureId == "PDF-080" && error.Code == "ResourceLimitExceeded" && error.LimitName == limit))) {
            refusal = new { error.Code, error.FeatureId, error.Operation, error.LimitName, reason = error.Data["PdfLibrary.SvgReason"] };
        }
        catch (OperationCanceledException error) when (control is "pre-cancel" or "resource-pre-cancel" && error.CancellationToken == attempt) {
            refusal = new { cancelled = true };
        }
        if (refusal is null) throw new InvalidOperationException("The SVG import control unexpectedly succeeded.");
        token.ThrowIfCancellationRequested();
        return new { status = ControlStatus(control), control, asynchronous, refusal,
            qualification = "Narrow import refusal only. No control has run; unrelated errors propagate." };
    }
    private sealed class Input(byte[] bytes, bool asynchronous) : Stream
    {
        private readonly MemoryStream inner = new(bytes, false);
        internal bool Closed { get; private set; }
        internal bool AsyncDisposed { get; private set; }
        internal int AsyncReads { get; private set; }
        public override bool CanRead => !Closed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) {
            if (asynchronous) throw new InvalidOperationException("Async-only source rejects sync reads.");
            return inner.Read(buffer, offset, Math.Min(count, 31));
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) {
            token.ThrowIfCancellationRequested(); AsyncReads++;
            return inner.ReadAsync(buffer[..Math.Min(buffer.Length, 31)], token);
        }
        protected override void Dispose(bool disposing) {
            if (disposing && !Closed) {
                if (asynchronous) throw new InvalidOperationException("Async-only source rejects sync disposal.");
                Closed = true; inner.Dispose();
            }
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync() {
            if (!Closed) { AsyncDisposed = true; Closed = true; await inner.DisposeAsync().ConfigureAwait(false); }
            GC.SuppressFinalize(this);
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
