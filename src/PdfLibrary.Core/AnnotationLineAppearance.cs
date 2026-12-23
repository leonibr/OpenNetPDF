namespace PdfLibrary;

// The owner funds the complete stream and supplies clip/BBox, /ANgs Normal
// opacity resources. No font, callback drawing API or native resource mutation.
internal static class AnnotationLineAppearance
{
    internal const long ScratchStorage=8192;
    internal static long GeometryPoints(AnnotationLineGeometryPlan plan)
    {
        long n=0;foreach(var path in plan.Paths)n=checked(n+path.Points.Count+(path.Closed?1:0));return n;
    }

    internal static void Write(AnnotationLineGeometryPlan plan,PdfAnnotationColor strokeColor,
        PdfAnnotationColor? interiorColor,decimal opacity,Action<string> emit,Action<long> work)
    {
        ArgumentNullException.ThrowIfNull(plan);ArgumentNullException.ThrowIfNull(strokeColor);
        if(opacity is <0 or >1)throw new ArgumentOutOfRangeException(nameof(opacity));
        Validate(strokeColor);if(interiorColor is not null)Validate(interiorColor);
        bool stroke=plan.Border.Width!=0&&strokeColor.Components.Count!=0,fill=interiorColor is {Components.Count:>0};
        Output("q\n");
        if(stroke)
        {
            Color(strokeColor,true);Number((double)plan.Border.Width);Output(" w\n0 J\n2 j\n");
            Output("[");if(plan.Border.DashPattern is { } dash)
                for(int i=0;i<dash.Count;i++){work(1);if(i!=0)Output(" ");Number((double)dash[i]);}
            Output("] 0 d\n");
        }
        if(fill)Color(interiorColor!,false);
        if(stroke||fill&&plan.Paths[0].Fillable)Paint(plan.Paths[0],stroke,fill&&plan.Paths[0].Fillable);
        if(stroke)Output("[] 0 d\n");
        for(int i=1;i<plan.Paths.Count;i++)
        {work(1);var path=plan.Paths[i];if(stroke||fill&&path.Fillable)Paint(path,stroke,fill&&path.Fillable);}
        Output("Q\n");

        void Paint(AnnotationLinePath path,bool outline,bool inside)
        {
            var p=path.Points;Point(p[0]);Output(" m\n");
            if(path.Cubic)
            {
                for(int i=1;i<p.Count;i+=3)
                {work(1);Point(p[i]);Output(" ");Point(p[i+1]);Output(" ");Point(p[i+2]);Output(" c\n");}
            }
            else for(int i=1;i<p.Count;i++){work(1);Point(p[i]);Output(" l\n");}
            if(path.Closed)Output("h\n");
            Output(inside?outline?"B\n":"f\n":"S\n");
        }
        void Color(PdfAnnotationColor color,bool outline)
        {
            for(int i=0;i<color.Components.Count;i++)
            {work(1);if(i!=0)Output(" ");Number(color.Components[i]);}
            Output((color.Components.Count,outline) switch
            {(1,false)=>" g\n",(1,true)=>" G\n",(3,false)=>" rg\n",(3,true)=>" RG\n",(4,false)=>" k\n",(4,true)=>" K\n",_=>throw new InvalidOperationException()});
        }
        void Validate(PdfAnnotationColor color)
        {
            if(color.Components.Count is not(0 or 1 or 3 or 4))throw new ArgumentException("Invalid annotation color.","annotation");
            foreach(double n in color.Components){work(1);if(!double.IsFinite(n)||n is <0 or >1)throw new ArgumentException("Invalid annotation color.","annotation");}
        }
        void Point(PdfAnnotationPoint p){Number(p.X);Output(" ");Number(p.Y);}
        void Number(double n)
        {Span<char> chars=stackalloc char[350];int length=NavigationNumberData.Format(n,chars,work);Output(new string(chars[..length]));}
        void Output(string text){work(text.Length);emit(text);}
    }
}
