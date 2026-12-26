using System.Buffers;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask ReadSourceDefaultColorSpacesAsync(Dictionary resources, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (FindDefaultScope(resources, origin) is not null) return;
        ColorDefinitionStorage(128, origin);
        var scope = new SourceDefaultScope(resources, sourceDefaultScopes);
        if (TryGet(resources, "ColorSpace", out var raw) && await PatternResolveAsync(raw).ConfigureAwait(false) is not Null)
        {
            var dictionary = await SourceColorDictionaryAsync(raw, origin, stream: false).ConfigureAwait(false);
            for (int i = 0; i < 3; i++)
            {
                budget.Work(1, origin);
                string key = i == 0 ? "DefaultGray" : i == 1 ? "DefaultRGB" : "DefaultCMYK";
                if (!TryGet(dictionary, key, out var mapping) || await PatternResolveAsync(mapping).ConfigureAwait(false) is Null)
                    continue;
                var node = await ReadSourceColorSpaceAsync(mapping, origin).ConfigureAwait(false);
                DefaultMapShape(node, i == 0 ? 1 : i == 1 ? 3 : 4, origin);
                // A replacement is already selected. Its complete dependency graph
                // is admitted without applying the resource defaults again.
                await WalkSourceColorDefaultsAsync(node, resources, scope, false, origin).ConfigureAwait(false);
                if (i == 0) scope.Gray = node;
                else if (i == 1) scope.Rgb = node;
                else scope.Cmyk = node;
            }
        }
        sourceDefaultScopes = scope;
    }

    private async ValueTask AdmitSourceColorDefaultsAsync(SourceColorSpaceDefinition intrinsic,
        Dictionary? resources, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        SourceDefaultScope? scope = null;
        if (resources is not null)
        {
            await ReadSourceDefaultColorSpacesAsync(resources, origin).ConfigureAwait(false);
            scope = FindDefaultScope(resources, origin);
        }
        await WalkSourceColorDefaultsAsync(intrinsic, resources, scope, true, origin).ConfigureAwait(false);
    }

    private async ValueTask WalkSourceColorDefaultsAsync(SourceColorSpaceDefinition intrinsic,
        Dictionary? resources, SourceDefaultScope? scope, bool allowDefaults, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (FindDefaultUse(resources, intrinsic, allowDefaults, origin) is { } cached)
        { DefaultDepth(cached.Depth, 0, origin); return; }
        SourceDefaultFrame[]? frames = DefaultFrames(out long storage, out var capacity, origin, pooled: true);
        try
        {
            int count = 0;
            PushDefaultFrame(frames.AsSpan(0, capacity), ref count, resources, intrinsic, allowDefaults, 0, 0, origin);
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
                        PushDefaultFrame(frames.AsSpan(0, capacity), ref count, resources, replacement, false,
                            checked(frames[index].Prefix + 1), 1, origin);
                        continue;
                    }
                }
                if (frames[index].Stage == 1)
                {
                    frames[index].Stage = 2;
                    if (node.Alternate is { } alternate)
                    {
                        PushDefaultFrame(frames.AsSpan(0, capacity), ref count, resources, alternate, frames[index].AllowDefaults,
                            checked(frames[index].Prefix + 1), 1, origin);
                        continue;
                    }
                }
                if (frames[index].Stage == 2)
                {
                    frames[index].Stage = 3;
                    if (node.Attributes is { } attributes)
                    {
                        frames[index].Colorants = await OptionalSpecialDictionaryAsync(attributes, "Colorants", origin).ConfigureAwait(false);
                        frames[index].Process = await OptionalSpecialDictionaryAsync(attributes, "Process", origin).ConfigureAwait(false);
                    }
                }
                if (frames[index].Colorants is { } colorants && frames[index].ColorantIndex < colorants.Items.Count)
                {
                    var raw = DefaultColorantAt(colorants, frames[index].ColorantIndex++, origin)!;
                    var child = await ReadSourceColorSpaceAsync(raw, origin).ConfigureAwait(false);
                    PushDefaultFrame(frames.AsSpan(0, capacity), ref count, resources, child, frames[index].AllowDefaults,
                        checked(frames[index].Prefix + 3), 3, origin);
                    continue;
                }
                if (frames[index].Stage == 3)
                {
                    frames[index].Stage = 4;
                    if (frames[index].Process is { } process)
                    {
                        var child = await ReadSourceColorSpaceAsync(Required(process, "ColorSpace"), origin).ConfigureAwait(false);
                        PushDefaultFrame(frames.AsSpan(0, capacity), ref count, resources, child, frames[index].AllowDefaults,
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
            ArrayPool<SourceDefaultFrame>.Shared.Return(frames, clearArray: true);
            frames = null;
            budget.ReleaseStorage(storage);
        }
    }
}
