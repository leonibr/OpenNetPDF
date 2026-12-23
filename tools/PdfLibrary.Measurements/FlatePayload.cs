using System.Buffers.Binary;

// Bounded framing check for the fixed generated workflow. This does not replace
// independent decoded-byte preflight outside measured children.
internal static class FlatePayload
{
    internal static int EncodedLength(MemoryStream stream, string profile)
    {
        var pdf = stream.GetBuffer().AsSpan(0, checked((int)stream.Length));
        var member = Member(pdf);
        // Independent literal square, or1666 squares plus q/identity cm/Q/n.
        var checksum = profile == "simple" ? 0x7ba606ccu : profile == "dense" ? 0xb4023bb5u : throw new InvalidDataException();
        if (BinaryPrimitives.ReadUInt32BigEndian(member[^4..]) != checksum) throw new InvalidDataException();
        return member.Length;
    }

    internal static ReadOnlySpan<byte> Member(ReadOnlySpan<byte> pdf)
    {
        var marker = pdf.IndexOf("\nstream\n"u8);
        if (marker < 0) throw new InvalidDataException();
        var header = pdf[..marker];
        var declared = header.LastIndexOf("/Length "u8);
        if (declared < 0 || header.IndexOf("/Filter /FlateDecode"u8) < 0) throw new InvalidDataException();
        var cursor = declared + 8; var digits = 0; var length = 0;
        while (cursor < header.Length && header[cursor] is >= (byte)'0' and <= (byte)'9')
        {
            if (++digits > 6) throw new InvalidDataException();
            length = checked(length * 10 + header[cursor++] - (byte)'0');
        }
        var start = marker + 8;
        if (digits == 0 || length < 6 || length > pdf.Length - start ||
            !pdf[(start + length)..].StartsWith("\nendstream"u8)) throw new InvalidDataException();
        var member = pdf.Slice(start, length);
        if ((member[0] & 15) != 8 || ((member[0] << 8) + member[1]) % 31 != 0 || (member[1] & 32) != 0)
            throw new InvalidDataException();
        return member;
    }
}
