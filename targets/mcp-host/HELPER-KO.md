# Home의 개인 Helper와 외부 MCP 클라이언트 연결

외부 클라이언트에서 사용자가 이미 인증한 계정을 사용한다. Home은 클라이언트와 같은 컴퓨터의 같은 OS 사용자에게 열린 stdio MCP 어댑터를 연결한다. 모델 계정의 신원이나 사용 요금은 확인하지 않는다. 도구 사용으로 클라이언트의 서비스에 프로젝트 내용이 전달될 수 있다. 신뢰하는 클라이언트에서 전송이 허용된 프로젝트만 연결한다.

## 함수·변수·상태에서 호출 위치 찾기

Home 소유자는 Finder나 작업실 검색에 함수 이름, 인자, 변수 표시 이름 또는 상태 이름을 넣는다. 같은 이름의 결과는 호출자, 셀, 자료형과 현재 연결로 구분한다. 호출 입력을 선택하면 원래 함수의 셀 편집기에서 해당 입력으로 이동한다. 버튼의 인자나 상태 이름과 정확히 일치하는 입력이 하나면 그 입력을 선택한다. 검색은 확정본을 기준으로 하며 편집 중인 내용은 따로 유지한다. 직접 바꾼 경우 Save 뒤 Build와 Run을 선택한다.

연결된 도우미는 매 요청에 현재 `scopeId`와 `projectId`를 포함한다. Helper 대화에 필요한 turn도 유지한다.

1. `workspace_list`에 `"wiring":"Measure"`처럼 검색어를 넣는다. 공백으로 나눈 단어를 모두 포함하는 위치를 최대 16개 받는다. 다음 페이지는 같은 검색어에 `wiringOffset`으로 `next`를, `bindingRevision`으로 `revision`을 보낸다. 리비전이 바뀌면 처음부터 다시 찾는다.
2. `matches`에서 대상의 전체 ID, 셀, 인자와 타입을 대조한다. 선택한 행의 `inspect` 안에 있는 필드들을 `workspace_inspect` 인자로 보낸다. 이름만으로 덮어쓰지 않는다.
3. 시각 함수의 경우 `pin.value`가 현재 연결이다. `options`에서 호환되는 입력, 지역변수나 앞선 셀의 출력을 고른다. 출력은 `sourceCell`과 `sourcePort`를 확인한다. 같은 조회에 그 항목의 `pinValue`를 그대로 추가해 사전 검증한다. 고정값은 예를 들어 `"pinValue":{"constant":11}`로 지정한다.
4. 버튼은 `binding.arguments`를 확인한다. 예를 들어 `Step`으로 검색한 결과의 `step`에 상태를 연결하려면 `inputs`의 해당 인자에서 `states` 중 한 ID를 선택하고 `preview`에 `name`과 `source`를 보낸다. 고정값 수정은 아래 절을 따른다.
5. 제안 권한이 있고 검증된 경우에만 `proposal`의 `revision`과 `changes`를 `workspace_stage`에 전달한다. 소유자는 Home에서 호출 위치와 전후 값을 검토하고 승인하거나 거절한다. 승인 전에는 확정값이 그대로다. 승인 후에는 다시 검색해 읽는다. Build와 Run은 별도 작업이다.

### 타입과 스키마 필드 연결

- `workspace_inspect`의 `pin.type`, `typeOwner`, `array`, `mode`, `frame`으로 자료형과 실행 범위를 확인한다. 값 구조체, 같은 스키마의 객체 참조, 그 참조들의 배열은 서로 다른 타입이다. 이름이나 필드 모양이 같은 다른 선언도 대신 쓸 수 없다. 원시 고정값은 int, bool, string만 입력할 수 있다. 나머지는 허용된 함수 입력, 변수 또는 호출 결과로 연결한다.
- 예를 들어 `wiring`에 `payload.Child.Count`를 넣으면 스키마 값 입력에서 해당 필드를 읽을 수 있는 실행선이 `kind=schema-field`로 나온다. `from`과 `to`로 위치를 고른다. 해당 행의 `inspect` 인자에 행의 `pinValue`를 그대로 추가해 검증하고, 반환된 제안을 **별도로** 제출한다. 소유자가 승인하면 새 셀이 실행 시점의 필드값을 반환한다. Home에서는 함수 실행선의 ‘필드 · 배열 · 실행 객체 · 반복 호출’를 선택한다.
- 연결할 호출을 다시 조회한다. 같은 실행 범위에서 먼저 계산한 결과만 사용한다. 중첩 경로에서는 `sourceCell`의 전체 경로로 고르고 `pinValue`의 범위 내부 이름을 그대로 쓴다. 다른 분기의 결과나 바깥 셀 ID를 임의로 넣으면 거절된다. 임의 객체 ID 입력, 개인 그래프, 코드 본문과 관리형 리소스는 이 경로에서 제공하지 않는다.

### 배열과 실행 중인 객체

1. Home에서 실행선을 선택하고 ‘필드 · 배열 · 실행 객체 · 반복 호출’에서 함수명, 필드, 객체 또는 연산을 검색한다. MCP에서는 예를 들어 `wiring="Roll item"`으로 배열을 반환하는 호출 다음의 후보를 찾는다. `frame`과 `from`, `to`를 확인하고 반환된 `pinValue`로 미리 본다. 같은 이름의 다른 분기나 객체를 대신 지정할 수 없다.
2. `length`는 길이, `valid`는 해당 위치의 존재 여부, `item`은 원소를 반환한다. `copy`는 배열을 복사하고 원소 하나를 교체한다. `update`는 값 구조체의 지정 필드만 바꾼 복사본을 반환한다. 교체값은 int·bool·string을 지원한다. 복사본을 사용할 곳의 입력에 새 출력을 연결한다.
3. 셀을 저장한 뒤 `data`, `index`, `replacement` 입력을 다시 찾아 수정한다. 인덱스는 0부터 시작하며 초기 교체값은 0, false 또는 빈 문자열이다. 읽기·교체 시 음수 고정값은 거절되며, 실행 중 배열 범위를 벗어나면 실행 오류가 발생한다. 길이를 모르면 먼저 `valid`로 확인한다.
4. `live`는 입력이나 이전 출력으로 전달받은 참조에서 선택한 실제 객체의 필드값을 읽는다. 프로젝트가 동일 버전의 검증된 Confectory.ObjectModel 팩을 직접 사용할 때 제공한다. 예를 들어 `wiring="Actor Count live"`에서 정확한 객체와 필드를 선택한다. `matches`로 참조가 해당 객체에 바인딩됐는지 확인할 수 있다. 미연결 참조나 다른 객체에서는 읽기가 실패한다. 선언의 초기값을 대신 사용하지 않는다.

### 실행 객체에 쓰기와 함수 반복

- `follow`에서 원본 객체, 참조 필드와 도착 객체를 함께 고른다. 예를 들어 `wiring="Party Leader follow Actor"`로 찾은 실행선을 승인받고 그 결과에서 `live`나 `write`를 찾는다. 참조 배열은 최대 128개이며 모두 선택한 도착 객체의 계약과 일치해야 한다. `item`으로 원소 하나를 꺼내 다음 참조를 따라간다.
- `write`는 실행 인스턴스의 int·bool·string 필드를 변경하고 같은 참조를 반환한다. 처음에는 `enabled=false`다. 현재 리비전에서 `replacement`에 새 값을 연결하고 `enabled`에 true 또는 조건을 연결한다. 두 변경을 함께 제안하면 소유자가 한 번에 검토할 수 있다. 프로젝트의 선언값과 저장 데이터는 유지된다.
- `wiring="repeat Fold"`처럼 등록된 본문 함수를 찾는다. 횟수로 반복하면 0부터 시작하는 순번을, 배열로 반복하면 현재 항목을 받을 인자를 고른다. 본문 전용 인자는 다른 셀에서 사용할 수 없다. 누적할 때는 반환 타입과 일치하는 다른 인자를 시작값으로 선택한다. 0회면 시작값을 반환한다. 누적을 선택하지 않으면 다음 셀에 전달하는 결과가 없다.
- 승인 후 원본 핀 `$count`(기본 1회, 0~255) 또는 `$items`(int·bool·string 배열, 최대 128개)와 시작값을 확인한다. 현재 항목과 같은 타입의 배열만 다시 연결할 수 있다. 반복이 끝나면 다음 셀을 한 번 실행한다. 별도의 역방향 실행선을 만들 필요가 없다.

### 팩의 일반 함수에서 지역 함수 추출과 재사용

1. 허용된 프로젝트에서 `workspace_list`에 `scopeId`, `projectId`, `wiring="region extract"`를 보낸다. 함수명·셀 ID·타입을 공백으로 덧붙이면 좁혀진다. `kind="region"`의 `label`과 `contract`에서 실행 순서와 인자·반환형, 구현 타깃을 확인한다. 검색 결과에 코드나 임의의 그래프를 추가하지 않는다.
2. 제안 권한이 있으면 선택한 결과의 `proposal.revision`과 `proposal.changes`를 그대로 `scopeId`, `projectId`와 함께 `workspace_stage`에 보낸다. 소유자가 승인한 뒤 다시 검색한다. 거절되거나 버전이 바뀌면 현재 연결을 다시 읽는다.
3. `wiring="region invoke"`에 지역 함수명 또는 실행 위치를 덧붙인다. 원래 입력을 유지하는 후보와 직전 반환을 외부 인자 하나에 연결하는 후보를 구분한다. 예를 들어 반환이 int이고 시작 셀 seed의 값 인자 x도 int라면 `seed.x`로 후보를 찾을 수 있다. 수신자와 ref·out 위치는 유지한다. 원하는 후보를 다시 제안하고 승인받는다.
4. 기존 셀은 첫 호출이자 공유 본문이다. 새 호출의 출력이 뒤쪽 연결로 이어진다. 추출과 호출 제안은 각각 한 번의 검토 단위이고 저장 후 실행 권한은 별도로 확인한다.

### 팩 원본 문서의 한 셀을 지역 호출로 교체하기

1. 같은 문서에 정의를 추출한 뒤 `workspace_list`에서 `wiring="region replace"`에 지역 함수명과 교체할 셀 이름을 덧붙인다. `ports.cell`이 대상이고 `ports.to`가 원래의 다음 실행 위치다.
2. `proposal.changes[0].value`는 JSON 문자열이다. 이를 읽고 `ports.inputs` 순서대로 같은 타입의 `ports.sources` 키를 `inputs`에 넣는다. 기존 인자 또는 같은 경로에서 이미 나온 결과를 쓴다. `ports.outputs` 순서대로 `ports.results`의 서로 다른 키를 `outputs`에 넣는다. 반환은 셀 ID, 이름 있는 출력은 `셀ID.출력명`이다. 키와 타입은 모두 검색 결과에서 확인한다.
3. 다른 속성은 유지하고 값을 다시 JSON 문자열로 바꾼다. 같은 버전의 제안 한 건을 `workspace_stage`로 보내고 승인 뒤에만 다시 읽는다. 버전 불일치나 범위 밖의 연결은 새로 검색한다. 실행은 별도로 요청한다.

구조체·열거·객체 참조와 일차원 배열은 선언을 포함한 전체 타입이 같아야 한다. `awaited`가 참이면 해당 반환이나 이름 있는 출력은 호출 완료 후에 읽는다. 완료 블록에서 필요한 외부 인자도 연결한다. 내부 전용 결과나 다른 분기에서만 가능한 값은 선택할 수 없다.

### 서로 다른 타깃의 함수 반환값 확인하기

1. 허용된 컨텍스트에서 `workspace_changes(scopeId, projectId, contextAction=true)`로 함수와 제공자, 서명을 확인한다. 소유자가 해당 확정본의 첫 타깃을 빌드한 뒤 `workspace_stage`의 action에 `operation="registerContext"`와 owner, function, provider, signature, revision, target을 넣는다.
2. 등록한 actionId와 inputs로 `operation="invoke"`를 요청한다. 소유자가 승인하고 호출이 완료될 때까지 기다린다. 다른 타깃도 같은 선택과 인자로 등록하고 따로 호출한다.
3. `workspace_changes(scopeId, projectId, actionId, requestId, compareRequestId)`에 첫 등록과 첫 요청 ID, 두 번째 요청 ID를 차례로 지정한다. `left`와 `right`의 `selectedBody` 및 `value`, 두 반환값의 `equal`을 읽는다. 같은 연결과 권한에서 완료된 두 호출만 비교한다. 권한 회수, 확정본 변경, 입력 불일치 또는 같은 타깃이면 비교할 수 없다.

### 게임 버튼의 공개 순차 함수에서 호출 교체하기

1. `workspace_list`에서 승인된 프로젝트의 `widget.compositions`와 사용처를 읽는다. 현재 리비전과 함수 ID, 같은 실행 경로의 첫 셀과 마지막 셀 ID를 고른다.
2. 같은 `scopeId`, `projectId`로 `workspace_list`에 `bindingRevision`과 `wiring="extract-flow FUNCTION FIRST LAST"`를 준다. 연속 2~8개 호출에 대한 미리보기다. 이미 같은 문서에 정의한 함수를 쓰려면 마지막에 공백과 지역 ID를 덧붙인다. 이때 한 셀도 교체할 수 있다.
3. 반환된 `cell` 위치에서 `contract`에 맞게 입력을 연결한다. 일반 반환은 셀 ID, 이름 있는 출력은 `셀ID.출력명`으로 참조한다. 같은 경로에서 이미 계산한 값만 쓴다. 반대쪽 분기는 자체 입력이 필요하다. int·bool·string 입력과 이름 있는 출력은 합계 4개까지다.
4. `workspace_stage_function`에 기존 함수의 site, name, type과 미리보기의 function, signature, revision, calls를 보낸다. 확정은 소유자가 제안을 검토해 승인할 때 이뤄진다. 이전 버전의 제안은 새로 읽어 다시 검토한다.
5. 다른 문서에는 공개된 함수만 연결한다. 공개 사본을 새로 선언하는 제안에는 지역 본문의 calls와 첫 행의 parameters, 필요하면 exports를 넣고 새 name을 준다. 원본의 지역 ID는 밖으로 옮기지 않는다. 공개 후 같은 서명과 핀을 확인하고 각 호출을 연결한다.

### 게임 화면의 공개 함수에서 여러 셀을 반복하기

1. 공개 함수 조합 편집기에서 누적 입력이 있는 횟수·배열 반복을 선택해 **복합 반복으로 확장**한 뒤 내부 셀 아래에 호출을 삽입한다. 또는 기존 호출을 복합 셀로 묶고 외부 입력을 만든 다음 **복합 셀 반복**을 켠다. 첫 입력에는 시작값이 들어오며 매 회차 마지막 반환이 다음 회차의 입력이 된다. 반복 바깥에서는 복합 셀의 결과를 사용한다.
2. 도우미는 `workspace_list`에서 공개 함수와 공급 팩의 서명·버전·`frame.contract`를 읽고 `workspace_stage_function`에 제안한다. 예를 들어 `calls[0].layout`에 다음 한 묶음을 넣고, 내부 두 호출의 인수에 `{"node":"in_group_1.seed"}`, `{"node":"loop_group_1.item"}`과 `{"node":"step_1"}`을 연결한다. `start`와 `gap`은 공개 정수 입력이다.

