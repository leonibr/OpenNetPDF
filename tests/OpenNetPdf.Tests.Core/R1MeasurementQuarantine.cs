namespace OpenNetPdf.Tests.Core;

internal static class R1MeasurementQuarantine
{
    // Exact file boundary and restoration contract: family-PDF-080-scope.md, R1 row 19.
    internal const string Reason = "R1 row 19 quarantine; owner AM: non-R1 measurement/source-evidence tooling unavailable; no performance or current-source evidence claims; R2 repair requires a compatible contract.";

    // Some runners initialize class fixtures even when their test cases are skipped.
    // Keep their retained experiment bodies dormant as well; no runtime opt-in.
    internal static bool IsActive { get; } = true;
}
