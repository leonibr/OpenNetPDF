namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class NativeInventoryFrame : IDisposable
    {
        internal required ContentInventoryContext Context;
        internal long ProgramBytesStorage;
        internal required ContentInventoryTokens Tokens;
        internal required CopiedPdfValue Resources;
        internal required object Program;
        internal CopiedPdfObject? Form;
        internal CopiedPdfValue? Font;
        internal readonly List<CopiedPdfValue> Operands = new();
        internal readonly List<CopiedPdfValue?> Fonts = new();
        internal readonly List<ContentMarkedScope> Marked = new();
        internal int Ordinal;
        internal bool Inside, Path, Clip;
        public void Dispose()
        {
            Operands.Clear(); Fonts.Clear(); Marked.Clear(); Font = null; Form = null; Program = null!; Resources = null!; Tokens.Dispose();
            long held = ProgramBytesStorage; ProgramBytesStorage = 0; Context.Storage(-held - 512);
        }
    }
    private sealed record ContentInventoryFont(CopiedPdfValue Identity, ContentEditFontData Data);

    private byte[] DecodeContentInventoryStream(ContentInventoryContext context, CopiedPdfObject source)
    {
        context.Work();
        if (source.StreamKind is not (CopiedPdfStreamKind.Content or CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.UnicodeMap
            or CopiedPdfStreamKind.FontProgram or CopiedPdfStreamKind.GlyphMap))
            throw context.Unsupported();
        if(context.ProgramByteLimit is { } streamCeiling&&(source.Stream?.LongLength??0)>streamCeiling)
            throw new PdfException("ResourceLimitExceeded",context.Operation.Name,"MaxOptimizationStreamBytes","PDF-080");
        context.EncodedBytes?.Invoke(source.Stream?.LongLength??0);
        context.Storage(256);
        var view = new CopiedPdfObject(-1, CopiedPdfStreamKind.Content) { Value = source.Value, Stream = source.Stream };
        try
        {
            using var decoder = new PatternScopeDecoder(this, view, context.Work, context.Token, context.Started, options.Deadline, context.Operation.Name);
            byte[] buffer = []; int count = 0;
            Span<byte> block = stackalloc byte[1024];
            while (true)
            {
                int read = decoder.Read(block); if (read == 0) break;
                if(context.ProgramByteLimit is { } ceiling&&read>ceiling-count)
                    throw new PdfException("ResourceLimitExceeded",context.Operation.Name,"MaxOptimizationStreamBytes","PDF-080");
                context.DecodedBytes?.Invoke(read);
                RequireCapacity(options.MaxContentBytesPerStream, count + (long)read, "MaxContentBytesPerStream", context.Operation.Name);
                GrowContentInventoryBytes(context, ref buffer, count, read);
                context.Work(read); block[..read].CopyTo(buffer.AsSpan(count)); count += read;
            }
            if (buffer.Length == count)
            { if (count == 0) context.Storage(ImportArrayStorage(0, 1)); return buffer; }
            context.Storage(ImportArrayStorage(count, 1)); var result = new byte[count];
            for (int at = 0; at < count; at += 1024)
            { int n = Math.Min(1024, count - at); context.Work(n); buffer.AsSpan(at, n).CopyTo(result.AsSpan(at)); }
            long old = buffer.Length == 0 ? 0 : ImportArrayStorage(buffer.Length, 1); buffer = []; context.Storage(-old);
            return result;
        }
        catch (PdfException error) when (error.SourceOffset is not null)
        {
            var replacement = new PdfException(error.Code, context.Operation.Name, error.LimitName, error.FeatureId);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) replacement.Data["PdfLibrary.CleanupFailed"] = true;
            throw replacement;
        }
        finally { view.Value = null!; view.Stream = null; context.Storage(-256); }
    }

    private static void GrowContentInventoryBytes(ContentInventoryContext context, ref byte[] bytes, int used, int adding)
    {
        long wanted = checked((long)used + adding); if (wanted <= bytes.Length) return;
        if (wanted > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", context.Operation.Name);
        int capacity = (int)Math.Min(Array.MaxLength, Math.Max(wanted, Math.Max(1024L, 2L * bytes.Length)));
        context.Storage(ImportArrayStorage(capacity, 1)); context.Work(capacity); var next = new byte[capacity];
        for (int at = 0; at < used; at += 1024)
        { int n = Math.Min(1024, used - at); context.Work(n); bytes.AsSpan(at, n).CopyTo(next.AsSpan(at)); }
        long previous = bytes.Length == 0 ? 0 : ImportArrayStorage(bytes.Length, 1);
        bytes = next; next = null!; context.Storage(-previous);
    }

    private byte[] ReadContentInventoryProgram(ContentInventoryContext context, CopiedPdfValue contents)
    {
        if (contents.Kind == CopiedPdfKind.Reference && contents.Target is { Stream: not null } stream)
            return DecodeContentInventoryStream(context, stream);
        var value = CopiedDereference(contents, context.Work);
        if (value.Kind == CopiedPdfKind.Null) { context.Storage(ImportArrayStorage(0, 1)); return []; }
        if (value.Kind != CopiedPdfKind.Array) throw context.Malformed();
        byte[] buffer = []; int count = 0;
        foreach (var item in value.Items)
        {
            context.Work();
            if (item.Kind != CopiedPdfKind.Reference || item.Target is not { Stream: not null } target) throw context.Malformed();
            byte[] part = DecodeContentInventoryStream(context, target);
            if(context.ProgramByteLimit is { } ceiling&&part.Length>ceiling-count)
                throw new PdfException("ResourceLimitExceeded",context.Operation.Name,"MaxOptimizationStreamBytes","PDF-080");
            GrowContentInventoryBytes(context, ref buffer, count, part.Length);
            for (int at = 0; at < part.Length; at += 1024)
            { int n = Math.Min(1024, part.Length - at); context.Work(n); part.AsSpan(at, n).CopyTo(buffer.AsSpan(count + at)); }
            count += part.Length; long held = ImportArrayStorage(part.Length, 1); part = null!; context.Storage(-held);
        }
        context.Storage(ImportArrayStorage(count, 1)); var result = new byte[count];
        for (int at = 0; at < count; at += 1024)
        { int n = Math.Min(1024, count - at); context.Work(n); buffer.AsSpan(at, n).CopyTo(result.AsSpan(at)); }
        long old = buffer.Length == 0 ? 0 : ImportArrayStorage(buffer.Length, 1); buffer = []; context.Storage(-old); return result;
    }

    private CopiedPdfValue? ContentInventoryField(ContentInventoryContext context, CopiedPdfValue raw, string name)
    {
        var dictionary = CopiedDereference(raw, context.Work);
        if (dictionary.Kind != CopiedPdfKind.Dictionary) throw context.Malformed();
        foreach (var entry in dictionary.Entries) { context.Work(); if (CopiedKey(entry.Name, name, context.Work)) return entry.Value; }
        return null;
    }

    private CopiedPdfValue ContentInventoryResource(ContentInventoryContext context, CopiedPdfValue resources, string family, byte[] key)
    {
        var raw = ContentInventoryField(context, resources, family) ?? throw context.Malformed();
        var dictionary = CopiedDereference(raw, context.Work);
        if (dictionary.Kind != CopiedPdfKind.Dictionary) throw context.Malformed();
        foreach (var entry in dictionary.Entries)
        { context.Work(1L + entry.Name.Length + key.Length); if (entry.Name.AsSpan().SequenceEqual(key)) return entry.Value; }
        throw context.Malformed();
    }

    private int ReadCopiedContentInventory(ContentInventoryContext context, CopiedPdfValue contents, CopiedPdfValue resources, int ordinal)
    {
        var frames = new List<NativeInventoryFrame>(); var fonts = new List<ContentInventoryFont>(); context.Storage(256);
        try
        {
            var bytes = ReadContentInventoryProgram(context, contents);
            context.Grow(frames, 1); context.Storage(512);
            frames.Add(new() { Context = context, ProgramBytesStorage = ImportArrayStorage(bytes.Length, 1),
                Tokens = new(context, bytes), Resources = resources, Program = contents, Ordinal = ordinal });
            while (frames.Count != 0)
            {
                var frame = frames[^1]; var token = frame.Tokens.Next();
                if (token.Text.Length == 0)
                {
                    if (frame.Operands.Count != 0 || frame.Fonts.Count != 0 || frame.Marked.Count != 0
                        || frame.Inside || frame.Path || frame.Clip) throw context.Malformed();
                    ordinal = frame.Ordinal; frames.RemoveAt(frames.Count - 1); frame.Dispose();
                    if (frames.Count != 0) context.Exit();
                    continue;
                }
                if (frame.Tokens.IsValue(token))
                { context.Grow(frame.Operands, frame.Operands.Count + 1); frame.Operands.Add(frame.Tokens.Read(token)); continue; }
                context.Command(); int opOrdinal = frame.Ordinal++;
                var operands = frame.Operands;
                switch (token.Text)
                {
                    case "BT": Arity(0); if (frame.Inside) throw context.Malformed(); frame.Inside = true; break;
                    case "ET": Arity(0); if (!frame.Inside) throw context.Malformed(); frame.Inside = false; break;
                    case "Tf":
                        Arity(2); if (operands[0].Kind != CopiedPdfKind.Name || operands[1].Kind != CopiedPdfKind.Number) throw context.Malformed();
                        frame.Font = ContentInventoryResource(context, frame.Resources, "Font", operands[0].Bytes); break;
                    case "q": Arity(0); context.Grow(frame.Fonts, frame.Fonts.Count + 1); frame.Fonts.Add(frame.Font); break;
                    case "Q": Arity(0); if (frame.Fonts.Count == 0) throw context.Malformed(); frame.Font = frame.Fonts[^1]; frame.Fonts.RemoveAt(frame.Fonts.Count - 1); break;
                    case "Tj": case "TJ": case "'": case "\"":
                    {
                        if (!frame.Inside || frame.Font is null) throw context.Malformed();
                        Arity(token.Text == "\"" ? 3 : 1);
                        var raw = operands[^1];
                        if (TryReadFormOwnedInventoryText(context, frame, raw, token.Text, token.Offset, out string ownedText))
                        {
                            MarkerFacts(out int? mcid, out int mcidScopes, out bool actualText);
                            context.Add(PdfContentElementKind.Text, token.Text, opOrdinal, frame.Program, frame.Resources,
                                ownedText, contentMcid: mcid, contentMcidScopes: mcidScopes, actualTextScope: actualText,
                                formTarget: frame.Form); break;
                        }
                        var font = CopiedDereference(frame.Font, context.Work); ContentEditFontData? decoder = null;
                        foreach (var cached in fonts) { context.Work(); if (ReferenceEquals(cached.Identity, font)) { decoder = cached.Data; break; } }
                        if (decoder is null)
                        {
                            context.Storage(640); var mapInputs = new List<byte[]>();
                            try
                            {
                                decoder = ContentEditFontData.Open(font, stream =>
                                {
                                    var data = DecodeContentInventoryStream(context, stream);
                                    context.Grow(mapInputs, mapInputs.Count + 1); mapInputs.Add(data); return data;
                                }, context.Work, context.Storage, context.Operation.Check, context.Operation.Name, options.MaxTextCodeUnitsPerRun);
                            }
                            finally
                            {
                                long held = 0; foreach (var data in mapInputs) held += ImportArrayStorage(data.Length, 1);
                                mapInputs.Clear(); context.Storage(-held);
                            }
                            context.Grow(fonts, fonts.Count + 1); fonts.Add(new(font, decoder));
                        }
                        string text;
                        if (token.Text == "TJ")
                        {
                            if (raw.Kind != CopiedPdfKind.Array) throw context.Malformed();
                            var parts = new List<string>(); context.Storage(64); int length = 0;
                            foreach (var part in raw.Items)
                            {
                                context.Work(); if (part.Kind == CopiedPdfKind.Number) continue;
                                if (part.Kind != CopiedPdfKind.String) throw context.Malformed();
                                var decoded = decoder.Decode(part.Bytes); long nextLength = length + (long)decoded.Length;
                                RequireCapacity(options.MaxTextCodeUnitsPerRun, nextLength, "MaxTextCodeUnitsPerRun", context.Operation.Name);
                                length = (int)nextLength;
                                context.Grow(parts, parts.Count + 1); parts.Add(decoded);
                            }
                            context.Storage(checked(128L + 2L * length));
                            text = string.Create(length, (Parts: parts, Context: context), static (output, state) =>
                            { int at = 0; foreach (var part in state.Parts) for (int i = 0; i < part.Length; i++) { state.Context.Work(); output[at++] = part[i]; } });
                            parts.Clear();
                        }
                        else { if (raw.Kind != CopiedPdfKind.String) throw context.Malformed(); text = decoder.Decode(raw.Bytes); }
                        MarkerFacts(out int? activeMcid, out int activeMcidScopes, out bool inActualText);
                        context.Add(PdfContentElementKind.Text, token.Text, opOrdinal, frame.Program, frame.Resources,
                            text, contentMcid: activeMcid, contentMcidScopes: activeMcidScopes, actualTextScope: inActualText,
                            formTarget: frame.Form); break;
                    }
                    case "BMC": case "BDC":
                    {
                        if (operands.Count != (token.Text == "BMC" ? 1 : 2)) throw context.Malformed();
                        if (operands[0].Kind != CopiedPdfKind.Name) throw context.Malformed();
                        int? mcid = null; bool actualText = false;
                        if (operands.Count == 2)
                        {
                            var properties = operands[1];
                            if (properties.Kind == CopiedPdfKind.Name)
                                properties = ContentInventoryResource(context, frame.Resources, "Properties", properties.Bytes);
                            var dictionary = CopiedDereference(properties, context.Work);
                            if (dictionary.Kind != CopiedPdfKind.Dictionary) throw context.Malformed();
                            if (ContentInventoryField(context, dictionary, "ActualText") is not null) actualText = true;
                            if (ContentInventoryField(context, dictionary, "MCID") is { } rawMcid)
                            {
                                var value = CopiedDereference(rawMcid, context.Work);
                                if (value.Kind != CopiedPdfKind.Number || value.Integer is not { } id || id < 0 || id > int.MaxValue)
                                    throw context.Malformed();
                                mcid = (int)id;
                            }
                        }
                        context.Grow(frame.Marked, frame.Marked.Count + 1);
                        frame.Marked.Add(new(mcid, actualText)); break;
                    }
                    case "EMC":
                        Arity(0); if (frame.Marked.Count == 0) throw context.Malformed(); frame.Marked.RemoveAt(frame.Marked.Count - 1); break;
                    case "m": case "re": Numbers(token.Text == "re" ? 4 : 2); context.Segment(token.Text == "re" ? 5 : 1); frame.Path = true; break;
                    case "l": case "c": case "v": case "y":
                        Numbers(token.Text == "c" ? 6 : token.Text == "l" ? 2 : 4); if (!frame.Path) throw context.Malformed(); context.Segment(); break;
                    case "h": Arity(0); if (!frame.Path) throw context.Malformed(); context.Segment(); break;
                    case "W": case "W*": Arity(0); frame.Clip = true; break;
                    case "n": Arity(0); frame.Path = frame.Clip = false; break;
                    case "S": case "s": case "f": case "F": case "f*": case "B": case "B*": case "b": case "b*":
                        Arity(0);
                        if (token.Text is "s" or "b" or "b*") { if (!frame.Path) throw context.Malformed(); context.Segment(); }
                        if (frame.Path) context.Add(PdfContentElementKind.Path, token.Text, opOrdinal, frame.Program, frame.Resources);
                        frame.Path = frame.Clip = false; break;
                    case "Do":
                    {
                        Arity(1); if (operands[0].Kind != CopiedPdfKind.Name || frame.Inside) throw context.Malformed();
                        if (frame.Form is null && ContentImageOverlay(context, frame.Resources, operands[0].Bytes) is { } overlay)
                        {
                            context.Add(PdfContentElementKind.Image, "Do", opOrdinal, frame.Program, frame.Resources,
                                width: overlay.Use.Image.PixelWidth, height: overlay.Use.Image.PixelHeight);
                            break;
                        }
                        var selected = ContentInventoryResource(context, frame.Resources, "XObject", operands[0].Bytes);
                        if (selected.Kind != CopiedPdfKind.Reference || selected.Target is not { } target
                            || target.Stream is null && target.ContentEditImage is null) throw context.Malformed();
                        if (target.StreamKind == CopiedPdfStreamKind.Image)
                        {
                            if (target.ContentEditImage is { } replacement)
                            {
                                context.Add(PdfContentElementKind.Image, "Do", opOrdinal, frame.Program, frame.Resources,
                                    width: replacement.PixelWidth, height: replacement.PixelHeight);
                                break;
                            }
                            var mask = ContentInventoryField(context, target.Value, "ImageMask");
                            if (mask is not null && CopiedDereference(mask, context.Work).Integer == 1) break;
                            int width = Dimension("Width"), height = Dimension("Height");
                            context.Add(PdfContentElementKind.Image, "Do", opOrdinal, frame.Program, frame.Resources, width: width, height: height);
                            int Dimension(string name)
                            { var raw = ContentInventoryField(context, target.Value, name) ?? throw context.Malformed(); var value = CopiedDereference(raw, context.Work); return value.Integer is > 0 and <= int.MaxValue ? (int)value.Integer.Value : throw context.Malformed(); }
                        }
                        else
                        {
                            if (target.StreamKind is not (CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance)) throw context.Unsupported();
                            if (frame.Form is null) context.RecordDirectFormInvocation(target);
                            foreach (var active in frames) { context.Work(); if (ReferenceEquals(active.Form, target)) throw context.Malformed(); }
                            var own = ContentInventoryField(context, target.Value, "Resources"); var scope = own is null ? frame.Resources : CopiedDereference(own, context.Work);
                            context.Enter(opOrdinal); var child = DecodeContentInventoryStream(context, target); context.Storage(512); context.Grow(frames, frames.Count + 1);
                            frames.Add(new() { Context = context, ProgramBytesStorage = ImportArrayStorage(child.Length, 1),
                                Tokens = new(context, child), Resources = scope, Program = target, Form = target, Font = frame.Font });
                        }
                        break;
                    }
                    default: ValidateContentInventoryState(context, token.Text, operands); break;
                }
                operands.Clear();
                void Arity(int count) { if (operands.Count != count) throw context.Malformed(); }
                void Numbers(int count) { Arity(count); foreach (var value in operands) { context.Work(); if (value.Kind != CopiedPdfKind.Number || !double.IsFinite(value.Real)) throw context.Malformed(); } }
                void MarkerFacts(out int? mcid, out int mcidScopes, out bool actualText)
                {
                    mcid = null; mcidScopes = 0; actualText = false;
                    foreach (var marker in frame.Marked)
                    {
                        context.Work();
                        if (marker.Mcid is { } active) { mcid = active; mcidScopes++; }
                        actualText |= marker.ActualText;
                    }
                }
            }
            return ordinal;
        }
        finally
        {
            foreach (var frame in frames) frame.Dispose(); frames.Clear();
            foreach (var font in fonts) font.Data.Dispose(); fonts.Clear();
        }
    }

    private static void ValidateContentInventoryState(ContentInventoryContext context, string op, List<CopiedPdfValue> operands)
    {
        context.Work();
        switch (op)
        {
            case "cm": case "Tm": case "d": case "w": case "J": case "j": case "M": case "ri": case "i":
            case "gs": case "G": case "g": case "RG": case "rg": case "K": case "k": case "CS": case "cs":
            case "SC": case "SCN": case "sc": case "scn": case "sh": case "Tc": case "Tw": case "Tz":
            case "TL": case "Tr": case "Ts": case "Td": case "TD": case "T*": case "BMC": case "BDC":
            case "EMC": case "MP": case "DP": case "BX": case "EX": return;
            default: throw context.Unsupported();
        }
    }
}
