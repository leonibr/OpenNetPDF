namespace PdfLibrary;

internal sealed partial class ReaderBudget
{
    internal sealed class AttachmentDecodedRecord(long number, int generation)
    {
        internal readonly long Number = number;
        internal readonly int Generation = generation;
        internal long HighWater;
        internal AttachmentDecodedRecord? Next;
    }

    private AttachmentDecodedRecord? attachmentDecoded;
    private int attachmentDecodedCount;
    private long attachmentStorage, attachmentAggregateDecoded, lifetimeAttachmentDecoded;
    private bool attachmentAggregateOverflow, lifetimeAttachmentOverflow;

    internal sealed class AttachmentDecodeAttempt
    {
        private readonly ReaderBudget owner;
        private readonly AttachmentDecodedRecord record;
        private readonly long encoded;
        private readonly AttachmentResourceLimits limits;
        private long finalPrefix;

        internal AttachmentDecodeAttempt(ReaderBudget owner, AttachmentDecodedRecord record, long encoded)
        {
            (this.owner, this.record, this.encoded) = (owner, record, Math.Max(1, encoded));
            limits = AttachmentResourceLimits.From(owner.Limits, owner.ImportAttachmentLimits);
        }

        internal void Produced(long prefix, bool final, long origin)
        {
            RecordProduction(prefix, final);
            CheckProduction(prefix, final, origin);
        }

        internal void RecordProduction(long prefix, bool final)
        {
            if (prefix < 0) throw new InvalidOperationException("Negative attachment production.");
            // Account actual production before cancellation or any quota failure.
            // These lifetime/high-water debits deliberately survive failed calls.
            if (final && prefix > finalPrefix)
            {
                long amount = prefix - finalPrefix; finalPrefix = prefix;
                owner.lifetimeAttachmentOverflow |= amount > long.MaxValue - owner.lifetimeAttachmentDecoded;
                owner.lifetimeAttachmentDecoded = AddSaturating(owner.lifetimeAttachmentDecoded, amount);
                if (prefix > record.HighWater)
                {
                    owner.attachmentAggregateOverflow |= prefix - record.HighWater > long.MaxValue - owner.attachmentAggregateDecoded;
                    owner.attachmentAggregateDecoded = AddSaturating(owner.attachmentAggregateDecoded, prefix - record.HighWater);
                    record.HighWater = prefix;
                }
            }
        }

        internal void CheckProduction(long prefix, bool final, long origin)
        {
            if (final && prefix > limits.MaxAttachmentDecodedBytes) throw owner.Limit("MaxAttachmentDecodedBytes", origin);
            long quotient = prefix / encoded;
            if (quotient > limits.MaxAttachmentCompressionRatio
                || quotient == limits.MaxAttachmentCompressionRatio && prefix % encoded != 0)
                throw owner.Limit("MaxAttachmentCompressionRatio", origin);
            if (owner.attachmentAggregateOverflow || owner.attachmentAggregateDecoded > limits.MaxAttachmentAggregateBytes)
                throw owner.Limit("MaxAttachmentAggregateBytes", origin);
            if (owner.lifetimeAttachmentOverflow || owner.lifetimeAttachmentDecoded > limits.MaxLifetimeAttachmentDecodedBytes)
                throw owner.Limit("MaxLifetimeAttachmentDecodedBytes", origin);
            owner.Work(1, origin);
        }

        private static long AddSaturating(long value, long amount)
            => amount > long.MaxValue - value ? long.MaxValue : value + amount;
    }

    internal AttachmentDecodeAttempt BeginAttachmentDecoding(long number, int generation, long encoded, long origin)
    {
        AttachmentDecodedRecord? record = attachmentDecoded;
        while (record is not null)
        {
            Work(1, origin);
            if (record.Number == number && record.Generation == generation) break;
            record = record.Next;
        }
        if (record is null)
        {
            if (attachmentDecodedCount >= Math.Min(Limits.MaxAttachments, ImportAttachmentLimits?.MaxAttachments ?? int.MaxValue)) throw Limit("MaxAttachments", origin);
            Storage(128, origin);
            try { record = new(number, generation) { Next = attachmentDecoded }; }
            catch { ReleaseStorage(128); throw; }
            attachmentDecoded = record; attachmentDecodedCount++; attachmentStorage += 128;
        }
        // The enclosing copy workspace reserves the transient attempt/delegate.
        return new AttachmentDecodeAttempt(this, record, encoded);
    }

    private void ClearAttachmentDecoding()
    {
        AttachmentProduction = null; attachmentDecoded = null;
        attachmentDecodedCount = 0; attachmentStorage = attachmentAggregateDecoded = lifetimeAttachmentDecoded = 0;
        attachmentAggregateOverflow = lifetimeAttachmentOverflow = false;
    }
}
