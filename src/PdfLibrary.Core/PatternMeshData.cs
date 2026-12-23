namespace PdfLibrary;

internal readonly record struct PatternMeshDataFacts(int Records, long Vertices,
    long Primitives, long MeaningfulBits);

// Native mesh admission only. There is no tessellation, function evaluation,
// geometric repair or color resampling. The caller snapshots the original bytes
// before this synchronous borrow and retains them unchanged after admission.
internal static class PatternMeshData
{
    internal static PatternMeshDataFacts Validate(int type, int bitsPerCoordinate,
        int bitsPerComponent, int bitsPerFlag, int verticesPerRow,
        ReadOnlySpan<double> decode, int components, PatternFunctionShape? function,
        ReadOnlySpan<byte> payload, int maxRecords, PatternDataBudget budget)
    {
        budget.Checkpoint();
        if (maxRecords <= 0) throw new ArgumentOutOfRangeException(nameof(maxRecords));
        if (type is < 4 or > 7) throw budget.Invalid(nameof(type));
        if (!PatternFunctionData.SampleWidth(bitsPerCoordinate)) throw budget.Invalid(nameof(bitsPerCoordinate));
        if (bitsPerComponent is not (1 or 2 or 4 or 8 or 12 or 16)) throw budget.Invalid(nameof(bitsPerComponent));
        if (components is < 1 or > 16) throw budget.Unsupported(nameof(components));
        if (type == 5)
        {
            // BitsPerFlag has no semantics in the lattice dictionary.
            if (verticesPerRow < 2) throw budget.Invalid(nameof(verticesPerRow));
        }
        else if (verticesPerRow != 0 || bitsPerFlag is not (2 or 4 or 8))
            throw budget.Invalid(nameof(bitsPerFlag));

        int channels = function.HasValue ? 1 : components;
        if (decode.Length != 4 + 2 * channels) throw budget.Invalid(nameof(decode));
        for (int i = 0; i < decode.Length; i++)
            budget.Number(decode[i], nameof(decode), geometry: i < 4);
        if (function is { } selected)
        {
            budget.Charge();
            if (selected.Inputs != 1 || selected.Outputs != components)
                throw budget.Invalid(nameof(function));
            budget.Number(selected.DomainStart, nameof(function));
            budget.Number(selected.DomainEnd, nameof(function));
            if (selected.DomainStart >= selected.DomainEnd) throw budget.Invalid(nameof(function));
            if (Math.Min(decode[4], decode[5]) < selected.DomainStart ||
                Math.Max(decode[4], decode[5]) > selected.DomainEnd)
                throw budget.Unsupported(nameof(decode));
        }

        // The cursor is a stack value; it retains no span after this call and
        // allocates no arrays. All integer coordinates/parameters lie between
        // admitted Decode endpoints, including reversed and constant mappings.
        var cursor = new BitCursor(payload, budget);
        PatternMeshDataFacts result = type switch
        {
            4 => FreeForm(ref cursor, bitsPerCoordinate, bitsPerComponent, bitsPerFlag, channels, maxRecords, budget),
            5 => Lattice(ref cursor, bitsPerCoordinate, bitsPerComponent, channels, verticesPerRow, maxRecords, budget),
            _ => Patches(ref cursor, type, bitsPerCoordinate, bitsPerComponent, bitsPerFlag, channels, maxRecords, budget)
        };
        budget.Checkpoint();
        return result;
    }

    private static PatternMeshDataFacts FreeForm(ref BitCursor cursor, int coordinateBits,
        int componentBits, int flagBits, int channels, int maxRecords, PatternDataBudget budget)
    {
        int vertices = 0, pending = 0;
        long triangles = 0, meaningful = 0;
        while (cursor.Remaining != 0)
        {
            budget.Charge();
            if (vertices == maxRecords) throw budget.Limit("MaxMeshRecords");
            int flag = (int)(cursor.Read(flagBits) & 3);
            // The second and third flags of an independent triangle are ignored,
            // including a low-bit value of 3; validate only semantic flags.
            if (pending != 0)
            {
                if (--pending == 0) triangles++;
            }
            else if (flag == 0) pending = 2;
            else
            {
                if (flag == 3 || vertices == 0) throw budget.Invalid("encodedMesh");
                // Flag 1: (previous b, previous c, new d).
                // Flag 2: (previous a, previous c, new d).
                budget.Charge(2);
                triangles++;
            }
            cursor.Values(2, coordinateBits);
            cursor.Values(channels, componentBits);
            meaningful = checked(meaningful + flagBits + 2L * coordinateBits + (long)channels * componentBits);
            cursor.AlignVertex();
            vertices++;
        }
        if (vertices == 0 || pending != 0) throw budget.Invalid("encodedMesh");
        return new(vertices, vertices, triangles, meaningful);
    }

