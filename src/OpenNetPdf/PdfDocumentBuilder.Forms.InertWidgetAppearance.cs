using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private CopiedPdfValue BuildFormPushButtonAppearances(FormAppearanceCandidate c,OwnedFormWidget binding,bool replace,
        Func<string,CopiedPdfObject?,CopiedPdfObject> generate,Action<CopiedPdfObject> add)
    {
        var ap=FormEntry(binding.Native.Value,"AP");if(ap is not null)ap=FormAppearanceResolve(c,ap);
        if(ap?.Kind==CopiedPdfKind.Null)ap=null;
        if(ap is not null&&ap.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
        if(!replace&&FormEntry(binding.Native.Value,"MK") is { } mk)
        {
            foreach(string key in new[]{"I","RI","IX"})
            {c.Node();if(FormAppearanceEntry(c,mk,key) is { } value&&FormAppearanceResolve(c,value).Kind!=CopiedPdfKind.Null)throw c.Unsupported();}
            if(ap is null)foreach(var entry in FormAppearanceResolve(c,mk).Entries)
            {
                c.Node();if(!entry.Name.AsSpan().SequenceEqual("R"u8)&&!entry.Name.AsSpan().SequenceEqual("CA"u8)&&!entry.Name.AsSpan().SequenceEqual("RC"u8)&&!entry.Name.AsSpan().SequenceEqual("AC"u8)
                    &&FormAppearanceResolve(c,entry.Value).Kind!=CopiedPdfKind.Null)throw c.Unsupported();
            }
        }
        bool rollover=binding.Info.RolloverCaption is not null,down=binding.Info.DownCaption is not null;
        if(ap is not null)foreach(var entry in ap.Entries)
        {
            c.Node();if(entry.Name.AsSpan().SequenceEqual("R"u8))rollover=true;
            else if(entry.Name.AsSpan().SequenceEqual("D"u8))down=true;
            else if(!entry.Name.AsSpan().SequenceEqual("N"u8))throw c.Malformed();
        }
        var entries=c.Array<CopiedPdfEntry>(1+(rollover?1:0)+(down?1:0),24);int at=0;
        entries[at++]=c.Entry("N",Appearance("N",binding.Info.Caption??""));
        if(rollover)entries[at++]=c.Entry("R",Appearance("R",binding.Info.RolloverCaption??binding.Info.Caption??""));
        if(down)entries[at++]=c.Entry("D",Appearance("D",binding.Info.DownCaption??binding.Info.Caption??""));
        return c.Dictionary(entries);

        CopiedPdfValue Appearance(string state,string caption)
        {
            c.Node();var original=ap is null?null:FormEntry(ap,state);CopiedPdfObject? target=null;
            if(original is not null&&FormAppearanceResolve(c,original).Kind!=CopiedPdfKind.Null)
            {
                if(original.Kind!=CopiedPdfKind.Reference||original.Target is not {Stream:not null} stream)throw c.Malformed();target=stream;
                // Push caption/icon art is not a generic Tx text field. Only a
                // retained canonical design can regenerate implicitly.
                if(!replace&&!stream.FormAppearanceCanonical)throw c.Unsupported();
            }
            var planned=generate(caption,replace?null:target);planned.FormAppearanceCurrent=true;
            planned.FormAppearanceCanonical=replace||target is null||target.FormAppearanceCanonical;add(planned);
            c.Reserve(128);return new(CopiedPdfKind.Reference,target:planned);
        }
    }

    private CopiedPdfValue BuildFormUnsignedSignatureAppearances(FormAppearanceCandidate c,OwnedFormWidget binding,bool replace,
        Func<CopiedPdfObject,bool> knownCanonical,Action<CopiedPdfObject> add)
    {
        var ap=FormEntry(binding.Native.Value,"AP");if(ap is not null)ap=FormAppearanceResolve(c,ap);
        if(ap?.Kind==CopiedPdfKind.Null)ap=null;
        if(ap is not null&&ap.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
        if(!replace&&ap is null)
        {
            if(FormEntry(binding.Native.Value,"BS") is not null||FormEntry(binding.Native.Value,"Border") is not null)throw c.Unsupported();
            if(FormEntry(binding.Native.Value,"MK") is { } mk)foreach(var entry in FormAppearanceResolve(c,mk).Entries)
            {c.Node();if(!entry.Name.AsSpan().SequenceEqual("R"u8)&&FormAppearanceResolve(c,entry.Value).Kind!=CopiedPdfKind.Null)throw c.Unsupported();}
        }
        int count=1;if(ap is not null)foreach(var entry in ap.Entries)
        {c.Node();if(entry.Name.AsSpan().SequenceEqual("R"u8)||entry.Name.AsSpan().SequenceEqual("D"u8))count++;else if(!entry.Name.AsSpan().SequenceEqual("N"u8))throw c.Malformed();}
        var entries=c.Array<CopiedPdfEntry>(count,24);int at=0;entries[at++]=c.Entry("N",Appearance(ap is null?null:FormEntry(ap,"N")));
        if(ap is not null)foreach(var entry in ap.Entries)
            if(entry.Name.AsSpan().SequenceEqual("R"u8)||entry.Name.AsSpan().SequenceEqual("D"u8))entries[at++]=new(entry.Name,Appearance(entry.Value));
        return c.Dictionary(entries);

        CopiedPdfValue Appearance(CopiedPdfValue? original)
        {
            c.Node();
            if(original is not null&&FormAppearanceResolve(c,original).Kind!=CopiedPdfKind.Null)
            {
                if(original.Kind!=CopiedPdfKind.Reference||original.Target is not {Stream:not null} target)throw c.Malformed();
                if(!replace&&!knownCanonical(target))throw c.Unsupported();
            }
            var widget=binding.Info;double rawWidth=widget.Rectangle.Right-widget.Rectangle.Left,rawHeight=widget.Rectangle.Top-widget.Rectangle.Bottom;
            if(!double.IsFinite(rawWidth)||!double.IsFinite(rawHeight)||rawWidth<0||rawHeight<0)throw c.Malformed();
            bool zero=rawWidth==0||rawHeight==0;
            if(zero&&(widget.Flags&(PdfFormWidgetFlags.Invisible|PdfFormWidgetFlags.Hidden|PdfFormWidgetFlags.NoView))==0)throw c.Unsupported();
            decimal width=zero?1:FormAppearanceDimension(rawWidth,c),height=zero?1:FormAppearanceDimension(rawHeight,c);
            if(!zero&&(width<.000004m||height<.000004m))throw c.Unsupported();
            byte[] program=zero?c.Array<byte>(0,1):FormAppearanceProgram(c,Program);
            var resources=c.Dictionary(c.Array<CopiedPdfEntry>(0,24));var dictionary=FormPlainAppearanceDictionary(c,null,resources,width,height,program.Length);
            c.Reserve(256);c.Node();var result=new CopiedPdfObject(-1,CopiedPdfStreamKind.Appearance){Value=dictionary,Stream=program,
                FormAppearanceCurrent=true,FormAppearanceCanonical=true,FormAppearanceStorage=checked(256+ImportArrayStorage(program.Length,1))};
            add(result);c.Reserve(128);return new(CopiedPdfKind.Reference,target:result);
            IEnumerable<string> Program()
            {
                decimal inset=Math.Min(.5m,Math.Min(width,height)/4),stroke=inset;
                yield return "q\n0 0 "+F(width)+" "+F(height)+" re W n\n1 1 1 rg\n0 0 "+F(width)+" "+F(height)+" re f\n0 0 0 RG\n"+
                    F(stroke)+" w\n"+F(inset)+" "+F(inset)+" "+F(width-2*inset)+" "+F(height-2*inset)+" re S\nQ\n";
            }
            string F(decimal value){c.Work(64);return SerializedMetric(value).ToString("0.######",CultureInfo.InvariantCulture);}
        }
    }
}
