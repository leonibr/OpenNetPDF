namespace OpenNetPdf;

public enum PdfLineEndingStyle
{
    None, Square, Circle, Diamond, OpenArrow, ClosedArrow, Butt,
    ReverseOpenArrow, ReverseClosedArrow, Slash
}

internal static class AnnotationLineEndingNames
{
    internal static string Name(PdfLineEndingStyle value)=>value switch
    {
        PdfLineEndingStyle.ReverseOpenArrow=>"ROpenArrow",
        PdfLineEndingStyle.ReverseClosedArrow=>"RClosedArrow",
        _ when Enum.IsDefined(value)=>value.ToString(),
        _=>throw new ArgumentOutOfRangeException(nameof(value))
    };

    internal static PdfLineEndingStyle? Parse(string? value)=>value switch
    {
        "None"=>PdfLineEndingStyle.None,"Square"=>PdfLineEndingStyle.Square,
        "Circle"=>PdfLineEndingStyle.Circle,"Diamond"=>PdfLineEndingStyle.Diamond,
        "OpenArrow"=>PdfLineEndingStyle.OpenArrow,"ClosedArrow"=>PdfLineEndingStyle.ClosedArrow,
        "Butt"=>PdfLineEndingStyle.Butt,"ROpenArrow"=>PdfLineEndingStyle.ReverseOpenArrow,
        "RClosedArrow"=>PdfLineEndingStyle.ReverseClosedArrow,"Slash"=>PdfLineEndingStyle.Slash,_=>null
    };
}
