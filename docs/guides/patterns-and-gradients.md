# Native patterns and gradients

Seat: Implementer. I32-01 through I32-11 follow the batch04
operative contract.
**I32-01..11 implemented — verification deferred.** Core source, matching Web
consumers and usage docs include the complete selected copy/edit/revision journey.
Builds, output, rendering,
interoperability, cancellation and performance checks remain deferred.

The same Web project provides `/patterns` and fixed `/patterns/{recipe}` children:

| Recipe | Selected outcome |
| --- | --- |
| `tiling` | Colored cells, all three tiling types, bounds, steps and matrices |
| `uncolored` | Color-free cells with explicit Gray/RGB paint components |
| `axial` | Native axial shading and shading-pattern painting |
| `radial` | Moving/concentric circles, independent endpoint extensions |
| `stops` | Multiple stops and native exponential/stitching functions |
| `function` | Sampled functions and two-input function-based shading |
| `mesh-free` | Free-form Gouraud triangles and continuation records |
| `mesh-lattice` | Complete Gouraud lattice rows |
| `patch-coons` | Coons patches and shared-edge continuation |
| `patch-tensor` | Tensor-product patches with their additional controls |
| `journey` | Copy/source-close, stamp, geometry edit, rewrite and typed revision |

Each child uses fixed finite values, bounded output and actual public consumers.
They are source examples, not independent rendering or geometry oracles. The
handler offers synchronous or genuinely awaited I/O; resource registration and
drawing are CPU operations without pretend asynchronous counterparts.

## Approved consumer shape

This illustrates the integrated approved API. It is not evidence that the
Core surface builds or executes. Use a fresh destination builder and
finite options as in the Web consumer before adapting this to an application.

```csharp
var function = builder.AddExponentialFunction(new PdfExponentialFunctionOptions
{
    C0 = new decimal[] { 1, 0, 0 },
    C1 = new decimal[] { 0, 0, 1 },
    Exponent = 1
}, token);
var shading = builder.AddAxialShading(new PdfShadingOptions
{
    ColorSpace = PdfPatternColorSpace.DeviceRgb,
    Bounds = new PdfPageBox(0, 0, 300, 200)
}, new decimal[] { 0, 0, 300, 0 }, function,
    new PdfGradientOptions { ExtendStart = true, ExtendEnd = true }, token);
var page = builder.AddPage(new PdfPageSize(612, 792));
page.PaintShading(shading, token);
// CPU resource construction is synchronous; actual output uses awaited I/O.
await builder.SaveAsync(output, saveOptions, token);
```

Functions are native PDF resources. Core does not evaluate them, sample a gradient
into substitute colors, tessellate meshes, enumerate tiles or allocate a raster.
Sampled functions retain their packed sample data and selected interpolation;
mesh types4–7 retain their distinct topology and encoded payloads. Source function
arrays are a structural reader/copy profile; the public authoring API does not
invent an array-valued overload.

The axial recipe also uses exactly two stops with domains[2,5] and[-2,3]. A
function Domain constrains input rather than normalizing it. Nonunit intervals
therefore use one native type3 parent with Encode[0,1] and one unit-domain linear
type2 child; unit-domain two-stop gradients need only the child. Both resources
are charged and frozen atomically. There is no approximate coefficient rewrite.

Selected graph import/rewrite, opaque stamps, ScaleContent, BoxOnly, rotation,
removal and typed revisions are integrated. Framed patterned pages place their
exact concatenated decoded original streams and authored content in one scoped
Form retaining the original resources. The enclosing scale covers both stamp
layers; pattern matrices retain their lexical initial space. Raw/Flate output,
reachable copied-object numbering and candidate bounds/resource admission share
sync/async contracts. These are source implementations, not proven output behavior.

## Coordinates, color and ownership

Pattern Matrix binds to the lexical parent's initial coordinate space. Direct
PaintShading uses the current CTM. Bounds clip painting; tiling steps may be negative,
and their sign or phase must not be normalized away. A shading's own Matrix is
separate from an outer shading-pattern Matrix. Geometry edits must preserve these
relationships or refuse atomically before publishing the affected edit.

Colored patterns take no external color components. Uncolored patterns take one
Gray or three RGB components and transitively forbid color-setting dependencies.
Only color-free text/paths and selected color-free Forms/groups are included;
ordinary image painting is prohibited there, and no stencil-image authoring API
is selected. q/Q retains the current pattern/color state. Existing solid setters
replace that subset, including opaque text stamps' solid-color reset.

Handles and completed recordings belong to one builder. Only already completed
same-owner dependencies can be attached. Caller memory is copied during admission,
not borrowed for later saving. Abandoned recordings count against finite limits.
Source resource traversal includes unused declared definitions, distinguishes graph
sharing from active-path cycles, and preserves original numeric/filter/data values.
Decorative pattern-cell text is validated but excluded from page extraction;
page text painted with a pattern remains ordinary extracted text.

Implicit pattern transparency groups follow the PDF pattern rules; they are not
extra emitted Form objects. I31 masks and alpha remain separately bounded. Native
resource size bounds do not bound a downstream renderer's pixel, tile or spline work.

## Limits and remaining scope

The fixed Web journeys cap output at8pages and1MiB, use owned finite output buffers,
RequestAborted plus operation deadlines, no-store and nosniff. There are no uploads,
arbitrary source dictionaries/functions, runtime assets or request-time rendering.
Library limits additionally bound patterns, shadings, functions, stops, depth,
invocations, samples, mesh records, decoded pattern data, work and storage overlap.
Their configured values describe logical accounting, not measured CPU or memory.

Gray/RGB and native function types0/2/3 are selected. Calculator functions, further
color models, higher-dimensional functions, stencil authoring and renderer evaluation
budgets remain explicit future scope. Source preservation must refuse unsupported
profiles rather than substitute a solid paint or successful empty text.

Before I32-11 handover, earlier authoring tickets must state their actual import,
stamp and geometry boundary. Their generated-document read/extract integration does
not itself complete the separate copy/edit/revision journey. Final labels and
ticket counts advance only after Core, the matching same-Web consumer and accurate
usage/limitation documentation are integrated.
