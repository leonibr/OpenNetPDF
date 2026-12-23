namespace PdfLibrary;

internal sealed partial class PdfGraphicsCanvas
{
    // Inverses keep translations separate, avoiding products of large origins.
    // These value fields live in the already funded native paint/state records.
    private readonly record struct ShadingMap(PdfRenderMatrix Effective,PdfRenderMatrix Inverse,
        PdfRenderMatrix Domain,PdfRenderMatrix DomainInverse);

    private double ShadingFinite(double value,PdfRenderSource origin)=>double.IsFinite(value)?value:
        throw budget.Unsupported("I48-shading-numeric-profile",origin);

    private PdfRenderMatrix ShadingInverse(PdfRenderMatrix value,PdfRenderSource origin)
    {
        budget.Work(32);ValidateMatrix(value);
        double determinant=ShadingFinite(value.A*value.D-value.B*value.C,origin);
        if(determinant==0)throw budget.Unsupported("I48-shading-singular-transform",origin);
        var inverse=new PdfRenderMatrix(value.D/determinant,-value.B/determinant,
            -value.C/determinant,value.A/determinant,0,0);
        ShadingFinite(inverse.A,origin);ShadingFinite(inverse.B,origin);
        ShadingFinite(inverse.C,origin);ShadingFinite(inverse.D,origin);
        return inverse;
    }

    private NativePaint ShadingPaint(PdfRenderShadingPaint paint)
    {
        var program=paint.Program;var effective=paint.ToPage.Then(pageToDevice);
        if(program.Type is <1 or >7)throw budget.Unsupported("I48-shading-type",program.Source);
        if(program.Type<=3)budget.ResourceInvocation(0);
        var inverse=ShadingInverse(effective,program.Source);
        var domainInverse=program.Type==1?ShadingInverse(program.DomainMatrix,program.Source):PdfRenderMatrix.Identity;
        return new(){Alpha=1,Shape=1,Shading=paint,Source=program.Source,
            Intent=paint.IntentOverride??colorIntent,
            Mesh=program.Type>=4?BuildMesh(program.Mesh??throw budget.Unsupported("I48-mesh-source",program.Source),effective):null,
            ShadingCoordinates=new(effective,inverse,program.DomainMatrix,domainInverse)};
    }

    public void Shading(PdfRenderShadingPaint paint,PdfRenderSource origin)
    {
        Active(origin);var color=ShadingPaint(paint);
        if(color.Mesh is not null)budget.ResourceInvocation(0);
        // sh has no path. Preserve the current path, pending clip and text clip;
        // only the established clip and shading's own optional BBox limit paint.
        for(int y=0;y<height;y++)
        {
            budget.Check();
            for(int x=0;x<width;x++)
            {
                budget.Work(2);int pixel=y*width+x;
                ushort samples=clip is null?ushort.MaxValue:clip.Samples[pixel];
                if(samples!=0)CompositeShadingPixel(pixel,color,samples,false);
            }
        }
    }

    private PdfRenderPoint ShadingPoint(PdfRenderMatrix inverse,double x,double y,PdfRenderSource origin)
    {
        budget.Work(8);var point=inverse.Point(x,y);
        return new(ShadingFinite(point.X,origin),ShadingFinite(point.Y,origin));
    }

