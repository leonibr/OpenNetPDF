namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private void ReadSourceDefaultColorSpaces(Dictionary resources, long origin)
    {
        if (FindDefaultScope(resources, origin) is not null) return;
        ColorDefinitionStorage(128, origin);
        var scope = new SourceDefaultScope(resources, sourceDefaultScopes);
        if (TryGet(resources, "ColorSpace", out var raw) && PatternResolve(raw) is not Null)
        {
            var dictionary = SourceColorDictionary(raw, origin, stream: false);
            for (int i = 0; i < 3; i++)
            {
                budget.Work(1, origin);
                string key = i == 0 ? "DefaultGray" : i == 1 ? "DefaultRGB" : "DefaultCMYK";
                if (!TryGet(dictionary, key, out var mapping) || PatternResolve(mapping) is Null)
                    continue;
                var node = ReadSourceColorSpace(mapping, origin);
                DefaultMapShape(node, i == 0 ? 1 : i == 1 ? 3 : 4, origin);
                // A replacement is already selected. Its complete dependency graph
                // is admitted without applying the resource defaults again.
                WalkSourceColorDefaults(node, resources, scope, false, origin);
                if (i == 0) scope.Gray = node;
                else if (i == 1) scope.Rgb = node;
                else scope.Cmyk = node;
            }
        }
        sourceDefaultScopes = scope;
    }

    private void AdmitSourceColorDefaults(SourceColorSpaceDefinition intrinsic,
        Dictionary? resources, long origin)
    {
        SourceDefaultScope? scope = null;
        if (resources is not null)
        {
            ReadSourceDefaultColorSpaces(resources, origin);
            scope = FindDefaultScope(resources, origin);
        }
        WalkSourceColorDefaults(intrinsic, resources, scope, true, origin);
    }

    private void WalkSourceColorDefaults(SourceColorSpaceDefinition intrinsic,
        Dictionary? resources, SourceDefaultScope? scope, bool allowDefaults, long origin)
    {
        if (FindDefaultUse(resources, intrinsic, allowDefaults, origin) is { } cached)
        { DefaultDepth(cached.Depth, 0, origin); return; }
        SourceDefaultFrame[]? frames = DefaultFrames(out long storage, origin);
        try
        {
            int count = 0;
            PushDefaultFrame(frames, ref count, resources, intrinsic, allowDefaults, 0, 0, origin);
            while (count != 0)
            {
                budget.Work(1, origin);
                int index = count - 1;
                var node = frames[index].Node!;
                if (frames[index].Stage == 0)
                {
                    frames[index].Stage = 1;
                    var replacement = frames[index].AllowDefaults ? DefaultReplacement(scope, node) : null;
                    if (replacement is not null)
                    {
                        PushDefaultFrame(frames, ref count, resources, replacement, false,
                            checked(frames[index].Prefix + 1), 1, origin);
                        continue;
                    }
                }
                if (frames[index].Stage == 1)
                {
                    frames[index].Stage = 2;
                    if (node.Alternate is { } alternate)
                    {
                        PushDefaultFrame(frames, ref count, resources, alternate, frames[index].AllowDefaults,
                            checked(frames[index].Prefix + 1), 1, origin);
                        continue;
                    }
                }
                if (frames[index].Stage == 2)
                {
                    frames[index].Stage = 3;
                    if (node.Attributes is { } attributes)
                    {
                        frames[index].Colorants = OptionalSpecialDictionary(attributes, "Colorants", origin);
                        frames[index].Process = OptionalSpecialDictionary(attributes, "Process", origin);
                    }
                }
                if (frames[index].Colorants is { } colorants && frames[index].ColorantIndex < colorants.Items.Count)
                {
                    var raw = DefaultColorantAt(colorants, frames[index].ColorantIndex++, origin)!;
                    var child = ReadSourceColorSpace(raw, origin);
                    PushDefaultFrame(frames, ref count, resources, child, frames[index].AllowDefaults,
                        checked(frames[index].Prefix + 3), 3, origin);
                    continue;
                }
                if (frames[index].Stage == 3)
                {
                    frames[index].Stage = 4;
                    if (frames[index].Process is { } process)
                    {
                        var child = ReadSourceColorSpace(Required(process, "ColorSpace"), origin);
                        PushDefaultFrame(frames, ref count, resources, child, frames[index].AllowDefaults,
                            checked(frames[index].Prefix + 3), 3, origin);
                        continue;
                    }
                }
                CompleteDefaultFrame(frames, ref count, resources, origin);
            }
        }
        finally
        {
            // Drop all source-graph references before refunding traversal storage.
            System.Array.Clear(frames!);
            frames = null;
            budget.ReleaseStorage(storage);
        }
    }
}
