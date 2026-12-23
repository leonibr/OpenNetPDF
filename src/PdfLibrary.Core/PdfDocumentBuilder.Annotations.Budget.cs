namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void MeasureAnnotationCandidate(AnnotationCandidate c, Page? replacedPage = null, AnnotationSlot[]? replacement = null,
        CopiedPdfObject? replacedObject = null, CopiedPdfValue? replacementValue = null,
        Page[]? candidatePages = null, (Page Page, AnnotationSlot[] Slots)[]? imported = null, CancellationToken token = default,
        Func<CopiedPdfObject, CopiedPdfValue>? valueResolver = null, Func<Page,long>? commandBaseline = null, Func<NavigationLink,CopiedPdfValue?>? linkResolver = null)
    {
        // Count the final retained graph, including inactive appearance states.
        // One resource payload is counted once; every incoming edge consumes work.
        c.Nodes = c.TextBytes = c.Points = c.AppearanceBytes = 0;
        c.Reserve(128); var seen = new HashSet<CopiedPdfObject>();
        var frames = c.Array<RemovalFrame>((int)Math.Min(CopiedEmitFrameCapacity, (long)options.MaxAnnotationDepth + 1), 16);
        int pagesCount = candidatePages?.Length ?? pageCount;
        for (int p = 0; p < pagesCount; p++)
        {
            c.Work(); var page = candidatePages is null ? pages[p] : candidatePages[p];
            AnnotationSlot[]? slots = ReferenceEquals(page, replacedPage) ? replacement : null;
            if (slots is null && imported is not null) foreach (var binding in imported) { c.Work(); if (ReferenceEquals(binding.Page, page)) slots = binding.Slots; }
            slots ??= CurrentAnnotationSlots(c, page);
            RequireCapacity(options.MaxAnnotationsPerPage, slots.Length, "MaxAnnotationsPerPage", c.Operation.Name);
            long pageCommands = commandBaseline is null?PageCommandCount(page):commandBaseline(page); int pageDepth = page.Content?.MaximumDepth ?? page.Copied?.MaximumGraphicsStateDepth ?? 0;
            foreach (var slot in slots)
            {
                c.Node(); c.Point(4);
                if (slot.Annotation is { } owned)
                {
                    Metadata(owned.Info); Visit(owned.Reference);
                    var ap = FormEntry(Value(owned.Native), "AP");
                    if (ap is not null) ApExecution(ap, 0);
                }
                else if (slot.Widget is { } widget) { c.Reserve(128); Visit(new(CopiedPdfKind.Reference, target: widget)); if (slot.Source is { } info) Metadata(info); if (FormEntry(Value(widget), "AP") is { } ap) ApExecution(ap, 0); }
                else if (slot.Link is { } link) { Text(link.Contents); if (slot.Source is { } info) Metadata(info); if ((linkResolver is null?link.Native:linkResolver(link)) is { } native) { Visit(native); if (FormEntry(native.Target?.Value ?? native, "AP") is { } ap) ApExecution(ap, 0); } }
            }
            RequireCapacity(options.MaxContentCommandsPerPage, pageCommands, "MaxContentCommandsPerPage", c.Operation.Name);
            RequireCapacity(options.MaxGraphicsStateDepth, pageDepth, "MaxGraphicsStateDepth", c.Operation.Name);

            void ApExecution(CopiedPdfValue value, int depth)
            {
                c.Work(); if (depth > options.MaxAnnotationDepth) throw ContentLimit("MaxAnnotationDepth", c.Operation.Name);
                if (value.Kind == CopiedPdfKind.Reference)
                {
                    if (value.Target is not { } target) throw new InvalidOperationException();
                    if (target.StreamKind is not (CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.Form)) { ApExecution(Value(target), depth + 1); return; }
                    if (target.AnnotationCommands != 0) { pageCommands = checked(pageCommands + target.AnnotationCommands); pageDepth = Math.Max(pageDepth, target.AnnotationDepth); }
                    else
                    {
                        using var borrowed = PatternOperation.Borrow(this, c.Operation.Name, c.Work, c.Reserve, c.Release, c.Operation.Check);
                        var metric = new FormAppearanceCandidate(this, borrowed);
                        try { var actual = MeasureFormFlattenExecution(metric, page, target, Value, token); pageCommands = checked(pageCommands + actual.Commands); pageDepth = Math.Max(pageDepth, actual.Depth); }
                        catch (PdfException e) when (e.FeatureId == "PDF-041" && e.Code is "MalformedInput" or "UnsupportedFeature") { throw new PdfException(e.Code, c.Operation.Name, featureId: "PDF-043", sourceOffset: e.SourceOffset); }
                    }
                    return;
                }
                foreach (var entry in value.Entries) { c.Work(); ApExecution(entry.Value, depth + 1); }
            }
        }
        void Metadata(PdfAnnotationInfo info)
        {
            Text(info.Name); Text(info.Contents); Text(info.ModifiedDate); Text(info.OptionalContentId);
            if(info.BorderStyle?.DashPattern is { } borderDash)c.Point(borderDash.Count);
            if(info.LegacyBorder?.DashPattern is { } legacyDash)c.Point(legacyDash.Count);
            if (info is PdfTextAnnotationInfo text) { Text(text.Author); Text(text.Subject); Text(text.CreationDate); Text(text.RichTextXml); Text(text.DefaultStyle); Text(text.IconName); Text(text.ReplyType); Text(text.State); Text(text.StateModel); Text(text.Intent); }
            if (info is PdfLinkAnnotationInfo link) c.Point(4L * link.Quads.Count);
            if(info is PdfHighlightAnnotationInfo highlight)
            {Text(highlight.Author);Text(highlight.Subject);Text(highlight.CreationDate);Text(highlight.RichTextXml);Text(highlight.DefaultStyle);Text(highlight.ReplyType);Text(highlight.Intent);c.Point(4L*highlight.Quads.Count);}
            if(info is PdfUnderlineAnnotationInfo line)
            {Text(line.Author);Text(line.Subject);Text(line.CreationDate);Text(line.RichTextXml);Text(line.DefaultStyle);Text(line.ReplyType);Text(line.Intent);c.Point(4L*line.Quads.Count);}
            if(info is PdfStrikeOutAnnotationInfo strike)
            {Text(strike.Author);Text(strike.Subject);Text(strike.CreationDate);Text(strike.RichTextXml);Text(strike.DefaultStyle);Text(strike.ReplyType);Text(strike.Intent);c.Point(4L*strike.Quads.Count);}
            if(info is PdfSquigglyAnnotationInfo squiggly)
            {Text(squiggly.Author);Text(squiggly.Subject);Text(squiggly.CreationDate);Text(squiggly.RichTextXml);Text(squiggly.DefaultStyle);Text(squiggly.ReplyType);Text(squiggly.Intent);c.Point(4L*squiggly.Quads.Count);}
            if(info is PdfStampAnnotationInfo stamp)
            {Text(stamp.Author);Text(stamp.Subject);Text(stamp.CreationDate);Text(stamp.RichTextXml);Text(stamp.DefaultStyle);Text(stamp.ReplyType);Text(stamp.Intent);Text(stamp.StampName);}
            if(info is PdfPolygonAnnotationInfo polygon)
            {Text(polygon.Author);Text(polygon.Subject);Text(polygon.CreationDate);Text(polygon.RichTextXml);Text(polygon.DefaultStyle);Text(polygon.ReplyType);Text(polygon.Intent);Text(polygon.StartEndingName);Text(polygon.EndEndingName);Text(polygon.BorderEffectStyle);c.Point(polygon.Vertices.Count);}
            if(info is PdfPolyLineAnnotationInfo polyline)
            {Text(polyline.Author);Text(polyline.Subject);Text(polyline.CreationDate);Text(polyline.RichTextXml);Text(polyline.DefaultStyle);Text(polyline.ReplyType);Text(polyline.Intent);Text(polyline.StartEndingName);Text(polyline.EndEndingName);Text(polyline.BorderEffectStyle);c.Point(polyline.Vertices.Count);}
            if(info is PdfCircleAnnotationInfo circle)
            {Text(circle.Author);Text(circle.Subject);Text(circle.CreationDate);Text(circle.RichTextXml);Text(circle.DefaultStyle);Text(circle.ReplyType);Text(circle.Intent);Text(circle.BorderEffectStyle);c.Point(circle.RectangleDifferences?.Count??0);}
            if(info is PdfSquareAnnotationInfo square)
            {Text(square.Author);Text(square.Subject);Text(square.CreationDate);Text(square.RichTextXml);Text(square.DefaultStyle);Text(square.ReplyType);Text(square.Intent);Text(square.BorderEffectStyle);c.Point(square.RectangleDifferences?.Count??0);}
            if(info is PdfLineAnnotationInfo lineInfo)
            {
                Text(lineInfo.Author);Text(lineInfo.Subject);Text(lineInfo.CreationDate);Text(lineInfo.RichTextXml);Text(lineInfo.DefaultStyle);Text(lineInfo.ReplyType);Text(lineInfo.Intent);Text(lineInfo.StartEndingName);Text(lineInfo.EndEndingName);Text(lineInfo.CaptionPosition);
                c.Point(2+(lineInfo.CaptionOffset is null?0:1)+(lineInfo.RectangleDifferences?.Count??0));
            }
            if(info is PdfInkAnnotationInfo ink)
            {
                Text(ink.Author);Text(ink.Subject);Text(ink.CreationDate);Text(ink.RichTextXml);Text(ink.DefaultStyle);Text(ink.ReplyType);Text(ink.Intent);
                foreach(var stroke in ink.Strokes){c.Work();c.Point(stroke.Count);}
            }
        }
        void Text(string? text) { if (text is not null) c.Text(checked(3L * text.Length)); }
        void Visit(CopiedPdfValue root)
        {
            int depth = 1; frames[0] = new() { Value = root };
            while (depth != 0)
            {
                c.Work(); ref var frame = ref frames[depth - 1]; var value = frame.Value;
                if (frame.Next == 0)
                {
                    c.Node();
                    if (value.Kind == CopiedPdfKind.Reference)
                    {
                        var target = value.Target ?? throw new InvalidOperationException();
                        if (!seen.Contains(target))
                        {
                            c.Reserve(96); seen.Add(target); c.Point(target.AnnotationPoints);
                            if(target.FormParagraphRecipe is FormParagraphAppearance recipe){Text(recipe.Paint.LogicalText);c.Point(recipe.Paint.Glyphs.Length);}
                            else if(target.FormParagraphRecipe is AnnotationStampTextPlan hidden){Text(hidden.LogicalText);c.Point(hidden.Glyphs.Length);}
                            if (target.StreamKind is CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.Form or CopiedPdfStreamKind.TilingPattern) c.Appearance(target.AnnotationDecodedBytes != 0 ? target.AnnotationDecodedBytes : target.Stream?.LongLength ?? 0);
                            if (depth == frames.Length) throw ContentLimit("MaxAnnotationDepth", c.Operation.Name);
                            frame.Next = 1;
                            if (target.FormFont is not null) continue;
                            frames[depth++] = new() { Value = Value(target) }; continue;
                        }
                    }
                }
                CopiedPdfValue? child = value.Kind switch {
                    CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                    CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                    _ => null
                };
                if (child is null) { frames[--depth] = default; continue; }
                if (depth == frames.Length) throw ContentLimit("MaxAnnotationDepth", c.Operation.Name);
                frames[depth++] = new() { Value = child };
            }
        }
        CopiedPdfValue Value(CopiedPdfObject obj) => ReferenceEquals(obj, replacedObject) ? replacementValue! : valueResolver is null ? obj.Value : valueResolver(obj);
    }
    private void PreflightAnnotationStampResources(AnnotationCandidate c,Page replacedPage,AnnotationSlot[] replacement,
        CopiedPdfObject? replacedObject,CopiedPdfValue? replacementValue,List<CopiedPdfObject> additions,CancellationToken token,AnnotationRetirementPlan? retirement=null)
    {
        var plan=c.StampResources!;long fonts=usedFontCount,fontObjects=usedFontObjectCount,imagesCount=usedImageCount,imageObjects=usedImageObjectCount;
        foreach(var use in plan.Uses){c.Work();if(retirement is null&&use.Id<=0){fonts++;fontObjects=checked(fontObjects+FontObjectCount(use.Font));}}
        if(retirement is null&&plan.Image is {Id:<=0} image){c.Work();imagesCount++;imageObjects=checked(imageObjects+image.Image.ObjectCount);}
        RequireCapacity(options.MaxFonts,retirement is null?checked(fonts+copiedFontCount):(long)retirement.FontCount+retirement.CopiedFonts,"MaxFonts",c.Operation.Name);
        RequireCapacity(options.MaxImages,retirement is null?checked(imagesCount+copiedImageCount):(long)retirement.ImageCount+retirement.CopiedImages,"MaxImages",c.Operation.Name);
        RequireCapacity(options.MaxIndirectObjects,checked(2L+pageCount+(retirement is null?copiedObjectCount+additions.Count+fontObjects+imageObjects:(long)retirement.Objects+retirement.FontObjects+retirement.ImageObjects)+contentPageCount+ScaleObjectCount),"MaxIndirectObjects",c.Operation.Name);
        RequireCapacity(options.MaxLifetimeTextCodeUnits-lifetimeTextUnits,plan.TextUnits,"MaxLifetimeTextCodeUnits",c.Operation.Name);
        // Every later Publish iteration is paid before its no-throw assignments.
        c.Work(checked(8L+plan.PendingFonts.Length+plan.Uses.Length+(plan.Image is null?0:1)));
        if(plan.Uses.Length==0)return;
        long scratch=0;var reachable=new List<CopiedPdfObject>();var uses=new List<FontUse>();
        var seen=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);RemovalFrame[]? frames=null;
        try
        {
            Reserve(384);Reserve(ImportArrayStorage(CopiedEmitFrameCapacity,16));c.Work(2L*CopiedEmitFrameCapacity);
            frames=new RemovalFrame[CopiedEmitFrameCapacity];
            foreach(var use in plan.Uses)AddUse(use);
            for(var batch=copiedBatches;batch is not null;batch=batch.Next){c.Work();if(batch.FormRoot is { } root)Visit(root);}
            for(var group=navigationLinks;group is not null;group=group.Next)
                foreach(var link in group.Links){c.Work();if(link.Native is { } root)Visit(root);}
            for(int p=0;p<pageCount;p++)
            {
                c.Work();var page=pages[p];var slots=ReferenceEquals(page,replacedPage)?replacement:CurrentAnnotationSlots(c,page);
                foreach(var slot in slots)
                {
                    c.Work();if(slot.Annotation is { } annotation)Visit(annotation.Reference);
                    else if(slot.Widget is { } widget){Reserve(128);Visit(new(CopiedPdfKind.Reference,target:widget));}
                    else if(slot.Link?.Native is { } link)Visit(link);
                }
                for(var stamp=page.Stamps;stamp is not null;stamp=stamp.Next)
                {c.Work();if(stamp.FlattenPaint is { } paint){Visit(paint.AppearanceReference);if(paint.Membership is { } membership)Visit(membership);}}
                if(page.Copied is { } copied){Visit(copied.Resources);Visit(copied.Contents);}
                if(page.Geometry?.ImportedTransparencyGroup is { } imported)Visit(imported);
            }
            for(int i=0;i<reachable.Count;i++)
            {
                c.Work();var obj=reachable[i];
                if(obj.FormParagraphRecipe is FormParagraphAppearance recipe)foreach(var use in recipe.Paint.Uses)AddUse(use);
                if(obj.FormFont is { } font)
                {
                    bool found=false;foreach(var use in plan.Uses){c.Work();if(use.Shaped==obj.FormFontShaped&&ReferenceEquals(use.Font,font)){AddUse(use);found=true;break;}}
                    for(var use=usedFonts;!found&&use is not null;use=use.Next){c.Work();if(use.Shaped==obj.FormFontShaped&&ReferenceEquals(use.Font,font)){AddUse(use);found=true;}}
                    if(!found)throw new InvalidOperationException("An owned appearance font has no exact resource use.");
                }
                Visit(ReferenceEquals(obj,replacedObject)?replacementValue!:obj.Value);
            }
            Reserve(ImportArrayStorage(uses.Count,IntPtr.Size));c.Work(uses.Count);var frozen=new FontUse[uses.Count];uses.CopyTo(frozen);
            try
            {
                using var borrowed=PatternOperation.Borrow(this,c.Operation.Name,c.Work,Reserve,Release,c.Operation.Check);
                var typographyCandidate=new FormAppearanceCandidate(this,borrowed);
                using var typography=new FormTypographyContext(this,typographyCandidate);
                PreflightFormEncodings(typographyCandidate,typography,frozen,reachable);
            }
            catch(PdfException error)when(error.FeatureId=="PDF-041"&&error.Code is "MalformedInput" or "UnsupportedFeature")
            {throw new PdfException(error.Code,c.Operation.Name,featureId:"PDF-043",sourceOffset:error.SourceOffset);}
            finally{Array.Clear(frozen);}
            token.ThrowIfCancellationRequested();c.Operation.Check();
        }
        finally
        {
            if(frames is not null)Array.Clear(frames);reachable.Clear();uses.Clear();seen.Clear();if(scratch!=0)c.Release(scratch);
        }
        void Reserve(long bytes){c.Reserve(bytes);scratch=checked(scratch+bytes);}
        void Release(long bytes){c.Release(bytes);scratch-=bytes;}
        void AddUse(FontUse use)
        {foreach(var old in uses){c.Work();if(ReferenceEquals(old,use))return;}Grow(uses,IntPtr.Size);uses.Add(use);}
        void Grow<T>(List<T> list,int size)
        {
            if(list.Count!=list.Capacity)return;long capacity=Math.Max(4L,2L*list.Capacity);
            if(capacity>Array.MaxLength)throw ContentLimit("MaxAccountedStorageBytes",c.Operation.Name);
            long previous=list.Capacity==0?0:ImportArrayStorage(list.Capacity,size);Reserve(ImportArrayStorage((int)capacity,size));c.Work(capacity);list.Capacity=(int)capacity;if(previous!=0)Release(previous);
        }
        void Visit(CopiedPdfValue root)
        {
            int depth=1;frames![0]=new(){Value=root};
            try
            {
                while(depth!=0)
                {
                    c.Work();ref var frame=ref frames[depth-1];var value=frame.Value;
                    if(frame.Next==0&&value.Kind==CopiedPdfKind.Reference)
                    {
                        var obj=value.Target??throw new InvalidOperationException("An appearance resource is unbound.");
                        if(!seen.Contains(obj)){Reserve(96);seen.Add(obj);Grow(reachable,IntPtr.Size);reachable.Add(obj);}
                    }
                    CopiedPdfValue? child=value.Kind switch{CopiedPdfKind.Array=>frame.Next<value.Items.Length?value.Items[frame.Next++]:null,CopiedPdfKind.Dictionary=>frame.Next<value.Entries.Length?value.Entries[frame.Next++].Value:null,_=>null};
                    if(child is null){frames[--depth]=default;continue;}
                    if(depth==frames.Length)throw c.Unsupported();frames[depth++]=new(){Value=child};
                }
            }
            finally{if(depth!=0)Array.Clear(frames,0,depth);}
        }
    }

}
