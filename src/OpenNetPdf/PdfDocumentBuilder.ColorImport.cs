namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct CopiedColorCounts(int Spaces, int Profiles, long Data, int Devices);
    private sealed record CopiedColorSeen(CopiedPdfValue Value, CopiedColorSeen? Next);
    private sealed record CopiedColorNameSeen(byte[] Bytes, CopiedColorNameSeen? Next);

    private CopiedColorCounts CountCopiedColors(CopiedPdfObject[] objects, CopiedPdfValue[] scopes,
        Action<long> charge, Action<long> reserve, Action<long> release, bool admitting, string operation, int deviceMask = 0, long semanticProfileBytes = 0)
    {
        var frameStorage = ImportArrayStorage(CopiedEmitFrameCapacity, 32); reserve(frameStorage);
        CopiedTransparencyFrame[]? frames = null; CopiedColorSeen? seen = null; CopiedColorNameSeen? names = null; long seenStorage = 0, data = semanticProfileBytes;
        var spaces = 0; var profiles = 0; var devices = deviceMask;
        try
        {
            if (admitting) RequireCapacity(options.MaxColorDataBytes - colorDataBytes - copiedColorDataBytes, data, "MaxColorDataBytes", operation);
            charge(CopiedEmitFrameCapacity); frames = new CopiedTransparencyFrame[CopiedEmitFrameCapacity];
            foreach (var item in objects)
            {
                charge(1);
                if (item.OptionalMetadata) continue;
                if (item.StreamKind == CopiedPdfStreamKind.IccProfile)
                {
                    profiles++; data = checked(data + item.IccDecodedBytes);
                    if (admitting)
                    {
                        RequireCapacity(options.MaxIccProfiles, iccProfileCount + (long)copiedIccProfileCount + profiles, "MaxIccProfiles", operation);
                        RequireCapacity(options.MaxIccProfileBytes, item.IccDecodedBytes, "MaxIccProfileBytes", operation);
                        RequireCapacity(options.MaxColorDataBytes - colorDataBytes - copiedColorDataBytes, data, "MaxColorDataBytes", operation);
                    }
                }
                if (item.StreamKind == CopiedPdfStreamKind.IndexedLookup)
                {
                    data = checked(data + item.IndexedLookupBytes);
                    if (admitting) RequireCapacity(options.MaxColorDataBytes - colorDataBytes - copiedColorDataBytes, data, "MaxColorDataBytes", operation);
                }
                if (item.StreamKind != CopiedPdfStreamKind.IccMetadata) Visit(item.Value, item.StreamKind == CopiedPdfStreamKind.IccProfile);
            }
            foreach (var scope in scopes) { charge(1); Visit(scope, false); }
            if (admitting)
            {
                var deviceCount = System.Numerics.BitOperations.PopCount((uint)(devices | colorDeviceMask | copiedColorDeviceMask));
                RequireCapacity(options.MaxColorSpaces, nonDeviceColorSpaceCount + (long)copiedColorSpaceCount + spaces + deviceCount, "MaxColorSpaces", operation);
            }
            return new(spaces, profiles, data, devices);
        }
        finally { frames = null; seen = null; names = null; release(frameStorage + seenStorage); }

        void Visit(CopiedPdfValue root, bool profileDictionary)
        {
            var depth = 1; frames![0] = new() { Value = root };
            try
            {
                while (depth != 0)
                {
                    charge(1); ref var frame = ref frames[depth - 1]; var value = frame.Value;
                    if (frame.Next == 0 && value.Kind == CopiedPdfKind.Dictionary)
                    foreach (var entry in value.Entries)
                    {
                        charge(1);
                        if (CopiedKey(entry.Name, "ColorSpace", charge))
                        {
                            var color = CopiedDereference(entry.Value, charge);
                            if (color.Kind == CopiedPdfKind.Dictionary)
                                foreach (var definition in color.Entries) { charge(1); Admit(definition.Value); }
                            else Admit(color);
                        }
                        if (profileDictionary && depth == 1 && CopiedKey(entry.Name, "Alternate", charge)) Admit(entry.Value);
                    }
                    CopiedPdfValue? child = value.Kind switch
                    {
                        CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                        CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                        _ => null
                    };
                    if (child is null) { frames[--depth] = default; continue; }
                    if (depth == frames.Length) throw ImportLimit("MaxDirectNesting");
                    frames[depth++] = new() { Value = child };
                }
            }
            finally { if (depth != 0) Array.Clear(frames, 0, depth); }
        }

        void Admit(CopiedPdfValue raw)
        {
            var value = CopiedDereference(raw, charge); var components = 0;
            if (value.Kind == CopiedPdfKind.Name)
            {
                var bit = CopiedKey(value.Bytes, "DeviceGray", charge) ? 1 : CopiedKey(value.Bytes, "DeviceRGB", charge) ? 2 : CopiedKey(value.Bytes, "DeviceCMYK", charge) ? 4 : 0;
                if (bit == 0) return;
                devices |= bit; components = bit == 1 ? 1 : bit == 2 ? 3 : 4;
            }
            else if (value.Kind == CopiedPdfKind.Array && value.Items.Length != 0)
            {
                var head = CopiedDereference(value.Items[0], charge);
                if (head.Kind != CopiedPdfKind.Name) return;
                if (CopiedKey(head.Bytes, "DeviceGray", charge) || CopiedKey(head.Bytes, "DeviceRGB", charge) || CopiedKey(head.Bytes, "DeviceCMYK", charge))
                { Admit(head); return; }
                if (CopiedKey(head.Bytes, "Pattern", charge))
                { if (value.Items.Length == 2) Admit(value.Items[1]); return; }
                if (CopiedKey(head.Bytes, "CalGray", charge)) components = 1;
                else if (CopiedKey(head.Bytes, "CalRGB", charge) || CopiedKey(head.Bytes, "Lab", charge)) components = 3;
                else if (CopiedKey(head.Bytes, "ICCBased", charge) && value.Items.Length == 2)
                {
                    var profile = CopiedDereference(value.Items[1], charge);
                    foreach (var field in profile.Entries)
                    { charge(1); if (CopiedKey(field.Name, "N", charge)) components = checked((int)CopiedDereference(field.Value, charge).Integer!.Value); }
                }
                else if (CopiedKey(head.Bytes, "Indexed", charge) && value.Items.Length == 4) components = 1;
                else if (CopiedKey(head.Bytes, "Separation", charge) && value.Items.Length == 4) components = 1;
                else if (CopiedKey(head.Bytes, "DeviceN", charge) && value.Items.Length is 4 or 5)
                    components = CopiedDereference(value.Items[1], charge).Items.Length;
                if (components == 0) return;
                for (var item = seen; item is not null; item = item.Next) { charge(1); if (ReferenceEquals(item.Value, value)) return; }
                reserve(256); seenStorage += 256; charge(1); seen = new(value, seen); spaces++;
                if (CopiedKey(head.Bytes, "Indexed", charge))
                {
                    Admit(value.Items[1]);
                    var lookup = CopiedDereference(value.Items[3], charge);
                    if (lookup.Kind == CopiedPdfKind.String)
                    {
                        PayloadData(lookup.Bytes, false);
                    }
                }
                else if (CopiedKey(head.Bytes, "Separation", charge))
                { NameData(CopiedDereference(value.Items[1], charge).Bytes); Admit(value.Items[2]); }
                else if (CopiedKey(head.Bytes, "DeviceN", charge))
                {
                    foreach (var name in CopiedDereference(value.Items[1], charge).Items)
                    { charge(1); NameData(CopiedDereference(name, charge).Bytes); }
                    Admit(value.Items[2]);
                    if (value.Items.Length == 5) Attributes(value.Items[4]);
                }
            }
            else return;
            if (!admitting) return;
            RequireCapacity(options.MaxColorComponents, components, "MaxColorComponents", operation);
            var deviceCount = System.Numerics.BitOperations.PopCount((uint)(devices | colorDeviceMask | copiedColorDeviceMask));
            RequireCapacity(options.MaxColorSpaces, nonDeviceColorSpaceCount + (long)copiedColorSpaceCount + spaces + deviceCount, "MaxColorSpaces", operation);
        }

        void NameData(byte[] bytes)
            => PayloadData(bytes, true);

        void PayloadData(byte[] bytes, bool colorant)
        {
            if (admitting && colorant) RequireCapacity(options.MaxColorantNameBytes, bytes.Length, "MaxColorantNameBytes", operation);
            for (var item = names; item is not null; item = item.Next)
            { charge(1); if (ReferenceEquals(item.Bytes, bytes)) return; }
            reserve(128); seenStorage += 128; charge(1); names = new(bytes, names);
            data = checked(data + bytes.LongLength);
            if (!admitting) return;
            RequireCapacity(options.MaxColorDataBytes - colorDataBytes - copiedColorDataBytes, data, "MaxColorDataBytes", operation);
        }

        void Attributes(CopiedPdfValue raw)
        {
            var value = CopiedDereference(raw, charge); var entries = 0L;
            foreach (var field in value.Entries)
            {
                charge(1); var content = CopiedDereference(field.Value, charge);
                if (CopiedKey(field.Name, "Colorants", charge))
                {
                    Entries(content.Entries.Length);
                    foreach (var color in content.Entries) { charge(1); NameData(color.Name); Admit(color.Value); }
                }
                else if (CopiedKey(field.Name, "Process", charge))
                {
                    foreach (var part in content.Entries)
                    {
                        charge(1);
                        if (CopiedKey(part.Name, "ColorSpace", charge)) Admit(part.Value);
                        else if (CopiedKey(part.Name, "Components", charge)) NameList(part.Value);
                    }
                }
                else if (CopiedKey(field.Name, "MixingHints", charge))
                {
                    foreach (var hint in content.Entries)
                    {
                        charge(1);
                        if (CopiedKey(hint.Name, "PrintingOrder", charge)) NameList(hint.Value);
                        else if (CopiedKey(hint.Name, "Solidities", charge) || CopiedKey(hint.Name, "DotGain", charge))
                        {
                            var dictionary = CopiedDereference(hint.Value, charge); Entries(dictionary.Entries.Length);
                            foreach (var entry in dictionary.Entries) { charge(1); NameData(entry.Name); }
                        }
                    }
                }
            }
            void Entries(int count)
            {
                entries = checked(entries + count);
                if (admitting) RequireCapacity(options.MaxColorantDefinitions, entries, "MaxColorantDefinitions", operation);
            }
            void NameList(CopiedPdfValue rawList)
            {
                var list = CopiedDereference(rawList, charge); Entries(list.Items.Length);
                foreach (var name in list.Items) { charge(1); NameData(CopiedDereference(name, charge).Bytes); }
            }
        }
    }

    private void AdmitCopiedColors(CopiedPdfBatch batch, CopiedPdfValue[] scopes, Action<long> charge,
        Action<long> reserve, Action<long> release, string operation)
    {
        var counts = CountCopiedColors(batch.Objects, scopes, charge, reserve, release, true, operation, batch.ColorDeviceMask, batch.OutputIntentSnapshotBytes);
        batch.ColorSpaces = counts.Spaces; batch.IccProfiles = counts.Profiles; batch.ColorDataBytes = counts.Data; batch.ColorDeviceMask = counts.Devices;
    }
}
