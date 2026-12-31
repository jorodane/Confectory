# 객체 메뉴에서 개인 편집창과 도우미 대화 연결하기

## 목업에서 실제 프로젝트로

[목업 v923](https://github.com/jorodane/Confectory/blob/52512d88a715cd1e8a59ebdc91c5a0a2b05c1fb6/reference/site-ui/Confectory-v923.zip)의 `dist/app.js`에서 객체 메뉴와 함수 폼은 3051–3052행, 함수 입출력 명세는 3836–3872행, 대상과 도우미의 권한 검사는 5562–5621행에 있다. 출발 커밋 `a1b32d858da2123ab6146f7079ec541c075225e9`에서 도우미는 개인 창을 등록하고 `invokeView`로 호출할 수 있었다. 그러나 Finder의 일반 객체 메뉴에는 그 창을 배치할 수 없었고 대화에 같은 입력을 다시 써야 했다.

이번에 추가한 세션 메뉴는 기존 함수와 창의 명세를 그대로 사용한다. 도우미의 제안 방식은 [MCP 안내](../targets/mcp-host/HELPER-KO.md#객체에서-도우미의-편집창과-대화-도구-함께-쓰기)에 있다.

## 소유자 화면

- Home의 도우미 대화에서 메뉴 이름, 연결할 스키마, 속성과 직접 입력의 구분, 주 출력의 초안 대상, 표시 전용 출력을 검토한다. 메뉴 승인과 실행 승인은 별개다.
- Finder에서 단일 객체의 **기능…** 메뉴를 열고 **개인 · 도우미 이름 · 명령 이름**을 선택한다. 동일한 소유 범위, 스키마, 권한, 확정 버전을 확인한 창만 표시한다.
- 편집창에서 바로 실행을 요청할 수 있다. 또는 **대화에서 입력 검토**를 눌러 현재 대화 입력과 객체 값을 비교한다. **로컬 입력 바꾸기**는 대화의 입력란만 채운다. 도우미에게 보내려면 따로 공유한다. 호출 결과에서 연결한 값을 초안에 적용해도 저장은 별도다.
- 메뉴의 교체 승인과 해제, 원본 창 변경, 대화 패널 변경은 이전 승인을 무효화한다. 기존 창의 독립적인 사용 권한은 따로 관리한다. 세션 메뉴를 프로젝트 선언, 공용 팩 또는 개인 도구 보관함에 저장하지 않는다.

## 재현 방법

저장소 루트에서 Linux용 .NET SDK 10.0.401과 Chromium 151.0.7922.173을 사용했다.

```bash
export CONFECTORY_DOTNET="$(command -v dotnet)"
export CONFECTORY_BROWSER=/usr/bin/chromium
dotnet build headless-core/NativeAcceptance -c Release
for section in local-mcp-named-body local-mcp-array local-mcp-view-reuse worker-dependencies local-mcp-linked; do
  dotnet headless-core/NativeAcceptance/bin/Release/net10.0/NativeAcceptance.dll --section="$section" || exit 1
done
```

설치된 외부 AI 서비스 없이 로컬 MCP 클라이언트가 도우미 역할을 한다. 주 시험은 빈 프로젝트에서 스키마와 함수를 정의하고 Home과 독립 Play를 사용한다. 별도 `worker-dependencies` 시험은 두 작업자의 변경 범위와 충돌을 확인한다.

## 확인 결과와 범위

- 정수와 배열 시험 모두 메뉴 거절과 승인, 이름 교체, 출력 편집 후 재승인, 해제 뒤 열린 창의 요청 거절을 확인했다. 대화 로컬 입력 987654와 마지막 공유값 5를 구분했다. 확정값 2를 로컬에 적용해도 공유값은 5였고, 입력만 공유한 뒤 2가 됐다. 계산 결과 9를 초안에 적용하고도 별도 MCP 호출은 확정값 2를 읽었다.
- 두 시험 모두 소유자 직접 저장과 실행, 도우미 제안 검토, 호스트 실행 승인, 재시작 후 독립 Play에서 점수 2 → 4 → 12 → 14, 오프라인 실행을 확인했다. 창을 닫은 뒤 런타임과 실행기가 사라졌다. 두 종료 기록의 프로세스 그룹 정리에 `Forced=true`가 기록됐다.
- 창 재사용 시험 r3 → r4와 연결 시험 r4 → r5에서 각각 값만 바꿔 저장했다. 두 경우 모두 게임 DLL 9개의 SHA-256이 변경 전과 일치했다. 계약 컴파일, 팩 컴파일, 링크 호출의 합은 0이었다. 별도 재시작 시험의 새 빌드에서는 9개를 다시 컴파일했다.
- 다섯 시험 모두 종료 후 남은 Linux 자식 프로세스가 0개였다. 1분 권한 만료 후 결과 재조회, 같은 연결 재생성, 파생 호출은 모두 거절됐다.
- 별도 복사본에서 Confectory.Mcp, LocalWebProbe, NativeAcceptance의 .NET 10 관리형 교차 빌드와 각 deps.json의 `win-x64` 대상을 확인했다. 사용한 옵션은 `-c Release -r win-x64 -p:AppendRuntimeIdentifierToOutputPath=false -p:UseAppHost=false -p:PlatformTarget=AnyCPU --self-contained false --disable-build-servers -m:1`이다.
- 실제 Windows 실행 및 D3 사용자 실기, 외부 AI와 LAN 연결은 이번 검증 범위에 포함되지 않는다.
