namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static int FormatSvgStyle(VectorCommand command,Span<char> target)
    {
        int n=0;
        if(command.Operator==VectorOperator.SvgDash)
        {
            n=Append(target,n,"[");
            foreach(decimal value in command.ColorComponents??[])
            {n+=Scalar(value,target[n..]);n=Append(target,n," ");}
            n=Append(target,n,"] ");n+=Scalar(command.X,target[n..]);return Append(target,n," d\n");
        }
        n+=Scalar(command.X,target[n..]);
        return Append(target,n,command.Operator switch {
            VectorOperator.SvgWidth=>" w\n",VectorOperator.SvgCap=>" J\n",VectorOperator.SvgJoin=>" j\n",
            VectorOperator.SvgMiter=>" M\n",_=>throw new InvalidOperationException()});
    }
}
