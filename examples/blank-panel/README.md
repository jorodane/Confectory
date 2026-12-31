# 빈 화면 프로젝트에서 두 입력을 가진 게임 만들기

이 프로젝트의 선언은 진입 계약 Start와 공통 구현 Entry 두 개다. Entry의 초기 본문은 `return 0;`이다. 팩의 일반 프레임·표면·글자 마스크 API가 준비되어 있다. 상태, 화면, 버튼, 게임 함수와 키 연결은 제작자가 정한다.

## 제작 절차

1. 새 작업 사본을 기존 Home 승인 절차로 등록한다. [LocalMcpPanel.cs](../../headless-core/NativeAcceptance/LocalMcpPanel.cs)의 Copy와 Write 부분은 필요한 팩과 .NET 타깃을 사본 안에 넣고 상대 경로를 지정한다. 원본 프로젝트를 덮어쓰지 않는다. 통합 프로젝트, 소유자 등록, FrameRuntime과 [로컬 MCP](../../headless-core/README.md)가 필요하다.
2. Home에서 소유자가 한 프로젝트에 한해 쓰기 제안을 허용한다. 도우미는 `confectory_status`와 `workspace_list`로 범위와 현재 revision 및 blankPanel을 확인한다. blankPanel이 없으면 이 형식을 강제로 쓰지 않는다.
3. 편집할 화면은 `workspace_stage_widget`을 호출한다. 진입 본문 생성만 필요한 종전 호출은 `workspace_stage_panel`이다. 아래 scopeId, projectId, revision, entry는 현재 응답에서 가져온다. 다른 값들은 제작 예시다.

```json
{
  "scopeId": "<scope.id>",
  "projectId": "<scope.projectId>",
  "revision": 0,
  "entry": "Blank.Panel::Entry",
  "screen": "Board",
  "state": "Points",
  "type": "int",
  "initial": 2,
  "buttons": [
    {"id":"Left","label":"두 점 더하기","key":"Enter","function":"Boost","input":"amount","expression":"amount + 2"},
    {"id":"Right","label":"세 배","key":"Space","function":"Triple","input":"n","expression":"n * 3"}
  ]
}
```

4. 사용자가 Home에서 상태·키·버튼 ID·함수·두 구현식을 검토하고 거절하거나 함께 승인한다. 실행은 별도 Build 또는 Run과 호스트 승인이 필요하다. 미저장 진입 본문이 있으면 먼저 해결한다. 프로젝트의 일반 Save에는 이 검토가 추가되지 않는다.
5. Play에서 위쪽 버튼이나 Enter를 누르면 2에서 4가 된다. 아래쪽 버튼이나 Space를 누르면 12가 된다. 표시 숫자가 실제 상태이고 상단 막대는 양수만 화면 너비까지 나타낸다. 다시 실행하면 명시한 초기값부터 시작한다.

## 독립 문서 편집

- 사용자가 승인하면 프로젝트에 `Widget__Board` 원본 UI와 `Widget__Board__Left`, `Widget__Board__Right` 버튼이 생긴다. 같은 프로젝트 안의 `Widget__Board__Viewport`는 480 × 300 미리보기 크기다. 표시 이름을 바꿔도 문서 ID와 버튼 ID는 유지된다.
- Finder에서 원본을 단독 선택하고 UI 배치 편집기를 연다. 계층에서 저장할 버튼도 체크한다. 원본에서 문서 제목과 상태 초기값을, 버튼에서 문구와 Y 위치, 연결할 공개 함수를 편집한다. 두 함수는 이 문서와 함께 승인된 `int → int` 함수다. Y는 80~246 정수이고 두 버튼은 높이 54만큼 떨어져야 한다.
- 개인 초안은 Play에 반영되지 않는다. **배치 변경 저장**으로 체크한 변경만 확정한다. 여러 필드를 한꺼번에 저장하면 배치 묶음 Undo로 복원할 수 있다. 새 결과는 Build와 Play를 승인해서 확인한다.
- 도우미는 `workspace_list`에서 확인한 프로젝트의 정확한 ID와 `workspace_inspect`, `workspace_read`에서 확인한 필드와 버전을 사용한다. `proposalKind`가 `scalar`인 버튼 문구 등은 `workspace_stage`로 수정을 제안할 수 있다. 사용자가 검토하고 승인해야 반영된다.
- v1 독립 문서는 승인 저장소의 별도 Widget 필드와 불변 생성 명세로 구성된다. 진입점에는 문서 ID가 남는다. 빌드 시 해당 버전의 확정 필드를 읽어 런타임 코드로 만든다. 초기 명세를 수정하거나 생성된 코드를 직접 편집할 필요가 없다. 현재 하나의 빈 진입점에 한 문서를 만들 수 있다. 일반 UIOrder 팩의 임의 문서 가져오기, 전체 생성 취소와 화면 전환은 이 경로에 포함하지 않는다.

## 계약과 한계

- 종전 `workspace_stage_panel`은 한 화면의 int 변수 하나와 버튼 두 개를 공통 진입 본문에 생성한다. ID는 화면 안에서 고유하며 버튼은 배열 순서대로 위아래에 배치된다. 독립 Widget 문서나 저장 게임은 만들지 않는다. 화면과 키의 근거는 서버가 생성한 전체 진입 본문과 확정 기록이다. 사용자가 진입 본문을 별도로 수정하면 해당 자동 입력 연결은 비활성화된다.
- 함수는 프로젝트의 별도 공개 선언이다. 각 함수에는 이름 있는 int 인수 하나와 int 반환값이 있다. 표현식은 기존 제한된 산술·비교·조건식만 허용한다. 도우미가 임의의 본문, 파일 위치, 명령 또는 실행 권한을 제공할 수 없다.
- 종전 형식은 정확히 두 개의 네이티브 함수 생성 묶음과 진입점 한 건을 원자적으로 재구성한다. 일반 도우미 변경의 항목 수 제한은 유지된다. 생성 전체를 지우는 Undo는 제공하지 않는다.
- 승인된 개발용 모듈 출력은 Home의 프레임 연결이 없으면 콘솔 입력을 받는다. 키 이름을 한 줄에 하나씩 표준 입력으로 보내거나 터미널에서 해당 키를 누른다. 대화형 종료는 Esc다. 협업 프로젝트에 정식 배포 권한을 추가하지 않는다.

## 선택 팩으로 방 제어 연결

새 작업 사본에서 MultiPlay와 RoomControls 0.1.0의 registry와 dependency를 설정한다.
Start에 `provide Confectory.MultiPlay::Handle with Confectory.RoomControls::Lobby;`를
선택하거나 직접 작성한 게임의 Handle 공급자를 쓴다. 이 작업만으로 화면이 생성되지는 않는다.
Home의 일반 Widget과 입력에 Toggle, Offer, Accept를 연결한다. 방 이름과 좌석 이름은
문자열 입력으로 넣고 각 반환값은 같은 정수 상태에 연결할 수 있다. 초대 자격 증명은
입력하지 않는다. 한 기기의 좌석에 대한 사용 범위는 [팩 설명](../../packs/room-controls/README.md)에 있다.
`local-mcp-room`은 이 과정을 빈 화면에서 시작해 세 차례 제안과 승인으로 검증한다.
