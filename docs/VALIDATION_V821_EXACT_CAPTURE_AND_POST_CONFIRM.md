# V821 — exact physical capture and post-confirm projections

기준 bd2486d70885d326295dca96ed2ddf541d4a842b. Linux 실제 EditorHome + Chromium, synthetic copies only. Separate base and candidate built host artifacts, same current authoring tool. Baseline UI resources restored to exact prior pinned bytes per paired run and restored to candidate afterwards.

## 이전 40/1 회귀 재현

bd2486→bc14→bc14→bd2486 warm 명령 237/364/331/247ms, 실제 검색 504/618/621/655ms; cold 명령 793/823/706/796ms, 검색 1362/1652/1483/1407ms. 이전 40/1 warm 명령 회귀는 동일 방향에서 재현되지 않았다. 복원 로직을 변경하지 않았다.

## 변경

- 각 compact Capture의 실제 모든 materialized unit 읽기 및 baseline/original bytes 검증을 유지. 동일 fresh Capture가 물리 검증한 source와 metadata observation의 canonical path 및 SHA256(text)가 정확히 같을 때만 그 읽기 증명을 재사용한다. 누락, 중복 path, legacy/noncompact evidence, 외부 sources는 기존 별도 읽기; 불일치 거부. 실제 final Capture의 증거만 final repeat observations에 사용한다. 범위 축소본에서는 admission/final original-context의 작은 observations는 기존 독립 읽기를 그대로 유지한다. 새 Capture나 다른 request에 걸쳐 보관하지 않는다. 소유권 path 및 file existence/size 검사는 유지.
- 같은 Save SlotBatch의 정확한 후보 재사용 경로에만 (독립 정수는 제외) 일회성 owner/thread offer를 부여하고, 최초 성공한 trusted compact Capture에서 실제 DiscoverBodies가 보고한 native body inventory를 후보/원본 재캡처에만 잠깐 묶는다. 정확한 owner/thread/project/context 및 native manifest/implementation/body source unit 집합이 같아야 한다. 모든 source의 physical capture 및 caller의 전체 candidate unit equality 검사는 그대로다. 다른 thread/owner/manifest/implementation/body/dirty/deferred/blueprint/누락된 marker는 원래 discovery. Native body source bytes 변경은 실제 physical Capture에서 거부한다. 새 저장/reopen에 보관하지 않는다.
- 각 physical pass에서 이미 검사한 경로 조상만 공유하고 pass 사이에는 공유하지 않는다.
- UI: 성공한 source confirmation을 포함하여 실제 받아들인 response revision, view/generation/scope/project가 정확히 일치할 때만 두 post-confirm read-only projections(browserDrafts status, relationsMap)의 첫 pre-update를 생략한다. read 자체와 expectedRevision admission, stale retry의 실제 update, owner binding, 상대 창 dirty/외부 freshness/gates, 상태 delta, UI busy 완료 조건은 유지. 소스 mutation/restore/general command는 이 route에 포함되지 않는다. 이전 host 또는 proof 없음은 기본 update 경로다.

## 중간 후보 실제 trace

실제 400 reference 반복에서 final physical Capture와 겹치는 405개의 observation 재읽기를 제거함을 6회 확인했다. Native inventory 재사용 12회(후보/원본 각각 6), apply bodyUnits 6→2; scalar mixed 반복 전체 중앙값 3→1. 기존 exact candidate/independent settlement 보호 유지. UI scalar 실제 성공 후 request 수 중앙값 6→4, post trace 시간 합 177.1→148.2ms; final에서 relationsMap 36회, browserDrafts 34회 accepted revision 활용. Read/렌더링을 숨기거나 완료를 조기 표시하지 않는다.

초기 source overlap 단독/전체-unit native inventory 후보는 일부 측정에서 독립 참조 시간이 느려 단독으로 채택하지 않았다. 중간 후보는 body inventory의 실제 의존 소스만 비교하고 별도의 complete candidate equality를 유지하며 read-only UI pre-update도 줄였다.

## 범위 축소 이전 중간 후보 실제 400 ABBA

기준→후보→후보→기준, warm 반복 실제 file/command 및 host apply 중앙값(ms).

| 항목 | 기준→후보 |
|---|---:|
| 기본 참조 apply | 331.4→252.8 |
| 독립 참조 apply | 269.8→274.9 |
| mixed scalar apply | 295.5→260.8 |
| 기본 참조 file | 1009.5→955.2 |
| 기본 참조 명령 준비 | 1217.7→1075.5 |
| 독립 참조 file | 844.4→907.6 |
| 독립 참조 명령 준비 | 1107.0→1174.3 |
| scalar 전체 file | 973.5→962.5 |
| scalar 전체 명령 준비 | 1203.2→1173.0 |

독립 참조/정수의 지연 표본을 숨기지 않는다. 의미 검증 및 물리 확인 단계 전체 개선을 주장하지 않고, 반복 읽기/프로젝션 요청의 명시적 구조 변화와 기본 창 실측을 채택 후보 근거로 한다.

