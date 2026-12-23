namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void BuildAuthoredChoiceField(FormAuthoringCandidate c,PdfFormFieldDefinition definition)
    {
        const string parameter="form";
        var operation=c.Operation;var terminal=BeginAuthoredField(c,definition);
        var combo=definition as PdfComboBoxFieldDefinition;var list=definition as PdfListBoxFieldDefinition;
        if(combo is null&&list is null)throw new ArgumentException("Invalid choice field.",parameter);
        bool editable=combo?.Editable??false,multiple=list?.MultiSelect??false;
        const uint allowed=7u|(1u<<19)|(1u<<22)|(1u<<26);
        uint flags=(uint)definition.Flags;
        if((flags&~allowed)!=0||((flags&(1u<<22))!=0&&!editable))throw new ArgumentException("Invalid choice field flags.",parameter);
        flags|=combo is not null?(1u<<17)|(editable?1u<<18:0):multiple?1u<<21:0;
        var quadding=combo?.Quadding??list!.Quadding;
        if(quadding is <PdfFormQuadding.Left or >PdfFormQuadding.Right)throw new ArgumentOutOfRangeException(parameter);
        var inputOptions=combo?.Options??list!.Options;
        ArgumentNullException.ThrowIfNull(inputOptions,parameter);
        int optionCount=inputOptions.Count;
        if(optionCount<0)throw new ArgumentException("Invalid option collection.",parameter);
        c.Option(optionCount);var choices=c.Array<PdfFormChoiceOption>(optionCount);
        var nativeOptions=c.Array<CopiedPdfValue>(optionCount);
        for(int i=0;i<optionCount;i++)
        {
            operation.Charge(1);var option=inputOptions[i]??throw new ArgumentException("Null choice option.",parameter);
            string export=c.Text(option.ExportValue),display=c.Text(option.DisplayText);
            if(i>0&&(flags&(1u<<19))!=0)
            {
                operation.Charge(choices[i-1].DisplayText.Length+display.Length);
                if(string.CompareOrdinal(choices[i-1].DisplayText,display)>0)throw new ArgumentException("Sorted choices must already be in ordinal display order.",parameter);
            }
            c.Node();c.Reserve(128);choices[i]=new(export,display);
            var pair=c.Array<CopiedPdfValue>(2);pair[0]=c.TextValue(export);pair[1]=c.TextValue(display);
            nativeOptions[i]=c.ArrayValue(pair);
        }
        string? alternate=c.Optional(definition.AlternateName),mapping=c.Optional(definition.MappingName);
        var entries=new List<CopiedPdfEntry>();c.Entry(entries,"FT",c.Name("Ch"));c.Entry(entries,"Ff",c.Number(flags));
        if(alternate is not null)c.Entry(entries,"TU",c.TextValue(alternate));if(mapping is not null)c.Entry(entries,"TM",c.TextValue(mapping));
        c.Entry(entries,"Opt",c.ArrayValue(nativeOptions));
        byte[] appearance=BuildAuthoredDefaultAppearance(c,combo?.TextStyle??list!.TextStyle);
        var (infos,natives)=BuildAuthoredWidgets(c,terminal,combo is not null?combo.Widgets:list!.Widgets);
        c.Node();c.Reserve(128);c.Entry(entries,"DA",new(CopiedPdfKind.String,bytes:appearance));c.Entry(entries,"Q",c.Number((int)quadding));
        if(combo is not null)
        {
            string? value=c.Optional(combo.Value),defaults=c.Optional(combo.DefaultValue);
            ValidateCombo(value);ValidateCombo(defaults);
            if(value is not null){c.Option();c.Entry(entries,"V",c.TextValue(value));}
            if(defaults is not null){c.Option();c.Entry(entries,"DV",c.TextValue(defaults));}
            FinishAuthoredField(c,terminal,entries,infos,natives,(index,full)=>new PdfComboBoxFieldInfo(index,full,alternate,mapping,flags,infos,choices,value,defaults,appearance,quadding));
        }
        else
        {
            int top=list!.TopIndex;
            if(top<0||(optionCount==0?top!=0:top>=optionCount))throw new ArgumentOutOfRangeException(parameter);
            int[] selected=CopyIndexes(list.SelectedIndexes),defaults=CopyIndexes(list.DefaultSelectedIndexes);
            string[]? value=Values(selected,"V"),defaultValues=Values(defaults,"DV");
            if(multiple||selected.Length!=0)
            {
                c.Option(selected.Length);var indexes=c.Array<CopiedPdfValue>(selected.Length);
                for(int i=0;i<indexes.Length;i++){operation.Charge(1);indexes[i]=c.Number(selected[i]);}
                c.Entry(entries,"I",c.ArrayValue(indexes));
            }
            c.Entry(entries,"TI",c.Number(top));
            FinishAuthoredField(c,terminal,entries,infos,natives,(index,full)=>new PdfListBoxFieldInfo(index,full,alternate,mapping,flags,infos,choices,value,defaultValues,selected,defaults,top,appearance,quadding));
        }

        void ValidateCombo(string? value)
        {
            if(value is null||editable)return;
            int matches=0;
            foreach(var option in choices)
            {
                operation.Charge(option.DisplayText.Length+value.Length);
                if(string.Equals(option.DisplayText,value,StringComparison.Ordinal))matches++;
            }
            if(matches!=1)throw new ArgumentException("A noneditable combo value must identify one displayed option.",parameter);
        }
        int[] CopyIndexes(IReadOnlyList<int> source)
        {
            ArgumentNullException.ThrowIfNull(source,parameter);int count=source.Count;
            if(count<0||(!multiple&&count>1))throw new ArgumentException("Invalid choice selection count.",parameter);
            c.Option(count);var result=c.Array<int>(count,4);
            for(int i=0;i<count;i++)
            {
                operation.Charge(1);int value=source[i];
                if(value<0||value>=optionCount||(i>0&&value<=result[i-1]))throw new ArgumentException("Choice indices must be sorted, unique and in range.",parameter);
                result[i]=value;
            }
            return result;
        }
        string[]? Values(int[] indexes,string key)
        {
            if(indexes.Length==0)return null;
            var values=c.Array<string>(indexes.Length);var native=c.Array<CopiedPdfValue>(indexes.Length);
            for(int i=0;i<indexes.Length;i++)
            {operation.Charge(1);values[i]=choices[indexes[i]].DisplayText;native[i]=c.TextValue(values[i]);}
            c.Entry(entries,key,native.Length==1?native[0]:c.ArrayValue(native));return values;
        }
    }
}
