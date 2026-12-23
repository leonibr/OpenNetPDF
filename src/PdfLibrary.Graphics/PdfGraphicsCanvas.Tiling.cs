namespace PdfLibrary;

internal sealed partial class PdfGraphicsCanvas
{
    private int tilingDepth;
    private void RasterizeTiling(NativePaint paint,bool evenOdd)
    {
        if(paint.NoPaint)return;
        using var coverage=new ClipPlane(checked(width*height),budget);
        Rasterize(default,evenOdd,coverage);
        PaintTiling(paint.Tiling!,coverage,default);
    }
    private void RasterizeTilingStencil(PdfRenderImagePlane image,PdfRenderMatrix effective,PdfRenderMatrix inverse)
    {
        if(fillColor.NoPaint)return;
        using var coverage=new ClipPlane(checked(width*height),budget);
        Rasterize(default,false,coverage);
        long storage=checked(64L+4L*width*height);budget.Reserve(storage);float[]? shape=null;
        try
        {
            budget.Work(2L*width*height);shape=new float[checked(width*height)];
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                budget.Work(1);int pixel=y*width+x;if(coverage.Samples[pixel]==0)continue;
                var unit=Checked(inverse.Point(Finite(x+.5-effective.E),Finite(y+.5-effective.F)));
                var sample=SamplePlane(image,unit.X,unit.Y);
                shape[pixel]=(float)(1-Math.Clamp(sample.First,0,1));
                if(shape[pixel]==0)coverage.Samples[pixel]=0;
            }
            PaintTiling(fillColor.Tiling!,coverage,shape);
        }
        finally {if(shape is not null)Array.Clear(shape);budget.Release(storage);}
    }

    private void PaintTiling(PdfRenderTilingProgram program,ClipPlane coverage,ReadOnlyMemory<float> shape)
    {
        if(tilingDepth>=budget.MaxResourceDepth)throw budget.Limit("MaxResourceDepth");
        var box=program.Box;if(box.Left>=box.Right||box.Bottom>=box.Top)return;
        int left=width,bottom=height,right=0,top=0;
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            budget.Work(1);if(coverage.Samples[y*width+x]==0)continue;
            left=Math.Min(left,x);right=Math.Max(right,x+1);bottom=Math.Min(bottom,y);top=Math.Max(top,y+1);
        }
        if(left>=right||bottom>=top)return;
        var map=program.ToPage.Then(pageToDevice);ValidateMatrix(map);
        var original=new TileBasis(Finite(map.A*program.XStep),Finite(map.B*program.XStep),
            Finite(map.C*program.YStep),Finite(map.D*program.YStep));
        var originalRange=TilingRange(program,map,original,map.E,map.F,left,bottom,right,top,0);
        program.Preflight(originalRange.Count(budget));
        var lattice=program.TilingType==2?original:IntegerLattice(original,program.Source);
        double anchorX=map.E,anchorY=map.F;
        if(program.TilingType==3){anchorX=GridRound(anchorX,program.Source);anchorY=GridRound(anchorY,program.Source);}
        else if(program.TilingType is not (1 or 2))throw budget.Unsupported("I48-tiling-type",program.Source);
        var range=TilingRange(program,map,lattice,anchorX,anchorY,left,bottom,right,top,program.TilingType==2?.5:0);
        program.Preflight(range.Count(budget));
        if(range.Empty)return;
        for(int corner=0;corner<4;corner++)
        {
            long i=(corner&1)==0?range.MinX:range.MaxX,j=(corner&2)==0?range.MinY:range.MaxY;
            // Affine extrema occur at the range corners. Check representable
            // lattice arithmetic before any cell paint, including cancellation
            // of individually unrepresentable integer translations.
            Index(Finite(lattice.A*i),program.Source);Index(Finite(lattice.B*i),program.Source);
            Index(Finite(lattice.C*j),program.Source);Index(Finite(lattice.D*j),program.Source);
            Index(Finite(anchorX+Finite(lattice.A*i)+Finite(lattice.C*j)),program.Source);
            Index(Finite(anchorY+Finite(lattice.B*i)+Finite(lattice.D*j)),program.Source);
        }
        var inverse=FullPageInverse(program.Source);
        var invocation=compositeState;bool callerStroke=paintingStroke;
        if(callerStroke)invocation=invocation with{Fill=invocation.Stroke};
        var outerGroup=new PdfRenderGroup(true,false,true,null,new(0,0,width,height),inverse,program.Source);
        var checkpoint=masks;var callerIntent=colorIntent;bool entered=false;tilingDepth++;
        try
        {
            colorIntent=program.Intent;
            paintingStroke=false;
            BeginForm(outerGroup,null,invocation);entered=true;
            Frame.InvocationShape=shape;
            coverage.Retain();clip?.Dispose();clip=coverage;
            for(long j=range.MinY;;j++)
            {
                for(long i=range.MinX;;i++)
                {
                    budget.Check();budget.Work(16);
                    double x=Finite(anchorX+Finite(lattice.A*i)+Finite(lattice.C*j));
                    double y=Finite(anchorY+Finite(lattice.B*i)+Finite(lattice.D*j));
                    if(program.TilingType==2){x=GridRound(x,program.Source);y=GridRound(y,program.Source);}
                    var tile=new PdfRenderMatrix(map.A,map.B,map.C,map.D,x,y).Then(inverse);
                    var cell=new PdfRenderGroup(false,false,false,null,box,tile,program.Source);
                    var cellMasks=masks;bool cellEntered=false;
                    try
                    {
                        BeginForm(cell,null,PdfRenderCompositeState.Initial);cellEntered=true;
                        program.Replay(tile);
                        EndForm();cellEntered=false;
                    }
                    finally
                    {
                        // A failed render is unpublished and canvas disposal
                        // owns any still-active Form scopes. Do not mask its
                        // primary failure with another fallible EndForm.
                        if(!cellEntered)RetireTilingMasks(cellMasks);
                    }
                    if(i==range.MaxX)break;
                }
                if(j==range.MaxY)break;
            }
            EndForm();entered=false;
        }
        finally {paintingStroke=callerStroke;colorIntent=callerIntent;tilingDepth--;if(!entered)RetireTilingMasks(checkpoint);}
    }
    private void RetireTilingMasks(MaskPlane? checkpoint)
    {
        while(!ReferenceEquals(masks,checkpoint)&&masks is { } retired)
        {masks=retired.Next;Array.Clear(retired.Values);budget.Release(retired.Storage);}
    }
    private PdfRenderMatrix FullPageInverse(PdfRenderSource source)
    {
        var linear=ShadingInverse(pageToDevice,source);
        return linear with{E=Finite(-linear.A*pageToDevice.E-linear.C*pageToDevice.F),F=Finite(-linear.B*pageToDevice.E-linear.D*pageToDevice.F)};
    }
}