| 객체 | 창/편집 | 파일 완료 | 성공 표시 | 명령 준비 | 성공 후 지연 |
|---:|---|---:|---:|---:|---:|
| 40 | 기본 문자열 | 571.2→538.3 | 566.4→544.4 | 733.5→720.8 | 134.3→106.7 |
| 40 | 기본 정수 | 547.0→536.4 | 599.0→577.5 | 711.7→678.7 | 116.0→91.1 |
| 40 | 독립 정수 | 555.8→548.7 | 576.9→611.2 | 703.9→701.0 | 119.3→98.6 |
| 40 | 독립 문자열 | 556.5→682.8 | 618.2→712.6 | 748.0→802.8 | 129.8→103.6 |
| 40 | 기본 참조 | 654.9→578.1 | 644.7→514.8 | 765.0→618.1 | 120.3→100.9 |
| 40 | 독립 참조 | 759.5→798.9 | 742.0→760.2 | 850.6→890.8 | 146.1→106.2 |
| 400 | 기본 문자열 | 920.3→866.8 | 954.3→893.4 | 1197.8→1082.8 | 195.8→173.3 |
| 400 | 기본 정수 | 980.8→831.1 | 1023.2→896.5 | 1216.9→1053.6 | 184.8→156.5 |
| 400 | 독립 정수 | 926.0→1028.7 | 954.3→1063.7 | 1145.1→1249.5 | 170.7→174.2 |
| 400 | 독립 문자열 | 973.8→878.4 | 984.0→915.0 | 1216.2→1047.9 | 194.5→158.5 |
| 400 | 기본 참조 | 1009.5→955.2 | 1041.5→941.2 | 1217.7→1075.5 | 173.2→142.3 |
| 400 | 독립 참조 | 844.4→907.6 | 918.9→973.5 | 1107.0→1174.3 | 179.3→175.7 |

| 객체 | 창 | 복원 | 첫 편집 | 마지막 편집 | 명령 준비 | 실제 검색 | 응답 bytes |
|---:|---:|---|---:|---:|---:|---:|---:|
| 40 | 0 | warm | -→- | -→- | 153→165 | 958→899 | 92748→92335 |
| 40 | 0 | cold | -→- | -→- | 480→488 | 2025→2055 | 74804→75512 |
| 40 | 1 | warm | 199→197 | 199→197 | 335→346 | 626→678 | 42715→42715 |
| 40 | 1 | cold | 959→880 | 959→880 | 959→880 | 1649→1514 | 96537→94613 |
| 40 | 8 | warm | 290→266 | 291→266 | 692→673 | 1043→1034 | 69774→70373 |
| 40 | 8 | cold | 668→657 | 911→918 | 1107→1192 | 1473→1640 | 121899→122643 |
| 400 | 0 | warm | -→- | -→- | 95→112 | 1474→1501 | 285203→285203 |
| 400 | 0 | cold | -→- | -→- | 430→513 | 2769→2202 | 288363→287358 |
| 400 | 1 | warm | 200→307 | 200→307 | 350→490 | 811→1024 | 93984→95218 |
| 400 | 1 | cold | 819→1059 | 819→1059 | 819→1059 | 2167→2397 | 312988→312475 |
| 400 | 8 | warm | 595→551 | 595→551 | 963→960 | 1652→1708 | 204098→135648 |
| 400 | 8 | cold | 679→929 | 1230→1635 | 2262→2319 | 3034→3244 | 507500→508251 |

## 범위 축소본의 실제 재계측

범위 축소는 독립 long 저장에서 사용하지 않는 native inventory proof 준비를 생략하며 작은 original-context의 독립 physical observations를 복원한다. 전체 final Capture와 post-confirm read는 유지. 아래는 범위 축소본 자체의 추가 실측(단위 ms).

| 400 warm ABBA | file 완료 | 명령 준비 | 성공 후 지연 |
|---|---:|---:|---:|
| 독립 참조 | 884.1→870.3 | 1069.9→1039.2 | 181.7→167.1 |
| 기본 문자열 | 854.5→833.8 | 1133.2→1090.8 | 195.6→171.6 |
| 기본 정수 | 940.3→819.0 | 1182.5→992.6 | 166.1→138.7 |
| 독립 정수 | 977.5→1023.3 | 1177.2→1265.1 | 165.7→148.6 |

독립 정수 apply의 bodyUnits 호출은 양쪽 3회로 같았다. 관측된 차이는 authoring 도구의 변경하지 않은 mixedOwnerCopyEdits, inspectEffective 호출 시간에 집중했다. 이 현상의 원인 또는 제거를 확정하지 않았다.