    private bool ShadingCoordinates(PdfRenderShadingProgram program,ShadingMap map,double x,double y,
        Span<double> input,out bool inBox)
    {
        var origin=program.Source;var domain=program.Domain.Span;var coords=program.Coordinates.Span;
        var point=ShadingPoint(map.Inverse,ShadingFinite(x-map.Effective.E,origin),
            ShadingFinite(y-map.Effective.F,origin),origin);
        inBox=program.Box is not { } box||point.X>=box.Left&&point.X<=box.Right&&point.Y>=box.Bottom&&point.Y<=box.Top;
        if(!inBox)return false;
        if(program.Type==1)
        {
            var local=ShadingPoint(map.DomainInverse,ShadingFinite(point.X-map.Domain.E,origin),
                ShadingFinite(point.Y-map.Domain.F,origin),origin);
            input[0]=local.X;input[1]=local.Y;
            return local.X>=domain[0]&&local.X<=domain[1]&&local.Y>=domain[2]&&local.Y<=domain[3];
        }
        double parameter;
        if(program.Type==2)
        {
            double dx=ShadingFinite(coords[2]-coords[0],origin),dy=ShadingFinite(coords[3]-coords[1],origin);
            double denominator=ShadingFinite(dx*dx+dy*dy,origin);
            if(denominator==0)throw budget.Unsupported("I48-shading-degenerate-axis",origin);
            parameter=ShadingFinite((ShadingFinite(point.X-coords[0],origin)*dx+
                ShadingFinite(point.Y-coords[1],origin)*dy)/denominator,origin);
            if(parameter<0&&!program.ExtendStart||parameter>1&&!program.ExtendEnd)return false;
        }
        else if(!RadialParameter(program,point,out parameter))return false;
        parameter=Math.Clamp(parameter,0,1);
        input[0]=ShadingFinite(domain[0]*(1-parameter)+domain[1]*parameter,origin);
        return true;
    }

    private bool RadialParameter(PdfRenderShadingProgram program,PdfRenderPoint point,out double parameter)
    {
        budget.Work(96);var c=program.Coordinates.Span;var origin=program.Source;
        parameter=double.NegativeInfinity;
        if(c[2]==0&&c[5]==0)return false;
        double dx=ShadingFinite(c[3]-c[0],origin),dy=ShadingFinite(c[4]-c[1],origin),dr=ShadingFinite(c[5]-c[2],origin);
        double radiusStart=c[2];
        double px=ShadingFinite(point.X-c[0],origin),py=ShadingFinite(point.Y-c[1],origin);
        double a=ShadingFinite(dx*dx+dy*dy-dr*dr,origin);
        double b=ShadingFinite(-2*(px*dx+py*dy+c[2]*dr),origin);
        double cc=ShadingFinite(px*px+py*py-c[2]*c[2],origin);
        if(a==0)
        {
            if(b==0)
            {
                // Identical circles have no finite uniquely selected family
                // parameter; never invent a focus/epsilon or a solid fallback.
                if(cc==0)throw budget.Unsupported("I48-shading-degenerate-family",origin);
                return false;
            }
            Select(ShadingFinite(-cc/b,origin),ref parameter);
        }
        else
        {
            double discriminant=ShadingFinite(b*b-4*a*cc,origin);
            if(discriminant<0)return false;
            double root=Math.Sqrt(discriminant);
            double q=ShadingFinite(-.5*(b+Math.CopySign(root,b)),origin);
            if(q==0)Select(ShadingFinite(-b/(2*a),origin),ref parameter);
            else
            {
                Select(ShadingFinite(q/a,origin),ref parameter);
                Select(ShadingFinite(cc/q,origin),ref parameter);
            }
        }
        return double.IsFinite(parameter);

        void Select(double candidate,ref double selected)
        {
            budget.Work(12);
            if(candidate<0&&!program.ExtendStart||candidate>1&&!program.ExtendEnd)return;
            double radius=ShadingFinite(radiusStart+candidate*dr,origin);
            if(radius>=0&&candidate>selected)selected=candidate;
        }
    }

    private NativePaint ShadingColor(PdfRenderShadingProgram program,ReadOnlySpan<double> input,
        PdfRenderingIntent intent)
    {
        Span<double> components=stackalloc double[16];
        int arity=program.Type==1?2:1,n=program.Space.Components;
        if(n is <1 or >16||program.Functions.Length!=(program.FunctionArray?n:1))
            throw budget.Unsupported("I48-shading-function-arity",program.Source);
        if(program.FunctionArray)
        {
            for(int i=0;i<n;i++)
            {budget.Work(1);colorConverter!.EvaluateFunction(program.Functions[i],input[..arity],components.Slice(i,1),program.Source);}
        }
        else colorConverter!.EvaluateFunction(program.Functions[0],input[..arity],components[..n],program.Source);
        return ConvertPaint(program.Space,components[..n],intent,program.Source);
    }

