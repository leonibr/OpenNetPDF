using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class FormDataImportSample
{
    internal static readonly string[] XfdfRecipes = ["all-types", "native-target", "widgetless-unicode",
        "missing-preserve", "missing-clear", "empty-text", "utf8-bom", "utf16-be", "utf16-le",
        "nested-names", "flat-names", "cdata-entities"];
    internal static readonly string[] XfdfControls = ["unknown-field", "duplicate-field", "unknown-state",
        "ambiguous-list", "rich-mismatch", "password-value", "external-file", "input-cap", "dtd", "xdp",
        "unknown-namespace", "processing-instruction", "multiple-values", "rich-without-value",
        "duplicate-flat-nested", "invalid-utf8", "rich-cdata"];

    internal static string[] RecipesFor(PdfFormDataFormat format) => format switch
    { PdfFormDataFormat.Fdf => Recipes, PdfFormDataFormat.Xfdf => XfdfRecipes, _ => throw new ArgumentOutOfRangeException(nameof(format)) };
    internal static string[] ControlsFor(PdfFormDataFormat format) => format switch
    { PdfFormDataFormat.Fdf => Controls, PdfFormDataFormat.Xfdf => XfdfControls, _ => throw new ArgumentOutOfRangeException(nameof(format)) };

    private static string ControlCode(string control) => control is "ambiguous-list" or "external-file"
        or "dtd" or "xdp" or "unknown-namespace" or "processing-instruction" or "rich-cdata"
        ? "UnsupportedFeature" : "MalformedInput";

    private static byte[] Input(string recipe, PdfFormDataFormat format) => format == PdfFormDataFormat.Fdf
        ? Input(recipe) : XfdfInput(recipe);

    // Fixed original inputs: no export output is recycled as importer evidence.
    // xml:space, arbitrary prefixes and declaration placement exercise the closed
    // namespace grammar. CR uses character references to avoid XML normalization.
    private static byte[] XfdfInput(string recipe)
    {
        static string Escape(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal).Replace("\r", "&#xD;", StringComparison.Ordinal);
        static string Field(string name, string? value = null) => "<x:field name=\"" + Escape(name) + "\">"
            + (value is null ? "" : "<x:value>" + Escape(value) + "</x:value>") + "</x:field>";
        string Rich(string plain, bool includeValue = true) => "<x:field name=\"rich\">"
            + (includeValue ? "<x:value>" + Escape(plain) + "</x:value>" : "")
            + "<x:value-richtext>" + RichAfter + "</x:value-richtext></x:field>";
        string fields = recipe switch
        {
            "widgetless-unicode" => Field("text", "Ação — 日本語"),
            "missing-preserve" or "missing-clear" => Field("text") + Field("check") + Field("radio")
                + Field("combo") + Field("list") + Field("rich") + Field("push") + Field("unsigned"),
            "empty-text" => Field("text", ""),
            "nested-names" => "<x:field name=\"profile\">" + Field("name", "Nested name") + "</x:field>",
            "flat-names" => Field("profile.name", "Flat name"),
            "cdata-entities" => "<x:field name=\"text\" xml:space=\"preserve\"><x:value xml:space=\"preserve\"><![CDATA[  A & <B>]]>&#xD;C &quot;D&quot; &apos;E&apos;  </x:value></x:field>",
            "unknown-field" => Field("text", "Valid staged change") + Field("missing", "Other"),
            "duplicate-field" => Field("text", "One") + Field("text", "Second"),
            "unknown-state" => Field("check", "NotAState"),
            "ambiguous-list" => Field("list", "Same"),
            "rich-mismatch" => Rich("Different"),
            "rich-without-value" => Rich("", false),
            "rich-cdata" => Rich("Updated style").Replace("<p>Updated style</p>", "<p><![CDATA[Updated style]]></p>", StringComparison.Ordinal),
            "password-value" => Field("password", "Synthetic prohibited example"),
            "invalid-utf8" => Field("text", "Malformed é"),
            "multiple-values" => "<x:field name=\"text\"><x:value>One</x:value><x:value>Second</x:value></x:field>",
            "duplicate-flat-nested" => Field("profile.name", "Flat") + "<x:field name=\"profile\">" + Field("name", "Nested") + "</x:field>",
            _ => Field("text", "Updated text") + Field("check", "Off") + Field("radio", "Two")
                + Field("combo", "Second") + "<x:field name=\"list\"><x:value>One</x:value><x:value>Second</x:value></x:field>"
                + Rich("Updated style") + Field("push") + Field("unsigned")
        };
        string extra = recipe == "external-file" ? "<x:f href=\"https://example.invalid/unopened.pdf\"/>" : "";
        string xml = "<x:xfdf xmlns:x=\"http://ns.adobe.com/xfdf/\" xml:space=\"preserve\"><!-- bounded original preset -->"
            + "<x:fields xml:space=\"preserve\">" + fields + "</x:fields>" + extra + "</x:xfdf>";
        if (recipe == "dtd") xml = "<!DOCTYPE xfdf [<!ENTITY blocked 'never expanded'>]>" + xml;
        if (recipe == "processing-instruction") xml = "<?sample blocked?>" + xml;
        if (recipe == "unknown-namespace") xml = xml.Replace("http://ns.adobe.com/xfdf/", "urn:unsupported:xfdf", StringComparison.Ordinal);
        if (recipe == "xdp") xml = "<xdp:xdp xmlns:xdp=\"http://ns.adobe.com/xdp/\"/>";

        Encoding encoding = recipe switch
        { "utf16-be" => new UnicodeEncoding(true, true, true), "utf16-le" => new UnicodeEncoding(false, true, true),
            _ => new UTF8Encoding(recipe == "utf8-bom", true) };
        string declaration = "<?xml version=\"1.0\" encoding=\"" + (recipe is "utf16-be" or "utf16-le" ? "UTF-16" : "UTF-8") + "\"?>";
        byte[] text = encoding.GetBytes(declaration + xml), signature = encoding.GetPreamble();
        byte[] bytes = new byte[signature.Length + text.Length];
        signature.CopyTo(bytes, 0); text.CopyTo(bytes, signature.Length);
        if (recipe == "invalid-utf8")
        {
            // A prohibited UTF-8 leading byte in value text, rather than a codepage fallback.
            int position = Array.IndexOf(bytes, (byte)0xc3);
            bytes[position] = 0xff;
        }
        return bytes;
    }
}
