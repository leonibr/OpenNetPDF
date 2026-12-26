# Explicit Full and Subset TrueType embedding

Implementation ticket: I13-IMPLEMENT-01. **Broader verification is deferred.**
The R1 ledger records authorized build and public-API test results.
They do not establish arbitrary font compatibility, rendering fidelity, a
smaller-file guarantee or a performance result.

```csharp
using var source = File.OpenRead("licensed-static-font.ttf");
using var builder = PdfDocumentBuilder.Create();
var font = builder.EmbedTrueTypeFont(source, new PdfFontOptions
{
    LeaveOpen = true,
    EmbeddingMode = PdfFontEmbeddingMode.Subset,
    MaxInputBytes = 65_536,
    MaxTables = 32,
    MaxGlyphs = 512,
    MaxSubsetBytes = 65_536,
    MaxSubsetDepth = 64,
    MaxSubsetEdges = 4096
}, cancellationToken);
builder.AddPage(new PdfPageSize(612, 792))
    .DrawText(font, "H i:j;", 40m, 700m, 18m, cancellationToken);
using var output = new MemoryStream(new byte[1_048_576], writable: true);
output.SetLength(0);
builder.Save(output, new PdfSaveOptions
{
    LeaveOpen = true,
    MaxOutputBytes = 1_048_576
}, cancellationToken);
byte[] detachedPdf = output.ToArray();
```

`Full` is the default. The embedding mode and subset limits are copied into each
registered font. The builder owns its font bytes; it never retains the caller
stream. Use `EmbedTrueTypeFontAsync` / `SaveAsync` for asynchronous caller I/O.

Subset preserves original glyph IDs and complete horizontal metrics, retains glyph
zero and composite dependencies, and empties unused outline slots. Only committed
shown printable-ASCII characters enter the sparse cmap; component-only glyphs
create no text mappings. An unused font creates no output font objects. Each Save
builds a fresh bounded candidate and uses the same immutable program for count and
emission. Original commands/font data remain available for later saves.

The admitted static-font table/version profile and embedding rights are explicit.
No-subsetting/bitmap-only rights or unsupported tables refuse Subset; there is no
silent fallback. Names are rebuilt for the subset while retaining license notices.
No shaping, arbitrary Unicode, CFF, variable/color fonts or standalone font-install
compatibility is claimed. Codepage flags and sparse coverage fields follow the
current Architect policy rather than copying stale source mapping claims.

The existing `/features/PDF-012` page adds sparse and ASCII95 Full/Subset downloads,
sync/async variants, a recipe description and a subset-byte refusal. The fixed
sample uses the existing licensed ABeeZee resource with no font upload or lookup,
bounded output, cancellation, no-store/nosniff and fixed filenames. Browser fonts
and old Full-font previews do not validate newly subset PDF output.

Remaining checks include exhaustive rights/profile/graph/depth/edge failures, cancellation,
storage overlap and cleanup, repeated saves, output checksums/names/mappings,
independent render/extraction equivalence, HTTP behavior and measured CPU/memory.
The cumulative review happens at 20 integrated implementation tickets.
