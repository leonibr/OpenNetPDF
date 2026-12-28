using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed record PdfRedactionWidgetStateAppearanceOwner(int PageIndex,int AnnotationIndex,
    PdfRedactionSourceIdentity Annotation,PdfPageBox Rectangle,PdfRedactionSourceIdentity Form,
    PdfRedactionSourceIdentity? Image);

internal sealed partial class PdfRedactionCandidate : IDisposable
{
    private readonly PdfDocumentBuilder builder;
    private readonly Stream source, readerSource, destination;
    internal PdfRedactionCandidate(IPdfRedactionOperation operation, int pages, PdfDocumentInfo? info,
        Stream source, Stream readerSource, Stream destination)
    {
        builder = PdfDocumentBuilder.CreateRedactionBuilder(operation, pages, info);
        this.source = source; this.readerSource = readerSource; this.destination = destination;
    }
    internal void ValidateScratch(Stream scratch)
    {
        if (ReferenceEquals(scratch,source) || ReferenceEquals(scratch,readerSource) || ReferenceEquals(scratch,destination))
            throw new ArgumentException("Scratch must not alias source or destination.", "ScratchFactory");
    }
    internal bool IsScratchAlias(Stream scratch)
        => ReferenceEquals(scratch,source) || ReferenceEquals(scratch,readerSource) || ReferenceEquals(scratch,destination);
    internal void StagePage(int page, PdfPageGeometry geometry, CopiedPdfValue resources, CopiedPdfValue contents)
        => builder.StageRedactionPage(page, geometry, resources, contents);
    internal void PageDepth(int page, int graphics, int commands, int patterns, PdfCompatibilityReport? compatibility)
        => builder.StageRedactionDepth(page, graphics, commands, patterns, compatibility);
    internal void Attach(CopiedPdfBatch batch, PdfImportOptions limits)
    {
        if (builder.ImageAppearanceRemovalRequested)
            builder.PreflightImageAppearanceOwners(batch);
        builder.StageRedactionNavigation(batch);
        builder.AttachRedactionBatch(batch, limits);
    }
    internal PdfRedactionAppearanceOwner[] PreflightImageAppearanceOwners() => builder.RedactionAppearanceOwners;
    internal bool IsSquareImageAppearance(PdfRedactionSourceIdentity annotation) => builder.IsRedactionSquareAppearance(annotation);
    internal PdfRedactionAppearanceOwner[] PreflightImageWidgetAppearanceOwners() => builder.RedactionWidgetAppearanceOwners;
    internal PdfRedactionWidgetStateAppearanceOwner[] PreflightImageWidgetStateAppearanceOwners() => builder.RedactionWidgetStateAppearanceOwners;
    internal bool IsImageAppearanceGroup(PdfRedactionSourceIdentity form) => builder.IsRedactionImageAppearanceGroup(form);
    internal void ReplaceImageAppearance(PdfRedactionSourceIdentity form, PdfRedactionSourceIdentity image)
        => builder.ReplaceRedactionImageAppearance(form, image);
    internal void ReplaceImageWidgetStateAppearance(PdfRedactionSourceIdentity form,PdfRedactionSourceIdentity image)
        =>builder.ReplaceRedactionImageAppearance(form,image,widgetState:true);
    internal void ReplaceImageWidgetGroupAppearance(PdfRedactionSourceIdentity form,PdfRedactionSourceIdentity image)
        =>builder.ReplaceRedactionImageAppearance(form,image,widgetGroup:true);
    internal void Replace(int page, byte[] body) => builder.ReplaceRedactionPage(page, body);
    internal void ReplaceForm(PdfRedactionSourceIdentity identity, byte[] body) => builder.ReplaceRedactionForm(identity, body);
    internal void ValidatePatternCoverage(PdfRedactionSourceIdentity[] identities) => builder.ValidateRedactionPatternCoverage(identities);
    internal void ValidatePatternGroupCoverage((PdfRedactionSourceIdentity Pattern, PdfRedactionSourceIdentity Group,
        PdfRedactionSourceIdentity Image)[] chains) => builder.ValidateRedactionPatternGroupCoverage(chains);
    internal void ReplacePattern(PdfRedactionSourceIdentity pattern, PdfRedactionSourceIdentity image, byte[] body)
        => builder.ReplaceRedactionPattern(pattern, image, body);
    internal void ReplacePatternGroup(PdfRedactionSourceIdentity pattern, PdfRedactionSourceIdentity group,
        PdfRedactionSourceIdentity image, byte[] body) => builder.ReplaceRedactionPatternGroup(pattern, group, image, body);
    internal void Retire(PdfRedactionSourceIdentity[] sources) => builder.RetireRedactionSources(sources);
    internal void ReplaceImageSamples(PdfRedactionSourceIdentity identity,int width,int height,int components,int precision,byte[] samples,bool decodeWasIgnored)
        =>builder.ReplaceRedactionImageSamples(identity,width,height,components,precision,samples,decodeWasIgnored);
    internal void ReplaceImageAndSoftMaskSamples(PdfRedactionSourceIdentity identity,int width,int height,int components,int precision,
        byte[] samples,bool decodeWasIgnored,PdfRedactionSourceIdentity maskIdentity,int maskWidth,int maskHeight,byte[] maskSamples)
        =>builder.ReplaceRedactionImageAndSoftMaskSamples(identity,width,height,components,precision,samples,decodeWasIgnored,
            maskIdentity,maskWidth,maskHeight,maskSamples);
    internal void ReplaceImageWithIntrinsicAlphaSamples(PdfRedactionSourceIdentity identity,int width,int height,int components,int precision,
        byte[] samples,bool decodeWasIgnored,byte[] alphaSamples)
        =>builder.ReplaceRedactionImageWithIntrinsicAlphaSamples(identity,width,height,components,precision,samples,decodeWasIgnored,alphaSamples);
    internal void ReplaceImageWithHardMaskSamples(PdfRedactionSourceIdentity identity,int width,int height,int components,
        PdfRedactionSourceIdentity maskIdentity,byte[] samples,byte[] maskSamples,double[] maskDecodePairs)
        =>builder.ReplaceRedactionImageWithHardMaskSamples(identity,width,height,components,maskIdentity,samples,maskSamples,maskDecodePairs);
    internal ValueTask WriteAsync(Stream scratch, bool asynchronous) => builder.WriteRedactionCandidate(scratch, asynchronous);
    public void Dispose() => builder.DisposeRedactionCandidate();
}

public sealed partial class PdfDocumentBuilder
{
    private IPdfRedactionOperation? redactionParent;
    private CopiedPdfValue[]? redactionResources, redactionContents;
    private int[]? redactionGraphics, redactionCommands;
    private PdfRedactionSourceIdentity[] redactionRetired = [];
    private readonly Dictionary<PdfRedactionSourceIdentity,byte[]> redactionImageReplacements=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,(CopiedPdfObject Parent,CopiedPdfObject Mask,byte[] ParentSamples,byte[] AlphaSamples)> redactionIntrinsicAlphaReplacements=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,(CopiedPdfObject Parent,CopiedPdfObject Mask,int Components,byte[] ParentSamples,byte[] MaskSamples,double[] DecodePairs)> redactionHardMaskReplacements=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,CopiedPdfObject> redactionFormReplacements=[];
    private readonly HashSet<PdfRedactionSourceIdentity> redactionPatternRetiredImages=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,(CopiedPdfObject Pattern,CopiedPdfObject Image)> redactionPatternReplacements=[];
    private readonly HashSet<PdfRedactionSourceIdentity> redactionPatternGroupRetiredImages=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,(CopiedPdfObject Pattern,CopiedPdfObject Group,CopiedPdfObject Image)> redactionPatternGroupReplacements=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,(CopiedPdfObject Form,CopiedPdfObject Image)> redactionAppearanceReplacements=[];
    private readonly HashSet<PdfRedactionSourceIdentity> redactionAppearanceRetired=[];
    private readonly HashSet<PdfRedactionSourceIdentity> redactionWidgetStateRetired=[];
    private readonly HashSet<PdfRedactionSourceIdentity> redactionWidgetGroupRetired=[];
    private readonly record struct SanitizationRetainedAttachment(
        PdfSanitizationFileAttachmentPassThrough Source, CopiedPdfObject FileSpecification,
        CopiedPdfObject Payload, CopiedPdfObject Annotation);
    private SanitizationRetainedAttachment[] sanitizationRetainedAttachments = [];
    private int sanitizationRetainedAttachmentCount;
    private long sanitizationRetainedAttachmentStorage;
    private PdfSanitizationTextFieldAssociatedFileIdentity? sanitizationRetainedTextField;
    private int sanitizationRetainedAnnotationCount, sanitizationRetainedEntryCount;
    private PdfRedactionAppearanceOwner[] redactionAppearanceOwners = [];
    private readonly HashSet<PdfRedactionSourceIdentity> redactionSquareAppearanceAnnotations = [];
    private PdfRedactionAppearanceOwner[] redactionWidgetAppearanceOwners = [];
    private PdfRedactionWidgetStateAppearanceOwner[] redactionWidgetStateAppearanceOwners=[];
    private readonly HashSet<PdfRedactionSourceIdentity> redactionAppearanceGroups = [];
    private readonly List<byte[]> redactionOwners = [];
    private bool redactionAudited;

    internal int RetainedSanitizationFileAttachmentAnnotationOccurrences => sanitizationRetainedAnnotationCount;
    internal int RetainedSanitizationEmbeddedFilesEntryOccurrences => sanitizationRetainedEntryCount;

    internal static PdfDocumentBuilder CreateRedactionBuilder(IPdfRedactionOperation operation, int count, PdfDocumentInfo? info)
    {
        operation.Reserve(checked(8192L + 1536L * count)); operation.Work(count);
        var limits = new PdfBuildOptions { MaxPages = operation.MaximumPages,
            MaxIndirectObjects = (int)Math.Min(int.MaxValue,(long)operation.MaximumObjects + operation.MaximumPages + 16),
            MaxContentBytesPerStream = operation.MaximumDecodedBytes,
            MaxLifetimeContentBytes = operation.MaximumDecodedBytes,
            MaxAccountedStorageBytes = Math.Max(1, Math.Min(134217728L, operation.StorageAvailable / 2)),
            MaxWorkPerOperation = long.MaxValue, MaxLifetimeWork = long.MaxValue, Deadline = operation.Deadline };
        return new(limits) { redactionParent = operation, pages = new Page[count], pageCount = count, documentInfo = info,
            redactionResources = new CopiedPdfValue[count], redactionContents = new CopiedPdfValue[count],
            redactionGraphics = new int[count], redactionCommands = new int[count] };
    }

    internal void StageRedactionPage(int index, PdfPageGeometry geometry, CopiedPdfValue resources, CopiedPdfValue contents)
    {
        var b = redactionParent!; b.Work(1);
        if (geometry.SourceTransparencyGroup is not null || geometry.ImportedTransparencyGroup is not null)
            throw b.Unsupported("I63-content-profile");
        pages[index] = new(1,1) { Index = index, Geometry = geometry };
        geometryPageCount++;
        redactionResources![index] = resources; redactionContents![index] = contents;
    }
    internal void StageRedactionDepth(int page, int graphics, int commands, int patterns, PdfCompatibilityReport? compatibility)
    {
        redactionParent!.Work(1);
        if (patterns != 0 || compatibility is { IgnoredOperatorCount: > 0 }) throw redactionParent.Unsupported("I63-content-profile");
        redactionGraphics![page] = graphics; redactionCommands![page] = commands;
    }

    internal PdfRedactionAppearanceOwner[] RedactionAppearanceOwners => redactionAppearanceOwners;
    internal bool IsRedactionSquareAppearance(PdfRedactionSourceIdentity annotation)
        => redactionSquareAppearanceAnnotations.Contains(annotation);
    internal PdfRedactionAppearanceOwner[] RedactionWidgetAppearanceOwners => redactionWidgetAppearanceOwners;
    internal PdfRedactionWidgetStateAppearanceOwner[] RedactionWidgetStateAppearanceOwners=>redactionWidgetStateAppearanceOwners;
    internal bool IsRedactionImageAppearanceGroup(PdfRedactionSourceIdentity form)
        => redactionAppearanceGroups.Contains(form);
    internal bool ImageAppearanceRemovalRequested
        => redactionParent is IPdfImageRedactionOperation { ImageRemovalRequestCount: > 0 };

