namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // One owned stream at a time; each codec/raw extent and trailer retains its own limits.
    private sealed class ContentLease
    {
        internal readonly Reference Reference;
        internal long Start, Length;
        internal DecodedVectorTokenCursor? Cursor;
        internal TextFormDefinition? Form;
        internal string? OptionalMembership;
        private readonly BlankPageParser owner;
        private bool? securityDecrypt;
        private readonly long savedPosition, savedEnd;
        private long storage, consumed;
        private byte[]? kinds;
        private TiffPrediction?[]? predictions;
        private bool closed;
        private long physicalPayloadEnd;
        private PdfSecurityStreamWindow? securityWindow;
        private Dictionary? header;
        private long headerPosition, headerOrigin;
        internal bool IsImage { get; private set; }
        internal bool IsStencil => header is not null && owner.TryGet(header, "ImageMask", out var value) && value is Boolean { IsTrue: true };

        internal ContentLease(BlankPageParser owner, Reference reference, bool form = false, bool opaqueImport = false, bool patternResource = false, bool terminalImagePayload = false, bool imageCodecGlobals = false)
        {
            this.owner = owner; Reference = reference;
            var budget = owner.budget; var lexer = owner.lexer;
            savedPosition = lexer.Position; savedEnd = lexer.End;
            budget.Work(2);
            if (!owner.index.TryGetValue(reference.Object, out var entry) || !entry.InUse || entry.Generation != reference.Generation)
                throw budget.Malformed();
            budget.Storage(16_640, entry.Offset); storage = 16_640;
            var savedCursor = owner.objectCursor;
            try
            {
                owner.objectCursor = null;
                lexer.Position = entry.Offset; lexer.End = owner.eof;
                if (owner.Unsigned(lexer.Next()) != reference.Object || owner.Unsigned(lexer.Next()) != reference.Generation) throw budget.Malformed(entry.Offset);
                owner.Expect("obj");
                var dictionary = owner.CanonicalOptionalObjectDictionary(owner.RequireDictionary(owner.ReadValue(0)), reference);
                var securityFilters = owner.ValidateSecurityStreamFilters(dictionary, false,owner.IsSecurityEmbeddedFile(reference));
                if (!securityFilters.IsCompleted) throw new InvalidOperationException("Synchronous security filter admission suspended.");
                dictionary=securityFilters.GetAwaiter().GetResult();
                securityDecrypt=owner.SecurityStreamDecrypts(dictionary);
                if (form)
                {
                    owner.ReadOptionalObjectMembership(dictionary, entry.Offset);
                    OptionalMembership = owner.TryGet(dictionary, "OC", out var optional)
                        && owner.ResolveOptionalValue(optional, entry.Offset) is not Null
                        ? owner.ReadSourceOptionalMembership(optional, entry.Offset) : null;
                    IsImage = owner.ReadTextXObjectKind(dictionary, entry.Offset);
                    header = dictionary; headerPosition = lexer.Position; headerOrigin = entry.Offset;
                    return; // The lease owns this already-read header until subtype admission/close.
                }
                if (opaqueImport || patternResource)
                {
                    if (opaqueImport) owner.Allowed(dictionary, "Length", "Length1", "Subtype", "Filter", "DecodeParms");
                    if (opaqueImport && owner.TryGet(dictionary, "Subtype", out var subtype) &&
                        (owner.ResolveTextValue(subtype) is not Name name || !owner.Matches(name.Bytes, "OpenType"))) throw owner.UnsupportedText();
                    var filtered = new SortedDictionary<byte[], Value>(new ByteComparer(budget));
                    Admit(512);
                    foreach (var pair in dictionary.Items)
                    {
                        budget.Work(1);
                        if (imageCodecGlobals && owner.IsEmptyUnfilteredImageParameterEntry(dictionary, pair)) continue;
                        if (patternResource ? owner.Matches(pair.Key, "Length") || owner.Matches(pair.Key, "Filter") || owner.Matches(pair.Key, "DecodeParms") : !owner.Matches(pair.Key, "Length1") && !owner.Matches(pair.Key, "Subtype"))
                            filtered.Add(pair.Key, pair.Value);
                    }
                    dictionary = new Dictionary(filtered);
                    dictionary = ResolveSetupReferences(dictionary);
                    if (terminalImagePayload || imageCodecGlobals) dictionary = owner.ResolveImageCodecPayloadHeader(dictionary, Admit);
                    if (terminalImagePayload) dictionary = owner.StripImageCodecTerminal(dictionary, Admit);
                }
                Setup(dictionary, entry.Offset, false);
            }
            catch (Exception primary) { Close(primary, seal: false); throw; }
            finally { owner.objectCursor = savedCursor; }
        }

        internal void ContinueForm()
        {
            var dictionary = header ?? throw new InvalidOperationException("XObject header is unavailable.");
            var savedCursor = owner.objectCursor;
            try
            {
                owner.objectCursor = null; owner.lexer.End = owner.eof; owner.lexer.Position = headerPosition;
                var previousResource = owner.EnterTransparencyResourceOrigin(headerOrigin, false);
                try { Form = owner.ReadTextFormDefinition(dictionary, headerOrigin, Reference); }
                finally { owner.currentTransparencyResource = previousResource; }
                Setup(dictionary, headerOrigin, true);
            }
            finally { header = null; owner.objectCursor = savedCursor; }
        }

        internal void ContinueImage()
            => ContinueImage(null);

        internal void ContinueImage(PngImageHeader? parent)
        {
            var dictionary = header ?? throw new InvalidOperationException("XObject header is unavailable.");
            var savedCursor = owner.objectCursor;
            try
            {
                owner.objectCursor = null; owner.lexer.End = owner.eof; owner.lexer.Position = headerPosition;
                if(parent is null&&owner.TryReadRenderingImageAdmission(dictionary,Reference,headerOrigin))
                {Close(null,seal:false);return;}
                if (parent is null && owner.TryReadGeneralSampledImage(dictionary, Reference, headerOrigin))
                { Close(null, seal: false); return; }
                if (parent is null && owner.TryReadImageCodec(dictionary, Reference, headerOrigin))
                { Close(null, seal: false); return; }
                if (parent is null && owner.IsDctImage(dictionary))
                    (Start, Length) = owner.ReadImageObject(dictionary, Reference, headerOrigin);
                else
                {
                    if (!IsImage) throw owner.budget.Malformed(headerOrigin);
                    var spec = owner.ReadPngImageHeader(dictionary, Reference, headerOrigin, parent);
                    if (parent is null) owner.budget.CheckImageResource(Reference.Object,Reference.Generation,headerOrigin);
                    Setup(dictionary,headerOrigin,false,image:true);
                    owner.budget.AdmitPixels(checked(spec.Width * spec.Height), headerOrigin);
                    for(long at=0;at<spec.Decoded;at+=1024)
                    {
                        var count=(int)Math.Min(1024,spec.Decoded-at);
                        for(var i=0;i<count;i++)
                        { owner.budget.Work(1,Start);if(ReadByte()<0) throw owner.budget.Malformed(Start); owner.DebitSampledImageByte(spec, at+i, Start); }
                    }
                    if(Cursor is FlateContentCursor flate) flate.RequireImageExactEnd();
                    else if(Cursor is FilterChainContentCursor chain) chain.RequireExactEnd();
                    else if(Cursor is AsciiHexContentCursor hex) hex.RequireExactEnd();
                    else if(Cursor is Ascii85ContentCursor base85) base85.RequireExactEnd();
                    else if(ReadByte()!=-1) throw owner.budget.Malformed(Start);
                    Close(null,seal:true);
                    if(parent is not null) owner.budget.AdmitImageMask(Reference.Object,Reference.Generation,headerOrigin);
                    if(spec.Mask is {} mask)
                    {
                        ContentLease? child=null;Exception? primary=null;
                        try {child=new ContentLease(owner,mask,form:true);child.ContinueImage(spec);child.Close(null,seal:true);}
                        catch(Exception error){primary=error;throw;}
                        finally {child?.Close(primary,seal:false);}
                    }
                }
            }
            finally { header = null; owner.objectCursor = savedCursor; }
        }

        private void Setup(Dictionary dictionary, long origin, bool form, bool image = false)
        {
            var budget = owner.budget; var lexer = owner.lexer;
            if (image) dictionary = ResolveSetupReferences(dictionary);
            owner.ReadContentSetup(dictionary, origin, out var flate, out var hex, out var ascii85,
                out var chain, out var prediction, out var parameters, form, image);
            Length = owner.RequiredInteger(dictionary, "Length");
            if (Length < 0) throw budget.Malformed(origin);
            var plain = !flate && !hex && !ascii85 && (chain is null || chain.Items.Count == 0);
            owner.Expect("stream"); var start = lexer.Position;
            if (lexer.At(start) == 10) start++;
            else if (lexer.At(start) == 13 && lexer.At(start + 1) == 10) start += 2;
            else throw budget.Malformed(start);
            if (start > owner.eof || Length > owner.eof - start) throw budget.Malformed(start);
            Start = start;
            physicalPayloadEnd = checked(Start + Length);
            securityWindow = owner.OpenSecurityStream(Start, Length,securityDecrypt);
            if (securityWindow is not null) Length = securityWindow.Length;
            if (plain)
            {
                if (Length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", origin);
                if (Length > budget.Limits.MaxLifetimeContentBytes - owner.lifetimeContentBytes) throw budget.Limit("MaxLifetimeContentBytes", origin);
                budget.AcceptDecoded(Length, origin);
                owner.lifetimeContentBytes += Length;
            }
            lexer.Position = Start; lexer.End = Start + Length;
            var remaining = budget.Limits.MaxLifetimeContentBytes - owner.lifetimeContentBytes;
            if (chain is { Items.Count: > 0 })
            {
                Admit(64L + chain.Items.Count * 65L);
                kinds = new byte[chain.Items.Count]; predictions = new TiffPrediction?[chain.Items.Count];
                owner.FillChainSetup(chain, parameters, Start, kinds, predictions, out var natives, out var rows);
                if (natives != 0) FlateContentCursor.CheckHost(budget, Start);
                Admit(checked(FilterChainContentCursor.Storage(chain.Items.Count, natives) + rows));
                Cursor = new FilterChainContentCursor(budget, lexer, Start, Length, remaining, kinds, predictions);
            }
            else if (flate)
            {
                FlateContentCursor.CheckHost(budget, Start);
                if (Length < 2) throw budget.Malformed(Start);
                var cmf = lexer.At(Start); var flags = lexer.At(Start + 1);
                if ((cmf & 15) != 8 || (cmf >> 4) > 7 || ((cmf << 8) + flags) % 31 != 0) throw budget.Malformed(Start);
                if ((flags & 32) != 0) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: Start);
                Admit(61_440);
                if (prediction is { } setup) Admit(64L + setup.RowBytes * 2L);
                Cursor = new FlateContentCursor(budget, lexer, Start, Length, remaining, prediction);
            }
            else if (hex) { Admit(96); Cursor = new AsciiHexContentCursor(budget, lexer, Start, Length, remaining); }
            else if (ascii85) { Admit(96); Cursor = new Ascii85ContentCursor(budget, lexer, Start, Length, remaining); }
        }

        private Dictionary ResolveSetupReferences(Dictionary dictionary)
        {
            Admit(checked(128 + 96L * dictionary.Items.Count));
            var values = new SortedDictionary<byte[], Value>(dictionary.Comparer);
            foreach (var pair in dictionary.Items)
            {
                owner.budget.Work(1);
                var value = owner.Matches(pair.Key, "Length") || owner.Matches(pair.Key, "Filter")
                    || owner.Matches(pair.Key, "DecodeParms") ? owner.ResolveTextValue(pair.Value) : pair.Value;
                values.Add(pair.Key, value);
            }
            return new Dictionary(values);
        }

        private void Admit(long amount) { owner.budget.Check(Start); owner.budget.Storage(amount, Start); storage += amount; }

        internal long SourceDecodedPosition=>Cursor?.SourceDecodedPosition??consumed;
        internal void MarkRawRangeRead() => consumed = Length;

        internal int CopyBufferedFontBytes(Span<byte> destination)
        {
            if (Cursor is not null || consumed >= Length) return 0;
            int available = (int)Math.Min(Length - consumed, destination.Length);
            int copied = owner.lexer.CopyBufferedFontBytes(Start + consumed, destination[..available]);
            consumed += copied;
            return copied;
        }

        internal int ReadByte()
        {
            if (Cursor is { } cursor) return cursor.ReadByte();
            owner.budget.Work(1, Start);
            if (consumed == Length) return -1;
            return owner.lexer.At(Start + consumed++);
        }

        internal void Close(Exception? primary, bool seal)
        {
            if (closed) return;
            closed = true;
            try
            {
                if (seal)
                {
                    var lexer = owner.lexer; lexer.End = owner.eof;
                    lexer.Position = physicalPayloadEnd == 0 ? Start + Length : physicalPayloadEnd;
                    if (lexer.At(lexer.Position) == 10) lexer.Position++;
                    else if (lexer.At(lexer.Position) == 13) { lexer.Position++; if (lexer.At(lexer.Position) == 10) lexer.Position++; }
                    for (var i = 0; i < 9; i++) if (lexer.At(lexer.Position + i) != "endstream"[i]) throw owner.budget.Malformed(lexer.Position);
                    owner.Expect("endstream"); owner.Expect("endobj");
                }
            }
            catch (Exception failure) { primary ??= failure; throw; }
            finally
            {
                try
                {
                    if (Cursor is { } cursor)
                    {
                        owner.lifetimeContentBytes += cursor.DebitAccepted();
                        try { ((IDisposable)cursor).Dispose(); }
                        catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
                    }
                }
                finally
                {
                    Cursor = null; kinds = null; predictions = null; Form = null; header = null; OptionalMembership = null;
                    owner.CloseSecurityStream(securityWindow, false); securityWindow = null;
                    owner.lexer.End = savedEnd; owner.lexer.Position = savedPosition;
                    owner.budget.ReleaseStorage(storage); storage = 0;
                }
            }
        }
    }

    private sealed class ConcatenatedContentCursor(BlankPageParser owner, Array streams, long origin)
        : DecodedVectorTokenCursor(owner.budget, origin)
    {
        private ContentLease? current;
        private int index, cached = -2;
        private long completedDecoded;
        internal Reference? CurrentReference => current?.Reference;
        internal override long SourceDecodedPosition=>current?.SourceDecodedPosition??0;
        internal override long Accepted => completedDecoded + (current?.Cursor?.Accepted ?? 0);
        internal override long DebitAccepted() => current?.Cursor?.DebitAccepted() ?? 0;
        internal override void SetLifetimeAllowance(long allowance)
            => current?.Cursor?.SetLifetimeAllowance(allowance - completedDecoded);
        internal override (long? Object, int? Generation, long Anchor) Provenance
            => current is { } stream ? (stream.Reference.Object, stream.Reference.Generation, stream.Start) : (null, null, origin);

        protected override int Peek()
        {
            if (cached != -2) return cached;
            while (true)
            {
                if (current is null)
                {
                    if (index == streams.Items.Count) return -1;
                    owner.budget.Work(1);
                    if (streams.Items[index++] is not Reference reference) throw owner.budget.Malformed();
                    current = new ContentLease(owner, reference);
                }
                cached = current.ReadByte();
                if (cached >= 0) return cached;
                completedDecoded += current.Cursor?.Accepted ?? 0;
                var closed = current; current = null;
                closed.Close(null, seal: true);
                cached = -2;
            }
        }

        protected override int Take() { var value = Peek(); if (value >= 0) cached = -2; return value; }
        internal void Close(Exception? primary)
        {
            var closed = current; current = null;
            closed?.Close(primary, seal: false);
        }
    }

    private void ReadConcatenatedContents(Array contents)
    {
        if (contents.Items.Count == 0) return;
        budget.Work(2);
        if (contents.Items[0] is not Reference first || !index.TryGetValue(first.Object, out var entry) || !entry.InUse || entry.Generation != first.Generation)
            throw budget.Malformed();
        budget.Storage(512);
        ConcatenatedContentCursor? cursor = null;
        Exception? primary = null;
        try
        {
            cursor = new ConcatenatedContentCursor(this, contents, entry.Offset);
            ConsumeSelectedStream(cursor, first, entry.Offset);
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            try { cursor?.Close(primary); }
            finally { cursor = null; budget.ReleaseStorage(512); }
        }
    }
}
