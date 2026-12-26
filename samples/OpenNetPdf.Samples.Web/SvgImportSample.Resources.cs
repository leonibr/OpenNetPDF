using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SvgImportSample
{
    internal static readonly string[] ResourceRecipes = ["resource-png", "resource-png-slice", "resource-png-none",
        "resource-png-transform", "resource-png-opacity", "resource-jpeg", "resource-data-png",
        "resource-nested-svg", "resource-nested-defer", "resource-external-use", "resource-external-gradient",
        "resource-external-clip", "resource-external-path", "resource-css-import", "resource-pattern-image", "resource-mask-image"];
    internal static readonly string[] ResourceControls = ["resource-mime", "resource-identity", "resource-cycle",
        "resource-missing", "resource-denied", "resource-item-limit", "resource-total-limit", "resource-count-limit",
        "resource-reference-depth", "resource-pixels-limit", "resource-decoded-limit", "resource-pre-cancel"];

    private static string ResourceSource(string recipe) => recipe switch {
        "resource-png" => Wrap("<rect width='300' height='160' fill='navy'/><image href='pixels.png' x='20' y='15' width='260' height='130' preserveAspectRatio='xMidYMid meet'/>"),
        "resource-png-slice" => Wrap("<image href='pixels.png' x='30' y='10' width='240' height='140' preserveAspectRatio='xMaxYMin slice'/>"),
        "resource-png-none" => Wrap("<image href='pixels.png' x='20' y='15' width='260' height='130' preserveAspectRatio='none'/>"),
        "resource-png-transform" => Wrap("<g transform='translate(35 25) rotate(12 110 45) skewX(8)'><image href='pixels.png' width='220' height='90' preserveAspectRatio='none'/></g>"),
        "resource-png-opacity" => Wrap("<rect width='300' height='160' fill='gold'/><g opacity='.55'><image href='pixels.png' x='20' y='20' width='180' height='90'/><image href='pixels.png' x='100' y='50' width='180' height='90'/></g>"),
        "resource-jpeg" => Wrap("<image href='photo.jpg' x='20' y='15' width='260' height='130' preserveAspectRatio='xMidYMid meet'/>"),
        "resource-data-png" => Wrap("<image href='data:image/png;base64," + Convert.ToBase64String(ResourcePng()) + "' x='20' y='15' width='260' height='130' preserveAspectRatio='none'/>"),
        "resource-nested-svg" => Wrap("<image href='nested.svg' x='20' y='10' width='120' height='140' preserveAspectRatio='xMinYMax meet'/><image href='nested.svg' x='160' y='10' width='120' height='140' preserveAspectRatio='none'/>"),
        "resource-nested-defer" => Wrap("<image href='nested.svg' x='20' y='10' width='120' height='140' preserveAspectRatio='defer xMidYMid meet'/><image href='nested.svg' x='160' y='10' width='120' height='140' preserveAspectRatio='xMidYMid meet'/>"),
        "resource-external-use" => Wrap("<use href='library.svg#tile' x='20' y='25' fill='teal'/><use href='library.svg#tile' x='165' y='55' fill='purple'/>"),
        "resource-external-gradient" => Wrap("<rect x='15' y='15' width='270' height='130' fill='url(paint.svg#gradient)'/>"),
        "resource-external-clip" => Wrap("<rect x='15' y='15' width='270' height='130' fill='teal' clip-path='url(paint.svg#clip)'/>"),
        "resource-external-path" => Wrap("<text font-family='ABeeZee' font-size='24' fill='navy'><textPath href='paths.svg#baseline' startOffset='20'>External path</textPath></text>"),
        "resource-css-import" => Wrap("<style>@import 'styles/main.css'; rect {stroke:navy;stroke-width:3}</style><rect class='tile' x='20' y='20' width='260' height='120'/>"),
        "resource-pattern-image" => Wrap("<defs><pattern id='tiles' patternUnits='userSpaceOnUse' width='48' height='24'><image href='pixels.png' width='48' height='24' preserveAspectRatio='none'/></pattern></defs><rect x='15' y='15' width='270' height='130' fill='url(#tiles)'/>"),
        "resource-mask-image" => Wrap("<defs><mask id='picture' maskUnits='userSpaceOnUse' x='0' y='0' width='300' height='160' color-interpolation='sRGB'><image href='pixels.png' width='300' height='160' preserveAspectRatio='none'/></mask></defs><rect width='300' height='160' fill='purple' mask='url(#picture)'/>"),
        "resource-identity" => Wrap("<use href='first.svg#tile'/><use href='second.svg#tile' x='140'/>"),
        "resource-cycle" => Wrap("<use href='cycle-a.svg#node'/>"),
        "resource-missing" => Wrap("<use href='library.svg#absent'/>"),
        "resource-total-limit" or "resource-count-limit" or "resource-pixels-limit" or "resource-decoded-limit"
            => Wrap("<image href='pixels.png' x='10' y='20' width='120' height='120'/><image href='other-pixels.png' x='160' y='20' width='120' height='120'/>"),
        "resource-reference-depth" => ResourceSource("resource-external-use"),
        "resource-mime" or "resource-denied" or "resource-item-limit" or "resource-pre-cancel" => ResourceSource("resource-png"),
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    };

    private static IPdfSvgResourceResolver? ResourceResolver(string? control = null)
    {
        if (control is not null && Array.IndexOf(ResourceControls, control) < 0)
            throw new ArgumentOutOfRangeException(nameof(control));
        return control == "resource-denied" ? null : new FixedSvgResolver(control);
    }

    // Verbatim byte transcription of the existing CC0 I15 rgba.png card (4x2),
    // inspected as source bytes. No encoder or decoder ran to create this helper.
    private static byte[] ResourcePng() => [
        0x89,0x50,0x4e,0x47,0x0d,0x0a,0x1a,0x0a,0,0,0,0x0d,0x49,0x48,0x44,0x52,
        0,0,0,4,0,0,0,2,8,6,0,0,0,0x7f,0xa8,0x7d,0x63,
        0,0,0,0x29,0x49,0x44,0x41,0x54,0x78,0xda,0x63,0xf9,0xcf,0xc0,0xc0,0xc0,
        0xf8,0x9f,0xc1,1,0x48,0x38,0xfc,0xff,0xcf,0x50,0xcf,0x22,0xa4,0xe8,0xf8,
        0xff,0x43,0xe5,0xef,0x46,0x29,0x11,0xf9,3,0x8c,0x8c,0x8f,0x1a,0,0xcd,0x0f,
        0x0c,0xce,0xb9,0xfb,0xfc,0x5c,0,0,0,0,0x49,0x45,0x4e,0x44,0xae,0x42,0x60,0x82];

    private sealed class FixedSvgResolver(string? control) : IPdfSvgResourceResolver
    {
        // Null is the actual top-level document origin. The importer passes
        // these opaque returned identities back for nested relative references.
        // There is no URL resolution, filesystem access or host-origin guessing.
        private (string Identity, string Media, string? Text, string? Embedded) Select(PdfSvgResourceRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            var entry = (request.ReferringResource, request.Reference) switch {
                (null, "pixels.png") => ("am-svg:images/pixels.png", "image/png", (string?)null, (string?)null),
                (null, "other-pixels.png") => ("am-svg:images/other-pixels.png", "image/png", (string?)null, (string?)null),
                ("am-svg:documents/nested.svg", "../images/pixels.png") => ("am-svg:images/pixels.png", "image/png", (string?)null, (string?)null),
                (null, "photo.jpg") => ("am-svg:images/photo.jpg", "image/jpeg", (string?)null, "sample-jpeg-rgb.jpg"),
                (null, "nested.svg") => ("am-svg:documents/nested.svg", "image/svg+xml", Nested, (string?)null),
                (null, "library.svg") => ("am-svg:documents/library.svg", "image/svg+xml", Library, (string?)null),
                (null, "paint.svg") or ("am-svg:styles/main.css", "../paint.svg")
                    => ("am-svg:documents/paint.svg", "image/svg+xml", Paint, (string?)null),
                (null, "paths.svg") => ("am-svg:documents/paths.svg", "image/svg+xml", Paths, (string?)null),
                (null, "styles/main.css") => ("am-svg:styles/main.css", "text/css", "@import 'palette.css'; .tile {fill:url('../paint.svg#gradient')}", (string?)null),
                ("am-svg:styles/main.css", "palette.css") => ("am-svg:styles/palette.css", "text/css", ".tile {fill:teal;opacity:.85}", (string?)null),
                (null, "first.svg") => ("am-svg:identity-collision", "image/svg+xml", Library, (string?)null),
                (null, "second.svg") => ("am-svg:identity-collision", "image/svg+xml", Library.Replace("white", "gold", StringComparison.Ordinal), (string?)null),
                (null, "cycle-a.svg") or ("am-svg:cycle-b.svg", "cycle-a.svg")
                    => ("am-svg:cycle-a.svg", "image/svg+xml", CycleA, (string?)null),
                ("am-svg:cycle-a.svg", "cycle-b.svg") => ("am-svg:cycle-b.svg", "image/svg+xml", CycleB, (string?)null),
                _ => throw new InvalidOperationException("The fixed resolver has no entry for this reference and origin.")
            };
            if (control == "resource-mime" && request.Reference == "pixels.png")
                entry.Item2 = "image/jpeg"; // Deliberate payload/MIME mismatch; the loader diagnoses it.
            // Do not manufacture PdfExceptions or enforce the request's lower
            // limit here: the real loader must reject these fixed bounded bytes.
            return entry;
        }
        public PdfSvgResource Resolve(PdfSvgResourceRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested(); var entry = Select(request);
            ReadOnlyMemory<byte> bytes = entry.Embedded is { } fixture
                ? ReadFixture(fixture, cancellationToken) : entry.Text is { } text ? Encoding.UTF8.GetBytes(text) : ResourcePng();
            cancellationToken.ThrowIfCancellationRequested(); return new(entry.Identity, entry.Media, bytes);
        }
        public async ValueTask<PdfSvgResource> ResolveAsync(PdfSvgResourceRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested(); var entry = Select(request);
            ReadOnlyMemory<byte> bytes = entry.Embedded is { } fixture
                ? await ReadFixtureAsync(fixture, cancellationToken).ConfigureAwait(false)
                : entry.Text is { } text ? Encoding.UTF8.GetBytes(text) : ResourcePng();
            cancellationToken.ThrowIfCancellationRequested(); return new(entry.Identity, entry.Media, bytes);
        }
        private static ReadOnlyMemory<byte> ReadFixture(string name, CancellationToken token)
        {
            using var input = typeof(SvgImportSample).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException("The existing fixed JPEG resource is missing.");
            var bytes = new byte[65536]; int length = 0;
            while (length < bytes.Length)
            {
                token.ThrowIfCancellationRequested(); int read = input.Read(bytes, length, Math.Min(1024, bytes.Length - length));
                if (read == 0) return bytes.AsMemory(0, length); length += read;
            }
            throw new InvalidOperationException("The existing JPEG exceeds its fixed sample bound.");
        }
        private static async Task<ReadOnlyMemory<byte>> ReadFixtureAsync(string name, CancellationToken token)
        {
            var input = typeof(SvgImportSample).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException("The existing fixed JPEG resource is missing.");
            Exception? primary = null;
            try
            {
                var bytes = new byte[65536]; int length = 0;
                while (length < bytes.Length)
                {
                    token.ThrowIfCancellationRequested();
                    int read = await input.ReadAsync(bytes.AsMemory(length, Math.Min(1024, bytes.Length - length)), token).ConfigureAwait(false);
                    if (read == 0) return bytes.AsMemory(0, length); length += read;
                }
                throw new InvalidOperationException("The existing JPEG exceeds its fixed sample bound.");
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                try { await input.DisposeAsync().ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { primary.Data["PdfLibrary.CleanupFailed"] = true; }
            }
        }
        private const string Nested = "<svg xmlns='http://www.w3.org/2000/svg' width='80' height='40' viewBox='0 0 80 40' preserveAspectRatio='xMaxYMin slice'><rect width='80' height='40' fill='teal'/><circle cx='60' cy='15' r='12' fill='gold'/><image href='../images/pixels.png' x='5' y='20' width='32' height='16'/></svg>";
        private const string Library = "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='80'><defs><g id='tile'><rect width='100' height='80' rx='12'/><circle cx='50' cy='40' r='20' fill='white'/></g></defs></svg>";
        private const string Paint = "<svg xmlns='http://www.w3.org/2000/svg' width='300' height='160'><defs><linearGradient id='gradient'><stop offset='0' stop-color='navy'/><stop offset='1' stop-color='orange'/></linearGradient><clipPath id='clip'><circle cx='150' cy='80' r='60'/></clipPath></defs></svg>";
        private const string Paths = "<svg xmlns='http://www.w3.org/2000/svg' width='300' height='160'><defs><path id='baseline' d='M20 110 C90 25 210 25 280 110'/></defs></svg>";
        private const string CycleA = "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='80'><g id='node'><use href='cycle-b.svg#node'/></g></svg>";
        private const string CycleB = "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='80'><g id='node'><use href='cycle-a.svg#node'/></g></svg>";
    }
}
