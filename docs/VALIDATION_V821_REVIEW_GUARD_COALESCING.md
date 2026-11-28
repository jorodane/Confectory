# V821 — coalesced exact Review/Confirm guard snapshot

Baseline `9e8628d74a67f37cc4e0d8ce3562fc385ef15f57`. Actual Linux EditorHome + Chromium, synthetic copies only. Separate baseline and candidate host/artifact & authoring binaries; identical UI resources.

## Initial transport-only candidate scope

The direct property confirmation calls `ValidateReviewSelection` once during Review, again before candidate validation, and once more before the final file transaction. Each invocation had two `informationGuardBatch` requests (selection and observations), plus the final separate `informationGuardBatch` for CAS reads; seven total. The final physical overlay validation, review/confirm receipt, selected-source baseline checks, final CAS and durable recovery stay unchanged.

- An optional `combineObservations` request on the existing selection operation coalesces the exact selection guard chain and observation chain under one supplied draft snapshot. Both selection checks still execute. Combined observations require empty selection reads, empty property checks, no header/graph materialization and zero body reads; if not complete, the original observations and intermediate host reads run. Old tools return the existing response without `observationsComplete` and fall back.
- The host offers coalescing only for exact two-unit ordinary object/project selection, unchanged peer drafts and no blueprint/async/cell-removal or intersecting foreign groups. It retains the exact original guard request and compares project, namespace, units and selected IDs against current locked authoritative state after the intervening host checks. A changed snapshot, missing proof, or nonordinary path runs the original observation chain. All group, receipt, path, physical, external and permission checks remain.
- No memoized proof is shared across requests, Review/Confirm calls or projects. Each of the three `ValidateReviewSelection` invocations still performs both semantic guard chains on its own exact state. `ConfirmReviewed` and final physical CAS are unchanged.

## Initial candidate actual measurements

Fresh baseline mixed 400: file 959.6ms, commands 1206.8ms, Confirm 246.8ms, guard time 71.0ms. Pilot candidate: file 958.4ms, commands 1181.9ms, Confirm 155.2ms, guard time 39.6ms. Guard calls 7→4, 54 actual coalesced invocations in the mixed 18-save sequence.

ABBA (base/candidate/candidate/base, 10 warm detached integer samples each, medians in ms):

| 400 scenario | Baseline → candidate |
|---|---:|
| Mixed file completion | 873.8→870.3 |
| Mixed success | 945.4→881.1 |
| Mixed command ready | 1096.9→1031.5 |
| Mixed Apply | 188.5→244.3 |
| Mixed Confirm | 172.7→133.7 |
| Mixed Confirm guard elapsed sum | 56.7→28.7 |
| Integer-only file completion | 876.0→960.0 |
| Integer-only success | 898.8→1000.7 |
| Integer-only command ready | 1037.1→1156.7 |
| Integer-only Apply | 196.5→235.4 |
| Integer-only Confirm | 150.7→196.1 |
| Integer-only Confirm guard elapsed sum | 42.1→41.2 |

Both scenarios reduced guard request count 7→4. Mixed Apply time and integer-only confirmation increased in some samples even though Apply and subsequent semantic/physical validation code were not changed. InspectEffective remains two (mixed cumulative 41.0→45.7ms, isolated 48.3→62.5ms) and is sourced from the post-confirm primary/independent schema projections. The remaining graph/projection work is not claimed improved. The integer-only regression requires reverse ABBA recheck before adoption.

## Paired 40/400 UI matrix

400 basic string/integer and mixed detached integer rows derive from ABBA; the other rows are one matched baseline/candidate run (median of timed repeat edits). Restore warm/cold measures actual first/last editability, command readiness and actual search.

