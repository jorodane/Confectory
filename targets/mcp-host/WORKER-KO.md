# 공개 계약을 사용하는 Worker 배정

1. 프로젝트 소유자가 Home의 Finder에서 기능이나 관리되는 분류·개념을 1~8개 선택한다. 도우미의 **작업 및 프로젝트 기억**에서 **Finder 선택을 추천**을 누른 다음 **추천 대신 공개 계약 추적**을 체크하고 실제 작업을 배정한다. 체크하지 않은 추천은 기존처럼 참고용이다. 편집 대상과 편집 권한은 별도로 지정한다. 작은 작업은 한 Worker로 완료할 수 있다.
2. 담당 Helper가 직접 제어하는 활성 작업만 해당 프로젝트의 개인 MCP 채널에 노출된다. 연결 승인과 요청 수신 후 기존 scopeId, projectId, turn에 workerIndex=true를 더해 workspace_changes를 호출한다. 응답 assigned에서 선택한 작업 ID를 workerTask에 넣어 별도로 조회한다. task는 기존 변경 제안 필터이며 두 옵션과 함께 쓰지 않는다.
3. notices에는 id, field, kind만 들어간다. metadata-changed는 확정 설명이 바뀌었다는 뜻이다. overlap은 같은 필드에 대한 배정이 겹쳤다는 신호이며 개인 초안 충돌이 확정됐다는 의미는 아니다. contract-changed는 공개 함수의 서명·분기 계약 또는 직접 상위 선언이 달라졌거나 확인할 수 없음을 뜻한다. target-changed는 쓰기 대상이 현재 기준과 다르다는 뜻이다. 뒤의 두 경우에는 해당 작업의 최신 상태와 기존 검토 절차를 확인한다. 자동으로 계약을 교체하거나 재실행하지 않는다.
4. Home은 기존 감독 상태 확인 시점에, Worker는 명시적 시작 때, 연결된 Helper는 조회 때 현재 상태를 확인한다. 실행 중인 제공자 호출에 메시지를 밀어 넣거나 완료 이력을 통지함으로 보관하지 않는다. 연결을 다시 열면 요청을 새로 받아야 한다. 승인, 협업 충돌 해결과 실제 확정 기록 검증은 기존 절차를 따른다.

## 대화에서 선택한 게임 버튼의 입력값 한 개를 배정하기

- 프로젝트의 개인 Helper 채널에 변경 제안 권한이 있고 기존 로컬 작업 제공자가 허용된 경우에만 workspace_stage_assignment가 나타난다. 직접 변경을 제안하는 기존 경로도 유지된다.
- 현재 요청의 scopeId, projectId, turn을 사용한다. workspace_list의 goal로 보이는 버튼을 검색하고 일치하는 대상을 고른다. 동명 후보는 screenId와 id를 구별한다. workspace_inspect에 id와 bindingRevision을 보내 **확정된** 연결과 입력 이름·타입을 확인한다. 상태에 연결된 입력은 고정값으로 바꾸지 않는다.
- 같은 요청에서 마지막으로 조회한 버튼에 workspace_stage_assignment를 보낸다. id, bindingRevision, name, literal을 지정한다. 입력은 기존 int, bool, string 고정값 중 하나다. 숫자를 문자열로 보내거나 작업자가 실행할 코드, 파일 경로, 임의의 팀이나 다른 작업을 지정할 수 없다.
- 응답의 assignment로 workspace_changes를 조회한다. offered는 소유자 배정 승인 대기, sent는 작업 전달, staged는 기존 제안 검토 경로로 전달한 상태다. discarded, stale, failed는 각각 닫힘, 만료 또는 변경, 실패다. 새 요청으로 다시 확인한다. 배정안은 요청당 하나로 제한한다.
- 소유자는 Home 대화에서 대상, 함수 서명, 전후 값을 확인하고 **배정 승인 · 변경안 작성**을 누른다. Worker 한 명이 입력 하나를 바꾼 Action 변경안 하나를 작성한다. 검증을 통과하면 **결과를 변경 제안으로 보내기**를 누른다. 이때까지 프로젝트는 바뀌지 않는다. **제안 검토 열기**에서 기존 검토와 승인을 진행한다. **배정안 닫기**는 작성된 결과의 제출도 중단하며 이미 수행한 작업 이력은 지우지 않는다.
- staged에서 받은 task로 기존 workspace_changes의 확정 리비전과 승인된 실행 결과를 확인한다. 연결 해제 후 배정은 자동으로 다시 시작하지 않는다. 수동 편집은 **탐색**에서 표시 이름을 검색하고 객체의 해당 입력을 선택한 뒤 **초안에 적용 → 저장**으로 진행한다.

## 직접 선언된 객체 속성 여러 개를 한 Worker에 배정하기

1. 개인 Helper의 변경 제안 채널에서 현재 scopeId, projectId, turn을 사용한다. workspace_list에 objectName으로 이름의 일부를 보내면 현재 읽을 수 있는 직접 객체 후보를 최대 8개 받는다. 동명 후보는 객체 ID와 스키마로 확인한다. 더 많은 후보가 있으면 이름을 좁히거나 기존 목록을 사용한다.
2. workspace_inspect(id)로 schemaId를 확인하고 proposalKind가 scalar인 필요한 필드만 workspace_read(id,field)로 조회한다. 마지막으로 확인한 객체와 같은 요청의 필드만 배정한다. 읽기 전용 연결은 기존 workspace_request_proposal로 소유자에게 변경 제안이 필요하다고 알릴 수 있다. 직접 권한을 부여하지 않는다.
3. workspace_stage_assignment에 id와 schema 및 fields 배열을 보낸다. 각 항목은 field, version, value다. 직접 선언된 int, bool, string 1~8개로 한정한다. 기존 값과 다른 값, 정확한 타입과 조회한 버전이 필요하다. 상태 참조, 함수 본문, 의존성을 가진 속성, 상속값과 다른 객체를 이 요청에 섞을 수 없다. 작업 입력은 6,144바이트 이하다.
4. 소유자가 Home 대화에서 Worker 한 명이 다룰 객체와 각 타입·변경 전후 값을 확인한다. 배정 승인 후 결과를 변경 제안으로 보내고, 함께 확정할 내용이 맞으면 검토에서 승인한다. 개별 변경을 원하면 별도 요청으로 나눈다. 같은 객체의 다른 필드를 직접 저장해도 선택한 버전이 일치하면 진행할 수 있다. 같은 필드나 계약이 바뀌었으면 다시 조회한다.
5. 묶음은 확정 이력에서 **객체 속성 함께 되돌리기**를 선택한다. 원래 작성자만 보존 기간 안에 변경한 모든 필드의 버전과 권한이 맞을 때 원래 값으로 함께 복원할 수 있다. 일반 편집은 기존 필드의 저장을 쓴다.

## 화면을 만들기 전에 공개 함수를 먼저 저작하기

1. 프로젝트 제안 권한을 받은 뒤 `workspace_list`에서 `declareFunction`과 현재 리비전을 확인한다. 직접 편집 가능한 프로젝트 진입 구현에서 도구가 안내하는 `site`를 쓴다. 이미 게임 화면이 있으면 기존 `widget.declare`와 `widget.root`를 확인한다. 안내가 없는 프로젝트에서는 임의 경로를 만들지 않는다.
2. `workspace_stage_function`에 scopeId, projectId, revision, site, name, parameters, type, expression을 전달한다. 예를 들어 이름은 `Evaluate`, 매개변수는 `[{"name":"start","type":"int"},{"name":"step","type":"int"},{"name":"forward","type":"bool"}]`, 반환 타입은 `int`, 식은 `forward ? start + step : start - step`이다. 이 경로는 정수와 불리언 입력 1~4개, 같은 지원 타입의 단일 결과 및 허용된 식만 받는다. 임의 호출, 명령문, 외부 파일은 받지 않는다.
3. Home에서 이름, 서명, 공통 구현과 가져오기를 검토하고 승인한다. 기존 진입점 본문은 유지한다. 화면·버튼·호출은 자동으로 만들지 않는다. 이 함수는 프로젝트의 공개 선언이므로 개인 정보를 식에 넣지 않는다.
4. 실행이 필요할 때만 소유자가 현재 빌드를 승인한다. Action 권한이 있으면 `workspace_changes(task)`의 `actionOptions`에서 새 함수와 공급자, 타겟을 확인해 등록하고 호출을 요청한다. 사용자 본문 저장과 Undo는 기존 편집기에서 처리한다. 구현이나 리비전이 변경되면 이전 실행 권한은 사용할 수 없다.

## 개인 도구의 승인된 출력을 객체 변경안에 연결하기

개인 도구는 소유자가 별도로 허용한 Action 연결을 사용한다. 대화 채널의 배정 권한은 이 권한을 포함하지 않는다. 승인한 빌드의 공개 함수와 서명, 팩 버전, 대상이 유효할 때만 등록한다.

- workspace_changes(actionId)의 spec으로 입력과 명명된 출력을 확인한다. registerView와 setChat은 각자 resultSource로 선택한 출력만 사용한다. 객체 창에서 적용한 값은 기존 개인 초안에 남는다.
- 화면 없는 invoke의 실행을 승인하고 workspace_changes(actionId,requestId)에서 완료를 확인한다. workspace_stage의 action에 operation=stageOutputs, actionId, requestId, id, schema, fields를 넣는다. fields 각 항목은 source, field, version이다. source에는 명세의 정확한 출력 이름이나 $return을 넣는다. 요청에 결과 값을 직접 보내지 않는다.
- 현재 클라이언트가 호출한 결과 하나로 한 번만 제안한다. 기존 도구의 부작용을 반복하지 않는다. 대기·실패·만료된 요청, 다른 채팅이나 View에서 나온 값, 대상 타입이나 버전 차이, 중복 목적지는 거부된다. 검토는 적용할 속성의 값만 다루며 호출 자체를 되돌리지 않는다.

## 공개 함수 하나로 개인 도구와 편집창 만들기

