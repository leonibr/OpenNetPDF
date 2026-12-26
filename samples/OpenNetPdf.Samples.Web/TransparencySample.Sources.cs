using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class TransparencySample
{
    internal static readonly string[] Controls = ["identity", "nonisolated", "blend-array", "blend-fallback",
        "transfer", "unknown-blend", "cycle", "states"];
    internal static bool IsControl(string control) => Array.IndexOf(Controls, control) >= 0;
    internal sealed record ControlResult(object Description, bool Refused);
    internal static async Task<ControlResult> SourceControl(string control, bool asynchronous, CancellationToken token)
    {
        if (!IsControl(control)) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(60)); token = deadline.Token;
        using var source = FixedSource(control, token);
        PdfDocument? reader = null;
        try
        {
            var options = OpenOptions(control == "states" ? 1 : 128);
            reader = asynchronous ? await PdfDocument.OpenAsync(source, options, token).ConfigureAwait(false)
                : PdfDocument.Open(source, options, token);
            var pages = await Describe(reader, asynchronous, token).ConfigureAwait(false);
            if (control is "transfer" or "unknown-blend" or "cycle" or "states")
                throw new InvalidOperationException("The fixed negative source unexpectedly reached successful extraction.");
            return new(new { status = DeliveryStatus("luminosity-mask"), control, asynchronous, outcome = "Admitted selected source model", pages,
                note = "A public reader recipe; not an independent source oracle or visual comparison." }, false);
        }
        catch (PdfException error) when (ExpectedControl(control, error))
        {
            token.ThrowIfCancellationRequested();
            return new(new { status = DeliveryStatus("luminosity-mask"), control, asynchronous, outcome = "Expected selected refusal",
                error.Code, error.FeatureId, error.Operation, error.LimitName, error.SourceOffset }, true);
        }
        finally { if (reader is not null) await Close(reader, asynchronous).ConfigureAwait(false); }
    }
    private static bool ExpectedControl(string control, PdfException error)
    {
        if (error.Operation is not ("Open" or "OpenAsync" or "GetPageText" or "GetPageTextAsync")) return false;
        return control switch
        {
            "transfer" or "unknown-blend" => error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-015",
            "cycle" => error.Code == "MalformedInput",
            "states" => error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
                && error.LimitName == "MaxTransparencyStates",
            _ => false
        };
    }
    // Fixed original PDF sources. No user text, identifiers, resource names or byte offsets enter this author.
    private static MemoryStream FixedSource(string control, CancellationToken token)
    {
        var output = Slab();
        try
        {
            var offsets = new long[9];
            Write("%PDF-1.7\n% Fixed transparency source control\n");
            Obj(1, "<< /Type /Catalog /Pages 2 0 R >>");
            Obj(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Obj(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] "
                + "/Group << /S /Transparency /CS /DeviceRGB /I true /K false >> "
                + "/Resources << /ExtGState << /S1 5 0 R /S2 8 0 R >> >> /Contents 4 0 R >>");
            StreamObj(4, "", "/S1 gs 0 0 m 120 0 l 120 120 l h f\n/S2 gs 20 20 m 100 20 l 100 100 l h f\n");
            var blend = control switch
            {
                "blend-array" => "[/UnselectedBlend /Multiply /Screen]",
                "blend-fallback" => "[/UnselectedBlend /AnotherUnselectedBlend]",
                "unknown-blend" => "/UnselectedBlend", _ => "/Normal"
            };
            Obj(5, "<< /Type /ExtGState /CA 1 /ca 0.5 /AIS false /TK true /BM " + blend + " /SMask 6 0 R >>");
            Obj(6, "<< /Type /Mask /S /Luminosity /G 7 0 R /BC [0.5 0.2 0.8] /TR "
                + (control == "transfer" ? "<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 2 >>" : "/Identity") + " >>");
            var group = "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Matrix [1 0 0 1 5 10] "
                + "/Group << /S /Transparency /CS /DeviceRGB /I " + (control == "nonisolated" ? "false" : "true")
                + " /K true >> /Resources << " + (control == "cycle" ? "/ExtGState << /Loop 5 0 R >>" : "") + " >>";
            StreamObj(7, group, control == "cycle" ? "/Loop gs 0 0 m 20 0 l 20 20 l h f\n"
                : "0.8 0.2 0.5 rg 0 0 m 100 0 l 100 100 l h f\n");
            Obj(8, "<< /Type /ExtGState /CA 1 /ca 1 /BM /Normal /SMask /None /AIS false /TK true >>");
            var xref = output.Position; Write("xref\n0 9\n0000000000 65535 f \n");
            for (var i = 1; i < offsets.Length; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write("trailer\n<< /Size 9 /Root 1 0 R >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
            output.Position = 0; return output;

            void Write(string text)
            {
                token.ThrowIfCancellationRequested();
                var bytes = Encoding.ASCII.GetBytes(text);
                for (var at = 0; at < bytes.Length; at += 1024)
                { token.ThrowIfCancellationRequested(); output.Write(bytes, at, Math.Min(1024, bytes.Length - at)); }
            }
            void Obj(int id, string body)
            {
                offsets[id] = output.Position;
                Write(id.ToString(CultureInfo.InvariantCulture) + " 0 obj\n" + body + "\nendobj\n");
            }
            void StreamObj(int id, string attributes, string content) => Obj(id,
                "<< " + attributes + " /Length " + Encoding.ASCII.GetByteCount(content).ToString(CultureInfo.InvariantCulture)
                + " >>\nstream\n" + content + "endstream");
        }
        catch { output.Dispose(); throw; }
    }
}
