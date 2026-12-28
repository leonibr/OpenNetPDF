namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool renderingIncludeAppearances=true;
    private Action<PdfRenderSource>? renderingAppearanceExcluded;
    private int renderingAdditionalRotation;
    private Reference? renderingAppearanceRoot;
    private TextMatrix renderingAppearanceMatrix;

    internal void SelectRenderingAppearances(bool include,Action<PdfRenderSource>? excluded,int additionalRotation)
    {renderingIncludeAppearances=include;renderingAppearanceExcluded=excluded;renderingAdditionalRotation=additionalRotation;}
    private void ClearRenderingAppearances()
    {
        renderingIncludeAppearances=true;renderingAppearanceExcluded=null;renderingAdditionalRotation=0;
        renderingAppearanceRoot=null;renderingAppearanceMatrix=TextMatrix.Identity;renderingPageFrameSaved=false;
    }

    private async ValueTask RenderingAnnotations(SourceNavigationContext c,int pageIndex,SourceAnnotationPage page)
    {
        if(renderingSink is null)return;
        for(int i=0;i<page.Items.Length;i++)
        {
            renderingBudget!.Work(1);var item=page.Items[i];var rectangle=item.Rectangle;
            if((item.Flags&(PdfAnnotationFlags.Invisible|PdfAnnotationFlags.Hidden|PdfAnnotationFlags.NoView))!=0
                ||item is PdfPopupAnnotationInfo||rectangle.Left>=rectangle.Right||rectangle.Bottom>=rectangle.Top
                ||!ExtractOptionalMembership(item.OptionalContentId,c.Origin))continue;
            var owner=page.Originals[i] as Reference;
            long origin=owner is not null&&index.TryGetValue(owner.Object,out var entry)?entry.Offset:c.Origin;
            var source=RenderingSource(owner,origin);
            var normal=await RenderingNormalAppearance(page.Dictionaries[i],c,origin).ConfigureAwait(false);
            if(normal is null&&item is PdfLinkAnnotationInfo link&&RenderingLinkHasNoBorder(link))continue;
            if(!renderingIncludeAppearances){renderingAppearanceExcluded?.Invoke(source);continue;}
            if(normal is null)throw renderingBudget.Unsupported("I48-appearance-required",source);
            await ExecuteRenderingAppearance(normal,c.Pages[pageIndex].Resources,item,source,c.Asynchronous).ConfigureAwait(false);
        }
    }

    private static bool RenderingLinkHasNoBorder(PdfLinkAnnotationInfo link)
    {
        if(link.Color is {Components.Count:0})return true;
        if(link.BorderStyle is { } style)return style.Width==0;
        return link.LegacyBorder is { } legacy&&legacy.Width==0;
        // Absent Border has the PDF default [0 0 1], not an invisible border.
    }

    private async ValueTask<Reference?> RenderingNormalAppearance(Dictionary annotation,SourceNavigationContext c,long origin)
    {
        if(!TryGet(annotation,"AP",out var raw))return null;
        var resolved=await c.Resolve(raw).ConfigureAwait(false);if(resolved is Null)return null;
        if(resolved is not Dictionary appearances)throw AnnotationMalformed(origin);
        if(!TryGet(appearances,"N",out var normal)||normal is Null)return null;
        Dictionary? states;
        if(normal is Reference reference)
        {
            var native=c.Asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
            if(native.Stream)return reference;
            if(native.Value is Null)return null;
            states=native.Value as Dictionary;
        }
        else states=await c.Resolve(normal).ConfigureAwait(false) as Dictionary;
        if(states is null)throw AnnotationMalformed(origin);
        if(!TryGet(annotation,"AS",out var state)||await c.Resolve(state).ConfigureAwait(false) is not Name name)return null;
        budget.Work(1,origin);
        if(!states.Items.TryGetValue(name.Bytes,out var selected))return null;
        if(selected is not Reference selectedReference)throw AnnotationMalformed(origin);
        var header=c.Asynchronous?await ReadImportObjectAsync(selectedReference).ConfigureAwait(false):ReadImportObject(selectedReference);
        if(!header.Stream||header.Value is not Dictionary)throw AnnotationMalformed(origin);
        return selectedReference;
    }

    private TextMatrix RenderingAppearancePlacement(TextFormDefinition definition,PdfAnnotationInfo annotation,PdfRenderSource source)
    {
        var m=definition.Matrix;var p0=m.Point(definition.Left,definition.Bottom);var p1=m.Point(definition.Right,definition.Bottom);
        var p2=m.Point(definition.Right,definition.Top);var p3=m.Point(definition.Left,definition.Top);
        double left=Math.Min(Math.Min(p0.X,p1.X),Math.Min(p2.X,p3.X)),right=Math.Max(Math.Max(p0.X,p1.X),Math.Max(p2.X,p3.X));
        double bottom=Math.Min(Math.Min(p0.Y,p1.Y),Math.Min(p2.Y,p3.Y)),top=Math.Max(Math.Max(p0.Y,p1.Y),Math.Max(p2.Y,p3.Y));
        var r=annotation.Rectangle;double width=r.Right-r.Left,height=r.Top-r.Bottom;
        double determinant=m.A*m.D-m.B*m.C;renderingBudget!.Work(64);
        if(!double.IsFinite(left)||!double.IsFinite(right)||!double.IsFinite(bottom)||!double.IsFinite(top)
            ||!double.IsFinite(width)||!double.IsFinite(height)||right<=left||top<=bottom||width<=0||height<=0
            ||!double.IsFinite(determinant)||determinant==0)throw renderingBudget.Unsupported("I48-appearance-geometry",source);
        double sx=width/(right-left),sy=height/(top-bottom);
        var placement=new TextMatrix(sx,0,0,sy,r.Left-left*sx,r.Bottom-bottom*sy);
        var fixedView=RenderingAppearanceFixedView(annotation);
        placement=placement.Then(fixedView);var effective=m.Then(placement);
        if(!Finite(placement)||!Finite(effective)||sx==0||sy==0
            ||!double.IsFinite(effective.A*effective.D-effective.B*effective.C)||effective.A*effective.D-effective.B*effective.C==0)
            throw renderingBudget.Unsupported("I48-appearance-geometry",source);
        return placement; // The original Form Matrix is applied once by EnterForm.
        static bool Finite(TextMatrix v)=>double.IsFinite(v.A)&&double.IsFinite(v.B)&&double.IsFinite(v.C)
            &&double.IsFinite(v.D)&&double.IsFinite(v.E)&&double.IsFinite(v.F);
    }

    private TextMatrix RenderingAppearanceFixedView(PdfAnnotationInfo annotation)
    {
        // DPI is sample density, not an additional viewer magnification. NoZoom
        // therefore needs no inverse-DPI scaling. NoRotate fixes the orientation
        // at the stored upper-left anchor while retaining its page position.
        if((annotation.Flags&PdfAnnotationFlags.NoRotate)==0)return TextMatrix.Identity;
        double x=annotation.Rectangle.Left,y=annotation.Rectangle.Top;
        return ((renderingPageRotation+renderingAdditionalRotation)%360) switch
        {
            90=>new(0,1,-1,0,x+y,y-x),180=>new(-1,0,0,-1,2*x,2*y),
            270=>new(0,-1,1,0,x-y,y+x),_=>TextMatrix.Identity
        };
    }
}
