namespace OpenNetPdf.Samples.Web;

internal static partial class PatternSample
{
    private static PdfShading Mesh(PdfDocumentBuilder builder, PdfMeshShadingType type,
        byte[] data, PdfFunction? function, CancellationToken token) => builder.AddMeshShading(RgbBounds(), new()
        {
            Type = type, BitsPerCoordinate = 8, BitsPerComponent = 8, BitsPerFlag = 8,
            VerticesPerRow = type == PdfMeshShadingType.LatticeGouraud ? 3 : 0,
            Decode = function is null ? new decimal[] { 0, 240, 0, 160, 0, 1, 0, 1, 0, 1 }
                : new decimal[] { 0, 240, 0, 160, 0, 1 },
            Function = function
        }, data, token);
    private static void MeshFree(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = Page(builder, font, "Type 4: native free-form Gouraud triangles", token);
        // Eight-bit flag/x/y/R/G/B fields. A complete initial triangle, then flags 1 and 2 reuse edges.
        byte[] colors = [0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 255, 0,
            0, 128, 255, 0, 0, 255, 1, 255, 255, 255, 255, 255, 2, 255, 128, 255, 255, 0];
        GradientPair(builder, page, font, Mesh(builder, PdfMeshShadingType.FreeFormGouraud, colors, null, token),
            490, "Direct colors: complete triangle followed by shared-edge flags 1 and 2", token);
        // Flag/x/y/parameter; native function mapping, not pre-evaluated replacement RGB.
        byte[] parameters = [0, 0, 0, 0, 0, 255, 0, 127, 0, 128, 255, 255, 1, 255, 255, 191];
        GradientPair(builder, page, font, Mesh(builder, PdfMeshShadingType.FreeFormGouraud, parameters, Ramp(builder, token), token),
            230, "One-parameter vertices refer to the same native exponential function", token);
    }
    private static void MeshLattice(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = Page(builder, font, "Type 5: three vertices per row, two complete rows", token);
        // No flag field for lattice meshes: x/y/R/G/B. Two rows of three vertices.
        byte[] data = [0, 0, 255, 0, 0, 128, 0, 0, 255, 0, 255, 0, 0, 0, 255,
            0, 255, 255, 255, 0, 128, 220, 0, 255, 255, 255, 255, 255, 0, 255];
        GradientPair(builder, page, font, Mesh(builder, PdfMeshShadingType.LatticeGouraud, data, null, token),
            420, "Native row topology; the middle upper vertex bends the row", token);
        page.DrawText(font, "VerticesPerRow=3. BitsPerFlag is irrelevant to type 5; no flag bytes are supplied.", 28, 330, 11, token);
        page.DrawText(font, "Complete rows and decoded records must be admitted before handle publication.", 28, 305, 11, token);
    }
    private static void Patch(PdfDocumentBuilder builder, PdfFont font, bool tensor, CancellationToken token)
    {
        var page = Page(builder, font, tensor ? "Type 7: tensor patches and interior controls" : "Type 6: Coons patches and shared boundaries", token);
        // Flag byte followed by boundary points in normative stream order, then corner RGBs.
        // Continued flag 1 supplies eight boundary points (and four interior points for type 7), two colors.
        byte[] coons = [0,
            0, 0, 0, 85, 0, 170, 0, 255, 42, 255, 85, 255, 128, 255,
            128, 170, 128, 85, 128, 0, 85, 0, 42, 0,
            255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0,
            1, 170, 255, 212, 255, 255, 255, 255, 170, 255, 85, 255, 0, 212, 0, 170, 0,
            255, 0, 255, 0, 255, 255];
        byte[] tensorData = [0,
            0, 0, 0, 85, 0, 170, 0, 255, 42, 255, 85, 255, 128, 255,
            128, 170, 128, 85, 128, 0, 85, 0, 42, 0,
            42, 85, 42, 170, 85, 170, 85, 85,
            255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0,
            1, 170, 255, 212, 255, 255, 255, 255, 170, 255, 85, 255, 0, 212, 0, 170, 0,
            170, 170, 212, 170, 212, 85, 170, 85,
            255, 0, 255, 0, 255, 255];
        var type = tensor ? PdfMeshShadingType.TensorProductPatch : PdfMeshShadingType.CoonsPatch;
        GradientPair(builder, page, font, Mesh(builder, type, tensor ? tensorData : coons, null, token),
            420, "Initial flag-0 patch and flag-1 continuation: exact native boundary sharing", token);
        // A bow-tie boundary crosses itself. Legal native fold-over is retained, not repaired.
        byte[] foldedCoons = [0, 0, 0, 85, 85, 170, 170, 255, 255, 170, 255, 85, 255, 0, 255,
            85, 170, 170, 85, 255, 0, 170, 0, 85, 0,
            255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0];
        byte[] foldedTensor = [0, 0, 0, 85, 85, 170, 170, 255, 255, 170, 255, 85, 255, 0, 255,
            85, 170, 170, 85, 255, 0, 170, 0, 85, 0,
            85, 85, 85, 170, 170, 170, 170, 85,
            255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0];
        GradientPair(builder, page, font, Mesh(builder, type, tensor ? foldedTensor : foldedCoons, null, token),
            180, "Legal self-crossing boundary: native fold-over is retained", token);
        page.DrawText(font, tensor ? "Sixteen initial coordinate pairs; continuation carries twelve new pairs." :
            "Twelve initial coordinate pairs; continuation carries eight new pairs.", 28, 120, 11, token);
        page.DrawText(font, "No geometric repair, tessellation or color evaluation occurs in Core.", 28, 95, 11, token);
        page.DrawText(font, "Literal records are source examples; bit packing and rendering checks remain deferred.", 28, 70, 11, token);
    }
}
