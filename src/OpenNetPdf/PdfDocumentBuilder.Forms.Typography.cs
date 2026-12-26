namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record FormTypographyPlan(PdfFormAppearanceStyle Appearance, PdfFormTextStyle Text,
        PdfFont[] Fonts, ParagraphShapingFont[] Descriptors, ParagraphShapingStyle[] Spans,
        FontUse[] Uses, CopiedPdfValue[] References);

    private sealed class FormTypographyContext : IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        private readonly FormAppearanceCandidate c;
        private readonly List<(PdfFont Font, UnicodeTrueTypeValidationResult Metadata, bool Owned)> admissions = [];
        private long cacheStorage, programBytes;
        private bool disposed;
        internal readonly ParagraphShapingSettings Settings;
        internal readonly FormTextLayoutBudget Budget;
        internal FormTypographyContext(PdfDocumentBuilder owner, FormAppearanceCandidate c)
        {
            this.owner = owner; this.c = c; c.Reserve(1024); cacheStorage = 1024;
            Settings = new() { Direction = ParagraphBidiDirection.FirstStrong,
                MaxInputCodeUnits = owner.options.MaxTextCodeUnitsPerRun, MaxSpans = 256, MaxLines = 256,
                MaxRuns = 512, MaxFontTrials = 4096, MaxOutputGlyphs = 8192,
                MaxWork = Math.Min(10_000_000, owner.options.MaxWorkPerOperation),
                MaxStorage = Math.Min(16_777_216, owner.options.MaxAccountedStorageBytes) };
            Budget = FormTextLayoutBudget.Create(Settings, c.Work, c.Reserve, c.Release, c.Operation.Check,
                name => ContentLimit(name, c.Operation.Name));
        }
        internal UnicodeTrueTypeValidationResult Metadata(PdfFont font)
        {
            foreach (var item in admissions) { c.Work(); if (ReferenceEquals(item.Font, font)) return item.Metadata; }
            RequireCapacity(33_554_432, font.Length, "MaxFontProgramBytes", c.Operation.Name);
            RequireCapacity(67_108_864, checked(programBytes + font.Length), "MaxFontProgramBytes", c.Operation.Name);
            var metadata = font.Unicode ?? UnicodeTrueTypeValidation.Validate(font.ProgramBytes, font.Length, font.Options,
                c.Operation.Name, c.Work, c.Reserve, c.Release, c.Operation.Check);
            bool owned = font.Unicode is null;
            try
            {
                if (metadata.Facts.CapHeight is null || metadata.Facts.EstimatedStemV is null) throw c.Unsupported();
                if (admissions.Count == admissions.Capacity)
                {
                    int capacity = checked(Math.Max(4, admissions.Capacity * 2));
                    long previous = admissions.Capacity == 0 ? 0 : ImportArrayStorage(admissions.Capacity, 32);
                    long next = ImportArrayStorage(capacity, 32); c.Reserve(next); admissions.Capacity = capacity;
                    c.Release(previous); cacheStorage = checked(cacheStorage + next - previous);
                }
                admissions.Add((font, metadata, owned)); programBytes += font.Length; return metadata;
            }
            catch { if (owned) metadata.Dispose(); throw; }
        }
        internal FormTypographyPlan Prepare(PdfFormAppearanceStyle appearance, PdfFormTextStyle textStyle, string text,
            Func<PdfFont, (FontUse Use, CopiedPdfValue Reference)> bind)
        {
            var explicitSpans = appearance.FontSpans;
            if (explicitSpans is not null && (appearance.Profile != PdfParagraphTextProfile.Latin || appearance.FallbackFonts.Count != 0))
                throw new ArgumentException("Font spans conflict with the single-style profile.", "options");
            int count = explicitSpans?.Count ?? (text.Length == 0 ? 0 : 1);
            RequireCapacity(256, count, "MaxFontSpans", c.Operation.Name);
            var declared = new List<PdfFont>(); c.Reserve(64);
            int Index(PdfFont font)
            {
                for (int i = 0; i < declared.Count; i++) { c.Work(); if (ReferenceEquals(declared[i], font)) return i; }
                if (declared.Count == declared.Capacity) { int capacity = checked(Math.Max(4, declared.Capacity * 2)); c.Reserve(ImportArrayStorage(capacity, IntPtr.Size)); declared.Capacity = capacity; }
                c.Work(); declared.Add(font); return declared.Count - 1;
            }
            Index(textStyle.Font); var spans = c.Array<ParagraphShapingStyle>(count, 32); int previous = 0;
            for (int s = 0; s < count; s++)
            {
                c.Node(); var span = explicitSpans?[s];
                int start = span?.Utf16Start ?? 0, length = span?.Utf16Length ?? text.Length;
                var primary = span?.Font ?? textStyle.Font; var profile = span?.Profile ?? appearance.Profile;
                var fallbacks = span?.FallbackFonts ?? appearance.FallbackFonts;
                if (start != previous || length <= 0 || length > text.Length - previous || !Enum.IsDefined(profile))
                    throw new ArgumentException("Font spans must partition the field value.", "options");
                if (fallbacks.Count > 7) throw new ArgumentOutOfRangeException("options");
                int primaryIndex = Index(primary); var indices = c.Array<int>(fallbacks.Count, sizeof(int));
                for (int f = 0; f < indices.Length; f++)
                {
                    c.Node(); var font = fallbacks[f];
                    if (ReferenceEquals(font, primary)) throw new ArgumentException("Font candidates must be distinct.", "options");
                    for (int j = 0; j < f; j++) { c.Work(); if (ReferenceEquals(font, fallbacks[j])) throw new ArgumentException("Font candidates must be distinct.", "options"); }
                    indices[f] = Index(font);
                }
                spans[s] = new(start, length, primaryIndex, (ParagraphShapingProfile)profile, indices); previous += length;
            }
            if (previous != text.Length) throw new ArgumentException("Font spans must cover the field value.", "options");
            // Empty values still validate every declared single-style fallback.
            foreach (var font in appearance.FallbackFonts) Index(font);
            var fonts = c.Array<PdfFont>(declared.Count, IntPtr.Size); var descriptors = c.Array<ParagraphShapingFont>(declared.Count, 64);
            var uses = c.Array<FontUse>(declared.Count, IntPtr.Size); var references = c.Array<CopiedPdfValue>(declared.Count, IntPtr.Size);
            for (int i = 0; i < fonts.Length; i++)
            {
                c.Work(); fonts[i] = declared[i]; var facts = Metadata(fonts[i]).Facts;
                descriptors[i] = new(i, fonts[i].ProgramBytes, facts.UnitsPerEm, facts.Ascent, facts.Descent);
                (uses[i], references[i]) = bind(fonts[i]);
            }
            c.Reserve(256); return new(appearance, textStyle, fonts, descriptors, spans, uses, references);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            foreach (var item in admissions) if (item.Owned) item.Metadata.Dispose();
            admissions.Clear(); admissions.Capacity = 0; Budget.Dispose(); c.Release(cacheStorage); cacheStorage = 0;
        }
    }

    private static bool UsesFormTypography(PdfTextFieldInfo field, string text, PdfFormTextStyle style, PdfFormAppearanceStyle? appearance)
    {
        if (style.Font.Unicode is not null || style.Font.Options.EmbeddingMode == PdfFontEmbeddingMode.Subset || style.FontSize == 0
            || (field.Flags & (PdfFormFieldFlags.Multiline | PdfFormFieldFlags.Comb)) != 0 || appearance?.FontSpans is not null
            || appearance?.Profile is not (null or PdfParagraphTextProfile.Latin)
            || appearance?.BaseDirection == PdfParagraphBaseDirection.RightToLeft || appearance?.FallbackFonts.Count > 0) return true;
        foreach (char ch in text) if (ch is < ' ' or > '~') return true;
        return false;
    }
}
