namespace OpenNetPdf;

/// <summary>One whole path unit removed; the envelope is conservative and is not a measured ink outline.</summary>
public sealed record PdfRedactionUnit(int PageIndex, long ProgramIdentity, int PaintOrdinal,
    PdfPageBox Envelope, bool Collateral);

/// <summary>Detached whole-unit removal facts for the new complete artifact, not physical storage erasure.</summary>
public sealed class PdfRedactionReport
{
    internal PdfRedactionReport(int requests, long inspected, long matched, long rewritten, long retired,
        int[] collateralPages, PdfRedactionUnit[] units, long output, bool cleanup)
    {
        RequestedRegions = requests; InspectedPaintUnits = inspected; RemovedPaintUnits = matched;
        RewrittenPrograms = rewritten; RetiredPrograms = retired; CollateralPages = Array.AsReadOnly(collateralPages);
        RemovedUnits = Array.AsReadOnly(units); OutputBytes = output; CleanupFailed = cleanup;
    }
    public int RequestedRegions { get; }
    public long InspectedPaintUnits { get; }
    public long RemovedPaintUnits { get; }
    public long RewrittenPrograms { get; }
    public long RetiredPrograms { get; }
    public int RequestedTextMatches { get; internal init; }
    /// <summary>Exact matches in decoded show and ActualText replacement representations; both representations can contribute occurrences to one removed unit.</summary>
    public long MatchedTextOccurrences { get; internal init; }
    public long RemovedTextShows { get; internal init; }
    public int RetiredFonts { get; internal init; }
    public PdfRedactionImageRemovalReport? Images { get; internal init; }
    public PdfRedactionImageSampleReplacementReport? ImageSamples { get; internal init; }
    public PdfRedactionImageStencilErasureReport? ImageStencils { get; internal init; }
    public PdfRedactionImageCropReport? ImageCrops { get; internal init; }
    public PdfRedactionImageSoftMaskReport? ImageSoftMasks { get; internal init; }
    public PdfRedactionImageSoftMaskRemovalReport? ImageSoftMaskRemovals { get; internal init; }
    public PdfRedactionImageHardMaskReport? ImageHardMasks { get; internal init; }
    public PdfRedactionImageHardMaskRewriteReport? ImageHardMaskRewrites { get; internal init; }
    public PdfRedactionImageIntrinsicAlphaReport? ImageIntrinsicAlpha { get; internal init; }
    public PdfRedactionImageFormUseReport? ImageFormUses { get; internal init; }
    public PdfRedactionImagePatternUseReport? ImagePatternUses { get; internal init; }
    public PdfRedactionImagePatternGroupUseReport? ImagePatternGroupUses { get; internal init; }
    public PdfRedactionImageAppearanceUseReport? ImageAppearanceUses { get; internal init; }
    public PdfRedactionImageAppearanceGroupUseReport? ImageAppearanceGroupUses { get; internal init; }
    public PdfRedactionImageWidgetAppearanceUseReport? ImageWidgetAppearanceUses { get; internal init; }
    public PdfRedactionImageWidgetGroupAppearanceUseReport? ImageWidgetGroupAppearanceUses { get; internal init; }
    public PdfRedactionImageWidgetStateAppearanceUseReport? ImageWidgetStateAppearanceUses { get; internal init; }
    public PdfRedactionImageSquareAppearanceUseReport? ImageSquareAppearanceUses { get; internal init; }
    public PdfRedactionImageGroupUseReport? ImageGroupUses { get; internal init; }
    public PdfRedactionImageGroupSoftMaskUseReport? ImageGroupSoftMaskUses { get; internal init; }
    public PdfRedactionImageGroupHardMaskUseReport? ImageGroupHardMaskUses { get; internal init; }
    public PdfRedactionImageGroupIntrinsicAlphaUseReport? ImageGroupIntrinsicAlphaUses { get; internal init; }
    public IReadOnlyList<int> CollateralPages { get; }
    public IReadOnlyList<PdfRedactionUnit> RemovedUnits { get; }
    public long OutputBytes { get; }
    public bool CleanupFailed { get; private set; }
    internal void MarkCleanupFailed() => CleanupFailed = true;
    public string Scope => "Whole ordinary paths, exact decoded literal text shows with complete affected font retirement, selected whole image units including exclusive same-grid grayscale soft-mask retirement, exclusive one-bit hard-mask resource retirement with removed parent images, opaque-black replacement of conservatively inverse-mapped DeviceGray/DeviceRGB/DeviceCMYK image cells, selected unassociated RGB8 JPX intrinsic-alpha replacement with a newly materialized same-grid grayscale soft mask, transparent erasure of selected one-bit image-mask cells, permanent rectangular cropping of supported images in approved clear, untagged page content, admitted same-grid grayscale soft-mask rewrites, paired sample replacement/cropping for an exclusively owned same-grid one-bit ImageMask over DeviceGray8/DeviceRGB8/DeviceCMYK8, removal of one RGB8 image from an exact colored 1x1 tiling-pattern cell with propagation to every actual use, removal of one unmasked RGB8 image from an exact isolated page-rooted DeviceRGB transparency group while preserving the empty group, removal of one RGB8 image with an exclusively owned same-grid grayscale soft mask from an exact isolated page-rooted DeviceRGB transparency group while preserving the empty group, removal of one RGB8 image with an exclusively owned same-grid one-bit hard mask from an exact isolated page-rooted DeviceRGB transparency group while preserving the empty group, removal of a metadata-admitted DeviceRGB JPX intrinsic-alpha image from an exact direct page-rooted isolated group without decoding it, removal of one unmasked RGB8 image from an exact isolated Stamp normal-appearance transparency group while preserving the empty group appearance, removal of unmasked RGB8 images from exact terminal root pushbutton Widget normal appearances while preserving the merged field/Widget and blank normal appearance, checkbox image-state removal preserving both normal state names and values, and pushbutton Widget group image removal preserving an empty isolated group appearance.";
    public string Exclusions => "Stencil erasure or independent/shared hard masks; shared or independently used soft masks; color-key arrays, associated/16-bit/Gray/inline/cropped intrinsic alpha; Matte, external-mask combinations and other image color/codec profiles; uncolored, nested, clipped, transformed, transparency-bearing, non-page-owned, or multi-paint patterns; non-isolated, knockout, alternate-color-space, nested, multi-paint, unsupported annotation-appearance, pattern-owned, or otherwise shared transparency groups; checkbox states beyond the exact Off plus one on-state profile, rollover/down appearances, hierarchy/multiple Widgets, tagged/OBJR, action-bearing, transformed, or non-image-only Widget appearances; semantic or non-page-owner closure; minimal cell selection (inverse ranges and interpolation support may conservatively overselect); shared surviving affected fonts; unsupported clip/semantic/alternative-program closure; document-wide metadata sanitization; caller source and external storage erasure.";
    public bool SelectionIgnoresClipping => true;
    public bool FullRewrite => true;
}

