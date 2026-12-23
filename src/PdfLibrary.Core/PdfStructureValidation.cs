namespace PdfLibrary;

/// <summary>Finite limits for advisories over an already admitted structure snapshot.</summary>
public sealed class PdfStructureValidationOptions
{
    public int MaxTraversalItems { get; init; } = 524_288;
    public int MaxDepth { get; init; } = 64;
    public long MaxWorkUnits { get; init; } = 16_777_216;
    public int MaxReportedIssues { get; init; } = 1_024;
    public long MaxAccountedStorageBytes { get; init; } = 4_194_304;
}

/// <summary>Missing authored semantics; this is not a structural or accessibility conformance result.</summary>
public sealed class PdfStructureValidationReport
{
    public IReadOnlyList<PdfStructureValidationIssue> Issues { get; }
    public long TotalIssueCount { get; }
    public bool IsTruncated => TotalIssueCount > Issues.Count;

    internal PdfStructureValidationReport(PdfStructureValidationIssue[] issues, long total)
    { Issues = Array.AsReadOnly(issues); TotalIssueCount = total; }
}

/// <summary>A fixed advisory code and optional snapshot-local element index.</summary>
public sealed class PdfStructureValidationIssue
{
    public string Code { get; }
    public int? ElementIndex { get; }

    internal PdfStructureValidationIssue(string code, int? elementIndex)
    { Code = code; ElementIndex = elementIndex; }
}

public sealed partial class PdfStructure
{
    /// <summary>
    /// Reports missing document/content language and Figure/Formula alternatives.
    /// Assumes structural admission already succeeded; does not inspect PDF bytes,
    /// relationships, untagged content, reading order or PDF/UA conformance.
    /// </summary>
    public PdfStructureValidationReport ValidateSemantics(PdfStructureValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var settings = new SemanticValidationSettings(
            options?.MaxTraversalItems ?? 524_288, options?.MaxDepth ?? 64,
            options?.MaxWorkUnits ?? 16_777_216, options?.MaxReportedIssues ?? 1_024,
            options?.MaxAccountedStorageBytes ?? 4_194_304);
        settings.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        // Fund the per-call coordinator before allocating it. The settings/token
        // are values; the pre-existing snapshot and caller options are borrowed.
        if (settings.Storage < SemanticValidator.CoordinatorStorage)
            throw SemanticValidator.Limit(nameof(PdfStructureValidationOptions.MaxAccountedStorageBytes));
        return new SemanticValidator(settings, cancellationToken).Run(this);
    }

    private readonly record struct SemanticValidationSettings(int Items, int Depth, long Work, int Issues, long Storage)
    {
        internal void Validate()
        {
            if (Items <= 0) throw new ArgumentOutOfRangeException(nameof(PdfStructureValidationOptions.MaxTraversalItems));
            if (Depth <= 0) throw new ArgumentOutOfRangeException(nameof(PdfStructureValidationOptions.MaxDepth));
            if (Work <= 0) throw new ArgumentOutOfRangeException(nameof(PdfStructureValidationOptions.MaxWorkUnits));
            if (Issues < 0) throw new ArgumentOutOfRangeException(nameof(PdfStructureValidationOptions.MaxReportedIssues));
            if (Storage <= 0) throw new ArgumentOutOfRangeException(nameof(PdfStructureValidationOptions.MaxAccountedStorageBytes));
        }
    }

    private sealed class SemanticValidator(SemanticValidationSettings settings, CancellationToken token)
    {
        // Conservative logical charges, not managed-heap measurements: coordinator256,
        // array header64, frame64, issue64, report64 and read-only wrapper64.
        // Frame growth and final issue freezing admit both old and new arrays.
        internal const long CoordinatorStorage = 256;
        private long storage = CoordinatorStorage, work, totalIssues;
        private int visited, depth, retained;
        private Frame[] frames = [];
        private PdfStructureValidationIssue[] issues = [];

        private struct Frame(PdfStructureElementInfo element, bool hasLanguage)
        {
            internal readonly PdfStructureElementInfo Element = element;
            internal readonly bool HasLanguage = hasLanguage;
            internal int NextChild;
        }

