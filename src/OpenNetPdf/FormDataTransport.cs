namespace OpenNetPdf;

// Owned transport data only. Target type/domain checks, password guards, rich
// consistency, source cleanup and a single I43 candidate commit remain mandatory.
internal enum FormDataValueKind { Missing, Null, Text, Name, TextArray }
internal sealed class FormDataRecord(string fullName, FormDataValueKind kind, string[] values,
    string? richXml, string[]? choiceOptions)
{
    internal readonly string FullName = fullName;
    internal readonly FormDataValueKind Kind = kind;
    internal readonly string[] Values = values;
    internal readonly string? RichXml = richXml;
    internal readonly string[]? ChoiceOptions = choiceOptions;
}
internal sealed class FormDataTransport(FormDataRecord[] fields, long bytesRead)
{
    internal readonly FormDataRecord[] Fields = fields;
    internal readonly long BytesRead = bytesRead;
}