```json
[{
  "group": "group_1", "children": ["step_1", "step_2"],
  "inputs": [{"name": "seed", "type": "int", "value": {"input": "start"}}],
  "loop": {"count": {"constant": 3}, "carry": "seed", "intervalMilliseconds": {"input": "gap"}}
}]
```

3. 비동기 호출들은 같은 취소 방식을 사용한다. 회차 간격에는 0 이상의 정수 밀리초를 직접 넣거나 공개 입력을 선택한다. 마지막 회차 이후에는 간격을 두지 않는다. 간격용 공개 입력 목록은 호출 계약에 포함된다. 목록을 바꾸려면 새 함수를 만든다. 시간 지연 호출이 필요하면 프로젝트에서 `packs/timing`의 `Confectory.Timing` 0.1.0을 등록하고 `DelayValue(amount, milliseconds)`를 찾는다. 공통 공급 구현은 대기 후 입력값을 반환한다.
4. 버튼에서 협력 취소를 지원하는 함수를 고르고 **실행 중 같은 버튼을 다시 누르면 취소 요청**을 켠다. 바인딩은 `cancelOnRepeat: true`다. 실행 중 재입력은 해당 호출에 취소를 요청한다. 종료를 확인한 뒤 대기열의 다음 입력을 처리한다. 중단한 결과는 화면 변수에 기록하지 않는다. 공급 함수가 이미 일으킨 외부 효과까지 되돌리지는 않는다. 소유자가 도우미의 변경을 승인한 뒤 직접 빌드하고 실행한다.

### 여러 연결을 함께 저장하고 되돌리기

같은 함수에서 기존 연결 2~8개의 `workspace_inspect` 결과가 같은 리비전인지 확인한다. 각 제안의 `changes`를 순서대로 합쳐 한 번의 `workspace_stage`에 `revision`과 함께 보낸다. 생성 작업이나 버튼 변경과 섞을 수 없다. 한 포트라도 중복, 구버전, 타입 불일치 또는 변경 없음이면 묶음 전체를 다시 확인한다. 읽기 전용 연결에서는 조회만 가능하다.

Home에서는 수정한 입력의 ‘연결 묶음 검토’에서 전후 값을 확인하고 저장할 연결을 선택한다. 도우미 제안은 소유자가 별도로 검토한다. 충돌 시 초안은 해당 클라이언트에 남는다. 확정 기록의 ‘함수 연결 함께 되돌리기’는 해당 묶음의 모든 연결을 한 리비전으로 복원한다. 대상이나 의존 셀이 이미 바뀌었으면 이전 묶음을 덮어쓰지 않는다. 실행 결과는 저장 후 별도 Build와 Run으로 확인한다.

## 화면의 버튼에서 변경 제안까지

1. 화면에서 본 버튼 문구가 들어 있는 짧은 요청을 `workspace_list`의 `goal`로 보낸다. 예를 들어 “획득 버튼을 누르면 2점이 아니라 3점씩 오르게 해줘”는 현재 확정본의 ‘획득’과 일치한다. 서버는 요청을 명령으로 실행하지 않는다. 관련 없는 대화, 키, 개인 초안을 넣지 않는다.
2. `matches`에는 입력이 명시된 공개 함수 호출만 최대 세 개 나온다. 문구가 같으면 화면과 ID를 확인한다. `more`가 참이면 `screenId`로 범위를 좁히거나 전체 목록에서 확인한다. 이름으로 자동 선택하지 않는다. `goal`을 생략하면 기존 목록을 받는다.
3. `workspace_inspect`에 선택한 `id`와 검색 시 받은 `revision`을 `bindingRevision`으로 전달한다. `inputs`의 이름·타입과 `binding.arguments`의 상태 연결 또는 고정값을 구분한다. `canPropose`가 참이면 같은 조회에 `"preview":{"name":"step","literal":3}`을 추가해 변경 한 건을 검사할 수 있다. 이전 값이 2인지 확인한다. 고정값은 int32, bool, 기존 위젯 문자열 범위에서 같은 타입만 허용한다.
4. 사전 검증은 예약이나 승인으로 이어지지 않는다. 반환된 `proposal`의 `revision`과 `changes`를 확인하고 별도로 `workspace_stage`에 전달한다. 승인 결과는 `workspace_changes`에서 확인한다. 리비전이나 권한이 달라지면 다시 조회한다. 충돌 중인 다른 초안의 내용은 읽을 수 없다.
5. 읽기 전용 Helper 대화에서 `access.requestProposal`이 있으면 해당 도구로 현재 요청에 한 번만 권한 요청을 표시할 수 있다. 소유자는 무시하거나 연결 해제 후 ‘변경 제안 및 승인된 Build·Play 종료 상태 공유’를 선택해 새 연결을 허용하고 요청을 다시 보낸다. 권한과 요청은 자동 승계되지 않는다. 모든 도구에 기존 연결의 프로젝트·범위 정보와 해당하는 경우 현재 대화의 turn이 필요하다.

## 준비

- 같은 소스 버전으로 LocalWebProbe와 targets/mcp-host/Confectory.Mcp.csproj를 빌드한다. 기존 R10 압축 파일에는 이 연결 기능이 없다.
- Home의 카탈로그에서 mcpInstances는 기존 개인용 검색 경로다. 프로젝트에는 제작자 등록과 잠금 해제, 승인된 통합 프로젝트, localSupervision 활성화가 필요하다. agentConnections를 사용하는 설치라면 감독용 프로필의 현재 프로젝트 바인딩과 로컬 검사도 통과해야 한다. 감독용 모의 제공자의 인증을 외부 서비스 로그인으로 쓰지 않는다.
- 외부 클라이언트에서 로컬 stdio 명령으로 dotnet을 선택하고 인수에 Confectory.Mcp.dll의 절대 경로, --instances, 위 검색 폴더의 절대 경로를 순서대로 넣는다. 기존 클라이언트의 자격 증명이나 Home 토큰, 소유자 키를 인수나 대화에 넣지 않는다. 어댑터 프로세스를 대화별로 분리한다. 같은 프로세스를 여러 대화가 공유하면 Home은 그 대화들을 구별하지 못한다.

## 사용

1. Home에서 프로젝트를 열고 Helper → 로컬 감독 시작 → 원하는 Helper를 선택한다. 다른 MCP 범위가 열려 있으면 그 범위의 작업을 마치고 먼저 해제한다.
2. 외부 MCP 클라이언트 연결에서 읽기 전용 또는 변경 제안과 결과 공유를 고르고 연결 준비를 누른다. 기본 허용 시간은 15분이고 1분으로 줄일 수 있다. 대기해도 연장되지 않는다.
3. 해당 클라이언트에서 confectory_instances와 confectory_connect로 인스턴스를 선택한다. confectory_status와 tools/list를 갱신한다. 현재 범위의 scopeId와 projectId를 모든 workspace 도구 인수에 쓴다. workspace_helper의 operation을 pair로 호출해 받은 일회용 코드는 Home의 전용 칸에서만 입력한다.
4. Home에서 이 클라이언트 선택을 누르고 허용 도구를 확인한다. 자동 수신 클라이언트는 이때 아래 wait 대기를 시작한다. Home의 새 메시지 자동 수신 대기 중 표시를 확인한 뒤 Helper 입력란에 요청을 작성하고 외부 MCP로 보내기를 누른다. 이전 대화나 개인 초안은 전송하지 않는다.
5. 클라이언트는 workspace_helper의 wait 응답으로 현재 한 건을 받는다. 대기가 불가능한 클라이언트에서는 보내기 후 receive로 한 번만 읽는다. 반환된 turn을 현재 도구의 인수에 추가한다. 각 도구의 정확한 입력은 tools/list에서 얻는다. 빈 화면 제작 예에서는 workspace_list의 blankPanel, workspace_read의 진입점 본문을 확인하고 workspace_stage_widget으로 문서, 상태와 두 버튼의 함수 정의를 제안할 수 있다.
6. 사용자가 Home의 제안 검토에서 변경을 확인해 승인하거나 반려한다. 승인 후에도 Build와 별도 Play는 각각 사용자가 시작하고 호스트에서 승인한다. 클라이언트는 해당 task의 변경 대기로 또는 workspace_changes 조회로 정확한 리비전의 최근 종료 결과를 확인한다. Play는 창을 닫은 뒤 결과가 나온다. 실행 로그와 화면 데이터는 공유하지 않는다.
7. 클라이언트에서 workspace_helper의 reply에 turn과 text를 보내면 사용자에게 일반 텍스트로 표시되고 이 요청의 도구 접근이 끝난다. 같은 연결에서 사용자가 후속 요청을 보내면 새 turn을 받는다. 이전 제안은 동일 연결에서 정확한 task를 명시해 조회할 수 있다.

Home은 모델 호출을 자동으로 요청하지 않는다. 클라이언트가 수신과 호출을 시작해야 한다. 창을 접어도 권한은 남는다. 요청 취소 및 연결 해제, MCP Review의 접근 해제 또는 만료 시 해당 범위와 미확정 제안은 닫힌다. 클라이언트의 confectory_disconnect는 해당 클라이언트 접근만 끝내고 같은 범위에서의 재연결을 허용한다. 외부로 이미 전달된 데이터의 삭제나 유료 호출 취소, 확정 변경의 롤백은 보장하지 않는다. 터미널 강제 종료 등으로 종료 신호를 전달하지 못하면 Home에서 기존 클라이언트 중지를 선택하거나 연결을 완전히 해제한다.


## 클라이언트가 구현할 대기 루프

일반 MCP의 tools/call을 사용한다. tools/list_changed는 도구 목록 변경용이고 사용자 메시지를 싣지 않는다. 외부 앱이 MCP 도구만 등록해 두고 모델 요청을 받을 때만 실행하는 경우에는 자동 수신되지 않는다. 전용 클라이언트가 같은 연결에서 한 번에 하나의 대기를 유지해야 한다. 대기 자체는 모델이나 게임을 실행하지 않는다.

- 처음에는 after를 0으로 설정한다. 아래 예제에는 매 호출에 필요한 현재 scopeId와 projectId를 생략했다. 모든 호출은 새 JSON-RPC ID를 사용한다.
- `workspace_helper({"operation":"wait","after":0,"seconds":45})`를 한 번 호출한다. 기본 45초, 범위 1~90초다. 클라이언트 제한 시간보다 짧게 지정한다. idle이면 사용자 메시지가 없으므로 같은 after로 다시 대기한다. 오류나 권한 만료가 발생하면 반복하지 않는다.
- message이면 projectId와 helper, sequence, turn을 확인한다. sequence가 after보다 정확히 1 큰지 확인하고 turn당 한 번만 처리한다. 사용자가 먼저 보낸 요청도 받을 수 있다. 같은 요청에 대해 wait와 receive를 함께 사용하지 않는다. receive를 이미 실행하면 그 요청을 다시 읽을 수 없다.
- 도구 목록과 실제 반환값을 바탕으로 요청을 처리한다. 제안의 task가 나오면 `workspace_helper({"operation":"wait","turn":"…","task":"…","after":0,"seconds":45})`로 해당 제안 변경을 기다린다. update의 change를 다음 after로 사용한다. 이 번호는 메시지 순번과 별개다. 회수·반려·실패를 성공으로 취급하지 않는다. 여러 변경이 이미 끝났으면 최신 상태 한 건이 반환된다. 이력 재생이나 실행 로그 제공은 하지 않는다.
- 완료 시 `workspace_helper({"operation":"reply","turn":"…","text":"…"})`를 호출한다. 성공 응답의 sequence로 다음 메시지 대기를 시작한다. 사용자 요청 전송부터 도구 선택과 최종 답변까지 이어지는 모델 호출 정책은 인증된 외부 클라이언트가 소유한다.
- 대기 요청만 취소할 때는 해당 요청 ID로 notifications/cancelled를 보낸다. 취소와 전달이 동시에 일어나 결과가 불명확하면 쓰기를 재시도하지 않는다. Home의 상태와 제안 목록을 확인한다. 승인이나 도구 접근을 끝낼 때는 연결 자체를 해제한다. 재연결은 갱신된 scopeId와 새 페어링을 요구하며 이미 읽은 요청을 재전송하지 않는다.

## Home에서 내 전용 Codex 처음 등록하기

이 절차는 로컬 소유자가 프로젝트를 잠금 해제하고 Helper를 시작한 상태에서 진행한다. 프로젝트의 기존 로컬 감독 권한과 전용 MCP 검색 폴더가 필요하다. 다른 프로젝트나 다른 Helper로 설정이 넘어가지 않는다.

1. **Helper → 외부 MCP 클라이언트 연결 → 연결 준비**에서 이번에 허용할 범위와 시간을 확인한다. 읽기 전용으로도 설치를 등록할 수 있다. 게임 제작 제안과 종료 결과 공유는 사용자가 별도로 허용한다.
2. **전용 Codex 등록**에서 설치 파일과 본인 로그인 폴더를 각각 고른다. 화면의 경로는 호스트가 제시한 후보이며 아직 검사하지 않았다. 사용자 홈의 `.local/bin` 또는 로컬 앱 데이터의 `Confectory/Codex`에 있는 실제 codex 파일과 사용자 홈의 `.codex`를 선택할 수 있다. 다른 위치는 Home을 시작할 때 해당 프로세스의 `CONFECTORY_CODEX`와 `CODEX_HOME`에 각각 실제 실행 파일과 폴더의 절대 경로를 지정한다. 셸 래퍼나 링크 대신 출처를 신뢰하는 설치 파일을 사용한다. 로그인 정보는 입력하지 않는다.
3. **선택한 파일 식별**에서 SHA-256을 확인한다. 해시는 동일 파일을 다시 확인하기 위한 값이며 제작자 서명을 보장하지 않는다. 선택한 파일을 신뢰할 때만 **이 파일을 신뢰하고 버전 검사**를 누른다. 현재 지원하는 CLI는 `0.159.0-alpha.3`이다. 불일치하면 연결을 중지한다. 기존 CLI를 변경하지 않는다.
4. **로그인 정보·격리 설정과 모델 목록 검사 허용**으로 선택한 프로필의 로그인 상태와 모델을 확인한다. 팩이 별도 프로세스에서 기존 로그인 메타데이터와 설정, 공개 모델 목록을 검사한다. 이 단계는 대화·게임 제작을 요청하지 않는다. 로그인이 없으면 등록을 취소하고 본인이 선택한 CLI와 같은 CODEX_HOME으로 공식 `codex login`을 직접 마친다. 브라우저나 채팅에 인증 파일이나 토큰을 넣지 않는다.
5. 반환된 목록에서 모델을 직접 선택한 뒤 **선택한 전용 클라이언트 등록**을 누른다. 등록된 경로·식별 정보·모델은 사용자 전용 MCP 폴더의 별도 기록에 보관한다. 등록이 로그인, 실행 또는 요금 승인으로 이어지지 않는다. 같은 위치에서 다시 등록하거나 등록을 취소할 수 있다. 이전 설정은 새 설정을 명시적으로 저장할 때까지 유지한다. 호스트 카탈로그에 이미 고정한 항목은 이 화면에서 덮어쓸 수 없다.
6. **설치 버전 검사 → 이 전용 클라이언트로 연결 → 설치·로그인 정보 검사 허용**을 진행한다. 연결할 때마다 설치와 현재 계정 및 모델을 다시 검사한다. Helper에서 요청을 보낼 때마다 전송과 사용량을 승인한다. 변경을 검토하고 직접 확정한 뒤 Build·Play를 별도 승인한다. 실제 모델 이용은 계정, 설치 및 운영 서비스 권한에 달려 있다.

