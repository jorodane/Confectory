# V821 — dependency-indexed data candidate validation

기준: bc14afb4db0afce183a8bf349d15a5bb8dc77326. Linux actual EditorHome/Chromium. Synthetic projects only; separate base and candidate tool binaries and EditorHome artifacts.

## 구조

- 같은 authoring 요청 안에서만 깨끗한 기존 로컬 단일 root data edits(string/long/reference)를 후보로 삼는다. 원본 owner draft/original, manifest와 peer overlay, normalized candidate의 한 data field 외 모든 내용이 정확히 같아야 한다. dirty/raw/mixed/미지원 form은 기존 전체 검증으로 대체한다.
- 최초의 전체 의미 검증에서 검증 root가 조회한 Registry Get 및 Effective ancestry를 추적한다. 캐시된 Effective의 상속 조상도 기록하고, 모듈의 cached planner traversal이 의존성을 숨기지 않도록 각 모듈 root에는 독립 planner를 사용한다. 이 역방향 의존성 집합은 해당 한 요청의 selected owner만 대상으로 한다.
- 동일 등록 및 정확히 관측한 source bytes를 기반으로 after에는 새로운 effective cache와 독립 Documents를 사용하고 기존 raw parsed elements/등록을 재사용한다. 기존 proof가 불완전하면 fresh Registry로 돌아간다. 변경 owner 및 그 owner를 읽었던 모든 validation root를 다시 검증한다. 다른 루트에는 before의 완전한 의미 검증 결과만 재사용한다. 새로 발견된 source도 실제 read/관측한다. 사용자 요청 또는 다른 편집에 걸친 지속 캐시는 없다.
- 같은 최초 reading pass의 반복 경로 component 조회를 공유한다. Before의 중복 physical reread는 해당 비쓰기 트랜잭션의 마지막으로 이동한다. 최종 관측에서 모든 before/after byte를 다시 확인하며 after에서 읽지 않은 원본 경로도 별도로 확인한다. 모든 ownership path 및 등록 locator는 다시 검증한다. 소스/링크 불일치 시 proposal을 반환하지 않는다.
- 호스트의 exact candidate Capture, 기존 reference overlay 검증, Review/Confirm, permission, conflict, physical file CAS, dirty/worker/창 보호는 수정하지 않았다. 일반 편집의 DLL/컴파일을 추가하지 않았다. DEBUG trace는 카운트만 전달한다.

## 단계별 검증

초기 index 단독 후보는 403개의 검증 루트 중 4개로 좁혔지만 실제 UI 성능이 개선되지 않아 채택하지 않았다. 다음 후보(원본 관측을 최종으로 이동)도 기본 reference의 의미 검증 136→95ms를 제외하면 독립/스칼라 체감 지연이 남았다. 경로 component 공유 이후 마지막 후보는 동일한 등록을 다시 해석하는 비용까지 제거했다.

최종 후보 직접 synthetic metadata 비교: 406개 최초 검증에서 long/string 각각 7개(상속 자손, 참조 소비자, 모듈 contain/include, implementation scope 포함), reference 4개 재검증. 407개 최초 물리 관측 전부 최종 rechecked. 전체 검증과 결과 JSON exact equality. Invalid candidate, malformed unrelated physical source, dirty peer/owner fallback; 실제 class harness에서 after에 누락된 source 변경, 다른 관측 내용, symlink ownership 변경 모두 거부.

## 실제 400 ABBA 측정

기준→후보→후보→기준. 시간 ms, reference warm 측정 각 10회 및 scalar 반복 혼합 trace.

| 항목 | 기준→후보 |
|---|---:|
| 기본 참조 mixedOwnerCopyEdits | 124.1→117.5 |
| 독립 참조 mixedOwnerCopyEdits | 124.3→82.0 |
| scalar mixedOwnerCopyEdits | 118.0→73.8 |
| 기본 참조 apply | 285.3→298.0 |
| 독립 참조 apply | 281.7→257.4 |
| scalar apply | 354.1→300.3 |

기본/독립 참조의 전체 명령 준비는 각각 약 +15/+10ms로 실질적인 개선이 없었다. 반면 400 정수와 파일 완료에서 개선됐다. 의미 검증 횟수 감소와 파일 완료 개선을 채택 근거로 하고, 전체 UI 준비 영역의 보편적 개선을 주장하지 않는다.

