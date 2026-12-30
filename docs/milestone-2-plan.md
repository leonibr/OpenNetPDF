# Milestone 2 · Improve large-document performance

Start with the published `0.1.0-alpha.1` package and the verified
`0.1.0-alpha.2` candidate. Use the candidate as the implementation baseline
for new work. Keep the [compatibility gate](../tests/integration/PreviewCompatibility/README.md)
as a release requirement.

1. **Measure the fixed inputs.** Run the
   [package benchmark](../tests/integration/LargeDocumentPerformance/README.md)
   on compact, illustrated, and attachment-heavy inputs. Record package
   and fixture hashes, CPU, SDK, runtime, and per-sample outcomes. Keep
   managed allocation and RSS high-water measurements separate.
2. **Select an operation and target.** Use repeatability and absolute cost
   to select the first trial. Before editing Core, record the primary
   metric, required improvement, and the allowed regression on the other
   workloads. Avoid setting latency targets below the observed run-to-run
   variation. Use a separate trial checkout.
3. **Protect the public contract.** Compare strict and deferred outcomes,
   page geometry, and selected-page text. For a changed path, run the
   existing reader and preview tests plus a focused regression for any
   changed refusal, cancellation, or ownership behavior. Check exact
   budget boundaries if the change affects accounting.
4. **Verify the package.** Test the candidate from an isolated local feed.
   Repeat baseline and candidate samples on the same machine and fixed
   inputs, alternating order for the final comparison. Run the release
   checks and the package compatibility gate for the exact commit.

A verified candidate needs a measured improvement on the selected workload
and passing compatibility checks. Report the full comparison, including
unchanged cases and regressions. Keep experimental attachment measurements
separately labeled in the release evidence.

## First trial target

Profile the final-page text extraction of *The Grid at Dusk* after lazy
indexing. On the pinned benchmark host the `0.1.0-alpha.2` median was
14.95 seconds, with a 14.93–15.71 second range over five fresh processes.
Strict open for that file took 1.51 seconds. The first target is a paired
median at least 20% lower for selected text on that fixture. Require repeated
evidence before rejecting a trial for a difference inside normal run-to-run
variation.

Use the same fixtures, caps, and selected page for each trial. Reject
reproducible regressions above 10% in median latency, managed allocation,
or incremental peak RSS on the other measured operations. Keep the text
hash, page geometry, exception behavior, and stream ownership checks.

The first diagnostic trace used .NET's sampled-thread-time profile on the
verified alpha.2 package. `FileStream.Length` was the largest exclusive
managed frame outside wait methods. The samples led through
`ReadUnicodeFontBytes` in the
[font stream reader](../src/OpenNetPdf/BlankPageParser.UnicodeFontReading.Streams.cs).
That makes repeated file-length checks during embedded-font reads the first
hypothesis to test. The trace samples thread time, including waits. Its
percentages are not operation CPU percentages. Confirm the cost with a
targeted trial before changing read or work-accounting behavior.
