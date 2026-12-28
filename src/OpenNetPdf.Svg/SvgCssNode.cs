namespace OpenNetPdf;

// Source-tree identity is retained when a <use> instance is expanded: selectors
// match the authored tree, while computed inherited values use the instance tree.
internal sealed class SvgCssNode(string element,Dictionary<string,string> attributes)
{
    internal string Element {get;}=element;
    internal Dictionary<string,string> Attributes {get;}=attributes;
    internal SvgCssNode? Parent {get;set;}
    internal SvgCssNode? PreviousSibling {get;set;}
}

