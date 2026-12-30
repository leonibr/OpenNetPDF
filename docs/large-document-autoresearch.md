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
