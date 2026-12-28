namespace OpenNetPdf;

internal static class AnnotationPathGeometry
{
    internal static IReadOnlyList<PdfAnnotationPoint> CaptureNative(double[] raw,bool polygon,Action<long> reserve,
        Action<long> work,Action<long> points,Func<Exception> malformed,Func<Exception> unsupported)
    {
        if(raw.Length%2!=0)throw malformed();int count=raw.Length/2;if(count<(polygon?3:2))throw unsupported();
        points(count);reserve(checked(128L+72L*count));var owned=new PdfAnnotationPoint[count];
        for(int i=0;i<count;i++){work(1);double x=raw[2*i],y=raw[2*i+1];if(!double.IsFinite(x)||!double.IsFinite(y))throw malformed();if(x is < -1_000_000 or >1_000_000||y is < -1_000_000 or >1_000_000)throw unsupported();owned[i]=new(x,y);}
        return Array.AsReadOnly(owned);
    }
}
