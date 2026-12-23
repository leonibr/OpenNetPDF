namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private readonly record struct ViewBox(double X,double Y,double Width,double Height);
    private static ViewBox? Box(Dictionary<string,string> a,SvgImportBudget b)
    {
        if(!a.TryGetValue("viewBox",out string? text))return null;
        Span<double> values=stackalloc double[4];b.Reserve(64);
        try{SvgGeometry.Numbers(text,values,b);}
        catch(PdfException error)when(error.Code=="MalformedInput"){throw b.Malformed("SvgViewBox");}
        finally{b.Release(64);}
        if(values[2]<0||values[3]<0)throw b.Malformed("SvgViewBox");
        return new(values[0],values[1],values[2],values[3]);
    }
    private static (double X,double Y,bool Slice,bool None) Aspect(Dictionary<string,string> a,SvgImportBudget b)
    {
        if(!a.TryGetValue("preserveAspectRatio",out string? text))return(.5,.5,false,false);
        b.Work(text.Length+8);b.Reserve(64L+16L*text.Length);
        string[] words=text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);int i=0;
        if(words.Length>0&&words[0]=="defer")i++;
        if(i>=words.Length||words.Length-i>2)throw b.Malformed("SvgPreserveAspectRatio");
        string alignment=words[i++];bool slice=false;
        if(i<words.Length)slice=words[i] switch{"meet"=>false,"slice"=>true,_=>throw b.Malformed("SvgPreserveAspectRatio")};
        if(alignment=="none")return(0,0,slice,true);
        if(alignment.Length!=8||alignment[0]!='x'||alignment[4]!='Y')throw b.Malformed("SvgPreserveAspectRatio");
        double x=alignment[1..4] switch{"Min"=>0,"Mid"=>.5,"Max"=>1,_=>throw b.Malformed("SvgPreserveAspectRatio")};
        double y=alignment[5..8] switch{"Min"=>0,"Mid"=>.5,"Max"=>1,_=>throw b.Malformed("SvgPreserveAspectRatio")};
        return(x,y,slice,false);
    }
    private static void RectangleClip(List<SvgNativeCommand> commands,double width,double height,SvgImportBudget b)
    {
        decimal w=b.Number(width),h=b.Number(height);
        b.Add(commands,new(SvgNativeVerb.Move));b.Add(commands,new(SvgNativeVerb.Line,w,0));
        b.Add(commands,new(SvgNativeVerb.Line,w,h));b.Add(commands,new(SvgNativeVerb.Line,0,h));
        b.Add(commands,new(SvgNativeVerb.Close));b.Add(commands,new(SvgNativeVerb.Clip));
    }
    private static void ViewBoxMatrix(List<SvgNativeCommand> commands,double width,double height,ViewBox box,
        (double X,double Y,bool Slice,bool None) aspect,SvgImportBudget b,ref Linear linear)
    {
        double sx=width/box.Width,sy=height/box.Height;
        if(!aspect.None){double scale=aspect.Slice?Math.Max(sx,sy):Math.Min(sx,sy);sx=sy=scale;}
        double x=(width-box.Width*sx)*aspect.X-box.X*sx,y=(height-box.Height*sy)*aspect.Y-box.Y*sy;
        var transform=new SvgNativeCommand(SvgNativeVerb.Transform,b.Number(sx),0,0,b.Number(sy),b.Number(x),b.Number(y));
        b.Add(commands,transform);linear=linear.Concat(transform);
    }
}
