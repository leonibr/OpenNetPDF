namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int CopiedObjectBase(CopiedPdfBatch target, int first, Action<long> charge)
    {
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        {
            charge(1);
            if (ReferenceEquals(batch, target)) return first;
            if (copiedSaveInventoryPrepared)
            { foreach (var item in batch.Objects) { charge(1); if (item.SaveReachable && item.ContentEditImage is null && item.FormFont is null) first++; } }
            else first = checked(first + batch.Objects.Length);
        }
        throw new InvalidOperationException("Copied page batch inventory mismatch.");
    }

    private void EmitCopiedObjects(int first, long[] offsets, Func<long> position,
        TextFragment emit, ByteFragment raw, Action<long> charge, CopiedEmitFrame[] frames)
    {
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        {
            charge(1);
            foreach (var obj in batch.Objects)
            {
                charge(1); if (obj.SaveObject == 0 || obj.ContentEditImage is not null || obj.FormFont is not null||OptimizationCopiedAlias(obj)) continue;
                long expected = 0;
                bool counting=saveEncryptionCounting,dryRun=saveLinearizationDryRun;
                saveEncryptionCounting=true;saveLinearizationDryRun=true;
                try{EmitObject(fragment => expected = checked(expected + fragment.Length),
                    fragment => expected = checked(expected + fragment.Length),false);}
                finally{saveEncryptionCounting=counting;saveLinearizationDryRun=dryRun;}
                var start = position();
                EmitObject(emit, raw,true);
                if (position() - start != expected) throw new InvalidOperationException("Copied object formatting length mismatch.");

                void EmitObject(TextFragment text, ByteFragment bytes,bool writing)
                {
                    EmitLinearizationObjectStart(CopiedOutputNumber(obj,first),writing?offsets:null,position,text,charge);
                    if (!EmitNativeOptionalBody(obj, text, charge, "Save")) EmitCopiedStreamDictionary(obj,first,text,charge,frames);
                    if (OptimizationStream(obj) is { } stream)
                    {
                        text("\nstream\n");
                        EncryptedStreamScope? encrypted=null;Exception? primary=null;
                        try
                        {
                            encrypted=BeginEncryptedStream(stream.LongLength,bytes);
                            for (var at = 0; at < stream.Length; at += 1024)
                            {
                                var count = Math.Min(1024, stream.Length - at); charge(count);
                                if(encrypted is null)bytes(stream.AsSpan(at,count));else encrypted.Write(stream.AsSpan(at,count));
                            }
                            encrypted?.Complete();
                        }
                        catch(Exception error){primary=error;throw;}
                        finally{encrypted?.Dispose(primary);}
                        text("\nendstream");
                    }
                    text("\nendobj\n");
                }
            }
            first = checked(first + batch.Objects.Length);
        }
    }

    private async ValueTask WriteCopiedObjectsAsync(BlankAsyncWriter writer, int first, long[] offsets,
        byte[] buffer, CopiedEmitFrame[] frames)
    {
        Action<long> charge = writer.ChargeGeometry;
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
        {
            charge(1);
            foreach (var obj in batch.Objects)
            {
                charge(1); if (obj.SaveObject == 0 || obj.ContentEditImage is not null || obj.FormFont is not null||OptimizationCopiedAlias(obj)) continue;
                var expected = CountCopiedObject(obj, first, charge, frames);
                var start = writer.BytesWritten;
                await WriteLinearizationObjectStartAsync(writer, offsets, CopiedOutputNumber(obj, first)).ConfigureAwait(false);
                if (!await WriteNativeOptionalBodyAsync(writer, obj, charge).ConfigureAwait(false))
                    await WriteCopiedStreamDictionaryAsync(writer,obj,first,frames,charge).ConfigureAwait(false);
                if (OptimizationStream(obj) is { } stream)
                {
                    await WriteAsyncLiteral(writer, "\nstream\n").ConfigureAwait(false);
                    AsyncEncryptedStreamScope? encrypted=null;Exception? primary=null;
                    try
                    {
                        encrypted=await BeginEncryptedStreamAsync(stream.LongLength,writer).ConfigureAwait(false);
                        for (var at = 0; at < stream.Length; at += Math.Min(1024,buffer.Length))
                        {
                            var count = Math.Min(Math.Min(1024,buffer.Length), stream.Length - at); charge(count);
                            if(encrypted is not null)await encrypted.WriteAsync(stream.AsMemory(at,count)).ConfigureAwait(false);
                            else{stream.AsSpan(at,count).CopyTo(buffer);await WriteAsyncRawFont(writer,buffer,count).ConfigureAwait(false);}
                        }
                        if(encrypted is not null)await encrypted.CompleteAsync().ConfigureAwait(false);
                    }
                    catch(Exception error){primary=error;throw;}
                    finally{encrypted?.Dispose(primary);}
                    await WriteAsyncLiteral(writer, "\nendstream").ConfigureAwait(false);
                }
                await WriteAsyncLiteral(writer, "\nendobj\n").ConfigureAwait(false);
                if (writer.BytesWritten - start != expected)
                    throw new InvalidOperationException("Copied object formatting length mismatch.");
            }
            first = checked(first + batch.Objects.Length);
        }
    }

    private long CountCopiedObject(CopiedPdfObject obj, int first, Action<long> charge, CopiedEmitFrame[] frames)
    {
        bool counting=saveEncryptionCounting,dryRun=saveLinearizationDryRun;
        saveEncryptionCounting=true;saveLinearizationDryRun=true;
        try
        {
        if(OptimizationCopiedAlias(obj))return 0;
        long total = 8; // Final newline/endobj/newline.
        EmitLinearizationObjectStart(CopiedOutputNumber(obj,first),null,static()=>0,
            fragment=>total=checked(total+fragment.Length),charge);
        if (CountNativeOptionalBody(obj, charge, "SaveAsync") is { } nativeBytes) total = checked(total + nativeBytes);
        else EmitCopiedStreamDictionary(obj,first,fragment=>total=checked(total+fragment.Length),charge,frames);
        if (OptimizationStream(obj) is { } stream) { charge(stream.Length); total = checked(total + 8 + EncryptedStreamLength(stream.LongLength) + 10); }
        return total;
        }
        finally{saveEncryptionCounting=counting;saveLinearizationDryRun=dryRun;}
    }

    // Project only the top-level physical stream Length at the typed boundary.
    // No graph, entry array, payload or optimization candidate is mutated or
    // copied. Indirect old Length objects keep their existing independent roots.
    private void EmitCopiedStreamDictionary(CopiedPdfObject obj,int first,TextFragment emit,Action<long> charge,CopiedEmitFrame[] frames)
    {
        var value=OptimizationValue(StructureObjectOutput(obj));var stream=OptimizationStream(obj);
        bool generatedStream=obj.FormSaveStream is not null;
        if(stream is null||!generatedStream&&(saveEncryptionPlaintext||OptimizationPlaintextComparison||saveEncryption is null))
        {EmitCopiedValue(value,first,emit,charge,frames);return;}
        var dictionary=OptimizationValue(CopiedDereference(value,charge));
        if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw new InvalidOperationException("An admitted stream requires a dictionary.");
        long length=saveEncryption is null||saveEncryptionPlaintext||OptimizationPlaintextComparison
            ?stream.LongLength:EncryptedStreamLength(stream.LongLength);emit("<<");bool found=false;
        foreach(var entry in dictionary.Entries)
        {
            charge(1);emit(" ");EmitCopiedName(entry.Name,emit,charge);emit(" ");
            if(CopiedKey(entry.Name,"Length",charge)){EmitLength();found=true;}
            else EmitCopiedValue(entry.Value,first,emit,charge,frames);
        }
        if(!found){emit(" /Length ");EmitLength();}emit(" >>");
        void EmitLength(){Span<char> digits=stackalloc char[32];int count=AppendNumber(digits,0,length);charge(count);emit(digits[..count]);}
    }
    private async ValueTask WriteCopiedStreamDictionaryAsync(BlankAsyncWriter writer,CopiedPdfObject obj,int first,CopiedEmitFrame[] frames,Action<long> charge)
    {
        var value=OptimizationValue(StructureObjectOutput(obj));var stream=OptimizationStream(obj);
        bool generatedStream=obj.FormSaveStream is not null;
        if(stream is null||!generatedStream&&(saveEncryptionPlaintext||OptimizationPlaintextComparison||saveEncryption is null))
        {await WriteCopiedValueAsync(writer,value,first,frames,charge).ConfigureAwait(false);return;}
        var dictionary=OptimizationValue(CopiedDereference(value,charge));
        if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw new InvalidOperationException("An admitted stream requires a dictionary.");
        long length=saveEncryption is null||saveEncryptionPlaintext||OptimizationPlaintextComparison
            ?stream.LongLength:EncryptedStreamLength(stream.LongLength);await WriteAsyncLiteral(writer,"<<").ConfigureAwait(false);bool found=false;
        foreach(var entry in dictionary.Entries)
        {
            charge(1);await WriteAsyncLiteral(writer," ").ConfigureAwait(false);await WriteCopiedNameAsync(writer,entry.Name).ConfigureAwait(false);
            await WriteAsyncLiteral(writer," ").ConfigureAwait(false);
            if(CopiedKey(entry.Name,"Length",charge)){await WriteLength().ConfigureAwait(false);found=true;}
            else await WriteCopiedValueAsync(writer,entry.Value,first,frames,charge).ConfigureAwait(false);
        }
        if(!found){await WriteAsyncLiteral(writer," /Length ").ConfigureAwait(false);await WriteLength().ConfigureAwait(false);}
        await WriteAsyncLiteral(writer," >>").ConfigureAwait(false);
        async ValueTask WriteLength(){int count=AppendNumber(writer.Characters!,0,length);charge(count);await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,count))).ConfigureAwait(false);}
    }
}
