namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private long outputIntentCatalogBytes;
    private void PreflightCatalogOutputIntents(CopiedEmitFrame[]? frames, Action<long> charge)
    {
        long bytes = 0;
        bool dryRun = saveLinearizationDryRun; saveLinearizationDryRun = true;
        try { EmitCatalogOutputIntents(fragment => { charge(fragment.Length); bytes = checked(bytes + fragment.Length); }, charge, frames); }
        finally { saveLinearizationDryRun = dryRun; }
        outputIntentCatalogBytes = bytes;
    }
    private void ReleaseOutputIntentStreams()
    {
        for (var profile = iccProfiles; profile is not null; profile = profile.Next)
        {
            if (profile.IntentStream is not { } stream) continue;
            stream.Profile = null; stream.IccStreamOwner = null; profile.IntentStream = null;
            liveStorage -= 512;
        }
    }
}
