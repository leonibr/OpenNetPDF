using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class AppearanceRenderSample
{
    internal static readonly string[] NativeRecipes=["native-normal","native-annots-order","native-bbox-origin",
        "native-matrix-skew","native-matrix-reflect","native-ap-initial-state","native-state-on","native-state-off",
        "native-nozoom","native-norotate","native-nozoom-norotate","native-rotation","native-additional-rotation",
        "native-hidden","native-noview","native-invisible","native-zero-area","native-oc-off","native-widget-state",
        "native-content-only","native-content-only-missing","native-nested-form","native-group-opacity","native-image-resource",
        "native-link-ap","native-link-zero","native-link-transparent"];
    internal static readonly string[] NativeControls=["native-missing-ap","native-missing-state","native-absent-state","native-no-normal","native-link-default"];

    // Original fixed AP streams; their paint is authoritative over icon/field metadata.
    private static byte[] NativeSource(string recipe,CancellationToken token)
    {
        if(Array.IndexOf(NativeRecipes,recipe)<0&&Array.IndexOf(NativeControls,recipe)<0)
            throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        bool widget=recipe is "native-widget-state" or "native-zero-area",link=recipe.StartsWith("native-link-",StringComparison.Ordinal);
        bool states=widget||recipe is "native-state-on" or "native-state-off" or "native-missing-state" or "native-absent-state";
        string selected=recipe=="native-state-off"?"Off":recipe=="native-missing-state"?"Missing":widget?"Yes":"On";
        string normal=states?"<< /"+(widget?"Yes":"On")+" 8 0 R /Off 9 0 R >>":"8 0 R";
        string ap=recipe is "native-missing-ap" or "native-content-only-missing" or "native-link-default" or "native-link-zero" or "native-link-transparent"?""
            :recipe=="native-no-normal"?" /AP << /R 8 0 R /D 9 0 R >>":" /AP << /N "+normal+" /R 9 0 R /D 9 0 R >>";
        string flags=recipe switch{"native-hidden"=>"2","native-invisible"=>"1","native-noview"=>"32",
            "native-nozoom"=>"8","native-norotate"=>"16","native-nozoom-norotate"=>"24",_=>"0"};
        string rotation=recipe is "native-rotation" or "native-norotate" or "native-nozoom-norotate"?" /Rotate 90":"";
        string rect=recipe=="native-zero-area"?"[25 25 25 125]":"[25 25 125 125]";
        string bbox=recipe=="native-bbox-origin"?"[10 20 110 120]":"[0 0 100 100]";
        string matrix=recipe switch{"native-matrix-skew"=>"[1 .2 -.1 1 10 5]","native-matrix-reflect"=>"[-1 0 0 1 100 0]",_=>"[1 0 0 1 0 0]"};
        string artwork=recipe=="native-bbox-origin"?"10 20 100 100 re f\n":"0 0 100 100 re f\n";
        if(recipe!="native-ap-initial-state")artwork=".9 .1 .2 rg "+artwork;
        if(recipe=="native-nested-form")artwork="/Nested Do\n";
        if(recipe=="native-group-opacity")artwork="/Opacity gs "+artwork;
        if(recipe=="native-image-resource")artwork="q 100 0 0 100 0 0 cm /Im Do Q\n";
        string group=recipe=="native-group-opacity"?" /Group << /S /Transparency /CS /DeviceRGB /I true /K false >>":"";
        string appearanceResources="<< /XObject << /Nested 11 0 R /Im 13 0 R >> /ExtGState << /Opacity 12 0 R >> >>";
        const int cap=65536;
        using var output=new MemoryStream(new byte[cap],true);output.SetLength(0);
        var offsets=new List<long>(14){0};Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [10 0 R] /D << /BaseState /OFF >> >>"+(widget?" /AcroForm << /Fields [7 0 R] /NeedAppearances false >>":"")+" >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160]"+rotation+" /Resources << /ExtGState << /Opacity 12 0 R >> >> /Contents 4 0 R /Annots "+(recipe=="native-annots-order"?"[6 0 R 5 0 R]":"[5 0 R 6 0 R]")+" >>");
        Stream("",Encoding.ASCII.GetBytes(".1 .7 .3 rg 0 0 200 160 re f\n"+
            (recipe=="native-ap-initial-state"?"0 0 5 5 re W n 10 w 1 J 1 j [3 1] 0 d /Opacity gs\n":"")));
        string style=widget?" /Parent 7 0 R":link
            ?" /Dest [3 0 R /Fit]"+(recipe=="native-link-zero"?" /Border [0 0 0]":recipe=="native-link-transparent"?" /C []":"")
            :" /BS << /W 1 /S /S >> /C [1 0 0]";
        Object("<< /Type /Annot /Subtype /"+(widget?"Widget":link?"Link":"Square")+" /P 3 0 R /Rect "+rect+" /F "+flags+" /NM (Fixed AP A)"+style+ap+(states&&recipe!="native-absent-state"?" /AS /"+selected:"")+(recipe=="native-oc-off"?" /OC 10 0 R":"")+" >>");
        Object("<< /Type /Annot /Subtype /Circle /P 3 0 R /Rect [75 40 175 140] /BS << /W 1 >> /C [0 0 1] /AP << /N 9 0 R >> >>");
        Object(widget?"<< /FT /Btn /T (selection) /V /Yes /DV /Off /Kids [5 0 R] >>":"<< >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox "+bbox+" /Matrix "+matrix+" /Resources "+appearanceResources+group,Encoding.ASCII.GetBytes(artwork));
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 100 100] /Resources << >>",Encoding.ASCII.GetBytes(".1 .2 .9 rg 0 0 100 100 re f\n"));
        Object("<< /Type /OCG /Name (Hidden annotation) /Intent /View >>");
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 100 100] /Resources << >>",Encoding.ASCII.GetBytes(".8 .2 .6 rg 10 10 80 80 re f\n"));
        Object("<< /Type /ExtGState /ca .5 /CA .5 >>");
        Stream("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8",[255,30,20,20,220,60,30,60,255,255,230,20]);
        long start=output.Position;Write("xref\n0 "+N(offsets.Count)+"\n0000000000 65535 f \n");
        for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
        Write("trailer\n<< /Size "+N(offsets.Count)+" /Root 1 0 R >>\nstartxref\n"+N(start)+"\n%%EOF\n");
        token.ThrowIfCancellationRequested();return output.ToArray();

        static string N(long n)=>n.ToString(CultureInfo.InvariantCulture);
        void Write(string value){token.ThrowIfCancellationRequested();byte[] bytes=Encoding.ASCII.GetBytes(value);try{output.Write(bytes);}finally{Array.Clear(bytes);}}
        void Object(string value){offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n"+value+"\nendobj\n");}
        void Stream(string header,byte[] bytes){try{offsets.Add(output.Position);Write(N(offsets.Count-1)+" 0 obj\n<< "+header+" /Length "+N(bytes.Length)+" >>\nstream\n");output.Write(bytes);Write("\nendstream\nendobj\n");}finally{Array.Clear(bytes);}}
    }
}
