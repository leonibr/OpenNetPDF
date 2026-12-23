namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private static bool InlineWhite(int value)=>value is 0 or 9 or 10 or 12 or 13 or 32;
    private async ValueTask ReadRenderingInline(TextProgram state,Dictionary? resources,Reference? identity,
        TextMatrix ctm,SourceTransparency transparency,long origin,long decodedPosition,bool asynchronous,
        AsyncObjectTokens? tokens=null,AsyncReplayDispatcher? dispatcher=null,int redactionDepth=0)
    {
        budget.Storage(2048,origin);
        var oldResources=sourceImageColorResources;RenderingImageData? data=null;
        InlineImageBytes? encoded=null,decoded=null;Exception? primary=null;bool suspended=false;
        try
        {
            if(identity is null)throw budget.Malformed(origin);
            budget.CheckInlineImageResource(identity.Object,identity.Generation,decodedPosition,origin);
            var items=new SortedDictionary<byte[],Value>(new ByteComparer(budget));
            int entries=0;
            while(true)
            {
                var key=asynchronous?await tokens!.NextAsync().ConfigureAwait(false):ObjectNext();
                if(key.Text=="ID")break;
                if(entries++>=budget.Limits.MaxCollectionEntries)throw budget.Limit("MaxCollectionEntries",origin);
                if(!key.Text.StartsWith('/'))throw budget.Malformed(origin);
                var name=ReadName(key);budget.Storage(64L+2L*name.Bytes.Length,origin);budget.Work(name.Bytes.Length,origin);
                var canonical=InlineKey(name.Bytes);
                Value value=asynchronous?await ReadValueAsync(0,tokens!).ConfigureAwait(false):ReadValue(0);
                ValidateInlineDirect(value,0,origin);
                if(canonical is null)continue; // Table93 explicitly ignores other entries.
                budget.Storage(160+canonical.Length,origin);budget.Work(canonical.Length,origin);
                var bytes=System.Text.Encoding.ASCII.GetBytes(canonical);
                if(items.ContainsKey(bytes))throw budget.Malformed(origin);
                if(canonical is "ColorSpace" or "Filter")value=InlineNames(value,canonical=="ColorSpace",origin);
                items.Add(bytes,value);
            }
            budget.Storage(512,origin);
            items.Add("Subtype"u8.ToArray(),new Name("Image"u8.ToArray()));
            items.Add("Length"u8.ToArray(),new Number(0,0));
            var dictionary=new Dictionary(items);var reference=identity??new Reference(0,0);
            if(asynchronous){await dispatcher!.SuspendAsync(tokens!).ConfigureAwait(false);suspended=true;}
            sourceImageColorResources=resources;
            await RenderingOperator("BI",System.Array.Empty<Value?>(),0,ctm,transparency,resources,identity,origin,asynchronous).ConfigureAwait(false);
            if(TryGet(dictionary,"ColorSpace",out var colorRaw)&&colorRaw is Name named
                &&!Matches(named.Bytes,"DeviceGray")&&!Matches(named.Bytes,"DeviceRGB")&&!Matches(named.Bytes,"DeviceCMYK"))
            {
                var resolved=asynchronous?await FindPatternNamedResourceAsync(named,resources,"ColorSpace",origin).ConfigureAwait(false):
                    FindPatternNamedResource(named,resources,"ColorSpace",origin);
                items["ColorSpace"u8.ToArray()]=resolved;
            }
            data=new RenderingImageData(this);data.Reserve(256);
            await ReadRenderingImageProperties(data,dictionary,reference,origin,asynchronous,0,0,null,inline:true).ConfigureAwait(false);
            if(redactionOperation is not null)
            {
                RequireImageRedactionSource(identity,redactionDepth);
                await ValidateImageRedactionDictionary(dictionary,origin,asynchronous).ConfigureAwait(false);
                bool sampleTouches=ImageOperation().ImageSampleReplacementTouches(redactionPage,ctm.A,ctm.B,ctm.C,ctm.D,ctm.E,ctm.F);
                if(data.Components is not(1 or 3)&&!(data.Components==4&&sampleTouches))throw redactionOperation.Unsupported("I64-image-color");
                ImageOperation().AdmitImageGrid(data.Width,data.Height,data.Components,data.Precision);
            }
            bool visible=RenderingObserving&&RenderingLayerVisible(origin);
            if(visible&&renderingBudget is IPdfRenderImageAcquisitionBudget imagePixels)
                imagePixels.ImagePixels(data.Width,data.Height,new(identity?.Object,identity?.Generation,origin));
            if(state.UncoloredMask)throw UnsupportedTransparency(origin);
            if(state.UncoloredPattern&&!data.Stencil)throw budget.Malformed(origin);
            var filters=InlineFilters(dictionary,identity,origin,out var predictions,out int terminal);
            if(terminal==0&&filters.Length!=0&&filters[^1]==3&&data.Precision!=8)throw budget.Malformed(origin);
            SourceImageCodecHeader? spec=terminal==0?null:
                await ReadRenderingImageCodecHeader(dictionary,reference,origin,asynchronous).ConfigureAwait(false);
            if(terminal!=0&&(spec is null||spec.Kind is not(PdfImageKind.Jpeg or PdfImageKind.Ccitt)))throw budget.Malformed(origin);
            if(asynchronous){await dispatcher!.ResumeAsync().ConfigureAwait(false);suspended=false;}
            var input=new InlineImageInput(this,tokens,asynchronous,origin);
            bool armored=false;foreach(byte filter in filters){budget.Work(1,origin);if(filter is 0 or 2)armored=true;}
            int separator=await input.Peek().ConfigureAwait(false);
            if(InlineWhite(separator))
            {
                _ =await input.Take().ConfigureAwait(false);
                if(separator==13&&await input.Peek().ConfigureAwait(false)==10)_ =await input.Take().ConfigureAwait(false);
            }
            else if(!armored)throw budget.Malformed(origin);
            // CR LF is one lexical EOL; other delimiters consume one byte.
            // In particular SPACE followed by LF leaves LF as the first sample.
            long packed=checked(((long)data.Width*data.Components*data.Precision+7)/8*data.Height);
            long encodedCap=terminal==7&&filters.Length==0?Math.Max(ImageCodecEncodedLimit,budget.Limits.MaxContentBytesPerStream):ImageCodecEncodedLimit;
            if(redactionOperation is not null)encodedCap=Math.Min(encodedCap,ImageOperation().RemainingImageEncodedBytes);
            encoded=new InlineImageBytes(this,origin,encodedCap,"MaxImageEncodedBytes");
            if(filters.Length!=0)
                await ReadInlineEncoded(input,encoded,filters[0],spec,identity,origin).ConfigureAwait(false);
            else if(terminal!=0)
                await ReadInlineEncoded(input,encoded,(byte)terminal,spec,identity,origin).ConfigureAwait(false);
            else for(long i=0;i<packed;i++)encoded.Add(await input.Required().ConfigureAwait(false));
            await input.EndImage().ConfigureAwait(false);
            if(encoded.Count>ImageCodecEncodedLimit)throw budget.Limit("MaxImageEncodedBytes",origin);
            if(filters.Length!=0)
            {
                decoded=new InlineImageBytes(this,origin,terminal==0?packed:ImageCodecEncodedLimit,
                    terminal==0?"MaxImageDecodedBytes":"MaxImageEncodedBytes");
                int natives=0;long rows=0;
                for(int i=0;i<filters.Length;i++){budget.Work(1,origin);if(filters[i]==1)natives++;
                    if(predictions[i] is { } p)rows=checked(rows+128L+2L*p.RowBytes);}
                long storage=checked(FilterChainContentCursor.Storage(filters.Length,natives)+rows);
                budget.Storage(storage,origin);FilterChainContentCursor? cursor=null;
                try
                {
                    cursor=new FilterChainContentCursor(budget,lexer,origin,encoded.Count,
                        budget.Limits.MaxLifetimeContentBytes-budget.LifetimeContentBytes,filters,predictions,encoded.Memory);
                    for(int value;(value=cursor.ReadByte())>=0;)decoded.Add(value);
                    cursor.RequireExactEnd();
                }
                catch(Exception error){primary=error;throw;}
                finally
                {
                    try{if(cursor is not null){long accepted=cursor.DebitAccepted();budget.LifetimeContentBytes+=accepted;cursor.Dispose();}}
                    catch when(primary is not null){MarkAsyncDecoderCleanupFailed(primary);}
                    finally{budget.ReleaseStorage(storage);}
                }
            }
            var payload=decoded??encoded;
            if(redactionOperation is not null)
                await ObserveImageRedactionInline(dictionary,encoded.Memory,payload.Memory,data,spec,
                    identity,ctm,origin,decodedPosition,redactionDepth,asynchronous).ConfigureAwait(false);
            else await DecodeRenderingInline(data,payload.Memory,spec,identity,origin,pixels:visible||renderingSink is null).ConfigureAwait(false);
            budget.AdmitInlineImageResource(identity.Object,identity.Generation,decodedPosition,origin);
            if(visible)
            {
                var paint=transparency;
                if(data.Stencil)paint=paint with{MaskGroup=null,RenderMask=null};
                var source=new PdfRenderSource(identity?.Object,identity?.Generation,origin);
                if(asynchronous){await dispatcher!.SuspendAsync(tokens!).ConfigureAwait(false);suspended=true;}
                await MaterializeRenderingPaint(paint,source,asynchronous,data.Stencil,false).ConfigureAwait(false);
                if(asynchronous){await dispatcher!.ResumeAsync().ConfigureAwait(false);suspended=false;}
                RequireRenderingPaint(true,false,paint,source,patterns:data.Stencil);
                renderingSink!.Image(data.Plane!,new(ctm.A,ctm.B,ctm.C,ctm.D,ctm.E,ctm.F),source);
            }
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            // Failed acquisition leaves dispatcher cleanup to its existing owner;
            // never seek/replay another program while preserving a primary error.
            _=suspended;
            try{decoded?.Dispose();encoded?.Dispose();data?.Dispose();}
            catch when(primary is not null){MarkAsyncDecoderCleanupFailed(primary);}
            finally{sourceImageColorResources=oldResources;budget.ReleaseStorage(2048);}
        }
    }

    private static string? InlineKey(byte[] key)
    {
        string name=System.Text.Encoding.ASCII.GetString(key);
        return name switch{"W" or "Width"=>"Width","H" or "Height"=>"Height",
            "BPC" or "BitsPerComponent"=>"BitsPerComponent","CS" or "ColorSpace"=>"ColorSpace",
            "D" or "Decode"=>"Decode","DP" or "DecodeParms"=>"DecodeParms","F" or "Filter"=>"Filter",
            "IM" or "ImageMask"=>"ImageMask","I" or "Interpolate"=>"Interpolate","Intent"=>"Intent",_=>null};
    }
    private void ValidateInlineDirect(Value value,int depth,long origin)
    {
        budget.Work(1,origin);if(depth>budget.Limits.MaxDirectNesting)throw budget.Limit("MaxDirectNesting",origin);
        if(value is Reference)throw budget.Malformed(origin);
        if(value is Array a)foreach(var item in a.Items)ValidateInlineDirect(item,depth+1,origin);
        if(value is Dictionary d)foreach(var item in d.Items)ValidateInlineDirect(item.Value,depth+1,origin);
    }
    private Value InlineNames(Value value,bool color,long origin)
    {
        budget.Work(1,origin);
        if(value is Array array)
        {
            // Only the first Indexed array name is a colour-space abbreviation;
            // its base name has the same abbreviation vocabulary.
            if(color)
            {
                if(array.Items.Count>0)array.Items[0]=InlineNames(array.Items[0],true,origin);
                if(array.Items.Count>1)array.Items[1]=InlineNames(array.Items[1],true,origin);
            }
            else for(int i=0;i<array.Items.Count;i++)array.Items[i]=InlineNames(array.Items[i],false,origin);
            return value;
        }
        if(value is not Name name)return value;
        budget.Storage(64L+2L*name.Bytes.Length,origin);budget.Work(name.Bytes.Length,origin);
        string original=System.Text.Encoding.ASCII.GetString(name.Bytes);
        string expanded=color?original switch{"G"=>"DeviceGray","RGB"=>"DeviceRGB","CMYK"=>"DeviceCMYK","I"=>"Indexed",_=>original}:
            original switch{"AHx"=>"ASCIIHexDecode","A85"=>"ASCII85Decode","LZW"=>"LZWDecode","Fl"=>"FlateDecode",
                "RL"=>"RunLengthDecode","CCF"=>"CCITTFaxDecode","DCT"=>"DCTDecode",_=>original};
        if(expanded==original)return value;
        budget.Storage(128+expanded.Length,origin);return new Name(System.Text.Encoding.ASCII.GetBytes(expanded));
    }
}
