namespace OpenNetPdf;

internal sealed partial class PdfGraphicsCanvas
{
    [System.Runtime.CompilerServices.InlineArray(4)]
    private struct PaintComponents { private double first; }
    private struct NativePaint
    {
        internal PaintComponents Values;
        internal double Alpha;
        internal double Shape;
        internal bool NoPaint;
        internal PdfRenderColorSpace? SourceSpace;
        internal ReadOnlyMemory<double> SourceValues;
        internal PdfRenderingIntent Intent;
        internal PdfRenderSource Source;
        internal PdfRenderShadingPaint? Shading;
        internal ShadingMap ShadingCoordinates;
        internal PdfRenderMeshGeometry? Mesh;
        internal PdfRenderTilingProgram? Tiling;
    }
    private sealed class CompositeFrame : IDisposable
    {
        internal readonly CompositeFrame? Parent;
        internal readonly PdfRenderColorSpace? Space;
        internal readonly int Components;
        internal readonly bool Knockout;
        internal readonly bool AlphaOnly;
        internal readonly bool DeferredBackdrop;
        internal bool[] Ready=[];
        internal readonly PdfRenderCompositeState Invocation;
        internal PdfRenderingIntent Intent;
        internal PdfRenderSource Source;
        internal bool TextGroup;
        internal int First = int.MaxValue, End;
        internal void Touch(int pixel)
        {
            First = Math.Min(First, pixel);
            End = Math.Max(End, pixel + 1);
        }
        internal void ResetText()
        {
            // Include any backdrop-only visits made while closing nested groups.
            for (int at = First; at < End;)
            {
                int count = Math.Min(256, End - at);
                int stride = Components + 1;
                budget.Work((2 * stride + 3) * count);
                Array.Clear(Pixels, at * stride, count * stride);
                Array.Clear(Initial, at * stride, count * stride);
                Array.Clear(Alpha, at, count);
                Array.Clear(Shape, at, count);
                Array.Clear(Ready, at, count);
                at += count;
            }
            First = int.MaxValue;
            End = 0;
        }
        internal readonly PdfRenderSoftMask? Mask;
        internal float[] Pixels,Initial=[],Shape=[],Alpha=[];
        internal ReadOnlyMemory<float> InvocationShape;
        private readonly IPdfRenderBudget budget;
        private readonly long storage;
        internal CompositeFrame(float[] pixels,IPdfRenderBudget budget)
        {Pixels=pixels;this.budget=budget;Components=3;}
        internal CompositeFrame(CompositeFrame parent,PdfRenderColorSpace? space,bool knockout,
            bool initial,int count,PdfRenderCompositeState invocation,PdfRenderingIntent intent,
            PdfRenderSource source,PdfRenderSoftMask? mask,IPdfRenderBudget budget)
        {
            Parent=parent;Space=space;Components=space?.Components??3;Knockout=knockout;
            AlphaOnly=mask is not null?!mask.Luminosity:parent.AlphaOnly;
            DeferredBackdrop=initial&&mask is null;
            Invocation=invocation;Intent=intent;Source=source;Mask=mask;this.budget=budget;
            if(Components is not(1 or 3 or 4))throw budget.Unsupported("GroupColorComponents",source);
            long entries=checked((long)count*(Components+1));
            if(entries>Array.MaxLength)throw budget.Limit("MaxAccountedStorageBytes");
            storage=checked(1024+4*(entries*(initial?2:1)+2L*count)+(DeferredBackdrop?64L+count:0));
            budget.Reserve(storage);Pixels=[];
            try
            {
                budget.Work(2*(entries*(initial?2:1)+2L*count+(DeferredBackdrop?count:0)));
                Pixels=new float[(int)entries];if(initial)Initial=new float[(int)entries];
                Shape=new float[count];Alpha=new float[count];if(DeferredBackdrop)Ready=new bool[count];
            }
            catch{Dispose();throw;}
        }
        public void Dispose()
        {
            if(Parent is null)return;
            Array.Clear(Pixels);Array.Clear(Initial);Array.Clear(Shape);Array.Clear(Alpha);Array.Clear(Ready);Ready=[];
            Pixels=Initial=Shape=Alpha=[];budget.Release(storage);
        }
    }
    private sealed record MaskPlane(PdfRenderSoftMask Definition,float[] Values,long Storage,MaskPlane? Next);
    private sealed record FormScope(RenderBuffer<Vertex> Path,PdfRenderPoint Current,PdfRenderPoint Start,
        bool HasCurrent,bool AfterClose,bool PendingClip,bool PendingEvenOdd,bool InsideText,ClipPlane? TextClip,
        bool Composite,bool TextKnockout,FormScope? Parent);
    private CompositeFrame? composite, spareText;
    private FormScope? formScopes;
    private MaskPlane? masks;
    private PdfRenderCompositeState compositeState=PdfRenderCompositeState.Initial;
    private int compositeDepth,formScopeDepth;
    private bool textKnockoutGroup;
    private bool paintingStroke;

