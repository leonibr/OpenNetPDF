using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed record RawSecurityText(byte[] Bytes, RawSecurityText? Next);
    private RawSecurityText? rawSecurityText;

    private void CompareSecurityTrailer(Dictionary latest, Dictionary historical, long origin)
    {
        budget.Work(1, origin);
        TryGet(latest, "Encrypt", out var first); TryGet(historical, "Encrypt", out var second);
        if(first is not(null or Null or Reference or Dictionary)||second is not(null or Null or Reference or Dictionary))
            throw PdfSecurityCrypto.Malformed(budget,origin);
        if ((first is null or Null) && (second is null or Null)) return;
        if(first is Reference or Dictionary&&second is Reference or Dictionary)return;
        throw SecurityUnsupported("SecurityContextRevisionChange", origin);
    }

    private async ValueTask ValidateSecurityRevisionGraph(Dictionary latest, RevisionSection? synchronous, bool asynchronous)
    {
        budget.Storage(2560);
        Dictionary? baseline = null; long baselineStorage = 0;
        SecurityDescriptorObject? baselineObjects=null;
        TryGet(latest, "Encrypt", out var raw);
        try
        {
            if (asynchronous)
            {
                for (var section = asyncRevisionState?.First; section is not null; section = section.Older)
                {
                    budget.Work(1, section.Origin);
                    if (section.Primary is null && section.Trailer is { } trailer) CompareSecurityTrailer(latest, trailer, section.Origin);
                    if(raw is not(null or Null)&&section.Primary is null&&section.Trailer is { } currentTrailer)
                    {
                        var view=section;
                        securityDescriptorLookup=candidate=>FindAsync(view,candidate);
                        if(!TryGet(currentTrailer,"Encrypt",out var descriptor))throw SecurityUnsupported("SecurityContextRevisionChange",section.Origin);
                        await Compare(descriptor,section.Origin).ConfigureAwait(false);
                    }
                }
            }
            else
                for (var section = synchronous; section is not null; section = section.Older)
                {
                    budget.Work(1, section.Origin);
                    if (section.Trailer is { } trailer) CompareSecurityTrailer(latest, trailer, section.Origin);
                    if(raw is not(null or Null)&&section.Trailer is { } currentTrailer)
                    {
                        var view=section;
                        securityDescriptorLookup=candidate=>Find(view,candidate);
                        if(!TryGet(currentTrailer,"Encrypt",out var descriptor))throw SecurityUnsupported("SecurityContextRevisionChange",section.Origin);
                        await Compare(descriptor,section.Origin).ConfigureAwait(false);
                    }
                }
        }
        finally
        {
            if (baseline is not null) ClearRawSecurityDictionary(baseline);
            for(var current=baselineObjects;current is not null;current=current.Next)ClearRawSecurityDictionary(current.Value);
            securityDescriptorLookup=null;securityDictionaryGraphBytes=0;
            budget.ReleaseStorage(baselineStorage + 2560);
        }

        async ValueTask Compare(Value descriptor,long origin)
        {
            var before = budget.TotalStorage;
            Dictionary? current = null;
            var transferred = false;
            var previousObjects=securityDescriptorObjects;securityDescriptorObjects=null;securityDictionaryGraphBytes=0;
            try
            {
                if(descriptor is Reference reference)
                {
                    var found=securityDescriptorLookup!(reference)??throw PdfSecurityCrypto.Malformed(budget,origin);
                    if(!found.Entry.InUse||found.Entry.Generation!=reference.Generation)throw SecurityUnsupported("SecurityContextRevisionChange",origin);
                    current=await ReadRawSecurityDictionary(reference,found.Entry,found.Bound,asynchronous).ConfigureAwait(false);
                }
                else if(descriptor is Dictionary direct){current=direct;securityDictionaryGraphBytes=DirectSecuritySize(direct);}
                else throw PdfSecurityCrypto.Malformed(budget,origin);
                current=await NormalizeSecurityDescriptor(current,asynchronous,origin).ConfigureAwait(false);
                if (baseline is null)
                {
                    baseline = current; baselineStorage = budget.TotalStorage - before;
                    baselineObjects=securityDescriptorObjects;securityDescriptorObjects=null;
                    current = null; transferred = true; return;
                }
                if (!SameSecurityDictionary(baseline, current, origin)) throw SecurityUnsupported("SecurityContextRevisionChange", origin);
            }
            finally
            {
                if (current is not null) ClearRawSecurityDictionary(current);
                ClearSecurityDescriptorObjects();securityDescriptorObjects=previousObjects;
                if (!transferred) budget.ReleaseStorage(budget.TotalStorage - before);
            }
        }

        (Entry Entry,long Bound)? Find(RevisionSection section,Reference selected)
        {
            for(var current=section;current is not null;current=current.Older)
            {budget.Work(1,current.Origin);if(current.Rows.TryGetValue(selected.Object,out var entry))return(entry,current.Tail);}
            return null;
        }
        (Entry Entry,long Bound)? FindAsync(AsyncRevisionOwner section,Reference selected)
        {
            for(var current=section;current is not null;current=current.Older)
            {budget.Work(1,current.Origin);if(current.Rows!.TryGetValue(selected.Object,out var entry))return(entry,(current.Primary??current).Tail);}
            return null;
        }
    }

    private bool SameSecurityDictionary(Value first, Value second, long origin, int depth = 0)
    {
        budget.Work(1, origin);
        if (depth > budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting", origin);
        if (first is Name a && second is Name b) return SameBytes(a.Bytes, b.Bytes);
        if (first is Text x && second is Text y) return SameBytes(x.RawBytes, y.RawBytes);
        if (first is Number n && second is Number m) return n.Integer == m.Integer && n.Real == m.Real;
        if (first is Boolean p && second is Boolean q) return p.IsTrue == q.IsTrue;
        if (first is Null && second is Null) return true;
        if (first is Array left && second is Array right)
        {
            if (left.Items.Count != right.Items.Count) return false;
            for (var i = 0; i < left.Items.Count; i++)
                if (!SameSecurityDictionary(left.Items[i], right.Items[i], origin, depth + 1)) return false;
            return true;
        }
        if (first is Dictionary d && second is Dictionary e)
        {
            foreach (var item in d.Items)
            {
                budget.Work(1, origin);
                if(depth==1&&Matches(item.Key,"Identity"))continue;
                if (!e.Items.TryGetValue(item.Key, out var other))
                { if (!EquivalentDefault(e, item.Key, item.Value)) return false; continue; }
                if (item.Value is Null && EquivalentDefault(d, item.Key, other)
                    || other is Null && EquivalentDefault(e, item.Key, item.Value)) continue;
                if (!SameSecurityDictionary(item.Value, other, origin, depth + 1)) return false;
            }
            foreach (var item in e.Items)
            {
                budget.Work(1, origin);
                if(depth==1&&Matches(item.Key,"Identity"))continue;
                if (!d.Items.ContainsKey(item.Key) && !EquivalentDefault(d, item.Key, item.Value)) return false;
            }
            return true;
        }
        // Supported descriptor references have already been resolved in their
        // historical view; an unresolved private reference proves no equality.
        return false;

        bool SameBytes(byte[] left, byte[] right)
        {
            budget.Work(1,origin);if(left.Length!=right.Length)return false;
            for(int at=0;at<left.Length;at+=1024)
            {int count=Math.Min(1024,left.Length-at);budget.Work(count,origin);if(!left.AsSpan(at,count).SequenceEqual(right.AsSpan(at,count)))return false;}
            return true;
        }
        bool EquivalentDefault(Dictionary owner, byte[] key, Value actual)
        {
            if(actual is Null)return true;
            if(depth==0&&(Matches(key,"StmF")||Matches(key,"StrF")))return actual is Name identity&&Matches(identity.Bytes,"Identity");
            if(depth==0&&Matches(key,"CF")&&actual is Dictionary filters)
            {
                foreach(var item in filters.Items)
                {budget.Work(1,origin);if(!Matches(item.Key,"Identity")&&item.Value is not Null)return false;}
                return true;
            }
            if (depth == 0 && Matches(key, "EncryptMetadata")) return actual is Null or Boolean { IsTrue: true };
            if(depth==0&&Matches(key,"Length"))return actual is Null or Number{Integer:256};
            if(depth==2&&Matches(key,"Type"))return actual is Null||actual is Name type&&Matches(type.Bytes,"CryptFilter");
            if (depth == 0 && Matches(key, "EFF"))
            {
                if(actual is not Name name)return false;
                if(!TryGet(owner,"StmF",out var stream)||stream is Null)return Matches(name.Bytes,"Identity");
                return stream is Name selected&&SameBytes(name.Bytes,selected.Bytes);
            }
            // The only nested dictionary at this depth in the selected closed
            // grammar is a CF entry. DocOpen is its actual default AuthEvent.
            return depth == 2 && Matches(key, "AuthEvent") && (actual is Null || actual is Name auth && Matches(auth.Bytes, "DocOpen"));
        }
    }

    private async ValueTask<Dictionary> ReadRawSecurityDictionary(Reference reference, Entry entry, long bound, bool asynchronous)
        =>await ReadRawSecurityObject(reference,entry,bound,asynchronous).ConfigureAwait(false) is Dictionary dictionary
            ?dictionary:throw PdfSecurityCrypto.Malformed(budget,entry.Offset);

    private async ValueTask<Value> ReadRawSecurityObject(Reference reference, Entry entry, long bound, bool asynchronous)
    {
        if (!entry.InUse || entry.Offset < 0 || bound < entry.Offset || bound > budget.Length)
            throw PdfSecurityCrypto.Malformed(budget, entry.Offset);
        long remaining=budget.Limits.MaxEncryptionDictionaryBytes-securityDictionaryGraphBytes;
        if(remaining<=0)throw budget.Limit("MaxEncryptionDictionaryBytes",entry.Offset);
        budget.Storage(512);
        var inputPosition = asynchronous ? asyncLexer!.Position : lexer.Position;
        var inputEnd = asynchronous ? asyncLexer!.End : lexer.End;
        var previousStart = budget.SecurityDictionaryStart; var previousEnd = budget.SecurityDictionaryEnd;
        var pending = securityObjectPending; var objectOrigin = securityObjectOrigin;
        var previousRawText = rawSecurityText;
        rawSecurityText = null;
        var completed = false;
        budget.SecurityDictionaryStart = entry.Offset;
        budget.SecurityDictionaryEnd = checked(entry.Offset + Math.Min(remaining, bound - entry.Offset));
        try
        {
            if (asynchronous)
            {
                asyncLexer!.Position = entry.Offset; asyncLexer.End = bound;
                if (Unsigned(await asyncLexer.NextAsync().ConfigureAwait(false)) != reference.Object
                    || Unsigned(await asyncLexer.NextAsync().ConfigureAwait(false)) != reference.Generation) throw PdfSecurityCrypto.Malformed(budget, entry.Offset);
                await ExpectAsync("obj").ConfigureAwait(false);
                var value = await ReadValueAsyncCore(0).ConfigureAwait(false);
                await ExpectAsync("endobj").ConfigureAwait(false);
                Complete(value,asyncLexer.Position);completed=true;return value;
            }
            lexer.Position = entry.Offset; lexer.End = bound;
            if (Unsigned(lexer.Next()) != reference.Object || Unsigned(lexer.Next()) != reference.Generation)
                throw PdfSecurityCrypto.Malformed(budget, entry.Offset);
            Expect("obj"); var result = ReadValueCore(0); Expect("endobj");
            Complete(result,lexer.Position);completed=true;return result;
        }
        catch (PdfException error) when (error.Code == "MalformedInput" && error.FeatureId != "PDF-050")
        {
            var failure = PdfSecurityCrypto.Malformed(budget, error.SourceOffset ?? entry.Offset);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) failure.Data["PdfLibrary.CleanupFailed"] = true;
            throw failure;
        }
        finally
        {
            // Even an unfinished dictionary may already own O/U or wrapped-key
            // strings. The enclosing parse budget owns the funded list nodes;
            // successful dictionaries are cleared by their actual consumer.
            if (!completed)
                for (var text = rawSecurityText; text is not null; text = text.Next)
                    CryptographicOperations.ZeroMemory(text.Bytes);
            rawSecurityText = previousRawText;
            budget.SecurityDictionaryStart = previousStart; budget.SecurityDictionaryEnd = previousEnd;
            securityObjectPending = pending; securityObjectOrigin = objectOrigin;
            if (asynchronous) { asyncLexer!.End = inputEnd; asyncLexer.Position = inputPosition; }
            else { lexer.End = inputEnd; lexer.Position = inputPosition; }
            budget.ReleaseStorage(512);
        }

        void Complete(Value value,long end)
        {
            securityDictionaryGraphBytes=checked(securityDictionaryGraphBytes+end-entry.Offset);
            budget.Storage(64,entry.Offset);securityDescriptorObjects=new(value,securityDescriptorObjects);
        }
    }

    private static void ClearRawSecurityDictionary(Value value)
    {
        if (value is Text text) CryptographicOperations.ZeroMemory(text.RawBytes);
        else if (value is Array array) foreach (var item in array.Items) ClearRawSecurityDictionary(item);
        else if (value is Dictionary dictionary) foreach (var item in dictionary.Items) ClearRawSecurityDictionary(item.Value);
    }
}
