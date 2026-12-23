namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private string OptionalText(SourceOptionalContext context, Value value, bool name = false)
    {
        byte[] bytes = value switch { Text text when !name => text.Bytes, Name key when name => key.Bytes,
            _ => throw OptionalMalformed(context.Origin) };
        bool unicode = value is Text && bytes.Length >= 2 && bytes[0] == 254 && bytes[1] == 255;
        int units = 0; long retained = 0;
        for (int cursor = unicode ? 2 : 0; cursor < bytes.Length;)
        {
            int scalar = OptionalScalar(context, bytes, ref cursor, unicode, name);
            units = checked(units + (scalar > 65535 ? 2 : 1));
            retained += scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4;
            if (retained > context.Limits.MaxOptionalContentTextBytes - context.TextBytes)
                throw budget.Limit("MaxOptionalContentTextBytes", context.Origin);
        }
        context.Reserve(checked(128L + 2L * units), true);
        string result = string.Create(units, (Owner: this, Context: context, Bytes: bytes, Unicode: unicode, Name: name),
            static (output, state) =>
            {
                int at = 0;
                for (int cursor = state.Unicode ? 2 : 0; cursor < state.Bytes.Length;)
                {
                    int scalar = state.Owner.OptionalScalar(state.Context, state.Bytes, ref cursor, state.Unicode, state.Name);
                    if (scalar <= 65535) output[at++] = (char)scalar;
                    else { scalar -= 65536; output[at++] = (char)(55296 + (scalar >> 10)); output[at++] = (char)(56320 + (scalar & 1023)); }
                }
            });
        context.TextBytes += retained; return result;
    }

    private int OptionalScalar(SourceOptionalContext context, byte[] bytes, ref int cursor, bool unicode, bool name)
    {
        budget.Work(1, context.Origin);
        if (!unicode)
        {
            // PDF names are byte identifiers, not PDF text strings. Keep their exact
            // byte identity as Latin-1 code units in this declarative name projection.
            if (name)
            {
                int octet = bytes[cursor++];
                if (octet == 0) throw OptionalMalformed(context.Origin);
                return octet;
            }
            if (!PdfDocEncodingData.TryDecode(bytes[cursor++], out char character)) throw OptionalUnsupported(context.Origin);
            return character;
        }
        if (cursor > bytes.Length - 2) throw OptionalMalformed(context.Origin);
        int first = bytes[cursor] * 256 + bytes[cursor + 1]; cursor += 2;
        if (first is >= 56320 and <= 57343) throw OptionalMalformed(context.Origin);
        if (first is < 55296 or > 56319) return first;
        budget.Work(1, context.Origin);
        if (cursor > bytes.Length - 2) throw OptionalMalformed(context.Origin);
        int second = bytes[cursor] * 256 + bytes[cursor + 1]; cursor += 2;
        if (second is < 56320 or > 57343) throw OptionalMalformed(context.Origin);
        return 65536 + ((first - 55296) << 10) + second - 56320;
    }

    private async ValueTask<string[]> OptionalIntents(SourceOptionalContext context, Dictionary dictionary, bool configuration)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        var value = await OptionalField(context, dictionary, "Intent").ConfigureAwait(false);
        if (value is null) { var defaults = context.Array<string>(1); defaults[0] = "View"; return defaults; }
        int count = value is Array array ? array.Items.Count : 1;
        var result = context.Array<string>(count);
        for (int i = 0; i < count; i++)
        {
            var item = await context.Resolve(value is Array list ? list.Items[i] : value).ConfigureAwait(false);
            if (item is not Name name) throw OptionalMalformed(context.Origin);
            if (!OptionalNameIs(context, name, "View") && !OptionalNameIs(context, name, "Design")
                && !(configuration && OptionalNameIs(context, name, "All")))
                throw OptionalUnsupported(context.Origin);
            result[i] = OptionalText(context, name, true);
        }
        return result;
    }

    private async ValueTask<string?> OptionalStringField(SourceOptionalContext context, Dictionary dictionary, string key, bool name = false)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        var value = await OptionalField(context, dictionary, key).ConfigureAwait(false);
        return value is null ? null : OptionalText(context, value, name);
    }

    private async ValueTask<bool?> OptionalState(SourceOptionalContext context, Dictionary dictionary, string key)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        var value = await OptionalField(context, dictionary, key).ConfigureAwait(false);
        if (value is null) return null;
        if (value is not Name name) throw OptionalMalformed(context.Origin);
        if (OptionalNameIs(context, name, "ON")) return true;
        if (OptionalNameIs(context, name, "OFF")) return false;
        throw OptionalMalformed(context.Origin);
    }

    private async ValueTask<Dictionary?> OptionalChild(SourceOptionalContext context, Dictionary dictionary, string key)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        var value = await OptionalField(context, dictionary, key).ConfigureAwait(false);
        return value is null ? null : OptionalDictionary(context, value);
    }

    private async ValueTask<double?> OptionalZoom(SourceOptionalContext context, Dictionary dictionary, string key)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        var value = await OptionalField(context, dictionary, key).ConfigureAwait(false);
        if (value is null) return null;
        if (value is not Number number || !double.IsFinite(number.Real) || number.Real < 0)
            throw OptionalMalformed(context.Origin);
        return number.Real;
    }

    private async ValueTask<PdfOptionalContentUsage?> OptionalUsage(SourceOptionalContext context, Dictionary group)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        var usage = await OptionalChild(context, group, "Usage").ConfigureAwait(false);
        if (usage is null) return null;
        string? creator = null, creatorSubtype = null, language = null, printSubtype = null, element = null;
        bool preferred = false; bool? export = null, view = null, print = null;
        double? minimum = null, maximum = null; PdfOptionalContentUserType? userType = null;
        string[] users = context.Array<string>(0);
        if (await OptionalChild(context, usage, "CreatorInfo").ConfigureAwait(false) is { } info)
        {
            creator = OptionalText(context, await OptionalRequired(context, info, "Creator").ConfigureAwait(false));
            creatorSubtype = OptionalText(context, await OptionalRequired(context, info, "Subtype").ConfigureAwait(false), true);
        }
        if (await OptionalChild(context, usage, "Language").ConfigureAwait(false) is { } lang)
        {
            language = OptionalText(context, await OptionalRequired(context, lang, "Lang").ConfigureAwait(false));
            if (language.Length == 0) throw OptionalMalformed(context.Origin);
            preferred = await OptionalState(context, lang, "Preferred").ConfigureAwait(false) ?? false;
        }
        if (await OptionalChild(context, usage, "Export").ConfigureAwait(false) is { } ex)
            export = await OptionalState(context, ex, "ExportState").ConfigureAwait(false);
        if (await OptionalChild(context, usage, "View").ConfigureAwait(false) is { } vi)
            view = await OptionalState(context, vi, "ViewState").ConfigureAwait(false);
        if (await OptionalChild(context, usage, "Print").ConfigureAwait(false) is { } pr)
        {
            print = await OptionalState(context, pr, "PrintState").ConfigureAwait(false);
            printSubtype = await OptionalStringField(context, pr, "Subtype", true).ConfigureAwait(false);
        }
        if (await OptionalChild(context, usage, "Zoom").ConfigureAwait(false) is { } zoom)
        {
            minimum = await OptionalZoom(context, zoom, "min").ConfigureAwait(false);
            maximum = await OptionalZoom(context, zoom, "max").ConfigureAwait(false);
        }
        if (await OptionalChild(context, usage, "User").ConfigureAwait(false) is { } user)
        {
            var type = await OptionalRequired(context, user, "Type").ConfigureAwait(false) as Name
                ?? throw OptionalMalformed(context.Origin);
            userType = OptionalNameIs(context, type, "Ind") ? PdfOptionalContentUserType.Individual
                : OptionalNameIs(context, type, "Ttl") ? PdfOptionalContentUserType.Title
                : OptionalNameIs(context, type, "Org") ? PdfOptionalContentUserType.Organization
                : throw OptionalUnsupported(context.Origin);
            var names = await OptionalRequired(context, user, "Name").ConfigureAwait(false);
            users = context.Array<string>(names is Array list ? list.Items.Count : 1);
            if (users.Length == 0) throw OptionalMalformed(context.Origin);
            for (int i = 0; i < users.Length; i++)
                users[i] = OptionalText(context, await context.Resolve(names is Array values ? values.Items[i] : names).ConfigureAwait(false));
        }
        if (await OptionalChild(context, usage, "PageElement").ConfigureAwait(false) is { } pageElement)
        {
            var subtype = await OptionalRequired(context, pageElement, "Subtype").ConfigureAwait(false) as Name
                ?? throw OptionalMalformed(context.Origin);
            if (!OptionalNameIs(context, subtype, "HF") && !OptionalNameIs(context, subtype, "FG")
                && !OptionalNameIs(context, subtype, "BG") && !OptionalNameIs(context, subtype, "L"))
                throw OptionalUnsupported(context.Origin);
            element = OptionalText(context, subtype, true);
        }
        context.Node(); context.Reserve(320, true);
        return new(creator, creatorSubtype, language, preferred, export, view, print, printSubtype,
            minimum, maximum, userType, users, element, true);
    }
}