| 객체 | 창/편집 | 파일 완료 | 성공 표시 | 명령 준비 | 성공 후 지연 |
|---:|---|---:|---:|---:|---:|
| 40 | 기본 문자열 | 535.0→547.5 | 584.5→514.3 | 686.1→615.1 | 100.0→92.0 |
| 40 | 기본 정수 | 529.7→545.2 | 547.2→530.4 | 622.8→632.6 | 87.2→102.2 |
| 40 | 독립 정수 | 537.8→436.6 | 531.6→520.5 | 617.8→618.0 | 86.2→97.2 |
| 40 | 독립 문자열 | 783.4→540.2 | 704.5→547.4 | 856.8→651.1 | 152.3→103.7 |
| 40 | 기본 참조 | 573.5→591.4 | 479.1→614.7 | 562.7→689.5 | 84.7→92.9 |
| 40 | 독립 참조 | 657.6→559.0 | 684.7→700.3 | 762.7→808.7 | 92.4→94.8 |
| 400 | 기본 문자열 | 784.2→779.2 | 845.2→826.1 | 1039.6→1000.9 | 150.2→163.4 |
| 400 | 기본 정수 | 773.2→770.1 | 743.0→873.5 | 880.8→1000.9 | 141.8→126.8 |
| 400 | 독립 정수 | 873.8→870.3 | 945.4→881.1 | 1096.9→1031.5 | 150.1→138.9 |
| 400 | 독립 문자열 | 874.1→948.9 | 936.8→968.0 | 1074.4→1090.4 | 141.1→129.8 |
| 400 | 기본 참조 | 795.7→785.1 | 774.3→749.8 | 897.5→905.3 | 127.4→126.5 |
| 400 | 독립 참조 | 982.6→910.5 | 957.7→897.4 | 1075.7→1057.2 | 148.5→149.4 |

| 객체 | 창 | 복원 | 첫 편집 | 마지막 편집 | 명령 준비 | 실제 검색 | 응답 bytes |
|---:|---:|---|---:|---:|---:|---:|---:|
| 40 | 0 | warm | -→- | -→- | 131→161 | 792→805 | 92275→93347 |
| 40 | 0 | cold | -→- | -→- | 408→409 | 1474→1456 | 69834→70981 |
| 40 | 1 | warm | 237→182 | 237→182 | 351→315 | 623→572 | 53593→42152 |
| 40 | 1 | cold | 691→703 | 691→703 | 691→703 | 1414→1405 | 96465→94977 |
| 40 | 8 | warm | 244→246 | 244→246 | 704→678 | 1511→970 | 72805→69774 |
| 40 | 8 | cold | 657→635 | 865→853 | 1108→1119 | 1434→1443 | 121191→119214 |
| 400 | 0 | warm | -→- | -→- | 137→179 | 1489→1626 | 284860→284932 |
| 400 | 0 | cold | -→- | -→- | 405→406 | 2181→2191 | 286579→288030 |
| 400 | 1 | warm | 223→207 | 223→207 | 609→370 | 1086→925 | 93479→93457 |
| 400 | 1 | cold | 790→788 | 790→788 | 790→788 | 2132→2162 | 315051→313782 |
| 400 | 8 | warm | 603→482 | 603→482 | 961→753 | 1540→1332 | 133995→132814 |
| 400 | 8 | cold | 638→672 | 1157→1199 | 1802→2024 | 2512→2797 | 508820→507404 |

## First candidate recheck (not adopted on its own)

Reverse ABBA of the transport-only candidate: mixed detached integer file 967.2→770.0, command 1202.5→918.6, Confirm 223.0→129.5ms, guard 57.9→33.2ms. Isolated integer file 876.5→920.2 and command 1058.6→1157.6ms; Confirm 177.6→154.7 and guard 60.1→30.5ms. The isolated end-to-end regression persisted, so the first candidate alone was not adopted. 40 basic reference recheck file 557.9→583.5, commands 659.0→687.6ms, Confirm 55.9→52.8ms. All 91 isolated runs of the first candidate comparison passed, but this is not final candidate evidence.

## Final candidate design (additional exact direct-transaction proof)