1. 소유자가 개인 Action 사용을 허가한 연결에서 자신의 확정 작업과 승인 빌드에 대해 workspace_changes(task)를 조회한다. actionOptions의 실제 owner, function, provider, target, revision으로 register한다. 외부 팩은 packVersion과 signature도 일치시킨다. 옵션이 없으면 다른 팩을 불러오거나 임의 실행하지 않는다. 소유자가 별도로 보관본을 연결했다면 새 세션의 pairCode로 해당 actionId를 찾는다.
2. workspace_changes(actionId)의 spec에서 입력과 출력 명세를 확인한다. 화면 없는 invoke에는 정확한 입력 이름과 값을 모두 준다. invocation은 별도 승인까지 대기한다. 화면이 없어도 같은 Action을 쓸 수 있다.
3. workspace_list(objectName)에서 직접 객체를 고르고 workspace_changes(actionId, example)에 해당 객체 ID를 넣는다. bindings에는 스키마, 타입별 호환 속성 ID, 각 입력의 editor와 chat 컨트롤 선언, 선택할 수 있는 결과 이름과 타입이 있다. 이 응답에는 현재 값이나 공개한 채팅 입력도 없다. 후보는 최대 128개다. more가 참이면 목록 밖의 필드는 기존 workspace_inspect와 workspace_read로 별도 확인한다.
4. registerView의 controls는 입력별 editor를 사용한다. 적어도 하나에 같은 타입의 field를 명시하고 나머지는 직접 입력으로 둘 수 있다. layout은 bindings.layouts에 있는 팩 View 배치(element-view-card, element-view-table, base-ui-grid, base-ui-stack)에서 선택한다. 이 배치 선택으로 프로젝트 선언이나 실행 권한이 생기지 않는다. 결과 하나를 resultSource로 지정하고 같은 타입의 output 필드를 고른다. 반환값은 $return이다. 문자열은 짧은 제목용 caption에만 연결한다. 개인 도구의 이 경로는 int와 bool 입력 1~8개를 지원한다.
5. 소유자가 자기 Helper에서 구성 권한을 준 뒤에만 workspace_changes(actionId)의 chat.binding과 version으로 setChat한다. 각 입력의 chat 선언을 사용하고 임의로 이름을 바꾸지 않는다. 표시 이름은 label로 바꾼다. bool은 toggle 또는 choice를 고른다. 채팅과 객체창에서 서로 다른 출력을 골라도 된다.
6. 최신 views에서 선택한 viewId를 registerView의 replaceViewId로 전달하면 같은 Action·예시 객체·스키마 범위에서 교체한다. 새 ID를 다시 읽고 창을 다시 연다. 진행 중 호출이 있으면 종료를 확인하고 재조회한다. 이전 창에서 받은 결과를 새 창에 적용하지 않는다. 대화 도구 갱신은 최신 binding과 version을 사용한다.
7. 두 화면은 세션 안에서 개별 편집한다. 영구 보관은 소유자가 개인 도구 보관함에서 객체 편집창과 함께 새 이름으로 보관하거나 기존 선언을 선택해 교체를 확인한다. 저장된 선언에는 현재 입력·실행 결과·대화·승인 권한이 포함되지 않는다. 객체 창의 적용은 개인 초안까지만 진행하며 사용자의 저장 또는 Helper 제안 승인은 별도다.

### 소유자와 같은 원본 문서 보기

현재 로컬 프로젝트에서 소유자가 문서 열기와 도구 사용을 허용한 경우에만 `open_semantic_object_editor`가 제공된다. `workspace_list`로 읽을 수 있는 선언을 찾는다. 객체 이름을 검색할 때는 `workspace_list(objectName)`의 후보에서 정확한 ID를 확인한다. 연결의 `scopeId`, 현재 `projectId`, 선택한 `objectId`만 전달한다. 문서를 열면 `opened`와 `objectId`만 돌아온다. 초안이나 창 목록은 전달되지 않는다. 프로젝트를 바꾸거나 문서를 저장하거나 함수를 호출하지 않는다. 거부되면 프로젝트와 권한, 문서의 존재 여부를 확인한다.

소유자가 탐색기에서 직접 열거나 도우미가 연 객체 문서에서 **창 메뉴 → 개인 편집창 → 해당 이름 열기**를 선택한다. 입력과 출력의 연결을 여기서 확인한다. 작업실에 공개한 메뉴는 탐색기의 객체 컨텍스트 메뉴에서 사용한다. 문서를 보여 주는 권한은 호출 승인이나 도우미의 변경 제안을 대신하지 않는다.

no_direct_input_field는 같은 타입을 입력으로 연결할 직접 속성이 없다는 뜻이다. no_direct_result_field는 결과를 받을 호환 속성이 없다는 뜻이다. 다른 직접 객체를 선택하거나 화면 없는 명시적 호출을 사용한다. direct_view_unavailable이면 객체와 권한을 다시 확인한다. view_changed_or_busy이면 이미 진행 중인 호출을 반복하지 말고 종료 여부와 현재 창 ID 또는 대화 버전을 먼저 확인한다.

## 제출 전 확인과 최소 범위 요청

- 먼저 workspace_changes에 scopeId, projectId, actionId를 넣어 현재 계약과 본인 연결을 확인한다. example에 직접 객체를 지정해 입력 이름과 형식, 선택 가능한 출력과 속성을 확인한다.
- 같은 actionId의 workspace_stage에 넘길 action 객체를 그대로 workspace_changes의 preview에 넣는다. example과 requestId는 함께 넣지 않는다. registerView, requestChat, setChat, removeChat, invoke, stageOutputs를 검사한다. valid가 거짓이면 reason과 next를 확인한다. 접근할 수 없는 대상이나 만료된 세션은 조회 자체가 거절된다.
- valid는 현재 시점의 검사 결과다. 실행, 권한 획득, 저장, 변경 예약은 일어나지 않는다. 영향과 필요한 승인을 확인하고 실제 요청은 workspace_stage에 별도로 제출한다. 제출 시점에도 검사를 다시 한다. 창을 바꾸면 이전 창 ID와 미적용 결과를 다시 쓰지 않는다. 대화 구성을 바꾸면 공유한 상태를 다시 선택해야 한다.
- 새로 등록한 Action에 연결된 채팅창이 없다면 requestChat으로 원하는 패널 하나만 요청한다. setChat과 같은 컨트롤과 결과를 지정하되 binding과 version은 보내지 않는다. 수신자나 대화 기록은 선택할 수 없다. 소유자가 Home에서 직접 Helper를 골라 입력·결과와 버튼을 확인하고 ‘이 구성만 허용’ 또는 ‘요청 거절’을 선택한다. chatRequest에서 상태를 조회한다. 같은 등록에 반복 요청하지 않는다.
- fixedPanel로 허용한 구성은 도우미가 교체하거나 제거할 수 없다. 변경이 필요하면 소유자가 연결을 해제하고 별도 동의로 진행한다. 개인 도구 보관, 지속적인 구성 변경 권한, 명시적 입력 공유, 실행 승인은 각각 별도다. 프로젝트 속성에 결과를 제안한 뒤 소유자가 확정하면 이전 리비전의 도구에는 새 빌드와 재연결이 필요하다.

## 완료한 공개 함수 여러 개의 결과를 한 작업으로 제안하기

1. 허용된 프로젝트와 연결에서 workspace_changes로 본인 Action의 입력·출력과 실행 대상을 확인한다. 호출마다 사용자가 승인한 입력으로 실행한 뒤 completed 상태를 확인한다. 채팅에 게시한 입력이나 편집창의 미적용 결과는 소스로 사용할 수 없다.
2. workspace_inspect로 대상별 계약을 확인하고 workspace_read로 필드와 버전을 다시 읽는다. 직접 객체는 schemaId를 schema로 사용한다. 독립 상태는 resultState가 제공한 Initial 필드에만 연결하며 schema 키를 생략한다. 이름이 같아도 ID를 대체하지 않는다.
3. action의 operation은 stageOutputs다. actionId는 첫 행의 actionId와 같아야 한다. bindings의 각 행은 actionId, requestId, source, id, field, version, 그리고 직접 객체라면 schema를 포함한다. source는 $return 또는 명명된 출력이다. 별도 값을 보내지 않는다. 기존 단일 객체의 fields 형식도 계속 지원한다.
4. 실행 전에는 workspace_changes의 preview에 위 action을 넣되 모든 행에서 requestId를 생략할 수 있다. contracts_only 응답은 실제 값을 검사하지 않으며 call은 등록된 Action별 번호다. 입력별 invoke 검사와 실행 승인은 별도다. 실행 후에는 모든 requestId를 채워 다시 검사한다. 응답의 call 번호는 이 제안 안에서 같은 호출의 여러 출력을 구분하는 일련번호다. 입력을 다시 실행하지 않는다. 같은 클라이언트와 프로젝트, 같은 리비전과 타겟의 승인된 완료 호출만 사용한다. 총 2~8개 변경을 제안하며 대상 ID와 필드의 조합은 각각 달라야 한다. 서로 다른 함수라도 이름이 같은 필드에 별개 객체 ID를 지정할 수 있다.
5. 필요한 변경만 확정했다면 동일한 action을 workspace_stage에 한 번 제출한다. Home에서 소유자가 입력·반환 서명, 제공자, 적용할 필드와 값의 차이를 확인한다. 부분 선택은 허용되지 않는다. 개별 실행 승인을 대체하지 않으며 거절되더라도 호출 이력을 반복 사용하지 않는다.
6. 대상 버전이 달라지면 field_conflict, 등록된 함수나 실행 근거를 재확인할 수 없으면 result_contract로 구분한다. 읽을 수 없거나 변경할 수 없는 대상은 result_destination, 종료되거나 이미 사용한 호출은 result_unavailable이 될 수 있다. 승인·실행을 자동으로 반복하지 않는다. 기존 그래프와 팩은 승인 리비전이 바뀌면 같은 계약을 다시 입증하지 못할 수 있다.

## 관리 자료 연결 권한

1. 소유자가 Home에서 프로젝트를 열고 MCP 제안을 허용한다. 도우미는 `workspace_list`에 `media:true`를 넣어 현재 연결 코드를 얻는다. Helper 대화에 연결한 경우 기존 요청의 turn도 필요하다. 초기 목록은 비어 있다.
2. 소유자는 MCP의 **프로젝트 자료 연결 권한**에서 그 코드를 입력하고 **자료와 호환 연결 찾기**를 누른다. 관리 PNG와 버튼·이미지의 빈 Image, 관리 WAV와 입력 동작의 빈 Sound를 각각 고르고 **이 연결만 허용**을 누른다. 여러 대상은 하나씩 허용한다.
3. 도우미가 같은 도구로 다시 조회한다. query는 선택 사항이며 자료 이름 일부 또는 전체 자료 ID를 받는다. links에 있는 자료 ID, 이름, 형식, 해시, 자료 버전, 확정 리비전, 대상 객체와 필드, 필드 버전, 프로젝트 타깃을 대조한다. 대상별 컴파일 성공 여부는 별도 Build로 확인한다.
4. 선택한 link 식별자 1~8개를 `workspace_stage_media`의 links 배열로 보낸다. 각 식별자는 허용된 한 쌍만 나타낸다. 새 경로·파일·본문·대체 값은 받지 않는다. **선택 제안 검토**에서 소유자가 전체를 승인해야 확정된다. 변경 이력에서 **자료 연결 함께 되돌리기**로 원상 복귀할 수 있다. Build와 Play는 별도 승인이다.
5. 자료·프로젝트 변경 후에는 최신 권한을 다시 받는다. **자료 권한 모두 회수**, MCP 접근 해제, 연결 종료, 만료 또는 재시작 후에는 기존 연결 권한으로 제안할 수 없다. 이미 확정한 연결은 유지된다.

