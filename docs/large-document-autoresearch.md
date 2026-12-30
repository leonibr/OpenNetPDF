# Large-document text extraction autoresearch

The baseline is the archived `0.1.0-alpha.3` Core package from commit
`cdb56d5`. The target was a 95% reduction in median latency for the last
page of *The Grid at Dusk*, measured after lazy indexing. Both package builds
used the [same benchmark](../tests/integration/LargeDocumentPerformance/README.md)
and fixture bytes as milestone 2. Each round used three fresh processes on
logical CPU 7 with .NET 10.0.14. The measured phase starts at first text
extraction. Diagnostic serialization and glyph hashing occur afterward.

The archived baseline measured **10,048.8 ms**, making the target **502.4 ms**.
Each round checked page count, page geometry, selected text, and the
serialized glyph sequence against that baseline. A round could become the
incumbent if it improved latency and stayed within a 10% increase in both
managed allocations and added peak RSS.

## Twenty rounds

The two variables were the full file-length check interval during bounded
CPU work and the maximum JPEG entropy scan length already present in the
lexer buffer. A JPEG scan length of zero disabled the scan. Production
code uses fixed settings.

| Round | Length checks (work calls) | JPEG scan (bytes) | Median ms | Added peak RSS MB | Search decision |
| ---: | ---: | ---: | ---: | ---: | --- |
| 1 | 16 | 0 | 6183.2 | 34.04 | discard |
| 2 | 16 | 256 | 5608.5 | 30.69 | retain |
| 3 | 16 | 1024 | 5614.7 | 32.53 | discard |
| 4 | 16 | 4096 | 5611.2 | 33.58 | discard |
| 5 | 64 | 0 | 5681.6 | 29.17 | discard |
| 6 | 64 | 256 | 5465.0 | 33.47 | discard |
| 7 | 64 | 1024 | 5451.9 | 33.28 | discard |
| 8 | 64 | 4096 | 5454.9 | 33.72 | discard |
| 9 | 256 | 0 | 5633.4 | 33.47 | discard |
| 10 | 256 | 256 | 5407.0 | 28.57 | retain |
| 11 | 256 | 1024 | 5418.6 | 28.13 | discard |
| 12 | 256 | 4096 | 5424.8 | 28.52 | discard |
| 13 | 1024 | 0 | 5588.0 | 31.07 | discard |
| 14 | 1024 | 256 | 5420.7 | 29.39 | discard |
| 15 | 1024 | 1024 | 5408.9 | 28.25 | discard |
| 16 | 1024 | 4096 | 5398.4 | 33.35 | discard |
| 17 | 4096 | 0 | 5615.3 | 28.16 | discard |
| 18 | 4096 | 256 | 5418.0 | 33.09 | discard |
| 19 | 4096 | 1024 | 5420.0 | 28.43 | discard |
| 20 | 4096 | 4096 | 5406.6 | 28.52 | retain |

Round 10 was selected for follow-up. Round 20 was 0.42 ms faster, with a
16 times longer interval between full length checks. All 20 rounds matched
the baseline geometry, text, and glyphs.

## Trace-driven follow-up

A trace of round 10 showed that legacy font validation was calling the
full file-length check directly while working on the already-owned font
bytes. The follow-up uses the same bounded length-check policy during that
CPU-only validation, keeps cancellation and deadlines on every check, and
checks the file length before handing off the admission result. The JPEG
scan stops before marker bytes and retains both work charges. Its scalar
fallback preserves the failing offset near a limit.

Five fresh processes using the repacked Core library confirmed a **1,364.7 ms**
median, an **86.4% reduction** from the archived baseline. It allocated
8.136 MB managed and added 26.57 MB peak RSS, compared with 8.144 MB and
28.55 MB at baseline. Page geometry, text, and glyphs matched. The 95%
latency target remains open.

Raw observations, the sweep driver, and traces are under
`artifacts/autoresearch/` in the research worktree.

## Verification

The full Core Release suite passed 2,397 tests with 186 existing skips.
The local repack passed all 19 package compatibility variants and the four
runnable guide examples. The three-workload package rerun matched every
measured fixture's geometry and selected text. Attachment-heavy selected
text took 459 ms, compared with 671 ms in the archived baseline.

The first compact control ran alongside the test build and showed higher
latency even for operations outside extraction. A quiet follow-up alternated
five fresh archived and candidate processes per operation. Compact latency
deltas ranged from −1.79% to −0.02%, managed allocation changes stayed
within 0.15%, and the largest peak-RSS increase was 6.68%.


## Rounds 21–40

Astra ran a second 20-round sweep from `68da4a7`. The original baseline,
fixture, selected page, package workflow, and 502.4 ms target carried
forward. Each round used three fresh processes on the same pinned CPU.
The sweep used the existing benchmark worker with a Release lab assembly.
The retained setting was then rebuilt and packed for verification.
The sweep compared page geometry, text, and serialized glyphs. All 60
samples matched the archived baseline.

The sweep varied the font-validation work path and the number of aligned
32-bit checksum words processed per batch. The strategies removed
duplicate callback checks from the charge, then from the byte visit,
then used the reader's earlier deadline for the visit. The fourth
strategy also called the reader budget directly. A batch size of zero
used scalar checksum reads. The batch path charges the same work and
returns to scalar reads near a limit.

| Round | Strategy | Words per batch | Median ms | Search decision |
| ---: | ---: | ---: | ---: | --- |
| 21 | 1 | 0 | 1234.7 | retain |
| 22 | 1 | 4 | 980.5 | retain |
| 23 | 1 | 16 | 969.9 | retain |
| 24 | 1 | 64 | 963.3 | retain |
| 25 | 1 | 256 | 969.5 | discard |
| 26 | 2 | 0 | 1068.7 | discard |
| 27 | 2 | 4 | 984.4 | discard |
| 28 | 2 | 16 | 974.1 | discard |
| 29 | 2 | 64 | 969.1 | discard |
| 30 | 2 | 256 | 964.7 | discard |
| 31 | 3 | 0 | 952.9 | retain |
| 32 | 3 | 4 | 900.7 | retain |
| 33 | 3 | 16 | 895.2 | retain |
| 34 | 3 | 64 | 884.1 | retain |
| 35 | 3 | 256 | 882.6 | retain |
| 36 | 4 | 0 | 928.8 | discard |
| 37 | 4 | 4 | 882.8 | discard |
| 38 | 4 | 16 | 879.3 | retain |
| 39 | 4 | 64 | 869.7 | retain |
| 40 | 4 | 256 | 871.8 | discard |

Round 39 retained direct reader-budget accounting with 64-word batches.
Its 869.7 ms median was a **91.35% reduction** against the original
10,048.8 ms baseline. Measured managed allocation was 8.14 MB and added
peak RSS was 25.70 MB. The result remained above the 502.4 ms target.

Raw observations and the lab patch are in `artifacts/autoresearch/`
in the second research worktree.

The independently paired verification used the fixed local package and the
prior retained build, alternating order across five fresh processes per
build and operation. Illustrated extraction measured **1,370.5 → 946.9 ms**
(30.9% lower), with exact geometry, text, and glyph parity. Against the
original baseline, the fixed package reduced latency by **90.58%**. The
difference from the lab median was retained in the evidence. Across the
15 operation and fixture combinations, the largest increases were 2.70%
in latency, 0.70% in managed allocation, and 2.19% in added peak RSS.
The full Core suite passed 2,397 tests with 186 existing skips. All 19
package compatibility variants and four guide examples passed against the
local Core repack and the archived alpha.3 Layout package.
