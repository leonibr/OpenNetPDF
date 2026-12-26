namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfIccProfile RegisterIccProfile(Stream source, PdfIccProfileOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var pending = RegisterIccProfileCore(source, options?.LeaveOpen ?? true, cancellationToken, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous profile registration suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public Task<PdfIccProfile> RegisterIccProfileAsync(Stream source, PdfIccProfileOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        return RegisterIccProfileCore(source, options?.LeaveOpen ?? true, cancellationToken, true).AsTask();
    }

    private async ValueTask<PdfIccProfile> RegisterIccProfileCore(Stream source, bool leaveOpen, CancellationToken token, bool asynchronous)
    {
        using var op = PatternOperation.Begin(this, asynchronous ? "RegisterIccProfileAsync" : "RegisterIccProfile", token, AuthorizationAccess.General);
        byte[] bytes = []; byte[]? probe = null; IccProfileDefinition? definition = null;
        IccProfileBudget? context = null; IccProfileLimits? limits = null;
        var acquired = false; var closed = false; var committed = false; Exception? primary = null;
        try
        {
            if (!source.CanRead) throw new ArgumentException("Profile source must be readable.", nameof(source));
            acquired = true;
            RequireCapacity(options.MaxIccProfiles, iccProfileCount + (long)copiedIccProfileCount + 1, "MaxIccProfiles", op.Name);
            var remainingData = options.MaxColorDataBytes - colorDataBytes - copiedColorDataBytes;
            var inputLimit = Math.Min(options.MaxIccProfileBytes, remainingData);
            var limitName = remainingData < options.MaxIccProfileBytes ? "MaxColorDataBytes" : "MaxIccProfileBytes";
            op.Reserve(ImportArrayStorage(1, 1)); op.Charge(1); probe = new byte[1]; var length = 0;
            while (true)
            {
                op.Check();
                if (length == inputLimit)
                {
                    op.Charge(1);
                    var extra = asynchronous ? await source.ReadAsync(probe.AsMemory(), token).ConfigureAwait(false) : source.Read(probe.AsSpan());
                    op.Check(); if (extra is < 0 or > 1) throw new IOException("Invalid profile input read count.");
                    if (extra != 0) throw ContentLimit(limitName, op.Name); break;
                }
                if (length == bytes.Length)
                {
                    var capacity = (int)Math.Min(Math.Min(inputLimit, Array.MaxLength), Math.Max(1024L, 2L * length));
                    if (capacity <= length) throw ContentLimit(limitName, op.Name);
                    op.Reserve(ImportArrayStorage(capacity, 1)); op.Charge(capacity); var next = new byte[capacity];
                    for (var at = 0; at < length; at += 1024)
                    { var count = Math.Min(1024, length - at); op.Charge(count); bytes.AsSpan(at, count).CopyTo(next.AsSpan(at, count)); }
                    var old = bytes.Length; bytes = next; if (old != 0) op.Release(ImportArrayStorage(old, 1));
                }
                var requested = (int)Math.Min(1024, Math.Min(bytes.Length - length, inputLimit - length));
                op.Charge(requested);
                var read = asynchronous ? await source.ReadAsync(bytes.AsMemory(length, requested), token).ConfigureAwait(false) : source.Read(bytes.AsSpan(length, requested));
                op.Check(); if (read < 0 || read > requested) throw new IOException("Invalid profile input read count.");
                if (read == 0) break; length += read;
            }
            probe = null; op.Release(ImportArrayStorage(1, 1));
            op.Reserve(1024);
            limits = new() { MaxIccProfileBytes = options.MaxIccProfileBytes, MaxIccTags = options.MaxIccTags,
                MaxIccCurveSamples = options.MaxIccCurveSamples, MaxIccTableEntries = options.MaxIccTableEntries,
                MaxColorSpaceDepth = options.MaxColorSpaceDepth };
            context = new(limits, op.Charge, op.Check, amount => { if (amount >= 0) op.Reserve(amount); else op.Release(-amount); }, op.Name);
            var facts = IccProfileData.Validate(bytes.AsMemory(0, length), context);
            context = null; limits = null; op.Release(1024);
            RequireCapacity(options.MaxColorComponents, facts.Components, "MaxColorComponents", op.Name);
            op.Reserve(512); op.Charge(2);
            definition = new() { Id = iccProfileCount + 1, Components = facts.Components, Bytes = bytes, Length = length,
                SourceCapability = facts.SourceCapability, DestinationCapability = facts.DestinationCapability, Printer = facts.Printer };
            var handle = new PdfIccProfile(this, definition); definition.Handle = handle;
            if (!leaveOpen) { closed = true; if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
            op.Charge(2); op.Commit(); definition.Next = iccProfiles; iccProfiles = definition; iccProfileCount++;
            colorDataBytes += length; committed = true; return handle;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (acquired && !leaveOpen && !closed)
                {
                    closed = true;
                    try { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
                    catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                if (!committed && definition is not null)
                { definition.Bytes = []; definition.Handle = null; definition.Next = null; definition.Length = 0; }
                definition = null; bytes = []; probe = null; context = null; limits = null; source = null!;
            }
        }
    }

    public PdfColorSpace AddIccBased(PdfIccProfile profile, PdfColorSpace? alternate = null,
        ReadOnlyMemory<decimal> range = default, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(AddIccBased), cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(profile);
        if (!ReferenceEquals(profile.Owner, this) || profile.Identity is not IccProfileDefinition data)
            throw new ArgumentException("Profile belongs to a different builder.", nameof(profile));
        if (!data.SourceCapability) throw new PdfException("UnsupportedFeature", op.Name, featureId: "PDF-016");
        var basis = alternate is null ? null : RequireColorSpace(alternate);
        if (basis is not null && (basis.Kind > ColorSpaceKind.Lab || basis.Components != data.Components))
            throw new ArgumentException("Alternate must be a device or CIE space with matching components.", nameof(alternate));
        if (!range.IsEmpty)
        {
            if (range.Length != data.Components * 2) throw new ArgumentException("Range has an invalid length.", nameof(range));
            var nondefault = false;
            for (var i = 0; i < range.Length; i++)
            {
                op.Charge(1); var value = range.Span[i]; PatternNumber(value, nameof(range));
                if ((i & 1) != 0 && range.Span[i - 1] > value) throw new ArgumentException("Range endpoints must be ordered.", nameof(range));
                nondefault |= value != i % 2;
            }
            if (nondefault) throw new PdfException("UnsupportedFeature", op.Name, featureId: "PDF-016");
        }
        AdmitColorDefinition(data.Components, op);
        RequireCapacity(options.MaxColorSpaceDepth, 2, "MaxColorSpaceDepth", op.Name);
        op.Reserve(512); op.Charge(2);
        var definition = new ColorSpaceDefinition { Id = colorSpaceCount + 1, Kind = ColorSpaceKind.IccBased,
            Components = data.Components, Profile = data, Alternate = basis, Depth = 2 };
        var published = false;
        try
        {
            var handle = new PdfColorSpace(this, definition); definition.Handle = handle;
            op.Commit(); definition.Next = colorSpaces; colorSpaces = definition; colorSpaceCount++; nonDeviceColorSpaceCount++;
            published = true; return handle;
        }
        finally { if (!published) DropColorCandidate(definition); }
    }
}