이 도구는 원본 파일 접근, 업로드, 삭제, 교체, 개인·프로젝트 참고 그림, 팩 제공 리소스, 스프라이트 편집을 지원하지 않는다. 일반 문자열 인수나 C# 코드를 관리 자료의 사용처로 추정하지 않는다. 전용 타입이 없는 공개 함수 인수는 이 경로로 연결하지 않는다.

### 공개 함수에서 자료·상태·고정값 함께 쓰기

1. 소유자는 프로젝트가 이미 승인한 팩에서 기본 단일 상태 버튼과 호환되는 공개 함수를 선택한다. **프로젝트 자료 연결 권한 → 자료와 호환 연결 찾기**에서 자료와 함수 인수의 연결을 하나씩 허용한다. 허용은 변경 확정이나 실행 승인이 아니다.
2. 도우미는 `workspace_list`에 `media:true`와 필요하면 정확한 함수 ID를 `query`로 넣는다. 각 링크의 `slot.function`에서 ID·버전·타깃·구현·서명·인수 이름을 확인한다. `contract.inputs`에서 자료 인수는 kind와 format이 있다. `contract.outputs`에는 명명된 출력이 있다. 일반 `workspace_list`의 `widget.states`에서 상태 ID와 타입을 찾는다.
3. 처음에는 같은 버튼·함수의 자료 인수마다 링크 하나씩을 `workspace_stage_media`의 `links`에 넣는다. 링크 순서는 자유다. `binding.arguments`에는 **자료를 제외한 입력만** 선언 순서로 적는다. 입력마다 name과 source 또는 literal 중 하나를 지정한다. `binding.outputs`에는 명명된 출력마다 name과 state를 순서대로 지정한다. 반환 대상은 `slot.function.result`이며 결과를 쓸 상태들은 모두 달라야 한다. 필요하면 기존 조건과 이동 규칙에 따라 enabledWhen, next, nextWhen을 지정한다.
4. 소유자가 제안의 변경 전후를 확인하고 승인한다. **탐색 → 해당 버튼 객체 → ⋯ → 동작 편집…**에서 소유자가 일반 입력과 출력을 변경해 **초안에 적용 → 저장**할 수 있다. 자료는 읽기 전용으로 보인다.
5. 확정한 함수의 자료만 바꿀 때는 바꿀 인수에 새 연결 권한을 받는다. `replace:true`이면 `links`만 보내고 `binding`을 생략한다. 서버가 기존 호출의 해당 인수만 교체한다. 도우미는 자신의 제안이 현재 유효한지와 확정 리비전을 `workspace_changes`로 확인한다. 이전 자료나 나머지 자료의 ID·해시는 제안 상태에 포함하지 않는다. **변경 이력 → 버튼 연결 함께 되돌리기**로 복원한다.

선택 팩 `Confectory.ResourceInspection`의 Advance는 WAV·위치 상태·고정 이동량을 받아 새 위치와 remaining을 돌려준다. MediaInfo는 PNG와 WAV를 받아 샘플 수와 width를 돌려준다. 지원 범위는 v1 관리 참조, 일반 int·bool·string 인수와 명명된 출력 합계 4개 이내, int 반환이다. PNG와 16 kHz 모노 PCM16 WAV만 받는다. Width의 기존 단일 자료 입력 방식도 유지한다. 모든 프로젝트 타깃의 구현을 확인할 수 없으면 후보에 나오지 않는다. 자료는 프로젝트에 직접 등록한 것만 사용하며 팩을 자동 설치하지 않는다.

### 자료를 고정하고 일반 인수나 출력 목적지만 바꾸기

1. 사용자에게 보이는 버튼 이름을 포함해 `workspace_list`의 `goal`을 보낸다. 여러 화면에서 이름이 같다면 screenId와 버튼 id를 확인한다. 일반 버튼은 기존 `workspace_inspect`의 bindingRevision으로 확인한다. managed 버튼은 원본 Action을 요청하지 않는다.
2. 제안 권한이 있는 연결에서 `workspace_list`에 `media:true`와 `query`로 버튼 ID를 전달한다. 소유자는 해당 코드로 Home MCP의 **프로젝트 자료와 함수 입력·출력 권한 → 자료와 호환 연결 찾기**를 열고, 버튼과 항목을 확인한 뒤 **이 항목만 변경 제안 허용**을 누른다. 함께 바꿀 항목만 한 개씩 허용한다. 이 동작은 관리 파일 선택을 요구하지 않는다.
3. 다시 조회한 links 중 `slot.pin`이 있는 항목의 direction, current와 slot.function의 parameter, type, signature, packVersion, targets를 확인한다. `workspace_list`에서 `media:true`, `forLink`에 해당 link를 주면 타입이 같은 상태의 ID와 이름을 8개씩 찾는다. query는 이름 일부나 정확한 상태 ID, after는 응답의 다음 쪽 커서다. 출력에는 주 반환 대상을 제외한다. 같은 이름의 상태는 ID를 확인한다.
4. `workspace_stage_media`에 같은 버튼에서 변경할 항목의 links만 넣는다. binding.arguments는 변경할 입력만 name과 source 또는 literal로, binding.outputs는 변경할 명명 출력만 name과 state로 기록한다. 자료 교체 링크를 함께 보내거나 기존 조건·전환·결과·함수 본문을 넣지 않는다. 순서와 상관없이 이름과 방향이 허용 항목과 일치해야 한다. 다른 출력과의 중복까지 확인하려면 같은 요청을 먼저 `preview:true`로 검사한다. 사전 검사는 제안을 생성하지 않는다.
5. 실제로 변경하려면 preview를 빼고 제안한다. 소유자가 변경 전후를 검토하고 승인한 결과만 확정한다. 승인한 항목은 함께 되돌릴 수 있다. 권한 회수나 연결·리비전 변경 뒤에는 다시 조회하고 필요한 항목만 허용받는다. 도우미가 주 반환 대상을 변경하거나 기존 관리 자료의 ID를 조회하는 기능은 제공하지 않는다.

### 새 프로젝트에서 필요한 팩을 함께 요청하기

1. 현재 프로젝트의 읽기 권한으로 `workspace_list`에 `packs:true`와 `query`를 보낸다. 등록 이름, 호환되는 공개 함수 ID 일부 또는 관리 형식(예: `png`)으로 좁힌다. `direct`는 직접 사용, `dependency`는 간접 사용, `registered`는 등록만 된 상태다. 별도 `importOnly`는 호스트가 로컬 후보를 지정한 상태이며 운영자가 직접 검사해야 한다. 경로·본문이나 외부 내려받기 기능은 제공하지 않는다.
2. `packs:true`, 정확한 `pack` 네임스페이스와 필요시 `target`을 보내 버전, 의존성, 지원 대상, 공개 함수 입력과 반환·출력 이름을 확인한다. 팩 목록과 함수 목록은 각각 최대 8개이며 후속 조회에 `after`를 사용한다. 공유 Widget 계약으로 모든 활성 대상에 연결 가능한 함수만 나온다.
3. 변경 제안 권한을 받은 뒤 직접 호출할 팩마다 다시 조회한다. 직접 사용 중이면 건너뛴다. `proof`가 있는 팩만 신청할 수 있다. 각 의존성의 `parents`는 직접 의존한 팩, `alreadyRequired`는 현재 사용 중인 의존성을 나타낸다. 의존 전용 팩은 따로 신청하지 않는다.
4. 같은 `revision`에서 조회한 직접 팩별로 `pack`, `version`, `proof`, 실제 호출할 `function` 전체 ID와 `target`을 한 항목으로 구성한다. `workspace_request_pack`에 `scopeId`, `projectId`, `revision`과 `needs` 배열(1~8개)을 보낸다. 기존 한 팩 요청은 다섯 필드를 최상위에 보내도 된다. 두 방식을 혼용하지 않는다.
5. 소유자에게 ticket을 알린다. Home의 MCP Review에서 **상태 갱신**으로 요청 번호와 목적 함수, 모든 적용 타깃, 의존 팩과 허용될 함수 목록을 확인하고 한 묶음으로 승인 또는 거절한다. 사용 승인은 표시된 타깃 전체와 해당 팩의 모든 호환 Widget 함수에 적용된다. 일부만 필요하면 거절 후 범위를 줄여 재요청한다.
6. 승인 후 다시 조회해 `direct:true`를 확인한다. 자료와 편집, 개인 도구, 빌드 및 실행은 각각 기존 승인 절차를 따른다. 리비전이 바뀌거나 연결이 끊겼다면 이전 요청을 쓰지 않는다. 프로젝트의 팩 사용 해제와 MCP 권한 회수는 별개다. 확정 호출이나 복원 이력과 관련될 수 있는 팩은 해제할 수 없다. 사용 해제는 직접 사용 한 건만 바꾸며 다른 팩의 의존성은 남는다.

운영자는 프로젝트 등록 목록 안에서 `widgetPackCandidates`에 서로 다른 네임스페이스를 최대 8개 지정하고 `allowWidgetPackApproval:true`로 허용한다. 기존 `configurationPack` 하나를 지정하는 방식과 동시에 사용할 수 없다. 기본값은 비활성이다. 프로젝트 원본에 없는 팩은 이 요청으로 추가할 수 없다. 후보별로 자신을 포함하여 최대 16개 팩, 팩당 직접 의존 12개, 후보당 호환 함수 최대 32개이며 정확한 버전과 모든 타깃을 확인한다.

### 선택 팩을 해제하기 전에

모든 요청에 현재 `scopeId`와 `projectId`를 넣는다.

