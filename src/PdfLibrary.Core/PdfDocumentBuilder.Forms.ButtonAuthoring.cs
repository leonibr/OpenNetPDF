using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void BuildAuthoredButtonField(FormAuthoringCandidate c,PdfFormFieldDefinition definition)
    {
        const string parameter="form";
        var terminal=BeginAuthoredField(c,definition);var operation=c.Operation;
        bool radio=definition is PdfRadioFieldDefinition,push=definition is PdfPushButtonFieldDefinition;
        uint flags=(uint)definition.Flags,allowed=7u|(radio?(1u<<14)|(1u<<25):0);
        if((flags&~allowed)!=0)throw new ArgumentException("Invalid button field flags.",parameter);
        flags|=radio?1u<<15:push?1u<<16:0;
        string? alternate=c.Optional(definition.AlternateName),mapping=c.Optional(definition.MappingName);
        var entries=new List<CopiedPdfEntry>();c.Entry(entries,"FT",c.Name("Btn"));c.Entry(entries,"Ff",c.Number(flags));
        if(alternate is not null)c.Entry(entries,"TU",c.TextValue(alternate));if(mapping is not null)c.Entry(entries,"TM",c.TextValue(mapping));
        if(definition is PdfPushButtonFieldDefinition button)
        {
            var (pushInfos,pushNative)=BuildAuthoredWidgets(c,terminal,button.Widgets,allowCaptions:true);
            FinishAuthoredField(c,terminal,entries,pushInfos,pushNative,(index,full)=>new PdfPushButtonFieldInfo(index,full,alternate,mapping,flags,pushInfos));return;
        }
        var source=definition is PdfRadioFieldDefinition r?r.ButtonWidgets:((PdfCheckBoxFieldDefinition)definition).ButtonWidgets;
        int count=source.Count;
        if(count<0)throw new ArgumentException("Invalid button widgets.",parameter);
        RequireCapacity(options.MaxFormWidgets,checked(c.WidgetCount+(long)count),"MaxFormWidgets",operation.Name);
        // Both names in every normal appearance state map participate in the option bound.
        c.Option(count);c.Option(count);
        var widgets=c.Array<PdfFormWidgetDefinition>(count);var states=c.Array<string>(count);var stateBytes=c.Array<byte[]>(count);var exports=c.Array<string?>(count);
        bool anyExport=false,allExport=true;
        for(int i=0;i<count;i++)
        {
            operation.Charge(1);var item=source[i]??throw new ArgumentException("Null button widget.",parameter);
            widgets[i]=item.Widget;states[i]=c.Text(item.OnStateName);stateBytes[i]=AuthoredButtonName(c,states[i]);
            if(states[i]=="Off")throw new ArgumentException("Off is reserved for the unselected state.",parameter);
            exports[i]=c.Optional(item.ExportValue);anyExport|=exports[i] is not null;allExport&=exports[i] is not null;
        }
        if(anyExport&&!allExport)throw new ArgumentException("Every button widget must provide an export value when Opt is used.",parameter);
        if(anyExport)
        {
            c.Option(count);var opts=c.Array<CopiedPdfValue>(count);
            for(int i=0;i<count;i++)
            {
                operation.Charge(1);c.Reserve(64);string ordinal=i.ToString(CultureInfo.InvariantCulture);
                if(states[i]!=ordinal)throw new ArgumentException("Opt state names must be canonical widget ordinals.",parameter);
                opts[i]=c.TextValue(exports[i]!);
            }
            c.Entry(entries,"Opt",c.ArrayValue(opts));
        }
        else if(!radio&&count>1)
            for(int i=1;i<count;i++){operation.Charge(states[i].Length+states[0].Length);if(states[i]!=states[0])throw new ArgumentException("Checkbox widgets must share an on state.",parameter);}
        string? value=c.Optional(definition is PdfRadioFieldDefinition currentRadio?currentRadio.Value:((PdfCheckBoxFieldDefinition)definition).Value);
        string? defaults=c.Optional(definition is PdfRadioFieldDefinition defaultRadio?defaultRadio.DefaultValue:((PdfCheckBoxFieldDefinition)definition).DefaultValue);
        ValidateValue(value);ValidateValue(defaults);
        if(value is not null)c.Entry(entries,"V",ButtonNameValue(c,AuthoredButtonName(c,value)));
        if(defaults is not null)c.Entry(entries,"DV",ButtonNameValue(c,AuthoredButtonName(c,defaults)));
        var (infos,natives)=BuildAuthoredWidgets(c,terminal,widgets);
        for(int i=0;i<count;i++)
        {
            operation.Charge(1);var info=infos[i];var widget=natives[i];var normal=new List<CopiedPdfEntry>();
            c.Entry(normal,"Off",c.Ref(ButtonPlaceholder(c,info.Rectangle)));
            c.Add(normal,new(stateBytes[i],c.Ref(ButtonPlaceholder(c,info.Rectangle))));
            var ap=new List<CopiedPdfEntry>();c.Entry(ap,"N",c.Dictionary(normal));
            var nativeEntries=new List<CopiedPdfEntry>();foreach(var entry in widget.Value.Entries)c.Add(nativeEntries,entry);
            c.Entry(nativeEntries,"AP",c.Dictionary(ap));string state=value==states[i]?states[i]:"Off";
            c.Entry(nativeEntries,"AS",ButtonNameValue(c,state=="Off"?c.Ascii("Off"):stateBytes[i]));widget.Value=c.Dictionary(nativeEntries);
            var output=new List<CopiedPdfEntry>();foreach(var entry in widget.FormOutputValue!.Entries)c.Add(output,entry);
            c.Entry(output,"AP",nativeEntries[^2].Value);c.Entry(output,"AS",nativeEntries[^1].Value);widget.FormOutputValue=c.Dictionary(output);
            var normalStates=c.Array<string>(2);normalStates[0]="Off";normalStates[1]=states[i];
            c.Reserve(384);infos[i]=new(info.PageIndex,info.Rectangle,info.Flags,info.Rotation,state,normalStates,true,true,null,null,null,states[i],exports[i],null);
        }
        FinishAuthoredField(c,terminal,entries,infos,natives,(index,full)=>radio
            ?new PdfRadioFieldInfo(index,full,alternate,mapping,flags,infos,value,defaults)
            :new PdfCheckBoxFieldInfo(index,full,alternate,mapping,flags,infos,value,defaults));

        void ValidateValue(string? selected)
        {
            if(selected is null||selected=="Off")
            {if(radio&&(flags&(1u<<14))!=0)throw new ArgumentException("NoToggleToOff requires selected current and default states.",parameter);return;}
            int matches=0;foreach(string state in states){operation.Charge(state.Length+selected.Length);if(state==selected)matches++;}
            if(matches==0||radio&&matches>1&&(flags&(1u<<25))==0)throw new ArgumentException("The value does not select an unambiguous admitted button state.",parameter);
        }
    }

    private static CopiedPdfValue ButtonNameValue(FormAuthoringCandidate c,byte[] bytes)
    {c.Node();c.Reserve(128);return new(CopiedPdfKind.Name,bytes:bytes);}

    private static byte[] AuthoredButtonName(FormAuthoringCandidate c,string name)
    {
        if(name.Length==0)throw new ArgumentException("A button state name is required.","form");
        var result=c.Array<byte>(name.Length,1);c.TextBytesAdd(name.Length);
        for(int i=0;i<name.Length;i++)
        {
            char ch=name[i];bool found=false;
            if(char.IsControl(ch))throw new ArgumentException("Invalid button state name.","form");
            for(int b=0;b<=255;b++)
            {
                c.Operation.Charge(1);
                if(PdfDocEncodingData.TryDecode((byte)b,out char decoded)&&decoded==ch){result[i]=(byte)b;found=true;break;}
            }
            if(!found)throw new ArgumentException("Button state names must be losslessly representable PDF names.","form");
        }
        return result;
    }

    private CopiedPdfObject ButtonPlaceholder(FormAuthoringCandidate c,PdfPageBox rectangle)
    {
        var entries=new List<CopiedPdfEntry>();c.Entry(entries,"Type",c.Name("XObject"));c.Entry(entries,"Subtype",c.Name("Form"));
        var bbox=c.Array<CopiedPdfValue>(4);bbox[0]=c.Number(0);bbox[1]=c.Number(0);bbox[2]=c.Real(rectangle.Right-rectangle.Left);bbox[3]=c.Real(rectangle.Top-rectangle.Bottom);
        c.Entry(entries,"BBox",c.ArrayValue(bbox));c.Entry(entries,"Resources",c.Dictionary(new List<CopiedPdfEntry>()));c.Entry(entries,"Length",c.Number(0));
        var result=c.Object(c.Dictionary(entries));result.StreamKind=CopiedPdfStreamKind.Appearance;result.Stream=[];return result;
    }
}
