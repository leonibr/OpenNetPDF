using System.Globalization;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfFormWidgetInfo> FormWidgetInfo(FormContext c,FormWidget widget,SourceNavigationContext pages,bool stateButton,bool push,int ordinal,string? export,bool combinedWidgetField)
    {
        bool previousInert=sourceInertOptionalContent;sourceInertOptionalContent=false;
        try
        {
        var d=widget.Dictionary;
        bool removeWidgetXmp=await AdmitSanitizationWidgetXmp(c,widget,pages,combinedWidgetField).ConfigureAwait(false);
        await AdmitSourceStructureObjectParent(d,widget.Reference,c.Asynchronous).ConfigureAwait(false);
        await c.Closed(d,"FT","Parent","Kids","T","TU","TM","Ff","V","DV","DA","Q","MaxLen","Opt","TI","I","RV","DS",
            "Type","Subtype","Rect","Contents","P","NM","M","F","AP","AS","Border","C","H","BS","MK","OC","A","AA","StructParent","AF","AFRelationship","Lock","SV",
            removeWidgetXmp?"Metadata":"").ConfigureAwait(false);
        bool hasAdditionalActions=TryGet(d,"AA",out var additionalActions)&&additionalActions is not Null;
        // Generic annotation admission counts this owner once. Keep its trigger
        // graph opaque here: the selected policy removes the owner, not its value.
        if(hasAdditionalActions&&!sanitizationActionsSelected)throw FormUnsupported(c.Origin);
        bool hasPrimaryAction=TryGet(d,"A",out var primaryAction)&&primaryAction is not Null;
        if(hasPrimaryAction)
        {
            if(!sanitizationActionsSelected)throw FormUnsupported(c.Origin);
            if(combinedWidgetField
                && (!TryGet(d,"P",out var pageOwner)||pageOwner is not Reference pageReference
                    ||pageReference!=pages.Pages[widget.Page].Reference))
                throw MergedWidgetFieldUnsupported(c.Origin);
            CaptureSanitizationWidgetPrimaryActionOwner(c.Origin);
        }
        bool retainedWidgetAfOwner = sanitizationAttachmentsSelected
            && sanitizationWidgetedTextFieldAfRetainedIdentity?.Owners?.Contains(
                new PdfRedactionSourceIdentity(widget.Reference.Object, widget.Reference.Generation)) == true;
        if (TryGet(d, "AF", out var widgetAf) && widgetAf is not Null && !retainedWidgetAfOwner
            || TryGet(d, "AFRelationship", out _)) throw FormUnsupported(c.Origin);
        foreach(string key in new[]{"Lock","SV"})if(await c.Get(d,key).ConfigureAwait(false) is not null)throw FormUnsupported(c.Origin);
        if(await c.Get(d,"Type").ConfigureAwait(false) is { } type && (type is not Name tn||!Matches(tn.Bytes,"Annot")))throw FormMalformed(c.Origin);
        if(await c.Get(d,"Rect").ConfigureAwait(false) is not Array {Items.Count:4} rectangle)throw FormMalformed(c.Origin);
        c.Reserve(128);var box=new double[4];
        for(int i=0;i<4;i++)box[i]=await c.Resolve(rectangle.Items[i]).ConfigureAwait(false) is Number num&&double.IsFinite(num.Real)&&Math.Abs(num.Real)<=1_000_000?num.Real:throw FormMalformed(c.Origin);
        if(box[0]>box[2]||box[1]>box[3])throw FormMalformed(c.Origin);
        uint flags=await FormUnsigned(c,d,"F",0).ConfigureAwait(false);if((flags&~1023u)!=0)throw FormUnsupported(c.Origin);
        if((flags&(8u|16u|64u))!=0)RequireEdition(3,c.Origin);
        if((flags&128u)!=0)RequireEdition(4,c.Origin);
        if((flags&256u)!=0)RequireEdition(5,c.Origin);
        if((flags&512u)!=0)RequireEdition(7,c.Origin);
        foreach(string key in new[]{"Contents","NM","M"}) _=await FormOptionalText(c,d,key).ConfigureAwait(false);
        if(await c.Get(d,"H").ConfigureAwait(false) is { } highlight && (highlight is not Name hn || !(Matches(hn.Bytes,"N")||Matches(hn.Bytes,"I")||Matches(hn.Bytes,"O")||Matches(hn.Bytes,"P")||Matches(hn.Bytes,"T"))))throw FormMalformed(c.Origin);
        string? state=await c.Get(d,"AS").ConfigureAwait(false) is { } sv?await FormText(c,sv,true).ConfigureAwait(false):null;
        int rotation=0;string? caption=null,rollover=null,down=null;
        if(await c.Get(d,"MK").ConfigureAwait(false) is { } mkv)
        {
            if(mkv is not Dictionary mk)throw FormMalformed(c.Origin);
            await c.Closed(mk,"R","BC","BG","CA","RC","AC","I","RI","IX","IF","TP").ConfigureAwait(false);
            rotation=(int)await FormUnsigned(c,mk,"R",0).ConfigureAwait(false);if(rotation is not (0 or 90 or 180 or 270))throw FormMalformed(c.Origin);
            caption=await FormOptionalText(c,mk,"CA").ConfigureAwait(false);rollover=await FormOptionalText(c,mk,"RC").ConfigureAwait(false);down=await FormOptionalText(c,mk,"AC").ConfigureAwait(false);
            foreach(string key in new[]{"BC","BG"})if(await c.Get(mk,key).ConfigureAwait(false) is { } cv)
            {if(cv is not Array colors||colors.Items.Count is not (0 or 1 or 3 or 4))throw FormMalformed(c.Origin);foreach(var value in colors.Items)if(await c.Resolve(value).ConfigureAwait(false) is not Number nn||!double.IsFinite(nn.Real)||nn.Real is <0 or >1)throw FormMalformed(c.Origin);}
            foreach(string key in new[]{"I","RI","IX"})if(TryGet(mk,key,out var icon)&&icon is not Null)await FormAppearanceStream(c,icon,pages.Pages[widget.Page].Resources).ConfigureAwait(false);
            if(await c.Get(mk,"TP").ConfigureAwait(false) is { } tp && tp is not Number {Integer:>=0 and <=6})throw FormMalformed(c.Origin);
            if(await c.Get(mk,"IF").ConfigureAwait(false) is { } fit)
            {
                if(fit is not Dictionary fd)throw FormMalformed(c.Origin);await c.Closed(fd,"SW","S","A","FB").ConfigureAwait(false);
                if(await c.Get(fd,"SW").ConfigureAwait(false) is { } sw && (sw is not Name sn||!(Matches(sn.Bytes,"A")||Matches(sn.Bytes,"B")||Matches(sn.Bytes,"S")||Matches(sn.Bytes,"N"))))throw FormMalformed(c.Origin);
                if(await c.Get(fd,"S").ConfigureAwait(false) is { } scale && (scale is not Name sc||!(Matches(sc.Bytes,"A")||Matches(sc.Bytes,"P"))))throw FormMalformed(c.Origin);
                if(await c.Get(fd,"FB").ConfigureAwait(false) is { } fb && fb is not Boolean)throw FormMalformed(c.Origin);
                if(await c.Get(fd,"A").ConfigureAwait(false) is { } align)
                {if(align is not Array {Items.Count:2} alignment)throw FormMalformed(c.Origin);foreach(var value in alignment.Items)if(await c.Resolve(value).ConfigureAwait(false) is not Number nn||!double.IsFinite(nn.Real)||nn.Real is <0 or >1)throw FormMalformed(c.Origin);}
            }
        }
        var states=new List<string>();bool has=false,map=false;
        if(await c.Get(d,"AP").ConfigureAwait(false) is { } apv)
        {
            if(apv is not Dictionary ap)throw FormMalformed(c.Origin);await c.Closed(ap,"N","R","D").ConfigureAwait(false);
            foreach(var pair in ap.Items)
            {
                c.Node();Value raw=pair.Value;if(raw is Null)continue;
                bool normal=Matches(pair.Key,"N");
                if(raw is Reference rr)
                {
                    var header=c.Asynchronous?await ReadImportObjectAsync(rr).ConfigureAwait(false):ReadImportObject(rr);
                    if(header.Stream){await FormAppearanceStream(c,raw,pages.Pages[widget.Page].Resources,widget.Reference,normal?PdfStructureAppearanceKind.Normal:Matches(pair.Key,"R")?PdfStructureAppearanceKind.Rollover:PdfStructureAppearanceKind.Down).ConfigureAwait(false);if(normal)has=true;continue;}
                    if(header.Value is Null)continue;
                    raw=header.Value;
                }
                if(raw is not Dictionary stateMap)throw FormMalformed(c.Origin);
                if(normal){has=true;map=true;}c.Options(stateMap.Items.Count);
                foreach(var entry in stateMap.Items)
                {
                    c.Node();string stateName=await FormText(c,new Name(entry.Key),true).ConfigureAwait(false);if(normal)c.Add(states,stateName);
                    await FormAppearanceStream(c,entry.Value,pages.Pages[widget.Page].Resources,widget.Reference,normal?PdfStructureAppearanceKind.Normal:Matches(pair.Key,"R")?PdfStructureAppearanceKind.Rollover:PdfStructureAppearanceKind.Down,entry.Key).ConfigureAwait(false);
                }
            }
        }
        // Reuse the ordinary annotation visual dictionary validation. AP was
        // independently admitted above, including native absent-AS fallback.
        var styleItems=new SortedDictionary<byte[],Value>(d.Items.Comparer);
        c.Reserve(128L+128L*d.Items.Count);
        foreach(var pair in d.Items){c.Work();if(!Matches(pair.Key,"AP")&&!Matches(pair.Key,"H"))styleItems.Add(pair.Key,pair.Value);}
        await SourceNavigationLinkStyle(pages,new Dictionary(styleItems),pages.Pages[widget.Page].Resources,widget.Page).ConfigureAwait(false);
        string? on=null;if(stateButton)
        {
            foreach(var name in states){c.Work();if(name=="Off")continue;if(on is not null)throw FormUnsupported(c.Origin);on=name;}
            if(export is not null && on is not null && on!=ordinal.ToString(CultureInfo.InvariantCulture))throw FormMalformed(c.Origin);
        }
        string? membership=null;
        if(TryGet(d,"OC",out var oc) && await c.Resolve(oc).ConfigureAwait(false) is not Null)
            membership=c.Asynchronous?await ReadSourceOptionalMembershipAsync(oc,c.Origin).ConfigureAwait(false):ReadSourceOptionalMembership(oc,c.Origin);
        widget.InertOptionalContent=sourceInertOptionalContent;
        c.Reserve(384);return widget.Info=new PdfFormWidgetInfo(widget.Page,new(box[0],box[1],box[2],box[3]),(PdfFormWidgetFlags)flags,rotation,state,c.Array(states),has,map,caption,rollover,down,on,export,membership);
        }
        finally{sourceInertOptionalContent|=previousInert;}
    }

    private async ValueTask<bool> AdmitSanitizationWidgetXmp(FormContext c,FormWidget widget,SourceNavigationContext pages,bool combinedWidgetField)
    {
        var d=widget.Dictionary;
        if(!TryGet(d,"Metadata",out var metadata))return false;
        if(!sanitizationMetadataSelected||metadata is not Reference metadataReference||combinedWidgetField
            ||sourceStructure is not null||c.Nodes.Count!=1
            ||sanitizationPageMetadataOwnerOccurrences!=0)throw FormUnsupported(c.Origin);

        var field=c.Nodes[0];
        bool textField=TryGet(field.Dictionary,"FT",out var fieldType)
            &&fieldType is Name textType&&Matches(textType.Bytes,"Tx");
        if(widget.Page<0||widget.Page>=pages.Pages.Count)throw FormUnsupported(c.Origin);
        bool crossPageTextProfile=pages.Pages.Count==2&&pages.IsFlatTwoPageTree
            &&textField&&field.Widgets.Count==2&&field.Parent is null&&field.Terminal&&field.Children.Count==0;
        if(pages.Pages.Count!=1&&!crossPageTextProfile)throw FormUnsupported(c.Origin);
        var page=pages.Pages[widget.Page];
        if(TryGet(field.Dictionary,"FT",out var signatureType)
            &&signatureType is Name signatureName&&Matches(signatureName.Bytes,"Sig"))
        {
            if(combinedWidgetField||!TryGet(field.Dictionary,"Metadata",out _))throw FormUnsupported(c.Origin);
            return true;
        }
        if(TryGet(field.Dictionary,"FT",out var choiceType)
            &&choiceType is Name choiceName&&Matches(choiceName.Bytes,"Ch"))
        {
            if(combinedWidgetField||!TryGet(field.Dictionary,"Metadata",out _)
                ||!TryGet(field.Dictionary,"Ff",out var choiceFlags)
                ||choiceFlags is not Number {Integer:0 or 131072 or 2097152})throw FormUnsupported(c.Origin);
            return true;
        }
        if(TryGet(field.Dictionary,"FT",out var radioType)
            &&radioType is Name radioName&&Matches(radioName.Bytes,"Btn")
            &&TryGet(field.Dictionary,"Ff",out var radioFlags)
            &&radioFlags is Number {Integer:32768})
        {
            if(c.Widgets.Count!=2||!TryGet(field.Dictionary,"Metadata",out _))throw FormUnsupported(c.Origin);
            return true;
        }
        if(TryGet(field.Dictionary,"FT",out var checkboxType)
            &&checkboxType is Name checkboxName&&Matches(checkboxName.Bytes,"Btn")
            &&TryGet(field.Dictionary,"Ff",out var checkboxFlags)
            &&checkboxFlags is Number {Integer:>=0 and <=7})
        {
            if(c.Widgets.Count!=1||!TryGet(field.Dictionary,"Metadata",out _))throw FormUnsupported(c.Origin);
            return true;
        }
        if(TryGet(field.Dictionary,"FT",out var pushbuttonType)
            &&pushbuttonType is Name pushbuttonName&&Matches(pushbuttonName.Bytes,"Btn")
            &&TryGet(field.Dictionary,"Ff",out var pairedPushbuttonFlags)
            &&pairedPushbuttonFlags is Number {Integer:65536})
        {
            if(c.Widgets.Count!=1||!TryGet(field.Dictionary,"Metadata",out _))throw FormUnsupported(c.Origin);
            return true;
        }
        if(textField&&c.Widgets.Count==2&&!TryGet(field.Dictionary,"Metadata",out _))
        {
            await AdmitSanitizationTwoWidgetTextWidgetOnlyXmp(c,field,widget,pages).ConfigureAwait(false);
            return true;
        }
        if(c.Widgets.Count!=1&&!(c.Widgets.Count==2&&textField&&TryGet(field.Dictionary,"Metadata",out _)))
            throw FormUnsupported(c.Origin);
        bool button=TryGet(field.Dictionary,"FT",out var buttonTypeValue)
            &&buttonTypeValue is Name buttonType&&Matches(buttonType.Bytes,"Btn");
        bool pushbutton=button&&TryGet(field.Dictionary,"Ff",out var pushFlags)
            &&pushFlags is Number {Integer:65536};
        if(textField&&TryGet(field.Dictionary,"Metadata",out _))return true;
        if(field.Parent is not null||!field.Terminal||field.Children.Count!=0||field.Widgets.Count!=1
            ||!ReferenceEquals(field.Widgets[0],widget)||field.Reference==widget.Reference
            ||(!textField&&!button)
            ||TryGet(field.Dictionary,"Metadata",out _)||!TryGet(field.Dictionary,"Kids",out var kidsValue)
            ||kidsValue is not Array {Items.Count:1} kids||kids.Items[0] is not Reference kid||kid!=widget.Reference
            ||!TryGet(d,"Parent",out var parent)||parent is not Reference parentReference||parentReference!=field.Reference
            ||!TryGet(d,"P",out var pageOwner)||pageOwner is not Reference pageReference||pageReference!=page.Reference)
            throw FormUnsupported(c.Origin);

        if(!TryGet(page.Dictionary,"Annots",out var annotationsValue)
            ||await c.Resolve(annotationsValue).ConfigureAwait(false) is not Array {Items.Count:1} annotations
            ||annotations.Items[0] is not Reference annotationReference||annotationReference!=widget.Reference)
            throw FormUnsupported(c.Origin);
        if(TryGet(page.Dictionary,"Metadata",out _))throw FormUnsupported(c.Origin);

        if(pushbutton)await AdmitSanitizationPushbuttonWidgetXmp(c,field,widget,metadataReference).ConfigureAwait(false);
        else if(button)await AdmitSanitizationCheckboxWidgetXmp(c,field,widget).ConfigureAwait(false);

        for(int at=0;at<field.Dictionary.Items.Count;at++)
        {
            var pair=field.Dictionary.Items.ElementAt(at);
            c.Node();if(!FormSanitizationTextFieldKey(pair.Key))throw FormUnsupported(c.Origin);
            for(int i=0;i<at;i++){c.Work();if(pair.Key.AsSpan().SequenceEqual(field.Dictionary.Items.ElementAt(i).Key))throw FormUnsupported(c.Origin);}
        }
        for(int at=0;at<d.Items.Count;at++)
        {
            var pair=d.Items.ElementAt(at);
            c.Node();if(!FormSanitizationWidgetKey(pair.Key))throw FormUnsupported(c.Origin);
            for(int i=0;i<at;i++){c.Work();if(pair.Key.AsSpan().SequenceEqual(d.Items.ElementAt(i).Key))throw FormUnsupported(c.Origin);}
        }
        foreach(var pair in page.Dictionary.Items)
        {
            c.Node();if(FormSanitizationExcludedOwnerKey(pair.Key))throw FormUnsupported(c.Origin);
        }
        if(sourceStructure is not null)throw FormUnsupported(c.Origin);
        CaptureSanitizationWidgetXmp(widget.Reference,metadataReference,c.Origin);
        return true;
    }

    private async ValueTask AdmitSanitizationTwoWidgetTextWidgetOnlyXmp(
        FormContext c,FormNode field,FormWidget selectedWidget,SourceNavigationContext pages)
    {
        if(!sanitizationMetadataSelected||sourceStructure is not null||pages.Pages.Count is not (1 or 2)
            ||c.Nodes.Count!=1||field.Parent is not null||!field.Terminal||field.Children.Count!=0
            ||field.Widgets.Count!=2||field.Widgets[0].Reference==field.Widgets[1].Reference
            ||!ReferenceEquals(field.Widgets[0],selectedWidget)&&!ReferenceEquals(field.Widgets[1],selectedWidget)
            ||sanitizationPageMetadataOwnerOccurrences!=0
            ||!TryGet(field.Dictionary,"FT",out var type)||type is not Name fieldType||!Matches(fieldType.Bytes,"Tx")
            ||TryGet(field.Dictionary,"Metadata",out _)
            ||!TryGet(field.Dictionary,"Kids",out var kidsValue)||kidsValue is not Array {Items.Count:2} kids
            ||kids.Items[0] is not Reference firstKid||firstKid!=field.Widgets[0].Reference
            ||kids.Items[1] is not Reference secondKid||secondKid!=field.Widgets[1].Reference)
            throw FormUnsupported(c.Origin);

        bool crossPageProfile=pages.Pages.Count==2&&pages.IsFlatTwoPageTree;
        if(pages.Pages.Count==2&&!crossPageProfile)throw FormUnsupported(c.Origin);
        if(crossPageProfile)
        {
            for(int i=0;i<field.Widgets.Count;i++)
            {
                var page=pages.Pages[i];
                if(!TryGet(page.Dictionary,"Annots",out var annotationsValue)
                    ||await c.Resolve(annotationsValue).ConfigureAwait(false) is not Array {Items.Count:1} annotations
                    ||annotations.Items[0] is not Reference annotation
                    ||annotation!=field.Widgets[i].Reference||TryGet(page.Dictionary,"Metadata",out _))
                    throw FormUnsupported(c.Origin);
            }
        }
        else
        {
            var page=pages.Pages[0];
            if(!TryGet(page.Dictionary,"Annots",out var annotationsValue)
                ||await c.Resolve(annotationsValue).ConfigureAwait(false) is not Array {Items.Count:2} annotations
                ||annotations.Items[0] is not Reference firstAnnotation||firstAnnotation!=field.Widgets[0].Reference
                ||annotations.Items[1] is not Reference secondAnnotation||secondAnnotation!=field.Widgets[1].Reference
                ||TryGet(page.Dictionary,"Metadata",out _))
                throw FormUnsupported(c.Origin);
        }

        var owners=new List<(FormWidget Widget,Reference Metadata)>();
        for(int widgetIndex=0;widgetIndex<field.Widgets.Count;widgetIndex++)
        {
            var widget=field.Widgets[widgetIndex];
            int expectedPage=crossPageProfile?widgetIndex:0;
            if(widget.Page!=expectedPage||!TryGet(widget.Dictionary,"Parent",out var parent)
                ||parent is not Reference parentReference||parentReference!=field.Reference
                ||!TryGet(widget.Dictionary,"P",out var pageOwner)
                ||pageOwner is not Reference pageReference||pageReference!=pages.Pages[expectedPage].Reference)
                throw FormUnsupported(c.Origin);

            for(int at=0;at<widget.Dictionary.Items.Count;at++)
            {
                var entry=widget.Dictionary.Items.ElementAt(at);
                c.Node();
                if(!FormSanitizationWidgetKey(entry.Key))throw FormUnsupported(c.Origin);
                for(int previous=0;previous<at;previous++)
                {
                    c.Work();
                    if(entry.Key.AsSpan().SequenceEqual(widget.Dictionary.Items.ElementAt(previous).Key))
                        throw FormUnsupported(c.Origin);
                }
            }

            if(TryGet(widget.Dictionary,"Metadata",out var rawMetadata))
            {
                if(rawMetadata is not Reference metadataReference
                    ||metadataReference==field.Reference||metadataReference==widget.Reference
                    ||metadataReference==field.Widgets[0].Reference||metadataReference==field.Widgets[1].Reference
                    ||metadataReference==pages.Pages[0].Reference
                    ||crossPageProfile&&metadataReference==pages.Pages[1].Reference)
                    throw FormUnsupported(c.Origin);
                owners.Add((widget,metadataReference));
            }
        }
        if(owners.Count is <1 or >2)throw FormUnsupported(c.Origin);

        for(int at=0;at<field.Dictionary.Items.Count;at++)
        {
            var entry=field.Dictionary.Items.ElementAt(at);
            c.Node();
            if(!FormSanitizationTextFieldKey(entry.Key)||Matches(entry.Key,"Metadata"))
                throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(field.Dictionary.Items.ElementAt(previous).Key))
                    throw FormUnsupported(c.Origin);
            }
        }
        foreach(var page in pages.Pages)
        {
            foreach(var pair in page.Dictionary.Items)
            {
                c.Node();
                if(FormSanitizationExcludedOwnerKey(pair.Key)||Matches(pair.Key,"Metadata"))
                    throw FormUnsupported(c.Origin);
            }
        }

        int alreadyCaptured=0;
        foreach(var owner in owners)
        {
            if(sanitizationWidgetXmpMetadataOwners is { } captured
                &&captured.TryGetValue(owner.Widget.Reference,out var capturedMetadata))
            {
                if(capturedMetadata!=owner.Metadata)throw FormUnsupported(c.Origin);
                alreadyCaptured++;
            }
        }
        if(alreadyCaptured!=0&&alreadyCaptured!=owners.Count)throw FormUnsupported(c.Origin);
        if(alreadyCaptured==0)
            foreach(var owner in owners)
                CaptureSanitizationWidgetXmp(owner.Widget.Reference,owner.Metadata,c.Origin);
    }

    private async ValueTask AdmitSanitizationFormFieldXmp(FormContext c,FormNode field,SourceNavigationContext pages,bool textField)
    {
        if(!textField)
        {
            if(TryGet(field.Dictionary,"FT",out var choiceTypeValue)
                &&choiceTypeValue is Name choiceType&&Matches(choiceType.Bytes,"Ch"))
            {
                await AdmitSanitizationChoiceFieldXmp(c,field,pages).ConfigureAwait(false);
                return;
            }
            if(TryGet(field.Dictionary,"FT",out var signatureTypeValue)
                &&signatureTypeValue is Name signatureType&&Matches(signatureType.Bytes,"Sig"))
            {
                await AdmitSanitizationUnsignedSignatureFieldXmp(c,field,pages).ConfigureAwait(false);
                return;
            }
            if(TryGet(field.Dictionary,"FT",out var buttonTypeValue)
                &&buttonTypeValue is Name buttonType&&Matches(buttonType.Bytes,"Btn")
                &&TryGet(field.Dictionary,"Ff",out var buttonFlags)
                &&buttonFlags is Number {Integer:65536})
            {
                await AdmitSanitizationPushbuttonFieldXmp(c,field,pages).ConfigureAwait(false);
                return;
            }
            if(TryGet(field.Dictionary,"FT",out var radioTypeValue)
                &&radioTypeValue is Name radioType&&Matches(radioType.Bytes,"Btn")
                &&TryGet(field.Dictionary,"Ff",out var radioFlags)
                &&radioFlags is Number {Integer:32768})
            {
                await AdmitSanitizationRadioFieldXmp(c,field,pages).ConfigureAwait(false);
                return;
            }
            await AdmitSanitizationCheckboxFieldXmp(c,field,pages).ConfigureAwait(false);
            return;
        }
        if(!field.Terminal)
        {
            await AdmitSanitizationNonterminalFormFieldXmp(c,field,pages,textField).ConfigureAwait(false);
            return;
        }
        var dictionary=field.Dictionary;
        if(!sanitizationMetadataSelected||!textField
            ||pages.Pages.Count is not (1 or 2)||c.Nodes.Count!=1||field.Parent is not null||!field.Terminal
            ||field.Children.Count!=0||field.Widgets.Count is not (1 or 2)
            ||sanitizationPageMetadataOwnerOccurrences!=0||sourceStructure is not null
            ||!TryGet(dictionary,"FT",out var type)||type is not Name fieldType||!Matches(fieldType.Bytes,"Tx")
            ||!TryGet(dictionary,"Kids",out var kidsValue)||kidsValue is not Array kids
            ||kids.Items.Count!=field.Widgets.Count
            ||field.Widgets.Count==2&&field.Widgets[0].Reference==field.Widgets[1].Reference
            ||!TryGet(dictionary,"Metadata",out var rawMetadata)||rawMetadata is not Reference metadataReference
            ||metadataReference==field.Reference
            ||pages.Pages.Count==2&&(metadataReference==pages.Pages[0].Reference||metadataReference==pages.Pages[1].Reference))
            throw FormUnsupported(c.Origin);

        bool crossPageTwoWidgetProfile=pages.Pages.Count==2&&pages.IsFlatTwoPageTree&&field.Widgets.Count==2;
        if(pages.Pages.Count==2&&!crossPageTwoWidgetProfile)throw FormUnsupported(c.Origin);

        int widgetMetadataOwnerCount=0;
        for(int i=0;i<field.Widgets.Count;i++)
        {
            var widget=field.Widgets[i];
            int expectedPage=crossPageTwoWidgetProfile?i:0;
            if(kids.Items[i] is not Reference kid||kid!=widget.Reference||kid==field.Reference
                ||metadataReference==kid||widget.Page!=expectedPage
                ||!TryGet(widget.Dictionary,"Parent",out var parent)||parent is not Reference parentReference||parentReference!=field.Reference
                ||!TryGet(widget.Dictionary,"P",out var pageOwner)||pageOwner is not Reference pageReference||pageReference!=pages.Pages[expectedPage].Reference)
                throw FormUnsupported(c.Origin);
            if(TryGet(widget.Dictionary,"Metadata",out var widgetMetadataValue))
            {
                if(!(field.Widgets.Count==1||field.Widgets.Count==2&&++widgetMetadataOwnerCount<=2)
                    ||widgetMetadataValue is not Reference widgetMetadataReference
                    ||widgetMetadataReference==metadataReference||widgetMetadataReference==kid
                    ||widgetMetadataReference==field.Reference
                    ||crossPageTwoWidgetProfile&&(widgetMetadataReference==pages.Pages[0].Reference||widgetMetadataReference==pages.Pages[1].Reference))
                    throw FormUnsupported(c.Origin);
                CaptureSanitizationWidgetXmp(widget.Reference,widgetMetadataReference,c.Origin);
            }
        }
        if(crossPageTwoWidgetProfile)
        {
            for(int i=0;i<field.Widgets.Count;i++)
            {
                var page=pages.Pages[i];
                if(!TryGet(page.Dictionary,"Annots",out var annotationsValue)
                    ||await c.Resolve(annotationsValue).ConfigureAwait(false) is not Array {Items.Count:1} annotations
                    ||annotations.Items[0] is not Reference annotation||annotation!=kids.Items[i]
                    ||annotation!=field.Widgets[i].Reference)
                    throw FormUnsupported(c.Origin);
            }
        }
        else
        {
            if(!TryGet(pages.Pages[0].Dictionary,"Annots",out var annotationsValue)
                ||await c.Resolve(annotationsValue).ConfigureAwait(false) is not Array annotations
                ||annotations.Items.Count!=field.Widgets.Count)
                throw FormUnsupported(c.Origin);
            for(int i=0;i<field.Widgets.Count;i++)
                if(annotations.Items[i] is not Reference annotation||annotation!=kids.Items[i]||annotation!=field.Widgets[i].Reference)
                    throw FormUnsupported(c.Origin);
        }

        foreach(var widget in field.Widgets)
        {
            for(int at=0;at<widget.Dictionary.Items.Count;at++)
            {
                var entry=widget.Dictionary.Items.ElementAt(at);
                c.Node();if(!FormSanitizationWidgetKey(entry.Key))throw FormUnsupported(c.Origin);
                for(int previous=0;previous<at;previous++)
                {
                    c.Work();
                    if(entry.Key.AsSpan().SequenceEqual(widget.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
                }
            }
        }

        int metadataOwners=0;
        for(int at=0;at<dictionary.Items.Count;at++)
        {
            var entry=dictionary.Items.ElementAt(at);
            c.Node();
            if(Matches(entry.Key,"Metadata"))metadataOwners++;
            else if(!FormSanitizationTextFieldKey(entry.Key))throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        if(metadataOwners!=1)throw FormUnsupported(c.Origin);
        foreach(var page in pages.Pages)
        {
            foreach(var pair in page.Dictionary.Items)
            {
                c.Node();
                if(FormSanitizationExcludedOwnerKey(pair.Key)||Matches(pair.Key,"Metadata"))throw FormUnsupported(c.Origin);
            }
        }
        CaptureSanitizationFormFieldXmpMetadata(metadataReference,c.Origin);
        field.RemoveSanitizationXmpMetadata=true;
    }

    private async ValueTask AdmitSanitizationChoiceFieldXmp(FormContext c,FormNode field,SourceNavigationContext pages)
    {
        var dictionary=field.Dictionary;
        bool nonEditableCombo=TryGet(dictionary,"Ff",out var comboFlags)&&comboFlags is Number {Integer:131072};
        bool nonEditableList=TryGet(dictionary,"Ff",out var listFlags)&&listFlags is Number {Integer:0};
        bool multiselectList=TryGet(dictionary,"Ff",out var rawFlags)&&rawFlags is Number {Integer:2097152};
        if(!sanitizationMetadataSelected||pages.Pages.Count!=1||!pages.IsFlatOnePageTree
            ||c.Nodes.Count!=1||c.Widgets.Count!=1||field.Parent is not null||!field.Terminal
            ||field.Children.Count!=0||field.Widgets.Count!=1
            ||sanitizationPageMetadataOwnerOccurrences!=0||sanitizationAnnotationMetadataOwnerOccurrences!=0
            ||sourceStructure is not null
            ||!TryGet(dictionary,"FT",out var type)||type is not Name fieldType||!Matches(fieldType.Bytes,"Ch")
            ||!TryGet(dictionary,"Ff",out rawFlags)||rawFlags is not Number {Integer:0 or 131072 or 2097152}
            ||TryGet(dictionary,"DV",out _)||(!multiselectList&&TryGet(dictionary,"I",out _))
            ||(multiselectList&&TryGet(dictionary,"TI",out _))
            ||!TryGet(dictionary,"Opt",out var rawOptions)
            ||await c.Resolve(rawOptions).ConfigureAwait(false) is not Array {Items.Count:2} options
            ||!TryGet(dictionary,"V",out var rawValue)
            ||!TryGet(dictionary,"Kids",out var rawKids)
            ||await c.Resolve(rawKids).ConfigureAwait(false) is not Array {Items.Count:1} kids
            ||kids.Items[0] is not Reference widgetReference
            ||!TryGet(dictionary,"Metadata",out var rawMetadata)||rawMetadata is not Reference metadataReference
            ||metadataReference==field.Reference||metadataReference==widgetReference)
            throw FormUnsupported(c.Origin);

        if(multiselectList)
        {
            if(await c.Resolve(rawValue).ConfigureAwait(false) is not Array {Items.Count:2} selectedValues
                ||!TryGet(dictionary,"I",out var rawIndices)
                ||await c.Resolve(rawIndices).ConfigureAwait(false) is not Array {Items.Count:2} indices
                ||await c.Resolve(indices.Items[0]).ConfigureAwait(false) is not Number {Integer:0}
                ||await c.Resolve(indices.Items[1]).ConfigureAwait(false) is not Number {Integer:1})
                throw FormUnsupported(c.Origin);
            for(int i=0;i<selectedValues.Items.Count;i++)
            {
                c.Node();
                if(await c.Resolve(selectedValues.Items[i]).ConfigureAwait(false) is not Text selectedValue
                    ||await FormText(c,selectedValue).ConfigureAwait(false)!=(i==0?"Draft":"Approved"))
                    throw FormUnsupported(c.Origin);
            }
        }
        else if(await c.Resolve(rawValue).ConfigureAwait(false) is not Text selectedValue
            ||await FormText(c,selectedValue).ConfigureAwait(false)!="Approved")
            throw FormUnsupported(c.Origin);

        string[] expectedOptions=["Draft","Approved"];
        for(int i=0;i<options.Items.Count;i++)
        {
            c.Node();
            if(await c.Resolve(options.Items[i]).ConfigureAwait(false) is not Text option
                ||await FormText(c,option).ConfigureAwait(false)!=expectedOptions[i])
                throw FormUnsupported(c.Origin);
        }

        var widget=field.Widgets[0];var page=pages.Pages[0];var widgetDictionary=widget.Dictionary;
        Reference? widgetMetadataReference=null;
        if(TryGet(widgetDictionary,"Metadata",out var rawWidgetMetadata))
        {
            if((!nonEditableCombo&&!nonEditableList&&!multiselectList)||rawWidgetMetadata is not Reference widgetMetadata
                ||widgetMetadata==metadataReference||widgetMetadata==field.Reference||widgetMetadata==widget.Reference)
                throw FormUnsupported(c.Origin);
            widgetMetadataReference=widgetMetadata;
        }
        if(widget.Reference!=widgetReference||widget.Reference==field.Reference||widget.Page!=0
            ||!TryGet(widgetDictionary,"Parent",out var rawParent)||rawParent is not Reference parent||parent!=field.Reference
            ||!TryGet(widgetDictionary,"P",out var rawPage)||rawPage is not Reference pageReference||pageReference!=page.Reference
            ||TryGet(widgetDictionary,"AS",out _)
            ||!TryGet(widgetDictionary,"AP",out var rawAppearanceMap)
            ||await c.Resolve(rawAppearanceMap).ConfigureAwait(false) is not Dictionary appearances
            ||appearances.Items.Count!=1||!TryGet(appearances,"N",out var rawNormal)
            ||rawNormal is not Reference normalReference
            ||normalReference==field.Reference||normalReference==widget.Reference||normalReference==metadataReference
            ||(widgetMetadataReference is { } widgetMetadataOwner&&normalReference==widgetMetadataOwner))
            throw FormUnsupported(c.Origin);

        var normalHeader=c.Asynchronous?await ReadImportObjectAsync(normalReference).ConfigureAwait(false):ReadImportObject(normalReference);
        if(!normalHeader.Stream||normalHeader.Value is not Dictionary normalAppearance
            ||await c.Get(normalAppearance,"Subtype").ConfigureAwait(false) is not Name subtype
            ||!Matches(subtype.Bytes,"Form"))
            throw FormUnsupported(c.Origin);

        if(!TryGet(page.Dictionary,"Annots",out var rawAnnotations)
            ||await c.Resolve(rawAnnotations).ConfigureAwait(false) is not Array {Items.Count:1} annotations
            ||annotations.Items[0] is not Reference annotation||annotation!=widget.Reference
            ||TryGet(page.Dictionary,"Metadata",out _))
            throw FormUnsupported(c.Origin);

        int metadataOwners=0;
        for(int at=0;at<dictionary.Items.Count;at++)
        {
            var entry=dictionary.Items.ElementAt(at);c.Node();
            if(Matches(entry.Key,"Metadata"))metadataOwners++;
            else if(!FormSanitizationTextFieldKey(entry.Key)
                ||Matches(entry.Key,"DV")||(!multiselectList&&Matches(entry.Key,"I")))
                throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        if(metadataOwners!=1)throw FormUnsupported(c.Origin);

        for(int at=0;at<widgetDictionary.Items.Count;at++)
        {
            var entry=widgetDictionary.Items.ElementAt(at);c.Node();
            if(!FormSanitizationWidgetKey(entry.Key))throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(widgetDictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        for(int at=0;at<page.Dictionary.Items.Count;at++)
        {
            var entry=page.Dictionary.Items.ElementAt(at);c.Node();
            if(FormSanitizationExcludedOwnerKey(entry.Key)||Matches(entry.Key,"Metadata"))throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(page.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }

        CaptureSanitizationFormFieldXmpMetadata(metadataReference,c.Origin);
        if(widgetMetadataReference is { } capturedWidgetMetadata)
            CaptureSanitizationWidgetXmp(widget.Reference,capturedWidgetMetadata,c.Origin);
        field.RemoveSanitizationXmpMetadata=true;
    }

    private async ValueTask AdmitSanitizationRadioFieldXmp(FormContext c,FormNode field,SourceNavigationContext pages)
    {
        var dictionary=field.Dictionary;
        if(!sanitizationMetadataSelected||pages.Pages.Count!=1||!pages.IsFlatOnePageTree
            ||c.Nodes.Count!=1||c.Widgets.Count!=2||field.Parent is not null||!field.Terminal
            ||field.Children.Count!=0||field.Widgets.Count!=2
            ||sanitizationPageMetadataOwnerOccurrences!=0||sanitizationAnnotationMetadataOwnerOccurrences!=0
            ||sourceStructure is not null
            ||!TryGet(dictionary,"FT",out var type)||type is not Name fieldType||!Matches(fieldType.Bytes,"Btn")
            ||!TryGet(dictionary,"Ff",out var rawFlags)||rawFlags is not Number {Integer:32768}
            ||!TryGet(dictionary,"V",out var rawValue)||rawValue is not Name selectedState||!Matches(selectedState.Bytes,"ChoiceA")
            ||TryGet(dictionary,"DV",out _)||TryGet(dictionary,"Opt",out _)||TryGet(dictionary,"I",out _)
            ||!TryGet(dictionary,"Kids",out var rawKids)
            ||await c.Resolve(rawKids).ConfigureAwait(false) is not Array {Items.Count:2} kids
            ||kids.Items[0] is not Reference firstWidgetReference
            ||kids.Items[1] is not Reference secondWidgetReference
            ||firstWidgetReference==secondWidgetReference
            ||!TryGet(dictionary,"Metadata",out var rawMetadata)||rawMetadata is not Reference metadataReference
            ||metadataReference==field.Reference||metadataReference==firstWidgetReference||metadataReference==secondWidgetReference)
            throw FormUnsupported(c.Origin);

        var page=pages.Pages[0];
        if(!TryGet(page.Dictionary,"Annots",out var rawAnnotations)
            ||await c.Resolve(rawAnnotations).ConfigureAwait(false) is not Array {Items.Count:2} annotations
            ||annotations.Items[0] is not Reference firstAnnotation||firstAnnotation!=firstWidgetReference
            ||annotations.Items[1] is not Reference secondAnnotation||secondAnnotation!=secondWidgetReference
            ||TryGet(page.Dictionary,"Metadata",out _))
            throw FormUnsupported(c.Origin);

        Reference? firstOffReference=null,firstOnReference=null,secondOffReference=null,secondOnReference=null;
        Reference? widgetMetadataReference=null;
        Dictionary? firstStates=null;
        for(int i=0;i<2;i++)
        {
            var widget=field.Widgets[i];
            Reference expectedWidget=i==0?firstWidgetReference:secondWidgetReference;
            string expectedState=i==0?"ChoiceA":"ChoiceB";
            if(widget.Reference!=expectedWidget||widget.Page!=0||widget.Reference==field.Reference
                ||!TryGet(widget.Dictionary,"Parent",out var rawParent)||rawParent is not Reference parent||parent!=field.Reference
                ||!TryGet(widget.Dictionary,"P",out var rawPage)||rawPage is not Reference pageReference||pageReference!=page.Reference
                ||!TryGet(widget.Dictionary,"AS",out var rawAppearanceState)
                ||rawAppearanceState is not Name appearanceState
                ||(i==0?!Matches(appearanceState.Bytes,"ChoiceA"):!Matches(appearanceState.Bytes,"Off"))
                ||!TryGet(widget.Dictionary,"AP",out var rawAppearances)
                ||await c.Resolve(rawAppearances).ConfigureAwait(false) is not Dictionary appearances
                ||appearances.Items.Count!=1||!TryGet(appearances,"N",out var rawNormal)
                ||await c.Resolve(rawNormal).ConfigureAwait(false) is not Dictionary states
                ||i==1&&ReferenceEquals(firstStates,states)
                ||states.Items.Count!=2)
                throw FormUnsupported(c.Origin);
            if(TryGet(widget.Dictionary,"Metadata",out var rawWidgetMetadata))
            {
                if(i!=0||rawWidgetMetadata is not Reference widgetMetadata
                    ||widgetMetadata==metadataReference||widgetMetadata==field.Reference
                    ||widgetMetadata==firstWidgetReference||widgetMetadata==secondWidgetReference)
                    throw FormUnsupported(c.Origin);
                widgetMetadataReference=widgetMetadata;
            }
            if(i==0)firstStates=states;

            Reference? offReference=null,onReference=null;
            foreach(var entry in states.Items)
            {
                c.Node();
                if(Matches(entry.Key,"Off"))
                {
                    if(offReference is not null||entry.Value is not Reference value)throw FormUnsupported(c.Origin);
                    offReference=value;
                }
                else if(Matches(entry.Key,expectedState))
                {
                    if(onReference is not null||entry.Value is not Reference value)throw FormUnsupported(c.Origin);
                    onReference=value;
                }
                else throw FormUnsupported(c.Origin);
            }
            if(offReference is null||onReference is null||offReference==onReference
                ||offReference==metadataReference||onReference==metadataReference
                ||offReference==field.Reference||onReference==field.Reference
                ||offReference==widget.Reference||onReference==widget.Reference
                ||(widgetMetadataReference is { } widgetXmp&& (offReference==widgetXmp||onReference==widgetXmp)))
                throw FormUnsupported(c.Origin);

            var offHeader=c.Asynchronous
                ?await ReadImportObjectAsync(offReference).ConfigureAwait(false)
                :ReadImportObject(offReference);
            var onHeader=c.Asynchronous
                ?await ReadImportObjectAsync(onReference).ConfigureAwait(false)
                :ReadImportObject(onReference);
            if(!offHeader.Stream||offHeader.Value is not Dictionary offAppearance
                ||await c.Get(offAppearance,"Subtype").ConfigureAwait(false) is not Name offSubtype
                ||!Matches(offSubtype.Bytes,"Form")
                ||!onHeader.Stream||onHeader.Value is not Dictionary onAppearance
                ||await c.Get(onAppearance,"Subtype").ConfigureAwait(false) is not Name onSubtype
                ||!Matches(onSubtype.Bytes,"Form"))
                throw FormUnsupported(c.Origin);

            if(i==0){firstOffReference=offReference;firstOnReference=onReference;}
            else{secondOffReference=offReference;secondOnReference=onReference;}
            if(firstOffReference is not null&&firstOnReference is not null
                &&secondOffReference is not null&&secondOnReference is not null
                &&(firstOffReference==firstOnReference||firstOffReference==secondOffReference
                    ||firstOffReference==secondOnReference||firstOnReference==secondOffReference
                    ||firstOnReference==secondOnReference||secondOffReference==secondOnReference))
                throw FormUnsupported(c.Origin);
        }

        int metadataOwners=0;
        for(int at=0;at<dictionary.Items.Count;at++)
        {
            var entry=dictionary.Items.ElementAt(at);c.Node();
            if(Matches(entry.Key,"Metadata"))metadataOwners++;
            else if(!FormSanitizationTextFieldKey(entry.Key)
                ||Matches(entry.Key,"DV")||Matches(entry.Key,"Opt")||Matches(entry.Key,"I"))
                throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        if(metadataOwners!=1)throw FormUnsupported(c.Origin);

        foreach(var widget in field.Widgets)
        {
            for(int at=0;at<widget.Dictionary.Items.Count;at++)
            {
                var entry=widget.Dictionary.Items.ElementAt(at);c.Node();
                if(!FormSanitizationWidgetKey(entry.Key))throw FormUnsupported(c.Origin);
                for(int previous=0;previous<at;previous++)
                {
                    c.Work();
                    if(entry.Key.AsSpan().SequenceEqual(widget.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
                }
            }
        }
        for(int at=0;at<page.Dictionary.Items.Count;at++)
        {
            var entry=page.Dictionary.Items.ElementAt(at);c.Node();
            if(FormSanitizationExcludedOwnerKey(entry.Key)||Matches(entry.Key,"Metadata"))throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(page.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }

        CaptureSanitizationFormFieldXmpMetadata(metadataReference,c.Origin);
        if(widgetMetadataReference is { } radioWidgetXmp)
            CaptureSanitizationWidgetXmp(firstWidgetReference,radioWidgetXmp,c.Origin);
        field.RemoveSanitizationXmpMetadata=true;
    }

    private async ValueTask AdmitSanitizationUnsignedSignatureFieldXmp(FormContext c,FormNode field,SourceNavigationContext pages)
    {
        var dictionary=field.Dictionary;
        if(!sanitizationMetadataSelected||pages.Pages.Count!=1||!pages.IsFlatOnePageTree
            ||c.Nodes.Count!=1||c.Widgets.Count!=1||field.Parent is not null||!field.Terminal
            ||field.Children.Count!=0||field.Widgets.Count!=1
            ||sanitizationPageMetadataOwnerOccurrences!=0||sanitizationAnnotationMetadataOwnerOccurrences!=0
            ||sourceStructure is not null
            ||!TryGet(dictionary,"FT",out var type)||type is not Name fieldType||!Matches(fieldType.Bytes,"Sig")
            ||TryGet(dictionary,"V",out _)
            ||TryGet(dictionary,"Lock",out _)||TryGet(dictionary,"SV",out _)
            ||!TryGet(dictionary,"Kids",out var kidsValue)||kidsValue is not Array {Items.Count:1} kids
            ||kids.Items[0] is not Reference kid||kid!=field.Widgets[0].Reference
            ||!TryGet(dictionary,"Metadata",out var rawMetadata)||rawMetadata is not Reference metadataReference
            ||metadataReference==field.Reference||metadataReference==kid)
            throw FormUnsupported(c.Origin);

        var widget=field.Widgets[0];var page=pages.Pages[0];var widgetDictionary=widget.Dictionary;
        Reference? widgetMetadataReference=null;
        if(TryGet(widgetDictionary,"Metadata",out var rawWidgetMetadata))
        {
            if(rawWidgetMetadata is not Reference widgetXmpReferenceValue||widgetXmpReferenceValue==metadataReference
                ||widgetXmpReferenceValue==widget.Reference||widgetXmpReferenceValue==field.Reference)
                throw FormUnsupported(c.Origin);
            widgetMetadataReference=widgetXmpReferenceValue;
        }
        if(widget.Reference==field.Reference||widget.Page!=0
            ||!TryGet(widgetDictionary,"Parent",out var rawParent)||rawParent is not Reference parent||parent!=field.Reference
            ||!TryGet(widgetDictionary,"P",out var rawPage)||rawPage is not Reference pageReference||pageReference!=page.Reference
            ||TryGet(widgetDictionary,"AS",out _)
            ||!TryGet(widgetDictionary,"AP",out var rawAppearances)
            ||await c.Resolve(rawAppearances).ConfigureAwait(false) is not Dictionary appearances
            ||appearances.Items.Count!=1||!TryGet(appearances,"N",out var rawNormal)
            ||rawNormal is not Reference)
            throw FormUnsupported(c.Origin);

        if(!TryGet(page.Dictionary,"Annots",out var rawAnnotations)
            ||await c.Resolve(rawAnnotations).ConfigureAwait(false) is not Array {Items.Count:1} annotations
            ||annotations.Items[0] is not Reference annotation||annotation!=widget.Reference
            ||TryGet(page.Dictionary,"Metadata",out _))
            throw FormUnsupported(c.Origin);

        int metadataOwners=0;
        for(int at=0;at<dictionary.Items.Count;at++)
        {
            var entry=dictionary.Items.ElementAt(at);c.Node();
            if(Matches(entry.Key,"Metadata"))metadataOwners++;
            else if(!FormSanitizationTextFieldKey(entry.Key)||Matches(entry.Key,"V"))
                throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        if(metadataOwners!=1)throw FormUnsupported(c.Origin);

        for(int at=0;at<widgetDictionary.Items.Count;at++)
        {
            var entry=widgetDictionary.Items.ElementAt(at);c.Node();
            if(!FormSanitizationWidgetKey(entry.Key)||Matches(entry.Key,"AS")
                ||Matches(entry.Key,"Metadata")&&widgetMetadataReference is null)
                throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(widgetDictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }

        for(int at=0;at<page.Dictionary.Items.Count;at++)
        {
            var entry=page.Dictionary.Items.ElementAt(at);c.Node();
            if(FormSanitizationExcludedOwnerKey(entry.Key)||Matches(entry.Key,"Metadata"))throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(page.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }

        CaptureSanitizationFormFieldXmpMetadata(metadataReference,c.Origin);
        field.RemoveSanitizationXmpMetadata=true;
        if(widgetMetadataReference is { } widgetMetadata)
            CaptureSanitizationWidgetXmp(widget.Reference,widgetMetadata,c.Origin);
    }

    private async ValueTask AdmitSanitizationPushbuttonFieldXmp(FormContext c,FormNode field,SourceNavigationContext pages)
    {
        var dictionary=field.Dictionary;
        if(!sanitizationMetadataSelected||pages.Pages.Count!=1||!pages.IsFlatOnePageTree
            ||c.Nodes.Count!=1||c.Widgets.Count!=1||field.Parent is not null||!field.Terminal
            ||field.Children.Count!=0||field.Widgets.Count!=1
            ||sanitizationPageMetadataOwnerOccurrences!=0||sanitizationAnnotationMetadataOwnerOccurrences!=0
            ||sourceStructure is not null
            ||!TryGet(dictionary,"FT",out var type)||type is not Name fieldType||!Matches(fieldType.Bytes,"Btn")
            ||!TryGet(dictionary,"Ff",out var flags)||flags is not Number {Integer:65536}
            ||TryGet(dictionary,"V",out _)||TryGet(dictionary,"DV",out _)
            ||TryGet(dictionary,"Opt",out _)
            ||!TryGet(dictionary,"Kids",out var kidsValue)||kidsValue is not Array {Items.Count:1} kids
            ||kids.Items[0] is not Reference kid||kid!=field.Widgets[0].Reference
            ||!TryGet(dictionary,"Metadata",out var rawMetadata)||rawMetadata is not Reference metadataReference
            ||metadataReference==field.Reference||metadataReference==kid)
            throw FormUnsupported(c.Origin);

        var widget=field.Widgets[0];var page=pages.Pages[0];var widgetDictionary=widget.Dictionary;
        Reference? widgetMetadataReference=null;
        if(TryGet(widgetDictionary,"Metadata",out var rawWidgetMetadata))
        {
            if(rawWidgetMetadata is not Reference widgetMetadata||widgetMetadata==metadataReference
                ||widgetMetadata==field.Reference||widgetMetadata==widget.Reference)
                throw FormUnsupported(c.Origin);
            widgetMetadataReference=widgetMetadata;
        }
        if(widget.Reference==field.Reference||widget.Page!=0
            ||!TryGet(widgetDictionary,"Parent",out var rawParent)||rawParent is not Reference parent||parent!=field.Reference
            ||!TryGet(widgetDictionary,"P",out var rawPage)||rawPage is not Reference pageReference||pageReference!=page.Reference
            ||TryGet(widgetDictionary,"AS",out _))
            throw FormUnsupported(c.Origin);

        await AdmitSanitizationPushbuttonWidgetXmp(c,field,widget,metadataReference,widgetMetadataReference).ConfigureAwait(false);
        if(!TryGet(page.Dictionary,"Annots",out var rawAnnotations)
            ||await c.Resolve(rawAnnotations).ConfigureAwait(false) is not Array {Items.Count:1} annotations
            ||annotations.Items[0] is not Reference annotation||annotation!=widget.Reference
            ||TryGet(page.Dictionary,"Metadata",out _))
            throw FormUnsupported(c.Origin);

        for(int at=0;at<dictionary.Items.Count;at++)
        {
            var entry=dictionary.Items.ElementAt(at);c.Node();
            if(Matches(entry.Key,"Metadata"))
            {
                if(entry.Value is not Reference)throw FormUnsupported(c.Origin);
            }
            else if(!FormSanitizationTextFieldKey(entry.Key)||Matches(entry.Key,"V")||Matches(entry.Key,"DV")||Matches(entry.Key,"Opt"))
                throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        for(int at=0;at<widgetDictionary.Items.Count;at++)
        {
            var entry=widgetDictionary.Items.ElementAt(at);c.Node();
            if(!FormSanitizationWidgetKey(entry.Key)
                ||Matches(entry.Key,"Metadata")&&widgetMetadataReference is null)throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(widgetDictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        for(int at=0;at<page.Dictionary.Items.Count;at++)
        {
            var entry=page.Dictionary.Items.ElementAt(at);c.Node();
            if(FormSanitizationExcludedOwnerKey(entry.Key)||Matches(entry.Key,"Metadata"))throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(page.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }

        CaptureSanitizationFormFieldXmpMetadata(metadataReference,c.Origin);
        if(widgetMetadataReference is { } pushbuttonWidgetMetadata)
            CaptureSanitizationWidgetXmp(widget.Reference,pushbuttonWidgetMetadata,c.Origin);
        field.RemoveSanitizationXmpMetadata=true;
    }

    private async ValueTask AdmitSanitizationCheckboxFieldXmp(FormContext c,FormNode field,SourceNavigationContext pages)
    {
        var dictionary=field.Dictionary;
        if(!sanitizationMetadataSelected||pages.Pages.Count!=1||!pages.IsFlatOnePageTree
            ||c.Nodes.Count!=1||c.Widgets.Count!=1||field.Parent is not null||!field.Terminal
            ||field.Children.Count!=0||field.Widgets.Count!=1
            ||sanitizationPageMetadataOwnerOccurrences!=0||sanitizationAnnotationMetadataOwnerOccurrences!=0
            ||sourceStructure is not null
            ||!TryGet(dictionary,"FT",out var type)||type is not Name fieldType||!Matches(fieldType.Bytes,"Btn")
            ||TryGet(dictionary,"Ff",out var flags)&&flags is not Number {Integer:>=0 and <=7}
            ||TryGet(dictionary,"DV",out _)
            ||!TryGet(dictionary,"Kids",out var kidsValue)||kidsValue is not Array {Items.Count:1} kids
            ||kids.Items[0] is not Reference kid||kid!=field.Widgets[0].Reference
            ||!TryGet(dictionary,"Metadata",out var rawMetadata)||rawMetadata is not Reference metadataReference
            ||metadataReference==field.Reference||metadataReference==kid)
            throw FormUnsupported(c.Origin);
        if(!TryGet(dictionary,"V",out var rawValue)||rawValue is not Name value
            ||(!Matches(value.Bytes,"Off")&&!Matches(value.Bytes,"Yes")))
            throw FormUnsupported(c.Origin);
        bool checkedState=Matches(value.Bytes,"Yes");

        var widget=field.Widgets[0];var page=pages.Pages[0];var widgetDictionary=widget.Dictionary;
        Reference? widgetMetadataReference=null;
        if(TryGet(widgetDictionary,"Metadata",out var rawWidgetMetadata))
        {
            if(rawWidgetMetadata is not Reference widgetMetadata||widgetMetadata==metadataReference
                ||widgetMetadata==field.Reference||widgetMetadata==widget.Reference)
                throw FormUnsupported(c.Origin);
            widgetMetadataReference=widgetMetadata;
        }
        if(checkedState&&widgetMetadataReference is null)throw FormUnsupported(c.Origin);
        if(widget.Reference==field.Reference||widget.Page!=0
            ||!TryGet(widgetDictionary,"Parent",out var rawParent)||rawParent is not Reference parent||parent!=field.Reference
            ||!TryGet(widgetDictionary,"P",out var rawPage)||rawPage is not Reference pageReference||pageReference!=page.Reference
            ||!TryGet(widgetDictionary,"AS",out var rawState)||rawState is not Name state
            ||(checkedState?!Matches(state.Bytes,"Yes"):!Matches(state.Bytes,"Off"))
            ||!TryGet(widgetDictionary,"AP",out var rawAppearances)
            ||await c.Resolve(rawAppearances).ConfigureAwait(false) is not Dictionary appearances
            ||appearances.Items.Count!=1||!TryGet(appearances,"N",out var rawNormal)
            ||await c.Resolve(rawNormal).ConfigureAwait(false) is not Dictionary normal
            ||normal.Items.Count!=2)
            throw FormUnsupported(c.Origin);

        Reference? off=null,yes=null;
        foreach(var pair in normal.Items)
        {
            c.Node();
            if(Matches(pair.Key,"Off"))
            {
                if(off is not null||pair.Value is not Reference offReference)throw FormUnsupported(c.Origin);
                off=offReference;
            }
            else if(Matches(pair.Key,"Yes"))
            {
                if(yes is not null||pair.Value is not Reference yesReference)throw FormUnsupported(c.Origin);
                yes=yesReference;
            }
            else throw FormUnsupported(c.Origin);
        }
        if(off is null||yes is null||off==yes||off==metadataReference||yes==metadataReference
            ||(widgetMetadataReference is { } widgetXmp&&(off==widgetXmp||yes==widgetXmp))
            ||off==widget.Reference||yes==widget.Reference||off==field.Reference||yes==field.Reference)
            throw FormUnsupported(c.Origin);

        if(!TryGet(page.Dictionary,"Annots",out var rawAnnotations)
            ||await c.Resolve(rawAnnotations).ConfigureAwait(false) is not Array {Items.Count:1} annotations
            ||annotations.Items[0] is not Reference annotation||annotation!=widget.Reference
            ||TryGet(page.Dictionary,"Metadata",out _))
            throw FormUnsupported(c.Origin);

        for(int at=0;at<dictionary.Items.Count;at++)
        {
            var entry=dictionary.Items.ElementAt(at);c.Node();
            if(Matches(entry.Key,"Metadata"))
            {
                if(entry.Value is not Reference)throw FormUnsupported(c.Origin);
            }
            else if(!FormSanitizationTextFieldKey(entry.Key)||Matches(entry.Key,"DV"))
                throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        for(int at=0;at<widgetDictionary.Items.Count;at++)
        {
            var entry=widgetDictionary.Items.ElementAt(at);c.Node();
            if(!FormSanitizationWidgetKey(entry.Key)
                ||Matches(entry.Key,"Metadata")&&widgetMetadataReference is null)throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(widgetDictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }
        for(int at=0;at<page.Dictionary.Items.Count;at++)
        {
            var entry=page.Dictionary.Items.ElementAt(at);c.Node();
            if(FormSanitizationExcludedOwnerKey(entry.Key)||Matches(entry.Key,"Metadata"))throw FormUnsupported(c.Origin);
            for(int previous=0;previous<at;previous++)
            {
                c.Work();
                if(entry.Key.AsSpan().SequenceEqual(page.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
            }
        }

        CaptureSanitizationFormFieldXmpMetadata(metadataReference,c.Origin);
        if(widgetMetadataReference is { } checkboxWidgetXmp)
            CaptureSanitizationWidgetXmp(widget.Reference,checkboxWidgetXmp,c.Origin);
        field.RemoveSanitizationXmpMetadata=true;
    }

    private async ValueTask AdmitSanitizationNonterminalFormFieldXmp(FormContext c,FormNode field,SourceNavigationContext pages,bool textField)
    {
        var dictionary=field.Dictionary;
        int childCount=field.Children.Count;
        bool crossPageTwoChildProfile=pages.Pages.Count==2&&pages.IsFlatTwoPageTree&&childCount==2;
        Reference? metadataReference=null;
        var childFieldMetadataReferences=new Reference?[childCount];
        if(TryGet(dictionary,"Metadata",out var rawMetadata))
        {
            if(rawMetadata is not Reference fieldMetadataReference)throw FormUnsupported(c.Origin);
            metadataReference=fieldMetadataReference;
        }
        if(!sanitizationMetadataSelected||!textField
            ||pages.Pages.Count!=1&&!crossPageTwoChildProfile||c.Nodes.Count!=childCount+1||field.Parent is not null||field.Terminal
            ||childCount is not (1 or 2)||field.Widgets.Count!=0
            ||sanitizationPageMetadataOwnerOccurrences!=0||sourceStructure is not null
            ||!TryGet(dictionary,"FT",out var type)||type is not Name fieldType||!Matches(fieldType.Bytes,"Tx")
            ||!TryGet(dictionary,"T",out var rootName)||rootName is not Text
            ||!TryGet(dictionary,"Kids",out var rootKidsValue)||rootKidsValue is not Array rootKids
            ||rootKids.Items.Count!=childCount
            ||metadataReference==field.Reference
            ||pages.Pages.Any(page=>page.Reference==metadataReference||TryGet(page.Dictionary,"Metadata",out _)))
            throw FormUnsupported(c.Origin);

        var annotationsByPage=new Array[pages.Pages.Count];
        if(crossPageTwoChildProfile)
        {
            for(int pageIndex=0;pageIndex<pages.Pages.Count;pageIndex++)
            {
                if(!TryGet(pages.Pages[pageIndex].Dictionary,"Annots",out var pageAnnotationsValue)
                    ||await c.Resolve(pageAnnotationsValue).ConfigureAwait(false) is not Array {Items.Count:1} pageAnnotations)
                    throw FormUnsupported(c.Origin);
                annotationsByPage[pageIndex]=pageAnnotations;
            }
        }
        else
        {
            if(!TryGet(pages.Pages[0].Dictionary,"Annots",out var annotationsValue)
                ||await c.Resolve(annotationsValue).ConfigureAwait(false) is not Array { } annotations
                ||annotations.Items.Count!=childCount)
                throw FormUnsupported(c.Origin);
            annotationsByPage[0]=annotations;
        }

        var widgets=new FormWidget[childCount];
        var children=new FormNode[childCount];
        var widgetMetadataReferences=new Reference?[childCount];
        for(int i=0;i<childCount;i++)
        {
            if(rootKids.Items[i] is not Reference childReference
                ||childReference==field.Reference||childReference==metadataReference
                ||childFieldMetadataReferences.Any(reference=>reference==childReference)
                ||i!=0&&(rootKids.Items[i-1] is not Reference previousChildReference||childReference==previousChildReference
                    ||childReference==widgets[i-1].Reference))
                throw FormUnsupported(c.Origin);
            var child=c.Nodes[field.Children[i]];
            int expectedPage=crossPageTwoChildProfile?i:0;
            if(child.Reference!=childReference||child.Parent!=field.Index||!child.Terminal
                ||child.Children.Count!=0||child.Widgets.Count!=1
                ||child.Reference==field.Reference||child.Reference==metadataReference
                ||TryGet(child.Dictionary,"FT",out _)
                ||!TryGet(child.Dictionary,"T",out var childName)||childName is not Text
                ||!TryGet(child.Dictionary,"Kids",out var childKidsValue)
                ||childKidsValue is not Array {Items.Count:1} childKids
                ||childKids.Items[0] is not Reference widgetReference
                ||widgetReference==field.Reference||widgetReference==metadataReference
                ||childFieldMetadataReferences.Any(reference=>reference==widgetReference)
                ||widgetReference==child.Reference
                ||i!=0&&children[i-1].Reference==widgetReference
                )
                throw FormUnsupported(c.Origin);

            if(TryGet(child.Dictionary,"Metadata",out var childMetadataValue))
            {
                if(childMetadataValue is not Reference childMetadataReference
                    ||childMetadataReference==metadataReference||childMetadataReference==field.Reference
                    ||childMetadataReference==child.Reference||childMetadataReference==widgetReference
                    ||childFieldMetadataReferences.Any(reference=>reference==childMetadataReference)
                    ||widgetMetadataReferences.Any(reference=>reference==childMetadataReference)
                    ||pages.Pages.Any(page=>page.Reference==childMetadataReference))
                    throw FormUnsupported(c.Origin);
                childFieldMetadataReferences[i]=childMetadataReference;
            }

            var widget=child.Widgets[0];
            int expectedAnnotation=crossPageTwoChildProfile?0:i;
            if(widget.Reference!=widgetReference||widget.Page!=expectedPage
                ||widget.Reference==field.Reference||widget.Reference==metadataReference
                ||i!=0&&widgets[i-1].Reference==widget.Reference
                ||!TryGet(widget.Dictionary,"Parent",out var parent)||parent is not Reference parentReference||parentReference!=child.Reference
                ||!TryGet(widget.Dictionary,"P",out var pageOwner)||pageOwner is not Reference pageReference||pageReference!=pages.Pages[expectedPage].Reference
                ||annotationsByPage[expectedPage].Items[expectedAnnotation] is not Reference annotationReference||annotationReference!=widget.Reference)
                throw FormUnsupported(c.Origin);
            if(TryGet(widget.Dictionary,"Metadata",out var widgetMetadataValue))
            {
                bool supportedWidgetOwner=childCount==1&&pages.Pages.Count==1
                    ||childCount==2&&(pages.Pages.Count==1||crossPageTwoChildProfile);
                if(!supportedWidgetOwner||widgetMetadataValue is not Reference widgetXmpReference
                    ||widgetXmpReference==metadataReference||widgetXmpReference==field.Reference
                    ||childFieldMetadataReferences.Any(reference=>reference==widgetXmpReference)
                    ||widgetXmpReference==child.Reference||widgetXmpReference==widget.Reference
                    ||pages.Pages.Any(page=>page.Reference==widgetXmpReference))
                    throw FormUnsupported(c.Origin);
                widgetMetadataReferences[i]=widgetXmpReference;
            }
            children[i]=child;widgets[i]=widget;
        }

        for(int widgetIndex=0;widgetIndex<childCount;widgetIndex++)
        {
            if(widgetMetadataReferences[widgetIndex] is not { } widgetXmpReference)continue;
            for(int otherIndex=0;otherIndex<childCount;otherIndex++)
            {
                if(widgetXmpReference==children[otherIndex].Reference
                    ||widgetXmpReference==widgets[otherIndex].Reference
                    ||childFieldMetadataReferences.Any(reference=>reference==widgetXmpReference)
                    ||otherIndex!=widgetIndex&&widgetXmpReference==widgetMetadataReferences[otherIndex])
                    throw FormUnsupported(c.Origin);
            }
        }

        foreach(var widget in widgets)
        {
            for(int at=0;at<widget.Dictionary.Items.Count;at++)
            {
                var entry=widget.Dictionary.Items.ElementAt(at);
                c.Node();if(!FormSanitizationWidgetKey(entry.Key))throw FormUnsupported(c.Origin);
                for(int previous=0;previous<at;previous++)
                {
                    c.Work();
                    if(entry.Key.AsSpan().SequenceEqual(widget.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
                }
            }
        }

        int metadataOwners=0;
        for(int nodeIndex=0;nodeIndex<=childCount;nodeIndex++)
        {
            var fieldNode=nodeIndex==0?field:children[nodeIndex-1];
            for(int at=0;at<fieldNode.Dictionary.Items.Count;at++)
            {
                var entry=fieldNode.Dictionary.Items.ElementAt(at);
                c.Node();
                if((ReferenceEquals(fieldNode,field)
                    ||nodeIndex>0&&childFieldMetadataReferences[nodeIndex-1] is not null)
                    &&Matches(entry.Key,"Metadata"))metadataOwners++;
                else if(!FormSanitizationTextFieldKey(entry.Key))throw FormUnsupported(c.Origin);
                for(int previous=0;previous<at;previous++)
                {
                    c.Work();
                    if(entry.Key.AsSpan().SequenceEqual(fieldNode.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
                }
            }
        }
        int childFieldMetadataOwnerCount=childFieldMetadataReferences.Count(reference=>reference is not null);
        bool hasWidgetMetadataOwner=widgetMetadataReferences.Any(reference=>reference is not null);
        // Mixed root/child or child/widget ownership is admitted only by the
        // already-bounded flat two-page profile; no new owner combination is added.
        bool combinesRootAndChildFieldMetadata=metadataReference is not null&&childFieldMetadataOwnerCount!=0;
        bool combinesChildFieldAndWidgetMetadata=childFieldMetadataOwnerCount!=0&&hasWidgetMetadataOwner;
        if(metadataOwners!=(metadataReference is null?0:1)+childFieldMetadataOwnerCount
            ||(combinesRootAndChildFieldMetadata||combinesChildFieldAndWidgetMetadata)&&!crossPageTwoChildProfile
            ||metadataReference is null&&childFieldMetadataOwnerCount==0&&!hasWidgetMetadataOwner)
            throw FormUnsupported(c.Origin);
        foreach(var page in pages.Pages)
        {
            for(int at=0;at<page.Dictionary.Items.Count;at++)
            {
                var pair=page.Dictionary.Items.ElementAt(at);
                c.Node();
                if(FormSanitizationExcludedOwnerKey(pair.Key))throw FormUnsupported(c.Origin);
                for(int previous=0;previous<at;previous++)
                {
                    c.Work();
                    if(pair.Key.AsSpan().SequenceEqual(page.Dictionary.Items.ElementAt(previous).Key))throw FormUnsupported(c.Origin);
                }
            }
        }
        if(metadataReference is { } fieldMetadata)
            CaptureSanitizationFormFieldXmpMetadata(fieldMetadata,c.Origin);
        for(int childIndex=0;childIndex<childFieldMetadataReferences.Length;childIndex++)
        {
            if(childFieldMetadataReferences[childIndex] is not { } childFieldMetadata)continue;
            CaptureSanitizationFormFieldXmpMetadata(childFieldMetadata,c.Origin);
            children[childIndex].RemoveSanitizationXmpMetadata=true;
        }
        for(int widgetIndex=0;widgetIndex<childCount;widgetIndex++)
            if(widgetMetadataReferences[widgetIndex] is { } widgetMetadata)
                CaptureSanitizationWidgetXmp(widgets[widgetIndex].Reference,widgetMetadata,c.Origin);
        field.RemoveSanitizationXmpMetadata=metadataReference is not null;
    }

    private async ValueTask AdmitSanitizationCheckboxWidgetXmp(FormContext c,FormNode field,FormWidget widget)
    {
        var fieldDictionary=field.Dictionary;
        if(TryGet(fieldDictionary,"Ff",out var rawFlags)
            &&rawFlags is not Number {Integer:>=0 and <=7})throw FormUnsupported(c.Origin);
        if(TryGet(fieldDictionary,"Opt",out var rawOptions))
        {
            if(await c.Resolve(rawOptions).ConfigureAwait(false) is not Array {Items.Count:1} options
                ||await c.Resolve(options.Items[0]).ConfigureAwait(false) is not Text option
                ||await FormText(c,option).ConfigureAwait(false)!="On")
                throw FormUnsupported(c.Origin);
        }
        if(!TryGet(fieldDictionary,"V",out var value)||value is not Name fieldValue||!Matches(fieldValue.Bytes,"Off")
            ||!TryGet(widget.Dictionary,"AS",out var appearanceState)
            ||appearanceState is not Name stateName||!Matches(stateName.Bytes,"Off")
            ||!TryGet(widget.Dictionary,"AP",out var appearanceValue)
            ||await c.Resolve(appearanceValue).ConfigureAwait(false) is not Dictionary appearances
            ||appearances.Items.Count!=1||!TryGet(appearances,"N",out var normalValue)
            ||await c.Resolve(normalValue).ConfigureAwait(false) is not Dictionary states
            ||states.Items.Count!=2)
            throw FormUnsupported(c.Origin);

        Reference? off=null,on=null;
        foreach(var pair in states.Items)
        {
            c.Node();
            if(Matches(pair.Key,"Off"))
            {
                if(off is not null||pair.Value is not Reference offReference)throw FormUnsupported(c.Origin);
                off=offReference;
            }
            else if(Matches(pair.Key,"On"))
            {
                if(on is not null||pair.Value is not Reference onReference)throw FormUnsupported(c.Origin);
                on=onReference;
            }
            else throw FormUnsupported(c.Origin);
        }
        if(off is null||on is null||off==on)throw FormUnsupported(c.Origin);
    }

    private async ValueTask AdmitSanitizationPushbuttonWidgetXmp(FormContext c,FormNode field,FormWidget widget,
        Reference metadataReference,Reference? additionalMetadataReference=null)
    {
        var fieldDictionary=field.Dictionary;var widgetDictionary=widget.Dictionary;
        if(!TryGet(fieldDictionary,"Ff",out var flags)||flags is not Number {Integer:65536}
            ||TryGet(fieldDictionary,"V",out _)||TryGet(fieldDictionary,"DV",out _)||TryGet(fieldDictionary,"Opt",out _)
            ||TryGet(widgetDictionary,"AS",out _)
            ||!TryGet(widgetDictionary,"AP",out var appearanceValue)
            ||await c.Resolve(appearanceValue).ConfigureAwait(false) is not Dictionary appearances
            ||appearances.Items.Count!=1||!TryGet(appearances,"N",out var normalAppearance)
            ||normalAppearance is not Reference appearanceReference
            ||appearanceReference==metadataReference||appearanceReference==widget.Reference
            ||appearanceReference==field.Reference
            ||additionalMetadataReference is { } additionalMetadata&&appearanceReference==additionalMetadata)
            throw FormUnsupported(c.Origin);

        var header=c.Asynchronous
            ?await ReadImportObjectAsync(appearanceReference).ConfigureAwait(false)
            :ReadImportObject(appearanceReference);
        if(!header.Stream||header.Value is not Dictionary appearance
            ||await c.Get(appearance,"Subtype").ConfigureAwait(false) is not Name subtype
            ||!Matches(subtype.Bytes,"Form"))
            throw FormUnsupported(c.Origin);
    }

    private bool FormSanitizationTextFieldKey(byte[] key)=>Matches(key,"FT")||Matches(key,"Kids")
        ||Matches(key,"T")||Matches(key,"TU")||Matches(key,"TM")||Matches(key,"Ff")||Matches(key,"V")
        ||Matches(key,"DV")||Matches(key,"DA")||Matches(key,"Q")||Matches(key,"MaxLen")||Matches(key,"Opt")
        ||Matches(key,"TI")||Matches(key,"I")||Matches(key,"RV")||Matches(key,"DS");

    private bool FormSanitizationWidgetKey(byte[] key)=>Matches(key,"Type")||Matches(key,"Subtype")
        ||Matches(key,"Rect")||Matches(key,"Contents")||Matches(key,"P")||Matches(key,"NM")
        ||Matches(key,"M")||Matches(key,"F")||Matches(key,"AP")||Matches(key,"AS")
        ||Matches(key,"Border")||Matches(key,"C")||Matches(key,"H")||Matches(key,"BS")
        ||Matches(key,"MK")||Matches(key,"OC")||Matches(key,"Parent")||Matches(key,"Metadata");

    private bool FormSanitizationExcludedOwnerKey(byte[] key)=>Matches(key,"A")||Matches(key,"AA")
        ||Matches(key,"AF")||Matches(key,"FS")||Matches(key,"StructParent")||Matches(key,"Popup")
        ||Matches(key,"IRT")||Matches(key,"RT")||Matches(key,"Dest")||Matches(key,"Measure")
        ||Matches(key,"ExData");

    private async ValueTask FormAppearanceStream(FormContext c,Value raw,Dictionary? inherited,Reference? sourceOwner=null,PdfStructureAppearanceKind? kind=null,byte[]? state=null)
    {
        c.Node();if(raw is not Reference reference)throw FormMalformed(c.Origin);
        var header=c.Asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
        if(!header.Stream || header.Value is not Dictionary form || await c.Get(form,"Subtype").ConfigureAwait(false) is not Name st || !Matches(st.Bytes,"Form"))throw FormMalformed(c.Origin);
        var previous=formAppearanceContext;
        var previousStructureOwner=structureAppearanceAdmissionOwner;
        try
        {
            structureAppearanceAdmissionOwner=sourceOwner;
            if(kind is { } actualKind)AdmitSourceStructureAppearanceSlot(reference,sourceOwner,actualKind,state);
            ResetAsyncTextProgram();ResetColorResources();ResetPatternResources();ResetTransparencyResourceGraph();patternDecodedDataBytes=0;SeedCatalogOutputIntentProfiles();
            if(c.Asynchronous)_=await ReadAsyncTextResources(inherited).ConfigureAwait(false);else _=ReadTextResources(inherited);
            formAppearanceContext=c;
            QueueTransparencyResource(reference,TryGet(form,"Resources",out _)?null:inherited,false,c.Origin);
            if(c.Asynchronous)await ValidateQueuedTransparencyResourcesAsync().ConfigureAwait(false);else ValidateQueuedTransparencyResources();
        }
        finally{formAppearanceContext=previous;structureAppearanceAdmissionOwner=previousStructureOwner;}
    }

    private async ValueTask FormDefaultAppearance(FormContext c,byte[] program,Dictionary? resources,bool choiceFontProfile=false)
    {
        c.Reserve(256);var operands=new List<string>();bool font=false;bool choiceColor=false;int matrices=0;int choiceStage=0;
        for(int at=0;at<program.Length;)
        {
            c.Work();byte ch=program[at];if(ch is 0 or 9 or 10 or 12 or 13 or 32){at++;continue;}
            if(ch=='%')
            {
                if(choiceFontProfile)throw FormUnsupported(c.Origin);
                while(at<program.Length&&program[at] is not (10 or 13)){c.Work();at++;}continue;
            }
            int start=at++;while(at<program.Length && program[at] is not (0 or 9 or 10 or 12 or 13 or 32 or 37)){c.Work();at++;}
            int length=at-start;if(length>budget.Limits.MaxTokenBytes)throw budget.Limit("MaxTokenBytes",c.Origin);
            if(choiceFontProfile)
                for(int i=start;i<at;i++){c.Work();if(program[i]>127)throw FormMalformed(c.Origin);}
            c.Reserve(64L+2L*length);var token=System.Text.Encoding.Latin1.GetString(program,start,length);
            bool numeric=double.TryParse(token,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double value)&&double.IsFinite(value);
            if(numeric||token[0]=='/'){if(operands.Count>=6)throw FormMalformed(c.Origin);c.Add(operands,token);continue;}
            c.Node();
            if(choiceFontProfile)
            {
                bool validOrder = token switch
                {
                    "Tf" => choiceStage == 0,
                    "Tc" => choiceStage == 1 && font,
                    "Tw" => (choiceStage is 1 or 2) && font,
                    "Tz" => (choiceStage is 1 or 2 or 3) && font,
                    "TL" => (choiceStage is 1 or 2 or 3 or 4) && font,
                    "Ts" => (choiceStage is 1 or 2 or 3 or 4 or 5) && font,
                    "Tr" => (choiceStage is 1 or 2 or 3 or 4 or 5 or 6) && font,
                    "Tm" => (choiceStage is 1 or 2 or 3 or 4 or 5 or 6 or 7) && font,
                    "w" => (choiceStage is 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8) && font,
                    "J" => (choiceStage is 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9) && font,
                    "j" => (choiceStage is 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10) && font,
                    "g" or "rg" or "k" => (choiceStage is 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11) && font && !choiceColor,
                    _ => false
                };
                if (!validOrder)
                    throw FormUnsupported(c.Origin);
            }
            int count=token switch {"Tf"=>2,"Tm"=>6,"rg" or "RG"=>3,"k" or "K"=>4,"Tc" or "Tw" or "Tz" or "TL" or "Tr" or "Ts" or "g" or "G" or "w" or "J" or "j" or "M" or "i"=>1,_=>-1};
            if(count<0)throw FormUnsupported(c.Origin);if(operands.Count!=count)throw FormMalformed(c.Origin);
            if(token=="Tf")
            {
                if(operands[0].Length<2||operands[0][0]!='/'||!double.TryParse(operands[1],NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var size)||size<0||size>1000)throw FormMalformed(c.Origin);
                if(choiceFontProfile&&size==0)throw FormUnsupported(c.Origin);
                if(resources is null||await c.Get(resources,"Font").ConfigureAwait(false) is not Dictionary fonts)throw FormMalformed(c.Origin);
                c.Reserve(128L+2L*operands[0].Length);var decoded=new char[operands[0].Length-1];int used=0;
                for(int i=1;i<operands[0].Length;i++)
                {
                    c.Work();char nameChar=operands[0][i];
                    if(nameChar=='#')
                    {
                        if(i+2>=operands[0].Length)throw FormMalformed(c.Origin);
                        int high=Hex(operands[0][++i]),low=Hex(operands[0][++i]);if(high<0||low<0)throw FormMalformed(c.Origin);nameChar=(char)(high*16+low);
                    }
                    if(!PdfDocEncodingData.TryDecode((byte)nameChar,out char character)||character<32||character==127||character is >= '\u0080' and <= '\u009f')throw FormUnsupported(c.Origin);decoded[used++]=character;
                }
                string resourceName=new(decoded,0,used);
                bool found=false;foreach(var p in fonts.Items)
                {string key=await FormText(c,new Name(p.Key),true).ConfigureAwait(false);c.Work(key.Length+resourceName.Length);if(string.Equals(key,resourceName,StringComparison.Ordinal)){found=true;break;}}
                if(!found)throw FormMalformed(c.Origin);font=true;
            }
            else foreach(var operand in operands)
            {
                if(!double.TryParse(operand,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number)||!double.IsFinite(number))throw FormMalformed(c.Origin);
                if((token is "g" or "G" or "rg" or "RG" or "k" or "K") && number is <0 or >1)throw FormMalformed(c.Origin);
                if(choiceFontProfile && (token is "Tc" or "Tw") && (number is < -1_000_000d or > 1_000_000d))
                    throw FormUnsupported(c.Origin);
                if(choiceFontProfile && token == "Tz" && (number is <= 0d or > 1000d))
                    throw FormUnsupported(c.Origin);
                if(choiceFontProfile && (token is "TL" or "Ts") && (number is < -1_000_000d or > 1_000_000d))
                    throw FormUnsupported(c.Origin);
                if(choiceFontProfile && token == "Tm" && (number is < -1_000_000d or > 1_000_000d))
                    throw FormUnsupported(c.Origin);
                if(choiceFontProfile && token == "w" && number > 1_000_000d)
                    throw FormUnsupported(c.Origin);
                if(token is "Tr" or "J" or "j")
                {if(number!=Math.Truncate(number)||number<0||number>(token=="Tr"?7:2))throw FormMalformed(c.Origin);}
                if(token is "w" or "M" && number<0)throw FormMalformed(c.Origin);
            }
            if(choiceFontProfile)
            {
                choiceStage = token switch
                {
                    "Tf" => 1, "Tc" => 2, "Tw" => 3, "Tz" => 4, "TL" => 5, "Ts" => 6, "Tr" => 7,
                    "Tm" => 8, "w" => 9, "J" => 10, "j" => 11, "g" or "rg" or "k" => 12, _ => choiceStage
                };
                if(token is "g" or "rg" or "k")choiceColor=true;
            }
            if(token=="Tm" && ++matrices>1)throw FormUnsupported(c.Origin);operands.Clear();
        }
        if(operands.Count!=0||!font||choiceFontProfile&&choiceStage!=12||choiceFontProfile&&!choiceColor)throw FormMalformed(c.Origin);
        static int Hex(char ch)=>ch is >= '0' and <= '9'?ch-'0':ch is >= 'A' and <= 'F'?ch-'A'+10:ch is >= 'a' and <= 'f'?ch-'a'+10:-1;
    }
}
