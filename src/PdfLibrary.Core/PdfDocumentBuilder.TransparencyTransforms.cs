namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct AuthoredMatrix(decimal A, decimal B, decimal C, decimal D, decimal E, decimal F)
    {
        internal static AuthoredMatrix Identity => new(1, 0, 0, 1, 0, 0);
        internal AuthoredMatrix Then(AuthoredMatrix outer) => new(
            checked(outer.A * A + outer.C * B), checked(outer.B * A + outer.D * B),
            checked(outer.A * C + outer.C * D), checked(outer.B * C + outer.D * D),
            checked(outer.A * E + outer.C * F + outer.E), checked(outer.B * E + outer.D * F + outer.F));
    }

    private void AdmitTransparencyPlacement(DrawingSurface surface, GroupRecording group, AuthoredMatrix placement, Action<long> charge)
    {
        const long reservation = 8192; // 64 six-decimal matrices, with bounded traversal locals.
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, reservation, "MaxAccountedStorageBytes", "DrawTransparencyGroup");
        liveStorage += reservation;
        try
        {
            Span<AuthoredMatrix> graphics = stackalloc AuthoredMatrix[64];
            var depth = 0; var current = AuthoredMatrix.Identity;
            for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            {
                charge(32); var command = chunk.Commands[i];
                if (command.Operator == VectorOperator.SaveState) graphics[depth++] = current;
                else if (command.Operator == VectorOperator.RestoreState) { current = graphics[--depth]; graphics[depth] = default; }
                else if (command.Operator == VectorOperator.Transform)
                    current = new AuthoredMatrix(command.X, command.Y, command.X2, command.Y2, command.X3, command.Y3).Then(current);
            }
            var combined = placement.Then(current);
            Corner(group.Left, group.Bottom); Corner(group.Left, group.Top); Corner(group.Right, group.Bottom); Corner(group.Right, group.Top);

            void Corner(decimal x, decimal y)
            {
                charge(16); var projectedX = checked(combined.A * x + combined.C * y + combined.E);
                var projectedY = checked(combined.B * x + combined.D * y + combined.F);
                if (projectedX < -1_000_000 || projectedX > 1_000_000 || projectedY < -1_000_000 || projectedY > 1_000_000)
                    throw new ArgumentOutOfRangeException(nameof(placement));
            }
        }
        catch (OverflowException error) { throw new ArgumentOutOfRangeException(nameof(placement), error.Message); }
        finally { liveStorage -= reservation; }
    }
}