/// <summary>Detached facts for native image sample replacement; retained source rows are not included.</summary>
public sealed record PdfRedactionImageSampleReplacementReport(int RequestedRegions, int ReplacedImageResources,
    int ReplacedInlineImages,long SelectedCells,long CollateralCells,long AffectedUses,IReadOnlyList<int> CollateralPages);

/// <summary>Detached facts for one-bit stencil sample erasure; erased cells are transparent and leave prior page contents unchanged.</summary>
public sealed record PdfRedactionImageStencilErasureReport(int RequestedRegions, int RewrittenImageResources,
    int RewrittenInlineImages, long ErasedCells, long CollateralCells, long CollateralUses,
    IReadOnlyList<int> CollateralPages);

/// <summary>Detached permanent crop facts. Source-cell coordinates use a top-left origin and exclusive right/bottom bounds.</summary>
public sealed record PdfRedactionImageCropUnit(int PageIndex, long? ImageIdentity, int Generation, int OriginalWidth, int OriginalHeight,
    int RetainedWidth, int RetainedHeight, int Left, int Top, int RightExclusive, int BottomExclusive, bool Collateral);

/// <summary>Detached image crop facts; no source pixels or encoded bytes are included.</summary>
public sealed record PdfRedactionImageCropReport(int RequestedRegions, int CroppedImageResources, int CroppedInlineImages,
    long DiscardedCells, int CollateralUses, IReadOnlyList<int> CollateralPages, IReadOnlyList<PdfRedactionImageCropUnit> Units);

/// <summary>Detached facts for rewritten grayscale soft masks; decoded source samples are never exposed.</summary>
public sealed record PdfRedactionImageSoftMaskUnit(int PageIndex,long ParentImageIdentity,int ParentImageGeneration,
    long MaskIdentity,int MaskGeneration,int OriginalWidth,int OriginalHeight,int RetainedWidth,int RetainedHeight,
    long SelectedCells,long RewrittenCells);

