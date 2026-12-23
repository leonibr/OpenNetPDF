namespace PdfLibrary;

public enum PdfFormFlattenDataMode { RemoveSelectedFields = 0, RetainSelectedFields = 1 }
public enum PdfFormFlattenAppearanceMode { Regenerate = 0, PreserveExistingNormal = 1 }
public enum PdfFormFlattenView { Screen = 0, Print = 1 }

public sealed class PdfFormFlattenOptions
{
    public IReadOnlyList<string>? FieldNames { get; init; }
    public PdfFormFlattenDataMode DataMode { get; init; } = PdfFormFlattenDataMode.RemoveSelectedFields;
    public PdfFormFlattenAppearanceMode AppearanceMode { get; init; } = PdfFormFlattenAppearanceMode.Regenerate;
    public PdfFormFlattenView View { get; init; } = PdfFormFlattenView.Screen;
    public PdfFormAppearanceOptions? Appearances { get; init; }
}

public sealed class PdfFormFlattenResult
{
    public IReadOnlyList<string> FlattenedFieldNames { get; }
    public IReadOnlyList<string> RemovedFieldNames { get; }
    public IReadOnlyList<string> RetainedFieldNames { get; }
    public int PaintedWidgetCount { get; }
    public int SuppressedWidgetCount { get; }
    public bool UsedExistingNormal { get; }
    internal PdfFormFlattenResult(string[] flattened, string[] removed, string[] retained,
        int painted, int suppressed, bool existing)
    {
        FlattenedFieldNames = Array.AsReadOnly(flattened); RemovedFieldNames = Array.AsReadOnly(removed);
        RetainedFieldNames = Array.AsReadOnly(retained); PaintedWidgetCount = painted;
        SuppressedWidgetCount = suppressed; UsedExistingNormal = existing;
    }
}
