namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool ReadAsyncXObjectKind(Dictionary header, long origin)
    {
        budget.Work(3, origin);
        // The genuinely awaited pattern header reader validates this value,
        // including indirect numeric fields, before the body is admitted.
        if (TryGet(header, "PatternType", out _)) return false;
        if (TryGet(header, "Type", out var type))
        {
            if (type is not Name name) throw budget.Malformed(origin);
            if (!Matches(name.Bytes, "XObject")) throw UnsupportedAsyncText(origin);
        }
        if (!TryGet(header, "Subtype", out var subtype) || subtype is not Name kind) throw budget.Malformed(origin);
        if (Matches(kind.Bytes, "Image")) return true;
        if (Matches(kind.Bytes, "Form")) return false;
        throw UnsupportedAsyncText(origin);
    }

    private async ValueTask<AsyncRawVectorLease> ReadAsyncXObjectHeader(Reference reference)
    {
        budget.Storage(512);
        AsyncRawVectorLease? lease = null; Exception? primary = null;
        try
        {
            budget.Work(2);
            if (!TryAsyncEntry(reference.Object, out var entry) || !entry.InUse || entry.Generation != reference.Generation)
                throw budget.Malformed();
            budget.Storage(16640, entry.Offset);
            try { lease = new AsyncRawVectorLease(this); }
            catch { budget.ReleaseStorage(16640); throw; }
            var input = asyncLexer!;
            lease.HeaderReference = reference; lease.HeaderOrigin = entry.Offset; lease.HeaderBound = AsyncObjectEnd(reference.Object);
            input.End = lease.HeaderBound; input.Position = entry.Offset;
            if (Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Object
                || Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Generation) throw budget.Malformed(entry.Offset);
            await ExpectAsync("obj").ConfigureAwait(false);
            lease.ReplayHeader = CanonicalOptionalObjectDictionary(RequireDictionary(await ReadValueAsync(0).ConfigureAwait(false)), reference);
            lease.HeaderEnd = input.Position;
            var next = await input.NextAsync().ConfigureAwait(false);
            input.Position = lease.HeaderEnd;
            if (next.Text != "stream") throw budget.Malformed(entry.Offset);
            await ReadOptionalObjectMembershipAsync(lease.ReplayHeader, entry.Offset).ConfigureAwait(false);
            lease.IsImage = ReadAsyncXObjectKind(lease.ReplayHeader, entry.Offset);
            var result = lease; lease = null; return result;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (lease is not null) await lease.CloseAsync(true, primary).ConfigureAwait(false); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally { lease = null; reference = null!; budget.ReleaseStorage(512); }
        }
    }

    private async ValueTask ReadAsyncImage(AsyncRawVectorLease lease, Reference reference, Dictionary? colorResources = null)
    {
        budget.Storage(512);
        var previousColorResources = sourceImageColorResources;
        sourceImageColorResources = colorResources ?? currentTransparencyResource?.Inherited ?? textResources;
        AsyncJpegReader? reader = null; Dictionary? dictionary = null;
        var jpegReserved = false;
        try
        {
            var origin = lease.HeaderOrigin; dictionary = lease.ReplayHeader ?? throw budget.Malformed(origin);
            dictionary=await ValidateSecurityStreamFilters(dictionary,true).ConfigureAwait(false);
            lease.ReplayHeader=dictionary;
        await AdmitSourceStructureObjectParent(dictionary,reference,true).ConfigureAwait(false);
            if(await TryReadRenderingImageAdmissionCore(dictionary,reference,origin,true).ConfigureAwait(false))
            {await lease.CloseAsync(true).ConfigureAwait(false);return;}
            if (await TryReadGeneralSampledImageAsync(dictionary, reference, origin).ConfigureAwait(false))
            { await lease.CloseAsync(true).ConfigureAwait(false); return; }
            if (await TryReadImageCodecAsync(lease, reference).ConfigureAwait(false)) return;
            if (!await IsAsyncDctImage(dictionary).ConfigureAwait(false))
            {
                await ReadAsyncPngImage(lease, reference).ConfigureAwait(false); return;
            }
            budget.Work(1, origin); budget.CheckImageResource(reference.Object, reference.Generation, origin);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                if (Matches(pair.Key, "Type") || Matches(pair.Key, "Subtype") || Matches(pair.Key, "Width")
                    || Matches(pair.Key, "Height") || Matches(pair.Key, "BitsPerComponent") || Matches(pair.Key, "ColorSpace")
                    || Matches(pair.Key, "Filter") || Matches(pair.Key, "DecodeParms") || Matches(pair.Key, "Length") || Matches(pair.Key, "OC") || Matches(pair.Key,"StructParent")) continue;
                throw budget.Unsupported(origin);
            }
            var width = await IntegerAsync("Width").ConfigureAwait(false);
            var height = await IntegerAsync("Height").ConfigureAwait(false);
            if (width <= 0 || height <= 0) throw budget.Malformed(origin);
            if (width > budget.Limits.MaxImageDimension || height > budget.Limits.MaxImageDimension) throw budget.Limit("MaxImageDimension", origin);
            if (width > budget.Limits.MaxImagePixels / height) throw budget.Limit("MaxImagePixels", origin);
            var bits = await IntegerAsync("BitsPerComponent").ConfigureAwait(false);
            if (bits is not 1 and not 2 and not 4 and not 8 and not 16) throw budget.Malformed(origin);
            if (bits != 8) throw budget.Unsupported(origin);
            var color = await ResolveAsyncResourceValue(Required(dictionary, "ColorSpace")).ConfigureAwait(false);
            if (color is not Name && color is not Array) throw budget.Malformed(origin);
            if (color is not Name colorName) throw budget.Unsupported(origin);
            var components = Matches(colorName.Bytes, "DeviceGray") ? 1 : Matches(colorName.Bytes, "DeviceRGB") ? 3 : 0;
            if (components == 0) throw budget.Unsupported(origin);
            var filter = await ResolveAsyncResourceValue(Required(dictionary, "Filter")).ConfigureAwait(false);
            if (filter is not Name && filter is not Array) throw budget.Malformed(origin);
            var arrayFilter = filter is Array;
            if (filter is Array { Items.Count: 1 } filters) filter = await ResolveAsyncResourceValue(filters.Items[0]).ConfigureAwait(false);
            if (filter is not Name && filter is not Array) throw budget.Malformed(origin);
            if (filter is not Name filterName || !Matches(filterName.Bytes, "DCTDecode")) throw budget.Unsupported(origin);
            if (TryGet(dictionary, "DecodeParms", out var parameters) && parameters is not Null)
            {
                parameters = await ResolveAsyncResourceValue(parameters).ConfigureAwait(false);
                if (arrayFilter && parameters is Array { Items.Count: 1 } values)
                    parameters = await ResolveAsyncResourceValue(values.Items[0]).ConfigureAwait(false);
                if (parameters is not Null)
                {
                    var settings = RequireDictionary(parameters);
                    foreach (var pair in settings.Items)
                    {
                        budget.Work(1, origin);
                        if (!Matches(pair.Key, "ColorTransform")) throw budget.Unsupported(origin);
                        if (await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false) is not Number { Integer: 0 or 1 }) throw budget.Malformed(origin);
                    }
                }
            }
            var length = await IntegerAsync("Length").ConfigureAwait(false);
            if (length < 0) throw budget.Malformed(origin);
            var input = asyncLexer!; input.End = lease.HeaderBound; input.Position = lease.HeaderEnd;
            await ExpectAsync("stream").ConfigureAwait(false); var start = input.Position;
            var first = await input.AtAsync(start).ConfigureAwait(false);
            if (first == 10) start++;
            else if (first == 13 && await input.AtAsync(start + 1).ConfigureAwait(false) == 10) start += 2;
            else throw budget.Malformed(start);
            if (start > lease.HeaderBound || length > lease.HeaderBound - start) throw budget.Malformed(start);
            lease.PhysicalPayloadEnd = checked(start + length);
            lease.SecurityWindow = await OpenSecurityStreamAsync(start, length,SecurityStreamDecrypts(dictionary)).ConfigureAwait(false);
            if (lease.SecurityWindow is not null) length = lease.SecurityWindow.Length;
            if (length > budget.Limits.MaxImageEncodedBytes || length > int.MaxValue) throw budget.Limit("MaxImageEncodedBytes", origin);
            if (length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", origin);
            if (length > budget.Limits.MaxLifetimeContentBytes - budget.LifetimeContentBytes) throw budget.Limit("MaxLifetimeContentBytes", origin);
            budget.LifetimeContentBytes += length;
            lease.Start = start; lease.Length = length; lease.FrameEnd = lease.HeaderBound;
            budget.Storage(4096, start); jpegReserved = true;
            budget.Work(20, start);
            reader = new AsyncJpegReader(budget, input, start, (int)length,
                new JpegStructureLimits(budget.Limits.MaxImageDimension, budget.Limits.MaxImagePixels, budget.Limits.MaxImageMarkers));
            budget.Work(1, start);
            var header = await reader.ReadAsync().ConfigureAwait(false);
            if (header.Width != width || header.Height != height || header.Components != components) throw budget.Malformed(start);
            reader.Clear(); reader = null; budget.ReleaseStorage(4096); jpegReserved = false;
            await lease.SealAsync().ConfigureAwait(false);
            budget.AdmitImage(reference.Object, reference.Generation, origin);
        }
        finally
        {
            reader?.Clear(); reader = null; dictionary = null; lease = null!; reference = null!;
            sourceImageColorResources = previousColorResources; previousColorResources = colorResources = null;
            if (jpegReserved) budget.ReleaseStorage(4096);
            budget.ReleaseStorage(512);
        }

        async ValueTask<long> IntegerAsync(string name)
        {
            budget.Storage(512);
            try
            {
                return await ResolveAsyncResourceValue(Required(dictionary!, name)).ConfigureAwait(false) is Number { Integer: { } value }
                    ? value : throw budget.Malformed(lease.HeaderOrigin);
            }
            finally { budget.ReleaseStorage(512); }
        }
    }
}
