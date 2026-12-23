namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool RenderingUncoloredStencil(Reference identity,long origin)
    {
        var source=ReadImportObject(identity);
        return source.Stream&&source.Value is Dictionary dictionary&&TryGet(dictionary,"ImageMask",out var raw)
            &&ResolveTextValue(raw) is Boolean{IsTrue:true};
    }
}