1. `workspace_list`에서 `packs:true`, 정확한 `pack` 네임스페이스와 `usage:true`를 보낸다. `parents`는 이 팩에 직접 의존하는 사용 중인 팩이다. 직접 사용을 해제해도 이들의 의존은 유지된다. `compositions`는 읽을 수 있는 합성 함수의 호출 셀, `uses`는 확인된 연결과 보호 중인 이력이다. 각각 최대 64건이다. `more`나 `restricted`가 참이면 응답만 보고 미사용으로 판단하지 않는다.
2. `current`는 현재 연결, `undo`는 교체를 되돌릴 수 있는 이력이다. `superseded`는 같은 버튼의 Action이 다시 확정되어 그 교체를 되돌릴 수 없는 경우다. 다른 필드 수정이나 단순 시간 경과만으로 해제가 허용되지 않는다. `conservative`와 `retained`는 선언, 코드, 복원 가능성 등을 확정할 수 없어 보호한다. 이력을 지우거나 해제 목적으로 무의미한 변경을 만들지 않는다.
3. 관리 자료가 없는 버튼의 `id`와 응답 리비전인 `bindingRevision`, `alternatives:true`로 `workspace_inspect`를 호출한다. 현재 프로젝트에서 허용된 팩 중 반환 타입, 인수 순서, 입출력 방향과 타입이 일치하는 함수가 8개씩 나온다. 다음 쪽이 있으면 `after`를 사용한다. 이름이 같아도 의미까지 같다는 보장은 없다. 함수 전체 ID, 팩 버전, 타깃별 구현, 각 핀의 대응을 확인한다.
4. 변경 제안 범위에서 같은 조회에 `after`를 빼고 `replacement`로 대체할 함수 전체 ID를 지정한다. `before`와 `proposal`을 비교한 뒤 사용자가 요청한 경우에만 `proposal.revision`과 `proposal.changes`를 `workspace_stage`로 제출한다. 충돌 시 최신 상태로 다시 확인한다. 확정은 소유자의 Review를 거친다.
5. 관리 자료는 이 경로로 바꾸지 않는다. 기존 자료 권한과 전용 연결 경로를 사용한다. 합성 함수의 호출은 기존 함수 편집 경로에서 따로 검토한다. 도우미에게 팩 해제나 실행 권한이 부여되지 않는다. 소유자가 Home MCP Review에서 상태를 갱신한 다음 직접 해제한다.

### 같은 공개 함수로 여러 버튼을 함께 교체

1. 팩의 `usage:true` 결과에서 현재 확정된 버튼의 ID를 고른다. 상태와 자료의 읽기·쓰기, 공유 의존 팩, Undo 이력을 구분한다. 같은 표시명이나 동일한 함수명만으로 호출자를 고르지 않는다.
2. `workspace_inspect`에서 `alternatives:true`와 기준 버튼 `id`, `bindingRevision`에 다른 버튼의 안정 ID 배열 `additionalIds`를 더한다. 다른 버튼은 1~3개, 전체는 2~4개다. 한 버튼이면 이 배열을 생략한다. 같은 ID, 일반 객체, 화면 이동, 관리 자료나 권한 밖의 호출을 섞어 보내지 않는다.
3. 반환된 `binding`과 `additional`은 확정본이다. `alternatives`에는 전체 호출자와 호환되고 모든 연결이 실제로 바뀌는 공통 후보만 나온다. 후보별로 `mapping`, `additionalMappings`에서 각 버튼의 핀 대응과 목표 팩·버전·타깃별 구현을 검토한다. 타입이 같아도 함수의 효과는 다를 수 있다.
4. 동일한 조회에 `replacement`로 선택한 함수 전체 ID를 추가한다. `after`는 제외한다. 돌려받은 `proposal`에서 호출자별 입력 소스, 고정값, 조건, 이동, 반환·출력 대상을 확인한다. 사전 검사는 저장이나 예약이 아니다.
5. 승인받을 변경이 맞으면 `workspace_stage`에 `scopeId`, `projectId`, `proposal.revision` 값과 `proposal.changes` 배열 전체를 한 번 보낸다. 일부만 재전송하지 않는다. 소유자는 MCP Review에서 모든 변경을 함께 확인한다. 같은 필드의 개인 초안 충돌은 해당 편집기에서 직접 해결하고 다시 조회한다. 확정 이력에서 한 번에 Undo한다. 팩 사용 해제와 Build/Run은 이 제안에 포함되지 않는다.

### 버튼마다 다른 공개 함수로 함께 교체

1. 선택한 버튼마다 같은 확정 리비전으로 `workspace_inspect`에 `alternatives:true`, `id`, `bindingRevision`을 보내 각자 사용할 수 있는 공개 함수를 찾는다. 공통 후보가 비어 있어도 개별 후보는 다를 수 있다.
2. 기준 버튼 `id`와 나머지 `additionalIds`로 전체 2~4개를 고른다. 같은 리비전과 `alternatives:true`에 `replacements`를 더해 미리 본다. 배열의 각 원소는 `{"id":"버튼 전체 ID","function":"팩::공개함수"}`이며 기준 버튼을 포함해 선택한 ID를 한 번씩 정확히 넣는다. 배열 순서는 의미가 없다. 단일 `replacement`나 페이지 커서 `after`를 섞지 않는다.
3. 응답의 `replacements`에서 버튼별 목표 함수 ID, 버전, 타깃, 입력과 출력 대응을 확인한다. 기존 값과 타입을 유지하며 함수의 효과는 달라질 수 있다. 권한 밖이거나 누락된 호출자, 변경되지 않는 함수, 호환되지 않는 핀이 하나라도 있으면 전체 검사가 실패한다.
4. 공통 함수 교체와 같은 방식으로 응답의 `proposal.changes`를 함께 제출한다. 기존 승인과 묶음 Undo를 사용한다. 개인 초안을 덮어쓰거나 팩을 자동 추가·해제하지 않는다.

### 기존 자료는 그대로 두고 버튼별 공개 함수 교체

1. `workspace_list`에 보이는 버튼 이름을 포함한 `goal`을 넣어 화면과 버튼 ID를 확인한다. `managed:true`이면 제안 범위에서 `media:true`와 버튼 ID인 `query`로 연결 코드를 얻는다. 소유자가 Home의 프로젝트 자료에서 기존 자료를 고르고 **자료 유지 · 함수 교체**로 표시된 새 함수의 각 자료 입력에 제안을 허용한다. 같은 형식이어도 다른 ID나 해시의 자료는 이 방법으로 교체할 수 없다.
2. 같은 연결에서 다시 조회한다. 한 입력이라도 허용된 버튼의 `transferChecks[].missing`에 아직 필요한 자료 입력 이름이 나온다. `slot.transfer`의 기존 입력·버전·계약과 `slot.function`의 새 팩 함수 ID·버전·타깃·계약을 비교한다. 선언 순서로 입력과 명명된 출력을 각각 대응한다. 기존 값·상태·출력 목적지와 조건을 그대로 쓴다. 형식 호환은 같은 효과를 보장하지 않는다.
3. 전체 호출을 함께 교체할 때는 `workspace_stage_media`에 `replaceFunctions:true`, `preview:true`, `links`만 추가한다. 선택한 버튼 1~4개마다 새 함수의 모든 자료 입력 링크를 한 번씩 포함한다. 합계 최대 8개다. 일반 자료 변경이나 `binding`을 섞지 않는다. 누락 또는 만료 때는 현재 리비전과 각 자료 권한을 다시 확인한다.
4. 검증 결과에서 버튼 ID와 새 함수 ID를 확인하고 같은 요청에서 `preview`를 빼 제안한다. 소유자는 Home에서 전체 변경을 함께 검토한다. `workspace_changes`의 해당 작업에서 승인 리비전을 확인한다. 연결 회수 이후에는 기존 링크를 쓰지 않는다. 팩 사용과 Build/Run은 별도 승인이다.

### 함수 교체와 빈 자료 속성을 선택 승인하기

1. 교체 권한을 받은 각 호출에 대해 새 계약의 입력 이름을 확인한다. 같은 작업에서 채울 빈 Image 또는 Sound는 소유자가 허용한 해당 속성의 링크가 별도로 필요하다. 사용 중인 자료를 다른 파일로 바꾸거나 일반 인수·결과를 편집하는 권한은 포함되지 않는다.
2. `workspace_stage_media`에 `replaceFunctions:true`, `preview:true`, `links`와 `bindings:[{id,functionId}]`를 보낸다. id는 버튼 ID, functionId는 **새 함수 ID**다. 선택할 호출 2~4개 또는 빈 자료 속성을 포함한 호출 1~4개가 대상이다. 새 함수의 모든 자료 입력 링크 및 작업할 속성 링크는 합계 8개 이하다. 기존 인수와 결과를 그대로 쓰므로 `binding`을 보내지 않는다.
3. 함수 교체와 속성 설정이 반드시 함께 확정되어야 할 때만 해당 행에 `fromFields:[{parameter,link}]`를 명시한다. parameter는 새 입력 이름, link는 빈 속성에 대한 별도 권한이다. 두 링크로 확인된 자료는 기존 함수 입력의 자료와 동일해야 한다. 같은 이름·형식만으로 연결할 수 없다. 자동 동기화가 생기지는 않는다.
4. `units`의 객체 ID와 필드 및 함께 선택할 단위를 확인하고 같은 요청에서 preview를 빼 제안한다. 소유자가 선택한 변경만 한 번에 저장되고 함께 Undo된다. `workspace_changes`의 `review.appliedFields`와 `complete`를 확인한다. 일부만 반영된 제안으로 전체 변경이 필요한 실행을 요청하지 않는다.

### 자료를 공개하기 전 필요한 권한만 요청하기

1. `workspace_list`에 보이는 버튼 이름이 들어간 `goal`을 보낸다. 결과의 `managed:true` 버튼 중 작업에 필요한 화면과 버튼만 고른다. 제안 권한이 없다면 사용자가 프로젝트 범위를 정할 때까지 기다린다.
2. 같은 도구에 `media:true`, `forCaller`로 고른 버튼 ID, `bindingRevision`으로 발견한 확정 리비전을 넣는다. 필요하면 `query`로 함수 ID를 좁히거나 `after`로 이어 본다. `options`에서 기존 공개 계약과 교체할 팩 함수의 버전·서명·타깃·자료 종류·이름이 있는 출력 대응을 검토한다. 이 단계에선 미허용 자료의 ID·이름·해시를 받지 않는다.
3. `missing`은 허용이 더 필요한 공개 입력 이름이다. `ready`인 버튼은 기존 링크를 쓴다. `needed`인 버튼마다 선택한 함수의 `offer` 하나씩을 모아 `workspace_stage_media`에 `requestAccess` 배열로 보낸다. 같은 연결의 scopeId·projectId와 Helper 대화라면 turn을 유지한다. links나 binding과 섞지 않는다. 버튼 1~4개, 자료 입력 합계 최대 8개다.
4. 소유자는 Home의 MCP 상태 갱신에서 화면·버튼·기존 자료·대상 함수를 확인한다. 같은 이름이면 상세에서 팩, ID, 해시를 대조한다. 체크한 입력만 허용하고 나머지는 거절한다. 기존 허용은 그대로 남는다. 요청을 거절하거나 회수한 경우 반복해서 요청하지 않는다. 필요하면 소유자가 기존 연결 코드와 개별 자료 허용 경로를 쓴다.
5. 선택한 계약을 다시 조회한다. 필요한 권한이 모두 있으면 위의 `workspace_list(media:true, query=버튼 ID)`와 `workspace_stage_media(replaceFunctions:true)` 검증 및 제안 절차를 따른다. 부분 허용으로 자료가 부족한 버튼을 임의로 빼거나 값을 대체하지 않는다. 권한 자체는 변경 승인이나 실행 승인이 아니다. 재접속 또는 리비전 변경 후에는 예전 토큰을 재사용하지 않는다.

