namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class SvgCandidate(GroupRecording group,SvgCandidate? parent,decimal opacity)
    {
        internal readonly GroupRecording Group=group;
        internal readonly SvgCandidate? Parent=parent;
        internal readonly decimal Opacity=opacity;
        internal bool Path;
        internal int Depth;
        internal MaskDefinition? Mask;
    }

    private TransparencyState SvgDashState(SvgNativeCommand source,int id,Action<long> work,Action<long> reserve,PatternOperation op)
    {
        RequireCapacity(options.MaxTransparencyStates,(long)id+copiedTransparencyStates,"MaxTransparencyStates",op.Name);
        work(source.Dash.Length+16L);reserve(576L+16L*source.Dash.Length);
        var dash=op.Copy(source.Dash);bool positive=dash.Length==0;
        foreach(decimal value in dash)
        {work(1);PatternNumber(value,nameof(source));if(value<0)throw new ArgumentOutOfRangeException(nameof(source));positive|=value>0;}
        if(!positive)throw new ArgumentOutOfRangeException(nameof(source));
        return new TransparencyState{Id=id,Stroke=1,Fill=1,Blend=PdfBlendMode.Normal,Shape=false,TextKnockout=true,
            SvgDash=dash,SvgDashPhase=source.X};
    }
}
