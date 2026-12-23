using System.Buffers.Binary;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Called only after the existing Core program validator admits these bytes.
    // Optional vertical records are interpreted only for a consumed metric role.
    private PdfRenderFontMetricView ReadRenderingFontMetricView(PdfRenderTrueTypeProgram program,bool consumeVertical)
    {
        var limits=renderingBudget??throw new InvalidOperationException("A font metric view requires guarded render execution.");
        limits.Reserve(512);
        try
        {
        var source=program.Source;var bytes=program.Bytes.Span;limits.Check();limits.Work(96);
        if(bytes.Length<12||program.GlyphCount<=0)throw Invalid();
        int count=U16(4);if(count>(bytes.Length-12)/16)throw Invalid();
        (int Offset,int Length)? head=null,hhea=null,hmtx=null,vhea=null,vmtx=null,os2=null;
        for(int i=0;i<count;i++)
        {
            limits.Work(32);int at=12+16*i;uint tag=U32(at);
            if(tag is not(0x68656164 or 0x68686561 or 0x686d7478 or 0x76686561 or 0x766d7478 or 0x4f532f32))continue;
            uint offset=U32(at+8),length=U32(at+12);
            if(offset>int.MaxValue||length>int.MaxValue||offset>(long)bytes.Length-length)throw Invalid();
            var table=((int)offset,(int)length);
            switch(tag)
            {
                case 0x68656164:Set(ref head,table);break;
                case 0x68686561:Set(ref hhea,table);break;
                case 0x686d7478:Set(ref hmtx,table);break;
                case 0x76686561:Set(ref vhea,table);break;
                case 0x766d7478:Set(ref vmtx,table);break;
                case 0x4f532f32:Set(ref os2,table);break;
            }
        }
        if(head is not {Length:>=54} hd||hhea is not {Length:>=36} hh||hmtx is not { } hm)throw Invalid();
        if(U32(hd.Offset)!=0x00010000||U32(hh.Offset)!=0x00010000||I16(hh.Offset+32)!=0)throw Invalid();
        ushort flags=U16(hd.Offset+16);int horizontal=U16(hh.Offset+34);ValidateRecords(hm,horizontal);
        short ascender=I16(hh.Offset+4),descender=I16(hh.Offset+6);
        int? verticalOffset=null,verticalLength=null,verticalCount=null;
        PdfRenderVerticalMetricOrigin? origin=null;
        if(consumeVertical)
        {
            if(vhea.HasValue!=vmtx.HasValue)throw Invalid();
            if(vhea is { } vh&&vmtx is { } vm)
            {
                if(vh.Length<36)throw Invalid();
                uint version=U32(vh.Offset);
                if(version is not(0x00010000 or 0x00011000))throw limits.Unsupported("I47-truetype-vertical-metrics-profile",source);
                if(I16(vh.Offset+32)!=0)throw Invalid();
                int metrics=U16(vh.Offset+34);ValidateRecords(vm,metrics);
                verticalOffset=vm.Offset;verticalLength=vm.Length;verticalCount=metrics;origin=PdfRenderVerticalMetricOrigin.Vmtx;
            }
            else
            {
                origin=PdfRenderVerticalMetricOrigin.Hhea;
                if(os2 is { } os)
                {
                    if(os.Length<72)throw Invalid();
                    int version=U16(os.Offset);
                    if(version>5)throw limits.Unsupported("I47-truetype-vertical-metrics-profile",source);
                    ascender=I16(os.Offset+68);descender=I16(os.Offset+70);origin=PdfRenderVerticalMetricOrigin.Os2Typographic;
                }
                if((int)ascender-descender<0)throw limits.Unsupported("I47-truetype-vertical-metrics-profile",source);
            }
        }
        // Header/view storage is retained with its borrowed program. No per-glyph
        // phantom cache or duplicate font bytes are allocated here.
        limits.Reserve(192);limits.Work(32);
        return new(hm.Offset,hm.Length,horizontal,verticalOffset,verticalLength,verticalCount,
            ascender,descender,origin,flags,consumeVertical);

        PdfException Invalid()=>new("MalformedInput",budget.OperationName,featureId:"PDF-040",sourceOffset:source.Offset);
        void ValidateRecords((int Offset,int Length) table,int metrics)
        {limits.Work(8);if(metrics<1||metrics>program.GlyphCount||table.Length<4L*metrics+2L*(program.GlyphCount-metrics))throw Invalid();}
        void Set(ref (int Offset,int Length)? target,(int Offset,int Length) table)
        {if(target.HasValue)throw Invalid();target=table;}
        ushort U16(int at)
        {if(at<0||at>program.Bytes.Length-2)throw Invalid();return BinaryPrimitives.ReadUInt16BigEndian(program.Bytes.Span.Slice(at,2));}
        short I16(int at)
        {if(at<0||at>program.Bytes.Length-2)throw Invalid();return BinaryPrimitives.ReadInt16BigEndian(program.Bytes.Span.Slice(at,2));}
        uint U32(int at)
        {if(at<0||at>program.Bytes.Length-4)throw Invalid();return BinaryPrimitives.ReadUInt32BigEndian(program.Bytes.Span.Slice(at,4));}
        }
        finally { limits.Release(512); }
    }
}
