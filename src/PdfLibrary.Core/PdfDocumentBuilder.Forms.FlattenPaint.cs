namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Both references are ordinary page roots after publication, even when the
    // source field, AcroForm root and every other widget have been removed.
    private sealed record FormFlattenStampPaint(CopiedPdfObject Appearance, CopiedPdfValue AppearanceReference,
        CopiedPdfValue? Membership, string XObjectKey, string? MembershipKey, string Content, int Depth,
        FormFlattenInvocationCounts Invocations, FormFlattenInvocationCounts NativeBaseline);

    private readonly record struct FormFlattenInvocationCounts(long Forms, long Patterns, long Transparency)
    {
        internal FormFlattenInvocationCounts Add(FormFlattenInvocationCounts other) => new(
            checked(Forms + other.Forms), checked(Patterns + other.Patterns), checked(Transparency + other.Transparency));
    }

    private static FormFlattenInvocationCounts FormFlattenPageInvocations(Page page, Action<long> charge)
    {
        FormFlattenInvocationCounts result = default;
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        { charge(1); if (stamp.FlattenPaint is { } paint) result = result.Add(paint.Invocations).Add(paint.NativeBaseline); }
        return result;
    }

    private static long FormFlattenPageDepth(Page page, Action<long> charge)
    {
        long depth = 0;
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        { charge(1); if (stamp.FlattenPaint is { } paint) depth = Math.Max(depth, paint.Depth + 1L + (page.HasScale ? 1 : 0)); }
        return depth;
    }

    private static void EmitFormFlattenStamp(FormFlattenStampPaint paint, TextFragment emit, Action<long> charge)
    {
        for (int at = 0; at < paint.Content.Length; at += 1024)
        { int count = Math.Min(1024, paint.Content.Length - at); charge(count); emit(paint.Content.AsSpan(at, count)); }
    }

    private static async ValueTask WriteFormFlattenStampAsync(BlankAsyncWriter writer, FormFlattenStampPaint paint)
    {
        for (int at = 0; at < paint.Content.Length; at += 1024)
        {
            int count = Math.Min(1024, paint.Content.Length - at); writer.ChargeGeometry(count);
            paint.Content.AsSpan(at, count).CopyTo(writer.Characters!.AsSpan());
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
        }
    }

    private static bool HasFormFlattenMemberships(DrawingSurface surface, Action<long> charge)
    {
        for (var stamp = (surface as Page)?.Stamps; stamp is not null; stamp = stamp.Next)
        { charge(1); if (stamp.FlattenPaint?.Membership is not null) return true; }
        return false;
    }

    private void EmitFormFlattenXObjects(Page page, int objectBase, CopiedEmitFrame[] frames, TextFragment emit, Action<long> charge)
    {
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        {
            charge(1); if (stamp.FlattenPaint is not { } paint) continue;
            emit(" /"); emit(paint.XObjectKey); emit(" "); EmitCopiedValue(paint.AppearanceReference, objectBase, emit, charge, frames);
        }
    }

    private async ValueTask WriteFormFlattenXObjectsAsync(BlankAsyncWriter writer, Page page, int objectBase, CopiedEmitFrame[] frames)
    {
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        {
            writer.ChargeGeometry(1); if (stamp.FlattenPaint is not { } paint) continue;
            await WriteAsyncLiteral(writer, " /").ConfigureAwait(false); await WriteAsyncLiteral(writer, paint.XObjectKey).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
            await WriteCopiedValueAsync(writer, paint.AppearanceReference, objectBase, frames, writer.ChargeGeometry).ConfigureAwait(false);
        }
    }

    private void EmitFormFlattenMemberships(Page page, int objectBase, CopiedEmitFrame[] frames, TextFragment emit, Action<long> charge)
    {
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        {
            charge(1); if (stamp.FlattenPaint is not { Membership: not null } paint) continue;
            emit(" /"); emit(paint.MembershipKey!); emit(" "); EmitCopiedValue(paint.Membership, objectBase, emit, charge, frames);
        }
    }

    private async ValueTask WriteFormFlattenMembershipsAsync(BlankAsyncWriter writer, Page page, int objectBase, CopiedEmitFrame[] frames)
    {
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        {
            writer.ChargeGeometry(1); if (stamp.FlattenPaint is not { Membership: not null } paint) continue;
            await WriteAsyncLiteral(writer, " /").ConfigureAwait(false); await WriteAsyncLiteral(writer, paint.MembershipKey!).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
            await WriteCopiedValueAsync(writer, paint.Membership, objectBase, frames, writer.ChargeGeometry).ConfigureAwait(false);
        }
    }
}
