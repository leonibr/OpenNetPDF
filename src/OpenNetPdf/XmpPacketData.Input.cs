using System.Xml;

namespace OpenNetPdf;

internal static partial class XmpPacketData
{
    // XmlReader may request its full growing character buffer at once; constrain
    // the actual refill as well as the underlying byte stream's refill.
    private sealed class PacketText(TextReader text, XmpPacketBudget budget) : TextReader
    {
        public override int Read(char[] buffer, int index, int count) => Read(buffer.AsSpan(index, count));
        public override int Read(Span<char> buffer)
        {
            budget.Check();
            var count = text.Read(buffer[..Math.Min(buffer.Length, 256)]);
            budget.Work(count); return count;
        }
        public override int Read() { budget.Work(); return text.Read(); }
        public override int Peek() { budget.Work(); return text.Peek(); }
    }

    // Reads remain in-memory. Small reads put owner cancellation/deadline/work
    // checkpoints inside long XmlReader scans, including comments and attributes.
    private sealed class PacketStream(ReadOnlyMemory<byte> packet, XmpPacketBudget budget) : Stream
    {
        private ReadOnlyMemory<byte> data = packet;
        private int position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            var count = Math.Min(256, Math.Min(buffer.Length, data.Length - position));
            budget.Work(count);
            data.Span.Slice(position, count).CopyTo(buffer);
            position += count;
            return count;
        }
        public override int ReadByte()
        {
            budget.Work();
            return position == data.Length ? -1 : data.Span[position++];
        }
        protected override void Dispose(bool disposing) { data = default; position = 0; base.Dispose(disposing); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // XmlReader's default NameTable cannot expose allocation/work accounting.
    // Fixed buckets avoid unbounded capacity growth. Adversarial hash collisions
    // still charge every comparison to the real owner work/lifetime budget.
    private sealed class PacketNames(XmpPacketBudget budget) : XmlNameTable, IDisposable
    {
        private readonly Entry?[] buckets = new Entry?[256];
        private long characters;
        private sealed record Entry(string Value, uint Hash, Entry? Next);

        public override string Add(string array)
        {
            ArgumentNullException.ThrowIfNull(array);
            return AddCore(array.AsSpan(), array);
        }
        public override string Add(char[] array, int offset, int length)
        {
            ArgumentNullException.ThrowIfNull(array);
            return AddCore(array.AsSpan(offset, length), null);
        }
        public override string? Get(string array)
        {
            ArgumentNullException.ThrowIfNull(array);
            return Find(array.AsSpan(), Hash(array.AsSpan()));
        }
        public override string? Get(char[] array, int offset, int length)
        {
            ArgumentNullException.ThrowIfNull(array);
            var value = array.AsSpan(offset, length);
            return Find(value, Hash(value));
        }
        private string AddCore(ReadOnlySpan<char> value, string? existing)
        {
            if (value.IsEmpty) return string.Empty;
            var hash = Hash(value);
            var found = Find(value, hash);
            if (found is not null) return found;
            // Built-in xml/xmlns namespace atoms are constant-size reader state,
            // already covered by the fixed reserve; the allowance does not grow
            // with caller input and cannot turn into an unbounded atom cache.
            if (characters + value.Length - 256L > budget.Limits.MaxXmpCharacters)
                throw budget.Limit("MaxXmpCharacters");
            characters += value.Length;
            budget.Check();
            var text = existing ?? new string(value);
            var bucket = (int)(hash & 255);
            buckets[bucket] = new Entry(text, hash, buckets[bucket]);
            return text;
        }
        private uint Hash(ReadOnlySpan<char> value)
        {
            uint hash = 2166136261;
            for (var start = 0; start < value.Length; start += 256)
            {
                var count = Math.Min(256, value.Length - start); budget.Work(count);
                for (var i = start; i < start + count; i++) hash = unchecked((hash ^ value[i]) * 16777619);
            }
            return hash;
        }
        private string? Find(ReadOnlySpan<char> value, uint hash)
        {
            if (value.IsEmpty) return string.Empty;
            for (var entry = buckets[(int)(hash & 255)]; entry is not null; entry = entry.Next)
            {
                budget.Work();
                if (entry.Hash != hash || entry.Value.Length != value.Length) continue;
                var equal = true;
                for (var start = 0; start < value.Length; start += 256)
                {
                    var count = Math.Min(256, value.Length - start); budget.Work(count);
                    if (!value.Slice(start, count).SequenceEqual(entry.Value.AsSpan(start, count)))
                    { equal = false; break; }
                }
                if (equal) return entry.Value;
            }
            return null;
        }
        public void Dispose() { Array.Clear(buckets); characters = 0; }
    }
}
