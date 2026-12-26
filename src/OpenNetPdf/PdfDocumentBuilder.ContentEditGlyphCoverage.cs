namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private IDisposable BindContentEditGlyphCoverage(ContentInventoryContext context,
        CopiedPdfValue font, ContentEditFontData decoder)
    {
        const long temporary = 8192;
        context.Storage(temporary);
        ContentEditGlyphCoverage? coverage = null;
        try
        {
            coverage = new(this, context, decoder, temporary);
            coverage.Initialize(font);
            return coverage;
        }
        catch (Exception primary)
        {
            try { if (coverage is not null) coverage.Dispose(); else context.Storage(-temporary); }
            catch { primary.Data["PdfLibrary.CleanupFailed"] = true; }
            throw;
        }
    }

    // The builder guard prevents observation of these temporary validation-cache
    // aliases. Encoded owned streams, resource identities and font programs are
    // never rewritten. The scope outlives all replacement/advance callbacks.
    private sealed class ContentEditGlyphCoverage(PdfDocumentBuilder owner,
        ContentInventoryContext context, ContentEditFontData decoder, long temporary) : IDisposable
    {
        private ImportedFontAdmission? admission;
        private CopiedPdfObject? program, glyphMap;
        private byte[]? previousProgram, previousMap;
        private long decodedStorage;
        private bool bound, disposed;

        internal void Initialize(CopiedPdfValue raw)
        {
            context.Operation.Check();
            var font = CopiedDereference(raw, context.Work);
            var subtype = CopiedDereference(Field(font, "Subtype"), context.Work);
            if (subtype.Kind != CopiedPdfKind.Name) throw context.Malformed();
            bool composite = CopiedKey(subtype.Bytes, "Type0", context.Work);
            bool cff = CopiedKey(subtype.Bytes, "Type1", context.Work);
            var descendant = font;
            if (composite)
            {
                var descendants = CopiedDereference(Field(font, "DescendantFonts"), context.Work);
                if (descendants.Kind != CopiedPdfKind.Array || descendants.Items.Length != 1) throw context.Malformed();
                descendant = CopiedDereference(descendants.Items[0], context.Work);
                var map = owner.ContentInventoryField(context, descendant, "CIDToGIDMap");
                if (map is { Kind: CopiedPdfKind.Reference, Target: { Stream: not null } mapObject })
                {
                    if (mapObject.StreamKind != CopiedPdfStreamKind.GlyphMap) throw context.Unsupported();
                    glyphMap = mapObject; previousMap = mapObject.DecodedValidation;
                    var bytes = owner.DecodeContentInventoryStream(context, mapObject);
                    decodedStorage += ImportArrayStorage(bytes.Length, 1); mapObject.DecodedValidation = bytes;
                }
            }
            var descriptor = CopiedDereference(Field(descendant, "FontDescriptor"), context.Work);
            var file = Field(descriptor, cff ? "FontFile3" : "FontFile2");
            if (file.Kind != CopiedPdfKind.Reference || file.Target is not { Stream: not null } fontObject)
                throw context.Unsupported();
            if (fontObject.StreamKind != CopiedPdfStreamKind.FontProgram) throw context.Unsupported();
            program = fontObject; previousProgram = fontObject.DecodedValidation;
            var programBytes = owner.DecodeContentInventoryStream(context, fontObject);
            decodedStorage += ImportArrayStorage(programBytes.Length, 1); fontObject.DecodedValidation = programBytes;

            var legacy = LegacyProfile(font);
            admission = new(owner, context.Token, context.Started, owner.options.Deadline,
                0, context.Operation.Name) { ExternalCharge = context.Work };
            admission.BindEditingFont(font);
            try { admission.Validate(font, legacy); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature") { throw EditingUnsupported(error); }
            decoder.BindGlyphCoverage(Require); bound = true;
        }

        private CopiedPdfValue Field(CopiedPdfValue dictionary, string name)
            => owner.ContentInventoryField(context, dictionary, name) ?? throw context.Unsupported();

        private bool LegacyProfile(CopiedPdfValue font)
        {
            var found = false; var legacy = false;
            for (var batch = owner.copiedBatches; batch is not null; batch = batch.Next)
            {
                context.Work();
                foreach (var use in batch.Fonts)
                {
                    context.Work();
                    if (!ReferenceEquals(CopiedDereference(use.Font, context.Work), font)) continue;
                    if (found && legacy != use.LegacyExplicitProfile) throw context.Malformed();
                    found = true; legacy = use.LegacyExplicitProfile;
                }
            }
            return found ? legacy : throw context.Unsupported();
        }

        private void Require(int code)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            context.Work();
            try { admission!.RequireEditingGlyph(code); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature") { throw EditingUnsupported(error); }
        }

        private PdfException EditingUnsupported(PdfException error)
        {
            var replacement = context.Unsupported();
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) replacement.Data["PdfLibrary.CleanupFailed"] = true;
            return replacement;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { if (bound) decoder.UnbindGlyphCoverage(); }
            finally
            {
                bound = false;
                long admittedStorage = (admission?.Program?.Storage ?? 0) + (admission?.AdditionalStorage ?? 0);
                // Drop every admission-held program/map reference before restoring
                // aliases and refunding either direct owner scratch or decoded data.
                admission = null;
                if (program is not null) program.DecodedValidation = previousProgram;
                if (glyphMap is not null) glyphMap.DecodedValidation = previousMap;
                program = glyphMap = null; previousProgram = previousMap = null;
                owner.liveStorage -= admittedStorage;
                long release = decodedStorage + temporary; decodedStorage = 0;
                context.Storage(-release);
            }
        }
    }

    private sealed partial class ImportedFontAdmission
    {
        private int[]? editingSimpleGlyphs;

        internal void RequireEditingGlyph(int code)
        {
            Tick();
            if (GlyphInfo.Identity || GlyphInfo.CidToGid is not null)
            {
                // A reverse ToUnicode entry may name an unretained code. That
                // is an unsupported edit, not newly malformed original content.
                if (code < 0 || code > 65535 || GlyphInfo.Identity && (code == 0 || code >= GlyphInfo.GlyphCount)
                    || GlyphInfo.CidToGid is { } map && code >= map.Length / 2)
                    throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-024");
                GlyphInfo.ValidateCode(code, operation); return;
            }
            if (code is < 0 or > 255 || Program is null)
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-024");
            if (editingSimpleGlyphs is null) PrepareEditingSimpleGlyphs();
            int glyph = editingSimpleGlyphs![code];
            if (glyph <= 0 || glyph >= Program.ImportGlyphCount)
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-024");
        }

        private void PrepareEditingSimpleGlyphs()
        {
            ReserveAdditional(ImportArrayStorage(256, sizeof(int))); Tick(256);
            var glyphs = new int[256];
            if (Program!.IsCff)
            {
                for (var code = 32; code <= 126; code++) { Tick(); glyphs[code] = Program.ImportUnicodeGlyph(code); }
            }
            else
            {
                // Admission already validated this exact encoding. Reuse its
                // base encoding and original name->GID lookup, never ToUnicode
                // as a substitute for the PDF rendering character map.
                var encoding = Dereference(Required(editingFont!, "Encoding"));
                CopiedPdfValue? differences = null;
                byte[] basis;
                if (encoding.Kind == CopiedPdfKind.Name) basis = encoding.Bytes;
                else
                {
                    basis = Name(Required(encoding, "BaseEncoding"));
                    if (TryGet(encoding, "Differences", out var value)) differences = Array(value);
                }
                var kind = Equal(basis, "WinAnsiEncoding") ? 0 : Equal(basis, "MacRomanEncoding") ? 1 : throw Unsupported();
                for (var code = 0; code < 256; code++)
                {
                    Tick(); var scalar = ImportedEncodingScalar(kind, code);
                    glyphs[code] = scalar < 0 ? 0 : Program.ImportUnicodeGlyph(scalar);
                }
                if (differences is not null)
                {
                    var code = -1;
                    foreach (var item in differences.Items)
                    {
                        Tick(); var value = Dereference(item);
                        if (value.Kind == CopiedPdfKind.Number) code = (int)Integer(value);
                        else glyphs[code++] = Program.ImportNamedGlyph(Name(value));
                    }
                }
            }
            editingSimpleGlyphs = glyphs;
        }

        private CopiedPdfValue? editingFont;
        internal void BindEditingFont(CopiedPdfValue font) => editingFont = font;
    }
}
