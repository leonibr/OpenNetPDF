namespace OpenNetPdf.Samples.Web;

internal static partial class CodecRenderSample
{
    private static (string Recipe,string Preset) Selection(string recipe)=>recipe switch {
        "fax-1d"=>("fax-1d","runs"),"fax-1d-inverted"=>("fax-1d","runs-inverted-flag"),
        "fax-mixed"=>("fax-2d","mixed"),"fax-group4"=>("fax-2d","group4"),
        "fax-group4-inverted"=>("fax-2d","group4-inverted-flag"),"jbig2-mmr"=>("jbig2-mmr","mmr"),
        "jbig2-generic-0"=>("jbig2-arithmetic","generic-0"),"jbig2-generic-1"=>("jbig2-arithmetic","generic-1"),
        "jbig2-generic-2"=>("jbig2-arithmetic","generic-2"),"jbig2-generic-3"=>("jbig2-arithmetic","generic-3"),
        "jbig2-refinement-0"=>("jbig2-arithmetic","refinement-0"),"jbig2-refinement-1"=>("jbig2-arithmetic","refinement-1"),
        "jbig2-text-arithmetic"=>("jbig2-text","arithmetic"),"jbig2-text-huffman"=>("jbig2-text","huffman"),
        "jbig2-text-retained-context"=>("jbig2-text","retained-context"),
        "jbig2-halftone-grid"=>("jbig2-halftone","grid"),"jbig2-halftone-skip"=>("jbig2-halftone","skip"),
        "jpeg-progressive-gray"=>("jpeg-progressive","gray"),"jpeg-progressive-rgb"=>("jpeg-progressive","rgb"),
        "jp2-lossless-gray"=>("jp2-lossless","gray"),"jp2-lossless-rgb"=>("jp2-lossless","rgb"),
        "jp2-lossless-gray16"=>("jp2-lossless","gray16"),"jp2-lossy-rgb"=>("jp2-lossy","rgb"),
        "jp2-alpha"=>("jp2-alpha","rgba"),"tiff-gray2-strips"=>("tiff-basic","gray2-strips"),
        "tiff-rgb16-planar-rotated"=>("tiff-basic","rgb16-planar-rotated"),"tiff-rgba8-tile"=>("tiff-basic","rgba8-tile"),
        "tiff-palette4-packbits"=>("tiff-basic","palette4-packbits"),
        "tiff-gray8-lzw-predictor"=>("tiff-lzw","gray8-lzw-predictor"),"tiff-gray16-lzw-predictor"=>("tiff-lzw","gray16-lzw-predictor"),
        "tiff-fax-mh"=>("tiff-fax","fax-mh"),"tiff-fax-t4"=>("tiff-fax","fax-t4"),"tiff-fax-t6"=>("tiff-fax","fax-t6"),
        "tiff-pages-0"=>("tiff-fax","fax-pages-0"),"tiff-pages-1"=>("tiff-fax","fax-pages-1"),
        "tiff-pages-2"=>("tiff-fax","fax-pages-2"),
        _=>throw new ArgumentOutOfRangeException(nameof(recipe))
    };

    internal static async Task<byte[]> Source(string recipe,bool asynchronous,CancellationToken token)
    {
        if(recipe.StartsWith("inline-",StringComparison.Ordinal))
            return await InlineSource(recipe,asynchronous,token).ConfigureAwait(false);
        var selected=Selection(recipe);token.ThrowIfCancellationRequested();
        using var output=new MemoryStream(new byte[SourceLimit],true);output.SetLength(0);
        using(var builder=PdfDocumentBuilder.Create(new PdfBuildOptions {
            MaxPages=1,MaxImages=1,MaxIndirectObjects=64,MaxImageDimension=64,MaxImagePixels=4096,
            MaxImageEncodedBytes=65536,MaxImageDecodedBytes=65536,MaxImageRowBytes=1024,
            MaxImageCodecRecords=4096,MaxImageCodecDepth=32,MaxImageCodecScratchBytes=4194304,
            MaxAccountedStorageBytes=33554432,MaxWorkPerOperation=50000000,MaxLifetimeWork=200000000,
            MaxLifetimeImageDecodedBytes=1048576,Deadline=TimeSpan.FromSeconds(30)
        }))
        {
            // Registration keeps the real native fax/JBIG2 stream and paired
            // globals. This sample never invokes DecodeImage or reimports pages.
            var image=await CodecSample.Register(builder,selected.Recipe,selected.Preset,asynchronous,token).ConfigureAwait(false);
            var page=builder.AddPage(new PdfPageSize(200,160));
            page.DrawImage(image,15,35,80,90,token);
            page.DrawImage(image,105,35,80,90,token);
            var options=new PdfSaveOptions {LeaveOpen=true,MaxOutputBytes=SourceLimit,Deadline=TimeSpan.FromSeconds(30)};
            if(asynchronous)await builder.SaveAsync(output,options,token).ConfigureAwait(false);
            else builder.Save(output,options,token);
        }
        token.ThrowIfCancellationRequested();return output.ToArray();
    }
}