/// <summary>Detached summary of soft-mask resources rewritten together with their parent images.</summary>
public sealed record PdfRedactionImageSoftMaskReport(int RewrittenMaskResources,long RewrittenMaskCells,
    IReadOnlyList<PdfRedactionImageSoftMaskUnit> Units);

/// <summary>Detached facts for exclusively owned grayscale soft masks retired with their parent images.</summary>
public sealed record PdfRedactionImageSoftMaskRemovalUnit(long ParentImageIdentity,int ParentImageGeneration,
    long MaskIdentity,int MaskGeneration,int AffectedPages,long AffectedPaintUses);

/// <summary>Detached summary of soft-mask resources retired by whole-image removal; no samples or storage locations are included.</summary>
public sealed record PdfRedactionImageSoftMaskRemovalReport(int RemovedMaskResources,int AffectedPages,long AffectedPaintUses,
    IReadOnlyList<PdfRedactionImageSoftMaskRemovalUnit> Units);

/// <summary>Detached facts for hard-mask resources retired with their parent images; no encoded bytes are included.</summary>
public sealed record PdfRedactionImageHardMaskUnit(long ParentImageIdentity,int ParentImageGeneration,
    long MaskIdentity,int MaskGeneration,int AffectedPages,long AffectedPaintUses);

/// <summary>Detached summary of hard-mask resources retired by whole-image removal.</summary>
public sealed record PdfRedactionImageHardMaskReport(int RemovedMaskResources,int AffectedPages,long AffectedPaintUses,
    IReadOnlyList<PdfRedactionImageHardMaskUnit> Units);

/// <summary>Detached facts for one physical parent and its exclusively owned hard-mask rewrite.</summary>
public sealed record PdfRedactionImageHardMaskRewriteUnit(long ParentImageIdentity,int ParentImageGeneration,
    long MaskImageIdentity,int MaskImageGeneration,int ParentComponents,int OriginalWidth,int OriginalHeight,int RetainedWidth,int RetainedHeight,
    long SelectedParentCells,long MaskSamplesSetOpaque);

/// <summary>Detached summary of paired hard-mask resources rewritten by sample replacement and/or crop.</summary>
public sealed record PdfRedactionImageHardMaskRewriteReport(int RewrittenParentResources,int RewrittenMaskResources,
    long SelectedParentCells,long MaskSamplesSetOpaque,int AffectedPages,long AffectedPaintUses,
    IReadOnlyList<PdfRedactionImageHardMaskRewriteUnit> Units);

public sealed record PdfRedactionImageIntrinsicAlphaUnit(long ParentImageIdentity,int ParentImageGeneration,
    int OriginalWidth,int OriginalHeight,int MaterializedMaskResources,long SelectedAlphaSamplesMadeOpaque);

public sealed record PdfRedactionImageIntrinsicAlphaReport(int RewrittenImageResources,int MaterializedMaskResources,
    long SelectedAlphaSamplesMadeOpaque,int AffectedPages,long AffectedPaintUses,
    IReadOnlyList<PdfRedactionImageIntrinsicAlphaUnit> Units);

/// <summary>Detached invocation facts for directly invoked Form image edits.</summary>
public sealed record PdfRedactionImageFormUseReport(int RewrittenFormResources, long AffectedInvocations,
    long CollateralInvocations, IReadOnlyList<int> CollateralPages);

/// <summary>Detached facts for removal of the sole image from isolated page-rooted transparency groups.</summary>
public sealed record PdfRedactionImageGroupUseUnit(long GroupIdentity,int GroupGeneration,long ImageIdentity,int ImageGeneration,
    int RewrittenGroups,long AffectedInvocations,long CollateralInvocations,
    IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages);

/// <summary>Invocation and page counts for rewritten physical transparency-group/image pairs.</summary>
public sealed record PdfRedactionImageGroupUseReport(int RewrittenGroups,long AffectedInvocations,long CollateralInvocations,
    IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,IReadOnlyList<PdfRedactionImageGroupUseUnit> Units);

public sealed record PdfRedactionImageGroupSoftMaskUseUnit(long ParentImageIdentity,int ParentImageGeneration,
    long MaskIdentity,int MaskGeneration,long GroupIdentity,int GroupGeneration,int RewrittenGroups,
    long AffectedInvocations,long CollateralInvocations,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages);

