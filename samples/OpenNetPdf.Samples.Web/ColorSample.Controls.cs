namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    internal static bool IsControl(string control) => control is "calibrated-gamma" or "lab-authored-range" or "icc-byte-limit"
        or "indexed-fraction" or "indexed-lookup-length" or "color-owner";

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (!IsControl(control)) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30)); token = deadline.Token;
        try
        {
            if (control == "icc-byte-limit")
            {
                using var limited = PdfDocumentBuilder.Create(new PdfBuildOptions
                {
                    MaxIccProfileBytes = 1, MaxIccProfiles = 1, MaxColorDataBytes = 8192,
                    MaxAccountedStorageBytes = 1_048_576, MaxWorkPerOperation = 100_000,
                    MaxLifetimeWork = 1_000_000, Deadline = TimeSpan.FromSeconds(10)
                });
                using var input = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-color/v4-rgb.icc")
                    ?? throw new InvalidOperationException("The fixed original ICC descriptor is missing.");
                var options = new PdfIccProfileOptions { LeaveOpen = true };
                if (asynchronous) await limited.RegisterIccProfileAsync(input, options, token).ConfigureAwait(false);
                else limited.RegisterIccProfile(input, options, token);
            }
            else
            {
                using var builder = Builder();
                if (control == "calibrated-gamma")
                    builder.AddCalGray(new() { WhitePoint = new decimal[] { .9642m, 1m, .8249m }, Gamma = 0 }, token);
                else if (control == "indexed-lookup-length")
                {
                    var basis = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Rgb, token);
                    builder.AddIndexed(basis, 0, new byte[] { 0, 0 }, token); // One RGB entry requires three bytes.
                }
                else if (control == "indexed-fraction")
                {
                    var basis = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Rgb, token);
                    var palette = builder.AddIndexed(basis, 1, new byte[] { 0, 0, 0, 255, 255, 255 }, token);
                    builder.AddPage(new PdfPageSize(300, 250)).SetFillColor(palette, new decimal[] { .5m }, token);
                }
                else if (control == "color-owner")
                {
                    using var other = Builder();
                    var foreign = other.GetDeviceColorSpace(PdfDeviceColorSpace.Rgb, token);
                    builder.AddPage(new PdfPageSize(300, 250)).SetFillColor(foreign, new decimal[] { .2m, .6m, .8m }, token);
                }
                else
                {
                    var space = builder.AddLab(new() { WhitePoint = new decimal[] { .9642m, 1m, .8249m },
                        Range = new decimal[] { -80, 80, -90, 90 } }, token);
                    builder.AddPage(new PdfPageSize(300, 250)).SetFillColor(space, new decimal[] { 150m, -120m, 140m }, token);
                }
            }
        }
        catch (ArgumentOutOfRangeException error) when (
            control == "calibrated-gamma" && error.ParamName == "Gamma"
            || (control is "lab-authored-range" or "indexed-fraction") && error.ParamName == "components")
        {
            return new { status = Status, control, asynchronous, refused = true, argument = error.ParamName };
        }
        catch (ArgumentException error) when (
            control == "indexed-lookup-length" && error.ParamName == "lookup"
            || control == "color-owner" && error.ParamName == "space")
        {
            token.ThrowIfCancellationRequested();
            return new { status = Status, control, asynchronous, refused = true, argument = error.ParamName };
        }
        catch (PdfException error) when (control == "icc-byte-limit" && error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.LimitName == "MaxIccProfileBytes"
            && error.Operation is "RegisterIccProfile" or "RegisterIccProfileAsync")
        {
            return new { status = Status, control, asynchronous, refused = true,
                error.Code, error.Operation, error.FeatureId, error.LimitName };
        }
        throw new InvalidOperationException("A fixed negative color control unexpectedly succeeded.");
    }
}
