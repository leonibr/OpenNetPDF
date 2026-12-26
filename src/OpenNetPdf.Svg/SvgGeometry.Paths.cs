namespace OpenNetPdf;

internal static partial class SvgGeometry
{
    private static void AppendPath(string text, ref GeometryWriter writer)
    {
        var scanner = new GeometryScanner(text, writer.Budget);
        char command = '\0', previous = '\0';
        Point cubicControl = default, quadraticControl = default;
        var started = false;
        while (!scanner.End)
        {
            writer.Budget.Work(32);
            var explicitCommand = scanner.Command();
            if (explicitCommand != '\0') command = explicitCommand;
            if (command == '\0') throw writer.Budget.Malformed("SvgPathCommand");
            var relative = command is >= 'a' and <= 'z';
            var kind = relative ? (char)(command - ('a' - 'A')) : command;
            if (!started && kind != 'M') throw writer.Budget.Malformed("SvgPathInitialMove");
            var origin = relative ? writer.Current : default;
            var start = writer.Current;
            switch (kind)
            {
                case 'M':
                case 'L':
                    var end = PathPoint(ref scanner, origin, ref writer);
                    if (kind == 'M') { writer.Move(end); started = true; command = relative ? 'l' : 'L'; }
                    else writer.Line(end);
                    break;
                case 'H':
                    writer.Line(new(writer.Finite(scanner.Number() + origin.X), start.Y));
                    break;
                case 'V':
                    writer.Line(new(start.X, writer.Finite(scanner.Number() + origin.Y)));
                    break;
                case 'C':
                    var c1 = PathPoint(ref scanner, origin, ref writer);
                    var c2 = PathPoint(ref scanner, origin, ref writer);
                    var cEnd = PathPoint(ref scanner, origin, ref writer);
                    writer.Cubic(c1, c2, cEnd); cubicControl = c2;
                    break;
                case 'S':
                    var reflectedCubic = previous is 'C' or 'S' ? Reflect(start, cubicControl, ref writer) : start;
                    var s2 = PathPoint(ref scanner, origin, ref writer);
                    var sEnd = PathPoint(ref scanner, origin, ref writer);
                    writer.Cubic(reflectedCubic, s2, sEnd); cubicControl = s2;
                    break;
                case 'Q':
                    var qControl = PathPoint(ref scanner, origin, ref writer);
                    var qEnd = PathPoint(ref scanner, origin, ref writer);
                    Quadratic(qControl, qEnd, ref writer); quadraticControl = qControl;
                    break;
                case 'T':
                    var reflectedQuadratic = previous is 'Q' or 'T' ? Reflect(start, quadraticControl, ref writer) : start;
                    var tEnd = PathPoint(ref scanner, origin, ref writer);
                    Quadratic(reflectedQuadratic, tEnd, ref writer); quadraticControl = reflectedQuadratic;
                    break;
                case 'A':
                    var rx = scanner.Number(); var ry = scanner.Number(); var rotation = scanner.Number();
                    var large = scanner.Flag(); var sweep = scanner.Flag();
                    var arcEnd = PathPoint(ref scanner, origin, ref writer);
                    EndpointArc(rx, ry, rotation, large, sweep, arcEnd, ref writer);
                    break;
                case 'Z':
                    if (explicitCommand == '\0') throw writer.Budget.Malformed("SvgPathCommand");
                    writer.Close(); command = '\0';
                    break;
                default: throw writer.Budget.Malformed("SvgPathCommand");
            }
            previous = kind;
        }
    }

    private static Point PathPoint(ref GeometryScanner scanner, Point origin, ref GeometryWriter writer)
    {
        var x = scanner.Number(); var y = scanner.Number();
        return writer.Checked(new(x + origin.X, y + origin.Y));
    }
    private static Point Reflect(Point current, Point control, ref GeometryWriter writer)
        => writer.Checked(new(current.X + (current.X - control.X), current.Y + (current.Y - control.Y)));
    private static void Quadratic(Point control, Point end, ref GeometryWriter writer)
    {
        writer.Budget.Work(16);
        var start = writer.Current;
        writer.Cubic(new(start.X + (control.X - start.X) * (2d / 3), start.Y + (control.Y - start.Y) * (2d / 3)),
            new(end.X + (control.X - end.X) * (2d / 3), end.Y + (control.Y - end.Y) * (2d / 3)), end);
    }
}
