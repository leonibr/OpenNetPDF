namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void MakeCopiedFontNamesUnique(CopiedPdfBatch batch, Action<long> charge,
        Action<long> retain, Action<long> payload)
    {
        for (var index = 0; index < batch.Fonts.Length; index++)
        {
            var family = CopiedFamily(batch.Fonts[index].Font, charge);
            if (CopiedKey(CopiedField(family.Font, "Subtype", charge).Bytes, "Type1", charge)) continue;
            var name = CopiedField(family.Font, "BaseFont", charge).Bytes;
            if (!Tagged(name) || !Collision(name, family.Program)) continue;
            payload(name.Length); retain(ImportArrayStorage(name.Length, 1)); charge(name.Length);
            var replacement = new byte[name.Length]; name.CopyTo(replacement, 0);
            var serial = 0;
            while (true)
            {
                charge(1);
                if (serial >= 308_915_776) throw ImportLimit("MaxFonts");
                var number = serial++;
                for (var slot = 5; slot >= 0; slot--) { replacement[slot] = (byte)('A' + number % 26); number /= 26; }
                if (!Collision(replacement, family.Program)) break;
            }
            Replace(family.Font, "BaseFont", replacement);
            if (!ReferenceEquals(family.Font, family.Descendant)) Replace(family.Descendant, "BaseFont", replacement);
            Replace(family.Descriptor, "FontName", replacement);
        }

        bool Collision(byte[] candidate, CopiedPdfObject program)
        {
            foreach (var font in batch.Fonts)
            {
                charge(1);
                var other = CopiedFamily(font.Font, charge);
                if (CopiedKey(CopiedField(other.Font, "Subtype", charge).Bytes, "Type1", charge)) continue;
                var bytes = CopiedField(other.Font, "BaseFont", charge).Bytes;
                if (ReferenceEquals(other.Program, program) || !Tagged(bytes)) continue;
                if (SameTag(candidate, bytes, charge)) return true;
            }
            for (var prior = copiedBatches; prior is not null; prior = prior.Next)
            foreach (var font in prior.Fonts)
            {
                charge(1);
                var other = CopiedFamily(font.Font, charge);
                if (CopiedKey(CopiedField(other.Font, "Subtype", charge).Bytes, "Type1", charge)) continue;
                var bytes = CopiedField(other.Font, "BaseFont", charge).Bytes;
                if (Tagged(bytes) && SameTag(candidate, bytes, charge)) return true;
            }
            return false;
        }

        void Replace(CopiedPdfValue dictionary, string key, byte[] name)
        {
            for (var slot = 0; slot < dictionary.Entries.Length; slot++)
            {
                charge(1); var entry = dictionary.Entries[slot];
                if (!CopiedKey(entry.Name, key, charge)) continue;
                retain(128);
                dictionary.Entries[slot] = new(entry.Name, new(CopiedPdfKind.Name, bytes: name));
                return;
            }
            throw new InvalidOperationException("Validated copied font name is missing.");
        }
    }

    private bool CopiedSubsetTagInUse(ReadOnlySpan<char> tag, Action<long> charge)
    {
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        foreach (var font in batch.Fonts)
        {
            charge(1);
            var family = CopiedFamily(font.Font, charge);
            if (CopiedKey(CopiedField(family.Font, "Subtype", charge).Bytes, "Type1", charge)) continue;
            var name = CopiedField(family.Font, "BaseFont", charge).Bytes;
            if (!Tagged(name)) continue;
            var equal = true;
            for (var i = 0; i < 6; i++) { charge(1); if (name[i] != tag[i]) equal = false; }
            if (equal) return true;
        }
        if (saveSubsets is not null)
        foreach (var plan in saveSubsets)
        {
            charge(1);
            if (plan is null) continue;
            var equal = true;
            for (var i = 0; i < 6; i++) { charge(1); if (plan.Name[i] != tag[i]) equal = false; }
            if (equal) return true;
        }
        return false;
    }

    private static (CopiedPdfValue Font, CopiedPdfValue Descendant, CopiedPdfValue Descriptor, CopiedPdfObject Program)
        CopiedFamily(CopiedPdfValue value, Action<long> charge)
    {
        var font = CopiedDereference(value, charge); var descendant = font;
        var subtype = CopiedField(font, "Subtype", charge);
        if (CopiedKey(subtype.Bytes, "Type0", charge))
            descendant = CopiedDereference(CopiedField(font, "DescendantFonts", charge).Items[0], charge);
        var descriptor = CopiedField(descendant, "FontDescriptor", charge);
        var program = CopiedRawField(descriptor, CopiedKey(subtype.Bytes, "Type1", charge) ? "FontFile3" : "FontFile2", charge).Target
            ?? throw new InvalidOperationException("Validated copied font program is missing.");
        return (font, descendant, descriptor, program);
    }

    private static CopiedPdfValue CopiedField(CopiedPdfValue dictionary, string key, Action<long> charge)
        => CopiedDereference(CopiedRawField(dictionary, key, charge), charge);

    private static CopiedPdfValue CopiedRawField(CopiedPdfValue dictionary, string key, Action<long> charge)
    {
        dictionary = CopiedDereference(dictionary, charge);
        foreach (var entry in dictionary.Entries)
        { charge(1); if (CopiedKey(entry.Name, key, charge)) return entry.Value; }
        throw new InvalidOperationException("Validated copied font field is missing.");
    }

    private static CopiedPdfValue CopiedDereference(CopiedPdfValue value, Action<long> charge)
    {
        while (value.Kind == CopiedPdfKind.Reference)
        { charge(1); value = value.Target!.Value; }
        return value;
    }
    private static bool CopiedKey(byte[] bytes, string key, Action<long> charge)
    {
        charge(1); if (bytes.Length != key.Length) return false;
        for (var i = 0; i < bytes.Length; i++) { charge(1); if (bytes[i] != key[i]) return false; }
        return true;
    }
    private static bool Tagged(byte[] name)
    {
        if (name.Length < 8 || name[6] != '+') return false;
        for (var i = 0; i < 6; i++) if (name[i] is < (byte)'A' or > (byte)'Z') return false;
        return true;
    }
    private static bool SameTag(byte[] left, byte[] right, Action<long> charge)
    {
        for (var i = 0; i < 6; i++) { charge(1); if (left[i] != right[i]) return false; }
        return true;
    }
}
