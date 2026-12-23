namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask InspectSignatureView(SignatureView view, List<SignatureView> views,
        PdfSignatureRevision[] revisions, List<PdfSignatureInfo> output, bool asynchronous)
    {
        budget.Storage(512);
        var visited = new HashSet<(long, int)>();
        var root = RequiredReference(view.Trailer, "Root");
        var catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
        RequireName(catalog, "Type", "Catalog");
        if (TryGet(catalog, "AcroForm", out var form) && form is not Null) {
            var dictionary = RequireDictionary(await SignatureResolve(form, 1, asynchronous).ConfigureAwait(false));
            if (TryGet(dictionary, "Fields", out var fields) && fields is not Null) {
                var array = await SignatureResolve(fields, 2, asynchronous).ConfigureAwait(false) as Array ?? throw SignatureMalformed();
                foreach (var field in array.Items)
                    await Field(field, null, null, null, null, null, null, 1).ConfigureAwait(false);
            }
        }
        if (TryGet(catalog, "Perms", out var permissions) && permissions is not Null) {
            var dictionary = RequireDictionary(await SignatureResolve(permissions, 1, asynchronous).ConfigureAwait(false));
            Reference container = permissions as Reference ?? root;
            foreach (var pair in dictionary.Items) {
                budget.Work(1); if (pair.Value is Null) continue;
                if (!Matches(pair.Key, "DocMDP") && !Matches(pair.Key, "UR") && !Matches(pair.Key, "UR3"))
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-051");
                string role = SignatureName(new Name(pair.Key));
                await Signature(pair.Value, container, permissions is Reference ? role : "Perms." + role, null, role).ConfigureAwait(false);
            }
        }

        async ValueTask Field(Value raw, Name? inheritedType, Value? inheritedValue, Reference? valueOwner,
            Value? inheritedDefault, Reference? defaultOwner, string? parentPath, int depth, Reference? parent = null)
        {
            budget.Work(1);
            if (depth > Math.Min(64, budget.Limits.MaxReferenceTraversalDepth)) throw budget.Limit("MaxReferenceTraversalDepth");
            if (++signatureFieldNodes > signatureInspection!.MaxFieldNodes) throw budget.Limit("MaxFieldNodes");
            if (signatureFieldNodes > budget.Limits.MaxFormNodes) throw budget.Limit("MaxFormNodes");
            budget.Storage(768);
            if (raw is not Reference reference || !visited.Add((reference.Object, reference.Generation))) throw SignatureMalformed();
            var dictionary = RequireDictionary(await RevisionResolve(reference, depth, asynchronous).ConfigureAwait(false));
            if (inspectApprovalSigningPolicies)
            {
                if (TryGet(dictionary, "SV", out var seed) && seed is not Null)
                    throw PdfSignatureSigningBridge.Failure(budget.OperationName, "SeedValueUnsupported");
                if (TryGet(dictionary, "Lock", out var fieldLock) && fieldLock is not Null)
                    throw PdfSignatureSigningBridge.Failure(budget.OperationName, "FieldLockUnsupported");
            }
            if (TryGet(dictionary, "Parent", out var backlink) && backlink is not Null
                && (parent is null || backlink is not Reference actual || actual != parent)) throw SignatureMalformed();
            Name? type = inheritedType;
            if (TryGet(dictionary, "FT", out var ft) && ft is not Null) type = ft as Name ?? throw SignatureMalformed();
            bool hasName = TryGet(dictionary, "T", out var name) && name is not Null;
            string? path = parentPath;
            if (hasName) {
                string partial = await SignatureText(name!, depth, asynchronous).ConfigureAwait(false);
                budget.Storage(checked(128L + 2L * ((parentPath?.Length ?? 0) + partial.Length + 1)));
                budget.Work((parentPath?.Length ?? 0) + (long)partial.Length + 1);
                path = parentPath is null ? partial : parentPath + "." + partial;
            }
            Value? value = inheritedValue, defaults = inheritedDefault;
            Reference? owner = valueOwner, defaultContainer = defaultOwner;
            bool ownValue = TryGet(dictionary, "V", out var own);
            if (ownValue) { value = own; owner = reference; }
            if (TryGet(dictionary, "DV", out var dv)) { defaults = dv; defaultContainer = reference; }
            bool widgetOnly = !hasName && !ownValue && !TryGet(dictionary, "FT", out _)
                && TryGet(dictionary, "Subtype", out var subtype) && subtype is Name widget && Matches(widget.Bytes, "Widget");
            if (!widgetOnly && type is not null && Matches(type.Bytes, "Sig")) {
                if (defaults is not (null or Null)) {
                    _ = defaultContainer;
                    var error = new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-051");
                    error.Data["PdfLibrary.SignatureReason"] = "SignatureDefaultValueUnsupported"; throw error;
                }
                if (value is null or Null) {
                    Add(new(view.Index, SignatureDefinition(view, views, reference, "V"), path, "FieldValue",
                        null, null, null, null, null, null, false, [], PdfSignatureCoverage.UnsignedPlaceholder,
                        [], [], null, null, false, 0, null, 0, budget.Length, null));
                }
                else await Signature(value, owner ?? reference, "V", path, "FieldValue", reference).ConfigureAwait(false);
            }
            if (TryGet(dictionary, "Kids", out var children) && children is not Null) {
                var array = await SignatureResolve(children, depth + 1, asynchronous).ConfigureAwait(false) as Array ?? throw SignatureMalformed();
                foreach (var child in array.Items)
                    await Field(child, type, value, owner, defaults, defaultContainer, path, depth + 1, reference).ConfigureAwait(false);
            }
        }

        async ValueTask Signature(Value raw, Reference containing, string slot, string? field, string role, Reference? fieldBinding = null)
        {
            var actual = raw is Reference signatureReference ? await RevisionResolve(signatureReference, 1, asynchronous).ConfigureAwait(false) : raw;
            var dictionary = actual as Dictionary ?? throw SignatureMalformed();
            await ValidateSignatureReferenceGraph(dictionary, asynchronous).ConfigureAwait(false);
            if (TryGet(dictionary, "Type", out var type) && type is not Null && type is not Name)
                throw SignatureMalformed();
            var owner = raw as Reference ?? containing;
            var definition = SignatureDefinition(view, views, owner, raw is Reference ? "" : slot);
            Text? contents = null; bool direct = false;
            if (TryGet(dictionary, "Contents", out var value) && value is not Null) {
                direct = value is Text;
                contents = await SignatureResolve(value, 1, asynchronous).ConfigureAwait(false) as Text ?? throw SignatureMalformed();
                // The actual semantic owner, not lexical framing, selects this
                // one signature-specific security role. Other strings still decrypt.
                contents = contents with { SignatureContentsRole = true };
                long bytes = contents.Bytes.LongLength;
                if (bytes > signatureInspection!.MaxContentsBytes) throw budget.Limit("MaxContentsBytes");
                if (bytes > signatureInspection.MaxAggregateContentsBytes - signatureContentsBytes) throw budget.Limit("MaxAggregateContentsBytes");
                signatureContentsBytes += bytes; budget.Work(bytes); budget.Storage(128);
            }
            bool hasReferences = TryGet(dictionary, "Reference", out var references) && references is not Null;
            if (inspectApprovalSigningPolicies && (role != "FieldValue" || hasReferences))
                throw PdfSignatureSigningBridge.Failure(budget.OperationName, "PriorModificationPolicy");
            var methods = new List<string>(); budget.Storage(128);
            if (hasReferences) {
                var array = await SignatureResolve(references!, 1, asynchronous).ConfigureAwait(false) as Array ?? throw SignatureMalformed();
                foreach (var rawReference in array.Items) {
                    budget.Work(1);
                    var referenceDictionary = await SignatureResolve(rawReference, 2, asynchronous).ConfigureAwait(false) as Dictionary ?? throw SignatureMalformed();
                    if (TryGet(referenceDictionary, "TransformMethod", out var method) && method is not Null) {
                        budget.Storage(128); methods.Add(SignatureName(method as Name ?? throw SignatureMalformed()));
                    }
                }
            }
            var coverage = SignatureCoverage(dictionary, definition, owner, views, revisions, contents, direct);
            PdfSignatureDefinition? bindingDefinition = null;
            if (fieldBinding is not null) { budget.Storage(128); bindingDefinition = SignatureDefinition(view, views, fieldBinding, "Field"); }
            var item = new PdfSignatureInfo(view.Index, definition, field, role, OptionalName("Filter"), OptionalName("SubFilter"),
                await OptionalText("Name").ConfigureAwait(false), await OptionalText("Reason").ConfigureAwait(false),
                await OptionalText("Location").ConfigureAwait(false), await OptionalText("M").ConfigureAwait(false),
                hasReferences, methods.ToArray(), coverage.Coverage, coverage.Ranges, coverage.Excluded,
                direct ? contents?.LexicalStart : null,
                direct && contents?.LexicalStart is { } start && contents.LexicalEnd is { } end ? end - start : null,
                direct && contents is { LexicalHex: true, LexicalStart: not null, LexicalEnd: not null }, contents?.Bytes.LongLength ?? 0,
                coverage.Revision, coverage.End, budget.Length, coverage.Reason, SignatureDeclaredRanges(dictionary),
                TryGet(dictionary, "ByteRange", out var declared) && declared is Array) {
                    FieldDefinition = bindingDefinition, DictionaryType = OptionalName("Type") };
            Add(item);
            RetainSignatureCandidate(output.Count - 1, item, contents?.Bytes ?? []);
            string? OptionalName(string key) => !TryGet(dictionary, key, out var item) || item is Null ? null : SignatureName(item as Name ?? throw SignatureMalformed());
            async ValueTask<string?> OptionalText(string key)
                => !TryGet(dictionary, key, out var item) || item is Null ? null : await SignatureText(item, 1, asynchronous).ConfigureAwait(false);
        }
        void Add(PdfSignatureInfo item)
        {
            budget.Work(1);
            if (output.Count >= signatureInspection!.MaxSignatures) throw budget.Limit("MaxSignatures");
            budget.Storage(1024); output.Add(item);
        }
    }

    private async ValueTask<Value> SignatureResolve(Value value, int depth, bool asynchronous)
    {
        // References to references remain bounded, and cycles never resolve to
        // a successful best-effort inventory.
        for (int steps = depth; value is Reference reference; steps++) {
            budget.Work(1);
            if (steps > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
            value = await RevisionResolve(reference, steps, asynchronous).ConfigureAwait(false);
        }
        return value;
    }
    private async ValueTask ValidateSignatureReferenceGraph(Value value, bool asynchronous)
    {
        budget.Storage(768);
        var seen = new HashSet<(long, int)>();
        RevisionGraphFrame? current = new(value, 0, null);
        bool previousHeaders = revisionGraphHeaders; revisionGraphHeaders = true;
        try {
            while (current is not null) {
                budget.Work(1);
                if (!current.Entered) {
                    if (current.Depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
                    current.Entered = true; Value next = current.Value!;
                    if (next is Reference reference) {
                        if (!seen.Add((reference.Object, reference.Generation))) { current = Pop(current); continue; }
                        if (seen.Count > budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects");
                        budget.Storage(192);
                        next = await RevisionResolve(reference, current.Depth, asynchronous).ConfigureAwait(false);
                        if (next is Reference) { budget.Storage(512); current = new(next, current.Depth + 1, current); continue; }
                    }
                    if (next is Dictionary dictionary) current.Dictionary = dictionary.Items.GetEnumerator();
                    else current.Array = next as Array;
                }
                Value? child = null;
                if (current.Dictionary is not null && current.Dictionary.MoveNext()) child = current.Dictionary.Current.Value;
                else if (current.Array is not null && current.Next < current.Array.Items.Count) child = current.Array.Items[current.Next++];
                if (child is null) { current = Pop(current); continue; }
                budget.Storage(512); current = new(child, checked(current.Depth + 1), current);
            }
        }
        finally { revisionGraphHeaders = previousHeaders; while (current is not null) current = Pop(current); }

        RevisionGraphFrame? Pop(RevisionGraphFrame completed)
        {
            completed.Dictionary?.Dispose(); completed.Dictionary = null; completed.Array = null; completed.Value = null;
            budget.ReleaseStorage(512); return completed.Parent;
        }
    }
    private string SignatureName(Name name)
    {
        budget.Storage(checked(128L + 4L * name.Bytes.Length)); budget.Work(name.Bytes.Length);
        return System.Text.Encoding.Latin1.GetString(name.Bytes);
    }
    private async ValueTask<string> SignatureText(Value raw, int depth, bool asynchronous)
    {
        var text = await SignatureResolve(raw, depth, asynchronous).ConfigureAwait(false) as Text ?? throw SignatureMalformed();
        byte[] bytes = text.Bytes;
        bool unicode = bytes.Length >= 2 && bytes[0] == 254 && bytes[1] == 255;
        budget.Storage(checked(256L + 4L * bytes.Length)); budget.Work(bytes.Length);
        if (bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191) {
            if (VersionInfo?.EffectiveVersion != new PdfVersion(2, 0)) throw SignatureMalformed();
            int units = 0;
            for (int at = 3; at < bytes.Length;) { int scalar = InfoScalar(bytes, ref at, true); units = checked(units + (scalar > 65535 ? 2 : 1)); }
            var chars = new char[units]; int next = 0;
            try {
                for (int at = 3; at < bytes.Length;) {
                    int scalar = InfoScalar(bytes, ref at, true);
                    if (scalar <= 65535) chars[next++] = (char)scalar;
                    else { scalar -= 65536; chars[next++] = (char)(0xd800 + (scalar >> 10)); chars[next++] = (char)(0xdc00 + (scalar & 1023)); }
                }
                return new string(chars);
            }
            finally { if (budget.Security is not null) System.Array.Clear(chars); }
        }
        if (unicode) {
            if ((bytes.Length & 1) != 0) throw SignatureMalformed();
            var chars = new char[(bytes.Length - 2) / 2];
            try {
                for (int i = 0; i < chars.Length; i++) {
                    budget.Work(1); chars[i] = (char)((bytes[2 + 2 * i] << 8) | bytes[3 + 2 * i]);
                    if (char.IsLowSurrogate(chars[i]) && (i == 0 || !char.IsHighSurrogate(chars[i - 1]))) throw SignatureMalformed();
                    if (i > 0 && char.IsHighSurrogate(chars[i - 1]) && !char.IsLowSurrogate(chars[i])) throw SignatureMalformed();
                }
                if (chars.Length != 0 && char.IsHighSurrogate(chars[^1])) throw SignatureMalformed();
                return new string(chars);
            }
            finally { if (budget.Security is not null) System.Array.Clear(chars); }
        }
        var decoded = new char[bytes.Length];
        try {
            for (int i = 0; i < bytes.Length; i++) { budget.Work(1); if (!PdfDocEncodingData.TryDecode(bytes[i], out decoded[i])) throw SignatureMalformed(); }
            return new string(decoded);
        }
        finally { if (budget.Security is not null) System.Array.Clear(decoded); }
    }
}
