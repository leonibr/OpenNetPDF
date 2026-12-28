namespace OpenNetPdf;

// A*x+B*y<=C, in the inner-box frame. The owner supplies a conservative
// preimage of every native clip, including its serialization uncertainty.
internal readonly record struct FormTextClipPlane(decimal A,decimal B,decimal C);

internal static partial class FormTextLayout
{
    private sealed partial class Engine
    {
        private const decimal AutoMargin=0.000002m;
        private readonly record struct AutoGlyph(decimal AnchorX,decimal AnchorY,decimal SlopeX,decimal SlopeY,FormTextGlyphBounds Ink);

        private FormTextLayoutResult AutoSize()
        {
            // Only this frozen nonwrapping plan has a proven downward-closed
            // predicate. Fixed-size layout retains the full wrapping profiles.
            if(multiline||explicitFontSpans||styles.Length>1||
                styles.Length==1&&(styles[0].Profile==ParagraphShapingProfile.Arabic||styles[0].FallbackIndices is {Length:>0})||
                additionalInkFit is not null&&autoSizeClipPlanes is null)throw unsupported();
            ends[0]=text.Length;
            ParagraphShapingResult? shaped=Compose(text.Length==0?0:1);
            long resultStorage=0;
            try
            {
                if(shaped.Lines.Length!=1)throw unsupported();
                Metrics(shaped,0,out decimal ascent,out decimal descent);
                var line=shaped.Lines[0];
                if(ascent<descent||line.Advance<0)throw unsupported();
                var glyphs=Allocate<AutoGlyph>(shaped.Glyphs.Length);
                int extra=autoSizeClipPlanes?.Length??0;
                var planes=Allocate<FormTextClipPlane>(checked(extra+4));
                planes[0]=new(-1,0,0);planes[1]=new(1,0,width);planes[2]=new(0,-1,0);planes[3]=new(0,1,height);
                for(int i=0;i<extra;i++){budget.Work(1);planes[i+4]=autoSizeClipPlanes![i];}
                decimal anchorX=quadding==PdfFormQuadding.Left?AutoMargin:quadding==PdfFormQuadding.Right?width-AutoMargin:width/2;
                decimal slopeX=quadding==PdfFormQuadding.Center?-line.Advance/2000m:quadding==PdfFormQuadding.Right?-line.Advance/1000m:0;
                decimal slopeY=-(ascent+descent)/2000m,cell=comb?width/maximum!.Value:0,pen=0;
                if(comb)
                {
                    if(shaped.Glyphs.Length!=scalars.Length)throw unsupported();
                    foreach(byte level in shaped.ResolvedLevels){budget.Work(1);if(level!=0)throw unsupported();}
                }
                for(int i=0;i<glyphs.Length;i++)
                {
                    budget.Work(1);var glyph=shaped.Glyphs[i];
                    if(comb&&(glyph.Level!=0||glyph.Utf16Start!=starts[i]||glyph.Utf16Length!=starts[i+1]-starts[i]||glyph.YAdvance!=0||glyph.XAdvance<0))throw unsupported();
                    decimal ax=comb?(i+0.5m)*cell:anchorX;
                    decimal sx=comb?(glyph.X-pen-glyph.XAdvance/2)/1000m:slopeX+glyph.X/1000m;
                    var ink=FormTextGlyphInk.Read(fonts[glyph.FontIndex],glyph.GlyphId,budget,unsupported);
                    glyphs[i]=new(ax,height/2,sx,slopeY+glyph.Y/1000m,ink);pen+=glyph.XAdvance;
                    if(ink.Empty)continue;
                    foreach(var plane in planes)
                    {
                        budget.Work(1);
                        // At zero size the anchor must already be strictly
                        // within the conservative clip. Each remaining test is
                        // a linear upper bound and therefore downward closed.
                        if(plane.A*ax+plane.B*height/2>plane.C-PlaneMargin(plane))throw unsupported();
                    }
                }
                int low=64,high=(int)decimal.Floor(Math.Min(1000m,height)*64),best=0;
                for(int trial=0;low<=high&&trial<16;trial++)
                {
                    budget.Work(1);int mid=low+(high-low)/2;
                    if(AutoFits(mid/64m,shaped,glyphs,planes,ascent,descent,cell)){best=mid;low=mid+1;}else high=mid-1;
                }
                if(low<=high||best==0)throw unsupported();
                decimal size=best/64m;
                // A final independently funded emission-coordinate confirmation
                // is required. A discrepancy refuses; it cannot pick a lower
                // sampled candidate or silently change the fixed plan.
                long needed=checked(256+Bytes<FormTextLinePlacement>(1)+Bytes<FormTextGlyphPlacement>(glyphs.Length));
                budget.Reserve(needed);resultStorage=needed;budget.Work(glyphs.Length+1);
                var placements=new FormTextGlyphPlacement[glyphs.Length];
                var lines=new FormTextLinePlacement[]{new(line.Utf16Start,line.Utf16Length,Round(anchorX+slopeX*size),Round(height/2+slopeY*size),line.Advance*size/1000m)};
                for(int i=0;i<glyphs.Length;i++)
                {
                    budget.Work(1);var glyph=glyphs[i];decimal x=Round(glyph.AnchorX+glyph.SlopeX*size),y=Round(glyph.AnchorY+glyph.SlopeY*size);
                    placements[i]=new(i,0,x,y);if(glyph.Ink.Empty)continue;
                    var box=new FormTextInkBox(x+glyph.Ink.Box.Left*size/1000m,y+glyph.Ink.Box.Bottom*size/1000m,x+glyph.Ink.Box.Right*size/1000m,y+glyph.Ink.Box.Top*size/1000m);
                    foreach(var plane in planes){budget.Work(1);if(BoxMaximum(plane,box)>plane.C)throw unsupported();}
                    if(additionalInkFit is not null&&!additionalInkFit(box))throw unsupported();
                }
                var result=new FormTextLayoutResult(shaped,lines,placements,size,budget,resultStorage);
                shaped=null;resultStorage=0;return result;
            }
            finally{try{shaped?.Dispose();}finally{if(resultStorage!=0)budget.Release(resultStorage);}}
        }

