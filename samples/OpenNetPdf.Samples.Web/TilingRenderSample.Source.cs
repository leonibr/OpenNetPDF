using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class TilingRenderSample
{
    // Original fixed teaching inputs. Source construction is performed only by a
    // requested sample handler; no document generation or rendering ran on delivery.
    internal static byte[] Source(string recipe,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0&&recipe is not ("tiny-step" or "uncolored-color" or "active-cycle"))
            throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        bool uncolored=recipe.StartsWith("uncolored-",StringComparison.Ordinal);
        int tiling=recipe is "no-distortion" or "tiny-step"?2:recipe=="faster-spacing"?3:1;
        string x=recipe=="tiny-step"?".001":recipe is "negative-x" or "negative-both"?"-26":recipe=="overlap"?"14":"26";
        string y=recipe=="tiny-step"?".001":recipe is "negative-y" or "negative-both"?"-26":recipe=="overlap"?"14":"26";
        string matrix=recipe switch {
            "skew"=>"[1 .3 -.2 1 7 9]","reflection"=>"[-1 .15 0 1 175 5]",
            _=>"[1 0 0 1 3.25 4.5]"
        };
        string box=recipe=="bbox-clip"?"[3 3 18 18]":"[0 0 24 24]";
        string select=uncolored?recipe=="uncolored-gray"?"/PG cs .3 /P scn\n":"/PC cs .1 .55 .9 /P scn\n"
            :"/Pattern cs /P scn\n";
        string backdrop=".2 .35 .65 rg 0 0 200 160 re f\n";
        string content=backdrop+(recipe=="outer-alpha-blend"?"/Outer gs\n":"")+select;
        if(recipe=="uncolored-stroke")content=backdrop+"/PC CS .85 .2 .3 /P SCN 12 w 20 25 m 180 135 l S\n";
        else if(recipe=="uncolored-stencil")content+="q 160 0 0 110 20 25 cm /Stencil Do Q\n";
        else if(recipe=="caller-clip")content+="q 45 35 115 85 re W n 0 0 200 160 re f Q\n";
        else if(recipe=="caller-matrix")content+="q .85 .15 -.1 .9 25 5 cm 10 10 170 130 re f Q\n";
        else if(recipe=="form-initial")content=backdrop+"q .8 .1 -.15 .9 25 12 cm /Caller Do Q\n";
        else content+="15 15 170 130 re f\n";

        string cell=uncolored?"2 2 20 8 re f 2 12 m 22 12 l 12 23 l h f\n"
            :".9 .15 .1 rg 2 2 20 8 re f .1 .65 .3 rg 2 12 m 22 12 l 12 23 l h f\n";
        if(recipe=="nested-form")cell="/CellForm Do\n";
        if(recipe=="nested-image")cell="q 20 0 0 20 2 2 cm /Image Do Q\n";
        if(recipe=="nested-pattern")cell="/Pattern cs /P2 scn 0 0 24 24 re f\n";
        if(recipe=="active-cycle")cell="/Pattern cs /P2 scn 0 0 24 24 re f\n";
        if(recipe=="uncolored-color")cell="1 0 0 rg 0 0 24 24 re f\n";
        if(recipe is "cell-alpha" or "outer-alpha-blend" or "overlap")cell="/Inner gs\n"+cell;
        if(recipe=="cell-soft-mask")cell="/Masked gs\n"+cell;
        if(recipe=="cell-group")cell="/Group Do\n";

        using var output=new MemoryStream(new byte[SourceLimit],true);output.SetLength(0);
        var offsets=new List<long>(18){0};
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Group << /S /Transparency /CS /DeviceRGB /I true /K false >> /Resources << /Pattern << /P 5 0 R >> /ColorSpace << /PG [/Pattern /DeviceGray] /PC [/Pattern /DeviceRGB] >> /XObject << /Stencil 8 0 R /Caller 16 0 R >> /ExtGState << /Outer 10 0 R >> >> /Contents 4 0 R >>");
        Stream("",Encoding.ASCII.GetBytes(content));
        string cellResources=uncolored?"<< /XObject << /CellForm 6 0 R /Stencil 8 0 R >> >>"
            :"<< /Pattern << /P2 9 0 R >> /XObject << /CellForm 6 0 R /Image 7 0 R /Group 14 0 R >> /ExtGState << /Inner 11 0 R /Masked 17 0 R >> >>";
        if(recipe=="active-cycle")cellResources="<< /Pattern << /P2 5 0 R >> >>";
        Stream("/Type /Pattern /PatternType 1 /PaintType "+(uncolored?"2":"1")+" /TilingType "+N(tiling)
            +" /BBox "+box+" /XStep "+x+" /YStep "+y+" /Matrix "+matrix+" /Resources "+cellResources,
            Encoding.ASCII.GetBytes(cell));
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24] /Matrix [1 .1 0 1 0 0] /Resources << >>",
            Encoding.ASCII.GetBytes((uncolored?"":".75 .2 .8 rg ")+"2 2 18 18 re f\n"));
        Stream("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8",
            [255,30,20,20,220,60,30,60,255,255,230,20]);
        Stream("/Type /XObject /Subtype /Image /Width 8 /Height 1 /ImageMask true /BitsPerComponent 1 /Decode [0 1]",[0xAA]);
        Stream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 2 /BBox [0 0 6 6] /XStep 8 /YStep 8 /Matrix [1 0 0 1 0 0] /Resources << >>",
            Encoding.ASCII.GetBytes(".8 .25 .7 rg 0 0 5 5 re f\n"));
        Object("<< /Type /ExtGState /ca .6 /CA .7 /BM /Screen >>");
        Object("<< /Type /ExtGState /ca .5 /CA .5 /BM /Multiply >>");
        Object("<< /S /Alpha /G 13 0 R /TR /Identity >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24] /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << /ExtGState << /Half 15 0 R >> >>",
            Encoding.ASCII.GetBytes("/Half gs 1 g 0 0 12 24 re f\n"));
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24] /Group << /S /Transparency /CS /DeviceRGB /I false /K true >> /Resources << /ExtGState << /Inner 11 0 R >> >>",
            Encoding.ASCII.GetBytes("/Inner gs .9 .2 .1 rg 2 2 16 16 re f .1 .4 .9 rg 9 9 13 13 re f\n"));
        Object("<< /Type /ExtGState /ca .6 /CA .6 >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 160] /Matrix [.8 .1 -.1 .8 0 0] /Resources << /Pattern << /P 5 0 R >> >>",
            Encoding.ASCII.GetBytes("/Pattern cs /P scn q 1 0 0 1 25 10 cm 15 15 170 130 re f Q\n"));
        Object("<< /Type /ExtGState /SMask 12 0 R >>");
        long xref=output.Position;
        Write("xref\n0 "+N(offsets.Count)+"\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Write("trailer\n<< /Size "+N(offsets.Count)+" /Root 1 0 R >>\nstartxref\n"+N(xref)+"\n%%EOF\n");
        return output.ToArray();
        void Begin(){offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n");}
        void Object(string value){Begin();Write(value+"\nendobj\n");}
        void Stream(string entries,byte[] bytes)
        {Begin();Write("<< "+entries+" /Length "+N(bytes.Length)+" >>\nstream\n");output.Write(bytes);Write("\nendstream\nendobj\n");}
        void Write(string value){token.ThrowIfCancellationRequested();output.Write(Encoding.ASCII.GetBytes(value));}
        static string N(long value)=>value.ToString(CultureInfo.InvariantCulture);
    }

    private static async Task<object> SourceControl(string control,bool asynchronous,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));token=deadline.Token;
        var input=new TilingInput(Source(control,token),asynchronous);
        PdfDocument? document=null;Exception? primary=null;object? diagnostic=null;
        string operation=asynchronous?"OpenAsync":"Open";
        try
        {
            try
            {
                document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false)
                    :PdfDocument.Open(input,OpenOptions(),token);
            }
            catch(PdfException error) when(error.Code=="MalformedInput"&&error.FeatureId=="PDF-001"&&error.Operation==operation)
            {diagnostic=new{error.Code,error.FeatureId,error.Operation,error.SourceOffset};}
            if(diagnostic is null)throw new InvalidOperationException("The malformed tiling source unexpectedly acquired.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();
        return new{status=StatusFor(control),control,asynchronous,diagnostic,sourceClosed=input.Closed,
            qualification="Fixed native forbidden uncolored-color operator or active pattern cycle; a source admission consumer, not authoring argument validation. No source or check ran."};
    }
}
