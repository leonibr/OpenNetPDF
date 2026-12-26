namespace OpenNetPdf;

// The shared owner supplies the bounded original-Rect clip and Normal /ANgs
// opacity resources. This writer neither allocates resources nor publishes state.
internal static class AnnotationShapeAppearance
{
    internal const long ScratchStorage=8192;
    internal static long GeometryPoints(AnnotationShapeGeometryPlan plan)=>plan.Points.Count+1L;

    internal static void Write(AnnotationShapeGeometryPlan plan,PdfAnnotationColor color,PdfAnnotationColor? interiorColor,
        decimal opacity,Action<string> emit,Action<long> work)
    {
        if(opacity is <0 or >1)throw new ArgumentOutOfRangeException(nameof(opacity));
        Validate(color);if(interiorColor is not null)Validate(interiorColor);
        bool stroke=plan.Border.Width>0&&color.Components.Count!=0,fill=interiorColor is {Components.Count:>0};
        Output("q\n");if(!stroke&&!fill){Output("Q\n");return;}
        if(stroke)
        {
            Color(color,true);Number((double)plan.Border.Width);Output(" w\n0 J\n0 j\n10 M\n[");
            if(plan.Border.DashPattern is { } dash)
                for(int i=0;i<dash.Count;i++){work(1);if(i!=0)Output(" ");Number((double)dash[i]);}
            Output("] 0 d\n");
        }
        if(fill)Color(interiorColor!,false);
        var path=plan.Points;Point(path[0]);Output(" m\n");
        if(plan.Ellipse)
            for(int i=1;i<path.Count;i+=3){work(1);Point(path[i]);Output(" ");Point(path[i+1]);Output(" ");Point(path[i+2]);Output(" c\n");}
        else for(int i=1;i<path.Count;i++){work(1);Point(path[i]);Output(" l\n");}
        Output("h\n");Output(fill?stroke?"B\n":"f\n":"S\n");Output("Q\n");

        void Validate(PdfAnnotationColor input)
        {
            if(input.Components.Count is not(0 or 1 or 3 or 4))throw new ArgumentException("Invalid annotation color.","annotation");
            foreach(double n in input.Components){work(1);if(!double.IsFinite(n)||n is <0 or >1)throw new ArgumentException("Invalid annotation color.","annotation");}
        }
        void Color(PdfAnnotationColor input,bool outline)
        {
            for(int i=0;i<input.Components.Count;i++){work(1);if(i!=0)Output(" ");Number(input.Components[i]);}
            Output((input.Components.Count,outline) switch{(1,false)=>" g\n",(1,true)=>" G\n",(3,false)=>" rg\n",(3,true)=>" RG\n",(4,false)=>" k\n",(4,true)=>" K\n",_=>throw new InvalidOperationException()});
        }
        void Point(PdfAnnotationPoint p){Number(p.X);Output(" ");Number(p.Y);}
        void Number(double n){Span<char> buffer=stackalloc char[350];int length=NavigationNumberData.Format(n,buffer,work);Output(new string(buffer[..length]));}
        void Output(string text){work(text.Length);emit(text);}
    }
}
