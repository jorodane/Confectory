# 도우미가 개인 편집창을 이용해 확정 객체 계산하기

출발 커밋은 `2dc87cbeb2a4c17eb6f655e31c0dbf2567555f3d`이다. [목업 v923 원본](https://github.com/jorodane/Confectory/blob/52512d88a715cd1e8a59ebdc91c5a0a2b05c1fb6/reference/site-ui/Confectory-v923.zip)의 `dist/app.js`에서 3836–3872행은 함수 입출력 필드의 이름과 타입 및 표시 선택을, 5562–5621행은 작업을 요청할 도우미와 대상의 권한 검사를 보여준다. 목업의 요청은 작업 대기열에 등록된다. 아래 MCP 명령은 엔진에서 이 계약을 활용하기 위해 추가했다.

기존 Home의 개인 편집창은 확정 필드를 함수에 연결해 실행할 수 있었다. 같은 편집창을 만든 도우미는 별도로 속성을 읽고 일반 호출의 입력값을 직접 구성해야 했다. 이제 도우미가 자기 편집창과 구체적인 객체를 지정하면 서버가 저장된 연결을 해석한다. [MCP 사용 순서](../targets/mcp-host/HELPER-KO.md#내-편집창의-연결로-객체-계산-요청하기)를 참고한다.

## 권한과 데이터

- `workspace_changes`의 조회 결과에는 확정 입력의 필드 이름과 버전 및 직접 입력의 타입 명세가 있다. 입력값은 이 조회와 미리보기에서 생략된다.
- `invokeView`는 승인된 빌드와 현재 클라이언트의 등록을 확인한다. 대상은 현재 권한으로 읽을 수 있고 창의 원본과 소유 범위 및 직접 스키마가 같은 객체여야 한다. 필드 연결을 직접 입력으로 덮어쓸 수 없다.
- Home은 요청에 묶인 객체와 입력 출처를 표시한다. 소유자의 전달과 호스트의 실행 승인을 각각 거친다. 일반 MCP 호출처럼 공개 반환값과 명명된 출력이 요청한 클라이언트에 공유된다. 개인 창에서 선택한 표시 항목만으로 반환 범위를 제한하는 방식과 구별해야 한다.
- 편집창을 교체하면 전달 전 요청이 만료된다. 실행 준비부터 종료 전까지는 등록 해제와 교체가 차단된다. 이미 승인되어 완료된 호출은 기존 Action 및 리비전의 유효 기간 안에서 일반 호출과 같은 규칙을 따른다. 이 경로는 사용자 초안이나 Home 창의 호출 기록을 읽지 않으며 게임 팩을 변경하지 않는다.

## 재현

Linux x64, SDK 10.0.401, Chromium 151.0.7922.173에서 저장소 루트 기준으로 실행한다.

```bash
export CONFECTORY_DOTNET="$(command -v dotnet)"
export CONFECTORY_BROWSER=/usr/bin/chromium
dotnet build headless-core/NativeAcceptance -c Release
for section in local-mcp-named-body local-mcp-array local-mcp-view-reuse; do
  dotnet headless-core/NativeAcceptance/bin/Release/net10.0/NativeAcceptance.dll --section="$section" || exit 1
done
```

- `local-mcp-named-body`와 `local-mcp-array`는 빈 패널에서 함수 제안과 확정, 빌드, 개인 채팅과 객체 편집창 구성, 소유자 거절과 실행 승인, 직접 Save와 Undo, 독립 Play 및 오프라인 실행을 확인한다. 확정 Count 2와 화면 초안 9를 구분하며, 한 호출의 두 출력을 두 필드로 제안하는 경로는 미리보기까지만 검사한다.
- `local-mcp-view-reuse`는 다른 스키마로 연결을 바꾸고 요청을 대기시킨 뒤 재연결한다. 작업이 시작되지 않아야 한다. 기존 값만 저장하는 구간에서 최초 게임 DLL 전체와 재빌드 해시를 대조한다. Home의 compiled 수치는 계약 컴파일, 팩 컴파일, 링크의 합이다. 새 프로세스의 첫 빌드와 구분한다.

관리형 Windows 교차 빌드에는 별도 복사본에서 `dotnet build <프로젝트> -c Release -r win-x64 -p:UseAppHost=false -p:AppendRuntimeIdentifierToOutputPath=false -p:PlatformTarget=AnyCPU --self-contained false`를 사용한다. Home의 내장 도구를 찾을 수 있도록 출력 폴더의 RID 접미사를 생략한다. Windows 네이티브 실행, 이전 D3 배포본, 외부 AI와 LAN은 이 검증에 포함되지 않는다.

## 이번 실행 기록

| Linux 집중 시험 | 전체 경과 | 확인 사항 |
|---|---:|---|
| local-mcp-named-body | 138.4초 | Count 2와 직접 입력 -1, 반환 1, bonus 5, active true. 개인 초안 9 보존 |
| local-mcp-array | 120.2초 | 직접 입력 [1, -1]에서 동일한 결과. 배열 타입과 길이 검사 |
| local-mcp-view-reuse | 190.2초 | 재연결 시 전달 전 호출 만료. r3에서 r4로 값 저장 후 게임 DLL 9개 해시 일치, 컴파일 및 링크 0건 |

세 시험 모두 생략 항목과 잔여 자식 프로세스가 0이었다. 두 Play 시험에서 점수는 2 → 4 → 12 → 14, 오프라인 역순 입력은 2 → 6 → 8이었다. 창을 닫은 뒤 Home이 완료 상태가 되기까지 각각 2.032초와 1.669초가 걸렸다. 두 기록 모두 종료 대상은 해당 실행 그룹이며 Forced가 true였다. 이 수치는 성능 비교용이 아니다.

Confectory.Mcp, LocalWebProbe, NativeAcceptance의 관리형 교차 빌드는 경고와 오류 없이 통과했다. 세 deps.json의 runtimeTarget에서 win-x64를 확인했다.
