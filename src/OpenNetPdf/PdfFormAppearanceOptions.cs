namespace OpenNetPdf;

public sealed class PdfFormAppearanceOptions
{
    public IReadOnlyList<string>? FieldNames { get; init; }
    public IReadOnlyList<PdfFormAppearanceStyle> Styles { get; init; } = [];
    public bool ReplaceNativeAppearance { get; init; }
}

public sealed class PdfFormAppearanceStyle
{
    public string FullName { get; }
    public int? WidgetIndex { get; init; }
    public PdfFormTextStyle? TextStyle { get; init; }
    public PdfParagraphBaseDirection BaseDirection { get; init; } = PdfParagraphBaseDirection.FirstStrong;
    public PdfParagraphTextProfile Profile { get; init; } = PdfParagraphTextProfile.Latin;
    public IReadOnlyList<PdfFont> FallbackFonts { get; init; } = [];
    public PdfFont? BoldFont { get; init; }
    public PdfFont? ItalicFont { get; init; }
    public PdfFont? BoldItalicFont { get; init; }
    public string? RichTextFontFamily { get; init; }
    public IReadOnlyList<PdfParagraphFontSpan>? FontSpans { get; init; }
    public PdfFormAppearanceStyle(string FullName)
    { ArgumentNullException.ThrowIfNull(FullName); this.FullName = FullName; }
}