## 기존 호스트 카탈로그에 고정한 전용 설치

소유자만 관리하는 로컬 Home 카탈로그의 `projects`, `mcpInstances`와 같은 수준에 `codexClients`를 추가한다. 다음은 형식을 보여 주는 예시다. 실제 프로젝트와 Helper ID, 별도 설치의 절대 경로와 검증한 파일의 SHA-256 소문자 64자리, 사용자가 직접 로그인한 개인 폴더 및 계정에서 지원되는 모델 ID로 교체한다.

```json
{
  "codexClients": [{
    "project": "shared",
    "helper": "chief",
    "installation": {
      "id": "dedicated",
      "label": "내 전용 Codex",
      "executable": "/opt/approved/codex",
      "sha256": "<검증한 설치 파일의 해시>"
    },
    "managedHome": "/home/owner/private-codex",
    "model": "<선택한 모델 ID>"
  }]
}
```

- 실제 파일명은 Linux에서 codex, Windows에서 codex.exe다. Windows 경로는 JSON의 역슬래시 이스케이프를 적용한다. 해시는 Linux의 `sha256sum` 또는 Windows의 `Get-FileHash -Algorithm SHA256` 결과를 검증해 기입한다. 실행 명령, 바로가기, 링크, 비밀번호나 API 키를 넣지 않는다. 카탈로그와 설치는 프로젝트 또는 다른 사용자가 쓸 수 없는 위치에 둔다. 프로젝트와 Helper 조합당 한 항목을 허용한다.
- 이 설정은 재사용할 경로와 식별 정보다. 대화, 페어링 코드, 인증 정보 및 실행 승인을 보관하지 않는다. 항목을 제거하거나 교체할 때는 연결을 해제하고 Home을 종료한 뒤 카탈로그를 수정한다. 계정은 직접 관리한다. 다른 계정으로 바꾸려면 먼저 연결을 종료한다.
- 프로젝트를 열고 Helper 감독을 시작한다. **외부 MCP 클라이언트 연결 → 연결 준비 → 설치 버전 검사**를 누른다. 파일 해시를 검증하고 비어 있는 임시 홈에서 해당 CLI의 `--version`만 실행한다. 버전 출력은 `codex-cli 0.159.0-alpha.3`과 정확히 일치해야 한다. 0.159.2 등 다른 버전은 호환 미확인으로 차단한다. 일상 CLI는 자동 변경하지 않는다.
- **이 전용 클라이언트로 연결**을 누르면 같은 배포본의 어댑터를 한 번 시작하고 그 프로세스의 일회용 코드로 연결한다. **설치·로그인 정보 검사 허용**에서 기존 팩의 app-server 버전과 로그인·모델·격리 검사를 별도로 진행한다. 버전 검사 통과만으로는 로그인 또는 서비스 사용이 보장되지 않는다. 로그인은 아래의 공식 CLI 절차를 사용한다.
- 요청 전송과 변경 제안 확정, Build 및 Play는 아래와 동일하게 직접 승인한다. **전용 클라이언트 종료**는 진행 중인 전송 권한을 무효화한다. 재연결로 이미 읽은 요청을 다시 실행하지 않는다. **요청 취소 및 연결 해제**는 전체 접근 범위를 닫는다. Home을 다시 열면 처음부터 권한과 검사를 확인한다. 프로그램이 종료된 뒤 자동 시작하지 않는다.

## 터미널에서 한 번 연결하고 Home에서 요청 승인

이 경로는 사용자가 같은 컴퓨터에서 시작한 전용 클라이언트에만 적용된다. Home이 경로를 받아 프로그램을 실행하거나 로그인 파일을 읽지 않는다. 일반 stdio MCP 및 기존 터미널 승인 경로도 유지한다.

1. 신뢰하는 공식 Codex CLI와 개인 CODEX_HOME을 선택한다. 팩의 현재 지원 프로필은 0.159.0-alpha.3이다. 설치와 로그인은 직접 관리한다. 계정이 없거나 만료된 경우 선택한 CLI에서 같은 CODEX_HOME으로 `codex login`을 실행하고 공식 ChatGPT 로그인 절차를 따른다. 세션 키, 비밀번호, 토큰 또는 로그인 파일을 Home에 입력하지 않는다.
2. Home에서 프로젝트와 Helper를 열고 **외부 MCP 클라이언트 연결**을 펼친다. 읽기 전용 또는 변경 제안과 결과 공유를 선택하고 연결 준비를 누른다. 진행 중인 임의의 클라이언트가 설치·인증됐다고 가정하지 않는다.
3. **Codex 연결 방법**에서 인스턴스, 프로젝트, Helper ID를 확인한다. 개인 터미널에서 이 버전의 Confectory.Mcp.dll을 선택하고 아래 인수를 실제 값으로 바꿔 실행한다. instances는 카탈로그의 mcpInstances 절대 경로다.

       dotnet Confectory.Mcp.dll --codex-home "instances" "인스턴스" "프로젝트" "Helper" "CLI 절대 경로" "CODEX_HOME 절대 경로" "모델 ID"

4. 터미널에서 선택한 경로와 대상을 확인한다. PAIR 코드를 전용 칸에만 입력하고 **이 클라이언트 선택**을 누른다. 설치 파일이나 관리 폴더가 없으면 해당 안내에 따라 경로를 수정한 후 새 코드로 다시 연결한다.
5. **설치·로그인 정보 검사 허용**을 누르면 전용 클라이언트가 기존 팩의 검사 절차를 시작한다. 최초 파일 존재 여부와 실제 버전·계정 유형·도구 격리 검사 결과를 구분한다. 설치 파일·계정·모델·설정은 클라이언트가 검사한다. Home에는 연결한 클라이언트가 보고한 모델 ID와 제한된 상태 코드만 표시한다. 공식 서비스 인증 성공을 보증하지 않는다. 사전 검사에는 프로젝트 전송과 모델 요청이 없으며 CLI 자체의 통신은 관찰할 수 없다.
6. 자동 수신 대기가 표시되면 Helper 입력란에서 **외부 MCP로 보내기**를 누른다. 로컬 클라이언트가 메시지를 받은 후 Home에서 요청 내용과 허용 도구를 다시 확인한다. **이번 요청 전송 승인**을 선택할 때만 이 요청의 모델 사용과 도구 조회 결과 전송을 허용한다. 요금이 발생할 수 있다. 취소하면 모델을 호출하지 않는다. 설치 검사 유효 시간은 최대 10분이며 기한을 넘기면 다시 확인한다.
7. 변경 제안이 있으면 **제안 검토 열기**에서 내용을 확인하고 직접 확정한다. 필요하면 Build와 별도 Play를 각각 승인한다. Play 종료 후 같은 Helper로 돌아와 제안 ID와 확정 리비전, 종료 기록을 확인한다. **현재 결과를 채팅으로 받기**는 현재 상태로 답변을 마치며 추가 승인·저장·실행을 하지 않는다. 이 버튼을 일찍 누르면 아직 받지 못한 결과는 답변에 포함되지 않는다.
8. 연결을 교체하면 사용하지 않은 승인은 폐기한다. 기존 클라이언트 중지와 새 코드 승인을 거쳐 상태만 확인한다. 서버 재시작, 허용 시간 만료 또는 접근 회수 후에는 새로 시작한다. 사용자가 마치지 않은 일반 입력은 전송하지 않는다.

전용 클라이언트의 실행 파일과 계정은 사용자가 선택한다. Home은 선택하지 않은 프로그램을 설치하거나 프로세스를 자동 시작하지 않는다. 연결이 끊겼는데 종료 신호를 받지 못했다면 **기존 클라이언트 중지 후 다시 연결**을 사용한다. 네트워크 장애나 응답 유실로 결과가 불명확한 이전 작업은 자동 실행하지 않는다.

## 터미널에서 승인하는 기존 Codex 전용 클라이언트

이 버전의 Confectory.Mcp를 별도 터미널에서 실행한다. 기존 stdio MCP 등록은 그대로 쓸 수 있다. 일반 MCP 등록만으로 Codex가 대기하지는 않는다. 전용 모드는 같은 로컬 어댑터와 agent-codex 팩의 검증·승인·제공자 코드를 사용한다. Home이 외부 프로세스를 대신 시작하지 않는다.

1. 사용자가 신뢰하는 공식 Codex CLI 실행 파일과 직접 관리하는 CODEX_HOME을 준비한다. 기존 팩이 허용한 설치 프로필은 0.159.0-alpha.3이다. 다른 버전, 공유 IDE 소켓, API 키는 이 경로에서 허용하지 않는다. 필요한 경우 같은 설치와 같은 CODEX_HOME에서 사용자가 직접 공식 CLI의 ChatGPT 로그인을 끝낸다. 로그인 파일을 Home에 복사하지 않는다.
2. Home에서 연결 준비 후 표시되는 인스턴스·프로젝트·Helper ID를 확인한다. 다음 인수의 각 값을 바꾼다. instances는 카탈로그 mcpInstances의 절대 경로다. 신뢰하는 개인 터미널에서만 실행하고 입출력을 녹화하거나 자동 승인 스트림에 연결하지 않는다.

       dotnet Confectory.Mcp.dll --codex-helper "instances" "instanceId" "projectId" "helperId" "Codex 실행 파일 절대 경로" "CODEX_HOME 절대 경로" "model"

3. 선택한 경로를 확인한 다음 CHECK로 설치 실행, 관리 계정 정보·설정 조회와 임시 저장을 허용한다. account/read는 갱신을 요청하지 않는다. 이 검사는 계정 메타데이터, 모델 목록과 도구 제한을 확인한다. CLI 내부의 서비스 통신이나 실제 모델 인증 성공까지 확인하지 않는다. 실패하면 다른 모델로 전환하지 않는다.
4. PAIR 값을 Home에서 해당 Helper의 코드 칸에만 입력해 승인한다. 터미널에서 START를 입력하면 같은 로컬 세션에서 메시지를 기다린다. Home에서 보내기를 누른 내용과 허용 도구 목록을 확인한 후 요청마다 SEND로 내용·도구 결과 전송과 사용량 발생을 승인하거나 CANCEL로 중단한다. 설치 검증 기한 10분이 지나면 재확인이 필요하다. Home의 허용 시간은 연장되지 않는다.
5. 요청마다 임시 Codex 스레드를 연다. 한 대화의 모델 기록이나 다른 Helper의 창을 자동 전송하지 않는다. 동적 도구에는 해당 범위의 작업 도구만 노출한다. 페어링, 응답 전송, 확인, 빌드 및 실행은 모델 도구가 아니다. 셸이나 임의 파일 도구도 주지 않는다. 모델이 만든 제안은 사용자가 Home에서 검토하고 별도로 승인해야 한다.
6. 제안이 있으면 터미널에서 FINISH로 결과를 대화에 돌려주거나 WAIT 뒤에 공백과 제안 ID를 입력해 확정 또는 다음 실행 종료를 최대 60초 기다린다. Build와 Play는 Home에서 각각 직접 시작하고 승인한다. Play 결과는 종료 뒤 확인한다. 모델의 설명과 저널에 있는 확정 근거를 구분한다. 일반 Save는 이 절차에 참여하지 않는다.

## 단절과 처리 결과

- 같은 Home 프로세스, 같은 프로젝트와 Helper, 기존 허용 시간 안에서만 재연결한다. 끊긴 클라이언트가 계속 연결된 것으로 보이면 기존 클라이언트 중지 후 다시 연결을 선택한다. 이전 코드·도구 접근과 미사용 검토 허가가 무효화된다. 기존 제안의 검토가 필요하면 Home에서 다시 연다. 앱 재시작, 만료, 접근 회수, 연결 해제 뒤에는 새로 시작해야 한다.
- 새 프로세스로 위 절차를 반복한다. 일반 클라이언트는 새 scopeId로 코드 승인을 받은 후 workspace_helper의 session을 조회한다. 허용된 현재 turn, sequence, phase, 각 task와 change, 반려 여부, 확인된 리비전, 종료된 build와 최근 approvedResult만 돌려준다. 원래 질문·답변·미전송 입력·로그는 재전송하지 않는다.
- ready 또는 answered에서는 sequence로 다음 메시지를 기다린다. queued는 아직 전달되지 않아 sequence에서 1을 뺀 값으로 한 번 받는다. processing은 이미 읽은 요청이다. interrupted는 수신 후 중단된 요청으로, 조회와 답변으로만 마친다. 작업을 자동으로 다시 제출하지 않는다. 리비전이나 결과가 없으면 성공 또는 실패로 간주하지 않는다. 재작업은 사용자가 기존 제안과 현재 프로젝트를 확인한 뒤 새 요청으로 직접 보낸다. 이전 CLI의 모델 스레드를 복구하지 않는다.
- 현재 turn을 지정하고 task 없이 after를 0으로 두는 wait는 요청 처리 중 권한 철회를 감시한다. 종료 시점에 외부로 이미 전달된 요청의 요금이나 처리를 취소한다고 보장할 수 없다.

## 이미 만든 게임에 상태와 버튼 추가하기

Home의 Helper 채팅에서 처음 만든 게임을 승인한 뒤 “기존 점수와 버튼은 유지하고 A키로 준비 상태를 바꾸게 해 줘”처럼 범위를 지정할 수 있다. 전송과 사용량을 승인하면 연결된 클라이언트가 도구를 선택한다. 실제 모델의 도구 선택은 이 예시와 다를 수 있다.

