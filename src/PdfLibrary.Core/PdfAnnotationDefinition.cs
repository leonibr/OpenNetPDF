namespace PdfLibrary;

[Flags]
public enum PdfAnnotationFlags : uint
{
    None = 0, Invisible = 1, Hidden = 2, Print = 4, NoZoom = 8, NoRotate = 16,
    NoView = 32, ReadOnly = 64, Locked = 128, ToggleNoView = 256, LockedContents = 512
}

public enum PdfNoteIcon { Comment, Key, Note, Help, NewParagraph, Paragraph, Insert }
public enum PdfAnnotationBorderStyle { Solid, Dashed, Beveled, Inset, Underline }
public enum PdfLinkHighlightMode { None, Invert, Outline, Push }

public sealed record PdfAnnotationPoint(double X, double Y);
public sealed record PdfAnnotationQuad(PdfAnnotationPoint P1, PdfAnnotationPoint P2, PdfAnnotationPoint P3, PdfAnnotationPoint P4);

public abstract class PdfAnnotationDefinition
{
    public PdfPageBox Rectangle { get; }
    public string? Name { get; init; }
    public string? Contents { get; init; }
    public string? ModifiedDate { get; init; }
    public PdfAnnotationFlags Flags { get; init; } = PdfAnnotationFlags.Print;
    public string? OptionalContentMembershipId { get; init; }
    private protected PdfAnnotationDefinition(PdfPageBox Rectangle)
    { ArgumentNullException.ThrowIfNull(Rectangle); this.Rectangle = Rectangle; }
}

public abstract class PdfMarkupAnnotationDefinition : PdfAnnotationDefinition
{
    public string? Author { get; init; }
    public string? Subject { get; init; }
    public string? CreationDate { get; init; }
    public string? RichTextXml { get; init; }
    public decimal Opacity { get; init; } = 1;
    public PdfAnnotationColor? Color { get; init; }
    public PdfAnnotationPopupDefinition? Popup { get; init; }
    private protected PdfMarkupAnnotationDefinition(PdfPageBox Rectangle) : base(Rectangle) { }
}

public sealed class PdfTextAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public PdfNoteIcon Icon { get; init; } = PdfNoteIcon.Note;
    public bool Open { get; init; }
    public PdfTextAnnotationDefinition(PdfPageBox Rectangle) : base(Rectangle) { }
}

public sealed class PdfAnnotationPopupDefinition
{
    public PdfPageBox Rectangle { get; }
    public bool Open { get; }
    public PdfAnnotationPopupDefinition(PdfPageBox Rectangle, bool Open = false)
    { ArgumentNullException.ThrowIfNull(Rectangle); this.Rectangle = Rectangle; this.Open = Open; }
}