The direct property receipt creates one private synchronous guard scope bound to the actual draft-state object, selected IDs and managed thread; finally removes it on success, failure or response loss. The first actual selection+observations call can additionally return `pureDataSnapshot` only if the tool verifies a version-3 two-unit single-root scalar receipt, exact owner/manifest source identities, no raw or mixed shape, no retained guards or native/property/assignment scope, no blueprint/async/cell-removal, no dirty peer or other group. Previously confirmed clean scalar receipts are permitted only when equally exact and no active group remains. This explicitly excludes reference, native/typed/property, mixed, unknown and dirty receipts from transaction reuse. Reference saves can still use the original within-call coalescing where eligible.

The same-authoritative-state, same-project/namespace/units/selected exact snapshot can reuse only these pure guards for the subsequent ValidateReviewSelection calls within the scoped direct command. Every host group/receipt guard still executes, and state mismatch invalidates the memo and invokes the original path. No physical read/permission/ownership check or final CAS is skipped; the final separate guard batch remains. Ordinary explicit Review never binds this scope. An old tool without the optional pure/combined result uses the original path. Controlled tests exercise changed snapshot, changed identity, dirty peer, blueprint, mixed selection, incomplete result, wrong thread, wrong state, scope exit, clean retained ordinary receipt and non-scalar retained receipt.

A strict initial transaction prototype refused any retained peer receipt; actual diagnostic confirmed this prevented reuse after the first two saves, so the pure gate now validates each retained clean scalar receipt rather than ignoring it. Final candidate pilot, isolated 400: file 765.7ms, commands 1104.0ms, Confirm 106.5ms; 9 actual confirmations each two guard requests, 18 actual transaction guard reuse events. Paired results below are required before adoption.

Final candidate ABBA (same baseline, separate exact final tool/host; 10 warm independent integer samples per side):

| 400 scenario | Baseline → final candidate (ms) |
|---|---:|
| Mixed file completion | 966.5→929.2 |
| Mixed success | 1052.0→971.2 |
| Mixed command ready | 1177.5→1134.5 |
| Mixed Apply | 210.6→293.9 |
| Mixed Confirm | 166.1→110.5 |
| Mixed Confirm guard sum | 48.8→17.6 |
| Integer-only file completion | 859.5→875.9 |
| Integer-only success | 883.5→932.1 |
| Integer-only command ready | 1072.7→1086.5 |
| Integer-only Apply | 173.8→243.5 |
| Integer-only Confirm | 179.0→138.6 |
| Integer-only Confirm guard sum | 56.0→18.3 |

Final candidate both independent integer scenarios actual guard count 7→2. Mixed 72 actual within-transaction reuse events over the 36-save candidate runs; isolated 36 events over 18 saves. Confirm speedup is repeatable. The isolated end-to-end remaining +13.8ms is materially smaller than the first candidate's +99–120ms regression, while mixed commands improve. The previously unchanged Apply stage is still variable and slower in this sample. No universal whole-save improvement claimed. InspectEffective remains two calls with exact existing schema proof checks, yet is a measurable remaining projection bottleneck (mixed 43.6→33.2ms, isolated 37.8→44.0ms).

## Final candidate 40/400 matrix

Final candidate actual runs vs exact same baseline from the preceding matrix; 400 basic scalar and mixed independent integer use final ABBA itself. Unpaired single restore comparison is not a causal performance claim.

| objects | edit | file completion | command ready |
|---:|---|---:|---:|
| 40 | basic string | 535.0→442.2 | 686.1→703.2 |
| 40 | basic integer | 529.7→441.5 | 622.8→600.9 |
| 40 | detached integer | 537.8→535.6 | 617.8→580.7 |
| 40 | detached string | 783.4→540.7 | 856.8→691.7 |
| 40 | basic reference | 573.5→689.0 | 562.7→664.3 |
| 40 | detached reference | 657.6→586.6 | 762.7→675.0 |
| 400 | basic string | 782.2→776.4 | 1052.8→1037.0 |
| 400 | basic integer | 831.5→872.2 | 982.7→1074.8 |
| 400 | detached integer | 966.5→929.2 | 1177.5→1134.5 |
| 400 | detached string | 874.1→783.9 | 1074.4→998.8 |
| 400 | basic reference | 795.7→829.9 | 897.5→944.8 |
| 400 | detached reference | 982.6→793.0 | 1075.7→992.2 |