1. `workspace_list`로 현재 리비전과 `widget`을 읽는다. 빈 프로젝트에서 `workspace_stage_widget`으로 만든 독립 문서만 확장할 수 있다. 문서의 root, states의 소유 객체 ID와 타입·확정 초기값, controls의 상태 소유자·공개 함수 ID·호환 함수들, 현재 Y와 높이를 확인한다. 같은 화면 이름으로 대상을 정하지 않는다. 저장 전의 개인 입력이나 실행 중의 값은 조회되지 않는다. 개별 필드와 함수의 현재 버전·명세는 `workspace_inspect`, `workspace_read`로 확인한다.
2. 새 동작에는 `workspace_stage_binding`을 사용한다. 이번에 허용된 범위에서 add에 남은 키와 freeY 중 하나를 고른다. 키는 Enter, Space, KeyA, KeyB 네 개다. 기존 버튼의 높이는 54이고 추가 버튼은 36이다. 빈자리가 없으면 기존 버튼을 자동 이동하지 않는다. 사용자가 먼저 편집창에서 옮겨 저장하거나 별도로 위치 변경을 제안해 승인받는다. 위치 변경 후 현재 명세를 다시 읽는다.
3. 신규 상태는 state와 initial을 함께 준다. 이미 있는 상태에 추가로 연결하려면 두 항목을 생략하고 source에 states에서 확인한 정확한 소유 객체 ID를 준다. 타입은 int, bool, string 중 하나다. int와 bool의 expression은 선언한 입력 한 개에 대한 기존 제한 반환식이다. string은 literal에 지정한 최대 32자의 상수로 바꾸는 동작만 가능하다. 임의 코드나 문자열 수식은 받지 않는다.
4. 다음은 클라이언트가 실제 응답에서 root, revision과 빈 위치를 확인한 경우의 예다. 일반 MCP에서는 현재 scopeId와 projectId도 필요하다. 전용 대화 클라이언트가 해당 범위와 요청 ID를 붙인다.

```json
{"revision":1,"root":"Blank.Panel::Widget__Preview","id":"Toggle","label":"준비 전환","key":"KeyA","y":64,"state":"Ready","type":"bool","initial":false,"function":"Flip","input":"ready","expression":"!ready"}
```

5. Home에서 버튼과 대상 상태, 공개 함수·구현·가져오기를 확인하고 함께 승인하거나 거절한다. 최신 리비전이 달라지면 다시 조회하고 제안한다. 거절은 저장하지 않는다. 확정 후에도 자동 Build·Play는 없다. 명시적으로 빌드하고 별도 Play에서 기존 버튼과 새 키를 모두 확인한다. 기존 UI 문서의 속성에서 새 초기값과 버튼 글자·세로 위치를 다시 편집할 수 있다. 변경한 값은 사용자 Save와 묶음 Undo를 사용한다. 구조 생성 자체의 일괄 삭제·Undo는 제공하지 않는다.
6. 기존 버튼의 문구나 상태 초기값만 고칠 때는 해당 필드의 ID와 버전을 `workspace_stage`에 전달한다. 함수 변경은 편집 가능하다고 명시된 계약만 사용한다. 개인 Helper 도구는 게임 버튼과 별도 권한을 가지며 문자열 상수 동작에는 개인 도구 호출 권한이 생기지 않는다.

## 공개 함수의 여러 입력과 버튼 다시 연결하기

1. 사용자가 Home에서 해당 프로젝트의 변경 제안을 허용한 연결에서 `workspace_list`를 읽는다. `widget.functions`에는 프로젝트 함수와 승인된 팩 함수의 안정 ID, 이름이 포함된 signature, 순서가 있는 inputs, 결과 타입이 나온다. 현재 방식은 승인된 독립 Widget의 각 화면에서 일반 int·bool·string 인수와 단일 결과를 지원한다. ref/out, 형변환, 별도 범위의 제공자, 실행문은 선택할 수 없다.
2. 기존 함수가 있으면 곧바로 다음 단계로 간다. 새 함수가 필요할 때만 `workspace_stage_function`에 현재 revision, site에 widget.root, 새 name, parameters, 결과 type, 기존 단일 반환 표현식 expression을 보낸다. 예시의 요청은 공개 선언·구현·가져오기를 제안하며 버튼을 수정하지 않는다. 사용자가 승인한 후 목록을 다시 읽는다. 일반 MCP에서는 아래 각 요청에 현재 scopeId와 projectId를 포함한다.

```json
{"revision":8,"site":"Blank.Panel::Widget__Board","name":"Adjust","parameters":[{"name":"points","type":"int"},{"name":"active","type":"bool"},{"name":"step","type":"int"}],"type":"int","expression":"active ? points - step : points + step"}
```

3. `widget.controls`에서 버튼 id, version, 현재 binding을 읽는다. 각 인수에 선언된 순서와 이름으로 `source` 또는 `literal` 중 하나를 준다. source와 result는 `widget.states`의 소유 객체 ID다. 중복 표시 이름이나 상태 이름은 사용할 수 없다. 기본 단항 동작은 defaultState를 읽고 쓴다. 명시 연결은 arguments와 result를 사용한다. literal은 JSON 정수, 불리언 또는 최대 32자의 허용 문자열이다. 눌렀을 때 현재 상태를 읽는다.
4. `workspace_stage`에서 현재 revision과 Action 변경만 함께 제안한다. 아래 버전과 ID는 예시다. 실제 조회한 값으로 바꿔야 한다. 승인 후 새 연결을 읽고 서명·소유 ID를 확인한다. 승인 전 확정 리비전이 바뀌면 새로 조회한다.

```json
{"revision":9,"changes":[{"id":"Blank.Panel::Widget__Board__Left","field":"Action","version":1,"value":{"$ref":"Blank.Panel::Adjust","signature":"(int points, bool active, int step) -> int","arguments":[{"name":"points","source":"Blank.Panel::Widget__Board"},{"name":"active","source":"Blank.Panel::Widget__Board__Toggle"},{"name":"step","literal":4}],"result":"Blank.Panel::Widget__Board"}},{"id":"Blank.Panel::Widget__Board__Right","field":"Action","version":1,"value":{"$ref":"Blank.Panel::Flip","signature":"(bool ready) -> bool","arguments":[{"name":"ready","source":"Blank.Panel::Widget__Board__Toggle"}],"result":"Blank.Panel::Widget__Board__Toggle"}}]}
```

5. Home에서 검토 후 전체를 승인하거나 거절한다. 확정 이력의 ‘버튼 연결 함께 되돌리기’는 해당 연결이 이후 변경되지 않았고 이전 값이 남아 있을 때만 적용된다. 공개 함수 생성 자체를 취소하지 않는다. 소유자의 일반 편집 Save는 별도로 동작한다. Build와 별도 Play를 각각 승인해 두 버튼의 결괏값을 확인한다.

## Home에서 버튼 입력과 결과 수정하기

1. 해당 프로젝트의 Widget 문서를 열고 계층에서 바꿀 버튼을 체크한다. 다른 변경을 저장에 포함하지 않으려면 그 행의 체크를 해제한다. 속성에서 현재 연결 요약과 확정 또는 개인 초안 표시를 확인한 뒤 **입력·결과 편집**을 누른다.
2. 버튼 이름과 키, 버튼 ID를 확인한다. 공개 함수는 이름과 서명으로 선택하고 아래의 함수 ID로 구별한다. 각 인수에는 같은 타입의 상태 또는 직접 입력한 고정값을 지정한다. 목록은 상태 이름, 확정 초기값과 소유 ID를 표시한다. 게임에서는 버튼을 누르는 순간의 값을 읽는다. 결과도 반환 타입과 일치하는 한 상태에 쓴다.
3. 정수는 부호 있는 32비트 십진 정수, 참과 거짓은 선택식, 문자열은 제어 문자와 행 구분자 없이 최대 32 UTF-16 단위다. 문자열에는 빈 값도 허용된다. **취소** 또는 Esc로 이번 입력만 버린다. **초안에 적용** 후 **배치 변경 저장**을 눌러야 확정된다. 기본 단일 상태 연결 목록은 기존 단항 동작으로 교체할 때 쓴다.
4. 새 확정 변경으로 기준이 달라지면 저장이 거절된다. 기존 초안을 유지한 채 명세를 다시 열어 확인한다. 해당 버튼 자체에 충돌이 있으면 먼저 기존 충돌 절차로 처리한다. 배치 Undo는 대상이 이후 바뀌지 않았을 때 이전 연결 전체를 복원한다.
5. 도우미에게 후속 변경을 맡기면 도우미는 다시 `workspace_list`로 최신 revision, 버튼 version, binding과 함수 서명을 읽어 제안한다. 사용자 자신의 저장은 도우미 검토에 올리지 않는다. 도우미 제안은 소유자의 별도 승인 이후에만 반영된다. 승인된 게임 빌드에는 확정 연결이 쓰인다.

## 버튼 없이 게임 상태 만들기

1. Home 소유자가 해당 프로젝트에서 변경 제안을 허용한다. 연결한 도우미는 `workspace_list`의 `blankPanel.createState` 또는 `widget.createState`를 확인한다. 값이 없으면 이 경로로 생성하지 않는다.
2. `workspace_stage_state`에 현재 `scopeId`, `projectId`, `revision`, 위 명세의 `root`와 함께 예를 들어 `{"id":"One","label":"값","type":"int","initial":0}`에 해당하는 필드를 전달한다. 항목마다 새 ID를 쓰며 표시 이름은 같아도 된다. ID는 영문 대문자 하나로 시작하고 뒤에 영문 소문자 또는 숫자를 붙여 32자 이내로 정한다. 초기값은 32비트 정수, 불리언 또는 32자 이내의 한 줄 문자열이다. 최대 16개를 지원한다.
3. 소유자가 제안을 승인하면 상태가 등록된다. 이 단계는 버튼이나 함수를 만들지 않는다. 개체 창에서 초기값만 바꿔 Save할 수 있다. 실행 도중의 값과 다음 실행의 초기값은 따로 관리한다.
4. 빈 프로젝트라면 별도로 `workspace_stage_widget`으로 화면을 제안한다. 승인 후 다시 조회해 `widget.states`에서 `independent`가 참인 **전체 ID**를 확인한다. 버튼별 함수 입력의 `source`와 결과의 `result`에 타입이 맞는 상태 ID를 사용한다. 두 버튼이 같은 함수를 호출해도 값을 따로 유지하려면 각 버튼의 입력과 결과를 각각 다른 상태에 연결한다.
5. Home에서 버튼의 함수 연결 편집 창을 열고 ‘독립 상태 · 초기값 편집 열기’에서 원하는 ID를 선택한다. 사용자의 일반 Save와 도우미의 제안 승인은 별개다. 승인한 연결 변경은 연결 이력에서 묶음으로 되돌릴 수 있다. 상태 선언 생성 자체를 취소하려면 승인 전에 거절한다.

## 독립 게임 화면 등록과 전환

1. 소유자가 변경 제안을 허용한 프로젝트에서 `workspace_list.widget`을 읽는다. 첫 독립 Widget은 기존 `workspace_stage_widget`으로 만든다. `screens`에는 화면의 전체 ID와 제목, `controls`에는 각 버튼을 소유하는 `screen`, 연결된 함수 및 버전이 있다.
2. `addScreen`이 제공되면 도우미가 `workspace_stage_screen`에 현재 `scopeId`, `projectId`, `revision`, `addScreen.root`, 새 `id`, 표시용 `title`, 정수 `initial`, 두 개의 `buttons`를 보낸다. 각 버튼은 `id`, `label`, 서로 다른 `key`, `addScreen.functions`에 있는 공개 함수의 전체 `function` ID를 사용한다. 키는 `addScreen.keys`에 있는 두 키를 재사용한다. 화면 ID와 버튼 ID는 영문 대문자로 시작하고 영문 소문자·숫자를 붙여 32자 이내로 정한다. 내부 이름은 화면과 버튼 ID를 점으로 이어 60자 이내로 만든다. 제목과 다른 화면의 버튼 이름은 같아도 된다.
3. 소유자의 승인 후 새 문서를 Finder에서 선택해 배치 편집기를 연다. 초기값, 버튼 글자와 세로 위치를 고치고 변경 저장을 누른다. 처음에는 각 버튼이 해당 화면 정수에 단항 함수를 적용하고 현재 화면에 머문다. 등록만으로 기존 버튼의 연결은 바뀌지 않는다.
4. 이동할 때는 출발 문서의 버튼을 선택하고 ‘입력·결과 편집’에서 입력, 결과를 쓸 상태와 ‘함수 실행 후 화면’을 정한다. 동일 제목은 ID로 구분한다. 초안에 적용한 뒤 변경 저장한다. 도우미는 다시 조회한 서명과 버전으로 `workspace_stage`의 형식화된 Action 값에 선택적인 `next` 필드를 추가해 전환을 제안한다. 값은 승인된 다른 화면의 전체 ID다. 생략하면 현재 화면을 유지한다.
5. 반대편 버튼에도 돌아올 대상을 지정한다. 공유하려면 양쪽에서 같은 상태 ID를 고른다. 화면을 바꿔도 각 상태는 현재 Play 내에서 유지된다. 함수의 결과가 먼저 반영되고 지정된 화면으로 전환된다. 전환 전용 빈 호출이나 자동 뒤로 가기는 추가되지 않았다.

## 승인된 기존 팩의 공개 함수를 버튼에 연결하기

1. Home에서 프로젝트와 MCP 범위를 확인한 후 `workspace_list`의 `widget.functions`를 읽는다. 프로젝트에서 만든 함수는 `origin: "project"`, 기존 팩 함수는 `origin: "pack"`이다. 팩 함수에는 네임스페이스, 실제 버전, 구현 ID, 각 빌드 대상에서 사용하는 본문 키가 함께 나온다. 이름이 같아도 전체 ID로 선택한다.
2. `workspace_stage`에서 확정 revision 및 각 버튼의 Action 버전을 사용한다. 팩 함수의 경우에만 명세의 `packVersion`을 그대로 보낸다. 입력은 명세 순서대로 상태 소유 ID나 정확한 타입의 고정값으로 지정한다. 결과 대상과 선택적인 이동 화면도 전체 ID를 사용한다. 아래는 두 정수를 받는 합성 팩 예시다. 실제로는 현재 scopeId, projectId 및 조회 결과에 맞춰야 한다.

```json
{"revision":7,"changes":[{"id":"Blank.Panel::Widget__Board__Left","field":"Action","version":1,"value":{"$ref":"Test.Numeric::Boost","packVersion":"1","signature":"(int n, int delta) -> int","arguments":[{"name":"n","source":"Blank.Panel::Widget__Board"},{"name":"delta","literal":2}],"result":"Blank.Panel::Widget__Board","next":"Blank.Panel::Widget__More"}}]}
```

3. 사용자가 제안을 승인하면 버튼 연결만 확정한다. Home에서 변경하려면 해당 문서의 버튼을 선택하고 **입력·결과 편집**을 연다. 팩명과 버전, 함수 ID, 대상별 구현을 확인하고 입력·결과와 전환을 정한다. **초안에 적용** 후 **배치 변경 저장**으로 확정한다. 취소하면 기존 연결을 유지한다. 도우미는 다음 제안 전에 목록을 다시 읽어야 한다.
4. 승인된 최초 프로젝트 자료의 직접 의존성과 버전이 정확히 일치해야 한다. 화면이 사용하는 모든 빌드 대상에 연결 가능한 동기식 일반 C# 제공자와 최대 네 개의 int·bool·string 입력 및 같은 범주의 단일 반환을 지원한다. 프레임 틀에서 이미 가져온 팩, 등록 전용 팩, 한정 범위·상속·비동기·분기 함수, 일부 대상에만 있는 구현, 열린 편집 중에 새로 등록한 팩은 이 목록에서 제외한다. 임의 DLL, 경로, 구현 본문이나 가져오기 별칭을 호출 인수로 받지 않는다.
5. 연결된 팩 함수는 명시적으로 승인한 Build에서만 게임 진입점에 가져온다. 프로젝트 원본과 팩에는 쓰지 않는다. 코드의 부작용 유무는 서명으로 판정할 수 없으므로 신뢰하는 팩의 실행만 승인한다.

