using System.Buffers.Binary;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // The optional outline engine runs while the immutable builder font is
    // guarded. Only its owned contour result escapes, never the program view.
    internal PdfRenderGlyphOutline SvgGlyphOutline(PdfFont font,ushort glyph,IPdfRenderBudget budget,
        Func<PdfRenderTrueTypeProgram,ushort,IPdfRenderBudget,PdfRenderGlyphOutline> read)
    {
        long metricStorage=0;
        EnterOperation(access: AuthorizationAccess.Facts);
        try
        {
            ThrowIfDisposed();budget.Check();budget.Work(32);
            if(!ReferenceEquals(font.Owner,this))throw new ArgumentException("Font belongs to a different builder.");
            var head=Table(0x68656164,54)!.Value;var maxp=Table(0x6d617870,6)!.Value;
            var loca=Table(0x6c6f6361,2)!.Value;var glyf=Table(0x676c7966,0)!.Value;
            budget.Reserve(512);
            try
            {
                var program=new PdfRenderTrueTypeProgram(font.ProgramBytes,U16(head.Offset+18),U16(maxp.Offset+4),
                    glyf.Offset,glyf.Length,loca.Offset,loca.Length,I16(head.Offset+50)==1)
                    {MetricView=Metrics(false),AcquireVerticalMetrics=()=>Metrics(true)};
                return read(program,glyph,budget);
            }
            finally{budget.Release(512+metricStorage);}
        }
        finally{ExitOperation();}

        PdfRenderFontMetricView Metrics(bool vertical)
        {
            var head=Table(0x68656164,54)!.Value;var hh=Table(0x68686561,36)!.Value;var hm=Table(0x686d7478,4)!.Value;
            int count=U16(hh.Offset+34),glyphs=U16(Table(0x6d617870,6)!.Value.Offset+4);Records(hm,count,glyphs);
            if(U32(head.Offset)!=0x00010000||U32(hh.Offset)!=0x00010000||I16(hh.Offset+32)!=0)throw Invalid();
            short ascent=I16(hh.Offset+4),descent=I16(hh.Offset+6);int? vo=null,vl=null,vc=null;PdfRenderVerticalMetricOrigin? origin=null;
            if(vertical)
            {
                var vh=Table(0x76686561,0,false);var vm=Table(0x766d7478,0,false);
                if(vh.HasValue!=vm.HasValue)throw Invalid();
                if(vh is { } vhea&&vm is { } vmtx)
                {
                    if(vhea.Length<36)throw Invalid();uint version=U32(vhea.Offset);
                    if(version is not(0x00010000 or 0x00011000)||I16(vhea.Offset+32)!=0)throw budget.Unsupported("SvgTextVerticalMetricProfile");
                    int n=U16(vhea.Offset+34);Records(vmtx,n,glyphs);vo=vmtx.Offset;vl=vmtx.Length;vc=n;origin=PdfRenderVerticalMetricOrigin.Vmtx;
                }
                else
                {
                    origin=PdfRenderVerticalMetricOrigin.Hhea;var os=Table(0x4f532f32,0,false);
                    if(os is { } value)
                    {
                        if(value.Length<72)throw Invalid();if(U16(value.Offset)>5)throw budget.Unsupported("SvgTextVerticalMetricProfile");
                        ascent=I16(value.Offset+68);descent=I16(value.Offset+70);origin=PdfRenderVerticalMetricOrigin.Os2Typographic;
                    }
                    if((int)ascent-descent<0)throw budget.Unsupported("SvgTextVerticalMetricProfile");
                }
            }
            budget.Reserve(192);metricStorage+=192;return new(hm.Offset,hm.Length,count,vo,vl,vc,ascent,descent,origin,U16(head.Offset+16),vertical);
        }
        void Records((int Offset,int Length) table,int n,int glyphs)
        {budget.Work(8);if(n<1||n>glyphs||table.Length<4L*n+2L*(glyphs-n))throw Invalid();}
        (int Offset,int Length)? Table(uint signature,int minimum,bool required=true)
        {
            int n=U16(4);for(int i=0;i<n;i++)
            {
                budget.Work(16);int at=12+16*i;if(U32(at)!=signature)continue;
                uint start=U32(at+8),length=U32(at+12);
                if(start>font.Length||length>font.Length-start||length<minimum)throw Invalid();return((int)start,(int)length);
            }
            if(required)throw Invalid();return null;
        }
        PdfException Invalid()=>new("MalformedInput","ImportSvgText",featureId:"PDF-013");
        ushort U16(int at){budget.Work(2);return BinaryPrimitives.ReadUInt16BigEndian(font.Program[at..]);}
        short I16(int at){budget.Work(2);return BinaryPrimitives.ReadInt16BigEndian(font.Program[at..]);}
        uint U32(int at){budget.Work(4);return BinaryPrimitives.ReadUInt32BigEndian(font.Program[at..]);}
    }
}
