using System.Buffers.Binary;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private Reference? pendingFontReference;
    private byte[]? pendingFontBytes;
    private long pendingFontStorage;

    private void ClearPendingFont()
    {
        if (pendingFontBytes is null) return;
        System.Array.Clear(pendingFontBytes);
        pendingFontBytes = null;
        budget.ReleaseStorage(pendingFontStorage);
    }

    private sealed record RenderingFontResource(Dictionary Identity,PdfRenderTrueTypeProgram Program,byte[] Bytes,ushort[]? SimpleGlyphs);
    private readonly List<RenderingFontResource> renderingFonts=new();
    private RenderingFontResource? FindRenderingFont(Dictionary selected)
    {foreach(var item in renderingFonts){budget.Work(1);if(ReferenceEquals(item.Identity,selected))return item;}return null;}
    private void ClearRenderingFonts()
    {ClearPendingFont();foreach(var font in renderingFonts){System.Array.Clear(font.Bytes);if(font.SimpleGlyphs is { } simple)System.Array.Clear(simple);}renderingFonts.Clear();}
    private RenderingFontResource LoadRenderingFont(Dictionary selected,TextFont font,long origin)
    {
        var pending=LoadRenderingFontCore(selected,font,origin,false);
        if(!pending.IsCompleted)throw new InvalidOperationException("Synchronous render font acquisition suspended.");
        return pending.GetAwaiter().GetResult();
    }
    private async ValueTask<RenderingFontResource> LoadRenderingFontAsync(Dictionary selected,TextFont font,long origin,
        AsyncReplayDispatcher dispatcher,AsyncObjectTokens tokens)
    {
        if(FindRenderingFont(selected) is { } cached)return cached;
        await dispatcher.SuspendAsync(tokens).ConfigureAwait(false);
        var result=await LoadRenderingFontCore(selected,font,origin,true).ConfigureAwait(false);
        await dispatcher.ResumeAsync().ConfigureAwait(false);return result;
    }
    private async ValueTask<RenderingFontResource> LoadRenderingFontCore(Dictionary selected,TextFont font,long origin,bool asynchronous)
    {
        if(FindRenderingFont(selected) is { } cached)return cached;
        var b=renderingBudget!;b.Check();var source=new PdfRenderSource(Offset:origin);
        PdfRenderFontProgramBinding? bound=null;
        foreach(var binding in renderingBindings)
        {
            b.Work(1);var asset=binding.SourceFont;
            var target=await Resolve(new Reference(asset.SourceObjectNumber!.Value,asset.SourceGeneration!.Value)).ConfigureAwait(false);
            if(ReferenceEquals(target,selected)){bound=binding;source=new(asset.SourceObjectNumber,asset.SourceGeneration,origin);break;}
        }
        Dictionary face=selected;
        if(await Get(selected,"Subtype").ConfigureAwait(false) is not Name subtype)throw budget.Malformed(origin);
        if(Matches(subtype.Bytes,"Type0")){
            if(await Get(selected,"DescendantFonts").ConfigureAwait(false) is not Array{Items.Count:1} descendants
                ||await Resolve(descendants.Items[0]).ConfigureAwait(false) is not Dictionary descendant)throw budget.Malformed(origin);face=descendant;
            if(await Get(face,"Subtype").ConfigureAwait(false) is not Name kind||!Matches(kind.Bytes,"CIDFontType2"))throw b.Unsupported("I47-font-program",source);
        }else if(!Matches(subtype.Bytes,"TrueType")&&!(bound.HasValue&&Matches(subtype.Bytes,"Type1")))throw b.Unsupported("I47-font-program",source);
        if(await Get(face,"FontDescriptor").ConfigureAwait(false) is not Dictionary descriptor)throw b.Unsupported("I47-unembedded-font",source);
        Reference? program=null;Dictionary? programDictionary=null;
        bool embedded=false;
        budget.Storage(96,origin);b.Work(3);
        // Font programs are streams. Check the descriptor references here and
        // let the stream reader below admit the selected header and body.
        foreach (string key in new[] { "FontFile", "FontFile2", "FontFile3" })
        {
            if (!TryGet(descriptor, key, out var candidate) || candidate is Null) continue;
            if (embedded || candidate is not Reference) throw budget.Malformed(origin);
            embedded = true;
        }
        if(bound.HasValue&&embedded)throw new ArgumentException("An embedded font cannot be replaced by a render binding.","options");
        if(!bound.HasValue)
        {
            if(!embedded)throw b.Unsupported("I47-unembedded-font",source);
            if(!TryGet(descriptor,"FontFile2",out var raw)||raw is not Reference reference)throw b.Unsupported("I47-font-program",source);
            program=reference;
            var header=asynchronous?await ReadImportObjectAsync(program).ConfigureAwait(false):ReadImportObject(program);
            if(!header.Stream||header.Value is not Dictionary dictionary)throw budget.Malformed(origin);
            programDictionary=dictionary;
            foreach(var field in programDictionary.Items){b.Work(1);if(!Matches(field.Key,"Length")&&!Matches(field.Key,"Length1")&&!Matches(field.Key,"Filter")&&!Matches(field.Key,"DecodeParms"))throw b.Unsupported("I47-font-program",source);}
        }
        int allowance=(int)Math.Min(33554432L,bound is { } supplied?supplied.Program.Length:b.RemainingFontProgramBytes);
        bool reuse = program is not null && program == pendingFontReference && pendingFontBytes is not null;
        if(!reuse && allowance<=0)throw b.Limit("MaxFontProgramBytes");
        long storage=0;byte[]? bytes=null;ushort[]? simpleGlyphs=null;bool retained=false;
        try
        {
            if(bound is { } binding)
            {
                int boundLength=binding.Program.Length;if(boundLength>allowance)throw b.Limit("MaxFontProgramBytes");
                budget.Storage(96L+boundLength,origin);storage=96L+boundLength;b.Work(2L*boundLength);bytes=new byte[boundLength];
                for(int at=0;at<boundLength;at+=1024){int n=Math.Min(1024,boundLength-at);b.Work(n);binding.Program.Span.Slice(at,n).CopyTo(bytes.AsSpan(at,n));}
            }
            else if (reuse)
            {
                bytes = pendingFontBytes!;
                storage = pendingFontStorage;
                pendingFontBytes = null;
                allowance = bytes.Length;
            }
            else bytes=await ReadUnicodeFontBytes(program!,allowance,"MaxFontProgramBytes",asynchronous,n=>storage=n).ConfigureAwait(false);
            if(programDictionary is not null&&await Get(programDictionary,"Length1").ConfigureAwait(false) is { } declared
                &&(declared is not Number{Integer:{ } length}||length!=bytes.Length))throw budget.Malformed(origin);
            if(font.Unicode is null)
            {
                using var validation=UnicodeTrueTypeValidation.Validate(bytes,bytes.Length,new PdfFontOptions{MaxInputBytes=allowance,MaxSubsetBytes=allowance},budget.OperationName,
                    n=>budget.Work(n,origin),n=>budget.Storage(n,origin),n=>budget.ReleaseStorage(n),()=>budget.Check(origin));
                simpleGlyphs=await ReadRenderingSimpleGlyphs(selected,descriptor,validation,origin,asynchronous).ConfigureAwait(false);
            }
            var data=bytes;int head=Table(0x68656164).Offset,maxp=Table(0x6d617870).Offset;
            var glyf=Table(0x676c7966);var loca=Table(0x6c6f6361);
            int units=U16(head+18),glyphCount=U16(maxp+4),format=U16(head+50);
            if(units<=0||glyphCount<=0||format>1)throw budget.Malformed(origin);
            budget.Storage(256,origin);var definition=new PdfRenderTrueTypeProgram(data,units,glyphCount,glyf.Offset,glyf.Length,loca.Offset,loca.Length,format==1,
                bound.HasValue?source:new(program!.Object,program.Generation));
            budget.Storage(256,origin);PdfRenderFontMetricView? verticalMetrics=null;
            budget.Storage(128,origin);int? outlineRights=null;
            definition=definition with{MetricView=ReadRenderingFontMetricView(definition,false),AcquireVerticalMetrics=AcquireVerticalMetrics,
                AcquireOutlineExportRights=AcquireOutlineExportRights};
            int AcquireOutlineExportRights()
            {
                b.Check();b.Work(16);if(outlineRights is { } cached)return cached;
                // The original font program has already passed Core admission.
                // Reuse this reader's actual sfnt table facts, not PDF flags or
                // a second font parser, and keep this export role lazy.
                (int Offset,int Length) os;
                try{os=Table(0x4f532f32);}
                catch(PdfException error)when(error.Code=="UnsupportedFeature")
                {throw b.Unsupported("FontOutlineExportRights",definition.Source);}
                if(os.Length<10||U16(os.Offset)>5)throw b.Unsupported("FontOutlineExportRights",definition.Source);
                int rights=U16(os.Offset+8);outlineRights=rights;return rights;
            }
            PdfRenderFontMetricView AcquireVerticalMetrics()
            {
                b.Check();if(verticalMetrics is not null)return verticalMetrics;
                var view=ReadRenderingFontMetricView(definition,true);
                if(view.LegacyVerticalProfile)throw b.Unsupported("I47-truetype-vertical-metrics-profile",definition.Source);
                verticalMetrics=view;
                if(view.SyntheticVerticalPhantoms)renderingSink!.FontMetricFallback(definition.Source);
                return view;
            }
            if(renderingFonts.Count==renderingFonts.Capacity){int capacity=(int)Math.Min(System.Array.MaxLength,Math.Max(4L,2L*renderingFonts.Capacity));if(capacity<=renderingFonts.Count)throw b.Limit("MaxAccountedStorageBytes");budget.Storage(96L+8L*capacity,origin);b.Work(capacity);renderingFonts.Capacity=capacity;}
            var result=new RenderingFontResource(selected,definition,data,simpleGlyphs);renderingFonts.Add(result);retained=true;
            if(bound.HasValue)renderingSink!.FontSubstitution(source);
            return result;
            int U16(int at){b.Work(2);if(at<0||at>data.Length-2)throw budget.Malformed(origin);return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at,2));}
            int U32(int at){b.Work(4);if(at<0||at>data.Length-4)throw budget.Malformed(origin);uint value=BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at,4));if(value>int.MaxValue)throw budget.Malformed(origin);return (int)value;}
            (int Offset,int Length) Table(uint tag){int count=U16(4);if(count>(data.Length-12)/16)throw budget.Malformed(origin);
                for(int i=0;i<count;i++){int at=12+16*i;b.Work(1);if((uint)U32(at)!=tag)continue;int offset=U32(at+8),length=U32(at+12);if(offset<0||length<0||offset>data.Length-length)throw budget.Malformed(origin);return(offset,length);}throw b.Unsupported("I47-font-program",source);}
        }
        finally{if(!retained){if(bytes is not null)System.Array.Clear(bytes);if(simpleGlyphs is not null)System.Array.Clear(simpleGlyphs);budget.ReleaseStorage(storage);}}
        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<Value?> Get(Dictionary dictionary,string key){if(!TryGet(dictionary,key,out var value))return null;var result=await Resolve(value).ConfigureAwait(false);return result is Null?null:result;}
    }
    private void RenderingGlyph(RenderingFontResource? font,TextFont selected,int code,int mappedGlyph,double declaredWidth,
        double size,double horizontalScale,double rise,TextMatrix matrix,TextMatrix ctm,int mode,SourceTransparency transparency,long origin)
    {
        if(!RenderingObserving)return;
        var b=renderingBudget!;var source=new PdfRenderSource(Offset:origin);b.Glyphs(1);b.Work(1);
        if(!RenderingLayerVisible(origin))
        {
            if(mode<4)return;
            mode=7; // Hidden text still establishes its persistent clipping path.
        }
        if(mode==3)return;
        if(mode is <0 or >7)throw b.Unsupported("I47-text-rendering-mode",source);
        if(font is null)throw new InvalidOperationException("A visible glyph requires its borrowed font.");
        RequireRenderingPaint(mode is 0 or 2 or 4 or 6,mode is 1 or 2 or 5 or 6,transparency,source);
        int glyph=font.SimpleGlyphs is { } simple?(uint)code<(uint)simple.Length?simple[code]:0:mappedGlyph;
        if(glyph<=0||glyph>=font.Program.GlyphCount)throw b.Unsupported("I47-font-glyph",source);
        double scale=size/font.Program.UnitsPerEm;
        // Text normalizes the complete outline once using its effective pp1.
        var transform=new TextMatrix(scale*horizontalScale,0,0,scale,0,rise).Then(matrix).Then(ctm);
        if(!double.IsFinite(transform.A)||!double.IsFinite(transform.B)||!double.IsFinite(transform.C)||!double.IsFinite(transform.D)
            ||!double.IsFinite(transform.E)||!double.IsFinite(transform.F))throw b.Unsupported("I47-glyph-transform",source);
        renderingSink!.Glyph(font.Program,new((ushort)glyph,new(transform.A,transform.B,transform.C,transform.D,transform.E,transform.F),mode,declaredWidth),source);
    }
}