public sealed record PdfRedactionImageGroupSoftMaskUseReport(int RemovedParentResources,int RemovedMaskResources,int RewrittenGroups,
    long AffectedInvocations,long CollateralInvocations,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageGroupSoftMaskUseUnit> Units);

public sealed record PdfRedactionImageGroupHardMaskUseUnit(long ParentImageIdentity,int ParentImageGeneration,
    long MaskIdentity,int MaskGeneration,long GroupIdentity,int GroupGeneration,int RewrittenGroups,
    long AffectedInvocations,long CollateralInvocations,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages);

public sealed record PdfRedactionImageGroupHardMaskUseReport(int RemovedParentResources,int RemovedMaskResources,int RewrittenGroups,
    long AffectedInvocations,long CollateralInvocations,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageGroupHardMaskUseUnit> Units);

public sealed record PdfRedactionImageGroupIntrinsicAlphaUseUnit(long ImageIdentity,int ImageGeneration,
    long GroupIdentity,int GroupGeneration,int RewrittenGroups,long AffectedInvocations,long CollateralInvocations,
    IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages);

public sealed record PdfRedactionImageGroupIntrinsicAlphaUseReport(int RemovedImageResources,int RewrittenGroups,
    long AffectedInvocations,long CollateralInvocations,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageGroupIntrinsicAlphaUseUnit> Units);

/// <summary>Detached facts for physical image removal propagated through simple colored tiling-pattern uses.</summary>
public sealed record PdfRedactionImagePatternUseUnit(long ImageIdentity,int ImageGeneration,
    long PatternIdentity,int PatternGeneration,int RewrittenPatternResources,long AffectedPaintUses,
    long CollateralPaintUses,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    string RemovalReason,string Scope);

/// <summary>Pattern paint operations are counted once each; visual tile repetitions are never enumerated.</summary>
public sealed record PdfRedactionImagePatternUseReport(int RemovedImageResources,int RewrittenPatternResources,
    long AffectedPaintUses,long CollateralPaintUses,IReadOnlyList<int> AffectedPages,
    IReadOnlyList<int> CollateralPages,IReadOnlyList<PdfRedactionImagePatternUseUnit> Units);

/// <summary>Detached actual pattern-paint facts for one image removed through an isolated transparency group.</summary>
public sealed record PdfRedactionImagePatternGroupUseUnit(long PatternIdentity,int PatternGeneration,
    long GroupIdentity,int GroupGeneration,long ImageIdentity,int ImageGeneration,int RewrittenGroups,
    long AffectedPaintUses,long CollateralPaintUses,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages);

public sealed record PdfRedactionImagePatternGroupUseReport(int RewrittenGroups,long AffectedPaintUses,
    long CollateralPaintUses,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImagePatternGroupUseUnit> Units);

/// <summary>One page-owned annotation identity referencing a rewritten normal appearance.</summary>
public sealed record PdfRedactionImageAppearanceOwner(long AnnotationIdentity,int AnnotationGeneration,int PageIndex,
    bool Selected,bool Collateral);

/// <summary>Detached facts for one physical image/Form pair removed from Stamp normal appearances.</summary>
public sealed record PdfRedactionImageAppearanceUseUnit(long ImageIdentity,int ImageGeneration,
    long FormIdentity,int FormGeneration,int SelectedAnnotationCount,int PropagatedAnnotationCount,
    int CollateralAnnotationCount,int EmptyNormalAppearanceResources,
    IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageAppearanceOwner> Owners);

/// <summary>Image resources removed from exact page-owned Stamp normal appearances.</summary>
public sealed record PdfRedactionImageAppearanceUseReport(int RemovedImageResources,int RewrittenFormResources,
    int EmptyNormalAppearanceResources,int SelectedAnnotations,int PropagatedAnnotations,int CollateralAnnotations,
    IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageAppearanceUseUnit> Units);

/// <summary>Detached facts for one physical image/Form pair removed from inert Square appearances.</summary>
public sealed record PdfRedactionImageSquareAppearanceUseUnit(long ImageIdentity,int ImageGeneration,
    long FormIdentity,int FormGeneration,int SelectedSquareCount,int PropagatedSquareCount,
    int CollateralSquareCount,int EmptyNormalAppearanceResources,IReadOnlyList<int> AffectedPages,
    IReadOnlyList<int> CollateralPages,IReadOnlyList<PdfRedactionImageAppearanceOwner> Owners);

