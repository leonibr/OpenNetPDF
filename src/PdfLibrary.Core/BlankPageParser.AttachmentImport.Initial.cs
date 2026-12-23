namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed partial class AttachmentImportCapture
    {
        // Source inspection permits an erroneous D to select the container.
        // Relocation additionally requires its entire native closure to be a
        // resolvable nonstream graph; no replacement/dangling target is invented.
        internal async ValueTask AdmitInitial(Value collectionRaw)
        {
            var collectionValue = asynchronous ? await owner.PatternResolveAsync(collectionRaw).ConfigureAwait(false)
                : owner.PatternResolve(collectionRaw);
            if (collectionValue is not Dictionary collection) throw owner.AttachmentMalformed(owner.revisionXref);
            if (!owner.TryGet(collection, "D", out var raw)) return;
            Reserve(512, temporary: true);
            List<(Value Value, int Depth, int References)>? stack = new();
            HashSet<(long, int)>? seen = new();
            stack.Add((raw, 0, 0));
            try
            {
                while (stack.Count != 0)
                {
                    Work(1); var frame = stack[^1]; stack.RemoveAt(stack.Count - 1);
                    var value = frame.Value;
                    int references = frame.References;
                    if (value is Reference reference)
                    {
                        var identity = (reference.Object, reference.Generation);
                        if (seen.Contains(identity)) continue;
                        if (++references > owner.budget.Limits.MaxReferenceTraversalDepth)
                            throw owner.budget.Limit("MaxReferenceTraversalDepth", owner.revisionXref);
                        Reserve(192, temporary: true); seen.Add(identity);
                        try
                        {
                            var header = asynchronous ? await owner.ReadImportObjectAsync(reference).ConfigureAwait(false)
                                : owner.ReadImportObject(reference);
                            if (header.Stream) throw owner.AttachmentUnsupported(header.Start);
                            value = header.Value;
                        }
                        catch (PdfException error) when (error.FeatureId != "PDF-050" && error.Code == "MalformedInput" && !error.Data.Contains("PdfLibrary.CleanupFailed"))
                        { throw owner.AttachmentUnsupported(error.SourceOffset ?? owner.revisionXref); }
                    }
                    switch (value)
                    {
                        case Reference next: Push(next, frame.Depth, references); break;
                        case Array array:
                            foreach (var child in array.Items) Push(child, frame.Depth + 1, references);
                            break;
                        case Dictionary dictionary:
                            foreach (var pair in dictionary.Items) Push(pair.Value, frame.Depth + 1, references);
                            break;
                    }
                }
            }
            finally { stack.Clear(); seen.Clear(); stack = null; seen = null; collectionRaw = null!; collectionValue = null!; collection = null!; raw = null!; }

            void Push(Value value, int depth, int references)
            {
                Work(1);
                if (depth > limits.MaxAttachmentTreeDepth) throw owner.budget.Limit("MaxAttachmentTreeDepth", owner.revisionXref);
                Reserve(96, temporary: true); stack!.Add((value, depth, references));
            }
        }
    }
}
