namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // The owned state keeps RoleMap in ordinal key order. Save/authoring can
    // share this actual 1.7 meaning policy using their own operation callbacks.
    private static Func<string,string,bool> CreateStructureRoleMeaningValidator(StructureResourceLimits limits,
        PdfStructureRoleMapping[] map,Action<long> reserve,Action<long> charge,Action check,string operation)
    {
        limits.Validate();var c=new StructureImportContext(limits,reserve,charge,check,operation);c.Reserve(256);
        var compare=new StructureImportStringComparer(c);
        for(int i=1;i<map.Length;i++)
        {c.Work();if(compare.Compare(map[i-1].Role,map[i].Role)>=0)throw new InvalidOperationException("Invalid retained structure role order.");}
        return (role,expected)=>
        {
            try{StructureImportMeaning(c,map,role,expected);return true;}
            catch(PdfException failure)when(failure.Code=="UnsupportedFeature"&&failure.FeatureId=="PDF-055"
                &&failure.Data["PdfLibrary.UnsupportedBoundary"] is "I46-structure-role-map-merge")
            {return false;}
        };
    }

    private sealed class StructureImportStringComparer(StructureImportContext context) : IComparer<string>
    {
        public int Compare(string? left,string? right)
        {
            context.Work();if(left is null)return right is null?0:-1;if(right is null)return 1;
            for(int i=0;i<Math.Min(left.Length,right.Length);i++){context.Work();int compare=left[i].CompareTo(right[i]);if(compare!=0)return compare;}
            return left.Length.CompareTo(right.Length);
        }
    }
    private sealed class StructureImportByteComparer(StructureImportContext context) : IComparer<byte[]>
    {
        public int Compare(byte[]? left,byte[]? right)
        {
            context.Work();if(left is null)return right is null?0:-1;if(right is null)return 1;
            for(int i=0;i<Math.Min(left.Length,right.Length);i++){context.Work();int compare=left[i].CompareTo(right[i]);if(compare!=0)return compare;}
            return left.Length.CompareTo(right.Length);
        }
    }
    private static string? StructureImportText(StructureImportContext c,string? text)
    {
        if(text is null)return null;c.Node();long bytes=0;
        for(int i=0;i<text.Length;i++)
        {
            c.Work();int scalar=text[i];
            if(char.IsHighSurrogate(text[i])){c.Work();if(++i>=text.Length||!char.IsLowSurrogate(text[i]))throw new InvalidOperationException("Invalid detached structure text.");scalar=65536;}
            else if(char.IsLowSurrogate(text[i]))throw new InvalidOperationException("Invalid detached structure text.");
            bytes+=scalar<128?1:scalar<2048?2:scalar<65536?3:4;
        }
        c.Text(bytes);c.Reserve(64L+2L*text.Length);return text;
    }
    private void StructureImportClaims(StructureImportContext c,PdfStructure source,AuthoredStructureState state,int priorPages,StructureImportPlan plan)
    {
        var compare=new StructureImportStringComparer(c);
        if(priorPages!=0&&source.MarkInfo?.Marked==true&&authoredStructure?.MarkInfo?.Marked!=true)throw c.Unsupported("I46-structure-coverage-merge");
        bool present=authoredStructure is not null;
        if(present&&compare.Compare(state.DocumentLanguage,source.DocumentLanguage)!=0)throw c.Unsupported("I46-structure-language-merge");
        if(present&&!SameMark(state.MarkInfo,source.MarkInfo))throw c.Unsupported("I46-structure-mark-info-merge");
        plan.Language=present?state.DocumentLanguage:StructureImportText(c,source.DocumentLanguage);
        if(present)plan.MarkInfo=state.MarkInfo;
        else if(source.MarkInfo is { } mark)
        {c.Node(4);c.Reserve(96);plan.MarkInfoNodes=4;plan.MarkInfoStorage=96;plan.MarkInfo=new(mark.Marked,mark.Suspects,mark.UserProperties);}
        bool SameMark(PdfStructureMarkInfo? left,PdfStructureMarkInfo? right)
        {c.Work(4);return left is null?right is null:right is not null&&left.Marked==right.Marked&&left.Suspects==right.Suspects&&left.UserProperties==right.UserProperties;}
    }
    private PdfStructureRoleMapping[] StructureImportRoles(StructureImportContext c,PdfStructure source,AuthoredStructureState state)
    {
        c.Reserve(160);var compare=new StructureImportStringComparer(c);var merged=new SortedDictionary<string,PdfStructureRoleMapping>(compare);
        foreach(var mapping in state.RoleMap){c.Work();c.Reserve(128);merged.Add(mapping.Role,mapping);}
        foreach(var mapping in source.RoleMap)
        {
            c.Work();if(merged.TryGetValue(mapping.Role,out var previous))
            {if(compare.Compare(previous.MappedRole,mapping.MappedRole)!=0)throw c.Unsupported("I46-structure-role-map-merge");continue;}
            string role=StructureImportText(c,mapping.Role)!,target=StructureImportText(c,mapping.MappedRole)!;
            c.Node();c.Reserve(224);merged.Add(role,new PdfStructureRoleMapping(role,target));
        }
        var result=c.Array<PdfStructureRoleMapping>(merged.Count,IntPtr.Size);int at=0;
        foreach(var mapping in merged.Values){c.Work();result[at++]=mapping;}return result;
    }
    private static void StructureImportMeaning(StructureImportContext c,PdfStructureRoleMapping[] map,string original,string expected)
    {
        c.Reserve(64);var visited=new List<string>();var compare=new StructureImportStringComparer(c);string current=original;bool first=true;
        while(true)
        {
            c.Depth(visited.Count+1);bool standard=StructureImportStandardRole(current);
            if(!first&&standard)break;
            foreach(string prior in visited)if(compare.Compare(prior,current)==0)throw c.Unsupported("I46-structure-role-map-merge");
            c.Add(visited,current);int low=0,high=map.Length-1;string? next=null;
            while(low<=high)
            {c.Work();int mid=low+(high-low)/2,order=compare.Compare(map[mid].Role,current);if(order==0){next=map[mid].MappedRole;break;}if(order<0)low=mid+1;else high=mid-1;}
            if(next is null){if(!standard)throw c.Unsupported("I46-structure-role-map-merge");break;}
            current=next;first=false;
        }
        if(compare.Compare(current,expected)!=0)throw c.Unsupported("I46-structure-role-map-merge");
    }
    private static bool StructureImportStandardRole(string role)=>role.Length<=10&&role is ("Document" or "Part" or "Art" or "Sect" or "Div" or "BlockQuote" or "Caption" or "TOC" or "TOCI" or "Index" or "NonStruct" or "Private"
        or "P" or "H" or "H1" or "H2" or "H3" or "H4" or "H5" or "H6" or "L" or "LI" or "Lbl" or "LBody" or "Table" or "TR" or "TH" or "TD" or "THead" or "TBody" or "TFoot"
        or "Span" or "Quote" or "Note" or "Reference" or "BibEntry" or "Code" or "Link" or "Annot" or "Ruby" or "RB" or "RT" or "RP" or "Warichu" or "WT" or "WP" or "Figure" or "Formula" or "Form");

    private static AuthoredStructureMetadata StructureImportMetadata(StructureImportContext c,PdfStructureElementInfo source)
    {
        long nodes=c.Nodes,bytes=c.TextBytes;
        string role=StructureImportText(c,source.Role)!,resolved=StructureImportText(c,source.ResolvedStandardRole)!;
        string? title=StructureImportText(c,source.Title),language=StructureImportText(c,source.Language),
            alternate=StructureImportText(c,source.AlternateDescription),actual=StructureImportText(c,source.ActualText),expanded=StructureImportText(c,source.ExpandedText);
        byte[]? id=null;
        if(source.ElementId is { } identifier)
        {
            c.Node();c.Text(identifier.Count);id=c.Array<byte>(identifier.Count,1);
            for(int i=0;i<id.Length;i++){c.Work();id[i]=identifier[i];}
        }
        PdfStructureTableAttributesInfo? table=null;
        if(source.Attributes is { } attachments)
            foreach(var entry in attachments.Entries)
            {
                c.Work();
                if(entry.AttributeObject is not PdfStructureTableAttributesInfo candidate)continue;
                if(table is not null)throw c.Unsupported("I46-duplicate-direct-table-attributes");
                table=candidate;
            }
        byte[][]? headers=null;
        if(table?.Headers is { } sourceHeaders)
        {
            c.Node(checked(2L*sourceHeaders.Count));headers=c.Array<byte[]>(sourceHeaders.Count,IntPtr.Size);
            for(int i=0;i<headers.Length;i++)
            {
                var header=sourceHeaders[i];c.Text(header.Count);headers[i]=c.Array<byte>(header.Count,1);
                for(int j=0;j<headers[i].Length;j++){c.Work();headers[i][j]=header[j];}
            }
        }
        string? tableSummary=StructureImportText(c,table?.Summary);
        int tableProperties=TableAttributePropertyCount(table);
        long tableNodes=TableAttributeNodeCount(tableProperties);
        c.Reserve(256);return new AuthoredStructureMetadata(role,resolved,title,language,alternate,actual,expanded,id,
            table?.Scope,headers,table?.RowSpan,table?.ColSpan,tableSummary,checked(c.Nodes-nodes+tableNodes),c.TextBytes-bytes);
    }
}
