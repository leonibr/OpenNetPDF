using System.Globalization;

namespace OpenNetPdf;

internal static partial class SvgGeometry
{
    internal static void Numbers(string text,Span<double> values,SvgImportBudget budget)
    {
        var scanner=new GeometryScanner(text,budget);
        for(int i=0;i<values.Length;i++)values[i]=scanner.Number(true);
        if(!scanner.End)throw budget.Malformed("SvgNumberList");
    }
    // Covers the bounded scanner/writer value state and the depth-32 arc stack.
    // Command list capacity is funded independently by SvgImportBudget.Add.
    internal static void Append(string element, IReadOnlyDictionary<string, string> attrs,
        SvgImportBudget budget, List<SvgNativeCommand> commands, double scaleBound = 1)
    {
        budget.Reserve(8192);
        try
        {
            budget.Work(1);
            if (!double.IsFinite(scaleBound) || scaleBound < 1)
                throw budget.Unsupported("SvgGeometryScaleBound");
            var writer = new GeometryWriter(budget, commands, scaleBound);
            switch (element)
            {
                case "path":
                    if (attrs.TryGetValue("d", out var path)) AppendPath(path, ref writer);
                    break;
                case "rect": AppendRectangle(attrs, ref writer); break;
                case "circle":
                case "ellipse":
                    var center = new Point(Scalar(attrs, "cx", budget), Scalar(attrs, "cy", budget));
                    var rx = Scalar(attrs, element == "circle" ? "r" : "rx", budget, true);
                    var ry = element == "circle" ? rx : Scalar(attrs, "ry", budget, true);
                    Nonnegative(rx, budget); Nonnegative(ry, budget);
                    if (rx != 0 && ry != 0)
                    {
                        writer.Move(new(center.X + rx, center.Y));
                        for (var quarter = 0; quarter < 4; quarter++)
                        {
                            var end = quarter switch
                            {
                                0 => new Point(center.X, center.Y + ry),
                                1 => new Point(center.X - rx, center.Y),
                                2 => new Point(center.X, center.Y - ry),
                                _ => new Point(center.X + rx, center.Y)
                            };
                            ParametricArc(center, rx, ry, 1, 0, quarter * Math.PI / 2,
                                Math.PI / 2, writer.Current, end, ref writer);
                        }
                        writer.Close();
                    }
                    break;
                case "line":
                    writer.Move(new(Scalar(attrs, "x1", budget), Scalar(attrs, "y1", budget)));
                    writer.Line(new(Scalar(attrs, "x2", budget), Scalar(attrs, "y2", budget)));
                    break;
                case "polyline":
                case "polygon":
                    if (attrs.TryGetValue("points", out var points))
                    {
                        var scanner = new GeometryScanner(points, budget);
                        var first = true;
                        while (!scanner.End)
                        {
                            // SVG point pairs permit an unseparated negative y;
                            // successive pairs require comma-wsp.
                            var x = scanner.Number(!first);
                            var y = scanner.Number(false, true);
                            var point = new Point(x, y);
                            if (first) writer.Move(point); else writer.Line(point);
                            first = false;
                        }
                        if (!first && element == "polygon") writer.Close();
                    }
                    break;
                default: throw budget.Unsupported("SvgGeometryElement");
            }
        }
        finally { budget.Release(8192); }
    }

    internal static void Transform(string text, SvgImportBudget budget, List<SvgNativeCommand> commands)
    {
        budget.Reserve(2048);
        try
        {
            var scanner = new GeometryScanner(text, budget);
            Span<double> args = stackalloc double[6];
            while (!scanner.End)
            {
                var name = scanner.Name(); scanner.Expect('(');
                var count = 0;
                while (!scanner.At(')'))
                {
                    if (count == 6) throw budget.Malformed("SvgTransformArguments");
                    args[count++] = scanner.Number(true);
                }
                scanner.Expect(')'); budget.Work(64);
                double a = 1, b = 0, c = 0, d = 1, e = 0, f = 0;
                if (name.SequenceEqual("matrix") && count == 6)
                { a = args[0]; b = args[1]; c = args[2]; d = args[3]; e = args[4]; f = args[5]; }
                else if (name.SequenceEqual("translate") && count is 1 or 2)
                { e = args[0]; if (count == 2) f = args[1]; }
                else if (name.SequenceEqual("scale") && count is 1 or 2)
                { a = args[0]; d = count == 1 ? a : args[1]; }
                else if (name.SequenceEqual("rotate") && count is 1 or 3)
                {
                    var radians = (args[0] % 360) * (Math.PI / 180);
                    a = d = Math.Cos(radians); b = Math.Sin(radians); c = -b;
                    if (count == 3)
                    { e = args[1] - a * args[1] + b * args[2]; f = args[2] - b * args[1] - a * args[2]; }
                }
                else if ((name.SequenceEqual("skewX") || name.SequenceEqual("skewY")) && count == 1)
                {
                    var angle = args[0] % 180;
                    if (Math.Abs(angle) == 90) throw budget.Unsupported("SvgTransformSingularSkew");
                    var tangent = Math.Tan(angle * (Math.PI / 180));
                    if (name.SequenceEqual("skewX")) c = tangent; else b = tangent;
                }
                else throw budget.Malformed("SvgTransformArguments");
                budget.Add(commands, new(SvgNativeVerb.Transform, budget.Number(a), budget.Number(b),
                    budget.Number(c), budget.Number(d), budget.Number(e), budget.Number(f)));
                scanner.TransformSeparator();
            }
        }
        finally { budget.Release(2048); }
    }

