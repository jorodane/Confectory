# MeshBinding 0.1.0

Home → Finder → 시각 → Mesh에서 확정 OBJ 목록을 불러온다. 기존 Part와 레이어를 선택하고 ‘기준 자세 대상 뼈대’에서 원본 또는 저장한 변형을 고른다. 대상을 바꿀 때마다 관절 ID를 다시 선택한다. 원본과 변형의 정면·측면, 첫 정점 좌표를 확인한다. 변형이 비어 있으면 먼저 뼈대 변형 문서를 저장해야 한다.

‘관절·외형·변환 적용’은 선택한 레이어를 개인 초안에만 반영한다. Part 저장을 눌러 확정한다. 되돌리기도 직전 Part 문서를 초안으로 불러오므로 확인 후 저장한다. 원본·변형이 달라졌다면 확정 목록을 다시 불러와 검토한다.

## 필요한 프로젝트 선언

현재 MeshAuthoring과 BoneVariant의 공급자 및 직접 소유한 Rig·Render·Parts 한 세트와 하나 이상의 저장된 변형이 필요하다. 소유자가 Home에서 새로 만든 변형도 확정 목록을 다시 불러와 사용할 수 있다. 변형이 여러 개일 때는 대상 목록에서 표시 이름 옆의 전체 선언 ID를 확인한다. 변형을 고르면 선택한 변형과 원본을 비교한다. 원본을 고른 경우에는 여러 변형 중 하나를 자동 선택하지 않는다. 원본 뼈대와 변형 준비 방법은 packs/bone-variant/README.md에 있다. 기존 팩이나 저장 문서는 자동으로 갱신하지 않는다. 프로젝트 매니페스트에 다음 두 선언을 추가한다.

```
registry Confectory.MeshBinding "packs/mesh-binding/pack.cpack";
dependency Confectory.MeshBinding version "0.1.0";
```

독립 실행에 사용할 때는 기존 Plan, Assemble, Attach, ResolveBind 및 RigMotion 공급자를 유지하고 진입 함수에 다음 공급자를 지정한다.

```
provide Confectory.MeshBinding::BindLayer with Confectory.MeshBinding::BindLayerBody;
```

사용할 구현에 다음을 선언한다.

```
import Confectory.MeshBinding::BindLayer as BindLayer (string,string,string,string,string,string,string) -> string;
```

`calls.BindLayer.Invoke(sourceId,skeleton,variantId,variant,document,layerId,sources)`에 원본 선언 전체 ID와 문서, 변형 선언 전체 ID와 문서, Part 문서, 정확한 레이어 ID, 해당 레이어의 OBJ 하나만 포함한 JSON 객체를 전달한다. 여러 변형을 쓰는 경우 각 레이어의 targetBone과 정확히 같은 선언 ID 및 그 선언의 확정 문서를 사용한다. OBJ 키는 자료 ID이고 값은 BOM까지 보존한 UTF-8 원문이다. 승인된 자료의 해시를 검사한다. 결과는 선택된 targetBone, 기준 자세 pose, 변환된 attachment다. NativeAcceptance/MeshBind.cs의 create-variant 시험은 처음에 변형 문서가 하나도 없는 프로젝트에서 출발한다. 두 변형을 생성한 후 승인 실행의 public-linkage.json에서 각 레이어의 targetBone ID로 해당 변형의 document를 찾아 호출한다.

레이어의 targetBone은 선택한 선언의 전체 ID다. joint는 원본에 존재하는 관절 ID를 유지한다. ‘기존 동작 부착만’을 선택하면 targetBone을 기록하지 않는다. 이때 기존처럼 동작의 전체 키에서 Assemble을 사용한다. 대상이 있는 레이어에도 동작 샘플링은 기존 전체 키를 사용한다. BindLayer는 기준 자세를 비교하고 사용할 때만 호출하며, 키에 추가 변형을 곱하거나 관절을 자동으로 대응시키지 않는다.
