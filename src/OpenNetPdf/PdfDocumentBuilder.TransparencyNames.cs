using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static CopiedPdfEntry[] CopiedResourceEntries(CopiedPdfValue resources, string family, Action<long> charge)
    {
        resources = CopiedDereference(resources, charge);
        foreach (var entry in resources.Entries)
        { charge(1); if (CopiedKey(entry.Name, family, charge)) return CopiedDereference(entry.Value, charge).Entries; }
        return [];
    }

    private static string UniqueTransparencyResourceKey(Page page, string family, string prefix, int identity, Action<long> charge)
    {
        var entries = CopiedResourceEntries(page.Copied!.Resources, family, charge);
        var serial = 0;
        while (true)
        {
            charge(96);
            var key = prefix + identity.ToString(CultureInfo.InvariantCulture) + "_" + serial.ToString(CultureInfo.InvariantCulture);
            var found = false;
            foreach (var entry in entries)
            { charge(1); if (CopiedKey(entry.Name, key, charge)) { found = true; break; } }
            if (!found) return key;
            serial = checked(serial + 1);
        }
    }

    private static int FormatResourceReference(Span<char> buffer, string prefix, int identity, string? key, int number)
    {
        var length = Append(buffer, 0, " /");
        if (key is not null) length = Append(buffer, length, key);
        else { length = Append(buffer, length, prefix); length = AppendNumber(buffer, length, identity); }
        length = Append(buffer, length, " "); length = AppendNumber(buffer, length, number);
        return Append(buffer, length, " 0 R");
    }

    private static string? GroupResourceKey(PageContent? content, GroupRecording group, Action<long> charge)
    {
        for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        { charge(1); if (ReferenceEquals(chunk.Commands[i].Group, group)) return chunk.Commands[i].ResourceKey; }
        return null;
    }

    private string ScopeTransparencyKey(DrawingSurface surface, GroupRecording? selectedGroup, Action<long> charge)
    {
        var ordinal = 1;
        if (selectedGroup is null)
        {
            for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            { charge(1); if (chunk.Commands[i].Transparency is not null) ordinal++; }
        }
        else
        {
            for (var group = transparencyGroups; group is not null; group = group.Next)
            {
                charge(1); if (!ScopeUses(surface.Content, group, null, charge)) continue;
                if (ReferenceEquals(selectedGroup, group)) return GroupResourceKey(surface.Content, group, charge)!;
                ordinal++;
            }
        }
        var prefix = selectedGroup is null ? "TrS" : "TrG";
        charge(96);
        return surface is Page page && page.Copied is not null
            ? UniqueTransparencyResourceKey(page, selectedGroup is null ? "ExtGState" : "XObject", prefix, ordinal, charge)
            : prefix + ordinal.ToString(CultureInfo.InvariantCulture);
    }
}
