using System.Diagnostics;

namespace OpenNetPdf;

internal sealed class FormDataExportBudget
{
    internal readonly PdfFormDataExportOptions Options;
    internal readonly string Operation;
    internal readonly CancellationToken Token;
    private readonly Action<long> ownerWork, ownerStorage;
    private readonly Action ownerCheck;
    private readonly bool ownerHooks;
    private readonly long started = Stopwatch.GetTimestamp();
    private long work, storage, text, nodes, values, fields;
    internal FormDataExportBudget(PdfFormDataExportOptions options, string operation, CancellationToken token,
        Action<long> work, Action<long> storage, Action check, bool ownerHooks)
    { Options = options; Operation = operation; Token = token; ownerWork = work; ownerStorage = storage; ownerCheck = check; this.ownerHooks = ownerHooks; }
    internal void Check()
    { Token.ThrowIfCancellationRequested(); if (Stopwatch.GetElapsedTime(started) >= Options.Deadline) throw Limit("Deadline"); ownerCheck(); }
    internal void ObserveWork(long amount) => Debit(ref work, amount, Options.MaxWork, "MaxWork");
    internal void ObserveStorage(long amount)
    { if (amount < 0) storage = Math.Max(0, storage + amount); else Debit(ref storage, amount, Options.MaxAccountedStorageBytes, "MaxAccountedStorageBytes"); }
    internal void Work(long amount = 1)
    {
        if (amount < 0) throw new InvalidOperationException("Negative export work.");
        do { Check(); var part = Math.Min(amount, 1024); if (!ownerHooks) ObserveWork(part); ownerWork(part); amount -= part; } while (amount != 0);
    }
    internal void Reserve(long amount)
    { Check(); if (!ownerHooks) ObserveStorage(amount); ownerStorage(amount); }
    internal void Node(long amount = 1) { Work(amount); Debit(ref nodes, amount, Options.MaxNodes, "MaxNodes"); }
    internal void Value(long amount = 1) { Node(amount); Debit(ref values, amount, Options.MaxValues, "MaxValues"); }
    internal void Field() { Node(); Debit(ref fields, 1, Options.MaxFields, "MaxFields"); }
    internal void Depth(long depth) { Check(); if (depth > Options.MaxDepth) throw Limit("MaxDepth"); }
    internal T[] Array<T>(int length, int size = 16)
    { if (length < 0 || length > System.Array.MaxLength) throw Limit("MaxAccountedStorageBytes"); Reserve(96L + (long)length * size); Work(length); return new T[length]; }
    internal void Add<T>(List<T> list, T item)
    {
        Node();
        if (list.Count == list.Capacity)
        {
            var capacity = (int)Math.Min(System.Array.MaxLength, Math.Max(4L, 2L * list.Capacity));
            if (capacity <= list.Count) throw Limit("MaxAccountedStorageBytes");
            Reserve(96L + 16L * capacity); list.Capacity = capacity;
        }
        list.Add(item);
    }
    internal T[] Copy<T>(List<T> list)
    { var array = Array<T>(list.Count); for (var i = 0; i < array.Length; i++) { Work(); array[i] = list[i]; } return array; }
    internal long MeasureText(string value)
    {
        long bytes = 0;
        for (var i = 0; i < value.Length; i++)
        {
            Work(); int scalar = value[i];
            if (char.IsHighSurrogate(value[i]))
            { if (++i >= value.Length || !char.IsLowSurrogate(value[i])) throw Unsupported(); Work(); scalar = 0x10000; }
            else if (char.IsLowSurrogate(value[i])) throw Unsupported();
            bytes += scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4;
        }
        Debit(ref text, bytes, Options.MaxTextBytes, "MaxTextBytes"); return bytes;
    }
    internal string Text(string value)
    {
        MeasureText(value); Reserve(96L + 2L * value.Length);
        return string.Create(value.Length, (value, this), static (target, state) =>
        { for (var i = 0; i < target.Length; i += 1024) { var n = Math.Min(1024, target.Length - i); state.Item2.Work(n); state.value.AsSpan(i, n).CopyTo(target.Slice(i, n)); } });
    }
    private void Debit(ref long count, long amount, long maximum, string name)
    { Check(); if (amount < 0 || amount > maximum - count) throw Limit(name); count += amount; }
    internal PdfException Limit(string name) => new("ResourceLimitExceeded", Operation, limitName: name, featureId: "PDF-080");
    internal PdfException Unsupported() => new("UnsupportedFeature", Operation, featureId: "PDF-042");

    internal static PdfFormDataExportOptions Snapshot(PdfFormDataExportOptions? source)
    {
        source ??= new();
        var copy = new PdfFormDataExportOptions
        {
            LeaveOpen = source.LeaveOpen, FieldNames = source.FieldNames, MaxFields = source.MaxFields,
            MaxDepth = source.MaxDepth, MaxValues = source.MaxValues, MaxTextBytes = source.MaxTextBytes,
            MaxNodes = source.MaxNodes, MaxIndirectObjects = source.MaxIndirectObjects, MaxTokenBytes = source.MaxTokenBytes,
            MaxWork = source.MaxWork, MaxAccountedStorageBytes = source.MaxAccountedStorageBytes,
            Deadline = source.Deadline, MaxOutputBytes = source.MaxOutputBytes
        };
        if (copy.MaxFields <= 0 || copy.MaxDepth <= 0 || copy.MaxValues <= 0 || copy.MaxTextBytes <= 0
            || copy.MaxNodes <= 0 || copy.MaxIndirectObjects <= 0 || copy.MaxTokenBytes <= 0 || copy.MaxWork <= 0
            || copy.MaxAccountedStorageBytes <= 0 || copy.Deadline <= TimeSpan.Zero || copy.MaxOutputBytes <= 0)
            throw new ArgumentOutOfRangeException("options");
        return copy;
    }
}
