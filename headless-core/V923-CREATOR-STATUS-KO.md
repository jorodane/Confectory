# v923 제작 흐름 점검

기준은 `Confectory-v923-Guide-KO.md` 100–105행과 복구 브랜치 `a3c7a4ee`까지의 집중 시험 기록이다. 아래에서 ‘닫힘’은 명시한 대표 동작을 뜻한다. 이전 통합 검증은 `3a0d7dda`이며 최신 집중 검증은 아래의 함수 편집 경로다.

| 기능군 | 이미 닫힌 대표 동작과 근거 커밋 | 부분 구현 및 미착수 경계 |
|---|---|---|
| 자료와 논리 | `485320ca` 관리 그림 참조·공유 초안, `e23e6d52` 분기 양쪽의 호출 카드·타입 연결 | v923의 모든 탭 간 드롭·복귀 및 카드에서 Helper 요청까지의 전체 경로는 통합 미확인 |
| 게임 화면 | `47f2e612` 해상도와 위젯, `77d9f333` 중첩·신축, `ebab72dc` 행·열·그리드, `aac2beec` 세로 스크롤과 적중 | 가로·자유 스크롤의 편집기 확인과 독립 게임 검증은 구분 |
| 행동·음원 | `7545a914` 키와 WAV, `bfcb975e` 클릭·탭, `a3c7a4ee` 조합키, `f24d90b7` 구간·반복, `aac2beec` 지연 시 예약 | 키 누름과 PCM16 WAV 범위. 패드 바인딩, 누르고 있는 동안·뗄 때 행동은 이 구현 묶음에서 미착수 |
| 자막과 언어 | `b34d2ead` 일반·폐쇄 자막, `79c68209` 문장·화자 ID, `55c135c4` 새 문장·명사 | 직접 문구와 고정 참조까지. 동적 화자와 단어 활용은 제외 |
| 시각 | `35c9ad5d` PNG 영역·피벗, `d2391054` 새 Sprite, `f66d5e5f` 그림 프레임과 KeyPose | Motion 문서 단위 저장. 이번 통합은 정지 Sprite를 사용 |

## 실제 제작 경로

[호스트 등록](LocalWebProbe/LocalHomeRegistration.cs)에 프레임 게임 선택이 없어 기존 개별 시험은 카탈로그에 직접 설정했다. 이제 `Register-LocalHomeProject.ps1 -FrameRuntime` 또는 등록 점검·확정 양쪽에 `--frame-runtime`을 명시한다. 선택하지 않으면 기존 방식이 유지된다. 모드 변경 시 승인값이 달라지며 등록으로 실행 권한이 생기지 않는다.

[creator-journey](NativeAcceptance/CreatorJourney.cs)는 빈 카탈로그와 새 저장소, [게임 예제](../examples/widget-screens/README.md)의 격리 복사본을 사용한다. 게임의 진입점과 Start 버튼, Primary 행동, [Activate 함수](../examples/widget-screens/Activate.csbody)는 예제에 있다. 빈 프로젝트에서 게임 코드를 자동 생성하는 시험은 아니다.

1. Home 카드에서 PNG와 WAV를 각각 가져온다. 자료 리비전은 2가 된다. 새 ‘등불’ Sprite를 만들면 편집 리비전은 1이다.
2. Finder에서 Start와 Primary를 고른다. 배치 편집기에서 Sprite를 함께 선택해 원본의 (2, 2)부터 12×8, 피벗 (0.25, 0.25)로 설정한다. 버튼 그림, Ctrl+Shift+A 캡처, 종소리 반복과 일반 자막을 한 번에 저장해 편집 리비전 2를 만든다.
3. 저장하지 않은 자막을 남긴 채 별도 승인한 Build와 Run에서 확정 자막과 실제 출력 버퍼를 대조한다. 호스트와 탭을 닫고 같은 카탈로그로 다시 열어 재실행한다. 편집 원본을 분리한 뒤 복사된 빌드의 `--check-input`으로 반환값을 대조한다.

## 앞선 확인 범위 · 3a0d7dda

Linux .NET 10과 Chromium의 별도 실행에서 `creator-journey` 5 PASS(262.8초), 기존 `home-registration-resources` 1 PASS(83.2초)를 확인했다. 두 실행 모두 잔류 프로세스 0개다.

