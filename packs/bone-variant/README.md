# BoneVariant 0.1.0

Home의 시각 Finder에서 별도로 관리하는 기준 자세 변형이다. 기존 프로젝트를 열 때 빈 문서를 자동으로 추가하지 않는다. 사용하려면 현재 RigMotion 및 RenderAuthoring의 직접 소유 Rig/Render 한 쌍이 있는 프로젝트에 다음 선언을 준비한다. 아래 예시의 Example.RigAsset은 실제 프로젝트 네임스페이스에 맞춘다.

## Home에서 새 변형 만들기

현재 BoneVariant 공급자가 등록되어 있고 일반 프로젝트 선언을 만들 수 있는 프로젝트라면 빈 변형 문서가 없어도 된다. 프로젝트 소유자가 로컬 Home에서 Finder → 시각 → 뼈대 → 원본의 ‘변형 만들기’를 누른 뒤 생성 위치를 ‘새 문서 · 원본 프로젝트’로 선택한다. 이름을 입력하고 관절 편집에서 확정 원본의 기준 자세를 조절한다. ‘새 변형 저장’ 전에는 취소할 수 있다.

저장하면 프로젝트 선언 ID와 문서를 같은 저널 변경으로 확정한다. 승인 빌드에서만 프로젝트의 작업 사본에 object 파일과 element 및 always 선언을 함께 구성한다. 외부 팩이나 사용자 소스 파일은 수정하지 않는다. 이름이 같아도 별도 ID를 발급한다. ‘직전 변형 변경 되돌리기’ 후 저장하면 첫 저장의 내용은 비울 수 있다. 선언과 ID는 남으며, 확정 Mesh가 사용하는 변형은 비울 수 없다.

새 문서 생성은 일반 선언 생성이 허용된 원본 프로젝트에 한한다. 기존 생성 기준이 되는 프로젝트 직접 소유의 루트 객체가 필요하다. 시각 분류를 새로 만들거나 다른 팩을 자동 등록하지 않는다. 등록된 공급자 없이는 만들 수 없다.

## 팩 등록과 선택적 기존 문서 준비

프로젝트 매니페스트에서 첫 두 행은 공급자 등록과 의존성이다. 마지막 두 행은 빈 선언을 미리 넣는 경우에만 쓴다.

```
registry Confectory.BoneVariant "packs/bone-variant/pack.cpack";
dependency Confectory.BoneVariant version "0.1.0";
element Variant object "Variant.celem";
always Example.RigAsset::Variant;
```

Variant.celem의 빈 선언

```
object Example.RigAsset::Variant extends Confectory.BoneVariant::VariantDocument { value document = ""; }
```

한 프로젝트에서 하나의 확인된 원본과 프로젝트가 직접 소유하는 여러 변형 문서를 지원한다. 예를 들어 두 번째 변형은 위 매니페스트에 `element VariantB object "VariantB.celem";` 및 `always Example.RigAsset::VariantB;`를 추가하고 VariantB.celem에서 위와 같은 빈 문서를 `Example.RigAsset::VariantB` ID로 선언한다. 기존 선언을 복사할 때는 파일과 ID가 서로 달라야 한다.

Home → Finder → 시각 → 뼈대 → 원본 행의 ‘변형 만들기’에서 빈 문서를 선택한다. 관절 편집에서 표시 이름을 입력하고 기준 자세의 관절 값을 조절한 뒤 변형 초안에 적용하고 문서를 저장한다. 같은 이름도 전체 ID로 구분한다. 빈 문서가 없으면 기존 자료를 덮어쓰지 않는다. 이 경로에서는 선택한 문서만 변경한다.

다른 공급자나 편집 가능한 공급자 팩에는 편집기를 연결하지 않는다. Finder → 시각 → 뼈대 변형에서 문서를 연 뒤 관절을 고르고 값을 조정한다. ‘변형 초안에 적용’ 다음에 문서 저장을 눌러야 확정된다. ‘직전 변형 변경 되돌리기’도 초안을 복원하므로 다시 저장한다. 빈 문자열은 변형을 만들기 전 상태다.

v1 문서는 schemaVersion 1, baseBoneId(원본 선언 전체 ID), rigId(Rig 내부 ID), boneOverrides(관절 ID별 완전한 bind 변환)를 담는다. 현재 공급자는 선택 속성 name(표시 이름, 양끝 공백과 제어 문자가 없는 1~80자)을 읽을 수 있다. 이름을 연결 키로 쓰지 않는다. 이전 공급자는 단일 문서와 기존 네 속성만 사용한다. 관절 이름과 부모는 원본에서 읽는다. 회전 xyzw와 크기·이동의 제약은 RigMotion.Validate를 그대로 따른다. 초기화하면 해당 관절의 재정의만 지운다.

실행 프로젝트에서는 기존 RigMotion.Validate와 Command의 공급자를 유지하고, 기존 Variant 선언을 직접 쓰는 예에서는 진입 함수에 다음을 명시한다. Home이 만든 변형은 빌드 시 항상 포함되므로 고정된 Variant ID를 가정하지 말고 레이어의 targetBone으로 찾는다.

```
use object Example.RigAsset::Variant;
provide Confectory.BoneVariant::ResolveBind with Confectory.BoneVariant::ResolveBindBody;
```

사용할 구현에 `import Confectory.BoneVariant::ResolveBind as ResolveBind (string, string, string) -> string;`을 선언한다. `calls.ResolveBind.Invoke(sourceId, skeleton, variant)`에 실제 원본 선언 ID, 그 선언의 확정 document, 변형의 확정 document를 순서대로 전달하면 기준 자세를 합성한 Rig 사본을 돌려준다. 빈 문서일 때는 검증된 원본을 돌려준다. 원본 ID와 관절 ID가 일치해야 한다. 실제 실행 예는 NativeAcceptance/RigVariant.cs에 있다.

기존 키는 모든 관절의 자세를 지정한다. 이 함수는 키, 보간, Part, 그림 또는 Mesh 연결을 바꾸지 않는다. 길이, 변형의 재상속, 자동 리타기팅과 스키닝은 지원하지 않는다.
