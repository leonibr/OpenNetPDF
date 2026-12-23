namespace PdfLibrary;

internal readonly record struct SvgPaintTransform(double A,double B,double C,double D,double E,double F)
{
    internal static SvgPaintTransform Identity=>new(1,0,0,1,0,0);
    internal SvgPaintTransform Concat(SvgPaintTransform m)=>new(A*m.A+C*m.B,B*m.A+D*m.B,
        A*m.C+C*m.D,B*m.C+D*m.D,A*m.E+C*m.F+E,B*m.E+D*m.F+F);
    internal SvgPaintTransform Concat(SvgNativeCommand m)=>Concat(new SvgPaintTransform((double)m.X,(double)m.Y,(double)m.X2,(double)m.Y2,(double)m.X3,(double)m.Y3));
    internal (double X,double Y) Point(double x,double y)=>(A*x+C*y+E,B*x+D*y+F);
    internal SvgPaintTransform Inverse(SvgImportBudget b)
    {
        b.Work(32);double det=A*D-B*C;
        if(!double.IsFinite(det)||det==0)throw b.Unsupported("SvgPaintTransformSingular");
        var result=new SvgPaintTransform(D/det,-B/det,-C/det,A/det,(C*F-D*E)/det,(B*E-A*F)/det);
        if(!double.IsFinite(result.A)||!double.IsFinite(result.B)||!double.IsFinite(result.C)||!double.IsFinite(result.D)||!double.IsFinite(result.E)||!double.IsFinite(result.F))throw b.Unsupported("SvgPaintTransformRange");
        return result;
    }
    internal decimal[] Numbers(SvgImportBudget b)
    {b.Reserve(160);return [b.Number(A),b.Number(B),b.Number(C),b.Number(D),b.Number(E),b.Number(F)];}
}