    private static double Scalar(IReadOnlyDictionary<string, string> attrs, string name,
        SvgImportBudget budget, bool required = false)
    {
        budget.Work(1);
        if (!attrs.TryGetValue(name, out var text))
        {
            if (required) throw budget.Malformed("SvgMissingGeometryAttribute");
            return 0;
        }
        var scanner = new GeometryScanner(text, budget);
        var number = scanner.Number();
        if (!scanner.End)
        {
            if (scanner.IsUnit) throw budget.Unsupported("SvgLengthUnits");
            throw budget.Malformed("SvgGeometryNumber");
        }
        return number;
    }
    private static void Nonnegative(double value, SvgImportBudget budget)
    { budget.Work(1); if (value < 0) throw budget.Malformed("SvgNegativeGeometrySize"); }

    private static void AppendRectangle(IReadOnlyDictionary<string, string> attrs, ref GeometryWriter writer)
    {
        var budget = writer.Budget;
        var x = Scalar(attrs, "x", budget); var y = Scalar(attrs, "y", budget);
        var width = Scalar(attrs, "width", budget, true); var height = Scalar(attrs, "height", budget, true);
        var hasRx = attrs.ContainsKey("rx"); var hasRy = attrs.ContainsKey("ry"); budget.Work(2);
        var rx = Scalar(attrs, "rx", budget); var ry = Scalar(attrs, "ry", budget);
        Nonnegative(width, budget); Nonnegative(height, budget); Nonnegative(rx, budget); Nonnegative(ry, budget);
        if (width == 0 || height == 0) return;
        if (!hasRx) rx = ry; if (!hasRy) ry = rx;
        rx = Math.Min(rx, width / 2); ry = Math.Min(ry, height / 2); budget.Work(16);
        var right = writer.Finite(x + width); var bottom = writer.Finite(y + height);
        if (rx == 0 || ry == 0)
        {
            writer.Move(new(x, y)); writer.Line(new(right, y));
            writer.Line(new(right, bottom)); writer.Line(new(x, bottom)); writer.Close(); return;
        }
        writer.Move(new(x + rx, y)); writer.Line(new(right - rx, y));
        ParametricArc(new(right - rx, y + ry), rx, ry, 1, 0, -Math.PI / 2, Math.PI / 2,
            writer.Current, new(right, y + ry), ref writer);
        writer.Line(new(right, bottom - ry));
        ParametricArc(new(right - rx, bottom - ry), rx, ry, 1, 0, 0, Math.PI / 2,
            writer.Current, new(right - rx, bottom), ref writer);
        writer.Line(new(x + rx, bottom));
        ParametricArc(new(x + rx, bottom - ry), rx, ry, 1, 0, Math.PI / 2, Math.PI / 2,
            writer.Current, new(x, bottom - ry), ref writer);
        writer.Line(new(x, y + ry));
        ParametricArc(new(x + rx, y + ry), rx, ry, 1, 0, Math.PI, Math.PI / 2,
            writer.Current, new(x + rx, y), ref writer);
        writer.Close();
    }

    private readonly record struct Point(double X, double Y);
    private struct GeometryWriter(SvgImportBudget budget, List<SvgNativeCommand> commands, double scaleBound)
    {
        internal readonly SvgImportBudget Budget = budget;
        internal readonly double ScaleBound = scaleBound;
        internal Point Current;
        private Point start;
        internal double Finite(double value)
        { Budget.Work(1); return double.IsFinite(value) ? value : throw Budget.Unsupported("SvgGeometryArithmetic"); }
        internal Point Checked(Point value) => new(Finite(value.X), Finite(value.Y));
        internal void Move(Point p)
        {
            p = Checked(p); Budget.Add(commands, new(SvgNativeVerb.Move, Budget.Number(p.X), Budget.Number(p.Y)));
            Current = start = p;
        }
        internal void Line(Point p)
        {
            p = Checked(p); Budget.Add(commands, new(SvgNativeVerb.Line, Budget.Number(p.X), Budget.Number(p.Y)));
            Current = p;
        }
        internal void Cubic(Point control1, Point control2, Point end,bool markerVertex=true)
        {
            control1 = Checked(control1); control2 = Checked(control2); end = Checked(end);
            Budget.Add(commands, new(SvgNativeVerb.Cubic, Budget.Number(control1.X), Budget.Number(control1.Y),
                Budget.Number(control2.X), Budget.Number(control2.Y), Budget.Number(end.X), Budget.Number(end.Y),MarkerVertex:markerVertex));
            Current = end;
        }
        internal void Close() { Budget.Add(commands, new(SvgNativeVerb.Close)); Current = start; }
    }

