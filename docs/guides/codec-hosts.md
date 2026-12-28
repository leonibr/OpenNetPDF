# R1 codec portability

R1 Flate readers, PNG registration and PDF/PNG encoders use a managed RFC 1950/1951
codec. These paths impose no operating-system, architecture, RID or exact-runtime-
patch check on .NET 10. Consumers install the same `net10.0` packages on their
runtime-supported platform; they do not select a platform-specific OpenNetPDF package.

Source portability does not certify every OS/architecture or trimming/NativeAOT.
The previous Windows/Linux native-codec qualification remains historical evidence.

## Formats and compatibility

The decoder accepts the existing zlib-wrapped stored, fixed-Huffman and dynamic-
Huffman Deflate blocks. Header/window rules, Adler-32, strict finite member/trailer
completion, predictors, filter chains, encoded origins and typed errors remain
binding. Raw Deflate, gzip, preset dictionaries and concatenated members are not
silently accepted through this seam. Truncated/checksum-invalid data is malformed;
FDICT and declared trailing data retain their existing unsupported refusal.

The encoder uses bounded deterministic LZ77 and fixed Huffman coding. Compressed
bytes and lengths may differ from earlier versions using the platform codec;
consumers must not depend on compressed-byte identity or a particular ratio.
Count and emit, including different input partitions, produce the same new codec
bytes. Uncompressed/None/blank behavior retains its independent path.

## Limits, ownership and failure

The portable resource contract
keeps all existing logical decoder/encoder admissions and public defaults. Fixed
owned managed buffers replace the runtime-native workspace; no package dependency,
pool or native codec is added to Core. Predictor rows, chain edges/drivers, parser
objects, raw commands, image planes and output retain their separate admissions.

Accepted-byte, lifetime, storage and abstract-work limits remain binding. The
existing one-byte quarantine can validate completion at an exact output limit;
extra output never reaches a parser or predictor. Bounded internal checkpoints
preserve cancellation/deadline handling during zero-output progress. Async paths
await real source/sink I/O. Disposal abandons decoding without draining, finalizes
a healthy encoder once, and clears owned plaintext/references before refund.

These are logical owner limits, not a physical heap/process-memory cap. Runtime,
GC, concurrency and unrelated application allocations remain external costs.
No measured CPU, allocation, peak-memory, low-memory or compression-ratio claim is
made. Benchmarks, fuzz/corpus, independent rendering and broader execution evidence
retain their stated residual/deferred status.

## Shared sample and later trains

Use the existing `/features/PDF-002` Flate/predictor journeys and
`/features/PDF-014/png` PNG/alpha journeys. They exercise public APIs, fixed bounded
resources and representative refusals. Displayed process runtime/RID values are
informational; they do not select the managed R1 codec or authenticate a runtime.

Unconverted later-train pattern-scope and inline-rendering paths still use the
platform codec under their separate legacy eligibility checks. This increment
does not activate or accept them, resume PDF-055, or establish every shipped API's
portability. Their restrictions do not gate the selected R1 managed paths.
