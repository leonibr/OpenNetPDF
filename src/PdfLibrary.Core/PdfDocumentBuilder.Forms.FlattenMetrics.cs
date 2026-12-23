namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct FormFlattenMetricState(CopiedPdfValue? Fill,CopiedPdfValue? Stroke,
        CopiedPdfValue? FillResources,CopiedPdfValue? StrokeResources,bool FillPattern,bool StrokePattern,int TextMode);
    private readonly record struct FormFlattenMetricCall(CopiedPdfValue Target,CopiedPdfValue Resources,
        FormFlattenMetricState State,bool Pattern,bool Mask);
    private sealed class FormFlattenMetricFrame : IDisposable
    {
        internal required object Identity;
        internal required CopiedPdfValue Resources;
        internal required ContentInventoryContext Context;
        internal ContentInventoryTokens? Tokens;
        internal byte[]? Program;
        internal FormFlattenMetricState State;
        internal readonly List<FormFlattenMetricState> Graphics=[];
        internal readonly List<CopiedPdfValue> Operands=[];
        internal readonly List<FormFlattenMetricCall> Pending=[];
        internal int BaseDepth,ResourceDepth,PatternDepth,TransparencyDepth,Compatibility,Marked;
        internal bool Inside;
        public void Dispose()
        {
            try{Tokens?.Dispose();}finally
            {
                Tokens=null;long bytes=Program is null?0:ImportArrayStorage(Program.Length,1);Program=null;
                Graphics.Clear();Operands.Clear();Pending.Clear();Identity=null!;Resources=null!;
                if(bytes!=0)Context.Storage(-bytes);
            }
        }
    }

    // Counts the already-admitted executable content grammar, not arbitrary
    // object reachability. Repeated calls replay their programs independently.
    // Images, shading/function samples and font programs contain no PDF content
    // operators. A paragraph recipe patches only CID digits in the same stream.
    private (long Commands,int Depth,int Forms,long Patterns,long Transparency) MeasureFormFlattenExecution(FormAppearanceCandidate c,Page page,
        CopiedPdfObject appearance,Func<CopiedPdfObject,CopiedPdfValue> value,CancellationToken token,
        Action<CopiedPdfValue,string,byte[]>? resourceUse=null,Action<CopiedPdfValue>? scopeUse=null,
        Action<CopiedPdfValue,CopiedPdfValue>? selectedUse=null,CopiedPdfValue? rootContents=null,CopiedPdfValue? rootResources=null,
        Action<long>? decodedBytes=null,long? programByteLimit=null,Action<int>? executionDepth=null,Action<long>? encodedBytes=null)
    {
        using var borrowed=PatternOperation.Borrow(this,c.Operation.Name,c.Work,c.Reserve,c.Release,c.Operation.Check);
        using var context=new ContentInventoryContext(this,borrowed,page,token);
        context.DecodedBytes=decodedBytes;context.ProgramByteLimit=programByteLimit;context.EncodedBytes=encodedBytes;
        context.Storage(256);var frames=new List<FormFlattenMetricFrame>();int maximum=0,invocations=0;
        long patternInvocations=0,transparencyInvocations=0;
        try
        {
            context.Storage(128);
            if(rootContents is null)Push(new(CopiedPdfKind.Reference,target:appearance),rootResources??EmptyResources(),default,false,false);
            else
            {
                var scope=rootResources??EmptyResources();scopeUse?.Invoke(scope);
                executionDepth?.Invoke(1);
                context.Storage(512);context.Grow(frames,1);
                var first=new FormFlattenMetricFrame{Identity=rootContents,Resources=scope,Context=context};frames.Add(first);
                first.Program=ReadContentInventoryProgram(context,rootContents);first.Tokens=new(context,first.Program);
            }
            while(frames.Count!=0)
            {
                c.Operation.Check();token.ThrowIfCancellationRequested();var frame=frames[^1];
                if(frame.Pending.Count!=0)
                {
                    var next=frame.Pending[^1];frame.Pending.RemoveAt(frame.Pending.Count-1);
                    Push(next.Target,next.Resources,next.State,next.Pattern,next.Mask);continue;
                }
                if(frame.Tokens is null){Pop();continue;}
                var item=frame.Tokens.Next();context.Work();
                if(item.Text.Length==0)
                {
                    if(frame.Operands.Count!=0||frame.Graphics.Count!=0||frame.Inside||frame.Marked!=0||frame.Compatibility!=0)throw c.Malformed();
                    Pop();continue;
                }
                if(frame.Tokens.IsValue(item))
                {context.Grow(frame.Operands,frame.Operands.Count+1);frame.Operands.Add(frame.Tokens.Read(item));continue;}
                context.Command();string op=item.Text;
                switch(op)
                {
                    case "q":
                        Arity(0);context.Grow(frame.Graphics,frame.Graphics.Count+1);frame.Graphics.Add(frame.State);
                        Depth((long)frame.BaseDepth+frame.Graphics.Count);break;
                    case "Q":
                        Arity(0);if(frame.Graphics.Count==0)throw c.Malformed();frame.State=frame.Graphics[^1];frame.Graphics.RemoveAt(frame.Graphics.Count-1);break;
                    case "BT":Arity(0);if(frame.Inside)throw c.Malformed();frame.Inside=true;break;
                    case "ET":Arity(0);if(!frame.Inside)throw c.Malformed();frame.Inside=false;break;
                    case "Tr":
                        Arity(1);var mode=Resolve(frame.Operands[0]);if(mode.Kind!=CopiedPdfKind.Number||mode.Integer is <0 or >7||mode.Integer is null)throw c.Malformed();
                        frame.State=frame.State with{TextMode=(int)mode.Integer.Value};break;
                    case "Do":
                    {
                        Arity(1);if(frame.Inside)throw c.Malformed();var target=Resource(frame.Resources,"XObject",Name());
                        if(target.Kind!=CopiedPdfKind.Reference||target.Target is not { } child)throw c.Malformed();
                        if(child.StreamKind==CopiedPdfStreamKind.Image||child.ContentEditImage is not null){if(resourceUse is not null)Paint(true,false);break;}
                        Queue(target,frame.Resources,frame.State,false,false);break;
                    }
                    case "gs":
                        Arity(1);Mask(Resource(frame.Resources,"ExtGState",Name()),frame);break;
                    case "CS":case "cs":
                    {
                        Arity(1);byte[] name=Name();bool pattern=Same(name,"Pattern");
                        if(!pattern&&!Same(name,"DeviceGray")&&!Same(name,"DeviceRGB")&&!Same(name,"DeviceCMYK"))
                        {
                            var space=Resolve(Resource(frame.Resources,"ColorSpace",name));
                            pattern=space.Kind==CopiedPdfKind.Name&&Same(space.Bytes,"Pattern")
                                ||space.Kind==CopiedPdfKind.Array&&space.Items.Length!=0&&Resolve(space.Items[0]) is {Kind:CopiedPdfKind.Name} first&&Same(first.Bytes,"Pattern");
                        }
                        frame.State=op=="CS"?frame.State with{StrokePattern=pattern,Stroke=null,StrokeResources=null}
                            :frame.State with{FillPattern=pattern,Fill=null,FillResources=null};break;
                    }
                    case "G":case "RG":case "K":frame.State=frame.State with{StrokePattern=false,Stroke=null,StrokeResources=null};break;
                    case "g":case "rg":case "k":frame.State=frame.State with{FillPattern=false,Fill=null,FillResources=null};break;
                    case "SC":case "SCN":case "sc":case "scn":
                    {
                        bool stroke=op is "SC" or "SCN",pattern=stroke?frame.State.StrokePattern:frame.State.FillPattern;
                        // A named final operand is a pattern resource use even
                        // when a separately replayed Form inherited its color
                        // space from a caller. The observer must not infer
                        // non-use from that independent replay's initial state.
                        if(resourceUse is not null&&frame.Operands.Count!=0&&Resolve(frame.Operands[^1]).Kind==CopiedPdfKind.Name)
                        {pattern=true;frame.State=stroke?frame.State with{StrokePattern=true}:frame.State with{FillPattern=true};}
                        if(pattern)
                        {
                            if(frame.Operands.Count==0||Resolve(frame.Operands[^1]) is not {Kind:CopiedPdfKind.Name} selected)throw c.Malformed();
                            var resource=Resource(frame.Resources,"Pattern",selected.Bytes);
                            frame.State=stroke?frame.State with{Stroke=resource,StrokeResources=frame.Resources}:frame.State with{Fill=resource,FillResources=frame.Resources};
                        }
                        break;
                    }
                    case "sh":Arity(1);_ =Resource(frame.Resources,"Shading",Name());PatternInvocation();break;
                    case "BDC":
                        if(resourceUse is not null&&frame.Operands.Count==2&&Resolve(frame.Operands[1]) is {Kind:CopiedPdfKind.Name} property)
                            _=Resource(frame.Resources,"Properties",property.Bytes);
                        frame.Marked=checked(frame.Marked+1);break;
                    case "BMC":frame.Marked=checked(frame.Marked+1);break;
                    case "EMC":if(frame.Marked==0)throw c.Malformed();frame.Marked--;break;
                    case "BX":if(resourceUse is not null)throw c.Unsupported();frame.Compatibility=checked(frame.Compatibility+1);break;
                    case "EX":if(frame.Compatibility==0)throw c.Malformed();frame.Compatibility--;break;
                    case "S":case "s":Paint(false,true);break;
                    case "f":case "F":case "f*":Paint(true,false);break;
                    case "B":case "B*":case "b":case "b*":Paint(true,true);break;
                    case "Tj":case "TJ":case "'":case "\"":
                        Paint(frame.State.TextMode is 0 or 2 or 4 or 6,frame.State.TextMode is 1 or 2 or 5 or 6);break;
                    case "cm":case "w":case "J":case "j":case "M":case "d":case "ri":case "i":
                    case "m":case "l":case "c":case "v":case "y":case "h":case "re":case "n":case "W":case "W*":
                    case "Tf":if(resourceUse is not null){Arity(2);_=Resource(frame.Resources,"Font",Name());}break;
                    case "DP":
                        if(resourceUse is not null&&frame.Operands.Count==2&&Resolve(frame.Operands[1]) is {Kind:CopiedPdfKind.Name} pointProperty)
                            _=Resource(frame.Resources,"Properties",pointProperty.Bytes);
                        break;
                    case "Tc":case "Tw":case "Tz":case "TL":case "Ts":case "Td":case "TD":case "Tm":case "T*":case "MP":break;
                    default:if(frame.Compatibility==0)throw c.Unsupported();break;
                }
                frame.Operands.Clear();

                void Arity(int count){if(frame.Operands.Count!=count)throw c.Malformed();}
                byte[] Name(){var name=Resolve(frame.Operands[0]);return name.Kind==CopiedPdfKind.Name?name.Bytes:throw c.Malformed();}
                void Queue(CopiedPdfValue target,CopiedPdfValue resources,FormFlattenMetricState state,bool pattern,bool mask)
                {context.Grow(frame.Pending,frame.Pending.Count+1);frame.Pending.Add(new(target,resources,state,pattern,mask));}
                void Paint(bool fill,bool stroke)
                {
                    if(fill&&frame.State.FillPattern)
                        Queue(frame.State.Fill??throw c.Malformed(),frame.State.FillResources??frame.Resources,default,true,false);
                    if(stroke&&frame.State.StrokePattern)
                        Queue(frame.State.Stroke??throw c.Malformed(),frame.State.StrokeResources??frame.Resources,default,true,false);
                }
            }
            return(context.Commands,maximum,invocations,patternInvocations,transparencyInvocations);
        }
        catch(PdfException error)when(error.FeatureId=="PDF-024")
        {
            var translated=new PdfException(error.Code,c.Operation.Name,error.LimitName,"PDF-041");
            if(error.Data.Contains("PdfLibrary.CleanupFailed"))translated.Data["PdfLibrary.CleanupFailed"]=true;throw translated;
        }
        finally{foreach(var frame in frames)frame.Dispose();frames.Clear();}

        void Push(CopiedPdfValue raw,CopiedPdfValue inherited,FormFlattenMetricState state,bool pattern,bool mask)
        {
            context.Work();var parent=frames.Count==0?null:frames[^1];
            executionDepth?.Invoke(frames.Count+1);
            object identity=(object?)raw.Target??raw;foreach(var active in frames){context.Work();if(ReferenceEquals(active.Identity,identity))throw c.Malformed();}
            RequireCapacity(options.MaxContentEditFormDepth,frames.Count+1L,"MaxContentEditFormDepth",c.Operation.Name);
            RequireCapacity(options.MaxContentEditInvocations,++invocations,"MaxContentEditInvocations",c.Operation.Name);
            var dictionary=Resolve(raw);if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
            // Resource-role accounting matches the existing native graph: a
            // soft mask contributes its state/group edge pair, other calls one.
            int resourceDepth=checked((parent?.ResourceDepth??0)+(mask?2:1));
            int patternDepth=pattern||parent is not null&&parent.PatternDepth>0?resourceDepth:0;
            if(pattern)PatternInvocation();
            RequireCapacity(options.MaxPatternDepth,patternDepth,"MaxPatternDepth",c.Operation.Name);
            int transparencyDepth=parent?.TransparencyDepth??0;
            bool group=Field(dictionary,"Group") is { } groupValue&&Resolve(groupValue).Kind!=CopiedPdfKind.Null;
            if(mask&&!group)throw c.Malformed();
            if(group)
            {
                transparencyDepth=checked(transparencyDepth+1);transparencyInvocations++;
                RequireCapacity(options.MaxTransparencyDepth,transparencyDepth,"MaxTransparencyDepth",c.Operation.Name);
                RequireCapacity(options.MaxTransparencyInvocations,transparencyInvocations,"MaxTransparencyInvocations",c.Operation.Name);
            }
            bool shadingPattern=false;
            if(pattern)
            {
                var type=Field(dictionary,"PatternType");if(type is null)throw c.Malformed();
                var number=Resolve(type);if(number.Kind!=CopiedPdfKind.Number||number.Integer is not(1 or 2))throw c.Malformed();
                shadingPattern=number.Integer==2;
            }
            var resources=Field(dictionary,"Resources");var scope=resources is null?inherited:Resolve(resources);
            if(scope.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
            scopeUse?.Invoke(scope);selectedUse?.Invoke(scope,dictionary);
            context.Storage(512);var next=new FormFlattenMetricFrame{Identity=identity,Resources=scope,Context=context,State=state,
                BaseDepth=parent is null?0:checked(parent.BaseDepth+parent.Graphics.Count),ResourceDepth=resourceDepth,PatternDepth=patternDepth,TransparencyDepth=transparencyDepth};
            context.Grow(frames,frames.Count+1);frames.Add(next);
            if(shadingPattern)
            {
                if(Field(dictionary,"ExtGState") is { } gs)Mask(gs,next);return;
            }
            if(raw.Kind!=CopiedPdfKind.Reference||raw.Target is not {Stream:not null} stream)throw c.Malformed();
            if(!pattern&&stream.StreamKind is not(CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance))throw c.Unsupported();
            // Decoder consumes staged dictionaries too; the original stream and
            // shared resources remain untouched. Pattern streams use this same
            // admitted content decoder through a typed non-publishing view.
            context.Storage(256);var view=new CopiedPdfObject(-1,CopiedPdfStreamKind.Form){Value=dictionary,Stream=stream.Stream};
            try{next.Program=DecodeContentInventoryStream(context,view);next.Tokens=new(context,next.Program);}
            finally{view.Value=null!;view.Stream=null;context.Storage(-256);}
        }
        void Pop(){var last=frames[^1];frames.RemoveAt(frames.Count-1);last.Dispose();}
        void Mask(CopiedPdfValue raw,FormFlattenMetricFrame frame)
        {
            var gs=Resolve(raw);if(gs.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
            var mask=Field(gs,"SMask");if(mask is null)return;mask=Resolve(mask);
            if(mask.Kind==CopiedPdfKind.Null||mask.Kind==CopiedPdfKind.Name&&Same(mask.Bytes,"None"))return;
            if(mask.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
            var group=Field(mask,"G")??throw c.Malformed();context.Grow(frame.Pending,frame.Pending.Count+1);
            frame.Pending.Add(new(group,frame.Resources,frame.State,false,true));
        }
        void PatternInvocation()
        {context.Work();RequireCapacity(options.MaxPatternInvocations,++patternInvocations,"MaxPatternInvocations",c.Operation.Name);}
        void Depth(long depth)
        {RequireCapacity(options.MaxGraphicsStateDepth,depth,"MaxGraphicsStateDepth",c.Operation.Name);maximum=Math.Max(maximum,(int)depth);}
        CopiedPdfValue EmptyResources(){context.Storage(128);return new(CopiedPdfKind.Dictionary);}
        CopiedPdfValue Resolve(CopiedPdfValue raw)
        {
            int depth=0;while(raw.Kind==CopiedPdfKind.Reference)
            {context.Work();if(++depth>options.MaxContentEditFormDepth)throw ContentLimit("MaxContentEditFormDepth",c.Operation.Name);raw=raw.Target is { } obj?value(obj):throw c.Malformed();}
            return raw;
        }
        CopiedPdfValue? Field(CopiedPdfValue dictionary,string name)
        {
            dictionary=Resolve(dictionary);if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
            foreach(var entry in dictionary.Entries){context.Work();if(Same(entry.Name,name))return entry.Value;}return null;
        }
        CopiedPdfValue Resource(CopiedPdfValue resources,string family,byte[] name)
        {
            resourceUse?.Invoke(resources,family,name);
            var map=Field(resources,family)??throw c.Malformed();map=Resolve(map);if(map.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
            foreach(var entry in map.Entries){context.Work(entry.Name.Length+name.Length+1L);if(entry.Name.AsSpan().SequenceEqual(name)){selectedUse?.Invoke(resources,entry.Value);return entry.Value;}}throw c.Malformed();
        }
        bool Same(byte[] bytes,string name)
        {context.Work(bytes.Length+name.Length);if(bytes.Length!=name.Length)return false;for(int i=0;i<bytes.Length;i++)if(bytes[i]!=name[i])return false;return true;}
    }
}
