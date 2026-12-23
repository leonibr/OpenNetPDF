namespace PdfLibrary;

/// <summary>A detached optional-content graph and its inert presentation configuration.</summary>
/// <remarks>Constructors snapshot caller collections. Document and builder boundaries
/// admit graph semantics and enforce their resource limits. Layer hiding is not redaction.</remarks>
public sealed partial class PdfOptionalContent
{
    public IReadOnlyList<PdfOptionalContentGroup> Groups { get; }
    public IReadOnlyList<PdfOptionalContentMembership> Memberships { get; }
    public PdfOptionalContentConfiguration DefaultConfiguration { get; }
    public IReadOnlyList<PdfOptionalContentConfiguration> Configurations { get; }

    public PdfOptionalContent(IReadOnlyList<PdfOptionalContentGroup> Groups,
        IReadOnlyList<PdfOptionalContentMembership> Memberships,
        PdfOptionalContentConfiguration DefaultConfiguration,
        IReadOnlyList<PdfOptionalContentConfiguration> Configurations)
        : this(NavigationSnapshots.Copy(Groups), NavigationSnapshots.Copy(Memberships),
            DefaultConfiguration, NavigationSnapshots.Copy(Configurations), true) { }

    internal PdfOptionalContent(PdfOptionalContentGroup[] groups,
        PdfOptionalContentMembership[] memberships,
        PdfOptionalContentConfiguration defaultConfiguration,
        PdfOptionalContentConfiguration[] configurations, bool ownedSnapshot)
    {
        if (defaultConfiguration is null) throw new ArgumentNullException("DefaultConfiguration");
        Groups = Array.AsReadOnly(groups); Memberships = Array.AsReadOnly(memberships);
        DefaultConfiguration = defaultConfiguration; Configurations = Array.AsReadOnly(configurations);
    }
}
