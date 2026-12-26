namespace OpenNetPdf;

public sealed partial class PdfOptionalContent
{
    internal static (long Nodes, long TextBytes) ValidateForOwner(PdfOptionalContent source, OptionalContentResourceLimits limits,
        Action<long> work, Action<long> signedStorage, Action checkpoint, string operation)
    {
        ArgumentNullException.ThrowIfNull(source, "content");
        checkpoint();
        CheckCount(source.Groups.Count, limits.MaxOptionalContentGroups, "MaxOptionalContentGroups");
        CheckCount(source.Memberships.Count, limits.MaxOptionalContentMemberships, "MaxOptionalContentMemberships");
        CheckCount(source.Configurations.Count, limits.MaxOptionalContentConfigurations - 1, "MaxOptionalContentConfigurations");
        long rootsStorage = checked(512L + 16L * (source.Groups.Count + (long)source.Memberships.Count + source.Configurations.Count));
        PdfOptionalContentGroup[]? groups = null;
        PdfOptionalContentMembership[]? members = null;
        PdfOptionalContentConfiguration[]? configurations = null;
        PdfOptionalContent? facade = null;
        EvaluationBudget? budget = null;
        EvaluationFrame[]? frames = null;
        signedStorage(rootsStorage);
        try
        {
            groups = new PdfOptionalContentGroup[source.Groups.Count];
            members = new PdfOptionalContentMembership[source.Memberships.Count];
            configurations = new PdfOptionalContentConfiguration[source.Configurations.Count];
            for (int i = 0; i < groups.Length; i++) { work(1); groups[i] = source.Groups[i]; }
            for (int i = 0; i < members.Length; i++) { work(1); members[i] = source.Memberships[i]; }
            for (int i = 0; i < configurations.Length; i++) { work(1); configurations[i] = source.Configurations[i]; }
            facade = new(groups, members, source.DefaultConfiguration, configurations, true);
            facade.BindEvaluationGraphLimits(limits.MaxOptionalContentGroups, limits.MaxOptionalContentMemberships,
                limits.MaxOptionalContentConfigurations, limits.MaxOptionalContentNodes,
                limits.MaxOptionalContentDepth, limits.MaxOptionalContentTextBytes);
            budget = new(facade, operation, work, signedStorage, checkpoint);
            work(limits.MaxOptionalContentDepth);
            frames = facade.ValidateEvaluationGraph(budget);
            checkpoint();
            return budget.GraphFacts;
        }
        catch (InvalidOperationException error)
        { throw new ArgumentException("Invalid optional-content graph.", "content", error); }
        finally
        {
            if (frames is not null) Array.Clear(frames);
            if (groups is not null) Array.Clear(groups);
            if (members is not null) Array.Clear(members);
            if (configurations is not null) Array.Clear(configurations);
            frames = null; groups = null; members = null; configurations = null; facade = null;
            budget?.ReleaseOwnerWorkspace(); budget = null;
            signedStorage(-rootsStorage);
        }

        void CheckCount(int count, int maximum, string name)
        {
            work(1);
            if (count > maximum) throw new PdfException("ResourceLimitExceeded", operation, name, "PDF-080");
        }
    }
}
