namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    internal void PlaceSvgNative(object identity,PdfTransparencyGroup handle,decimal scale,decimal x,decimal y,
        PdfPageBox destination,bool empty,CancellationToken token)
    {
        using var op=PatternOperation.Begin(this,"DrawSvg",token, AuthorizationAccess.General);op.Charge(64);
        var surface=ResolveDrawingSurface(identity);var group=RequireGroup(handle);
        ArgumentNullException.ThrowIfNull(destination);
        decimal left=Bound(destination.Left),bottom=Bound(destination.Bottom),right=Bound(destination.Right),top=Bound(destination.Top);
        if(right<=left||top<=bottom)throw new ArgumentOutOfRangeException(nameof(destination));
        if(empty)return; // Ownership, target state, destination and token were checked.
        PatternNumber(scale,nameof(scale));PatternNumber(x,nameof(x));PatternNumber(y,nameof(y));
        if(scale<=0)throw new ArgumentOutOfRangeException(nameof(scale));
        RequireStructureObjectPlacement(surface,group,op.Charge,op.Name);
        if(surface is PatternDefinition{PaintType:PdfTilingPaintType.Uncolored}&&!group.ColorFree)throw new ArgumentException("An uncolored cell requires color-free content.");
        if(surface.Content?.HasPath==true)throw new InvalidOperationException("SVG placement requires a terminated path.");
        AdmitTransparencyPlacement(surface,group,new(scale,0,0,scale,x,y),op.Charge);
        int depth=group.InvocationDepth+(surface is GroupRecording?1:0);
        RequireCapacity(options.MaxTransparencyDepth,depth,"MaxTransparencyDepth",op.Name);
        long outerDepth=surface.Content?.Depth??0,wrapper=surface is Page p?PageOriginalWrapperDepth(p):0;
        RequireCapacity(options.MaxGraphicsStateDepth,outerDepth+wrapper+2L+(group.Content?.MaximumDepth??0),"MaxGraphicsStateDepth",op.Name);
        long invocations=checked((surface.Content?.TransparencyInvocations??0)+group.Invocations);
        long executed=checked((surface.Content?.ExecutedGroupCommands??0)+group.ExecutedCommands);
        RequireCapacity(options.MaxTransparencyInvocations,invocations+(surface is GroupRecording?1:0),"MaxTransparencyInvocations",op.Name);
        RequireCapacity(options.MaxContentCommandsPerPage,checked(DrawingCommandCount(surface)+13+group.ExecutedCommands),"MaxContentCommandsPerPage",op.Name);
        op.Reserve(16384);
        string key=ScopeTransparencyKey(surface,group,op.Charge);
        var placed=new VectorCommand(VectorOperator.Group,scale,0,default,0,scale,x,y,Group:group,ResourceKey:key);
        AdmitAuthoredPatternAppend(surface,placed,op.Charge,op.Name);
        VectorCommand[] added=[new(VectorOperator.SaveState,0,0,default,0,0,0,0),
            new(VectorOperator.Move,left,bottom,default,0,0,0,0),new(VectorOperator.Line,right,bottom,default,0,0,0,0),
            new(VectorOperator.Line,right,top,default,0,0,0,0),new(VectorOperator.Line,left,top,default,0,0,0,0),
            new(VectorOperator.Close,0,0,default,0,0,0,0),new(VectorOperator.Clip,0,0,PdfFillRule.Nonzero,0,0,0,0),
            placed,new(VectorOperator.RestoreState,0,0,default,0,0,0,0)];
        long patternBytes=0;
        for(int i=0;i<added.Length;i++){op.Charge(512);added[i]=PreparePatternCommand(surface,added[i],op.Charge,op.Name);patternBytes=checked(patternBytes+added[i].PatternCellBytes);}
        if(surface is PatternDefinition)RequireCapacity(options.MaxPatternDataBytes-patternDataBytes-copiedPatternDataBytes,patternBytes,"MaxPatternDataBytes",op.Name);
        var chunk=new CommandChunk();for(int i=0;i<added.Length;i++){op.Charge(1);chunk.Commands[i]=added[i];}chunk.Count=added.Length;
        var old=surface.Content;
        var content=new PageContent{First=old?.First??chunk,Last=chunk,Count=checked((old?.Count??0)+added.Length),
            NativeExtraCommands=checked((old?.NativeExtraCommands??0)+4),ExecutedGroupCommands=executed,
            TransparencyInvocations=invocations,TransparencyDepth=Math.Max(old?.TransparencyDepth??0,group.InvocationDepth),
            Depth=checked((int)outerDepth),MaximumDepth=checked((int)Math.Max(old?.MaximumDepth??0,outerDepth+2+(group.Content?.MaximumDepth??0)))};
        using var revisions=StageStructureContentRevision(surface,op.Charge,op.Check,op.Name);
        op.Charge(added.Length);op.Commit();
        if(old?.Last is { } tail)tail.Next=chunk;
        if(old is null&&surface is Page)contentPageCount++;
        surface.Content=content;surface.UsesTransparency=true;transparencyPageDeclared=true;
        foreach(var command in added)CommitPatternCellData(surface,command);
        if(surface is GroupRecording enclosing){enclosing.InvocationDepth=Math.Max(enclosing.InvocationDepth,depth);enclosing.Invocations=invocations+1;}
        revisions?.Apply();
        static decimal Bound(double value)
        {
            if(!double.IsFinite(value)||value< -1000000||value>1000000)throw new ArgumentOutOfRangeException(nameof(destination));
            return decimal.Round((decimal)value,6,MidpointRounding.AwayFromZero);
        }
    }
}
