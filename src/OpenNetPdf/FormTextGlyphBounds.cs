using System.Buffers.Binary;

namespace OpenNetPdf;

internal readonly record struct FormTextInkBox(decimal Left,decimal Bottom,decimal Right,decimal Top);
internal readonly record struct FormTextGlyphBounds(bool Empty,FormTextInkBox Box);

internal static class FormTextGlyphInk
{
    // Borrow only an admitted I29 static-glyf program. Font ownership, embedding
    // rights, cmap/outline admission and fallback selection remain with I29.
    internal static FormTextGlyphBounds Read(ParagraphShapingFont font,ushort glyph,FormTextLayoutBudget budget,Func<Exception> unsupported)
        => Read(font.Program,font.UnitsPerEm,glyph,64,budget.Work,budget.Reserve,budget.Release,unsupported,budget.Limit);

    internal static FormTextGlyphBounds Read(byte[] data,int expectedUnits,ushort glyph,int maximumDepth,
        Action<long> work,Action<long> reserve,Action<long> release,Func<Exception> unsupported,Func<string,Exception> limit)
    {
        long scratch=checked(512L+128L*maximumDepth);reserve(scratch);
        try{return ReadOwned();}catch(OverflowException){throw unsupported();}finally{release(scratch);}
        FormTextGlyphBounds ReadOwned()
        {
        work(16);
        if(data.Length<12)throw unsupported();int tables=U16(4),head=-1,loca=-1,glyf=-1,maxp=-1;
        int locaLength=0,glyfLength=0;
        if(tables>(data.Length-12)/16)throw unsupported();
        for(int i=0;i<tables;i++)
        {
            work(8);int at=12+16*i;uint tag=U32(at),start=U32(at+8),length=U32(at+12);
            if(start>(uint)data.Length||length>(uint)data.Length-start)throw unsupported();
            if(tag==0x68656164){if(length<54)throw unsupported();head=(int)start;}
            else if(tag==0x6C6F6361){loca=(int)start;locaLength=(int)length;}
            else if(tag==0x676C7966){glyf=(int)start;glyfLength=(int)length;}
            else if(tag==0x6D617870){if(length<6)throw unsupported();maxp=(int)start;}
        }
        if(head<0||loca<0||glyf<0||maxp<0||glyph>=U16(maxp+4))throw unsupported();
        int units=U16(head+18),format=U16(head+50);if(units==0||(expectedUnits!=0&&units!=expectedUnits)||format is not (0 or 1))throw unsupported();
        var result=Glyph(glyph,0);if(result.Empty)return result;
        decimal scale=1000m/units;var box=result.Box;
        return new(false,new(box.Left*scale,box.Bottom*scale,box.Right*scale,box.Top*scale));
        FormTextGlyphBounds Glyph(int gid,int depth)
        {
            work(16);if(depth>=maximumDepth)throw limit("MaxFormDepth");
            if(gid>=U16(maxp+4))throw unsupported();
            int stride=format==0?2:4;if((long)(gid+2)*stride>locaLength)throw unsupported();
            uint startGlyph=format==0?2u*U16(loca+gid*2):U32(loca+gid*4);
            uint endGlyph=format==0?2u*U16(loca+(gid+1)*2):U32(loca+(gid+1)*4);
            if(endGlyph<startGlyph||endGlyph>(uint)glyfLength)throw unsupported();
            if(endGlyph==startGlyph)return new(true,default);
            if(endGlyph-startGlyph<10)throw unsupported();int begin=glyf+(int)startGlyph,end=glyf+(int)endGlyph;
            short contours=S16(begin);if(contours==0)return new(true,default);
            if(contours>0)
            {
                // The admitted simple profile checks these extrema against its
                // actual decoded control points; quadratic ink lies inside them.
                var simple=new FormTextInkBox(S16(begin+2),S16(begin+4),S16(begin+6),S16(begin+8));
                if(simple.Left>simple.Right||simple.Bottom>simple.Top)throw unsupported();return new(false,simple);
            }
            FormTextGlyphBounds merged=new(true,default);int cursor=begin+10;ushort flags;
            do
            {
                work(1);flags=Word();int child=Word();
                if((flags&2)==0||(flags&4)!=0||(flags&0x1800)==0x1800)throw unsupported();
                decimal dx,dy;if((flags&1)!=0){dx=unchecked((short)Word());dy=unchecked((short)Word());}
                else{dx=unchecked((sbyte)Byte());dy=unchecked((sbyte)Byte());}
                decimal a=1,b=0,c=0,d=1;
                if((flags&8)!=0)a=d=F2();else if((flags&64)!=0){a=F2();d=F2();}
                else if((flags&128)!=0){a=F2();b=F2();c=F2();d=F2();}
                var bounds=Glyph(child,depth+1);
                if(!bounds.Empty)
                {
                    if((flags&0x800)==0)Offset(dx,dy);
                    if((flags&0x1000)==0)Offset(a*dx+c*dy,b*dx+d*dy);
                }
                void Offset(decimal tx,decimal ty)
                {
                    var childBox=bounds.Box;Corner(childBox.Left,childBox.Bottom);Corner(childBox.Right,childBox.Bottom);
                    Corner(childBox.Right,childBox.Top);Corner(childBox.Left,childBox.Top);
                    void Corner(decimal x,decimal y)
                    {
                        work(8);decimal px=a*x+c*y+tx,py=b*x+d*y+ty;var prior=merged.Box;
                        merged=merged.Empty?new(false,new(px,py,px,py)):new(false,new(Math.Min(prior.Left,px),Math.Min(prior.Bottom,py),Math.Max(prior.Right,px),Math.Max(prior.Top,py)));
                    }
                }
            }while((flags&32)!=0);
            return merged;
            ushort Word(){if(cursor>end-2)throw unsupported();ushort value=U16(cursor);cursor+=2;return value;}
            byte Byte(){work(1);if(cursor>=end)throw unsupported();return data[cursor++];}
            decimal F2()=>unchecked((short)Word())/16384m;
        }
        }
        ushort U16(int at){work(2);if(at<0||at>data.Length-2)throw unsupported();return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at,2));}
        uint U32(int at){work(4);if(at<0||at>data.Length-4)throw unsupported();return BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at,4));}
        short S16(int at)=>unchecked((short)U16(at));
    }
}