    public void Transparency(PdfRenderCompositeState state)
    {
        Active();budget.Work(8);
        if(!double.IsFinite(state.Fill)||!double.IsFinite(state.Stroke)||state.Fill<0||state.Fill>1||state.Stroke<0||state.Stroke>1)
            throw budget.Unsupported("InvalidRenderTransparency",source);
        compositeState=state;
    }
    private CompositeFrame Frame=>composite??=new(pixels,budget);
    private void BeginComposite(PdfRenderColorSpace? space,bool isolated,bool knockout,
        PdfRenderCompositeState invocation,PdfRenderSoftMask? mask,PdfRenderSource origin,bool parentless=false,bool chargeInvocation=true,bool textGroup=false)
    {
        if(compositeDepth>=budget.MaxGroupDepth)throw budget.Limit("MaxGroupDepth");
        if(chargeInvocation)budget.ResourceInvocation(0);
        var parent=Frame;
        // Nonisolated ordinary groups inherit their parent's actual space.
        var target=isolated||parentless?space??parent.Space:parent.Space;
        if (textGroup && spareText is { } spare && ReferenceEquals(spare.Parent, parent))
        {
            spareText = null;
            spare.Source = origin;
            spare.Intent = colorIntent;
            composite = spare;
            compositeDepth++;
            return;
        }
        spareText?.Dispose();
        spareText = null;
        var next=new CompositeFrame(parent,target,knockout,!isolated,
            checked(width*height),invocation,colorIntent,origin,mask,budget) { TextGroup = textGroup };
        try
        {
            if(mask is {Luminosity:true}&&!isolated)
            {
                int n=next.Components;Span<double> backdrop=stackalloc double[4];
                ReadMaskBackdrop(mask,target,backdrop[..n],origin);
                for(int pixel=0;pixel<width*height;pixel++)
                {
                    budget.Work(4+n);
                    for(int i=0;i<n;i++)next.Pixels[pixel*(n+1)+i]=next.Initial[pixel*(n+1)+i]=(float)backdrop[i];
                    next.Pixels[pixel*(n+1)+n]=next.Initial[pixel*(n+1)+n]=1;
                }
            }
            // Other backdrops are consumed lazily at actual painted pixels;
            // empty groups need no otherwise-unused destination inverse.
            composite=next;compositeDepth++;
        }
        catch{next.Dispose();throw;}
    }
    private void ReadMaskBackdrop(PdfRenderSoftMask mask,PdfRenderColorSpace? space,Span<double> values,PdfRenderSource origin)
    {
        if(!mask.Backdrop.IsEmpty&&mask.Backdrop.Length!=values.Length)throw budget.Unsupported("InvalidRenderMaskBackdrop",origin);
        for(int i=0;i<values.Length;i++)
        {
            budget.Work(8);
            double value=mask.Backdrop.IsEmpty?(values.Length==4&&i==3?1:0):mask.Backdrop.Span[i];
            if(space is not null)
            {
                double lo=space.Domains.Span[2*i],hi=space.Domains.Span[2*i+1];
                value=(Math.Clamp(value,lo,hi)-lo)/(hi-lo);
                if(!double.IsFinite(value))throw budget.Unsupported("GroupColorMappingNotRepresentable",origin);
            }
            values[i]=Math.Clamp(value,0,1);
        }
    }
    private static readonly PdfRenderColorSpace outputRgb=new(PdfRenderColorSpaceKind.DeviceRgb,3,
        new double[]{0,1,0,1,0,1},default,default,default,default,default,null,0,default,default);
    private void ConvertFrameColor(PdfRenderColorSpace? from,ReadOnlySpan<double> normalized,
        PdfRenderColorSpace? to,PdfRenderingIntent intent,PdfRenderSource origin,Span<double> output)
    {
        if(ReferenceEquals(from,to))
        {budget.Work(normalized.Length);normalized.CopyTo(output);return;}
        var space=from??outputRgb;Span<double> native=stackalloc double[4];
        for(int i=0;i<normalized.Length;i++)
        {budget.Work(4);double lo=space.Domains.Span[2*i],hi=space.Domains.Span[2*i+1];native[i]=Finite(lo+normalized[i]*(hi-lo));}
        _=colorConverter!.ConvertBetween(space,native[..normalized.Length],to,intent,origin,output);
    }
    private void InitializeBackdrop(CompositeFrame selected,int pixel)
    {
        if(!selected.DeferredBackdrop||selected.Ready[pixel])return;
        Span<double> values=stackalloc double[4];Span<double> converted=stackalloc double[4];
        int depth=0;
        for(var node=selected;node.Parent is not null;node=node.Parent)
        {budget.Work(1);if(++depth>budget.MaxGroupDepth)throw budget.Limit("MaxGroupDepth");}
        // Iterative parent-first walk: no host stack or per-pixel allocation.
        for(int level=depth;level>=0;level--)
        {
            var frame=selected;
            for(int hop=0;hop<level;hop++){budget.Work(1);frame=frame.Parent!;}
            if(!frame.DeferredBackdrop||frame.Ready[pixel])continue;
            if (frame.TextGroup) frame.Touch(pixel);
            var parent=frame.Parent!;int n=frame.Components,pn=parent.Components;
            var backdrop=parent.Knockout?parent.Initial:parent.Pixels;
            double alpha=backdrop.Length==0?0:backdrop[pixel*(pn+1)+pn];
            budget.Work(12+n+pn);
            if(alpha>0)
            {
                for(int i=0;i<pn;i++)values[i]=backdrop[pixel*(pn+1)+i]/alpha;
                if(!frame.AlphaOnly)ConvertFrameColor(parent.Space,values[..pn],frame.Space,frame.Intent,frame.Source,converted[..n]);
                else converted.Clear();
                for(int i=0;i<n;i++)frame.Pixels[pixel*(n+1)+i]=frame.Initial[pixel*(n+1)+i]=(float)(converted[i]*alpha);
            }
            frame.Pixels[pixel*(n+1)+n]=frame.Initial[pixel*(n+1)+n]=(float)alpha;
            frame.Ready[pixel]=true;
        }
    }
    private void EndComposite()
    {
        var completed=Frame;var parent=completed.Parent??throw budget.Unsupported("UnbalancedRenderGroup",source);
        int n=completed.Components,pn=parent.Components;
        if(completed.Mask is { } definition)
        {
            long storage=checked(256L+4L*width*height);budget.Reserve(storage);float[]? values=null;
            try
            {
                budget.Work(2L*width*height);values=new float[width*height];
                Span<double> channels=stackalloc double[4],backdrop=stackalloc double[4];
                if(definition.Luminosity)ReadMaskBackdrop(definition,completed.Space,backdrop[..n],definition.Source);
                for(int p=0;p<values.Length;p++)
                {
                    budget.Work(8+n);double alpha=completed.Pixels[p*(n+1)+n],input=alpha;
                    if(definition.Luminosity)
                    {
                        for(int i=0;i<n;i++)channels[i]=Math.Clamp(completed.Pixels[p*(n+1)+i]+(1-alpha)*backdrop[i],0,1);
                        input=colorConverter!.Luminosity(completed.Space??outputRgb,channels[..n],definition.Source);
                    }
                    values[p]=(float)colorConverter!.MaskTransfer(definition.Transfer,Math.Clamp(input,0,1),definition.Source);
                }
                masks=new(definition,values,storage,masks);values=null;
            }
            finally{if(values is not null){Array.Clear(values);budget.Release(storage);}}
        }
        else
        {
            Span<double> channels=stackalloc double[4];Span<double> converted=stackalloc double[4];
            // All calculations use the completed frame until each parent pixel
            // is ready; no child data borrows mutable parent output here.
            int end = completed.TextGroup ? completed.End : width * height;
            for(int p=completed.TextGroup ? completed.First : 0; p<end; p++)
            {
                if (completed.Shape[p] == 0)
                {
                    int count = Math.Min(256, end - p);
                    int next = completed.Shape.AsSpan(p, count).IndexOfAnyExcept(0f);
                    int skipped = next < 0 ? count : next;
                    budget.Work(skipped);
                    p += skipped - 1;
                    continue;
                }
                budget.Work(12+n);double alpha=completed.Alpha[p],shape=completed.Shape[p];
                for(int i=0;i<n;i++)
                {
                    double initial=completed.Initial.Length==0?0:completed.Initial[p*(n+1)+i];
                    channels[i]=alpha>0?Math.Clamp(Finite((completed.Pixels[p*(n+1)+i]-(1-alpha)*initial)/alpha),0,1):0;
                }
                if(alpha>0&&!parent.AlphaOnly)ConvertFrameColor(completed.Space,channels[..n],parent.Space,completed.Intent,completed.Source,converted[..pn]);else converted.Clear();
                if(!completed.InvocationShape.IsEmpty)
                {double factor=completed.InvocationShape.Span[p];shape*=factor;alpha*=factor;}
                CompositePixel(p,converted[..pn],shape,alpha,completed.Invocation,false,completed.Source,target:parent);
            }
        }
        if (ReferenceEquals(spareText?.Parent, completed))
        {
            spareText.Dispose();
            spareText = null;
        }
        if (completed.TextGroup && spareText is null)
        {
            completed.ResetText();
            spareText = completed;
        }
        else completed.Dispose();
        composite = parent;
        compositeDepth--;
    }
    private double MaskValue(PdfRenderSoftMask? mask,int pixel)
    {
        if(mask is null)return 1;
        for(var entry=masks;entry is not null;entry=entry.Next)
        {budget.Work(1);if(entry.Definition.Identity==mask.Identity)return entry.Values[pixel];}
        throw budget.Unsupported("UnexecutedRenderSoftMask",mask.Source);
    }
    private static bool UnitChannel(double value) => value is >= 0 and <= 1;