## 게임 버튼을 불리언 상태로 제어하기

- `workspace_list`의 `widget.conditions`, `states`, `functions`, `controls`, `screens`를 함께 읽는다. 조건은 `workspace_stage`의 기존 Action 값에 넣는다. 호출 대상과 입력, 결과 상태, 팩 버전, 이동 대상과 유지할 조건을 한꺼번에 제출한다. 제안 후에는 사용자의 승인을 기다린다.
- `enabledWhen`에는 같은 프로젝트의 bool 상태 전체 ID를 넣는다. 입력을 처리하기 전에 거짓이면 버튼은 비활성으로 표시되며 키와 클릭 모두 호출과 이동을 건너뛴다. 조건을 생략하면 항상 활성이다. 다른 버튼의 함수 반환을 사용하려면 그 함수의 bool 결과를 이 상태에 연결한다. 그리기와 클릭 판정 중에는 함수를 호출하지 않는다.
- `next`는 기존의 다른 화면 ID다. `nextWhen`이 없으면 호출이 끝나고 결과를 기록한 뒤 이동한다. `nextWhen`에 bool 상태 ID를 넣으면 결과 기록 직후 그 상태가 참일 때만 이동한다. 이번 호출 자체가 bool을 반환하는 경우 `"$result"`로 그 반환값을 지정할 수도 있다. 거짓인 경우 결과를 기록하고 현재 화면에 남는다. 이동 대상이 없으면 `nextWhen`을 보내지 않는다.
- Home의 **입력·결과 편집**에서 조건을 확인할 수 있다. **버튼 활성 조건**에서 현재 상태를 고르고 **함수 실행 후 화면**에서 이동 대상을 고르면 **화면 전환 조건**이 나타난다. **항상**을 선택해 조건을 해제한다. 초기값은 참고용이며 실제로는 게임 실행 중의 값을 읽는다. 초안에 적용하고 배치 변경을 저장한다. 사용자가 변경했으면 목록에서 확정 버전과 입력을 다시 읽는다.

다음 예시는 합성 팩 함수가 공유 상태를 뒤집고 참일 때 첫 화면으로 돌아가는 Action 값이다.

```json
{"$ref":"Test.Numeric::Flip","signature":"(bool prior) -> bool","packVersion":"1","arguments":[{"name":"prior","source":"Blank.Panel::Widget__State___Flag"}],"result":"Blank.Panel::Widget__State___Flag","next":"Blank.Panel::Widget__Board","nextWhen":"$result"}
```

## 한 번의 bool 반환으로 두 화면 중 하나 열기

`workspace_list`의 `widget.conditions.nextElse`가 있는지 확인한다. 화면 이름이 같아도 `screens[].id`로 구분하고 현재 버튼의 화면과 다른 목적지 두 개를 고른다. `functions`에서 반환 형식이 bool인 공개 함수를 고르고 명세 순서대로 인수와 결과 상태를 지정한다.

- 참 목적지는 `next`, 조건은 `nextWhen: "$result"`, 거짓 목적지는 `nextElse`로 지정한다. 이번 호출 한 번으로 얻은 결과를 bool 상태에 기록한 뒤 그 값을 읽는다.
- 거짓일 때 현재 화면에 남기려면 `nextElse`를 생략한다. 별도 상태를 검사하는 기존 `nextWhen`에는 두 번째 목적지를 사용할 수 없다. 활성 조건이 거짓이면 두 경로 모두 실행하지 않는다.
- Home에서 **입력·결과 편집 → 함수 실행 후 화면 → 화면 전환 조건 → 이번 함수의 반환값이 참일 때**를 선택한다. **참일 때 화면**과 **거짓일 때 화면**을 확인하고 적용한 뒤 저장한다. 조건을 없애려면 **거짓일 때 화면**을 **현재 화면 유지**로 먼저 변경한다. 도우미는 일반 Action 제안을 통해 사용자 승인을 받는다.

다음은 같은 이름을 가진 두 목적지를 ID로 구분한 예시다. 사용 중인 프로젝트의 실제 버전, 서명, 인수와 ID를 조회해서 사용한다.

```json
{"$ref":"Test.Numeric::Flip","signature":"(bool prior) -> bool","packVersion":"1","arguments":[{"name":"prior","source":"Blank.Panel::Widget__State___Flag"}],"result":"Blank.Panel::Widget__State___Flag","next":"Blank.Panel::Widget__More","nextWhen":"$result","nextElse":"Blank.Panel::Widget__Alternate"}
```

## 선택한 화면에 기존 함수 버튼 추가

1. 도우미는 편집 허용 후 `workspace_list`의 `widget.screens`에서 화면 전체 ID를 고른다. 각 화면의 `addButton`에 표시된 `keys`와 `freeY`에서 하나씩 선택한다. 버튼은 높이 36이며 Y는 64~264 안에서 다른 버튼과 겹치지 않아야 한다. 사용 가능한 키나 공간이 없거나 읽기 전용이면 해당 화면에 추가 옵션이 없다.
2. 같은 목록의 `functions`에서 함수 전체 ID, 서명, 팩 버전과 대상별 지원을 확인한다. `states`에서 읽을 상태와 결과를 쓸 상태를 정한다. `workspace_stage_button`의 `binding`에는 기존 Action과 같은 모양의 객체를 보낸다. 함수와 같은 순서로 인수마다 정확한 이름과 상태 ID 또는 고정값 하나를 지정한다. 프로젝트 함수에는 `packVersion`을 보내지 않는다. 조건과 전환은 기존 `enabledWhen`, `next`, `nextWhen`, `nextElse` 규칙을 따른다.
3. 새 버튼의 로컬 ID는 영문 대문자로 시작하고 이후 소문자와 숫자를 포함해 최대 32자다. 같은 화면의 버튼과 ID 또는 키가 겹치지 않아야 한다. 다른 화면에서 같은 ID와 키를 써도 실행 중인 화면이 해당 입력을 처리한다. 표시 이름으로 대상을 정하지 않는다.
4. 현재 권한의 scopeId, projectId와 확정 revision을 포함해 한 번 제안하고 사용자 승인을 기다린다. Helper 채팅에서는 현재 turn도 보낸다. 함수·상태 생성과 자동 팩 등록은 없다. 승인 뒤에는 다시 목록을 읽는다. 화면의 버튼을 선택하고 **입력·결과 편집 → 초안에 적용 → 배치 변경 저장**으로 바꿀 수 있다. 이 편집은 일반 Undo로 복원한다. 버튼 생성 자체를 취소하려면 승인 전에 제안을 거절한다.

합성 프로젝트의 예시에서 두 번째 화면의 상태를 받아 팩 함수를 호출하고 결과를 같은 상태에 기록한 뒤 첫 화면으로 이동한다. 실제 제안에는 현재 연결 및 프로젝트의 조회값을 사용한다.

```json
{"revision":13,"screen":"Blank.Panel::Widget__More","id":"Back","label":"같은 버튼","key":"KeyB","y":260,"binding":{"$ref":"Test.Numeric::Boost","signature":"(int n, int delta) -> int","packVersion":"1","arguments":[{"name":"n","source":"Blank.Panel::Widget__More"},{"name":"delta","literal":0}],"result":"Blank.Panel::Widget__More","enabledWhen":"Blank.Panel::Widget__State___On","next":"Blank.Panel::Widget__Board","nextWhen":"Blank.Panel::Widget__State___On"}}
```

## 버튼과 상태 제거 및 복원

1. 편집 승인을 받은 프로젝트의 `workspace_list`에서 `widget.membership.items`를 확인한다. 각 항목의 `id`가 전체 ID다. 버튼은 `screen`, `key`, `action`까지 확인한다. 독립 상태의 `uses`는 화면, 버튼, 공개 함수, 읽기·쓰기 위치와 활성 여부를 보여 준다. 이름이나 키만으로 대상을 고르지 않는다.
2. `block`이 있으면 중단한다. 다른 상태를 사용하려면 먼저 `widget.controls`의 실제 `binding`에서 원하는 입력·결과·조건만 같은 타입의 상태 ID로 바꾼다. 각 Action의 버전을 포함한 `workspace_stage` 묶음을 한 번 승인받고, 다시 조회한다. 보관된 버튼과 변경할 수 없는 `StateOwner`도 참조에 포함된다. 연결은 자동으로 정리되지 않는다.
3. 현재 `scopeId`, `projectId`, `revision`, 항목의 전체 `id`, `operation`을 지정해 `workspace_stage_membership`을 호출한다. 작업은 `remove` 또는 `restore` 중 하나다. 이 도구는 소유자 검토용 제안만 만든다. 승인 전에 취소할 수 있다. 목록이나 권한이 바뀌면 다시 조회한다.
4. 사용자는 Home의 Widget 편집기에서 **버튼·상태 사용처 / 제거·복원**을 열고 전체 ID와 사용처를 확인한다. **게임에서 제거 · 저장** 또는 **복원 · 저장**을 누르면 해당 한 항목만 일반 저장한다. 개인 초안 충돌은 그 브라우저에서 해결한다. 도우미는 미전송 초안을 읽지 않는다.
5. 새 Build에 반영되는 범위는 독립 상태 및 기존 공개 함수를 직접 연결해 추가한 버튼이다. 기본 버튼, 화면의 기본 상태, 새 함수와 동시에 생성한 버튼은 제외된다. 제거한 ID와 원래 선언은 보존된다. 복원 시 같은 키나 위치가 점유됐거나 원래 연결을 확인할 수 없으면 복원할 수 없다. 연결 묶음은 이력의 Undo를 사용한다. 제거를 되돌리려면 원래 ID로 명시적으로 복원한다.

## 공개 함수 호출 두 개를 한 함수로 조합하기

1. 허가된 게임 프로젝트에서 `workspace_list`를 읽는다. `widget.compose.site`와 최신 리비전, `widget.functions`에서 두 호출에 선택한 공개 함수의 전체 ID와 서명을 그대로 사용한다. 팩 함수에는 목록의 `packVersion`도 필요하다.
2. `workspace_stage_function`에서 `expression` 대신 `calls`를 보낸다. 두 번째 항목의 `input`은 첫 번째 반환값을 받을 인수 이름이다. `type`은 마지막 반환 타입이다. 아래 예시는 합성 시험의 값으로, 실제 요청에는 현재 연결의 scopeId와 projectId를 추가한다.

```json
{
  "revision": 1, "site": "Blank.Panel::Widget__Board", "name": "Combine", "type": "int",
  "calls": [
    {"id":"Blank.Panel::Boost","signature":"(int amount) -> int"},
    {"id":"Test.Numeric::Boost","signature":"(int n, int delta) -> int","packVersion":"1","input":"n"}
  ]
}
```

3. 합성 함수의 외부 인수는 첫 함수의 모든 인수 a0, a1 … 다음으로, 반환값을 받는 자리를 제외한 두 번째 함수의 인수 b0, b1 … 순이다. 실제 인수와 서명은 승인 후 목록에서 다시 읽는다. 총 1~4개이며 int, bool, string 값만 지원한다. 명시한 인수와 반환 타입은 같아야 한다. 확정된 하위 조합도 호출할 수 있다. 별칭·형변환·재귀 호출·ref/out·비동기 결과는 받지 않는다.
4. 검토 후 승인하면 프로젝트에 기존 Blueprint 형식의 공개 함수와 공통 구현, 진입점 가져오기가 만들어진다. Home에서 해당 구현의 두 호출 및 결과 셀을 열 수 있다. 결과 셀은 두 번째 호출의 반환값을 value로 받으며 최초 본문은 `return value;`다. 본문은 일반 Save로 편집한다. 두 호출의 순서는 고정되며 호환되는 입력 연결은 변경할 수 있다.
5. 기존 버튼의 Action에 이 함수를 지정하는 별도 `workspace_stage` 묶음을 제안하거나 기존 버튼 추가 도구를 사용한다. 입력 상태와 고정값, 결과 상태, 활성 조건은 기존 계약을 따른다. 승인된 상태에서 Build·Play를 요청한다. 함수 생성만으로 버튼이 바뀌거나 실행되지 않는다.
6. 비활성 입력은 호출하지 않는다. 정상 입력에서 두 호출과 결과 셀이 성공해야 대상 상태가 바뀐다. 예외가 발생하면 실행이 종료될 수 있다. 앞서 발생한 외부 효과를 원상복구하거나 실패한 호출을 재시도하지 않는다.

### 공개 ID를 유지하는 호출 변경

1. `workspace_list.widget.compositions`에서 수정할 대상의 전체 `id`, 본문 `body`, 서명, 리비전, 현재 호출 두 개와 `uses`를 읽는다. 사용처는 현재 게임에 연결된 확정 화면 ID와 버튼 ID다. 개인 도구와 채팅의 등록 내역, 다른 참가자의 초안, 임의 C# 코드의 간접 호출을 열거하지 않는다. `cells`의 first와 second는 이 본문 안에서만 유효한 셀 ID다. 핀 값의 input은 공개 인수, node는 앞선 호출의 반환을 가리킨다.
2. `widget.functions`에서 다른 기존 선언을 선택한다. 합성 함수의 전체 ID를 `function`에, 로컬 이름을 `name`에 넣는다. `signature`는 원래 합성 함수의 서명이다. 새로운 두 호출의 ID·서명·해당 팩 버전과 두 번째 함수에서 첫 반환을 받을 입력 이름을 명시한다. 첫 호출 인수와 두 번째의 나머지 인수가 기존 공개 인수 순서와 타입에 맞아야 한다. 각 호출의 입력 개수·타입 순서·전달 방식·반환 타입도 유지한다. 현재 승인 범위의 `scopeId`와 `projectId`를 함께 보내며 예시의 ID와 리비전은 실제 조회 결과로 바꾼다.

```json
{
  "revision": 11, "site": "Blank.Panel::Widget__Board",
  "name": "Combine", "function": "Blank.Panel::Combine",
  "signature": "(int a0, int b0) -> int", "type": "int",
  "calls": [
    {"id":"Blank.Panel::Triple","signature":"(int n) -> int"},
    {"id":"Test.Numeric::Boost","signature":"(int n, int delta) -> int","packVersion":"1","input":"n"}
  ]
}
```

