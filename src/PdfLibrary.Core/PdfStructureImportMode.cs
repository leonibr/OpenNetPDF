namespace PdfLibrary;

/// <summary>Controls logical structure projection during a whole-page import.</summary>
public enum PdfStructureImportMode
{
    /// <summary>Requires complete components with equal page occurrence counts.</summary>
    RequireClosedComponents,
    /// <summary>Projects selected page occurrences while retaining each touched component's complete element hierarchy and metadata.</summary>
    ProjectSelectedPages
}
