namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record StructureRenderingPages(Page[] Pages,bool Nonordinary,bool Overlap);
    private struct StructureRenderingFrame
    {
        internal DrawingSurface? Surface;
        internal CommandChunk? Chunk;
        internal int Next,MarkedDepth,InitialMarkedDepth,Phase;
        internal bool Nonordinary;
    }
    private struct StructureRenderingValueFrame
    {
        internal CopiedPdfValue? Value;
        internal int Next;
    }

    // Authored-handle association only. Imported native associations have their
    // own admitted occurrence witnesses; this walk does not infer Do operators
    // from opaque copied streams or confer native identity on authored handles.
    private StructureRenderingPages CollectStructureRenderingPages(object target,PatternOperation operation)
    {
        operation.Charge(1);
        if(target is not PdfImage&&target is not GroupRecording{Handle:not null})
            throw new ArgumentException("A registered image or completed transparency group is required.",nameof(target));
        if(target is PdfImage image&&!ReferenceEquals(image.Owner,this))
            throw new ArgumentException("Image belongs to a different builder.",nameof(target));

        long maximumFrames=checked(2L+transparencyGroupCount+patternCount);
        if(maximumFrames>Array.MaxLength)throw ContentLimit("MaxAccountedStorageBytes",operation.Name);
        int frameCapacity=(int)maximumFrames;long scratchStorage=0;
        Scratch(checked(256L+ImportArrayStorage(frameCapacity,64)+ImportArrayStorage(pageCount,IntPtr.Size)
            +ImportArrayStorage(CopiedEmitFrameCapacity,24)));
        // Fund allocation clearing and final reference cleanup before entering
        // traversal. Cleanup needs no cancellation-sensitive work callbacks.
        operation.Charge(checked(2L*frameCapacity+2L*pageCount+2L*CopiedEmitFrameCapacity));
        var frames=new StructureRenderingFrame[frameCapacity];
        var found=new Page[pageCount];var valueFrames=new StructureRenderingValueFrame[CopiedEmitFrameCapacity];
        var copied=new List<CopiedPdfObject>();
        int foundCount=0,depth=0,processed=0;bool nonordinary=false,overlap=false,pageFound=false;
        try
        {
            // A completed resource definition remains a possible nonordinary
            // consumer even before page painting. Do not ignore such aliases.
            for(var pattern=patterns;pattern is not null;pattern=pattern.Next)
            {operation.Charge(1);if(pattern.Handle is not null)Walk(pattern,true);}
            for(var mask=softMasks;mask is not null;mask=mask.Next)
            {operation.Charge(1);Walk(mask.Group,true);}
            // ShadingDefinition contains functions and numeric/color data only;
            // its enclosing PatternDefinition.Override owns any soft-mask edge.
            for(int p=0;p<pageCount;p++)
            {
                operation.Charge(1);var page=pages[p];pageFound=false;Walk(page,false);
                if(pageFound)found[foundCount++]=page;
                if(page.Copied is { } native){Visit(native.Resources);Visit(native.Contents);}
                foreach(var slot in page.AnnotationOrder)
                {
                    operation.Charge(1);
                    if(slot.Annotation is { } annotation)Appearance(annotation.Native.FormOutputValue??annotation.Native.Value);
                    else if(slot.Widget is { } widget)Appearance(widget.FormOutputValue??widget.Value);
                    else if(slot.Link?.Native is { } link)Appearance(link);
                }
                // Widgets and navigation links may predate the complete Annots
                // projection. Consult their actual owner roots as well.
                if(formLifecycle is { } lifecycle)
                    foreach(var part in lifecycle.Parts)foreach(var widget in part.Widgets)
                    {operation.Charge(1);if(ReferenceEquals(widget.Page,page))Appearance(widget.Native.FormOutputValue??widget.Native.Value);}
                if(NavigationLinksFor(page,operation.Charge) is { } links)
                    foreach(var link in links.Links){operation.Charge(1);if(link.Native is { } raw)Appearance(raw);}
                for(var stamp=page.Stamps;stamp is not null;stamp=stamp.Next)
                {operation.Charge(1);if(stamp.FlattenPaint is { } paint)Visit(paint.AppearanceReference);}
            }
            operation.Reserve(checked(128L+ImportArrayStorage(foundCount,IntPtr.Size)));
            operation.Charge(foundCount);var result=new Page[foundCount];
            for(int i=0;i<result.Length;i++){operation.Charge(1);result[i]=found[i];}
            operation.Check();return new(result,nonordinary,overlap);
        }
        finally
        {
            Array.Clear(frames);Array.Clear(found);Array.Clear(valueFrames);copied.Clear();
            operation.Release(scratchStorage);
        }

        void Scratch(long bytes){operation.Reserve(bytes);scratchStorage=checked(scratchStorage+bytes);}
        void Walk(DrawingSurface surface,bool exceptional)
        {
            Push(surface,0,exceptional);
            while(depth!=0)
            {
                operation.Charge(1);int index=depth-1;var frame=frames[index];
                if(frame.Surface is PatternDefinition pattern&&frame.Phase==0)
                {
                    frame.Phase=1;
                    frames[index]=frame;
                    if(pattern.Override?.Mask is { } mask){Push(mask.Group,frame.MarkedDepth,true);continue;}
                    // Pattern.Shading has no image/group resource edges.
                }
                if(frame.Chunk is not { } chunk)
                {
                    if(frame.Surface is not Page&&frame.MarkedDepth!=frame.InitialMarkedDepth)
                        throw new InvalidOperationException("A completed rendering resource has unbalanced structure markers.");
                    frames[--depth]=default;continue;
                }
                if(frame.Next==chunk.Count)
                {frame.Chunk=chunk.Next;frame.Next=0;frames[index]=frame;continue;}
                var command=chunk.Commands[frame.Next++];
                if(command.Operator is VectorOperator.StructureBegin or VectorOperator.ArtifactBegin)frame.MarkedDepth=checked(frame.MarkedDepth+1);
                else if(command.Operator is VectorOperator.StructureEnd or VectorOperator.ArtifactEnd)
                {
                    if(frame.MarkedDepth<=frame.InitialMarkedDepth)
                        throw new InvalidOperationException("A rendering resource crosses a structure boundary.");
                    frame.MarkedDepth--;
                }
                frames[index]=frame;
                // ImageState is a removed image's retained q/cm/Q placement;
                // it executes no image and cannot establish an object witness.
                if(command.Operator==VectorOperator.Image&&ReferenceEquals(command.Image?.Image,target))
                    Hit(frame.MarkedDepth,frame.Nonordinary);
                if(command.Operator==VectorOperator.Group)
                {
                    var group=command.Group??throw new InvalidOperationException("An authored group call is unbound.");
                    Push(group,frame.MarkedDepth,frame.Nonordinary);
                }
                else if(command.Operator is VectorOperator.FillPattern or VectorOperator.StrokePattern)
                {
                    if(command.Pattern is { } child)Push(child,frame.MarkedDepth,true);
                }
                else if(command.Operator==VectorOperator.Transparency&&command.Transparency?.Mask is { } selected)
                    Push(selected.Group,frame.MarkedDepth,true);
            }
        }
        void Push(DrawingSurface surface,int markedDepth,bool exceptional)
        {
            operation.Charge(1);
            if(surface is GroupRecording group&&group.Handle is null)
                throw new InvalidOperationException("A rendering dependency is not a completed group.");
            for(int i=0;i<depth;i++)
            {operation.Charge(1);if(ReferenceEquals(frames[i].Surface,surface))throw new InvalidOperationException("A rendering dependency cycle is not supported.");}
            if(depth==frames.Length)throw new InvalidOperationException("Rendering dependency depth exceeds its owned graph.");
            if(ReferenceEquals(surface,target))Hit(markedDepth,exceptional);
            frames[depth++]=new(){Surface=surface,Chunk=surface.Content?.First,MarkedDepth=markedDepth,
                InitialMarkedDepth=markedDepth,Nonordinary=exceptional};
        }
        void Hit(int markedDepth,bool exceptional)
        {operation.Charge(1);if(exceptional)nonordinary=true;else pageFound=true;if(markedDepth!=0)overlap=true;}

        void Appearance(CopiedPdfValue dictionary)
        {
            // Only AP is a rendering resource edge. Never follow annotation
            // Parent/P/Pg/IRT or hierarchy K backlinks as a resource closure.
            int followed=0;
            while(dictionary.Kind==CopiedPdfKind.Reference)
            {
                operation.Charge(1);if(++followed>CopiedEmitFrameCapacity)throw new InvalidOperationException("Annotation reference depth exceeds its owned profile.");
                dictionary=dictionary.Target?.Value??throw new InvalidOperationException("Unbound annotation reference.");
            }
            if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw new InvalidOperationException("An owned annotation is not a dictionary.");
            foreach(var entry in dictionary.Entries)
            {operation.Charge(1);if(entry.Name.AsSpan().SequenceEqual("AP"u8))Visit(entry.Value);}
        }
        void Visit(CopiedPdfValue root)
        {
            Direct(root);
            while(processed<copied.Count)
            {operation.Charge(1);var next=copied[processed++];Direct(next.Value);}
        }
        void Direct(CopiedPdfValue root)
        {
            int valueDepth=1;valueFrames[0]=new(){Value=root};
            try
            {
                while(valueDepth!=0)
                {
                    operation.Charge(1);ref var frame=ref valueFrames[valueDepth-1];var value=frame.Value!;
                    if(frame.Next==0&&value.Kind==CopiedPdfKind.Reference)
                    {
                        var obj=value.Target??throw new InvalidOperationException("A copied rendering reference is unbound.");
                        bool known=false;foreach(var old in copied){operation.Charge(1);if(ReferenceEquals(obj,old)){known=true;break;}}
                        if(!known)
                        {
                            if(copied.Count==copied.Capacity)
                            {
                                long capacity=Math.Max(4L,2L*copied.Capacity);
                                if(capacity>Array.MaxLength)throw ContentLimit("MaxAccountedStorageBytes",operation.Name);
                                Scratch(ImportArrayStorage((int)capacity,IntPtr.Size));operation.Charge(2L*capacity);copied.Capacity=(int)capacity;
                            }
                            copied.Add(obj);if(ReferenceEquals(obj.ContentEditImage,target))nonordinary=true;
                        }
                    }
                    CopiedPdfValue? child=value.Kind switch
                    {
                        CopiedPdfKind.Array=>frame.Next<value.Items.Length?value.Items[frame.Next++]:null,
                        CopiedPdfKind.Dictionary=>frame.Next<value.Entries.Length?value.Entries[frame.Next++].Value:null,_=>null
                    };
                    if(child is null){valueFrames[--valueDepth]=default;continue;}
                    if(valueDepth==valueFrames.Length)throw new InvalidOperationException("Copied rendering direct depth exceeds its admitted profile.");
                    valueFrames[valueDepth++]=new(){Value=child};
                }
            }
            finally{if(valueDepth!=0)Array.Clear(valueFrames,0,valueDepth);}
        }
    }
}
