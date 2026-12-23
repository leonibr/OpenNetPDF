namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    internal void SvgCheckAlive()
    {EnterOperation(access: AuthorizationAccess.General);try{ThrowIfDisposed();}finally{ExitOperation();}}

    internal void ImportSvgNativeResult(IReadOnlyList<SvgNativeCommand> input,decimal width,decimal height,
        Action<long> charge,Action<long> reserve,Action check,CancellationToken token,Action<PdfTransparencyGroup,double,double> constructResult,
        PdfPageBox? paintBounds=null)
    {
        using var op=PatternOperation.Begin(this,"ImportSvg",token, AuthorizationAccess.General);
        void Work(long n){charge(n);op.Charge(n);}
        void Reserve(long n){reserve(n);op.Reserve(n);}
        Work(32);check();PatternNumber(width,nameof(width));PatternNumber(height,nameof(height));
        if(width<0||height<0)throw new ArgumentOutOfRangeException(nameof(width));
        RequireCapacity(options.MaxTransparencyGroups,(long)transparencyGroupCount+copiedTransparencyGroups+1,"MaxTransparencyGroups",op.Name);
        RequireCapacity(options.MaxContentCommandsPerPage,input.Count,"MaxContentCommandsPerPage",op.Name);
        RequireCapacity(options.MaxIndirectObjects,2L+pageCount+contentPageCount+usedFontObjectCount+usedImageObjectCount+copiedObjectCount+ScaleObjectCount+transparencyGroupCount+1,"MaxIndirectObjects",op.Name);
        int device=AdmitAuthoredDeviceColor(3,op.Name);
        decimal left=0,bottom=0,right=Math.Max(.000001m,width),top=Math.Max(.000001m,height);
        if(paintBounds is not null)
        {
            left=SvgBound(paintBounds.Left);bottom=SvgBound(paintBounds.Bottom);right=SvgBound(paintBounds.Right);top=SvgBound(paintBounds.Top);
            if(right<=left)right=checked(left+.000001m);if(top<=bottom)top=checked(bottom+.000001m);
            PatternNumber(right,nameof(paintBounds));PatternNumber(top,nameof(paintBounds));
        }
        // Every group/state/chunk remains private until the one no-fail publication.
        SvgResourceStage resources=null!;
        var textResources=new SvgTextStage(this,op,Work,Reserve);
        Reserve(256);using var imageResources=new SvgImageStage(this,op,Work,Reserve);
        int groups=0,states=0,dashObjects=0;GroupRecording? firstGroup=null,lastGroup=null;TransparencyState? firstState=null,lastState=null;
        SvgCandidate NewGroup(decimal l,decimal bot,decimal r,decimal t,SvgCandidate? parent=null,decimal opacity=1,
            bool gray=false,bool registered=true)
        {
            int nesting=1;for(var ancestor=parent;ancestor is not null;ancestor=ancestor.Parent){Work(1);nesting++;}
            RequireCapacity(options.MaxTransparencyDepth,nesting,"MaxTransparencyDepth",op.Name);
            if(registered)RequireCapacity(options.MaxTransparencyGroups,(long)transparencyGroupCount+copiedTransparencyGroups+groups+1,"MaxTransparencyGroups",op.Name);
            Reserve(3072);Work(32);
            var recording=new GroupRecording{Id=registered?transparencyGroupCount+ ++groups:0,Left=l,Bottom=bot,Right=r,Top=t,
                Isolated=true,Knockout=false,ColorSpace=gray?PdfBlendingColorSpace.DeviceGray:PdfBlendingColorSpace.DeviceRgb,UsesTransparency=true,Content=new PageContent()};
            if(!gray&&resources?.ActiveProfile is { } profile)
            {Reserve(256);recording.ColorSpace=null;recording.ColorSpaceHandle=profile;recording.DefaultColors=new(resources.ActiveGrayProfile,profile,null);}
            if(registered){if(lastGroup is null)firstGroup=recording;else lastGroup.Next=recording;lastGroup=recording;}
            return new(recording,parent,opacity);
        }
        TransparencyState State(decimal stroke,decimal fill,MaskDefinition? mask=null)
        {
            if(stroke<0||stroke>1||fill<0||fill>1)throw new ArgumentOutOfRangeException(nameof(input));
            for(var item=firstState;item is not null;item=item.Next)
            {Work(8);if(item.Stroke==stroke&&item.Fill==fill&&item.SvgDash is null&&ReferenceEquals(item.Mask,mask))return item;}
            RequireCapacity(options.MaxTransparencyStates,(long)transparencyStateCount+copiedTransparencyStates+states+1,"MaxTransparencyStates",op.Name);
            Reserve(512);Work(16);var state=new TransparencyState{Id=transparencyStateCount+ ++states,Stroke=stroke,Fill=fill,
                Blend=PdfBlendMode.Normal,Shape=false,TextKnockout=true,Mask=mask};
            if(lastState is null)firstState=state;else lastState.Next=state;lastState=state;return state;
        }
        var root=NewGroup(left,bottom,right,top);var candidate=root;
        int sourceDepth=0;
        Reserve(256);
        resources=new SvgResourceStage(this,op,Work,Reserve,CompileNative,CompileVectors);
        void Add(VectorCommand command)
        {
            Work(8);var content=candidate.Group.Content!;
            RequireCapacity(options.MaxContentCommandsPerPage,(long)content.Count+1,"MaxContentCommandsPerPage",op.Name);
            if(content.Last is null||content.Last.Count==32)
            {
                Reserve(8192);var chunk=new CommandChunk();
                if(content.Last is null)content.First=chunk;else content.Last.Next=chunk;content.Last=chunk;
            }
            content.Last.Commands[content.Last.Count++]=command;content.Count++;
            content.NativeExtraCommands+=command.Operator switch{VectorOperator.Clip or VectorOperator.FillPattern or VectorOperator.StrokePattern=>1,VectorOperator.Group or VectorOperator.Image=>3,_=>0};
            if(command.Paragraph is { } paragraph)content.NativeExtraCommands+=ParagraphNativeCommands(paragraph)-1;
            var nested=command.Group??command.Transparency?.Mask?.Group;
            if(nested is not null)
            {
                content.ExecutedGroupCommands=checked(content.ExecutedGroupCommands+nested.ExecutedCommands);
                content.TransparencyInvocations=checked(content.TransparencyInvocations+nested.Invocations);
                content.TransparencyDepth=Math.Max(content.TransparencyDepth,nested.InvocationDepth);
                content.MaximumDepth=Math.Max(content.MaximumDepth,candidate.Depth+2+(nested.Content?.MaximumDepth??0));
                RequireCapacity(options.MaxGraphicsStateDepth,content.MaximumDepth,"MaxGraphicsStateDepth",op.Name);
            }
        }
        void Finish(bool handle=true)
        {
            if(candidate.Path||candidate.Depth!=0)throw new ArgumentException("SVG candidate is incomplete.",nameof(input));
            var group=candidate.Group;var content=group.Content!;
            group.ExecutedCommands=checked(content.Count+content.NativeExtraCommands+content.ExecutedGroupCommands);
            group.InvocationDepth=checked(content.TransparencyDepth+1);group.Invocations=checked(content.TransparencyInvocations+1);
            RequireCapacity(options.MaxContentCommandsPerPage,group.ExecutedCommands,"MaxContentCommandsPerPage",op.Name);
            RequireCapacity(options.MaxTransparencyDepth,group.InvocationDepth,"MaxTransparencyDepth",op.Name);
            RequireCapacity(options.MaxTransparencyInvocations,group.Invocations,"MaxTransparencyInvocations",op.Name);
            if(handle){Reserve(256);group.Handle=new PdfTransparencyGroup(this,group);}group.ColorFree=false;
            long encoded=0;Span<char> scratch=stackalloc char[256];
            for(var chunk=content.First;chunk is not null;chunk=chunk.Next)
            for(int i=0;i<chunk.Count;i++)
            {
                Work(256);var command=chunk.Commands[i];
                if(command.Paragraph is { } paint)
                {foreach(var fragment in ParagraphCommandFragments(paint,Work,true)){Work(fragment.Length);encoded=checked(encoded+fragment.Length);}}
                else if(command.Operator==VectorOperator.Image)encoded=checked(encoded+FormatImageCommand(command,scratch));
                else encoded=checked(encoded+FormatCommand(command,scratch));
            }
            RequireCapacity(options.MaxContentBytesPerStream,encoded,"MaxContentBytesPerStream",op.Name);
            content.Bytes=encoded;
        }
        SvgCandidate CompileNative(IReadOnlyList<SvgNativeCommand> commands,decimal[] bounds,bool gray,bool registered)
        {
            var prior=candidate;
            var created=NewGroup(bounds[0],bounds[1],bounds[2],bounds[3],gray:gray,registered:registered);
            candidate=created;
            try{ReadCommands(commands);if(!ReferenceEquals(candidate,created))throw new ArgumentException("Unbalanced SVG resource.");Finish(registered);return created;}
            finally{candidate=prior;if(!registered)op.Release(3072);}
        }
        SvgCandidate CompileVectors(decimal[] bounds,bool gray,Action<Action<VectorCommand>> body)
        {
            var prior=candidate;var created=NewGroup(bounds[0],bounds[1],bounds[2],bounds[3],gray:gray);candidate=created;
            try{body(Add);Finish();return created;}finally{candidate=prior;}
        }
        void ReadCommands(IReadOnlyList<SvgNativeCommand> commands)
        {
        if(++sourceDepth>64)throw ContentLimit("MaxPatternDepth",op.Name);
        try{
        for(int i=0;i<commands.Count;i++)
        {
            Work(32);var source=commands[i];
            PatternNumber(source.X,nameof(input));PatternNumber(source.Y,nameof(input));PatternNumber(source.X2,nameof(input));
            PatternNumber(source.Y2,nameof(input));PatternNumber(source.X3,nameof(input));PatternNumber(source.Y3,nameof(input));
            if(source.Verb==SvgNativeVerb.Text)
            {
                if(candidate.Path||source.Text is null||source.X!=decimal.Truncate(source.X))throw new ArgumentException("Invalid native SVG text.");
                var paint=textResources.Paint(source.Text,candidate.Group,checked((int)source.X));
                RequireCapacity(options.MaxGraphicsStateDepth,candidate.Depth+1L,"MaxGraphicsStateDepth",op.Name);
                candidate.Group.Content!.MaximumDepth=Math.Max(candidate.Group.Content.MaximumDepth,candidate.Depth+1);
                Add(new(VectorOperator.Paragraph,0,0,default,0,0,0,0,Paragraph:paint));continue;
            }
            if(source.Verb==SvgNativeVerb.Image)
            {
                if(candidate.Path||source.Image is null||source.X2==0||source.Y2==0)throw new ArgumentException("Invalid native SVG image.");
                RequireCapacity(options.MaxGraphicsStateDepth,candidate.Depth+1L,"MaxGraphicsStateDepth",op.Name);
                candidate.Group.Content!.MaximumDepth=Math.Max(candidate.Group.Content.MaximumDepth,candidate.Depth+1);
                Add(imageResources.Paint(source.Image,candidate.Group,source.X,source.Y,source.X2,source.Y2));continue;
            }
            if(source.Verb==SvgNativeVerb.BeginOpacityGroup)
            {
                if(candidate.Path||source.X<0||source.X>1||source.Y2<=source.Y||source.X3<=source.X2)throw new ArgumentException("Invalid SVG opacity group.",nameof(input));
                var mask=source.Mask is null?null:resources.SourceMask(source.Mask);
                candidate=NewGroup(source.Y,source.X2,source.Y2,source.X3,candidate,source.X);candidate.Mask=mask;continue;
            }
            if(source.Verb==SvgNativeVerb.EndOpacityGroup)
            {
                if(candidate.Parent is null)throw new ArgumentException("Unbalanced SVG opacity group.",nameof(input));
                Finish();var child=candidate.Group;decimal opacity=candidate.Opacity;var mask=candidate.Mask;candidate=candidate.Parent!;
                Add(new(VectorOperator.SaveState,0,0,default,0,0,0,0));
                Add(new(VectorOperator.Transparency,0,0,default,0,0,0,0,Transparency:State(opacity,opacity,mask)));
                Add(new(VectorOperator.Group,1,0,default,0,1,0,0,Group:child));
                Add(new(VectorOperator.RestoreState,0,0,default,0,0,0,0));
                var content=candidate.Group.Content!;
                content.MaximumDepth=Math.Max(content.MaximumDepth,candidate.Depth+2+(child.Content?.MaximumDepth??0));
                RequireCapacity(options.MaxGraphicsStateDepth,content.MaximumDepth,"MaxGraphicsStateDepth",op.Name);continue;
            }
            if(source.Verb is SvgNativeVerb.FillPaint or SvgNativeVerb.StrokePaint)
            {
                if(candidate.Path||source.Paint is null)throw new ArgumentException("SVG paint requires a terminated path and resource.",nameof(input));
                var paint=resources.Paint(source.Paint);
                Add(new(VectorOperator.Transparency,0,0,default,0,0,0,0,Transparency:State(source.X,source.Y,paint.Mask)));
                Add(new(source.Verb==SvgNativeVerb.FillPaint?VectorOperator.FillPattern:VectorOperator.StrokePattern,
                    0,0,default,0,0,0,0,Pattern:paint.Pattern));continue;
            }
            if(source.Verb==SvgNativeVerb.Alpha)
            {if(candidate.Path)throw new ArgumentException("SVG alpha requires a terminated path.",nameof(input));Add(new(VectorOperator.Transparency,0,0,default,0,0,0,0,Transparency:State(source.X,source.Y)));continue;}
            if(source.Verb==SvgNativeVerb.Dash)
            {
                if(candidate.Path)throw new ArgumentException("SVG dash requires a terminated path.",nameof(input));
                TransparencyState? state=null;
                for(var item=firstState;item is not null;item=item.Next)
                {
                    Work(8);if(item.SvgDash is not { } values||item.SvgDashPhase!=source.X||values.Length!=source.Dash.Length)continue;
                    bool same=true;for(int j=0;j<values.Length;j++){Work(1);if(values[j]!=source.Dash.Span[j]){same=false;break;}}
                    if(same){state=item;break;}
                }
                if(state is null)
                {
                    // Resource arrays stream independently of the fixed content buffer.
                    state=SvgDashState(source,transparencyStateCount+states+1,Work,Reserve,op);
                    states++;dashObjects++;if(lastState is null)firstState=state;else lastState.Next=state;lastState=state;
                }
                Add(new(VectorOperator.Transparency,0,0,default,0,0,0,0,Transparency:state));continue;
            }
            VectorOperator kind=source.Verb switch {
                SvgNativeVerb.Move=>VectorOperator.Move,SvgNativeVerb.Line=>VectorOperator.Line,SvgNativeVerb.Cubic=>VectorOperator.Curve,
                SvgNativeVerb.Close=>VectorOperator.Close,SvgNativeVerb.Fill=>VectorOperator.Fill,SvgNativeVerb.Stroke=>VectorOperator.Stroke,
                SvgNativeVerb.Save=>VectorOperator.SaveState,SvgNativeVerb.Restore=>VectorOperator.RestoreState,
                SvgNativeVerb.Transform=>VectorOperator.Transform,SvgNativeVerb.Clip=>VectorOperator.Clip,SvgNativeVerb.End=>VectorOperator.End,
                SvgNativeVerb.FillRgb=>VectorOperator.FillRgb,SvgNativeVerb.StrokeRgb=>VectorOperator.StrokeRgb,
                SvgNativeVerb.LineWidth=>VectorOperator.SvgWidth,SvgNativeVerb.LineCap=>VectorOperator.SvgCap,
                SvgNativeVerb.LineJoin=>VectorOperator.SvgJoin,SvgNativeVerb.MiterLimit=>VectorOperator.SvgMiter,
                _=>throw new ArgumentOutOfRangeException(nameof(input))};
            if(kind is VectorOperator.Line or VectorOperator.Curve or VectorOperator.Close&&!candidate.Path)throw new ArgumentException("SVG path requires a current point.",nameof(input));
            if(kind is VectorOperator.SaveState or VectorOperator.RestoreState or VectorOperator.Transform&&candidate.Path)throw new ArgumentException("SVG state requires a terminated path.",nameof(input));
            var current=candidate.Group.Content!;
            if(kind==VectorOperator.SaveState){candidate.Depth++;RequireCapacity(options.MaxGraphicsStateDepth,candidate.Depth,"MaxGraphicsStateDepth",op.Name);current.MaximumDepth=Math.Max(current.MaximumDepth,candidate.Depth);}
            if(kind==VectorOperator.RestoreState&&--candidate.Depth<0)throw new ArgumentException("Unbalanced SVG state.",nameof(input));
            if(kind is VectorOperator.Move or VectorOperator.Line or VectorOperator.Curve or VectorOperator.Close)candidate.Path=true;
            if(kind is VectorOperator.Fill or VectorOperator.Stroke or VectorOperator.Clip or VectorOperator.End)candidate.Path=false;
            if(source.Rule is not(PdfFillRule.Nonzero or PdfFillRule.EvenOdd))throw new ArgumentOutOfRangeException(nameof(input));
            if(kind is VectorOperator.FillRgb or VectorOperator.StrokeRgb&&(source.X<0||source.X>1||source.Y<0||source.Y>1||source.X2<0||source.X2>1))throw new ArgumentOutOfRangeException(nameof(input));
            if(kind==VectorOperator.SvgWidth&&source.X<0||kind is VectorOperator.SvgCap or VectorOperator.SvgJoin&&(source.X<0||source.X>2||source.X!=decimal.Truncate(source.X))||kind==VectorOperator.SvgMiter&&source.X<1)throw new ArgumentOutOfRangeException(nameof(input));
            Add(new(kind,source.X,source.Y,source.Rule,source.X2,source.Y2,source.X3,source.Y3));
        }
        }finally{sourceDepth--;}
        }
        ReadCommands(input);
        if(!ReferenceEquals(candidate,root))throw new ArgumentException("Unbalanced SVG opacity group.",nameof(input));
        Finish();
        int usedDevices=device|resources.DeviceMask|imageResources.DeviceMask;
        RequireCapacity(options.MaxColorSpaces,(long)nonDeviceColorSpaceCount+copiedColorSpaceCount+resources.ColorSpaces
            +System.Numerics.BitOperations.PopCount((uint)(colorDeviceMask|copiedColorDeviceMask|usedDevices)),"MaxColorSpaces",op.Name);
        int priorDashObjects=0;for(var state=transparencyStates;state is not null;state=state.Next){Work(1);if(state.SvgDash is not null)priorDashObjects++;}
        RequireCapacity(options.MaxIndirectObjects,2L+pageCount+contentPageCount+usedFontObjectCount+usedImageObjectCount+copiedObjectCount+ScaleObjectCount+transparencyGroupCount+groups+transparencyStateCount+states+dashObjects+priorDashObjects+softMaskCount+resources.Masks
            +patternCount+resources.Patterns+patternShadingCount+resources.Shadings+patternFunctionCount+resources.Functions+2L*resources.ColorSpaces+6L*textResources.NewFonts+imageResources.NewObjects,"MaxIndirectObjects",op.Name);
        Reserve(96);DrawingSurface[] stagedRoots=[root.Group];
        TraverseAuthoredPatterns(null,null,Work,op.Name,stagedDefinitionCount:(long)groups+resources.Masks+resources.Patterns+resources.Shadings+resources.Functions,stagedRoots:stagedRoots);
        Array.Clear(stagedRoots);op.Release(96);resources.DropSourceCache();
        constructResult(root.Group.Handle!,resources.MaximumMaskCoefficientError,resources.MaximumMaskTransferParameterError);check();Work(1);op.Commit();
        lastGroup!.Next=transparencyGroups;transparencyGroups=firstGroup;transparencyGroupCount+=groups;
        if(lastState is not null){lastState.Next=transparencyStates;transparencyStates=firstState;transparencyStateCount+=states;}
        resources.Publish();textResources.Publish();imageResources.Publish();colorDeviceMask|=usedDevices;
        static decimal SvgBound(double value)
        {
            if(!double.IsFinite(value)||value< -1000000||value>1000000)throw new ArgumentOutOfRangeException(nameof(paintBounds));
            decimal result=(decimal)value;PatternNumber(result,nameof(paintBounds));return result;
        }
    }

    internal void AppendSvgNative(object identity,PdfTransparencyGroup group,decimal scale,decimal x,decimal y,CancellationToken token)
        =>AppendTransparencyGroup(identity,group,scale,0,0,scale,x,y,token);
}
