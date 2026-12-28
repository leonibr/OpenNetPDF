namespace OpenNetPdf;

internal sealed class RedactionTextPlan(RedactionBudget budget,string[] matches) : IDisposable
{
    private readonly record struct Key(long Object,int Generation,long Offset);
    private readonly List<PdfRedactionOperator> commands=[];
    private readonly HashSet<Key> selected=[];
    private readonly HashSet<int> fonts=[];
    private readonly HashSet<PdfRedactionText> direct=new(ReferenceEqualityComparer.Instance);
    internal long MatchedOccurrences { get; private set; }
    internal long RemovedShows { get; private set; }
    internal int RetiredFonts=>fonts.Count;
    internal int Requests=>matches.Length;
    internal void Observe(PdfRedactionOperator command)
    {if(command.Text is {Show:true})budget.PaintUnit();Add(commands,command);}
    private static Key Identity(PdfRedactionOperator command)=>new(command.SourceObject,command.Generation,command.SourceOffset);
    internal bool IsRemoved(PdfRedactionOperator command)=>selected.Contains(Identity(command));
    internal bool IsCollateral(PdfRedactionOperator command)=>command.Text is {Show:true} text&&IsRemoved(command)&&!direct.Contains(text);

    internal void Prepare(PdfRedactionCandidate candidate)
    {
        var run=new List<PdfRedactionOperator>();
        var actual=new List<PdfRedactionOperator>();bool inside=false,actualSelected=false;
        int lastPage=-1;
        foreach(var command in commands)
        {
            budget.Work(1);
            if(lastPage!=command.PageIndex){Flush();if(inside)throw budget.Unsupported("I63-semantic-closure");lastPage=command.PageIndex;}
            var text=command.Text;
            if(text is {ActualStart:true})
            {
                Flush();if(inside)throw budget.Unsupported("I63-semantic-closure");inside=true;actualSelected=false;
                Add(actual,command);continue;
            }
            if(inside)
            {
                if(text is null)throw budget.Unsupported("I63-semantic-closure");
                Add(actual,command);
                if(text.Show)Add(run,command);else Flush();
                if(text.ActualEnd)
                {
                    Match(actual[0].Text!.Decoded,(_,_)=>actualSelected=true);
                    if(actualSelected)foreach(var unit in actual)Select(unit);
                    actual.Clear();inside=false;
                }
                continue;
            }
            if(text is {ActualEnd:true})throw budget.Unsupported("I63-semantic-closure");
            if(text is {Show:true})Add(run,command);else Flush();
        }
        Flush();if(inside)throw budget.Unsupported("I63-semantic-closure");
        // Physical program aliases always select the same indivisible show.
        foreach(var command in commands)
        {budget.Work(1);if(command.Text is {Show:true} text&&IsRemoved(command)){fonts.Add(text.Font);RemovedShows++;}}
        foreach(var command in commands)
        {
            budget.Work(1);
            if(command.Text is {Show:true,Decoded.Length:0} empty&&fonts.Contains(empty.Font))Select(command,false);
            if(command.Text is {Show:true} text&&fonts.Contains(text.Font)&&!IsRemoved(command))
                throw budget.Unsupported("I63-font-closure");
            if(command.Text is {FontSelection:true} selection&&fonts.Contains(selection.Font))Select(command,false);
        }
        RemovedShows=0;
        foreach(var command in commands){budget.Work(1);if(command.Text is {Show:true}&&IsRemoved(command))RemovedShows++;}
        var bindings=new List<PdfRedactionFontBinding>();
        foreach(var command in commands)
        {
            budget.Work(1);
            if(command.Text is not {FontSelection:true} text||!fonts.Contains(text.Font))continue;
            budget.Reserve(128);bindings.Add(new(command.PageIndex,text.FontName,text.FontSource));
        }
        candidate.PruneFonts(bindings.ToArray());bindings.Clear();run.Clear();actual.Clear();

        void Flush()
        {
            if(run.Count==0)return;
            int length=0;foreach(var unit in run)
            {budget.Work(1);if(unit.Text!.Decoded.Length>Array.MaxLength-length)throw budget.Limit("MaxTextCodeUnits");length+=unit.Text.Decoded.Length;}
            budget.Reserve(64L+2L*length);budget.Work(2L*length);var all=new char[length];int offset=0;
            foreach(var unit in run){budget.Work(unit.Text!.Decoded.Length);unit.Text.Decoded.CopyTo(all,offset);offset+=unit.Text.Decoded.Length;}
            try{Match(all,(start,end)=>
            {
                if(inside){actualSelected=true;return;}
                int at=0;foreach(var unit in run)
                {budget.Work(1);int next=checked(at+unit.Text!.Decoded.Length);if(at<end&&start<next)Select(unit);at=next;}
            });}
            finally{Array.Clear(all);run.Clear();}
        }
    }
    private void Match(char[] text,Action<int,int> found)
    {
        foreach(var match in matches)
        {
            for(int start=0;start<=text.Length-match.Length;start++)
            {
                bool equal=true;
                for(int i=0;i<match.Length;i++){budget.Work(1);if(text[start+i]!=match[i]){equal=false;break;}}
                if(!equal)continue;MatchedOccurrences++;found(start,checked(start+match.Length));
            }
        }
    }
    private void Select(PdfRedactionOperator command,bool matched=true)
    {budget.Reserve(256);budget.Edge(1);selected.Add(Identity(command));if(matched&&command.Text is {} text)direct.Add(text);}
    private void Add(List<PdfRedactionOperator> list,PdfRedactionOperator command)
    {
        if(list.Count==list.Capacity)
        {
            int capacity=checked(Math.Max(4,list.Capacity*2));
            budget.Reserve(64L+(long)capacity*System.Runtime.CompilerServices.Unsafe.SizeOf<PdfRedactionOperator>());
            budget.Work(capacity);list.Capacity=capacity;
        }
        budget.Work(1);list.Add(command);
    }

    internal void Emit(PdfRedactionOperator command,PdfRedactionTextFragment text,Action<ReadOnlyMemory<byte>> binary)
    {
        var value=command.Text!;
        if(value.Spacing.Length==2)
        {Number(value.Spacing[0]);text(" Tw\n");Number(value.Spacing[1]);text(" Tc\n");}
        if(value.Position)
        {if(value.Leading is {} leading){Number(leading);text(" TL\n");}Matrix(value.After);return;}
        if(value.Show)
        {Matrix(IsRemoved(command)?value.After:value.Before);if(!IsRemoved(command))binary(value.Syntax);return;}
        if(!IsRemoved(command))binary(value.Syntax);
        void Number(double n)=>PdfDocumentBuilder.EmitRedactionNumber(n,text,budget.Work);
        void Matrix(PdfRenderMatrix matrix)
        {Number(matrix.A);text(" ");Number(matrix.B);text(" ");Number(matrix.C);text(" ");Number(matrix.D);text(" ");Number(matrix.E);text(" ");Number(matrix.F);text(" Tm\n");}
    }
    public void Dispose()
    {
        foreach(var command in commands)if(command.Text is {} text)
        {Array.Clear(text.Syntax);Array.Clear(text.Decoded);Array.Clear(text.Pending);Array.Clear(text.FontName);Array.Clear(text.Spacing);}
        commands.Clear();selected.Clear();fonts.Clear();direct.Clear();Array.Clear(matches);
    }
}
