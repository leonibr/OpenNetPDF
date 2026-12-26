namespace OpenNetPdf;

internal sealed partial class SvgCssCascade
{
    internal async ValueTask PrepareResources(Func<string,string?,ValueTask<string>> rewrite)
    {
        for(var rule=rules;rule is not null;rule=rule.Next)await Prepare(rule.Declarations).ConfigureAwait(false);
        if(inline is not null)foreach(var entry in inline)await Prepare(entry.Value).ConfigureAwait(false);
        async ValueTask Prepare(Declaration? first)
        {
            for(var item=first;item is not null;item=item.Next)
            {
                budget.Work(1);if(item.Prepared)continue;
                if(item.Name is "fill" or "stroke" or "clip-path" or "mask" or "marker-start" or "marker-mid" or "marker-end")
                    item.Value=await rewrite(item.Value,item.Origin).ConfigureAwait(false);
                item.Prepared=true;
            }
        }
    }
    internal static (string Reference,string Tail)? ResourceUrl(string value,SvgImportBudget budget)
    {
        if(!value.TrimStart().StartsWith("url(",StringComparison.OrdinalIgnoreCase))return null;
        var reader=new CssReader(value,budget);if(reader.Identifier(true)!="url")throw budget.Malformed("SvgCssUrl");reader.Expect('(');
        string reference=reader.Url();reader.Expect(')');budget.Reserve(64L+2L*(value.Length-reader.Position));
        return(reference,value[reader.Position..]);
    }
    internal static (List<string> References,string Remainder) Imports(string text,SvgImportBudget budget)
    {
        var reader=new CssReader(text,budget);var imports=new List<string>();bool charset=false;
        while(true)
        {
            reader.DocumentTrivia();if(!reader.Take('@'))break;string keyword=reader.Identifier(true);
            if(keyword=="charset"&&!charset&&imports.Count==0)
            {charset=true;if(reader.Quoted().Length==0)throw budget.Malformed("SvgCssEncoding");reader.Expect(';');continue;}
            if(keyword!="import")throw budget.Unsupported("SvgCssAtRule");
            string reference;
            if(reader.At('\'')||reader.At('"'))reference=reader.Quoted();
            else{if(reader.Identifier(true)!="url")throw budget.Malformed("SvgCssImport");reader.Expect('(');reference=reader.Url();reader.Expect(')');}
            if(!reader.At(';')){if(reader.Identifier(true)!="all")throw budget.Unsupported("SvgCssAtRule");}
            reader.Expect(';');
            if(imports.Count==imports.Capacity){int capacity=Math.Max(4,checked(imports.Capacity*2));budget.Reserve(64L+8L*capacity);imports.Capacity=capacity;}
            budget.Work(1);imports.Add(reference);
        }
        budget.Work(reader.Position);budget.CssBytes(System.Text.Encoding.UTF8.GetByteCount(text.AsSpan(0,reader.Position)));
        budget.Work(text.Length-reader.Position);budget.Reserve(64L+2L*(text.Length-reader.Position));return(imports,text[reader.Position..]);
    }
}
