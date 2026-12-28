using System.Xml;

namespace OpenNetPdf;

// Visits admitted body text without retaining a second whole projection. Callers
// fund any accumulated output and apply their own typed value consistency rule.
internal static class FormRichTextProjection
{
    internal static void Visit(string xml, long maxCharacters, int maxDepth, Action<long> reserve,
        Action<long> work, Action node, Action<string> text, Func<Exception> unsupported, Func<string, Exception> limit)
    {
        reserve(16_384L + 2L * xml.Length);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
            MaxCharactersInDocument = maxCharacters, MaxCharactersFromEntities = 1 };
        try
        {
            using var input = new StringReader(xml); using var reader = XmlReader.Create(input, settings);
            bool paragraph = false;
            while (reader.Read())
            {
                node(); if (reader.Depth + 1 > maxDepth) throw limit("MaxDepth");
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "p")
                { if (paragraph) text("\n"); paragraph = true; }
                if (reader.Depth > 0 && reader.NodeType is (XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace))
                { work(reader.Value.Length); text(reader.Value); }
            }
        }
        catch (XmlException) { throw unsupported(); }
    }
}