3. `workspace_stage_function`으로 제안한다. 사용자가 승인하기 전에 리비전이 바뀌었다면 다시 조회한다. Home 수직 셀의 **함수 조합 편집**에서 사용자도 직접 대상과 핀을 선택해 저장할 수 있다. **직전 연결 묶음 Undo**는 현재 선언에서 검증되는 직전의 연결만 함께 되돌린다. 호출자, 결과 셀 C# 및 외부 함수 본문은 수정하지 않는다.
4. 변경된 함수는 다른 결과나 외부 효과를 낼 수 있다. 요청별 실행 승인과 결과 공유가 허용된 경우에만 현재 리비전의 변경 제안 승인 및 명시 Build 후 해당 작업의 `actionOptions`를 확인한다. 이 합성 호출의 개인 Action은 기존 독립 Blueprint 실행기가 허용하는 Linux 호스트의 linux·portable 대상과 int·bool 값에 한해 이 세션에서 사용한다. 장기 보관은 지원하지 않는다. 다른 리비전이 확정되면 이전 실행 권한을 재사용할 수 없다.

### 두 선행 호출의 반환값 합류

1. `workspace_list.widget.compose.join`에서 순서와 규칙을 확인한다. `widget.functions`에 노출된 공개 함수를 각 호출 위치에 지정한다. 팩 후보는 현재 승인된 팩 버전도 포함한다. 이름이 같아도 전체 ID로 구분한다.
2. `workspace_stage_function`에 현재 scopeId·projectId·revision·site·name·type과 세 개의 `calls`를 보낸다. 아래는 형식 예시다. 각 ID·서명·버전은 실제 조회값으로 바꾼다. 세 번째 반환 타입이 type이다.

```json
[
  {"id":"Example.A::Read","signature":"(int n) -> int","packVersion":"1"},
  {"id":"Example.B::Read","signature":"(int n) -> int","packVersion":"1"},
  {"id":"Project::Merge","signature":"(int left, int right, int echo) -> int","arguments":{
    "left":{"node":"first"},"right":{"node":"second"},"echo":{"node":"second"}
  }}
]
```

3. 이 본문의 `first`와 `second`는 차례로 한 번씩 실행한다. 두 호출은 각자의 공개 입력 a0, a1, … 및 b0, b1, … 을 선언 순서로 받는다. 두 호출의 입력을 합쳐 1~4개까지 지원한다. `join`의 2~4개 입력은 모두 정확한 타입의 선행 반환값에 연결하고 두 반환을 모두 사용한다. 같은 반환을 두 입력에 연결하면 저장된 셀 값을 재사용한다. 분기 안의 값, 다른 문서, 후속 셀, 자기 참조와 임의 본문은 받지 않는다.
4. 승인 후 `widget.compositions`에서 셀 ID·출력 타입·핀과 직접 사용하는 버튼을 재조회한다. 변경할 때는 기존 function과 signature를 포함한다. 호출 수와 각 호출의 입출력 타입은 유지한다. Home의 **함수 조합 편집**에서도 같은 선택과 연결 저장·직전 연결 묶음 Undo가 가능하다. 실행 중 예외가 발생하면 앞서 수행한 코드의 부작용은 남을 수 있다.

### 조건에 따라 한 함수만 호출하고 결과를 합류 입력으로 전달하기

1. `workspace_list.widget.compose.branch`와 `widget.functions`를 확인한다. 현재 프로젝트의 공개 함수와 사용 승인된 팩에서 네 호출 위치에 사용할 함수를 고른다. `workspace_stage_function`의 `calls`에 조건, 참, 거짓, 합류 순으로 넣는다. 각 ID, 서명, 팩 버전은 조회값과 일치해야 한다. 아래 예시의 반환 타입은 int다.

```json
[
  {"id":"Project::Test","signature":"(bool flag) -> bool"},
  {"id":"Project::Increase","signature":"(int n, int delta) -> int","port":"true"},
  {"id":"Project::Decrease","signature":"(int n, int delta) -> int","port":"false"},
  {"id":"Project::Combine","signature":"(int value, int prior) -> int","arguments":{
    "value":{"local":"selected"},"prior":{"input":"a0"}
  }}
]
```

2. 조건은 bool을 반환한다. 두 경로의 함수는 입력 타입 순서와 반환 타입이 같아야 한다. 새 함수는 양쪽에서 공유하는 입력 a0, a1, …과 조건 입력 g0, g1, …을 이 순서로 받는다. 총 1~4개다. 예시에서는 a0과 a1을 선택한 함수에 넘기고 g0을 조건에 넘긴다.
3. 합류 호출의 1~4개 입력은 실행된 쪽의 결과 `selected` 또는 타입이 같은 공개 입력에 연결한다. 적어도 한 곳은 분기 결과를 사용한다. 참·거짓 각각의 대입 셀이 합류보다 먼저 실행된다. 분기 내부 셀의 반환을 합류에서 직접 참조하거나 미실행 값을 추정하지 않는다.
4. 승인 후 `widget.compositions`의 `branch.edges`, `branch.stores`, `branch.guaranteed`와 `cells`로 실행선, 대입 위치, 합류에서 보장된 값 및 현재 입력을 확인한다. 편집할 때 기존 function과 signature 및 최신 revision을 보낸다. 사용자는 수직 Blueprint의 **함수 조합 편집**에서 같은 연결을 변경하거나 직전 연결을 묶음 Undo할 수 있다. 자동 재시도나 이전 호출의 부작용 복원은 제공하지 않는다.

### 조건 분기마다 다른 인수 지정

새 조합에 선행 호출이 필요하면 `widget.compose.branch.pinOrder` 순으로 다섯 호출 위치에 공개 함수를 지정한다. 실행 순서는 선행 호출 → 조건 → 참 또는 거짓 중 하나 → 선택 결과 대입 → 합류다. 선행 호출을 생략한 네 함수 조합에서도 양쪽 경로에 서로 다른 값을 지정할 수 있다.

- `workspace_list`의 `widget.compositions[].cells[].pins`에서 현재 연결을 읽는다. `branch.bindable`은 셀과 인수별로 이번에 고를 수 있는 함수 입력, 선행 셀, 고정값 허용 여부를 제공한다.
- 양쪽 경로에 모두 `arguments`를 쓰고 각 인수 이름에 원본 하나를 지정한다. 예를 들어 참 경로에는 `{"n":{"node":"before"},"delta":{"constant":3}}`을, 거짓 경로에는 `{"n":{"input":"a0"},"delta":{"constant":2}}`를 쓸 수 있다. 두 경로의 입력 타입 순서와 반환 타입은 계속 일치해야 한다.
- 선행 호출도 `arguments`가 필요하다. 현재 함수 입력 또는 같은 타입의 고정값만 받는다. 선행 결과는 적어도 한 분기에서 사용해야 한다. 고정값은 int32, bool, 제어 문자와 줄바꿈이 없는 UTF-16 32단위 이하 문자열만 허용한다. 이름 추론과 암묵적 변환은 없다.
- 기존 조합을 수정할 때 선행 호출의 유무와 공개 서명은 유지한다. 다른 분기나 자신의 결과를 직접 참조할 수 없다. 합류에서는 기존과 같이 `selected`와 공개 입력을 사용한다. 도우미 제안은 승인 후 반영되고 사용자는 수직 Blueprint에서 직접 Save 또는 직전 연결 묶음 Undo를 선택한다.

### 저장한 공개 함수 조합을 상위 함수에서 호출하기

1. `workspace_list`에서 이 프로젝트의 `widget.functions`를 확인한다. `calls`가 있는 확정 함수도 다른 함수의 호출 셀에서 사용할 수 있다. `dependencies`는 그 함수가 직접 또는 간접 호출하는 공개 함수 ID 목록이다. 실행 순서는 각 조합의 `cells`와 분기 실행선에서 확인한다. `widget.compositions[].callers`에는 직접 호출하는 상위 함수와 셀 ID가, `uses`에는 직접 연결된 화면과 버튼 ID가 나온다.
2. `workspace_stage_function`을 사용할 때 일반 호출과 똑같이 하위 함수의 정확한 id와 signature를 지정한다. 팩의 함수는 packVersion도 맞아야 한다. 하위 구현이나 하위 함수의 calls 목록을 복사하지 않는다. 현재 함수와 그 함수를 의존성에 포함한 후보는 연결할 수 없다. 예를 들어 Scale이 Level에서 호출된다면 Scale의 호출 대상으로 Level을 선택할 수 없다.
3. 입력은 각 호출 경계에서 다시 검사한다. 단일 호출의 반환값을 여러 곳에서 사용하려면 그 셀의 출력을 연결한다. 같은 하위 함수를 여러 셀에 지정하면 해당 셀까지 실행이 도달할 때마다 각각 호출한다. 하위 조합의 내부 셀, 지역 변수, 실행이 보장되지 않은 분기 결과에 직접 접근할 수 없다.
4. Home 수직 Blueprint의 **함수 조합 편집**에서 상위 호출 위치를 확인하고 호환되는 프로젝트 조합을 선택한다. 편집한 조합의 연결 저장과 직전 연결 묶음 Undo는 하위 함수의 본문을 바꾸지 않는다. 도우미의 제안은 사용자 승인 후 반영된다. 변경 후 기존 개인 Action 실행 승인은 재사용하지 않는다.

### 한 본문에서 같은 함수 여러 번 호출하기

`workspace_list`의 `widget.compose.cellOrder`에서 조합 형태에 맞는 셀 순서를 확인한다. 기존 함수는 `widget.compositions[].cellOrder`와 `cells[].pins`도 확인한다. 같은 함수 ID를 두 번 이상 쓸 때는 `workspace_stage_function`의 **모든** 호출에 정확한 `cell`을 넣는다. 예전처럼 이 필드를 전부 생략할 경우 각 함수 ID가 달라야 한다.

아래는 합성 프로젝트에서 같은 함수에 각각 a0과 b0을 넘기고 두 반환을 합류시키는 `calls` 예다. 실제 목록에서 전체 ID, 서명, 팩 버전을 확인한 뒤 사용한다.

```json
[
  {"cell":"first","id":"Blank.Panel::Twice","signature":"(int a0) -> int"},
  {"cell":"second","id":"Blank.Panel::Twice","signature":"(int a0) -> int"},
  {"cell":"join","id":"Test.Numeric::Merge","signature":"(int left, int right, int echo) -> int","packVersion":"1",
   "arguments":{"left":{"node":"first"},"right":{"node":"first"},"echo":{"node":"second"}}}
]
```

첫 셀의 결과를 left와 right가 공유한다. 두 번째 셀은 같은 함수의 별도 호출이며 echo에만 결과를 전달한다. Home에서 **함수 조합 편집**을 열면 각 호출과 반환 선택지에 셀 ID가 표시된다. 분기에서는 선택된 쪽만 호출되며 실행되지 않은 셀의 값을 사용할 수 없다. 셀 ID의 범위는 현재 본문이다. 도우미 변경은 승인을 거치며, 사용자 연결 저장과 직전 연결 묶음 Undo는 다른 셀의 본문이나 함수 선언을 복제하지 않는다.

### 공개 입력을 따로 정하는 순차 함수

게임 화면의 새 순차 함수에서 공개 입력을 1~4개 선언하고 호출을 실행 순서대로 2~8개 놓을 수 있다. 수직 문서의 호출·입력 편집에서 기존 셀의 대상과 입력을 고치거나 셀을 삽입·이동·제거한다. 공개 서명은 최초 저장 후 유지한다. 확정 전에는 편집창에서 취소할 수 있다. 기존 함수의 연결 저장과 직전 연결 묶음 Undo는 각각 명시적으로 실행한다.

도우미는 `workspace_list`에서 현재 프로젝트의 `widget.compose.linear`와 `functions`를 읽고 `workspace_stage_function`으로 승인 요청한다. 기존 조합은 `compositions`의 안정 ID, 서명, revision 및 호출자도 확인한다. 처음 선언할 때와 수정할 때 모두 전체 순서를 보낸다.

- 첫 호출에만 `"parameters":[{"name":"score","type":"int"}]`처럼 공개 입력을 넣는다. 이름은 소문자로 시작하는 중복 없는 영숫자·밑줄 32자 이내로 정한다. 예약어와 calls는 사용할 수 없다.
- 각 호출의 `cell`은 step_ 뒤에 영문 소문자·숫자·밑줄 1~24자를 붙인다. 문서 안에서 각 호출을 구별하고, 순서를 바꿀 때도 실제 셀의 ID를 유지한다. 함수의 id, signature, 팩 함수의 packVersion은 목록과 일치해야 한다.
- arguments에서 각 핀에 공개 입력 `{"input":"score"}`, 고정값 `{"constant":0}` 또는 먼저 실행한 셀의 반환 `{"node":"step_base"}` 중 하나를 지정한다. 타입은 int, bool, string의 정확한 일치가 필요하다. 고정값은 32비트 부호 있는 정수, 불리언 또는 한 줄 문자열 32 UTF-16 단위 이내다.
- 마지막 셀의 반환은 기존 결과 셀로 들어간다. 각 중간 결과는 적어도 한 번 사용한다. 여러 곳에서 읽어도 셀마다 한 번만 호출한다. 조건부 분기 내부·미래 셀·다른 함수 내부의 값은 지정할 수 없다. 기존 분기 형태에서는 완성된 순차 함수를 한 호출로 선택할 수 있다. 호출 실패 시 앞서 수행한 외부 효과의 복원은 보장하지 않는다.

### Widget 버튼에서 한 번의 호출로 여러 상태 쓰기

프로젝트에 승인된 팩의 명명된 `out` 함수는 `workspace_list`의 `widget.outputFunctions`에서 찾는다. 기존 단일 결과 함수 목록은 `widget.functions`다. 표시 이름으로 찾은 후보의 ID, 현재 서명과 팩 버전, 입력과 출력의 이름 및 타입을 다시 확인한다. 버튼의 Action 변경에는 기존 `$ref`, `packVersion`, `signature`, `arguments`, `result`와 함께 `outputs`를 지정한다.

- 입력은 `inputs` 순서대로 기존 상태의 `source` 또는 고정값 `literal`을 지정한다. 반환값은 `result`에 쓴다.
- 각 out에는 선언의 출력 순서대로 `{"name":"출력명","state":"상태의 전체 ID"}`를 하나씩 지정한다. 모두 기존의 서로 다른 같은 타입 상태여야 한다. 입력으로 읽은 상태에 결과를 쓸 수 있다.
- 현재 프로젝트의 모든 대상에 연결되는 동기 공개 함수 중 정수·참거짓·문자열 반환 및 입력과 out 합계 4개 이하만 지원한다. ref나 void, 임의 코드, 프로젝트 조합 함수의 서명 변경은 지원하지 않는다.
- 현재 revision 및 버튼 version으로 변경을 제안한다. 사용자가 승인해야 확정된다. Home에서는 버튼의 함수 연결을 열어 출력별 상태를 바꾸고 초안 적용 후 배치 변경 저장으로 확정한다.
- 활성 조건은 호출 전, 전환 조건은 모든 결과 기록 후 검사한다. 호출 도중 예외가 나면 이 연결의 상태 대입에 도달하지 않는다. 함수 내부에서 이미 발생한 부작용은 되돌리지 않는다.

