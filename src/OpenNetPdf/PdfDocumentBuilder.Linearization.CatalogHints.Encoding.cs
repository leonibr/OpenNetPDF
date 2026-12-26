namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct LinearizationCatalogOffsets(long? Outline = null, long? Destinations = null,
        long? Forms = null, long? Structure = null, long? Labels = null, long? EmbeddedFiles = null)
    {
        internal string Header(Func<long, string> number)
            => (Outline is { } o ? " /O " + number(o) : "")
                + (Destinations is { } e ? " /E " + number(e) : "")
                + (Forms is { } v ? " /V " + number(v) : "")
                + (Structure is { } c ? " /C " + number(c) : "")
                + (Labels is { } l ? " /L " + number(l) : "")
                + (EmbeddedFiles is { } b ? " /B " + number(b) : "");
    }

    private static LinearizationCatalogOffsets WriteLinearizationCatalogHints(ref LinearizationHintBits bits,
        LinearizationCatalogPlan catalog, int identifierBits)
    {
        long? outline = null, destinations = null, forms = null, structure = null, labels = null, embedded = null;
        for (int kind = 0; kind < 5; kind++)
        {
            string key = kind == 0 ? "O" : kind == 1 ? "E" : kind == 2 ? "V" : kind == 3 ? "C" : "L";
            for (int at = 0; at < catalog.Count; at++)
            {
                bits.Work(1); var family = catalog.Families[at]; if (family.Key != key) continue;
                bits.Align(); long offset = bits.Bytes;
                if (kind == 0) outline = offset; else if (kind == 1) destinations = offset;
                else if (kind == 2) forms = offset; else if (kind == 3) structure = offset; else labels = offset;
                WriteLinearizationGenericHint(ref bits, family.Group);
                if (kind is 2 or 3)
                {
                    uint greatest = 0;
                    foreach (int reference in family.Shared) { bits.Work(1); greatest = Math.Max(greatest, (uint)reference); }
                    int width = LinearizationBits(greatest);
                    bits.Put((uint)family.Shared.Length, 32); bits.Put((uint)width, 16);
                    foreach (int reference in family.Shared) bits.Put((uint)reference, width);
                }
                bits.Align(); break;
            }
        }
        int groups = 0; uint maxObject = 0, maxCount = 0, maxLength = 0, maxShared = 0;
        LinearizationGroupHint first = default;
        for (int at = 0; at < catalog.Count; at++)
        {
            bits.Work(1); var family = catalog.Families[at]; if (family.Key != "B") continue;
            groups++;
            // Target's relocated number is frozen alongside its actual group.
            maxObject = Math.Max(maxObject, family.StreamNumber);
            maxCount = Math.Max(maxCount, family.Group.Objects); maxLength = Math.Max(maxLength, family.Group.Length);
            maxShared = Math.Max(maxShared, (uint)family.Shared.Length);
            if (first.Objects == 0 && family.Group.Objects != 0) first = family.Group;
        }
        if (groups != 0)
        {
            bits.Align(); embedded = bits.Bytes;
            int objectBits = LinearizationBits(maxObject), countBits = LinearizationBits(maxCount),
                lengthBits = LinearizationBits(maxLength), sharedBits = LinearizationBits(maxShared);
            bits.Put(first.FirstObject, 32); bits.Put(first.Offset, 32); bits.Put((uint)groups, 32);
            bits.Put((uint)objectBits, 16); bits.Put((uint)countBits, 16);
            bits.Put((uint)lengthBits, 16); bits.Put((uint)sharedBits, 16);
            // F.12 is field-major, including the shared identifier lists.
            for (int field = 0; field < 5; field++)
                for (int at = 0; at < catalog.Count; at++)
                {
                    bits.Work(1); var family = catalog.Families[at]; if (family.Key != "B") continue;
                    if (field == 0) bits.Put(family.StreamNumber, objectBits);
                    else if (field == 1) bits.Put(family.Group.Objects, countBits);
                    else if (field == 2) bits.Put(family.Group.Length, lengthBits);
                    else if (field == 3) bits.Put((uint)family.Shared.Length, sharedBits);
                    else foreach (int reference in family.Shared) bits.Put((uint)reference, identifierBits);
                }
            bits.Align();
        }
        return new(outline, destinations, forms, structure, labels, embedded);
    }

    private static void WriteLinearizationGenericHint(ref LinearizationHintBits bits, LinearizationGroupHint group)
    {
        bits.Put(group.FirstObject, 32); bits.Put(group.Offset, 32);
        bits.Put(group.Objects, 32); bits.Put(group.Length, 32);
    }
}
