namespace PdfLibrary;

// The owning candidate provides a local Form BBox matching the geometry frame
// and an ExtGState with BM=Multiply, CA=ca=the requested opacity. No native AP is
// passed here: preserved producer quad order is never reinterpreted as artwork.
internal static class AnnotationHighlightAppearance
{
    internal const long ScratchStorage=8192;
    // Includes implicit h endpoints, matching the existing annotation program
    // accounting. The owner additionally funds the Form BBox's four corners.
    internal static long GeometryPoints(AnnotationQuadGeometryPlan geometry,PdfAnnotationColor color)=>
        color.Components.Count==0?5:checked(5L+5L*geometry.LocalQuads.Count);
    internal static long Commands(AnnotationQuadGeometryPlan geometry,PdfAnnotationColor color)=>
        color.Components.Count==0?9:checked(11L+6L*geometry.Quads.Count);

    internal static void Write(AnnotationQuadGeometryPlan geometry,PdfAnnotationColor color,decimal opacity,string graphicsStateName,
        Action<string> emit,Action<long> work)
    {
        ArgumentNullException.ThrowIfNull(geometry);ArgumentNullException.ThrowIfNull(color);
        if(opacity is <0 or >1)throw new ArgumentOutOfRangeException(nameof(opacity));
        int components=color.Components.Count;if(components is not (0 or 1 or 3 or 4))throw new ArgumentException("Invalid annotation color.",nameof(color));
        if(graphicsStateName.Length is <1 or >64)throw new ArgumentException("Invalid local graphics-state name.",nameof(graphicsStateName));
        foreach(char ch in graphicsStateName){work(1);if(ch is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))throw new ArgumentException("Invalid local graphics-state name.",nameof(graphicsStateName));}
        Output("q\n");Point(geometry.LocalLeft,geometry.LocalBottom," m\n");Point(geometry.LocalRight,geometry.LocalBottom," l\n");
        Point(geometry.LocalRight,geometry.LocalTop," l\n");Point(geometry.LocalLeft,geometry.LocalTop," l\n");Output("h W n\n");
        if(components==0){Output("Q\n");return;}
        Output("/");Output(graphicsStateName);Output(" gs\n");
        for(int i=0;i<components;i++)
        {
            work(1);double value=color.Components[i];if(!double.IsFinite(value)||value is <0 or >1)throw new ArgumentException("Invalid annotation color.",nameof(color));
            if(i!=0)Output(" ");Number(value);
        }
        Output(components==1?" g\n":components==3?" rg\n":" k\n");
        for(int i=0;i<geometry.LocalQuads.Count;i++)
        {
            work(1);var quad=geometry.LocalQuads[i];Local(quad.P1," m\n");Local(quad.P2," l\n");Local(quad.P3," l\n");Local(quad.P4," l\n");Output("h f\n");
        }
        Output("Q\n");
        void Local(PdfAnnotationPoint point,string command)=>Point(point.X,point.Y,command);
        void Point(double x,double y,string command){Number(x);Output(" ");Number(y);Output(command);}
        void Number(double value)
        {Span<char> buffer=stackalloc char[350];int count=NavigationNumberData.Format(value,buffer,work);Output(new string(buffer[..count]));}
        void Output(string value){work(value.Length);emit(value);}
    }
}