### 프로젝트 순차 합성 함수에서 명명된 출력 만들기

`workspace_list`의 `widget.compose.linear`와 호출할 함수들의 ID·서명·팩 버전을 확인한다. `workspace_stage_function`으로 2~8개 호출을 제안할 때 첫 셀의 `parameters` 옆에만 `exports`를 넣을 수 있다. 예를 들어 `"exports":[{"name":"bonus","type":"int","node":"step_sum"},{"name":"active","type":"bool","node":"step_check"}]`는 두 셀의 반환값을 각각 내보낸다. 마지막 셀의 결과는 기존 반환 경로로 전달된다.

- 공개 입력은 최소 한 개이며 입력과 출력 합계는 네 개까지다. 서로 다른 이름을 쓴다. int, bool, string 중 반환 타입이 정확히 같은 호출 셀 ID를 고른다.
- 호출 입력은 원래의 공개 입력, 고정값 또는 이미 끝난 앞 셀의 결과만 읽는다. 출력은 호출이 끝난 뒤의 값을 사용한다. 같은 셀을 여러 출력에 지정해도 해당 호출을 반복하지 않는다.
- 사용자가 승인하면 `widget.outputFunctions`에서 새 함수를 찾고 버튼에 연결할 수 있다. `widget.compositions`에서 사용처와 현재 연결을 다시 읽는다. 공개한 뒤에는 입력·출력 이름, 순서, 타입과 반환 타입을 바꿀 수 없다. 새 서명에는 새 함수 ID가 필요하다.
- 수직 함수 문서의 함수 조합 편집에서 명명된 출력의 원본 셀을 선택해 저장하거나 이전 연결로 되돌린다. 이 동작은 연결 묶음에 적용한다. 최초 선언 삭제를 지원하지 않는다. 일반 단일 결과 호출이나 개인 도구의 입력으로 out을 취급하지 않는다.

### 첫 Widget에 필요한 버튼 수
빈 프로젝트의 workspace_list에서 blankPanel.widgetButtonCounts와 editableDocument를 확인한다. 편집 가능한 첫 화면은 버튼 한 개 또는 두 개로 시작한다. 기존 고정 화면 workspace_stage_panel은 두 개를 요구한다. 한 개로 시작한 화면에는 별도의 승인 후 widget.createState와 screens의 addButton으로 상태와 동작을 추가한다. outputFunctions의 서명, 팩 버전과 출력 순서를 유지하며 반환값과 각 명명 출력은 타입이 맞는 서로 다른 상태에 연결한다. addScreen이 제공된 경우에만 추가 화면을 제안한다.

### 추가 화면에서 확정 상태와 팩 함수 사용

- workspace_list의 widget.addScreen이 있으면 root, revision, 새 화면 id, title, initial과 버튼 1~2개를 workspace_stage_screen으로 제안한다. 프로젝트당 최초 화면 포함 최대 8개다. 버튼의 안정 ID와 키는 같은 화면에서만 중복될 수 없다. 키 목록은 첫 화면에서 사용한 키와 무관하다.
- 각 버튼에는 id, label, key와 함께 function 또는 binding 중 하나만 지정한다. function은 기존 단항 정수 함수 목록, binding은 workspace_stage_button과 같은 확정 Action이다. 함수 ID, 서명, 외부 팩 버전, 선언 순서의 인수, 반환 대상과 명명된 출력 전부를 맞춘다. 서로 다른 결과를 같은 상태에 쓰지 않는다.
- 신규 화면의 첫 버튼은 이미 확정된 상태와 전환 대상만 지정할 수 있다. 신규 화면 소유 값이나 복귀 경로는 화면 승인 뒤 다시 조회해 연결한다. 이후 addButton이 제공하는 빈 위치와 키를 쓴다. 이전 단항 함수 기록은 그대로 읽는다. 확장된 기록을 구버전 편집기로 여는 것은 지원하지 않는다.
- Home 소유자는 탐색에서 버튼 이름·키·인자를 검색해 객체의 호출 셀을 연다. 입력 또는 결과를 눌러 변경하고 초안에 적용한 뒤 저장한다. 여러 연결이나 전환은 객체 창의 **⋯ → 동작 편집…**에서 변경한다. 표시명이 같아도 화면과 버튼 ID를 그대로 유지한다.

### 호출 없는 이동과 화면별 상태 표시

- workspace_list에서 widget.screens와 states를 다시 읽는다. 이동 전용 버튼의 binding은 `{"$ref":"대상 화면 전체 ID","navigate":true}`다. 서로 다른 확정 화면만 지정한다. 인수, 출력, 함수 호출과 혼합할 수 없다. 기존 조건부 함수 전환은 그대로 둔다.
- 화면마다 labels와 displayVersion을 읽고 workspace_stage의 changes에 id로 화면 ID, field로 StatusLabels, version으로 displayVersion, value로 표시 행 전체의 JSON **문자열**을 보낸다. 최신 revision을 명시하고 검토·승인을 받는다. 추가할 때 기존 행도 보존한다. 빈 배열은 기본 제목 표시로 돌아간다.
- 각 행은 화면 안에서 고유한 id, 정확한 state ID, type(int, bool, string), x, y, width, format을 갖는다. 480×300 기준, 높이 24, Y 5~276, 최소 폭 64, 화면당 6개까지다. 버튼 행과 표시끼리 겹치지 않게 배치한다. format은 32자 이내에 {value} 한 번을 포함한다. 수식이나 임의 서식 코드를 평가하지 않는다. 이전 화면은 빈 배열 버전 0에서 시작한다. 표시가 참조하는 상태를 먼저 삭제할 수 없다.


### 프로젝트 작업 인계

주 도우미의 모델 한도나 연결 종료가 확인되면 소유자가 해당 채널을 닫고 Helper의 ‘현재 감독 연결 종료 확인’을 누른다. 응답 지연만으로 인수하지 않는다. 이미 등록된 같은 프로젝트의 후임을 선택하고 제안 가능한 새 채널을 연결한다.

- 연결된 후임은 workspace_helper의 claim으로 인계를 요청한다. 소유자가 인계 버튼을 눌러야 감독 세대가 바뀐다. 이후에도 새 실행 및 프로젝트 변경은 각각 명시적인 승인 대상이다.
- worklog는 원 도우미 또는 인수한 담당자에게 상태, 담당 이력과 채택 기록만 준다. verified는 Worker 검증을 뜻한다. adoption은 실제 프로젝트에 채택된 리비전과 필드 수이며 일부만 채택되었을 수도 있다. 이전 검증은 현재 값과의 일치를 보증하지 않는다.
- request-work와 task로 남은 과제 한 건을 소유자에게 표시한다. ready만 시작한다. running은 기존 실행을 계속하고 awaiting-verification은 결과를 검토한다. 실행이 중단되어 결과가 불명확하면 자동으로 재시도하지 않는다.
- 후임 채널을 닫고 원 도우미를 다시 연결하면 진행 내역을 읽을 수 있다. 감독을 반환할 때는 채널을 닫은 뒤 ‘기존 주 도우미에게 감독 반환’을 누른다. 대화, 비공개 메모, 인증 자료 및 기존 승인 내역을 이전하지 않는다.

### 현재 객체에 맞는 개인 도구 찾기

1. 기존 `workspace_list(objectName)` 또는 `workspace_inspect`에서 사용자가 선택한 정확한 객체를 확인한다. 동명 후보는 소속과 스키마를 확인한 뒤 선택한다.
2. Action을 허용한 연결에서는 `workspace_changes`에 scopeId, projectId와 `example` 객체를 보낸다. 선택적으로 query에 팩·함수·공급자·입출력·창 제목의 일부를 넣고 target으로 대상을 좁힌다. 응답에 다음 startAt이 있으면 같은 조건에서 이어서 조회한다. 변경이 있었으면 첫 페이지부터 다시 확인한다.
3. 이미 있으면 actionId와 views를 먼저 사용한다. templates는 원본 창의 필드가 다른 객체로 자동 이전된다는 뜻이 아니다. `workspace_changes(actionId, example)`로 현재 필드와 포트 타입을 읽고 필요한 연결만 명시해 adaptView를 미리 확인한다. 새 창은 registerView를 사용한다. fieldsTruncated이면 모든 필드에 관한 결론을 내릴 수 없다.
4. 등록 전이면 선택한 registration 한 건을 `workspace_stage`의 action으로 그대로 보낸다. 이 목록은 현재 빌드에 대응하는 본인 작업과 소유자가 직접 지정한 공개 계약에 한한다. 팩 사용 요청과 별도 Action 실행 승인은 기존 경로를 따른다. 임의의 팩을 자동 선택하거나 다른 클라이언트의 창·대화·초안·입력을 읽지 않는다.

## 객체에서 모듈 규격과 구현 찾기

1. `workspace_list(objectName)`에서 대상 객체와 소속 팩을 구별한다. `workspace_inspect(id)`의 `methodScope.methodSearch`가 있으면 같은 객체에 `methodSearch`를 추가해 조회한다. 예를 들어 `linux=linux`는 Linux 전용 구현, `windows=common`은 Windows에서 공통 구현을 사용하는 후보를 찾는다. 여러 단어는 모두 일치해야 한다. `*`는 첫 페이지를 반환한다. 다음 페이지에는 동일한 검색어와 `methodOffset=next`, `methodRevision=revision`을 보낸다.
2. `module`은 연결할 규격, `origin`은 해당 기능을 선언한 모듈, `function`과 `signature`는 공개 입출력, `provider`와 `targets`는 구현 및 타깃별 본문 선택이다. `effective`는 해당 모듈에서 실제 선택되는 구현을 가리킨다. `attached`가 거짓이면 아직 그 모듈을 사용하지 않는다. 타깃의 본문 선택만으로 실행 환경의 최종 빌드 가능 여부를 확정하지 않는다.
3. 쓰기 가능한 도우미는 선택한 항목의 `command`에 현재 scopeId와 projectId를 더해 `workspace_stage_method`로 제안한다. `attach`는 모듈 전체를 연결하므로 다른 요구 기능도 확인한다. 채택 후 다시 조회해 필요한 경우 `override`로 해당 객체의 구현을 선택하고 `inherit`로 기본 구현을 복구한다. 명령이 없는 후보에 임의로 명령을 만들지 않는다. 확정 후 `methodScope.bindings`에서 해당 객체의 실제 호출과 연결 가능한 소비자를 확인한다.
4. 소유자는 일반 객체 창의 **호환 기능 찾기 · 호출 범위와 사용처**에서 **호환 기능 찾기**를 누른다. 후보를 고르면 기존 연결 필드에 개인 편집값만 들어간다. 그 필드에서 저장한다. 구현 또는 기본 연결을 변경한 뒤에는 호출 범위를 닫았다가 다시 열어 확인한다.

### 수신자에서 독립 공개 함수를 참조하기

모듈이 연결된 객체에 `workspace_inspect`의 `methodSearch`와 현재 `methodRevision`을 보낸다. 원하는 슬롯과 함수의 두 이름으로 좁힌다. 결과의 `function`은 요구 슬롯, `provider`는 공개 함수 선언, `publicBody`는 그 함수 본문이다. 기존 슬롯 전용 구현은 publicBody가 없다. 선언과 본문 ID를 바꿔 보내지 않는다.

`signature`와 `publicSignature`의 매개변수는 순서, 타입, 전달 방식, 반환 타입으로 대응한다. 이름은 달라도 된다. `targets`에서 각 타깃이 공통 본문을 쓰는지 확인한다. 같은 형식의 슬롯이 여러 개이면 수신자와 기능 ID를 확인하고 선택한 한 행의 command만 workspace_stage_method로 제안한다. 채택 후 공개 함수를 다시 조회하면 methodScope.publicUses에 실제 수신자와 슬롯이 나온다. 다른 슬롯 사용은 그대로 유지된다. 본문을 수정하면 이 선언을 사용하는 모든 슬롯에 영향을 준다.

직접 등록한 미연결 C# 공통 함수와 해당 함수의 타깃별 구현을 사용한다. 다른 함수를 import하는 구현, 참조 공급자, 비동기·실행 분기 계약은 지원하지 않는다. 서명을 변경하려면 연결을 먼저 해제한다. 모듈 기본값이나 팩을 변경하지 않는다. 실행 권한은 별도다.

### 팩 함수와 합성 함수를 수신자에 연결하기

- `workspace_list`의 `methodAuthoring.frameRequirements`는 프로젝트에서 이미 허용한 프레임 팩 함수, 기본 구현과 지원 타깃을 보여 준다. 프레임 요구를 새 모듈에 넣을 때 `workspace_stage_method`의 module 작업으로 projectPack과 실제 function, provider 쌍을 사용한다. 객체에 모듈을 연결한 뒤 그 객체에서 요구 기능과 공급 함수 이름을 함께 검색한다.
- `workspace_inspect`의 methodSearch 결과에서 모듈, 기능, 공개 함수, 서명, 버전, 타깃, execution과 cancellation을 확인한다. 선택한 행의 command로 연결을 제안한다. 명시적 수신자와 공급 함수는 별개의 선언이다. 이미 존재하는 본문을 복제할 필요가 없다.
- 수직 실행선의 프레임 호출에는 요구 함수와 정확한 frameContract, widget.receiverScopes에서 고른 해당 함수의 receiverScope를 쓴다. 기본 구현 ID는 요구 계약의 일부다. 현재 객체가 실제로 사용하는 구현은 methodScope.bindings에서 확인한다. 같은 본문의 같은 기능 호출은 하나의 수신자에 일치시킨다.
- 기본 구현 복귀는 연결 해제와 다르다. 호출은 유지되고 해당 수신자의 재정의만 사라진다. 저장 후 확인된 리비전으로 Build한다. 쓰기와 실행의 승인 범위는 독립적이다.

### 확정 필드와 프로젝트 리비전

- workspace_read 또는 workspace_inspect로 실제 객체와 필드, 타입, version, proposalKind를 확인한다. 일반 변경은 proposalKind가 scalar인 필드의 id, field, version과 타입이 맞는 JSON value를 workspace_stage의 changes에 넣는다.
- 값 변경에 revision을 함께 보내면 제안 접수 시점의 프로젝트 리비전까지 검사한다. 생략해도 각 필드의 version은 필수다. 검토 중 다른 필드만 확정된 경우 선택한 필드의 현재 권한, 버전, 기존 값, 새 값과 의존성을 다시 확인한다.
- Widget 상태는 workspace_list의 widget.states에서 고른 id의 Initial 필드다. 해당 객체의 Initial이 scalar인지 확인하고 그 상태의 version을 사용한다. Action, KeyCode, StatusLabels에 대한 화면 연결 변경은 revision이 필요한 별도 제안이다. 읽기 전용 연결에서는 제안할 수 없다. 실행은 별도의 승인 대상이다.

### 채팅과 객체 편집창에서 결과를 함께 보기