### 기존 버튼에 처음으로 자료가 필요한 함수를 연결하기

1. 프로젝트에서 **변경 제안 권한**을 받은 연결을 쓴다. `workspace_list`의 `goal`에 화면에 보이는 버튼 이름을 넣어 `initial:true`인 후보의 화면과 버튼을 확인한다. 같은 이름이면 `screenId`와 후보 ID를 대조한다.
2. 같은 도구에 `media:true, forCaller:버튼 ID, bindingRevision:확정 리비전`을 보낸다. `query`로 함수 ID를 좁히고 `after`로 다음 페이지를 본다. 공개 계약에서 형식·팩 버전·타깃·일반 입력과 출력을 확인한다. `missing`이 비었으면 권한을 다시 요청하지 않는다.
3. 필요한 경우 `workspace_stage_media`에 `requestAccess:[offer]`와 `purpose`만 추가한다. 여러 버튼은 아래 최초 연결 묶음 절차를 따른다. 사용 목적을 1~160자로 짧게 쓰고 개인 정보나 파일 경로는 넣지 않는다. 거절된 요청을 반복하지 않는다.
4. 소유자는 Home의 MCP 상태 갱신 → **새 함수에 연결할 프로젝트 자료** → **프로젝트 자료 선택**에서 입력별로 호환 자료를 고르고 **선택한 입력만 허용**을 누른다. 목록은 소유자에게만 보인다. 개인 참고 자료와 팩 등록은 별도다. 부분 허용에서 빠진 입력은 기존 개별 허용 절차를 통해 소유자가 추가 승인할 수 있다. 모두 거절 및 이번 요청의 권한 회수도 가능하다.
5. 같은 공개 계약을 다시 조회해 `ready`를 확인한다. `workspace_list(media:true, query=버튼 ID)`의 해당 함수 자료 입력 링크와 `binding`의 일반 입력·명명된 출력·필요한 조건을 `workspace_stage_media`에 보내 `preview:true`로 검증한다. 교체용 `replaceFunctions`는 쓰지 않는다. 같은 내용으로 preview 없이 제안해 별도 소유자 검토를 받는다. 리비전이나 연결이 바뀌면 다시 조회한다. 파일 읽기·전송, 팩 활성화와 Build/Run 권한은 부여되지 않는다.

### 여러 버튼에 처음으로 자료 함수를 연결하기

- 같은 프로젝트에서 2~4개 버튼과 각 버튼에 쓸 함수 하나씩을 고른다. 각 후보가 같은 확정 리비전의 `initial:true`인지 확인한다. 자료 입력은 전체 8개까지다. 기존 자료를 유지하는 함수 교체는 섞지 않는다. 빈 Image·Sound와 함께 작업하는 경우는 아래 절차를 따른다.
- `workspace_stage_media`에 `requestAccess`로 필요한 버튼별 후보 토큰을 모아 한 번에 보내고 `purpose`로 목적을 설명한다. 기존 허용은 유지된다. 소유자는 Home에서 대상별로 자료를 고른다. 빠진 권한은 누락으로 보고한다. 자동으로 대상을 줄이거나 다른 자료로 대신하지 않는다.
- 허용 후 같은 연결에서 `workspace_list`의 `media:true`로 확인한 `links`의 링크 ID를 모은다. `workspace_stage_media`에 `links`와 `bindings`를 함께 보낸다. 각 행은 `{id, functionId, binding}`이다. id는 버튼 ID, functionId는 그 버튼에 허용된 정확한 공개 함수 ID다. binding에는 일반 입력과 명명된 출력의 매핑 및 필요한 조건을 넣는다. 따로 지정할 값이 없으면 `{}`다. 자료 입력은 링크의 버튼·함수·매개변수로 연결된다. 나열 순서로 추정하지 않는다.
- `preview:true`로 묶음 전체를 검증한 뒤 같은 내용으로 제안한다. 소유자는 버튼 단위로 선택한다. 선택한 버튼의 입력·출력은 함께 확정되고 한 번에 Undo된다. 일부만 승인한 경우 나머지는 확정되지 않는다. 지난 제안을 재실행하지 않는다.
- `workspace_changes`에서 `review.applied`로 실제 반영한 버튼 ID를 확인한다. Helper 대화에서는 `mediaReview`를 확인한다. `complete`가 false이면 전체 성공으로 보고하지 않는다. 부분 승인 리비전으로 원래 전체 제안의 빌드·실행 권한을 얻을 수 없다.

### 비어 있는 자료 속성과 첫 함수 연결을 함께 제안하기

- 지원 대상은 현재 프로젝트의 승인된 Widget 객체의 빈 Image 또는 Sound와 버튼 1~4개의 최초 함수 연결이다. 이미 저장된 값의 교체, 임의 객체의 문자열, 개인 파일 경로를 넣을 수 없다. 모든 링크는 같은 프로젝트·클라이언트·리비전에서 최대 8개다.
- 소유자가 Home에서 프로젝트 자료 하나를 특정 객체의 빈 속성에 연결하도록 허용한다. 함수의 자료 입력은 별도로 허용받는다. `workspace_list`의 `media:true`에서 확인한 두 종류의 링크를 모두 `workspace_stage_media`의 `links`에 보낸다. 기존 `bindings`에 함수별 입력과 출력 연결을 넣는다.
- 함수가 이번에 지정할 속성의 자료를 그대로 받아야 하는 경우에만 그 함수 행에 `fromFields:[{parameter,link}]`를 추가한다. parameter는 해당 자료 입력의 이름이며 link는 빈 속성에 받은 권한의 링크다. 입력과 속성에 허용된 자료의 ID와 형식·해시가 일치해야 한다. 한 번의 확정에서 같은 참조를 복사한다. 이후 자동으로 동기화하지 않는다.
- `preview:true` 응답의 `units`에서 같은 unit인 행은 함께 승인해야 한다. 이름이나 자료가 같아도 명시하지 않은 속성은 독립적으로 선택할 수 있다. 소유자가 한 번에 선택한 변경은 같은 저널 기록에 남아 함께 Undo된다. 따로 되돌릴 항목은 나누어 제안한다. `review.appliedFields`에서 실제 반영된 객체 ID와 필드명을 확인한다.

### 프로젝트에 첫 스키마와 객체가 필요할 때

먼저 `workspace_list`에서 현재 리비전과 `schemaCreation`을 확인한다. 기존 선언이 있으면 먼저 `workspace_inspect`의 `objectCreation`에서 정확한 스키마 ID와 필드 타입을 확인하여 재사용한다. 새 선언이 필요하고 `schemaCreation`이 열려 있으면 `workspace_stage_object`에 현재 scopeId, projectId, revision과 함께 아래처럼 보낸다.

    {"schema":"Record","name":"First","fieldTypes":{"Count":"int","Enabled":"bool","Label":"string"},"values":{"Count":0,"Enabled":false,"Label":"첫 자료"}}

두 이름은 서로 다른 프로젝트 로컬 이름으로 지정한다. 필드 1~5개의 타입과 초깃값을 빠짐없이 보낸다. 중복 필드명은 대소문자만 달라도 허용하지 않는다. 두 선언은 한 번에 검토한다. 거절하거나 만료되면 재조회한다. 확정 후 같은 스키마의 다른 객체에는 정규 스키마 ID와 새 이름, 전체 초깃값을 보내고 `fieldTypes`는 생략한다. 객체를 만든 것만으로는 게임 호출이나 Build 권한이 생기지 않는다.

### 확정 객체 한 개를 참조하는 필드

1. 대상 객체에 대해 `workspace_inspect`를 먼저 호출한다. 읽을 수 있는 같은 프로젝트의 대상 중 `referenceTarget`이 있는 객체만 사용한다. 표시 이름으로 대상을 정하지 않는다.
2. 새 스키마를 제안할 때 위 결과의 `type`을 `fieldTypes`의 해당 필드에, `value`를 `values`의 같은 필드에 그대로 넣는다. 예를 들어 값이 `{"$ref":"Sample::First"}`라면 JSON 객체 그대로 보낸다. 같은 철자의 문자열은 일반 텍스트 필드에만 넣는다. 스키마를 다시 사용할 때도 이 값 형식을 유지한다.
3. 이 연결이 확정되면 대상 스키마의 구조는 고정된다. 대상 객체의 필드 값 수정과 같은 스키마의 추가 객체 생성은 계속 가능하다. 이 조건은 새로 작성한 기본형 1~5개로 구성되고 구조 편집 이력이 없는 프로젝트 스키마에 적용된다. 팩 원본, 복제본, 미확정 객체, 상속으로 유추한 타입, 자기 자신과 순환 연결은 이 도구가 지원하지 않는다.
4. 이후 연결 변경은 `workspace_read`에서 `proposalKind`가 `reference`인지 확인한다. 같은 타입의 다른 확정 대상에서 `referenceTarget.value`를 얻는다. `workspace_stage`에 `changes`로 서로 다른 1~8개 필드의 id, field, version, value를 보낸다. 이때 revision은 생략한다. 참조 변경끼리만 함께 제안한다. 묶음 승인과 Undo는 함께 처리되며 객체나 스키마 선언은 삭제되지 않는다.

연결 전에 `workspace_inspect`에 출발점 `id`와 도착점 `relationshipTarget`을 함께 보내면 지정한 두 ID의 직접 스키마·부모 관계, 같은 타입인 참조 필드와 버전, `use`·`contain` 여부를 확인할 수 있다. 이 조회는 다른 연결 대상이나 객체의 데이터 값을 반환하지 않는다. `canPropose`가 참인 항목만 제안한다. 기존 사용 관계의 순환은 허용될 수 있지만 포함 관계가 상속을 거쳐 순환하면 추가할 수 없다.

객체가 스키마를 사용하는 관계와 객체 데이터의 참조는 별개다. 개념의 사용·포함 관계는 기존 `workspace_stage_relation`과 해당 엔진 제약을 따른다. 참조를 바꿔도 소유권, 포함 관계, 상속, 대상 데이터는 바뀌지 않는다.