        private bool AutoFits(decimal size,ParagraphShapingResult shaped,AutoGlyph[] glyphs,FormTextClipPlane[] planes,decimal ascent,decimal descent,decimal cell)
        {
            budget.Work(1);
            if((ascent-descent)*size/1000m>height-2*AutoMargin||!comb&&shaped.Lines[0].Advance*size/1000m>width-2*AutoMargin)return false;
            for(int i=0;i<glyphs.Length;i++)
            {
                budget.Work(1);var glyph=glyphs[i];
                if(comb&&shaped.Glyphs[i].XAdvance*size/1000m>cell-2*AutoMargin)return false;
                if(glyph.Ink.Empty)continue;
                foreach(var plane in planes)
                {
                    budget.Work(1);
                    decimal anchor=plane.A*glyph.AnchorX+plane.B*glyph.AnchorY;
                    decimal slope=plane.A*glyph.SlopeX+plane.B*glyph.SlopeY+BoxMaximum(plane,glyph.Ink.Box)/1000m;
                    if(anchor+size*slope>plane.C-PlaneMargin(plane))return false;
                }
            }
            return true;
        }
        private static decimal PlaneMargin(FormTextClipPlane plane)=>AutoMargin*(Math.Abs(plane.A)+Math.Abs(plane.B));
        private static decimal BoxMaximum(FormTextClipPlane plane,FormTextInkBox box)=>
            Math.Max(plane.A*box.Left,plane.A*box.Right)+Math.Max(plane.B*box.Bottom,plane.B*box.Top);
    }
}