| 객체 | 창/편집 | 파일 완료 | 성공 표시 | 명령 준비 | 성공 후 지연 |
|---:|---|---:|---:|---:|---:|
| 40 | 기본 문자열 | 558.2→548.9 | 561.6→559.8 | 685.4→682.8 | 124.6→109.1 |
| 40 | 기본 정수 | 537.7→546.1 | 561.1→587.0 | 666.1→697.7 | 110.6→124.5 |
| 40 | 독립 정수 | 457.6→536.0 | 526.3→590.5 | 626.6→701.2 | 104.2→120.4 |
| 40 | 독립 문자열 | 549.0→554.4 | 585.3→591.4 | 717.0→715.1 | 127.9→125.9 |
| 40 | 기본 참조 | 588.2→618.4 | 516.4→585.7 | 646.8→716.5 | 116.5→130.8 |
| 40 | 독립 참조 | 776.6→756.5 | 742.5→781.4 | 864.7→900.5 | 122.4→122.4 |
| 400 | 기본 문자열 | 873.0→816.0 | 863.1→859.2 | 1041.5→1064.1 | 178.5→199.0 |
| 400 | 기본 정수 | 958.9→861.0 | 1025.1→950.6 | 1178.4→1114.7 | 162.5→167.0 |
| 400 | 독립 정수 | 1113.2→966.9 | 1157.1→1024.7 | 1329.7→1177.9 | 157.6→161.3 |
| 400 | 독립 문자열 | 972.7→985.3 | 1008.0→1104.1 | 1172.4→1273.4 | 164.4→155.9 |
| 400 | 기본 참조 | 962.5→947.2 | 934.3→946.3 | 1121.4→1136.2 | 159.2→165.0 |
| 400 | 독립 참조 | 889.0→868.2 | 925.3→931.8 | 1117.8→1128.0 | 180.0→170.7 |

| 객체 | 창 | 복원 | 첫 편집 | 마지막 편집 | 명령 준비 | 실제 검색 | 응답 bytes |
|---:|---:|---|---:|---:|---:|---:|---:|
| 40 | 0 | warm | -→- | -→- | 183→87 | 805→1243 | 93347→96359 |
| 40 | 0 | cold | -→- | -→- | 438→408 | 1491→1520 | 71796→71489 |
| 40 | 1 | warm | 108→212 | 108→212 | 248→417 | 514→782 | 43278→42751 |
| 40 | 1 | cold | 655→698 | 655→698 | 655→698 | 1219→1401 | 93980→95721 |
| 40 | 8 | warm | 262→169 | 262→170 | 683→536 | 955→860 | 69774→69738 |
| 40 | 8 | cold | 650→576 | 878→784 | 1069→1013 | 1502→1339 | 121899→119850 |
| 400 | 0 | warm | -→- | -→- | 190→196 | 1498→1518 | 286472→284495 |
| 400 | 0 | cold | -→- | -→- | 385→419 | 2102→2148 | 288466→286688 |
| 400 | 1 | warm | 289→277 | 289→277 | 436→432 | 876→893 | 94020→94020 |
| 400 | 1 | cold | 802→829 | 802→829 | 802→829 | 2142→2254 | 313782→312316 |
| 400 | 8 | warm | 526→482 | 526→482 | 850→853 | 1490→1406 | 133959→133923 |
| 400 | 8 | cold | 638→671 | 1234→1161 | 2188→1986 | 2827→2789 | 505340→507455 |

## 실제 증명 및 회귀

- 실제 400 기본 및 독립 reference 각각 6회: indexed 404, revalidated 1, deferred/rechecked 413/413, registrationReused=true. 기존 exact candidate 및 독립 settlement 성공, 클라이언트 재확인 요청 0 유지.
- 실제 400 scalar 18회: indexed 402, revalidated 1, deferred/rechecked 403/403, registrationReused=true. 직접 값 편집의 전체 after validation이 실제로 관련 root에 한정되었다.
- 최종 matrix의 40/400 string/int/ref 기본/독립, 0/1/8 warm/cold 복원과 실제 검색, 외부 지도/작업 사본 필터, 권한/외부 변경/충돌, dirty peer, unproved/mixed Review, 응답 유실 복구, Worker Review, 삭제/복구/동일 ID 프로젝트 격리 테스트 모두 통과.
- 일반 편집, picker, reopen, deletion/recovery의 compiler/project DLL 0. 실제 명시 Run compiler 7/DLL 84 및 변경된 참조의 실제 실행 확인. CoreTests의 schema/module/dependency 관련 필터 9/9 통과.
- 400 기본/독립 참조의 명령 준비 개선은 미미하다. 400 독립 문자열과 40개 일부 표본은 더 느렸다. 400/8 복원은 warm 명령 850→853ms로 사실상 동일. UI 렌더링 및 pre/post-save request 수는 이번 변경으로 감소시키지 않았다.

추가 역순 비교: 400 독립 문자열은 최초 명령 1172→1273ms였으나 역순에서 파일 1170→1015, 명령 1394→1319ms로 개선. 40/1 warm 명령은 최초 248→417, 역순 231→330ms로 늦은 표본이 반복되었다. 일반 복원은 이 exact clean data candidate 경로를 실행하지 않으므로 개선 또는 인과 관계를 주장하지 않는다. 다음 복원 계측 대상에 남긴다.

이번 작업의 단계별 브라우저 격리 기록 113/113 성공 (최종 matrix 58, 추가 역순 4 포함). 모두 remaining=0이며 마지막 프로세스 점검에 Chromium/Playwright 잔류 없음. Windows 실기 미검증. main, 배포, 실제 사용자 데이터 변경 없음.

남은 시간은 최초의 전체 검증(원본 변경 검증을 유지), 실제 단일 source read/Capture 및 반복 bodyUnits, final confirmation, UI pre/post-save 전환. 수십 ms 전체 목표에는 아직 미달.