### 확정된 참조를 거꾸로 찾고 스키마 변경 전 확인하기

1. 프로젝트의 객체나 스키마를 고른 뒤 현재 연결의 `scopeId`, `projectId`, 정확한 `id`와 `referenceImpact:true`를 `workspace_inspect`에 보낸다. Home에서는 해당 창의 ⋯ 메뉴에서 **참조 위치와 스키마 영향**을 연다. 결과는 표시된 확정 리비전 시점의 정보다. 승인이나 Undo 뒤에는 다시 조회한다.
2. 객체의 `current`는 그 ID를 가리키는 원본 객체와 필드다. `history`는 이력에 남아 있는 필드별 직전 연결의 해제 리비전이다. Undo 가능 여부와 삭제 여부는 기존 확인 절차에서 다시 검사한다. 데이터 전용 범위에서는 복합·목록의 같은 원본 필드는 한 번만 센다. 읽을 수 없는 고정 참조가 있어도 삭제가 차단될 수 있다.
3. 새 프로젝트 선언의 `declarations`는 대상 스키마를 참조하는 필드이고 `signatures`는 공개 함수의 선언 ID와 인수 위치·방향·형식 또는 반환형이다. 객체를 가리키는 값과 그 객체의 타입을 사용하는 선언은 구분한다. 각 목록은 최대 64개다. `more:true`이거나 범위 밖인 경우 목록만으로 안전하다고 판단하지 않는다.
4. 제안 권한이 있다면 해당 **스키마 ID**로 `impactRevision`에 위 리비전을 넣고 `checkAddition:{"name":"Rank","type":"int","value":0}`을 함께 보내 단일 필드 추가를 사전 확인한다. int, bool, string의 초기값만 지원한다. 이름 중복이나 보호된 참조·함수 계약이 있으면 변경을 중단한다. 이 확인은 초안이나 제안을 만들지 않는다. 이름 변경·삭제·타입 교체를 자동 수행하지 않는다.

### 기존 스키마에 필드 하나를 제안할 때

1. 앞의 `checkAddition` 결과에서 `addition.compatible`과 `addition.operation`을 함께 본다. 전자가 참이어도 작업 이름이 없다면 도우미를 통한 제안 범위 밖이다. 대상은 확정된 프로젝트 로컬 직접 스키마이며 기존 객체 1~6개, 추가 후 5필드 이내의 단순 값만 허용한다. 잠긴 참조나 공개 계약을 바꾸지 않는다.
2. `affected`의 실제 객체 ID와 초기값을 확인한다. `operation`이 `workspace_stage_field`이면 현재 세션의 `scopeId`, `projectId`, 조회한 `revision`, 스키마 전체 ID인 `schema`와 검사한 `field`를 보낸다. 예를 들어 `"field":{"name":"Rank","type":"int","value":0}`이다. 초기값은 반드시 지정한다. 0, false, 빈 문자열은 각 타입에서 유효한 값이며 null이나 생략과 다르다.
3. 소유자가 Home에서 표시된 기존 객체 전체와 새 필드 하나를 함께 승인한다. 리비전이나 대상이 바뀌면 다시 확인한다. 다른 필드나 사용자의 개인 초안은 제출하지 않는다. 이 초기값은 앞으로 추가할 객체의 기본값이 아니다. 후속 객체 생성 시에는 갱신된 `objectCreation.fieldTypes`에 맞춰 모든 값을 지정한다.
4. 서로 다른 값이 필요하면 확정 후 각 객체에서 `workspace_read`로 필드 버전을 조회하고 `workspace_stage`에 해당 필드들만 묶어 제안한다. 이 값 묶음의 Undo는 직전 값을 복원한다. 스키마 선언 자체의 제거 및 복원은 기존 엔진이 별도로 허용하는 범위에서만 가능하다.

### 사용 중인 객체에 필드를 추가할 때의 개인 도구

1. 기존 Action을 등록한 클라이언트가 `workspace_changes`에 평소의 `scopeId`, `projectId`와 `actionId`, 읽을 수 있는 객체 ID인 `example`을 보낸다. 기존 필드와 입출력 타입은 이 조회만으로 확인한다. 추가를 검토할 때만 같은 요청에 `"checkAddition":{"name":"Bonus","type":"int","value":4}`를 넣는다. 현재 승인한 Action 리비전에서만 검사한다.
2. `impact`에서 프로젝트의 확정 참조, 공개 함수 서명과 추가 가능 여부를 확인한다. `views`에는 이 Action에서 같은 직접 스키마를 쓰는 편집창의 연결만 보인다. `chat`은 연결된 채팅 컨트롤의 인수 이름과 결과 원본만 보여 준다. 다른 도우미의 창이나 보관함을 검색하지 않는다. 일반 호출과 채팅은 객체 필드를 자동으로 읽지 않는다.
3. 필드 하나를 추가해도 기존 스칼라 연결을 바꿀 필요는 없다. 유지할 선언은 소유자가 먼저 개인 도구에 보관한다. 필드 변경은 위의 `workspace_stage_field`와 Home 승인으로 따로 진행한다. 확정하면 이전 실행 권한과 결과를 재사용할 수 없다. 소유자가 새 빌드를 승인하고 도구를 다시 연결해야 한다. 공개 계약이나 구현이 달라졌거나 현재 리비전에서 다시 검토해야 하는 그래프는 재연결이 거부될 수 있다.
4. 새 Action의 `example` 조회에서 새 필드와 타입을 확인한다. 변경할 연결이 있을 때만 `workspace_changes`의 `actionId`와 함께 다음 형식의 `preview`를 보낸다.

    {"operation":"rebindView","actionId":"…","viewId":"…","links":[{"port":"amount","field":"Bonus"}]}

5. `port`는 정확한 인수 이름, 선택한 반환값을 받을 필드인 `$result`, 제목용 문자열을 고르는 `$caption` 중 하나다. 기존과 같은 항목은 생략한다. `previous`와 `proposed`를 비교하고 결정한 경우에만 같은 내용을 `workspace_stage`의 `action`으로 보낸다. 전체 검사를 통과해야 이 창의 세션 선언 하나가 교체된다. 새 viewId로 다시 열어야 하며 이전 창의 보류 결과는 적용할 수 없다. 실행, 결과의 개인 초안 반영, 사용자 저장, 보관함 갱신은 각각 별도 동작이다.

### 여러 개인 편집창의 입력과 명명된 결과를 한 번에 바꾸기

- `workspace_changes(actionId,example)`의 `bindings.results`에서 결과 이름과 타입을 확인한다. `$result`에는 목적지 필드와 함께 `source`로 정확한 명명된 출력 또는 `$return`을 지정할 수 있다. 생략하면 기존 결과 원본이 유지된다.
- 추가 편집창은 같은 요청의 `also` 배열에 넣는다. 같은 클라이언트의 동일 프로젝트, 타겟, 승인 리비전에서 서로 다른 창 최대 8개를 함께 갱신한다. 창마다 기존 viewId와 해당 actionId를 사용한다. 예시는 다음과 같다.

    {"operation":"rebindView","actionId":"…","viewId":"…","links":[{"port":"$result","source":"active","field":"Enabled"}],"also":[{"actionId":"…","viewId":"…","links":[{"port":"amount","field":"Rank"}]}]}

- 첫 actionId를 기준으로 사전 검사한 뒤 `workspace_stage`의 `action`으로 제출한다. 하나라도 만료·중복·타입 불일치이면 전체를 유지한다. 응답의 views는 요청 순서다. 이 작업은 세션 선언만 갱신하며 채팅의 출력을 바꾸거나 값·실행·보관함을 승인하지 않는다. 프로젝트 결과 저장을 제안할 때는 기존 `stageOutputs`를 사용한다.

### 관리 자료 속성의 영향 확인

`workspace_list(objectName=…)`에서 고른 객체를 `workspace_inspect(id=…)`로 조회한다. `mediaProperties`는 엔진이 자료 속성으로 판정한 항목에 한해 확정 버전과 형식, 버튼·패널·동작이나 스프라이트 사용처 및 음원 구간 관련 필드를 알려 준다. 일반 문자열이나 같은 이름에서 참조를 추측하지 않는다. 사용처는 읽을 수 있는 직접 참조만 포함한다. `more`가 참이면 표시가 일부로 제한된다.

- `read_only`와 `owner_edit_only`에서는 연결을 제안하지 않는다. 소유자가 기존 연결을 직접 편집할 수 있다.
- `owner_source_selection`이면 `workspace_list(media=true)`로 연결 코드를 확인하고 해당 빈 속성의 자료 선택을 소유자에게 요청한다.
- `review_required`이면 이 연결에 허용된 `links`만 사용한다. `compatibleInputs`는 같은 자료가 별도로 허용된 입력 후보이며 자동 의존성이 아니다. 실제 복사 관계를 명시해 검토받아도 이후 필드 수정은 과거에 복사한 인수를 자동 변경하지 않는다.

### 화면을 만들기 전 공통 본문과 여러 출력 작성

1. `workspace_list.declareFunction`에서 허용된 site를 확인한다. 작성 허용이 없으면 소유자에게 프로젝트 제안 권한을 요청한다. 함수 생성은 객체나 화면 생성과 독립적이다. `workspace_stage_function`은 기존 scopeId, projectId, revision과 함께 다음 형태를 받는다.

    {"site":"Example::Entry","name":"Measure","parameters":[{"name":"n","type":"int"},{"name":"delta","type":"int"}],"type":"int","expression":"n + delta","outputs":[{"name":"bonus","type":"int","expression":"n - delta"},{"name":"active","type":"bool","expression":"n > delta"}]}

2. 일반 입력이 1개 이상이어야 한다. 이름 있는 출력이 없으면 outputs를 생략한다. 입력과 출력을 합쳐 최대 4개이며 결과와 각 핀은 int 또는 bool이다. 모든 식은 선언된 입력만 읽는다. 출력끼리 참조하거나 문장·호출을 넣을 수 없다. 각 식은 512자까지며 기존 단일 반환식 규칙을 따른다.
3. 승인된 함수 ID를 `workspace_inspect`로 확인한다. `projectExpression`의 site는 **본문 구현 ID**다. `workspace_read`에 id=site와 field를 넣어 현 본문을 확인한다. buttons와 compositions는 읽을 수 있는 직접 연결이며 임의 C#이나 개인 도구 전체의 사용처 목록은 아니다.
4. edit가 제공될 때만 `workspace_stage_function`에 현재 revision과 function, site, name, signature, bodyVersion, type을 그대로 보낸다. parameters를 빼고 변경할 expression과 기존 순서의 모든 outputs에 식을 명시한다. 기존 핀 추가·삭제·이름이나 타입 교체는 불가하다. 공통 본문만 한 건 제안된다. 대상별 구현이나 지원 범위 밖의 본문은 소유자가 해당 편집기에서 직접 확인한다.
5. 소유자의 제안 승인과 명시적 Build 후 `workspace_changes(task).actionOptions`에 표시되는 도구만 등록한다. 호출에는 별도 승인이 필요하다. 채팅과 객체 편집창에서 resultSource로 선택한 출력만 사용한다. 리비전이 달라지면 이전 실행 승인을 재사용할 수 없다.

