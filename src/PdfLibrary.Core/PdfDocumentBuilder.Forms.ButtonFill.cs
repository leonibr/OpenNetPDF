using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record FormButtonStatePlan(string? Value,string[] AppearanceStates);

    // The outer transaction owns publication, V removal/materialization and every
    // public snapshot. This plan never changes native values or caller objects.
    private FormButtonStatePlan PlanFormButtonStates(FormAppearanceCandidate c,PdfFormFieldInfo field,PdfFormFieldUpdate? update)
    {
        c.Reserve(128);var states=c.Array<string>(field.Widgets.Count,IntPtr.Size);
        bool radio=field is PdfRadioFieldInfo;
        if(!radio&&field is not PdfCheckBoxFieldInfo)throw new ArgumentException("A checkbox or radio is required.","updates");
        string? value=field is PdfRadioFieldInfo r?r.Value:((PdfCheckBoxFieldInfo)field).Value;
        int selected=-1;
        if(update is PdfFormCheckBoxUpdate check&&!radio)value=check.State is null?null:CopyFormFillText(c,check.State);
        else if(update is PdfFormRadioUpdate selection&&radio)
        {
            if(selection.SelectedWidgetIndex is { } index)
            {
                if((uint)index>=(uint)states.Length)throw Invalid();selected=index;
                value=field.Widgets[index].OnStateName??throw c.Malformed();
            }
            else value=null;
        }
        else if(update is not null)throw Invalid();
        if(radio&&(value is null||value=="Off")&&(field.Flags&PdfFormFieldFlags.NoToggleToOff)!=0)throw update is null?c.Unsupported():Invalid();
        bool unison=(field.Flags&PdfFormFieldFlags.RadiosInUnison)!=0;
        int matches=0,on=0;
        for(int i=0;i<states.Length;i++)
        {
            c.Node();var widget=field.Widgets[i];string name=widget.OnStateName??throw c.Malformed();
            c.Work(name.Length+(value?.Length??0));bool match=value is not null&&value!="Off"&&name==value;
            if(match)matches++;
            bool active=match&&(!radio||unison||selected==i||update is null&&widget.AppearanceState==name);
            states[i]=active?name:"Off";if(active)on++;
            if(update is null&&widget.AppearanceState!=states[i])throw c.Unsupported();
        }
        if(value is not null&&value!="Off"&&(matches==0||radio&&!unison&&on!=1))throw update is null?(Exception)c.Unsupported():Invalid();
        return new(value,states);
        static ArgumentException Invalid()=>new("The update does not select an admitted button state.","updates");
    }

    private CopiedPdfValue BuildFormButtonWidgetAppearances(FormAppearanceCandidate c,OwnedFormWidget binding,bool radio,
        bool replace,Action<CopiedPdfObject> add,CancellationToken token)
    {
        string on=binding.Info.OnStateName??throw c.Malformed();
        var original=FormEntry(binding.Native.Value,"AP");
        if(original is not null)original=FormAppearanceResolve(c,original);
        if(original?.Kind==CopiedPdfKind.Null)original=null;
        if(original is not null&&original.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();
        int count=1;
        if(original is not null)foreach(var entry in original.Entries)
        {c.Node();if(Is(entry.Name,"R")||Is(entry.Name,"D"))count++;else if(!Is(entry.Name,"N"))throw c.Malformed();}
        var output=c.Array<CopiedPdfEntry>(count,24);int at=0;
        output[at++]=c.Entry("N",StateMap(original is null?null:FormEntry(original,"N")));
        if(original is not null)foreach(var entry in original.Entries)
            if(Is(entry.Name,"R")||Is(entry.Name,"D")){c.Node();output[at++]=new(entry.Name,StateMap(entry.Value));}
        return c.Dictionary(output);

        CopiedPdfValue StateMap(CopiedPdfValue? value)
        {
            c.Operation.Check();token.ThrowIfCancellationRequested();
            if(value is not null)value=FormAppearanceResolve(c,value);
            if(value?.Kind==CopiedPdfKind.Null)value=null;
            if(value is not null&&value.Kind!=CopiedPdfKind.Dictionary){if(!replace)throw c.Unsupported();value=null;}
            if(value is not null&&!replace)foreach(var entry in value.Entries)
            {c.Node();if(!Is(entry.Name,"Off")&&!SameOn(entry.Name))throw c.Unsupported();}
            var map=c.Array<CopiedPdfEntry>(2,24);
            map[0]=c.Entry("Off",State(value is null?null:FormEntry(value,"Off"),false));
            byte[]? originalName=null;
            if(value is not null)foreach(var entry in value.Entries){c.Node();if(SameOn(entry.Name)){originalName=entry.Name;break;}}
            map[1]=new(originalName??ButtonFillName(c,on),State(value is null?null:FindOn(value),true));
            return c.Dictionary(map);
        }
        CopiedPdfValue? FindOn(CopiedPdfValue value)
        {foreach(var entry in value.Entries){c.Node();if(SameOn(entry.Name))return entry.Value;}return null;}
        bool SameOn(byte[] bytes)
        {
            c.Work(bytes.Length+on.Length);if(bytes.Length!=on.Length)return false;
            for(int i=0;i<bytes.Length;i++)if(!PdfDocEncodingData.TryDecode(bytes[i],out char ch)||ch!=on[i])return false;
            return true;
        }
        CopiedPdfValue State(CopiedPdfValue? state,bool active)
        {
            c.Node();
            if(!replace&&state is not null&&state.Kind!=CopiedPdfKind.Null)
            {
                if(state.Kind!=CopiedPdfKind.Reference||state.Target is not {Stream:not null} target)throw c.Malformed();
                using var borrowed=PatternOperation.Borrow(this,c.Operation.Name,c.Work,c.Reserve,c.Release,c.Operation.Check);
                using var context=new ContentInventoryContext(this,borrowed,binding.Page,token);
                byte[] decoded=DecodeContentInventoryStream(context,target);
                using var tokens=new ContentInventoryTokens(context,decoded);
                bool any=false,paint=false;
                while(true)
                {
                    c.Node();var item=tokens.Next();if(item.Text.Length==0)break;any=true;
                    if(tokens.IsValue(item)){_ =tokens.Read(item);continue;}
                    context.Command();
                    // Inline image bytes have already passed native admission;
                    // the ordinary token reader must not parse their payload.
                    if(item.Text=="BI"){paint=true;break;}
                    if(item.Text is "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*" or "Do" or "sh" or "Tj" or "TJ" or "'" or "\"")paint=true;
                }
                if(any){if(active&&!paint)throw c.Unsupported();c.MarkCurrent(target);return state;}
                // Empty native Off is legitimate and is retained unless this is
                // the exact structural placeholder profile we can finish.
                if(!StructuralPlaceholder(target)){if(!active){c.MarkCurrent(target);return state;}throw c.Unsupported();}
            }
            if(!replace&&FormEntry(binding.Native.Value,"MK") is { } mk)
            {
                mk=FormAppearanceResolve(c,mk);
                foreach(var entry in mk.Entries)
                {c.Node();if(!Is(entry.Name,"R")&&FormAppearanceResolve(c,entry.Value).Kind!=CopiedPdfKind.Null)throw c.Unsupported();}
            }
            if(!replace&&(FormEntry(binding.Native.Value,"BS") is not null||FormEntry(binding.Native.Value,"Border") is not null))throw c.Unsupported();
            var generated=GenerateFormButtonAppearance(c,binding.Info,radio,active);
            generated.FormAppearanceCurrent=true;add(generated);c.Reserve(128);
            return new(CopiedPdfKind.Reference,target:generated);
        }
        bool StructuralPlaceholder(CopiedPdfObject target)
        {
            foreach(var entry in target.Value.Entries)
            {c.Node();if(!Is(entry.Name,"Type")&&!Is(entry.Name,"Subtype")&&!Is(entry.Name,"BBox")&&!Is(entry.Name,"Resources")&&!Is(entry.Name,"Length")&&!Is(entry.Name,"Filter")&&!Is(entry.Name,"DecodeParms"))return false;}
            var resources=FormEntry(target.Value,"Resources");
            return resources is not null&&FormAppearanceResolve(c,resources) is {Kind:CopiedPdfKind.Dictionary,Entries.Length:0};
        }
        bool Is(byte[] bytes,string value)
        {c.Work(bytes.Length+value.Length);if(bytes.Length!=value.Length)return false;for(int i=0;i<bytes.Length;i++)if(bytes[i]!=value[i])return false;return true;}
    }

    private byte[] ButtonFillName(FormAppearanceCandidate c,string name)
    {
        var bytes=c.Array<byte>(name.Length,1);c.Text(name.Length);
        for(int i=0;i<name.Length;i++)
        {
            bool found=false;for(int b=0;b<256;b++){c.Work();if(PdfDocEncodingData.TryDecode((byte)b,out char ch)&&ch==name[i]){bytes[i]=(byte)b;found=true;break;}}
            if(!found)throw c.Malformed();
        }
        return bytes;
    }

    private CopiedPdfValue ButtonFillWidgetStateValue(FormAppearanceCandidate c,OwnedFormWidget binding,string state)
    {
        byte[]? original=null;
        if(FormEntry(binding.Native.Value,"AP") is { } ap&&FormAppearanceEntry(c,ap,"N") is { } normal)
        {
            normal=FormAppearanceResolve(c,normal);
            if(normal.Kind==CopiedPdfKind.Dictionary)foreach(var entry in normal.Entries)
            {
                c.Node();c.Work(entry.Name.Length+state.Length);if(entry.Name.Length!=state.Length)continue;
                bool same=true;for(int i=0;i<entry.Name.Length;i++)
                    if(!PdfDocEncodingData.TryDecode(entry.Name[i],out char ch)||ch!=state[i]){same=false;break;}
                if(same){original=entry.Name;break;}
            }
        }
        c.Node();c.Reserve(128);return new(CopiedPdfKind.Name,bytes:original??ButtonFillName(c,state));
    }

    private CopiedPdfObject GenerateFormButtonAppearance(FormAppearanceCandidate c,PdfFormWidgetInfo widget,bool radio,bool active)
    {
        decimal width=FormAppearanceDimension(widget.Rectangle.Right-widget.Rectangle.Left,c),height=FormAppearanceDimension(widget.Rectangle.Top-widget.Rectangle.Bottom,c);
        if(width<=2||height<=2||widget.Rotation is not(0 or 90 or 180 or 270))throw c.Unsupported();
        decimal w=widget.Rotation is 90 or 270?height:width,h=widget.Rotation is 90 or 270?width:height;
        byte[] program=FormAppearanceProgram(c,Program);
        var resources=c.Dictionary(c.Array<CopiedPdfEntry>(0,24));
        var dictionary=FormPlainAppearanceDictionary(c,null,resources,width,height,program.Length);
        c.Reserve(256);c.Node();return new(-1,CopiedPdfStreamKind.Appearance){Value=dictionary,Stream=program,
            FormAppearanceStorage=checked(256+ImportArrayStorage(program.Length,1))};
        IEnumerable<string> Program()
        {
            yield return "q\n0 0 "+F(width)+" "+F(height)+" re W n\n";
            if(widget.Rotation==90)yield return "0 1 -1 0 "+F(width)+" 0 cm\n";
            else if(widget.Rotation==180)yield return "-1 0 0 -1 "+F(width)+" "+F(height)+" cm\n";
            else if(widget.Rotation==270)yield return "0 -1 1 0 0 "+F(height)+" cm\n";
            yield return "1 1 1 rg\n0 0 "+F(w)+" "+F(h)+" re f\n0 0 0 RG\n1 w\n";
            if(radio)
            {
                decimal cx=w/2,cy=h/2,outer=Math.Min(w,h)/2-.5m,k=outer*.55228475m;
                yield return F(cx+outer)+" "+F(cy)+" m\n"+
                    F(cx+outer)+" "+F(cy+k)+" "+F(cx+k)+" "+F(cy+outer)+" "+F(cx)+" "+F(cy+outer)+" c\n"+
                    F(cx-k)+" "+F(cy+outer)+" "+F(cx-outer)+" "+F(cy+k)+" "+F(cx-outer)+" "+F(cy)+" c\n"+
                    F(cx-outer)+" "+F(cy-k)+" "+F(cx-k)+" "+F(cy-outer)+" "+F(cx)+" "+F(cy-outer)+" c\n"+
                    F(cx+k)+" "+F(cy-outer)+" "+F(cx+outer)+" "+F(cy-k)+" "+F(cx+outer)+" "+F(cy)+" c S\n";
            }
            else yield return "0.5 0.5 "+F(w-1)+" "+F(h-1)+" re S\n";
            if(active)
            {
                if(radio)
                {
                    decimal x=w/2,y=h/2,r=Math.Min(w,h)*.25m,k=r*.55228475m;
                    yield return "0 0 0 rg\n"+F(x+r)+" "+F(y)+" m\n"+
                        F(x+r)+" "+F(y+k)+" "+F(x+k)+" "+F(y+r)+" "+F(x)+" "+F(y+r)+" c\n"+
                        F(x-k)+" "+F(y+r)+" "+F(x-r)+" "+F(y+k)+" "+F(x-r)+" "+F(y)+" c\n"+
                        F(x-r)+" "+F(y-k)+" "+F(x-k)+" "+F(y-r)+" "+F(x)+" "+F(y-r)+" c\n"+
                        F(x+k)+" "+F(y-r)+" "+F(x+r)+" "+F(y-k)+" "+F(x+r)+" "+F(y)+" c f\n";
                }
                else yield return F(Math.Min(w,h)*.09m)+" w\n1 J\n"+F(w*.22m)+" "+F(h*.22m)+" m\n"+F(w*.78m)+" "+F(h*.78m)+" l S\n"+F(w*.22m)+" "+F(h*.78m)+" m\n"+F(w*.78m)+" "+F(h*.22m)+" l S\n";
            }
            yield return "Q\n";
        }
        string F(decimal value){c.Work(64);return SerializedMetric(value).ToString("0.######",CultureInfo.InvariantCulture);}
    }
}
