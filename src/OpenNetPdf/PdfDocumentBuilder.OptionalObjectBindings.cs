namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Returns a new image binding sharing the immutable owned image data.</summary>
    public PdfImage WithImageOptionalContent(PdfImage image, string membershipId,
        CancellationToken cancellationToken = default)
    {
        using var op = ImageOwnerOperation.Begin(this, nameof(WithImageOptionalContent), cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(image); ArgumentNullException.ThrowIfNull(membershipId);
        if (!ReferenceEquals(image.Owner, this)) throw new ArgumentException("Image belongs to another builder.", nameof(image));
        _ = image.Payload;
        var found = FindOptionalIdentity(optionalContent, membershipId, op.Work);
        if (found.Id is null) throw new ArgumentException("Unknown optional-content identity.", nameof(membershipId));
        RequireCapacity(options.MaxOptionalContentNodes, optionalContentNodes + VisitOptionalCommands(null, op.Work) + 1,
            "MaxOptionalContentNodes", op.Name);
        RequireCapacity(options.MaxImages, images.Length + (long)copiedImageCount + 1, "MaxImages", op.Name);
        op.Reserve(ImageStorage + 128); op.Work(1);
        PdfImage? binding = null; PdfImage[]? candidate = null; bool committed = false;
        try
        {
            var membership = new OptionalContentBinding(found.Id, found.Group, "");
            binding = new(image, image.ColorSpaceIdentity) { OptionalContentIdentity = membership };
            candidate = PrepareImageRegistration(binding, op, out var slots);
            op.Commit(ImageStorage + 128 + slots);
            long previous = images.Length == 0 ? 0 : ArrayStorage(images.Length, IntPtr.Size);
            images = candidate; liveStorage -= previous; committed = true;
            return binding;
        }
        finally { candidate = null; if (!committed) binding?.Release(); binding = null; }
    }

    private OptionalContentBinding? CaptureOptionalObjectBinding(string? id, string parameter, Action<long> charge,
        string operation, long additional = 1)
    {
        if (id is null) return null;
        var found = FindOptionalIdentity(optionalContent, id, charge);
        if (found.Id is null) throw new ArgumentException("Unknown optional-content identity.", parameter);
        RequireCapacity(options.MaxOptionalContentNodes, optionalContentNodes + VisitOptionalCommands(null, charge) + additional,
            "MaxOptionalContentNodes", operation);
        return new(found.Id, found.Group, "");
    }

    private long VisitOptionalObjectBindings(Action<OptionalContentBinding>? visit, Action<long> charge)
    {
        long count = 0;
        foreach (var image in images)
        { charge(1); if (image.OptionalContentIdentity is OptionalContentBinding binding) { count++; visit?.Invoke(binding); } }
        for (var group = transparencyGroups; group is not null; group = group.Next)
        { charge(1); if (group.OptionalContent is { } binding) { count++; visit?.Invoke(binding); } }
        for (var page = navigationLinks; page is not null; page = page.Next)
        {
            charge(1); if (page.Page.Index < 0) continue;
            foreach (var link in page.Links)
            { charge(1); if (link.OptionalContent is { } binding) { count++; visit?.Invoke(binding); } }
        }
        for (int p = 0; p < pageCount; p++) foreach (var slot in pages[p].AnnotationOrder)
        { charge(1); if (slot.Annotation?.Optional is { } binding) { count++; visit?.Invoke(binding); } }
        return count;
    }

    private void PrepareOptionalObjectBindings(Action<long> charge)
        => VisitOptionalCommands(binding => binding.Object = OptionalContentObject(binding.Id, charge), amount => charge(checked(amount * 2)));

    private void ClearOptionalObjectBindings(Action<long> charge)
        => VisitOptionalCommands(binding => binding.Object = 0, charge);
}
