using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class FunctionDefinition
    {
        internal required int Id, Type;
        internal required decimal[] Domain, Range;
        internal decimal[] C0 = [], C1 = [], Encode = [], Decode = [], Bounds = [];
        internal int[] Size = [];
        internal FunctionDefinition[] Children = [];
        internal byte[] Payload = [];
        internal int Bits, Order, Depth = 1, Object;
        internal decimal Exponent;
        internal PatternFunctionShape Shape;
        internal PdfFunction? Handle;
        internal FunctionDefinition? Next;
        internal bool Used;
        internal long EncodedBytes, ObjectBytes;
        internal uint EncodedTrailer;
    }

    private FunctionDefinition? patternFunctions;
    private int patternFunctionCount, patternShadingCount, patternCount;
    private long patternDataBytes;

    // One operation owns every staged child, payload and conversion buffer until
    // publication. Work is never refunded; only uncommitted retained storage is.
    private sealed class PatternOperation : IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        private readonly CancellationToken token;
        private readonly long started;
        private long work, candidateStorage;
        private long attachmentOperationText;
        internal long AttachmentTextCeiling = long.MaxValue;
        internal readonly string Name;
        internal readonly PatternDataBudget Budget;
        private bool committed;
        private bool trackPlaintext;
        private PdfImportPlaintext? generated;
        private long generatedStorage;
        internal bool InvalidateStructureOnCommit;
        private readonly Action<long>? externalCharge, externalReserve, externalRelease;
        private readonly Action? externalCheck;

        private PatternOperation(PdfDocumentBuilder owner, string name, CancellationToken token, long started)
        {
            this.owner = owner; this.token = token; Name = name; this.started = started;
            Budget = new(Charge, Check, name, false);
        }

        private PatternOperation(PdfDocumentBuilder owner, string name, Action<long> charge,
            Action<long> reserve, Action<long> release, Action check)
        {
            this.owner = owner; Name = name;
            externalCharge = charge; externalReserve = reserve; externalRelease = release; externalCheck = check;
            Budget = new(Charge, Check, name, false);
        }
        internal static PatternOperation Borrow(PdfDocumentBuilder owner, string name, Action<long> charge,
            Action<long> reserve, Action<long> release, Action check)
            => new(owner, name, charge, reserve, release, check);
        internal static PatternOperation BorrowForPlaintext(PdfDocumentBuilder owner, string name, Action<long> charge,
            Action<long> reserve, Action<long> release, Action check)
        {
            var operation=new PatternOperation(owner,name,charge,reserve,release,check){trackPlaintext=true};
            owner.currentPatternOperation=operation;return operation;
        }
        internal long PlaintextStorage=>generatedStorage;

        internal static PatternOperation Begin(PdfDocumentBuilder owner, string name, CancellationToken token,
            AuthorizationAccess access = AuthorizationAccess.Unclassified)
        {
            owner.EnterOperation(name, access); var started = Stopwatch.GetTimestamp(); var reserved = false;
            try
            {
                owner.ThrowIfDisposed(); CheckBoundary(token, started, owner.options.Deadline, name);
                RequireCapacity(owner.options.MaxAccountedStorageBytes - owner.liveStorage, 512, "MaxAccountedStorageBytes", name);
                owner.liveStorage += 512; reserved = true;
                var operation = new PatternOperation(owner, name, token, started);
                operation.trackPlaintext=(access&(AuthorizationAccess.General|AuthorizationAccess.Annotation|AuthorizationAccess.Fill))!=0;
                operation.Charge(1); owner.currentPatternOperation=operation; return operation;
            }
            catch { if (reserved) owner.liveStorage -= 512; owner.ExitOperation(); throw; }
        }

        internal void Check()
        { if (externalCheck is not null) externalCheck(); else CheckBoundary(token, started, owner.options.Deadline, Name); }
        internal void Charge(long amount)
        {
            if (externalCharge is not null) { externalCharge(amount); return; }
            while (amount > 0)
            { Check(); var step = Math.Min(amount, 1024); owner.ChargeContentWork(step, ref work, Name); amount -= step; }
        }
        internal void Reserve(long bytes)
        {
            if (externalReserve is not null) { externalReserve(bytes); candidateStorage = checked(candidateStorage + bytes); return; }
            Check(); RequireCapacity(owner.options.MaxAccountedStorageBytes - owner.liveStorage, bytes, "MaxAccountedStorageBytes", Name);
            owner.liveStorage += bytes; candidateStorage = checked(candidateStorage + bytes);
        }
        internal void Release(long bytes)
        { if (externalRelease is not null) externalRelease(bytes); else owner.liveStorage -= bytes; candidateStorage -= bytes; }
        internal void AdmitAttachmentText(long bytes)
        {
            Check(); RequireCapacity(Math.Min(owner.options.MaxAttachmentTextBytes, AttachmentTextCeiling) - attachmentOperationText, bytes, "MaxAttachmentTextBytes", Name);
            attachmentOperationText += bytes;
        }
        internal decimal[] Copy(ReadOnlyMemory<decimal> input)
        {
            if (input.Length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", Name);
            Charge(input.Length); Reserve(ImportArrayStorage(input.Length, sizeof(decimal)));
            var result = new decimal[input.Length];
            for (var i = 0; i < result.Length; i++) { Charge(1); PatternNumber(input.Span[i], nameof(input)); result[i] = input.Span[i]; }
            return result;
        }
        internal int[] Copy(ReadOnlyMemory<int> input)
        {
            if (input.Length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", Name);
            Charge(input.Length); Reserve(ImportArrayStorage(input.Length, sizeof(int))); var result = new int[input.Length];
            for (var i = 0; i < result.Length; i++) { Charge(1); result[i] = input.Span[i]; }
            return result;
        }
        internal byte[] Copy(ReadOnlyMemory<byte> input)
        {
            if (input.Length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", Name);
            Charge(input.Length); Reserve(ImportArrayStorage(input.Length, sizeof(byte))); var result = new byte[input.Length];
            for (var at = 0; at < result.Length; at += 1024)
            { var n = Math.Min(1024, result.Length - at); Charge(n); input.Span.Slice(at, n).CopyTo(result.AsSpan(at, n)); }
            return result;
        }
        internal double[] Facts(decimal[] input)
        {
            if (input.Length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", Name);
            Charge(input.Length); Reserve(ImportArrayStorage(input.Length, sizeof(double))); var result = new double[input.Length];
            for (var i = 0; i < result.Length; i++) { Charge(1); result[i] = (double)input[i]; }
            return result;
        }
        internal void DropFacts(double[] facts)
        { Charge(facts.Length); Array.Clear(facts); Release(ImportArrayStorage(facts.Length, sizeof(double))); }
        internal void Commit() { Check(); committed = true; if (InvalidateStructureOnCommit) owner.InvalidateStructureAuthoringClaim(); }
        internal void CommitRetained(long retainedStorage)
        {
            Check();
            retainedStorage=checked(retainedStorage+generatedStorage);
            if (retainedStorage < 0 || retainedStorage > candidateStorage) throw new InvalidOperationException();
            Release(candidateStorage - retainedStorage); committed = true;
            if (InvalidateStructureOnCommit) owner.InvalidateStructureAuthoringClaim();
        }
        public void Dispose()
        {
            if(!committed)generated?.Clear();
            else if(generated is { } bytes)
            {
                if(owner.generatedPlaintext is null)owner.generatedPlaintext=bytes;
                else {owner.generatedPlaintext.Append(bytes);owner.liveStorage-=128;}
            }
            generated=null;
            if(ReferenceEquals(owner.currentPatternOperation,this))owner.currentPatternOperation=null;
            if (externalRelease is not null) { if (!committed) externalRelease(candidateStorage); return; }
            if(!committed)owner.liveStorage-=candidateStorage;
            owner.liveStorage -= 512; owner.ExitOperation();
        }

        internal void OwnPlaintext(byte[] bytes)
        {
            var root=owner.currentPatternOperation;
            if(root is null||!root.trackPlaintext||owner.retainedAuthorization is null)return;
            root.generated??=PdfImportPlaintext.Create(true,Hold);
            root.generated!.Own(bytes,Hold);
            void Hold(long amount){root.Reserve(amount);root.generatedStorage=checked(root.generatedStorage+amount);}
        }
    }

    private static void PatternNumber(decimal value, string parameter)
    {
        if (value < -1_000_000m || value > 1_000_000m || decimal.Round(value, 6) != value)
            throw new ArgumentOutOfRangeException(parameter);
    }

    private FunctionDefinition RequireFunction(PdfFunction handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!ReferenceEquals(handle.Owner, this) || handle.Identity is not FunctionDefinition definition || !ReferenceEquals(definition.Handle, handle))
            throw new ArgumentException("Function belongs to a different builder.", nameof(handle));
        return definition;
    }

    private void AdmitPatternFunctions(int count, PatternOperation op)
        => RequireCapacity(options.MaxFunctions, (long)patternFunctionCount + copiedFunctionCount + count, "MaxFunctions", op.Name);

    private void PublishFunction(FunctionDefinition definition)
    { definition.Next = patternFunctions; patternFunctions = definition; patternFunctionCount++; }

    public PdfFunction AddSampledFunction(PdfSampledFunctionOptions options, ReadOnlyMemory<byte> samples,
        CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, "AddSampledFunction", cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(options); AdmitPatternFunctions(1, op);
        RequireCapacity(this.options.MaxPatternDataBytes - patternDataBytes - copiedPatternDataBytes, samples.Length, "MaxPatternDataBytes", op.Name);
        op.Reserve(512);
        var domain = op.Copy(options.Domain); var range = op.Copy(options.Range); var size = op.Copy(options.Size);
        var encode = op.Copy(options.Encode); var decode = op.Copy(options.Decode); var bytes = op.Copy(samples);
        var bits = options.BitsPerSample; var order = options.Order;
        var d = op.Facts(domain); var r = op.Facts(range); var e = op.Facts(encode); var c = op.Facts(decode);
        var facts = PatternFunctionData.ValidateSampled(d, r, size, bits, order, e, c, bytes, this.options.MaxFunctionSamples, op.Budget);
        op.DropFacts(d); op.DropFacts(r); op.DropFacts(e); op.DropFacts(c);
        var definition = new FunctionDefinition { Id = patternFunctionCount + 1, Type = 0, Domain = domain, Range = range,
            Size = size, Encode = encode, Decode = decode, Payload = bytes, Bits = bits, Order = order,
            Shape = new(facts.Inputs, facts.Outputs, (double)domain[0], (double)domain[1],
                facts.Inputs == 2 ? (double)domain[2] : 0, facts.Inputs == 2 ? (double)domain[3] : 0) };
        var handle = new PdfFunction(this, definition); definition.Handle = handle;
        op.Charge(2); op.Commit(); PublishFunction(definition); patternDataBytes += bytes.Length; return handle;
    }

    public PdfFunction AddExponentialFunction(PdfExponentialFunctionOptions options, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, "AddExponentialFunction", cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(options); AdmitPatternFunctions(1, op);
        var definition = CreateExponential(options.Domain, options.C0, options.C1, options.Exponent, options.Range,
            patternFunctionCount + 1, op);
        var handle = new PdfFunction(this, definition); definition.Handle = handle;
        op.Charge(2); op.Commit(); PublishFunction(definition); return handle;
    }

    private FunctionDefinition CreateExponential(ReadOnlyMemory<decimal> domainInput, ReadOnlyMemory<decimal> c0Input,
        ReadOnlyMemory<decimal> c1Input, decimal exponent, ReadOnlyMemory<decimal> rangeInput, int id, PatternOperation op)
    {
        op.Reserve(512); PatternNumber(exponent, nameof(exponent));
        var domain = op.Copy(domainInput); var c0 = op.Copy(c0Input); var c1 = op.Copy(c1Input); var range = op.Copy(rangeInput);
        var d = op.Facts(domain); var a = op.Facts(c0); var b = op.Facts(c1); var r = op.Facts(range);
        var shape = PatternFunctionData.ValidateExponential(d, a, b, (double)exponent, r, op.Budget);
        op.DropFacts(d); op.DropFacts(a); op.DropFacts(b); op.DropFacts(r);
        return new() { Id = id, Type = 2, Domain = domain, Range = range, C0 = c0, C1 = c1, Exponent = exponent, Shape = shape };
    }

    public PdfFunction AddStitchingFunction(PdfStitchingFunctionOptions options, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, "AddStitchingFunction", cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(options); AdmitPatternFunctions(1, op);
        var functions = options.Functions;
        RequireCapacity(this.options.MaxGradientStops, functions.Length, "MaxGradientStops", op.Name);
        if (functions.Length > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", op.Name);
        op.Charge(2L * functions.Length);
        op.Reserve(512 + ImportArrayStorage(functions.Length, IntPtr.Size) + ImportArrayStorage(functions.Length, 40));
        var children = new FunctionDefinition[functions.Length]; var shapes = new PatternFunctionShape[functions.Length];
        var depth = 1;
        for (var i = 0; i < children.Length; i++)
        { op.Charge(1); children[i] = RequireFunction(functions.Span[i]); shapes[i] = children[i].Shape; depth = Math.Max(depth, checked(children[i].Depth + 1)); }
        RequireCapacity(this.options.MaxPatternDepth, depth, "MaxPatternDepth", op.Name);
        var domain = op.Copy(options.Domain); var bounds = op.Copy(options.Bounds); var encode = op.Copy(options.Encode); var range = op.Copy(options.Range);
        var d = op.Facts(domain); var b = op.Facts(bounds); var e = op.Facts(encode); var r = op.Facts(range);
        var shape = PatternFunctionData.ValidateStitching(d, shapes, b, e, r, this.options.MaxGradientStops, op.Budget);
        op.DropFacts(d); op.DropFacts(b); op.DropFacts(e); op.DropFacts(r); op.Charge(shapes.Length); Array.Clear(shapes); op.Release(ImportArrayStorage(shapes.Length, 40)); shapes = [];
        var definition = new FunctionDefinition { Id = patternFunctionCount + 1, Type = 3, Domain = domain, Range = range,
            Bounds = bounds, Encode = encode, Children = children, Shape = shape, Depth = depth };
        var handle = new PdfFunction(this, definition); definition.Handle = handle;
        op.Charge(2); op.Commit(); PublishFunction(definition); return handle;
    }
}
