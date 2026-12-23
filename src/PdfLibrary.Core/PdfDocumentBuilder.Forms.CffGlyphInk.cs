using System.Diagnostics;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed partial class FontValidation
    {
        // Transient callback only: the caller must not retain source slices or
        // parser-owned INDEX/metric descriptors beyond this invocation.
        internal Action<CffType2Input>? CffInkConsumer;
    }

    // Called under the already-held actual form operation. Callback accounting
    // includes both revalidation and ink execution; no public operation reentry.
    private FormTextGlyphBounds[] ReadFormCffGlyphInk(PdfFont font, ushort[] glyphs, CffType2Budget budget)
    {
        ArgumentNullException.ThrowIfNull(font); ArgumentNullException.ThrowIfNull(glyphs); ArgumentNullException.ThrowIfNull(budget);
        if (!ReferenceEquals(font.Owner, this)) throw new ArgumentException("The font belongs to another builder.", nameof(font));
        byte[] program = font.ProgramBytes;
        if (font.Metrics?.IsCff != true) throw new ArgumentException("A registered CFF font is required.", nameof(font));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budget.MaxStepsPerGlyph);
        budget.Boundary(); budget.CancellationToken.ThrowIfCancellationRequested();
        // Same bounded parser-owner arrangement as ValidateReaderCffProgram.
        // Its private accounting must not debit this owner's live storage twice.
        const long temporary = 12288;
        budget.Reserve(temporary);
        FontValidation? validation = null; FormTextGlyphBounds[]? result = null;
        PdfDocumentBuilder? parserOwner = null; bool returned = false;
        try
        {
            parserOwner = new PdfDocumentBuilder(new PdfBuildOptions {
                MaxAccountedStorageBytes = options.MaxAccountedStorageBytes,
                MaxWorkPerOperation = options.MaxWorkPerOperation, MaxLifetimeWork = options.MaxLifetimeWork,
                Deadline = options.Deadline
            });
            validation = new FontValidation(parserOwner, program, font.Length, font.Options, budget.CancellationToken,
                Stopwatch.GetTimestamp(), 0, budget.Operation, budget.Boundary) {
                OpenType = true, ExternalWork = budget.Charge,
                ExternalStorage = amount => { if (amount >= 0) budget.Reserve(amount); else budget.Release(-amount); },
                CffInkConsumer = input => {
                    result = CffType2Validator.ReadInk(input, glyphs, new CffType2Budget {
                        Charge = budget.Charge, Reserve = budget.Reserve, Release = budget.Release, Boundary = budget.Boundary,
                        Operation = budget.Operation, CancellationToken = budget.CancellationToken,
                        MaxStepsPerGlyph = Math.Min(budget.MaxStepsPerGlyph, font.Options.MaxCffStepsPerGlyph)
                    });
                }
            };
            validation.Directory();
            if (!validation.IsCff || result is null) throw new PdfException("UnsupportedFeature", budget.Operation, featureId: "PDF-041");
            budget.CancellationToken.ThrowIfCancellationRequested(); budget.Boundary(); returned = true; return result;
        }
        finally
        {
            if (validation is not null)
            {
                budget.Release(validation.Storage);
                parserOwner!.liveStorage -= validation.Storage;
                validation.CffInkConsumer = null;
            }
            if (!returned && result is not null) budget.Release(96L + 72L * glyphs.Length);
            parserOwner?.Dispose(); budget.Release(temporary);
        }
    }
}
