namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void BuildAuthoredTextField(FormAuthoringCandidate c,PdfTextFieldDefinition definition)
    {
        const string parameter="form";
        var operation=c.Operation;var terminal=BeginAuthoredField(c,definition);
        const uint allowed=7u|(1u<<12)|(1u<<13)|(1u<<20)|(1u<<22)|(1u<<23)|(1u<<24);
        uint flags=(uint)definition.Flags;
        if((flags&~allowed)!=0)throw new ArgumentException("Invalid text field flags.",parameter);
        if(definition.MaximumLength is <=0)throw new ArgumentOutOfRangeException(parameter);
        bool multiline=(flags&(1u<<12))!=0,password=(flags&(1u<<13))!=0,comb=(flags&(1u<<24))!=0;
        if(comb&&(definition.MaximumLength is null||(flags&((1u<<12)|(1u<<13)|(1u<<20)))!=0))throw new ArgumentException("Comb requires a length and compatible text flags.",parameter);
        if(password&&(!string.IsNullOrEmpty(definition.Value)||!string.IsNullOrEmpty(definition.DefaultValue)))throw new ArgumentException("Password values must be absent or empty.",parameter);
        string? value=c.Optional(definition.Value),defaults=c.Optional(definition.DefaultValue);
        ValidateValue(value);ValidateValue(defaults);
        if(definition.Quadding is <PdfFormQuadding.Left or >PdfFormQuadding.Right)throw new ArgumentOutOfRangeException(parameter);
        var rich=PrepareAuthoredRichText(c,definition);if(rich is not null)flags|=1u<<25;
        int? maximum=definition.MaximumLength;var quadding=definition.Quadding;
        byte[] appearance=BuildAuthoredDefaultAppearance(c,definition.TextStyle);
        var (infos,natives)=BuildAuthoredWidgets(c,terminal,definition.Widgets);
        string? alternate=c.Optional(definition.AlternateName),mapping=c.Optional(definition.MappingName);
        var entries=new List<CopiedPdfEntry>();c.Entry(entries,"FT",c.Name("Tx"));c.Entry(entries,"Ff",c.Number(flags));
        if(alternate is not null)c.Entry(entries,"TU",c.TextValue(alternate));if(mapping is not null)c.Entry(entries,"TM",c.TextValue(mapping));
        if(value is not null)c.Entry(entries,"V",c.TextValue(value));if(defaults is not null)c.Entry(entries,"DV",c.TextValue(defaults));
        if(rich is not null){c.Entry(entries,"RV",c.TextValue(rich.Xml));c.Entry(entries,"DS",c.TextValue(rich.DefaultStyle));}
        if(maximum is { } maxLength)c.Entry(entries,"MaxLen",c.Number(maxLength));
        c.Node();c.Reserve(128);c.Entry(entries,"DA",new(CopiedPdfKind.String,bytes:appearance));c.Entry(entries,"Q",c.Number((int)definition.Quadding));
        FinishAuthoredField(c,terminal,entries,infos,natives,(index,full)=>new PdfTextFieldInfo(index,full,alternate,mapping,flags,infos,value,defaults,maximum,rich,appearance,quadding));
        void ValidateValue(string? text)
        {
            if(text is null)return;int scalars=0;
            for(int i=0;i<text.Length;i++)
            {
                operation.Charge(1);if(!multiline&&text[i] is '\r' or '\n')throw new ArgumentException("A single-line value cannot contain line breaks.",parameter);
                if(char.IsHighSurrogate(text[i])){i++;operation.Charge(1);}scalars++;
            }
            if(definition.MaximumLength is { } max&&scalars>max)throw new ArgumentException("A value exceeds MaximumLength.",parameter);
        }
    }
}
