namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed partial class ImportedFontAdmission
    {
        // The semantic profile comes from the source parser's actual CMap/width
        // admission, not a producer marker. This boundary independently validates
        // the copied program, descriptor, map and widths. Failure never retries a
        // different profile. Encoded streams remain unchanged in the copied graph.
        private void ValidateExplicitComposite(CopiedPdfValue font, CopiedPdfValue descendant,
            CopiedPdfValue descriptor, byte[] baseName, byte[] programBytes,
            CopiedPdfValue mapping, bool legacyProfile)
        {
            var system = Dictionary(Required(descendant, "CIDSystemInfo"));
            var registry = Dereference(Required(system, "Registry"));
            var ordering = Dereference(Required(system, "Ordering"));
            if (registry.Kind != CopiedPdfKind.String || ordering.Kind != CopiedPdfKind.String) throw Malformed();
            if (!Equal(registry.Bytes, "Adobe") || !Equal(ordering.Bytes, "Identity")
                || Integer(Required(system, "Supplement")) != 0) throw UnicodeUnsupported();

            var mapObject = RequireStream(mapping, CopiedPdfStreamKind.GlyphMap);
            Keys(Dictionary(mapObject.Value), "Length Filter DecodeParms");
            if (Integer(Required(mapObject.Value, "Length")) != mapObject.Stream!.Length) throw Malformed();
            var map = mapObject.DecodedValidation ?? mapObject.Stream;
            if (map.Length < 2 || (map.Length & 1) != 0 || map[0] != 0 || map[1] != 0) throw Malformed();
            if (map.Length > 131072) throw Limit("MaxFontCharacterCodes");

            var defaultWidth = TryGet(descendant, "DW", out var dw) ? Number(dw) : 1000d;
            var widths = ExplicitWidths(descendant);
            if (legacyProfile)
            {
                if (map.Length != 254 || defaultWidth != 1000 || widths.Count != 95) throw UnicodeUnsupported();
                for (var at = 0; at < 64; at++) { Tick(); if (map[at] != 0) throw UnicodeUnsupported(); }
                for (var code = 32; code <= 126; code++)
                { Tick(); if (!widths.ContainsKey(code)) throw UnicodeUnsupported(); }
                var fontLimits = new PdfFontOptions();
                if (programBytes.Length > fontLimits.MaxInputBytes) throw Limit("MaxInputBytes");
                Program = new FontValidation(owner, programBytes, programBytes.Length, fontLimits,
                    token, started, Work, operation, Boundary) { ExternalWork = ExternalCharge };
                try
                {
                    Program.Directory();
                    if (Program.IsCff) throw UnicodeUnsupported();
                    Program.ValidateImportedIdentity(baseName);
                    var admission = Program.LegacyReaderAdmission(baseName, map);
                    var box = Array(Required(descriptor, "FontBBox"));
                    CompareLegacyReaderDescriptor(admission, Integer(Required(descriptor, "Flags")),
                        Number(box.Items[0]), Number(box.Items[1]), Number(box.Items[2]), Number(box.Items[3]),
                        Number(Required(descriptor, "Ascent")), Number(Required(descriptor, "Descent")),
                        Number(Required(descriptor, "CapHeight")), Number(Required(descriptor, "StemV")),
                        Number(Required(descriptor, "ItalicAngle")), amount => Tick(amount), operation);
                    ulong low = 0, high = 0;
                    for (var i = 0; i < 95; i++)
                    {
                        Tick(2);
                        if (widths[i + 32] != Rounded(admission.Widths[i])) throw UnicodeUnsupported();
                        if (admission.AllowedCodes[i])
                        { if (i < 64) low |= 1UL << i; else high |= 1UL << (i - 64); }
                    }
                    GlyphInfo = new(false, admission.GlyphCount, map, admission.Subset, low, high);
                }
                finally { Work = Program.Work; }
                return;
            }

            if (programBytes.Length > 33_554_432) throw Limit("MaxFontProgramBytes");
            UnicodeTrueTypeValidationResult? validation = null;
            try
            {
                validation = UnicodeTrueTypeValidation.Validate(programBytes, programBytes.Length,
                    new PdfFontOptions { MaxInputBytes = 33_554_432, MaxSubsetBytes = 33_554_432 },
                    operation, amount => Tick(amount), ReserveAdditional, ReleaseAdditional, Boundary);
                var facts = validation.Facts;
                ValidateUnicodeReaderIdentity(baseName, facts, amount => Tick(amount), operation);
                if (!facts.CapHeight.HasValue || !facts.EstimatedStemV.HasValue) throw UnicodeUnsupported();
                var units = facts.UnitsPerEm;
                CompareDescriptor(descriptor, facts.DescriptorFlags,
                    1000m * facts.XMin / units, 1000m * facts.YMin / units,
                    1000m * facts.XMax / units, 1000m * facts.YMax / units,
                    1000m * facts.Ascent / units, 1000m * facts.Descent / units,
                    1000m * facts.CapHeight.Value / units, facts.EstimatedStemV.Value, facts.ItalicAngle);
                for (var code = 0; code < map.Length / 2; code++)
                {
                    Tick(4);
                    var gid = (map[2 * code] << 8) | map[2 * code + 1];
                    if (gid >= facts.GlyphCount) throw Malformed();
                    var width = widths.TryGetValue(code, out var selected) ? selected : defaultWidth;
                    if (width != Rounded(1000m * validation.AdvanceUnits(gid) / units)) throw UnicodeUnsupported();
                }
                foreach (var width in widths)
                { Tick(); if (width.Key >= map.Length / 2) throw UnicodeUnsupported(); }
                GlyphInfo = new(false, facts.GlyphCount, map);
                Boundary();
            }
            finally { validation?.Dispose(); }
        }

        private SortedDictionary<int, double> ExplicitWidths(CopiedPdfValue descendant)
        {
            ReserveAdditional(256);
            var result = new SortedDictionary<int, double>(Comparer<int>.Create((a, b) =>
            { Tick(); return a.CompareTo(b); }));
            if (!TryGet(descendant, "W", out var value)) return result;
            var widths = Array(value).Items;
            for (var at = 0; at < widths.Length;)
            {
                var first = Integer(widths[at++]);
                if (first is < 0 or > 65535 || at == widths.Length) throw Malformed();
                var next = Dereference(widths[at++]);
                if (next.Kind == CopiedPdfKind.Array)
                {
                    if (next.Items.Length == 0 || next.Items.Length > 65536 - first) throw Malformed();
                    foreach (var item in next.Items) Add((int)first++, Number(item));
                }
                else
                {
                    var last = Integer(next);
                    if (last < first || last > 65535 || at == widths.Length) throw Malformed();
                    var width = Number(widths[at++]);
                    for (var code = first; code <= last; code++) { Tick(); Add((int)code, width); }
                }
            }
            return result;

            void Add(int code, double width)
            {
                Tick();
                if (!result.ContainsKey(code)) ReserveAdditional(128);
                result[code] = width;
            }
        }

        private void CompareDescriptor(CopiedPdfValue descriptor, int flags,
            decimal left, decimal bottom, decimal right, decimal top,
            decimal ascent, decimal descent, decimal cap, decimal stem, decimal angle)
        {
            if (Integer(Required(descriptor, "Flags")) != flags) throw UnicodeUnsupported();
            var box = Array(Required(descriptor, "FontBBox"));
            if (box.Items.Length != 4) throw Malformed();
            if (Number(box.Items[0]) != Rounded(left) || Number(box.Items[1]) != Rounded(bottom)
                || Number(box.Items[2]) != Rounded(right) || Number(box.Items[3]) != Rounded(top)
                || Number(Required(descriptor, "Ascent")) != Rounded(ascent)
                || Number(Required(descriptor, "Descent")) != Rounded(descent)
                || Number(Required(descriptor, "CapHeight")) != Rounded(cap)
                || Number(Required(descriptor, "StemV")) != Rounded(stem)
                || Number(Required(descriptor, "ItalicAngle")) != Rounded(angle)) throw UnicodeUnsupported();
        }

        private double Rounded(decimal value)
        { Tick(); return (double)decimal.Round(value, 6, MidpointRounding.ToEven); }

        private void ReserveAdditional(long amount)
        {
            Boundary();
            if (amount < 0 || amount > owner.options.MaxAccountedStorageBytes - owner.liveStorage)
                throw Limit("MaxAccountedStorageBytes");
            owner.importOperation?.PreflightStorage(amount);
            owner.importOperation?.ChangeStorage(amount);
            owner.liveStorage += amount; AdditionalStorage += amount;
        }

        private void ReleaseAdditional(long amount)
        {
            owner.liveStorage -= amount; AdditionalStorage -= amount;
            owner.importOperation?.ChangeStorage(-amount);
        }

        private PdfException UnicodeUnsupported()
            => new("UnsupportedFeature", operation, featureId: "PDF-013");
    }
}
