namespace PdfLibrary;

internal sealed partial class PdfGraphicsCanvas
{
    private sealed record MeshOwner(PdfRenderMeshGeometry Geometry,MeshOwner? Next);
    private MeshOwner? meshOwners;
    private PdfRenderMeshGeometry BuildMesh(PdfRenderMeshProgram program,PdfRenderMatrix effective)
    {
        budget.Reserve(128);PdfRenderMeshGeometry? geometry=null;
        try
        {
            geometry=PdfRenderMeshGeometry.Build(program,effective,width,height,budget);
            meshOwners=new(geometry,meshOwners);return geometry;
        }
        catch{geometry?.Dispose();budget.Release(128);throw;}
    }
    private void DisposeMeshes()
    {
        while(meshOwners is { } item)
        {meshOwners=item.Next;item.Geometry.Dispose();budget.Release(128);}
    }
    private bool MeshCoordinates(NativePaint paint,double x,double y,Span<double> input,out bool inBox)
    {
        var program=paint.Shading!.Program;var map=paint.ShadingCoordinates;
        var point=ShadingPoint(map.Inverse,ShadingFinite(x-map.Effective.E,program.Source),ShadingFinite(y-map.Effective.F,program.Source),program.Source);
        inBox=program.Box is not { } box||point.X>=box.Left&&point.X<=box.Right&&point.Y>=box.Bottom&&point.Y<=box.Top;
        return inBox&&paint.Mesh!.Sample(x,y,input[..program.Mesh!.Channels]);
    }
}
