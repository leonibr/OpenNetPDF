using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class LayerRenderSample
{
    // Fixed original sources. Generation and all pixel checks remain deferred.
    internal static readonly string[] Recipes=["default-on","default-off","override-on","override-off",
        "alternate","any-on","all-on","any-off","all-off","expression","nested-markers",
        "hidden-state","hidden-path","hidden-image","visible-image","hidden-form","visible-form",
        "hidden-group","hidden-pattern","pattern-state","hidden-inline","usage-view",
        "hidden-clip","hidden-mask-state","hidden-mask-unused","text-hidden-advance",
        "text-hidden-nonclip","text-hidden-fillclip","text-hidden-strokeclip",
        "text-hidden-fillstrokeclip","text-hidden-clip"];
    internal static readonly string[] SourceControls=["hidden-unknown-operator","hidden-form-cycle",
        "hidden-image-dimensions","unclosed-marker"];
    internal static byte[] Source(string recipe,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0&&Array.IndexOf(SourceControls,recipe)<0)
            throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        string layer=recipe is "default-off" or "override-on"?"B":"A";
        string marks=".9 .2 .1 rg 25 25 150 110 re f\n";
        string content=".9 .9 .9 rg 0 0 200 160 re f\n/OC /"+layer+" BDC\n"+marks+"EMC\n";
        if(recipe is "any-on" or "all-on" or "any-off" or "all-off" or "expression")
            content="/OC /M BDC\n"+marks+"EMC\n";
        if(recipe=="nested-markers")content="/OC /A BDC /OC /B BDC "+marks+"EMC EMC\n.1 .3 .8 rg 10 10 15 15 re f\n";
        if(recipe=="hidden-state")content="/OC /B BDC .1 .7 .3 rg 7 w EMC 25 25 150 110 re f\n";
        if(recipe=="hidden-path")content="/OC /B BDC 25 25 150 110 re EMC .1 .3 .8 rg f\n";
        if(recipe=="hidden-clip")content="/OC /B BDC 25 25 100 100 re W n EMC .1 .3 .8 rg 0 0 200 160 re f\n";
        if(recipe=="hidden-mask-state")content="/OC /B BDC /Mask gs EMC "+marks;
        if(recipe=="hidden-mask-unused")content="/OC /B BDC /Mask gs "+marks+"EMC\n";
        bool text=recipe.StartsWith("text-",StringComparison.Ordinal);
        if(text){
            int mode=recipe switch{"text-hidden-nonclip"=>3,"text-hidden-fillclip"=>4,
                "text-hidden-strokeclip"=>5,"text-hidden-fillstrokeclip"=>6,"text-hidden-clip"=>7,_=>0};
            content=".1 .3 .8 rg BT /F1 "+(mode>=4?"96":"32")+" Tf 1 0 0 1 25 35 Tm /OC /B BDC "+mode.ToString(CultureInfo.InvariantCulture)+" Tr (A) Tj EMC ";
            content+=mode>=4?"ET .8 .2 .1 rg 0 0 200 160 re f\n":"0 Tr (A) Tj ET\n";
        }
        if(recipe is "hidden-image" or "visible-image")content="q 150 0 0 110 25 25 cm /Im Do Q\n";
        if(recipe is "hidden-form" or "visible-form" or "hidden-group" or "hidden-form-cycle")content="/F Do\n";
        if(recipe=="hidden-pattern")content="/OC /B BDC /Pattern cs /P scn 0 0 200 160 re f EMC\n";
        if(recipe=="pattern-state")content="/OC /B BDC /Pattern cs /P scn EMC 0 0 200 160 re f\n";
        if(recipe=="hidden-inline")content="/OC /B BDC q 150 0 0 110 25 25 cm BI /W 2 /H 1 /BPC 8 /CS /G ID \u0000\u007f EI Q EMC\n";
        if(recipe=="hidden-unknown-operator")content="/OC /B BDC 1 2 UnsupportedLayerPaint EMC\n";
        if(recipe=="hidden-image-dimensions")content="/OC /B BDC /Im Do EMC\n";
        if(recipe=="unclosed-marker")content="/OC /B BDC "+marks;
        string policy=recipe switch{"all-on"=>"AllOn","any-off"=>"AnyOff","all-off"=>"AllOff",_=>"AnyOn"};
        string expression=recipe=="expression"?" /VE [/And 5 0 R [/Not 6 0 R]]":"";
        string objectLayer=recipe is "visible-image" or "visible-form"?"5":"6";
        string formBody=recipe=="hidden-form-cycle"?"/F Do\n":marks;
        string group=recipe=="hidden-group"?" /Group << /S /Transparency /CS /DeviceRGB /I true /K false >>":"";

        const int cap=65536;
        using var output=new MemoryStream(new byte[cap],true);output.SetLength(0);
        var offsets=new List<long>(18){0};
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [5 0 R 6 0 R] /D << /Name (Default) /BaseState /ON /OFF [6 0 R] /Intent /View /AS [<< /Event /View /Category [/View] /OCGs [5 0 R 6 0 R] >>] >> /Configs [11 0 R] >> >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Resources << /Properties << /A 5 0 R /B 6 0 R /M 7 0 R >> /XObject << /F 8 0 R /Im 9 0 R >> /Pattern << /P 10 0 R >> /ExtGState << /Mask 12 0 R >> "+(text?"/Font << /F1 14 0 R >> ":"")+">> /Contents 4 0 R >>");
        Stream("",Encoding.ASCII.GetBytes(content));
        Object("<< /Type /OCG /Name (A) /Intent /View /Usage << /View << /ViewState /ON >> >> >>");
        Object("<< /Type /OCG /Name (B) /Intent /View /Usage << /View << /ViewState /OFF >> >> >>");
        Object("<< /Type /OCMD /OCGs [5 0 R 6 0 R] /P /"+policy+expression+" >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 160] /OC "+objectLayer+" 0 R"+group+
            " /Resources << /XObject << /F 8 0 R >> >>",Encoding.ASCII.GetBytes(formBody));
        Stream("/Type /XObject /Subtype /Image /Width "+(recipe=="hidden-image-dimensions"?"0":"2")+
            " /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /OC "+objectLayer+" 0 R",
            [255,30,20,20,220,60,30,60,255,255,230,20]);
        Stream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 20 20] /XStep 24 /YStep 24 /Resources << /Properties << /A 5 0 R /B 6 0 R >> >>",
            Encoding.ASCII.GetBytes("/OC /A BDC .8 .1 .2 rg 0 0 10 20 re f EMC /OC /B BDC .1 .2 .8 rg 10 0 10 20 re f EMC\n"));
        Object("<< /Name (Alternate) /BaseState /OFF /ON [6 0 R] /Intent /View >>");
        Object("<< /Type /ExtGState /SMask << /S /Alpha /G 13 0 R >> >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 160] /OC 5 0 R /Group << /S /Transparency /CS /DeviceRGB /I true /K false >> /Resources << >>",
            Encoding.ASCII.GetBytes("1 1 1 rg 40 40 120 80 re f\n"));
        if(text){
            Object("<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 15 0 R /ToUnicode 17 0 R >>");
            Object("<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 32 /FontBBox [-300 -400 1400 1200] /ItalicAngle 0 /Ascent 1000 /Descent -300 /CapHeight 700 /StemV 80 /FontFile2 16 0 R >>");
            using var font=typeof(LayerRenderSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
                ??throw new InvalidOperationException("The fixed licensed font is missing.");
            if(font.Length is <=0 or >49152)throw new InvalidOperationException("The fixed font exceeds this source allowance.");
            byte[] program=new byte[(int)font.Length];
            try{font.ReadExactly(program);Stream("/Length1 "+N(program.Length),program);}finally{Array.Clear(program);}
            const string mapping="/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def /CMapName /AMLayer def /CMapType 2 def 1 begincodespacerange <00> <FF> endcodespacerange 1 beginbfchar <41> <0041> endbfchar endcmap CMapName currentdict /CMap defineresource pop end end\n";
            Stream("",Encoding.ASCII.GetBytes(mapping));
        }
        long start=output.Position;
        Write("xref\n0 "+N(offsets.Count)+"\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Write("trailer\n<< /Size "+N(offsets.Count)+" /Root 1 0 R >>\nstartxref\n"+N(start)+"\n%%EOF\n");
        return output.ToArray();

        static string N(long value)=>value.ToString(CultureInfo.InvariantCulture);
        void Write(string value){token.ThrowIfCancellationRequested();byte[] bytes=Encoding.ASCII.GetBytes(value);try{output.Write(bytes);}finally{Array.Clear(bytes);}}
        void Object(string value){offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n"+value+"\nendobj\n");}
        void Stream(string header,byte[] bytes){try{offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n<< "+header+" /Length "+N(bytes.Length)+" >>\nstream\n");output.Write(bytes);Write("\nendstream\nendobj\n");}finally{Array.Clear(bytes);}}
    }
}
