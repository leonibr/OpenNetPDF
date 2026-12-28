namespace OpenNetPdf;

/// <summary>The ordinary paint operation represented by a content selection.</summary>
public enum PdfContentElementKind
{
    Text = 0,
    Image = 1,
    Path = 2
}

/// <summary>A library-created selection of one executed painting occurrence.</summary>
/// <remarks>
/// A selection belongs to its original builder and page content generation.
/// Its metadata remains readable after a mutation or disposal; that does not
/// make an obsolete selection usable for another edit.
/// </remarks>
public sealed class PdfContentElement
{
    /// <summary>The zero-based element index within its original snapshot.</summary>
    public int Index { get; }
    public PdfContentElementKind Kind { get; }

    /// <summary>The original text-show, image Do or terminating path operator.</summary>
    public string Operator { get; }

    /// <summary>Lexical operator ordinals from enclosing Form invocations to this occurrence.</summary>
    /// <remarks>This describes provenance; it is not a token for reconstructing a selection.</remarks>
    public IReadOnlyList<int> InvocationPath { get; }

    /// <summary>Decoded painted characters for a text show, without ActualText substitution.</summary>
    public string? Text { get; }

    /// <summary>Image pixel width, or null for another kind of occurrence.</summary>
    public int? PixelWidth { get; }

    /// <summary>Image pixel height, or null for another kind of occurrence.</summary>
    public int? PixelHeight { get; }

    // Only the consuming builder interprets its private owner/page/generation key.
    internal object Binding { get; }

    // The producer precharges the wrapper and transfers the path array unchanged.
    internal PdfContentElement(int index, PdfContentElementKind kind, string @operator,
        int[] ownedInvocationPath, string? text, int? pixelWidth, int? pixelHeight, object binding)
    {
        Index = index;
        Kind = kind;
        Operator = @operator;
        InvocationPath = Array.AsReadOnly(ownedInvocationPath);
        Text = text;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        Binding = binding;
    }
}

/// <summary>The page index and number of occurrences changed by one edit.</summary>
public sealed record PdfContentEditReport(int PageIndex, int ChangedElementCount);
