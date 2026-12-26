namespace OpenNetPdf.Samples.Web;

internal static partial class RedactionImageSample
{
    internal const string Status = "Whole-image removal includes unmasked DeviceCMYK, simple 1-bit ImageMask and DeviceGray/RGB/CMYK color-key images, selected parents with exclusively owned hard-mask or admitted same-grid grayscale soft-mask XObjects, explicit DeviceGray/RGB JPX images declaring SMaskInData 1, a DeviceRGB8 image that is the sole paint in a simple colored 1x1 tiling-pattern cell, an image used only by an exact untagged page-owned Stamp normal-appearance Form, an image in a direct normal appearance of an exact terminal pushbutton Widget, one image that is the sole paint in a direct page-rooted isolated DeviceRGB transparency group, and one image beneath that exact group in an admitted colored 1x1 tiling-pattern cell; page-rooted isolated DeviceRGB groups also support metadata-only removal of parents with exclusively owned same-grid one-bit ImageMask, admitted grayscale soft mask, or explicit DeviceRGB JPXDecode SMaskInData 1; selected-sample replacement includes fully decoded, decoder-confirmed unassociated RGB8 and Gray8 JPX intrinsic alpha, materialized as fresh parent and same-grid grayscale mask streams, plus exact DeviceGray8/RGB8/CMYK8 parents with exclusively owned same-grid one-bit ImageMask resources and identity parent Decode pairs; Gray/RGB/CMYK 1/2/4/8/16-bit XObject/inline sample replacement supports finite Decode pairs with exact process-black endpoints and valid color-key masks; separate stencil erasure supports simple 1-bit XObject/inline ImageMask data under normal or reversed Decode; permanent crop retains complete source cells and reports actual bounds; same-grid grayscale soft-mask and hard-mask XObjects and explicitly resourced direct or nested page-rooted Forms are rewritten with crops and sample replacements — verification deferred; unsupported mask/image profiles and broader I64 remain in progress";
    internal static readonly string[] Recipes = ["xobject", "inline", "reflection", "shear", "nonuniform", "boundary",
        "negative-origin", "rotation", "outside-crop", "shared-image", "shared-pages", "independent-pages", "sample-replacement", "sample-inline", "sample-shared", "sample-cmyk", "sample-cmyk-inline", "sample-cmyk16", "sample-cmyk16-inline", "sample-cmyk-reverse", "sample-cmyk-inline-reverse", "sample-cmyk16-reverse", "sample-cmyk16-inline-reverse", "sample-gray-reverse", "sample-gray-inline-reverse", "sample-gray16-reverse", "sample-gray16-inline-reverse", "sample-rgb-reverse", "sample-rgb-inline-reverse", "sample-rgb16-reverse", "sample-rgb16-inline-reverse", "stencil-xobject", "stencil-inline", "no-match", "leave-open", "nonseekable",
        "gray1", "gray2", "gray4", "gray8", "gray16", "rgb1", "rgb2", "rgb4", "rgb16", "color-key-xobject", "color-key-inline", "color-key-cmyk-xobject", "color-key-cmyk-inline",
        "color-key-sample-gray", "color-key-sample-gray-inline", "color-key-sample-gray16", "color-key-sample-gray16-inline",
        "color-key-sample-rgb", "color-key-sample-rgb-inline", "color-key-sample-rgb16", "color-key-sample-rgb16-inline",
        "color-key-sample-cmyk", "color-key-sample-cmyk-inline", "color-key-sample-cmyk16", "color-key-sample-cmyk16-inline",
        "cmyk-remove-xobject", "cmyk-remove-inline",
        "sample-low-gray1", "sample-low-gray1-inline", "sample-low-gray2", "sample-low-gray2-inline", "sample-low-gray4", "sample-low-gray4-inline",
        "sample-low-rgb1", "sample-low-rgb1-inline", "sample-low-rgb2", "sample-low-rgb2-inline", "sample-low-rgb4", "sample-low-rgb4-inline",
        "sample-low-cmyk1", "sample-low-cmyk1-inline", "sample-low-cmyk2", "sample-low-cmyk2-inline", "sample-low-cmyk4", "sample-low-cmyk4-inline",
        "color-key-sample-low-gray1", "color-key-sample-low-gray1-inline", "color-key-sample-low-gray2", "color-key-sample-low-gray2-inline", "color-key-sample-low-gray4", "color-key-sample-low-gray4-inline",
        "color-key-sample-low-rgb1", "color-key-sample-low-rgb1-inline", "color-key-sample-low-rgb2", "color-key-sample-low-rgb2-inline", "color-key-sample-low-rgb4", "color-key-sample-low-rgb4-inline",
        "color-key-sample-low-cmyk1", "color-key-sample-low-cmyk1-inline", "color-key-sample-low-cmyk2", "color-key-sample-low-cmyk2-inline", "color-key-sample-low-cmyk4", "color-key-sample-low-cmyk4-inline",
        "sample-decode-gray", "sample-decode-gray-inline", "sample-decode-rgb", "sample-decode-rgb-inline", "sample-decode-cmyk", "sample-decode-cmyk-inline",
        "color-key-sample-decode-gray", "color-key-sample-decode-gray-inline", "color-key-sample-decode-rgb", "color-key-sample-decode-rgb-inline", "color-key-sample-decode-cmyk", "color-key-sample-decode-cmyk-inline",
        "stencil-erase-xobject", "stencil-erase-inline", "stencil-erase-xobject-reversed", "stencil-erase-inline-reversed", "stencil-erase-shared",
        "crop-xobject", "crop-inline", "crop-shear", "crop-shared", "crop-sample",
        "softmask-crop", "softmask-crop-sample", "form-image-shared", "form-inline-shared",
        "nested-form-image-shared", "nested-form-inline-shared", "hardmask-remove", "softmask-remove", "softmask-remove-shared",
        "jpx-alpha-page", "jpx-alpha-form-shared", "jpx-intrinsic-alpha-sample", "jpx-intrinsic-alpha-form-shared",
        "jpx-intrinsic-alpha-crop", "jpx-intrinsic-alpha-crop-sample", "jpx-intrinsic-alpha-crop-form-shared",
        "jpx-gray-alpha-sample", "jpx-gray-alpha-form-shared", "jpx-gray-alpha-crop", "jpx-gray-alpha-crop-sample", "jpx-gray-alpha-crop-form-shared",
        "hardmask-gray8-sample", "hardmask-gray8-sample-reversed", "hardmask-gray8-crop-transformed",
        "hardmask-gray8-crop-sample", "hardmask-gray8-shared-parent", "hardmask-gray8-nested-form", "hardmask-gray8-remove-precedence",
        "hardmask-rgb8-sample", "hardmask-rgb8-sample-reversed", "hardmask-rgb8-crop-transformed", "hardmask-rgb8-crop-sample",
        "hardmask-rgb8-shared-parent", "hardmask-rgb8-nested-form", "hardmask-rgb8-remove-precedence",
        "hardmask-cmyk8-sample", "hardmask-cmyk8-sample-reversed", "hardmask-cmyk8-crop-transformed", "hardmask-cmyk8-crop-sample",
        "hardmask-cmyk8-shared-parent", "hardmask-cmyk8-nested-form", "hardmask-cmyk8-remove-precedence",
        "pattern-cell-touching", "pattern-cell-non-touching", "pattern-cell-boundary-contact",
        "pattern-cell-multiple-paints", "pattern-cell-cross-page",
        "stamp-ap-matching", "stamp-ap-nonmatching", "stamp-ap-boundary-contact", "stamp-ap-shared-across-pages",
        "group-image-matching", "group-image-nonmatching", "group-image-transformed", "group-image-shared-cross-page",
        "pattern-group-touching", "pattern-group-non-touching", "pattern-group-boundary-contact",
        "pattern-group-transformed-cell", "pattern-group-multiple-paints", "pattern-group-cross-page",
        "stamp-group-ap-matching", "stamp-group-ap-nonmatching", "stamp-group-ap-boundary-contact",
        "stamp-group-ap-shared-across-pages",
        "widget-ap-matching", "widget-ap-nonmatching", "widget-ap-boundary-contact",
        "widget-ap-shared-form", "widget-ap-shared-image",
        "checkbox-ap-off-state-image", "checkbox-ap-on-state-image", "checkbox-ap-inactive-state-image",
        "checkbox-ap-matching", "checkbox-ap-nonmatching", "checkbox-ap-boundary-contact",
        "checkbox-ap-blank-state-preserved", "checkbox-ap-shared-state-form", "checkbox-ap-shared-image",
        "widget-group-ap-matching", "widget-group-ap-nonmatching", "widget-group-ap-boundary-contact", "widget-group-ap-shared-across-pages",
        "group-softmask-matching", "group-softmask-nonmatching", "group-softmask-boundary-contact",
        "group-softmask-transformed", "group-softmask-shared-cross-page",
        "group-hardmask-matching", "group-hardmask-nonmatching", "group-hardmask-boundary-contact",
        "group-hardmask-transformed", "group-hardmask-shared-cross-page",
        "group-jpx-alpha-matching", "group-jpx-alpha-nonmatching", "group-jpx-alpha-boundary-contact",
        "group-jpx-alpha-transformed", "group-jpx-alpha-shared-cross-page",
        "square-ap-matching", "square-ap-nonmatching", "square-ap-boundary-contact", "square-ap-shared-across-pages"];
    internal static readonly string[] Controls = ["soft-mask", "form", "singular", "refuse-shared", "unremoved-image",
        "images-cap", "pixels-cap", "samples-cap", "dimension-cap", "row-cap", "image-bytes-cap", "decoded-cap", "rewritten-cap",
        "output-cap", "scratch-cap", "work-cap", "missing-factory", "nonempty-scratch", "invalid-region", "pre-cancel",
        "destination-prefix", "destination-dispose", "shared-soft-mask", "form-refuse-shared", "nested-form-refuse-shared", "shared-hard-mask", "hard-mask-sample",
        "softmask-remove-refuse-shared", "softmask-remove-shared-mask", "jpx-alpha-refuse-shared",
        "jpx-alpha-sample-refusal", "jpx-alpha-crop-refusal", "jpx-alpha-associated-refusal",
        "jpx-intrinsic-alpha-refuse-shared", "jpx-intrinsic-alpha-crop-refusal", "jpx-intrinsic-alpha-associated-refusal",
        "jpx-intrinsic-alpha-crop-divergent", "jpx-intrinsic-alpha-crop-refuse-shared",
        "jpx-intrinsic-alpha-crop-empty", "jpx-intrinsic-alpha-crop-uncertifiable",
        "jpx-gray-alpha-crop-divergent", "jpx-gray-alpha-crop-refuse-shared", "jpx-gray-alpha-associated-refusal", "jpx-gray-alpha-profile-refusal",
        "hardmask-gray8-independent-refusal", "hardmask-gray8-shared-mask-refusal", "hardmask-gray8-refuse-shared",
        "hardmask-gray8-crop-divergent", "hardmask-gray8-crop-empty", "hardmask-gray8-crop-uncertifiable",
        "hardmask-rgb8-independent-refusal", "hardmask-rgb8-shared-mask-refusal", "hardmask-rgb8-refuse-shared",
        "hardmask-rgb8-crop-divergent", "hardmask-rgb8-crop-empty", "hardmask-rgb8-crop-uncertifiable",
        "hardmask-cmyk8-independent-refusal", "hardmask-cmyk8-shared-mask-refusal", "hardmask-cmyk8-refuse-shared",
        "hardmask-cmyk8-crop-divergent", "hardmask-cmyk8-crop-empty", "hardmask-cmyk8-crop-uncertifiable",
        "pattern-cell-refuse-shared", "pattern-cell-direct-image-refusal",
        "pattern-cell-nested-content-refusal", "pattern-cell-ownership-refusal",
        "stamp-ap-refuse-shared", "stamp-ap-direct-image-refusal", "stamp-ap-rollover-refusal",
        "stamp-ap-down-refusal", "stamp-ap-state-dictionary-refusal", "stamp-ap-semantic-owner-refusal",
        "group-image-refuse-shared", "group-image-non-isolated", "group-image-knockout",
        "group-image-extra-content", "group-image-nested-owner", "group-image-appearance-owner",
        "group-image-pattern-owner", "group-image-masked-image",
        "pattern-group-refuse-shared", "pattern-group-direct-image-alias", "pattern-group-direct-group-alias",
        "pattern-group-extra-cell-content", "pattern-group-extra-group-content", "pattern-group-non-isolated",
        "pattern-group-knockout", "pattern-group-masked-image", "pattern-group-non-page-owner",
        "stamp-group-ap-refuse-shared", "stamp-group-ap-direct-image-alias", "stamp-group-ap-rollover-refusal",
        "stamp-group-ap-down-refusal", "stamp-group-ap-state-dictionary-refusal", "stamp-group-ap-semantic-owner-refusal",
        "stamp-group-ap-extra-content-refusal", "stamp-group-ap-non-isolated-refusal", "stamp-group-ap-knockout-refusal",
        "stamp-group-ap-masked-image-refusal", "stamp-group-ap-transform-refusal", "stamp-group-ap-rect-refusal",
        "stamp-group-ap-form-profile-refusal", "stamp-group-ap-group-profile-refusal",
        "widget-ap-refuse-shared", "widget-ap-state-map", "widget-ap-rollover", "widget-ap-down", "widget-ap-as",
        "widget-ap-value", "widget-ap-default-value", "widget-ap-hierarchy", "widget-ap-multiple-widgets",
        "widget-ap-need-appearances", "widget-ap-mk-icon", "widget-ap-action", "widget-ap-tagged-objr",
        "widget-ap-direct-image-alias", "widget-ap-other-resource-alias",
        "checkbox-ap-refuse-shared", "checkbox-ap-extra-state-key", "checkbox-ap-as-v-mismatch",
        "checkbox-ap-invalid-as", "checkbox-ap-invalid-v", "checkbox-ap-invalid-dv", "checkbox-ap-rollover",
        "checkbox-ap-down", "checkbox-ap-action", "checkbox-ap-need-appearances", "checkbox-ap-multiple-widgets",
        "checkbox-ap-tagged-objr", "checkbox-ap-direct-image-alias", "checkbox-ap-other-resource-alias",
        "widget-group-ap-refuse-shared", "widget-group-ap-masked-image", "widget-group-ap-rollover-refusal",
        "widget-group-ap-down-refusal", "widget-group-ap-as-refusal", "widget-group-ap-state-dictionary-refusal",
        "widget-group-ap-extra-content-refusal", "widget-group-ap-non-isolated-refusal", "widget-group-ap-knockout-refusal",
        "widget-group-ap-direct-image-alias", "widget-group-ap-need-appearances", "widget-group-ap-action",
        "widget-group-ap-tagged-objr", "widget-group-ap-transform-refusal", "widget-group-ap-rect-refusal",
        "group-softmask-refuse-shared", "group-softmask-independent-mask", "group-softmask-second-parent",
        "group-softmask-matte", "group-softmask-combined-mask", "group-softmask-non-page-group-owner",
        "group-softmask-pattern-owner", "group-softmask-mask-alias",
        "group-hardmask-refuse-shared", "group-hardmask-independent-mask", "group-hardmask-second-parent",
        "group-hardmask-soft-mask", "group-hardmask-matte", "group-hardmask-appearance-owner",
        "group-hardmask-pattern-owner", "group-hardmask-form-owner",
        "group-jpx-alpha-refuse-shared", "group-jpx-alpha-direct-image-alias", "group-jpx-alpha-associated",
        "group-jpx-alpha-soft-mask", "group-jpx-alpha-hard-mask", "group-jpx-alpha-matte",
        "group-jpx-alpha-bad-dimensions", "group-jpx-alpha-omitted-dimensions", "group-jpx-alpha-color-space",
        "group-jpx-alpha-filter", "group-jpx-alpha-nested-owner", "group-jpx-alpha-appearance-owner",
        "group-jpx-alpha-pattern-owner", "group-jpx-alpha-group-profile",
        "square-ap-refuse-shared", "square-ap-direct-image-alias", "square-ap-rollover", "square-ap-down",
        "square-ap-state", "square-ap-flags", "square-ap-contents", "square-ap-style",
        "square-ap-tagged-objr", "square-ap-extra-operators", "square-ap-group-owner",
        "square-ap-pattern-owner", "square-ap-other-appearance-owner", "square-ap-masked-image"];