| objects | windows | restore | first editable | last editable | commands | actual search |
|---:|---:|---|---:|---:|---:|---:|
| 40 | 0 | warm | -→- | -→- | 131→178 | 792→1438 |
| 40 | 0 | cold | -→- | -→- | 408→397 | 1474→1033 |
| 40 | 1 | warm | 237→195 | 237→195 | 351→314 | 623→575 |
| 40 | 1 | cold | 691→708 | 691→708 | 691→708 | 1414→1420 |
| 40 | 8 | warm | 244→270 | 244→270 | 704→685 | 1511→980 |
| 40 | 8 | cold | 657→679 | 865→886 | 1108→1109 | 1434→1475 |
| 400 | 0 | warm | -→- | -→- | 137→184 | 1489→1616 |
| 400 | 0 | cold | -→- | -→- | 405→412 | 2181→2214 |
| 400 | 1 | warm | 223→269 | 223→269 | 609→432 | 1086→855 |
| 400 | 1 | cold | 790→801 | 790→801 | 790→801 | 2132→2133 |
| 400 | 8 | warm | 603→647 | 603→648 | 961→1009 | 1540→1762 |
| 400 | 8 | cold | 638→1128 | 1157→2324 | 1802→3486 | 2512→4243 |

### Timing recheck and verified protection

The single slow 400/8 cold restore sample was not reproduced in reverse ABBA: candidate/base/base/candidate cold commands 2393/2028/2414/1930ms, actual search 3011/2911/3017/2768ms. Warm commands 1017/973/770/898ms, search 1695/1585/1367/1552ms. 40/0 warm search 953/762/875/794ms, cold search 1551/1509/1472/1488ms; the original +646ms sample was not reproduced. No restore path change or categorical improvement claimed. Final ABBA basic integer host apply 214.7→176.9ms and confirm 155.5→141.3ms (guards 7→2), despite slower end-to-end readiness in the matrix. This remaining UI/sequence timing is not explained or claimed fixed.

- Final exact host/tool 73/73 isolated Chromium runs passed: 1 final pilot, 8 paired, 56 final matrix, 8 reverse restore rechecks. All `remaining: 0`; reaped owned chromium 146, dotnet 117, crashpad 73. The separately documented first transport-only candidate was not adopted.
- Actual final tool independent integer guard count 2; prior tool with same host count 7 and correct persistence. Actual new marker only from exact synchronous transaction, not a browser token. Changed physical source before apply, final external owner change, retained draft after lost staging response, single persistent result on lost final response/restart; permissions, dirty peer and view closure, mixed/fallback, stale post-confirm, filter/map freshness and 40/400 independent inputs all passed. Native/typed/blueprint/group cases remain on original guard route. Worker Review token supersession, explicit adoption, deletion/cancel/recovery, same-ID peer unchanged passed.
- Ordinary scalar/reference/picker/reopen/deletion/recovery compile 0, project DLL opens 0, explicit Run selected actual linked data (compiler 7, DLL 84). Core actual ReviewSelection and tool stream equivalence/pure/fallback probes passed. Two older controlled CAS fixtures required updating their pre-existing mock interface (`CheckpointLocation`, no-scope metadata replies, ineligible scalar overlay) to compile/run the unchanged current Confirm body; no production CAS changes. Both then passed all eight exact final-lease checks including local and registered-parent late races, missing copy proof, and path escape refusal. Windows native runtime unverified.

Adopt the final scoped pure guard proof based on repeatable Confirm improvement in both target scenarios, 7→2 transport reduction and no recurring large isolated-save regression after narrowing. Whole-edit latency, especially basic integer/UI readiness, remains variable and above the tens-of-ms objective. Next measured bottleneck: avoid duplicated exact presentation metadata projections (`inspectEffective`) after authoritative final write, with unchanged physical freshness and per-view bindings. No main, deployment or user data.
