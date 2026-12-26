using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class MeasurementChildCleanupTests
{
    [Fact(Timeout = 15000)]
    public async Task CleanupReceiptUsesStableOwnedProcessStateAfterObserverStops()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pdf-library-cleanup-receipt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var factory = new StaleHasExitedFactory();

        try
        {
            var result = await ProcessExperiment.RunChild(directory, 0, "--single-letter", CancellationToken.None, processFactory: factory);

            Assert.Equal("complete", result.status);
            Assert.Equal(0, result.exitCode);
            Assert.True(factory.StaleReadWasAvailableWhileObserverWasActive);
            Assert.False(factory.StaleReadWasConsumed);
            using var persisted = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "child-00.status.json")));
            Assert.True(persisted.RootElement.GetProperty("cleanupComplete").GetBoolean());
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class StaleHasExitedFactory : ProcessExperiment.IChildProcessFactory
    {
        private int _staleReadWasAvailableWhileObserverWasActive;
        private int _staleReadWasConsumed;
        internal bool StaleReadWasAvailableWhileObserverWasActive => Volatile.Read(ref _staleReadWasAvailableWhileObserverWasActive) != 0;
        internal bool StaleReadWasConsumed => Volatile.Read(ref _staleReadWasConsumed) != 0;

        public ProcessExperiment.IChildProcess Start(ProcessStartInfo startInfo)
        {
            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in startInfo.ArgumentList) start.ArgumentList.Add(argument);
            foreach (var (key, value) in startInfo.Environment) start.Environment[key] = value;
            return new StaleHasExitedProcess(Process.Start(start)!,
                () => Interlocked.Exchange(ref _staleReadWasAvailableWhileObserverWasActive, 1),
                () => Interlocked.Exchange(ref _staleReadWasConsumed, 1));
        }
    }

    private sealed class StaleHasExitedProcess(Process process, Action staleReadAvailable, Action staleReadConsumed) : ProcessExperiment.IChildProcess
    {
        private readonly TaskCompletionSource _observerObservedExit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _finalSampleStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _firstCleanupRead = new(false);
        private int _finalSampleActive;
        private int _activeHasExitedReads;

        public int Id => process.Id;
        public Stream StandardOutput => process.StandardOutput.BaseStream;
        public Stream StandardError => process.StandardError.BaseStream;
        public bool HasExited
        {
            get
            {
                if (Volatile.Read(ref _finalSampleActive) == 0)
                {
                    var exited = process.HasExited;
                    if (exited) _observerObservedExit.TrySetResult();
                    return exited;
                }

                if (Interlocked.Increment(ref _activeHasExitedReads) == 1)
                {
                    staleReadAvailable();
                    _firstCleanupRead.Set();
                    return true;
                }
                staleReadConsumed();
                return false;
            }
        }
        public int ExitCode => process.ExitCode;
        public long WorkingSet64 => process.WorkingSet64;
        public long PrivateMemorySize64 => process.PrivateMemorySize64;
        public long PeakWorkingSet64 => process.PeakWorkingSet64;
        public void Kill(bool entireProcessTree) => process.Kill(entireProcessTree);
        public bool WaitForExit(int milliseconds) => process.WaitForExit(milliseconds);
        public async Task WaitForExitAsync(CancellationToken cancellationToken)
        {
            await process.WaitForExitAsync(cancellationToken);
            await _finalSampleStarted.Task.WaitAsync(cancellationToken);
        }
        public void Refresh()
        {
            process.Refresh();
            if (!_observerObservedExit.Task.IsCompleted || Interlocked.Exchange(ref _finalSampleActive, 1) != 0) return;
            _finalSampleStarted.TrySetResult();
            // Start the stale-read window after cleanup reaches it, rather than
            // assuming its continuation is scheduled within 500 ms on every host.
            if (!_firstCleanupRead.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Cleanup did not reach the injected stale read.");
            Thread.Sleep(500);
            Volatile.Write(ref _finalSampleActive, 0);
        }
        public void Dispose()
        {
            process.Dispose();
            _firstCleanupRead.Dispose();
        }
    }
}
