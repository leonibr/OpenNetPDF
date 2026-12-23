namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private AuthoredMatrix ShapedPlacementMatrix(DrawingSurface surface, Action<long> charge, string operation)
    {
        const long storage = 8192;
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
        liveStorage += storage;
        try
        {
            Span<AuthoredMatrix> stack = stackalloc AuthoredMatrix[64]; var depth = 0; var current = AuthoredMatrix.Identity;
            for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            {
                charge(32); var command = chunk.Commands[i];
                if (command.Operator == VectorOperator.SaveState)
                {
                    if (depth == stack.Length) throw ContentLimit("MaxGraphicsStateDepth", operation);
                    stack[depth++] = current;
                }
                else if (command.Operator == VectorOperator.RestoreState) { current = stack[--depth]; stack[depth] = default; }
                else if (command.Operator == VectorOperator.Transform)
                    current = new AuthoredMatrix(command.X, command.Y, command.X2, command.Y2, command.X3, command.Y3).Then(current);
            }
            return current;
        }
        catch (OverflowException) { throw ContentLimit("ShapingCoordinateLimit", operation); }
        finally { liveStorage -= storage; }
    }

    private static void AdmitShapedPlacement(AuthoredMatrix matrix, decimal x, decimal y, Action<long> charge, string operation)
    {
        charge(16);
        try
        {
            var px = checked(matrix.A * x + matrix.C * y + matrix.E); var py = checked(matrix.B * x + matrix.D * y + matrix.F);
            if (px < -1_000_000 || px > 1_000_000 || py < -1_000_000 || py > 1_000_000)
                throw ContentLimit(operation == "DrawShapedParagraph" ? "ParagraphCoordinateLimit" : "ShapingCoordinateLimit", operation);
        }
        catch (OverflowException) { throw ContentLimit(operation == "DrawShapedParagraph" ? "ParagraphCoordinateLimit" : "ShapingCoordinateLimit", operation); }
    }
}