    private static PatternMeshDataFacts Lattice(ref BitCursor cursor, int coordinateBits,
        int componentBits, int channels, int columns, int maxRecords, PatternDataBudget budget)
    {
        int vertices = 0;
        long meaningful = 0;
        while (cursor.Remaining != 0)
        {
            budget.Charge();
            if (vertices == maxRecords) throw budget.Limit("MaxMeshRecords");
            cursor.Values(2, coordinateBits);
            cursor.Values(channels, componentBits);
            meaningful = checked(meaningful + 2L * coordinateBits + (long)channels * componentBits);
            cursor.AlignVertex();
            vertices++;
        }
        if (vertices % columns != 0 || (long)vertices < 2L * columns)
            throw budget.Invalid("encodedMesh");
        long triangles = checked(2L * (vertices / columns - 1) * (columns - 1));
        return new(vertices, vertices, triangles, meaningful);
    }

    private static PatternMeshDataFacts Patches(ref BitCursor cursor, int type,
        int coordinateBits, int componentBits, int flagBits, int channels,
        int maxRecords, PatternDataBudget budget)
    {
        int patches = 0;
        long vertices = 0;
        while (cursor.Remaining > 7)
        {
            budget.Charge();
            if (patches == maxRecords) throw budget.Limit("MaxMeshRecords");
            int flag = (int)(cursor.Read(flagBits) & 3);
            if (patches == 0 && flag != 0) throw budget.Invalid("encodedMesh");
            int points = type == 6 ? 12 : 16;
            int colors = 4;
            if (flag != 0)
            {
                points -= 4; colors = 2;
                // Tables 85/86: the first four boundary points are previous
                // [(3*flag)+0..3] mod 12; colors are previous flag,(flag+1)%4.
                // Both types have the same first 12 boundary-point ordering.
                // Type 7 additionally reads its four interior points, in
                // p11,p12,p22,p21 order, after all new boundary points.
                budget.Charge(8L + 2L * channels);
            }
            cursor.Values(2 * points, coordinateBits);
            cursor.Values(colors * channels, componentBits);
            vertices = checked(vertices + points);
            patches++;
            // Patches are continuous bit records. Unlike type-4/5 vertices,
            // there is no per-patch padding and no per-coordinate alignment.
        }
        if (patches == 0) throw budget.Invalid("encodedMesh");
        long meaningful = cursor.Position;
        cursor.FinishPadding();
        return new(patches, vertices, patches, meaningful);
    }

    private ref struct BitCursor
    {
        private readonly ReadOnlySpan<byte> bytes;
        private readonly PatternDataBudget budget;
        internal long Position { get; private set; }
        internal long Remaining => 8L * bytes.Length - Position;

        internal BitCursor(ReadOnlySpan<byte> bytes, PatternDataBudget budget)
        { this.bytes = bytes; this.budget = budget; Position = 0; }

        internal uint Read(int bits)
        {
            if (bits is < 1 or > 32 || Remaining < bits) throw budget.Invalid("encodedMesh");
            budget.Charge(bits);
            uint value = 0;
            for (int i = 0; i < bits; i++)
            {
                value = (value << 1) | (uint)((bytes[(int)(Position >> 3)] >> (7 - (int)(Position & 7))) & 1);
                Position++;
            }
            return value;
        }

        internal void Values(int count, int bits)
        {
            if (count < 0 || Remaining < checked((long)count * bits)) throw budget.Invalid("encodedMesh");
            budget.Charge(count);
            for (int i = 0; i < count; i++) _ = Read(bits);
        }

        internal void AlignVertex()
        {
            int bits = (int)((8 - (Position & 7)) & 7);
            if (bits == 0) return;
            uint ignored = Read(bits);
            if (!budget.Source && ignored != 0) throw budget.Invalid("encodedMesh");
        }

        internal void FinishPadding()
        {
            if (Remaining == 0) return;
            if (Remaining > 7) throw budget.Invalid("encodedMesh");
            uint ignored = Read((int)Remaining);
            if (!budget.Source && ignored != 0) throw budget.Invalid("encodedMesh");
        }
    }
}
