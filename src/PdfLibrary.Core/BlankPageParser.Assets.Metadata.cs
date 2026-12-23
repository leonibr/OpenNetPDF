namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private void AssetNode()
    {
        budget.Work(1);
        if (assetMetadataNodes >= assetLimits.MaxMetadataNodes) throw budget.Limit("MaxMetadataNodes");
        assetMetadataNodes++; budget.Storage(192);
    }
    private PdfAssetMetadata AssetNull() { AssetNode(); return new(PdfAssetMetadataKind.Null); }
    private PdfAssetMetadata AssetName(string name) { AssetNode(); return new(PdfAssetMetadataKind.Name, name: name); }
    private PdfAssetMetadata AssetNumber(double value)
    { AssetNode(); if (!double.IsFinite(value)) throw AssetMalformed(); return new(PdfAssetMetadataKind.Number, number: value); }
    private PdfAssetMetadata AssetBoolean(bool value)
    { AssetNode(); return new(PdfAssetMetadataKind.Boolean, boolean: value); }
    private PdfAssetMetadata AssetArray(PdfAssetMetadata[] values)
    { AssetNode(); budget.Storage(128); return new(PdfAssetMetadataKind.Array, items: values); }
    private PdfAssetMetadata AssetDictionary(params PdfAssetMetadataEntry[] entries)
    { AssetNode(); budget.Storage(128 + 48L * entries.Length); return new(PdfAssetMetadataKind.Dictionary, entries: entries); }
    private PdfAssetMetadata AssetNumbers(params double[] values)
    {
        budget.Storage(128 + 8L * values.Length); var nodes = new PdfAssetMetadata[values.Length];
        for (var i = 0; i < nodes.Length; i++) { budget.Work(1); nodes[i] = AssetNumber(values[i]); }
        return AssetArray(nodes);
    }
    private PdfAssetMetadata AssetMatrix(TextMatrix matrix)
    {
        if (!double.IsFinite(matrix.A) || !double.IsFinite(matrix.B) || !double.IsFinite(matrix.C)
            || !double.IsFinite(matrix.D) || !double.IsFinite(matrix.E) || !double.IsFinite(matrix.F))
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-032");
        return AssetNumbers(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F);
    }
    private string AssetLatin1(byte[] bytes)
    {
        budget.Storage(64 + 2L * bytes.Length);
        return string.Create(bytes.Length, (bytes, budget), static (target, state) =>
        {
            for (var at = 0; at < target.Length; at += 1024)
            {
                int count = Math.Min(1024, target.Length - at); state.budget.Work(count);
                for (var i = 0; i < count; i++) target[at + i] = (char)state.bytes[at + i];
            }
        });
    }

    private sealed class AssetProjectionFrame(Value value, AssetProjectionFrame? parent, int depth)
    {
        internal Value Value = value;
        internal readonly AssetProjectionFrame? Parent = parent;
        internal readonly int Depth = depth;
        internal Reference? Reference;
        internal PdfAssetMetadata[]? Items;
        internal PdfAssetMetadataEntry[]? Entries;
        internal IEnumerator<KeyValuePair<byte[], Value>>? Enumerator;
        internal string? Key;
        internal int At;
        internal bool Entered;
    }

    private async ValueTask<PdfAssetMetadata> AssetProject(Value value, bool asynchronous)
    {
        budget.Storage(1024);
        AssetProjectionFrame? frame = null; PdfAssetMetadata? completed = null;
        try
        {
            budget.Storage(256); frame = new(value, null, 0);
            while (frame is not null)
            {
                budget.Work(1);
                if (frame.Depth > assetLimits.MaxMetadataDepth) throw budget.Limit("MaxMetadataDepth");
                if (completed is not null)
                {
                    if (frame.Items is not null) frame.Items[frame.At++] = completed;
                    else if (frame.Entries is not null)
                    {
                        budget.Storage(48); frame.Entries[frame.At++] = new(frame.Key!, completed); frame.Key = null;
                    }
                    else
                    { frame = frame.Parent; continue; }
                    completed = null;
                }
                if (!frame.Entered)
                {
                    frame.Entered = true;
                    if (frame.Value is Reference reference)
                    {
                        for (var parent = frame.Parent; parent is not null; parent = parent.Parent)
                        { budget.Work(1); if (parent.Reference == reference) throw AssetMalformed(); }
                        var header = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                        if (header.Stream)
                        {
                            int index = await AddAssetResource(reference, asynchronous).ConfigureAwait(false);
                            AssetNode(); completed = new(PdfAssetMetadataKind.AssetReference, asset: index);
                            frame = frame.Parent; continue;
                        }
                        frame.Reference = reference;
                        budget.Storage(256); frame = new(header.Value, frame, frame.Depth + 1); continue;
                    }
                    switch (frame.Value)
                    {
                        case Null: completed = AssetNull(); break;
                        case Boolean boolean: completed = AssetBoolean(boolean.IsTrue); break;
                        case Number number: completed = AssetNumber(number.Real); break;
                        case Name name: completed = AssetName(AssetLatin1(name.Bytes)); break;
                        case Text text:
                            AssetNode(); budget.Storage(128 + text.Bytes.LongLength); var bytes = new byte[text.Bytes.Length];
                            for (var at = 0; at < bytes.Length; at += 1024)
                            {
                                int count = Math.Min(1024, bytes.Length - at); budget.Work(count);
                                text.Bytes.AsSpan(at, count).CopyTo(bytes.AsSpan(at, count));
                            }
                            completed = new(PdfAssetMetadataKind.ByteString, bytes: bytes); break;
                        case Array array:
                            if (array.Items.Count > assetLimits.MaxMetadataNodes - assetMetadataNodes) throw budget.Limit("MaxMetadataNodes");
                            budget.Storage(128 + 8L * array.Items.Count); frame.Items = new PdfAssetMetadata[array.Items.Count]; break;
                        case Dictionary dictionary:
                            if (dictionary.Items.Count > assetLimits.MaxMetadataNodes - assetMetadataNodes) throw budget.Limit("MaxMetadataNodes");
                            budget.Storage(256 + 8L * dictionary.Items.Count);
                            frame.Entries = new PdfAssetMetadataEntry[dictionary.Items.Count]; frame.Enumerator = dictionary.Items.GetEnumerator(); break;
                        default: throw AssetMalformed();
                    }
                    if (completed is not null) { frame = frame.Parent; continue; }
                }
                if (frame.Items is not null)
                {
                    if (frame.At == frame.Items.Length)
                    { completed = AssetArray(frame.Items); frame.Items = null; frame = frame.Parent; continue; }
                    var child = ((Array)frame.Value).Items[frame.At];
                    budget.Storage(256); frame = new(child, frame, frame.Depth + 1); continue;
                }
                if (frame.Entries is not null)
                {
                    if (frame.At == frame.Entries.Length)
                    {
                        completed = AssetDictionary(frame.Entries); frame.Enumerator!.Dispose(); frame.Enumerator = null;
                        frame.Entries = null; frame = frame.Parent; continue;
                    }
                    if (!frame.Enumerator!.MoveNext()) throw AssetMalformed();
                    var entry = frame.Enumerator.Current; frame.Key = AssetLatin1(entry.Key);
                    budget.Storage(256); frame = new(entry.Value, frame, frame.Depth + 1); continue;
                }
                throw AssetMalformed();
            }
            return completed ?? throw AssetMalformed();
        }
        finally
        {
            while (frame is not null)
            { frame.Enumerator?.Dispose(); frame.Enumerator = null; frame = frame.Parent; }
            completed = null; value = null!; budget.ReleaseStorage(1024);
        }
    }

    private async ValueTask<PdfAssetMetadata> AssetGraphicsState(Dictionary? resources, SourceTransparency transparency, bool asynchronous)
    {
        budget.Storage(4096 + 8L * (assetClip?.Count ?? 0));
        var clips = new PdfAssetMetadata[assetClip?.Count ?? 0];
        for (var item = assetClip; item is not null; item = item.Previous)
        { budget.Work(1); clips[item.Count - 1] = item.Value; }
        budget.Storage(128 + 8L * (assetGroup?.Count ?? 0));
        var groups = new PdfAssetMetadata[assetGroup?.Count ?? 0];
        for (var item = assetGroup; item is not null; item = item.Previous)
        {
            budget.Work(1);
            if (item.Reference is { } reference)
            {
                var header = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                if (header.Value is not Dictionary dictionary || !TryGet(dictionary, "Group", out var group)) throw AssetMalformed();
                groups[item.Count - 1] = await AssetProject(group, asynchronous).ConfigureAwait(false);
            }
            else
            {
                groups[item.Count - 1] = await AssetProject(item.Page!, asynchronous).ConfigureAwait(false);
            }
        }
        PdfAssetMetadata mask = AssetNull();
        for (var state = assetMaskState; state is not null; state = state.Previous)
        {
            budget.Work(1);
            if (await AssetResolve(state.Value, asynchronous).ConfigureAwait(false) is not Dictionary dictionary) throw AssetMalformed();
            if (!TryGet(dictionary, "SMask", out var rawMask)) continue;
            var resolvedMask = await AssetResolve(rawMask, asynchronous).ConfigureAwait(false);
            mask = resolvedMask is Name none && Matches(none.Bytes, "None") ? AssetNull()
                : await AssetProject(rawMask, asynchronous).ConfigureAwait(false);
            break;
        }
        var defaults = await AssetColorDefaults(resources, asynchronous).ConfigureAwait(false);
        var fillPaint = await AssetFillPaint(asynchronous).ConfigureAwait(false);
        var colorCommands = await AssetCommandMetadata(assetColorCommands, fill: false, asynchronous).ConfigureAwait(false);
        var colorState = AssetDictionary(new("StrokeOverprint", AssetBoolean(transparency.StrokeOverprint)),
            new("FillOverprint", AssetBoolean(transparency.FillOverprint)), new("OverprintMode", AssetNumber(transparency.OverprintMode)),
            new("RenderingIntent", AssetName(transparency.Intent.ToString())), new("Commands", colorCommands));
        return AssetDictionary(new("Clips", AssetArray(clips)), new("Transparency", AssetDictionary(
            new("StrokeAlpha", AssetNumber(transparency.Stroke)), new("FillAlpha", AssetNumber(transparency.Fill)),
            new("BlendMode", AssetName(transparency.Blend.ToString())), new("SoftMask", mask), new("Groups", AssetArray(groups)))),
            new("ColorDefaults", defaults), new("FillPaint", fillPaint), new("ColorState", colorState));
    }

    private async ValueTask<PdfAssetMetadata> AssetColorDefaults(Dictionary? resources, bool asynchronous)
    {
        budget.Storage(1024);
        var entries = new AssetList<PdfAssetMetadataEntry>(budget);
        if (resources is not null && TryGet(resources, "ColorSpace", out var raw))
        {
            var resolved = await AssetResolve(raw, asynchronous).ConfigureAwait(false);
            if (resolved is not Null and not Dictionary) throw AssetMalformed();
            var spaces = resolved as Dictionary;
            for (int i = 0; i < 3; i++)
            {
                budget.Work(1); string key = i == 0 ? "DefaultCMYK" : i == 1 ? "DefaultGray" : "DefaultRGB";
                if (spaces is null || !TryGet(spaces, key, out var value)) continue;
                var projection = await AssetProject(value, asynchronous).ConfigureAwait(false);
                budget.Storage(48); AddAssetList(entries, new PdfAssetMetadataEntry(key, projection));
            }
        }
        return AssetDictionary(CopyList(entries));
    }

    private async ValueTask<PdfAssetMetadata> AssetFillPaint(bool asynchronous)
    {
        budget.Storage(1024);
        return AssetDictionary(new("InitialColorSpace", AssetName("DeviceGray")),
            new("InitialComponents", AssetNumbers(0)),
            new("Commands", await AssetCommandMetadata(assetFillCommands, fill: true, asynchronous).ConfigureAwait(false)));
    }

    private async ValueTask<PdfAssetMetadata> AssetCommandMetadata(AssetCommand? head, bool fill, bool asynchronous)
    {
        budget.Storage(2048 + 16L * (head?.Count ?? 0));
        var ordered = new AssetCommand[head?.Count ?? 0];
        var commands = new PdfAssetMetadata[ordered.Length];
        for (var command = head; command is not null; command = command.Previous)
        { budget.Work(1); ordered[command.Count - 1] = command; }
        PdfAssetMetadata colorSpace = AssetName("DeviceGray"), pattern = AssetNull();
        for (int i = 0; i < ordered.Length; i++)
        {
            budget.Work(1); var command = ordered[i];
            budget.Storage(128 + 8L * command.Operands.Length);
            var operands = new PdfAssetMetadata[command.Operands.Length];
            for (int at = 0; at < operands.Length; at++)
            { budget.Work(1); operands[at] = await AssetProject(command.Operands[at], asynchronous).ConfigureAwait(false); }
            if (fill)
            {
                switch (command.Operator)
                {
                    case "g": case "rg": case "k": case "G": case "RG": case "K":
                        colorSpace = AssetName(command.Operator is "g" or "G" ? "DeviceGray" : command.Operator is "rg" or "RG" ? "DeviceRGB" : "DeviceCMYK");
                        pattern = AssetNull(); break;
                    case "cs": case "CS":
                        if (command.Operands.Length != 1 || command.Operands[0] is not Name name) throw AssetMalformed();
                        Value selection = IsBuiltinPatternSpace(name) ? name
                            : await AssetNamedResource(name, command.Resources, "ColorSpace", asynchronous).ConfigureAwait(false);
                        colorSpace = await AssetProject(selection, asynchronous).ConfigureAwait(false); pattern = AssetNull(); break;
                    case "scn": case "SCN":
                        if (command.Operands.Length > 0 && command.Operands[^1] is Name patternName)
                        {
                            var selectionPattern = await AssetNamedResource(patternName, command.Resources, "Pattern", asynchronous).ConfigureAwait(false);
                            pattern = await AssetProject(selectionPattern, asynchronous).ConfigureAwait(false);
                        }
                        break;
                }
                commands[i] = AssetDictionary(new("Operator", AssetName(command.Operator)), new("Operands", AssetArray(operands)),
                    new("Matrix", AssetMatrix(command.Matrix)), new("ColorSpace", colorSpace), new("Pattern", pattern));
            }
            else
            {
                PdfAssetMetadata resource = AssetNull();
                if (command.Operator == "gs")
                {
                    if (command.Operands.Length != 1 || command.Operands[0] is not Name name) throw AssetMalformed();
                    var selected = await AssetNamedResource(name, command.Resources, "ExtGState", asynchronous).ConfigureAwait(false);
                    resource = await AssetProject(selected, asynchronous).ConfigureAwait(false);
                }
                commands[i] = AssetDictionary(new("Operator", AssetName(command.Operator)), new("Operands", AssetArray(operands)),
                    new("Matrix", AssetMatrix(command.Matrix)), new("Resource", resource));
            }
        }
        return AssetArray(commands);
    }

    private async ValueTask<Value> AssetNamedResource(Name name, Dictionary? resources, string family, bool asynchronous)
    {
        budget.Storage(512);
        try
        {
            budget.Work(1);
            if (resources is null || !TryGet(resources, family, out var raw)
                || await AssetResolve(raw, asynchronous).ConfigureAwait(false) is not Dictionary definitions
                || !definitions.Items.TryGetValue(name.Bytes, out var selected)) throw AssetMalformed();
            return selected;
        }
        finally { resources = null; name = null!; budget.ReleaseStorage(512); }
    }

    private sealed record AssetMetadataVisit(PdfAssetMetadata Value, int Depth, AssetMetadataVisit? Next);
    private int[] AssetDependencies(PdfAssetMetadata value, int exclude, PdfAssetMetadata? additional = null)
    {
        budget.Storage(512);
        var indices = new AssetList<int>(budget);
        budget.Storage(64); AssetMetadataVisit? pending = new(value, 0, null);
        if (additional is not null) { budget.Storage(64); pending = new(additional, 0, pending); }
        while (pending is not null)
        {
            var item = pending; pending = item.Next; budget.Work(1);
            if (item.Depth > assetLimits.MaxMetadataDepth) throw budget.Limit("MaxMetadataDepth");
            if (item.Value.AssetIndex is { } index && index != exclude)
            {
                bool found = false;
                for (var i = 0; i < indices.Count; i++) { budget.Work(1); if (indices[i] == index) { found = true; break; } }
                if (!found) AddAssetList(indices, index);
            }
            foreach (var child in item.Value.Items)
            { budget.Work(1); budget.Storage(64); pending = new(child, item.Depth + 1, pending); }
            foreach (var child in item.Value.Entries)
            { budget.Work(1); budget.Storage(64); pending = new(child.Value, item.Depth + 1, pending); }
        }
        return CopyList(indices);
    }
}
