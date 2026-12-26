namespace OpenNetPdf;

internal static partial class TextPattern
{
    private sealed partial class Engine
    {
        private void PrepareSource()
        {
            int count = 0;
            for (int at = 0; at < source.Text.Length;) { SourceScalar(ref at); count++; }
            if (count >= Array.MaxLength || source.Text.Length >= Array.MaxLength)
                throw budget.Limit("MaxAccountedStorageBytes");
            scalars = budget.Allocate<int>(count); starts = budget.Allocate<int>(count + 1);
            for (int at = 0, index = 0; at < source.Text.Length; index++)
            { budget.Work(1); starts[index] = at; scalars[index] = SourceScalar(ref at); }
            budget.Work(1); starts[count] = source.Text.Length;
            PrepareFragmentBoundaries();
        }

        private int SourceScalar(ref int at)
        {
            budget.Work(1); char first = source.Text[at++];
            if (!char.IsSurrogate(first)) return first;
            budget.Work(1);
            if (!char.IsHighSurrogate(first) || at >= source.Text.Length || !char.IsLowSurrogate(source.Text[at]))
                throw InvalidSource();
            return char.ConvertToUtf32(first, source.Text[at++]);
        }

        private void PrepareFragmentBoundaries()
        {
            if (budget.RemainingWork <= 0) throw budget.Limit("MaxWork");
            if (budget.RemainingStorage <= 0) throw budget.Limit("MaxAccountedStorageBytes");
            long fragmentCap = Math.Max(1L, source.Text.Length + (long)source.Glyphs.Count);
            // Derived representation bounds avoid importing unrelated default
            // fragment/issue caps into the public pattern options.
            var layoutOptions = new PdfTextLayoutOptions
            {
                Stage = PdfTextLayoutStage.Fragments, MaxTextCodeUnits = settings.TextUnits,
                MaxGlyphs = settings.Glyphs,
                MaxFragments = (int)Math.Min(Array.MaxLength, fragmentCap),
                MaxIssues = (int)Math.Min(Array.MaxLength, fragmentCap * 3),
                MaxWork = budget.RemainingWork, MaxAccountedStorageBytes = budget.RemainingStorage,
                Deadline = settings.Deadline
            };
            var layoutSettings = new TextLayoutAnalysis.Settings(layoutOptions); layoutSettings.Validate();
            long before = budget.RemainingStorage;
            PdfTextLayout? closure = null;
            try
            {
                closure = TextLayoutAnalysis.AnalyzeForOwner(source, layoutSettings, budget.Token,
                    budget.Charge, budget.ChangeStorage, budget.Checkpoint);
            }
            catch (PdfException error) when (error.Code == "ResourceLimitExceeded"
                && error.LimitName is "MaxFragments" or "MaxIssues")
            { throw budget.Limit("MaxAccountedStorageBytes"); }
            catch (PdfException error) when (error.Operation != "FindPattern")
            { throw error.InRecoveryOperation("FindPattern"); }
            long closureStorage = before - budget.RemainingStorage;
            fragmentBoundaries = budget.Allocate<bool>(source.Text.Length + 1);
            budget.Work(2); fragmentBoundaries[0] = fragmentBoundaries[source.Text.Length] = true;
            for (int i = 0; i < closure.Fragments.Count; i++)
            {
                budget.Work(4); var span = closure.Fragments[i].SourceSpan;
                if (span.Utf16Length == 0) continue;
                fragmentBoundaries[span.Utf16Start] = true;
                fragmentBoundaries[span.Utf16Start + span.Utf16Length] = true;
            }
            closure = null; layoutOptions = null!; layoutSettings = default;
            budget.Release(closureStorage); budget.Check();
        }
    }
}
