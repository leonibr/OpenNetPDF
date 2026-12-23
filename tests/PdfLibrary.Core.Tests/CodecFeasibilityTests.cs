using System.IO.Compression;
using System.Text.Json;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class CodecFeasibilityTests
{
    [Theory]
    [InlineData("empty")]
    [InlineData("stored")]
    [InlineData("fixed")]
    [InlineData("dynamic")]
    public void ExactNQuarantinedTerminalStillValidatesAdlerAndRefusesTruncatedChecksum(string name)
    {
        var input = Fixture(name + ".zlib"); var expected = Fixture(name + ".decoded");
        var corrupt = (byte[])input.Clone(); corrupt[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => ValidateQuarantinedTerminal(corrupt,
            new byte[expected.Length], new byte[1]));
        Assert.Throws<CodecRangeExhaustedException>(() => ValidateQuarantinedTerminal(input[..^1],
            new byte[expected.Length], new byte[1]));
        var secondMember = ValidateQuarantinedTerminal([.. input, .. Fixture("empty.zlib")],
            new byte[expected.Length], new byte[1]);
        Assert.Equal("TrailingInput", secondMember.Status);
        Assert.Equal(input.Length, secondMember.SuppliedBytes);
        CaptureQuarantine("second-member-" + name, secondMember);
    }

    private static void CaptureQuarantine(string label, QuarantineObservation observation)
    {
        if (Environment.GetEnvironmentVariable("PDFLIBRARY_CODEC_QUARANTINE_CAPTURE") is not { Length: > 0 } capture) return;
        using var file = new FileStream(Path.Combine(capture, label + ".json"), FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(file, new { runtime = Environment.Version.ToString(), label, observation,
            callerVisibleExtraStorage = 1, nativeInternalStateBound = "Unproved", productionApproval = false });
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("stored")]
    [InlineData("fixed")]
    [InlineData("dynamic")]
    public void TerminalZeroStillRefusesUnconsumedTrailingEncodedByte(string name)
    {
        var encoded = Fixture(name + ".zlib"); var expected = Fixture(name + ".decoded");
        var result = ValidateQuarantinedTerminal([.. encoded, 99], new byte[expected.Length], new byte[1]);
        Assert.Equal("TrailingInput", result.Status);
        Assert.Equal(0, result.QuarantinedBytes); Assert.Equal(encoded.Length, result.SuppliedBytes);
        Assert.Equal(expected, result.Accepted);
        CaptureQuarantine("trailing-" + name, result);
    }

    [Theory]
    [InlineData("single")]
    [InlineData("stored")]
    [InlineData("fixed")]
    [InlineData("dynamic")]
    public void OneExcessDecodedByteIsQuarantinedAndRefusedNeverForwarded(string name)
    {
        var encoded = Fixture(name + ".zlib"); var literal = Fixture(name + ".decoded");
        var admitted = new byte[literal.Length - 1]; var scratch = new byte[1];
        var result = ValidateQuarantinedTerminal(encoded, admitted, scratch);
        Assert.Equal("DecodedLimitExceeded", result.Status);
        Assert.Equal(literal[..^1], result.Accepted);
        Assert.Equal(1, result.QuarantinedBytes);
        Assert.Equal(literal.Length - 1, admitted.Length);
        Assert.InRange(result.SuppliedBytes, 1, encoded.Length);
        CaptureQuarantine("overflow-" + name, result);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("stored")]
    [InlineData("fixed")]
    [InlineData("dynamic")]
    public void SeparatelyAdmittedQuarantineValidatesExactNWithoutAcceptingExtraBytes(string name)
    {
        var encoded = Fixture(name + ".zlib"); var expected = Fixture(name + ".decoded");
        var result = ValidateQuarantinedTerminal(encoded, new byte[expected.Length], new byte[1]);
        Assert.Equal("Complete", result.Status);
        Assert.Equal(expected, result.Accepted);
        Assert.Equal(0, result.QuarantinedBytes);
        Assert.Equal(encoded.Length, result.SuppliedBytes);
        CaptureQuarantine("exact-" + name, result);
    }

    private static QuarantineObservation ValidateQuarantinedTerminal(byte[] encoded, byte[] accepted,
        byte[] reservedQuarantine)
    {
        Assert.InRange(encoded.Length, 1, 4096); Assert.InRange(accepted.Length, 0, 4096);
        Assert.Single(reservedQuarantine); // Caller reserved this independent fixed byte before codec construction.
        using var source = new CodecObservedSource(encoded);
        using var supply = new FiniteCodecSupply(source, encoded.Length);
        using var codec = new ZLibStream(supply, CompressionMode.Decompress, leaveOpen: true);
        var count = 0;
        while (count < accepted.Length)
        {
            var read = codec.Read(accepted.AsSpan(count, Math.Min(1024, accepted.Length - count)));
            count += read; if (read == 0) break;
        }
        var quarantined = codec.Read(reservedQuarantine.AsSpan());
        if (quarantined == 1)
            return new("DecodedLimitExceeded", accepted[..count], 1, supply.SuppliedBytes);
        if (supply.SuppliedBytes != encoded.Length)
            return new("TrailingInput", accepted[..count], 0, supply.SuppliedBytes);
        return new("Complete", accepted[..count], quarantined, supply.SuppliedBytes);
    }

    private sealed record QuarantineObservation(string Status, byte[] Accepted, int QuarantinedBytes,
        int SuppliedBytes);

    [Fact]
    public void RuntimePreservesControlledCallerCancellationAndReleasesOwnedSource()
    {
        using var cancellation = new CancellationTokenSource();
        using var source = new CodecObservedSource(Fixture("empty.zlib")) { BeforeRead = cancellation.Cancel };
        var supply = new FiniteCodecSupply(source, 8, cancellation.Token, leaveOpen: false);
        using (var codec = new ZLibStream(supply, CompressionMode.Decompress, leaveOpen: true))
        {
            var error = Assert.Throws<OperationCanceledException>(() => codec.Read(new byte[1024]));
            Assert.Equal(cancellation.Token, error.CancellationToken);
            Assert.Equal(1, source.ReadCallbacks); Assert.Equal(1, supply.SuppliedBytes);
        }
        supply.Dispose();
        Assert.Equal(1, source.DisposeCalls); Assert.False(source.CanRead);
    }

    [Fact]
    public void RuntimeAndAdapterExposeExactPrimaryIoAndSeparateCleanupFailureWithoutRetry()
    {
        var primary = new IOException("Controlled fixture read failure.");
        var cleanup = new IOException("Controlled fixture cleanup failure.");
        var source = new CodecObservedSource(Fixture("empty.zlib")) { ReadFailure = primary, DisposeFailure = cleanup };
        var supply = new FiniteCodecSupply(source, 8, leaveOpen: false);
        var codec = new ZLibStream(supply, CompressionMode.Decompress, leaveOpen: false);
        var observedPrimary = Assert.Throws<IOException>(() => codec.Read(new byte[1024]));
        Assert.Same(primary, observedPrimary);
        var observedCleanup = Assert.Throws<IOException>(() => codec.Dispose());
        Assert.Same(cleanup, observedCleanup); Assert.Same(primary, observedPrimary);
        codec.Dispose(); supply.Dispose();
        Assert.Equal(1, source.ReadCallbacks); Assert.Equal(0, supply.SuppliedBytes);
        Assert.Equal(1, source.DisposeCalls); Assert.False(supply.CanRead);
        Assert.Throws<ObjectDisposedException>(() => supply.Read(new byte[1]));
    }

    [Fact]
    public void CharacterizeExactDecodedLimitWithoutTreatingAProbeAsProductionAllowance()
    {
        var observations = new List<object>();
        foreach (var name in new[] { "empty", "stored", "fixed", "dynamic" })
        {
            var encoded = Fixture(name + ".zlib"); var expected = Fixture(name + ".decoded");
            foreach (var variant in new[] { "valid", "bad-adler", "truncated-checksum" })
            {
                var input = (byte[])encoded.Clone();
                if (variant == "bad-adler") input[^1] ^= 1;
                if (variant == "truncated-checksum") input = input[..^1];
                using var source = new CodecObservedSource(input);
                using var supply = new FiniteCodecSupply(source, input.Length);
                using var codec = new ZLibStream(supply, CompressionMode.Decompress, leaveOpen: true);
                var output = new byte[expected.Length]; var count = 0; string? error = null;
                try
                {
                    while (count < output.Length)
                    {
                        var read = codec.Read(output.AsSpan(count, Math.Min(1024, output.Length - count)));
                        count += read; if (read == 0) break;
                    }
                }
                catch (Exception e) when (e is InvalidDataException or CodecRangeExhaustedException) { error = e.GetType().Name; }
                Assert.InRange(count, 0, expected.Length); Assert.Equal(expected[..count], output[..count]);
                var suppliedAtExactLimit = supply.SuppliedBytes;
                int? zeroRead = null; string? zeroError = null;
                if (error is null)
                    try { zeroRead = codec.Read(Span<byte>.Empty); }
                    catch (Exception e) when (e is InvalidDataException or CodecRangeExhaustedException) { zeroError = e.GetType().Name; }
                var suppliedAfterZeroRead = supply.SuppliedBytes;
                int? probeRead = null; string? probeError = null;
                if (error is null && zeroError is null)
                    try { probeRead = codec.Read(new byte[1]); }
                    catch (Exception e) when (e is InvalidDataException or CodecRangeExhaustedException) { probeError = e.GetType().Name; }
                observations.Add(new { name, variant, decodedLimit = expected.Length, count, error,
                    suppliedAtExactLimit, zeroRead, zeroError, suppliedAfterZeroRead, probeRead, probeError,
                    suppliedAfterProbe = supply.SuppliedBytes, source.ReadCallbacks,
                    probeIsSeparatelyDeclaredExperiment = true, productionExtraByteAllowanceApproved = false });
            }
        }
        if (Environment.GetEnvironmentVariable("PDFLIBRARY_CODEC_LIMIT_CAPTURE") is { Length: > 0 } capture)
        {
            using var file = new FileStream(capture, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(file, new { runtime = Environment.Version.ToString(), observations });
        }
    }

    [Fact(Timeout = 60000)]
    public void CharacterizePinnedRuntimeMemberFramingAgainstIndependentSmallFixtures()
    {
        var observations = new List<CodecObservation>();
        foreach (var name in new[] { "empty", "stored", "fixed", "dynamic" })
        {
            var encoded = Fixture(name + ".zlib"); var expected = Fixture(name + ".decoded");
            Assert.InRange(encoded.Length, 1, 4096); Assert.InRange(expected.Length, 0, 4096);
            var valid = Decode(name + "/valid", encoded);
            observations.Add(valid);
            Assert.Null(valid.ErrorType); Assert.Equal(expected, valid.Decoded);
            Assert.Equal(encoded.Length, valid.SuppliedBytes);
            Assert.Equal(encoded.Length, valid.SourceReadCallbacks);
            var trailing = Decode(name + "/trailing-byte", [.. encoded, 99]);
            observations.Add(trailing);
            Assert.Null(trailing.ErrorType); Assert.Equal(expected, trailing.Decoded);
            Assert.Equal(encoded.Length, trailing.SuppliedBytes);
            var second = Decode(name + "/second-member", [.. encoded, .. Fixture("empty.zlib")]);
            observations.Add(second);
            Assert.Null(second.ErrorType); Assert.Equal(expected, second.Decoded);
            Assert.Equal(encoded.Length, second.SuppliedBytes);
            foreach (var (label, offset) in new[] { ("bad-header", 1), ("bad-adler", encoded.Length - 1) })
            {
                var corrupt = (byte[])encoded.Clone(); corrupt[offset] ^= 1;
                var result = Decode(name + "/" + label, corrupt); observations.Add(result);
                Assert.Equal(nameof(InvalidDataException), result.ErrorType);
            }
            for (var length = 0; length < encoded.Length; length++)
            {
                var result = Decode(name + "/prefix-" + length, encoded[..length]); observations.Add(result);
                Assert.Equal(nameof(CodecRangeExhaustedException), result.ErrorType);
                Assert.Equal(length, result.SuppliedBytes);
            }
        }
        if (Environment.GetEnvironmentVariable("PDFLIBRARY_CODEC_CAPTURE") is { Length: > 0 } capture)
        {
            using var file = new FileStream(capture, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(file, new { runtime = Environment.Version.ToString(), observations });
        }
    }

    private static byte[] Fixture(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props"))) directory = directory.Parent;
        Assert.NotNull(directory);
        return File.ReadAllBytes(Path.Combine(directory.FullName, "tests", "fixtures", "I06", name));
    }

    private static CodecObservation Decode(string label, byte[] encoded)
    {
        using var source = new CodecObservedSource(encoded);
        using var supply = new FiniteCodecSupply(source, encoded.Length);
        using var codec = new ZLibStream(supply, CompressionMode.Decompress, leaveOpen: true);
        var output = new byte[4096]; var count = 0; var reads = new List<int>(); string? error = null;
        try
        {
            while (true)
            {
                Assert.True(count < output.Length);
                var read = codec.Read(output.AsSpan(count, Math.Min(1024, output.Length - count)));
                reads.Add(read); count += read;
                if (read == 0) break;
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or CodecRangeExhaustedException)
        {
            error = exception.GetType().Name;
        }
        return new(label, encoded.Length, supply.SuppliedBytes, source.ReadCallbacks, reads.ToArray(),
            output[..count], error);
    }

    private sealed record CodecObservation(string Case, int EncodedBytes, int SuppliedBytes,
        int SourceReadCallbacks, int[] ReturnedReads, byte[] Decoded, string? ErrorType);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SupplyDisposalInvalidatesItOnceAndHonorsOriginalSourceOwnership(bool leaveOpen)
    {
        using var source = new CodecObservedSource(new byte[] { 11 });
        var supply = new FiniteCodecSupply(source, 1, leaveOpen: leaveOpen);
        supply.Dispose(); supply.Dispose();
        Assert.False(supply.CanRead);
        Assert.Throws<ObjectDisposedException>(() => supply.Read(new byte[1]));
        Assert.Equal(leaveOpen ? 0 : 1, source.DisposeCalls);
        Assert.Equal(leaveOpen, source.CanRead);
    }

    [Fact]
    public void SupplyPrechecksExactCallerCancellationBeforeReadingSource()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        using var source = new MemoryStream(new byte[] { 11 });
        using var supply = new FiniteCodecSupply(source, 1, cancellation.Token);
        var error = Assert.Throws<OperationCanceledException>(() => supply.Read(new byte[1]));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(0, source.Position); Assert.Equal(0, supply.SuppliedBytes);
    }

    [Fact]
    public void FiniteSupplyReturnsOneByteAndRefusesBeyondItsDeclaredRange()
    {
        using var source = new MemoryStream(new byte[] { 11, 22, 33 });
        using var supply = new FiniteCodecSupply(source, 2);
        var buffer = new byte[4];
        Assert.Equal(1, supply.Read(buffer)); Assert.Equal(11, buffer[0]);
        Assert.Equal(1, supply.Read(buffer)); Assert.Equal(22, buffer[0]);
        Assert.Throws<CodecRangeExhaustedException>(() => supply.Read(buffer));
        Assert.Equal(2, supply.SuppliedBytes); Assert.Equal(2, source.Position);
        Assert.Equal(0, supply.Read(Span<byte>.Empty));
    }
}

internal sealed class CodecRangeExhaustedException : IOException { }

internal sealed class CodecObservedSource(byte[] bytes) : MemoryStream(bytes)
{
    internal Action? BeforeRead { get; init; }
    internal Exception? ReadFailure { get; init; }
    internal Exception? DisposeFailure { get; init; }
    internal int ReadCallbacks { get; private set; }
    public override int Read(Span<byte> buffer)
    {
        ReadCallbacks++; BeforeRead?.Invoke();
        if (ReadFailure is not null) throw ReadFailure;
        return base.Read(buffer);
    }
    internal int DisposeCalls { get; private set; }
    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeCalls++;
        base.Dispose(disposing);
        if (disposing && DisposeFailure is not null) throw DisposeFailure;
    }
}

internal sealed class FiniteCodecSupply(Stream source, int encodedLength,
    CancellationToken token = default, bool leaveOpen = true) : Stream
{
    private bool disposed;
    internal int SuppliedBytes { get; private set; }
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        token.ThrowIfCancellationRequested();
        if (buffer.IsEmpty) return 0;
        if (SuppliedBytes >= encodedLength) throw new CodecRangeExhaustedException();
        var read = source.Read(buffer[..1]);
        if (read == 0) throw new CodecRangeExhaustedException();
        SuppliedBytes += read;
        return read;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposed) return;
        disposed = true;
        if (disposing && !leaveOpen) source.Dispose();
        base.Dispose(disposing);
    }
    public override bool CanRead => !disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => encodedLength;
    public override long Position { get => SuppliedBytes; set => throw new NotSupportedException(); }
    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
