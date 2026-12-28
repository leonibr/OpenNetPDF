namespace OpenNetPdf.Samples.Web;

internal static partial class ShadingRenderSample
{
    // Original existing I32 record examples, consumed through the public native
    // authoring API. No mesh encoder, decoder, render or comparison runs here
    // until a caller requests this fixed sample source.
    private static async Task<object> MalformedMeshControl(bool asynchronous,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var input=new ShadingInput(MalformedMeshSource(token),asynchronous);
        PdfDocument? document=null;Exception? primary=null;object? diagnostic=null;
        string operation=asynchronous?"OpenAsync":"Open";
        try
        {
            try
            {
                document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false)
                    :PdfDocument.Open(input,OpenOptions(),token);
            }
            catch(PdfException error) when(error.Code=="MalformedInput"&&error.FeatureId=="PDF-015"&&error.Operation==operation)
            {diagnostic=new{error.Code,error.FeatureId,error.Operation,error.SourceOffset};}
            if(diagnostic is null)throw new InvalidOperationException("The invalid native mesh flag unexpectedly acquired.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();
        return new{status=StatusFor("mesh-malformed"),control="mesh-malformed",asynchronous,diagnostic,
            sourceClosed=input.Closed,qualification="Original fixed native source with forbidden initial flag3; source acquisition control only, unexecuted."};
    }

    private static byte[] MalformedMeshSource(CancellationToken token)
    {
        // This deliberately malformed native source bypasses the public builder,
        // whose argument validation would reject it before reader acquisition.
        using var output=new MemoryStream(new byte[SourceLimit],true);output.SetLength(0);
        var offsets=new List<long>(6){0};
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Resources << /Shading << /S 5 0 R >> >> /Contents 4 0 R >>");
        Stream("",System.Text.Encoding.ASCII.GetBytes("/S sh\n"));
        Stream("/ShadingType 4 /ColorSpace /DeviceRGB /BitsPerCoordinate 8 /BitsPerComponent 8 /BitsPerFlag 8 /Decode [10 190 10 150 0 1 0 1 0 1]",
            [3,0,0,255,0,0, 0,255,0,0,255,0, 0,128,255,0,0,255]);
        long xref=output.Position;
        Write("xref\n0 "+N(offsets.Count)+"\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10",System.Globalization.CultureInfo.InvariantCulture)+" 00000 n \n");
        Write("trailer\n<< /Size "+N(offsets.Count)+" /Root 1 0 R >>\nstartxref\n"+N(xref)+"\n%%EOF\n");
        return output.ToArray();
        void Begin(){offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n");}
        void Object(string value){Begin();Write(value+"\nendobj\n");}
        void Stream(string entries,byte[] bytes)
        {Begin();Write("<< "+entries+" /Length "+N(bytes.Length)+" >>\nstream\n");output.Write(bytes);Write("\nendstream\nendobj\n");}
        void Write(string value){token.ThrowIfCancellationRequested();output.Write(System.Text.Encoding.ASCII.GetBytes(value));}
        static string N(long value)=>value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] MeshSource(string recipe,CancellationToken token)
    {
        byte[] free=[0,0,0,255,0,0, 0,255,0,0,255,0, 0,128,255,0,0,255,
            1,255,255,255,255,255, 2,255,128,255,255,0];
        byte[] parameters=[0,0,0,0, 0,255,0,127, 0,128,255,255, 1,255,255,191];
        byte[] lattice=[0,0,255,0,0, 128,0,0,255,0, 255,0,0,0,255,
            0,255,255,255,0, 128,220,0,255,255, 255,255,255,0,255];
        byte[] coons=[0,
            0,0,0,85,0,170,0,255,42,200,85,220,128,255,
            128,170,128,85,128,0,85,0,42,0,
            255,0,0,0,255,0,0,0,255,255,255,0,
            1,170,255,212,255,255,255,255,170,255,85,255,0,212,0,170,0,
            255,0,255,0,255,255];
        byte[] tensor=[0,
            0,0,0,85,0,170,0,255,42,200,85,220,128,255,
            128,170,128,85,128,0,85,0,42,0,
            42,85,42,170,85,170,85,85,
            255,0,0,0,255,0,0,0,255,255,255,0,
            1,170,255,212,255,255,255,255,170,255,85,255,0,212,0,170,0,
            170,170,212,170,212,85,170,85,
            255,0,255,0,255,255];
        byte[] foldedCoons=[0,0,0,85,85,170,170,255,255,170,255,85,255,0,255,
            85,170,170,85,255,0,170,0,85,0,
            255,0,0,0,255,0,0,0,255,255,255,0];
        byte[] foldedTensor=[0,0,0,85,85,170,170,255,255,170,255,85,255,0,255,
            85,170,170,85,255,0,170,0,85,0,
            85,85,85,170,170,170,170,85,
            255,0,0,0,255,0,0,0,255,255,255,0];
        bool mapped=recipe=="mesh-free-function",pattern=recipe.StartsWith("mesh-pattern-",StringComparison.Ordinal);
        int type=recipe=="mesh-lattice"?5:recipe.Contains("tensor",StringComparison.Ordinal)?7
            :recipe.Contains("coons",StringComparison.Ordinal)||pattern?6:4;
        byte[] payload=recipe switch {
            "mesh-free-function"=>parameters,"mesh-lattice"=>lattice,
            "mesh-coons-fold"=>foldedCoons,"mesh-tensor-fold"=>foldedTensor,
            "mesh-coons-reuse"=>coons,"mesh-tensor-reuse"=>tensor,
            "mesh-coons"=>coons[..37],"mesh-tensor"=>tensor[..45],
            "mesh-pattern-alpha" or "mesh-pattern-background"=>coons[..37],
            "mesh-free-flags"=>free,_=>free[..18]
        };
        using var builder=PdfDocumentBuilder.Create(new PdfBuildOptions {
            MaxPages=1,MaxIndirectObjects=64,MaxPatterns=4,MaxShadings=4,MaxFunctions=4,
            MaxMeshRecords=128,MaxPatternDataBytes=65536,MaxPatternInvocations=128,
            MaxTransparencyStates=8,MaxContentCommandsPerPage=256,
            MaxAccountedStorageBytes=33554432,MaxWorkPerOperation=20000000,
            MaxLifetimeWork=100000000,Deadline=TimeSpan.FromSeconds(30)
        });
        var function=mapped?builder.AddExponentialFunction(new() {
            C0=new decimal[]{.1m,.25m,.9m},C1=new decimal[]{.95m,.2m,.1m},Exponent=2
        },token):null;
        var shading=builder.AddMeshShading(new() {
            Bounds=recipe=="mesh-bbox"?new(45,35,145,115):new(10,10,190,150),
            Background=recipe=="mesh-pattern-background"?new decimal[]{.85m,.85m,.85m}:default
        },new() {
            Type=(PdfMeshShadingType)type,BitsPerCoordinate=8,BitsPerComponent=8,BitsPerFlag=8,
            VerticesPerRow=type==5?3:0,Function=function,
            Decode=mapped?new decimal[]{10,190,10,150,0,1}:new decimal[]{10,190,10,150,0,1,0,1,0,1}
        },payload,token);
        var page=builder.AddPage(new PdfPageSize(200,160));
        page.SetFillRgb(.2m,.35m,.65m,token);Rectangle(0,0,200,160);page.Fill(PdfFillRule.Nonzero,token);
        page.SaveGraphicsState(token);
        if(recipe=="mesh-transform")page.Transform(.8m,.1m,-.1m,.8m,20,10,token);
        if(recipe=="mesh-clip")
        {Rectangle(40,35,120,90);page.Clip(PdfFillRule.Nonzero,token);page.EndPath(token);}
        if(pattern)
        {
            var paint=builder.AddShadingPattern(shading,new decimal[]{1,0,0,1,0,0},
                new(){NonstrokingAlpha=.5m,BlendMode=PdfBlendMode.Multiply},token);
            page.SetTransparency(new(){NonstrokingAlpha=.6m,BlendMode=PdfBlendMode.Screen},token);
            page.SetFillPattern(paint,default,token);Rectangle(5,5,190,150);page.Fill(PdfFillRule.Nonzero,token);
        }
        else page.PaintShading(shading,token);
        page.RestoreGraphicsState(token);
        using var output=new MemoryStream(new byte[SourceLimit],true);output.SetLength(0);
        builder.Save(output,new(){LeaveOpen=true,MaxOutputBytes=SourceLimit,Deadline=TimeSpan.FromSeconds(30)},token);
        token.ThrowIfCancellationRequested();return output.ToArray();

        void Rectangle(decimal x,decimal y,decimal width,decimal height)
        {
            page.MoveTo(x,y,token);page.LineTo(x+width,y,token);page.LineTo(x+width,y+height,token);
            page.LineTo(x,y+height,token);page.ClosePath(token);
        }
    }
}
