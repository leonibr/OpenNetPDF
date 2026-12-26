using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class AnnotationStampResources
    {
        private readonly PdfDocumentBuilder owner;
        private readonly AnnotationCandidate candidate;
        internal readonly CopiedPdfValue Resources;
        internal readonly ParagraphPaint? Paint;
        internal readonly AnnotationStampTextPlan? TextPlan;
        internal readonly AnnotationStampImagePlan? ImagePlacement;
        internal readonly FontUse[] Uses,PendingFonts;
        internal readonly ImageUse? Image,PendingImage;
        internal readonly int TextUnits;
        private readonly PdfAnnotationColor color;
        internal AnnotationStampResources(PdfDocumentBuilder owner,AnnotationCandidate c,CopiedPdfValue resources,
            PdfAnnotationColor color,AnnotationStampTextPlan? textPlan,ParagraphPaint? paint,FontUse[] uses,FontUse[] pending,
            ImageUse? image,ImageUse? pendingImage,AnnotationStampImagePlan? placement)
        {
            this.owner=owner;candidate=c;Resources=resources;this.color=color;TextPlan=textPlan;Paint=paint;Uses=uses;PendingFonts=pending;
            Image=image;PendingImage=pendingImage;ImagePlacement=placement;TextUnits=textPlan?.LogicalText.Length??0;
        }
        internal void Write(Action<string> emit)
        {
            void Output(string s){candidate.Work(s.Length);emit(s);}
            Output("q\n");
            if(Paint is { } paint)
            {
                for(int i=0;i<color.Components.Count;i++)
                {candidate.Work();if(i!=0)Output(" ");Number(color.Components[i]);}
                Output(color.Components.Count switch{1=>" g\n",3=>" rg\n",4=>" k\n",_=>throw new InvalidOperationException()});
                foreach(string fragment in owner.ParagraphCommandFragments(paint,candidate.Work,true))Output(fragment);
            }
            else if(ImagePlacement is { } placement)
            {
                Output(N(placement.Width)+" 0 0 "+N(placement.Height)+" "+N(placement.X)+" "+N(placement.Y)+" cm\n/ASTI0 Do\n");
            }
            Output("Q\n");
            void Number(double value)
            {Span<char> buffer=stackalloc char[350];int length=NavigationNumberData.Format(value,buffer,candidate.Work);Output(new string(buffer[..length]));}
            string N(decimal value){candidate.Work(64);return value.ToString("0.######",CultureInfo.InvariantCulture);}
        }
        internal void Finish(CopiedPdfObject ap)
        {
            if(Paint is not { } paint)
            {
                // An empty-color/empty-glyph text AP still owns its validated
                // private plan; it does not advertise a nonexistent CID recipe.
                if(TextPlan is not null)ap.FormParagraphRecipe=TextPlan;
                return;
            }
            var bytes=ap.Stream??throw new InvalidOperationException("A stamp appearance has no program.");
            var offsets=candidate.Array<int>(paint.Glyphs.Length,sizeof(int));int found=0;
            for(int at=0;at<=bytes.Length-9;at++)
            {
                candidate.Work();if(bytes[at]!='<')continue;candidate.Work(9);
                if(!bytes.AsSpan(at,9).SequenceEqual("<0001> Tj"u8))continue;
                if(found==offsets.Length)throw new InvalidOperationException("Stamp glyph template differs.");
                offsets[found++]=at+1;
            }
            if(found!=offsets.Length)throw new InvalidOperationException("Stamp glyph template differs.");
            candidate.Reserve(384);ap.FormParagraphRecipe=new FormParagraphAppearance(paint,offsets);
        }
        // Called only after final retained-union/encoder/quota preflight and
        // outer Commit. Every loop is paid before publication by the owner.
        internal void Publish()
        {
            foreach(var use in PendingFonts)
            {if(owner.lastUsedFont is null)owner.usedFonts=use;else owner.lastUsedFont.Next=use;owner.lastUsedFont=use;}
            foreach(var use in Uses)
                if(use.Id<=0){use.Id=++owner.usedFontCount;owner.usedFontObjectCount+=FontObjectCount(use.Font);}
            if(PendingImage is { } pending)
            {if(owner.lastUsedImage is null)owner.usedImages=pending;else owner.lastUsedImage.Next=pending;owner.lastUsedImage=pending;}
            if(Image is {Id:<=0} image){image.Id=++owner.usedImageCount;owner.usedImageObjectCount+=image.Image.ObjectCount;}
            owner.lifetimeTextUnits+=TextUnits;
            owner.transparencyPageDeclared=true;
        }
    }

    private AnnotationStampResources PrepareAnnotationStamp(AnnotationCandidate c,Page page,PdfStampAnnotationDefinition input,
        PdfAnnotationColor color,List<CopiedPdfObject> objects)
    {
        if(!Enum.IsDefined(input.StampName))throw new ArgumentException("An admitted stamp name is required.","annotation");
        c.Reserve(1536);
        if(input.Content is PdfAnnotationStampImage imageContent)
        {
            var image=imageContent.Image;c.Work(images.Length);
            if(!ReferenceEquals(image.Owner,this)||!images.Contains(image))throw new ArgumentException("A registered image from this builder is required.","annotation");
            _=image.Payload;
            for(var binding=authoredStructure?.FirstObject;binding is not null;binding=binding.Next)
            {c.Work();if(ReferenceEquals(binding.Target,image))throw StructureBoundary(c.Operation.Name,"I46-object-rendering-domain");}
            var placement=AnnotationStampLayout.Image(input.Rectangle,image.PixelWidth,image.PixelHeight,c.Work,c.Unsupported);c.Point(4);
            ImageUse? existing=null;for(var use=usedImages;use is not null;use=use.Next){c.Work();if(ReferenceEquals(use.Image,image)){existing=use;break;}}
            ImageUse? pending=null;if(existing is null){c.Reserve(256);existing=pending=new ImageUse(image,0);}
            var proxy=Object();proxy.ContentEditImage=image;proxy.Value=c.Dict([]);
            var resources=Dictionary(("XObject",Dictionary(("ASTI0",c.Ref(proxy)))));
            return new(this,c,resources,color,null,null,[],[],existing,pending,placement);
        }
        if(input.Content is not PdfAnnotationStampText textContent)throw new ArgumentException("An admitted stamp content variant is required.","annotation");
        var cache=new List<(PdfFont Font,UnicodeTrueTypeValidationResult Facts,bool Owned)>();c.Reserve(128);
        AnnotationStampTextPlan layout;
        try
        {
            layout=AnnotationStampLayout.Text(this,textContent,input.Rectangle,c.Reserve,c.Work,c.Point,c.Text,Ink);
        }
        finally
        {foreach(var entry in cache)if(entry.Owned)entry.Facts.Dispose();cache.Clear();}
        RequireCapacity(options.MaxTextCodeUnitsPerRun,layout.LogicalText.Length,"MaxTextCodeUnitsPerRun",c.Operation.Name);
        RequireCapacity(options.MaxLifetimeTextCodeUnits-lifetimeTextUnits,layout.LogicalText.Length,"MaxLifetimeTextCodeUnits",c.Operation.Name);
        if(color.Components.Count==0||layout.Glyphs.Length==0)
            return new(this,c,c.Dict([]),color,layout,null,[],[],null,null,null);

        var selected=new List<FontUse>();var pendingFonts=new List<FontUse>();var references=new List<CopiedPdfEntry>();var keys=new List<string>();c.Reserve(256);
        var glyphs=c.Array<ParagraphGlyphPaint>(layout.Glyphs.Length,80);
        for(int i=0;i<glyphs.Length;i++)
        {
            c.Work();var glyph=layout.Glyphs[i];int index=0;
            while(index<selected.Count&&!ReferenceEquals(selected[index].Font,glyph.Font)){c.Work();index++;}
            if(index==selected.Count)
            {
                FontUse? use=null;for(var prior=usedFonts;prior is not null;prior=prior.Next)
                {c.Work();if(prior.Shaped&&ReferenceEquals(prior.Font,glyph.Font)){use=prior;break;}}
                if(use is null){c.Reserve(256);use=new FontUse(glyph.Font,0){Shaped=true};Add(pendingFonts,use,IntPtr.Size);}
                Add(selected,use,IntPtr.Size);Add(keys,Key(index),IntPtr.Size);var proxy=Object();proxy.FormFont=glyph.Font;proxy.FormFontShaped=true;proxy.Value=c.Dict([]);
                Add(references,c.Entry(keys[index],c.Ref(proxy)),24);
            }
            glyphs[i]=new(selected[index],keys[index],glyph.GlyphId,glyph.Utf16Start,glyph.Utf16Length,glyph.X,glyph.Y);
        }
        var uses=Copy(selected,IntPtr.Size);var pendingUses=Copy(pendingFonts,IntPtr.Size);var fontEntries=Copy(references,24);
        c.Reserve(512);var paint=new ParagraphPaint(layout.LogicalText,glyphs,uses,layout.FontSize,512L+ImportArrayStorage(glyphs.Length,80));
        return new(this,c,Dictionary(("Font",c.Dict(fontEntries))),color,layout,paint,uses,pendingUses,null,null,null);

        FormTextGlyphBounds Ink(PdfFont font,ushort glyph)
        {
            c.Work();if(!ReferenceEquals(font.Owner,this))throw new ArgumentException("Paragraph fonts must belong to this builder.","annotation");
            UnicodeTrueTypeValidationResult? facts=null;
            foreach(var entry in cache){c.Work();if(ReferenceEquals(entry.Font,font)){facts=entry.Facts;break;}}
            if(facts is null)
            {
                bool owned=font.Unicode is null;
                facts=font.Unicode??UnicodeTrueTypeValidation.Validate(font.ProgramBytes,font.Length,font.Options,c.Operation.Name,c.Work,c.Reserve,c.Release,c.Operation.Check);
                try{Add(cache,(font,facts,owned),32);}catch{if(owned)facts.Dispose();throw;}
            }
            return FormTextGlyphInk.Read(font.ProgramBytes,facts.Facts.UnitsPerEm,glyph,64,c.Work,c.Reserve,c.Release,c.Unsupported,name=>ContentLimit(name,c.Operation.Name));
        }
        CopiedPdfObject Object()
        {
            c.Node();c.Reserve(256);
            if(objects.Count==objects.Capacity){int capacity=checked(Math.Max(4,objects.Capacity*2));c.Reserve(ImportArrayStorage(capacity,IntPtr.Size));c.Work(capacity);objects.Capacity=capacity;}
            var obj=new CopiedPdfObject(objects.Count,CopiedPdfStreamKind.None);objects.Add(obj);return obj;
        }
        CopiedPdfValue Dictionary(params (string Key,CopiedPdfValue Value)[] pairs)
        {
            c.Reserve(ImportArrayStorage(pairs.Length,24));var entries=c.Array<CopiedPdfEntry>(pairs.Length,24);
            for(int i=0;i<entries.Length;i++){c.Work();entries[i]=c.Entry(pairs[i].Key,pairs[i].Value);}return c.Dict(entries);
        }
        void Add<T>(List<T> list,T value,int size)
        {
            if(list.Count==list.Capacity){int capacity=checked(Math.Max(4,list.Capacity*2));c.Reserve(ImportArrayStorage(capacity,size));c.Work(capacity);list.Capacity=capacity;}
            list.Add(value);
        }
        T[] Copy<T>(List<T> list,int size)
        {var result=c.Array<T>(list.Count,size);for(int i=0;i<result.Length;i++){c.Work();result[i]=list[i];}return result;}
        string Key(int index){c.Work(64);c.Reserve(96);return "ASTF"+index.ToString(CultureInfo.InvariantCulture);}
    }
}
