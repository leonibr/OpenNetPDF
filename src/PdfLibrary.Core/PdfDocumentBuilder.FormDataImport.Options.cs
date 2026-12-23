namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private PdfFormAppearanceOptions? SnapshotFormImportAppearances(PdfFormAppearanceOptions? source,FormDataImportBudget budget)
    {
        if(source is null)return null;
        if(source.FieldNames is not null)throw Bad();
        bool replace=source.ReplaceNativeAppearance;
        var styles=source.Styles??throw Bad();int count=styles.Count;
        if(count<0||count>budget.MaxNodes)throw budget.Limit("MaxNodes");
        if(count>options.MaxFormNodes)throw ContentLimit("MaxFormNodes",budget.Operation);
        var copy=budget.Array<PdfFormAppearanceStyle>(count,IntPtr.Size);
        for(int i=0;i<count;i++)
        {
            budget.Node();var style=styles[i]??throw Bad();string name=Text(style.FullName);
            for(int j=0;j<i;j++)if(budget.Equal(name,copy[j].FullName)&&copy[j].WidgetIndex==style.WidgetIndex)throw Bad();
            int? widget=style.WidgetIndex;if(widget<0||!Enum.IsDefined(style.BaseDirection)||!Enum.IsDefined(style.Profile))throw Bad();
            PdfFormFieldInfo? target=null;
            if(FormSnapshotForOperation() is { } form)foreach(var field in form.Fields)
            {budget.Node();if(budget.Equal(field.FullName,name)){if(target is not null)throw Bad();target=field;}}
            if(target is null||widget is { } widgetIndex&&widgetIndex>=target.Widgets.Count)throw Bad();
            var text=style.TextStyle;PdfFormTextStyle? ownedText=null;
            if(text is not null)
            {
                Font(text.Font);if(text.FontSize is <0 or >1000||text.Red is <0 or >1||text.Green is <0 or >1||text.Blue is <0 or >1)throw Bad();
                budget.Reserve(128);ownedText=new(text.Font,text.FontSize,text.Red,text.Green,text.Blue);
            }
            var fallback=Fonts(style.FallbackFonts);
            var bold=OptionalFont(style.BoldFont);var italic=OptionalFont(style.ItalicFont);var both=OptionalFont(style.BoldItalicFont);
            string? family=style.RichTextFontFamily is { } declared?Text(declared):null;
            PdfParagraphFontSpan[]? spans=null;
            if(style.FontSpans is { } spanSource)
            {
                int n=spanSource.Count;if(n<0||n>budget.MaxNodes)throw budget.Limit("MaxNodes");
                if(n>options.MaxFormNodes)throw ContentLimit("MaxFormNodes",budget.Operation);
                spans=budget.Array<PdfParagraphFontSpan>(n,IntPtr.Size);
                for(int s=0;s<n;s++)
                {
                    budget.Node();var span=spanSource[s]??throw Bad();
                    if(span.Utf16Start<0||span.Utf16Length<=0||span.Utf16Start>int.MaxValue-span.Utf16Length||!Enum.IsDefined(span.Profile))throw Bad();
                    Font(span.Font);var spanFallback=Fonts(span.FallbackFonts);budget.Reserve(128);
                    spans[s]=new(){Utf16Start=span.Utf16Start,Utf16Length=span.Utf16Length,Font=span.Font,Profile=span.Profile,FallbackFonts=Array.AsReadOnly(spanFallback)};
                }
                budget.Reserve(64);
            }
            budget.Reserve(256);copy[i]=new(name){WidgetIndex=widget,TextStyle=ownedText,BaseDirection=style.BaseDirection,Profile=style.Profile,
                FallbackFonts=Array.AsReadOnly(fallback),BoldFont=bold,ItalicFont=italic,BoldItalicFont=both,RichTextFontFamily=family,
                FontSpans=spans is null?null:Array.AsReadOnly(spans)};
        }
        budget.Reserve(128);return new(){ReplaceNativeAppearance=replace,Styles=Array.AsReadOnly(copy)};

        string Text(string value)
        {
            if(value is null)throw Bad();long bytes=0;
            for(int i=0;i<value.Length;i++)
            {
                budget.Work();int scalar=value[i];
                if(char.IsHighSurrogate(value[i])){budget.Work();if(++i>=value.Length||!char.IsLowSurrogate(value[i]))throw Bad();scalar=65536;}
                else if(char.IsLowSurrogate(value[i]))throw Bad();
                bytes+=scalar<128?1:scalar<2048?2:scalar<65536?3:4;
            }
            budget.Text(bytes);budget.Reserve(64L+2L*value.Length);
            return string.Create(value.Length,(Text:value,Budget:budget),static(buffer,state)=>
            {for(int at=0;at<buffer.Length;at+=1024){int n=Math.Min(1024,buffer.Length-at);state.Budget.Work(n);state.Text.AsSpan(at,n).CopyTo(buffer.Slice(at,n));}});
        }
        PdfFont? OptionalFont(PdfFont? font){if(font is not null)Font(font);return font;}
        void Font(PdfFont? font)
        {
            bool found=false;foreach(var registered in fonts){budget.Work();if(ReferenceEquals(registered,font)){found=true;break;}}
            if(font is null||!found||!ReferenceEquals(font.Owner,this))throw Bad();_ =font.Program;
        }
        PdfFont[] Fonts(IReadOnlyList<PdfFont>? sourceFonts)
        {
            if(sourceFonts is null)throw Bad();int n=sourceFonts.Count;if(n<0||n>7)throw Bad();var result=budget.Array<PdfFont>(n,IntPtr.Size);
            for(int j=0;j<n;j++){budget.Node();var font=sourceFonts[j];Font(font);result[j]=font;}budget.Reserve(64);return result;
        }
        static ArgumentException Bad()=>new("Invalid appearance options or foreign font.","options");
    }
}
