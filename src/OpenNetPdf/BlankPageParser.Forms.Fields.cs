namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfFormFieldInfo> FormField(FormContext c,FormNode n,Dictionary form,SourceNavigationContext pages)
    {
        var d=n.Dictionary;
        await AdmitSourceStructureObjectParent(d,n.Reference,c.Asynchronous).ConfigureAwait(false);
        await c.Closed(d,"FT","Parent","Kids","T","TU","TM","Ff","V","DV","DA","Q","MaxLen","Opt","TI","I","RV","DS",
            "Type","Subtype","Rect","Contents","P","NM","M","F","AP","AS","Border","C","H","BS","MK","OC","A","AA","StructParent","AF","AFRelationship","Lock","SV",
            sanitizationMetadataSelected ? "Metadata" : "").ConfigureAwait(false);
        if(TryGet(d,"AA",out var additionalActions)&&additionalActions is not Null
            && !sanitizationActionsSelected)throw FormUnsupported(c.Origin);
        foreach(string key in new[]{"Lock","SV"})if(await c.Get(d,key).ConfigureAwait(false) is not null)throw FormUnsupported(c.Origin);
        if(await FormEffective(c,n,form,"FT").ConfigureAwait(false) is not Name ft)throw FormMalformed(c.Origin);
        c.Text(ft.Bytes.Length);
        uint flags=0;
        if(await FormEffective(c,n,form,"Ff").ConfigureAwait(false) is { } ff)flags=ff is Number {Integer:>=0 and <=uint.MaxValue} number?(uint)number.Integer!.Value:throw FormMalformed(c.Origin);
        bool text=Matches(ft.Bytes,"Tx"),button=Matches(ft.Bytes,"Btn"),choice=Matches(ft.Bytes,"Ch"),signature=Matches(ft.Bytes,"Sig");
        if(!text&&!button&&!choice&&!signature)throw FormUnsupported(c.Origin);
        if(signature)
            for(FormNode? current=n;current is not null;current=current.Parent is { } parent?c.Nodes[parent]:null)
            {
                c.Node();
                if(TryGet(current.Dictionary,"V",out var signed)&&signed is not Null
                    ||TryGet(current.Dictionary,"DV",out var signedDefault)&&signedDefault is not Null)
                    throw FormUnsupported(c.Origin);
            }
        const uint common=7,tx=(1u<<12)|(1u<<13)|(1u<<20)|(1u<<22)|(1u<<23)|(1u<<24)|(1u<<25),btn=(1u<<14)|(1u<<15)|(1u<<16)|(1u<<25),ch=(1u<<17)|(1u<<18)|(1u<<19)|(1u<<21)|(1u<<22)|(1u<<26);
        uint allowed=common|(text?tx:button?btn:choice?ch:0);
        if((flags&~(common|tx|btn|ch))!=0)throw FormUnsupported(c.Origin);
        if((flags&~allowed)!=0)throw FormMalformed(c.Origin);
        bool radio=button&&(flags&(1u<<15))!=0,push=button&&(flags&(1u<<16))!=0,combo=choice&&(flags&(1u<<17))!=0,edit=choice&&(flags&(1u<<18))!=0,multi=choice&&(flags&(1u<<21))!=0;
        if(text&&(flags&((1u<<20)|(1u<<22)|(1u<<23)))!=0 || choice&&(flags&((1u<<21)|(1u<<22)))!=0)RequireEdition(4,c.Origin);
        if(text&&(flags&((1u<<24)|(1u<<25)))!=0 || radio&&(flags&(1u<<25))!=0 || choice&&(flags&(1u<<26))!=0)RequireEdition(5,c.Origin);
        if(button&&(radio&&push || !radio&&(flags&((1u<<14)|(1u<<25)))!=0) || choice&&(!combo&&edit || combo&&multi || (!combo||!edit)&&(flags&(1u<<22))!=0))throw FormMalformed(c.Origin);
        var alternate=await FormOptionalText(c,d,"TU").ConfigureAwait(false);var mapping=await FormOptionalText(c,d,"TM").ConfigureAwait(false);
        if(alternate is not null||mapping is not null)RequireEdition(3,c.Origin);
        var value=await FormEffective(c,n,form,"V").ConfigureAwait(false);var defaults=await FormEffective(c,n,form,"DV").ConfigureAwait(false);
        var rawOptions=button?await FormEffective(c,n,form,"Opt").ConfigureAwait(false):await c.Get(d,"Opt").ConfigureAwait(false);
        var options=new List<PdfFormChoiceOption>();var exports=new List<string>();
        if(rawOptions is not null)
        {
            if(rawOptions is not Array opt)throw FormMalformed(c.Origin);c.Options(opt.Items.Count);
            foreach(var item in opt.Items)
            {
                c.Reserve(192);var actual=await c.Resolve(item).ConfigureAwait(false);
                if(button)c.Add(exports,await FormText(c,actual).ConfigureAwait(false));
                else if(choice)
                {
                    if(actual is Array {Items.Count:2} pair)c.Add(options,new(await FormText(c,pair.Items[0]).ConfigureAwait(false),await FormText(c,pair.Items[1]).ConfigureAwait(false)));
                    else {var s=await FormText(c,actual).ConfigureAwait(false);c.Add(options,new(s,s));}
                }
                else throw FormMalformed(c.Origin);
            }
        }
        if(push&&rawOptions is not null)throw FormMalformed(c.Origin);
        if(button && rawOptions is not null && exports.Count!=n.LogicalWidgetCount)throw FormMalformed(c.Origin);
        if(button&&rawOptions is not null)n.ButtonOptions=c.Array(exports);
        if(button&&exports.Count!=0)RequireEdition(4,c.Origin);
        c.Reserve(256);var optionIndex=new SortedDictionary<string,int>(new FormTextComparer(c));
        if(choice)for(int i=0;i<options.Count;i++)
        {
            c.Node();c.Reserve(192);string key=options[i].DisplayText;
            if(optionIndex.ContainsKey(key))optionIndex[key]=-1;else optionIndex.Add(key,i);
        }
        var widgetList=new List<PdfFormWidgetInfo>();
        for(int i=0;i<n.Widgets.Count;i++)c.Add(widgetList,await FormWidgetInfo(c,n.Widgets[i],pages,button&&!push,push,n.LogicalWidgetOffset+i,button&&rawOptions is not null?exports[n.LogicalWidgetOffset+i]:null,n.Reference==n.Widgets[i].Reference).ConfigureAwait(false));
        if(sanitizationMetadataSelected&&TryGet(d,"Metadata",out _))await AdmitSanitizationFormFieldXmp(c,n,pages,text).ConfigureAwait(false);
        var widgets=c.Array(widgetList);int index=n.Index;
        var da=System.Array.Empty<byte>();var q=PdfFormQuadding.Left;
        if(text||choice)
        {
            if(await FormEffective(c,n,form,"Q",true).ConfigureAwait(false) is { } qv)q=qv is Number {Integer:>=0 and <=2} qn?(PdfFormQuadding)qn.Integer!.Value:throw FormMalformed(c.Origin);
            var resources=c.DefaultResources;
            var rawDa=await FormEffective(c,n,form,"DA",true).ConfigureAwait(false);
            if(rawDa is not Text daText)throw FormMalformed(c.Origin);
            c.Text(daText.Bytes.Length);c.Appearance(daText.Bytes.Length);c.Reserve(128L+daText.Bytes.Length);da=new byte[daText.Bytes.Length];
            for(int i=0;i<da.Length;i++){c.Work();da[i]=daText.Bytes[i];}
            bool choiceFontProfile = sanitizationAttachmentsSelected && choice
                && (TryGet(form,"DA",out _) || TryGet(form,"DR",out _)
                    || TryGet(d,"DA",out _) || TryGet(d,"DR",out _));
            await FormDefaultAppearance(c,da,(Dictionary?)resources,choiceFontProfile).ConfigureAwait(false);
        }
        if(text)
        {
            int? max=null;if(await FormEffective(c,n,form,"MaxLen").ConfigureAwait(false) is { } mv)max=mv is Number {Integer:>0 and <=int.MaxValue} mn?(int)mn.Integer!.Value:throw FormMalformed(c.Origin);
            if((flags&(1u<<24))!=0 && (max is null || (flags&((1u<<12)|(1u<<13)|(1u<<20)))!=0))throw FormMalformed(c.Origin);
            string? v=value is null?null:await FormText(c,value,streamAllowed:true).ConfigureAwait(false),dv=defaults is null?null:await FormText(c,defaults).ConfigureAwait(false);
            n.PrivateValue=v;n.PrivateDefaultValue=dv;
            PdfFormRichText? rich=null;
            Value? rv=null;
            if(TryGet(d,"RV",out var rawRich)&&rawRich is not Null)
            {
                if(rawRich is Reference rr){var rh=c.Asynchronous?await ReadImportObjectAsync(rr).ConfigureAwait(false):ReadImportObject(rr);rv=rh.Stream?rr:rh.Value is Null?null:rh.Value;}
                else rv=await c.Get(d,"RV").ConfigureAwait(false);
            }
            var ds=await FormOptionalText(c,d,"DS").ConfigureAwait(false);
            if(ds is not null)FormStyle(c,ds);
            if(rv is not null){rich=new(await FormText(c,rv,streamAllowed:true).ConfigureAwait(false),ds??"");FormRichText(c,rich);}
            if(rv is not null&&ds is null)throw FormMalformed(c.Origin);
            if((flags&(1u<<25))!=0 && v is not null && rv is null)throw FormMalformed(c.Origin);
            // Private agreement and native preservation remain independent of public redaction.
            c.Reserve(32);n.PrivateRichXml=rich?.Xml;n.PrivateDefaultStyle=ds;
            return new PdfTextFieldInfo(index,n.Full,alternate,mapping,flags,widgets,v,dv,max,rich,da,q,richTextRedacted:rv is not null||ds is not null);
        }
        if(button)
        {
            if(push){if(value is not null||defaults is not null)throw FormMalformed(c.Origin);return new PdfPushButtonFieldInfo(index,n.Full,alternate,mapping,flags,widgets);}
            string? v=value is null?null:await FormText(c,value,true).ConfigureAwait(false),dv=defaults is null?null:await FormText(c,defaults,true).ConfigureAwait(false);
            if(!radio)
            {
                if(rawOptions is null)
                {string? on=null;foreach(var w in widgets){c.Work();if(w.OnStateName is not { } s)continue;if(on is not null && on!=s)throw FormMalformed(c.Origin);on=s;}}
                return new PdfCheckBoxFieldInfo(index,n.Full,alternate,mapping,flags,widgets,v,dv);
            }
            return new PdfRadioFieldInfo(index,n.Full,alternate,mapping,flags,widgets,v,dv);
        }
        if(signature)
        {RequireEdition(3,c.Origin);if(value is not null||defaults is not null)throw FormUnsupported(c.Origin);return new PdfUnsignedSignatureFieldInfo(index,n.Full,alternate,mapping,flags,widgets);}
        var opts=c.Array(options);var values=await Values(value).ConfigureAwait(false);var defaultValues=await Values(defaults).ConfigureAwait(false);
        if(combo)
        {
            if(values is {Length:>1} || defaultValues is {Length:>1})throw FormMalformed(c.Origin);
            foreach(var strings in new[]{values,defaultValues})if(strings is not null)foreach(var s in strings)
            {c.Work();if(!edit && !optionIndex.ContainsKey(s))throw FormMalformed(c.Origin);}
            return new PdfComboBoxFieldInfo(index,n.Full,alternate,mapping,flags,widgets,opts,values?[0],defaultValues?[0],da,q);
        }
        if(!multi && (values is {Length:>1}||defaultValues is {Length:>1}))throw FormMalformed(c.Origin);
        int top=(int)await FormUnsigned(c,d,"TI",0).ConfigureAwait(false);
        if(top<0||options.Count==0&&top!=0||options.Count!=0&&top>=options.Count)throw FormMalformed(c.Origin);
        int[] selected=Indices(values),defaultSelected=Indices(defaultValues);
        if(await c.Get(d,"I").ConfigureAwait(false) is { } iv)
        {
            if(iv is not Array ia || !multi&&ia.Items.Count>1)throw FormMalformed(c.Origin);c.Options(ia.Items.Count);
            var indexes=new List<int>();int previous=-1;
            foreach(var item in ia.Items)
            {
                if(await c.Resolve(item).ConfigureAwait(false) is not Number {Integer:>=0 and <=int.MaxValue} number)throw FormMalformed(c.Origin);
                int current=(int)number.Integer!.Value;if(current<=previous||current>=options.Count)throw FormMalformed(c.Origin);previous=current;c.Add(indexes,current);
            }
            bool consistent=values is not null && values.Length==indexes.Count;
            for(int i=0;consistent&&i<indexes.Count;i++){c.Work();consistent=options[indexes[i]].DisplayText==values![i];}
            selected=consistent?c.Array(indexes):[];
        }
        return new PdfListBoxFieldInfo(index,n.Full,alternate,mapping,flags,widgets,opts,values,defaultValues,selected,defaultSelected,top,da,q);

        async ValueTask<string[]?> Values(Value? raw)
        {
            if(raw is null)return null;var result=new List<string>();
            if(raw is Array array){c.Options(array.Items.Count);if(array.Items.Count==0)throw FormMalformed(c.Origin);foreach(var x in array.Items)c.Add(result,await FormText(c,x).ConfigureAwait(false));}
            else {c.Options(1);c.Add(result,await FormText(c,raw).ConfigureAwait(false));}return c.Array(result);
        }
        int[] Indices(string[]? strings)
        {
            if(strings is null)return [];c.Reserve(256);var result=new List<int>();var seen=new HashSet<int>();
            foreach(string s in strings)
            {
                if(!optionIndex.TryGetValue(s,out int found)||found<0)return [];
                c.Node();c.Reserve(128);if(!seen.Add(found))return [];c.Add(result,found);
            }
            result.Sort((a,b)=>{c.Work();return a.CompareTo(b);});return c.Array(result);
        }
    }
    private sealed class FormTextComparer(FormContext c):IComparer<string>
    {
        public int Compare(string? a,string? b)
        {
            c.Work();if(ReferenceEquals(a,b))return 0;if(a is null)return -1;if(b is null)return 1;
            int size=Math.Min(a.Length,b.Length);
            for(int i=0;i<size;i++){c.Work();int order=a[i].CompareTo(b[i]);if(order!=0)return order;}return a.Length.CompareTo(b.Length);
        }
    }
    private void FormButtonDomain(FormContext c,PdfFormFieldInfo field)
    {
        string? value,defaults;
        if(field is PdfCheckBoxFieldInfo check){value=check.Value;defaults=check.DefaultValue;}
        else if(field is PdfRadioFieldInfo radio){value=radio.Value;defaults=radio.DefaultValue;}
        else return;
        string? on=null;
        bool ordinalExports=field.Widgets.Any(widget=>{c.Work();return widget.ExportValue is not null;});
        foreach(var widget in field.Widgets)
        {
            c.Work();if(field is not PdfCheckBoxFieldInfo||ordinalExports||widget.OnStateName is not { } state)continue;
            if(on is not null){c.Work(on.Length+state.Length);if(on!=state)throw FormUnsupported(c.Origin);}on=state;
        }
        foreach(string? state in new[]{value,defaults})
        {
            if(state is null||state=="Off")continue;bool found=false,unknown=false;
            foreach(var widget in field.Widgets)
            {c.Work(state.Length+(widget.OnStateName?.Length??0));if(widget.OnStateName==state)found=true;if(!widget.HasNormalAppearance||!widget.NormalAppearanceIsStateDictionary)unknown=true;}
            if(!found&&!unknown&&field.Widgets.Count!=0)throw FormMalformed(c.Origin);
        }
    }
}
