using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace PdfLibrary;

public readonly record struct PdfParagraphLineBreak(int Utf16Offset, bool Mandatory);

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Returns Unicode 17 default break opportunities; it does not wrap or split shaping contexts.</summary>
    public IReadOnlyList<PdfParagraphLineBreak> GetParagraphLineBreaks(string text,
        CancellationToken cancellationToken = default)
    {
        const string operation = "GetParagraphLineBreaks";
        ArgumentNullException.ThrowIfNull(text);
        EnterOperation(access: AuthorizationAccess.Facts); var started = Stopwatch.GetTimestamp(); long work = 0, storage = 0;
        try
        {
            ThrowIfDisposed(); Check(); Reserve(512);
            RequireCapacity(options.MaxTextCodeUnitsPerRun, text.Length, "MaxTextCodeUnitsPerRun", operation);
            RequireCapacity(options.MaxLifetimeTextCodeUnits - lifetimeTextUnits, text.Length, "MaxLifetimeTextCodeUnits", operation);
            using var analysis = ParagraphLineBreaking.Analyze(text, options.MaxTextCodeUnitsPerRun,
                Charge, Reserve, Release, Check);
            Reserve(64 + ArrayStorage(analysis.Breaks.Length, Unsafe.SizeOf<PdfParagraphLineBreak>()));
            var copy = new PdfParagraphLineBreak[analysis.Breaks.Length];
            for (int i = 0; i < copy.Length; i++)
            { Charge(1); var item = analysis.Breaks[i]; copy[i] = new(item.Utf16Offset, item.Mandatory); }
            var result = Array.AsReadOnly(copy);
            Check(); lifetimeTextUnits += text.Length;
            // Detached caller-owned immutable output survives builder disposal.
            // The full output/input overlap was admitted within this operation.
            return result;
        }
        finally { liveStorage -= storage; ExitOperation(); }
        void Check() => CheckBoundary(cancellationToken, started, options.Deadline, operation);
        void Charge(long amount)
        { while (amount > 0) { Check(); long step = Math.Min(1024, amount); ChargeContentWork(step, ref work, operation); amount -= step; } }
        void Reserve(long amount)
        {
            Check(); RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", operation);
            storage += amount; liveStorage += amount;
        }
        void Release(long amount) { storage -= amount; liveStorage -= amount; }
    }
}
