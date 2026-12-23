namespace PdfLibrary;

internal sealed partial class ReaderBudget
{
    private PdfSignatureSigningRequest? signingOperationLimits;
    internal void SetSigningLimits(PdfSignatureSigningRequest limits)
    {
        signingOperationLimits = limits;
        if (limits.Deadline < operationDeadline) operationDeadline = limits.Deadline;
        Check();
        if (operationWork > limits.Work) throw Limit("MaxSigningWork");
        if (storage > limits.Storage) throw Limit("MaxSigningAccountedStorageBytes");
    }
}
