namespace OpenNetPdf;

internal static partial class IccProfileData
{
    private sealed partial class Reader
    {
        private void Chromaticity(Tag tag)
        {
            Type(tag, "chrm"); var count = Half(tag, 8); var kind = Half(tag, 10);
            if (count != components || count == 0) throw budget.Malformed(tag.Offset + 8);
            if (kind > 4) throw budget.Unsupported(tag.Offset + 10);
            if (kind != 0 && count != 3) throw budget.Malformed(tag.Offset + 8);
            Size(tag, 12L + 8L * count); budget.Entries(2L * count);
            ReadOnlySpan<int> coordinates = kind switch
            {
                1 => [640, 330, 300, 600, 150, 60],
                2 => [630, 340, 310, 595, 155, 70],
                3 => [640, 330, 290, 600, 150, 60],
                4 => [625, 340, 280, 605, 155, 70],
                _ => []
            };
            for (var i = 0; i < count * 2; i++)
            {
                var value = Word(tag, 12L + 4L * i);
                if (kind != 0 && value != decimal.Round(coordinates[i] * 65536m / 1000m))
                    throw budget.Malformed(tag.Offset + 12 + 4 * i);
            }
        }

        private void Measurement(Tag tag)
        {
            Type(tag, "meas"); Size(tag, 36); budget.Entries(7);
            if (Word(tag, 8) > 2 || Word(tag, 24) > 2 || Word(tag, 28) > 65536 || Word(tag, 32) > 8)
                throw budget.Malformed(tag.Offset);
            for (var i = 0; i < 3; i++) _ = I32(At(tag, 12 + i * 4, 4));
        }

        private void Viewing(Tag tag)
        {
            Type(tag, "view"); Size(tag, 36); budget.Entries(7);
            for (var i = 0; i < 6; i++) _ = I32(At(tag, 8 + i * 4, 4));
            if (Word(tag, 32) > 8) throw budget.Malformed(tag.Offset + 32);
            if (Find("lumi") is { } luminance)
            {
                Xyz(luminance, true);
                if (Word(luminance, 12) != Word(tag, 12)) throw budget.Malformed(tag.Offset + 12);
            }
        }

        private void ProfileText(Tag tag, bool copyright = false)
        {
            if (major == 4) Localized(tag);
            else if (copyright) Text(tag);
            else Description(tag);
        }

        // An inert, optional metadata tag may retain an opaque bounded payload.
        // Standard rendering-affecting signatures are never routed here.
        private void Metadata(Tag tag)
        {
            var signature = tag.Signature;
            if (signature == Sig("chrm")) { Chromaticity(tag); return; }
            if (signature == Sig("meas")) { Measurement(tag); return; }
            if (signature == Sig("view")) { Viewing(tag); return; }
            if (signature == Sig("chad")) { Adaptation(tag); return; }
            if (signature == Sig("wtpt") || signature == Sig("bkpt") || signature == Sig("lumi"))
            { Xyz(tag, true); return; }
            if (signature == Sig("desc") || signature == Sig("dmnd") || signature == Sig("dmdd") || signature == Sig("vued")
                || major == 2 && signature == Sig("scrd"))
            { ProfileText(tag); return; }
            if (signature == Sig("cprt")) { ProfileText(tag, true); return; }
            if (signature == Sig("targ")) { Text(tag); return; }
            if (signature == Sig("tech")) { Type(tag, "sig "); Size(tag, 12); _ = Word(tag, 8); return; }
            if (signature == Sig("calt")) { Type(tag, "dtim"); Size(tag, 20); Date(At(tag, 8, 12)); return; }
            // Unsupported standard transform/adjustment structures cannot become
            // opaque metadata merely because they are unused by today's role.
            if (signature == Sig("bfd ") || signature == Sig("clro") || signature == Sig("clrt")
                || signature == Sig("clot") || signature == Sig("resp") || signature == Sig("ncl2")
                || signature == Sig("ncol") || signature == Sig("ps2s") || signature == Sig("ps2i")
                || signature == Sig("psd0") || signature == Sig("psd1") || signature == Sig("psd2")
                || signature == Sig("psd3") || signature == Sig("scrn") || signature == Sig("vcgt")
                || signature == Sig("crdi") || signature == Sig("devs") || signature == Sig("pseq") || signature == Sig("psid")
                || signature == Sig("meta") || signature == Sig("rig0") || signature == Sig("rig2")
                || major == 4 && signature == Sig("scrd")
                || signature == Sig("cicp") || signature == Sig("cept") || signature == Sig("c2sp")
                || signature == Sig("D2B0") || signature == Sig("D2B1") || signature == Sig("D2B2")
                || signature == Sig("D2B3") || signature == Sig("B2D0") || signature == Sig("B2D1")
                || signature == Sig("B2D2") || signature == Sig("B2D3")) throw budget.Unsupported(tag.Offset);
            // Type envelopes for private tags were bounded and reserved fields
            // checked before this dispatch. They are never interpreted or invoked.
            budget.Work();
        }
    }
}
