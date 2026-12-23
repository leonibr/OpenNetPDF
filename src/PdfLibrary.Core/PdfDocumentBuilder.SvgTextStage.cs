namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class SvgTextStage(PdfDocumentBuilder owner,PatternOperation operation,Action<long> work,Action<long> reserve)
    {
        private FontUse? first,last;
        internal int NewFonts,Commands;
        internal long TextUnits;
        internal ParagraphPaint Paint(SvgNativeTextSource source,GroupRecording group,int mode)
        {
            if(mode is not(0 or 1 or 2))throw new ArgumentOutOfRangeException(nameof(mode));
            RequireCapacity(owner.options.MaxLifetimeTextCodeUnits-owner.lifetimeTextUnits,TextUnits+source.LogicalText.Length,"MaxLifetimeTextCodeUnits",operation.Name);
            long storage=1024L+2L*source.LogicalText.Length+256L*source.Glyphs.Length;
            reserve(storage);work(source.LogicalText.Length+source.Glyphs.Length);
            var logical=new string(source.LogicalText.AsSpan());
            var glyphs=new ParagraphGlyphPaint[source.Glyphs.Length];var matrices=new ParagraphGlyphMatrix[glyphs.Length];var sizes=new decimal[glyphs.Length];
            var uses=new FontUse[glyphs.Length];int count=0;
            for(int i=0;i<glyphs.Length;i++)
            {
                work(32);var g=source.Glyphs.Span[i];
                if(!ReferenceEquals(g.Font.Owner,owner))throw new ArgumentException("Font belongs to a different builder.");
                _=g.Font.Program;
                if(g.Start<0||g.Length<0||g.Length>logical.Length-g.Start||g.GlyphId==0)throw new ArgumentException("Invalid native SVG glyph.");
                PatternNumber(g.Size,nameof(source));PatternNumber(g.A,nameof(source));PatternNumber(g.B,nameof(source));PatternNumber(g.C,nameof(source));PatternNumber(g.D,nameof(source));PatternNumber(g.X,nameof(source));PatternNumber(g.Y,nameof(source));
                if(g.Size<=0)throw new ArgumentOutOfRangeException(nameof(source));
                FontUse? use=null;
                for(var item=owner.usedFonts;item is not null;item=item.Next){work(1);if(item.Shaped&&ReferenceEquals(item.Font,g.Font)){use=item;break;}}
                if(use is null)for(var item=first;item is not null;item=item.Next){work(1);if(ReferenceEquals(item.Font,g.Font)){use=item;break;}}
                if(use is null)
                {
                    RequireCapacity(owner.options.MaxFonts,(long)owner.usedFontCount+owner.copiedFontCount+NewFonts+1,"MaxFonts",operation.Name);
                    reserve(256);use=new(g.Font,owner.usedFontCount+ ++NewFonts){Shaped=true};
                    if(last is null)first=use;else last.Next=use;last=use;
                }
                bool member=false;for(var item=group.Fonts;item is not null;item=item.Next){work(1);if(ReferenceEquals(item.Use,use)){member=true;break;}}
                if(!member){reserve(512);group.Fonts=new PageFont(use,null){Next=group.Fonts};}
                glyphs[i]=new(use,null,g.GlyphId,g.Start,g.Length,g.X,g.Y);matrices[i]=new(g.A,g.B,g.C,g.D);sizes[i]=g.Size;
                bool seen=false;for(int j=0;j<count;j++){work(1);seen|=ReferenceEquals(uses[j],use);}if(!seen)uses[count++]=use;
            }
            // Unused tail entries are not observable; existing encoding walks
            // this array, so retain only actual distinct font uses.
            reserve(64L+8L*count);var selected=new FontUse[count];work(count);Array.Copy(uses,selected,count);
            Commands++;TextUnits+=logical.Length;
            return new(logical,glyphs,selected,1,storage,sizes,matrices,mode,source.SuppressActualText?"":null);
        }
        internal void Publish()
        {
            if(first is not null){if(owner.lastUsedFont is null)owner.usedFonts=first;else owner.lastUsedFont.Next=first;owner.lastUsedFont=last;}
            owner.usedFontCount+=NewFonts;owner.usedFontObjectCount+=6*NewFonts;
            owner.paragraphCommandCount+=Commands;owner.lifetimeTextUnits+=TextUnits;
        }
    }
}
