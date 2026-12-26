using System.Globalization;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool signingLinearizedBase;
    private long signingReferences;
    private long? signingReferenceLimit;
    private int? signingDepthLimit;
    internal sealed record SigningAppend(RevisionOutputPlan Output, PdfSignatureAppendFacts Facts);

    internal async ValueTask<SigningAppend> PlanSignatureAppend(string fieldName, int reservation,
        string? reason, string? location, DateTimeOffset? time, PdfSignatureSigningRequest limits, bool asynchronous)
    {
        signingReferences = 0; signingReferenceLimit = limits.References; signingDepthLimit = limits.Depth;
        try { return await PlanSignatureAppendCore(fieldName, reservation, reason, location, time, limits, asynchronous).ConfigureAwait(false); }
        finally { signingReferenceLimit = null; signingDepthLimit = null; signingReferences = 0; }
    }
    private void CountSigningReference()
    {
        if (signingReferenceLimit is not { } cap) return;
        budget.Work(1); if (signingReferences == cap) throw budget.Limit("MaxSigningReferences"); signingReferences++;
    }
    private async ValueTask<SigningAppend> PlanSignatureAppendCore(string fieldName, int reservation,
        string? reason, string? location, DateTimeOffset? time, PdfSignatureSigningRequest limits, bool asynchronous)
    {
        PdfException Refuse(string why, bool permission = false) => PdfSignatureSigningBridge.Failure(budget.OperationName, why, permission);
        int objects = 0;
        if (budget.Security is not null || (TryGet(revisionTrailer, "Encrypt", out var encryption) && encryption is not Null))
            throw SecurityUnsupported("EncryptedSigningUnavailable");
        var root = RequiredReference(revisionTrailer, "Root");
        var catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
        AdmitEdition(catalog); RefuseUnknownExtensions(catalog);
        if (VersionInfo?.EffectiveVersion != new PdfVersion(1, 7)) throw Refuse("SigningEditionUnsupported");
        Reject(catalog, "AA", "CatalogActionUnsupported"); Reject(catalog, "OpenAction", "CatalogActionUnsupported");
        if (!TryGet(catalog, "AcroForm", out var formValue) || formValue is Null) throw Refuse("FieldNotFound");
        var formReference = formValue as Reference;
        var form = RequireDictionary(await ResolveSigning(formValue, 1).ConfigureAwait(false));
        if (TryGet(form, "NeedAppearances", out var need) && need is not Null)
        {
            if (need is not Boolean b) throw SignatureMalformed();
            if (b.IsTrue) throw Refuse("NeedAppearancesUnsupported");
        }
        Reject(form, "XFA", "XfaSigningUnsupported"); Reject(form, "AA", "FormActionUnsupported");
        if (!TryGet(form, "Fields", out var fieldsValue)) throw Refuse("FieldNotFound");
        var fields = await ResolveSigning(fieldsValue, 1).ConfigureAwait(false) as Array ?? throw SignatureMalformed();
        budget.Storage(512); var visited = new HashSet<(long, int)>();
        Reference? selected = null; Dictionary? selectedBody = null;
        foreach (var raw in fields.Items) await Field(raw, null, null, 0, false, null, 1).ConfigureAwait(false);
        if (selected is null || selectedBody is null) throw Refuse("FieldNotFound");
        int flags = 0;
        if (TryGet(form, "SigFlags", out var sigFlags) && sigFlags is not Null)
        { flags = SigningFlags(await ResolveSigning(sigFlags, 1).ConfigureAwait(false)); }
        long size = RequiredInteger(revisionTrailer, "Size");
        if (size <= 0 || size == long.MaxValue) throw SignatureMalformed();
        if (RevisionEntry(size, asynchronous, out _)) throw SignatureMalformed();
        var signatureReference = new Reference(size, 0);
        budget.Storage(512); var replacements = new SortedDictionary<long, (Reference Reference, Dictionary Body)>();
        var fieldCopy = CopySigning(selectedBody); SetSigning(fieldCopy, "V", signatureReference);
        replacements.Add(selected.Object, (selected, fieldCopy)); budget.Storage(192);
        var formCopy = CopySigning(form); SetSigning(formCopy, "SigFlags", new Number(flags | 3, flags | 3));
        if (formReference is not null)
        {
            if (formReference.Object == selected.Object) throw Refuse("FieldGraphProfile");
            replacements.Add(formReference.Object, (formReference, formCopy)); budget.Storage(192);
        }
        else
        {
            if (root.Object == selected.Object) throw Refuse("FieldGraphProfile");
            var catalogCopy = CopySigning(catalog); SetSigning(catalogCopy, "AcroForm", formCopy);
            replacements.Add(root.Object, (root, catalogCopy)); budget.Storage(192);
        }
        if (replacements.Count + 1 > limits.RevisionObjects) throw budget.Limit("MaxSigningRevisionObjects");
        var output = new RevisionOutputPlan(budget, Math.Min(limits.OutputBytes, limits.ScratchBytes), budget.Length, 0,
            limits.OutputBytes <= limits.ScratchBytes ? "MaxSigningOutputBytes" : "MaxSigningScratchBytes", retireBytes: true);
        try
        {
            budget.Storage(256); var rows = new SortedDictionary<long, (long Offset, int Generation)>();
            output.Ascii("\n");
            foreach (var replacement in replacements.Values)
            {
                budget.Work(1); budget.Storage(128);
                rows.Add(replacement.Reference.Object, (output.AbsolutePosition, replacement.Reference.Generation));
                Header(replacement.Reference); SerializeRevisionValue(replacement.Body, output, 0); output.Ascii("\nendobj\n");
            }
            long signatureOffset = output.AbsolutePosition; rows.Add(signatureReference.Object, (signatureOffset, 0)); budget.Storage(128);
            Header(signatureReference); output.Ascii("<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [");
            budget.Storage(128); budget.Work(8); var rangeSlots = new long[4];
            for (int i = 0; i < 4; i++) { rangeSlots[i] = output.AppendedBytes; output.Ascii("00000000000000000000 "); }
            output.Ascii("] /Contents "); long gapStart = output.AbsolutePosition;
            output.Ascii("<"); for (int i = 0; i < reservation; i++) { budget.Work(1); output.Ascii("00"); } output.Ascii(">");
            long gapEnd = output.AbsolutePosition;
            Optional("Reason", reason); Optional("Location", location);
            if (time is { } supplied) Optional("M", "D:" + supplied.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "Z");
            output.Ascii(" >>\nendobj\n"); long xref = output.AbsolutePosition;
            output.Ascii("xref\n");
            foreach (var row in rows)
            {
                budget.Work(1); output.Ascii($"{row.Key.ToString(CultureInfo.InvariantCulture)} 1\n");
                if (row.Value.Offset > 9999999999L || row.Value.Generation > 65535) throw Refuse("SigningOffsetProfile");
                output.Ascii(row.Value.Offset.ToString("D10", CultureInfo.InvariantCulture) + " "
                    + row.Value.Generation.ToString("D5", CultureInfo.InvariantCulture) + " n \n");
            }
            var trailer = CopySigning(revisionTrailer);
            foreach (string key in new[] { "XRefStm", "Type", "W", "Index", "Length", "Filter", "DecodeParms" }) RemoveSigning(trailer, key);
            SetSigning(trailer, "Size", new Number(size + 1, size + 1)); SetSigning(trailer, "Prev", new Number(revisionXref, revisionXref));
            output.Ascii("trailer\n"); SerializeRevisionValue(trailer, output, 0);
            output.Ascii("\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF");
            output.Complete(xref, replacements.Count, 1, 0);
            long length = output.AbsolutePosition;
            budget.Storage(128); budget.Work(4); long[] ranges = [0, gapStart, gapEnd, length - gapEnd];
            for (int i = 0; i < 4; i++) output.PatchAscii(rangeSlots[i], ranges[i].ToString("D20", CultureInfo.InvariantCulture));
            budget.Storage(256); return new(output, new(budget.Length, length, gapStart, gapEnd, signingLinearizedBase));
        }
        catch { output.ClearOwnedBytes(); throw; }

        void Header(Reference reference) => output.Ascii(reference.Object.ToString(CultureInfo.InvariantCulture) + " "
            + reference.Generation.ToString(CultureInfo.InvariantCulture) + " obj\n");
        void Optional(string key, string? value)
        {
            if (value is null) return;
            budget.Work(2L * value.Length + 4); budget.Storage(128L + 2L * value.Length);
            var bytes = new byte[checked(2 + 2 * value.Length)]; bytes[0] = 254; bytes[1] = 255;
            for (int i = 0; i < value.Length; i++) { bytes[2 + i * 2] = (byte)(value[i] >> 8); bytes[3 + i * 2] = (byte)value[i]; }
            TrackSignatureText(bytes); output.Ascii(" /" + key + " "); SerializeRevisionValue(new Text(bytes), output, 0);
        }
        async ValueTask<Value> ResolveSigning(Value value, int depth)
        {
            budget.Work(1);
            if (depth > limits.Depth) throw budget.Limit("MaxSigningDepth");
            if (value is not Reference reference) return value;
            CountSigningReference();
            return await RevisionResolve(reference, depth, asynchronous).ConfigureAwait(false);
        }
        async ValueTask Field(Value raw, Name? inheritedType, string? parentPath, int inheritedFlags,
            bool inheritedConstraint, Reference? parent, int depth)
        {
            budget.Work(1); if (++objects > limits.RevisionObjects) throw budget.Limit("MaxSigningRevisionObjects");
            if (raw is not Reference reference) throw Refuse("FieldGraphProfile");
            budget.Storage(768);
            if (!visited.Add((reference.Object, reference.Generation))) throw Refuse("FieldGraphProfile");
            var body = RequireDictionary(await ResolveSigning(raw, depth).ConfigureAwait(false));
            if (TryGet(body, "Parent", out var backlink) && backlink is not Null
                && (backlink is not Reference back || parent is null || back != parent)) throw SignatureMalformed();
            Name? type = inheritedType;
            if (TryGet(body, "FT", out var ft) && ft is not Null) type = ft as Name ?? throw SignatureMalformed();
            int fieldFlags = inheritedFlags;
            if (TryGet(body, "Ff", out var ff) && ff is not Null) fieldFlags = SigningFlags(await ResolveSigning(ff, depth + 1).ConfigureAwait(false));
            string? path = parentPath; bool ownName = TryGet(body, "T", out var t) && t is not Null;
            if (ownName)
            {
                string part = await SignatureText(t!, depth, asynchronous).ConfigureAwait(false);
                budget.Work(part.Length + (long)(parentPath?.Length ?? 0) + 1);
                budget.Storage(128L + 2L * (part.Length + (long)(parentPath?.Length ?? 0) + 1));
                path = parentPath is null ? part : parentPath + "." + part;
            }
            bool constraints = inheritedConstraint || Present(body, "SV") || Present(body, "Lock") || Present(body, "AA") || Present(body, "A");
            Array? kids = null;
            if (TryGet(body, "Kids", out var children) && children is not Null)
                kids = await ResolveSigning(children, depth + 1).ConfigureAwait(false) as Array ?? throw SignatureMalformed();
            bool widgetOnly = !ownName && !Present(body, "FT") && TryGet(body, "Subtype", out var sub)
                && sub is Name subtype && Matches(subtype.Bytes, "Widget");
            if (widgetOnly && path == fieldName && constraints) throw Refuse("FieldConstraintUnsupported");
            bool terminal = true;
            if (kids is not null)
                foreach (var child in kids.Items)
                {
                    var childBody = RequireDictionary(await ResolveSigning(child, depth + 1).ConfigureAwait(false));
                    if (Present(childBody, "T") || Present(childBody, "FT") || Present(childBody, "Kids")) terminal = false;
                }
            if (!widgetOnly && type is not null && Matches(type.Bytes, "Sig") && path == fieldName && terminal)
            {
                if (selected is not null) throw Refuse("AmbiguousField");
                if ((fieldFlags & 1) != 0) throw Refuse("FieldReadOnly", true);
                if (Present(body, "SV")) throw Refuse("SeedValueUnsupported");
                if (Present(body, "Lock")) throw Refuse("FieldLockUnsupported");
                if (constraints) throw Refuse("FieldConstraintUnsupported");
                if (Present(body, "V") || Present(body, "DV")) throw Refuse("ExistingSignature");
                selected = reference; selectedBody = body;
            }
            if (kids is not null)
                foreach (var child in kids.Items) await Field(child, type, path, fieldFlags, constraints, reference, depth + 1).ConfigureAwait(false);
        }
        bool Present(Dictionary dictionary, string key) => TryGet(dictionary, key, out var value) && value is not Null;
        void Reject(Dictionary dictionary, string key, string why) { if (Present(dictionary, key)) throw Refuse(why); }
    }

    private Dictionary CopySigning(Dictionary source)
    {
        budget.Storage(128); var values = new SortedDictionary<byte[], Value>(new ByteComparer(budget));
        foreach (var pair in source.Items) { budget.Work(1); budget.Storage(96); values.Add(pair.Key, pair.Value); }
        return new(values);
    }
    private void SetSigning(Dictionary target, string key, Value value)
    { budget.Work(key.Length + 1L); budget.Storage(96 + key.Length); target.MutableItems[System.Text.Encoding.ASCII.GetBytes(key)] = value; }
    private void RemoveSigning(Dictionary target, string key)
    { budget.Work(key.Length + 1L); budget.Storage(64 + key.Length); target.MutableItems.Remove(System.Text.Encoding.ASCII.GetBytes(key)); }
    private int SigningFlags(Value value)
    {
        if (value is not Number { Integer: { } integer } || integer is < 0 or > int.MaxValue) throw SignatureMalformed();
        return (int)integer;
    }
}
