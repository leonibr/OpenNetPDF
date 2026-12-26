namespace OpenNetPdf;

internal static partial class IccProfileData
{
    internal static IccProfileFacts Validate(ReadOnlyMemory<byte> profile, IccProfileBudget budget)
    {
        budget.Enter();
        try
        {
            const long readerStorage = 1024;
            budget.Reserve(readerStorage);
            try
            {
                using var reader = new Reader(profile, budget);
                reader.ReadEnvelope();
                return reader.ReadRoles();
            }
            finally { budget.Release(readerStorage); }
        }
        finally { budget.Leave(); }
    }

    private sealed partial class Reader
    {
        internal IccProfileFacts ReadRoles()
        {
            var curves = 0; var invertibleCurves = 0; var columns = 0;
            var forward = 0; var reverse = 0; var gamut = false;
            foreach (var tag in tags)
            {
                budget.Work(); var signature = tag.Signature;
                var curve = signature == Sig("kTRC") ? 8 : signature == Sig("rTRC") ? 1
                    : signature == Sig("gTRC") ? 2 : signature == Sig("bTRC") ? 4 : 0;
                if (curve != 0)
                {
                    curves |= curve;
                    if (Curve(tag)) invertibleCurves |= curve;
                    continue;
                }
                var column = signature == Sig("rXYZ") ? 1 : signature == Sig("gXYZ") ? 2
                    : signature == Sig("bXYZ") ? 4 : 0;
                if (column != 0) { Xyz(tag, true); columns |= column; continue; }
                var toPcs = signature == Sig("A2B0") ? 1 : signature == Sig("A2B1") ? 2
                    : signature == Sig("A2B2") ? 4 : 0;
                var fromPcs = signature == Sig("B2A0") ? 1 : signature == Sig("B2A1") ? 2
                    : signature == Sig("B2A2") ? 4 : 0;
                if (toPcs != 0 || fromPcs != 0)
                {
                    DirectionLut(tag, toPcs != 0 ? components : 3, toPcs != 0 ? 3 : components,
                        fromPcs != 0, toPcs != 0);
                    forward |= toPcs; reverse |= fromPcs; continue;
                }
                if (signature == Sig("gamt"))
                { DirectionLut(tag, 3, 1, true, false); gamut = true; continue; }
                if (signature == Sig("pre0") || signature == Sig("pre1") || signature == Sig("pre2"))
                { DirectionLut(tag, 3, 3, true, true); continue; }
                Metadata(tag);
            }
            _ = Required("desc"); _ = Required("cprt"); var white = Required("wtpt");
            if (major == 4 && profileClass == Sig("mntr")
                && (Word(white, 8) != 0xF6D6 || Word(white, 12) != 0x10000 || Word(white, 16) != 0xD32D))
                throw budget.Malformed(white.Offset);

            var grayModel = components == 1 && (curves & 8) != 0 && profileClass != Sig("spac");
            var rgbModel = components == 3 && (curves & 7) == 7 && columns == 7
                && pcs == Sig("XYZ ") && (profileClass == Sig("scnr") || profileClass == Sig("mntr"));
            if (profileClass == Sig("spac"))
            {
                _ = Required("A2B0"); _ = Required("B2A0");
            }
            else if (profileClass == Sig("prtr") && !grayModel)
            {
                if (forward != 7 || reverse != 7 || !gamut) throw budget.Malformed(128);
            }
            else if (!grayModel && !rgbModel)
            {
                _ = Required("A2B0");
                if (profileClass == Sig("mntr")) _ = Required("B2A0");
            }
            var modelInverse = grayModel && (invertibleCurves & 8) != 0
                || rgbModel && (invertibleCurves & 7) == 7 && InvertibleRgbMatrix();
            renderModelInverse=modelInverse;
            return new(major, minor, components, (forward & 1) != 0 || grayModel || rgbModel,
                (reverse & 1) != 0 || modelInverse, profileClass == Sig("prtr"), grayModel || rgbModel);
        }

        private void DirectionLut(Tag tag, int inputs, int outputs, bool reverse, bool pcsOutput)
        {
            var type = Word(tag, 0);
            if (type == Sig(reverse ? "mAB " : "mBA ")) throw budget.Unsupported(tag.Offset);
            Lut(tag, inputs, outputs, reverse && pcs == Sig("XYZ "), pcsOutput && pcs == Sig("Lab "));
        }

        private bool InvertibleRgbMatrix()
        {
            var red = Required("rXYZ"); var green = Required("gXYZ"); var blue = Required("bXYZ");
            var a = (Int128)I32(At(red, 8, 4)); var b = (Int128)I32(At(green, 8, 4)); var c = (Int128)I32(At(blue, 8, 4));
            var d = (Int128)I32(At(red, 12, 4)); var e = (Int128)I32(At(green, 12, 4)); var f = (Int128)I32(At(blue, 12, 4));
            var g = (Int128)I32(At(red, 16, 4)); var h = (Int128)I32(At(green, 16, 4)); var i = (Int128)I32(At(blue, 16, 4));
            budget.Work(32);
            return a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g) != 0;
        }
    }
}
