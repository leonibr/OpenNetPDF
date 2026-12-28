namespace OpenNetPdf.Samples.Web;

internal static partial class SvgExportSample
{
    internal const string RasterStatus="Implemented — verification deferred";
    private static readonly string[] RasterTransparencyRecipes=["alpha","blends-rgb","blends-gray","groups",
        "alpha-mask-gray","luminosity-mask-gray","journey","group-icc-cmyk","group-cal-gray",
        "mask-transfer-stitching","mask-clip-reuse","text-knockout-on","text-knockout-off"];
    private static readonly string[] RasterShadingRecipes=["function-two-input","axial-calculator","pattern-soft-mask",
        "mesh-free","mesh-coons","mesh-tensor"];
    private static readonly string[] RasterTilingRecipes=["constant-spacing","uncolored-stencil","cell-soft-mask","nested-pattern"];
    internal static readonly string[] RasterRecipes=[
        ..RasterTransparencyRecipes.Select(recipe=>"raster-transparency-"+recipe),
        ..RasterShadingRecipes.Select(recipe=>"raster-shading-"+recipe),
        ..RasterTilingRecipes.Select(recipe=>"raster-tiling-"+recipe),
        "raster-region","raster-rotation","raster-additional-rotation","raster-transparent","raster-ceil-edge","raster-text-explicit-binding"];
    private static bool IsRaster(string recipe)=>recipe.StartsWith("raster-",StringComparison.Ordinal);
    private static int SourcePage(string recipe)=>recipe=="raster-transparency-blends-gray"?1:0;
    private static async Task<byte[]> RasterSource(string recipe,bool asynchronous,CancellationToken token)
    {
        if(recipe=="raster-denied-extraction")return SecurityReadSample.ImportSource("user",-20,token);
        if(recipe.StartsWith("raster-transparency-",StringComparison.Ordinal))
            return(await RasterTransparencySample.Source(recipe[20..],asynchronous,token).ConfigureAwait(false)).Pdf;
        if(recipe.StartsWith("raster-shading-",StringComparison.Ordinal))return ShadingRenderSample.Source(recipe[15..],token);
        if(recipe.StartsWith("raster-tiling-",StringComparison.Ordinal))return TilingRenderSample.Source(recipe[14..],token);
        if(recipe=="raster-text-explicit-binding")return await RasterTextSample.Source("explicit-binding",asynchronous,token).ConfigureAwait(false);
        string source=recipe switch{"raster-region" or "raster-ceil-edge"=>"fill-rules",
            "raster-rotation"=>"rotation","raster-additional-rotation"=>"curves","raster-transparent"=>"transparent",_=>throw new ArgumentOutOfRangeException(nameof(recipe))};
        return await RasterPathsSample.Source(source,asynchronous,token).ConfigureAwait(false);
    }
}