    internal void PreflightImageAppearanceOwners(CopiedPdfBatch batch)
    {
        var operation = redactionParent!;
        var result = new List<PdfRedactionAppearanceOwner>();
        redactionSquareAppearanceAnnotations.Clear();
        redactionAppearanceGroups.Clear();
        redactionWidgetStateAppearanceOwners=[];
        var permittedFormEdges = new Dictionary<PdfRedactionSourceIdentity, HashSet<CopiedPdfValue>>();
        foreach (var slot in batch.AnnotationSlots)
        {
            operation.Work(1);
            bool isSquare = slot.Info is PdfSquareAnnotationInfo;
            if (slot.Info is not PdfStampAnnotationInfo && !isSquare) continue;
            var rectangle = slot.Info.Rectangle;
            if (!slot.Info.Appearance.HasNormal && !slot.Info.Appearance.HasRollover && !slot.Info.Appearance.HasDown) continue;
            if (slot.Annotation is not { } annotation || slot.SourceObject is not { } annotationObject
                || slot.SourceGeneration is not { } annotationGeneration || slot.Info.Flags != PdfAnnotationFlags.None
                || slot.Info.Contents is not null
                || slot.Info.Appearance is not { HasNormal: true, HasRollover: false, HasDown: false, NormalIsStateDictionary: false })
                throw operation.Unsupported("I64-image-appearance-closure");
            if (isSquare && (rectangle.Left >= rectangle.Right || rectangle.Bottom >= rectangle.Top
                || !double.IsFinite(rectangle.Left) || !double.IsFinite(rectangle.Bottom)
                || !double.IsFinite(rectangle.Right) || !double.IsFinite(rectangle.Top)
                || slot.Info is not PdfSquareAnnotationInfo { PopupIndex: null, ReplyToIndex: null, ReplyType: null,
                    Color: null, InteriorColor: null, BorderStyle: null, LegacyBorder: null, HasBorderEffect: false,
                    RectangleDifferences: null }))
                throw operation.Unsupported("I64-image-appearance-closure");
            if (!isSquare && slot.Info is PdfStampAnnotationInfo stamp
                && (stamp.PopupIndex is not null || stamp.ReplyToIndex is not null || stamp.ReplyType is not null))
                throw operation.Unsupported("I64-image-appearance-closure");
            var dictionary = annotation.Value;
            if (dictionary.Kind != CopiedPdfKind.Dictionary) throw operation.Unsupported("I64-image-appearance-closure");
            foreach (var entry in dictionary.Entries)
            {
                operation.Work(entry.Name.Length + 1); var key = entry.Name.AsSpan();
                if (isSquare && !CopiedKey(entry.Name, "Type", operation.Work)
                    && !CopiedKey(entry.Name, "Subtype", operation.Work) && !CopiedKey(entry.Name, "Rect", operation.Work)
                    && !CopiedKey(entry.Name, "F", operation.Work) && !CopiedKey(entry.Name, "NM", operation.Work)
                    && !CopiedKey(entry.Name, "M", operation.Work) && !CopiedKey(entry.Name, "AP", operation.Work))
                    throw operation.Unsupported("I64-image-appearance-closure");
                if (key.SequenceEqual("AS"u8) || key.SequenceEqual("StructParent"u8) || key.SequenceEqual("OC"u8)
                    || key.SequenceEqual("AA"u8) || key.SequenceEqual("IRT"u8) || key.SequenceEqual("Popup"u8)
                    || key.SequenceEqual("Parent"u8))
                    throw operation.Unsupported("I64-image-appearance-closure");
            }
            if (isSquare && (NameField(dictionary, "Type") is { } annotationType && annotationType != "Annot"
                || NameField(dictionary, "Subtype") is not "Square"
                || Field(dictionary, "Rect") is not { Kind: CopiedPdfKind.Array, Items.Length: 4 }))
                throw operation.Unsupported("I64-image-appearance-closure");
            var ap = Field(dictionary, "AP");
            if (ap is null || ap.Kind != CopiedPdfKind.Dictionary || ap.Entries.Length != 1
                || !CopiedKey(ap.Entries[0].Name, "N", operation.Work))
                throw operation.Unsupported("I64-image-appearance-closure");
            var normal = ap.Entries[0].Value;
            if (normal.Kind != CopiedPdfKind.Reference || normal.Target is not { } form
                || form.StreamKind is not (CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance)
                || form.SourceObject is not { } formObject || form.Stream is null)
                throw operation.Unsupported("I64-image-appearance-closure");
            var formIdentity = new PdfRedactionSourceIdentity(formObject, form.SourceGeneration);
            if (!permittedFormEdges.TryGetValue(formIdentity, out var formEdges))
            { operation.Reserve(128); formEdges = new(ReferenceEqualityComparer.Instance); permittedFormEdges.Add(formIdentity, formEdges); }
            operation.Reserve(64); formEdges.Add(normal);
            var formDictionary = form.Value;
            if (formDictionary.Kind != CopiedPdfKind.Dictionary
                || NameField(formDictionary, "Subtype") is not "Form"
                || NumberField(formDictionary, "FormType") != 1)
                throw operation.Unsupported("I64-image-appearance-profile");
            if (isSquare && NameField(formDictionary, "Type") is not "XObject")
                throw operation.Unsupported("I64-image-appearance-profile");
            var bbox = Field(formDictionary, "BBox");
            if (bbox is not { Kind: CopiedPdfKind.Array, Items.Length: 4 }
                || !Number(bbox.Items[0], out var x0) || !Number(bbox.Items[1], out var y0)
                || !Number(bbox.Items[2], out var x1) || !Number(bbox.Items[3], out var y1)
                || x0 != 0 || y0 != 0 || !double.IsFinite(x1) || !double.IsFinite(y1) || x1 <= 0 || y1 <= 0
                || x1 != rectangle.Right - rectangle.Left || y1 != rectangle.Top - rectangle.Bottom)
                throw operation.Unsupported("I64-image-appearance-profile");
            if (Field(formDictionary, "Group") is { } rawGroup)
            {
                if (isSquare) throw operation.Unsupported("I64-image-appearance-closure");
                operation.Reserve(64);
                redactionAppearanceGroups.Add(formIdentity);
                rawGroup = ResolveCopied(rawGroup);
                if (rawGroup.Kind != CopiedPdfKind.Dictionary)
                    throw operation.Unsupported("I64-image-group-closure");
                var groupEntries = rawGroup.Entries;
                if (groupEntries.Length != 4 || NameField(rawGroup, "S") is not "Transparency"
                    || Field(rawGroup, "I") is not { } isolated || ResolveCopied(isolated) is not { Kind: CopiedPdfKind.Boolean, Integer: 1 }
                    || Field(rawGroup, "K") is not { } knockout || ResolveCopied(knockout) is not { Kind: CopiedPdfKind.Boolean, Integer: 0 }
                    || NameField(rawGroup, "CS") is not "DeviceRGB")
                    throw operation.Unsupported("I64-image-group-closure");
                foreach (var entry in groupEntries)
                {
                    operation.Work(1);
                    if (!CopiedKey(entry.Name, "S", operation.Work) && !CopiedKey(entry.Name, "I", operation.Work)
                        && !CopiedKey(entry.Name, "K", operation.Work) && !CopiedKey(entry.Name, "CS", operation.Work))
                        throw operation.Unsupported("I64-image-group-closure");
                }
            }
            if (Field(formDictionary, "Matrix") is { } matrix
                && (matrix.Kind != CopiedPdfKind.Array || matrix.Items.Length != 6
                    || !Number(matrix.Items[0], out var ma) || ma != 1
                    || !Number(matrix.Items[1], out var mb) || mb != 0
                    || !Number(matrix.Items[2], out var mc) || mc != 0
                    || !Number(matrix.Items[3], out var md) || md != 1
                    || !Number(matrix.Items[4], out var me) || me != 0
                    || !Number(matrix.Items[5], out var mf) || mf != 0))
                throw operation.Unsupported("I64-image-appearance-profile");
            var resources = Field(formDictionary, "Resources");
            if (resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 }
                || !CopiedKey(resources.Entries[0].Name, "XObject", operation.Work)
                || resources.Entries[0].Value.Kind != CopiedPdfKind.Dictionary
                || resources.Entries[0].Value.Entries.Length != 1)
                throw operation.Unsupported("I64-image-appearance-profile");
            var imageReference = resources.Entries[0].Value.Entries[0].Value;
            if (imageReference.Kind != CopiedPdfKind.Reference || imageReference.Target is not { } image
                || image.StreamKind != CopiedPdfStreamKind.Image || image.SourceObject is not { } imageObject
                || image.Value.Kind != CopiedPdfKind.Dictionary || image.Stream is null)
                throw operation.Unsupported("I64-image-appearance-profile");
            if (isSquare && NameField(image.Value, "Type") is not "XObject")
                throw operation.Unsupported("I64-image-appearance-profile");
            ValidateAppearanceImage(image);
            var ownerIdentity = new PdfRedactionSourceIdentity(annotationObject, annotationGeneration);
            if (isSquare)
            {
                operation.Reserve(32);
                if (!redactionSquareAppearanceAnnotations.Add(ownerIdentity))
                    throw operation.Unsupported("I64-image-appearance-closure");
            }
            result.Add(new(slot.SourcePage, slot.Ordinal,
                ownerIdentity, rectangle,
                new(formObject, form.SourceGeneration), new(imageObject, image.SourceGeneration)));
        }
        var imageOwnerProfiles = new Dictionary<PdfRedactionSourceIdentity, bool>();
        var formOwnerProfiles = new Dictionary<PdfRedactionSourceIdentity, bool>();
        foreach (var owner in result)
        {
            operation.Work(1);
            bool isSquare = redactionSquareAppearanceAnnotations.Contains(owner.Annotation);
            if (imageOwnerProfiles.TryGetValue(owner.Image, out var priorProfile))
            {
                if (priorProfile != isSquare) throw operation.Unsupported("I64-image-appearance-closure");
            }
            else
            {
                operation.Reserve(64);
                imageOwnerProfiles.Add(owner.Image, isSquare);
            }
            if (formOwnerProfiles.TryGetValue(owner.Form, out var priorFormProfile))
            {
                if (priorFormProfile != isSquare) throw operation.Unsupported("I64-image-appearance-closure");
            }
            else
            {
                operation.Reserve(64);
                formOwnerProfiles.Add(owner.Form, isSquare);
            }
        }
        redactionWidgetAppearanceOwners = PreflightImageWidgetAppearanceOwners(batch, operation);
        redactionWidgetStateAppearanceOwners=PreflightImageWidgetStateAppearanceOwners(batch,operation);
        if (result.Count == 0)
        {
            foreach (var obj in batch.Objects)
            { operation.Work(1); if (obj.StreamKind == CopiedPdfStreamKind.Appearance) throw operation.Unsupported("I64-image-appearance-closure"); }
        }
        else
        {
            // A source image can have exactly the one AP resource edge. Reuse in
            // another copied role is outside the admitted annotation-owner closure.
            var permittedImageEdges = new Dictionary<PdfRedactionSourceIdentity, HashSet<CopiedPdfValue>>();
            foreach (var owner in result)
            {
                operation.Work(1);
                var allowed = FindAppearanceImageEdge(batch, owner);
                if (!permittedImageEdges.TryGetValue(owner.Image, out var edges))
                { operation.Reserve(96); edges = new(ReferenceEqualityComparer.Instance); permittedImageEdges.Add(owner.Image, edges); }
                if (edges.Add(allowed.Edge)) operation.Reserve(32);
            }
            foreach (var owner in result)
            {
                operation.Work(1);
                foreach (var obj in batch.Objects)
                    Walk(obj.Value);
                foreach (var page in pages)
                { operation.Work(1); Walk(page.Copied?.Resources ?? redactionResources![page.Index]); Walk(page.Copied?.Contents ?? redactionContents![page.Index]); }
                void Walk(CopiedPdfValue root)
                {
                    operation.Reserve(128); var seen = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
                    var pending = new List<(CopiedPdfValue Value, int Depth)> { (root, 0) };
                    for (int at = 0; at < pending.Count; at++)
                    {
                        operation.Work(1); var (value, depth) = pending[at];
                        if (depth > operation.MaximumDepth) throw operation.Limit("MaxDepth");
                        if (!seen.Add(value)) continue;
                        if (seen.Count > operation.MaximumObjects) throw operation.Limit("MaxProgramObjects");
                        operation.Edge(checked((long)value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1)));
                        if (value.Kind == CopiedPdfKind.Reference && value.Target is { } target
                            && target.SourceObject == owner.Image.Object && target.SourceGeneration == owner.Image.Generation)
                        {
                            if (!permittedImageEdges.TryGetValue(owner.Image, out var edges) || !edges.Contains(value))
                                throw operation.Unsupported("I64-image-appearance-closure");
                            continue;
                        }
                        if (value.Kind == CopiedPdfKind.Reference && value.Target is { } formTarget
                            && formTarget.SourceObject == owner.Form.Object && formTarget.SourceGeneration == owner.Form.Generation)
                        {
                            if (!permittedFormEdges.TryGetValue(owner.Form, out var edges) || !edges.Contains(value))
                                throw operation.Unsupported("I64-image-appearance-closure");
                            continue;
                        }
                        if (value.Target is { } reference) pending.Add((reference.Value, checked(depth + 1)));
                        foreach (var item in value.Items) { operation.Work(1); pending.Add((item, checked(depth + 1))); }
                        foreach (var entry in value.Entries) { operation.Work(1); pending.Add((entry.Value, checked(depth + 1))); }
                    }
                }
            }
        }
        operation.Reserve(checked(128L + 128L * result.Count));
        redactionAppearanceOwners = result.ToArray();

        (CopiedPdfObject Parent, CopiedPdfValue Edge) FindAppearanceImageEdge(CopiedPdfBatch source, PdfRedactionAppearanceOwner owner)
        {
            foreach (var obj in source.Objects)
            {
                operation.Work(1);
                if (obj.SourceObject != owner.Form.Object || obj.SourceGeneration != owner.Form.Generation) continue;
                var res = Field(obj.Value, "Resources"); var xo = res is null ? null : Field(res, "XObject");
                if (xo is null) break;
                foreach (var entry in xo.Entries)
                { operation.Work(1); if (entry.Value.Target?.SourceObject == owner.Image.Object
                    && entry.Value.Target.SourceGeneration == owner.Image.Generation) return (obj, entry.Value); }
            }
            throw operation.Unsupported("I64-image-appearance-closure");
        }
        void ValidateAppearanceImage(CopiedPdfObject image)
        {
            var value = image.Value;
            if (NameField(value, "ColorSpace") is not "DeviceRGB" || NumberField(value, "BitsPerComponent") != 8
                || Field(value, "Interpolate") is not { Kind: CopiedPdfKind.Boolean, Integer: 0 })
                throw operation.Unsupported("I64-image-profile");
            if (Field(value, "Mask") is { Kind: not CopiedPdfKind.Null }
                || Field(value, "SMask") is { Kind: not CopiedPdfKind.Null }
                || Field(value, "SMaskInData") is { Kind: not CopiedPdfKind.Null }
                || Field(value, "ImageMask") is { Kind: CopiedPdfKind.Boolean, Integer: 1 })
                throw operation.Unsupported("I64-image-mask");
            if (Field(value, "Decode") is { } decode
                && (decode.Kind != CopiedPdfKind.Array || decode.Items.Length != 6
                    || !Number(decode.Items[0], out var d0) || d0 != 0 || !Number(decode.Items[1], out var d1) || d1 != 1
                    || !Number(decode.Items[2], out var d2) || d2 != 0 || !Number(decode.Items[3], out var d3) || d3 != 1
                    || !Number(decode.Items[4], out var d4) || d4 != 0 || !Number(decode.Items[5], out var d5) || d5 != 1))
                throw operation.Unsupported("I64-image-profile");
        }
        CopiedPdfValue? Field(CopiedPdfValue dictionary, string key)
        { foreach (var entry in dictionary.Entries) { operation.Work(1); if (CopiedKey(entry.Name, key, operation.Work)) return entry.Value; } return null; }
        string? NameField(CopiedPdfValue dictionary, string key)
        { var value = Field(dictionary, key); value = value is null ? null : ResolveCopied(value); return value is { Kind: CopiedPdfKind.Name } ? System.Text.Encoding.ASCII.GetString(value.Bytes) : null; }
        long? NumberField(CopiedPdfValue dictionary, string key)
        { var value = Field(dictionary, key); return value is { Kind: CopiedPdfKind.Number } ? value.Integer : null; }
        CopiedPdfValue ResolveCopied(CopiedPdfValue value)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference && value.Target is { } target)
            {
                operation.Work(1);
                if (++depth > operation.MaximumDepth) throw operation.Limit("MaxDepth");
                value = target.Value;
            }
            return value;
        }
        static bool Number(CopiedPdfValue value, out double number)
        { number = value.Real; return value.Kind == CopiedPdfKind.Number && double.IsFinite(number); }
    }

    private PdfRedactionAppearanceOwner[] PreflightImageWidgetAppearanceOwners(CopiedPdfBatch batch,IPdfRedactionOperation operation)
    {
        if(batch.FormRoot is null&&batch.FormSnapshot is null&&batch.FormWidgets.Length==0&&batch.FormHierarchyObjects.Length==0)return [];
        if(batch.Structure is not null)throw operation.Unsupported("I64-image-widget-closure");
        var form=batch.FormSnapshot;
        if(form is {Fields.Count:1}&&form.Fields[0] is PdfCheckBoxFieldInfo){redactionWidgetAppearanceOwners=[];return [];}
        int widgetCount=batch.FormWidgets.Length;
        int orderedWidgetCount=0;
        foreach(var row in batch.FormAnnotationOrder){operation.Work(1);if(row.Widget is not null)orderedWidgetCount++;}
        if(form is null||form.NeedAppearances||form.Fields.Count==0||form.Hierarchy.Count!=form.Fields.Count
            ||batch.FormRoot?.Target is not { } catalog||batch.FormHierarchyObjects.Length!=form.Hierarchy.Count
            ||batch.FormWidgetFields.Length!=widgetCount||batch.FormWidgetMergedFields.Length!=widgetCount
            ||widgetCount!=form.Fields.Count||orderedWidgetCount!=widgetCount)
            throw operation.Unsupported("I64-image-widget-closure");
        var rootFields=Field(catalog.Value,"Fields");
        if(rootFields is not {Kind:CopiedPdfKind.Array}||rootFields.Items.Length!=form.Hierarchy.Count)
            throw operation.Unsupported("I64-image-widget-closure");
        var formEntries=new Dictionary<PdfRedactionSourceIdentity,HashSet<CopiedPdfValue>>();
        var owners=new List<PdfRedactionAppearanceOwner>();
        var widgetOrder=new List<CopiedFormAnnotationOrder>();
        foreach(var row in batch.FormAnnotationOrder){operation.Work(1);if(row.Widget is not null){operation.Reserve(48);widgetOrder.Add(row);}}
        var widgetIndexes=new HashSet<int>();
        for(int hi=0;hi<form.Hierarchy.Count;hi++)
        {
            operation.Work(1);var node=form.Hierarchy[hi];var fieldIndex=-1;
            for(int fi=0;fi<form.Fields.Count;fi++){operation.Work(1);if(form.Fields[fi].HierarchyIndex==hi){fieldIndex=fi;break;}}
            if(fieldIndex<0||node.ParentIndex is not null||!node.IsTerminal||node.ChildIndexes.Count!=0
                ||rootFields.Items[hi] is not {Kind:CopiedPdfKind.Reference,Target:{ } fieldObject}
                ||!ReferenceEquals(fieldObject,batch.FormHierarchyObjects[hi]))
                throw operation.Unsupported("I64-image-widget-closure");
            var field=form.Fields[fieldIndex];
            if(field is not PdfPushButtonFieldInfo||field.Widgets.Count!=1||(field.Flags&PdfFormFieldFlags.Pushbutton)==0
                ||((uint)field.Flags&~((uint)PdfFormFieldFlags.Pushbutton|(uint)PdfFormFieldFlags.ReadOnly|(uint)PdfFormFieldFlags.Required|(uint)PdfFormFieldFlags.NoExport))!=0)
                throw operation.Unsupported("I64-image-widget-closure");
            var sourceField=fieldObject.FormOutputValue??fieldObject.Value;
            if(Name(sourceField,"FT")!="Btn"||Has(sourceField,"V")||Has(sourceField,"DV")||Has(sourceField,"AS")
                ||Has(sourceField,"Parent")||Has(sourceField,"Kids")||Has(sourceField,"StructParent")||Has(sourceField,"OC")
                ||Has(sourceField,"A")||Has(sourceField,"AA")||Has(sourceField,"Popup")||Has(sourceField,"IRT")||Has(sourceField,"MK"))
                throw operation.Unsupported("I64-image-widget-closure");
        }
        foreach(var order in widgetOrder)
        {
            operation.Work(1);int widgetIndex=-1;
            for(int wi=0;wi<batch.FormWidgets.Length;wi++){operation.Work(1);if(ReferenceEquals(batch.FormWidgets[wi].Widget.Target,order.Widget)){widgetIndex=wi;break;}}
            if(widgetIndex<0||!widgetIndexes.Add(widgetIndex)||!batch.FormWidgetMergedFields[widgetIndex])throw operation.Unsupported("I64-image-widget-closure");
            int fieldIndex=batch.FormWidgetFields[widgetIndex];
            if((uint)fieldIndex>=(uint)form.Fields.Count||form.Fields[fieldIndex] is not PdfPushButtonFieldInfo field
                ||field.HierarchyIndex<0||field.Widgets.Count!=1||field.Widgets[0].PageIndex!=order.OccurrencePage)
                throw operation.Unsupported("I64-image-widget-closure");
            CopiedAnnotationSlot? slot=null;
            foreach(var candidate in batch.AnnotationSlots)
            {operation.Work(1);if(candidate.Occurrence==order.OccurrencePage&&candidate.SourcePage==order.SourcePage&&candidate.Ordinal==order.Ordinal){if(slot is not null)throw operation.Unsupported("I64-image-widget-closure");slot=candidate;}}
            if(slot is not {Info:PdfWidgetAnnotationInfo widgetInfo,SourceObject:{ } widgetObject,SourceGeneration:{ } widgetGeneration}
                ||widgetInfo.OptionalContentId is not null||widgetInfo.Rectangle.Left>=widgetInfo.Rectangle.Right||widgetInfo.Rectangle.Bottom>=widgetInfo.Rectangle.Top
                ||field.Widgets[0].Rectangle!=widgetInfo.Rectangle)
                throw operation.Unsupported("I64-image-widget-closure");
            var widget=order.Widget!;var annotation=widget.FormOutputValue??widget.Value;var ap=Field(annotation,"AP");
            if(ap is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:1}||!Key(ap.Entries[0].Name,"N"))throw operation.Unsupported("I64-image-widget-closure");
            var normal=ap.Entries[0].Value;
            if(normal is not {Kind:CopiedPdfKind.Reference,Target:{ } apForm}
                ||apForm.StreamKind!=CopiedPdfStreamKind.Form||apForm.SourceObject is not { } formObject||apForm.Stream is null)
                throw operation.Unsupported("I64-image-widget-closure");
            var formIdentity=new PdfRedactionSourceIdentity(formObject,apForm.SourceGeneration);
            if(!formEntries.TryGetValue(formIdentity,out var formEdges)){operation.Reserve(128);formEdges=new(ReferenceEqualityComparer.Instance);formEntries.Add(formIdentity,formEdges);}
            operation.Reserve(64);formEdges.Add(normal);
            var appearance=apForm.Value;
            if(appearance.Kind!=CopiedPdfKind.Dictionary||Name(appearance,"Type")!="XObject"||Name(appearance,"Subtype")!="Form"
                ||Number(appearance,"FormType")!=1)throw operation.Unsupported("I64-image-widget-closure");
            var rawGroup=Field(appearance,"Group");bool groupedAppearance=rawGroup is not null;
            if(rawGroup is not null)
            {
                var group=Resolve(rawGroup);
                if(group.Kind!=CopiedPdfKind.Dictionary||group.Entries.Length!=4||ResolvedName(group,"S")!="Transparency"
                    ||Field(group,"I") is not { } isolated||Resolve(isolated) is not {Kind:CopiedPdfKind.Boolean,Integer:1}
                    ||Field(group,"K") is not { } knockout||Resolve(knockout) is not {Kind:CopiedPdfKind.Boolean,Integer:0}
                    ||ResolvedName(group,"CS")!="DeviceRGB")throw operation.Unsupported("I64-image-group-closure");
                foreach(var entry in group.Entries)
                {operation.Work(1);if(!Key(entry.Name,"S")&&!Key(entry.Name,"I")&&!Key(entry.Name,"K")&&!Key(entry.Name,"CS"))throw operation.Unsupported("I64-image-group-closure");}
                foreach(var entry in appearance.Entries)
                {
                    operation.Work(1);
                    if(!Key(entry.Name,"Type")&&!Key(entry.Name,"Subtype")&&!Key(entry.Name,"FormType")&&!Key(entry.Name,"BBox")
                        &&!Key(entry.Name,"Matrix")&&!Key(entry.Name,"Resources")&&!Key(entry.Name,"Group")&&!Key(entry.Name,"Length")
                        &&!Key(entry.Name,"Filter")&&!Key(entry.Name,"DecodeParms"))throw operation.Unsupported("I64-image-group-closure");
                }
                redactionAppearanceGroups.Add(formIdentity);
            }
            var bbox=Field(appearance,"BBox");double width=widgetInfo.Rectangle.Right-widgetInfo.Rectangle.Left,height=widgetInfo.Rectangle.Top-widgetInfo.Rectangle.Bottom;
            if(bbox is not {Kind:CopiedPdfKind.Array,Items.Length:4}||!IsNumber(bbox.Items[0],out var x0)||x0!=0||!IsNumber(bbox.Items[1],out var y0)||y0!=0
                ||!IsNumber(bbox.Items[2],out var x1)||x1!=width||!IsNumber(bbox.Items[3],out var y1)||y1!=height)
                throw operation.Unsupported(groupedAppearance?"I64-image-group-closure":"I64-image-widget-closure");
            if(Field(appearance,"Matrix") is { } matrix&&(matrix.Kind!=CopiedPdfKind.Array||matrix.Items.Length!=6
                ||!IsNumber(matrix.Items[0],out var ma)||ma!=1||!IsNumber(matrix.Items[1],out var mb)||mb!=0
                ||!IsNumber(matrix.Items[2],out var mc)||mc!=0||!IsNumber(matrix.Items[3],out var md)||md!=1
                ||!IsNumber(matrix.Items[4],out var me)||me!=0||!IsNumber(matrix.Items[5],out var mf)||mf!=0))
                throw operation.Unsupported(groupedAppearance?"I64-image-group-closure":"I64-image-widget-closure");
            var resources=Field(appearance,"Resources");var xobjects=resources is null?null:Field(resources,"XObject");
            if(resources is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:1}||xobjects is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:1}
                ||!Key(resources.Entries[0].Name,"XObject")||xobjects.Entries[0].Value is not {Kind:CopiedPdfKind.Reference,Target:{ } image}
                ||image.StreamKind!=CopiedPdfStreamKind.Image||image.SourceObject is not { } imageObject||image.Stream is null||image.Value.Kind!=CopiedPdfKind.Dictionary)
                throw operation.Unsupported(groupedAppearance?"I64-image-group-closure":"I64-image-widget-closure");
            ValidateImage(image);
            owners.Add(new(order.OccurrencePage,order.Ordinal,new(widgetObject,widgetGeneration),widgetInfo.Rectangle,formIdentity,
                new(imageObject,image.SourceGeneration)));
        }
        if(widgetIndexes.Count!=widgetCount)throw operation.Unsupported("I64-image-widget-closure");
        var imageEdges=new Dictionary<PdfRedactionSourceIdentity,HashSet<CopiedPdfValue>>();
        foreach(var owner in owners)
        {
            operation.Work(1);var edge=FindImageEdge(owner);
            if(!imageEdges.TryGetValue(owner.Image,out var allowed)){operation.Reserve(128);allowed=new(ReferenceEqualityComparer.Instance);imageEdges.Add(owner.Image,allowed);}
            operation.Reserve(64);allowed.Add(edge);
        }
        foreach(var owner in owners)
        {
            operation.Work(1);var imageEdge=FindImageEdge(owner);
            if(!imageEdges.TryGetValue(owner.Image,out var admittedEdges)||!admittedEdges.Contains(imageEdge))
                throw operation.Unsupported("I64-image-widget-closure");
            foreach(var obj in batch.Objects){Walk(obj.Value);if(obj.FormOutputValue is { } output)Walk(output);}
            foreach(var page in pages){operation.Work(1);Walk(page.Copied?.Resources??redactionResources![page.Index]);Walk(page.Copied?.Contents??redactionContents![page.Index]);}
            void Walk(CopiedPdfValue root)
            {
                operation.Reserve(128);var seen=new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);var pending=new List<(CopiedPdfValue Value,int Depth)>{(root,0)};
                for(int at=0;at<pending.Count;at++)
                {
                    operation.Work(1);var(value,depth)=pending[at];if(depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");if(!seen.Add(value))continue;
                    if(seen.Count>operation.MaximumObjects)throw operation.Limit("MaxProgramObjects");operation.Edge(checked((long)value.Items.Length+value.Entries.Length+(value.Target is null?0:1)));
                    if(value.Kind==CopiedPdfKind.Reference&&value.Target is { } target&&target.SourceObject==owner.Image.Object&&target.SourceGeneration==owner.Image.Generation)
                    {if(!imageEdges.TryGetValue(owner.Image,out var allowedImages)||!allowedImages.Contains(value))throw operation.Unsupported("I64-image-widget-closure");continue;}
                    if(value.Kind==CopiedPdfKind.Reference&&value.Target is { } formTarget&&formTarget.SourceObject==owner.Form.Object&&formTarget.SourceGeneration==owner.Form.Generation)
                    {if(!formEntries.TryGetValue(owner.Form,out var allowed)||!allowed.Contains(value))throw operation.Unsupported("I64-image-widget-closure");continue;}
                    if(value.Target is { } child)pending.Add((child.Value,checked(depth+1)));
                    foreach(var item in value.Items)pending.Add((item,checked(depth+1)));
                    foreach(var entry in value.Entries)pending.Add((entry.Value,checked(depth+1)));
                }
            }
        }
        operation.Reserve(checked(128L+128L*owners.Count));return owners.ToArray();

        CopiedPdfValue FindImageEdge(PdfRedactionAppearanceOwner owner)
        {
            foreach(var obj in batch.Objects)
            {
                operation.Work(1);if(obj.SourceObject!=owner.Form.Object||obj.SourceGeneration!=owner.Form.Generation)continue;
                var res=Field(obj.Value,"Resources");var xo=res is null?null:Field(res,"XObject");
                if(xo is null)break;
                foreach(var entry in xo.Entries){operation.Work(1);if(entry.Value.Target?.SourceObject==owner.Image.Object&&entry.Value.Target.SourceGeneration==owner.Image.Generation)return entry.Value;}
            }
            throw operation.Unsupported("I64-image-widget-closure");
        }
        void ValidateImage(CopiedPdfObject image)
        {
            var value=image.Value;
            if(Field(value,"Mask") is {Kind:not CopiedPdfKind.Null}||Field(value,"SMask") is {Kind:not CopiedPdfKind.Null}
                ||Field(value,"Matte") is {Kind:not CopiedPdfKind.Null}||Field(value,"SMaskInData") is {Kind:not CopiedPdfKind.Null}
                ||Field(value,"ImageMask") is {Kind:CopiedPdfKind.Boolean,Integer:1})
                throw operation.Unsupported("I64-image-mask");
            if(ResolvedName(value,"ColorSpace")!="DeviceRGB"||Number(value,"BitsPerComponent")!=8
                ||Field(value,"Interpolate") is not {Kind:CopiedPdfKind.Boolean,Integer:0})throw operation.Unsupported("I64-image-profile");
            if(Field(value,"Decode") is { } decode&&(decode.Kind!=CopiedPdfKind.Array||decode.Items.Length!=6
                ||!IsNumber(decode.Items[0],out var d0)||d0!=0||!IsNumber(decode.Items[1],out var d1)||d1!=1
                ||!IsNumber(decode.Items[2],out var d2)||d2!=0||!IsNumber(decode.Items[3],out var d3)||d3!=1
                ||!IsNumber(decode.Items[4],out var d4)||d4!=0||!IsNumber(decode.Items[5],out var d5)||d5!=1))throw operation.Unsupported("I64-image-profile");
        }
        CopiedPdfValue? Field(CopiedPdfValue dictionary,string name){foreach(var entry in dictionary.Entries){operation.Work(1);if(Key(entry.Name,name))return entry.Value;}return null;}
        bool Has(CopiedPdfValue dictionary,string name)=>Field(dictionary,name) is not null;
        bool Key(byte[] name,string key)=>name.AsSpan().SequenceEqual(System.Text.Encoding.ASCII.GetBytes(key));
        string? Name(CopiedPdfValue dictionary,string key){var value=Field(dictionary,key);return value is {Kind:CopiedPdfKind.Name}?System.Text.Encoding.ASCII.GetString(value.Bytes):null;}
        string? ResolvedName(CopiedPdfValue dictionary,string key){var value=Field(dictionary,key);if(value is null)return null;value=Resolve(value);return value is {Kind:CopiedPdfKind.Name}?System.Text.Encoding.ASCII.GetString(value.Bytes):null;}
        long? Number(CopiedPdfValue dictionary,string key){var value=Field(dictionary,key);return value is {Kind:CopiedPdfKind.Number}?value.Integer:null;}
        bool IsNumber(CopiedPdfValue value,out double number){number=value.Real;return value.Kind==CopiedPdfKind.Number&&double.IsFinite(number);}
        CopiedPdfValue Resolve(CopiedPdfValue value){int depth=0;while(value.Kind==CopiedPdfKind.Reference&&value.Target is { } target){operation.Work(1);if(++depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");value=target.Value;}return value;}
    }

    private PdfRedactionWidgetStateAppearanceOwner[] PreflightImageWidgetStateAppearanceOwners(CopiedPdfBatch batch,IPdfRedactionOperation operation)
    {
        var form=batch.FormSnapshot;
        if(form is null)return [];
        bool hasCheckbox=false;foreach(var candidateField in form.Fields){operation.Work(1);if(candidateField is PdfCheckBoxFieldInfo)hasCheckbox=true;}
        if(!hasCheckbox)return [];
        if(batch.Structure is not null||form.NeedAppearances||form.Fields.Count!=1||form.Hierarchy.Count!=1
            ||batch.FormRoot?.Target is not { } catalog||batch.FormHierarchyObjects.Length!=1
            ||batch.FormWidgets.Length!=1||batch.FormWidgetFields.Length!=1||batch.FormWidgetMergedFields.Length!=1
            ||!batch.FormWidgetMergedFields[0]||form.Fields[0] is not PdfCheckBoxFieldInfo field
            ||field.Widgets.Count!=1||field.HierarchyIndex!=0||form.Hierarchy[0].ParentIndex is not null
            ||!form.Hierarchy[0].IsTerminal||form.Hierarchy[0].ChildIndexes.Count!=0
            ||(field.Flags&(PdfFormFieldFlags.Pushbutton|PdfFormFieldFlags.Radio|PdfFormFieldFlags.RadiosInUnison))!=0
            ||((uint)field.Flags&~((uint)PdfFormFieldFlags.ReadOnly|(uint)PdfFormFieldFlags.Required|(uint)PdfFormFieldFlags.NoExport))!=0)
            throw operation.Unsupported("I64-image-widget-closure");
        var rootFields=Field(catalog.Value,"Fields");
        if(rootFields is not {Kind:CopiedPdfKind.Array,Items.Length:1}
            ||rootFields.Items[0] is not {Kind:CopiedPdfKind.Reference,Target:{ } fieldObject}
            ||!ReferenceEquals(fieldObject,batch.FormHierarchyObjects[0]))throw operation.Unsupported("I64-image-widget-closure");
        var fieldValue=fieldObject.FormOutputValue??fieldObject.Value;
        if(Name(fieldValue,"FT")!="Btn"||Has(fieldValue,"Parent")||Has(fieldValue,"Kids")||Has(fieldValue,"StructParent")
            ||Has(fieldValue,"OC")||Has(fieldValue,"A")||Has(fieldValue,"AA")||Has(fieldValue,"Popup")||Has(fieldValue,"IRT")||Has(fieldValue,"MK"))
            throw operation.Unsupported("I64-image-widget-closure");
        var widget=batch.FormWidgets[0].Widget.Target??throw operation.Unsupported("I64-image-widget-closure");
        var allowedFormEdges=new Dictionary<PdfRedactionSourceIdentity,HashSet<CopiedPdfValue>>();
        CopiedFormAnnotationOrder? order=null;
        foreach(var row in batch.FormAnnotationOrder){operation.Work(1);if(row.Widget is null)continue;if(order is not null)throw operation.Unsupported("I64-image-widget-closure");order=row;}
        if(order is not { } widgetOrder||!ReferenceEquals(widgetOrder.Widget,widget)
            ||batch.FormWidgetFields[0]!=0||field.Widgets[0].PageIndex!=widgetOrder.OccurrencePage)
            throw operation.Unsupported("I64-image-widget-closure");
        CopiedAnnotationSlot? slot=null;
        foreach(var candidate in batch.AnnotationSlots)
        {operation.Work(1);if(candidate.Occurrence==widgetOrder.OccurrencePage&&candidate.SourcePage==widgetOrder.SourcePage&&candidate.Ordinal==widgetOrder.Ordinal){if(slot is not null)throw operation.Unsupported("I64-image-widget-closure");slot=candidate;}}
        if(slot is not {Info:PdfWidgetAnnotationInfo info,SourceObject:{ } widgetObject,SourceGeneration:{ } widgetGeneration}
            ||info.OptionalContentId is not null||info.Rectangle.Left>=info.Rectangle.Right||info.Rectangle.Bottom>=info.Rectangle.Top
            ||field.Widgets[0].Rectangle!=info.Rectangle)throw operation.Unsupported("I64-image-widget-closure");
        var dictionary=widget.FormOutputValue??widget.Value;
        if(Has(dictionary,"R")||Has(dictionary,"D"))throw operation.Unsupported("I64-image-widget-closure");
        var ap=Field(dictionary,"AP");var normal=ap is null?null:Field(ap,"N");
        if(ap is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:1}||!Key(ap.Entries[0].Name,"N")
            ||normal is not {Kind:CopiedPdfKind.Dictionary,Entries.Length:2})throw operation.Unsupported("I64-image-widget-closure");
        CopiedPdfValue? offKey=null, onKey=null;CopiedPdfObject? offForm=null,onForm=null;
        foreach(var state in normal.Entries)
        {
            operation.Work(1);
            if(state.Value is not {Kind:CopiedPdfKind.Reference,Target:{ } target}
                ||target.StreamKind!=CopiedPdfStreamKind.Form||target.SourceObject is null||target.Stream is null)
                throw operation.Unsupported("I64-image-widget-closure");
            if(Key(state.Name,"Off")){if(offKey is not null)throw operation.Unsupported("I64-image-widget-closure");offKey=state.Value;offForm=target;}
            else{if(onKey is not null||state.Name.AsSpan().SequenceEqual("Off"u8))throw operation.Unsupported("I64-image-widget-closure");onKey=new(CopiedPdfKind.Name,bytes:state.Name);onForm=target;}
        }
        if(offKey is null||onKey is null||offForm is null||onForm is null||Key(onKey.Bytes,"Off"))throw operation.Unsupported("I64-image-widget-closure");
        var asValue=Field(dictionary,"AS");
        if(asValue is not {Kind:CopiedPdfKind.Name}||!StateEquals(asValue,onKey)&&!Key(asValue.Bytes,"Off"))
            throw operation.Unsupported("I64-image-widget-closure");
        var value=Field(dictionary,"V");
        if(value is {Kind:CopiedPdfKind.Null})value=null;
        var defaultValue=Field(dictionary,"DV");if(defaultValue is {Kind:CopiedPdfKind.Null})defaultValue=null;
        if(value is not null&&!StateEquals(value,onKey)&&!Key(value.Bytes,"Off")
            ||defaultValue is not null&&!StateEquals(defaultValue,onKey)&&!Key(defaultValue.Bytes,"Off"))
            throw operation.Unsupported("I64-image-widget-closure");
        var effective=value??new CopiedPdfValue(CopiedPdfKind.Name,bytes:"Off"u8.ToArray());
        if(!StateEquals(asValue,effective))throw operation.Unsupported("I64-image-widget-closure");
        AddFormEdge(offForm,offKey);AddFormEdge(onForm,onKey);

        var stateForms=new List<CopiedPdfObject>();
        AddStateForm(offForm);AddStateForm(onForm);
        var result=new List<PdfRedactionWidgetStateAppearanceOwner>();
        foreach(var stateForm in stateForms)
        {
            operation.Work(1);var identity=new PdfRedactionSourceIdentity(stateForm.SourceObject!.Value,stateForm.SourceGeneration);
            var formDict=stateForm.Value;var resources=Field(formDict,"Resources");var xobjects=resources is null?null:Field(resources,"XObject");
            if(resources is not {Kind:CopiedPdfKind.Dictionary}
                ||resources.Entries.Length==0&&xobjects is not null
                ||resources.Entries.Length==1&&(!Key(resources.Entries[0].Name,"XObject")||xobjects is not {Kind:CopiedPdfKind.Dictionary})
                ||resources.Entries.Length>1||resources.Entries.Length==1&&xobjects!.Entries.Length!=0&&xobjects.Entries.Length!=1)
                throw operation.Unsupported("I64-image-widget-closure");
            if(Field(formDict,"Type") is not {Kind:CopiedPdfKind.Name} type||!Key(type.Bytes,"XObject")
                ||Name(formDict,"Subtype")!="Form"||Number(formDict,"FormType")!=1||Has(formDict,"Group"))
                throw operation.Unsupported("I64-image-widget-closure");
            foreach(var entry in formDict.Entries){operation.Work(1);if(!Key(entry.Name,"Type")&&!Key(entry.Name,"Subtype")&&!Key(entry.Name,"FormType")&&!Key(entry.Name,"BBox")&&!Key(entry.Name,"Matrix")&&!Key(entry.Name,"Resources")&&!Key(entry.Name,"Length")&&!Key(entry.Name,"Filter")&&!Key(entry.Name,"DecodeParms"))throw operation.Unsupported("I64-image-widget-closure");}
            double width=info.Rectangle.Right-info.Rectangle.Left,height=info.Rectangle.Top-info.Rectangle.Bottom;var bbox=Field(formDict,"BBox");
            if(bbox is not {Kind:CopiedPdfKind.Array,Items.Length:4}||!IsNumber(bbox.Items[0],out var x0)||x0!=0||!IsNumber(bbox.Items[1],out var y0)||y0!=0
                ||!IsNumber(bbox.Items[2],out var x1)||x1!=width||!IsNumber(bbox.Items[3],out var y1)||y1!=height)
                throw operation.Unsupported("I64-image-widget-closure");
            if(Field(formDict,"Matrix") is { } matrix&&(matrix.Kind!=CopiedPdfKind.Array||matrix.Items.Length!=6
                ||!IsNumber(matrix.Items[0],out var ma)||ma!=1||!IsNumber(matrix.Items[1],out var mb)||mb!=0
                ||!IsNumber(matrix.Items[2],out var mc)||mc!=0||!IsNumber(matrix.Items[3],out var md)||md!=1
                ||!IsNumber(matrix.Items[4],out var me)||me!=0||!IsNumber(matrix.Items[5],out var mf)||mf!=0))
                throw operation.Unsupported("I64-image-widget-closure");
            if(xobjects is null||xobjects.Entries.Length==0)
            {
                result.Add(new(widgetOrder.OccurrencePage,widgetOrder.Ordinal,new(widgetObject,widgetGeneration),info.Rectangle,identity,null));
                continue;
            }
            if(xobjects.Entries.Length!=1||xobjects.Entries[0].Value is not {Kind:CopiedPdfKind.Reference,Target:{ } image}
                ||image.StreamKind!=CopiedPdfStreamKind.Image||image.SourceObject is not { } imageObject||image.Stream is null)
                throw operation.Unsupported("I64-image-widget-closure");
            ValidateImage(image);
            result.Add(new(widgetOrder.OccurrencePage,widgetOrder.Ordinal,new(widgetObject,widgetGeneration),info.Rectangle,identity,
                new(imageObject,image.SourceGeneration)));
        }
        var allowedImageEdges=new Dictionary<PdfRedactionSourceIdentity,HashSet<CopiedPdfValue>>();
        foreach(var owner in result)
        {
            if(!allowedFormEdges.ContainsKey(owner.Form))throw operation.Unsupported("I64-image-widget-closure");
            if(owner.Image is not { } imageIdentity)continue;
            var imageEdge=FindImageResourceEdge(owner.Form,imageIdentity);
            if(!allowedImageEdges.TryGetValue(imageIdentity,out var imageEdges)){operation.Reserve(128);imageEdges=new(ReferenceEqualityComparer.Instance);allowedImageEdges.Add(imageIdentity,imageEdges);}
            operation.Reserve(64);imageEdges.Add(imageEdge);
        }
        foreach(var owner in result)
        {
            operation.Work(1);if(owner.Image is not { } imageIdentity)continue;
            foreach(var obj in batch.Objects){Walk(obj.Value);if(obj.FormOutputValue is { } output)Walk(output);}
            foreach(var page in pages){operation.Work(1);Walk(page.Copied?.Resources??redactionResources![page.Index]);Walk(page.Copied?.Contents??redactionContents![page.Index]);}
            void Walk(CopiedPdfValue root)
            {
                operation.Reserve(128);var seen=new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);var pending=new List<(CopiedPdfValue Value,int Depth)>{(root,0)};
                for(int at=0;at<pending.Count;at++)
                {
                    operation.Work(1);var(item,depth)=pending[at];if(depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");if(!seen.Add(item))continue;
                    if(seen.Count>operation.MaximumObjects)throw operation.Limit("MaxProgramObjects");operation.Edge(checked((long)item.Items.Length+item.Entries.Length+(item.Target is null?0:1)));
                    if(item.Kind==CopiedPdfKind.Reference&&item.Target is { } target&&target.SourceObject==imageIdentity.Object&&target.SourceGeneration==imageIdentity.Generation)
                    {if(!allowedImageEdges.TryGetValue(imageIdentity,out var edges)||!edges.Contains(item))throw operation.Unsupported("I64-image-widget-closure");continue;}
                    if(item.Kind==CopiedPdfKind.Reference&&item.Target is { } formTarget&&formTarget.SourceObject==owner.Form.Object&&formTarget.SourceGeneration==owner.Form.Generation)
                    {if(!allowedFormEdges.TryGetValue(owner.Form,out var edges)||!edges.Contains(item))throw operation.Unsupported("I64-image-widget-closure");continue;}
                    if(item.Target is { } referenceTarget)pending.Add((referenceTarget.Value,depth+1));foreach(var child in item.Items)pending.Add((child,depth+1));foreach(var entry in item.Entries)pending.Add((entry.Value,depth+1));
                }
            }
        }
        operation.Reserve(checked(128L+128L*result.Count));return result.ToArray();

        void AddStateForm(CopiedPdfObject? stateForm){if(stateForm is null)throw operation.Unsupported("I64-image-widget-closure");foreach(var existing in stateForms){operation.Work(1);if(ReferenceEquals(existing,stateForm))return;}operation.Reserve(64);stateForms.Add(stateForm);}
        void AddFormEdge(CopiedPdfObject? stateForm,CopiedPdfValue? edge){if(stateForm?.SourceObject is not { } id||edge is null)throw operation.Unsupported("I64-image-widget-closure");var identity=new PdfRedactionSourceIdentity(id,stateForm.SourceGeneration);if(!allowedFormEdges.TryGetValue(identity,out var edges)){operation.Reserve(128);edges=new(ReferenceEqualityComparer.Instance);allowedFormEdges.Add(identity,edges);}operation.Reserve(64);edges.Add(edge);}
        CopiedPdfValue FindImageResourceEdge(PdfRedactionSourceIdentity formIdentity,PdfRedactionSourceIdentity imageIdentity){foreach(var obj in batch.Objects){operation.Work(1);if(obj.SourceObject!=formIdentity.Object||obj.SourceGeneration!=formIdentity.Generation)continue;var res=Field(obj.Value,"Resources");var xo=res is null?null:Field(res,"XObject");if(xo is null)break;foreach(var entry in xo.Entries){operation.Work(1);if(entry.Value.Target?.SourceObject==imageIdentity.Object&&entry.Value.Target.SourceGeneration==imageIdentity.Generation)return entry.Value;}}throw operation.Unsupported("I64-image-widget-closure");}
        void ValidateImage(CopiedPdfObject image){var value=image.Value;if(Has(value,"Mask")||Has(value,"SMask")||Has(value,"Matte")||Has(value,"SMaskInData")||Field(value,"ImageMask") is {Kind:CopiedPdfKind.Boolean,Integer:1})throw operation.Unsupported("I64-image-mask");if(Name(value,"ColorSpace")!="DeviceRGB"||Number(value,"BitsPerComponent")!=8||Field(value,"Interpolate") is not {Kind:CopiedPdfKind.Boolean,Integer:0})throw operation.Unsupported("I64-image-profile");if(Field(value,"Decode") is { } decode&&(decode.Kind!=CopiedPdfKind.Array||decode.Items.Length!=6||!IsNumber(decode.Items[0],out var d0)||d0!=0||!IsNumber(decode.Items[1],out var d1)||d1!=1||!IsNumber(decode.Items[2],out var d2)||d2!=0||!IsNumber(decode.Items[3],out var d3)||d3!=1||!IsNumber(decode.Items[4],out var d4)||d4!=0||!IsNumber(decode.Items[5],out var d5)||d5!=1))throw operation.Unsupported("I64-image-profile");}
        bool StateEquals(CopiedPdfValue left,CopiedPdfValue right)=>left.Kind==CopiedPdfKind.Name&&right.Kind==CopiedPdfKind.Name&&left.Bytes.AsSpan().SequenceEqual(right.Bytes);
        CopiedPdfValue? Field(CopiedPdfValue dictionary,string name){foreach(var entry in dictionary.Entries){operation.Work(1);if(Key(entry.Name,name))return entry.Value;}return null;}
        bool Has(CopiedPdfValue dictionary,string name)=>Field(dictionary,name)is not null;
        bool Key(byte[] name,string key)=>name.AsSpan().SequenceEqual(System.Text.Encoding.ASCII.GetBytes(key));
        string? Name(CopiedPdfValue dictionary,string key){var item=Field(dictionary,key);return item is {Kind:CopiedPdfKind.Name}?System.Text.Encoding.ASCII.GetString(item.Bytes):null;}
        long? Number(CopiedPdfValue dictionary,string key){var item=Field(dictionary,key);return item is {Kind:CopiedPdfKind.Number}?item.Integer:null;}
        bool IsNumber(CopiedPdfValue item,out double number){number=item.Real;return item.Kind==CopiedPdfKind.Number&&double.IsFinite(number);}
    }

    internal void StageRedactionNavigation(CopiedPdfBatch batch)
    {
        var operation = redactionParent!;
        var policy = operation as IPdfSanitizationOperation;
        if (batch.Navigation is not { } navigation)
        {
            if (batch.NavigationLinks.Length != 0)
                throw operation is IPdfSanitizationOperation sanitization
                    ? sanitization.UnsupportedSanitization("I65-navigation-unsupported")
                    : operation.Unsupported("I63-content-profile");
            return;
        }

        if (policy is null)
            throw operation.Unsupported("I63-content-profile");

        operation.Work(4);
        if ((!policy.RemoveActionsAndScripts && (navigation.PageLabels.Count != 0 || navigation.PageLabelRanges.Count != 0))
            || (policy.RemoveActionsAndScripts && navigation.PageLabels.Count != 0 && navigation.PageLabelRanges.Count == 0)
            || (!policy.RemoveActionsAndScripts && (navigation.PageLinks.Count != 0 || batch.NavigationLinks.Length != 0)))
            throw policy.UnsupportedSanitization("I65-navigation-unsupported");

        if (policy.RemoveActionsAndScripts && navigation.PageLabelRanges.Count != 0)
            StageRedactionPageLabels(navigation.PageLabelRanges, operation);

        if (navigation.NamedDestinations.Count != 0)
            SetNamedDestinations(navigation.NamedDestinations);
        if (navigation.Bookmarks.Count != 0)
            SetBookmarks(navigation.Bookmarks);

        if (policy.RemoveActionsAndScripts && navigation.PageLinks.Count != 0)
        {
            using var navigationOperation = PatternOperation.Borrow(this, operation.Operation,
                operation.Work, operation.Reserve, operation.Release, operation.Check);
            var candidate = new NavigationCandidate(this, navigationOperation, navigationNodes, navigationText);
            NavigationPageLinks? first = null, last = null;
            foreach (var sourcePage in navigation.PageLinks)
            {
                operation.Work(1);
                var nativePage = FindNativeLinks(sourcePage.PageIndex);
                if (nativePage is null || nativePage.Links.Length != sourcePage.Links.Count
                    || nativePage.InertOptionalContent.Length != sourcePage.Links.Count)
                    throw policy.UnsupportedSanitization("I65-navigation-unsupported");
                RequireCapacity(NavigationLinkLimit, sourcePage.Links.Count, "MaxLinksPerPage", operation.Operation);
                long previousStorage = candidate.Storage, previousNodes = candidate.Nodes, previousText = candidate.TextBytes;
                candidate.Node(); candidate.Reserve(128);
                var links = candidate.Array<NavigationLink>(sourcePage.Links.Count, IntPtr.Size);
                for (int index = 0; index < links.Length; index++)
                {
                    operation.Work(1);
                    var source = sourcePage.Links[index];
                    var target = source.Target switch
                    {
                        null => new NavigationTarget(),
                        PdfPageDestinationTarget page => new NavigationTarget
                        { Destination = candidate.Destination(page.Destination, "navigation") },
                        PdfNamedDestinationTarget named when FindNavigationName(named.Name, operation.Work) is not null
                            => new NavigationTarget { Name = candidate.NameText(named.Name, "navigation") },
                        _ => throw policy.UnsupportedSanitization("I65-navigation-unsupported")
                    };
                    links[index] = new NavigationLink
                    {
                        Rectangle = source.Rectangle,
                        Target = target,
                        Contents = source.Contents is null ? null : candidate.Text(source.Contents, "navigation"),
                        Print = source.Print,
                        Native = nativePage.Links[index],
                        Batch = batch,
                        SourcePageIndex = sourcePage.PageIndex,
                        SourceLinkIndex = index,
                        HasInertOptionalContent = nativePage.InertOptionalContent[index]
                    };
                }
                candidate.Reserve(128);
                var group = new NavigationPageLinks { Page = pages[sourcePage.PageIndex], Links = links,
                    Storage = candidate.Storage - previousStorage, Nodes = candidate.Nodes - previousNodes,
                    TextBytes = candidate.TextBytes - previousText };
                if (last is null) first = group; else last.Next = group;
                last = group;
            }
            navigationLinks = first;
            navigationNodes = checked(navigationNodes + candidate.Nodes);
            navigationText = checked(navigationText + candidate.TextBytes);
            liveStorage = checked(liveStorage + candidate.Storage);
        }

        ReleaseImportedNavigationProjection(batch, operation.Release, operation.Work);

        CopiedPdfNavigationLinks? FindNativeLinks(int page)
        {
            foreach (var value in batch.NavigationLinks)
            { operation.Work(1); if (value.SourcePageIndex == page) return value; }
            return null;
        }
    }

    private void StageRedactionPageLabels(IReadOnlyList<PdfPageLabelRange> ranges, IPdfRedactionOperation operation)
    {
        using var navigationOperation = PatternOperation.Borrow(this, operation.Operation,
            operation.Work, operation.Reserve, operation.Release, operation.Check);
        var candidate = new NavigationCandidate(this, navigationOperation, navigationLabelNodes, navigationLabelText);
        NavigationLabel[]? result = null;
        try
        {
            var rangeCount = ranges.Count;
            candidate.Node(rangeCount);
            result = candidate.Array<NavigationLabel>(rangeCount == 0 ? 0 : pageCount, IntPtr.Size);
            var next = 0;
            for (var index = 0; index < rangeCount; index++)
            {
                operation.Work(1);
                var range = ranges[index];
                if (range.StartPageIndex != next || range.StartPageIndex >= pageCount
                    || range.Style is < PdfPageLabelStyle.None or > PdfPageLabelStyle.LowerLetters || range.StartNumber <= 0
                    || range.Style == PdfPageLabelStyle.None && range.StartNumber != 1)
                    throw operation is IPdfSanitizationOperation pageLabelSanitization
                        ? pageLabelSanitization.UnsupportedSanitization("I65-navigation-unsupported")
                        : operation.Unsupported("I65-navigation-unsupported");
                var end = index + 1 == rangeCount ? pageCount : ranges[index + 1].StartPageIndex;
                if (end <= next || end > pageCount
                    || range.Style != PdfPageLabelStyle.None && range.StartNumber > long.MaxValue - (end - next - 1L))
                    throw operation is IPdfSanitizationOperation pageRangeSanitization
                        ? pageRangeSanitization.UnsupportedSanitization("I65-navigation-unsupported")
                        : operation.Unsupported("I65-navigation-unsupported");
                var prefix = candidate.Text(range.Prefix, nameof(ranges));
                while (next < end)
                {
                    candidate.Node(); candidate.Reserve(96);
                    var number = range.Style == PdfPageLabelStyle.None ? 1 : range.StartNumber + (next - range.StartPageIndex);
                    var displayed = NavigationValueData.FormatLabel(range.Style, prefix, number,
                        NavigationTextLimit - navigationText + navigationLabelText - candidate.TextBytes,
                        operation.Work, amount => { if (amount >= 0) candidate.Reserve(amount); else candidate.Release(-amount); },
                        name => ContentLimit(name, operation.Operation), out var storage, out var bytes);
                    displayed = null!; candidate.Release(storage); candidate.TextBytes += bytes;
                    result[next] = new(pages[next], range.Style, prefix, number); next++;
                }
            }

            var oldStorage = navigationLabelStorage;
            navigationLabels = result; result = null;
            PublishNavigationCounters(candidate, navigationLabelNodes, navigationLabelText, oldStorage);
            navigationLabelStorage = candidate.Storage;
            navigationLabelNodes = candidate.Nodes;
            navigationLabelText = candidate.TextBytes;
        }
        finally
        {
            if (result is not null) Array.Clear(result);
        }
    }

    private static void ValidateSanitizedLinkStructure(StructureImportData structure,
        CopiedPdfBatch batch, IPdfSanitizationOperation operation)
    {
        if (structure.Streams.Length != 0 || structure.ResourceUses.Length != 0)
            throw operation.UnsupportedSanitization("I65-link-structure-owner-unsupported");
        long storage = 0;
        var pending = new List<PdfStructureElementInfo>();
        void Push(PdfStructureElementInfo element)
        { operation.Reserve(64); storage = checked(storage + 64); operation.Work(1); pending.Add(element); }
        try
        {
            foreach (var root in structure.Snapshot.RootElements) Push(root);
            for (int at = 0; at < pending.Count; at++)
            {
                operation.Work(1);
                var element = pending[at];
                foreach (var item in element.Children)
                {
                    operation.Work(1);
                    if (item is PdfStructureElementInfo child) Push(child);
                    else if (item is PdfStructureObjectReferenceInfo reference
                        && reference.Kind == PdfStructureObjectKind.Annotation
                        && reference.AnnotationIndex is { } ordinal
                        && (uint)reference.PageIndex < (uint)structure.Pages.Count)
                    {
                        bool found = false;
                        foreach (var slot in batch.AnnotationSlots)
                        {
                            operation.Work(1);
                            if (slot.SourcePage == reference.PageIndex && slot.Ordinal == ordinal && slot.LinkIndex >= 0)
                            { found = true; break; }
                        }
                        if (!found) throw operation.UnsupportedSanitization("I65-link-structure-owner-unsupported");
                    }
                    else throw operation.UnsupportedSanitization("I65-link-structure-owner-unsupported");
                }
            }
            foreach (var item in structure.Objects)
            {
                operation.Work(1);
                if (item.Kind != PdfStructureObjectKind.Annotation)
                    throw operation.UnsupportedSanitization("I65-link-structure-owner-unsupported");
            }
        }
        finally { if (storage != 0) operation.Release(storage); }
    }

    internal void AttachRedactionBatch(CopiedPdfBatch batch, PdfImportOptions limits)
    {
        var b = redactionParent!;
        var sanitization = b as IPdfSanitizationOperation;
        bool hasFormPayload = batch.FormRoot is not null || batch.FormSnapshot is not null
            || batch.FormWidgets.Length != 0 || batch.FormAnnotationOrder.Length != 0
            || batch.FormHierarchyObjects.Length != 0;
        bool retainForm = sanitization is not null && batch.FormRoot is not null
            && batch.FormSnapshot is not null;
        bool retainAppearance = b is IPdfImageRedactionOperation { ImageRemovalRequestCount: > 0 };
        bool retainSanitizedLinks = sanitization is { RemoveActionsAndScripts: true }
            && batch.AnnotationSlots.Length != 0;
        bool retainSanitizedRedactAction = sanitization is { RemoveActionsAndScripts: true }
            && batch.AnnotationSlots.Length == 1
            && batch.AnnotationSlots[0].Info is PdfRemovedAnnotationInfo
            && batch.AnnotationSlots[0].Annotation is not null;
        bool retainSanitizedFileAttachment = sanitization is { RemoveDocumentMetadata: true,
            RemoveAttachmentsAndPortfolio: false, RemoveActionsAndScripts: false }
            && batch.AnnotationSlots.Length == 1
            && batch.AnnotationSlots[0].Info is PdfFileAttachmentAnnotationInfo
            && batch.AnnotationSlots[0].Annotation is not null;
        bool retainSanitizedAnnotationXmp = sanitization is { RemoveDocumentMetadata: true,
            RemoveAttachmentsAndPortfolio: false, RemoveActionsAndScripts: false, HasAnnotationXmpMetadataOwners: true };
        if (retainSanitizedFileAttachment)
        {
            var slot = batch.AnnotationSlots[0];
            if (slot.LinkIndex >= 0 || slot.SourceObject is null || slot.SourceGeneration is null)
                throw sanitization!.UnsupportedSanitization("I65-attachments-unsupported");
        }
        if (retainSanitizedLinks)
            foreach (var slot in batch.AnnotationSlots)
            {
                b.Work(1);
                if ((slot.Annotation is not null && !(retainSanitizedRedactAction
                        && slot.Info is PdfRemovedAnnotationInfo))
                    || slot.LinkIndex < 0 && !IsRetainedWidget(slot)
                        && !(retainSanitizedRedactAction && slot.Info is PdfRemovedAnnotationInfo))
                    throw sanitization!.UnsupportedSanitization("I65-navigation-unsupported");
            }
        bool retainWidgetAppearance = redactionWidgetAppearanceOwners.Length != 0||redactionWidgetStateAppearanceOwners.Length!=0;
        if (hasFormPayload && !retainForm && !retainWidgetAppearance)
            throw sanitization is null ? b.Unsupported("I63-semantic-closure")
                : sanitization.UnsupportedSanitization("I65-form-unsupported");
        if (retainForm)
        {
            foreach (var slot in batch.AnnotationSlots)
            {
                b.Work(1);
                if (slot.Annotation is not null || slot.LinkIndex >= 0 && !retainSanitizedLinks)
                    throw sanitization!.UnsupportedSanitization("I65-form-unsupported");
            }
        }
        if (retainAppearance)
            foreach (var slot in batch.AnnotationSlots)
            {
                b.Work(1);
                if (slot.Annotation is not null && slot.Info is not PdfStampAnnotationInfo and not PdfSquareAnnotationInfo)
                    throw b.Unsupported("I64-image-appearance-closure");
            }
        copiedBatches = lastCopiedBatch = batch;
        foreach (var obj in batch.Objects)
        {
            b.Work(1);
            if (obj.StreamKind == CopiedPdfStreamKind.Appearance && !retainForm && !retainAppearance && !retainSanitizedLinks)
                throw b.Unsupported("I63-content-profile");
            if (obj.StreamKind == CopiedPdfStreamKind.Image) ValidateImageRedactionObject(obj);
        }
        if (batch.Structure is not null && !retainSanitizedLinks
            || !retainForm && !retainAppearance && !retainSanitizedLinks && !retainSanitizedFileAttachment
                && !retainSanitizedAnnotationXmp
                && batch.AnnotationSlots.Length != 0)
            throw b.Unsupported(retainAppearance && batch.Structure is not null
                ? "I64-image-appearance-closure" : "I63-semantic-closure");
        if (batch.Structure is { } linkStructure && retainSanitizedLinks)
            ValidateSanitizedLinkStructure(linkStructure, batch, sanitization!);
        if (batch.OptionalContent is not null || batch.OptionalCatalog is not null || batch.Navigation is not null
            || batch.TransparencyGroups != 0 || batch.SoftMasks != 0 || batch.OutputIntents.Length != 0)
            throw b.Unsupported("I63-content-profile");
        ValidateCopiedGraph(batch, limits, b.Work, b.Reserve, b.Release);
        PreflightDirectImageRedactionForms(batch);
        copiedObjectCount = batch.Objects.Length;
        copiedFontCount = batch.Fonts.Length; copiedImageCount = batch.BaseImageCount;
        for (int i = 0; i < pageCount; i++)
        {
            b.Work(1); pages[i].Copied = new(batch, redactionResources![i], redactionContents![i],
                redactionGraphics![i], redactionCommands![i]);
        }
        if (retainForm || retainAppearance || retainSanitizedLinks || retainSanitizedFileAttachment)
        {
            FormLifecycle? lifecycle = null;
            if (retainForm || retainAppearance)
            {
                var part = BindFormPart(batch, pages, 0, b.Reserve, b.Work);
                lifecycle = StageFormLifecycle([part], pages, b.Reserve, b.Work, b.Operation);
            }
            var annotationBindings = BindImportedAnnotations(batch, pages, 0, navigationLinks,
                b.Reserve, b.Work, b.Operation, false, null);
            StructureImportPlan? structurePlan = null;
            if (batch.Structure is { } structureSource)
            {
                var selection = new int[pages.Length];
                for (int i = 0; i < selection.Length; i++) { b.Work(1); selection[i] = i; }
                structurePlan = StageStructureImport(structureSource, selection, pages,
                    StructureResourceLimits.From(options), 0, b.Reserve, b.Work, b.Check, b.Operation,
                    (item, occurrence) => ResolveImportedStructureObject(item, occurrence, structureSource,
                        selection, pages, annotationBindings, b.Reserve, b.Work, b.Operation),
                    (item, occurrence) => ResolveImportedStructureStream(item, occurrence, structureSource,
                        selection, pages, annotationBindings, b.Reserve, b.Work, b.Operation));
                RequireImportedStructureObjectOwnership(pages, annotationBindings, structurePlan,
                    b.Reserve, b.Work, b.Operation);
                batch.Structure = null;
                b.Release(structureSource.Storage);
            }
            using (var annotationOperation = PatternOperation.Borrow(this, b.Operation,
                b.Work, b.Reserve, b.Release, b.Check))
            {
                var annotationCandidate = new AnnotationCandidate(this, annotationOperation);
                MeasureAnnotationCandidate(annotationCandidate, candidatePages: pages,
                    imported: annotationBindings, token: b.Token);
            }
            if (lifecycle is not null) PublishFormLifecycle(lifecycle);
            structurePlan?.Apply();
            foreach (var binding in annotationBindings)
            {
                b.Work(1);
                binding.Page.AnnotationOrder = binding.Slots;
                if (binding.Slots.Length != 0) annotationOwnerActive = true;
            }
        }
        // Register only independently imported byte owners. Each wiping pass is
        // prepaid while allocation/check failures can still abort the candidate.
        b.Reserve(512L + 64L * batch.Objects.Length);
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance); var pending = new List<CopiedPdfValue>();
        foreach (var obj in batch.Objects) { b.Work(1); Own(obj.Stream); pending.Add(obj.Value); }
        foreach (var root in redactionResources!) pending.Add(root);
        foreach (var root in redactionContents!) pending.Add(root);
        for (int at = 0; at < pending.Count; at++)
        {
            b.Work(1); var value = pending[at]; if (!seen.Add(value)) continue;
            b.Edge(checked((long)value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1)));
            b.Reserve(128L + 16L * (value.Items.Length + value.Entries.Length)); Own(value.Bytes);
            foreach (var item in value.Items) { b.Work(1); pending.Add(item); }
            foreach (var entry in value.Entries) { b.Work(1); Own(entry.Name); pending.Add(entry.Value); }
            if (value.Target is { } target) pending.Add(target.Value);
        }
        pending.Clear(); seen.Clear();
        void Own(byte[]? bytes)
        {
            if (bytes is null || bytes.Length == 0 || !seen.Add(bytes)) return;
            b.Reserve(128); b.Work(bytes.Length); redactionOwners.Add(bytes);
        }

        bool IsRetainedWidget(CopiedAnnotationSlot slot)
        {
            if (!retainForm || slot.Info is not PdfWidgetAnnotationInfo) return false;
            foreach (var order in batch.FormAnnotationOrder)
            {
                b.Work(1);
                if (order.OccurrencePage == slot.Occurrence && order.SourcePage == slot.SourcePage
                    && order.Ordinal == slot.Ordinal && order.Widget is not null) return true;
            }
            return false;
        }
    }

    private void PreflightDirectImageRedactionForms(CopiedPdfBatch batch)
    {
        var operation = redactionParent!;
        var forms = new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        var groupImages = new Dictionary<CopiedPdfObject,CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var groupPairedMasks = new Dictionary<CopiedPdfObject,(CopiedPdfObject Parent,CopiedPdfValue ParentEdge,CopiedPdfValue MaskEdge,CopiedPdfValue ParentMaskEdge)>(ReferenceEqualityComparer.Instance);
        var groupParentEdgeUses = new Dictionary<CopiedPdfValue,int>(ReferenceEqualityComparer.Instance);
        var groupMaskEdgeUses = new Dictionary<CopiedPdfValue,int>(ReferenceEqualityComparer.Instance);
        operation.Reserve(256);
        bool groupRemoval = operation is IPdfImageRedactionOperation { ImageRemovalRequestCount: > 0 };
        foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.StreamKind != CopiedPdfStreamKind.Form) continue;
            if (obj.Stream is null || obj.Value.Kind != CopiedPdfKind.Dictionary) throw operation.Unsupported("I64-image-form-profile");
            forms.Add(obj);
            var dictionary = obj.Value;
            bool hasGroup = Field(dictionary, "Group") is not null;
            foreach (var entry in dictionary.Entries)
            {
                operation.Work(1);
                if (CopiedKey(entry.Name, "Type", operation.Work) || CopiedKey(entry.Name, "Subtype", operation.Work)
                    || CopiedKey(entry.Name, "FormType", operation.Work) || CopiedKey(entry.Name, "BBox", operation.Work)
                    || CopiedKey(entry.Name, "Matrix", operation.Work) || CopiedKey(entry.Name, "Resources", operation.Work)
                    || groupRemoval && CopiedKey(entry.Name, "Group", operation.Work)
                    || CopiedKey(entry.Name, "Length", operation.Work) || CopiedKey(entry.Name, "Filter", operation.Work)
                    || CopiedKey(entry.Name, "DecodeParms", operation.Work)) continue;
                throw operation.Unsupported(hasGroup ? "I64-image-group-closure" : "I64-image-form-profile");
            }
            var subtype = Field(dictionary, "Subtype") is { } rawSubtype ? Dereference(rawSubtype) : throw operation.Unsupported("I64-image-form-profile");
            if (subtype.Kind != CopiedPdfKind.Name || !subtype.Bytes.AsSpan().SequenceEqual("Form"u8))
                throw operation.Unsupported("I64-image-form-profile");
            if (Field(dictionary, "Type") is { } rawType)
            {
                var type = Dereference(rawType);
                if (type.Kind != CopiedPdfKind.Name || !type.Bytes.AsSpan().SequenceEqual("XObject"u8))
                    throw operation.Unsupported("I64-image-form-profile");
            }
            if (Field(dictionary, "FormType") is { } rawFormType
                && Dereference(rawFormType) is not { Kind: CopiedPdfKind.Number, Integer: 1 })
                throw operation.Unsupported("I64-image-form-profile");
            if (Field(dictionary, "Resources") is not { } resourceValue || Dereference(resourceValue).Kind != CopiedPdfKind.Dictionary)
                throw operation.Unsupported("I64-image-form-profile");
            if (Field(dictionary, "Group") is { } groupValue)
            {
                if (!groupRemoval) throw operation.Unsupported("I64-image-group-closure");
                var group = Dereference(groupValue);
                if (group.Kind != CopiedPdfKind.Dictionary || group.Entries.Length != 4
                    || Name(Field(group, "S")) != "Transparency"
                    || !Boolean(Field(group, "I"), true)
                    || !Boolean(Field(group, "K"), false)
                    || Name(Field(group, "CS")) != "DeviceRGB")
                    throw operation.Unsupported("I64-image-group-closure");
                foreach (var entry in group.Entries)
                {
                    operation.Work(1);
                    if (!CopiedKey(entry.Name, "S", operation.Work) && !CopiedKey(entry.Name, "I", operation.Work)
                        && !CopiedKey(entry.Name, "K", operation.Work) && !CopiedKey(entry.Name, "CS", operation.Work))
                        throw operation.Unsupported("I64-image-group-closure");
                }
                if (Field(dictionary, "Type") is not { } explicitType || Name(explicitType) != "XObject"
                    || NumberValue(Field(dictionary, "FormType")) != 1
                    || Field(dictionary, "BBox") is not { Kind: CopiedPdfKind.Array, Items.Length: 4 } bbox
                    || !Number(bbox.Items[0], out var x0) || x0 != 0 || !Number(bbox.Items[1], out var y0) || y0 != 0
                    || !Number(bbox.Items[2], out var x1) || x1 <= 0 || !Number(bbox.Items[3], out var y1) || y1 <= 0)
                    throw operation.Unsupported("I64-image-group-closure");
                if (Field(dictionary, "Matrix") is { } matrix
                    && (matrix.Kind != CopiedPdfKind.Array || matrix.Items.Length != 6
                        || !Number(matrix.Items[0], out var ma) || ma != 1 || !Number(matrix.Items[1], out var mb) || mb != 0
                        || !Number(matrix.Items[2], out var mc) || mc != 0 || !Number(matrix.Items[3], out var md) || md != 1
                        || !Number(matrix.Items[4], out var me) || me != 0 || !Number(matrix.Items[5], out var mf) || mf != 0))
                    throw operation.Unsupported("I64-image-group-closure");
                var resources = Dereference(Field(dictionary, "Resources")!);
                if (resources.Kind != CopiedPdfKind.Dictionary || resources.Entries.Length != 1
                    || !CopiedKey(resources.Entries[0].Name, "XObject", operation.Work)
                    || Dereference(resources.Entries[0].Value) is not { Kind: CopiedPdfKind.Dictionary } xobjects)
                    throw operation.Unsupported("I64-image-group-closure");
                CopiedPdfValue? imageEdge=null;CopiedPdfObject? image=null;
                CopiedPdfValue? maskEdge=null;CopiedPdfObject? mask=null;
                byte[]? imageResourceName=null;byte[]? maskResourceName=null;
                foreach(var entry in xobjects.Entries)
                {
                    operation.Work(1);
                    if(entry.Value is not {Kind:CopiedPdfKind.Reference,Target:{StreamKind:CopiedPdfStreamKind.Image} target})
                        throw operation.Unsupported("I64-image-group-closure");
                    if(target.MaskImage)
                    {if(target.BaseImage)throw operation.Unsupported("I64-image-mask");if(mask is not null)throw operation.Unsupported("I64-image-mask-shared");mask=target;maskEdge=entry.Value;maskResourceName=entry.Name;}
                    else
                    {if(image is not null)throw operation.Unsupported("I64-image-group-closure");image=target;imageEdge=entry.Value;imageResourceName=entry.Name;}
                }
                var rawSoftMask=image is null?null:Field(image.Value,"SMask");
                bool hasSoftMask=rawSoftMask is not null&&Dereference(rawSoftMask).Kind!=CopiedPdfKind.Null;
                var rawHardMask=image is null?null:Field(image.Value,"Mask");
                bool hasHardMask=rawHardMask is not null&&Dereference(rawHardMask).Kind!=CopiedPdfKind.Null;
                if (image is null||imageEdge is null||image.Stream is null || image.Value.Kind != CopiedPdfKind.Dictionary)
                    throw operation.Unsupported("I64-image-group-closure");
                bool intrinsicAlpha=CopiedJpxIntrinsicAlpha(image.Value);
                if (rawHardMask is { Kind: not CopiedPdfKind.Reference } && hasHardMask
                    || HasNonNullValue(Field(image.Value, "Matte"))
                    || HasNonzeroNumber(Field(image.Value, "SMaskInData"))&&!intrinsicAlpha
                    || Field(image.Value, "ImageMask") is { Kind: CopiedPdfKind.Boolean, Integer: 1 })
                    throw operation.Unsupported("I64-image-mask");
                if(hasSoftMask&&hasHardMask)throw operation.Unsupported("I64-image-mask");
                if(hasHardMask&&rawHardMask is not{Kind:CopiedPdfKind.Reference,Target:{StreamKind:CopiedPdfStreamKind.Image,MaskImage:true,BaseImage:false}})
                    throw operation.Unsupported("I64-image-mask");
                if(hasHardMask&&mask is null)throw operation.Unsupported("I64-image-mask-shared");
                if(!hasHardMask&&mask is not null&&!hasSoftMask)throw operation.Unsupported("I64-image-mask-shared");
                if(hasSoftMask&&rawSoftMask is not{Kind:CopiedPdfKind.Reference,Target:{StreamKind:CopiedPdfStreamKind.Image,MaskImage:true,BaseImage:false}})
                    throw operation.Unsupported("I64-image-mask");
                if(hasSoftMask&&mask is null)throw operation.Unsupported("I64-image-mask-shared");
                if((hasSoftMask||hasHardMask)&&imageResourceName!.AsSpan().SequenceEqual(maskResourceName!))
                    throw operation.Unsupported("I64-image-group-closure");
                if(xobjects.Entries.Length!=((hasSoftMask||hasHardMask)?2:1))
                    throw operation.Unsupported("I64-image-group-closure");
                CopiedPdfValue? softMaskEdge=null;
                CopiedPdfValue? hardMaskEdge=null;
                if(hasSoftMask)
                {
                    softMaskEdge=rawSoftMask;
                    if(softMaskEdge is not {Kind:CopiedPdfKind.Reference}||mask is null
                        ||!ReferenceEquals(softMaskEdge.Target,mask)||mask.SourceObject is null)
                        throw operation.Unsupported("I64-image-mask");
                    ValidateCopiedImageSoftMaskRemovalProfile(mask);
                    if(!Boolean(Field(mask.Value,"Interpolate"),false))throw operation.Unsupported("I64-image-mask");
                    if(ImageDimension(image.Value,"Width")!=ImageDimension(mask.Value,"Width")
                        ||ImageDimension(image.Value,"Height")!=ImageDimension(mask.Value,"Height"))
                        throw operation.Unsupported("I64-image-mask");
                }
                if(hasHardMask)
                {
                    hardMaskEdge=rawHardMask;
                    if(hardMaskEdge is not{Kind:CopiedPdfKind.Reference}||mask is null
                        ||!ReferenceEquals(hardMaskEdge.Target,mask)||mask.SourceObject is null
                        ||ReferenceEquals(maskEdge,hardMaskEdge))
                        throw operation.Unsupported("I64-image-mask-shared");
                    ValidateCopiedImageHardMask(mask);
                    if(!Boolean(Field(mask.Value,"Interpolate"),false))throw operation.Unsupported("I64-image-mask");
                    if(ImageDimension(image.Value,"Width")!=ImageDimension(mask.Value,"Width")
                        ||ImageDimension(image.Value,"Height")!=ImageDimension(mask.Value,"Height"))
                        throw operation.Unsupported("I64-image-mask");
                }
                if(intrinsicAlpha)
                {
                    if(hasSoftMask||hasHardMask||xobjects.Entries.Length!=1
                        ||Name(Field(image.Value,"ColorSpace"))!="DeviceRGB")
                        throw operation.Unsupported(hasSoftMask||hasHardMask?"I64-image-mask":"I64-image-profile");
                    if(ImageDimension(image.Value,"Width")<=0||ImageDimension(image.Value,"Width")>int.MaxValue
                        ||ImageDimension(image.Value,"Height")<=0||ImageDimension(image.Value,"Height")>int.MaxValue)
                        throw operation.Unsupported("I64-image-profile");
                }
                else
                {
                    if (Name(Field(image.Value, "ColorSpace")) != "DeviceRGB"
                        || NumberValue(Field(image.Value, "BitsPerComponent")) != 8
                        || !Boolean(Field(image.Value, "Interpolate"), false))
                        throw operation.Unsupported("I64-image-profile");
                    if (Field(image.Value, "Decode") is { } decode
                        && (decode.Kind != CopiedPdfKind.Array || decode.Items.Length != 6
                            || !Number(decode.Items[0], out var d0) || d0 != 0 || !Number(decode.Items[1], out var d1) || d1 != 1
                            || !Number(decode.Items[2], out var d2) || d2 != 0 || !Number(decode.Items[3], out var d3) || d3 != 1
                            || !Number(decode.Items[4], out var d4) || d4 != 0 || !Number(decode.Items[5], out var d5) || d5 != 1))
                        throw operation.Unsupported("I64-image-profile");
                }
                if(groupImages.ContainsKey(image))throw operation.Unsupported("I64-image-group-closure");
                operation.Reserve(128);
                groupImages.Add(image, imageEdge);
                groupParentEdgeUses.Add(imageEdge,0);
                if(hasSoftMask)
                {
                    if(mask is null||maskEdge is null||groupPairedMasks.ContainsKey(mask))throw operation.Unsupported("I64-image-mask-shared");
                    if(ReferenceEquals(maskEdge,softMaskEdge))throw operation.Unsupported("I64-image-mask-shared");
                    operation.Reserve(128);groupPairedMasks.Add(mask,(image,imageEdge,maskEdge,softMaskEdge!));
                    groupMaskEdgeUses.Add(maskEdge,0);groupMaskEdgeUses.Add(softMaskEdge!,0);
                }
                else if(hasHardMask)
                {
                    if(mask is null||maskEdge is null||groupPairedMasks.ContainsKey(mask))throw operation.Unsupported("I64-image-mask-shared");
                    if(ReferenceEquals(maskEdge,hardMaskEdge))throw operation.Unsupported("I64-image-mask-shared");
                    operation.Reserve(128);groupPairedMasks.Add(mask,(image,imageEdge,maskEdge,hardMaskEdge!));
                    groupMaskEdgeUses.Add(maskEdge,0);groupMaskEdgeUses.Add(hardMaskEdge!,0);
                }
            }
        }
        if (forms.Count == 0) return;

        var permitted = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        foreach (var page in pages)
        {
            operation.Work(1); if (page.Copied is not { } copied) throw operation.Unsupported("I64-image-form-closure");
            var resources = Dereference(copied.Resources);
            if (resources.Kind != CopiedPdfKind.Dictionary) throw operation.Unsupported("I64-image-form-closure");
            var xobjectsValue = Field(resources, "XObject"); if (xobjectsValue is null) continue;
            var xobjects = Dereference(xobjectsValue);
            if (xobjects.Kind != CopiedPdfKind.Dictionary) throw operation.Unsupported("I64-image-form-closure");
            foreach (var entry in xobjects.Entries)
            {
                operation.Work(1);
                var value = entry.Value;
                if (value.Kind == CopiedPdfKind.Reference && value.Target is { StreamKind: CopiedPdfStreamKind.Form } target)
                { operation.Reserve(128); permitted.Add(value); }
            }
        }
        foreach (var slot in batch.AnnotationSlots)
        {
            operation.Work(1);
            if (slot.Info is not PdfStampAnnotationInfo and not PdfSquareAnnotationInfo
                || slot.Annotation?.Value is not { Kind: CopiedPdfKind.Dictionary } annotation)
                continue;
            var ap = Field(annotation, "AP"); var normal = ap is { Kind: CopiedPdfKind.Dictionary } ? Field(ap, "N") : null;
            if (normal is { Kind: CopiedPdfKind.Reference, Target: { StreamKind: CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance } target })
            {
                if (groupImages.Count != 0 && forms.Contains(target) && Field(target.Value, "Group") is not null)
                    throw operation.Unsupported("I64-image-group-closure");
                operation.Reserve(128); permitted.Add(normal);
            }
        }
        foreach (var form in forms)
        {
            operation.Work(1); bool found = false;
            foreach (var edge in permitted)
            { operation.Work(1); if (ReferenceEquals(edge.Target, form)) { found = true; break; } }
            if (!found) throw operation.Unsupported("I64-image-form-owner");
        }

        operation.Reserve(256); var seen = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var pending = new List<CopiedPdfValue>();
        foreach (var obj in batch.Objects) { operation.Work(1); operation.Reserve(128); pending.Add(obj.Value); }
        foreach (var page in pages)
        { operation.Work(1); operation.Reserve(256); pending.Add(page.Copied!.Resources); pending.Add(page.Copied.Contents); }
        for (int at = 0; at < pending.Count; at++)
        {
            operation.Work(1); var value = pending[at];
            if (value.Kind == CopiedPdfKind.Reference && value.Target is { StreamKind: CopiedPdfStreamKind.Form } target
                && !permitted.Contains(value)) throw operation.Unsupported("I64-image-form-owner");
            if (value.Kind == CopiedPdfKind.Reference && value.Target is { } imageTarget
                && groupImages.TryGetValue(imageTarget, out var allowedImageEdge))
            {
                if(!ReferenceEquals(value,allowedImageEdge))throw operation.Unsupported("I64-image-group-closure");
                groupParentEdgeUses[allowedImageEdge]=checked(groupParentEdgeUses[allowedImageEdge]+1);
            }
            if(value.Kind==CopiedPdfKind.Reference&&value.Target is { } maskTarget
                &&groupPairedMasks.TryGetValue(maskTarget,out var allowedMaskEdges))
            {
                if(ReferenceEquals(value,allowedMaskEdges.MaskEdge)||ReferenceEquals(value,allowedMaskEdges.ParentMaskEdge))
                    groupMaskEdgeUses[value]=checked(groupMaskEdgeUses[value]+1);
                else throw operation.Unsupported("I64-image-mask-shared");
            }
            if (!seen.Add(value)) continue;
            if (seen.Count > operation.MaximumObjects) throw operation.Limit("MaxProgramObjects");
            operation.Edge(checked((long)value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1)));
            operation.Reserve(checked(128L + 16L * (value.Items.Length + value.Entries.Length)));
            if (value.Target is { } reference) { operation.Reserve(128); pending.Add(reference.Value); }
            foreach (var item in value.Items) { operation.Work(1); operation.Reserve(128); pending.Add(item); }
            foreach (var entry in value.Entries) { operation.Work(1); operation.Reserve(128); pending.Add(entry.Value); }
        }
        foreach(var edge in groupParentEdgeUses){operation.Work(1);if(edge.Value!=1)throw operation.Unsupported("I64-image-group-closure");}
        foreach(var edge in groupMaskEdgeUses){operation.Work(1);if(edge.Value!=1)throw operation.Unsupported("I64-image-mask-shared");}
        pending.Clear(); seen.Clear(); permitted.Clear(); forms.Clear(); groupImages.Clear(); groupPairedMasks.Clear();
        groupParentEdgeUses.Clear();groupMaskEdgeUses.Clear();

        bool CopiedJpxIntrinsicAlpha(CopiedPdfValue dictionary)
        {
            var rawAlpha=Field(dictionary,"SMaskInData");if(rawAlpha is null)return false;
            var alpha=Dereference(rawAlpha);
            if(alpha.Kind==CopiedPdfKind.Number&&alpha.Integer==0)return false;
            if(alpha.Kind!=CopiedPdfKind.Number||alpha.Integer!=1)throw operation.Unsupported("I64-image-mask");
            if(HasNonNullValue(Field(dictionary,"Mask"))||HasNonNullValue(Field(dictionary,"SMask"))
                ||HasNonNullValue(Field(dictionary,"Matte"))
                ||Field(dictionary,"ImageMask") is {Kind:CopiedPdfKind.Boolean,Integer:1})
                throw operation.Unsupported("I64-image-mask");
            if(Name(Field(dictionary,"ColorSpace"))!="DeviceRGB")throw operation.Unsupported("I64-image-profile");
            var rawFilters=Field(dictionary,"Filter");if(rawFilters is null)throw operation.Unsupported("I64-image-profile");
            var filters=Dereference(rawFilters);
            CopiedPdfValue[] chain=filters.Kind==CopiedPdfKind.Array?filters.Items:[filters];
            if(chain.Length==0)throw operation.Unsupported("I64-image-profile");
            operation.Work(chain.Length);
            for(int index=0;index<chain.Length;index++)
            {
                var filter=Dereference(chain[index]);
                if(filter.Kind!=CopiedPdfKind.Name)throw operation.Unsupported("I64-image-profile");
                var name=filter.Bytes.AsSpan();
                bool supportedPrefix=name.SequenceEqual("FlateDecode"u8)||name.SequenceEqual("ASCIIHexDecode"u8)
                    ||name.SequenceEqual("ASCII85Decode"u8)||name.SequenceEqual("LZWDecode"u8)||name.SequenceEqual("RunLengthDecode"u8);
                if(index==chain.Length-1)
                {if(!name.SequenceEqual("JPXDecode"u8))throw operation.Unsupported("I64-image-profile");}
                else if(!supportedPrefix)throw operation.Unsupported("I64-image-profile");
            }
            if(Field(dictionary,"DecodeParms") is { } rawParameters)
            {
                var parameters=Dereference(rawParameters);
                if(parameters.Kind!=CopiedPdfKind.Null)
                {
                    if(filters.Kind==CopiedPdfKind.Array)
                    {
                        if(parameters.Kind!=CopiedPdfKind.Array||parameters.Items.Length!=chain.Length)
                            throw operation.Unsupported("I64-image-profile");
                        foreach(var item in parameters.Items)
                        {
                            operation.Work(1);var settings=Dereference(item);
                            if(settings.Kind!=CopiedPdfKind.Null
                                &&(settings.Kind!=CopiedPdfKind.Dictionary||settings.Entries.Length!=0))
                                throw operation.Unsupported("I64-image-profile");
                        }
                    }
                    else if(parameters.Kind!=CopiedPdfKind.Dictionary||parameters.Entries.Length!=0)
                        throw operation.Unsupported("I64-image-profile");
                }
            }
            if(Field(dictionary,"Decode") is { } rawDecode)
            {
                var decode=Dereference(rawDecode);
                if(decode.Kind!=CopiedPdfKind.Null)
                {
                    if(decode.Kind!=CopiedPdfKind.Array||decode.Items.Length!=6)
                        throw operation.Unsupported("I64-image-profile");
                    foreach(var item in decode.Items)
                    {operation.Work(1);if(!Number(item,out _))throw operation.Unsupported("I64-image-profile");}
                }
            }
            return true;
        }

        CopiedPdfValue Dereference(CopiedPdfValue value)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                operation.Work(1);
                if (++depth > operation.MaximumDepth || value.Target is not { } target) throw operation.Unsupported("I64-image-form-closure");
                value = target.Value;
            }
            return value;
        }
        CopiedPdfValue? Field(CopiedPdfValue dictionary, string name)
        {
            foreach (var entry in dictionary.Entries)
            { operation.Work(1); if (CopiedKey(entry.Name, name, operation.Work)) return entry.Value; }
            return null;
        }
        string? Name(CopiedPdfValue? value)
        {
            if (value is null) return null;
            value = Dereference(value);
            return value.Kind == CopiedPdfKind.Name ? System.Text.Encoding.ASCII.GetString(value.Bytes) : null;
        }
        bool Number(CopiedPdfValue value, out double number)
        { value = Dereference(value); number = value.Real; return value.Kind == CopiedPdfKind.Number && double.IsFinite(number); }
        long? NumberValue(CopiedPdfValue? value)
        { if(value is null)return null;value=Dereference(value);return value.Kind==CopiedPdfKind.Number?value.Integer:null; }
        bool HasNonzeroNumber(CopiedPdfValue? value)
        { return value is not null && NumberValue(value) is { } number && number!=0; }
        bool HasNonNullValue(CopiedPdfValue? value)
        { return value is not null && Dereference(value).Kind != CopiedPdfKind.Null; }
        bool Boolean(CopiedPdfValue? value,bool expected)
        { if(value is null)return false;value=Dereference(value);return value.Kind==CopiedPdfKind.Boolean&&value.Integer==(expected?1:0); }
        long ImageDimension(CopiedPdfValue dictionary,string name)
        {var dimension=Field(dictionary,name);return dimension is { } value&&NumberValue(value) is { } number?number:throw operation.Unsupported("I64-image-mask");}
    }

    internal void ReplaceRedactionPage(int pageIndex, byte[] body)
    {
        var b = redactionParent!; var old = pages[pageIndex].Copied!;
        if (copiedObjectCount >= b.MaximumObjects) throw b.Limit("MaxProgramObjects");
        b.Reserve(512L + 8L * (copiedObjectCount + 1)); b.Work(copiedObjectCount + body.Length);
        var obj = new CopiedPdfObject(copiedObjectCount, CopiedPdfStreamKind.Content)
            { Value = new(CopiedPdfKind.Dictionary), Stream = body };
        var objects = new CopiedPdfObject[copiedObjectCount + 1]; old.Batch.Objects.CopyTo(objects,0); objects[^1] = obj;
        old.Batch.Objects = objects; copiedObjectCount++;
        redactionOwners.Add(body);
        pages[pageIndex].Copied = old with { Contents = new(CopiedPdfKind.Reference,target:obj) };
    }
    internal void ReplaceRedactionForm(PdfRedactionSourceIdentity identity, byte[] body)
    {
        var operation = redactionParent!;
        if (body.LongLength > operation.MaximumRewrittenBytes) throw operation.Limit("MaxRewrittenBytes");
        CopiedPdfObject? target = null; int matches = 0;
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject != identity.Object || obj.SourceGeneration != identity.Generation) continue;
            if (obj.StreamKind != CopiedPdfStreamKind.Form || obj.Stream is null || obj.Value.Kind != CopiedPdfKind.Dictionary)
                throw operation.Unsupported("I64-image-form-closure");
            target = obj; matches++;
        }
        if (matches != 1 || target is null || redactionFormReplacements.ContainsKey(identity))
            throw operation.Unsupported("I64-image-form-closure");
        var entries = target.Value.Entries; long storage = checked(512L + 64L * (entries.Length + 1));
        operation.Reserve(storage); operation.Work(checked(entries.Length + body.Length));
        var rewritten = new List<CopiedPdfEntry>(entries.Length + 1);
        foreach (var entry in entries)
        {
            operation.Work(1);
            if (entry.Name.AsSpan().SequenceEqual("Length"u8) || entry.Name.AsSpan().SequenceEqual("Filter"u8)
                || entry.Name.AsSpan().SequenceEqual("DecodeParms"u8)) continue;
            rewritten.Add(entry);
        }
        operation.Reserve(128); var lengthName = "Length"u8.ToArray(); redactionOwners.Add(lengthName);
        rewritten.Add(new(lengthName, new(CopiedPdfKind.Number, integer: body.Length, real: body.Length)));
        redactionFormReplacements.Add(identity, target);
        target.Value = new(CopiedPdfKind.Dictionary, entries: rewritten.ToArray());
        target.Stream = body;
        redactionOwners.Add(body);
    }

    internal void ReplaceRedactionImageAppearance(PdfRedactionSourceIdentity formIdentity,
        PdfRedactionSourceIdentity imageIdentity,bool widgetState=false,bool widgetGroup=false)
    {
        var operation = redactionParent!;
        if (redactionAppearanceReplacements.ContainsKey(formIdentity))
            throw operation.Unsupported(widgetState||widgetGroup?"I64-image-widget-closure":"I64-image-appearance-closure");
        CopiedPdfObject? sourceForm = null; CopiedPdfObject? sourceImage = null;
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == formIdentity.Object && obj.SourceGeneration == formIdentity.Generation) sourceForm = obj;
            if (obj.SourceObject == imageIdentity.Object && obj.SourceGeneration == imageIdentity.Generation) sourceImage = obj;
        }
        if (sourceForm is not { StreamKind: CopiedPdfStreamKind.Form, Stream: not null, Value.Kind: CopiedPdfKind.Dictionary }
            || sourceImage is not { StreamKind: CopiedPdfStreamKind.Image, Stream: not null })
            throw operation.Unsupported(widgetState||widgetGroup?"I64-image-widget-closure":"I64-image-appearance-closure");

        if (copiedObjectCount >= operation.MaximumObjects) throw operation.Limit("MaxProgramObjects");
        operation.Reserve(2048); operation.Work(checked(64L + sourceForm.Value.Entries.Length));
        var emptyXObjects = new CopiedPdfValue(CopiedPdfKind.Dictionary, entries: []);
        var resourceName = "XObject"u8.ToArray(); redactionOwners.Add(resourceName);
        var resources = new CopiedPdfValue(CopiedPdfKind.Dictionary,
            entries: [new(resourceName, emptyXObjects)]);
        var formEntries = new List<CopiedPdfEntry>();
        foreach (var entry in sourceForm.Value.Entries)
        {
            operation.Work(1);
            if (entry.Name.AsSpan().SequenceEqual("Length"u8) || entry.Name.AsSpan().SequenceEqual("Filter"u8)
                || entry.Name.AsSpan().SequenceEqual("DecodeParms"u8)) continue;
            if (entry.Name.AsSpan().SequenceEqual("Resources"u8))
                formEntries.Add(new(entry.Name, resources));
            else formEntries.Add(entry);
        }
        if (!formEntries.Exists(entry => entry.Name.AsSpan().SequenceEqual("Resources"u8)))
            throw operation.Unsupported("I64-image-appearance-profile");
        var lengthName = "Length"u8.ToArray(); redactionOwners.Add(lengthName);
        formEntries.Add(new(lengthName, new(CopiedPdfKind.Number, integer: 0, real: 0)));
        var rewrittenForm = new CopiedPdfObject(copiedObjectCount, CopiedPdfStreamKind.Form)
        { Value = new(CopiedPdfKind.Dictionary, entries: formEntries.ToArray()), Stream = [] };

        int rewrittenOwners = 0;
        foreach (var batch in RedactionBatches()) foreach (var slot in batch.AnnotationSlots)
        {
            if(widgetState||widgetGroup)break;
            operation.Work(1);
            if (slot.Annotation is not { } annotation || slot.SourceObject is not { } source
                || slot.SourceGeneration is not { } generation) continue;
            bool admittedStamp=false;
            foreach(var owner in redactionAppearanceOwners){operation.Work(1);if(owner.Form==formIdentity&&owner.Image==imageIdentity
                &&owner.Annotation==new PdfRedactionSourceIdentity(source,generation)){admittedStamp=true;break;}}
            if(!admittedStamp)continue;
            var output = annotation.FormOutputValue ?? annotation.Value;
            var entries = output.Entries;
            var changed = new List<CopiedPdfEntry>(entries.Length);
            bool changedAp = false;
            foreach (var entry in entries)
            {
                operation.Work(1);
                if (!entry.Name.AsSpan().SequenceEqual("AP"u8)) { changed.Add(entry); continue; }
                if (entry.Value.Kind != CopiedPdfKind.Dictionary || entry.Value.Entries.Length != 1
                    || !entry.Value.Entries[0].Name.AsSpan().SequenceEqual("N"u8)
                    || entry.Value.Entries[0].Value.Target != sourceForm)
                    throw operation.Unsupported("I64-image-appearance-closure");
                var normalName = "N"u8.ToArray(); redactionOwners.Add(normalName);
                var newReference = new CopiedPdfValue(CopiedPdfKind.Reference, target: rewrittenForm);
                var ap = new CopiedPdfValue(CopiedPdfKind.Dictionary,
                    entries: [new(normalName, newReference)]);
                changed.Add(new(entry.Name, ap)); changedAp = true;
            }
            if (!changedAp) throw operation.Unsupported("I64-image-appearance-closure");
            annotation.FormOutputValue = new(CopiedPdfKind.Dictionary, entries: changed.ToArray());
            rewrittenOwners++;
        }
        foreach (var batch in RedactionBatches()) foreach (var order in batch.FormAnnotationOrder)
        {
            if(widgetState)break;
            operation.Work(1);
            if(order.Widget is not { } widget)continue;
            CopiedAnnotationSlot? slot=null;
            foreach(var candidate in batch.AnnotationSlots)
            {
                operation.Work(1);
                if(candidate.Occurrence==order.OccurrencePage&&candidate.SourcePage==order.SourcePage&&candidate.Ordinal==order.Ordinal)
                {slot=candidate;break;}
            }
            if(slot?.SourceObject is not { } source||slot.SourceGeneration is not { } generation)continue;
            bool admittedWidget=false;
            foreach(var owner in redactionWidgetAppearanceOwners){operation.Work(1);if(owner.Form==formIdentity&&owner.Image==imageIdentity
                &&owner.Annotation==new PdfRedactionSourceIdentity(source,generation)){admittedWidget=true;break;}}
            if(!admittedWidget)continue;
            var output=widget.FormOutputValue??widget.Value;
            var changed=new List<CopiedPdfEntry>(output.Entries.Length);bool changedAp=false;
            foreach(var entry in output.Entries)
            {
                operation.Work(1);
                if(!entry.Name.AsSpan().SequenceEqual("AP"u8)){changed.Add(entry);continue;}
                if(entry.Value.Kind!=CopiedPdfKind.Dictionary||entry.Value.Entries.Length!=1
                    ||!entry.Value.Entries[0].Name.AsSpan().SequenceEqual("N"u8)
                    ||entry.Value.Entries[0].Value.Target!=sourceForm)
                    throw operation.Unsupported("I64-image-widget-closure");
                var normalName="N"u8.ToArray();redactionOwners.Add(normalName);
                var normalReference=new CopiedPdfValue(CopiedPdfKind.Reference,target:rewrittenForm);
                var ap=new CopiedPdfValue(CopiedPdfKind.Dictionary,entries:[new(normalName,normalReference)]);
                changed.Add(new(entry.Name,ap));changedAp=true;
            }
            if(!changedAp)throw operation.Unsupported("I64-image-widget-closure");
            widget.FormOutputValue=new(CopiedPdfKind.Dictionary,entries:changed.ToArray());
            rewrittenOwners++;
        }
        if(widgetState)
        foreach(var batch in RedactionBatches())foreach(var order in batch.FormAnnotationOrder)
        {
            operation.Work(1);if(order.Widget is not { } widget)continue;
            CopiedAnnotationSlot? slot=null;
            foreach(var candidate in batch.AnnotationSlots){operation.Work(1);if(candidate.Occurrence==order.OccurrencePage&&candidate.SourcePage==order.SourcePage&&candidate.Ordinal==order.Ordinal){slot=candidate;break;}}
            if(slot?.SourceObject is not { } source||slot.SourceGeneration is not { } generation)continue;
            bool admitted=false;
            foreach(var owner in redactionWidgetStateAppearanceOwners){operation.Work(1);if(owner.Form==formIdentity&&owner.Image==imageIdentity&&owner.Annotation==new PdfRedactionSourceIdentity(source,generation)){admitted=true;break;}}
            if(!admitted)continue;
            var output=widget.FormOutputValue??widget.Value;var changed=new List<CopiedPdfEntry>(output.Entries.Length);bool changedAp=false;
            foreach(var entry in output.Entries)
            {
                operation.Work(1);if(!entry.Name.AsSpan().SequenceEqual("AP"u8)){changed.Add(entry);continue;}
                if(entry.Value.Kind!=CopiedPdfKind.Dictionary||entry.Value.Entries.Length!=1||!entry.Value.Entries[0].Name.AsSpan().SequenceEqual("N"u8)
                    ||entry.Value.Entries[0].Value.Kind!=CopiedPdfKind.Dictionary)throw operation.Unsupported("I64-image-widget-closure");
                var stateEntries=entry.Value.Entries[0].Value.Entries;var rewrittenStates=new List<CopiedPdfEntry>(stateEntries.Length);bool changedState=false;
                foreach(var state in stateEntries)
                {
                    operation.Work(1);
                    if(state.Value.Kind==CopiedPdfKind.Reference&&state.Value.Target==sourceForm)
                    {
                        var stateReference=new CopiedPdfValue(CopiedPdfKind.Reference,target:rewrittenForm);
                        rewrittenStates.Add(new(state.Name,stateReference));changedState=true;
                    }
                    else rewrittenStates.Add(state);
                }
                if(!changedState)throw operation.Unsupported("I64-image-widget-closure");
                var normal=new CopiedPdfValue(CopiedPdfKind.Dictionary,entries:rewrittenStates.ToArray());
                var normalName="N"u8.ToArray();redactionOwners.Add(normalName);
                var ap=new CopiedPdfValue(CopiedPdfKind.Dictionary,entries:[new(normalName,normal)]);
                changed.Add(new(entry.Name,ap));changedAp=true;
            }
            if(!changedAp)throw operation.Unsupported("I64-image-widget-closure");
            widget.FormOutputValue=new(CopiedPdfKind.Dictionary,entries:changed.ToArray());rewrittenOwners++;
        }
        if (rewrittenOwners == 0) throw operation.Unsupported(widgetState||widgetGroup?"I64-image-widget-closure":"I64-image-appearance-closure");
        var objects = new CopiedPdfObject[copiedObjectCount + 1];
        var ownerBatch = lastCopiedBatch ?? throw operation.Unsupported(widgetState||widgetGroup?"I64-image-widget-closure":"I64-image-appearance-closure");
        ownerBatch.Objects.CopyTo(objects, 0); objects[^1] = rewrittenForm; ownerBatch.Objects = objects;
        copiedObjectCount++; redactionAppearanceReplacements.Add(formIdentity, (rewrittenForm, sourceImage));
        redactionAppearanceRetired.Add(formIdentity); redactionAppearanceRetired.Add(imageIdentity);
        if(widgetState){redactionWidgetStateRetired.Add(formIdentity);redactionWidgetStateRetired.Add(imageIdentity);}
        if(widgetGroup){redactionWidgetGroupRetired.Add(formIdentity);redactionWidgetGroupRetired.Add(imageIdentity);}
    }

    internal void ValidateRedactionPatternCoverage(PdfRedactionSourceIdentity[] identities)
    {
        var operation = redactionParent!;
        var admitted = new HashSet<PdfRedactionSourceIdentity>();
        foreach (var identity in identities) { operation.Work(1); admitted.Add(identity); }
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.StreamKind != CopiedPdfStreamKind.TilingPattern) continue;
            if (obj.SourceObject is not { } source || !admitted.Contains(new(source, obj.SourceGeneration)))
                throw operation.Unsupported("I64-image-pattern-closure");
        }
        foreach (var identity in admitted)
        {
            operation.Work(1); int matches = 0;
            foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
            { operation.Work(1); if (obj.SourceObject == identity.Object && obj.SourceGeneration == identity.Generation
                && obj.StreamKind == CopiedPdfStreamKind.TilingPattern) matches++; }
            if (matches != 1) throw operation.Unsupported("I64-image-pattern-closure");
        }
        var permittedParents = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        foreach (var identity in admitted)
        {
            bool pageRooted = false;
            foreach (var page in pages)
            {
                operation.Work(1);
                var resources = Resolve(page.Copied!.Resources);
                if (resources.Kind != CopiedPdfKind.Dictionary) throw operation.Unsupported("I64-image-pattern-closure");
                CopiedPdfValue? patterns = null;
                foreach (var entry in resources.Entries)
                { operation.Work(1); if (entry.Name.AsSpan().SequenceEqual("Pattern"u8)) patterns = entry.Value; }
                if (patterns is null) continue;
                patterns = Resolve(patterns);
                if (patterns.Kind != CopiedPdfKind.Dictionary) throw operation.Unsupported("I64-image-pattern-closure");
                foreach (var entry in patterns.Entries)
                {
                    operation.Work(1);
                    if (entry.Value.Kind != CopiedPdfKind.Reference || entry.Value.Target is not { } target
                        || target.SourceObject != identity.Object || target.SourceGeneration != identity.Generation) continue;
                    pageRooted = true; permittedParents.Add(patterns);
                }
            }
            if (!pageRooted) throw operation.Unsupported("I64-image-pattern-closure");
        }
        var seen = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var pending = new List<(CopiedPdfValue Value, CopiedPdfValue? Parent, int Depth)>();
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        { operation.Work(1); pending.Add((obj.Value, null, 0)); }
        foreach (var page in pages)
        { operation.Work(1); pending.Add((page.Copied!.Resources, null, 0)); pending.Add((page.Copied.Contents, null, 0)); }
        for (int at = 0; at < pending.Count; at++)
        {
            operation.Work(1); var (value, parent, depth) = pending[at];
            if (depth > operation.MaximumDepth) throw operation.Limit("MaxDepth");
            if (value.Kind == CopiedPdfKind.Reference && value.Target is { StreamKind: CopiedPdfStreamKind.TilingPattern } pattern
                && pattern.SourceObject is { } source && admitted.Contains(new(source, pattern.SourceGeneration))
                && (parent is null || !permittedParents.Contains(parent))) throw operation.Unsupported("I64-image-pattern-closure");
            if (!seen.Add(value)) continue;
            if (seen.Count > operation.MaximumObjects) throw operation.Limit("MaxProgramObjects");
            operation.Edge(checked((long)value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1)));
            if (value.Target is { } targetValue) pending.Add((targetValue.Value, value, checked(depth + 1)));
            foreach (var item in value.Items) { operation.Work(1); pending.Add((item, value, checked(depth + 1))); }
            foreach (var entry in value.Entries) { operation.Work(1); pending.Add((entry.Value, value, checked(depth + 1))); }
        }
        pending.Clear(); seen.Clear(); permittedParents.Clear();
        admitted.Clear();

        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                operation.Work(1);
                if (++depth > operation.MaximumDepth || value.Target is not { } target)
                    throw operation.Unsupported("I64-image-pattern-closure");
                value = target.Value;
            }
            return value;
        }
    }

    internal void ValidateRedactionPatternGroupCoverage(
        (PdfRedactionSourceIdentity Pattern, PdfRedactionSourceIdentity Group, PdfRedactionSourceIdentity Image)[] chains)
    {
        var operation = redactionParent!;
        operation.Reserve(checked(512L + 192L * chains.Length)); operation.Work(chains.Length);
        var admitted = new List<(CopiedPdfObject Pattern, CopiedPdfObject Group, CopiedPdfObject Image,
            CopiedPdfValue PatternXObjects, CopiedPdfValue GroupXObjects)>();
        foreach (var chain in chains)
        {
            operation.Work(1);
            CopiedPdfObject? pattern = null, group = null, image = null;
            int patternCount = 0, groupCount = 0, imageCount = 0;
            foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
            {
                operation.Work(1);
                if (obj.SourceObject == chain.Pattern.Object && obj.SourceGeneration == chain.Pattern.Generation
                    && obj.StreamKind == CopiedPdfStreamKind.TilingPattern) { pattern = obj; patternCount++; }
                if (obj.SourceObject == chain.Group.Object && obj.SourceGeneration == chain.Group.Generation
                    && obj.StreamKind == CopiedPdfStreamKind.Form) { group = obj; groupCount++; }
                if (obj.SourceObject == chain.Image.Object && obj.SourceGeneration == chain.Image.Generation
                    && obj.StreamKind == CopiedPdfStreamKind.Image) { image = obj; imageCount++; }
            }
            if (patternCount != 1 || groupCount != 1 || imageCount != 1
                || pattern?.Value.Kind != CopiedPdfKind.Dictionary || group?.Value.Kind != CopiedPdfKind.Dictionary)
                throw operation.Unsupported("I64-image-pattern-closure");
            var patternRawResources = Entry(pattern.Value, "Resources") ?? throw operation.Unsupported("I64-image-pattern-closure");
            var groupRawResources = Entry(group.Value, "Resources") ?? throw operation.Unsupported("I64-image-pattern-closure");
            RequireExclusiveEdge(patternRawResources, pattern.Value);
            RequireExclusiveEdge(groupRawResources, group.Value);
            var patternResources = Resolve(patternRawResources);
            var groupResources = Resolve(groupRawResources);
            if (patternResources.Kind != CopiedPdfKind.Dictionary || groupResources.Kind != CopiedPdfKind.Dictionary)
                throw operation.Unsupported("I64-image-pattern-closure");
            var patternRawXObjects = Entry(patternResources, "XObject") ?? throw operation.Unsupported("I64-image-pattern-closure");
            var groupRawXObjects = Entry(groupResources, "XObject") ?? throw operation.Unsupported("I64-image-pattern-closure");
            RequireExclusiveEdge(patternRawXObjects, patternResources);
            RequireExclusiveEdge(groupRawXObjects, groupResources);
            var patternXObjects = Resolve(patternRawXObjects);
            var groupXObjects = Resolve(groupRawXObjects);
            if (patternXObjects.Kind != CopiedPdfKind.Dictionary || groupXObjects.Kind != CopiedPdfKind.Dictionary
                || groupXObjects.Entries.Length != 1 || !References(groupXObjects.Entries[0].Value, image!))
                throw operation.Unsupported("I64-image-pattern-closure");
            int patternGroupBindings = 0;
            foreach (var entry in patternXObjects.Entries)
            { operation.Work(1); if (References(entry.Value, group)) patternGroupBindings++; }
            if (patternGroupBindings != 1) throw operation.Unsupported("I64-image-pattern-closure");
            operation.Reserve(128); admitted.Add((pattern!, group!, image!, patternXObjects, groupXObjects));
        }

        foreach (var chain in admitted)
        {
            operation.Work(1);
            int groupEdges = 0, imageEdges = 0;
            var seen = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
            var pending = new List<(CopiedPdfValue Value, CopiedPdfValue? Parent, int Depth)>();
            foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
            { operation.Work(1); pending.Add((obj.Value, null, 0)); }
            foreach (var page in pages)
            { operation.Work(1); pending.Add((page.Copied!.Resources, null, 0)); pending.Add((page.Copied.Contents, null, 0)); }
            for (int at = 0; at < pending.Count; at++)
            {
                operation.Work(1); var (value, parent, depth) = pending[at];
                if (depth > operation.MaximumDepth) throw operation.Limit("MaxDepth");
                if (value.Kind == CopiedPdfKind.Reference && ReferenceEquals(value.Target, chain.Group))
                { if (!ReferenceEquals(parent, chain.PatternXObjects)) throw operation.Unsupported("I64-image-pattern-closure"); groupEdges++; }
                if (value.Kind == CopiedPdfKind.Reference && ReferenceEquals(value.Target, chain.Image))
                { if (!ReferenceEquals(parent, chain.GroupXObjects)) throw operation.Unsupported("I64-image-pattern-closure"); imageEdges++; }
                if (!seen.Add(value)) continue;
                if (seen.Count > operation.MaximumObjects) throw operation.Limit("MaxProgramObjects");
                operation.Edge(checked((long)value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1)));
                if (value.Target is { } target) pending.Add((target.Value, value, checked(depth + 1)));
                foreach (var item in value.Items) { operation.Work(1); pending.Add((item, value, checked(depth + 1))); }
                foreach (var entry in value.Entries) { operation.Work(1); pending.Add((entry.Value, value, checked(depth + 1))); }
            }
            if (groupEdges != 1 || imageEdges != 1) throw operation.Unsupported("I64-image-pattern-closure");
            pending.Clear(); seen.Clear();
        }
        admitted.Clear();

        CopiedPdfValue? Entry(CopiedPdfValue dictionary, string name)
        {
            CopiedPdfValue? found = null; int count = 0;
            foreach (var entry in dictionary.Entries)
            { operation.Work(1); if (!KeyEquals(entry.Name, name)) continue; found = entry.Value; count++; }
            if (count > 1) throw operation.Unsupported("I64-image-pattern-closure");
            return found;
        }
        bool KeyEquals(byte[] key, string name) => name switch
        {
            "Resources" => key.AsSpan().SequenceEqual("Resources"u8),
            "XObject" => key.AsSpan().SequenceEqual("XObject"u8),
            _ => false
        };
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                operation.Work(1);
                if (++depth > operation.MaximumDepth || value.Target is not { } target)
                    throw operation.Unsupported("I64-image-pattern-closure");
                value = target.Value;
            }
            return value;
        }
        bool References(CopiedPdfValue value, CopiedPdfObject target)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                operation.Work(1);
                if (ReferenceEquals(value.Target, target)) return true;
                if (++depth > operation.MaximumDepth || value.Target is not { } next)
                    throw operation.Unsupported("I64-image-pattern-closure");
                value = next.Value;
            }
            return false;
        }
        void RequireExclusiveEdge(CopiedPdfValue edge, CopiedPdfValue expectedParent)
        {
            int matches = 0;
            var seen = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
            var pending = new List<(CopiedPdfValue Value, CopiedPdfValue? Parent, int Depth)>();
            foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
            { operation.Work(1); pending.Add((obj.Value, null, 0)); }
            foreach (var page in pages)
            { operation.Work(1); pending.Add((page.Copied!.Resources, null, 0)); pending.Add((page.Copied.Contents, null, 0)); }
            for (int at = 0; at < pending.Count; at++)
            {
                operation.Work(1); var (value, parent, depth) = pending[at];
                if (depth > operation.MaximumDepth) throw operation.Limit("MaxDepth");
                bool sameEdge = edge.Kind == CopiedPdfKind.Reference
                    ? value.Kind == CopiedPdfKind.Reference && ReferenceEquals(value.Target, edge.Target)
                    : ReferenceEquals(value, edge);
                if (sameEdge)
                { if (!ReferenceEquals(parent, expectedParent)) throw operation.Unsupported("I64-image-pattern-closure"); matches++; }
                if (!seen.Add(value)) continue;
                if (seen.Count > operation.MaximumObjects) throw operation.Limit("MaxProgramObjects");
                operation.Edge(checked((long)value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1)));
                if (value.Target is { } target) pending.Add((target.Value, value, checked(depth + 1)));
                foreach (var item in value.Items) { operation.Work(1); pending.Add((item, value, checked(depth + 1))); }
                foreach (var entry in value.Entries) { operation.Work(1); pending.Add((entry.Value, value, checked(depth + 1))); }
            }
            if (matches != 1) throw operation.Unsupported("I64-image-pattern-closure");
            pending.Clear(); seen.Clear();
        }
    }

    internal void ReplaceRedactionPatternGroup(PdfRedactionSourceIdentity patternIdentity,
        PdfRedactionSourceIdentity groupIdentity, PdfRedactionSourceIdentity imageIdentity, byte[] body)
    {
        var operation = redactionParent!;
        if (body.LongLength > operation.MaximumRewrittenBytes) throw operation.Limit("MaxRewrittenBytes");
        CopiedPdfObject? pattern = null, group = null, image = null;
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == patternIdentity.Object && obj.SourceGeneration == patternIdentity.Generation
                && obj.StreamKind == CopiedPdfStreamKind.TilingPattern) pattern = obj;
            if (obj.SourceObject == groupIdentity.Object && obj.SourceGeneration == groupIdentity.Generation
                && obj.StreamKind == CopiedPdfStreamKind.Form) group = obj;
            if (obj.SourceObject == imageIdentity.Object && obj.SourceGeneration == imageIdentity.Generation
                && obj.StreamKind == CopiedPdfStreamKind.Image) image = obj;
        }
        if (pattern is null || group is not { Stream: not null, Value.Kind: CopiedPdfKind.Dictionary }
            || image is not { Stream: not null, StreamKind: CopiedPdfStreamKind.Image }
            || redactionPatternGroupReplacements.ContainsKey(patternIdentity))
            throw operation.Unsupported("I64-image-pattern-closure");
        operation.Reserve(checked(768L + 64L * group.Value.Entries.Length));
        operation.Work(checked(group.Value.Entries.Length + body.Length));
        var xobjectsName = "XObject"u8.ToArray(); redactionOwners.Add(xobjectsName);
        var resources = new CopiedPdfValue(CopiedPdfKind.Dictionary, entries:
            [new(xobjectsName, new(CopiedPdfKind.Dictionary, entries: []))]);
        var entries = new List<CopiedPdfEntry>(group.Value.Entries.Length + 1);
        foreach (var entry in group.Value.Entries)
        {
            operation.Work(1);
            if (entry.Name.AsSpan().SequenceEqual("Length"u8) || entry.Name.AsSpan().SequenceEqual("Filter"u8)
                || entry.Name.AsSpan().SequenceEqual("DecodeParms"u8)) continue;
            entries.Add(entry.Name.AsSpan().SequenceEqual("Resources"u8) ? new(entry.Name, resources) : entry);
        }
        if (!entries.Exists(entry => entry.Name.AsSpan().SequenceEqual("Resources"u8)))
            throw operation.Unsupported("I64-image-pattern-closure");
        var lengthName = "Length"u8.ToArray(); redactionOwners.Add(lengthName);
        entries.Add(new(lengthName, new(CopiedPdfKind.Number, integer: body.Length, real: body.Length)));
        group.Value = new(CopiedPdfKind.Dictionary, entries: entries.ToArray());
        group.Stream = body;
        redactionPatternGroupReplacements.Add(patternIdentity, (pattern, group, image));
        redactionPatternGroupRetiredImages.Add(imageIdentity);
        redactionOwners.Add(body);
    }

    internal void ReplaceRedactionPattern(PdfRedactionSourceIdentity patternIdentity,
        PdfRedactionSourceIdentity imageIdentity, byte[] body)
    {
        var operation = redactionParent!;
        if (body.LongLength > operation.MaximumRewrittenBytes) throw operation.Limit("MaxRewrittenBytes");
        CopiedPdfObject? pattern = null, image = null; int patternMatches = 0, imageMatches = 0;
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == patternIdentity.Object && obj.SourceGeneration == patternIdentity.Generation)
            { pattern = obj; patternMatches++; }
            if (obj.SourceObject == imageIdentity.Object && obj.SourceGeneration == imageIdentity.Generation)
            { image = obj; imageMatches++; }
        }
        if (patternMatches != 1 || imageMatches != 1 || pattern is null || image is null
            || pattern.StreamKind != CopiedPdfStreamKind.TilingPattern || pattern.Stream is null
            || image.StreamKind != CopiedPdfStreamKind.Image || image.Stream is null || pattern.Value.Kind != CopiedPdfKind.Dictionary
            || redactionPatternReplacements.ContainsKey(patternIdentity))
            throw operation.Unsupported("I64-image-pattern-closure");

        CopiedPdfValue? rawResources = null; int resourcesSlots = 0;
        foreach (var entry in pattern.Value.Entries)
        { operation.Work(1); if (entry.Name.AsSpan().SequenceEqual("Resources"u8)) { rawResources = entry.Value; resourcesSlots++; } }
        if (resourcesSlots != 1 || rawResources is not { Kind: CopiedPdfKind.Reference, Target: { } resourceObject }
            || resourceObject.Value.Kind != CopiedPdfKind.Dictionary)
            throw operation.Unsupported("I64-image-pattern-closure");
        var resources = resourceObject.Value;
        int xobjectSlots = 0; CopiedPdfValue? rawXObjects = null;
        foreach (var entry in resources.Entries)
        {
            operation.Work(1);
            if (entry.Name.AsSpan().SequenceEqual("XObject"u8)) { xobjectSlots++; rawXObjects = entry.Value; }
        }
        if (xobjectSlots != 1 || rawXObjects is null) throw operation.Unsupported("I64-image-pattern-closure");
        var xobjects = Resolve(rawXObjects);
        if (xobjects.Kind != CopiedPdfKind.Dictionary) throw operation.Unsupported("I64-image-pattern-closure");
        int imageBindings = 0, keep = 0;
        foreach (var entry in xobjects.Entries)
        {
            operation.Work(1);
            if (References(entry.Value, image)) imageBindings++; else keep++;
        }
        if (imageBindings == 0) throw operation.Unsupported("I64-image-pattern-closure");
        var permittedImageParents = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance) { xobjects };
        var seenValues = new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var pendingValues = new List<(CopiedPdfValue Value, CopiedPdfValue? Parent, int Depth)>();
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        { operation.Work(1); pendingValues.Add((obj.Value, null, 0)); }
        foreach (var page in pages)
        { operation.Work(1); pendingValues.Add((page.Copied!.Resources, null, 0)); pendingValues.Add((page.Copied.Contents, null, 0)); }
        for (int at = 0; at < pendingValues.Count; at++)
        {
            operation.Work(1); var (value, parent, depth) = pendingValues[at];
            if (depth > operation.MaximumDepth) throw operation.Limit("MaxDepth");
            if (value.Kind == CopiedPdfKind.Reference && ReferenceEquals(value.Target, image)
                && (parent is null || !permittedImageParents.Contains(parent)))
                throw operation.Unsupported("I64-image-pattern-closure");
            if (!seenValues.Add(value)) continue;
            if (seenValues.Count > operation.MaximumObjects) throw operation.Limit("MaxProgramObjects");
            operation.Edge(checked((long)value.Items.Length + value.Entries.Length + (value.Target is null ? 0 : 1)));
            if (value.Target is { } targetValue) pendingValues.Add((targetValue.Value, value, checked(depth + 1)));
            foreach (var item in value.Items) { operation.Work(1); pendingValues.Add((item, value, checked(depth + 1))); }
            foreach (var entry in value.Entries) { operation.Work(1); pendingValues.Add((entry.Value, value, checked(depth + 1))); }
        }
        pendingValues.Clear(); seenValues.Clear(); permittedImageParents.Clear();

        if (copiedObjectCount >= operation.MaximumObjects) throw operation.Limit("MaxProgramObjects");
        operation.Reserve(checked(1024L + 64L * (pattern.Value.Entries.Length + resources.Entries.Length + keep + 1)));
        operation.Work(checked(pattern.Value.Entries.Length + resources.Entries.Length + xobjects.Entries.Length + body.Length));
        var retainedXObjects = new CopiedPdfEntry[keep]; int next = 0;
        foreach (var entry in xobjects.Entries) { operation.Work(1); if (!References(entry.Value, image)) retainedXObjects[next++] = entry; }
        var replacementResourcesEntries = (CopiedPdfEntry[])resources.Entries.Clone();
        for (int i = 0; i < replacementResourcesEntries.Length; i++)
        {
            operation.Work(1);
            if (replacementResourcesEntries[i].Name.AsSpan().SequenceEqual("XObject"u8))
                replacementResourcesEntries[i] = new(replacementResourcesEntries[i].Name,
                    new(CopiedPdfKind.Dictionary, entries: retainedXObjects));
        }
        var replacementResources = new CopiedPdfObject(copiedObjectCount, CopiedPdfStreamKind.None)
            { Value = new(CopiedPdfKind.Dictionary, entries: replacementResourcesEntries) };
        var objects = new CopiedPdfObject[copiedObjectCount + 1];
        var batchObjects = lastCopiedBatch?.Objects ?? throw operation.Unsupported("I64-image-pattern-closure");
        batchObjects.CopyTo(objects, 0); objects[^1] = replacementResources;
        lastCopiedBatch!.Objects = objects; copiedObjectCount++;

        var patternEntries = new List<CopiedPdfEntry>(pattern.Value.Entries.Length + 1);
        foreach (var entry in pattern.Value.Entries)
        {
            operation.Work(1);
            if (entry.Name.AsSpan().SequenceEqual("Length"u8)
                || entry.Name.AsSpan().SequenceEqual("Filter"u8)
                || entry.Name.AsSpan().SequenceEqual("DecodeParms"u8)) continue;
            patternEntries.Add(entry.Name.AsSpan().SequenceEqual("Resources"u8)
                ? new(entry.Name, new(CopiedPdfKind.Reference, target: replacementResources)) : entry);
        }
        var lengthName = "Length"u8.ToArray(); redactionOwners.Add(lengthName);
        patternEntries.Add(new(lengthName, new(CopiedPdfKind.Number, integer: body.Length, real: body.Length)));
        pattern.Value = new(CopiedPdfKind.Dictionary, entries: patternEntries.ToArray());
        pattern.Stream = body;
        redactionPatternReplacements.Add(patternIdentity, (pattern, image));
        redactionPatternRetiredImages.Add(imageIdentity);
        redactionOwners.Add(body);

        bool References(CopiedPdfValue value, CopiedPdfObject target)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                operation.Work(1);
                if (ReferenceEquals(value.Target, target)) return true;
                if (++depth > operation.MaximumDepth || value.Target is not { } nextTarget)
                    throw operation.Unsupported("I64-image-pattern-closure");
                value = nextTarget.Value;
            }
            return false;
        }
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth = 0;
            while (value.Kind == CopiedPdfKind.Reference)
            {
                operation.Work(1);
                if (++depth > operation.MaximumDepth || value.Target is not { } target)
                    throw operation.Unsupported("I64-image-pattern-closure");
                value = target.Value;
            }
            return value;
        }
    }
    internal void RetireRedactionSources(PdfRedactionSourceIdentity[] sources)
    {
        var combined = new HashSet<PdfRedactionSourceIdentity>(redactionRetired);
        foreach (var source in sources) { redactionParent!.Work(1); combined.Add(source); }
        redactionRetired = [.. combined];
    }

    internal void ReplaceRedactionImageAndSoftMaskSamples(PdfRedactionSourceIdentity identity,int width,int height,int components,int precision,
        byte[] samples,bool decodeWasIgnored,PdfRedactionSourceIdentity maskIdentity,int maskWidth,int maskHeight,byte[] maskSamples)
    {
        var operation=redactionParent!;
        if(identity==maskIdentity||maskWidth!=width||maskHeight!=height||maskWidth<=0||maskHeight<=0
            ||checked((long)maskWidth*maskHeight)!=maskSamples.LongLength
            ||checked((long)width*height*components*(precision<=8?1:2))!=samples.LongLength)
            throw operation.Unsupported("I64-image-mask");
        long parentOutput=precision<8
            ?checked(((long)((checked(width*components)*precision+7)/8))*height)
            :samples.LongLength;
        if(checked(parentOutput+maskSamples.LongLength)>operation.MaximumRewrittenBytes)
            throw operation.Limit("MaxRewrittenBytes");
        int parentMatches=0,maskMatches=0;
        foreach(var batch in RedactionBatches())foreach(var image in batch.Objects)
        {
            operation.Work(1);
            if(image.StreamKind!=CopiedPdfStreamKind.Image)continue;
            if(image.SourceObject==identity.Object&&image.SourceGeneration==identity.Generation)parentMatches++;
            if(image.SourceObject==maskIdentity.Object&&image.SourceGeneration==maskIdentity.Generation)maskMatches++;
        }
        if(parentMatches!=1||maskMatches!=1)throw operation.Unsupported("I64-image-closure");
        ReplaceRedactionImageSamples(identity,width,height,components,precision,samples,decodeWasIgnored);
        ReplaceRedactionImageSamples(maskIdentity,maskWidth,maskHeight,1,8,maskSamples,false);
    }

    internal void ReplaceRedactionImageWithHardMaskSamples(PdfRedactionSourceIdentity identity,int width,int height,int components,
        PdfRedactionSourceIdentity maskIdentity,byte[] samples,byte[] maskSamples,double[] maskDecodePairs)
    {
        var operation=redactionParent!;
        if(identity==maskIdentity||width<=0||height<=0||components is not(1 or 3 or 4)
            ||checked((long)width*height*components)!=samples.LongLength
            ||maskDecodePairs.Length!=2||!(maskDecodePairs[0]==0&&maskDecodePairs[1]==1||maskDecodePairs[0]==1&&maskDecodePairs[1]==0))
            throw operation.Unsupported("I64-image-mask");
        int rowBytes=checked((int)(((long)width+7)/8));long packedLength=checked((long)rowBytes*height);
        if(packedLength!=maskSamples.LongLength||checked(samples.LongLength+maskSamples.LongLength)>operation.MaximumRewrittenBytes)
            throw operation.Unsupported("I64-image-profile");
        int unusedBits=(8-width%8)%8;
        if(unusedBits!=0)
            for(int row=0;row<height;row++)
            {operation.Work(1);if((maskSamples[checked(row*rowBytes+rowBytes-1)]&((1<<unusedBits)-1))!=0)throw operation.Unsupported("I64-image-profile");}
        if(redactionHardMaskReplacements.ContainsKey(identity)||redactionImageReplacements.ContainsKey(identity))
            throw operation.Unsupported("I64-image-closure");

        CopiedPdfObject? parent=null,mask=null;int parentMatches=0,maskMatches=0;
        foreach(var batch in RedactionBatches())foreach(var image in batch.Objects)
        {
            operation.Work(1);if(image.StreamKind!=CopiedPdfStreamKind.Image)continue;
            if(image.SourceObject==identity.Object&&image.SourceGeneration==identity.Generation){parent=image;parentMatches++;}
            if(image.SourceObject==maskIdentity.Object&&image.SourceGeneration==maskIdentity.Generation){mask=image;maskMatches++;}
        }
        if(parentMatches!=1||maskMatches!=1||parent is null||mask is null||parent.Stream is null||mask.Stream is null
            ||parent.Value.Kind!=CopiedPdfKind.Dictionary||mask.Value.Kind!=CopiedPdfKind.Dictionary
            ||mask.MaskImage!=true||mask.BaseImage)
            throw operation.Unsupported("I64-image-closure");

        CopiedPdfObject? edgeMask=null;int maskEdges=0;
        foreach(var entry in parent.Value.Entries)
        {
            operation.Work(1);var name=entry.Name.AsSpan();
            if(name.SequenceEqual("Mask"u8)){maskEdges++;if(entry.Value.Kind==CopiedPdfKind.Reference)edgeMask=entry.Value.Target;}
        }
        int sourceWidth=SourceDimension(parent.Value,"Width"u8),sourceHeight=SourceDimension(parent.Value,"Height"u8);
        if(maskEdges!=1||!ReferenceEquals(edgeMask,mask)||sourceWidth<=0||sourceHeight<=0
            ||sourceWidth!=SourceDimension(mask.Value,"Width"u8)||sourceHeight!=SourceDimension(mask.Value,"Height"u8))
            throw operation.Unsupported("I64-image-mask");
        if(copiedObjectCount>operation.MaximumObjects)throw operation.Limit("MaxProgramObjects");

        int SourceDimension(CopiedPdfValue dictionary,ReadOnlySpan<byte> key)
        {
            CopiedPdfValue? value=null;
            foreach(var entry in dictionary.Entries){operation.Work(1);if(entry.Name.AsSpan().SequenceEqual(key))value=entry.Value;}
            int depth=0;
            while(value is{Kind:CopiedPdfKind.Reference})
            {operation.Work(1);if(++depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");value=value.Target?.Value;}
            if(value is not{Kind:CopiedPdfKind.Number,Integer:>0 and <=int.MaxValue} number)
                throw operation.Unsupported("I64-image-mask");
            return (int)number.Integer!.Value;
        }

        operation.Reserve(checked(768L+64L*(parent.Value.Entries.Length+mask.Value.Entries.Length)+samples.Length+maskSamples.Length));
        operation.Work(checked(parent.Value.Entries.Length+mask.Value.Entries.Length+samples.Length+maskSamples.Length));
        var parentEntries=new List<CopiedPdfEntry>(parent.Value.Entries.Length+5);
        foreach(var entry in parent.Value.Entries)
        {
            operation.Work(1);var name=entry.Name.AsSpan();
            if(name.SequenceEqual("Length"u8)||name.SequenceEqual("Filter"u8)||name.SequenceEqual("DecodeParms"u8)
                ||name.SequenceEqual("Width"u8)||name.SequenceEqual("Height"u8)||name.SequenceEqual("BitsPerComponent"u8)
                ||name.SequenceEqual("ColorSpace"u8)||name.SequenceEqual("Decode"u8)||name.SequenceEqual("Mask"u8))continue;
            parentEntries.Add(entry);
        }
        parentEntries.Add(new("Width"u8.ToArray(),new(CopiedPdfKind.Number,integer:width,real:width)));
        parentEntries.Add(new("Height"u8.ToArray(),new(CopiedPdfKind.Number,integer:height,real:height)));
        parentEntries.Add(new("BitsPerComponent"u8.ToArray(),new(CopiedPdfKind.Number,integer:8,real:8)));
        byte[] colorSpace=components==1?"DeviceGray"u8.ToArray():components==3?"DeviceRGB"u8.ToArray():"DeviceCMYK"u8.ToArray();
        parentEntries.Add(new("ColorSpace"u8.ToArray(),new(CopiedPdfKind.Name,bytes:colorSpace)));
        parentEntries.Add(new("Mask"u8.ToArray(),new(CopiedPdfKind.Reference,target:mask)));
        parentEntries.Add(new("Length"u8.ToArray(),new(CopiedPdfKind.Number,integer:samples.Length,real:samples.Length)));

        var maskEntries=new List<CopiedPdfEntry>(mask.Value.Entries.Length+5);
        foreach(var entry in mask.Value.Entries)
        {
            operation.Work(1);var name=entry.Name.AsSpan();
            if(name.SequenceEqual("Length"u8)||name.SequenceEqual("Filter"u8)||name.SequenceEqual("DecodeParms"u8)
                ||name.SequenceEqual("Width"u8)||name.SequenceEqual("Height"u8)||name.SequenceEqual("BitsPerComponent"u8)
                ||name.SequenceEqual("ColorSpace"u8)||name.SequenceEqual("Decode"u8)||name.SequenceEqual("ImageMask"u8))continue;
            maskEntries.Add(entry);
        }
        maskEntries.Add(new("Width"u8.ToArray(),new(CopiedPdfKind.Number,integer:width,real:width)));
        maskEntries.Add(new("Height"u8.ToArray(),new(CopiedPdfKind.Number,integer:height,real:height)));
        maskEntries.Add(new("BitsPerComponent"u8.ToArray(),new(CopiedPdfKind.Number,integer:1,real:1)));
        maskEntries.Add(new("ImageMask"u8.ToArray(),new(CopiedPdfKind.Boolean,integer:1)));
        maskEntries.Add(new("Decode"u8.ToArray(),new(CopiedPdfKind.Array,items:
        [new(CopiedPdfKind.Number,real:maskDecodePairs[0]),new(CopiedPdfKind.Number,real:maskDecodePairs[1])] )));
        maskEntries.Add(new("Length"u8.ToArray(),new(CopiedPdfKind.Number,integer:maskSamples.Length,real:maskSamples.Length)));
        parent.Value=new(CopiedPdfKind.Dictionary,entries:parentEntries.ToArray());parent.Stream=samples;
        mask.Value=new(CopiedPdfKind.Dictionary,entries:maskEntries.ToArray());mask.Stream=maskSamples;
        foreach(var entry in parentEntries)redactionOwners.Add(entry.Name);
        redactionOwners.Add(colorSpace);
        foreach(var entry in maskEntries)redactionOwners.Add(entry.Name);
        redactionOwners.Add(samples);redactionOwners.Add(maskSamples);
        redactionImageReplacements.Add(identity,samples);
        redactionHardMaskReplacements.Add(identity,(parent,mask,components,samples,maskSamples,maskDecodePairs));
    }

    internal void ReplaceRedactionImageWithIntrinsicAlphaSamples(PdfRedactionSourceIdentity identity,int width,int height,
        int components,int precision,byte[] samples,bool decodeWasIgnored,byte[] alphaSamples)
    {
        var operation=redactionParent!;
        long pixels=checked((long)width*height);
        if(components is not(1 or 3)||precision!=8||!decodeWasIgnored||width<=0||height<=0
            ||pixels>Array.MaxLength||checked(pixels*components)!=samples.LongLength||pixels!=alphaSamples.LongLength
            ||redactionImageReplacements.ContainsKey(identity)||redactionIntrinsicAlphaReplacements.ContainsKey(identity))
            throw operation.Unsupported("I64-image-profile");
        if(checked(samples.LongLength+alphaSamples.LongLength)>operation.MaximumRewrittenBytes)
            throw operation.Limit("MaxRewrittenBytes");
        if(copiedObjectCount>=operation.MaximumObjects)throw operation.Limit("MaxProgramObjects");
        operation.Edge(1);

        CopiedPdfObject? parent=null;CopiedPdfBatch? ownerBatch=null;int matches=0;
        foreach(var batch in RedactionBatches())foreach(var image in batch.Objects)
        {
            operation.Work(1);
            if(image.StreamKind!=CopiedPdfStreamKind.Image||image.SourceObject!=identity.Object||image.SourceGeneration!=identity.Generation)continue;
            parent=image;ownerBatch=batch;matches++;
        }
        if(matches!=1||parent is null||ownerBatch is null||parent.Stream is null||parent.Value.Kind!=CopiedPdfKind.Dictionary)
            throw operation.Unsupported("I64-image-closure");
        bool hasIntrinsicDeclaration=false;
        foreach(var entry in parent.Value.Entries)
        {
            operation.Work(entry.Name.Length+1);
            if(entry.Name.AsSpan().SequenceEqual("SMaskInData"u8))
            {
                var alpha=entry.Value;int depth=0;
                while(alpha.Kind==CopiedPdfKind.Reference)
                {operation.Work(1);if(++depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");alpha=alpha.Target?.Value??throw operation.Unsupported("I64-image-mask");}
                if(alpha.Kind!=CopiedPdfKind.Number||alpha.Integer!=1)throw operation.Unsupported("I64-image-mask");
                hasIntrinsicDeclaration=true;
            }
            if(entry.Name.AsSpan().SequenceEqual("SMask"u8)&&entry.Value.Kind!=CopiedPdfKind.Null
                ||entry.Name.AsSpan().SequenceEqual("Mask"u8)&&entry.Value.Kind!=CopiedPdfKind.Null
                ||entry.Name.AsSpan().SequenceEqual("Matte"u8)&&entry.Value.Kind!=CopiedPdfKind.Null)
                throw operation.Unsupported("I64-image-mask");
        }
        if(!hasIntrinsicDeclaration)throw operation.Unsupported("I64-image-mask");

        operation.Reserve(checked(768L+64L*(parent.Value.Entries.Length+1)+samples.Length+alphaSamples.Length));
        operation.Work(checked(parent.Value.Entries.Length+samples.Length+alphaSamples.Length+copiedObjectCount));
        var mask=new CopiedPdfObject(copiedObjectCount,CopiedPdfStreamKind.Image)
        {
            MaskImage=true,
            Value=new(CopiedPdfKind.Dictionary,entries:
            [
                new("Type"u8.ToArray(),new(CopiedPdfKind.Name,bytes:"XObject"u8.ToArray())),
                new("Subtype"u8.ToArray(),new(CopiedPdfKind.Name,bytes:"Image"u8.ToArray())),
                new("Width"u8.ToArray(),new(CopiedPdfKind.Number,integer:width,real:width)),
                new("Height"u8.ToArray(),new(CopiedPdfKind.Number,integer:height,real:height)),
                new("ColorSpace"u8.ToArray(),new(CopiedPdfKind.Name,bytes:"DeviceGray"u8.ToArray())),
                new("BitsPerComponent"u8.ToArray(),new(CopiedPdfKind.Number,integer:8,real:8)),
                new("Interpolate"u8.ToArray(),new(CopiedPdfKind.Boolean,integer:0)),
                new("Length"u8.ToArray(),new(CopiedPdfKind.Number,integer:alphaSamples.Length,real:alphaSamples.Length))
            ]),
            Stream=alphaSamples
        };
        var entries=new List<CopiedPdfEntry>(parent.Value.Entries.Length+1);
        foreach(var entry in parent.Value.Entries)
        {
            operation.Work(1);var name=entry.Name.AsSpan();
            if(name.SequenceEqual("Length"u8)||name.SequenceEqual("Filter"u8)||name.SequenceEqual("DecodeParms"u8)
                ||name.SequenceEqual("Width"u8)||name.SequenceEqual("Height"u8)||name.SequenceEqual("BitsPerComponent"u8)
                ||name.SequenceEqual("ColorSpace"u8)||name.SequenceEqual("SMaskInData"u8)
                ||name.SequenceEqual("SMask"u8)||name.SequenceEqual("Decode"u8))continue;
            entries.Add(entry);
        }
        entries.Add(new("Width"u8.ToArray(),new(CopiedPdfKind.Number,integer:width,real:width)));
        entries.Add(new("Height"u8.ToArray(),new(CopiedPdfKind.Number,integer:height,real:height)));
        entries.Add(new("BitsPerComponent"u8.ToArray(),new(CopiedPdfKind.Number,integer:8,real:8)));
        entries.Add(new("ColorSpace"u8.ToArray(),new(CopiedPdfKind.Name,bytes:components==1?"DeviceGray"u8.ToArray():"DeviceRGB"u8.ToArray())));
        entries.Add(new("Length"u8.ToArray(),new(CopiedPdfKind.Number,integer:samples.Length,real:samples.Length)));
        entries.Add(new("SMask"u8.ToArray(),new(CopiedPdfKind.Reference,target:mask)));
        var objects=new CopiedPdfObject[copiedObjectCount+1];ownerBatch.Objects.CopyTo(objects,0);objects[^1]=mask;

        var originalNames=new HashSet<byte[]>(ReferenceEqualityComparer.Instance);
        foreach(var entry in parent.Value.Entries)originalNames.Add(entry.Name);
        foreach(var entry in entries)
        {
            if(!originalNames.Contains(entry.Name))redactionOwners.Add(entry.Name);
            if(entry.Name.AsSpan().SequenceEqual("ColorSpace"u8)&&entry.Value.Kind==CopiedPdfKind.Name)
                redactionOwners.Add(entry.Value.Bytes);
        }
        parent.Value=new(CopiedPdfKind.Dictionary,entries:entries.ToArray());parent.Stream=samples;
        ownerBatch.Objects=objects;copiedObjectCount++;
        foreach(var entry in mask.Value.Entries){redactionOwners.Add(entry.Name);if(entry.Value.Bytes.Length!=0)redactionOwners.Add(entry.Value.Bytes);}
        redactionOwners.Add(samples);redactionOwners.Add(alphaSamples);
        redactionImageReplacements.Add(identity,samples);
        redactionIntrinsicAlphaReplacements.Add(identity,(parent,mask,samples,alphaSamples));
    }

    internal void ReplaceRedactionImageSamples(PdfRedactionSourceIdentity identity,int width,int height,int components,int precision,byte[] samples,bool decodeWasIgnored)
    {
        var operation=redactionParent!;CopiedPdfObject? found=null;int matches=0;
        foreach(var batch in RedactionBatches())foreach(var image in batch.Objects)
        {
            operation.Work(1);
            if(image.StreamKind!=CopiedPdfStreamKind.Image||image.SourceObject!=identity.Object||image.SourceGeneration!=identity.Generation)continue;
            found=image;matches++;
        }
        if(matches!=1||found is null||found.Stream is null||width<=0||height<=0||components is not(1 or 3 or 4)||precision is not(1 or 2 or 4 or 8 or 16)
            ||(long)width*height*components*(precision<=8?1:2)!=samples.LongLength)
            throw operation.Unsupported("I64-image-closure");
        var original=found.Value;
        if(original.Kind!=CopiedPdfKind.Dictionary)throw operation.Unsupported("I64-image-closure");
        byte[] output=samples;
        if(precision>=8&&samples.LongLength>operation.MaximumRewrittenBytes)throw operation.Limit("MaxRewrittenBytes");
        if(precision<8)
        {
            int rowSamples=checked(width*components),rowBytes=checked((rowSamples*precision+7)/8);long packedLength=checked((long)rowBytes*height);
            if(packedLength>operation.MaximumRewrittenBytes||packedLength>Array.MaxLength)throw operation.Limit("MaxRewrittenBytes");
            operation.Reserve(checked(64L+packedLength));operation.Work(checked(rowSamples*height+packedLength));
            output=new byte[(int)packedLength];int maximum=(1<<precision)-1,perByte=8/precision,at=0;
            for(int y=0;y<height;y++)
                for(int sample=0;sample<rowSamples;sample++,at++)
                {
                    byte value=samples[at];if(value>maximum){System.Security.Cryptography.CryptographicOperations.ZeroMemory(output);throw operation.Unsupported("I64-image-profile");}
                    output[checked(y*rowBytes+sample/perByte)]|=(byte)(value<<(8-precision-(sample%perByte)*precision));
                }
        }
        operation.Reserve(checked(704L+64L*original.Entries.Length));operation.Work(original.Entries.Length+output.Length);
        var entries=new List<CopiedPdfEntry>(original.Entries.Length+2);
        foreach(var entry in original.Entries)
        {
            operation.Work(1);
            if(entry.Name.AsSpan().SequenceEqual("Length"u8)||entry.Name.AsSpan().SequenceEqual("Filter"u8)
                ||entry.Name.AsSpan().SequenceEqual("DecodeParms"u8)||entry.Name.AsSpan().SequenceEqual("Width"u8)
                ||entry.Name.AsSpan().SequenceEqual("Height"u8)||decodeWasIgnored&&entry.Name.AsSpan().SequenceEqual("Decode"u8))continue;
            entries.Add(entry);
        }
        entries.Add(new("Width"u8.ToArray(),new(CopiedPdfKind.Number,integer:width,real:width)));
        entries.Add(new("Height"u8.ToArray(),new(CopiedPdfKind.Number,integer:height,real:height)));
        entries.Add(new("Length"u8.ToArray(),new(CopiedPdfKind.Number,integer:output.Length,real:output.Length)));
        redactionOwners.Add(entries[^1].Name);redactionOwners.Add(entries[^2].Name);redactionOwners.Add(entries[^3].Name);
        found.Value=new(CopiedPdfKind.Dictionary,entries:entries.ToArray());found.Stream=output;
        if(!ReferenceEquals(output,samples))redactionOwners.Add(output);
        else redactionOwners.Add(samples);
        if(!redactionImageReplacements.TryAdd(identity,output))throw operation.Unsupported("I64-image-closure");
        if(!ReferenceEquals(output,samples))System.Security.Cryptography.CryptographicOperations.ZeroMemory(samples);
    }

    internal static void EmitRedactionOperator(PdfRedactionOperator command, PdfRedactionTextFragment output, Action<long> work)
    {
        work(768);
        Span<char> number = stackalloc char[384];
        try
        {
        if (command.DashCount >= 0) output("[");
        for (int i = 0; i < command.Numbers.Length; i++)
        {
            if (i == command.DashCount) output("] ");
            int count = AppendCoordinate(number, 0, command.Numbers[i], work); output(number[..count]); output(" ");
        }
        if (command.Name is { } name) { output("/"); output(name); output(" "); }
        output(command.Operator); output("\n");
        }
        finally { System.Runtime.InteropServices.MemoryMarshal.AsBytes(number).Clear(); }
    }

    internal static void EmitRedactionNumber(double value, PdfRedactionTextFragment output, Action<long> work)
    {
        work(768); Span<char> number=stackalloc char[384];
        try { int count=AppendCoordinate(number,0,value,work);output(number[..count]); }
        finally { System.Runtime.InteropServices.MemoryMarshal.AsBytes(number).Clear(); }
    }

    private void AuditRedactionSaveInventory()
    {
        if (redactionParent is not { } b) return;
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            b.Work(1);
            if (!obj.SaveReachable) continue;
            if (b is IPdfSanitizationOperation { RemoveDocumentMetadata: true }
                && obj.Value.Kind == CopiedPdfKind.Dictionary)
                AuditNoUnselectedMetadataOwners(obj.Value, b);
            AuditRedactionFontInventory(obj);
            if (obj.SourceObject is { } sourceObject
                && redactionPatternRetiredImages.Contains(new(sourceObject, obj.SourceGeneration)))
                throw b.Unsupported("I64-image-pattern-closure");
            if (obj.SourceObject is { } groupSource
                && redactionPatternGroupRetiredImages.Contains(new(groupSource, obj.SourceGeneration)))
                throw b.Unsupported("I64-image-pattern-closure");
            foreach (var retired in redactionRetired)
            {
                b.Work(1);
                if (obj.SourceObject == retired.Object && obj.SourceGeneration == retired.Generation)
                {
                    if (redactionFormReplacements.TryGetValue(retired, out var rewrittenForm)
                        && ReferenceEquals(obj, rewrittenForm) && obj.StreamKind == CopiedPdfStreamKind.Form) continue;
                    throw b.Unsupported(redactionWidgetStateRetired.Contains(retired)||redactionWidgetGroupRetired.Contains(retired)?"I64-image-widget-closure":redactionAppearanceRetired.Contains(retired) ? "I64-image-appearance-closure"
                        : obj.StreamKind == CopiedPdfStreamKind.Form ? "I64-image-form-closure" : "I63-shared-content");
                }
            }
            if (sanitizationHiddenPopupIdentity is { } hiddenPopup
                && obj.SourceObject == hiddenPopup.Object && obj.SourceGeneration == hiddenPopup.Generation
                && b is IPdfSanitizationOperation sanitization)
                throw sanitization.UnsupportedSanitization("I65-hidden-popup-annotation-unsupported");
        }
        foreach (var replacement in redactionFormReplacements)
        {
            b.Work(1); int matches = 0;
            foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
            {
                b.Work(1);
                if (obj.SourceObject != replacement.Key.Object || obj.SourceGeneration != replacement.Key.Generation) continue;
                matches++;
                if (!obj.SaveReachable || obj.SaveObject < 0 || obj.StreamKind != CopiedPdfStreamKind.Form
                    || !ReferenceEquals(obj, replacement.Value) || obj.Stream is null)
                    throw b.Unsupported("I64-image-form-closure");
            }
            if (matches != 1) throw b.Unsupported("I64-image-form-closure");
        }
        foreach (var replacement in redactionAppearanceReplacements)
        {
            string closure=redactionWidgetStateRetired.Contains(replacement.Key)||redactionWidgetGroupRetired.Contains(replacement.Key)?"I64-image-widget-closure":"I64-image-appearance-closure";
            b.Work(1); var (form, image) = replacement.Value;
            if (!form.SaveReachable || form.SaveObject < 0 || form.StreamKind != CopiedPdfStreamKind.Form
                || form.Stream is not { Length: 0 } || image.SaveReachable || image.SaveObject >= 0)
                throw b.Unsupported(closure);
            int oldFormMatches = 0, imageMatches = 0;
            foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
            {
                b.Work(1);
                if (obj.SourceObject == replacement.Key.Object && obj.SourceGeneration == replacement.Key.Generation)
                { oldFormMatches++; if (obj.SaveReachable) throw b.Unsupported(closure); }
                if (obj.SourceObject == image.SourceObject && obj.SourceGeneration == image.SourceGeneration)
                { imageMatches++; if (obj.SaveReachable) throw b.Unsupported(closure); }
            }
            if (oldFormMatches != 1 || imageMatches != 1) throw b.Unsupported(closure);
        }
        foreach (var replacement in redactionPatternReplacements)
        {
            b.Work(1); var (pattern, image) = replacement.Value;
            if (!pattern.SaveReachable || pattern.SaveObject < 0 || pattern.StreamKind != CopiedPdfStreamKind.TilingPattern
                || pattern.Stream is null
                || pattern.Stream is null || image.SaveReachable || image.SaveObject >= 0
                || image.StreamKind != CopiedPdfStreamKind.Image)
                throw b.Unsupported("I64-image-pattern-closure");
            int patternMatches = 0, imageMatches = 0;
            foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
            {
                b.Work(1);
                if (obj.SourceObject == replacement.Key.Object && obj.SourceGeneration == replacement.Key.Generation)
                { patternMatches++; if (!ReferenceEquals(obj, pattern)) throw b.Unsupported("I64-image-pattern-closure"); }
                if (obj.SourceObject == replacement.Value.Image.SourceObject
                    && obj.SourceGeneration == replacement.Value.Image.SourceGeneration)
                { imageMatches++; if (ReferenceEquals(obj, image) && obj.SaveReachable) throw b.Unsupported("I64-image-pattern-closure"); }
            }
            if (patternMatches != 1 || imageMatches != 1) throw b.Unsupported("I64-image-pattern-closure");
        }
        foreach (var replacement in redactionPatternGroupReplacements)
        {
            b.Work(1); var (pattern, group, image) = replacement.Value;
            if (!pattern.SaveReachable || pattern.SaveObject < 0 || pattern.StreamKind != CopiedPdfStreamKind.TilingPattern
                || !group.SaveReachable || group.SaveObject < 0 || group.StreamKind != CopiedPdfStreamKind.Form
                || group.Stream is not { Length: 0 } || image.SaveReachable || image.SaveObject >= 0
                || image.StreamKind != CopiedPdfStreamKind.Image)
                throw b.Unsupported("I64-image-pattern-closure");
            int patternMatches = 0, groupMatches = 0, imageMatches = 0;
            foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
            {
                b.Work(1);
                if (obj.SourceObject == replacement.Key.Object && obj.SourceGeneration == replacement.Key.Generation)
                { patternMatches++; if (!ReferenceEquals(obj, pattern) || !obj.SaveReachable) throw b.Unsupported("I64-image-pattern-closure"); }
                if (obj.SourceObject == group.SourceObject && obj.SourceGeneration == group.SourceGeneration)
                { groupMatches++; if (!ReferenceEquals(obj, group) || !obj.SaveReachable) throw b.Unsupported("I64-image-pattern-closure"); }
                if (obj.SourceObject == image.SourceObject && obj.SourceGeneration == image.SourceGeneration)
                { imageMatches++; if (obj.SaveReachable) throw b.Unsupported("I64-image-pattern-closure"); }
            }
            int resourceEntries = 0, xobjectEntries = 0;
            foreach (var entry in group.Value.Entries)
            {
                b.Work(1);
                if (!entry.Name.AsSpan().SequenceEqual("Resources"u8)) continue;
                resourceEntries++;
                if (entry.Value.Kind != CopiedPdfKind.Dictionary || entry.Value.Entries.Length != 1
                    || !entry.Value.Entries[0].Name.AsSpan().SequenceEqual("XObject"u8)
                    || entry.Value.Entries[0].Value.Kind != CopiedPdfKind.Dictionary
                    || entry.Value.Entries[0].Value.Entries.Length != 0)
                    throw b.Unsupported("I64-image-pattern-closure");
                xobjectEntries++;
            }
            if (patternMatches != 1 || groupMatches != 1 || imageMatches != 1
                || resourceEntries != 1 || xobjectEntries != 1)
                throw b.Unsupported("I64-image-pattern-closure");
        }
        foreach(var replacement in redactionImageReplacements)
        {
            b.Work(1);int matches=0;
            foreach(var batch in RedactionBatches())foreach(var obj in batch.Objects)
            {
                b.Work(1);if(obj.SourceObject!=replacement.Key.Object||obj.SourceGeneration!=replacement.Key.Generation)continue;
                matches++;
                if(!obj.SaveReachable||obj.SaveObject<0||obj.StreamKind!=CopiedPdfStreamKind.Image||!ReferenceEquals(obj.Stream,replacement.Value))
                    throw b.Unsupported("I64-image-closure");
            }
            if(matches!=1)throw b.Unsupported("I64-image-closure");
        }
        foreach(var replacement in redactionIntrinsicAlphaReplacements)
        {
            b.Work(1);var (parent,mask,parentSamples,alphaSamples)=replacement.Value;
            if(!parent.SaveReachable||parent.SaveObject<0||parent.StreamKind!=CopiedPdfStreamKind.Image
                ||!ReferenceEquals(parent.Stream,parentSamples)||!mask.SaveReachable||mask.SaveObject<0
                ||mask.StreamKind!=CopiedPdfStreamKind.Image||!mask.MaskImage||!ReferenceEquals(mask.Stream,alphaSamples))
                throw b.Unsupported("I64-image-closure");
            int maskEdges=0,parentWidth=0,parentHeight=0,maskWidth=0,maskHeight=0;
            foreach(var entry in parent.Value.Entries)
            {
                b.Work(1);var name=entry.Name.AsSpan();
                if(name.SequenceEqual("Width"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    parentWidth=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("Height"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    parentHeight=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("SMaskInData"u8)||name.SequenceEqual("Filter"u8)
                    ||name.SequenceEqual("DecodeParms"u8)||name.SequenceEqual("Decode"u8))
                    throw b.Unsupported("I64-image-closure");
                if(name.SequenceEqual("SMask"u8))
                {maskEdges++;if(entry.Value.Kind!=CopiedPdfKind.Reference||!ReferenceEquals(entry.Value.Target,mask))throw b.Unsupported("I64-image-closure");}
            }
            foreach(var entry in mask.Value.Entries)
            {
                b.Work(1);var name=entry.Name.AsSpan();
                if(name.SequenceEqual("Width"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    maskWidth=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("Height"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    maskHeight=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
            }
            if(maskEdges!=1||parentWidth<=0||parentHeight<=0||maskWidth!=parentWidth||maskHeight!=parentHeight)
                throw b.Unsupported("I64-image-closure");
        }
        foreach(var replacement in redactionHardMaskReplacements)
        {
            b.Work(1);var (parent,mask,components,parentSamples,maskSamples,decodePairs)=replacement.Value;
            if(components is not(1 or 3 or 4)||!parent.SaveReachable||parent.SaveObject<0||parent.StreamKind!=CopiedPdfStreamKind.Image
                ||!ReferenceEquals(parent.Stream,parentSamples)||!mask.SaveReachable||mask.SaveObject<0
                ||mask.StreamKind!=CopiedPdfStreamKind.Image||!mask.MaskImage||mask.BaseImage||!ReferenceEquals(mask.Stream,maskSamples))
                throw b.Unsupported("I64-image-closure");
            int maskEdges=0,parentWidth=0,parentHeight=0,parentBits=0,maskWidth=0,maskHeight=0,maskBits=0;
            ReadOnlySpan<byte> expectedColorSpace=components==1?"DeviceGray"u8:components==3?"DeviceRGB"u8:"DeviceCMYK"u8;
            bool colorSpaceMatches=false,imageMask=false,maskDecode=false;
            foreach(var entry in parent.Value.Entries)
            {
                b.Work(1);var name=entry.Name.AsSpan();
                if(name.SequenceEqual("Width"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    parentWidth=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("Height"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    parentHeight=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("BitsPerComponent"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    parentBits=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("ColorSpace"u8)&&entry.Value.Kind==CopiedPdfKind.Name
                    &&entry.Value.Bytes.AsSpan().SequenceEqual(expectedColorSpace))colorSpaceMatches=true;
                if(name.SequenceEqual("Filter"u8)||name.SequenceEqual("DecodeParms"u8)||name.SequenceEqual("Decode"u8))
                    throw b.Unsupported("I64-image-closure");
                if(name.SequenceEqual("Mask"u8))
                {maskEdges++;if(entry.Value.Kind!=CopiedPdfKind.Reference||!ReferenceEquals(entry.Value.Target,mask))throw b.Unsupported("I64-image-closure");}
            }
            foreach(var entry in mask.Value.Entries)
            {
                b.Work(1);var name=entry.Name.AsSpan();
                if(name.SequenceEqual("Width"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    maskWidth=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("Height"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    maskHeight=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("BitsPerComponent"u8)&&entry.Value.Kind==CopiedPdfKind.Number)
                    maskBits=checked((int)(entry.Value.Integer??throw b.Unsupported("I64-image-closure")));
                if(name.SequenceEqual("ImageMask"u8)&&entry.Value.Kind==CopiedPdfKind.Boolean&&entry.Value.Integer==1)imageMask=true;
                if(name.SequenceEqual("Decode"u8)&&entry.Value.Kind==CopiedPdfKind.Array&&entry.Value.Items.Length==2
                    &&entry.Value.Items[0].Real==decodePairs[0]&&entry.Value.Items[1].Real==decodePairs[1])maskDecode=true;
                if(name.SequenceEqual("ColorSpace"u8)||name.SequenceEqual("Filter"u8)||name.SequenceEqual("DecodeParms"u8))
                    throw b.Unsupported("I64-image-closure");
            }
            if(maskEdges!=1||parentWidth<=0||parentHeight<=0||parentBits!=8||!colorSpaceMatches
                ||parentSamples.LongLength!=checked((long)parentWidth*parentHeight*components)
                ||maskWidth!=parentWidth||maskHeight!=parentHeight||maskBits!=1||!imageMask||!maskDecode)
                throw b.Unsupported("I64-image-closure");
        }
        AuditSanitizationFormXmpRemoval(b);
        AuditSanitizationImageXmpRemoval(b);
        AuditSanitizationIccProfileXmpRemoval(b);
        AuditSanitizationFileAttachment(b);
        redactionAudited = true;
    }

    private void AuditSanitizationFormXmpRemoval(IPdfRedactionOperation operation)
    {
        removedFormXObjectXmpMetadataOwnerOccurrences = 0;
        if (sanitizationFormXmpRemoval is not { } profile) return;

        bool metadataRetired = false;
        foreach (var retired in redactionRetired)
        {
            operation.Work(1);
            if (retired.Object == profile.MetadataObject.Object
                && retired.Generation == profile.MetadataObject.Generation)
            {
                metadataRetired = true;
                break;
            }
        }
        if (!metadataRetired)
            throw operation.Unsupported("I65-form-xobject-xmp-unsupported");

        CopiedPdfObject? form = null;
        int formMatches = 0;
        int metadataMatches = 0;
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == profile.FormObject.Object
                && obj.SourceGeneration == profile.FormObject.Generation)
            {
                formMatches++;
                if (!obj.SaveReachable || obj.SaveObject < 0 || obj.StreamKind != CopiedPdfStreamKind.Form
                    || obj.Stream is null || !obj.Stream.AsSpan().SequenceEqual("0 0 72 72 re f"u8))
                    throw operation.Unsupported("I65-form-xobject-xmp-unsupported");
                form = obj;
            }
            if (obj.SourceObject == profile.MetadataObject.Object
                && obj.SourceGeneration == profile.MetadataObject.Generation)
            {
                metadataMatches++;
                if (obj.SaveReachable || obj.SaveObject >= 0)
                    throw operation.Unsupported("I65-form-xobject-xmp-unsupported");
            }
        }
        if (formMatches != 1 || form is null || metadataMatches > 1)
            throw operation.Unsupported("I65-form-xobject-xmp-unsupported");

        var resources = redactionResources is { Length: 1 } ? redactionResources[0] : null;
        var resourceFamilies = Find(resources, "XObject");
        if (resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 }
            || resourceFamilies is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 } xobjects
            || !CopiedKey(xobjects.Entries[0].Name, "Fm", operation.Work)
            || xobjects.Entries[0].Value is not { Kind: CopiedPdfKind.Reference, Target: { } boundForm }
            || !ReferenceEquals(boundForm, form))
            throw operation.Unsupported("I65-form-xobject-xmp-unsupported");

        if (Find(form.Value, "Metadata") is not null)
            throw operation.Unsupported("I65-form-xobject-xmp-unsupported");
        var formResources = Find(form.Value, "Resources");
        if (formResources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 0 })
            throw operation.Unsupported("I65-form-xobject-xmp-unsupported");

        var contentRoot = redactionContents is { Length: 1 } ? redactionContents[0] : null;
        if (contentRoot is not { Kind: CopiedPdfKind.Reference, Target: { } pageContent }
            || pageContent.SourceObject != profile.PageContentObject.Object
            || pageContent.SourceGeneration != profile.PageContentObject.Generation
            || !pageContent.SaveReachable || pageContent.SaveObject < 0
            || pageContent.StreamKind != CopiedPdfStreamKind.Content
            || pageContent.Stream is null
            || !pageContent.Stream.AsSpan().SequenceEqual("q 1 0 0 1 72 72 cm /Fm Do Q"u8))
            throw operation.Unsupported("I65-form-xobject-xmp-unsupported");

        removedFormXObjectXmpMetadataOwnerOccurrences = 1;

        CopiedPdfValue? Find(CopiedPdfValue? dictionary, string key)
        {
            if (dictionary is not { Kind: CopiedPdfKind.Dictionary }) return null;
            foreach (var entry in dictionary.Entries)
            {
                operation.Work(1);
                if (CopiedKey(entry.Name, key, operation.Work)) return entry.Value;
            }
            return null;
        }
    }

    private void AuditSanitizationImageXmpRemoval(IPdfRedactionOperation operation)
    {
        removedImageXObjectXmpMetadataOwnerOccurrences = 0;
        if (sanitizationImageXmpRemoval is not { } profile) return;
        bool metadataRetired = false;
        foreach (var retired in redactionRetired)
        {
            operation.Work(1);
            if (retired.Object == profile.MetadataObject.Object && retired.Generation == profile.MetadataObject.Generation)
            { metadataRetired = true; break; }
        }
        if (!metadataRetired) throw operation.Unsupported("I65-image-xobject-xmp-unsupported");

        CopiedPdfObject? image = null;
        int imageMatches = 0;
        int metadataMatches = 0;
        int imageComponents = 0;
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == profile.ImageObject.Object && obj.SourceGeneration == profile.ImageObject.Generation)
            {
                imageMatches++;
                operation.Work(1);
                if (!obj.SaveReachable || obj.SaveObject < 0 || obj.StreamKind != CopiedPdfStreamKind.Image
                    || obj.Stream is not { } bytes
                    || (bytes.Length != 1 && bytes.Length != 3 && bytes.Length != 4))
                    throw operation.Unsupported("I65-image-xobject-xmp-unsupported");
                for (int sample = 0; sample < bytes.Length; sample++)
                    if (bytes[sample] != 0x7f)
                        throw operation.Unsupported("I65-image-xobject-xmp-unsupported");
                image = obj;
                imageComponents = bytes.Length;
            }
            if (obj.SourceObject == profile.MetadataObject.Object && obj.SourceGeneration == profile.MetadataObject.Generation)
            {
                metadataMatches++;
                if (obj.SaveReachable || obj.SaveObject >= 0)
                    throw operation.Unsupported("I65-image-xobject-xmp-unsupported");
            }
        }
        if (imageMatches != 1 || image is null || metadataMatches > 1
            || image.Value is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 7 }
            || Find(image.Value, "Metadata") is not null
            || Find(image.Value, "Type") is not { Kind: CopiedPdfKind.Name } type || !type.Bytes.AsSpan().SequenceEqual("XObject"u8)
            || Find(image.Value, "Subtype") is not { Kind: CopiedPdfKind.Name } subtype || !subtype.Bytes.AsSpan().SequenceEqual("Image"u8)
            || Find(image.Value, "Width") is not { Kind: CopiedPdfKind.Number, Integer: 1 }
            || Find(image.Value, "Height") is not { Kind: CopiedPdfKind.Number, Integer: 1 }
            || Find(image.Value, "ColorSpace") is not { Kind: CopiedPdfKind.Name } color
            || (imageComponents == 1 && !color.Bytes.AsSpan().SequenceEqual("DeviceGray"u8))
            || (imageComponents == 3 && !color.Bytes.AsSpan().SequenceEqual("DeviceRGB"u8))
            || (imageComponents == 4 && !color.Bytes.AsSpan().SequenceEqual("DeviceCMYK"u8))
            || Find(image.Value, "BitsPerComponent") is not { Kind: CopiedPdfKind.Number, Integer: 8 }
            || Find(image.Value, "Length") is not { Kind: CopiedPdfKind.Number } imageLength
            || imageLength.Integer != imageComponents)
            throw operation.Unsupported("I65-image-xobject-xmp-unsupported");

        var resources = redactionResources is { Length: 1 } ? redactionResources[0] : null;
        var resourceFamilies = Find(resources, "XObject");
        if (resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 }
            || resourceFamilies is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 } xobjects
            || !CopiedKey(xobjects.Entries[0].Name, "Im", operation.Work)
            || xobjects.Entries[0].Value is not { Kind: CopiedPdfKind.Reference, Target: { } boundImage }
            || !ReferenceEquals(boundImage, image))
            throw operation.Unsupported("I65-image-xobject-xmp-unsupported");
        var contentRoot = redactionContents is { Length: 1 } ? redactionContents[0] : null;
        if (contentRoot is not { Kind: CopiedPdfKind.Reference, Target: { } pageContent }
            || pageContent.SourceObject != profile.PageContentObject.Object
            || pageContent.SourceGeneration != profile.PageContentObject.Generation
            || !pageContent.SaveReachable || pageContent.SaveObject < 0 || pageContent.StreamKind != CopiedPdfStreamKind.Content
            || pageContent.Stream is null || !pageContent.Stream.AsSpan().SequenceEqual("q 1 0 0 1 72 72 cm /Im Do Q"u8))
            throw operation.Unsupported("I65-image-xobject-xmp-unsupported");

        removedImageXObjectXmpMetadataOwnerOccurrences = 1;

        CopiedPdfValue? Find(CopiedPdfValue? dictionary, string key)
        {
            if (dictionary is not { Kind: CopiedPdfKind.Dictionary }) return null;
            foreach (var entry in dictionary.Entries)
            {
                operation.Work(1);
                if (CopiedKey(entry.Name, key, operation.Work)) return entry.Value;
            }
            return null;
        }
    }

    private void AuditSanitizationIccProfileXmpRemoval(IPdfRedactionOperation operation)
    {
        removedIccProfileXmpMetadataOwnerOccurrences = 0;
        if (sanitizationIccProfileXmpRemoval is not { } profile) return;
        bool metadataRetired = false;
        foreach (var retired in redactionRetired)
        {
            operation.Work(1);
            if (retired.Object == profile.MetadataObject.Object && retired.Generation == profile.MetadataObject.Generation)
            { metadataRetired = true; break; }
        }
        if (!metadataRetired) throw operation.Unsupported("I65-icc-profile-xmp-unsupported");

        CopiedPdfObject? icc = null;
        int profileMatches = 0;
        int metadataMatches = 0;
        foreach (var batch in RedactionBatches()) foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == profile.ProfileObject.Object && obj.SourceGeneration == profile.ProfileObject.Generation)
            {
                profileMatches++;
                if (!obj.SaveReachable || obj.SaveObject < 0 || obj.StreamKind != CopiedPdfStreamKind.IccProfile
                    || obj.Stream is null || obj.IccDecodedBytes <= 0)
                    throw operation.Unsupported("I65-icc-profile-xmp-unsupported");
                icc = obj;
            }
            if (obj.SourceObject == profile.MetadataObject.Object && obj.SourceGeneration == profile.MetadataObject.Generation)
            {
                metadataMatches++;
                if (obj.SaveReachable || obj.SaveObject >= 0)
                    throw operation.Unsupported("I65-icc-profile-xmp-unsupported");
            }
        }
        if (profileMatches != 1 || icc is null || metadataMatches > 1
            || icc.Value is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 3 }
            || Find(icc.Value, "Metadata") is not null
            || Find(icc.Value, "N") is not { Kind: CopiedPdfKind.Number } profileComponents
            || profileComponents.Integer != profile.Components
            || Find(icc.Value, "Filter") is not { Kind: CopiedPdfKind.Name } filter
            || !filter.Bytes.AsSpan().SequenceEqual("ASCIIHexDecode"u8)
            || Find(icc.Value, "Length") is not { Kind: CopiedPdfKind.Number, Integer: > 0 })
            throw operation.Unsupported("I65-icc-profile-xmp-unsupported");

        var resources = redactionResources is { Length: 1 } ? redactionResources[0] : null;
        var colorSpaces = Find(resources, "ColorSpace");
        var binding = colorSpaces is { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 }
            && CopiedKey(colorSpaces.Entries[0].Name, "CS", operation.Work) ? colorSpaces.Entries[0].Value : null;
        if (resources is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 }
            || colorSpaces is not { Kind: CopiedPdfKind.Dictionary, Entries.Length: 1 }
            || binding is not { Kind: CopiedPdfKind.Array, Items.Length: 2 }
            || binding.Items[0] is not { Kind: CopiedPdfKind.Name } based
            || !based.Bytes.AsSpan().SequenceEqual("ICCBased"u8)
            || binding.Items[1] is not { Kind: CopiedPdfKind.Reference, Target: { } boundProfile }
            || !ReferenceEquals(boundProfile, icc))
            throw operation.Unsupported("I65-icc-profile-xmp-unsupported");

        var contentRoot = redactionContents is { Length: 1 } ? redactionContents[0] : null;
        ReadOnlySpan<byte> expectedPageProgram = profile.Components switch
        {
            1 => "q /CS cs 0.5 scn 0 0 72 72 re f Q"u8,
            3 => "q /CS cs 0.25 0.5 0.75 scn 0 0 72 72 re f Q"u8,
            4 => "q /CS cs 0.1 0.2 0.4 0.1 scn 0 0 72 72 re f Q"u8,
            _ => default
        };
        if (expectedPageProgram.IsEmpty
            || contentRoot is not { Kind: CopiedPdfKind.Reference, Target: { } pageContent }
            || pageContent.SourceObject != profile.PageContentObject.Object
            || pageContent.SourceGeneration != profile.PageContentObject.Generation
            || !pageContent.SaveReachable || pageContent.SaveObject < 0 || pageContent.StreamKind != CopiedPdfStreamKind.Content
            || pageContent.Stream is null
            || !pageContent.Stream.AsSpan().SequenceEqual(expectedPageProgram))
            throw operation.Unsupported("I65-icc-profile-xmp-unsupported");

        removedIccProfileXmpMetadataOwnerOccurrences = 1;

        CopiedPdfValue? Find(CopiedPdfValue? dictionary, string key)
        {
            if (dictionary is not { Kind: CopiedPdfKind.Dictionary }) return null;
            foreach (var entry in dictionary.Entries)
            {
                operation.Work(1);
                if (CopiedKey(entry.Name, key, operation.Work)) return entry.Value;
            }
            return null;
        }
    }

    private void AuditSanitizationFileAttachment(IPdfRedactionOperation operation)
    {
        sanitizationRetainedAnnotationCount = sanitizationRetainedEntryCount = 0;
        AuditSanitizationRetainedTextField(operation);
        var retained = sanitizationRetainedAttachments;
        var retainedCount = sanitizationRetainedAttachmentCount;
        if (retainedCount == 0) return;
        if (retainedCount is < 1 or > 2 || retained.Length < retainedCount
            || attachmentCount != retainedCount || savedAttachments.Length != retainedCount || attachments is null)
            throw operation.Unsupported("I65-attachments-unsupported");

        for (var retainedIndex = 0; retainedIndex < retainedCount; retainedIndex++)
        {
            operation.Work(1);
            var expected = retained[retainedIndex];
            var source = expected.Source;
            if (source.Name is null || source.Name.Length == 0
                || expected.FileSpecification.SourceObject != source.FileSpecification.Object
                || expected.FileSpecification.SourceGeneration != source.FileSpecification.Generation
                || expected.Payload.SourceObject != source.Payload.Object
                || expected.Payload.SourceGeneration != source.Payload.Generation
                || !expected.FileSpecification.SaveReachable || expected.FileSpecification.SaveObject < 0
                || !expected.Payload.SaveReachable || expected.Payload.SaveObject < 0
                || expected.Payload.StreamKind != CopiedPdfStreamKind.EmbeddedFile || expected.Payload.Stream is null)
                throw operation.Unsupported("I65-attachments-unsupported");

            for (var previous = 0; previous < retainedIndex; previous++)
            {
                operation.Work(1);
                var prior = retained[previous];
                if (prior.Source.Name == source.Name
                    || prior.Source.FileSpecification == source.FileSpecification
                    || prior.Source.Annotation == source.Annotation
                    || ReferenceEquals(prior.FileSpecification, expected.FileSpecification)
                    || ReferenceEquals(prior.Annotation, expected.Annotation))
                    throw operation.Unsupported("I65-attachments-unsupported");
            }

            AttachmentDefinition? attachment = null;
            int attachmentMatches = 0;
            for (var current = attachments; current is not null; current = current.Next)
            {
                operation.Work(1);
                if (!string.Equals(current.Name, source.Name, StringComparison.Ordinal)) continue;
                attachment = current;
                attachmentMatches++;
            }
            int savedMatches = 0;
            foreach (var saved in savedAttachments)
            {
                operation.Work(1);
                if (ReferenceEquals(saved, attachment)) savedMatches++;
            }
            if (attachmentMatches != 1 || savedMatches != 1 || attachment is null
                || attachment.FileSpecificationObject != expected.FileSpecification.SaveObject
                || attachment.PayloadObject != expected.Payload.SaveObject
                || attachment.Native is not { Kind: CopiedPdfKind.Reference, Target: { } nativeFile }
                || !ReferenceEquals(nativeFile, expected.FileSpecification)
                || attachment.NativePayload is not { } nativePayload
                || !ReferenceEquals(nativePayload.Object, expected.Payload) || !nativePayload.Payload)
                throw operation.Unsupported("I65-attachments-unsupported");

            var embeddedFiles = ResolveField(nativeFile.Value, "EF");
            if (embeddedFiles is not { Kind: CopiedPdfKind.Dictionary })
                throw operation.Unsupported("I65-attachments-unsupported");
            var filePayload = FindField(embeddedFiles, "F");
            if (filePayload is not { Kind: CopiedPdfKind.Reference, Target: { } filePayloadTarget }
                || !ReferenceEquals(filePayloadTarget, expected.Payload))
                throw operation.Unsupported("I65-attachments-unsupported");
            foreach (var entry in embeddedFiles.Entries)
            {
                operation.Work(1);
                if (CopiedKey(entry.Name, "F", operation.Work)) continue;
                if (!CopiedKey(entry.Name, "UF", operation.Work)
                    || entry.Value.Kind != CopiedPdfKind.Reference || !ReferenceEquals(entry.Value.Target, expected.Payload))
                    throw operation.Unsupported("I65-attachments-unsupported");
            }
        }

        int annotations = 0;
        int annotationMask = 0;
        foreach (var page in pages)
        foreach (var slot in page.AnnotationOrder)
        {
            operation.Work(1);
            if (slot.Annotation is not { Info: PdfFileAttachmentAnnotationInfo } annotation) continue;
            annotations++;
            var annotationIndex = -1;
            for (var i = 0; i < retainedCount; i++)
            {
                operation.Work(1);
                var identity = retained[i].Source.Annotation;
                if (annotation.Native.SourceObject != identity.Object
                    || annotation.Native.SourceGeneration != identity.Generation) continue;
                if (annotationIndex >= 0) throw operation.Unsupported("I65-attachments-unsupported");
                annotationIndex = i;
            }
            if (annotationIndex < 0 || (annotationMask & (1 << annotationIndex)) != 0
                || !ReferenceEquals(annotation.Native, retained[annotationIndex].Annotation)
                || !annotation.Native.SaveReachable || annotation.Native.SaveObject < 0)
                throw operation.Unsupported("I65-attachments-unsupported");
            var expectedFile = retained[annotationIndex].FileSpecification;
            if (FindField(annotation.Native.FormOutputValue ?? annotation.Native.Value, "FS") is not
                { Kind: CopiedPdfKind.Reference, Target: { } referencedFile }
                || !ReferenceEquals(referencedFile, expectedFile))
                throw operation.Unsupported("I65-attachments-unsupported");
            annotationMask |= 1 << annotationIndex;
        }
        if (annotations != retainedCount || annotationMask != (1 << retainedCount) - 1)
            throw operation.Unsupported("I65-attachments-unsupported");

        sanitizationRetainedAnnotationCount = retainedCount;
        sanitizationRetainedEntryCount = retainedCount;

        CopiedPdfValue? FindField(CopiedPdfValue dictionary, string key)
        {
            if (dictionary.Kind != CopiedPdfKind.Dictionary) return null;
            foreach (var entry in dictionary.Entries)
            { operation.Work(1); if (CopiedKey(entry.Name, key, operation.Work)) return entry.Value; }
            return null;
        }

        CopiedPdfValue? ResolveField(CopiedPdfValue dictionary, string key)
        {
            var value = FindField(dictionary, key);
            int depth = 0;
            while (value is { Kind: CopiedPdfKind.Reference, Target: { } target })
            {
                operation.Work(1);
                if (++depth > operation.MaximumDepth) throw operation.Unsupported("I65-attachments-unsupported");
                value = target.Value;
            }
            return value;
        }
    }

    private void AuditSanitizationRetainedTextField(IPdfRedactionOperation operation)
    {
        if (sanitizationRetainedTextField is not { } expected) return;
        var matchedFields = new int[expected.Fields.Length];
        var matchedWidgets = new int[expected.Widgets.Length];
        var appearances = expected.Appearances ?? [];
        var matchedAppearances = new int[appearances.Length];
        long auditStorage = checked(64L + 8L * (matchedFields.Length + matchedWidgets.Length + matchedAppearances.Length));
        operation.Reserve(auditStorage);
        foreach (var batch in RedactionBatches())
        foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            for (int fieldIndex = 0; fieldIndex < expected.Fields.Length; fieldIndex++)
            {
                operation.Work(1);
                var identity = expected.Fields[fieldIndex];
                if (obj.SourceObject != identity.Object || obj.SourceGeneration != identity.Generation) continue;
                if (!obj.SaveReachable || obj.SaveObject < 0)
                    throw operation.Unsupported("I65-attachments-unsupported");
                matchedFields[fieldIndex] = checked(matchedFields[fieldIndex] + 1);
            }
            for (int appearanceIndex = 0; appearanceIndex < appearances.Length; appearanceIndex++)
            {
                operation.Work(1);
                var identity = appearances[appearanceIndex];
                if (obj.SourceObject != identity.Object || obj.SourceGeneration != identity.Generation) continue;
                if (!obj.SaveReachable || obj.SaveObject < 0)
                    throw operation.Unsupported("I65-attachments-unsupported");
                matchedAppearances[appearanceIndex] = checked(matchedAppearances[appearanceIndex] + 1);
            }
        }
        CopiedPdfObject? ownerField = null;
        foreach (var batch in RedactionBatches())
        foreach (var obj in batch.Objects)
        {
            operation.Work(1);
            if (obj.SourceObject == expected.Field.Object && obj.SourceGeneration == expected.Field.Generation)
            {
                if (ownerField is not null) throw operation.Unsupported("I65-attachments-unsupported");
                ownerField = obj;
            }
        }
        bool allFieldsRetained = true;
        foreach (var count in matchedFields)
        {
            operation.Work(1);
            if (count != 1) allFieldsRetained = false;
        }
        if (ownerField is null || !allFieldsRetained)
            throw operation.Unsupported("I65-attachments-unsupported");
        var output = ownerField.FormOutputValue ?? ownerField.Value;
        if (output.Kind != CopiedPdfKind.Dictionary || FindField(output, "AF") is not null
            || FindField(output, "AFRelationship") is not null)
            throw operation.Unsupported("I65-attachments-unsupported");

        var owners = expected.Owners ?? [expected.Field];
        foreach (var ownerIdentity in owners)
        {
            operation.Work(1);
            CopiedPdfObject? retainedOwner = null;
            foreach (var batch in RedactionBatches())
            foreach (var obj in batch.Objects)
            {
                operation.Work(1);
                if (obj.SourceObject != ownerIdentity.Object || obj.SourceGeneration != ownerIdentity.Generation) continue;
                if (retainedOwner is not null || !obj.SaveReachable || obj.SaveObject < 0)
                    throw operation.Unsupported("I65-attachments-unsupported");
                retainedOwner = obj;
            }
            if (retainedOwner is null)
                throw operation.Unsupported("I65-attachments-unsupported");
            var ownerOutput = retainedOwner.FormOutputValue ?? retainedOwner.Value;
            if (ownerOutput.Kind != CopiedPdfKind.Dictionary || FindField(ownerOutput, "AF") is not null
                || FindField(ownerOutput, "AFRelationship") is not null)
                throw operation.Unsupported("I65-attachments-unsupported");
        }

        foreach (var batch in RedactionBatches())
        {
            foreach (var order in batch.FormAnnotationOrder)
            {
                operation.Work(1);
                if (order.Widget is not { } widget) continue;
                for (int widgetIndex = 0; widgetIndex < expected.Widgets.Length; widgetIndex++)
                {
                    operation.Work(1);
                    var identity = expected.Widgets[widgetIndex];
                    if (widget.SourceObject != identity.Object || widget.SourceGeneration != identity.Generation) continue;
                    if (!widget.SaveReachable || widget.SaveObject < 0)
                        throw operation.Unsupported("I65-attachments-unsupported");
                    matchedWidgets[widgetIndex] = checked(matchedWidgets[widgetIndex] + 1);
                }
            }
        }
        foreach (var count in matchedWidgets)
        {
            operation.Work(1);
            if (count != 1) throw operation.Unsupported("I65-attachments-unsupported");
        }
        foreach (var count in matchedAppearances)
        {
            operation.Work(1);
            if (count != 1) throw operation.Unsupported("I65-attachments-unsupported");
        }
        operation.Release(auditStorage);

        CopiedPdfValue? FindField(CopiedPdfValue dictionary, string key)
        {
            if (dictionary.Kind != CopiedPdfKind.Dictionary) return null;
            foreach (var entry in dictionary.Entries)
            {
                operation.Work(1);
                if (CopiedKey(entry.Name, key, operation.Work)) return entry.Value;
            }
            return null;
        }
    }

    private static void AuditNoUnselectedMetadataOwners(CopiedPdfValue root, IPdfRedactionOperation operation)
    {
        var pending = new Stack<CopiedPdfValue>();
        long storage = 0;
        try
        {
            operation.Reserve(64);
            storage = 64;
            Push(root);
            while (pending.Count != 0)
            {
                operation.Work(1);
                var value = pending.Pop();
                if (value.Kind == CopiedPdfKind.Dictionary)
                {
                    foreach (var entry in value.Entries)
                    {
                        operation.Work(1);
                        if (CopiedKey(entry.Name, "Metadata", operation.Work)
                            || CopiedKey(entry.Name, "PieceInfo", operation.Work))
                            throw operation.Unsupported("I65-unmodeled-owner");
                        Push(entry.Value);
                    }
                }
                else if (value.Kind == CopiedPdfKind.Array)
                {
                    foreach (var item in value.Items)
                    {
                        operation.Work(1);
                        Push(item);
                    }
                }
            }
        }
        finally { pending.Clear(); if (storage != 0) operation.Release(storage); }

        void Push(CopiedPdfValue value)
        {
            if (pending.Count == pending.Capacity)
            {
                var capacity = pending.Capacity == 0 ? 4 : checked(pending.Capacity * 2);
                var growth = checked((long)(capacity - pending.Capacity) * IntPtr.Size);
                operation.Reserve(growth);
                storage = checked(storage + growth);
            }
            pending.Push(value);
        }
    }
    private IEnumerable<CopiedPdfBatch> RedactionBatches()
    { for (var batch = copiedBatches; batch is not null; batch = batch.Next) yield return batch; }

    internal async ValueTask WriteRedactionCandidate(Stream scratch, bool asynchronous)
    {
        var b = redactionParent!; b.Check();
        // Reserve the complete remaining private serializer workspace ceiling,
        // while its existing local storage limits remain independently binding.
        long workspace = options.MaxAccountedStorageBytes - liveStorage;
        if (workspace < 32768) throw b.Limit("MaxAccountedStorageBytes");
        b.Reserve(workspace);
        try
        {
            var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = b.MaximumOutputBytes,
                Deadline = b.Deadline, ContentCompression = PdfContentCompression.None };
            if (asynchronous) await SaveCoreAsync(scratch, options, b.Token).ConfigureAwait(false);
            else SaveCore(scratch, options, b.Token);
            if (!redactionAudited) throw new InvalidOperationException("Missing redaction serializer audit.");
        }
        finally { b.Release(workspace); }
    }

    internal void DisposeRedactionCandidate()
    {
        foreach (var bytes in redactionOwners) CryptographicOperations.ZeroMemory(bytes);
        redactionOwners.Clear();
        if (sanitizationRetainedAttachmentStorage != 0)
        { redactionParent?.Release(sanitizationRetainedAttachmentStorage); sanitizationRetainedAttachmentStorage = 0; }
        System.Array.Clear(sanitizationRetainedAttachments); sanitizationRetainedAttachments = []; sanitizationRetainedAttachmentCount = 0;
        if (sanitizationRetainedTextField is { } retainedTextField)
        {
            System.Array.Clear(retainedTextField.Fields);
            System.Array.Clear(retainedTextField.Widgets);
            if (retainedTextField.Owners is { } owners) System.Array.Clear(owners);
            if (retainedTextField.Appearances is { } appearances) System.Array.Clear(appearances);
        }
        sanitizationRetainedTextField = null;
        redactionParent = null; redactionRetired = []; sanitizationFormXmpRemoval = null; sanitizationImageXmpRemoval = null; sanitizationIccProfileXmpRemoval = null; sanitizationHiddenPopupIdentity = null;
        removedFormXObjectXmpMetadataOwnerOccurrences = 0;
        removedImageXObjectXmpMetadataOwnerOccurrences = 0;
        removedIccProfileXmpMetadataOwnerOccurrences = 0;
        redactionImageReplacements.Clear();redactionIntrinsicAlphaReplacements.Clear();redactionHardMaskReplacements.Clear();redactionFormReplacements.Clear();
        redactionPatternReplacements.Clear(); redactionPatternRetiredImages.Clear();
        redactionPatternGroupReplacements.Clear(); redactionPatternGroupRetiredImages.Clear();
        redactionAppearanceReplacements.Clear(); redactionAppearanceRetired.Clear(); redactionAppearanceOwners = [];
        redactionSquareAppearanceAnnotations.Clear();
        redactionWidgetAppearanceOwners=[];
        redactionWidgetStateAppearanceOwners=[];redactionWidgetStateRetired.Clear();redactionWidgetGroupRetired.Clear();
        redactionAppearanceGroups.Clear();
        redactionRetiredFontObjects.Clear();
        Dispose();
    }
}
