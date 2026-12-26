namespace OpenNetPdf;

// Authentication/preparation workspace joins the invoking owner's finite
// counters. The pre-source credential stage uses the same ceilings and hands
// its consumed work/remaining owned storage to the reader before parsing.
internal readonly record struct PdfSecurityWork(Action<long> Work,Action<long> Reserve,
    Action<long> Release,Action Check,Func<string,PdfException> Limit);
