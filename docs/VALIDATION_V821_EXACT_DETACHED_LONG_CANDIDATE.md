# V821 — exact detached long candidate

Baseline `f0c0d4aff9c3f0c6b17cbd7ffcfe9bf08b88cd06`. Linux actual EditorHome/Chromium, synthetic copies only. Separate host/artifact and authoring-tool binary copies for baseline and candidate; same UI assets. No production deployment.

## Candidate and proof boundary

The existing primary scalar, detached string and reference exact candidate path already avoids the third semantic inspection after a complete before/after validation. Detached long retained the separate `inspectEffective` and full staged/final `Context` validation despite a valid long repeat proof. It was the remaining unrelated-object scaling in the apply stage.

The new optional authoring result `repeatProof.detachedLong` is returned only for a clean same-owner existing root single long data change, no raw/mixed/peer drafts, matching original/owner draft bytes, valid before and after metadata, unchanged complete physical observations and ownership sets. It binds exact original and normalized candidate text hashes. Old tools omit the new marker. The host requests the proof only on supported clean detached property surfaces and requires the same hashes, complete server-owned context ownership set, exact complete candidate-unit equality and no retained overlay. Unsupported or mismatched evidence uses the existing full semantic validation. The admission native inventory proof is now offered for this exact candidate route. Fresh original and staged physical captures still verify every owned source; final external observation rechecks, checkpoint and final physical write validation are unchanged. No proof lives across saves or comes from the browser.

The tool/core checks cover exact result equality, absent/dirty original or peer fallback, wrong candidate hash/ownership, old-tool fallback, intervening external changes and full candidate captures. Both native inventory and physical capture evidence remain transaction-bound.

## Profiling

Fresh baseline mixed detached-integer run: file 1166.4ms, command 1360.9ms, host apply 385.4ms, confirmation 209.7ms. Initial candidate pilot: 877.6/1083.5/196.4/190.8ms. Pilot is not the paired result.

Actual ABBA (base, candidate, candidate, base), five warm independent integer saves per run, 10 samples per side per scenario (ms, median). Mixed sequence includes basic string/long repeated edits before independent long. Isolated integer sequence includes only initial basic string/long and detached string edits before the five independent long saves.

| 400 object scenario | Baseline → candidate |
|---|---:|
| Mixed file completion | 1018.1→1013.5 |
| Mixed success | 1110.0→1061.3 |
| Mixed command ready | 1245.9→1219.9 |
| Mixed apply | 371.5→219.1 |
| Mixed final confirm | 180.1→243.6 |
| Integer-only file completion | 967.7→863.5 |
| Integer-only success | 1091.5→918.8 |
| Integer-only command ready | 1264.3→1151.3 |
| Integer-only apply | 294.6→200.1 |
| Integer-only final confirm | 185.6→175.2 |

Apply trace (detach integers) confirms `bodyUnits` 3→1 and `inspectEffective` 4→2 in both sequences. Mixed `inspectEffective` elapsed total 167.3→43.2ms, `mixedOwnerCopyEdits` 102.6→89.4ms; integer-only `inspectEffective` 124.3→53.7ms and `mixedOwnerCopyEdits` 81.4→81.3ms. Exact long marker 12 occurrences per candidate scenario across two runs (five timed saves plus final independent integer edit in each).

The previous mixed file latency regression did not become a robust file improvement (essentially unchanged); single-repeat file completion improved ~11%. The confirmation path was deliberately not modified. Mixed final confirmation increased in the paired sample; it still executes `informationGuardBatch` 7, `reviewSummary` 2, `blueprintPropertyObservations` 2, `validateLongDataOverlay` 1, `inspectEffective` 2 (median call counts). Mixed guard batch cumulative 49.3→76.2ms, inspect 46.1→80.7ms; integer-only guard batch 62.1→52.7ms, inspect 45.0→46.4ms. This repeated metadata/physical confirmation evidence is the next measured bottleneck; no final write checks were removed.

## Paired 40/400 UI matrix

Actual file, success, readiness (ms, median). 400 basic/independent integer and basic string rows are the preceding ABBA; other rows are one matched baseline/candidate run. Restore includes warm/cold first and last editability, command readiness and real search. Do not infer universal timing gains from single samples.