| 객체 | 창/편집 | 파일 완료 | 명령 준비 |
|---:|---|---:|---:|
| 40 | 기본 문자열 | 571.2→547.5 | 733.5→689.5 |
| 40 | 기본 정수 | 547.0→444.1 | 711.7→630.4 |
| 40 | 독립 정수 | 555.8→543.1 | 703.9→628.3 |
| 40 | 독립 문자열 | 556.5→559.7 | 748.0→664.3 |
| 40 | 기본 참조 | 654.9→590.8 | 765.0→641.1 |
| 40 | 독립 참조 | 759.5→780.5 | 850.6→801.3 |
| 400 | 독립 문자열 | 973.8→855.8 | 1216.2→1143.9 |

| 객체 | 창 | 복원 | 첫 편집 | 마지막 편집 | 명령 준비 | 실제 검색 |
|---:|---:|---|---:|---:|---:|---:|
| 40 | 0 | warm | -→- | -→- | 153→83 | 958→705 |
| 40 | 0 | cold | -→- | -→- | 480→411 | 2025→2037 |
| 40 | 1 | warm | 199→180 | 199→180 | 335→298 | 626→548 |
| 40 | 1 | cold | 959→777 | 959→777 | 959→776 | 1649→1492 |
| 40 | 8 | warm | 290→244 | 291→244 | 692→587 | 1043→929 |
| 40 | 8 | cold | 668→568 | 911→787 | 1107→1006 | 1473→1337 |
| 400 | 0 | warm | -→- | -→- | 95→220 | 1474→1586 |
| 400 | 0 | cold | -→- | -→- | 430→469 | 2769→2188 |
| 400 | 1 | warm | 200→308 | 200→308 | 350→566 | 811→960 |
| 400 | 1 | cold | 819→916 | 819→916 | 819→915 | 2167→2186 |
| 400 | 8 | warm | 595→520 | 595→520 | 963→864 | 1652→1432 |
| 400 | 8 | cold | 679→634 | 1230→1298 | 2262→2184 | 3034→2910 |

범위 축소본 실제 primary/detached reference 증명 각각 6회 final overlap 405개, 12회 native inventory, 413개 물리 rechecked. 양쪽 stale post-confirm 실제 retry 확인. Windows native runtime 미검증.

### 의심 회귀 재확인 및 채택 범위

- 400 기본 참조 이전 exact baseline 10회와 범위 축소본 warm 5회: file 1009.5→928.5ms, command 1217.7→1000.5ms (동일 baseline, 시간상 별도 실행).
- 400 ABBA 혼합 scalar 30회씩: file 900.0→933.4ms, command 1160.8→1109.6ms; 성공 후 browser trace 중앙값 167.6→146.3ms, post-confirm 요청 6→4. 실제 reuse status 34/map 36회. 파일 완료 전체 개선은 주장하지 않는다.
- 400 독립 정수만 반복한 별도 역순 ABBA (기본 문자열/정수 각 1회, 독립 문자열 1회 이후 독립 정수 5회씩): file 1117.1→1171.9ms, success 1206.3→1208.8ms, 명령 준비 1380.2→1361.8ms. 혼합 시나리오의 command regression은 해당 분리 시나리오에서 재현되지 않았지만 file 완료 지연 및 혼합 시나리오의 authoring tool 지연은 미해결 표본으로 남긴다.
- 400/1 warm 복원 역순 ABBA 후보/기준/기준/후보 명령 384/447/496/372ms, 실제 검색 915/909/989/870ms; cold 명령 780/819/764/856ms, 검색 2191/2128/2204/2254ms. warm 복원 회귀는 재현되지 않았다. cold 검색은 다소 느린 표본이다. 복원에 대한 구조 변경을 주장하지 않는다.
- 채택 근거는 실제 strict proof에서 확인된 중복 본문 조회(6→2), final physical observation 중복 읽기 405개 제거, post-confirm UI 요청(6→4), 400 기본 정수 명령 준비 1182.5→992.6ms 및 기본 참조 실제 명령 시간 개선이다. 전체 save latency 개선이나 모든 표본 개선은 주장하지 않는다.

### 범위 축소본 보호 동작 검증 결과

66/66 isolated browser runs passed (50 final matrix + 8 ABBA + 4 detached-only reverse ABBA + 4 restore reverse ABBA); all reported `remaining: 0`. Core context/native inventory and WebView lifecycle tests passed. Synthetic copies only. Basic and independent reference staging external writes, rename, permissions, owner/source absence, dirty inputs, mixed/fallback, lost owner and final response; stale post-confirm read retry; external 40/400 saved filter/map and restoration, independent window binding, unchanged card identities; Worker Review token supersession; 400 reverse reference deletion/cancel/restart/recovery and same-ID peer unchanged. Ordinary scalar/reference saves, pickers, reopen, deletion/recovery compiler and project DLL opens 0; explicit Run real selected linked data compiler 7 / DLL 84. No native Windows check or deployment.

Remaining latency: 400 detached integer mixedOwnerCopyEdits and inspectEffective (unchanged tool operations) account for the additional mixed-sequence apply time; first full semantic validation, final independent integer full metadata inspection and final source confirmation remain the main critical-path work. No latency target in the tens of milliseconds has been reached.
