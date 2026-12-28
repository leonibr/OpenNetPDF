namespace OpenNetPdf.Samples.Web;

internal static partial class AppearanceRenderSample
{
    private static readonly string[] AuthoredRecipes=["annotation-note","annotation-link","annotation-line",
        "annotation-ink","annotation-square","annotation-circle","annotation-polygon","annotation-polyline",
        "annotation-highlight","annotation-underline","annotation-strikeout","annotation-squiggly",
        "annotation-stamp-text","annotation-stamp-image","form-checkbox","form-radio","form-choice","form-list",
        "form-text","form-rich-text","form-pushbutton","form-unsigned","lifecycle-import-replay","lifecycle-page-edits"];

    internal static async Task<byte[]> Source(string recipe,bool asynchronous,CancellationToken token)
    {
        if(recipe.StartsWith("native-",StringComparison.Ordinal))return NativeSource(recipe,token);
        byte[] result=recipe switch{
            "annotation-note"=>(await AnnotationNotesSample.Run("note",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-link"=>(await AnnotationLinksSample.Run("solid",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-line"=>(await AnnotationLineSample.Run(AnnotationLineSample.Recipes[0],asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-ink"=>(await AnnotationInkSample.Run("strokes",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-square"=>(await AnnotationShapesSample.Run("square","interior",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-circle"=>(await AnnotationShapesSample.Run("circle","interior",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-polygon"=>(await AnnotationPathsSample.Run("polygon","filled",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-polyline"=>(await AnnotationPathsSample.Run("polyline","canonical",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-highlight"=>(await AnnotationHighlightsSample.Run("highlight",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-underline"=>(await AnnotationUnderlineSample.Run(AnnotationUnderlineSample.Recipes[0],asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-strikeout"=>(await AnnotationStrikeOutSample.Run(AnnotationStrikeOutSample.Recipes[0],asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-squiggly"=>(await AnnotationSquigglySample.Run(AnnotationSquigglySample.Recipes[0],asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-stamp-text"=>(await AnnotationStampsSample.Run("text",asynchronous,token).ConfigureAwait(false)).Pdf,
            "annotation-stamp-image"=>(await AnnotationStampsSample.Run("image",asynchronous,token).ConfigureAwait(false)).Pdf,
            "form-checkbox"=>(await FormButtonFillSample.Run("checkbox",asynchronous,token).ConfigureAwait(false)).Pdf,
            "form-radio"=>(await FormButtonFillSample.Run("radio",asynchronous,token).ConfigureAwait(false)).Pdf,
            "form-choice"=>(await FormChoiceFillSample.Run(FormChoiceFillSample.Recipes[0],asynchronous,token).ConfigureAwait(false)).Pdf,
            "form-list"=>(await FormChoiceFillSample.Run("scrolled",asynchronous,token).ConfigureAwait(false)).Pdf,
            "form-text"=>(await FormTextLayoutSample.Run("multiline",asynchronous,token).ConfigureAwait(false)).Pdf,
            // The italic recipe registers actual ABeeZee glyf faces; rich-bold
            // uses Source Sans CFF and is not a positive renderer font profile.
            "form-rich-text"=>(await FormRichAppearanceSample.Run("rich-italic",asynchronous,token).ConfigureAwait(false)).Pdf,
            "form-pushbutton"=>await PushSource(asynchronous,token).ConfigureAwait(false),
            "form-unsigned"=>(await FormRichAppearanceSample.Run("unsigned-visible",asynchronous,token).ConfigureAwait(false)).Pdf,
            "lifecycle-import-replay"=>(await AnnotationNotesSample.Run("source-close",asynchronous,token).ConfigureAwait(false)).Pdf,
            "lifecycle-page-edits"=>(await AnnotationNotesSample.Run("fixed-view-scale",asynchronous,token).ConfigureAwait(false)).Pdf,
            _=>throw new ArgumentOutOfRangeException(nameof(recipe))
        };
        if(result.Length>SourceLimit){Array.Clear(result);throw new InvalidOperationException("The fixed appearance source exceeds its bound.");}
        if(token.IsCancellationRequested){Array.Clear(result);token.ThrowIfCancellationRequested();}
        return result;
    }

    private static async Task<byte[]> PushSource(bool asynchronous,CancellationToken token)
    {
        using var builder=FormAuthoringSample.Builder();
        using var output=ContentInventorySample.Slab();using var repeated=ContentInventorySample.Slab();
        builder.AddPage(PdfPageSize.Letter);builder.AddPage(PdfPageSize.Letter);
        var font=await FormAuthoringSample.Font(builder,asynchronous,token).ConfigureAwait(false);
        builder.SetForm(new([new PdfPushButtonFieldDefinition("action")
        {
            Widgets=[new(0,new(30,640,330,700)){Caption="Normal",RolloverCaption="Rollover",DownCaption="Pressed"},
                new(1,new(30,640,330,700)){Caption="Normal"}]
        }]),token);
        builder.RegenerateFormAppearances(new(){Styles=[new("action"){TextStyle=new(font,12)}]},token);
        await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);
        await ContentInventorySample.Save(builder,repeated,asynchronous,token).ConfigureAwait(false);
        return output.ToArray();
    }
}
