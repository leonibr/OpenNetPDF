using System.Diagnostics;

namespace PdfLibrary;

// One outer owner operation supplies its work/storage/check callbacks. The
// importer must additionally snapshot/admit appearance options through I43; a
// transport codec never accepts font handles or commits a value by itself.
internal sealed class FormDataImportBudget
{
    internal readonly string Operation;
    internal readonly CancellationToken Token;
    internal readonly int MaxFields, MaxDepth, MaxValues, MaxNodes, MaxIndirectObjects, MaxTokenBytes;
    internal readonly long MaxInputBytes, MaxTextBytes, MaxWork, MaxStorage;
    private readonly TimeSpan deadline;
    private readonly long started = Stopwatch.GetTimestamp();
    private readonly Action<long> ownerWork, ownerReserve;
    private readonly Action ownerCheck;
    private long work, storage, text, nodes, values, fields, objects;

    internal FormDataImportBudget(PdfFormDataImportOptions? options, string operation, CancellationToken token,
        Action<long> work, Action<long> reserve, Action check)
    {
        options ??= new(); Operation = operation; Token = token;
        MaxFields = options.MaxFields; MaxDepth = options.MaxDepth; MaxValues = options.MaxValues;
        MaxNodes = options.MaxNodes; MaxIndirectObjects = options.MaxIndirectObjects; MaxTokenBytes = options.MaxTokenBytes;
        MaxInputBytes = options.MaxInputBytes; MaxTextBytes = options.MaxTextBytes; MaxWork = options.MaxWork;
        MaxStorage = options.MaxAccountedStorageBytes; deadline = options.Deadline;
        if (MaxFields <= 0 || MaxDepth <= 0 || MaxValues <= 0 || MaxNodes <= 0 || MaxIndirectObjects <= 0
            || MaxTokenBytes <= 0 || MaxInputBytes <= 0 || MaxTextBytes <= 0 || MaxWork <= 0 || MaxStorage <= 0 || deadline <= TimeSpan.Zero
            || !Enum.IsDefined(options.MissingValueBehavior) || options.Appearances?.FieldNames is not null)
            throw new ArgumentOutOfRangeException(nameof(options));
        ownerWork = work; ownerReserve = reserve; ownerCheck = check;
    }
    internal void Check()
    { Token.ThrowIfCancellationRequested(); if (Stopwatch.GetElapsedTime(started) >= deadline) throw Limit("Deadline"); ownerCheck(); }
    internal void Work(long amount = 1)
    {
        if (amount < 0) throw new InvalidOperationException("Negative import work.");
        do { Check(); var n = Math.Min(amount, 1024); Debit(ref work, n, MaxWork, "MaxWork"); ownerWork(n); amount -= n; } while (amount != 0);
    }
    internal void Reserve(long amount)
    { Check(); Debit(ref storage, amount, MaxStorage, "MaxAccountedStorageBytes"); ownerReserve(amount); }
    internal void Node(long amount = 1) { Work(amount); Debit(ref nodes, amount, MaxNodes, "MaxNodes"); }
    internal void Value() { Node(); Debit(ref values, 1, MaxValues, "MaxValues"); }
    internal void Field() { Node(); Debit(ref fields, 1, MaxFields, "MaxFields"); }
    internal void Object() { Node(); Debit(ref objects, 1, MaxIndirectObjects, "MaxIndirectObjects"); }
    internal void Depth(long depth) { Check(); if (depth > MaxDepth) throw Limit("MaxDepth"); }
    internal void Text(long utf8Bytes) { Work(utf8Bytes); Debit(ref text, utf8Bytes, MaxTextBytes, "MaxTextBytes"); }
    internal void Lexical(long count) { Work(); if (count > MaxTokenBytes) throw Limit("MaxTokenBytes"); }
    internal T[] Array<T>(int count, int size = 16)
    { if (count < 0 || count > System.Array.MaxLength) throw Limit("MaxAccountedStorageBytes"); Reserve(96L + (long)count * size); Work(count); return new T[count]; }
    internal void Add<T>(List<T> list, T value)
    {
        Node();
        if (list.Count == list.Capacity)
        {
            int capacity = (int)Math.Min(System.Array.MaxLength, Math.Max(4L, 2L * list.Capacity));
            if (capacity <= list.Count) throw Limit("MaxAccountedStorageBytes");
            Reserve(96L + 32L * capacity); list.Capacity = capacity;
        }
        list.Add(value);
    }
    internal void Byte(List<byte> list, byte value)
    {
        Work();
        if (list.Count == list.Capacity)
        {
            int capacity = (int)Math.Min(System.Array.MaxLength, Math.Max(4L, 2L * list.Capacity));
            if (capacity <= list.Count) throw Limit("MaxAccountedStorageBytes");
            Reserve(32L + capacity); list.Capacity = capacity;
        }
        list.Add(value);
    }
    internal T[] Finish<T>(List<T> list, int size = 16)
    { var result = Array<T>(list.Count, size); for (var i = 0; i < result.Length; i++) { Work(); result[i] = list[i]; } return result; }
    internal bool Equal(string left, string right)
    { Work(); if (left.Length != right.Length) return false; for (var i = 0; i < left.Length; i++) { Work(); if (left[i] != right[i]) return false; } return true; }
    private void Debit(ref long count, long amount, long maximum, string name)
    { if (amount < 0 || amount > maximum - count) throw Limit(name); count += amount; }
    internal PdfException Limit(string name) => new("ResourceLimitExceeded", Operation, limitName: name, featureId: "PDF-080");
    internal PdfException Malformed(long? offset = null) => new("MalformedInput", Operation, featureId: "PDF-042", sourceOffset: offset);
    internal PdfException Unsupported(long? offset = null) => new("UnsupportedFeature", Operation, featureId: "PDF-042", sourceOffset: offset);
}