| 객체 | 창/편집 | 파일 완료 | 성공 표시 | 명령 준비 | 성공 후 지연 |
|---:|---|---:|---:|---:|---:|
| 40 | 기본 문자열 | 528.6→479.9 | 517.9→542.3 | 600.9→635.4 | 97.4→95.5 |
| 40 | 기본 정수 | 528.5→452.4 | 526.6→529.5 | 616.0→615.9 | 79.3→89.5 |
| 40 | 독립 정수 | 543.1→540.2 | 553.6→459.1 | 643.3→548.9 | 87.2→74.3 |
| 40 | 독립 문자열 | 540.2→538.1 | 530.9→546.1 | 618.1→649.2 | 89.3→103.1 |
| 40 | 기본 참조 | 544.7→587.5 | 591.2→545.6 | 672.4→630.9 | 88.7→84.7 |
| 40 | 독립 참조 | 797.5→744.3 | 781.1→720.6 | 884.2→799.1 | 112.7→92.5 |
| 400 | 기본 문자열 | 862.6→870.4 | 904.1→925.6 | 1065.5→1092.8 | 153.4→166.2 |
| 400 | 기본 정수 | 924.3→828.2 | 933.2→864.0 | 1100.8→1006.2 | 143.9→149.4 |
| 400 | 독립 정수 | 1018.1→1013.5 | 1110.0→1061.3 | 1245.9→1219.9 | 137.3→148.4 |
| 400 | 독립 문자열 | 857.5→760.2 | 868.6→860.3 | 1018.8→998.8 | 150.2→139.8 |
| 400 | 기본 참조 | 906.2→790.6 | 939.5→839.7 | 1108.4→989.0 | 133.6→123.6 |
| 400 | 독립 참조 | 860.3→1004.4 | 823.3→1110.8 | 950.0→1311.5 | 141.9→139.7 |

| 객체 | 창 | 복원 | 첫 편집 | 마지막 편집 | 명령 준비 | 실제 검색 | 응답 bytes |
|---:|---:|---|---:|---:|---:|---:|---:|
| 40 | 0 | warm | -→- | -→- | 159→76 | 929→724 | 92078→93384 |
| 40 | 0 | cold | -→- | -→- | 405→382 | 1488→1522 | 71453→71417 |
| 40 | 1 | warm | 107→179 | 107→179 | 254→297 | 542→600 | 42715→43314 |
| 40 | 1 | cold | 694→649 | 694→649 | 694→649 | 1429→1374 | 95341→96773 |
| 40 | 8 | warm | 162→161 | 163→161 | 550→486 | 830→858 | 69738→69738 |
| 40 | 8 | cold | 515→551 | 716→746 | 971→1000 | 1320→1289 | 121155→120498 |
| 400 | 0 | warm | -→- | -→- | 95→90 | 1337→1295 | 285438→285044 |
| 400 | 0 | cold | -→- | -→- | 409→374 | 2160→1714 | 289173→284273 |
| 400 | 1 | warm | 307→278 | 307→278 | 457→448 | 882→874 | 92333→92822 |
| 400 | 1 | cold | 793→883 | 793→883 | 792→883 | 2120→2104 | 314218→315073 |
| 400 | 8 | warm | 462→454 | 463→454 | 751→757 | 1302→1308 | 133887→134558 |
| 400 | 8 | cold | 609→632 | 1582→1178 | 2524→1960 | 3143→2715 | 506225→507368 |

## Timing rechecks and result

The one matched 400 detached reference sample was slower (950.0→1311.5ms command); reverse ABBA recheck (candidate/base/base/candidate, 10 warm samples per side) did not reproduce that direction: file 960.8→940.4ms, success 1012.6→918.3ms, readiness 1257.3→1107.7ms. No reference-path speedup is claimed because the change is the detached integer admission only. 40 one-window restore reverse ABBA warm command candidate/base/base/candidate 347/314/219/242ms, real search 599/642/551/509ms; cold command 678/654/786/655ms, search 1185/1299/1509/1481ms. The small warm command delay remains a variable sample; no restore-path structural improvement is claimed. All restore/search scenarios passed.

## Verified protection

- 87/87 isolated Chromium runs passed (2 initial baseline/pilot, 8 paired, 69 matrix, 8 reverse timing rechecks); each runner reported `remaining: 0`. Reaped owned children: Chromium 174, dotnet 137, crashpad 87.
- Actual 400 long proof trace: five independent candidate proofs and persisted exact values; same host with old authoring binary returned no new proof and full fallback remained functional. Actual source change before apply refused the write and retained input; changed physical owner before final Confirm refused the write; lost staging response retained an unconfirmed exact draft; lost final response persisted once and restarted with the exact saved integer.
- Actual 40/400 basic/independent string/integer/reference, unchanged peer card identity, independent unsaved peer and restart; external stored working-copy filter/map freshness; 0/1/8 restoration and actual search; reference stale/permission/rename/owner/missing/mixed/dirty/fallback/lost responses, malformed picker; closed-view receipt binding; Worker Review supersession/review/adoption; retirement cancel, delete, recover, peer same-ID unchanged.
- Ordinary scalar and repeated detached long (including actual proof), reference/picker/reopen, delete/recover compiler 0 and project DLL access 0. Explicit Run selected actual linked data (compiler 7, DLL 84).
- Exact tool, SlotBatch gate, native inventory and metadata validation index core probes passed. Native Windows runtime unverified. No user data, main, or deployment.

Adopt the exact detached long path based on the repeatable reduction in host apply work and the independently measured file/ready improvement, without claiming faster final physical confirmation. Remaining bottleneck: final confirmation repeated guard batches and independent source metadata projections; full physical write/permission/conflict checks remain mandatory. Mixed integer apply is still hundreds of milliseconds and user-visible save remains around one second, not tens of milliseconds.
