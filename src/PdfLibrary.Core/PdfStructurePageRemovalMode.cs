namespace PdfLibrary;

/// <summary>Controls logical structure associations when removing an ordinary builder page.</summary>
public enum PdfStructurePageRemovalMode
{
    /// <summary>Refuses removal of a page named by a retained structure association or stored Pg.</summary>
    RefuseAssociated,
    /// <summary>Removes the page's associations and clears its stored Pg references, retaining all elements and their metadata.</summary>
    ProjectRemainingPages
}
