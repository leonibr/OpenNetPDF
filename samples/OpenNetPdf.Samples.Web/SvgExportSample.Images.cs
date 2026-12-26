namespace OpenNetPdf.Samples.Web;

internal static partial class SvgExportSample
{
    internal const string ImageStatus="Implemented — verification deferred";
    internal const string InlineImageStatus="Implemented — verification deferred";
    private static readonly string[] ImageColorRecipes=["indexed-image","calgray-image","calrgb-image","lab-image",
        "default-rgb-image","calibrated-stencil","calgray-matte","calrgb-matte","default-rgb-matte"];
    private static readonly string[] ImageIccRecipes=["v2-gray","v4-gray","v2-rgb","v4-rgb","rgb-lut16","cmyk-lut16",
        "default-cmyk","indexed-icc","indexed-rgb-matte-nearest","indexed-rgb-matte-smooth",
        "indexed-icc-matte-nearest","indexed-icc-matte-smooth"];
    internal static readonly string[] ImageRecipes=[
        ..RasterImagesSample.Recipes.Select(recipe=>"image-native-"+recipe),
        ..CodecRenderSample.Recipes.Select(recipe=>"image-codec-"+recipe),
        ..ImageColorRecipes.Select(recipe=>"image-color-"+recipe),
        ..ImageIccRecipes.Select(recipe=>"image-icc-"+recipe)];
    private static async Task<byte[]> ImageSource(string recipe,bool asynchronous,CancellationToken token)
    {
        if(recipe.StartsWith("image-native-",StringComparison.Ordinal))
            return await RasterImagesSample.Source(recipe[13..],asynchronous,token).ConfigureAwait(false);
        if(recipe.StartsWith("image-codec-",StringComparison.Ordinal))
            return await CodecRenderSample.Source(recipe[12..],asynchronous,token).ConfigureAwait(false);
        if(recipe.StartsWith("image-color-",StringComparison.Ordinal))return RasterColorSample.Source(recipe[12..],token);
        if(recipe.StartsWith("image-icc-",StringComparison.Ordinal))return RasterIccSample.Source(recipe[10..],token);
        throw new ArgumentOutOfRangeException(nameof(recipe));
    }
}