### 선택 객체의 참조를 입력으로 쓰는 개인 도구

1. 소유자가 현재 프로젝트의 변경 제안, 승인 결과 공유, Action을 허용한 로컬 MCP 세션에서 시작한다. 같은 세션의 승인 Build 또는 Run이 성공한 정확한 revision과 target을 사용한다.
2. workspace_changes에 referenceOwner와 해당 객체를 포함한 selection, revision, target을 보낸다. 중복 없이 최대 32개다. 직접 제공하는 함수 중 int 또는 bool을 반환하고 일반 입력이 int 또는 bool인 참조 소비 함수만 대상이다. 지원되지 않으면 Home의 객체 메뉴에서 원래 계약을 확인한다.
3. workspace_stage의 action에 operation=registerRefs, 위 네 항목, 선택한 function, provider, signature를 넣는다. pins는 각 참조 입력 이름을 키로 하고 값은 {"$reference":선택한 sources 행}이다. 같은 소유자는 하나의 공급 함수로만 연결한다. 일반 값이나 자료 ID, 객체의 저장된 $ref는 실행할 수 없다.
4. 등록 결과의 inputSchema에는 남은 값만 있다. 기존 invoke와 registerView, requestChat을 사용한다. 객체 창은 고정한 소유자만 연다. 채팅과 창은 1~8개 일반 컨트롤이 필요하다. 창은 최소 한 직접 속성 입력과 호환 출력도 필요하다. 각 호출에는 별도의 실행 승인이 필요하다. 공급 함수가 돌려준 실제 객체는 호출 내부에서만 사용한다. 공급 함수 자체의 부작용까지 취소할 수는 없다.
5. 개인 보관함에 참조 선택을 저장하지 않는다. 리비전이 바뀌거나 연결이 끊기면 재승인된 빌드에서 다시 선택한다.

### 순서가 있는 자료 필드

workspace_inspect의 collection과 workspace_read에서 원소 타입과 개수, 직접 설정 여부, canReplace와 현재 version을 확인한다. proposalKind=collection이면 workspace_stage의 changes 한 건에 id, field, version과 value 배열 전체를 넣는다. int, bool, string 단일 종류의 기존 직접 자료 필드를 최대 128개까지 지원한다. 문자열 하나는 4096자 이내이고 전체는 기존 자료 크기 제한도 만족해야 한다. 중복과 순서를 유지한다. 인덱스별 병합, 상속값 해제, 객체 또는 함수 참조 배열, 개인 Action에 배열 직접 전달은 지원하지 않는다. 소유자가 변경을 확인한 후 기존 저장·Undo 단위를 따른다.

### 순서가 있는 값을 개인 도구에서 사용하기

1. workspace_list의 declareFunction.arrays에서 허용된 대상과 한도를 확인한다. workspace_stage_function으로 프로젝트 팩의 공통 구현을 선언한다. 입력은 int, bool, int[], bool[], string[]이고 반환과 이름 있는 출력은 int 또는 bool이다. 배열 입력이 있으면 명명된 출력이 하나 이상 필요하며 전체 매개변수는 네 개까지다.
2. 배열은 0~128개 원소의 JSON 값이다. 순서와 중복을 유지한다. []는 빈 값이며 누락이나 null은 허용하지 않는다. int는 부호 있는 32비트 십진 정수만 받고 문자열당 한도는 UTF-16 4096단위다. 호출 문맥 전체의 직렬화 한도는 16384바이트다. 길이는 values.Length, 특정 위치는 values[0]부터 values[127]까지 읽는다. 짧은 목록도 받으려면 values.Length > 1 ? values[1] : 0처럼 분기한다. 범위 밖을 읽으면 해당 호출은 실패한다.
3. 소유자가 변경을 승인하고 Build한 뒤 승인 리비전과 타깃에 맞는 Action을 등록한다. workspace_changes의 inputSchema와 bindings를 보고 invoke에 명시적인 값을 전달한다. 채팅은 kind에 배열 타입을 그대로 지정한다. 객체 창에서는 fieldsByType에서 제공되는 같은 타입의 직접 확정 필드를 연결하거나 배열을 직접 입력한다. 창에는 resultSource로 선택한 단일 결과만 전달한다. 결과 적용은 개인 초안이며 사용자가 직접 저장한다.
4. 배열 속성의 변경과 Undo 단위는 필드 전체다. 이 계약은 원소의 인덱스를 안정 ID로 취급하지 않는다. 객체 참조 목록이나 실행 가능한 공급 함수는 문자열 목록과 호환되지 않는다. 기존 선택 객체의 참조 공급 경로는 별도로 사용한다.

Home의 대화 도구, 객체 편집창, 컨텍스트 호출과 일반 객체의 호출 인자는 같은 값 편집기를 사용한다. 선언이 배열이면 ‘＋ 값’으로 항목을 추가한다. 번호를 눌러 행에 초점을 둔 다음 위아래 화살표로 이동하거나 번호를 끌어 순서를 바꾼다. ×는 해당 행만 제거한다. 행이 없을 때는 빈 배열이 전달된다. MCP의 이름 있는 입력은 기존 JSON 형식 그대로 보낸다.

객체 창에서 대화로 가져온 값은 로컬 초안이다. ‘입력만 공유’ 또는 호출을 명시적으로 요청할 때만 개별 도우미가 값을 받는다. 참조 배열은 선택한 제공 함수와 권한 검증을 계속 사용한다.

### 선택 객체를 참조 배열로 전달하기

1. 소유자가 해당 프로젝트에서 Action 사용을 허용하고 대상 Build가 완료되면 workspace_changes에 referenceOwner, selection, revision, target을 함께 보낸다. selection은 소유 객체를 포함한 서로 다른 안정 ID 최대 32개다. 반환된 options의 정확한 function, provider, signature와 해당 입력의 element를 확인한다.
2. referenceArray가 true인 입력은 registerRefs의 pins에 이름으로 지정한다. 각 원소는 현재 선택의 sources에서 element와 returnType이 일치하는 항목을 그대로 담은 {"$reference": …} 형식이다. 단순 ID, 원본 파일, 미확정 값, 다른 객체의 권한을 사용할 수 없다. 같은 소유 객체에는 같은 공급자만 지정한다. 목록은 최대 128개이고 순서와 중복을 유지한다. 참조 배열 입력에는 공급자가 없어도 빈 배열 []도 명시할 수 있다. 생략과 null은 허용하지 않는다. 호출 문맥 전체는 16384바이트까지다.
3. 호출마다 호스트가 대상과 리비전 및 모든 입력을 다시 확인한다. 등록은 공급자를 실행하지 않는다. 실제 호출에서 같은 객체의 공급자는 한 번만 실행하고 생성된 참조는 그 호출에서만 재사용한다. 잘못된 선언은 실행 전에 거부한다. 승인된 코드가 실행 중 실패하면 소비 함수에 잘못된 목록을 전달하지 않는다. 이미 실행된 공급자 코드의 임의 부작용은 자동 복원하지 않는다.
4. 나머지 값 입력은 invoke에서 명시하거나 채팅과 객체 창에서 받는다. 객체 창은 같은 소유 객체의 fieldsByType에 제시된 직접 설정 값 배열만 같은 타입 입력에 연결할 수 있다. 배열 필드에 미저장 변경이 있으면 먼저 저장하거나 취소한다. 필드를 저장하거나 권한이 변경되면 이전 등록을 재사용하지 말고 현재 승인 상태를 다시 확인한다. 참조 공급자 배열은 프로젝트에 저장되는 ID 목록과 별개다.

### 프로젝트에 저장한 참조 목록을 도구에 연결하기

1. workspace_read에서 소비 함수 소유 객체의 직접 설정 필드를 읽는다. collection.kind가 stable-references라면 schema, items와 응답의 version을 확인한다. items의 각 $ref는 프로젝트의 확정 객체 ID다. 목록을 읽었다고 공급자 실행 권한이 생기지 않는다.
2. 소유자가 대상 Build와 도구 사용을 허용한 뒤 workspace_changes에 referenceOwner, revision, target과 소유자 및 목록의 서로 다른 객체 ID를 selection으로 보낸다. referenceArray 입력의 collection.schema와 목록 스키마가 정확히 일치해야 한다. sources에서 owner별로 반환 형식이 맞는 공급자를 직접 고른다.
3. registerRefs에서 해당 입력의 pin에 {"$collection":{"field":"$data:Members","version":0,"suppliers":[]}} 형식을 쓴다. field와 version은 실제 응답으로 대체한다. suppliers에는 서로 다른 객체마다 {"$reference":선택한 sources 행}을 하나씩 넣는다. 호출 순서는 프로젝트에 저장된 목록을 따른다. 중복된 객체의 참조는 그 호출 안에서 재사용한다. 확정 빈 목록이면 suppliers는 빈 배열이며 해당 입력을 위해 추가 객체를 선택할 필요가 없다.
4. 한 입력의 누락·추가·오류만 있어도 등록되지 않는다. 직접 설정한 최상위 필드, 동일 스키마, 한 필드 단위의 수정·Undo를 지원한다. 미지정·상속·하위 경로는 선택할 수 없다. 새 확정 리비전이나 권한 만료 후에는 새 유효 권한과 해당 리비전의 완료된 Build를 확인한 뒤 다시 등록한다. MCP 허용 시간은 기본 15분이고 소유자가 1분으로 줄일 수 있다. 재등록은 호출을 실행하지 않는다.

### 참조 순서만 바꾸는 제안

workspace_read에서 proposalKind가 reference-order이고 collection.canReorder가 true인 경우에만 기존 workspace_stage의 changes로 제안한다. 한 확정 필드의 id, field, version을 그대로 쓰고 value에는 collection.items의 순서만 바꾼 배열 전체를 보낸다. 각 원소의 $ref와 등장 횟수가 일치해야 한다. 다른 객체 추가나 누락은 허용되지 않는다. 해당 필드에 대한 소유자의 검토와 확정이 필요하다. Undo는 한 필드 전체를 복원한다. 이 제안으로 실행 권한이나 참조 공급자가 추가되지는 않는다.

