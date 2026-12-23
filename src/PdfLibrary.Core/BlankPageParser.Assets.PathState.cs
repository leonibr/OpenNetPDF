namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private readonly record struct AssetLineValues(PdfAssetMetadata Width, PdfAssetMetadata Cap,
        PdfAssetMetadata Join, PdfAssetMetadata Miter, PdfAssetMetadata Dash, PdfAssetMetadata Phase);

    private async ValueTask<AssetLineValues> AssetLineState(bool asynchronous)
    {
        var count = assetLineCommands?.Count ?? 0; budget.Storage(1024 + 8L * count);
        var commands = new AssetCommand[count];
        for (var command = assetLineCommands; command is not null; command = command.Previous)
        { budget.Work(1); commands[command.Count - 1] = command; }
        var width = AssetNumber(1); var cap = AssetNumber(0); var join = AssetNumber(0);
        var miter = AssetNumber(10); var dash = AssetNumbers(); var phase = AssetNumber(0);
        foreach (var command in commands)
        {
            budget.Work(1);
            if (command.Operator == "gs")
            {
                if (command.Operands.Length != 1 || command.Operands[0] is not Name name) throw AssetMalformed();
                var raw = await AssetNamedResource(name, command.Resources, "ExtGState", asynchronous).ConfigureAwait(false);
                if (await AssetResolve(raw, asynchronous).ConfigureAwait(false) is not Dictionary dictionary) throw AssetMalformed();
                foreach (var entry in dictionary.Items)
                {
                    budget.Work(1); if (!IsSourceLineStateKey(entry.Key)) continue;
                    var value = await AssetResolve(entry.Value, asynchronous).ConfigureAwait(false);
                    if (value is Null) continue;
                    if (Matches(entry.Key, "D"))
                    {
                        if (value is not Array { Items.Count: 2 } pair) throw AssetMalformed();
                        dash = await AssetProject(pair.Items[0], asynchronous).ConfigureAwait(false);
                        phase = await AssetProject(pair.Items[1], asynchronous).ConfigureAwait(false);
                    }
                    else
                    {
                        var projected = await AssetProject(value, asynchronous).ConfigureAwait(false);
                        if (Matches(entry.Key, "LW")) width = projected;
                        else if (Matches(entry.Key, "LC")) cap = projected;
                        else if (Matches(entry.Key, "LJ")) join = projected;
                        else miter = projected;
                    }
                }
            }
            else
            {
                var value = await AssetProject(command.Operands[0], asynchronous).ConfigureAwait(false);
                switch (command.Operator)
                {
                    case "w": width = value; break;
                    case "J": cap = value; break;
                    case "j": join = value; break;
                    case "M": miter = value; break;
                    case "d": dash = value; phase = await AssetProject(command.Operands[1], asynchronous).ConfigureAwait(false); break;
                }
            }
        }
        return new(width, cap, join, miter, dash, phase);
    }

    private bool IsSourceLineStateKey(byte[] key) => Matches(key, "LW") || Matches(key, "LC")
        || Matches(key, "LJ") || Matches(key, "ML") || Matches(key, "D");

    private void ValidateSourceLineOperator(string name, Value?[] operands, int count, long origin)
    {
        if (count != (name == "d" ? 2 : 1) || operands[0] is not { } first) throw budget.Malformed(origin);
        ValidateSourceLineValue(name, first, name == "d" ? operands[1] : null, origin);
    }

    private async ValueTask ValidateSourceLineState(byte[] key, Value raw, long origin, bool asynchronous)
    {
        budget.Storage(1024, origin);
        try
        {
            var value = await Resolve(raw).ConfigureAwait(false);
            if (value is Null) return;
            if (Matches(key, "D"))
            {
                if (value is not Array { Items.Count: 2 } pair) throw budget.Malformed(origin);
                var pattern = await Resolve(pair.Items[0]).ConfigureAwait(false);
                var phase = await Resolve(pair.Items[1]).ConfigureAwait(false);
                if (pattern is not Array array) throw budget.Malformed(origin);
                // Indirect dash entries are resolved without materializing a cloned array.
                bool positive = false;
                foreach (var entry in array.Items)
                {
                    budget.Work(1, origin); var item = await Resolve(entry).ConfigureAwait(false);
                    var number = SourceLineNumber(item, origin); if (number < 0) throw budget.Malformed(origin);
                    positive |= number > 0;
                }
                if (array.Items.Count != 0 && !positive || SourceLineNumber(phase, origin) < 0) throw budget.Malformed(origin);
            }
            else ValidateSourceLineValue(Matches(key, "LW") ? "w" : Matches(key, "LC") ? "J" : Matches(key, "LJ") ? "j" : "M", value, null, origin);
        }
        finally { raw = null!; budget.ReleaseStorage(1024); }
        ValueTask<Value> Resolve(Value value) => asynchronous ? ResolveAsyncResourceValue(value) : ValueTask.FromResult(ResolveTextValue(value));
    }

    private void ValidateSourceLineValue(string name, Value first, Value? second, long origin)
    {
        if (name == "d")
        {
            if (first is not Array array || second is null || SourceLineNumber(second, origin) < 0) throw budget.Malformed(origin);
            bool positive = false;
            foreach (var item in array.Items)
            { var number = SourceLineNumber(item, origin); if (number < 0) throw budget.Malformed(origin); positive |= number > 0; }
            if (array.Items.Count != 0 && !positive) throw budget.Malformed(origin);
        }
        else
        {
            var number = SourceLineNumber(first, origin);
            if (name is "J" or "j" ? first is not Number { Integer: >= 0 and <= 2 }
                : name == "M" ? number < 1 : number < 0) throw budget.Malformed(origin);
        }
    }
    private double SourceLineNumber(Value value, long origin)
    {
        budget.Work(1, origin);
        return value is Number number && double.IsFinite(number.Real) ? number.Real : throw budget.Malformed(origin);
    }
}
