using System.Globalization;

namespace PdfLibrary;

// All content is generated from fixed vocabulary and formatted numeric scalars.
// No source text is accepted by this ASCII-only, valid UTF-8 output builder.
internal sealed class SvgExportPlan(SvgExportBudget budget) : IDisposable
{
    private const int ChunkSize = 4096;
    private sealed class Chunk(byte[] bytes) { internal readonly byte[] Bytes=bytes; internal int Count; internal Chunk? Next; }
    private Chunk? first, last;
    private long storage;
    internal long Length { get; private set; }
    internal void Text(ReadOnlySpan<char> text)
    {
        if (text.Length > budget.Limits.MaxOutputBytes-Length) throw budget.Limit("MaxOutputBytes");
        while (!text.IsEmpty)
        {
            if (last is null || last.Count==ChunkSize)
            {
                const long required=ChunkSize+128;
                budget.Reserve(required);
                try
                {
                    budget.Work(2L*ChunkSize); // Initialization and failure-safe eventual clearing.
                    var chunk=new Chunk(new byte[ChunkSize]);
                    if(last is null)first=chunk;else last.Next=chunk;last=chunk;storage+=required;
                }
                catch { budget.Release(required); throw; }
            }
            int n=Math.Min(1024,Math.Min(text.Length,ChunkSize-last.Count));budget.Work(n);
            for(int i=0;i<n;i++)
            {char ch=text[i];if(ch>127)throw new InvalidOperationException("Only generated ASCII belongs in the SVG plan.");last.Bytes[last.Count+i]=(byte)ch;}
            last.Count+=n;Length+=n;text=text[n..];
        }
    }
    internal void Number(double value)
    {
        budget.Work(32);if(!double.IsFinite(value))throw budget.Unsupported("SvgNumericProfile");
        Span<char> characters=stackalloc char[32];
        if(!value.TryFormat(characters,out int written,"G17",CultureInfo.InvariantCulture))throw budget.Unsupported("SvgNumericProfile");
        Text(characters[..written]);
    }
    internal void Integer(int value)
    {Span<char> text=stackalloc char[16];budget.Work(16);if(!value.TryFormat(text,out int written,provider:CultureInfo.InvariantCulture))throw new InvalidOperationException();Text(text[..written]);}
    internal async ValueTask Write(Stream destination,bool asynchronous)
    {
        // Every remaining byte-copy/write charge is knowable from the complete
        // plan. Admit it before the first mutation of the caller destination.
        budget.Work(Length);
        for(var chunk=first;chunk is not null;chunk=chunk.Next)
            for(int at=0;at<chunk.Count;)
            {
                int n=Math.Min(1024,chunk.Count-at);budget.Check();
                if(asynchronous)await destination.WriteAsync(chunk.Bytes.AsMemory(at,n),budget.Token).ConfigureAwait(false);
                else destination.Write(chunk.Bytes,at,n);
                budget.Check();at+=n;
            }
    }
    public void Dispose()
    {
        while(first is { } chunk){first=chunk.Next;chunk.Next=null;Array.Clear(chunk.Bytes);}
        last=null;Length=0;if(storage!=0){budget.Release(storage);storage=0;}
    }
}

internal sealed record SvgExportFrame(PdfPageBox Region,int Rotation,double Width,double Height,PdfRenderMatrix PageToSvg)
{
    internal static SvgExportFrame Create(PdfPageInfo page,SvgExportSettings settings,SvgExportBudget budget)
    {
        var media=page.MediaBox;
        var selected=settings.Box switch {
            PdfRenderPageBox.Media=>media, PdfRenderPageBox.Bleed=>page.BleedBox??page.CropBox??media,
            PdfRenderPageBox.Trim=>page.TrimBox??page.CropBox??media, PdfRenderPageBox.Art=>page.ArtBox??page.CropBox??media,
            _=>page.CropBox??media
        };
        if(!SvgExportSettings.Valid(media)||!SvgExportSettings.Valid(selected))throw budget.Unsupported("SvgPageGeometry");
        budget.Reserve(384);var region=Intersect(media,selected);
        if(settings.Region is { } requested)region=Intersect(region,requested);
        double w=region.Right-region.Left,h=region.Top-region.Bottom;
        if(!double.IsFinite(w)||!double.IsFinite(h))throw budget.Unsupported("SvgPageGeometry");
        int rotation=(page.Rotation+settings.Rotation)%360;
        var matrix=rotation switch {
            0=>new PdfRenderMatrix(1,0,0,-1,-region.Left,region.Top),
            90=>new(0,1,1,0,-region.Bottom,-region.Left),
            180=>new(-1,0,0,1,region.Right,-region.Bottom),
            270=>new(0,-1,-1,0,region.Top,region.Right),
            _=>throw budget.Unsupported("SvgPageRotation")
        };
        return new(region,rotation,rotation is 90 or 270?h:w,rotation is 90 or 270?w:h,matrix);
        static PdfPageBox Intersect(PdfPageBox a,PdfPageBox b)
        {
            var result=new PdfPageBox(Math.Max(a.Left,b.Left),Math.Max(a.Bottom,b.Bottom),Math.Min(a.Right,b.Right),Math.Min(a.Top,b.Top));
            if(!SvgExportSettings.Valid(result))throw new ArgumentException("The selected SVG region has no positive intersection.","options");
            return result;
        }
    }
}
