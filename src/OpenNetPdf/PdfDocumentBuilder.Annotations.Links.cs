namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private CopiedPdfObject StageGeneratedLinkAppearanceReplacement(AnnotationCandidate c,NavigationLink candidate,
        List<CopiedPdfObject> objects,AuthoredStructurePage appearanceRemap,ref long stagedAppearanceBytes,string name)
    {
        var appearanceDictionary=candidate.Native is null?null:FormEntry(candidate.Native,"AP");
        if(appearanceDictionary is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:1}
            ||FormEntry(appearanceDictionary,"R") is not null||FormEntry(appearanceDictionary,"D") is not null
            ||FormEntry(appearanceDictionary,"N") is not {Kind:CopiedPdfKind.Reference,Target:{ } replacement}
            ||replacement.SourceObject is not null||replacement.StreamKind!=CopiedPdfStreamKind.Appearance
            ||replacement.Stream is null||!replacement.FormAppearanceCurrent||!replacement.FormAppearanceCanonical
            ||FormEntry(replacement.Value,"Filter") is not null||FormEntry(replacement.Value,"DecodeParms") is not null
            ||ReferenceEquals(replacement,appearanceRemap.Stream))
            throw new PdfException("UnsupportedFeature",name,featureId:"PDF-043");
        bool candidateOwned=false;
        foreach(var value in objects){c.Work();if(ReferenceEquals(value,replacement))candidateOwned=true;}
        if(!candidateOwned)throw new PdfException("UnsupportedFeature",name,featureId:"PDF-043");
        replacement.AnnotationCommands=checked(replacement.AnnotationCommands+2);
        long wrappedLength=checked((long)replacement.Stream.Length+LinkNormalStructurePrefix.Length+LinkNormalStructureSuffix.Length);
        RequireCapacity(options.MaxContentBytesPerStream,wrappedLength,"MaxContentBytesPerStream",name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes,wrappedLength,"MaxAnnotationAppearanceBytes",name);
        if(appearanceRemap.Stream is not CopiedPdfObject oldAppearance||oldAppearance.Stream is null)
            throw new PdfException("UnsupportedFeature",name,featureId:"PDF-043");
        stagedAppearanceBytes=checked(stagedAppearanceBytes+wrappedLength);
        long totalAppearanceBytes=checked(GetFormAppearanceBytes(c.Operation)+stagedAppearanceBytes);
        RequireCapacity(options.MaxFormAppearanceBytes,totalAppearanceBytes,"MaxFormAppearanceBytes",name);
        RequireCapacity(options.MaxAnnotationAppearanceBytes,totalAppearanceBytes,"MaxAnnotationAppearanceBytes",name);
        return replacement;
    }

    private int EditAnnotationLink(AnnotationCandidate c,Page page,AnnotationSlot[] old,int index,PdfAnnotationDefinition? definition,string name,CancellationToken token,bool preserveAssociatedIdentity=false,AssociatedObjectRemovalPlan? structureRemoval=null,AuthoredStructurePage? appearanceRemap=null)
    {
        bool add=name==nameof(AddAnnotation),remove=name==nameof(RemoveAnnotation);
        if(!remove&&definition is not PdfLinkAnnotationDefinition)throw new ArgumentException("Whole replacement requires the same annotation subtype.","annotation");
        if(!add&&old[index].Link is null){if(!remove)throw new ArgumentException("Whole replacement requires the same annotation subtype.","annotation");throw c.Unsupported();}
        var previousLink=add?null:old[index].Link;
        if(previousLink is not null)
        {
            var previousInfo=SnapshotAnnotation(c,old,index);
            if((previousInfo.Flags&(PdfAnnotationFlags.Locked|PdfAnnotationFlags.LockedContents))!=0)throw new InvalidOperationException("The annotation is locked.");
        }
        NavigationPageLinks? previous=null,group=navigationLinks;
        while(group is not null&&!ReferenceEquals(group.Page,page)){c.Work();previous=group;group=group.Next;}
        var nav=new NavigationCandidate(this,c.Operation,group?.Nodes??0,group?.TextBytes??0);
        int oldCount=group?.Links.Length??0,count=checked(oldCount+(add?1:remove?-1:0));
        RequireCapacity(NavigationLinkLimit,count,"MaxLinksPerPage",name);RequireCapacity(options.MaxAnnotationsPerPage,old.Length+(add?1:remove?-1:0),"MaxAnnotationsPerPage",name);
        nav.Node();nav.Reserve(128);var items=nav.Array<NavigationLink>(count,IntPtr.Size);
        var mapping=c.Array<NavigationLink?>(oldCount,IntPtr.Size);
        var objects=new List<CopiedPdfObject>();c.Reserve(128+ImportArrayStorage(4,IntPtr.Size));objects.Capacity=4;
        c.Reserve(512);var batch=new CopiedPdfBatch([],[]);NavigationLink? authored=null;PdfLinkAnnotationInfo? authoredInfo=null;
        CopiedPdfObject? replacementAppearance=null;
        if(!remove)
        {
            (authored,authoredInfo)=BuildAnnotationLink(c,nav,(PdfLinkAnnotationDefinition)definition!,batch,objects,previousLink?.OptionalContent is null?1:0);
            if(preserveAssociatedIdentity)authored!.StructureIdentity=previousLink!.StructureIdentity??previousLink;
            if(appearanceRemap is not null)
            {
                long stagedAppearanceBytes=0;
                replacementAppearance=StageGeneratedLinkAppearanceReplacement(c,authored!,objects,appearanceRemap,
                    ref stagedAppearanceBytes,name);
            }
        }
        int at=0;bool replaced=false;
        for(int i=0;i<oldCount;i++)
        {
            c.Work();var source=group!.Links[i];
            if(ReferenceEquals(source,previousLink)){replaced=true;if(!remove)items[at++]=authored!;continue;}
            var link=Clone(source);mapping[i]=link;items[at++]=link;
        }
        if(!add&&!replaced)throw new InvalidOperationException("The link lost its navigation owner.");
        if(add)items[at++]=authored!;
        var slots=c.Array<AnnotationSlot>(old.Length+(add?1:remove?-1:0),IntPtr.Size);at=0;int result=add?old.Length:index;
        for(int i=0;i<old.Length;i++)
        {
            c.Work();var slot=old[i];
            if(!add&&i==index){if(!remove){c.Reserve(128);slots[at++]=new(authored,null,null,authoredInfo);}continue;}
            if(slot.Link is { } source)
            {
                NavigationLink? mapped=null;for(int j=0;j<oldCount;j++){c.Work();if(ReferenceEquals(group!.Links[j],source)){mapped=mapping[j];break;}}
                if(mapped is null)throw new InvalidOperationException("An ordered link lost its navigation owner.");
                c.Reserve(128);slots[at++]=new(mapped,null,null,slot.Source);
            }
            else slots[at++]=slot;
        }
        if(add){c.Reserve(128);slots[at++]=new(authored,null,null,authoredInfo);}
        foreach(var slot in slots)
        {
            c.Work();string? unique=slot.Annotation?.Info.Name??slot.Source?.Name;if(unique is null)continue;int matches=0;
            foreach(var other in slots){c.Work(1L+unique.Length);if((other.Annotation?.Info.Name??other.Source?.Name)==unique)matches++;}
            if(matches!=1)throw new ArgumentException("Annotation names must be unique on their page.","annotation");
        }
        var owned=c.Array<CopiedPdfObject>(objects.Count,IntPtr.Size);for(int i=0;i<owned.Length;i++){c.Work();owned[i]=objects[i];owned[i].Index=i;}batch.Objects=owned;
        c.Reserve(128);var next=new NavigationPageLinks{Page=page,Links=items,Next=group?.Next,Storage=nav.Storage,Nodes=nav.Nodes,TextBytes=nav.TextBytes};
        var retirement=StageAnnotationLinkRetirement(c,page,items,slots,previousLink is null?[]:[previousLink]);
        long linkObjects=AnnotationNavigationObjectCount(c,group,count);
        RequireCapacity(options.MaxIndirectObjects,checked(2L+pageCount+contentPageCount+usedFontObjectCount+usedImageObjectCount+copiedObjectCount-retirement.Count+owned.Length+ScaleObjectCount+linkObjects),"MaxIndirectObjects",name);
        using(var borrowed=PatternOperation.Borrow(this,name,c.Work,c.Reserve,c.Release,c.Operation.Check))MeasureAnnotationCandidate(new(this,borrowed),page,slots,token:token);
        var plaintext=StagePlaintextRetirement(c.Operation.Reserve,c.Operation.Release,c.Operation.Charge,changedPage:page,candidateAnnotations:slots);
        using var structureRevisions=structureRemoval is null?null:StageStructureAttributeRevisionScope(c.Operation.Charge,
            c.Operation.Check,c.Operation.Name,node=>ReferenceEquals(node,structureRemoval.Owner),structureRemoval.ProposedNodes);
        c.Operation.Commit();structureRemoval?.Apply(this,c.Operation,structureRevisions);retirement.Apply();copiedObjectCount-=retirement.Count;liveStorage-=retirement.Storage;
        if(appearanceRemap is not null)
        {appearanceRemap.Stream=replacementAppearance!;appearanceRemap.AppearanceItem!.Stream=replacementAppearance;}
        if(group is null){next.Next=navigationLinks;navigationLinks=next;}else if(previous is null)navigationLinks=next;else previous.Next=next;
        page.AnnotationOrder=slots;annotationOwnerActive=true;
        navigationNodes=navigationNodes-(group?.Nodes??0)+nav.Nodes;navigationText=navigationText-(group?.TextBytes??0)+nav.TextBytes;liveStorage-=group?.Storage??0;
        if(owned.Length!=0){if(lastCopiedBatch is null)copiedBatches=batch;else lastCopiedBatch.Next=batch;lastCopiedBatch=batch;copiedObjectCount+=owned.Length;}
        plaintext?.Apply();return result;

        NavigationLink Clone(NavigationLink source)
        {
            nav.Node();nav.Reserve(256);var target=CloneTarget(source.Target);
            if(source.OptionalContent is not null)nav.Reserve(128);
            double[]? points=null;if(source.QuadPoints is { } original){points=nav.Array<double>(original.Length,sizeof(double));for(int i=0;i<points.Length;i++){c.Work();points[i]=original[i];}}
            return new(){Rectangle=source.Rectangle,Target=target,Contents=source.Contents is null?null:nav.Text(source.Contents,"annotation"),Print=source.Print,Native=source.Native,Batch=source.Batch,
                SourcePageIndex=source.SourcePageIndex,SourceLinkIndex=source.SourceLinkIndex,GeometryChanged=source.GeometryChanged,StructureIdentity=source.StructureIdentity??source,
                HasInertOptionalContent=source.HasInertOptionalContent,OptionalContent=source.OptionalContent,QuadPoints=points};
        }
        NavigationTarget CloneTarget(NavigationTarget source)
        {
            nav.Node();nav.Reserve(96);var target=new NavigationTarget();
            if(source.Destination is { } destination){nav.Node();nav.Reserve(192);var v=destination.Value;target.Destination=new(destination.Page,new(v.PageIndex,v.Kind,v.Left,v.Bottom,v.Right,v.Top,v.Zoom));}
            else if(source.Name is { } named)target.Name=nav.Text(named,"annotation");else target.Uri=nav.Text(source.Uri!,"annotation");return target;
        }
    }

    private (NavigationLink Link,PdfLinkAnnotationInfo Info) BuildAnnotationLink(AnnotationCandidate c,NavigationCandidate nav,PdfLinkAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,long optionalAdjustment=1,bool basicTransparent=false)
    {
        if(input.Quads is null)throw new ArgumentException("Link quads are required.","annotation");
        if(!Enum.IsDefined(input.HighlightMode))throw new ArgumentException("Invalid link highlight mode.","annotation");
        if(((uint)input.Flags&~1023u)!=0)throw new ArgumentOutOfRangeException("annotation");
        AnnotationLinkGeometryPlan? geometry=null;PdfPageBox rect;PdfAnnotationBorder border;
        if(basicTransparent)
        {
            var box=input.Rectangle;c.Work(4);
            if(!double.IsFinite(box.Left)||!double.IsFinite(box.Bottom)||!double.IsFinite(box.Right)||!double.IsFinite(box.Top)||box.Left>=box.Right||box.Bottom>=box.Top)throw new ArgumentException("A finite positive rectangle is required.","annotation");
            c.Reserve(256);c.Point(4);rect=new(box.Left,box.Bottom,box.Right,box.Top);border=new(0);
        }
        else{geometry=AnnotationLinkGeometry.CaptureAuthoring(input.Rectangle,input.Border,c.Reserve,c.Release,c.Work,c.Point);rect=geometry.Shape.Rectangle;border=geometry.Border;}
        var source=input.Color?.Components;int count=source?.Count??1;if(count is not(0 or 1 or 3 or 4))throw new ArgumentException("Invalid link color.","annotation");
        var components=c.Array<double>(count,sizeof(double));for(int i=0;i<count;i++){c.Work();double n=source is null?0:source[i];if(!double.IsFinite(n)||n is <0 or >1)throw new ArgumentException("Invalid link color.","annotation");components[i]=n;}
        c.Reserve(128);var color=new PdfAnnotationColor(components,true);
        string? contents=c.Copy(input.Contents),unique=c.Copy(input.Name),modified=c.Copy(input.ModifiedDate),optionalId=c.Copy(input.OptionalContentMembershipId);
        if(modified is not null&&!AttachmentMetadataData.ValidDate(modified,c.Work))throw new ArgumentException("Invalid modification date.","annotation");
        OptionalContentBinding? optional=null;if(optionalId is not null){c.Reserve(128);optional=CaptureOptionalObjectBinding(optionalId,"annotation",c.Work,c.Operation.Name,optionalAdjustment);}
        var quads=c.Array<PdfAnnotationQuad>(input.Quads.Count,IntPtr.Size);
        if(quads.Length!=0){var captured=AnnotationMarkupQuadGeometry.CaptureAuthoring(rect,input.Quads,c.Reserve,c.Release,c.Work,c.Point);for(int i=0;i<quads.Length;i++){c.Work();quads[i]=captured.Quads[i];}}
        nav.Node();nav.Reserve(256);var link=new NavigationLink{Rectangle=rect,Target=nav.Target(input.Link.Target,"annotation"),Contents=contents is null?null:nav.Text(contents,"annotation"),Print=(input.Flags&PdfAnnotationFlags.Print)!=0,OptionalContent=optional,Batch=batch};
        long appearanceStart=c.Storage;
        if(objects.Count==objects.Capacity){int capacity=checked(Math.Max(4,objects.Capacity*2));c.Reserve(ImportArrayStorage(capacity,IntPtr.Size));c.Work(capacity);objects.Capacity=capacity;}
        c.Node();c.Reserve(256);var ap=new CopiedPdfObject(0,CopiedPdfStreamKind.Appearance);objects.Add(ap);
        c.Reserve(8192);int length=0;Write(s=>{c.Work(s.Length);long next=checked((long)length+s.Length);RequireCapacity(options.MaxContentBytesPerStream,next,"MaxContentBytesPerStream",c.Operation.Name);if(next>Array.MaxLength)throw ContentLimit("MaxAnnotationAppearanceBytes",c.Operation.Name);length=(int)next;});
        c.Appearance(length);var bytes=c.Array<byte>(length,1);int cursor=0;Write(s=>{foreach(char ch in s){c.Work();if(ch>127)throw new InvalidOperationException();bytes[cursor++]=(byte)ch;}});c.Release(8192);ap.Stream=bytes;
        long points=0;int commands=0,depth=0,maximum=0,start=0;
        for(int i=0;i<=bytes.Length;i++)
        {
            c.Work();if(i!=bytes.Length&&bytes[i]>32)continue;if(i>start){var word=bytes.AsSpan(start,i-start);if(word.SequenceEqual("q"u8))maximum=Math.Max(maximum,++depth);else if(word.SequenceEqual("Q"u8))depth--;
                if(bytes[start]!='/'&&bytes[start] is >=(byte)'A' and <=(byte)'z')commands++;points+=word.SequenceEqual("m"u8)||word.SequenceEqual("l"u8)||word.SequenceEqual("h"u8)?1:word.SequenceEqual("re"u8)?4:0;}start=i+1;
        }
        if(depth!=0)throw new InvalidOperationException();c.Point(points);ap.AnnotationPoints=points;ap.AnnotationCommands=commands;ap.AnnotationDepth=maximum;
        CopiedPdfValue resources,bounds;
        if(basicTransparent){c.Reserve(128);bounds=c.Rectangle(new PdfPageBox(0,0,1,1));resources=Dict();}
        else{var gs=Dict(("Type",c.Name("ExtGState")),("BM",c.Name("Normal")),("CA",c.Number(1)),("ca",c.Number(1)),("SMask",c.Name("None")));resources=Dict(("ExtGState",Dict(("ANgs",gs))));bounds=c.Rectangle(rect);}
        ap.Value=Dict(("Type",c.Name("XObject")),("Subtype",c.Name("Form")),("FormType",c.Number(1)),("BBox",bounds),("Resources",resources),("Length",c.Number(bytes.Length)));
        ap.FormAppearanceStorage=c.Storage-appearanceStart;ap.FormAppearanceCurrent=true;ap.FormAppearanceCanonical=true;
        var style=c.Array<CopiedPdfEntry>(border.DashPattern is null?3:4,24);style[0]=c.Entry("Type",c.Name("Border"));style[1]=c.Entry("W",c.Number((double)border.Width));style[2]=c.Entry("S",c.Name(border.Style switch{PdfAnnotationBorderStyle.Solid=>"S",PdfAnnotationBorderStyle.Dashed=>"D",PdfAnnotationBorderStyle.Beveled=>"B",PdfAnnotationBorderStyle.Inset=>"I",_=>"U"}));
        if(border.DashPattern is { } dash){c.Point(dash.Count);var values=c.Array<CopiedPdfValue>(dash.Count,IntPtr.Size);for(int i=0;i<values.Length;i++){c.Work();values[i]=c.Number((double)dash[i]);}style[3]=c.Entry("D",c.Values(values));}
        var fields=c.Array<CopiedPdfEntry>(12,24);int nfields=0;Add("Rect",c.Rectangle(rect));Add("F",c.Number((uint)input.Flags));Add("BS",c.Dict(style));Add("H",c.Name(input.HighlightMode switch{PdfLinkHighlightMode.None=>"N",PdfLinkHighlightMode.Invert=>"I",PdfLinkHighlightMode.Outline=>"O",_=>"P"}));
        var valuesColor=c.Array<CopiedPdfValue>(components.Length,IntPtr.Size);for(int i=0;i<components.Length;i++)valuesColor[i]=c.Number(components[i]);Add("C",c.Values(valuesColor));Add("AP",Dict(("N",c.Ref(ap))));
        if(contents is not null)Add("Contents",c.String(contents));if(unique is not null)Add("NM",c.String(unique));if(modified is not null)Add("M",c.String(modified));
        if(quads.Length!=0){var values=c.Array<CopiedPdfValue>(checked(quads.Length*8),IntPtr.Size);for(int i=0;i<quads.Length;i++){c.Work();var q=quads[i];int b=8*i;values[b]=c.Number(q.P1.X);values[b+1]=c.Number(q.P1.Y);values[b+2]=c.Number(q.P2.X);values[b+3]=c.Number(q.P2.Y);values[b+4]=c.Number(q.P3.X);values[b+5]=c.Number(q.P3.Y);values[b+6]=c.Number(q.P4.X);values[b+7]=c.Number(q.P4.Y);}Add("QuadPoints",c.Values(values));}
        var exact=c.Array<CopiedPdfEntry>(nfields,24);for(int i=0;i<exact.Length;i++){c.Work();exact[i]=fields[i];}link.Native=c.Dict(exact);
        c.Reserve(768);var common=new PdfAnnotationCommonInfo(0,rect,input.Flags,unique,contents,modified,optionalId,new(true,false,false,false,null,[])){BorderStyle=border};
        var publicLink=new PdfLinkAnnotation(rect,SnapshotLinkTarget(c,link.Target),contents,link.Print){OptionalContentMembershipId=optionalId};
        return(link,new PdfLinkAnnotationInfo(common,publicLink,color,border,input.HighlightMode,quads));
        void Add(string key,CopiedPdfValue value)=>fields[nfields++]=c.Entry(key,value);
        CopiedPdfValue Dict(params (string Key,CopiedPdfValue Value)[] pairs){c.Reserve(ImportArrayStorage(pairs.Length,24));var entries=c.Array<CopiedPdfEntry>(pairs.Length,24);for(int i=0;i<entries.Length;i++)entries[i]=c.Entry(pairs[i].Key,pairs[i].Value);return c.Dict(entries);}
        void Write(Action<string> emit){emit("q\n");if(!basicTransparent){Point(rect.Left,rect.Bottom," m\n");Point(rect.Right,rect.Bottom," l\n");Point(rect.Right,rect.Top," l\n");Point(rect.Left,rect.Top," l\nh W n\n/ANgs gs\n");AnnotationLinkAppearance.Write(geometry!,color,emit,c.Work);}emit("Q\n");void Point(double x,double y,string op){Number(x);emit(" ");Number(y);emit(op);}void Number(double value){Span<char> buffer=stackalloc char[350];int k=NavigationNumberData.Format(value,buffer,c.Work);emit(new string(buffer[..k]));}}
    }
    private PdfNavigationTarget SnapshotLinkTarget(AnnotationCandidate c,NavigationTarget target)
    {
        c.Reserve(192);if(target.Destination is { } destination){var v=destination.Value;return new PdfPageDestinationTarget(new(destination.Page.Index,v.Kind,v.Left,v.Bottom,v.Right,v.Top,v.Zoom));}
        return target.Name is { } name?new PdfNamedDestinationTarget(name):new PdfUriTarget(target.Uri!);
    }
    private (CopiedPdfValue? Native,PdfLinkAnnotationInfo Info) StageAnnotationLinkResize(AnnotationCandidate c,Page page,AnnotationSlot[] slots,int index,PageScale scale)
    {
        var link=slots[index].Link!;
        if(!scale.IsIdentity)RequireGeneratedLinkAppearanceGeometryCompatibility(c.Operation,page,link);
        var source=(PdfLinkAnnotationInfo)SnapshotAnnotation(c,slots,index);
        double X(double v)=>Finite(scale.X*v+scale.TranslateX);
        double Y(double v)=>Finite(scale.Y*v+scale.TranslateY);
        c.Reserve(128);c.Point(4);var rectangle=new PdfPageBox(X(link.Rectangle.Left),Y(link.Rectangle.Bottom),X(link.Rectangle.Right),Y(link.Rectangle.Top));
        if(rectangle.Left>=rectangle.Right||rectangle.Bottom>=rectangle.Top)throw c.Unsupported();
        c.Reserve(768);var common=AnnotationCommon(source,index) with{Rectangle=rectangle};
        CopiedPdfValue? body=Resolve(link.Native);
        if(body is not null&&!scale.IsIdentity)
        {
            if(body.Kind!=CopiedPdfKind.Dictionary)throw c.Unsupported();body=AnnotationReplaceEntry(c,body,"Rect",c.Rectangle(rectangle));
            bool uniform=scale.X==scale.Y;
            var bs=Resolve(FormEntry(body,"BS"));var legacy=Resolve(FormEntry(body,"Border"));
            bool normal=source.Appearance.HasNormal&&!source.Appearance.NormalIsStateDictionary;
            if(source.Appearance.HasNormal&&source.Appearance.NormalIsStateDictionary&&source.Appearance.AppearanceState is { } selected)foreach(string state in source.Appearance.NormalStates){c.Work(checked(1L+state.Length+selected.Length));if(state==selected)normal=true;}
            if(bs is null&&legacy is null&&!normal)
            {
                if(!uniform)throw Nonuniform();double width=Positive(scale.X);if(width>1000)throw c.Unsupported();
                var entries=c.Array<CopiedPdfEntry>(2,24);entries[0]=c.Entry("W",c.Number(width));entries[1]=c.Entry("S",c.Name("S"));
                body=AnnotationReplaceEntry(c,body,"BS",c.Dict(entries));c.Reserve(256);common=common with{BorderStyle=new PdfAnnotationBorder((decimal)width,PdfAnnotationBorderStyle.Solid,(decimal[]?)null)};
            }
            if(bs is not null)
            {
                if(bs.Kind!=CopiedPdfKind.Dictionary)throw c.Unsupported();var w=Resolve(FormEntry(bs,"W"));double original=w is null?1:Number(w);
                if(!uniform&&original!=0)throw Nonuniform();double width=Positive(original*(uniform?scale.X:1));if(width>1000)throw c.Unsupported();
                var changed=AnnotationReplaceEntry(c,bs,"W",c.Number(width));decimal[]? publicDash=null;
                var dash=Resolve(FormEntry(bs,"D"));var style=Resolve(FormEntry(bs,"S"));bool dashed=style?.Kind==CopiedPdfKind.Name&&style.Bytes.AsSpan().SequenceEqual("D"u8);
                if(dash is not null||dashed)
                {
                    if(dash is not null&&dash.Kind!=CopiedPdfKind.Array)throw c.Unsupported();int count=dash?.Items.Length??1;
                    var values=c.Array<CopiedPdfValue>(count,IntPtr.Size);publicDash=c.Array<decimal>(count,sizeof(decimal));c.Point(count);
                    for(int i=0;i<count;i++){c.Work();double originalDash=dash is null?3:Number(Resolve(dash.Items[i])!);if(!uniform&&originalDash!=0)throw Nonuniform();double n=Positive(originalDash*(uniform?scale.X:1));if(n>1000)throw c.Unsupported();publicDash[i]=(decimal)n;values[i]=c.Number(n);}
                    changed=AnnotationReplaceEntry(c,changed,"D",c.Values(values));
                }
                body=AnnotationReplaceEntry(c,body,"BS",changed);c.Reserve(256);common=common with{BorderStyle=new PdfAnnotationBorder((decimal)width,source.BorderStyle?.Style??PdfAnnotationBorderStyle.Solid,publicDash)};
            }
            if(legacy is not null)
            {
                if(legacy.Kind!=CopiedPdfKind.Array||legacy.Items.Length is <3 or >4)throw c.Unsupported();
                double horizontal=Positive(Number(Resolve(legacy.Items[0])!)*scale.X),vertical=Positive(Number(Resolve(legacy.Items[1])!)*scale.Y),original=Number(Resolve(legacy.Items[2])!);
                if(!uniform&&original!=0)throw Nonuniform();double width=Positive(original*(uniform?scale.X:1));
                var values=c.Array<CopiedPdfValue>(legacy.Items.Length,IntPtr.Size);values[0]=c.Number(horizontal);values[1]=c.Number(vertical);values[2]=c.Number(width);double[]? publicDash=null;
                if(values.Length==4)
                {
                    var dash=Resolve(legacy.Items[3]);if(dash?.Kind!=CopiedPdfKind.Array)throw c.Unsupported();var parts=c.Array<CopiedPdfValue>(dash.Items.Length,IntPtr.Size);publicDash=c.Array<double>(parts.Length,sizeof(double));c.Point(parts.Length);
                    for(int i=0;i<parts.Length;i++){c.Work();double n=Number(Resolve(dash.Items[i])!);if(!uniform&&n!=0)throw Nonuniform();publicDash[i]=Positive(n*(uniform?scale.X:1));parts[i]=c.Number(publicDash[i]);}values[3]=c.Values(parts);
                }
                body=AnnotationReplaceEntry(c,body,"Border",c.Values(values));c.Reserve(256);common=common with{LegacyBorder=new PdfAnnotationLegacyBorderInfo(horizontal,vertical,width,publicDash)};
            }
        }
        // Quads and targets are transformed by the single navigation resize plan.
        // Their source facts stay ordered and are projected from that live owner.
        var quads=c.Array<PdfAnnotationQuad>(source.Quads.Count,IntPtr.Size);for(int i=0;i<quads.Length;i++){c.Work();quads[i]=source.Quads[i];}
        c.Reserve(256);return(scale.IsIdentity?link.Native:body,new PdfLinkAnnotationInfo(common,source.Link,source.Color,common.BorderStyle,source.HighlightMode,quads));
        CopiedPdfValue? Resolve(CopiedPdfValue? value){int depth=0;while(value?.Kind==CopiedPdfKind.Reference){c.Work();if(++depth>options.MaxAnnotationDepth)throw ContentLimit("MaxAnnotationDepth",c.Operation.Name);value=value.Target?.Value??throw c.Unsupported();}return value?.Kind==CopiedPdfKind.Null?null:value;}
        double Number(CopiedPdfValue value){c.Work();if(value.Kind!=CopiedPdfKind.Number)throw c.Unsupported();return Positive(value.Integer is { } integer?integer:value.Real);}
        double Finite(double n){c.Work();if(!double.IsFinite(n))throw c.Unsupported();return n;}
        double Positive(double n){n=Finite(n);if(n<0)throw c.Unsupported();return n;}
        PdfException Nonuniform(){var error=c.Unsupported();error.Data["PdfLibrary.UnsupportedBoundary"]="I45-link-nonuniform-border-scaling";return error;}
    }

    private void SetBasicAnnotationLinks(PatternOperation operation,Page page,IReadOnlyList<PdfLinkAnnotation> inputs,CancellationToken token)
    {
        var c=new AnnotationCandidate(this,operation);var oldSlots=CurrentAnnotationSlots(c,page);
        NavigationPageLinks? previous=null,old=navigationLinks;
        while(old is not null&&!ReferenceEquals(old.Page,page)){c.Work();previous=old;old=old.Next;}
        bool[]? retainStructureIdentity=null;
        AuthoredStructurePage?[]? linkAppearanceRemaps=null;
        int linkAppearanceRemapCount=0;
        long retainIdentityStorage=0;
        if(authoredStructure is not null)
        {
            bool hasCurrentLinks=old is { Links.Length: > 0 };
            if(inputs.Count!=0||hasCurrentLinks)
            {
                RequireLinkListStructureEditCompatibility(operation);
                if(old is not null)
                {
                    long identitiesStorage=512+ImportArrayStorage(old.Links.Length,128);
                    c.Reserve(identitiesStorage);
                    var identities=new Dictionary<object,int>(old.Links.Length,ReferenceEqualityComparer.Instance);
                    var appearanceStreams=new Dictionary<CopiedPdfObject,int>(old.Links.Length,ReferenceEqualityComparer.Instance);
                    retainIdentityStorage=ImportArrayStorage(old.Links.Length,sizeof(bool));
                    c.Reserve(retainIdentityStorage);
                    retainStructureIdentity=new bool[old.Links.Length];
                    for(int i=0;i<old.Links.Length;i++)
                    {
                        c.Work();var link=old.Links[i];
                        if(!identities.TryAdd(link.StructureIdentity??link,i))
                            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
                        var appearanceDictionary=link.Native is null?null:FormEntry(link.Native,"AP");
                        if(appearanceDictionary is {Kind:CopiedPdfKind.Dictionary}
                            &&FormEntry(appearanceDictionary,"N") is {Kind:CopiedPdfKind.Reference,Target:{ } appearance})
                        {
                            if(appearanceStreams.ContainsKey(appearance))appearanceStreams[appearance]=-1;
                            else appearanceStreams.Add(appearance,i);
                        }
                    }
                    for(var binding=authoredStructure.FirstObject;binding is not null;binding=binding.Next)
                    {
                        c.Work();if(!identities.TryGetValue(binding.Target,out int index))continue;
                        var link=old.Links[index];
                        if(binding.Kind!=PdfStructureObjectKind.Annotation||binding.Owner.Metadata.ResolvedRole!="Link"
                            ||link.StructureIdentity is not null&&link.StructureIdentity is not NavigationLink||retainStructureIdentity[index])
                            throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
                        retainStructureIdentity[index]=true;
                    }
                    bool hasAssociated=false;foreach(bool retained in retainStructureIdentity){c.Work();if(retained)hasAssociated=true;}
                    bool inspectLinkAppearances=old.Links.Length==1;
                    bool generatedLinkScopeOnPage=false;
                    int generatedLinkScopesOnPage=0;
                    for(var scope=authoredStructure.FirstPage;scope is not null;scope=scope.Next)
                    {
                        c.Work();
                        if(scope.GeneratedLinkNormalAppearance&&ReferenceEquals(scope.Page,page))
                        {
                            generatedLinkScopesOnPage=checked(generatedLinkScopesOnPage+1);
                            inspectLinkAppearances=true;generatedLinkScopeOnPage=true;
                        }
                        if(scope.AppearanceOwner is { } owner&&identities.ContainsKey(owner))inspectLinkAppearances=true;
                        if(scope.Stream is CopiedPdfObject stream&&appearanceStreams.ContainsKey(stream))inspectLinkAppearances=true;
                    }
                    if(inspectLinkAppearances)
                    {
                        c.Reserve(ImportArrayStorage(old.Links.Length,IntPtr.Size));
                        linkAppearanceRemaps=new AuthoredStructurePage?[old.Links.Length];
                        for(int i=0;i<old.Links.Length;i++)
                        {
                            c.Work();var appearance=StageLinkAnnotationAppearanceCompatibility(operation,page,old.Links[i],allowOrdinaryFormStreamMarkers:true);
                            if(appearance is null)continue;
                            if(i>=inputs.Count||!retainStructureIdentity[i]||linkAppearanceRemaps[i] is not null)
                                throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
                            linkAppearanceRemaps[i]=appearance;linkAppearanceRemapCount++;
                        }
                    }
                    if(generatedLinkScopeOnPage&&linkAppearanceRemapCount!=generatedLinkScopesOnPage)
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
                    if(hasAssociated)
                        for(int i=inputs.Count;i<retainStructureIdentity.Length;i++)
                            if(retainStructureIdentity[i])throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
                    c.Release(identitiesStorage);
                    if(!hasAssociated){c.Release(retainIdentityStorage);retainIdentityStorage=0;retainStructureIdentity=null;}
                }
            }
            if(old is null)
                for(var scope=authoredStructure.FirstPage;scope is not null;scope=scope.Next)
                {
                    c.Work();
                    if(ReferenceEquals(scope.Page,page)
                        &&(scope.GeneratedLinkNormalAppearance||scope.AppearanceOwner is NavigationLink))
                        throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-043");
                }
        }
        for(int i=0;i<oldSlots.Length;i++)
        {c.Work();if(oldSlots[i].Link is null)continue;var info=SnapshotAnnotation(c,oldSlots,i);if((info.Flags&(PdfAnnotationFlags.Locked|PdfAnnotationFlags.LockedContents))!=0)throw new InvalidOperationException("A retained link is locked.");}
        RequireCapacity(NavigationLinkLimit,inputs.Count,"MaxLinksPerPage",operation.Name);
        var nav=new NavigationCandidate(this,operation,old?.Nodes??0,old?.TextBytes??0);nav.Node();nav.Reserve(128);
        var items=nav.Array<NavigationLink>(inputs.Count,IntPtr.Size);var infos=c.Array<PdfLinkAnnotationInfo>(inputs.Count,IntPtr.Size);
        c.Reserve(512+128+ImportArrayStorage(4,IntPtr.Size));var batch=new CopiedPdfBatch([],[]);var objects=new List<CopiedPdfObject>(4);
        long oldOptional=0,newOptional=0;if(old is not null)foreach(var link in old.Links){c.Work();if(link.OptionalContent is not null)oldOptional++;}
        CopiedPdfObject?[]? replacementAppearances=null;
        if(linkAppearanceRemapCount!=0)
        {c.Reserve(ImportArrayStorage(old!.Links.Length,IntPtr.Size));replacementAppearances=new CopiedPdfObject?[old.Links.Length];}
        long stagedAppearanceBytes=0;
        for(int i=0;i<items.Length;i++)
        {
            c.Work();var value=inputs[i]??throw new ArgumentException("A link is required.",nameof(inputs));c.Reserve(256);
            if(value.OptionalContentMembershipId is not null)newOptional++;
            var pair=BuildAnnotationLink(c,nav,new PdfLinkAnnotationDefinition(value),batch,objects,newOptional-oldOptional,basicTransparent:true);
            if(retainStructureIdentity is { } retained&&i<retained.Length&&retained[i])pair.Link.StructureIdentity=old!.Links[i].StructureIdentity??old.Links[i];
            if(linkAppearanceRemaps is { } remaps&&i<remaps.Length&&remaps[i] is { } appearanceRemap)
                replacementAppearances![i]=StageGeneratedLinkAppearanceReplacement(c,pair.Link,objects,
                    appearanceRemap,ref stagedAppearanceBytes,operation.Name);
            items[i]=pair.Link;var native=pair.Link.Native!;var zeros=c.Array<CopiedPdfValue>(3,IntPtr.Size);for(int z=0;z<3;z++)zeros[z]=c.Number(0);
            pair.Link.Native=AnnotationReplaceEntry(c,native,"Border",c.Values(zeros));c.Reserve(256);
            var common=AnnotationCommon(pair.Info,0) with{LegacyBorder=new PdfAnnotationLegacyBorderInfo(0,0,0,null)};
            infos[i]=new(common,pair.Info.Link,pair.Info.Color,pair.Info.Border,pair.Info.HighlightMode,[]);
        }
        if(retainIdentityStorage!=0){c.Release(retainIdentityStorage);retainIdentityStorage=0;}
        var slots=StageAnnotationOwnerSlots(c,page,links:items);
        for(int i=0,linkIndex=0;i<slots.Length;i++)if(slots[i].Link is not null){c.Work();c.Reserve(128);slots[i]=new(items[linkIndex],null,null,infos[linkIndex]);linkIndex++;}
        var owned=c.Array<CopiedPdfObject>(objects.Count,IntPtr.Size);for(int i=0;i<owned.Length;i++){c.Work();owned[i]=objects[i];owned[i].Index=i;}batch.Objects=owned;
        c.Reserve(128);var next=new NavigationPageLinks{Page=page,Links=items,Next=old?.Next,Storage=nav.Storage,Nodes=nav.Nodes,TextBytes=nav.TextBytes};
        using(var quota=PatternOperation.Borrow(this,operation.Name,c.Work,c.Reserve,c.Release,operation.Check))MeasureAnnotationCandidate(new(this,quota),page,slots,token:token);
        var retirement=StageAnnotationLinkRetirement(c,page,items,slots,old?.Links??[]);
        RequireCapacity(options.MaxIndirectObjects,checked(2L+pageCount+contentPageCount+usedFontObjectCount+usedImageObjectCount+copiedObjectCount-retirement.Count+owned.Length+ScaleObjectCount+AnnotationNavigationObjectCount(c,old,items.Length)),"MaxIndirectObjects",operation.Name);
        var plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,changedPage:page,candidateAnnotations:slots);
        operation.Commit();
        if(linkAppearanceRemaps is not null)
            for(int i=0;i<linkAppearanceRemaps.Length;i++)
                if(linkAppearanceRemaps[i] is { } appearanceRemap)
                {appearanceRemap.Stream=replacementAppearances![i]!;appearanceRemap.AppearanceItem!.Stream=replacementAppearances[i];}
        retirement.Apply();copiedObjectCount-=retirement.Count;liveStorage-=retirement.Storage;if(old is null){next.Next=navigationLinks;navigationLinks=next;}else if(previous is null)navigationLinks=next;else previous.Next=next;
        page.AnnotationOrder=slots;annotationOwnerActive=true;navigationNodes=navigationNodes-(old?.Nodes??0)+nav.Nodes;navigationText=navigationText-(old?.TextBytes??0)+nav.TextBytes;liveStorage-=old?.Storage??0;
        plaintext?.Apply();
        if(authoredStructure is not null && (inputs.Count != 0 || old is { Links.Length: > 0 }))
            InvalidateStructureAuthoringClaim();
        if(owned.Length!=0){if(lastCopiedBatch is null)copiedBatches=batch;else lastCopiedBatch.Next=batch;lastCopiedBatch=batch;copiedObjectCount+=owned.Length;}
    }

    private sealed record AnnotationLinkRetirement((CopiedPdfBatch Batch,CopiedPdfObject[] Objects)[] Rows,int Count,long Storage)
    {
        internal void Apply(){foreach(var row in Rows)row.Batch.Objects=row.Objects;}
    }
    private AnnotationLinkRetirement StageAnnotationLinkRetirement(AnnotationCandidate c,Page replacedPage,NavigationLink[] nextLinks,AnnotationSlot[] nextSlots,NavigationLink[] oldLinks)
    {
        if(oldLinks.Length==0){c.Reserve(128);return new([],0,0);}
        long scratch=0;var obsolete=new List<CopiedPdfObject>();var reachable=new List<CopiedPdfObject>();var seen=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        RemovalFrame[]? frames=null;
        try
        {
            Reserve(512);Reserve(ImportArrayStorage(CopiedEmitFrameCapacity,16));c.Work(2L*CopiedEmitFrameCapacity);frames=new RemovalFrame[CopiedEmitFrameCapacity];
            foreach(var link in oldLinks)
            {
                c.Work();if(link.Native is not { } native)continue;
                var dictionary=CopiedDereference(native,c.Work);var ap=FormEntry(dictionary,"AP");if(ap is null)continue;
                var normal=FormEntry(CopiedDereference(ap,c.Work),"N")?.Target;
                if(normal is not{StreamKind:CopiedPdfStreamKind.Appearance,SourceObject:null,FormParagraphRecipe:null}||normal.FormAppearanceStorage<=0)continue;
                bool duplicate=false;foreach(var old in obsolete){c.Work();if(ReferenceEquals(old,normal))duplicate=true;}if(!duplicate){Grow(obsolete);obsolete.Add(normal);}
            }
            if(obsolete.Count==0){c.Reserve(128);return new([],0,0);}
            for(var row=navigationLinks;row is not null;row=row.Next)
            {c.Work();if(ReferenceEquals(row.Page,replacedPage))continue;foreach(var link in row.Links){c.Work();if(link.Native is { } value)Visit(value);}}
            foreach(var link in nextLinks){c.Work();if(link.Native is { } native)Visit(native);}
            for(var batch=copiedBatches;batch is not null;batch=batch.Next){c.Work();if(batch.FormRoot is { } root)Visit(root);}
            foreach(var definition in nativeOptionalDefinitions){c.Work();Visit(definition.Value);}foreach(var root in nativeOptionalCatalogs){c.Work();Visit(root);}
            for(var intent=outputIntents;intent is not null;intent=intent.Next){c.Work();if(intent.Native is { } root)Visit(root);}
            for(int p=0;p<pageCount;p++)
            {
                c.Work();var page=pages[p];var slots=ReferenceEquals(page,replacedPage)?nextSlots:page.AnnotationOrder;
                foreach(var slot in slots){c.Work();if(slot.Annotation is { } annotation)Visit(annotation.Reference);else if(slot.Widget is { } widget){Reserve(128);Visit(new(CopiedPdfKind.Reference,target:widget));}}
                for(var stamp=page.Stamps;stamp is not null;stamp=stamp.Next){c.Work();if(stamp.FlattenPaint is { } paint){Visit(paint.AppearanceReference);if(paint.Membership is { } membership)Visit(membership);}}
                if(page.Copied is { } copied){Visit(copied.Resources);Visit(copied.Contents);}if(page.Geometry?.ImportedTransparencyGroup is { } group)Visit(group);
            }
            for(int i=0;i<reachable.Count;i++){c.Work();Visit(reachable[i].Value);}
            int count=0,rowCount=0;long storage=0;
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            {bool changed=false;foreach(var obj in batch.Objects){c.Work();if(Retire(obj)){count++;storage=checked(storage+obj.FormAppearanceStorage);changed=true;}}if(changed)rowCount++;}
            var rows=c.Array<(CopiedPdfBatch,CopiedPdfObject[])>(rowCount,16);int at=0;
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            {
                int removed=0;foreach(var obj in batch.Objects){c.Work();if(Retire(obj))removed++;}if(removed==0)continue;
                var objects=c.Array<CopiedPdfObject>(batch.Objects.Length-removed,IntPtr.Size);int o=0;foreach(var obj in batch.Objects){c.Work();if(!Retire(obj))objects[o++]=obj;}rows[at++]=(batch,objects);
                storage=checked(storage+ImportArrayStorage(batch.Objects.Length,IntPtr.Size));
            }
            c.Work(checked(rowCount+1L));c.Reserve(128);return new(rows,count,storage);
        }
        finally{if(frames is not null)Array.Clear(frames);obsolete.Clear();reachable.Clear();seen.Clear();if(scratch!=0)c.Release(scratch);}
        bool Retire(CopiedPdfObject obj){if(seen.Contains(obj))return false;foreach(var old in obsolete){c.Work();if(ReferenceEquals(old,obj))return true;}return false;}
        void Reserve(long n){c.Reserve(n);scratch=checked(scratch+n);}
        void Grow(List<CopiedPdfObject> list){if(list.Count!=list.Capacity)return;int capacity=checked(Math.Max(4,list.Capacity*2));Reserve(ImportArrayStorage(capacity,IntPtr.Size));c.Work(capacity);list.Capacity=capacity;}
        void Visit(CopiedPdfValue root)
        {
            int depth=1;frames![0]=new(){Value=root};
            try
            {
                while(depth!=0)
                {
                    c.Work();ref var frame=ref frames[depth-1];var value=frame.Value;
                    if(frame.Next==0&&value.Kind==CopiedPdfKind.Reference)
                    {var obj=value.Target??throw new InvalidOperationException("An annotation resource is unbound.");if(!seen.Contains(obj)){Reserve(96);seen.Add(obj);Grow(reachable);reachable.Add(obj);}}
                    CopiedPdfValue? child=value.Kind switch{CopiedPdfKind.Array=>frame.Next<value.Items.Length?value.Items[frame.Next++]:null,CopiedPdfKind.Dictionary=>frame.Next<value.Entries.Length?value.Entries[frame.Next++].Value:null,_=>null};
                    if(child is null){frames[--depth]=default;continue;}if(depth==frames.Length)throw c.Unsupported();frames[depth++]=new(){Value=child};
                }
            }
            finally{if(depth!=0)Array.Clear(frames,0,depth);}
        }
    }

    private long AnnotationNavigationObjectCount(AnnotationCandidate c,NavigationPageLinks? replaced,int newLinkCount)
    {
        long count=newLinkCount+(navigationNames.Length==0?0:1)+(navigationLabels.Length==0?0:1)+(navigationBookmarks.Length==0?0:1);
        for(var row=navigationLinks;row is not null;row=row.Next){c.Work();if(!ReferenceEquals(row,replaced))count=checked(count+row.Links.Length);}
        int capacity=Math.Min(NavigationDepthLimit,NavigationNodeLimit);long storage=ImportArrayStorage(capacity,16);c.Reserve(storage);c.Work(2L*capacity);var frames=new NavigationVisitFrame[capacity];
        try
        {
            int depth=0;frames[0].Items=navigationBookmarks;
            while(depth>=0){c.Work();ref var frame=ref frames[depth];if(frame.Next==frame.Items!.Length){frames[depth--]=default;continue;}var item=frame.Items[frame.Next++];count=checked(count+1);if(item.Children.Length==0)continue;if(++depth>=frames.Length)throw ContentLimit("MaxNavigationDepth",c.Operation.Name);frames[depth].Items=item.Children;}
            return count;
        }
        finally{Array.Clear(frames);c.Release(storage);}
    }

}
