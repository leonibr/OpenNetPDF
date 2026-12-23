using System.Buffers.Binary;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    internal (int UnitsPerEm,int? XHeight) SvgFontMetrics(PdfFont font,Action<long> work,Action check)
    {
        EnterOperation(access: AuthorizationAccess.Facts);
        try
        {
            ThrowIfDisposed();check();work(16);
            if(!ReferenceEquals(font.Owner,this))throw new ArgumentException("Font belongs to a different builder.",nameof(font));
            var bytes=font.Program;
            if(bytes.Length<12)throw new PdfException("UnsupportedFeature","ImportSvg",featureId:"PDF-070");
            int head=Table(bytes,0x68656164,54,out _),os=Table(bytes,0x4f532f32,2,out int osLength);
            if(head<0)throw new PdfException("UnsupportedFeature","ImportSvg",featureId:"PDF-070");
            work(8);int upm=BinaryPrimitives.ReadUInt16BigEndian(bytes[(head+18)..]);int? height=null;
            if(os>=0&&osLength>=88&&BinaryPrimitives.ReadUInt16BigEndian(bytes[os..])>=2)
            {int declared=BinaryPrimitives.ReadInt16BigEndian(bytes[(os+86)..]);if(declared>0)height=declared;}
            if(height is null)
            {
                ushort gid=font.Unicode is { } unicode?unicode.GlyphForScalar('x',work,check)
                    :font.Metrics is { } metrics&&metrics.Glyphs.Length>88?metrics.Glyphs[88]: (ushort)0;
                int loca=Table(bytes,0x6c6f6361,2,out int locaLength),glyf=Table(bytes,0x676c7966,0,out int glyfLength);
                bool wide=BinaryPrimitives.ReadInt16BigEndian(bytes[(head+50)..])==1;
                int stride=wide?4:2;long entry=(long)gid*stride;
                if(gid!=0&&loca>=0&&glyf>=0&&entry+2L*stride<=locaLength)
                {
                    work(16);long first=wide?BinaryPrimitives.ReadUInt32BigEndian(bytes[(loca+(int)entry)..]):2L*BinaryPrimitives.ReadUInt16BigEndian(bytes[(loca+(int)entry)..]);
                    long last=wide?BinaryPrimitives.ReadUInt32BigEndian(bytes[(loca+(int)entry+stride)..]):2L*BinaryPrimitives.ReadUInt16BigEndian(bytes[(loca+(int)entry+stride)..]);
                    if(first>=0&&last>first&&last<=glyfLength&&last-first>=10)
                    {int top=BinaryPrimitives.ReadInt16BigEndian(bytes[(glyf+(int)first+8)..]);if(top>0)height=top;}
                }
            }
            if(upm<=0)throw new PdfException("UnsupportedFeature","ImportSvg",featureId:"PDF-070");
            return(upm,height);
        }
        finally{ExitOperation();}
        int Table(ReadOnlySpan<byte> bytes,uint signature,int minimum,out int tableLength)
        {
            tableLength=0;work(2);int count=BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]);
            for(int i=0;i<count;i++)
            {
                check();work(16);int at=12+16*i;if(at>bytes.Length-16)break;
                if(BinaryPrimitives.ReadUInt32BigEndian(bytes[at..])!=signature)continue;
                uint offset=BinaryPrimitives.ReadUInt32BigEndian(bytes[(at+8)..]),length=BinaryPrimitives.ReadUInt32BigEndian(bytes[(at+12)..]);
                if(offset>bytes.Length||length>bytes.Length-offset||length<minimum)return -1;
                tableLength=(int)length;return(int)offset;
            }
            return -1;
        }
    }
}