    private void CompositeShadingPixel(int pixel,NativePaint paint,ushort samples,bool stroke)
    {
        var shading=paint.Shading!;var program=shading.Program;int n=Frame.Components;
        var inner=shading.CompositeOverride??PdfRenderCompositeState.Initial;
        Span<double> input=stackalloc double[16],sum=stackalloc double[4],channels=stackalloc double[4];
        sum.Clear();double alpha=0,shape=0;int x=pixel%width,y=pixel/width;
        var background=new NativePaint{NoPaint=true};
        if(shading.Pattern&&!program.Background.IsEmpty)
            background=ConvertPaint(program.Space,program.Background.Span,paint.Intent,program.Source);
        for(int sample=0;sample<16;sample++)
        {
            budget.Work(16);if((samples&(1<<sample))==0)continue;
            double sampleX=x+((sample&3)+.5)/4,sampleY=y+((sample>>2)+.5)/4;
            bool inBox;bool foreground=program.Mesh is not null?MeshCoordinates(paint,sampleX,sampleY,input,out inBox)
                :ShadingCoordinates(program,paint.ShadingCoordinates,sampleX,sampleY,input,out inBox);
            if(!inBox)continue;
            var color=foreground?(program.Mesh is not null&&program.Functions.Length==0?
                ConvertPaint(program.Space,input[..program.Space.Components],paint.Intent,program.Source):ShadingColor(program,input,paint.Intent))
                :new NativePaint{NoPaint=true};
            double a,s;
            if(shading.Pattern)
                PatternSample(pixel,background,color,inner,program.Source,channels[..n],out a,out s);
            else
            {
                if(color.NoPaint)continue;
                a=s=1;for(int i=0;i<n;i++)channels[i]=color.Values[i];
            }
            alpha+=a;shape+=s;for(int i=0;i<n;i++)sum[i]+=channels[i]*a;
        }
        if(shape==0)return;
        for(int i=0;i<n;i++)channels[i]=alpha>0?Math.Clamp(sum[i]/alpha,0,1):0;
        CompositePixel(pixel,channels[..n],shape*paint.Shape/16,
            alpha*paint.Shape*paint.Alpha/16,compositeState,stroke,program.Source);
    }

    private void PatternSample(int pixel,NativePaint background,NativePaint color,PdfRenderCompositeState inner,
        PdfRenderSource origin,Span<double> output,out double alpha,out double shape)
    {
        int n=Frame.Components;bool bg=!background.NoPaint;
        alpha=shape=bg?1:0;
        if(color.NoPaint)
        {for(int i=0;i<n;i++)output[i]=bg?background.Values[i]:0;return;}
        double opacity=inner.Fill*MaskValue(inner.Mask,pixel),fs=inner.AlphaIsShape?opacity:1,a=opacity;
        alpha=a+(1-fs)*alpha;shape=fs+(1-fs)*shape;
        if(Frame.AlphaOnly||alpha==0){output.Clear();return;}
        InitializeBackdrop(Frame,pixel);
        int at=pixel*(n+1);var initial=Frame.Knockout?Frame.Initial:Frame.Pixels;
        double ab=initial.Length==0?0:initial[at+n];
        Span<double> backdrop=stackalloc double[4],sourceColor=stackalloc double[4],blend=stackalloc double[4];
        for(int i=0;i<n;i++)
        {backdrop[i]=ab>0?Math.Clamp(initial[at+i]/ab,0,1):0;sourceColor[i]=color.Values[i];}
        PdfBlendFunctions.Blend(inner.Blend,backdrop[..n],sourceColor[..n],blend[..n],n==4,budget,origin);
        for(int i=0;i<n;i++)
        {
            budget.Work(24);double initialColor=initial.Length==0?0:initial[at+i];
            double previous=bg?background.Values[i]:initialColor;
            double result=(1-fs)*previous+(fs-a)*initialColor+a*((1-ab)*sourceColor[i]+ab*blend[i]);
            output[i]=Math.Clamp(ShadingFinite((result-(1-alpha)*initialColor)/alpha,origin),0,1);
        }
    }
}
