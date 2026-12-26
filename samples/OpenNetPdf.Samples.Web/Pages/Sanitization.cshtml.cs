using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OpenNetPdf.Samples.Web.Pages;

public sealed class SanitizationModel(RasterSampleAdmission admission) : PageModel
{
    private static readonly string[] DemoJourneys =
        ["info-only", "attachments", "file-attachment-action-only", "hidden-text-annotation-removal"];
    private static readonly string[] DemoControls =
        ["page-pieceinfo-extra-key-unsupported", "file-attachment-extra-entry-unsupported",
         "action-owner-unsupported", "hidden-text-annotation-without-hidden-flag-unsupported"];

    private void Headers()
    {
        HttpContext.RequestAborted.ThrowIfCancellationRequested();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    public void OnGet() => Headers();

    private static bool KnownJourney(string journey) => Array.IndexOf(DemoJourneys, journey) >= 0;
    private static bool KnownControl(string control) => Array.IndexOf(DemoControls, control) >= 0;

    public async Task<IActionResult> OnGetReportAsync(string journey = "info-only", bool asynchronous = true)
    {
        Headers();
        if (!KnownJourney(journey)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result = await SanitizationSample.Run(journey, asynchronous, HttpContext.RequestAborted)
                .ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(result.Description);
        }
        finally { admission.Exit(); }
    }

    public async Task<IActionResult> OnGetDownloadAsync(string journey = "info-only", bool asynchronous = true)
    {
        Headers();
        if (!KnownJourney(journey)) return NotFound();
        if (journey.StartsWith("widgeted-choice-da-font-", StringComparison.Ordinal)
            || journey.StartsWith("widgeted-choice-da-color-", StringComparison.Ordinal)
            || journey.StartsWith("widgeted-choice-da-standard14-", StringComparison.Ordinal)
            || journey.StartsWith("widgeted-choice-da-spacing-", StringComparison.Ordinal)) return NotFound();
        if (journey is "transparent-smask-image-removal" or "transparent-smask-image-opaque-mask-unsupported"
            or "transparent-smask-inverted-decode-image-removal" or "transparent-smask-inverted-decode-nonzero-alpha-unsupported"
            or "transparent-smask-multipixel-image-removal" or "transparent-smask-multipixel-nonzero-mask-unsupported"
            or "transparent-smask-multipixel-gray-image-removal" or "transparent-smask-multipixel-cmyk-image-removal"
            or "transparent-smask-multipixel-1bit-mask-image-removal" or "transparent-smask-multipixel-2bit-mask-image-removal"
            or "transparent-smask-multipixel-4bit-mask-image-removal" or "transparent-smask-multipixel-16bit-mask-image-removal"
            or "transparent-smask-multipixel-primary-1bit-image-removal" or "transparent-smask-multipixel-primary-2bit-image-removal"
            or "transparent-smask-multipixel-primary-4bit-image-removal" or "transparent-smask-multipixel-primary-16bit-image-removal"
            or "transparent-smask-constant-zero-decode-image-removal" or "transparent-smask-constant-zero-decode-16bit-image-removal"
            or "transparent-smask-packed-mask-nonzero-sample-unsupported")
            return NotFound();
        if (journey.StartsWith("widgeted-choice-bounded-multi-root-", StringComparison.Ordinal)) return NotFound();
        if (journey.StartsWith("widgeted-choice-option-lists-", StringComparison.Ordinal)
            || journey.StartsWith("widgeted-choice-default-values-", StringComparison.Ordinal)) return NotFound();
        if (journey.StartsWith("widgeted-choice-readonly-", StringComparison.Ordinal)) return NotFound();
        if (journey.StartsWith("widgeted-choice-common-flags-", StringComparison.Ordinal)) return NotFound();
        if (journey.StartsWith("hidden-", StringComparison.Ordinal) || journey is "choice-combo-field-xmp-removal" or "choice-list-field-xmp-removal" or "multiselect-list-field-xmp-removal" or "radio-field-xmp-removal" or "form-xobject-xmp-removal" or "image-xobject-xmp-removal" or "icc-profile-xmp-removal" or "icc-cmyk-profile-xmp-removal" or "icc-gray-profile-xmp-removal" or "uri-link-xmp-removal" or "uri-link-xmp-and-action-removal" or "hidden-text-annotation-removal" or "hidden-text-annotation-additional-flags-removal" or "hidden-text-annotation-print-flag-removal" or "hidden-text-no-view-annotation-removal" or "hidden-text-no-view-print-annotation-removal" or "hidden-text-optional-content-removal" or "hidden-text-optional-content-no-view-removal" or "hidden-square-optional-content-no-view-removal" or "hidden-square-annotation-removal" or "hidden-square-no-view-annotation-removal" or "hidden-circle-no-view-annotation-removal" or "hidden-circle-optional-content-no-view-removal" or "hidden-stamp-no-view-annotation-removal" or "hidden-line-no-view-annotation-removal" or "hidden-ink-no-view-annotation-removal" or "hidden-polygon-no-view-annotation-removal" or "hidden-polyline-no-view-annotation-removal" or "hidden-highlight-no-view-annotation-removal" or "hidden-underline-no-view-annotation-removal" or "hidden-strikeout-no-view-annotation-removal" or "hidden-squiggly-no-view-annotation-removal" or "hidden-link-no-view-annotation-removal" or "hidden-popup-no-view-annotation-removal" or "hidden-freetext-no-view-annotation-removal" or "hidden-caret-no-view-annotation-removal" or "hidden-redact-no-view-annotation-removal" or "hidden-circle-annotation-removal" or "hidden-stamp-annotation-removal" or "hidden-line-annotation-removal" or "hidden-ink-annotation-removal" or "hidden-polygon-annotation-removal" or "hidden-polygon-additional-flags-removal" or "hidden-polyline-annotation-removal" or "hidden-polyline-additional-flags-removal" or "hidden-highlight-annotation-removal" or "hidden-underline-annotation-removal" or "hidden-strikeout-annotation-removal" or "hidden-squiggly-annotation-removal" or "hidden-link-annotation-removal" or "hidden-link-additional-flags-removal" or "hidden-popup-annotation-removal" or "hidden-popup-additional-flags-removal" or "hidden-freetext-annotation-removal" or "hidden-caret-annotation-removal" or "hidden-redact-annotation-removal" or "hidden-highlight-additional-flags-removal" or "hidden-underline-additional-flags-removal" or "hidden-strikeout-additional-flags-removal" or "hidden-squiggly-annotation-removal") return NotFound();
        if (journey is "file-attachment-action-only" or "file-attachment-primary-action-only-removal" or "file-attachment-aa-attachment-only-removal" or "file-attachment-annotation-xmp-removal" or "popup-primary-action-removal" or "freetext-primary-action-removal" or "caret-primary-action-removal" or "redact-primary-action-removal" or "internal-destination-link-xmp-removal" or "pages-af-alias-attachment-retirement" or "pages-af-two-alias-attachment-retirement" or "metadata-two-file-attachment-pass-through" or "leaf-page-xmp-removal" or "page-pieceinfo-private-data-removal" or "multi-app-page-pieceinfo-private-data-removal" or "nested-page-pieceinfo-private-data-removal" or "intermediate-pages-xmp-removal" or "text-annotation-xmp-removal" or "freetext-annotation-xmp-removal" or "caret-annotation-xmp-removal" or "redact-annotation-xmp-removal" or "targetless-link-xmp-removal" or "shape-annotation-xmp-removal" or "text-markup-annotation-xmp-removal" or "stamp-annotation-xmp-removal" or "ink-annotation-xmp-removal" or "line-annotation-xmp-removal" or "polygon-annotation-xmp-removal" or "polyline-annotation-xmp-removal" or "widget-annotation-xmp-removal" or "checkbox-widget-annotation-xmp-removal" or "pushbutton-widget-annotation-xmp-removal" or "popup-annotation-xmp-removal" or "terminal-field-xmp-removal" or "terminal-field-and-widget-xmp-removal" or "nonterminal-field-xmp-removal" or "nonterminal-field-and-widget-xmp-removal" or "nonterminal-field-widget-only-xmp-removal" or "multiwidget-terminal-field-xmp-removal" or "multiwidget-terminal-field-and-first-widget-xmp-removal" or "multiwidget-terminal-field-and-second-widget-xmp-removal" or "multiwidget-terminal-field-all-widget-xmp-removal" or "multiwidget-terminal-field-first-widget-only-xmp-removal" or "multiwidget-terminal-field-second-widget-only-xmp-removal" or "multiwidget-terminal-field-both-widgets-only-xmp-removal" or "crosspage-multiwidget-field-xmp-removal" or "crosspage-multiwidget-field-and-first-widget-xmp-removal" or "crosspage-multiwidget-field-and-second-widget-xmp-removal" or "crosspage-multiwidget-field-all-widget-xmp-removal" or "crosspage-multiwidget-field-first-widget-only-xmp-removal" or "crosspage-multiwidget-field-second-widget-only-xmp-removal" or "crosspage-multiwidget-field-both-widgets-only-xmp-removal" or "two-child-nonterminal-field-xmp-removal" or "two-child-nonterminal-field-and-first-widget-xmp-removal" or "two-child-nonterminal-field-and-second-widget-xmp-removal" or "two-child-nonterminal-field-and-both-widgets-xmp-removal" or "two-child-nonterminal-field-first-widget-only-xmp-removal" or "two-child-nonterminal-field-second-widget-only-xmp-removal" or "two-child-nonterminal-field-both-widgets-only-xmp-removal" or "two-child-nonterminal-first-child-field-xmp-removal" or "two-child-nonterminal-second-child-field-xmp-removal" or "two-child-nonterminal-both-child-fields-xmp-removal" or "crosspage-two-child-nonterminal-both-child-fields-and-both-widgets-xmp-removal" or "crosspage-two-child-nonterminal-root-and-first-child-field-xmp-removal" or "crosspage-two-child-nonterminal-root-and-second-child-field-xmp-removal" or "crosspage-two-child-nonterminal-root-and-both-child-fields-xmp-removal" or "crosspage-two-child-nonterminal-root-first-child-first-widget-xmp-removal" or "crosspage-two-child-nonterminal-root-first-child-second-widget-xmp-removal" or "crosspage-two-child-nonterminal-root-first-child-both-widgets-xmp-removal" or "crosspage-two-child-nonterminal-root-second-child-first-widget-xmp-removal" or "crosspage-two-child-nonterminal-root-second-child-second-widget-xmp-removal" or "crosspage-two-child-nonterminal-both-child-fields-and-second-widget-xmp-removal" or "crosspage-two-child-nonterminal-both-child-fields-and-first-widget-xmp-removal" or "crosspage-two-child-nonterminal-second-child-field-and-both-widgets-xmp-removal" or "crosspage-two-child-nonterminal-first-child-field-and-both-widgets-xmp-removal" or "crosspage-two-child-nonterminal-second-child-field-and-first-widget-xmp-removal" or "crosspage-two-child-nonterminal-first-child-field-and-second-widget-xmp-removal" or "crosspage-two-child-nonterminal-second-child-field-and-widget-xmp-removal" or "crosspage-two-child-nonterminal-first-child-field-and-widget-xmp-removal" or "crosspage-two-child-nonterminal-both-child-fields-xmp-removal" or "crosspage-two-child-nonterminal-second-child-field-xmp-removal" or "crosspage-two-child-nonterminal-first-child-field-xmp-removal" or "crosspage-two-child-nonterminal-field-xmp-removal" or "crosspage-two-child-nonterminal-field-and-first-widget-xmp-removal" or "crosspage-two-child-nonterminal-field-and-second-widget-xmp-removal" or "crosspage-two-child-nonterminal-field-and-both-widgets-xmp-removal" or "crosspage-two-child-nonterminal-field-first-widget-only-xmp-removal" or "crosspage-two-child-nonterminal-field-second-widget-only-xmp-removal" or "crosspage-two-child-nonterminal-field-both-widgets-only-xmp-removal" or "checkbox-field-xmp-removal" or "checkbox-field-and-widget-xmp-removal" or "checkbox-field-and-widget-checked-xmp-removal" or "pushbutton-field-xmp-removal" or "pushbutton-field-and-widget-xmp-removal" or "unsigned-signature-field-xmp-removal" or "choice-combo-field-xmp-removal" or "choice-list-field-xmp-removal" or "multiselect-list-field-xmp-removal") return NotFound();
        if (!KnownJourney(journey)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            using var result = await SanitizationSample.Run(journey, asynchronous, HttpContext.RequestAborted)
                .ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            Response.ContentType = "application/pdf";
            Response.ContentLength = result.Bytes.Length;
            Response.Headers.ContentDisposition = "attachment; filename=\"sanitized.pdf\"";
            await Response.Body.WriteAsync(result.Bytes, HttpContext.RequestAborted).ConfigureAwait(false);
            return new EmptyResult();
        }
        finally { admission.Exit(); }
    }

    public async Task<IActionResult> OnGetControlAsync(string control = "page-pieceinfo-extra-key-unsupported", bool asynchronous = true)
    {
        Headers();
        if (!KnownControl(control)) return NotFound();
        if (!admission.TryEnter()) return StatusCode(StatusCodes.Status429TooManyRequests);
        try
        {
            var result = await SanitizationSample.Control(control, asynchronous, HttpContext.RequestAborted)
                .ConfigureAwait(false);
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            return new JsonResult(result);
        }
        finally { admission.Exit(); }
    }
}
