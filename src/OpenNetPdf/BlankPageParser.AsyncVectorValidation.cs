namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask ValidateAsyncVectorContents(AsyncRawVectorCursor cursor)
    {
        var storage = VectorValidationStorage;
        budget.Storage(storage);
        VectorValidation? state = null;
        try
        {
            budget.Work(6L + budget.Limits.MaxGraphicsStateDepth);
            state = new VectorValidation(this, budget.OperationName);
            while (true)
            {
                var token = await NextAsyncVectorToken(cursor).ConfigureAwait(false);
                if (token.Text.Length == 0) break;
                state.Consume(token, cursor.HasSourceOffsets);
            }
            state.Finish();
        }
        finally { state = null; cursor = null!; budget.ReleaseStorage(storage); }
    }
}
