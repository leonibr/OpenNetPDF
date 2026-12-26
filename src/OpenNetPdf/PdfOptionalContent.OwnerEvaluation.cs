namespace OpenNetPdf;

public sealed partial class PdfOptionalContent
{
    // The returned state is parser-owned. The caller drops it before refunding
    // retainedStorage; its graph strings are already retained by that same owner.
    internal PdfOptionalContentState EvaluateForOwner(Action<long> work,
        Action<long> signedStorage, Action checkpoint, string operation, out long retainedStorage)
    {
        retainedStorage = 0;
        checkpoint(); signedStorage(256);
        EvaluationBudget? budget = null;
        try
        {
            budget = new(this, operation, work, signedStorage, checkpoint);
            // No detached default work/storage/deadline reset inside a document operation.
            var result = EvaluateCore(null, budget, long.MaxValue, long.MaxValue, TimeSpan.MaxValue);
            work(1); checkpoint();
            long leaves = checked((long)result.GroupStates.Count + result.ManualOverrides.Count + result.Recommendations.Count);
            long references = checked(leaves + result.Intents.Count);
            long retained = checked(256L + 4L * 48 + references * IntPtr.Size + leaves * 32);
            budget.ReleaseOwnerWorkspace(retained); budget = null;
            retainedStorage = retained;
            return result;
        }
        finally
        {
            budget?.ReleaseOwnerWorkspace(); budget = null;
            signedStorage(-256);
        }
    }

    internal bool IsVisibleForOwner(string membershipId, PdfOptionalContentState state,
        Action<long> work, Action<long> signedStorage, Action checkpoint, string operation)
    {
        checkpoint();
        ArgumentNullException.ThrowIfNull(state);
        if (!ReferenceEquals(state.IdentityToken, evaluationIdentity))
            throw new ArgumentException("The state belongs to another graph version.", "options");
        signedStorage(256);
        EvaluationBudget? budget = null;
        try
        {
            budget = new(this, operation, work, signedStorage, checkpoint,
                state.MaxWork, state.MaxAccountedStorageBytes, state.Deadline);
            return IsVisibleCore(membershipId, state, budget);
        }
        finally
        {
            budget?.ReleaseOwnerWorkspace(); budget = null;
            state = null!; membershipId = null!;
            signedStorage(-256);
        }
    }
}