    private ref struct GeometryScanner(ReadOnlySpan<char> text, SvgImportBudget budget)
    {
        private readonly ReadOnlySpan<char> text = text;
        private readonly SvgImportBudget budget = budget;
        private int position;
        private bool afterNumber;
        private static bool White(char ch) => ch is ' ' or '\t' or '\r' or '\n';
        private static bool Digit(char ch) => ch is >= '0' and <= '9';
        private static bool Letter(char ch) => ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
        private bool SkipWhite()
        {
            var begin = position;
            while (position < text.Length && White(text[position])) { budget.Work(1); position++; }
            return begin != position;
        }
        private int LookAhead()
        {
            var next = position;
            while (next < text.Length && White(text[next])) { budget.Work(1); next++; }
            return next;
        }
        internal bool End => LookAhead() == text.Length;
        internal bool IsUnit => position < text.Length && (Letter(text[position]) || text[position] == '%');
        internal bool At(char ch) { var next = LookAhead(); return next < text.Length && text[next] == ch; }
        internal char Command()
        {
            SkipWhite();
            if (position == text.Length || !Letter(text[position])) return '\0';
            budget.Work(1); afterNumber = false; return text[position++];
        }
        internal ReadOnlySpan<char> Name()
        {
            SkipWhite(); var begin = position;
            while (position < text.Length && Letter(text[position])) { budget.Work(1); position++; }
            if (begin == position) throw budget.Malformed("SvgTransformName");
            if (position - begin > budget.Options.MaxTokenCharacters) throw budget.Limit("MaxTokenCharacters");
            return text[begin..position];
        }
        internal void Expect(char ch)
        {
            SkipWhite(); budget.Work(1);
            if (position == text.Length || text[position++] != ch) throw budget.Malformed("SvgGeometrySyntax");
            afterNumber = false;
        }
        private void Separator(bool required, bool negativeOnly)
        {
            var separated = SkipWhite();
            if (position < text.Length && text[position] == ',')
            {
                if (!afterNumber) throw budget.Malformed("SvgGeometrySeparator");
                budget.Work(1); position++; SkipWhite(); separated = true;
            }
            if (afterNumber && !separated && (required || negativeOnly &&
                (position == text.Length || text[position] != '-')))
                throw budget.Malformed("SvgGeometrySeparator");
        }
        internal bool Flag()
        {
            Separator(false, false); budget.Work(1);
            if (position == text.Length || text[position] is not ('0' or '1'))
                throw budget.Malformed("SvgArcFlag");
            afterNumber = true; return text[position++] == '1';
        }
        internal double Number(bool separated = false, bool negativeOnly = false)
        {
            Separator(separated, negativeOnly); var begin = position;
            if (position < text.Length && text[position] is '+' or '-') { budget.Work(1); position++; }
            var digits = 0;
            while (position < text.Length && Digit(text[position])) { budget.Work(1); position++; digits++; }
            if (position < text.Length && text[position] == '.')
            {
                budget.Work(1); position++;
                while (position < text.Length && Digit(text[position])) { budget.Work(1); position++; digits++; }
            }
            if (digits == 0) throw budget.Malformed("SvgGeometryNumber");
            // em/ex are length suffixes, not malformed numeric exponents;
            // Scalar will name their deferred unit profile. Path/transform
            // callers still reject those suffixes as invalid grammar.
            if (position < text.Length && (text[position] is 'e' or 'E') &&
                !(position + 1 < text.Length && Letter(text[position + 1])))
            {
                budget.Work(1); position++;
                if (position < text.Length && text[position] is '+' or '-') { budget.Work(1); position++; }
                var exponent = position;
                while (position < text.Length && Digit(text[position])) { budget.Work(1); position++; }
                if (position == exponent) throw budget.Malformed("SvgGeometryExponent");
            }
            var token = text[begin..position];
            if (token.Length > budget.Options.MaxTokenCharacters) throw budget.Limit("MaxTokenCharacters");
            budget.Work(token.Length + 8L);
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                throw budget.Malformed("SvgGeometryNumber");
            if (!double.IsFinite(value)) throw budget.Unsupported("SvgCoordinateRange");
            afterNumber = true; return value;
        }
        internal void TransformSeparator()
        {
            var separated = SkipWhite();
            if (position == text.Length) return;
            if (text[position] == ',') { budget.Work(1); position++; SkipWhite(); separated = true; }
            if (!separated || position == text.Length) throw budget.Malformed("SvgTransformSeparator");
        }
    }
}
