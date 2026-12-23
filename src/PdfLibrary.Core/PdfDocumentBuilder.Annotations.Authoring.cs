using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public int AddAnnotation(int pageIndex, PdfAnnotationDefinition annotation, CancellationToken cancellationToken = default)
        => EditAnnotation(pageIndex, -1, annotation, nameof(AddAnnotation), cancellationToken);

    public void ReplaceAnnotation(int pageIndex, int annotationIndex, PdfAnnotationDefinition annotation, CancellationToken cancellationToken = default)
        => EditAnnotation(pageIndex, annotationIndex, annotation, nameof(ReplaceAnnotation), cancellationToken);

    public void RemoveAnnotation(int pageIndex, int annotationIndex, CancellationToken cancellationToken = default)
        => EditAnnotation(pageIndex, annotationIndex, null, nameof(RemoveAnnotation), cancellationToken);

    private int EditAnnotation(int pageIndex, int annotationIndex, PdfAnnotationDefinition? annotation, string name, CancellationToken token)
    {
        bool remove = name == nameof(RemoveAnnotation);
        bool preserveAssociatedLinkIdentity = false;
        AssociatedObjectRemovalPlan? associatedObjectRemoval = null;
        AuthoredStructurePage? linkAppearanceRemap = null;
        AuthoredStructurePage? markupAppearanceRemap = null;
        CopiedPdfObject? replacementMarkupAppearance = null;
        using var operation = PatternOperation.Begin(this, name, token, AuthorizationAccess.Annotation);
        var c = new AnnotationCandidate(this, operation); c.Reserve(2048);
        var page = PageAt(pageIndex); var old = CurrentAnnotationSlots(c, page);
        bool add = name == nameof(AddAnnotation);
        if (!add && (annotationIndex < 0 || annotationIndex >= old.Length)) throw new ArgumentOutOfRangeException(nameof(annotationIndex));
        if (authoredStructure is not null
            && !(add && (annotation is PdfMarkupAnnotationDefinition or PdfLinkAnnotationDefinition)))
        {
            if ((name is nameof(ReplaceAnnotation) or nameof(RemoveAnnotation))
                && old[annotationIndex].Link is null
                && old[annotationIndex].Annotation is { } replaceable
                && AnnotationMarkupMetadata.IsMarkup(replaceable.Info))
            {
                if (remove)
                {
                    var appearanceScope=StageMarkupAnnotationRemovalCompatibility(operation,page,replaceable);
                    associatedObjectRemoval = StageAssociatedObjectRemoval(operation,page,replaceable.Native,"Annot",appearanceScope);
                }
                else
                    markupAppearanceRemap = StageMarkupAnnotationReplacementCompatibility(operation, page, replaceable);
                if (remove)
                {
                    for (int replyIndex = 0; replyIndex < old.Length; replyIndex++)
                    {
                        operation.Charge(1);
                        if (replyIndex != annotationIndex
                            && AnnotationMarkupMetadata.Reply(SnapshotAnnotation(c, old, replyIndex)) == annotationIndex)
                            throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
                    }
                }
            }
            else if (remove && old[annotationIndex].Link is { } link)
            {
                var appearanceScope=StageLinkAnnotationAppearanceCompatibility(operation,page,link);
                associatedObjectRemoval = StageAssociatedObjectRemoval(operation,page,link.StructureIdentity??link,"Link",appearanceScope);
            }
            else if (name == nameof(ReplaceAnnotation) && old[annotationIndex].Link is { } replaceableLink)
            {
                preserveAssociatedLinkIdentity = RequireLinkAnnotationReplacementCompatibility(operation, replaceableLink);
                linkAppearanceRemap = StageLinkAnnotationAppearanceCompatibility(operation,page,replaceableLink);
            }
            else
                RequireUntaggedAnnotationEdit(operation);
        }
        if(annotation is PdfLinkAnnotationDefinition||!add&&old[annotationIndex].Link is not null)
        {
            int linkResult = EditAnnotationLink(c,page,old,annotationIndex,annotation,name,token,preserveAssociatedLinkIdentity,associatedObjectRemoval,linkAppearanceRemap);
            if (authoredStructure is not null) InvalidateStructureAuthoringClaim();
            return linkResult;
        }
        OwnedAnnotation? previous = null; CopiedPdfObject? oldPopup = null;
        if (!add)
        {
            previous = old[annotationIndex].Annotation;
            if (previous is null||!AnnotationMarkupMetadata.IsMarkup(previous.Info)) throw c.Unsupported();
            RequireAnnotationEditable(c, previous, old);
            oldPopup = FormEntry(previous.Native.FormOutputValue ?? previous.Native.Value, "Popup")?.Target;
        }
        if (!remove) ArgumentNullException.ThrowIfNull(annotation);
        if (!remove && annotation is not (PdfTextAnnotationDefinition or PdfHighlightAnnotationDefinition or PdfUnderlineAnnotationDefinition or PdfStrikeOutAnnotationDefinition or PdfSquigglyAnnotationDefinition or PdfInkAnnotationDefinition or PdfLineAnnotationDefinition or PdfSquareAnnotationDefinition or PdfPolygonAnnotationDefinition or PdfPolyLineAnnotationDefinition or PdfStampAnnotationDefinition or PdfCircleAnnotationDefinition)) throw new ArgumentException("An admitted annotation definition is required.", nameof(annotation));
        if(!remove&&previous is not null&&!SameSubtype(previous.Info,annotation!))
            throw new ArgumentException("Whole replacement requires the same annotation subtype.",nameof(annotation));
        int removed = previous is null ? 0 : 1;
        if (oldPopup is not null) { foreach (var slot in old) { c.Work(); if (ReferenceEquals(slot.Annotation?.Native, oldPopup)) { RequireAnnotationEditable(c, slot.Annotation!, old); removed++; } } }
        int inserted = remove ? 0 : ((PdfMarkupAnnotationDefinition)annotation!).Popup is null ? 1 : 2;
        int count = checked(old.Length - removed + inserted);
        RequireCapacity(options.MaxAnnotationsPerPage, count, "MaxAnnotationsPerPage", operation.Name);
        var next = c.Array<AnnotationSlot>(count, IntPtr.Size); int at = 0, result = add ? old.Length : annotationIndex;
        var objects = new List<CopiedPdfObject>(); c.Reserve(128 + ImportArrayStorage(8, IntPtr.Size)); objects.Capacity = 8;
        CopiedPdfBatch? batch = null; CopiedPdfValue? replacementBody = null, replacementOutput = null;
        (OwnedAnnotation Note, OwnedAnnotation? Popup)? authored = null;
        long payload=0;
        if (!remove)
        {
            c.Reserve(512+ImportArrayStorage(0,16)); batch = new([], []);
            long buildStart=c.Storage;
            authored = annotation switch {
                PdfTextAnnotationDefinition note=>BuildAnnotationNote(c,page,note,batch,objects,previous?.Native),
                PdfHighlightAnnotationDefinition highlight=>BuildAnnotationHighlight(c,page,highlight,batch,objects,previous?.Native),
                PdfUnderlineAnnotationDefinition line=>BuildAnnotationUnderline(c,page,line,batch,objects,previous?.Native),
                PdfStrikeOutAnnotationDefinition strike=>BuildAnnotationStrikeOut(c,page,strike,batch,objects,previous?.Native),
                PdfSquigglyAnnotationDefinition squiggly=>BuildAnnotationSquiggly(c,page,squiggly,batch,objects,previous?.Native),
                PdfPolygonAnnotationDefinition polygon=>BuildAnnotationPolygon(c,page,polygon,batch,objects,previous?.Native),
                PdfPolyLineAnnotationDefinition polyline=>BuildAnnotationPolyLine(c,page,polyline,batch,objects,previous?.Native),
                PdfStampAnnotationDefinition stamp=>BuildAnnotationMarkup(c,page,stamp,batch,objects,previous?.Native,null),
                PdfCircleAnnotationDefinition circle=>BuildAnnotationCircle(c,page,circle,batch,objects,previous?.Native),
                PdfSquareAnnotationDefinition square=>BuildAnnotationSquare(c,page,square,batch,objects,previous?.Native),
                PdfLineAnnotationDefinition line=>BuildAnnotationLine(c,page,line,batch,objects,previous?.Native),
                PdfInkAnnotationDefinition ink=>BuildAnnotationInk(c,page,ink,batch,objects,previous?.Native),
                _=>throw c.Unsupported()
            };
            replacementBody = authored.Value.Note.Native.Value; replacementOutput = authored.Value.Note.Native.FormOutputValue;
            if (markupAppearanceRemap is not null)
            {
                var appearanceDictionary = FormEntry(authored.Value.Note.Native.Value, "AP");
                if (appearanceDictionary is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 }
                    || FormEntry(appearanceDictionary, "N") is not { Kind: CopiedPdfKind.Reference, Target: { } candidateAppearance }
                    || candidateAppearance.SourceObject is not null
                    || candidateAppearance.StreamKind != CopiedPdfStreamKind.Appearance
                    || candidateAppearance.Stream is null
                    || !candidateAppearance.FormAppearanceCurrent
                    || !candidateAppearance.FormAppearanceCanonical
                    || FormEntry(candidateAppearance.Value, "Filter") is not null
                    || FormEntry(candidateAppearance.Value, "DecodeParms") is not null
                    || ReferenceEquals(candidateAppearance, markupAppearanceRemap.Stream))
                    throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
                bool candidateOwned = false;
                foreach (var candidate in objects)
                {
                    operation.Charge(1);
                    if (ReferenceEquals(candidate, candidateAppearance)) candidateOwned = true;
                }
                if (!candidateOwned) throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
                replacementMarkupAppearance = candidateAppearance;
                candidateAppearance.AnnotationCommands = checked(candidateAppearance.AnnotationCommands + 2);
                var previousAppearance = markupAppearanceRemap.Stream as CopiedPdfObject
                    ?? throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
                long wrappedLength = checked((long)candidateAppearance.Stream.Length
                    + MarkupNormalStructurePrefix.Length + MarkupNormalStructureSuffix.Length);
                RequireCapacity(options.MaxContentBytesPerStream, wrappedLength, "MaxContentBytesPerStream", operation.Name);
                RequireCapacity(options.MaxAnnotationAppearanceBytes, wrappedLength, "MaxAnnotationAppearanceBytes", operation.Name);
                long totalAppearanceBytes = GetFormAppearanceBytes(operation);
                if (previousAppearance.Stream is null)
                    throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-043");
                totalAppearanceBytes = checked(totalAppearanceBytes + wrappedLength);
                RequireCapacity(options.MaxFormAppearanceBytes, totalAppearanceBytes, "MaxFormAppearanceBytes", operation.Name);
                RequireCapacity(options.MaxAnnotationAppearanceBytes, totalAppearanceBytes, "MaxAnnotationAppearanceBytes", operation.Name);
            }
            // Existing semantic identity is committed only after the entire candidate succeeds.
            if (previous is not null)
            {
                var staged = authored.Value.Note;
                c.Reserve(256); authored = (new(previous.Batch, previous.Native, staged.Info, staged.Optional), authored.Value.Popup);
                if (authored.Value.Popup is { } child)
                {
                    child.Native.FormOutputValue = AnnotationReplaceEntry(c, child.Native.FormOutputValue!, "Parent", c.Ref(previous.Native));
                }
                objects.Remove(staged.Native);c.Release(256);
            }
            payload=c.Storage-buildStart-256L*objects.Count-256L*((c.StampResources?.PendingFonts.Length??0)+(c.StampResources?.PendingImage is null?0:1));
        }
        bool insertedAtOld = false;
        for (int i = 0; i < old.Length; i++)
        {
            c.Work(); var slot = old[i];
            if (!add && i == annotationIndex)
            { if (authored is { } newNote) { result = at; Insert(newNote); } insertedAtOld = true; continue; }
            if (oldPopup is not null && ReferenceEquals(slot.Annotation?.Native, oldPopup)) continue;
            next[at++] = slot;
        }
        if (add && authored is { } appended) { result = at; Insert(appended); }
        if (!add && !insertedAtOld) throw new InvalidOperationException();
        foreach (var slot in next)
        {
            c.Work(); if (slot.Annotation?.Info.Name is not { } unique) continue;
            int matches = 0; foreach (var other in next) { c.Work(unique.Length + 1L); if (other.Annotation?.Info.Name == unique || other.Annotation is null && other.Source?.Name == unique) matches++; }
            if (matches != 1) throw new ArgumentException("Annotation names must be unique on their page.", "annotation");
        }
        var addedObjects = c.Array<CopiedPdfObject>(objects.Count, IntPtr.Size);
        for (int i = 0; i < addedObjects.Length; i++) { c.Work(); addedObjects[i] = objects[i]; addedObjects[i].Index = i; }
        if (batch is not null) batch.Objects = addedObjects;
        using (var quotaOperation = PatternOperation.Borrow(this, name, c.Work, c.Reserve, c.Release, operation.Check))
            MeasureAnnotationCandidate(new AnnotationCandidate(this, quotaOperation), page, next, previous?.Native, replacementBody, token: token);
        long slotStorage=ImportArrayStorage(next.Length,IntPtr.Size)+128L*next.Length;
        long newUses=256L*((c.StampResources?.PendingFonts.Length??0)+(c.StampResources?.PendingImage is null?0:1));
        long transient=c.Storage-payload-256L*addedObjects.Length-newUses-(batch is null?0:512+ImportArrayStorage(0,16))-ImportArrayStorage(addedObjects.Length,IntPtr.Size)-slotStorage;
        if(batch is null)transient+=ImportArrayStorage(addedObjects.Length,IntPtr.Size);
        var retirement=StageAnnotationRetirement(c,page,next,previous?.Native,replacementBody,replacementOutput,batch,payload,slotStorage,transient);
        RequireCapacity(options.MaxIndirectObjects,2L+pageCount+retirement.Objects+retirement.FontObjects+retirement.ImageObjects+contentPageCount+ScaleObjectCount,"MaxIndirectObjects",operation.Name);
        RequireCapacity(options.MaxFonts,(long)retirement.FontCount+retirement.CopiedFonts,"MaxFonts",operation.Name);
        RequireCapacity(options.MaxImages,(long)retirement.ImageCount+retirement.CopiedImages,"MaxImages",operation.Name);
        if(c.StampResources is not null)
        {
            long preflightStart=c.Storage;
            PreflightAnnotationStampResources(c,page,next,previous?.Native,replacementBody,objects,token,retirement);
            retirement.Released+=c.Storage-preflightStart;
        }
        var plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
            changedPage:page,candidateAnnotations:next,
            valueFor:obj=>ReferenceEquals(obj,previous?.Native)&&replacementBody is not null?replacementBody:obj.Value,
            outputFor:obj=>ReferenceEquals(obj,previous?.Native)?replacementOutput:obj.FormOutputValue);
        using var structureRevisions=associatedObjectRemoval is null?null:StageStructureAttributeRevisionScope(operation.Charge,
            operation.Check,operation.Name,node=>ReferenceEquals(node,associatedObjectRemoval.Owner),associatedObjectRemoval.ProposedNodes);
        operation.Check();operation.Commit();associatedObjectRemoval?.Apply(this,operation,structureRevisions);
        c.StampResources?.Publish();
        if (previous is not null && replacementBody is not null) { previous.Native.Value = replacementBody; previous.Native.FormOutputValue = replacementOutput; }
        retirement.Apply();
        if (markupAppearanceRemap is not null)
        {
            markupAppearanceRemap.Stream = replacementMarkupAppearance!;
            markupAppearanceRemap.AppearanceItem!.Stream = replacementMarkupAppearance;
        }
        page.AnnotationOrder = next; annotationOwnerActive = true;
        plaintext?.Apply();
        if (authoredStructure is not null) InvalidateStructureAuthoringClaim();
        return result;

        void Insert((OwnedAnnotation Note, OwnedAnnotation? Popup) pair)
        { c.Reserve(128); next[at++] = new(null, null, pair.Note); if (pair.Popup is { } popup) { c.Reserve(128); next[at++] = new(null, null, popup); } }
        static bool SameSubtype(PdfAnnotationInfo info,PdfAnnotationDefinition definition)=>(info,definition) is
            (PdfTextAnnotationInfo,PdfTextAnnotationDefinition) or (PdfHighlightAnnotationInfo,PdfHighlightAnnotationDefinition) or (PdfUnderlineAnnotationInfo,PdfUnderlineAnnotationDefinition) or (PdfStrikeOutAnnotationInfo,PdfStrikeOutAnnotationDefinition) or (PdfSquigglyAnnotationInfo,PdfSquigglyAnnotationDefinition) or (PdfInkAnnotationInfo,PdfInkAnnotationDefinition) or (PdfLineAnnotationInfo,PdfLineAnnotationDefinition) or (PdfSquareAnnotationInfo,PdfSquareAnnotationDefinition) or (PdfPolygonAnnotationInfo,PdfPolygonAnnotationDefinition) or (PdfPolyLineAnnotationInfo,PdfPolyLineAnnotationDefinition) or (PdfStampAnnotationInfo,PdfStampAnnotationDefinition) or (PdfCircleAnnotationInfo,PdfCircleAnnotationDefinition);
    }

    private void RequireAnnotationEditable(AnnotationCandidate c, OwnedAnnotation annotation, AnnotationSlot[] slots)
    {
        if ((annotation.Info.Flags & (PdfAnnotationFlags.Locked | PdfAnnotationFlags.LockedContents)) != 0)
            throw new InvalidOperationException("The annotation is locked.");
        if (AnnotationMarkupMetadata.Reply(annotation.Info) is not null||annotation.Info is PdfTextAnnotationInfo { StateModel: not null })
            throw new InvalidOperationException("Reply and state members require their owning group operation.");
        foreach (var slot in slots)
        {
            c.Work(); if (slot.Annotation is not { } other) continue;
            if (ReferenceEquals(FormEntry(other.Native.FormOutputValue ?? other.Native.Value, "IRT")?.Target, annotation.Native))
                throw new InvalidOperationException("An annotation with inbound replies cannot be edited independently.");
        }
    }

    private (OwnedAnnotation Note, OwnedAnnotation? Popup) BuildAnnotationNote(AnnotationCandidate c, Page page,
        PdfTextAnnotationDefinition input, CopiedPdfBatch batch, List<CopiedPdfObject> objects, CopiedPdfObject? replaced)
        =>BuildAnnotationMarkup(c,page,input,batch,objects,replaced,null);

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationHighlight(AnnotationCandidate c,Page page,
        PdfHighlightAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var geometry=AnnotationMarkupQuadGeometry.CaptureAuthoring(input.Rectangle,input.Quads,c.Reserve,c.Release,c.Work,c.Point);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,geometry);
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationUnderline(AnnotationCandidate c,Page page,
        PdfUnderlineAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var line=AnnotationUnderlineGeometry.CaptureAuthoring(input.Rectangle,input.Quads,input.StrokeWidth,c.Reserve,c.Release,c.Work,c.Point);
        c.Reserve(256);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,line.Geometry,
            (color,emit)=>AnnotationUnderlineAppearance.Write(line,color,input.Opacity,emit,c.Work));
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationStrikeOut(AnnotationCandidate c,Page page,
        PdfStrikeOutAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var line=AnnotationStrikeOutGeometry.CaptureAuthoring(input.Rectangle,input.Quads,input.StrokeWidth,c.Reserve,c.Release,c.Work,c.Point);
        c.Reserve(256);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,line.Geometry,
            (color,emit)=>AnnotationStrikeOutAppearance.Write(line,color,input.Opacity,emit,c.Work));
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationSquiggly(AnnotationCandidate c,Page page,
        PdfSquigglyAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var wave=AnnotationSquigglyGeometry.CaptureAuthoring(input.Rectangle,input.Quads,input.StrokeWidth,
            input.SquiggleAmplitude,input.SquiggleWavelength,c.Reserve,c.Release,c.Work,c.Point,limit=>ContentLimit(limit,c.Operation.Name));
        c.Reserve(256);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,wave.Geometry,
            (color,emit)=>AnnotationSquigglyAppearance.Write(wave,color,input.Opacity,emit,c.Work),wave.EmittedPoints);
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationInk(AnnotationCandidate c,Page page,
        PdfInkAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var ink=AnnotationInkGeometry.CaptureAuthoring(input.Rectangle,input.Strokes,input.Border,c.Reserve,c.Release,c.Work,c.Point);
        c.Reserve(256);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,null,
            (color,emit)=>AnnotationInkAppearance.Write(ink,color,input.Opacity,emit,c.Work),inkGeometry:ink);
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationLine(AnnotationCandidate c,Page page,
        PdfLineAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var line=AnnotationLineGeometry.CaptureAuthoring(input.Rectangle,input.Start,input.End,input.Border,input.StartEnding,input.EndEnding,c.Reserve,c.Release,c.Work,c.Point);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,null,lineGeometry:line);
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationSquare(AnnotationCandidate c,Page page,
        PdfSquareAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var shape=AnnotationShapeGeometry.CaptureAuthoring(input.Rectangle,input.Border,false,c.Reserve,c.Release,c.Work,c.Point);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,null,shapeGeometry:shape);
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationCircle(AnnotationCandidate c,Page page,
        PdfCircleAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var shape=AnnotationShapeGeometry.CaptureAuthoring(input.Rectangle,input.Border,true,c.Reserve,c.Release,c.Work,c.Point);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,null,shapeGeometry:shape);
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationPolygon(AnnotationCandidate c,Page page,
        PdfPolygonAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var path=AnnotationLineGeometry.CapturePathAuthoring(input.Rectangle,input.Vertices,true,input.Border,PdfLineEndingStyle.None,PdfLineEndingStyle.None,c.Reserve,c.Release,c.Work,c.Point);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,null,lineGeometry:path);
    }

    private (OwnedAnnotation Note,OwnedAnnotation? Popup) BuildAnnotationPolyLine(AnnotationCandidate c,Page page,
        PdfPolyLineAnnotationDefinition input,CopiedPdfBatch batch,List<CopiedPdfObject> objects,CopiedPdfObject? replaced)
    {
        var path=AnnotationLineGeometry.CapturePathAuthoring(input.Rectangle,input.Vertices,false,input.Border,input.StartEnding,input.EndEnding,c.Reserve,c.Release,c.Work,c.Point);
        return BuildAnnotationMarkup(c,page,input,batch,objects,replaced,null,lineGeometry:path);
    }

    private (OwnedAnnotation Note, OwnedAnnotation? Popup) BuildAnnotationMarkup(AnnotationCandidate c, Page page,
        PdfMarkupAnnotationDefinition input, CopiedPdfBatch batch, List<CopiedPdfObject> objects, CopiedPdfObject? replaced,AnnotationQuadGeometryPlan? geometry,
        Action<PdfAnnotationColor,Action<string>>? linePaint=null,long prechargedProgramPoints=0,AnnotationInkGeometryPlan? inkGeometry=null,AnnotationLineGeometryPlan? lineGeometry=null,AnnotationShapeGeometryPlan? shapeGeometry=null)
    {
        var text=input as PdfTextAnnotationDefinition;
        if(input is PdfStampAnnotationDefinition stampDefinition&&!Enum.IsDefined(stampDefinition.StampName))throw new ArgumentOutOfRangeException("annotation");
        if (text is not null&&!Enum.IsDefined(text.Icon) || ((uint)input.Flags & ~1023u) != 0) throw new ArgumentOutOfRangeException("annotation");
        if (input.Opacity is < 0 or > 1) throw new ArgumentException("Invalid annotation opacity.", "annotation");
        var rect = Box(input.Rectangle); string? contents = c.Copy(input.Contents), rich = c.Copy(input.RichTextXml);
        var paintBox=shapeGeometry?.Rectangle??lineGeometry?.Rectangle??inkGeometry?.Rectangle??geometry?.LocalRectangle??rect;
        if (contents is not null) foreach (char ch in contents)
        { c.Work(); if (ch is '\n' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029') throw new ArgumentException("Use CR paragraph separators in annotation contents.", "annotation"); }
        string? author = c.Copy(input.Author), subject = c.Copy(input.Subject), created = c.Copy(input.CreationDate), modified = c.Copy(input.ModifiedDate), unique = c.Copy(input.Name);
        if (created is not null && !AttachmentMetadataData.ValidDate(created, c.Work)) throw new ArgumentException("Invalid annotation creation date.", "annotation");
        if (rich is not null)
        {
            c.Reserve(256); var validation = new PdfFormRichText(rich, "");
            FormRichTextValidation.Validate(validation, options.MaxAnnotationTextBytes, options.MaxAnnotationDepth, 7,
                c.Reserve, c.Work, () => c.Node(), () => new ArgumentException("Unsupported rich comment markup.", "annotation"),
                () => new ArgumentException("Invalid rich comment markup.", "annotation"), limit => ContentLimit(limit == "MaxFormDepth" ? "MaxAnnotationDepth" : limit, c.Operation.Name));
        }
        bool yellowDefault=input is PdfTextAnnotationDefinition or PdfHighlightAnnotationDefinition;
        var components = input.Color?.Components; int componentCount = components?.Count ?? (yellowDefault?3:1);
        if (componentCount is not (0 or 1 or 3 or 4)) throw new ArgumentException("Invalid annotation color.", "annotation");
        var colorValues = c.Array<double>(componentCount, sizeof(double));
        for (int i = 0; i < componentCount; i++) { c.Work(); double v = components is null ? yellowDefault&&i<2?1:0 : components[i]; if (!double.IsFinite(v) || v is < 0 or > 1) throw new ArgumentException("Invalid annotation color.", "annotation"); colorValues[i] = v; }
        c.Reserve(128); var color = new PdfAnnotationColor(colorValues, true);
        PdfAnnotationColor? interiorColor=null;
        var suppliedInterior=input switch{PdfLineAnnotationDefinition line=>line.InteriorColor,PdfSquareAnnotationDefinition square=>square.InteriorColor,PdfPolygonAnnotationDefinition polygon=>polygon.InteriorColor,PdfPolyLineAnnotationDefinition polyline=>polyline.InteriorColor,PdfCircleAnnotationDefinition circle=>circle.InteriorColor,_=>null};
        if(suppliedInterior is { } interior)
        {
            int count=interior.Components.Count;if(count is not(0 or 1 or 3 or 4))throw new ArgumentException("Invalid interior color.","annotation");
            var values=c.Array<double>(count,sizeof(double));
            for(int i=0;i<count;i++){c.Work();double v=interior.Components[i];if(!double.IsFinite(v)||v is <0 or >1)throw new ArgumentException("Invalid interior color.","annotation");values[i]=v;}
            c.Reserve(128);interiorColor=new PdfAnnotationColor(values,true);
        }
        var stampResources=input is PdfStampAnnotationDefinition stampInput?PrepareAnnotationStamp(c,page,stampInput,color,objects):null;
        c.StampResources=stampResources;
        bool hasLinePaint=linePaint is not null||lineGeometry is not null||shapeGeometry is not null||stampResources is not null;
        OptionalContentBinding? optional = null; string? optionalId = c.Copy(input.OptionalContentMembershipId);
        if (optionalId is not null) { c.Reserve(128); optional = CaptureOptionalObjectBinding(optionalId, "annotation", c.Work, c.Operation.Name); }
        var native = Object(CopiedPdfStreamKind.None); long appearanceStart = c.Storage;
        var ap = Object(CopiedPdfStreamKind.Appearance);
        // Natural icon coordinates stay bounded; the ordinary AP extent maps
        // this box to the note Rect once, including its fixed-view dimensions.
        decimal width = 24, height = 24;
        c.Reserve(1024); string prefix = text is null?"":"q\n0 0 " + F(width) + " " + F(height) + " re W n\n/ANgs gs\n";
        long scratch=text is null?AnnotationHighlightAppearance.ScratchStorage:AnnotationNoteAppearance.ScratchStorage;
        c.Reserve(scratch); int length = prefix.Length + (text is null?0:2);
        Write(s => {
            c.Work(s.Length);long next=checked((long)length+s.Length);
            RequireCapacity(options.MaxAnnotationAppearanceBytes-c.AppearanceBytes,next,"MaxAnnotationAppearanceBytes",c.Operation.Name);
            RequireCapacity(options.MaxContentBytesPerStream,next,"MaxContentBytesPerStream",c.Operation.Name);
            if(next>Array.MaxLength)throw ContentLimit("MaxAccountedStorageBytes",c.Operation.Name);
            length=(int)next;
        });
        c.Appearance(length); RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", c.Operation.Name);
        var stream = c.Array<byte>(length, 1); int offset = 0; Emit(prefix);
        Write(Emit);if(text is not null)Emit("Q\n");
        c.Release(scratch); ap.Stream = stream;
        ap.FormAppearanceCurrent = true; ap.FormAppearanceCanonical = true;
        stampResources?.Finish(ap);
        int commands = 0, start = 0, currentDepth=0, maximumDepth=0; long programPoints = 0;
        for (int i = 0; i <= stream.Length; i++)
        {
            c.Work(); if (i != stream.Length && stream[i] > 32) continue;
            if (i > start)
            {
                var word = stream.AsSpan(start, i - start);
                if(word.SequenceEqual("q"u8)){currentDepth++;maximumDepth=Math.Max(maximumDepth,currentDepth);}
                else if(word.SequenceEqual("Q"u8)&&--currentDepth<0)throw new InvalidOperationException("Unbalanced annotation appearance.");
                if (stream[start] != '/' && stream[start] is >= (byte)'A' and <= (byte)'z' && stream[start] != '[') commands++;
                programPoints += word.SequenceEqual("m"u8) || word.SequenceEqual("l"u8) || word.SequenceEqual("h"u8) || word.SequenceEqual("s"u8) || word.SequenceEqual("b"u8) || word.SequenceEqual("b*"u8) ? 1
                    : word.SequenceEqual("c"u8) ? 3 : word.SequenceEqual("v"u8) || word.SequenceEqual("y"u8) ? 2 : word.SequenceEqual("re"u8) ? 4 : 0;
            }
            start = i + 1;
        }
        RequireCapacity(options.MaxContentCommandsPerPage, commands, "MaxContentCommandsPerPage", c.Operation.Name);
        if(currentDepth!=0)throw new InvalidOperationException("Unbalanced annotation appearance.");
        int graphicsDepth=maximumDepth;
        RequireCapacity(options.MaxGraphicsStateDepth, graphicsDepth, "MaxGraphicsStateDepth", c.Operation.Name);
        c.Point(checked(programPoints + 4 - Math.Min(programPoints,prechargedProgramPoints)));
        ap.AnnotationPoints = checked(programPoints + 4);
        ap.AnnotationCommands = commands; ap.AnnotationDepth = graphicsDepth;
        var gs = text is null?Dictionary(("Type",c.Name("ExtGState")),("BM",c.Name(!hasLinePaint?"Multiply":"Normal")),("CA",c.Number((double)input.Opacity)),("ca",c.Number((double)input.Opacity)))
            :Dictionary(("Type", c.Name("ExtGState")), ("CA", c.Number((double)input.Opacity)), ("ca", c.Number((double)input.Opacity)));
        CopiedPdfValue resources;
        if(stampResources is null)resources=Dictionary(("ExtGState",Dictionary(("ANgs",gs))));
        else
        {
            var source=stampResources.Resources;var resourceEntries=c.Array<CopiedPdfEntry>(source.Entries.Length+1,24);
            for(int i=0;i<source.Entries.Length;i++){c.Work();resourceEntries[i]=source.Entries[i];}
            resourceEntries[^1]=c.Entry("ExtGState",Dictionary(("ANgs",gs)));resources=c.Dict(resourceEntries);
        }
        ap.Value = Dictionary(("Type", c.Name("XObject")), ("Subtype", c.Name("Form")), ("FormType", c.Number(1)),
            ("BBox", c.Rectangle(text is null?paintBox:new(0, 0, (double)width, (double)height))), ("Resources", resources),
            ("Length", c.Number(stream.Length)));
        ap.FormAppearanceStorage = c.Storage - appearanceStart;
        var entries = c.Array<CopiedPdfEntry>(32, 24); int n = 0;
        Add("Type", c.Name("Annot")); Add("Subtype", c.Name(input switch{PdfTextAnnotationDefinition=>"Text",PdfHighlightAnnotationDefinition=>"Highlight",PdfUnderlineAnnotationDefinition=>"Underline",PdfStrikeOutAnnotationDefinition=>"StrikeOut",PdfSquigglyAnnotationDefinition=>"Squiggly",PdfInkAnnotationDefinition=>"Ink",PdfLineAnnotationDefinition=>"Line",PdfSquareAnnotationDefinition=>"Square",PdfPolygonAnnotationDefinition=>"Polygon",PdfPolyLineAnnotationDefinition=>"PolyLine",PdfStampAnnotationDefinition=>"Stamp",PdfCircleAnnotationDefinition=>"Circle",_=>throw c.Unsupported()})); Add("Rect", c.Rectangle(rect));
        Add("F", c.Number((uint)input.Flags));
        if(text is not null){Add("Name",c.Name(text.Icon.ToString()));Add("Open",c.Bool(text.Open));}
        if(input is PdfStampAnnotationDefinition stampName)Add("Name",c.Name(stampName.StampName.ToString()));
        PdfAnnotationQuad[]? highlightQuads=null;
        if(geometry is not null)
        {
            highlightQuads=c.Array<PdfAnnotationQuad>(geometry!.Quads.Count,IntPtr.Size);
            var values=c.Array<CopiedPdfValue>(checked(highlightQuads.Length*8),IntPtr.Size);
            for(int i=0;i<highlightQuads.Length;i++)
            {
                c.Work();var quad=highlightQuads[i]=geometry.Quads[i];int at=i*8;
                values[at]=c.Number(quad.P1.X);values[at+1]=c.Number(quad.P1.Y);values[at+2]=c.Number(quad.P2.X);values[at+3]=c.Number(quad.P2.Y);
                values[at+4]=c.Number(quad.P3.X);values[at+5]=c.Number(quad.P3.Y);values[at+6]=c.Number(quad.P4.X);values[at+7]=c.Number(quad.P4.Y);
            }
            Add("QuadPoints",c.Values(values));
        }
        IReadOnlyList<PdfAnnotationPoint>[]? inkStrokes=null;
        if(inkGeometry is not null)
        {
            inkStrokes=c.Array<IReadOnlyList<PdfAnnotationPoint>>(inkGeometry.Strokes.Count,IntPtr.Size);
            var paths=c.Array<CopiedPdfValue>(inkStrokes.Length,IntPtr.Size);
            for(int i=0;i<paths.Length;i++)
            {
                c.Work();var stroke=inkStrokes[i]=inkGeometry.Strokes[i];
                if(stroke.Count>Array.MaxLength/2)throw ContentLimit("MaxAccountedStorageBytes",c.Operation.Name);
                var values=c.Array<CopiedPdfValue>(2*stroke.Count,IntPtr.Size);
                for(int j=0;j<stroke.Count;j++){c.Work();values[2*j]=c.Number(stroke[j].X);values[2*j+1]=c.Number(stroke[j].Y);}
                paths[i]=c.Values(values);
            }
            Add("InkList",c.Values(paths));
        }
        if((inkGeometry?.Border??lineGeometry?.Border??shapeGeometry?.Border) is { } border)
        {
            var style=c.Array<CopiedPdfEntry>(border.DashPattern is null?3:4,24);
            style[0]=c.Entry("Type",c.Name("Border"));style[1]=c.Entry("W",c.Number((double)border.Width));
            style[2]=c.Entry("S",c.Name(border.Style==PdfAnnotationBorderStyle.Dashed?"D":"S"));
            if(border.DashPattern is { } dash)
            {
                c.Point(dash.Count);var values=c.Array<CopiedPdfValue>(dash.Count,IntPtr.Size);
                for(int i=0;i<values.Length;i++){c.Work();values[i]=c.Number((double)dash[i]);}
                style[3]=c.Entry("D",c.Values(values));
            }
            Add("BS",c.Dict(style));
        }
        if(lineGeometry is not null&&input is PdfLineAnnotationDefinition)
        {
            var endpoints=c.Array<CopiedPdfValue>(4,IntPtr.Size);endpoints[0]=c.Number(lineGeometry.Start.X);endpoints[1]=c.Number(lineGeometry.Start.Y);endpoints[2]=c.Number(lineGeometry.End.X);endpoints[3]=c.Number(lineGeometry.End.Y);Add("L",c.Values(endpoints));
            var endings=c.Array<CopiedPdfValue>(2,IntPtr.Size);endings[0]=c.Name(AnnotationLineEndingNames.Name(lineGeometry.StartEnding));endings[1]=c.Name(AnnotationLineEndingNames.Name(lineGeometry.EndEnding));Add("LE",c.Values(endings));
        }
        if(lineGeometry is not null&&input is (PdfPolygonAnnotationDefinition or PdfPolyLineAnnotationDefinition))
        {
            var vertices=lineGeometry.Paths[0].Points;if(vertices.Count>Array.MaxLength/2)throw ContentLimit("MaxAccountedStorageBytes",c.Operation.Name);
            var values=c.Array<CopiedPdfValue>(2*vertices.Count,IntPtr.Size);
            for(int i=0;i<vertices.Count;i++){c.Work();values[2*i]=c.Number(vertices[i].X);values[2*i+1]=c.Number(vertices[i].Y);}Add("Vertices",c.Values(values));
            if(input is PdfPolyLineAnnotationDefinition)
            {var endings=c.Array<CopiedPdfValue>(2,IntPtr.Size);endings[0]=c.Name(AnnotationLineEndingNames.Name(lineGeometry.StartEnding));endings[1]=c.Name(AnnotationLineEndingNames.Name(lineGeometry.EndEnding));Add("LE",c.Values(endings));}
        }
        if(interiorColor is not null){var values=c.Array<CopiedPdfValue>(interiorColor.Components.Count,IntPtr.Size);for(int i=0;i<values.Length;i++){c.Work();values[i]=c.Number(interiorColor.Components[i]);}Add("IC",c.Values(values));}
        Add("CA", c.Number((double)input.Opacity)); var cc = c.Array<CopiedPdfValue>(colorValues.Length, IntPtr.Size);
        for (int i = 0; i < cc.Length; i++) cc[i] = c.Number(colorValues[i]); Add("C", c.Values(cc));
        Add("AP", Dictionary(("N", c.Ref(ap))));
        Optional("Contents", contents); Optional("T", author); Optional("Subj", subject); Optional("CreationDate", created); Optional("M", modified); Optional("NM", unique); Optional("RC", rich);
        var exact = c.Array<CopiedPdfEntry>(n, 24); for (int i = 0; i < n; i++) { c.Work(); exact[i] = entries[i]; } native.Value = c.Dict(exact);
        native.FormOutputValue = AnnotationOutput(c, native.Value, page);
        if (optional is not null)
        { c.Reserve(256); var proxy = new CopiedPdfObject(-1, CopiedPdfStreamKind.None) { AnnotationOptionalIdentity = optional }; native.FormOutputValue = AnnotationReplaceEntry(c, native.FormOutputValue, "OC", c.Ref(proxy)); }
        c.Reserve(512); var appearance = new PdfAnnotationAppearanceInfo(true, false, false, false, null, []);
        var common = new PdfAnnotationCommonInfo(0, rect, input.Flags, unique, contents, modified, optionalId, appearance){BorderStyle=inkGeometry?.Border??lineGeometry?.Border??shapeGeometry?.Border};
        OwnedAnnotation? popup = null;
        if (input.Popup is { } supplied)
        {
            var box = Box(supplied.Rectangle); var child = Object(CopiedPdfStreamKind.None);
            child.Value = Dictionary(("Type", c.Name("Annot")), ("Subtype", c.Name("Popup")), ("Rect", c.Rectangle(box)), ("F", c.Number((uint)input.Flags)), ("Open", c.Bool(supplied.Open)));
            child.FormOutputValue = AnnotationReplaceEntry(c, AnnotationOutput(c, child.Value, page), "Parent", c.Ref(replaced ?? native));
            native.FormOutputValue = AnnotationReplaceEntry(c, native.FormOutputValue, "Popup", c.Ref(child));
            c.Reserve(512); popup = new(batch, child, new PdfPopupAnnotationInfo(new(0, box, input.Flags, null, null, null, null, new(false, false, false, false, null, [])), 0, supplied.Open));
        }
        PdfAnnotationInfo info=input switch {
            PdfTextAnnotationDefinition=>new PdfTextAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,text!.Icon.ToString(),text.Open,popup is null?null:0,null,null,null,null),
            PdfHighlightAnnotationDefinition=>new PdfHighlightAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,highlightQuads!,popup is null?null:0,null,null),
            PdfUnderlineAnnotationDefinition=>new PdfUnderlineAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,highlightQuads!,popup is null?null:0,null,null,null),
            PdfStrikeOutAnnotationDefinition=>new PdfStrikeOutAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,highlightQuads!,popup is null?null:0,null,null,null),
            PdfSquigglyAnnotationDefinition=>new PdfSquigglyAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,highlightQuads!,popup is null?null:0,null,null,null),
            PdfPolygonAnnotationDefinition=>new PdfPolygonAnnotationInfo(common,lineGeometry!.Paths[0].Points,author,subject,created,rich,null,(double)input.Opacity,color,interiorColor,null,null,false,null,null,popup is null?null:0,null,null,null),
            PdfPolyLineAnnotationDefinition=>new PdfPolyLineAnnotationInfo(common,lineGeometry!.Paths[0].Points,author,subject,created,rich,null,(double)input.Opacity,color,interiorColor,AnnotationLineEndingNames.Name(lineGeometry.StartEnding),AnnotationLineEndingNames.Name(lineGeometry.EndEnding),false,null,null,popup is null?null:0,null,null,null),
            PdfStampAnnotationDefinition stamp=>new PdfStampAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,stamp.StampName.ToString(),popup is null?null:0,null,null,null),
            PdfCircleAnnotationDefinition=>new PdfCircleAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,interiorColor,null,false,null,null,popup is null?null:0,null,null,null),
            PdfSquareAnnotationDefinition=>new PdfSquareAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,interiorColor,null,false,null,null,popup is null?null:0,null,null,null),
            PdfLineAnnotationDefinition=>new PdfLineAnnotationInfo(common,lineGeometry!.Start,lineGeometry.End,author,subject,created,rich,null,(double)input.Opacity,color,interiorColor,AnnotationLineEndingNames.Name(lineGeometry.StartEnding),AnnotationLineEndingNames.Name(lineGeometry.EndEnding),null,null,null,null,null,null,null,popup is null?null:0,null,null,null),
            PdfInkAnnotationDefinition=>new PdfInkAnnotationInfo(common,author,subject,created,rich,null,(double)input.Opacity,color,inkStrokes!,popup is null?null:0,null,null,null),
            _=>throw c.Unsupported()
        };
        return(new(batch,native,info,optional),popup);

        void Write(Action<string> emit)
        {
            if(text is not null)AnnotationNoteAppearance.Write(text.Icon,width,height,color,input.Opacity,emit,c.Work);
            else if(!hasLinePaint)AnnotationHighlightAppearance.Write(geometry!,color,input.Opacity,"ANgs",emit,c.Work);
            else {
                emit("q\n");Point(paintBox.Left,paintBox.Bottom," m\n");Point(paintBox.Right,paintBox.Bottom," l\n");
                Point(paintBox.Right,paintBox.Top," l\n");Point(paintBox.Left,paintBox.Top," l\n");emit("h W n\n/ANgs gs\n");
                if(stampResources is not null)stampResources.Write(emit);
                else if(shapeGeometry is not null)AnnotationShapeAppearance.Write(shapeGeometry,color,interiorColor,input.Opacity,emit,c.Work);
                else if(lineGeometry is not null)AnnotationLineAppearance.Write(lineGeometry,color,interiorColor,input.Opacity,emit,c.Work);
                else linePaint!(color,emit);emit("Q\n");
            }
            void Point(double x,double y,string op){Number(x);emit(" ");Number(y);emit(op);}
            void Number(double value){Span<char> buffer=stackalloc char[350];int n=NavigationNumberData.Format(value,buffer,c.Work);emit(new string(buffer[..n]));}
        }

        PdfPageBox Box(PdfPageBox r)
        { c.Reserve(128); c.Point(4); if (!double.IsFinite(r.Left) || !double.IsFinite(r.Bottom) || !double.IsFinite(r.Right) || !double.IsFinite(r.Top) || r.Left < -1_000_000 || r.Bottom < -1_000_000 || r.Right > 1_000_000 || r.Top > 1_000_000 || r.Left >= r.Right || r.Bottom >= r.Top) throw new ArgumentException("Invalid annotation rectangle.", "annotation"); return new(r.Left, r.Bottom, r.Right, r.Top); }
        CopiedPdfObject Object(CopiedPdfStreamKind kind) { c.Node(); c.Reserve(256); var obj = new CopiedPdfObject(objects.Count, kind); objects.Add(obj); return obj; }
        CopiedPdfValue Dictionary(params (string Key, CopiedPdfValue Value)[] pairs)
        { c.Reserve(ImportArrayStorage(pairs.Length, 24)); var e = c.Array<CopiedPdfEntry>(pairs.Length, 24); for (int i = 0; i < pairs.Length; i++) e[i] = c.Entry(pairs[i].Key, pairs[i].Value); return c.Dict(e); }
        void Add(string key, CopiedPdfValue value) => entries[n++] = c.Entry(key, value);
        void Optional(string key, string? value) { if (value is not null) Add(key, c.String(value)); }
        string F(decimal value) { c.Work(64); return value.ToString("0.######", CultureInfo.InvariantCulture); }
        void Emit(string s) { for (int i = 0; i < s.Length; i++) { c.Work(); if (s[i] > 127) throw new InvalidOperationException(); stream[offset++] = (byte)s[i]; } }
    }

    private CopiedPdfValue AnnotationReplaceEntry(AnnotationCandidate c, CopiedPdfValue dictionary, string key, CopiedPdfValue value)
    {
        int count = 1; foreach (var entry in dictionary.Entries) { c.Work(); if (!Same(entry.Name)) count++; }
        var entries = c.Array<CopiedPdfEntry>(count, 24); int at = 0;
        foreach (var entry in dictionary.Entries) { c.Work(); if (!Same(entry.Name)) entries[at++] = entry; }
        entries[at] = c.Entry(key, value); return c.Dict(entries);
        bool Same(byte[] bytes) { if (bytes.Length != key.Length) return false; for (int i = 0; i < bytes.Length; i++) { c.Work(); if (bytes[i] != key[i]) return false; } return true; }
    }
}
