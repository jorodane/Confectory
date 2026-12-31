# Golemancer’s Factory · 첫 공방

예전 [Golemancer 프로젝트](https://github.com/jorodane/The-Golemancer-s-Factory/blob/HEAD/ConfectoryProjects/Golemancer/README.md)의 목재 수확과 골렘 조립을 작은 독립 예제로 구성했다. 목재 3개로 골렘 1기를 만드는 비용은 이번 시험용으로 정했다. 이전 [Foundation 팩](https://github.com/jorodane/The-Golemancer-s-Factory/blob/HEAD/ConfectoryProjects/Golemancer/Content/Packs/00.Foundation/pack.xml)의 DLL, 데이터, 저장 파일은 사용하지 않는다.

## 제작

1. 이 소스 트리의 예제 위치를 유지한다. project.cpack이 상대 경로로 참조하는 공용 팩과 빌더가 필요하다. 별도 시험 복사본을 사용한다. 시작 시 Entry는 빈 본문이며 프로젝트가 의존하는 Golemancer.Craft 버전 1은 조립 기능만 제공한다.
2. Home 소유자가 해당 프로젝트용 로컬 MCP에 변경 제안을 허용한다. author.py의 proposal에 workspace_list의 최신 응답을 전달한다. 반환된 도구와 인수에 현재 연결의 projectId와 scopeId를 넣어 호출한다. 한 제안을 Home에서 검토·승인한 다음 다시 조회한다. 승인한 단계는 각각 확정되며 다음 단계 취소로 사라지지 않는다.
3. 순서대로 Mill 화면과 채집 버튼, Units, Ok, 조립 버튼을 만든다. None이 반환되면 배치를 확인하고 명시적으로 Build와 Run을 실행한다. 이 모듈은 연결·승인·실행을 대신하지 않는다.

## 플레이와 수정

- Enter 또는 목재 채집을 누르면 Wood가 기본 2씩 증가한다. Space 또는 골렘 조립을 누르면 Assemble이 현재 Wood와 Units를 읽는다. 반환값은 골렘 수, remaining은 남은 목재, made는 직전 조립 성공 여부다. 재료가 부족하면 수량을 유지하며 성공 표시를 끈다. 새 Play는 초기값에서 시작한다.
- Finder에서 Golemancer.Workshop::Widget__Mill을 찾아 선택하고 UIOrder 배치를 연다. 목재 채집을 선택해 입력·결과 편집에서 step을 2에서 3으로 수정한다. 초안에 적용 후 배치 변경 저장을 누른다. 배치 Undo로 2를 복원할 수 있다. 다시 Build와 Run을 승인하면 새 값이 적용된다.
- 골렘 조립의 입력·결과 편집에서 Golemancer.Craft::Assemble, 두 입력과 세 결과 대상을 확인할 수 있다. 조립 비용과 검증은 craft/Workbench.csbody에 있다. 새로운 화면 추가와 3D 조작은 이 예제의 범위에 포함하지 않았다.
