namespace PdfLibrary;

public sealed partial class PdfDocument
{
    // Called only while the existing import guard is held; never retains the keyed context.
    internal PdfSecurityInfo ImportAuthorizationInfo => budget.Security?.Info ?? UnencryptedSecurityInfo;
    private static readonly PdfSecurityPermissions UnrestrictedSecurityPermissions = new(true, true, true, true, true, true, true, true);
    private static readonly PdfSecurityInfo UnencryptedSecurityInfo = new(false, null, null, null, null,
        PdfSecurityAuthentication.None, false, null, UnrestrictedSecurityPermissions, UnrestrictedSecurityPermissions,
        null, System.Array.Empty<PdfSecurityCryptFilterInfo>(), null, null, null, false);

    public PdfSecurityInfo GetSecurityInfo(CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            budget.Begin(cancellationToken, "GetSecurityInfo"); budget.Work(1);
            return budget.Security?.Info ?? UnencryptedSecurityInfo;
        }
        finally { Exit(); }
    }

    public Task<PdfSecurityInfo> GetSecurityInfoAsync(CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            budget.Begin(cancellationToken, "GetSecurityInfoAsync"); budget.Work(1);
            // The detached context is already acquired by OpenAsync. No source
            // access or synchronous substitute for an asynchronous read occurs.
            return Task.FromResult(budget.Security?.Info ?? UnencryptedSecurityInfo);
        }
        finally { Exit(); }
    }
}