workspace_changes로 Action의 spec과 현재 연결을 확인한다. 여러 출력이 있으면 resultSource에 주 결과를 지정한다. requestChat, setChat, registerView의 선택 인수 readouts는 나머지 포트를 표시하는 순서다.

```json
{"resultSource":"active","readouts":[{"source":"bonus","label":"가산"},{"source":"$return","label":"합계"}]}
```

source는 공개된 명명 출력과 대소문자까지 맞추거나 기본 반환의 $return을 사용한다. 각 포트는 주 결과를 포함해 한 번만 고른다. 추가 표시가 없으면 readouts를 생략한다. 타입은 현재 선언에서 결정된다. 실행 승인 후 채팅의 workspace_changes 응답에서 chat.snapshot.invocation.value와 readouts를 읽을 수 있다. 객체 편집창에서는 주 결과만 output 속성의 개인 초안으로 적용할 수 있다. 추가 표시는 같은 호출의 결과이므로 함수를 다시 실행하지 않는다. 패널 제거 또는 권한 종료 후에는 새 연결이 필요하다.

### 개인 도구의 대화 표시만 저장하기

1. 소유자가 구성 변경을 허용한 연결에서 도우미가 workspace_changes로 현재 chat.binding, version과 공개 출력 목록을 읽는다. setChat으로 입력 컨트롤과 선택한 주 결과, 추가 표시 목록을 지정한다.
2. Home의 **개인 도구 보관함**에서 이전 선언을 선택하고 **대화 도구만 갱신**으로 확인한다. 기존 객체 창은 다시 선택할 필요가 없다. 창 자체도 바꾸려면 함께 보관할 창을 선택해 전체 교체한다.
3. 다음 세션에는 다시 권한을 받고 현재 리비전을 Build한다. 새 연결 코드로 선언을 연결한다. 결과와 입력값은 다시 제공한다. 기본 연결에서는 chat.fixedPanel이 참이므로 MCP는 이 채팅 패널의 구성을 바꾸거나 제거할 수 없다. 도우미에게 그 편집도 맡길 때만 연결 전에 구성 변경과 제거 허용을 선택한다. 실행 승인은 별도다.

### 같은 개인 편집창의 연결 바꾸기

- Home에서 객체의 창 메뉴 → 개인 편집창 → 입출력 연결 편집으로 들어간다. 적용할 공개 출력과 같은 타입의 대상 속성을 고른다. 다른 출력은 표시 전용으로 두고 이름을 편집할 수 있다. 이 창의 연결 변경을 누른 뒤 해당 창을 다시 연다. 다른 창의 입력과 개인 초안에는 적용하지 않는다. 이 변경은 같은 스키마에서 공유하는 현재 세션의 창 정의에 적용된다. 보관본을 바꾸려면 개인 도구 보관함에서 갱신할 창과 기존 도구를 명시적으로 선택한다.
- 도우미는 workspace_changes(actionId, example)에서 허용된 직접 속성과 공개 포트를 확인한다. 현재 viewId의 workspace_stage(action.operation = rebindView)에 links와 선택 사항인 readouts를 함께 보낸다. links에는 변경된 입력 또는 $result와 새 대상 field만 넣는다. 주 출력을 바꿀 때는 $result에 source도 지정한다. 현재 표시 중인 출력을 주 출력으로 승격할 때는 해당 포트를 표시 목록에서 빼고, 유지할 다른 표시와 그 이름을 순서대로 readouts에 적는다.
- readouts를 생략하면 기존 표시 목록을 유지하고 빈 배열을 지정하면 추가 표시를 해제한다. 표시만 바꿀 때는 links에 빈 배열을 넣는다. 변경 사항이 하나도 없거나 대상 형식이 맞지 않으면 거부한다. also의 다른 창에도 같은 규칙이 적용된다. workspace_changes(actionId, preview)에 동일한 action을 보내면 교체 전후 내용을 확인할 수 있다.
- 현재 핸들로만 바꿀 수 있다. 바꾼 뒤에는 새 핸들을 사용한다. 창 정의 변경은 실행 요청을 만들지 않는다. 실행 승인 후 주 결과만 원래 객체의 초안에 적용할 수 있고, 사용자 Save로 확정한다.

### 입력 연결 바꾸기

- Home의 객체 창 메뉴에서 개인 편집창을 연 뒤 입출력 연결 편집을 선택한다. 직접 입력 또는 같은 형식의 확정 속성을 고른다. 결과를 미리 연결해 둔 경우 이전 호출의 연결 묶음도 선택할 수 있다. 읽기 전용 입력에 표시된 함수와 출력 이름을 확인한다. 변경 후 새 창을 연다. 실행은 별도 승인하며 주 결과를 초안에 적용한 뒤 Save로 확정한다.
- workspace_changes(actionId, example)에서 사용할 속성 형식을 확인한다. 현재 viewId와 actionId로 rebindView를 보낼 때 links 안의 입력 한 개를 {"port":"delta","field":null}처럼 지정하면 수동 입력으로 돌아간다. 입력 한 개 이상은 확정 속성에 바인딩한다. $result와 $caption은 null을 받지 않는다.
- 같은 클라이언트가 linkInputs로 만든 등록의 actionId 또는 해당 목적지 원본의 actionId를 inputActionId로 지정하면 결과 묶음을 교체하거나 해제한다. 보관함 재연결 승인은 별개다. 변경 후 비어 있는 입력에만 links를 쓸 수 있다. 결과 묶음만 변경할 때는 links에 빈 배열을 보낸다. workspace_changes의 preview로 새 입력과 표시를 먼저 확인할 수 있다.
- 같은 대상 플랫폼과 리비전에서 함께 변경할 개인 창은 기존 also에 추가한다. 어느 창에서든 이번 묶음의 개수와 제목을 확인하고 연결 되돌리기 또는 다시 실행을 선택할 수 있다. 도우미 클라이언트마다 직전 연결 변경 한 건만 기억한다. 변경과 복원 후에는 workspace_changes에서 각 등록의 새 창 핸들을 조회한다. 세션 종료 시 기록도 끝난다.

### 같은 함수에서 여러 번 받은 결과

- 도우미가 요청한 호출 번호는 해당 클라이언트의 현재 권한 범위에만 적용된다. 요청 순서대로 번호가 정해지며 취소되거나 실패한 번호는 비워 둔다. 번호만으로 실행이나 연결을 요청할 수 없다.
- 도우미는 invoke 응답의 callNumber와 requestId를 확인한다. workspace_changes로 확인한 완료 상태의 정확한 requestId를 기존 linkInputs에 전달한다. 같은 함수의 다음 호출과 별도로 연결하면 두 결과를 선택할 수 있다.
- Home의 객체 창 메뉴에서 개인 편집창을 고르고 입출력 연결 편집으로 들어간다. 이전 호출의 연결 묶음에서 호출 번호와 함수·출력 이름을 확인한다. 새 세션에서는 보관함의 새 호출 결과 찾기에서도 같은 방법으로 확인한다. 보관본에 실행값이나 실행 권한은 남지 않는다.

### 내 편집창의 연결로 객체 계산 요청하기

개인 편집창에 연결한 객체의 확정 속성을 함수 입력으로 쓸 수 있다. 예를 들어 계산 창에서 `n`은 현재 객체의 `Count`를 읽고 `delta`는 직접 입력한다. 다른 객체에 같은 계산을 적용할 때에도 사용할 객체를 매번 명시한다.

1. 실행 요청과 결과 공유를 허용한 세션에서 `workspace_changes(example)`로 현재 객체와 호환되는 내 Action과 창을 찾는다. `example`은 객체 ID다. 공개 함수의 현재 빌드가 승인되어 있어야 한다.
2. `workspace_changes(actionId, viewId, example)`에서 `source.pins`로 연결된 입력과 필드 버전을 확인한다. `manual`에는 직접 입력할 이름, 표시명, 타입과 JSON 스키마가 있다. 반환된 `action`을 복사하고 `inputs`에 직접 입력할 값만 채운다. 예를 들어 `{"delta":-1}`을 넣는다. 수동 입력이 없으면 빈 객체를 유지한다. 모든 요청에 현재 scopeId와 projectId를 포함한다.
3. `workspace_changes(actionId, preview: action)`으로 먼저 확인한다. 이 단계에서는 필드 값이 공개되지 않고 작업도 시작되지 않는다. 이어서 `workspace_stage(action)`으로 요청한다. Home 소유자는 개인 편집창 이름, 객체, 필드와 버전, 실제 인수를 확인해 거절하거나 호스트에 전달한다. 호스트가 별도로 승인해야 실행된다.
4. 같은 클라이언트의 `workspace_changes(actionId, requestId)`에서 완료된 호출의 `value`와 `outputs`를 읽는다. 편집창 화면에서 표시할 출력만 선택한 경우에도 이 요청은 일반 Action과 같이 전체 공개 출력을 공유한다. 창에서 실행한 별도 결과나 미저장 초안은 가져오지 않는다. 예를 들어 확정 Count가 2이고 화면 초안이 9라면 n에 2가 전달된다.
5. 호출 자체는 초안과 프로젝트를 변경하지 않는다. 결과를 반영하려면 지원되는 Action에서 별도로 `stageOutputs`를 제안하고 소유자가 검토한다. 직접 저장, 빌드, 실행은 Home에서 각각 선택한다.

연결을 교체하거나 창 등록을 해제하면 전달 전의 요청은 만료된다. 이미 전달해 실행 준비 중이거나 호스트 승인 대기 및 실행 중이면 먼저 해당 호출을 마쳐야 한다. 확정 리비전이나 권한이 바뀌면 이전 요청을 자동으로 되풀이하지 않는다.

## 객체에서 도우미의 편집창과 대화 도구 함께 쓰기

1. 일반 프로젝트에서 `workspace_changes(example, query, target)`으로 내 Action과 호환되는 창을 찾는다. 기존 창을 쓰거나 `workspace_changes(actionId, example)`의 입력 명세와 필드 후보로 `registerView`를 구성한다. 같은 Action에 `requestChat`으로 고정 패널을 요청하거나 소유자가 편집을 허용한 연결에 `setChat`으로 패널을 설치한다.
2. `workspace_changes(actionId)`에서 `chat.binding`, `chat.version`, `chat.menuVersion`을 읽는다. 이 세 값과 `actionId`, `viewId`, `label`에 `operation="requestMenu"`를 더해 action을 만든다. `workspace_changes(actionId, preview: action)`으로 확인한 뒤 같은 action을 `workspace_stage`에 전달한다. 모든 요청에 현재 scopeId와 projectId를 사용한다.
3. 제안은 `chat.proposedMenu`에 보인다. 소유자가 Home의 도우미 대화에서 필드 연결과 출력 대상을 확인해 승인하면 `chat.menu`가 바뀐다. 이름이나 창을 변경할 때 최신 버전을 다시 읽어 제안한다. 교체가 승인되기 전까지 기존 메뉴가 유지된다. 메뉴 해제는 대기 중인 교체 제안도 취소한다.
4. 소유자가 Finder에서 호환 객체 하나의 기능 메뉴나 우클릭 메뉴를 열고 개인 명령을 선택한다. 편집창은 확정된 속성과 직접 입력할 컨트롤을 보여 준다. **대화에서 입력 검토**를 누른 뒤 **로컬 입력 바꾸기**를 선택해야 대화 도구의 입력이 교체된다. 이전에 공유한 값은 그대로다. **입력만 공유** 또는 별도 실행 요청으로 공유한 뒤에만 `chat.snapshot`에서 새 값을 읽을 수 있다.
5. 편집창의 호출은 호스트 승인을 거친다. 결과 적용은 개인 초안까지만 바꾼다. 저장은 소유자가 따로 한다. 도우미가 직접 호출할 때는 기존 `invokeView`와 소유자 검토를 사용한다.

한 대화 연결에 활성 메뉴 하나와 교체 제안 하나를 둘 수 있다. 메뉴는 세션 전용이며 공용 팩과 개인 보관함에 기록하지 않는다. 연결된 편집창이나 대화 패널을 교체하면 이전 메뉴 승인이 사라진다. 새 창을 다시 제안해야 한다. 메뉴를 해제해도 별도로 등록된 창과 함수는 유지된다.

### 작업실에서 승인한 도구 함께 쓰기

1. 팩이나 프로젝트의 확정 함수를 빌드한 다음 이번 연결에서 직접 등록한다. `workspace_changes(example)`로 호환되는 Action과 객체를 찾는다. `workspace_changes(actionId, example)`에서 입력과 출력 후보를 읽어 `registerView`로 직접 속성을 연결한다.
2. `operation="requestWorkshop"`, `actionId`, `viewId`, `label`로 action을 만든다. `workspace_changes(actionId, preview: action)`의 declaration에서 공유할 이름과 함수, 필드 연결을 확인한다. 민감한 정보를 label에 넣지 않는다. `workspace_stage(action)`은 소유자에게 설치만 제안한다. 모든 요청에서 scopeId와 projectId를 그대로 사용한다.
3. Home의 **MCP Review → 작업실 도구**에서 소유자가 제안을 검토한다. ‘나만’이 기본값이다. 한 연결만 지정하려면 받을 도우미가 `workspace_stage(action={operation:"requestPair"})`로 얻은 pairCode를 소유자에게 전달한다. 소유자가 ‘지정한 연결 한 곳’을 선택하고 코드를 입력한다. ‘현재 허용한 모든 도우미’는 이 프로젝트의 같은 권한 범위에서 Action을 사용할 수 있는 클라이언트 전체에 적용된다.
4. 받는 도우미는 `workspace_changes(example, query, target)`의 `workshop`에서 찾는다. query와 target은 선택 사항이다. 호환되는 직접 객체 하나를 선택하고 검색 결과의 registration을 변경 없이 `workspace_stage`의 action에 넣는다. 새 actionId와 viewId는 이 연결에만 속한다. 편집은 이 사본에서 한다. `chatProposal`을 그대로 또는 수정해 따로 제안하면 자신의 대화에 설치할 수 있다. 대화 연결과 매 호출의 승인은 각각 필요하다.
5. `workspace_changes(actionId, viewId, example)`에서 얻은 invokeView 명세에는 사용자가 직접 입력할 항목만 채운다. 승인된 결과는 이 연결의 requestId로 확인한다. 소유자는 Finder에서 해당 객체의 **기능… → 작업실**로 같은 도구를 실행한다. 결과를 적용해도 소유자가 저장하기 전까지는 개인 초안이다.

공유하는 범위는 공개 함수의 전체 호출 계약과 편집창의 속성 연결이다. 직접 인자 호출도 요청할 수 있다. 기존 대화의 값·기록, 개인 창 제목·버튼명·표시 이름, 보관함과 기존 실행 승인은 전달되지 않는다. 고정 참조, 기존 결과를 입력으로 쓰는 연결, 보관함 복원본 또는 공유받은 사본을 다시 배포할 수 없다. 이 메뉴는 현재 연결의 확정 리비전에서만 동작한다. 권한 회수나 재시작 뒤에는 다시 검토한다.