/// <summary>Whole-image removals from exact inert page-owned Square normal appearances.</summary>
public sealed record PdfRedactionImageSquareAppearanceUseReport(int RemovedImageResources,int RewrittenFormResources,
    int EmptyNormalAppearanceResources,int SelectedSquares,int PropagatedSquares,int CollateralSquares,
    IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageSquareAppearanceUseUnit> Units);

/// <summary>Detached facts for one image removed from a Stamp transparency-group appearance.</summary>
public sealed record PdfRedactionImageAppearanceGroupUseUnit(long FormIdentity,int FormGeneration,
    long ImageIdentity,int ImageGeneration,int RewrittenGroups,int SelectedAnnotations,int PropagatedAnnotations,
    int CollateralAnnotations,int EmptyNormalAppearanceResources,IReadOnlyList<int> AffectedPages,
    IReadOnlyList<int> CollateralPages,IReadOnlyList<PdfRedactionImageAppearanceOwner> Owners);

/// <summary>Whole-image removals from isolated transparency-group Stamp appearances.</summary>
public sealed record PdfRedactionImageAppearanceGroupUseReport(int RewrittenGroups,int SelectedAnnotations,
    int PropagatedAnnotations,int CollateralAnnotations,IReadOnlyList<int> AffectedPages,
    IReadOnlyList<int> CollateralPages,IReadOnlyList<PdfRedactionImageAppearanceGroupUseUnit> Units);

/// <summary>Detached facts for whole images removed from exact terminal pushbutton Widget appearances.</summary>
public sealed record PdfRedactionImageWidgetAppearanceUseUnit(long ImageIdentity,int ImageGeneration,
    int SelectedWidgets,int PropagatedWidgets,int CollateralWidgets,int RewrittenFormResources,
    int EmptyNormalAppearances,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageAppearanceOwner> Owners);

/// <summary>Whole-image removals from eligible root pushbutton Widget normal appearances.</summary>
public sealed record PdfRedactionImageWidgetAppearanceUseReport(int RemovedImageResources,int SelectedWidgets,
    int PropagatedWidgets,int CollateralWidgets,int RewrittenFormResources,int EmptyNormalAppearances,
    IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageWidgetAppearanceUseUnit> Units);

/// <summary>Detached identity for one image-bearing checkbox normal-state Form.</summary>
public sealed record PdfRedactionImageWidgetStateAppearanceForm(long FormIdentity,int FormGeneration);

/// <summary>Whole-image removal from every eligible state Form for one physical Widget image.</summary>
public sealed record PdfRedactionImageWidgetStateAppearanceUseUnit(long ImageIdentity,int ImageGeneration,
    int SelectedWidgets,int PropagatedWidgets,int CollateralWidgets,int ImageBearingStateFormCount,
    IReadOnlyList<PdfRedactionImageWidgetStateAppearanceForm> StateForms,IReadOnlyList<int> AffectedPages,
    IReadOnlyList<int> CollateralPages,IReadOnlyList<PdfRedactionImageAppearanceOwner> Owners);

/// <summary>Whole-image removals from exact terminal merged checkbox normal-state appearances.</summary>
public sealed record PdfRedactionImageWidgetStateAppearanceUseReport(int RemovedImageResources,int SelectedWidgets,
    int PropagatedWidgets,int CollateralWidgets,int ImageBearingStateForms,IReadOnlyList<int> AffectedPages,
    IReadOnlyList<int> CollateralPages,IReadOnlyList<PdfRedactionImageWidgetStateAppearanceUseUnit> Units);

/// <summary>Detached facts for whole images removed from exact terminal pushbutton Widget group appearances.</summary>
public sealed record PdfRedactionImageWidgetGroupAppearanceUseUnit(long GroupIdentity,int GroupGeneration,
    long ImageIdentity,int ImageGeneration,int RewrittenGroups,int SelectedWidgets,int PropagatedWidgets,int CollateralWidgets,
    IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,IReadOnlyList<PdfRedactionImageAppearanceOwner> Owners);

/// <summary>Whole-image removals from eligible isolated group appearances owned only by root pushbutton Widgets.</summary>
public sealed record PdfRedactionImageWidgetGroupAppearanceUseReport(int RemovedImageResources,int RewrittenGroups,int SelectedWidgets,
    int PropagatedWidgets,int CollateralWidgets,IReadOnlyList<int> AffectedPages,IReadOnlyList<int> CollateralPages,
    IReadOnlyList<PdfRedactionImageWidgetGroupAppearanceUseUnit> Units);