    private static PdfRedactionOptions Options(string recipe, string? control, bool asynchronous,
        SignatureInventorySample.ScratchFactory scratch)
    {
        if (IsPatternGroupJourney(recipe) || IsPatternGroupControl(control))
        {
            PdfPageBox region = recipe == "pattern-group-non-touching" ? new(40, 40, 50, 50)
                : recipe == "pattern-group-boundary-contact" ? new(10, 10, 15, 15)
                : new(5, 5, 6, 6);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "pattern-group-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsGroupJourney(recipe) || IsGroupControl(control))
        {
            PdfPageBox region = recipe == "group-image-nonmatching" ? new(100, 100, 110, 110)
                : recipe == "group-image-transformed" ? new(30, 40, 70, 70)
                : new(10, 10, 30, 30);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "group-image-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsAppearanceJourney(recipe) || IsAppearanceControl(control))
        {
            PdfPageBox region = recipe == "stamp-ap-nonmatching" ? new(40, 40, 50, 50)
                : recipe == "stamp-ap-boundary-contact" ? new(0, 0, 10, 10)
                : new(15, 15, 20, 20);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "stamp-ap-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsAppearanceGroupJourney(recipe) || IsAppearanceGroupControl(control))
        {
            PdfPageBox region = recipe == "stamp-group-ap-nonmatching" ? new(40, 40, 50, 50)
                : recipe == "stamp-group-ap-boundary-contact" ? new(0, 0, 10, 10)
                : new(15, 15, 20, 20);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "stamp-group-ap-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsWidgetAppearanceJourney(recipe) || IsWidgetAppearanceControl(control))
        {
            PdfPageBox region = recipe == "widget-ap-nonmatching" ? new(40, 40, 50, 50)
                : recipe == "widget-ap-boundary-contact" ? new(0, 0, 10, 10)
                : new(15, 15, 20, 20);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "widget-ap-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsWidgetStateAppearanceJourney(recipe) || IsWidgetStateAppearanceControl(control))
        {
            PdfPageBox region = recipe == "checkbox-ap-nonmatching" ? new(40, 40, 50, 50)
                : recipe == "checkbox-ap-boundary-contact" ? new(0, 0, 10, 10)
                : new(15, 15, 20, 20);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "checkbox-ap-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsWidgetGroupAppearanceJourney(recipe) || IsWidgetGroupAppearanceControl(control))
        {
            PdfPageBox region = recipe == "widget-group-ap-nonmatching" ? new(40, 40, 50, 50)
                : recipe == "widget-group-ap-boundary-contact" ? new(0, 0, 10, 10)
                : new(15, 15, 20, 20);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "widget-group-ap-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsGroupSoftMaskJourney(recipe) || IsGroupSoftMaskControl(control))
        {
            PdfPageBox region = recipe == "group-softmask-nonmatching" ? new(100, 100, 110, 110)
                : recipe == "group-softmask-boundary-contact" ? new(0, 0, 10, 10)
                : recipe == "group-softmask-transformed" ? new(30, 40, 70, 70)
                : new(10, 10, 30, 30);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "group-softmask-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsGroupHardMaskJourney(recipe) || IsGroupHardMaskControl(control))
        {
            PdfPageBox region = recipe == "group-hardmask-nonmatching" ? new(100, 100, 110, 110)
                : recipe == "group-hardmask-boundary-contact" ? new(0, 0, 10, 10)
                : recipe == "group-hardmask-transformed" ? new(30, 40, 70, 70)
                : new(10, 10, 30, 30);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "group-hardmask-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsGroupIntrinsicAlphaJourney(recipe) || IsGroupIntrinsicAlphaControl(control))
        {
            PdfPageBox region = recipe == "group-jpx-alpha-nonmatching" ? new(100, 100, 110, 110)
                : recipe == "group-jpx-alpha-boundary-contact" ? new(0, 0, 10, 10)
                : recipe == "group-jpx-alpha-transformed" ? new(30, 40, 70, 70)
                : new(10, 10, 30, 30);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "group-jpx-alpha-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsSquareAppearanceJourney(recipe) || IsSquareAppearanceControl(control))
        {
            PdfPageBox region = recipe == "square-ap-nonmatching" ? new(100, 100, 110, 110)
                : recipe == "square-ap-boundary-contact" ? new(0, 0, 10, 10)
                : new(10, 10, 34, 34);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "square-ap-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = false, Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = asynchronous ? null : scratch, AsyncScratchFactory = asynchronous ? scratch : null,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        if (IsPatternJourney(recipe) || IsPatternControl(control))
        {
            PdfPageBox region = recipe == "pattern-cell-non-touching" ? new(40, 40, 50, 50)
                : recipe == "pattern-cell-boundary-contact" ? new(0, 0, 10, 10)
                : new(15, 15, 16, 16);
            return new PdfRedactionOptions
            {
                ImageRemovalRegions = [new(0, region)],
                SharedContentPolicy = control == "pattern-cell-refuse-shared"
                    ? PdfRedactionSharedContentPolicy.RefuseShared
                    : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
                LeaveOpen = recipe == "leave-open", Deadline = TimeSpan.FromSeconds(30),
                ScratchFactory = control == "missing-factory" || asynchronous ? null : scratch,
                AsyncScratchFactory = control == "missing-factory" || !asynchronous ? null : scratch,
                Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
                    MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
                    MaxDecodedBytes = 262144, MaxRewrittenBytes = 262144, MaxOutputBytes = 65536,
                    MaxScratchBytes = 65536, MaxAccountedStorageBytes = 33554432, MaxWork = 100000000,
                    MaxDiagnostics = 256, MaxImages = 64, MaxImagePixels = 1048576, MaxImageSamples = 4194304,
                    MaxImageDimension = 4096, MaxImageRowBytes = 16384, MaxImageEncodedBytes = 262144 }
            };
        }
        bool sampleReplacement=recipe.StartsWith("sample-",StringComparison.Ordinal)
            ||recipe.StartsWith("color-key-sample-",StringComparison.Ordinal)||recipe is "crop-sample" or "softmask-crop-sample" or "form-image-shared" or "form-inline-shared" or "nested-form-image-shared" or "nested-form-inline-shared"
            or "jpx-intrinsic-alpha-sample" or "jpx-intrinsic-alpha-form-shared" or "jpx-intrinsic-alpha-crop-sample"
            or "jpx-gray-alpha-sample" or "jpx-gray-alpha-form-shared" or "jpx-gray-alpha-crop-sample"
            ||IsHardMaskSampleRecipe(recipe);
        sampleReplacement |= control is "jpx-alpha-sample-refusal" or "jpx-intrinsic-alpha-refuse-shared";
        bool imageCrop=recipe.StartsWith("crop-",StringComparison.Ordinal)||recipe.StartsWith("softmask-crop",StringComparison.Ordinal)
            ||recipe.StartsWith("jpx-intrinsic-alpha-crop",StringComparison.Ordinal)||recipe.StartsWith("jpx-gray-alpha-crop",StringComparison.Ordinal)
            ||IsHardMaskCropRecipe(recipe)
            ||control is "shared-soft-mask" or "jpx-alpha-crop-refusal" or "jpx-intrinsic-alpha-crop-refusal"
                or "jpx-intrinsic-alpha-crop-divergent" or "jpx-intrinsic-alpha-crop-refuse-shared"
                or "jpx-intrinsic-alpha-crop-empty" or "jpx-intrinsic-alpha-crop-uncertifiable"
                or "jpx-gray-alpha-crop-divergent" or "jpx-gray-alpha-crop-refuse-shared"
                or "hardmask-gray8-crop-divergent" or "hardmask-gray8-crop-empty"
                or "hardmask-gray8-crop-uncertifiable" ||IsHardMaskControlCrop(control);
        sampleReplacement |= IsHardMaskControlRefuseShared(control);
        bool stencilErasure=recipe.StartsWith("stencil-erase-",StringComparison.Ordinal);
        return new() {
        ImageRemovalRegions = IsHardMaskRemovalPrecedenceRecipe(recipe) ? [new(0,new(10,10,40,40))]
            : sampleReplacement||stencilErasure||imageCrop||control is "unremoved-image" or "shared-soft-mask" or "hard-mask-sample" ? [] : [new(0, control == "invalid-region" ? new(10, 10, 10, 80)
            : recipe == "negative-origin" ? new(-100, -80, -20, 0)
            : recipe == "no-match" ? new(100, 70, 110, 80) : new(10, 10, 80, 80))],
        ImageSampleReplacementRegions = sampleReplacement||control=="hard-mask-sample" ? [new(0, recipe is "jpx-intrinsic-alpha-crop-sample" or "jpx-gray-alpha-crop-sample" || IsHardMaskCropSampleRecipe(recipe) ? new(70,60,80,70) : new(25,25,30,30))] : [],
        ImageStencilErasureRegions = stencilErasure ? [new(0,new(25,25,30,30))] : [],
        ImageCropRegions = !imageCrop ? [] : control switch {
            "jpx-intrinsic-alpha-crop-divergent" => [new(0,new(25,25,40,40)),new(0,new(40,40,55,55))],
            "jpx-intrinsic-alpha-crop-empty" => [new(0,new(220,160,230,170))],
            "jpx-intrinsic-alpha-crop-uncertifiable" => [new(0,new(55,45,100,95))],
            "jpx-gray-alpha-crop-divergent" => [new(0,new(25,25,40,40)),new(0,new(40,40,55,55))],
            "jpx-gray-alpha-crop-refuse-shared" => [new(0,new(30,30,50,50))],
            "hardmask-gray8-crop-divergent" => [new(0,new(25,25,40,40)),new(0,new(140,25,155,40))],
            "hardmask-gray8-crop-empty" => [new(0,new(220,160,230,170))],
            "hardmask-gray8-crop-uncertifiable" => [new(0,new(55,45,100,95))],
            "hardmask-rgb8-crop-divergent" or "hardmask-cmyk8-crop-divergent" => [new(0,new(25,25,40,40)),new(0,new(140,25,155,40))],
            "hardmask-rgb8-crop-empty" or "hardmask-cmyk8-crop-empty" => [new(0,new(220,160,230,170))],
            "hardmask-rgb8-crop-uncertifiable" or "hardmask-cmyk8-crop-uncertifiable" => [new(0,new(55,45,100,95))],
            _ => [new(0, recipe == "crop-shear" ? new(15,15,37.5,37.5)
                : recipe == "jpx-intrinsic-alpha-crop-form-shared" ? new(30,30,50,50)
                : recipe == "jpx-gray-alpha-crop-form-shared" ? new(30,30,50,50)
                : recipe.StartsWith("jpx-intrinsic-alpha-crop",StringComparison.Ordinal)||recipe.StartsWith("jpx-gray-alpha-crop",StringComparison.Ordinal)
                    ||IsHardMaskCropRecipe(recipe) ? new(55,45,100,95)
                : control == "jpx-intrinsic-alpha-crop-refuse-shared" ? new(30,30,50,50) : new(20,20,40,40))]
        },
        Regions = control == "unremoved-image" ? [new(0, new(10, 10, 80, 80))] : [],
        SharedContentPolicy = control is "refuse-shared" or "form-refuse-shared" or "nested-form-refuse-shared" or "softmask-remove-refuse-shared" or "jpx-alpha-refuse-shared" or "jpx-intrinsic-alpha-refuse-shared" or "jpx-intrinsic-alpha-crop-refuse-shared" or "jpx-gray-alpha-crop-refuse-shared" || IsHardMaskControlRefuseShared(control) ? PdfRedactionSharedContentPolicy.RefuseShared
            : PdfRedactionSharedContentPolicy.RemoveAllAffectedUses,
        LeaveOpen = recipe == "leave-open", Deadline = TimeSpan.FromSeconds(30),
        ScratchFactory = control == "missing-factory" || asynchronous ? null : scratch,
        AsyncScratchFactory = control == "missing-factory" || !asynchronous ? null : scratch,
        Limits = new() { MaxRequests = 4, MaxPages = 2, MaxProgramObjects = 64, MaxProgramInvocations = 128,
            MaxGraphEdges = 4096, MaxDepth = 16, MaxPaintUnits = 256, MaxPathSegments = 4096,
            MaxDecodedBytes = control == "decoded-cap" ? 1 : 262144,
            MaxRewrittenBytes = control == "rewritten-cap" ? 1 : 262144,
            MaxOutputBytes = control == "output-cap" ? 1 : 65536, MaxScratchBytes = control == "scratch-cap" ? 1 : 65536,
            MaxAccountedStorageBytes = 33554432, MaxWork = control == "work-cap" ? 1 : 100000000, MaxDiagnostics = 256,
            MaxImages = control == "images-cap" ? 1 : 64, MaxImagePixels = control == "pixels-cap" ? 1 : 1048576,
            MaxImageSamples = control == "samples-cap" ? 1 : 4194304, MaxImageDimension = control == "dimension-cap" ? 1 : 4096,
            MaxImageRowBytes = control == "row-cap" ? 1 : 16384, MaxImageEncodedBytes = control == "image-bytes-cap" ? 1 : 262144 }
        };
    }

    private static async Task<object> Inventory(PdfDocument source, bool asynchronous, CancellationToken token)
    {
        var pages = new List<object>();
        for (int page = 0; page < source.PageCount; page++) {
            var options = new PdfAssetExtractionOptions { Kinds = PdfAssetKinds.Image | PdfAssetKinds.Path,
                MaxAssets = 64, MaxOccurrences = 256, MaxPathSegments = 4096, MaxEncodedBytes = 262144, MaxDecodedBytes = 262144,
                MaxAccountedStorageBytes = 33554432, MaxWork = 20000000, Deadline = TimeSpan.FromSeconds(30) };
            var assets = asynchronous ? await source.GetPageAssetsAsync(page, options, token).ConfigureAwait(false)
                : source.GetPageAssets(page, options, token);
            var annotations = asynchronous ? await source.GetAnnotationsAsync(page, token).ConfigureAwait(false)
                : source.GetAnnotations(page, token);
            var annotationInventory = new { annotations.PageIndex, items = annotations.Items.Select(item => new {
                item.Index, kind = item.GetType().Name, item.Rectangle, item.Flags,
                normalAppearance = item.Appearance.HasNormal, rolloverAppearance = item.Appearance.HasRollover,
                downAppearance = item.Appearance.HasDown, normalIsStateDictionary = item.Appearance.NormalIsStateDictionary
            }).ToArray() };
            pages.Add(new { page, geometry = source.GetPageInfo(page, token), assets, annotations = annotationInventory });
        }
        return pages.ToArray();
    }
    private static async Task<object> Reopen(byte[] bytes, bool asynchronous, CancellationToken token)
    {
        var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false); PdfDocument? document = null; Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, RedactionSample.OpenOptions(scratch, true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, RedactionSample.OpenOptions(scratch, false), token);
            return await Inventory(document, asynchronous, token).ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
        finally { await RedactionSample.Close(document, input, scratch, asynchronous, primary).ConfigureAwait(false); }
    }

    internal static async Task<SignatureMultipleSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] bytes = Source(recipe); var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false); PdfDocument? source = null; Exception? primary = null;
        RedactionSample.Attempt? first = null, second = null; bool returned = false;
        try {
            source = asynchronous ? await PdfDocument.OpenAsync(input, RedactionSample.OpenOptions(scratch, true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, RedactionSample.OpenOptions(scratch, false), token);
            var before = await Inventory(source, asynchronous, token).ConfigureAwait(false);
            first = await RedactionSample.Remove(source, recipe, null, asynchronous, new(), token,
                grant => Options(recipe, null, asynchronous, grant)).ConfigureAwait(false);
            second = await RedactionSample.Remove(source, recipe, null, asynchronous, new(), token,
                grant => Options(recipe, null, asynchronous, grant)).ConfigureAwait(false);
            var unchanged = await Inventory(source, asynchronous, token).ConfigureAwait(false);
            var firstInventory = await Reopen(first.Bytes, asynchronous, token).ConfigureAwait(false);
            var secondInventory = await Reopen(second.Bytes, asynchronous, token).ConfigureAwait(false);
            await RedactionSample.Close(source, input, scratch, asynchronous, null).ConfigureAwait(false); source = null;
            var result = new SignatureMultipleSample.Result(first.Bytes, new { status = Status, recipe, asynchronous, before,
                first = new { first.Report, imageRemovals = recipe.StartsWith("jpx-alpha-",StringComparison.Ordinal) ? first.Report.Images : null,
                    imageSamples = IsIntrinsicAlphaRecipe(recipe) ? first.Report.ImageSamples : null,
                    intrinsicAlpha = IsIntrinsicAlphaRecipe(recipe) ? first.Report.ImageIntrinsicAlpha : null,
                    hardMaskRewrites = IsHardMaskRewriteRecipe(recipe) ? first.Report.ImageHardMaskRewrites : null,
                    patternUses = IsPatternJourney(recipe) ? first.Report.ImagePatternUses : null,
                    appearanceUses = IsAppearanceJourney(recipe) ? first.Report.ImageAppearanceUses : null,
                    groupUses = IsGroupJourney(recipe) ? first.Report.ImageGroupUses : null,
                    groupSoftMaskUses = IsGroupSoftMaskJourney(recipe) ? first.Report.ImageGroupSoftMaskUses : null,
                    groupHardMaskUses = IsGroupHardMaskJourney(recipe) ? first.Report.ImageGroupHardMaskUses : null,
                    groupIntrinsicAlphaUses = IsGroupIntrinsicAlphaJourney(recipe) ? first.Report.ImageGroupIntrinsicAlphaUses : null,
                    patternGroupUses = IsPatternGroupJourney(recipe) ? first.Report.ImagePatternGroupUses : null,
                    appearanceGroupUses = IsAppearanceGroupJourney(recipe) ? first.Report.ImageAppearanceGroupUses : null,
                    widgetAppearanceUses = IsWidgetAppearanceJourney(recipe) ? first.Report.ImageWidgetAppearanceUses : null,
                    widgetStateAppearanceUses = IsWidgetStateAppearanceJourney(recipe) ? first.Report.ImageWidgetStateAppearanceUses : null,
                    widgetGroupAppearanceUses = IsWidgetGroupAppearanceJourney(recipe) ? first.Report.ImageWidgetGroupAppearanceUses : null,
                    squareAppearanceUses = IsSquareAppearanceJourney(recipe) ? first.Report.ImageSquareAppearanceUses : null,
                    crop = recipe.StartsWith("crop-",StringComparison.Ordinal)||recipe.StartsWith("softmask-crop",StringComparison.Ordinal)||IsIntrinsicAlphaCropRecipe(recipe)||IsHardMaskCropRecipe(recipe) ? first.Report.ImageCrops : null,
                    softMasks = recipe.StartsWith("softmask-crop",StringComparison.Ordinal) ? first.Report.ImageSoftMasks : null,
                    hardMasks = recipe == "hardmask-remove" || IsHardMaskRemovalPrecedenceRecipe(recipe) ? first.Report.ImageHardMasks : null,
                    softMaskRemovals = recipe.StartsWith("softmask-remove",StringComparison.Ordinal) ? first.Report.ImageSoftMaskRemovals : null,
                    formUses = IsFormRecipe(recipe) ? first.Report.ImageFormUses : null,
                    first.Ownership, bytes = first.Bytes.Length, inventory = firstInventory },
                second = new { second.Report, imageRemovals = recipe.StartsWith("jpx-alpha-",StringComparison.Ordinal) ? second.Report.Images : null,
                    imageSamples = IsIntrinsicAlphaRecipe(recipe) ? second.Report.ImageSamples : null,
                    intrinsicAlpha = IsIntrinsicAlphaRecipe(recipe) ? second.Report.ImageIntrinsicAlpha : null,
                    hardMaskRewrites = IsHardMaskRewriteRecipe(recipe) ? second.Report.ImageHardMaskRewrites : null,
                    patternUses = IsPatternJourney(recipe) ? second.Report.ImagePatternUses : null,
                    appearanceUses = IsAppearanceJourney(recipe) ? second.Report.ImageAppearanceUses : null,
                    groupUses = IsGroupJourney(recipe) ? second.Report.ImageGroupUses : null,
                    groupSoftMaskUses = IsGroupSoftMaskJourney(recipe) ? second.Report.ImageGroupSoftMaskUses : null,
                    groupHardMaskUses = IsGroupHardMaskJourney(recipe) ? second.Report.ImageGroupHardMaskUses : null,
                    groupIntrinsicAlphaUses = IsGroupIntrinsicAlphaJourney(recipe) ? second.Report.ImageGroupIntrinsicAlphaUses : null,
                    patternGroupUses = IsPatternGroupJourney(recipe) ? second.Report.ImagePatternGroupUses : null,
                    appearanceGroupUses = IsAppearanceGroupJourney(recipe) ? second.Report.ImageAppearanceGroupUses : null,
                    widgetAppearanceUses = IsWidgetAppearanceJourney(recipe) ? second.Report.ImageWidgetAppearanceUses : null,
                    widgetStateAppearanceUses = IsWidgetStateAppearanceJourney(recipe) ? second.Report.ImageWidgetStateAppearanceUses : null,
                    widgetGroupAppearanceUses = IsWidgetGroupAppearanceJourney(recipe) ? second.Report.ImageWidgetGroupAppearanceUses : null,
                    squareAppearanceUses = IsSquareAppearanceJourney(recipe) ? second.Report.ImageSquareAppearanceUses : null,
                    crop = recipe.StartsWith("crop-",StringComparison.Ordinal)||recipe.StartsWith("softmask-crop",StringComparison.Ordinal)||IsIntrinsicAlphaCropRecipe(recipe)||IsHardMaskCropRecipe(recipe) ? second.Report.ImageCrops : null,
                    softMasks = recipe.StartsWith("softmask-crop",StringComparison.Ordinal) ? second.Report.ImageSoftMasks : null,
                    hardMasks = recipe == "hardmask-remove" || IsHardMaskRemovalPrecedenceRecipe(recipe) ? second.Report.ImageHardMasks : null,
                    softMaskRemovals = recipe.StartsWith("softmask-remove",StringComparison.Ordinal) ? second.Report.ImageSoftMaskRemovals : null,
                    formUses = IsFormRecipe(recipe) ? second.Report.ImageFormUses : null,
                    second.Ownership, bytes = second.Bytes.Length, inventory = secondInventory },
                unchangedSource = unchanged, sourceClosed = input.Closed, input.SyncReads, input.AsyncReads, input.AsyncDisposed,
                sourceScratch = scratch.Facts(), remainingPatternGeometry = IsPatternJourney(recipe)
                    ? new { basis = "fixed authored profile", patternType = 1, paintType = 1, tilingType = 1, bbox = new[] { 0, 0, 1, 1 }, xStep = 1, yStep = 1, matrix = new[] { 1, 0, 0, 1, 0, 0 }, cellImage = first.Report.ImagePatternUses is null ? "retained: no selected use" : "removed; pattern geometry retained" }
                    : null,
                appearanceProfile = IsAppearanceJourney(recipe)
                    ? new { subtype = "Stamp", formBBox = new[] { 0, 0, 24, 24 }, annotationRectangle = new[] { 10, 10, 34, 34 }, normalAppearanceRetained = true, emptyNormalAppearanceResources = first.Report.ImageAppearanceUses?.EmptyNormalAppearanceResources ?? 0 }
                    : null,
                groupProfile = IsGroupJourney(recipe)
                    ? new { groupType = "Transparency", isolated = true, knockout = false, blendingColorSpace = "DeviceRGB", bbox = new[] { 0, 0, 20, 20 }, soleImagePaint = true, rewrittenGroupCount = first.Report.ImageGroupUses?.RewrittenGroups ?? 0, groupSemanticsRetained = true, imageRemovalApplied = first.Report.ImageGroupUses is not null }
                    : null,
                patternGroupProfile = IsPatternGroupJourney(recipe)
                    ? new { patternType = 1, paintType = 1, tilingType = 1, patternBBox = new[] { 0, 0, 1, 1 }, xStep = 1, yStep = 1, patternMatrix = new[] { 1, 0, 0, 1, 0, 0 }, groupBBox = new[] { 0, 0, 1, 1 }, groupMatrix = recipe == "pattern-group-transformed-cell" ? new[] { 0, 1, -1, 0, 1, 0 } : new[] { 1, 0, 0, 1, 0, 0 }, isolated = true, knockout = false, blendingColorSpace = "DeviceRGB", rewrittenGroups = first.Report.ImagePatternGroupUses?.RewrittenGroups ?? 0, groupAndPatternGeometryRetained = true }
                    : null,
                appearanceGroupProfile = IsAppearanceGroupJourney(recipe)
                    ? new { subtype = "Stamp", formIsTransparencyGroup = true, formBBox = new[] { 0, 0, 24, 24 },
                        annotationRectangle = new[] { 10, 10, 34, 34 }, groupIsolated = true, groupKnockout = false,
                        blendingColorSpace = "DeviceRGB", normalAppearanceRetained = true,
                        emptyGroupResources = first.Report.ImageAppearanceGroupUses?.Units.Sum(unit => unit.EmptyNormalAppearanceResources) ?? 0 }
                    : null,
                widgetAppearanceProfile = IsWidgetAppearanceJourney(recipe)
                    ? new { fieldType = "Btn", pushbutton = true, terminal = true, mergedFieldWidgetIdentity = true,
                        widgetRect = new[] { 10, 10, 34, 34 }, formBBox = new[] { 0, 0, 24, 24 },
                        normalAppearanceOnly = true, fieldValuesAndFlagsUnchanged = true,
                        selectedWidgets = first.Report.ImageWidgetAppearanceUses?.SelectedWidgets ?? 0,
                        propagatedWidgets = first.Report.ImageWidgetAppearanceUses?.PropagatedWidgets ?? 0,
                        collateralWidgets = first.Report.ImageWidgetAppearanceUses?.CollateralWidgets ?? 0,
                        rewrittenFormResources = first.Report.ImageWidgetAppearanceUses?.RewrittenFormResources ?? 0,
                        emptyNormalAppearances = first.Report.ImageWidgetAppearanceUses?.EmptyNormalAppearances ?? 0 }
                    : null,
                checkboxStateAppearanceProfile = IsWidgetStateAppearanceJourney(recipe)
                    ? new { fieldType = "Btn", checkboxButtonFlags = 0, terminal = true, mergedFieldWidgetIdentity = true,
                        widgetRect = new[] { 10, 10, 34, 34 }, formBBox = new[] { 0, 0, 24, 24 },
                        coversInactiveImageState = recipe is "checkbox-ap-inactive-state-image" or "checkbox-ap-matching"
                            or "checkbox-ap-nonmatching" or "checkbox-ap-boundary-contact" or "checkbox-ap-shared-state-form" or "checkbox-ap-shared-image",
                        blankStatePreserved = recipe == "checkbox-ap-blank-state-preserved",
                        valuesAndAppearanceStatePreserved = true,
                        removedImageResources = first.Report.ImageWidgetStateAppearanceUses?.RemovedImageResources ?? 0,
                        selectedWidgets = first.Report.ImageWidgetStateAppearanceUses?.SelectedWidgets ?? 0,
                        propagatedWidgets = first.Report.ImageWidgetStateAppearanceUses?.PropagatedWidgets ?? 0,
                        collateralWidgets = first.Report.ImageWidgetStateAppearanceUses?.CollateralWidgets ?? 0,
                        imageBearingStateForms = first.Report.ImageWidgetStateAppearanceUses?.ImageBearingStateForms ?? 0,
                        affectedPages = first.Report.ImageWidgetStateAppearanceUses?.AffectedPages,
                        collateralPages = first.Report.ImageWidgetStateAppearanceUses?.CollateralPages,
                        units = first.Report.ImageWidgetStateAppearanceUses?.Units.Select(unit => new {
                            unit.ImageIdentity, unit.ImageGeneration, unit.SelectedWidgets, unit.PropagatedWidgets,
                            unit.CollateralWidgets, unit.ImageBearingStateFormCount,
                            stateForms = unit.StateForms.Select(form => new { form.FormIdentity, form.FormGeneration }).ToArray(),
                            unit.AffectedPages, unit.CollateralPages
                        }).ToArray() }
                    : null,
                widgetGroupAppearanceProfile = IsWidgetGroupAppearanceJourney(recipe)
                    ? new { fieldType = "Btn", pushbutton = true, terminal = true, mergedFieldWidgetIdentity = true,
                        widgetRect = new[] { 10, 10, 34, 34 }, groupBBox = new[] { 0, 0, 24, 24 },
                        isolated = true, knockout = false, blendingColorSpace = "DeviceRGB", imageProfile = "unmasked DeviceRGB8",
                        normalAppearanceRetained = true, fieldSemanticsUnchanged = true,
                        removedImageResources = first.Report.ImageWidgetGroupAppearanceUses?.RemovedImageResources ?? 0,
                        rewrittenGroups = first.Report.ImageWidgetGroupAppearanceUses?.RewrittenGroups ?? 0,
                        selectedWidgets = first.Report.ImageWidgetGroupAppearanceUses?.SelectedWidgets ?? 0,
                        propagatedWidgets = first.Report.ImageWidgetGroupAppearanceUses?.PropagatedWidgets ?? 0,
                        collateralWidgets = first.Report.ImageWidgetGroupAppearanceUses?.CollateralWidgets ?? 0,
                        affectedPages = first.Report.ImageWidgetGroupAppearanceUses?.AffectedPages,
                        collateralPages = first.Report.ImageWidgetGroupAppearanceUses?.CollateralPages,
                        units = first.Report.ImageWidgetGroupAppearanceUses?.Units.Select(unit => new {
                            unit.GroupIdentity, unit.GroupGeneration, unit.ImageIdentity, unit.ImageGeneration,
                            unit.RewrittenGroups, unit.SelectedWidgets, unit.PropagatedWidgets, unit.CollateralWidgets,
                            unit.AffectedPages, unit.CollateralPages
                        }).ToArray() }
                    : null,
                squareAppearanceProfile = IsSquareAppearanceJourney(recipe)
                    ? new { subtype = "Square", rectangle = new[] { 10, 10, 34, 34 }, normalAppearanceOnly = true,
                        formBBox = new[] { 0, 0, 24, 24 }, imageProfile = "unmasked DeviceRGB8 identity-Decode, Interpolate false",
                        removedImageResources = first.Report.ImageSquareAppearanceUses?.RemovedImageResources ?? 0,
                        rewrittenFormResources = first.Report.ImageSquareAppearanceUses?.RewrittenFormResources ?? 0,
                        emptyNormalAppearanceResources = first.Report.ImageSquareAppearanceUses?.EmptyNormalAppearanceResources ?? 0,
                        selectedSquares = first.Report.ImageSquareAppearanceUses?.SelectedSquares ?? 0,
                        propagatedSquares = first.Report.ImageSquareAppearanceUses?.PropagatedSquares ?? 0,
                        collateralSquares = first.Report.ImageSquareAppearanceUses?.CollateralSquares ?? 0,
                        affectedPages = first.Report.ImageSquareAppearanceUses?.AffectedPages,
                        collateralPages = first.Report.ImageSquareAppearanceUses?.CollateralPages,
                        units = first.Report.ImageSquareAppearanceUses?.Units.Select(unit => new {
                            unit.ImageIdentity, unit.ImageGeneration, unit.FormIdentity, unit.FormGeneration,
                            selectedSquares = unit.SelectedSquareCount, propagatedSquares = unit.PropagatedSquareCount,
                            collateralSquares = unit.CollateralSquareCount,
                            unit.EmptyNormalAppearanceResources, unit.AffectedPages, unit.CollateralPages,
                            owners = unit.Owners.Select(owner => new { owner.AnnotationIdentity, owner.AnnotationGeneration,
                                owner.PageIndex, owner.Selected, owner.Collateral }).ToArray()
                        }).ToArray() }
                    : null,
                groupSoftMaskProfile = IsGroupSoftMaskJourney(recipe)
                    ? new { groupBBox = new[] { 0, 0, 20, 20 }, isolated = true, knockout = false,
                        blendingColorSpace = "DeviceRGB", parentImageProfile = "DeviceRGB8", maskProfile = "DeviceGray8",
                        sameGrid = true, decodedSamplesInspected = false, emptyGroupRetainsMetadata = true,
                        removedParentResources = first.Report.ImageGroupSoftMaskUses?.RemovedParentResources ?? 0,
                        removedMaskResources = first.Report.ImageGroupSoftMaskUses?.RemovedMaskResources ?? 0,
                        rewrittenGroups = first.Report.ImageGroupSoftMaskUses?.RewrittenGroups ?? 0,
                        affectedInvocations = first.Report.ImageGroupSoftMaskUses?.AffectedInvocations ?? 0,
                        collateralInvocations = first.Report.ImageGroupSoftMaskUses?.CollateralInvocations ?? 0,
                        affectedPages = first.Report.ImageGroupSoftMaskUses?.AffectedPages,
                        collateralPages = first.Report.ImageGroupSoftMaskUses?.CollateralPages,
                        units = first.Report.ImageGroupSoftMaskUses?.Units.Select(unit => new {
                            unit.ParentImageIdentity, unit.ParentImageGeneration, unit.MaskIdentity, unit.MaskGeneration,
                            unit.GroupIdentity, unit.GroupGeneration, unit.RewrittenGroups, unit.AffectedInvocations,
                            unit.CollateralInvocations, unit.AffectedPages, unit.CollateralPages
                        }).ToArray() }
                    : null,
                groupHardMaskProfile = IsGroupHardMaskJourney(recipe)
                    ? new { groupBBox = new[] { 0, 0, 20, 20 }, isolated = true, knockout = false,
                        blendingColorSpace = "DeviceRGB", parentImageProfile = "DeviceRGB8", maskProfile = "one-bit ImageMask",
                        sameGrid = true, maskSamplesInspected = false, emptyGroupRetainsMetadata = true,
                        removedParentResources = first.Report.ImageGroupHardMaskUses?.RemovedParentResources ?? 0,
                        removedMaskResources = first.Report.ImageGroupHardMaskUses?.RemovedMaskResources ?? 0,
                        rewrittenGroups = first.Report.ImageGroupHardMaskUses?.RewrittenGroups ?? 0,
                        affectedInvocations = first.Report.ImageGroupHardMaskUses?.AffectedInvocations ?? 0,
                        collateralInvocations = first.Report.ImageGroupHardMaskUses?.CollateralInvocations ?? 0,
                        affectedPages = first.Report.ImageGroupHardMaskUses?.AffectedPages,
                        collateralPages = first.Report.ImageGroupHardMaskUses?.CollateralPages,
                        units = first.Report.ImageGroupHardMaskUses?.Units.Select(unit => new {
                            unit.ParentImageIdentity, unit.ParentImageGeneration, unit.MaskIdentity, unit.MaskGeneration,
                            unit.GroupIdentity, unit.GroupGeneration, unit.RewrittenGroups, unit.AffectedInvocations,
                            unit.CollateralInvocations, unit.AffectedPages, unit.CollateralPages
                        }).ToArray() }
                    : null,
                groupIntrinsicAlphaProfile = IsGroupIntrinsicAlphaJourney(recipe)
                    ? new { groupBBox = new[] { 0, 0, 20, 20 }, isolated = true, knockout = false,
                        blendingColorSpace = "DeviceRGB", imageProfile = "JPXDecode DeviceRGB SMaskInData 1",
                        explicitDimensions = true, codestreamInspected = false, emptyGroupRetainsMetadata = true,
                        removedImageResources = first.Report.ImageGroupIntrinsicAlphaUses?.RemovedImageResources ?? 0,
                        rewrittenGroups = first.Report.ImageGroupIntrinsicAlphaUses?.RewrittenGroups ?? 0,
                        affectedInvocations = first.Report.ImageGroupIntrinsicAlphaUses?.AffectedInvocations ?? 0,
                        collateralInvocations = first.Report.ImageGroupIntrinsicAlphaUses?.CollateralInvocations ?? 0,
                        affectedPages = first.Report.ImageGroupIntrinsicAlphaUses?.AffectedPages,
                        collateralPages = first.Report.ImageGroupIntrinsicAlphaUses?.CollateralPages,
                        units = first.Report.ImageGroupIntrinsicAlphaUses?.Units.Select(unit => new {
                            unit.ImageIdentity, unit.ImageGeneration, unit.GroupIdentity, unit.GroupGeneration,
                            unit.RewrittenGroups, unit.AffectedInvocations, unit.CollateralInvocations,
                            unit.AffectedPages, unit.CollateralPages
                        }).ToArray() }
                    : null,
                patternGroupGeometry = IsPatternGroupJourney(recipe)
                    ? new { patternBBox = new[] { 0, 0, 1, 1 }, xStep = 1, yStep = 1, patternMatrix = new[] { 1, 0, 0, 1, 0, 0 }, groupBBox = new[] { 0, 0, 1, 1 }, groupMatrix = recipe == "pattern-group-transformed-cell" ? new[] { 0, 1, -1, 0, 1, 0 } : new[] { 1, 0, 0, 1, 0, 0 }, groupDoRetained = true, imageDoRemoved = first.Report.ImagePatternGroupUses is not null }
                    : null,
                interpretation = IsPatternGroupJourney(recipe)
                    ? "The fixed synthetic PDF uses the exact I64-03X colored 1x1 tiling pattern with an explicit indirect resource dictionary and one direct transparency-group Form in its cell. The group is isolated, non-knockout DeviceRGB with BBox [0 0 1 1] and contains exactly one unmasked DeviceRGB8 image. The transformed journey uses a 90-degree group placement matrix that maps the complete unit square onto the complete group BBox; other journeys retain the identity group placement. The pattern dictionary and fill rectangle retain their exact geometry. Touching, non-touching and boundary-contact requests select actual pattern fill operations without expanding tiles. Multiple and cross-page pattern paints share one physical group/image rewrite under RemoveAllAffectedUses, with unselected paints reported as collateral; RefuseShared refuses before output. ImagePatternGroupUses reports physical identities, rewritten group count, affected/collateral paint-operation counts and pages. The empty group and the pattern cell's group Do remain. Reopened inventories and reports are observations, not tile-count, pixel, visual, security, interoperability, or release proof."
                    : IsAppearanceGroupJourney(recipe)
                    ? "The fixed generated PDF uses one untagged page-owned Stamp with direct /AP /N to an explicitly resourced Form that is itself an isolated, non-knockout DeviceRGB transparency group. Its [0 0 24 24] BBox matches the 24-by-24 annotation Rect, omitted Matrix maps by translation, and balanced q/24 0 0 24 0 0 cm/Do/Q content paints one unmasked DeviceRGB8 image. Matching, nonmatching and closed-boundary selection are shown. Shared AP Forms propagate one physical empty-group rewrite across page annotations under RemoveAllAffectedUses; RefuseShared refuses before output. ImageAppearanceGroupUses and independently reopened image inventories expose bounded identities, annotation owners/pages, rewrite count and empty appearance resources. The annotation, AP reference, group semantics and BBox remain. These are report and inventory observations, not pixel, visual, security, interoperability or release proof."
                    : IsWidgetAppearanceJourney(recipe)
                    ? "The fixed generated PDF uses one untagged root terminal pushbutton whose single indirect dictionary is both the AcroForm field and the page Widget. It has one direct /AP /N Form, exact Rect-to-BBox translation mapping and one unmasked DeviceRGB8 image paint. Matching, nonmatching and closed-boundary selection are fixed. Shared widgets using one Form and distinct Forms using one image propagate under RemoveAllAffectedUses; RefuseShared refuses a selected owner that would alter a shared appearance. ImageWidgetAppearanceUses and independently reopened inventories expose object identities, selected/propagated/collateral Widget counts and pages, rewritten Form count and empty normal appearance count. Field-tree and page-array membership, Widget/AP references, field semantics and a blank normal appearance remain. No field names, values, pixels or stream bytes are exposed. These are observations, not visual, pixel, security, interoperability or release proof."
                    : IsWidgetStateAppearanceJourney(recipe)
                    ? "The fixed generated PDF uses one untagged root terminal checkbox whose merged indirect dictionary is both the AcroForm field and its single page Widget. Its normal appearance is a two-key state map with direct Forms: one or both image-bearing Forms contain only an unmasked DeviceRGB8 image, while the blank-state journey uses an explicit empty Form for the other state. AS and V are aligned, the Widget Rect exactly maps to each 24-by-24 Form by translation, and only explicit checkbox state values are used. Matching, nonmatching and closed-boundary requests cover both states; selecting an image-bearing state rewrites every image-bearing state Form for that image, even when it is inactive, while an empty state Form remains empty. Shared state Forms and shared images propagate across eligible Widgets under RemoveAllAffectedUses; RefuseShared refuses before output. ImageWidgetStateAppearanceUses and independently reopened inventories expose physical image/Form identities, removed resources, image-bearing Forms, selected/propagated/collateral Widget counts and pages, without field names/values or state names. Field values, appearance state, keys, Widget, and AP state map remain. Refusals cover unsupported state maps, mismatched state, actions, hierarchy, tagging and aliases; malformed out-of-domain state values retain PDF-041 handling. Reports and inventories are observations, not pixel, visual, security, interoperability or release proof."
                    : IsWidgetGroupAppearanceJourney(recipe)
                    ? "The fixed generated PDF uses an untagged root terminal pushbutton whose merged indirect field/Widget dictionary is its one AcroForm root and one page annotation. Its direct normal appearance Form is an isolated, non-knockout DeviceRGB transparency group with explicit resources, a 24-by-24 BBox matching the Widget Rect, and exactly one unmasked DeviceRGB8 image as the sole q/cm/Do/Q paint. Matching, nonmatching and closed-boundary regions are fixed; the transform and Rect-mismatch controls refuse. Shared Widget AP Forms propagate one empty group rewrite across pages under RemoveAllAffectedUses, while RefuseShared refuses before output. ImageWidgetGroupAppearanceUses and independently reopened inventories report detached Widget/AP/group/image facts and collateral pages. The field, Widget, page slot and AP reference remain with an empty isolated group preserving its BBox and Group metadata. Mask, alternate/state AP, group content, isolation/knockout, aliases, NeedAppearances, actions and tagged/OBJR ownership have bounded refusals. Reports/inventories omit field data and samples; they are observations, not pixel, visual, security, interoperability or release proof."
                    : IsSquareAppearanceJourney(recipe)
                    ? "The fixed generated PDF uses one untagged page-owned Square annotation with a sole direct /AP /N Form. Its axis-aligned 24-by-24 Rect matches the Form BBox; the explicit-resource Form contains exactly balanced q, complete-box image placement, one image Do, and Q. The image is unmasked DeviceRGB8 with identity Decode and Interpolate false. Matching, nonmatching and closed-boundary contact are fixed. A shared AP Form propagates to every eligible Square under RemoveAllAffectedUses; RefuseShared refuses before output. ImageSquareAppearanceUses and independently reopened inventories expose only image/Form and annotation identities, selected/propagated/collateral Square counts, rewritten/empty AP resources, and affected/collateral pages. The Square, page annotation slot and /AP /N reference remain, with an empty appearance. Rollover/down/state entries, nonzero flags, Contents, style keys, tagged/OBJR ownership, extra operators, group/Pattern/other AP owners, direct aliases and masked images have bounded refusals. No annotation text, pixels or source bytes are returned. Reports and inventories are observations, not visual, pixel, security, interoperability or release proof."
                    : IsGroupSoftMaskJourney(recipe)
                    ? "The fixed synthetic PDF uses a direct page-rooted isolated, non-knockout DeviceRGB group with an explicit same-grid DeviceRGB8 parent and DeviceGray8 soft mask. The group has a 20-by-20 BBox and paints only the parent image using a complete-box matrix. Matching, nonmatching, closed-boundary and transformed page-space requests are fixed. Shared direct group uses propagate removal of the parent and exclusive mask under RemoveAllAffectedUses; RefuseShared refuses before output. ImageGroupSoftMaskUses and independently reopened inventories expose parent/mask/group facts and affected/collateral pages. The group invocation, BBox and transparency semantics remain; its only paint and both image resources are removed. Mask samples are not decoded. Independent mask painting, a second parent, mask aliases, Matte/combined masks, and Form/Pattern group owners refuse with bounded reasons. Reports and inventories are observations, not pixel, visual, security, interoperability or release proof."
                    : IsGroupHardMaskJourney(recipe)
                    ? "The fixed synthetic PDF uses a direct page-rooted isolated, non-knockout DeviceRGB group with explicit same-grid DeviceRGB8 parent and one-bit ImageMask resources. The group has a 20-by-20 BBox and paints only the parent using a complete-box matrix. Matching, nonmatching, closed-boundary and transformed page-space requests are fixed. Shared direct group uses propagate retirement of the parent and exclusive mask under RemoveAllAffectedUses; RefuseShared refuses before output. ImageGroupHardMaskUses and independently reopened inventories expose parent/mask/group identities, rewritten groups, actual affected/collateral invocations and pages. The group invocation, BBox and transparency metadata remain; its only paint and both image resources are removed. Admission is metadata-only and does not decode mask samples. Independent mask painting and a second parent refuse for mask ownership; soft-mask/Matte combinations and appearance/pattern/Form owners refuse with bounded reasons. These observations are not pixel, visual, security, interoperability or release proof."
                    : IsGroupIntrinsicAlphaJourney(recipe)
                    ? "The fixed synthetic PDF uses the 03R explicit DeviceRGB JPXDecode /SMaskInData 1 image as the sole paint in a direct page-rooted isolated, non-knockout DeviceRGB transparency group. The group has explicit resources, a positive 20-by-20 BBox and a complete-box image matrix. Matching, nonmatching, closed-boundary and transformed page selection are fixed; cross-page direct uses propagate under RemoveAllAffectedUses while RefuseShared refuses before output. The whole parent JPX stream, including intrinsic alpha, and its group paint binding are removed; the empty group and page invocation remain. Admission uses dictionary metadata only and does not decode the codestream or infer component/alpha facts. Controls cover a direct alias, associated alpha, external masks/Matte, unsupported dimensions/color/filter, non-page/nested owners and group profile. Reopened image/group inventories and detached report facts are observations, not pixel, visual, security, interoperability or release proof."
                    : IsGroupJourney(recipe)
                    ? "The fixed synthetic PDF uses one unmasked DeviceRGB8 image as the sole paint in a direct page-rooted transparency-group Form. The group is isolated, non-knockout, DeviceRGB, explicitly resourced and has a 20 by 20 BBox; its balanced q/cm/Do/Q content maps the image unit square to that complete box. Matching and transformed page-space regions select; a nonmatching region leaves resources unchanged. The detached ImageGroupUses report gives source group/image identities, rewritten group count, actual affected/collateral direct invocations and pages. Shared uses propagate under RemoveAllAffectedUses; the empty group and its transparency semantics remain. Inventories and reports are observations, not pixel, visual, security, interoperability, or release proof."
                    : IsAppearanceJourney(recipe)
                    ? "The fixed synthetic PDF uses one untagged page-owned Stamp annotation with a direct /AP /N Form reference. Its 24 by 24 Form maps to the 24 by 24 annotation Rect by translation only and contains exactly one DeviceRGB8 identity-Decode image paint. ImageAppearanceUses reports the physical image/Form identities, selected, propagated and collateral annotation counts and pages, and the fresh empty normal-appearance resource count. The annotation and /AP /N reference remain; the Form is blank so viewers do not need to synthesize fallback artwork. Matching and closed-boundary contact select; a nonmatching region leaves resources unchanged. These inventories and detached facts are observations, not visual or pixel checks or security, interoperability, or release proof."
                    : IsPatternJourney(recipe)
                    ? "This fixed generated source uses a DeviceRGB8 identity-Decode image as the sole paint in an explicit-resource colored 1x1 tiling cell. Region selection tests the pattern paint rectangle without enumerating visual repetitions. ImagePatternUses reports the physical image/pattern identities, rewritten pattern resources, actual affected and collateral paint operations/pages, and removal scope; each fill operation is counted once regardless of tile repetitions. The emitted pattern retains its declared BBox, steps and matrix while its sole image paint is removed. Non-touching selection leaves the image in place. These inventory/report facts do not prove tile count, pixels, visual appearance, security, interoperability, or release readiness."
                    : IsHardMaskRewriteRecipe(recipe)
                    ? "The fixed source is a deterministic 16 by 16 DeviceGray8, DeviceRGB8 or DeviceCMYK8 image with an exclusive same-grid one-bit ImageMask XObject. Parent Decode pairs are identity and both streams are fully decoded. Selected parent components become zero; paired mask bits become the opaque raw endpoint under normal or reversed mask Decode. Crop applies matching complete-cell bounds to both resources and preserves placement; crop-plus-sample edits source coordinates before slicing. Shared-parent and nested-Form journeys propagate under RemoveAllAffectedUses. ImageHardMaskRewrites reports component count, physical parent/mask resources, selected cells and opaque-mask counts; ImageCrops reports retained bounds and collateral facts. Reopened inventories and reports are observations, not pixel comparisons or pixel, visual, security, interoperability, or release proof."
                    : IsGrayIntrinsicAlphaCropRecipe(recipe)
                    ? "The fixed offline-authored I33 JP2 contains a 16 by 16 Gray8 channel and one unassociated 8-bit alpha channel. Its explicit DeviceGray Image XObject declares BitsPerComponent 8, Interpolate false and SMaskInData 1; the complete bounded decoder confirms component and alpha facts before editing. Selected source cells become gray zero and alpha 255; crop applies identical retained source-cell bounds to both planes, and the composed journey replaces samples before slicing. Nested Forms exercise shared propagation. Fixed refusals cover divergent windows, RefuseShared, associated alpha and interpolation-enabled profile. Fresh DeviceGray parent/mask inventories, reports and placements are observations, not pixel comparisons or pixel, visual, security, interoperability, or release proof."
                    : IsIntrinsicAlphaCropRecipe(recipe)
                    ? "These journeys use the fully decoded, decoder-confirmed unassociated RGB8 I33 JPX alpha profile. Crop retains the largest deterministic rectangle of complete source cells inside the nontrivial transformed page-space request, may discard additional cells, slices RGB and alpha on identical source bounds, and updates both resource dimensions while wrappers preserve image placement. The crop-plus-sample journey blackens and makes selected original source cells opaque before slicing. The nested journey propagates one physical crop across both explicit-resource page-rooted Form paths under RemoveAllAffectedUses; reports expose source-cell bounds, retained dimensions, discarded cells, collateral paths and the fresh RGB parent/DeviceGray mask. Refusal controls cover divergent windows, RefuseShared, empty selection and singular geometry. Reopened inventories and placements are observations, not pixel comparisons or pixel, visual, security, interoperability, or release proof."
                    : IsGrayIntrinsicAlphaRecipe(recipe)
                    ? "The fixed offline-authored I33 JP2 contains a 16 by 16 Gray8 channel and an unassociated 8-bit alpha channel. The explicit DeviceGray image declares 8-bit samples, Interpolate false and SMaskInData 1; the completed bounded decoder confirms actual channel facts before rewriting. Selected gray samples become zero and alpha becomes 255. Detached ImageSamples and ImageIntrinsicAlpha facts describe selected/collateral counts, dimensions and fresh same-grid DeviceGray parent and soft-mask resources. Nested page-rooted Forms demonstrate shared propagation. Inventories and decoder facts are observations, not pixel comparisons, visual, security, interoperability, or release proof. Associated-alpha and interpolation profile controls refuse."
                    : IsHardMaskRemovalPrecedenceRecipe(recipe)
                    ? "This fixed request combines whole-unit removal with sample-replacement and crop requests for a process-color parent and exclusive hard-mask pair. Existing precedence removes the complete pair and reports it through ImageHardMasks; ImageHardMaskRewrites is not a removal report."
                    : recipe.StartsWith("jpx-intrinsic-alpha-",StringComparison.Ordinal)
                    ? "The fixed I33 JPX RGBA fixture is wrapped as a 16 by 16 explicit DeviceRGB, 8-bit, non-interpolated Image XObject declaring SMaskInData 1. The complete bounded decoder must confirm three RGB components, 8-bit unsigned precision, matching dimensions and one unassociated alpha plane before the operation succeeds. Selected source cells are rewritten to native RGB black and alpha 255; unselected decoded color and alpha samples are preserved. The detached ImageSamples and ImageIntrinsicAlpha facts report selected/collateral use counts, source identity/dimensions, and newly materialized same-grid DeviceRGB parent and DeviceGray mask resources. The nested recipe exercises propagation across both page-rooted paths of a shared Form; the corresponding RefuseShared control refuses before output. Reopened inventories and placements, together with decoder facts, are observations only: they are not pixel-byte disclosure, a separate pixel comparison, visual, security, interoperability, or release proof. Crop and associated-alpha mode are fixed refusal controls."
                    : recipe.StartsWith("jpx-alpha-",StringComparison.Ordinal)
                    ? "This I64-03R journey admits the fixed JPX source from explicit Image XObject dimensions, DeviceRGB, JPXDecode and SMaskInData 1 metadata, then removes the complete parent image unit. The nested journey invokes it through page-rooted Forms at two transforms and reports affected/collateral paths. This remains metadata-only: it does not decode or validate codestream component, precision or alpha facts. Reopened image/path inventories and placements are observations, not pixel, visual, security, interoperability, or release proof. I64-03R sample replacement and crop remain refused."
                    : recipe.StartsWith("softmask-remove",StringComparison.Ordinal)
                    ? "A whole-image removal retires the parent image and its exclusively owned same-grid 8-bit DeviceGray /SMask together. The nested journey reaches the parent through a page-rooted Form; the shared journey removes all classified uses under RemoveAllAffectedUses and reports affected and collateral paths. ImageSoftMaskRemovals identifies retired masks and uses; reopened inventories and placements are observations, not pixel, visual, security, or release proof."
                    : IsFormRecipe(recipe)
                    ? "The fixed source invokes one shared Form at two page transforms. Nested journeys place an XObject or inline image in a child Form with its own explicit resources. The requested source-cell replacement rewrites shared physical Form content across both invocation paths; detached ImageFormUses reports those paths and collateral uses. Reopened inventories and placements are observations, not a pixel or visual proof."
                    : recipe == "hardmask-remove"
                    ? "A selected image and its exclusively owned ImageMask resource are removed as one complete image unit. The detached hard-mask report identifies retired parent/mask resources and uses. Sample replacement and crop remain refused for this profile; reopened inventories are observations, not a visual or security proof."
                    : recipe.StartsWith("softmask-crop",StringComparison.Ordinal)
                    ? "Two independent same-grid grayscale soft-mask rewrites reuse one immutable caller-owned source. Cropping applies the same retained cells to parent and mask; selected replacement also writes the corresponding mask sample to its opaque endpoint. Both outputs reopen with detached crop and soft-mask reports. Unsupported mask ownership or profiles remain refused; inventories are observations, not a pixel or visual proof."
                    : recipe.StartsWith("crop-",StringComparison.Ordinal)
                    ? "Two independent permanent crops reuse one immutable caller-owned source. ImageCropRegions retains a reported rectangular block of complete source cells, rewrites dimensions and placement, and propagates to shared aliases. crop-sample composes selected-cell replacement before row slicing. Actual reopened inventories and crop reports expose dimensions, placements and aliases; they are not a visual/security proof. Unsupported masks, alpha, interpolation and uncertain closures remain refused."
                    : recipe.StartsWith("sample-",StringComparison.Ordinal)||recipe.StartsWith("color-key-sample-",StringComparison.Ordinal)
                    ? "Two independent conservative replacements reuse one immutable caller-owned source. Selected DeviceGray/DeviceRGB/DeviceCMYK 1/2/4/8/16-bit samples use existing complete row decoders and fresh lossless bodies; low-bit samples are repacked with row alignment, color-key arrays and unselected samples are preserved. The report lists selected/collateral cells and uses. Actual reopened image/path inventories are observations, not an independent security audit or pixel/visual check. Other mask/alpha profiles, crops, metadata and external-storage erasure remain unsupported."
                    : "Two independent whole-image-unit removals reuse one immutable caller-owned source. Actual reopened image/path inventories are observations, not an independent security audit or pixel/visual check. Physical shared image uses propagate; independent duplicates stay independent. No selected-sample, crop, text/path, metadata, external-storage erasure or full-I64 claim." });
            returned = true; return result;
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { await RedactionSample.Close(source, input, scratch, asynchronous, primary).ConfigureAwait(false); }
            finally { Array.Clear(bytes); if (second is not null) Array.Clear(second.Bytes); if (!returned && first is not null) Array.Clear(first.Bytes); } }
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] bytes = Source(control == "group-softmask-refuse-shared" ? "group-softmask-shared-cross-page"
            : IsGroupSoftMaskControl(control) ? control
            : control == "square-ap-refuse-shared" ? "square-ap-shared-across-pages"
            : IsSquareAppearanceControl(control) ? control
            : control == "group-jpx-alpha-refuse-shared" ? "group-jpx-alpha-shared-cross-page"
            : IsGroupIntrinsicAlphaControl(control) ? control
            : control == "group-hardmask-refuse-shared" ? "group-hardmask-shared-cross-page"
            : IsGroupHardMaskControl(control) ? control
            : control == "widget-group-ap-refuse-shared" ? "widget-group-ap-shared-across-pages"
            : IsWidgetGroupAppearanceControl(control) ? control
            : control == "checkbox-ap-refuse-shared" ? "checkbox-ap-shared-state-form"
            : IsWidgetStateAppearanceControl(control) ? control
            : control == "widget-ap-refuse-shared" ? "widget-ap-shared-form"
            : IsWidgetAppearanceControl(control) ? control
            : control == "stamp-group-ap-refuse-shared" ? "stamp-group-ap-shared-across-pages"
            : IsAppearanceGroupControl(control) ? control
            : control == "pattern-group-refuse-shared" ? "pattern-group-cross-page"
            : control == "pattern-group-direct-image-alias" ? "pattern-group-direct-image-alias"
            : control == "pattern-group-direct-group-alias" ? "pattern-group-direct-group-alias"
            : control == "pattern-group-extra-cell-content" ? "pattern-group-extra-cell-content"
            : control == "pattern-group-extra-group-content" ? "pattern-group-extra-group-content"
            : control == "pattern-group-non-isolated" ? "pattern-group-non-isolated"
            : control == "pattern-group-knockout" ? "pattern-group-knockout"
            : control == "pattern-group-masked-image" ? "pattern-group-masked-image"
            : control == "pattern-group-non-page-owner" ? "pattern-group-non-page-owner"
            : control is "stamp-ap-refuse-shared" ? "stamp-ap-shared-across-pages"
            : control == "stamp-ap-direct-image-refusal" ? "stamp-ap-direct-image"
            : control == "stamp-ap-rollover-refusal" ? "stamp-ap-rollover"
            : control == "stamp-ap-down-refusal" ? "stamp-ap-down"
            : control == "stamp-ap-state-dictionary-refusal" ? "stamp-ap-state-dictionary"
                : control == "stamp-ap-semantic-owner-refusal" ? "stamp-ap-semantic-owner"
            : control == "group-image-refuse-shared" ? "group-image-shared-cross-page"
            : control == "group-image-non-isolated" ? "group-image-non-isolated"
            : control == "group-image-knockout" ? "group-image-knockout"
            : control == "group-image-extra-content" ? "group-image-extra-content"
            : control == "group-image-nested-owner" ? "group-image-nested-owner"
            : control == "group-image-appearance-owner" ? "group-image-appearance-owner"
            : control == "group-image-pattern-owner" ? "group-image-pattern-owner"
            : control == "group-image-masked-image" ? "group-image-masked-image"
            : control is "pattern-cell-refuse-shared" ? "pattern-cell-cross-page"
            : control == "pattern-cell-direct-image-refusal" ? "pattern-cell-direct-image"
            : control == "pattern-cell-nested-content-refusal" ? "pattern-cell-nested-content"
            : control == "pattern-cell-ownership-refusal" ? "pattern-cell-owned-by-form"
            : control is "jpx-intrinsic-alpha-crop-divergent" or "jpx-intrinsic-alpha-crop-refuse-shared" ? "jpx-intrinsic-alpha-crop-form-shared"
            : control == "jpx-intrinsic-alpha-crop-empty" ? "jpx-intrinsic-alpha-crop"
            : control == "jpx-intrinsic-alpha-crop-uncertifiable" ? "jpx-intrinsic-alpha-crop-uncertifiable-source"
            : control is "jpx-gray-alpha-crop-divergent" or "jpx-gray-alpha-crop-refuse-shared" ? "jpx-gray-alpha-crop-form-shared"
            : control == "jpx-gray-alpha-associated-refusal" ? "jpx-gray-alpha-associated-refusal"
            : control == "jpx-gray-alpha-profile-refusal" ? "jpx-gray-alpha-profile-refusal"
            : control == "hardmask-gray8-refuse-shared" ? "hardmask-gray8-shared-parent"
            : control == "hardmask-gray8-crop-divergent" ? "hardmask-gray8-crop-divergent"
            : control == "hardmask-gray8-crop-empty" ? "hardmask-gray8-crop-transformed"
            : control == "hardmask-gray8-crop-uncertifiable" ? "hardmask-gray8-crop-uncertifiable-source"
            : control == "hardmask-gray8-independent-refusal" ? "hardmask-gray8-independent-mask"
            : control == "hardmask-gray8-shared-mask-refusal" ? "hardmask-gray8-shared-mask"
            : control.StartsWith("hardmask-rgb8-", StringComparison.Ordinal) || control.StartsWith("hardmask-cmyk8-", StringComparison.Ordinal) ? HardMaskControlSource(control)
            : control == "jpx-alpha-refuse-shared" ? "jpx-alpha-form-shared"
            : control == "jpx-alpha-sample-refusal" ? "jpx-alpha-sample-refusal"
            : control == "jpx-alpha-crop-refusal" ? "jpx-alpha-crop-refusal"
            : control == "jpx-alpha-associated-refusal" ? "jpx-alpha-associated-refusal"
            : control == "jpx-intrinsic-alpha-refuse-shared" ? "jpx-intrinsic-alpha-form-shared"
            : control == "jpx-intrinsic-alpha-crop-refusal" ? "jpx-intrinsic-alpha-crop-refusal"
            : control == "jpx-intrinsic-alpha-associated-refusal" ? "jpx-intrinsic-alpha-associated-refusal"
            : control == "refuse-shared" ? "shared-image" : control == "shared-soft-mask" ? "softmask-shared"
            : control == "shared-hard-mask" ? "hardmask-shared" : control == "hard-mask-sample" ? "hardmask-remove"
            : control == "softmask-remove-refuse-shared" ? "softmask-remove-shared"
            : control == "softmask-remove-shared-mask" ? "softmask-remove-shared-mask"
            : control == "form-refuse-shared" ? "form-image-shared"
            : control == "nested-form-refuse-shared" ? "nested-form-image-shared" : control);
        var input = new SignatureInventorySample.Input(bytes, asynchronous, true);
        var scratch = new SignatureInventorySample.ScratchFactory(false); PdfDocument? source = null; Exception? primary = null;
        RedactionSample.Attempt? result = null; var attempt = new RedactionSample.Observation();
        try {
            source = asynchronous ? await PdfDocument.OpenAsync(input, RedactionSample.OpenOptions(scratch, true), token).ConfigureAwait(false)
                : PdfDocument.Open(input, RedactionSample.OpenOptions(scratch, false), token);
            using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token); if (control == "pre-cancel") cancelled.Cancel();
            object finding;
            try {
                string recipe = control.StartsWith("softmask-remove", StringComparison.Ordinal) ? "softmask-remove"
                    : IsSquareAppearanceControl(control) || IsGroupIntrinsicAlphaControl(control) || IsGroupHardMaskControl(control) || IsGroupSoftMaskControl(control) || IsWidgetGroupAppearanceControl(control) || IsWidgetStateAppearanceControl(control) || IsWidgetAppearanceControl(control) || IsAppearanceGroupControl(control) || IsPatternGroupControl(control) || IsGroupControl(control) ? control : "xobject";
                result = await RedactionSample.Remove(source, recipe, control, asynchronous, attempt, cancelled.Token,
                    grant => Options(recipe, control, asynchronous, grant)).ConfigureAwait(false);
                if (control != "destination-dispose" || !result.Report.CleanupFailed)
                    throw new InvalidOperationException("The fixed image-removal control unexpectedly completed.");
                finding = new { result.Report };
            }
            catch (PdfException error) when (error.Operation == (asynchronous ? "RedactAsync" : "Redact")
                && (Limit(control) is { } limit && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == limit
                    || error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-053" && ExpectedReason(control, error.Data["PdfLibrary.RedactionReason"] as string)))
            { finding = new { error.Code, error.FeatureId, error.Operation, error.LimitName, reason = error.Data["PdfLibrary.RedactionReason"]?.ToString() }; }
            catch (PdfException error) when (IsMalformedCheckboxControl(control) && error.Operation == (asynchronous ? "RedactAsync" : "Redact")
                && error.Code == "MalformedInput" && error.FeatureId == "PDF-041")
            { finding = new { error.Code, error.FeatureId, error.Operation }; }
            catch (ArgumentException error) when ((control is "missing-factory" or "invalid-region") && error.ParamName == "options"
                || control == "nonempty-scratch" && error.ParamName == "ScratchFactory")
            { finding = new { code = error.GetType().Name, error.ParamName }; }
            catch (OperationCanceledException error) when (control == "pre-cancel" && cancelled.IsCancellationRequested && error.CancellationToken == cancelled.Token)
            { finding = new { code = "OperationCanceledException", originalToken = true }; }
            catch (SignatureSigningSample.TeachingDestinationFailure) when (control == "destination-prefix")
            { finding = new { code = "TeachingDestinationFailure" }; }
            var unchanged = await Inventory(source, asynchronous, token).ConfigureAwait(false);
            await RedactionSample.Close(source, input, scratch, asynchronous, null).ConfigureAwait(false); source = null;
            return new { status = Status, control, asynchronous, finding, attempt.Ownership, unchangedSource = unchanged,
                sourceClosed = input.Closed, input.SyncReads, input.AsyncReads, input.AsyncDisposed, sourceScratch = scratch.Facts() };
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { await RedactionSample.Close(source, input, scratch, asynchronous, primary).ConfigureAwait(false); }
            finally { Array.Clear(bytes); if (result is not null) Array.Clear(result.Bytes); } }
    }
    private static bool ExpectedReason(string control, string? reason) => control switch {
        "pattern-group-refuse-shared" => reason == "I64-image-pattern-shared",
        "pattern-group-direct-image-alias" or "pattern-group-direct-group-alias" or "pattern-group-extra-cell-content"
            or "pattern-group-non-page-owner" => reason == "I64-image-pattern-closure",
        "pattern-group-extra-group-content" or "pattern-group-non-isolated" or "pattern-group-knockout"
            => reason == "I64-image-group-closure",
        "pattern-group-masked-image" => reason == "I64-image-mask",
        "stamp-group-ap-refuse-shared" => reason == "I64-image-appearance-shared",
        "stamp-group-ap-direct-image-alias" or "stamp-group-ap-rollover-refusal" or "stamp-group-ap-down-refusal"
            or "stamp-group-ap-state-dictionary-refusal" or "stamp-group-ap-semantic-owner-refusal"
            => reason == "I64-image-appearance-closure",
        "stamp-group-ap-transform-refusal" or "stamp-group-ap-rect-refusal" or "stamp-group-ap-form-profile-refusal"
            => reason == "I64-image-appearance-profile",
        "stamp-group-ap-extra-content-refusal" or "stamp-group-ap-non-isolated-refusal" or "stamp-group-ap-knockout-refusal"
            => reason == "I64-image-group-closure",
        "stamp-group-ap-group-profile-refusal" => reason == "I64-image-group-closure",
        "stamp-group-ap-masked-image-refusal" => reason == "I64-image-mask",
        "widget-ap-refuse-shared" => reason == "I64-image-widget-shared",
        "widget-ap-state-map" or "widget-ap-rollover" or "widget-ap-down" or "widget-ap-as"
            or "widget-ap-value" or "widget-ap-default-value" or "widget-ap-hierarchy" or "widget-ap-multiple-widgets"
            or "widget-ap-need-appearances" or "widget-ap-mk-icon" or "widget-ap-action" or "widget-ap-tagged-objr"
            or "widget-ap-direct-image-alias" or "widget-ap-other-resource-alias" => reason == "I64-image-widget-closure",
        "checkbox-ap-refuse-shared" => reason == "I64-image-widget-shared",
        "checkbox-ap-extra-state-key" or "checkbox-ap-as-v-mismatch" or "checkbox-ap-rollover" or "checkbox-ap-down"
            or "checkbox-ap-action" or "checkbox-ap-need-appearances" or "checkbox-ap-multiple-widgets"
            or "checkbox-ap-tagged-objr" or "checkbox-ap-direct-image-alias" or "checkbox-ap-other-resource-alias"
            => reason == "I64-image-widget-closure",
        "widget-group-ap-refuse-shared" => reason == "I64-image-widget-shared",
        "widget-group-ap-rollover-refusal" or "widget-group-ap-down-refusal" or "widget-group-ap-as-refusal"
            or "widget-group-ap-state-dictionary-refusal" or "widget-group-ap-direct-image-alias"
            or "widget-group-ap-need-appearances" or "widget-group-ap-action" or "widget-group-ap-tagged-objr"
            => reason == "I64-image-widget-closure",
        "widget-group-ap-extra-content-refusal" or "widget-group-ap-non-isolated-refusal" or "widget-group-ap-knockout-refusal"
            => reason == "I64-image-group-closure",
        "widget-group-ap-masked-image" => reason == "I64-image-mask",
        "widget-group-ap-transform-refusal" or "widget-group-ap-rect-refusal" => reason == "I64-image-geometry",
        "group-softmask-refuse-shared" => reason == "I64-image-group-shared",
        "group-softmask-independent-mask" or "group-softmask-second-parent" or "group-softmask-mask-alias"
            => reason == "I64-image-mask-shared",
        "group-softmask-matte" or "group-softmask-combined-mask" => reason == "I64-image-mask",
        "group-softmask-non-page-group-owner" or "group-softmask-pattern-owner" => reason == "I64-image-group-closure",
        "group-hardmask-refuse-shared" => reason == "I64-image-group-shared",
        "group-hardmask-independent-mask" or "group-hardmask-second-parent" => reason == "I64-image-mask-shared",
        "group-hardmask-soft-mask" or "group-hardmask-matte" => reason == "I64-image-mask",
        "group-hardmask-appearance-owner" or "group-hardmask-pattern-owner" or "group-hardmask-form-owner"
            => reason == "I64-image-group-closure",
        "group-jpx-alpha-refuse-shared" => reason == "I64-image-group-shared",
        "group-jpx-alpha-direct-image-alias" or "group-jpx-alpha-nested-owner" or "group-jpx-alpha-appearance-owner"
            or "group-jpx-alpha-pattern-owner" or "group-jpx-alpha-group-profile" => reason == "I64-image-group-closure",
        "group-jpx-alpha-associated" or "group-jpx-alpha-soft-mask" or "group-jpx-alpha-hard-mask" or "group-jpx-alpha-matte"
            => reason == "I64-image-mask",
        "group-jpx-alpha-bad-dimensions" or "group-jpx-alpha-omitted-dimensions"
            or "group-jpx-alpha-color-space" or "group-jpx-alpha-filter" => reason == "I64-image-profile",
        "square-ap-refuse-shared" => reason == "I64-image-appearance-shared",
        "square-ap-masked-image" => reason == "I64-image-mask",
        "square-ap-direct-image-alias" or "square-ap-rollover" or "square-ap-down" or "square-ap-state"
            or "square-ap-flags" or "square-ap-contents" or "square-ap-style" or "square-ap-tagged-objr"
            or "square-ap-extra-operators" or "square-ap-group-owner" or "square-ap-pattern-owner"
            or "square-ap-other-appearance-owner" => reason == "I64-image-appearance-closure",
        "group-image-refuse-shared" => reason == "I64-image-group-shared",
        "group-image-non-isolated" or "group-image-knockout" or "group-image-extra-content"
            or "group-image-nested-owner" or "group-image-appearance-owner" or "group-image-pattern-owner"
            => reason == "I64-image-group-closure",
        "group-image-masked-image" => reason == "I64-image-mask",
        "stamp-ap-refuse-shared" => reason == "I64-image-appearance-shared",
        "stamp-ap-direct-image-refusal" or "stamp-ap-rollover-refusal" or "stamp-ap-down-refusal"
            or "stamp-ap-state-dictionary-refusal" or "stamp-ap-semantic-owner-refusal" => reason == "I64-image-appearance-closure",
        "pattern-cell-refuse-shared" => reason == "I64-image-pattern-shared",
        "pattern-cell-direct-image-refusal" or "pattern-cell-nested-content-refusal" or "pattern-cell-ownership-refusal"
            => reason == "I64-image-pattern-closure",
        "soft-mask" => reason == "I64-image-mask", "shared-soft-mask" or "softmask-remove-shared-mask" => reason == "I64-image-mask-shared",
        "jpx-alpha-sample-refusal" or "jpx-alpha-crop-refusal" or "jpx-alpha-associated-refusal"
            or "jpx-intrinsic-alpha-crop-refusal" or "jpx-intrinsic-alpha-associated-refusal" => reason == "I64-image-mask",
        "jpx-gray-alpha-associated-refusal" => reason == "I64-image-mask",
        "jpx-gray-alpha-profile-refusal" => reason == "I64-image-profile",
        "jpx-alpha-refuse-shared" or "jpx-intrinsic-alpha-refuse-shared" => reason == "I64-image-form-shared",
        "jpx-intrinsic-alpha-crop-divergent" => reason == "I64-image-crop-conflict",
        "jpx-intrinsic-alpha-crop-refuse-shared" => reason == "I64-image-form-shared",
        "jpx-intrinsic-alpha-crop-empty" => reason == "I64-image-crop-empty",
        "jpx-intrinsic-alpha-crop-uncertifiable" => reason == "I64-image-geometry",
        "jpx-gray-alpha-crop-divergent" => reason == "I64-image-crop-conflict",
        "jpx-gray-alpha-crop-refuse-shared" => reason == "I64-image-form-shared",
        "hardmask-gray8-independent-refusal" or "hardmask-gray8-shared-mask-refusal" => reason == "I64-image-mask-shared",
        "hardmask-gray8-refuse-shared" => reason == "I64-image-form-shared",
        "hardmask-gray8-crop-divergent" => reason == "I64-image-crop-conflict",
        "hardmask-gray8-crop-empty" => reason == "I64-image-crop-empty",
        "hardmask-gray8-crop-uncertifiable" => reason == "I64-image-geometry",
        "hardmask-rgb8-independent-refusal" or "hardmask-rgb8-shared-mask-refusal" or "hardmask-cmyk8-independent-refusal" or "hardmask-cmyk8-shared-mask-refusal" => reason == "I64-image-mask-shared",
        "hardmask-rgb8-refuse-shared" or "hardmask-cmyk8-refuse-shared" => reason == "I64-image-form-shared",
        "hardmask-rgb8-crop-divergent" or "hardmask-cmyk8-crop-divergent" => reason == "I64-image-crop-conflict",
        "hardmask-rgb8-crop-empty" or "hardmask-cmyk8-crop-empty" => reason == "I64-image-crop-empty",
        "hardmask-rgb8-crop-uncertifiable" or "hardmask-cmyk8-crop-uncertifiable" => reason == "I64-image-geometry",
        "shared-hard-mask" => reason == "I64-image-mask-shared", "hard-mask-sample" => reason == "I64-image-mask",
        "form-refuse-shared" or "nested-form-refuse-shared" or "softmask-remove-refuse-shared" => reason == "I64-image-form-shared",
        "form" => reason == "I64-image-form-profile",
        "singular" => reason == "I64-image-geometry", "refuse-shared" => reason == "I63-shared-content",
        "unremoved-image" => reason == "I63-image-required", _ => false
    };
    private static string? Limit(string control) => control switch {
        "images-cap" => "MaxImages", "pixels-cap" => "MaxImagePixels", "samples-cap" => "MaxImageSamples",
        "dimension-cap" => "MaxImageDimension", "row-cap" => "MaxImageRowBytes", "image-bytes-cap" => "MaxImageEncodedBytes",
        "decoded-cap" => "MaxDecodedBytes", "rewritten-cap" => "MaxRewrittenBytes", "output-cap" => "MaxOutputBytes",
        "scratch-cap" => "MaxScratchBytes", "work-cap" => "MaxWork", _ => null
    };

    private static bool IsIntrinsicAlphaCropRecipe(string recipe) => recipe.StartsWith("jpx-intrinsic-alpha-crop", StringComparison.Ordinal)||IsGrayIntrinsicAlphaCropRecipe(recipe);

    private static bool IsGrayIntrinsicAlphaRecipe(string recipe) => recipe.StartsWith("jpx-gray-alpha-", StringComparison.Ordinal);
    private static bool IsGrayIntrinsicAlphaCropRecipe(string recipe) => recipe.StartsWith("jpx-gray-alpha-crop", StringComparison.Ordinal);
    private static bool IsIntrinsicAlphaRecipe(string recipe) => recipe.StartsWith("jpx-intrinsic-alpha-", StringComparison.Ordinal)||IsGrayIntrinsicAlphaRecipe(recipe);
    private static bool IsHardMaskRewriteRecipe(string recipe) =>
        (recipe.StartsWith("hardmask-gray8-", StringComparison.Ordinal)
            || recipe.StartsWith("hardmask-rgb8-", StringComparison.Ordinal)
            || recipe.StartsWith("hardmask-cmyk8-", StringComparison.Ordinal))
        && !IsHardMaskRemovalPrecedenceRecipe(recipe);
    private static bool IsHardMaskSampleRecipe(string recipe) => recipe.StartsWith("hardmask-gray8-", StringComparison.Ordinal)
        ||recipe.StartsWith("hardmask-rgb8-", StringComparison.Ordinal)||recipe.StartsWith("hardmask-cmyk8-", StringComparison.Ordinal)
            ? recipe.EndsWith("-sample", StringComparison.Ordinal)||recipe.EndsWith("-sample-reversed", StringComparison.Ordinal)
                ||recipe.EndsWith("-shared-parent", StringComparison.Ordinal)||recipe.EndsWith("-nested-form", StringComparison.Ordinal)
                ||IsHardMaskRemovalPrecedenceRecipe(recipe)
            : false;
    private static bool IsHardMaskCropRecipe(string recipe) => recipe.StartsWith("hardmask-gray8-crop", StringComparison.Ordinal)
        ||recipe.StartsWith("hardmask-rgb8-crop", StringComparison.Ordinal)||recipe.StartsWith("hardmask-cmyk8-crop", StringComparison.Ordinal)
        ||IsHardMaskRemovalPrecedenceRecipe(recipe);
    private static bool IsHardMaskCropSampleRecipe(string recipe) => recipe.StartsWith("hardmask-gray8-crop-sample", StringComparison.Ordinal)
        ||recipe.StartsWith("hardmask-rgb8-crop-sample", StringComparison.Ordinal)||recipe.StartsWith("hardmask-cmyk8-crop-sample", StringComparison.Ordinal);
    private static bool IsHardMaskRemovalPrecedenceRecipe(string recipe) => recipe is "hardmask-gray8-remove-precedence" or "hardmask-rgb8-remove-precedence" or "hardmask-cmyk8-remove-precedence";
    private static bool IsPatternJourney(string recipe) => recipe.StartsWith("pattern-cell-", StringComparison.Ordinal);
    private static bool IsPatternControl(string? control) => control?.StartsWith("pattern-cell-", StringComparison.Ordinal) == true;
    private static bool IsAppearanceJourney(string recipe) => recipe.StartsWith("stamp-ap-", StringComparison.Ordinal);
    private static bool IsAppearanceControl(string? control) => control?.StartsWith("stamp-ap-", StringComparison.Ordinal) == true;
    private static bool IsGroupJourney(string recipe) => recipe is "group-image-matching" or "group-image-nonmatching"
        or "group-image-transformed" or "group-image-shared-cross-page";
    private static bool IsGroupControl(string? control) => control?.StartsWith("group-image-", StringComparison.Ordinal) == true;
    private static bool IsPatternGroupJourney(string recipe) => recipe is "pattern-group-touching" or "pattern-group-non-touching"
        or "pattern-group-boundary-contact" or "pattern-group-transformed-cell" or "pattern-group-multiple-paints" or "pattern-group-cross-page";
    private static bool IsPatternGroupControl(string? control) => control?.StartsWith("pattern-group-", StringComparison.Ordinal) == true;
    private static bool IsAppearanceGroupJourney(string recipe) => recipe is "stamp-group-ap-matching" or "stamp-group-ap-nonmatching"
        or "stamp-group-ap-boundary-contact" or "stamp-group-ap-shared-across-pages";
    private static bool IsAppearanceGroupControl(string? control) => control?.StartsWith("stamp-group-ap-", StringComparison.Ordinal) == true;
    private static bool IsWidgetAppearanceJourney(string recipe) => recipe is "widget-ap-matching" or "widget-ap-nonmatching"
        or "widget-ap-boundary-contact" or "widget-ap-shared-form" or "widget-ap-shared-image";
    private static bool IsWidgetAppearanceControl(string? control) => control?.StartsWith("widget-ap-", StringComparison.Ordinal) == true;
    private static bool IsWidgetStateAppearanceJourney(string recipe) => recipe.StartsWith("checkbox-ap-", StringComparison.Ordinal)
        && Array.IndexOf(Recipes, recipe) >= 0;
    private static bool IsWidgetStateAppearanceControl(string? control) => control?.StartsWith("checkbox-ap-", StringComparison.Ordinal) == true;
    private static bool IsMalformedCheckboxControl(string control) => control is "checkbox-ap-invalid-as" or "checkbox-ap-invalid-v" or "checkbox-ap-invalid-dv";
    private static bool IsWidgetGroupAppearanceJourney(string recipe) => recipe is "widget-group-ap-matching" or "widget-group-ap-nonmatching"
        or "widget-group-ap-boundary-contact" or "widget-group-ap-shared-across-pages";
    private static bool IsWidgetGroupAppearanceControl(string? control) => control?.StartsWith("widget-group-ap-", StringComparison.Ordinal) == true;
    private static bool IsGroupSoftMaskJourney(string recipe) => recipe is "group-softmask-matching" or "group-softmask-nonmatching"
        or "group-softmask-boundary-contact" or "group-softmask-transformed" or "group-softmask-shared-cross-page";
    private static bool IsGroupSoftMaskControl(string? control) => control?.StartsWith("group-softmask-", StringComparison.Ordinal) == true;
    private static bool IsGroupHardMaskJourney(string recipe) => recipe is "group-hardmask-matching" or "group-hardmask-nonmatching"
        or "group-hardmask-boundary-contact" or "group-hardmask-transformed" or "group-hardmask-shared-cross-page";
    private static bool IsGroupHardMaskControl(string? control) => control?.StartsWith("group-hardmask-", StringComparison.Ordinal) == true;
    private static bool IsGroupIntrinsicAlphaJourney(string recipe) => recipe is "group-jpx-alpha-matching"
        or "group-jpx-alpha-nonmatching" or "group-jpx-alpha-boundary-contact"
        or "group-jpx-alpha-transformed" or "group-jpx-alpha-shared-cross-page";
    private static bool IsGroupIntrinsicAlphaControl(string? control) => control?.StartsWith("group-jpx-alpha-", StringComparison.Ordinal) == true;
    private static bool IsSquareAppearanceJourney(string recipe) => recipe is "square-ap-matching"
        or "square-ap-nonmatching" or "square-ap-boundary-contact" or "square-ap-shared-across-pages";
    private static bool IsSquareAppearanceControl(string? control) => control?.StartsWith("square-ap-", StringComparison.Ordinal) == true;
    private static bool IsHardMaskControlCrop(string? control) => control is not null && (control.Contains("hardmask-gray8-crop", StringComparison.Ordinal)
        ||control.Contains("hardmask-rgb8-crop", StringComparison.Ordinal)||control.Contains("hardmask-cmyk8-crop", StringComparison.Ordinal));
    private static bool IsHardMaskControlRefuseShared(string? control) => control is "hardmask-gray8-refuse-shared" or "hardmask-rgb8-refuse-shared" or "hardmask-cmyk8-refuse-shared";
    private static string HardMaskControlSource(string control)
    {
        string prefix = control.StartsWith("hardmask-rgb8-", StringComparison.Ordinal) ? "hardmask-rgb8-" : "hardmask-cmyk8-";
        string suffix = control[prefix.Length..];
        return prefix + (suffix switch
        {
            "independent-refusal" => "independent-mask",
            "shared-mask-refusal" => "shared-mask",
            "refuse-shared" => "shared-parent",
            "crop-divergent" => "crop-divergent",
            "crop-empty" => "crop-transformed",
            "crop-uncertifiable" => "crop-uncertifiable-source",
            _ => throw new ArgumentOutOfRangeException(nameof(control))
        });
    }

    private static bool IsFormRecipe(string recipe) => recipe is "form-image-shared" or "form-inline-shared"
        or "nested-form-image-shared" or "nested-form-inline-shared" or "softmask-remove" or "softmask-remove-shared"
        or "jpx-alpha-form-shared" or "jpx-intrinsic-alpha-form-shared" or "jpx-intrinsic-alpha-crop-form-shared"
        or "jpx-gray-alpha-form-shared" or "jpx-gray-alpha-crop-form-shared"
        or "hardmask-gray8-nested-form" or "hardmask-rgb8-nested-form" or "hardmask-cmyk8-nested-form";
}
