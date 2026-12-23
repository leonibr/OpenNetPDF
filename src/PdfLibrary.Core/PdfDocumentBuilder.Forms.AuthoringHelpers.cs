using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private AuthoredFormNode BeginAuthoredField(FormAuthoringCandidate c,PdfFormFieldDefinition definition)
    {
        const string parameter="form";
        var operation=c.Operation;string full=c.Text(definition.FullName);
        if(full.Length==0)throw new ArgumentException("A field name is required.",parameter);
        int depth=1;
        for(int i=0;i<full.Length;i++)
        {
            operation.Charge(1);if(char.IsControl(full[i]))throw new ArgumentException("Invalid form field name.",parameter);
            if(full[i]=='.'){if(i==0||i==full.Length-1||full[i-1]=='.')throw new ArgumentException("Invalid form field name.",parameter);depth++;}
        }
        RequireCapacity(options.MaxFormDepth,depth,"MaxFormDepth",operation.Name);
        c.Reserve(128L+2L*full.Length+16L*depth);var names=full.Split('.');
        AuthoredFormNode? parent=null;string prefix="";
        foreach(string partialInput in names)
        {
            operation.Charge(1);string partial=c.Text(partialInput);
            var siblings=parent?.Children??c.Roots;AuthoredFormNode? node=null;
            foreach(var sibling in siblings)
            {operation.Charge(sibling.Partial.Length+partial.Length);if(string.Equals(sibling.Partial,partial,StringComparison.Ordinal)){node=sibling;break;}}
            if(node is null)
            {
                if(c.Nodes.Count>=options.MaxFormFields)throw ContentLimit("MaxFormFields",operation.Name);
                c.TextBytesAdd(2L*(prefix.Length+partial.Length+1));c.Reserve(384L+2L*(prefix.Length+partial.Length+1));
                string path=prefix.Length==0?partial:prefix+"."+partial;
                node=new(partial,path,parent,c.Object());c.Add(c.Nodes,node);c.Add(siblings,node);
            }
            else if(node.Field is not null)throw new ArgumentException("A terminal field cannot be repeated or used as a prefix.",parameter);
            parent=node;prefix=node.Full;
        }
        var terminal=parent!;
        if(terminal.Field is not null||terminal.Children.Count!=0)throw new ArgumentException("A terminal field cannot be repeated or used as a prefix.",parameter);
        return terminal;
    }
    private byte[] BuildAuthoredDefaultAppearance(FormAuthoringCandidate c,PdfFormTextStyle style)
    {
        const string parameter="form";
        var operation=c.Operation;ArgumentNullException.ThrowIfNull(style,parameter);var font=style.Font;
        if(font is null||!ReferenceEquals(font.Owner,this))throw new ArgumentException("A live font from this builder is required.",parameter);
        bool registered=false;foreach(var entry in fonts){operation.Charge(1);if(ReferenceEquals(entry,font)){registered=true;break;}}
        var metrics=font.Metrics;
        if(!registered||metrics is null)throw new ArgumentException("A live font from this builder is required.",parameter);
        if(font.Options.EmbeddingMode!=PdfFontEmbeddingMode.Full||font.Unicode is not null)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        _=font.Program;
        if(metrics.Glyphs.Length!=95||metrics.Widths.Length!=95)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");
        foreach(var glyph in metrics.Glyphs){operation.Charge(1);if(glyph==0)throw new PdfException("UnsupportedFeature",operation.Name,featureId:"PDF-041");}
        if(style.FontSize is <0 or >1000||style.Red is <0 or >1||style.Green is <0 or >1||style.Blue is <0 or >1)throw new ArgumentOutOfRangeException(parameter);
        int fontIndex=-1;for(int i=0;i<c.FontUses.Count;i++){operation.Charge(1);if(!c.FontUses[i].Shaped&&ReferenceEquals(c.FontUses[i].Font,font)){fontIndex=i;break;}}
        if(fontIndex<0)
        {
            FontUse? use=null;for(var existing=usedFonts;existing is not null;existing=existing.Next){operation.Charge(1);if(!existing.Shaped&&ReferenceEquals(existing.Font,font)){use=existing;break;}}
            if(use is null)
            {c.Reserve(256);c.PersistentFontStorage+=256;use=new(font,0);c.Add(c.NewFontUses,use);}
            fontIndex=c.FontUses.Count;c.Add(c.FontUses,use);
            c.Node();c.Reserve(128);var proxy=c.Object(new(CopiedPdfKind.Null));proxy.FormFont=font;c.Add(c.FontReferences,c.Ref(proxy));
        }
        string key=FormFontKey(fontIndex);
        c.Reserve(512);string da=style.Red.ToString(CultureInfo.InvariantCulture)+" "+style.Green.ToString(CultureInfo.InvariantCulture)+" "+style.Blue.ToString(CultureInfo.InvariantCulture)+" rg /"+key+" "+style.FontSize.ToString(CultureInfo.InvariantCulture)+" Tf";
        RequireCapacity(options.MaxFormAppearanceBytes,checked(c.AppearanceBytes+da.Length),"MaxFormAppearanceBytes",operation.Name);c.AppearanceBytes+=da.Length;
        byte[] appearance=c.Ascii(da);
        return appearance;
    }
    private (PdfFormWidgetInfo[] Infos,CopiedPdfObject[] Native) BuildAuthoredWidgets(FormAuthoringCandidate c,AuthoredFormNode terminal,IReadOnlyList<PdfFormWidgetDefinition> widgets,bool allowCaptions=false,bool allowZeroArea=false)
    {
        const string parameter="form";
        var operation=c.Operation;ArgumentNullException.ThrowIfNull(widgets,parameter);
        int widgetCount=widgets.Count;
        if(widgetCount<0)throw new ArgumentException("Invalid widget collection.",parameter);
        RequireCapacity(options.MaxFormWidgets,checked(c.WidgetCount+(long)widgetCount),"MaxFormWidgets",operation.Name);
        var sourceWidgets=c.Array<PdfFormWidgetDefinition>(widgetCount);
        for(int i=0;i<sourceWidgets.Length;i++){operation.Charge(1);sourceWidgets[i]=widgets[i]??throw new ArgumentException("Null widget.",parameter);}
        var infos=c.Array<PdfFormWidgetInfo>(sourceWidgets.Length);var natives=c.Array<CopiedPdfObject>(sourceWidgets.Length);
        for(int i=0;i<sourceWidgets.Length;i++)
        {
            var w=sourceWidgets[i];operation.Charge(1);c.Node();
            if(w.PageIndex<0||w.PageIndex>=pageCount)throw new ArgumentOutOfRangeException(parameter);
            var box=w.Rectangle;
            if(box is null||!double.IsFinite(box.Left)||!double.IsFinite(box.Bottom)||!double.IsFinite(box.Right)||!double.IsFinite(box.Top)||(allowZeroArea?box.Left>box.Right:box.Left>=box.Right)||(allowZeroArea?box.Bottom>box.Top:box.Bottom>=box.Top)||Math.Abs(box.Left)>1_000_000||Math.Abs(box.Bottom)>1_000_000||Math.Abs(box.Right)>1_000_000||Math.Abs(box.Top)>1_000_000)throw new ArgumentOutOfRangeException(parameter);
            if(((uint)w.Flags&~1023u)!=0)throw new ArgumentException("Invalid widget flags.",parameter);
            if(w.Rotation is not (0 or 90 or 180 or 270))throw new ArgumentOutOfRangeException(parameter);
            if(!allowCaptions&&(w.Caption is not null||w.RolloverCaption is not null||w.DownCaption is not null))throw new ArgumentException("Captions apply only to pushbuttons.",parameter);
            var entries=new List<CopiedPdfEntry>();c.Entry(entries,"Type",c.Name("Annot"));c.Entry(entries,"Subtype",c.Name("Widget"));
            var rect=c.Array<CopiedPdfValue>(4);rect[0]=c.Real(box.Left);rect[1]=c.Real(box.Bottom);rect[2]=c.Real(box.Right);rect[3]=c.Real(box.Top);
            c.Entry(entries,"Rect",c.ArrayValue(rect));c.Entry(entries,"F",c.Number((uint)w.Flags));
            string? caption=c.Optional(w.Caption),rollover=c.Optional(w.RolloverCaption),down=c.Optional(w.DownCaption);
            if(w.Rotation!=0||caption is not null||rollover is not null||down is not null)
            {var mk=new List<CopiedPdfEntry>();if(w.Rotation!=0)c.Entry(mk,"R",c.Number(w.Rotation));if(caption is not null)c.Entry(mk,"CA",c.TextValue(caption));if(rollover is not null)c.Entry(mk,"RC",c.TextValue(rollover));if(down is not null)c.Entry(mk,"AC",c.TextValue(down));c.Entry(entries,"MK",c.Dictionary(mk));}
            var widget=c.Object(c.Dictionary(entries));natives[i]=widget;
            var output=new List<CopiedPdfEntry>();foreach(var entry in widget.Value.Entries)c.Add(output,entry);
            c.Entry(output,"Parent",c.Ref(terminal.Native));
            c.Reserve(256);var page=new CopiedPdfObject(0,CopiedPdfStreamKind.None){SaveObject=checked(3+w.PageIndex)};
            c.Entry(output,"P",c.Ref(page));widget.FormOutputValue=c.Dictionary(output);
            c.Add(c.Widgets,(w.PageIndex,c.Ref(widget)));c.WidgetCount++;
            c.Reserve(384);infos[i]=new(w.PageIndex,new(box.Left,box.Bottom,box.Right,box.Top),w.Flags,w.Rotation,null,[],false,false,caption,rollover,down,null,null,null);
        }
        return (infos,natives);
    }
    private void FinishAuthoredField(FormAuthoringCandidate c,AuthoredFormNode terminal,List<CopiedPdfEntry> entries,PdfFormWidgetInfo[] infos,CopiedPdfObject[] natives,Func<int,string,PdfFormFieldInfo> snapshot)
    {
        c.Reserve(640);terminal.Field=new(){Entries=entries,Widgets=infos,NativeWidgets=natives,Snapshot=snapshot};c.Add(c.Terminals,terminal);
    }
}
