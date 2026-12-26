using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class ShadingRenderSample
{
    internal static byte[] Source(string recipe,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        if(recipe.StartsWith("mesh-",StringComparison.Ordinal))return MeshSource(recipe,token);
        bool pattern=recipe.StartsWith("pattern-",StringComparison.Ordinal),radial=recipe.StartsWith("radial-",StringComparison.Ordinal);
        bool mask=recipe=="pattern-soft-mask",array=recipe=="axial-function-array";
        int type=recipe=="function-two-input"?1:radial?3:2;
        string domain=recipe=="axial-domain"?"[2 4]":type==1?"[0 1 0 1]":"[0 1]";
        string coords=recipe switch {
            "radial-two-roots"=>"[75 80 45 125 80 45]",
            "radial-shrinking"=>"[100 80 60 100 80 5]",
            "radial-both-zero"=>"[60 70 0 140 90 0]",
            "radial-extend"=>"[80 70 20 120 90 25]",
            _=>radial?"[100 80 0 100 80 65]":recipe is "direct-background" or "pattern-background"?"[60 80 140 80]":"[20 80 180 80]"
        };
        string extend=recipe is "axial-extend" or "radial-extend"?" /Extend [true true]":" /Extend [false false]";
        string background=recipe is "direct-background" or "pattern-background"?" /Background [1 .3 .8]":"";
        string box=recipe=="axial-bbox"?" /BBox [40 40 160 120]":"";
        string function=array?"[6 0 R 15 0 R 16 0 R]":"6 0 R";
        string colorSpace=recipe=="axial-calibrated"
            ?"[/CalRGB << /WhitePoint [.9505 1 1.089] /Gamma [2.2 2.2 2.2] /Matrix [.4124 .2126 .0193 .3576 .7152 .1192 .1805 .0722 .9505] >>]"
            :recipe=="axial-icc"?"[/ICCBased 15 0 R]":"/DeviceRGB";
        string shading="<< /ShadingType "+N(type)+" /ColorSpace "+colorSpace+" /Domain "+domain+" /Function "+function+background+box
            +(type==1?" /Matrix [160 0 0 120 20 20]":" /Coords "+coords+extend)+" >>";
        string backdrop=".2 .35 .65 rg 0 0 200 160 re f\n";
        string content;
        if(recipe=="pattern-form")content=backdrop+"/Outer gs q 1 0 0 1 15 10 cm /Form Do Q\n";
        else if(pattern)
        {
            string prefix=recipe is "pattern-alpha-blend" or "pattern-soft-mask"?"/Outer gs\n":"";
            content=backdrop+prefix+"/Pattern cs /P scn\n";
            if(recipe=="pattern-stroke")content=backdrop+"/Pattern CS /P SCN 14 w 25 35 m 175 125 l S\n";
            else if(recipe=="pattern-stencil")content+="q 160 0 0 100 20 30 cm /Stencil Do Q\n";
            else if(recipe=="pattern-clip")content+="q 35 40 130 80 re W n 0 0 200 160 re f Q\n";
            else if(recipe=="pattern-initial-matrix")content+="q 1 0 0 1 30 0 cm 0 25 140 110 re f Q\n";
            else content+="20 20 160 120 re f\n";
        }
        else content=backdrop+"/S sh\n";

        using var output=new MemoryStream(new byte[SourceLimit],true);output.SetLength(0);
        var offsets=new List<long>(19){0};
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        string resources="/Resources << /Shading << /S 5 0 R >> /Pattern << /P 7 0 R >> /ExtGState << /Outer 9 0 R >> /XObject << /Form 13 0 R /Stencil 14 0 R >> >>";
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Group << /S /Transparency /CS /DeviceRGB /I true /K false >> "+resources+" /Contents 4 0 R >>");
        Stream("",Encoding.ASCII.GetBytes(content));
        Object(shading);
        if(type==1)Calculator("[0 1 0 1]","[0 1 0 1 0 1]","{ .2 }");
        else if(recipe=="axial-sampled")Stream("/FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1] /Size [2] /BitsPerSample 8 /Order 1",[255,40,20,20,80,255]);
        else if(array)Stream("/FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 8 /Order 1",[0,255]);
        else if(recipe=="axial-stitch-child")Object("<< /FunctionType 3 /Domain [0 1] /Range [0 1 0 1 0 1] /Functions [15 0 R 16 0 R] /Bounds [.5] /Encode [0 1 0 1] >>");
        else if(recipe=="axial-calculator")Calculator(domain,"[0 1 0 1 0 1]","{ dup 1 exch sub .25 }");
        else if(recipe=="axial-domain")Calculator(domain,"[0 1 0 1 0 1]","{ 2 sub 2 div dup 1 exch sub .2 }");
        else Object(Function2("[.9 .15 .1]","[.1 .35 .95]",3));
        Object("<< /Type /Pattern /PatternType 2 /Shading 5 0 R /Matrix [1 .15 -.1 1 5 0] /ExtGState 8 0 R >>");
        Object(recipe is "pattern-alpha-blend" or "pattern-soft-mask"
            ?"<< /Type /ExtGState /ca .5 /BM /Multiply"+(mask?" /SMask 10 0 R":"")+" >>":"<< /Type /ExtGState >>");
        Object("<< /Type /ExtGState /ca .6 /CA .75 /BM /Screen >>");
        Object("<< /S /Alpha /G 11 0 R /TR /Identity >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 160] /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << /ExtGState << /Half 12 0 R >> >>",
            Encoding.ASCII.GetBytes("/Half gs 1 g 0 0 100 160 re f\n"));
        Object("<< /Type /ExtGState /ca .5 /CA .5 >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 160] /Matrix [.8 .1 -.1 .8 0 0] /Group << /S /Transparency /CS /DeviceRGB /I false /K true >> /Resources << /Pattern << /P 7 0 R >> >>",
            Encoding.ASCII.GetBytes("/Pattern cs /P scn q 1 0 0 1 20 0 cm 20 20 160 120 re f Q\n"));
        Stream("/Type /XObject /Subtype /Image /Width 8 /Height 1 /ImageMask true /BitsPerComponent 1 /Decode [0 1]",[0xAA]);
        if(array)
        {
            Object("<< /FunctionType 3 /Domain [0 1] /Range [0 1] /Functions [17 0 R 18 0 R] /Bounds [.5] /Encode [0 1 0 1] >>");
            Calculator("[0 1]","[0 1]","{ pop .25 }");
            Object(Function2("[1]","[.4]",1));Object(Function2("[.4]","[0]",1));
        }
        else if(recipe=="axial-stitch-child")
        {
            Object(Function2("[1 0 .1]","[.2 .8 .2]",3));
            Calculator("[0 1]","[0 1 0 1 0 1]","{ dup .2 exch 1 exch sub }");
        }
        if(recipe=="axial-icc")
        {
            // Trusted bundled source asset, separately from the actual PDF
            // input's synchronous/asynchronous acquisition selected by Run.
            using var profile=typeof(ShadingRenderSample).Assembly.GetManifestResourceStream("sample-color/v4-rgb.icc")
                ??throw new InvalidOperationException("The original ICC sample asset is missing.");
            if(profile.Length>8192)throw new InvalidOperationException("The fixed ICC asset exceeds its allowance.");
            var bytes=new byte[checked((int)profile.Length)];
            try{profile.ReadExactly(bytes);token.ThrowIfCancellationRequested();Stream("/N 3 /Alternate /DeviceRGB",bytes);}
            finally{Array.Clear(bytes);}
        }
        long xref=output.Position;
        Write("xref\n0 "+N(offsets.Count)+"\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Write("trailer\n<< /Size "+N(offsets.Count)+" /Root 1 0 R >>\nstartxref\n"+N(xref)+"\n%%EOF\n");
        token.ThrowIfCancellationRequested();return output.ToArray();

        string Function2(string first,string last,int components)=>"<< /FunctionType 2 /Domain [0 1] /Range "+(components==1?"[0 1]":"[0 1 0 1 0 1]")+" /C0 "+first+" /C1 "+last+" /N 1 >>";
        void Calculator(string d,string r,string body)=>Stream("/FunctionType 4 /Domain "+d+" /Range "+r,Encoding.ASCII.GetBytes(body));
        void Begin(){token.ThrowIfCancellationRequested();offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n");}
        void Object(string body){Begin();Write(body+"\nendobj\n");}
        void Stream(string entries,byte[] bytes){Begin();Write("<< "+entries+" /Length "+N(bytes.Length)+" >>\nstream\n");output.Write(bytes);Write("\nendstream\nendobj\n");}
        void Write(string value){token.ThrowIfCancellationRequested();output.Write(Encoding.ASCII.GetBytes(value));}
        static string N(long value)=>value.ToString(CultureInfo.InvariantCulture);
    }
}
