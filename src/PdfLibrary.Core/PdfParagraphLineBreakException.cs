namespace PdfLibrary;

public enum PdfParagraphLineBreakFailure { ClusterBoundary = 0, JoiningContext = 1 }

/// <summary>A well-formed soft endpoint cuts an indivisible shaping context.</summary>
public sealed class PdfParagraphLineBreakException : ArgumentException
{
    public int Utf16Offset { get; }
    public PdfParagraphLineBreakFailure Reason { get; }
    internal PdfParagraphLineBreakException(int utf16Offset, PdfParagraphLineBreakFailure reason)
        : base("The line endpoint divides an indivisible shaping context.", "LineEnds")
    { Utf16Offset = utf16Offset; Reason = reason; }
}
