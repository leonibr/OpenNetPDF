using System.Globalization;
using System.Text;
using OpenNetPdf;

namespace OpenNetPdf.Samples.Web;

internal static class StructureDanglingChildSample
{
    internal const string Recipe = "aggregate-dangling-children";

    internal static object Run(CancellationToken token)
    {
        var control = Inspect(token, valid: true);
        var complete = Inspect(token, maxIssues: 4);
        var capped = Inspect(token, maxIssues: 2);
        var unsafeLaterChild = Inspect(token, malformedLaterSibling: true);
        string? strictErrorCode = null;
        try
        {
            using var source = new MemoryStream(Pdf(), writable: false);
            using var document = PdfDocument.Open(source, Options());
            _ = document.GetStructure(token);
        }
        catch (PdfException error) when (error.FeatureId == "PDF-055")
        {
            strictErrorCode = error.Code;
        }

        token.ThrowIfCancellationRequested();
        return new
        {
            control = Project(control),
            complete = Project(complete),
            capped = Project(capped),
            unsafeLaterChild = Project(unsafeLaterChild),
            strictGetStructureErrorCode = strictErrorCode,
            limitations = "Only indirect /K child references resolving to Null are aggregated. Literal Null entries are ignored but retain their child ordinals. An unsafe later child discards all partial findings; strict GetStructure remains fail-closed. Child object identities and raw values are never returned."
        };
    }

    private static PdfStructureInspectionResult Inspect(CancellationToken token, bool valid = false,
        bool malformedLaterSibling = false, int maxIssues = 256)
    {
        token.ThrowIfCancellationRequested();
        using var source = new MemoryStream(Pdf(valid, malformedLaterSibling), writable: false);
        using var document = PdfDocument.Open(source, Options(maxIssues));
        return document.ValidateStructure(token);
    }

    private static object Project(PdfStructureInspectionResult result) => new
    {
        structurePresent = result.Structure is not null,
        issues = result.Issues.Select(issue => new
        {
            issue.Code,
            issue.StructureParentElementIndex,
            issue.StructureChildIndex
        }).ToArray(),
        result.TotalIssueCount,
        result.IsTruncated
    };

    private static PdfOpenOptions Options(int maxIssues = 256) => new()
    {
        LeaveOpen = true,
        MaxInputBytes = 16384,
        MaxPages = 1,
        MaxIndirectObjects = 32,
        MaxStructureElements = 8,
        MaxStructureNodes = 8192,
        MaxStructureDepth = 4,
        MaxStructureContentItems = 8,
        MaxStructureTextBytes = 1024,
        MaxStructureParentTreeEntries = 16,
        MaxStructureInspectionIssues = maxIssues,
        MaxContentOperatorsPerPage = 128,
        MaxContentBytesPerStream = 4096,
        MaxAccountedStorageBytes = 8388608,
        MaxWorkPerOperation = 1000000,
        MaxLifetimeWork = 4000000,
        Deadline = TimeSpan.FromSeconds(30)
    };

    private static byte[] Pdf(bool valid = false, bool malformedLaterSibling = false)
    {
        var objects = new string?[15];
        objects[1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>";
        objects[2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
        objects[3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>";
        objects[5] = "<< /Type /StructTreeRoot /K 8 0 R >>";
        objects[6] = "<< /Type /StructElem /S /Document /P 5 0 R /K 9 0 R >>";
        objects[7] = "<< /Type /StructElem /S /P /P 6 0 R >>";
        objects[8] = valid ? "[6 0 R]"
            : "[10 0 R null 6 0 R 11 0 R" + (malformedLaterSibling ? " 14 0 R" : "") + "]";
        objects[9] = valid ? "[7 0 R]" : "[12 0 R null 7 0 R]";
        if (!valid)
        {
            objects[10] = "null";
            objects[11] = "null";
            objects[12] = "null";
        }
        if (malformedLaterSibling) objects[14] = "true";

        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[objects.Length + 1];
        for (var number = 1; number < objects.Length; number++)
        {
            if (objects[number] is not { } body) continue;
            offsets[number] = text.Length;
            text.Append(number.ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(body).Append("\nendobj\n");
        }
        var start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append("\n0000000000 65535 f \n");
        for (var number = 1; number < offsets.Length; number++)
            text.Append(offsets[number] == 0 ? "0000000000 00000 f \n"
                : offsets[number].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
