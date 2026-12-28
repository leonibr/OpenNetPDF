namespace OpenNetPdf;

internal sealed partial class PdfGraphicsCanvas
{
    // The SVG consumer shares the exact renderer lattice/range machinery. This
    // geometry-only instance owns no raster/compositor plane or source callback.
    internal static void ReplaySvgTiling(PdfRenderTilingProgram program,PdfRenderMatrix pageToDevice,
        double left,double bottom,double right,double top,IPdfRenderBudget budget,Action<PdfRenderMatrix> cell)
    {
        using var geometry=new PdfGraphicsCanvas(1,1,pageToDevice,budget);
        geometry.source=program.Source;var box=program.Box;
        if(box.Left>=box.Right||box.Bottom>=box.Top||left>=right||bottom>=top)return;
        var map=program.ToPage.Then(pageToDevice);geometry.ValidateMatrix(map);
        var original=new TileBasis(geometry.Finite(map.A*program.XStep),geometry.Finite(map.B*program.XStep),
            geometry.Finite(map.C*program.YStep),geometry.Finite(map.D*program.YStep));
        var initial=geometry.TilingRange(program,map,original,map.E,map.F,left,bottom,right,top,0);
        program.Preflight(initial.Count(budget));
        var lattice=program.TilingType==2?original:geometry.IntegerLattice(original,program.Source);
        double ax=map.E,ay=map.F;
        if(program.TilingType==3){ax=geometry.GridRound(ax,program.Source);ay=geometry.GridRound(ay,program.Source);}
        else if(program.TilingType is not(1 or 2))throw budget.Unsupported("I48-tiling-type",program.Source);
        var range=geometry.TilingRange(program,map,lattice,ax,ay,left,bottom,right,top,program.TilingType==2?.5:0);
        program.Preflight(range.Count(budget));if(range.Empty)return;
        for(int corner=0;corner<4;corner++)
        {
            budget.Work(16);long i=(corner&1)==0?range.MinX:range.MaxX,j=(corner&2)==0?range.MinY:range.MaxY;
            geometry.Index(geometry.Finite(lattice.A*i),program.Source);geometry.Index(geometry.Finite(lattice.B*i),program.Source);
            geometry.Index(geometry.Finite(lattice.C*j),program.Source);geometry.Index(geometry.Finite(lattice.D*j),program.Source);
            geometry.Index(geometry.Finite(ax+geometry.Finite(lattice.A*i)+geometry.Finite(lattice.C*j)),program.Source);
            geometry.Index(geometry.Finite(ay+geometry.Finite(lattice.B*i)+geometry.Finite(lattice.D*j)),program.Source);
        }
        var inverse=geometry.FullPageInverse(program.Source);
        for(long j=range.MinY;;j++)
        {
            for(long i=range.MinX;;i++)
            {
                budget.Work(16);double x=geometry.Finite(ax+geometry.Finite(lattice.A*i)+geometry.Finite(lattice.C*j));
                double y=geometry.Finite(ay+geometry.Finite(lattice.B*i)+geometry.Finite(lattice.D*j));
                if(program.TilingType==2){x=geometry.GridRound(x,program.Source);y=geometry.GridRound(y,program.Source);}
                cell(new PdfRenderMatrix(map.A,map.B,map.C,map.D,x,y).Then(inverse));
                if(i==range.MaxX)break;
            }
            if(j==range.MaxY)break;
        }
    }
}