### 확정된 참조 목록에 객체 연결 또는 해제

1. workspace_read로 대상 객체의 목록 필드를 읽는다. collection.canEditMembers가 참일 때만 직접 설정한 목록의 현재 version과 원소의 schema를 사용한다. 이 단계에는 실행 권한이나 Build가 필요하지 않다.
2. 변경 가능한 목록의 collection.choices는 접근 가능한 호환 후보를 최대 64개까지 이름과 ID로 제공한다. 읽기 전용이거나 변경할 수 없으면 후보를 제공하지 않는다. 이름이 같으면 ID로 구분하고, 더 찾으려면 workspace_list의 objectName을 사용한다. workspace_inspect에서 id에 목록 소유자, relationshipTarget에 후보 객체 ID를 넣어 referenceLists의 호환 필드·버전·현재 위치(0부터)·canAdd·canRemove를 확인한다. 대상 객체를 id로 넣고 referenceImpact를 조회하면 읽을 수 있는 현재 사용처와 직전 위치 이력이 구분된다. 이 이력은 삭제 허가가 아니다.
3. workspace_inspect에 소유자 id와 referenceList={"field":"$data:Members","version":0,"items":[{"$ref":"Example::A"},{"$ref":"Example::A"}]}를 보낸다. 예시는 실제 필드, 버전, 순서 및 ID로 바꾼다. 명시된 전체 순서를 검사하고 changes에서 from과 to, 증감 개수, 이 필드의 마지막 연결 제거 여부를 확인한다. 빈 배열은 모든 항목을 해제한다. 원본 객체는 남는다.
4. 같은 id, field, version과 응답의 value를 workspace_stage의 changes 한 건에 쓴다. 소유자가 Home에서 승인해야 적용된다. 최대 128개이며 동시 변경과 Undo는 필드 전체가 한 단위다. 원소별 병합이나 중복 제거를 하지 않는다. 순서만 바꾸는 기존 배열 형식도 유지된다.
5. 객체를 연결해도 실행 공급 함수나 권한은 생기지 않는다. 호출이 필요하면 별도 승인 Build 및 현재 세션의 명시적 공급자 선택이 필요하다.

실행 공급자 사전 확인은 workspace_changes의 referenceOwner, selection, revision, target에 collectionInput={"function":"Example::Read","input":"items","field":"$data:Members","version":1}을 추가한다. 해당 빌드에서 선택한 참조 배열 입력 하나만 검사한다. members의 각 id에 대해 positions와 choices를 확인한다. covered는 모든 서로 다른 원소에 후보가 있는지만 뜻한다. 빈 목록은 필요한 공급자가 0개다. 동작 전체의 등록 성공이나 실행 승인을 뜻하지 않는다. 공급 후보가 없는 객체를 자동 제외하거나 임의의 동명 함수로 대체하지 않는다.

### 새 스키마의 참조 목록

- workspace_inspect로 원소가 될 확정 객체를 확인한다. referenceTarget.listType은 목록 필드의 타입이고 referenceTarget.value는 한 원소다. type은 단일 참조를 지원할 때만 사용한다. 실행 함수의 입력 타입은 별도로 확인한다.
- workspace_stage_object로 새 스키마와 첫 객체를 제안할 때 fieldTypes의 해당 필드에는 listType을, values의 같은 이름에는 value를 순서대로 나열한 배열을 쓴다. 빈 목록은 []로 직접 지정한다. 미지정·null·단순 문자열 ID는 지원하지 않는다. 기존 스키마를 재사용할 때는 objectCreation.fieldTypes를 확인하고 values만 전달한다. 한 목록은 최대 128개이고 전체 필드가 한 편집 단위다.
- 동명 객체를 선택할 때 표시 이름이 같아도 안정 ID를 확인한다. 같은 프로젝트의 확정된 직접 객체와 검증 가능한 스키마만 지원한다. 연결 후에는 대상 스키마의 구조 변경이 제한된다. 액션이나 공급 함수를 자동 생성하지 않는다.
- 승인된 Build 뒤 공개 공급 함수를 쓰려면 workspace_changes의 referenceOwner에 소비 함수가 있는 객체를 지정한다. 별도 객체에 저장된 목록은 collectionInput에 listOwner를 지정하고 등록할 때도 같은 ID를 $collection.listOwner에 넣는다. selection에 함수 소유자, 목록 소유자 및 모든 원소의 ID를 중복 없이 포함한다. 최대 32개다. 목록 version은 workspace_read에서 가져온다. 스키마 일치만으로 실행할 수는 없다. 승인된 공개 공급 함수가 없는 원소는 호출에서 제외하거나 다른 공급자로 대체하지 않는다. 필요한 공개 공급자를 가진 객체를 선택한 뒤 재검사한다.

### 새 객체의 참조 공급 함수

프로젝트에서 Confectory.ObjectModel 팩을 이미 허용했고 직접 선언한 객체의 참조 스키마가 고정된 경우에 사용한다. 현재 프로젝트의 독립 함수 선언 권한과 소유자 검토가 필요하다.

1. workspace_inspect에서 해당 객체 ID의 referenceAuthoring을 확인한다. fields는 공급 함수의 초기화 후보이고 lists는 참조 목록 입력 후보이다. 해당 계약이 없으면 먼저 팩 사용 여부, 직접 생성한 스키마와 객체, 참조 관계 확정 여부, 작성 권한을 확인한다. 개인 초안이나 저장 필드 값을 가져오지 않는다.
2. workspace_stage_function에 현재 revision, 응답의 site, 새 name과 reference를 보낸다. 공급 함수는 다음 형식을 사용한다. owner와 schema는 응답의 전체 ID로 바꾼다.

    {"operation":"supply","owner":"Project::First","schema":"Project::Record","field":"Count","initial":17}

   일반 단일 필드 하나에 int, bool 또는 512자 이내 string 상수를 정확한 타입으로 지정한다. 이 함수는 인수 없이 해당 스키마의 실행 참조를 반환한다. 호출마다 새 인스턴스를 만들며 한 호출 내 같은 객체에는 한 공급자만 선택한다. 객체의 저장값은 변경하지 않는다.
3. 목록 소유 객체에서 같은 도구를 사용한다. schema에는 lists에 표시된 원소 스키마를 넣는다. initial은 생략한다.

    {"operation":"same","owner":"Project::Group","schema":"Project::Record","field":"Members"}

   same은 items와 0부터 시작하는 두 int 인덱스 left, right를 받아 참조 동일성을 bool로 반환한다. 범위를 벗어나면 호출이 실패한다. length는 items만 받아 길이를 int로 반환한다. 선언된 입력은 같은 스키마의 다른 승인 목록에도 사용할 수 있다.
4. 각 제안을 검토한 뒤 소유자가 승인한다. 구현과 제공 관계는 함께 등록된다. 공개 서명과 생성 본문은 고정된다. 실행에는 해당 리비전의 별도 Build, 도구 권한과 호출별 승인이 필요하다. workspace_changes로 referenceOwner와 선택한 객체에 해당하는 공급자를 다시 조회하고 위의 registerRefs 절차로 목록을 연결한다.

## 공동 프로젝트의 객체 View

대상 객체를 `workspace_inspect`로 조회하고 `viewAuthoring`이 있을 때만 `workspace_stage_view`로 메뉴용 창을 제안한다. 현재 scopeId, projectId, revision과 새 로컬 선언명 name, 표시명 title, 정확한 object ID 및 renderer를 보낸다. 대상에 schemaId가 있으면 그 값을 schema로 지정한다. 독립 레이아웃은 도구 명세에 나오는 renderer 중 하나를 고른다.

등록된 의존 팩의 표시 방식을 상속하려면 `workspace_list`에서 종류가 view인 선언을 고르고 `workspace_inspect`로 확인한다. viewTemplate의 id, version, renderer를 각각 template, templateVersion, renderer로 함께 보낸다. 같은 이름이어도 팩이 다르면 별개다. 소유자 승인으로 해당 프로젝트에 객체 연결과 표시 선언만 만든다. 창의 표시 방식은 원본을 참조한다. 시작 화면이나 실행 권한을 바꾸지 않는다.

개인 Action의 registerView, adaptView, rebindView, removeView는 세션 안에서만 사용한다. 공동 View 제안에는 개인 창 식별자, 컨트롤 값, 채팅과 보관함 내용을 넣지 않는다.

### 공동 창의 순서와 객체 연결

`workspace_inspect`의 projectView에서 compose가 허용된 창 ID를 사용한다. 하위 창이 없으면 먼저 workspace_stage_view로 생성하고 승인을 확인한다. workspace_stage_view_layout에 현재 revision, title, layout, children을 보낸다. 신규 선언은 name만, 기존 합성 창 수정은 edit가 허용된 id만 지정한다. children은 순서가 있는 전체 목록이다. 하위 창을 빼도 해당 선언이나 작성 중인 값은 지워지지 않는다.

개별 연결은 workspace_stage_view_target의 id, 현재 대상 from, 새 object, 대상의 schemaId가 있으면 schema와 현재 revision을 지정한다. parents에 있는 모든 상위 창이 같은 선언을 사용한다. 한 곳만 바꿀 때는 새 객체 View를 만들고 그 합성 창의 해당 항목만 교체한다. 각 제안 채택 후 새 revision으로 다시 조회한다. 시작 창, 실행 모듈과 개인 도구는 이 도구로 변경할 수 없다.

### 규격의 기본 구현과 객체별 구현

- workspace_list의 methodAuthoring이 허용하는 팩과 선언 위치를 먼저 확인한다. workspace_inspect의 methodScope로 기능 서명과 사용처를 확인한다.
- workspace_inspect에 규격 또는 객체의 id와 methodSearch를 보낸다. 이름, 팩, 서명, 구현 또는 *로 찾는다. next가 있으면 methodOffset에 넣고 첫 응답의 revision을 methodRevision으로 유지한다. 거절되면 현재 확정 상태를 다시 읽는다.
- 규격의 default는 해당 규격에서 직접 선언한 기능의 기본 구현을 바꾼다. 객체의 attach는 규격을 연결하고 override는 그 객체의 구현만 바꾼다. inherit는 객체별 지정을 해제한다. targets의 common은 공통 본문이고 타깃 이름은 해당 전용 본문이다.
- 선택한 항목에 command가 있을 때만 그 내용을 현재 projectId, scopeId와 함께 workspace_stage_method로 제안한다. 승인 전에는 연결이 바뀌지 않는다. 읽기 전용 범위에서 조회한 결과나 이전 리비전으로 명령을 만들어 보내지 않는다.
