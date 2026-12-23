namespace PdfLibrary;

public readonly record struct PdfVersion(int Major, int Minor);

public sealed class PdfVersionInfo
{
    public PdfVersion HeaderVersion { get; }
    public PdfVersion? CatalogVersion { get; }
    public PdfVersion? EffectiveVersion { get; }
    public bool CatalogInspected { get; }
    public bool? HasExtensions { get; }
    public bool EditionProfileImplemented { get; }
    internal PdfVersionInfo(PdfVersion header, PdfVersion? catalog, bool inspected, bool? extensions)
    {
        HeaderVersion = header; CatalogVersion = catalog; CatalogInspected = inspected; HasExtensions = extensions;
        EffectiveVersion = inspected ? catalog is { } v && After(v, header) ? v : header : null;
        EditionProfileImplemented = EffectiveVersion is { Major: 1, Minor: >= 4 and <= 7 };
    }
    internal static bool After(PdfVersion left, PdfVersion right)
        => left.Major > right.Major || left.Major == right.Major && left.Minor > right.Minor;
}

public sealed class PdfDocumentInfoInspection
{
    public PdfVersionInfo Version { get; }
    public PdfDocumentInfo? DocumentInfo { get; }
    public bool HasMetadataStream { get; }
    internal PdfDocumentInfoInspection(PdfVersionInfo version, PdfDocumentInfo? info, bool metadata)
        => (Version, DocumentInfo, HasMetadataStream) = (version, info, metadata);
}