    private void CompositePixel(int pixel,ReadOnlySpan<double> color,double shape,double alpha,
        PdfRenderCompositeState state,bool stroke,PdfRenderSource origin,double additionalMask=1,CompositeFrame? target=null)
    {
        var frame=target??Frame;int n=frame.Components,at=pixel*(n+1);double opacity=(stroke?state.Stroke:state.Fill)*MaskValue(state.Mask,pixel)*additionalMask;
        budget.Work(16);double fs=shape*(state.AlphaIsShape?opacity:1),a=alpha*opacity;
        if(fs==0)return;
        if (frame.TextGroup) frame.Touch(pixel);
        if(a==0&&!frame.Knockout)
        {
            if(frame.Parent is not null)frame.Shape[pixel]=(float)Math.Clamp(fs+(1-fs)*frame.Shape[pixel],0,1);
            return;
        }
        InitializeBackdrop(frame,pixel);
        Span<double> backdrop=stackalloc double[4],blend=stackalloc double[4];
        var initial=frame.Knockout?frame.Initial:frame.Pixels;
        double ab=initial.Length==0?0:initial[at+n];
        // Additive Normal returns the source channels. Keep the original
        // arithmetic for partial backdrops to preserve the rounding order.
        bool normal = state.Blend == PdfBlendMode.Normal && n == 3 && color.Length == 3 &&
            UnitChannel(color[0]) && UnitChannel(color[1]) && UnitChannel(color[2]);
        if (normal && a == 1 && fs == 1 && (ab == 0 || ab == 1))
        {
            frame.Pixels[at] = (float)color[0];
            frame.Pixels[at + 1] = (float)color[1];
            frame.Pixels[at + 2] = (float)color[2];
            frame.Pixels[at + 3] = 1;
            if (frame.Parent is not null) frame.Shape[pixel] = frame.Alpha[pixel] = 1;
            return;
        }
        budget.Work(16 + 8L * n);
        if (!normal)
        {
            for(int i=0;i<n;i++)backdrop[i]=ab>0?Math.Clamp(initial[at+i]/ab,0,1):0;
            PdfBlendFunctions.Blend(state.Blend,backdrop[..n],color,blend[..n],n==4,budget,origin);
        }
        double previous=frame.Pixels[at+n];
        for(int i=0;i<n;i++)
        {
            double baseColor=frame.Knockout?(1-fs)*frame.Pixels[at+i]+(fs-a)*(initial.Length==0?0:initial[at+i]):(1-a)*frame.Pixels[at+i];
            frame.Pixels[at+i]=(float)Math.Clamp(Finite(baseColor+a*((1-ab)*color[i]+ab*(normal ? color[i] : blend[i]))),0,1);
        }
        frame.Pixels[at+n]=(float)Math.Clamp(Finite(frame.Knockout?(1-fs)*previous+(fs-a)*ab+a:(1-a)*previous+a),0,1);
        if(frame.Parent is not null)
        {
            frame.Shape[pixel]=(float)Math.Clamp(fs+(1-fs)*frame.Shape[pixel],0,1);
            frame.Alpha[pixel]=(float)Math.Clamp(a+(frame.Knockout?1-fs:1-a)*frame.Alpha[pixel],0,1);
        }
    }
    private NativePaint ConvertPaint(PdfRenderColorSelection selection,PdfRenderingIntent intent)
    {
        if(selection.Space.Kind==PdfRenderColorSpaceKind.Pattern)
        {
            if(selection.Tiling is { } tiling)return new(){Alpha=1,Shape=1,Tiling=tiling,Source=selection.Source,NoPaint=ColorDoesNotPaint(selection.Space)};
            var shading=selection.Shading??throw budget.Unsupported("UnselectedRenderPattern",selection.Source);
            return ShadingPaint(shading);
        }
        var result=new NativePaint{Alpha=1,Shape=1,NoPaint=ColorDoesNotPaint(selection.Space)};
        if(!Frame.AlphaOnly)
        {result.SourceSpace=selection.Space;result.SourceValues=selection.Components;result.Intent=intent;result.Source=selection.Source;}
        return result;
    }
    private bool ColorDoesNotPaint(PdfRenderColorSpace space)
    {
        int depth=0;
        for(PdfRenderColorSpace? node=space;node is not null;node=node.Base)
        {
            budget.Work(1);if(++depth>budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
            if(node.AllColorant)return false;
            if((node.Kind is PdfRenderColorSpaceKind.Separation or PdfRenderColorSpaceKind.DeviceN)&&node.NoneColorants==(1u<<node.Components)-1)return true;
        }
        return false;
    }
    private NativePaint ConvertPaint(PdfRenderColorSpace space,ReadOnlySpan<double> components,
        PdfRenderingIntent intent,PdfRenderSource origin,bool skipColor=false)
    {
        Span<double> output=stackalloc double[4];var result=new NativePaint{Alpha=1,Shape=1};
        if(Frame.AlphaOnly||skipColor)
        {
            result.NoPaint=ColorDoesNotPaint(space);
            return result;
        }
        result.NoPaint=!colorConverter!.ConvertBetween(space,components,Frame.Space,intent,origin,output[..Frame.Components]);
        for(int i=0;i<Frame.Components;i++)result.Values[i]=output[i];return result;
    }
    private void CompositePaintPixel(int pixel,ref NativePaint paint,double coverage,bool stroke,ushort samples=ushort.MaxValue)
    {
        if(paint.NoPaint||paint.Shape==0||coverage==0)return;
        if(paint.Shading is not null)
        {CompositeShadingPixel(pixel,paint,samples,stroke);return;}
        if(paint.SourceSpace is { } native&&(stroke?compositeState.Stroke:compositeState.Fill)*MaskValue(compositeState.Mask,pixel)*paint.Alpha>0)
        {
            Span<double> converted=stackalloc double[4];
            paint.NoPaint=!colorConverter!.ConvertBetween(native,paint.SourceValues.Span,Frame.Space,paint.Intent,paint.Source,converted[..Frame.Components]);
            if(paint.NoPaint)return;
            for(int i=0;i<Frame.Components;i++)paint.Values[i]=converted[i];
            paint.SourceSpace=null;paint.SourceValues=default;
        }
        Span<double> channels=stackalloc double[4];for(int i=0;i<Frame.Components;i++)channels[i]=paint.Values[i];
        CompositePixel(pixel,channels[..Frame.Components],coverage*paint.Shape,coverage*paint.Shape,compositeState,stroke,source,paint.Alpha);
    }
    // Full coverage across a solid Normal span has a constant source and
    // opacity. Only initialized backdrops with unit alpha can use this path.
    private int CompositeSolidSpan(int row, int x, ref NativePaint paint, bool ignoreClip)
    {
        var frame = Frame;
        if (frame.Components != 3 || frame.Knockout || frame.AlphaOnly ||
            compositeState.Blend != PdfBlendMode.Normal || compositeState.Mask is not null ||
            compositeState.AlphaIsShape || paint.NoPaint || paint.Shape != 1 || paint.Alpha != 1 ||
            paint.SourceSpace is not null || paint.Shading is not null || paint.Mesh is not null ||
            paint.Tiling is not null) return 0;
        double a = paintingStroke ? compositeState.Stroke : compositeState.Fill;
        if (a <= 0 || a >= 1 || !UnitChannel(paint.Values[0]) ||
            !UnitChannel(paint.Values[1]) || !UnitChannel(paint.Values[2])) return 0;
        int count = 0;
        int limit = Math.Min(32, width - x);
        while (count < limit)
        {
            int p = row + x + count;
            if (rowMask[x + count] != ushort.MaxValue ||
                (!ignoreClip && clip is not null && clip.Samples[p] != ushort.MaxValue) ||
                (frame.DeferredBackdrop && !frame.Ready[p]) || frame.Pixels[4 * p + 3] != 1) break;
            count++;
        }
        budget.Work(12 + 5 * (count + 1));
        if (count == 0) return 0;
        budget.Work(20 * count);
        double keep = 1 - a;
        double red = a * paint.Values[0], green = a * paint.Values[1], blue = a * paint.Values[2];
        for (int p = row + x; p < row + x + count; p++)
        {
            int at = p * 4;
            frame.Pixels[at] = (float)(keep * frame.Pixels[at] + red);
            frame.Pixels[at + 1] = (float)(keep * frame.Pixels[at + 1] + green);
            frame.Pixels[at + 2] = (float)(keep * frame.Pixels[at + 2] + blue);
            if (frame.Parent is not null)
            {
                frame.Shape[p] = 1;
                frame.Alpha[p] = (float)(a + keep * frame.Alpha[p]);
            }
        }
        return count;
    }

    public void BeginForm(PdfRenderGroup group,PdfRenderSoftMask? mask,PdfRenderCompositeState invocation)
    {
        Active(group.Source);if(formScopeDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
        budget.ResourceInvocation(formScopeDepth+1);
        budget.Reserve(512);FormScope? scope=null;RenderBuffer<Vertex>? stagedPath=null;
        try
        {
            Save(group.Source);
            stagedPath=new(budget,32);
            scope=new(path!,current,contourStart,hasCurrent,afterClose,pendingClip,pendingEvenOdd,insideText,textClip,group.Transparency,textKnockoutGroup,formScopes);
            path=stagedPath;stagedPath=null;formScopes=scope;formScopeDepth++;
            hasCurrent=afterClose=pendingClip=insideText=false;textClip=null;textKnockoutGroup=false;
            // A retained mask is a coordinate field, not a snapshot of the
            // caller's definition-time clip. Its own BBox/internal clips still
            // apply; the caller clip is intersected at subsequent actual paint.
            if(mask is not null){clip?.Dispose();clip=null;}
            using var box=new RenderBuffer<Vertex>(budget,32);var m=group.FormToPage.Then(pageToDevice);var r=group.Box;
            AddVertex(box,new(Checked(m.Point(r.Left,r.Bottom)),Move:true));
            AddVertex(box,new(Checked(m.Point(r.Right,r.Bottom))));AddVertex(box,new(Checked(m.Point(r.Right,r.Top))));
            AddVertex(box,new(Checked(m.Point(r.Left,r.Top))));AddVertex(box,new(Checked(m.Point(r.Left,r.Bottom)),Close:true));
            BuildFillEdges(box.Span);ClipPlane? candidate=new(checked(width*height),budget);
            try{Rasterize(default,false,candidate);var retired=clip;clip=candidate;candidate=null;retired?.Dispose();}
            finally{candidate?.Dispose();}
            if(group.Transparency)BeginComposite(group.ColorSpace,mask is {Luminosity:false}||group.Isolated,group.Knockout,invocation,mask,group.Source,parentless:formScopeDepth==1||mask is not null,chargeInvocation:false);
        }
        catch{stagedPath?.Dispose();if(scope is null)budget.Release(512);throw;}
    }
    public void EndForm()
    {
        Active();var scope=formScopes??throw budget.Unsupported("UnbalancedRenderForm",source);
        if(scope.Composite)EndComposite();
        path!.Dispose();path=scope.Path;current=scope.Current;contourStart=scope.Start;
        hasCurrent=scope.HasCurrent;afterClose=scope.AfterClose;pendingClip=scope.PendingClip;pendingEvenOdd=scope.PendingEvenOdd;
        insideText=scope.InsideText;textKnockoutGroup=scope.TextKnockout;textClip?.Dispose();textClip=scope.TextClip;
        // Transfer parked path/text-clip ownership before Restore's fallible
        // work checkpoints, so cleanup has exactly one owner on either path.
        formScopes=scope.Parent;formScopeDepth--;budget.Release(512);Restore(source);
    }
    private void DisposeTransparency()
    {
        spareText?.Dispose(); spareText = null;
        while(composite?.Parent is { } parent){var old=composite;composite=parent;old.Dispose();}composite=null;
        while(masks is { } mask){masks=mask.Next;Array.Clear(mask.Values);budget.Release(mask.Storage);}
        while(formScopes is { } form){formScopes=form.Parent;form.Path.Dispose();form.TextClip?.Dispose();budget.Release(512);}
    }
}
