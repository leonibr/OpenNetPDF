namespace OpenNetPdf;

internal static partial class IccProfileData
{
    private sealed partial class Reader
    {
        private readonly record struct Interval(int Start, int End);

        // Called even for transforms unused by the selected matrix/TRC role.
        // Nothing is interpolated or expanded into a numeric grid.
        private void Lut(Tag tag, int inputChannels, int outputChannels, bool xyzInput, bool labOutput)
        {
            var type = Word(tag, 0);
            if (type == Sig("mAB ") || type == Sig("mBA "))
            {
                if (major != 4) throw budget.Unsupported(tag.Offset);
                MultiStageLut(tag, inputChannels, outputChannels, type == Sig("mBA "));
                return;
            }
            if (type != Sig("mft1") && type != Sig("mft2")) throw budget.Unsupported(tag.Offset);
            var precision = type == Sig("mft1") ? 1 : 2;
            At(tag, 0, precision == 1 ? 48 : 52);
            var inputs = Byte(At(tag, 8, 1)); var outputs = Byte(At(tag, 9, 1)); var grid = Byte(At(tag, 10, 1));
            if (inputs != inputChannels || outputs != outputChannels || inputs is < 1 or > 15 || outputs is < 1 or > 15 || grid < 2)
                throw budget.Malformed(tag.Offset + 8);
            Zero(At(tag, 11, 1), 1); budget.Entries(9);
            for (var i = 0; i < 9; i++)
            {
                var value = I32(At(tag, 12 + 4 * i, 4));
                if (!xyzInput && value != (i % 4 == 0 ? 65536 : 0)) throw budget.Malformed(tag.Offset + 12 + i * 4);
            }
            var inputEntries = precision == 1 ? 256 : Half(tag, 48);
            var outputEntries = precision == 1 ? 256 : Half(tag, 50);
            if (inputEntries is < 2 or > 4096 || outputEntries is < 2 or > 4096) throw budget.Malformed(tag.Offset);
            long clut = outputs;
            for (var i = 0; i < inputs; i++) clut = GridProduct(clut, grid);
            var oneDimensional = (long)inputs * inputEntries + (long)outputs * outputEntries;
            if (clut > budget.Limits.MaxIccTableEntries - oneDimensional) throw budget.Limit("MaxIccTableEntries");
            var entries = oneDimensional + clut;
            budget.Entries(entries);
            var header = precision == 1 ? 48 : 52;
            if (entries > (tag.Length - header) / precision) throw budget.Malformed(tag.Offset);
            Size(tag, header + entries * precision);
            // Each bit pattern is a valid unsigned sample; bounds and aggregate
            // work suffice without allocating or evaluating the tables.
            budget.Work(entries);
            if (precision == 2 && labOutput)
            {
                var firstOutput = header + 2L * ((long)inputs * inputEntries + clut);
                for (var i = 0; i < outputEntries; i++)
                    if (Half(tag, firstOutput + 2L * i) > 0xFF00)
                        throw budget.Malformed(tag.Offset + (int)firstOutput + 2 * i);
            }
        }

        private long GridProduct(long product, int factor)
        {
            budget.Work();
            if (factor < 2) throw budget.Malformed();
            if (product > budget.Limits.MaxIccTableEntries / factor) throw budget.Limit("MaxIccTableEntries");
            return product * factor;
        }

        private void MultiStageLut(Tag tag, int inputs, int outputs, bool reverse)
        {
            At(tag, 0, 32);
            if (Byte(At(tag, 8, 1)) != inputs || Byte(At(tag, 9, 1)) != outputs
                || inputs is < 1 or > 15 || outputs is < 1 or > 15) throw budget.Malformed(tag.Offset);
            Zero(At(tag, 10, 2), 2);
            Span<int> offsets = stackalloc int[5];
            Span<Interval> intervals = stackalloc Interval[5]; var intervalCount = 0;
            for (var i = 0; i < offsets.Length; i++)
            {
                var offset = Word(tag, 12 + i * 4);
                if (offset != 0 && (offset < 32 || (offset & 3) != 0 || offset >= tag.Length)) throw budget.Malformed(tag.Offset);
                offsets[i] = (int)offset;
            }
            // B; M/Matrix/B; A/CLUT/B; or A/CLUT/M/Matrix/B.
            if (offsets[0] == 0 || (offsets[1] == 0) != (offsets[2] == 0)
                || (offsets[3] == 0) != (offsets[4] == 0)
                || offsets[3] == 0 && inputs != outputs) throw budget.Malformed(tag.Offset);
            if (offsets[1] != 0 && (reverse ? inputs : outputs) != 3) throw budget.Malformed(tag.Offset);
            for (var stage = 0; stage < 5; stage++)
            {
                if (offsets[stage] == 0) continue;
                var start = offsets[stage]; int end;
                if (stage == 1)
                {
                    At(tag, start, 48); budget.Entries(12);
                    for (var i = 0; i < 12; i++) _ = I32(At(tag, start + i * 4, 4));
                    end = start + 48;
                }
                else if (stage == 3)
                {
                    At(tag, start, 20); long entries = outputs;
                    for (var i = 0; i < 16; i++)
                    {
                        var grid = Byte(At(tag, start + i, 1));
                        if (i < inputs) entries = GridProduct(entries, grid);
                        else if (grid != 0) throw budget.Malformed(tag.Offset + start + i);
                    }
                    var precision = Byte(At(tag, start + 16, 1));
                    if (precision is not (1 or 2)) throw budget.Malformed(tag.Offset + start + 16);
                    Zero(At(tag, start + 17, 3), 3); budget.Entries(entries);
                    if (entries > (tag.Length - start - 20L) / precision) throw budget.Malformed(tag.Offset + start);
                    At(tag, start, 20 + entries * precision); budget.Work(entries);
                    end = (int)(start + 20 + entries * precision);
                }
                else
                {
                    var curves = stage == 4 ? (reverse ? outputs : inputs) : (reverse ? inputs : outputs);
                    end = CurveSet(tag, start, curves);
                }
                for (var i = 0; i < intervalCount; i++)
                {
                    budget.Work(); var other = intervals[i];
                    if (start < other.End && other.Start < end && !(start == other.Start && end == other.End))
                        throw budget.Malformed(tag.Offset + start);
                }
                intervals[intervalCount++] = new(start, end);
            }
        }

        private int CurveSet(Tag parent, int start, int count)
        {
            var at = start;
            for (var i = 0; i < count; i++)
            {
                budget.Work(); At(parent, at, 12);
                var type = Word(parent, at); long size;
                if (type == Sig("curv")) size = 12L + 2L * Word(parent, at + 8);
                else if (type == Sig("para"))
                {
                    var parameters = Half(parent, at + 8) switch { 0 => 1, 1 => 3, 2 => 4, 3 => 5, 4 => 7, _ => 0 };
                    if (parameters == 0) throw budget.Unsupported(parent.Offset + at);
                    size = 12 + 4 * parameters;
                }
                else throw budget.Unsupported(parent.Offset + at);
                At(parent, at, size);
                Zero(parent.Offset + at + 4, 4);
                _ = Curve(new(0, parent.Offset + at, (int)size));
                var padded = (int)((size + 3) / 4 * 4); At(parent, at, padded);
                Zero(parent.Offset + at + (int)size, padded - (int)size); at += padded;
            }
            return at;
        }
    }
}