- 한 번의 배치 저장에 세 선언의 필드 11개가 들어갔다. 해당 구간의 Linux 추적에서 원본 읽기·컴파일러 실행·프로젝트 DLL 읽기가 없었다.
- 게임 재시작 전후 모두 조합키 1회에 입력 확인 1회, 버튼 배경 RGB (80,120,154)에서 (32,208,112)로 변경, 자막 ‘불이 켜졌습니다’, Web Audio 버퍼 3,520개 샘플 전부 원본과 일치했다. 분리한 실행물의 연속 호출 반환값은 1과 2였다.

재현 명령은 `headless-core`에서 Release 빌드 후 `dotnet NativeAcceptance/bin/Release/net10.0/NativeAcceptance.dll --section=creator-journey`이다. Windows는 win-x64 컴파일 범위다. PowerShell 실행, 실제 Edge·키보드·스피커·터치 장치와 LAN은 미검증이다.

## 최신 확인 범위 · 게임에서 호출하는 함수 본문

[creator-logic](NativeAcceptance/CreatorLogic.cs)는 앞의 등록과 자료·배치 저장을 그대로 거친다. 호스트 재시작 후 같은 카드에서 Start 버튼의 **연결된 구현 열기** → **common · 네이티브 코드 편집**으로 이동한다. UIOrder의 외부 `Activate(int value) → int` 계약은 그대로 두고, 프로젝트가 제공하는 `Sample.Screens::ActivateBody`의 공통 C# 본문만 변경한다.

| 리비전 | 작업 | 판정 |
|---|---|---|
| r2 | 기존 `return value+1;`에서 +3을 입력하고 미저장 상태로 Build | 별도 실행물은 1, 2 반환. 초안과 리비전 유지 |
| r3 | +3 본문을 직접 저장하고 Build와 Run을 각각 승인 | 실행물은 3, 6 반환. Ctrl+Shift+A 한 번에 카운터 13픽셀, 이전 실행물은 1, 2 유지 |
| r4 | 직전 단독 본문 되돌리기 후 저장 | 저장 전에는 로컬 초안. 저장 후 Run에서 카운터 1픽셀로 복귀 |
| r5 | 미정의 이름을 사용한 본문 저장 후 Build | CS0103, 새 성공 결과 없음. 마지막 정상 Build인 r3의 파일 목록과 해시가 그대로이며 다시 실행 가능 |
| r6 | 오류 본문을 되돌려 저장하고 Build | 1, 2 복구. 원본 폴더를 분리한 뒤에도 별도 보존한 r3 빌드는 3, 6 반환 |

- 저장은 기존 의미 대상 `body:common` 하나에 기록한다. Undo는 보존된 최근 이력에서 현재 버전과 일치하는 단독 변경만 허용한다. 묶음 일부를 풀거나 진행 중인 초안을 덮어쓰지 않는다.
- [등록 검증](LocalWebProbe/ApprovedReconstruction.cs)은 직접 의존 팩 버전, 동일한 서명, 명시적 호출 스코프와 로컬 객체·Module의 제공자 연결을 확인한다. 신규 등록의 직접 공통 구현 하나에 적용한다. 이전 승인과 저장소의 편집 권한은 자동으로 확대하지 않는다. 다른 타깃·상속·추가 import를 가진 외부 계약 구현은 이 확장 범위 밖이다.
- Linux에서는 `--section=creator-logic`으로 실제 Chromium 편집과 네이티브 게임 출력을 확인한다. 독립 실행 확인은 같은 빌드의 `--check-input`을 사용한다. Windows는 교차 빌드 범위다.
- 기존 Play·Editor 체험 ZIP은 `7545a914` 기반이다. 이번 작업의 등록·조합키·본문 편집 조합을 담은 최신 배포판이 아니다. ZIP은 변경하지 않았다.

다음 확인 후보는 동일 화면 행동을 다른 프로젝트 제공자에 연결할 때의 호출 조건이다. 예제 실행 진입점은 현재 위 구현 ID를 명시적으로 사용한다. 임의 구현 자동 선택이나 소스 파일 직접 편집은 제공하지 않는다.
