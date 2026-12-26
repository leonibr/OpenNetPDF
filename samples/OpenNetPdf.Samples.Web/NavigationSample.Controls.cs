using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class NavigationSample
{
    internal static string[] Controls(string recipe) => recipe switch
    {
        "xmp" => ["xmp-dtd", "xmp-entity", "xmp-depth"],
        "destinations" => ["destination-missing", "destination-duplicate"],
        "page-labels" => ["labels-missing-zero", "labels-unsorted"],
        "bookmarks" => ["outline-cycle", "outline-javascript"],
        "links" => ["link-rectangle", "link-launch", "link-next"],
        "assembly" => ["import-missing", "import-collision", "remove-referenced", "revision-referenced"],
        _ => []
    };
    internal static bool IsControl(string recipe, string control) => Array.IndexOf(Controls(recipe), control) >= 0;

    internal static async Task<object> Control(string recipe, string control, bool asynchronous, CancellationToken token)
    {
        if (!IsControl(recipe, control)) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(60)); token = deadline.Token;
        if (recipe == "assembly") return await AssemblyControl(control, asynchronous, token).ConfigureAwait(false);
        if (recipe == "xmp")
        {
            using var builder = Builder(control == "xmp-depth" ? 3 : 32);
            Pages(builder, 1, token);
            var valid = Encoding.UTF8.GetBytes("<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'/>");
            builder.SetXmpMetadata(valid, token);
            var hostile = control switch
            {
                "xmp-dtd" => "<!DOCTYPE rdf:RDF SYSTEM 'file:///never-open-sample.dtd'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'/>",
                "xmp-entity" => "<!DOCTYPE rdf:RDF [<!ENTITY sample 'never-expand'>]><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description>&sample;</rdf:Description></rdf:RDF>",
                "xmp-depth" => "<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description><a xmlns='urn:demo'><b><c/></b></a></rdf:Description></rdf:RDF>",
                _ => throw new ArgumentOutOfRangeException(nameof(control))
            };
            object refusal;
            try { builder.SetXmpMetadata(Encoding.UTF8.GetBytes(hostile), token); throw Unexpected(); }
            catch (PdfException error) when (error.Operation == "SetXmpMetadata" && (
                control == "xmp-depth" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxXmpDepth"
                || control != "xmp-depth" && error.Code == "MalformedInput" && error.FeatureId == "PDF-022"))
            { refusal = Diagnostic(control, asynchronous, error); }
            // A refused replacement must leave the earlier valid packet available.
            using var output = Slab(); await Save(builder, output, asynchronous, token).ConfigureAwait(false);
            var reopened = await Open(output, asynchronous, token).ConfigureAwait(false);
            byte[]? retainedPacket;
            try { retainedPacket = await Packet(reopened, asynchronous, token).ConfigureAwait(false); }
            finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
            return new { refusal, retainedPacket, expectedRetainedPacket = valid };
        }
        using var input = Fixture(control);
        var expected = control is "outline-javascript" or "link-launch" or "link-next" ? "UnsupportedFeature" : "MalformedInput";
        try
        {
            var source = await Open(input, asynchronous, token).ConfigureAwait(false);
            try { await Read(source, asynchronous, token).ConfigureAwait(false); }
            finally { await Close(source, asynchronous).ConfigureAwait(false); }
        }
        catch (PdfException error) when (error.FeatureId == "PDF-022" && error.Code == expected
            && error.Operation is "Open" or "OpenAsync" or "GetNavigation" or "GetNavigationAsync")
        { return Diagnostic(control, asynchronous, error); }
        throw Unexpected();
    }
    private static object Diagnostic(string control, bool asynchronous, PdfException error)
        => new { status = control.StartsWith("xmp-", StringComparison.Ordinal) ? StatusFor("xmp") : Status, control, asynchronous, refused = true, error.Code,
            error.Operation, error.FeatureId, error.LimitName };
    private static InvalidOperationException Unexpected() => new("A fixed negative navigation control unexpectedly succeeded.");
}
