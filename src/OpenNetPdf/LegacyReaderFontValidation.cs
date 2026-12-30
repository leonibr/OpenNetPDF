using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    internal sealed record LegacyReaderFontAdmission(bool Subset, int GlyphCount, int UnitsPerEm,
        int Flags, decimal Left, decimal Bottom, decimal Right, decimal Top,
        decimal Ascent, decimal Descent, decimal Angle, decimal? CapHeight, decimal? StemV,
        decimal[] Widths, bool[] AllowedCodes);

    internal static void ValidateReaderLegacyProgram(byte[] bytes, ReaderBudget budget,
        byte[] pdfName, byte[] cidMap, Action<LegacyReaderFontAdmission> consume)
    {
        const long temporary = 12288;
        budget.Storage(temporary);
        FontValidation? validation = null;
        long externalStorage = 0;
        bool extraction = budget.OperationName == "GetPageTextAsync";
        using var owner = new PdfDocumentBuilder(new PdfBuildOptions
        {
            MaxAccountedStorageBytes = budget.Limits.MaxAccountedStorageBytes,
            MaxWorkPerOperation = budget.Limits.MaxWorkPerOperation,
            MaxLifetimeWork = budget.Limits.MaxLifetimeWork, Deadline = budget.Limits.Deadline
        });
        try
        {
            bool buffered = budget.CanBufferTextExtraction && budget.Source.GetType() == typeof(FileStream);
            validation = new(owner, bytes, bytes.Length, new PdfFontOptions(), budget.Token,
                Stopwatch.GetTimestamp(), 0, budget.OperationName, buffered ? null : CheckFontValidation)
            {
                Extraction = buffered ? budget : null,
                ExternalWork = amount => budget.Work(amount),
                ExternalStorage = amount =>
                {
                    if (amount >= 0) budget.Storage(amount); else budget.ReleaseStorage(-amount);
                    externalStorage += amount;
                }
            };
            validation.Directory();
            if (validation.IsCff) throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-013");
            validation.ValidateImportedIdentity(pdfName);
            var admission = validation.LegacyReaderAdmission(pdfName, cidMap);
            if (extraction) budget.Check();
            consume(admission);
        }
        finally
        {
            budget.ReleaseStorage(externalStorage);
            if (validation is not null) owner.liveStorage -= validation.Storage;
            budget.ReleaseStorage(temporary);
        }

        void CheckFontValidation()
        {
            // Validation reads the owned font array. Retain the reader's
            // cancellation and deadline checks during this CPU-only phase.
            if (extraction) budget.CheckBuffered();
            else budget.Check();
        }
    }

    private sealed partial class FontValidation
    {
        internal LegacyReaderFontAdmission LegacyReaderAdmission(byte[] pdfName, byte[] cidMap)
        {
            if (cidMap.Length != 254) throw Unsupported(0);
            var subset = pdfName.Length > 7 && pdfName[6] == '+';
            var head = Table(tableCount, 0x68656164).Begin;
            var os2 = Table(tableCount, 0x4f532f32).Begin;
            var post = Table(tableCount, 0x706f7374).Begin;
            var hmtx = Table(tableCount, 0x686d7478).Begin;
            var metrics = UInt16(Table(tableCount, 0x68686561).Begin + 34);
            var units = UInt16(head + 18);
            if (subset && (UInt16(os2 + 8) & 0x0300) != 0) throw Unsupported(os2 + 8);
            if (subset)
            {
                // Directory has validated all Unicode format4 maps and their
                // agreement. Only the original ASCII subset's sparse domain is selected.
                var segments = UInt16(unicodeMap + 6) / 2;
                for (var i = 0; i < segments; i++)
                {
                    var first = UInt16(unicodeMap + 16 + 2 * segments + 2 * i);
                    var last = UInt16(unicodeMap + 14 + 2 * i);
                    for (var scalar = (int)first; scalar <= last; scalar++)
                    {
                        ChargeValidation(1);
                        if (scalar is < 32 or > 126 && MappedGlyph(unicodeMap, scalar) != 0) throw Unsupported(unicodeMap);
                    }
                }
            }
            var ascent = unchecked((short)UInt16(os2 + 68));
            var descent = unchecked((short)UInt16(os2 + 70));
            if (ascent <= 0 || descent > 0) throw Unsupported(os2 + 68);
            var angle = unchecked((int)UInt32(post + 4)) / 65536m;
            if ((angle != 0) != ((UInt16(os2 + 62) & 1) != 0)) throw Malformed(os2 + 62);
            decimal? cap = null, stem = null;
            FontMetrics? complete = null;
            if (!subset || MappedGlyph(unicodeMap, 72) != 0)
            {
                // A retained H must satisfy the original derivation. An invalid
                // present witness never retries the missing-witness branch.
                complete = Metrics(); cap = complete.CapHeight; stem = complete.StemV;
            }
            else if (UInt16(os2) >= 2)
            {
                var retainedCap = unchecked((short)UInt16(os2 + 88));
                if (retainedCap < 0) throw Unsupported(os2 + 88);
                if (retainedCap > 0) cap = retainedCap * 1000m / units;
            }
            Reserve(512 + ArrayStorage(95, sizeof(bool)) + ArrayStorage(95, 16));
            var allowed = new bool[95]; var widths = new decimal[95];
            for (var at = 0; at < 64; at++) { ChargeValidation(1); if (cidMap[at] != 0) throw Malformed(at); }
            for (var i = 0; i < 95; i++)
            {
                ChargeValidation(4);
                var code = i + 32; var gid = (cidMap[2 * code] << 8) | cidMap[2 * code + 1];
                if (gid >= glyphCount) throw Malformed(0);
                var mapped = MappedGlyph(unicodeMap, code);
                if ((mapped != 0 || !subset) && mapped != gid) throw Unsupported(unicodeMap);
                allowed[i] = mapped != 0 && mapped == gid;
                widths[i] = UInt16(hmtx + 4 * Math.Min(gid, metrics - 1)) * 1000m / units;
            }
            var flags = complete?.Flags ?? ((UInt32(post + 12) != 0 ? 1 : 0) | (angle != 0 ? 64 : 0));
            return new(subset, glyphCount, units, flags,
                unchecked((short)UInt16(head + 36)) * 1000m / units,
                unchecked((short)UInt16(head + 38)) * 1000m / units,
                unchecked((short)UInt16(head + 40)) * 1000m / units,
                unchecked((short)UInt16(head + 42)) * 1000m / units,
                ascent * 1000m / units, descent * 1000m / units, angle, cap, stem, widths, allowed);
        }
    }

    internal static bool LegacyReaderCodeAllowed(int code, ulong low, ulong high)
    {
        if (code is < 32 or > 126) return false;
        var bit = code - 32;
        return bit < 64 ? (low & (1UL << bit)) != 0 : (high & (1UL << (bit - 64))) != 0;
    }

    internal static void CompareLegacyReaderDescriptor(LegacyReaderFontAdmission actual, long flags,
        double left, double bottom, double right, double top, double ascent, double descent,
        double cap, double stem, double angle, Action<long> work, string operation)
    {
        if (ascent != N(actual.Ascent) || descent != N(actual.Descent) || angle != N(actual.Angle)) throw Unsupported();
        if (!actual.Subset)
        {
            if (flags != actual.Flags || left != N(actual.Left) || bottom != N(actual.Bottom)
                || right != N(actual.Right) || top != N(actual.Top)) throw Unsupported();
        }
        else
        {
            work(1);
            if ((flags & ~(1L | 4 | 32 | 64)) != 0 || ((flags & 4) != 0) == ((flags & 32) != 0)
                || (flags & (1 | 64)) != (actual.Flags & (1 | 64))) throw Unsupported();
            var minimum = N(-32768m * 1000 / actual.UnitsPerEm);
            var maximum = N(32767m * 1000 / actual.UnitsPerEm);
            if (!Coordinate(left) || !Coordinate(bottom) || !Coordinate(right) || !Coordinate(top)
                || left > N(actual.Left) || bottom > N(actual.Bottom)
                || right < N(actual.Right) || top < N(actual.Top)) throw Unsupported();

            bool Coordinate(double value) => value >= minimum && value <= maximum && value == N((decimal)value);
        }
        if (actual.CapHeight is { } derivedCap)
        { if (cap != N(derivedCap)) throw Unsupported(); }
        else if (cap <= 0 || cap > N(32767m * 1000 / actual.UnitsPerEm) || cap != N((decimal)cap)) throw Unsupported();
        if (actual.StemV is { } derivedStem)
        { if (stem != N(derivedStem)) throw Unsupported(); }
        else
        {
            work(1);
            var maximum = (double)decimal.Round(65535m * 1000 / actual.UnitsPerEm, 0, MidpointRounding.AwayFromZero);
            if (!double.IsFinite(stem) || stem < 0 || stem > maximum || stem != Math.Truncate(stem)) throw Unsupported();
        }
        double N(decimal value) { work(1); return (double)decimal.Round(value, 6, MidpointRounding.ToEven); }
        PdfException Unsupported() => new("UnsupportedFeature", operation, featureId: "PDF-013");
    }

    internal static void ValidateUnicodeReaderIdentity(byte[] pdfName, UnicodeTrueTypeFontFacts facts,
        Action<long> work, string operation)
    {
        var pdfStart = Offset(pdfName.Length, true); var programStart = Offset(facts.Name.Length, false);
        if (pdfStart == 0 && programStart != 0) throw Unsupported();
        if ((pdfStart != 0 || programStart != 0) && (facts.EmbeddingRights & 0x0300) != 0) throw Unsupported();
        if (pdfName.Length - pdfStart != facts.Name.Length - programStart) throw Unsupported();
        for (var i = 0; i < pdfName.Length - pdfStart; i++)
        { work(1); if (pdfName[pdfStart + i] != facts.Name[programStart + i]) throw Unsupported(); }

        int Offset(int length, bool pdf)
        {
            if (length == 0) throw Unsupported();
            var plus = -1;
            for (var i = 0; i < length; i++)
            {
                work(1); var c = pdf ? (char)pdfName[i] : facts.Name[i];
                if (c < 33 || c > 126 || c is '[' or ']' or '(' or ')' or '{' or '}' or '<' or '>' or '/' or '%') throw Unsupported();
                if (c == '+') { if (plus != -1) throw Unsupported(); plus = i; }
            }
            if (plus == -1) return 0;
            if (plus != 6 || length <= 7) throw Unsupported();
            for (var i = 0; i < 6; i++)
            { work(1); var c = pdf ? (char)pdfName[i] : facts.Name[i]; if (c is < 'A' or > 'Z') throw Unsupported(); }
            return 7;
        }
        PdfException Unsupported() => new("UnsupportedFeature", operation, featureId: "PDF-013");
    }
}