        internal PdfStructureValidationReport Run(PdfStructure snapshot)
        {
            bool documentLanguage = !Missing(snapshot.DocumentLanguage);
            if (!documentLanguage) Issue("MissingDocumentLanguage", null);
            for (int root = 0; root < snapshot.RootElements.Count; root++)
            {
                Enter(snapshot.RootElements[root], documentLanguage);
                while (depth != 0)
                {
                    token.ThrowIfCancellationRequested();
                    ref var frame = ref frames[depth - 1];
                    if (frame.NextChild == frame.Element.Children.Count)
                    { frames[--depth] = default; continue; }
                    var child = frame.Element.Children[frame.NextChild++];
                    bool inheritedLanguage = frame.HasLanguage;
                    if (child is PdfStructureElementInfo element) Enter(element, inheritedLanguage);
                    else Visit(); // Every admitted marked-content/OBJR child counts once.
                }
            }

            // Include issue-buffer capacity, all retained issue objects, the exact
            // final array, report and wrapper while freezing. No mutable array escapes.
            Reserve(checked(64L + 8L * retained + 64 + 64));
            var frozen = new PdfStructureValidationIssue[retained];
            for (int i = 0; i < retained; i++) { Work(); frozen[i] = issues[i]; }
            token.ThrowIfCancellationRequested();
            var report = new PdfStructureValidationReport(frozen, totalIssues);
            token.ThrowIfCancellationRequested();
            return report;
        }

        private void Enter(PdfStructureElementInfo element, bool inheritedLanguage)
        {
            Visit();
            if (depth == settings.Depth) throw Limit(nameof(PdfStructureValidationOptions.MaxDepth));
            if (depth == frames.Length)
            {
                int capacity = Capacity(frames.Length, settings.Depth);
                long nextStorage = checked(64L + 64L * capacity);
                Reserve(nextStorage);
                var next = new Frame[capacity];
                for (int i = 0; i < depth; i++) { Work(); next[i] = frames[i]; }
                long previousStorage = frames.Length == 0 ? 0 : 64L + 64L * frames.Length;
                frames = next;
                storage -= previousStorage;
            }
            // Only presence is needed for these advisories. A known inherited
            // language makes examining the element's override unnecessary.
            bool hasLanguage = inheritedLanguage || !Missing(element.Language);
            if (!hasLanguage)
            {
                // Determine owner language before child descent so the owner's
                // two advisories precede all descendant advisories. This lookahead
                // is charged as work; traversal items are counted by the walk once.
                for (int i = 0; i < element.Children.Count; i++)
                {
                    Work();
                    if (element.Children[i] is PdfStructureMarkedContentInfo or PdfStructureObjectReferenceInfo)
                    { Issue("MissingContentLanguage", element.Index); break; }
                }
            }
            if (element.ResolvedStandardRole is "Figure" or "Formula"
                && Missing(element.AlternateDescription) && Missing(element.ActualText))
                Issue("MissingAlternativeText", element.Index);
            frames[depth++] = new Frame(element, hasLanguage);
        }

        private bool Missing(string? value)
        {
            token.ThrowIfCancellationRequested();
            if (value is null) return true;
            for (int i = 0; i < value.Length; i++)
            {
                Work();
                if (!char.IsWhiteSpace(value[i])) return false;
            }
            return true;
        }

        private void Visit()
        {
            Work();
            if (visited == settings.Items) throw Limit(nameof(PdfStructureValidationOptions.MaxTraversalItems));
            visited++;
        }

        private void Issue(string code, int? element)
        {
            Work(); totalIssues++;
            if (retained == settings.Issues) return;
            if (retained == issues.Length)
            {
                int capacity = Capacity(issues.Length, settings.Issues);
                long nextStorage = checked(64L + 8L * capacity);
                Reserve(nextStorage);
                var next = new PdfStructureValidationIssue[capacity];
                for (int i = 0; i < retained; i++) { Work(); next[i] = issues[i]; }
                long previousStorage = issues.Length == 0 ? 0 : 64L + 8L * issues.Length;
                issues = next;
                storage -= previousStorage;
            }
            Reserve(64);
            issues[retained++] = new PdfStructureValidationIssue(code, element);
        }

        private int Capacity(int previous, int maximum)
        {
            long capacity = Math.Min(maximum, previous == 0 ? 4L : 2L * previous);
            if (capacity > Array.MaxLength) throw Limit(nameof(PdfStructureValidationOptions.MaxAccountedStorageBytes));
            return (int)capacity;
        }

        private void Work()
        {
            token.ThrowIfCancellationRequested();
            if (work == settings.Work) throw Limit(nameof(PdfStructureValidationOptions.MaxWorkUnits));
            work++;
        }

        private void Reserve(long amount)
        {
            token.ThrowIfCancellationRequested();
            if (amount > settings.Storage - storage)
                throw Limit(nameof(PdfStructureValidationOptions.MaxAccountedStorageBytes));
            storage += amount;
        }

        internal static PdfException Limit(string property)
            => new("ResourceLimitExceeded", "ValidateSemantics", property, "PDF-080");
    }
}
