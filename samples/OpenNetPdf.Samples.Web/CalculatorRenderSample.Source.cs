using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class CalculatorRenderSample
{
    // Original fixed native sources. Construction is a bounded sample action,
    // not conformance evidence or a second calculator implementation.
    private static byte[] Source(string recipe, string? programOverride = null)
    {
        string program = recipe switch
        {
            "arithmetic" => "{ dup mul dup 1 exch sub .25 }",
            "piecewise-branch" => "{ dup .5 lt { 2 mul 0 .2 } { 1 exch sub 2 mul .2 1 } ifelse }",
            "stack-copy" => "{ 1 copy mul dup .2 }",
            "stack-roll-index" => "{ dup 1 exch sub .25 3 1 roll 1 index pop }",
            "degree-trigonometry" => "{ 90 mul dup sin exch cos .25 }",
            "integer-rounding" => "{ -7 3 idiv -7 3 mod add -2.5 round add -5 div mul dup 1 exch sub .25 }",
            "boolean-bitshift" => "{ dup .5 ge true and { 1 2 bitshift 4 eq { 1 } { 0 } ifelse } { 0 } ifelse exch .25 }",
            "domain-range" => "{ dup 2 mul 1 sub exch 2 mul 1 exch sub 2 }",
            "stitch-child" => "{ dup 1 exch sub .2 }",
            "softmask-transfer" => "{ .6 mul .2 add }",
            "devicen-two-input" => "{ 2 copy add 2 div 3 1 roll }",
            "elementary-math" => "{ dup sqrt exch 2 exp 1 add ln 2 ln div .25 }",
            _ => throw new ArgumentOutOfRangeException(nameof(recipe))
        };
        if (programOverride is not null)
        {
            if (programOverride.Length > 4096) throw new ArgumentOutOfRangeException(nameof(programOverride));
            foreach (char character in programOverride)
                if (character > 127) throw new ArgumentException("Calculator source must use ASCII PDF spelling.", nameof(programOverride));
            program = programOverride;
        }

        bool mask = recipe == "softmask-transfer", deviceN = recipe == "devicen-two-input";
        bool stitching = recipe is "stitch-child" or "domain-range";
        string domain = deviceN ? "[0 1 0 1]" : recipe == "domain-range" ? "[.2 .8]" : "[0 1]";
        string range = mask ? "[0 1]" : "[0 1 0 1 0 1]";
        string content;
        if (mask)
            content = ".15 .35 .75 rg 0 0 200 160 re f\n/Paint gs .9 .25 .1 rg 0 0 200 160 re f\n";
        else
        {
            string[] values = deviceN ? ["0 0", ".25 .75", ".5 .5", ".75 .25", "1 1"]
                : ["0", ".25", ".5", ".75", "1"];
            var paint = new StringBuilder("/Tint cs\n");
            for (int index = 0; index < values.Length; index++)
                paint.Append(values[index]).Append(" scn ").Append(N(10 + 36 * index)).Append(" 30 30 100 re f\n");
            content = paint.ToString();
        }

        // A nonexpandable buffer bounds all source construction, including
        // refusal-program overrides. No external resources or fonts are used.
        using var output = new MemoryStream(new byte[65536], true);
        output.SetLength(0);
        var offsets = new List<long>(10) { 0 };
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        if (mask)
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Group << /S /Transparency /CS /DeviceRGB /I true /K false >> /Resources << /ExtGState << /Paint 5 0 R >> >> /Contents 4 0 R >>");
        else
        {
            string color = deviceN ? "[/DeviceN [/AMFirst /AMSecond] /DeviceRGB 5 0 R]"
                : "[/Separation /AMCalculator /DeviceRGB 5 0 R]";
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Resources << /ColorSpace << /Tint "
                + color + " >> >> /Contents 4 0 R >>");
        }
        Stream("", content);
        if (mask)
        {
            Object("<< /Type /ExtGState /SMask 6 0 R /ca 1 /CA 1 /AIS false >>");
            Object("<< /S /Alpha /G 7 0 R /TR 8 0 R >>");
            Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [20 20 180 140] /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << /ExtGState << /Half 9 0 R >> >>",
                "/Half gs 1 g 20 20 160 120 re f\n");
            Calculator(program);
            Object("<< /Type /ExtGState /ca .5 /CA .5 >>");
        }
        else if (stitching)
        {
            Object("<< /FunctionType 3 /Domain [0 1] /Range " + range
                + " /Functions [6 0 R 7 0 R] /Bounds [.5] /Encode [0 1 0 1] >>");
            Calculator(program);
            Calculator(recipe == "domain-range" ? program : programOverride ?? "{ dup .2 exch 1 exch sub }");
        }
        else Calculator(program);

        long xref = output.Position;
        Write("xref\n0 " + N(offsets.Count) + "\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Count; index++)
            Write(offsets[index].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + N(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + N(xref) + "\n%%EOF\n");
        return output.ToArray();

        void Calculator(string body) => Stream("/FunctionType 4 /Domain " + domain + " /Range " + range, body);
        void Begin() { offsets.Add(output.Position); Write(N(offsets.Count - 1) + " 0 obj\n"); }
        void Object(string body) { Begin(); Write(body + "\nendobj\n"); }
        void Stream(string entries, string body)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(body);
            Begin(); Write("<< " + entries + " /Length " + N(bytes.Length) + " >>\nstream\n");
            output.Write(bytes); Write("\nendstream\nendobj\n");
        }
        void Write(string value) => output.Write(Encoding.ASCII.GetBytes(value));
        static string N(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
