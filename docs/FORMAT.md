# Declaration format and target protocol

This is a dedicated structure language, not XML, JSON pack data or a new general-purpose programming language. UTF-8 `.cproj`, `.cpack` and `.celem` files support `//` comments, quoted JSON strings and semicolon-terminated statements. Identifiers currently use ASCII letters, digits and underscores; namespaces additionally use dots. Cross-pack references always use `Namespace::Element`.

## Manifests and locations

```text
project Example.App version "0.1.0" {
    standalone true;
    entry Example.App::Main;
    registry Example.Api "../api/pack.cpack";
    registry Example.Provider "../provider/pack.cpack";
    registry Confectory.Build.DotNet "../../targets/dotnet/pack.cpack";
    dependency Example.Api version "0.1.0";
    dependency Example.Provider version "0.1.0";
    dependency Confectory.Build.DotNet version "0.1.0";
    target portable Confectory.Build.DotNet::Portable;
    element Main function "main.celem";
    element MainBody implementation "main_body.celem";
    // always Example.App::Extra;
}
```

A regular `pack Namespace version "..." { ... }` has dependency and element declarations but no project registry, target selection or entry. The namespace is the pack ID in this first format. Registry paths locate selected packs; they do not author a function/object connection. All element/body/tool locations stay inside their owning pack, including symlink resolution. A ProjectPack may locate external selected pack directories.

New ProjectPack filenames use `.cproj`; legacy `.cpack` ProjectPacks remain valid. `standalone true;` / `standalone false;` explicitly declare independent execution capability for either kind. Legacy omission defaults to a ProjectPack with an entry being standalone, and plain packs being nonstandalone. Opening/editing never requires standalone capability; target/tool/native readiness is separately assessed by host roles and actual explicit build/run. A true plain pack still requires ProjectPack composition. See [desktop file entry](PROJECT_FILE_ENTRY.md).

An entry must be a function with `() -> int` (exit status) or `() -> void`. Target mappings refer to `buildtarget` elements. `always` adds a validated root, not an exception to uniqueness or contract checking. Build traversal reads the linked graph; `validate` additionally inspects every registered declaration for otherwise-unreached errors, without compiling unused bodies.

## Functions and C# bodies

```text
function Example.Api::Greeting (string name) -> string {
    description "A greeting contract with no required implementation provider at authoring time";
}

implementation Example.Provider::GreetingBody
    for Example.Api::Greeting (string name) -> string {
    body common "greeting.csbody";
    body linux "greeting_linux.csbody";
}

function Example.App::Main () -> int {
    provide Example.App::Main with Example.App::MainBody;
    provide Example.Api::Greeting with Example.Provider::GreetingBody;
}

implementation Example.App::MainBody for Example.App::Main () -> int {
    import Example.Api::Greeting as Greeting (string) -> string;
    body common "main.csbody";
}
```

`main.csbody` contains ordinary C# statements:

```csharp
Console.WriteLine(calls.Greeting.Invoke("Confectory"));
return 0;
```

Generated imports expose typed interfaces, not provider classes. Parameter/import names are C# identifiers; `calls` is reserved for the generated imports object. Public signatures support primitive types and one-dimensional arrays. No author-supplied implementation DLL references, raw C# class declarations, asynchronous/generic signatures or implicit conversions between declared contracts are supported. C# within the selected body is type-checked by the target compiler; a broken target body does not fall back to common.

## Modules, inheritance and references

```text
module Example.App::Greeter {
    require Example.Api::Greeting (string) -> string;
    default Example.Api::Greeting with Example.Provider::GreetingBody;
    // include Example.App::AnotherModule;
}

object Example.App::Base {
    module Example.App::Greeter;
    value enabled = true;
    provide Example.Api::Greeting with Example.Provider::GreetingBody;
}

object Example.App::Child extends Example.App::Base {
    value enabled = false;
    value label = "";
    value count = 0;
    use object Example.App::Related;
}
```

`extends` accepts exactly one parent of the same kind. Fields omitted by the child inherit; explicit values and function bindings override, and new fields append. Module registrations/references compose without an implicit deletion operation. Effective values/bindings retain their declaration origin, including that origin's direct dependencies and owned body paths. Parent and sibling source models remain unchanged.

`use kind ID;` is an ordinary dependency/reference edge; `contain kind ID;` is a structural inclusion edge. `category`, `concept`, `schema`, `object`, `view` and `stage` use these same ownership/reference primitives, without implementing their future runtime/editor interpretation. Inheritance, containment and module inclusion must not cycle. Ordinary references and function calls can cycle.

Modules gather required functions and other modules. Functions retain independent IDs. An effective explicit binding (including an inherited one) wins over defaults; otherwise a unique default is required. Distinct provider IDs conflict. Repeated paths to the same provider ID count once. The independently declared function's own explicit provider applies when the consuming scope has no explicit binding. Selected implementations always match the required function identity and signature.

For a specific consumer scope, write an import such as:

```text
import Example.Api::Greeting as Greeting (string) -> string in Example.App::Child;
```

Without `in`, calls resolve in the current consumer scope. The final linker creates different typed adapters when independent objects bind the same function differently. It does not make global runtime state or infer object lifetimes.

An implementation reached directly through `always`, `use implementation`, `contain implementation`, or a module's implementation edge is selected, contract-validated, compiled and packaged, together with its declared import closure. A root `always` implementation has no implicit consumer: imports must specify `in Namespace::Consumer`, otherwise `IMPLEMENTATION_SCOPE` rejects it. Direct edges from a consumer or its module carry that consumer's binding scope. An inherited implementation parent supplies declaration metadata; inheritance alone does not select its DLL.

Compilation/cache units are individual implementations owned by a pack. Local checking compiles every implementation in that pack against public contracts; a final build selects only its graph. Each pack result exposes all `assemblies` and an ID-keyed `implementationArtifacts` map. Legacy `assembly`/`reference` refer only to the first selected implementation. Public catalog entries identify each implementation's DLL. `compiledPacks` means at least one owned implementation compiled; `compiledImplementations` identifies exact units and `targetInvocations` counts provider operations. The `compile-pack` operation is invoked once per implementation with one generated source.

## Build-target tool protocol

```text
buildtarget Confectory.Build.DotNet::Portable {
    tool "bin/Release/net8.0/Confectory.Build.DotNet.dll";
    option mode "portable";
}
```

Tools are executable owned files. A `.dll` tool is launched using `CONFECTORY_DOTNET`, the current .NET host, `DOTNET_ROOT`, or `dotnet` on PATH; other files are launched directly. The bundled target tool is built by `dotnet build Confectory.sln -c Release`. The core hashes its executable plus adjacent `.deps.json`/`.runtimeconfig.json` files; tools must fingerprint any further implementation dependencies. Requests use protocol `1` and one JSON object on stdin. Return one JSON object on stdout. Errors have `{"protocol":1,"ok":false,"error":"..."}` and a nonzero process exit status. The tool is a trusted compiler/packager, not a sandbox.

| Operation | Core supplies | Tool returns |
| --- | --- | --- |
| `fingerprint` | Target key and options | `fingerprint` covering compiler, references, tool settings and relevant host/runtime inputs |
| `compile-contract` | Generated source paths, name, output root and references | `artifacts.assembly` (interface definitions) and `artifacts.reference` (compile-time image) |
| `compile-pack` | Owned generated sources and public contract reference images | At least `artifacts.assembly`; no consumer implementation references |
| `link` | Actual generated bindings, executable contract/provider assemblies, catalog resource and output root | `artifacts.application`, preserved `artifacts.publicCatalog`, other package files and executable `run` array |

Every artifact must exist beneath the requested output root. Cache records hash all returned local artifacts. Final packaging copies executable contract assemblies, not reference-only images. The current .NET pack calls SDK `csc.dll` directly, emits .NET 8 runtime configuration, copies dependencies and optionally creates a Linux launcher. None of those compiler/package decisions lives in `src/Confectory.Core/Build.cs`.

## Public linkage catalog

Each successful result includes `public-linkage.json` with format version, ABI version, qualified entry/element IDs, linked pack versions, function signatures and generated interface mappings, actual provider mappings, selected target/common bodies, inheritance/metadata provenance and per-scope bindings. The catalog contains no absolute source paths. It describes `linked-elements`, not every unlinked project declaration, and grants no external mod inheritance rights. `coreProvidesRuntimeModLoader: false` describes the core boundary; it does not inspect or classify arbitrary user C# or negotiate loader-pack capabilities. Complete authoring exports and runtime loading remain separate pack responsibilities in [the mod extension requirement](MOD_EXTENSION_BOUNDARY.md).

Final builds record `modsEnabled` (default false) in the report and catalog. The reserved object metadata statement `value externalModInheritanceAllowed = true;` opts in only the declaring object. Each linked object has a direct Boolean `externalModInheritanceAllowed` catalog field, false by default. The flag never flows through `extends` and never changes visibility or ordinary inheritance. Both modes retain `coreProvidesRuntimeModLoader: false`. See the [compile-time contract](MOD_EXTENSION_BOUNDARY.md#current-compile-time-contract).

Reference: Microsoft documents [reference assemblies](https://learn.microsoft.com/en-us/dotnet/standard/assembly/reference-assemblies) and [C# compiler output options](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/output). This implementation keeps reference-only images separate from executable interface assemblies.

## Opt-in feature Blueprint source

An implementation may explicitly use `blueprint common "main.graph.json";` (or a specific target) instead of `body` for that target. Both statements occupy the same unique target slot and retain normal target/common selection. Existing `body` syntax and sources keep their meaning. No project is converted on open/build.

Graph schema 1/profile `sync-acyclic-v1` owns a qualified feature, canonical external contract hash, node definitions, entry, execution edges and typed exits. Code nodes point to separate JSON records `{schema:1,node,definitionHash,source}`; `source` is the complete independent C# function body. Call nodes reference existing features. Required typed imports stay explicit in the implementation declaration and pass the ordinary dependency/provider resolver. [Runnable example](../examples/feature-blueprint/README.md).

Assembly validates definitions, stale/missing implementations, ports, acyclic execution and values available on every incoming path. It emits static independent node functions with explicit typed imports, execution entry and source maps. Node body syntax/isolation and the final C# are validated by the selected compiler. Final C# lives only in generated artifact storage, and a build receipt pins graph/node/contracts, generator, target and compiler identity. Failed builds retain the prior successful receipt. Currently only the .NET compiler advertises this profile; this is not a native-device or behavior-validation claim.

Graph/node source kinds are `blueprint`/`blueprint-node` in owned workspace metadata. They use source CAS, durable drafts and compiler-backed Confirm. A node-specific Worker uses `DevelopmentTools.OpenNode` and cannot acquire another node, graph topology or generated C# through that capability. Loop/async/exception routing at graph level remains outside this versioned profile; code inside a node retains ordinary C# semantics.

노드 정의 조회는 topology 연결 완료와 분리한다. 연결 전 노드도 자신의 의도·입출력·계약으로 준비할 수 있으며, 실행 시에는 entry에서 도달하는 노드와 값 경로를 검증한다. compiler 진단 marker는 기능 ID·노드 ID·본문/정의 해시를 포함하고 원본 경로·JSON 위치·본문 줄/열로 대응한다. 일반 `check` 결과에도 컴파일된 Blueprint 증거가 포함된다.

## 정보 종류 정의

`enum Example.App::Mood {}`는 항목 ID를 값으로 사용하는 정보 종류다. 실행 분기 `executionEnum`과 C# 정수 enum은 별도 계약이다. 항목은 별도 `.celem`/manifest locator를 만들지 않으며 정의 안의 안정된 ID·표시명·선택 아이콘으로 저장한다. 기존 metadata 형식의 예는 다음과 같다.

```text
enum Example.App::Mood {
    value editorEnumProfile = "nominal-members-v1";
    value editorEnumValues = "[{\"id\":\"stable-ready\",\"name\":\"준비 됨\",\"icon\":\"★\"}]";
}
```

행 순서는 정수 값으로 변환하지 않는다. 종류는 상속/실행/모듈 계약을 갖지 않는다. 알려지지 않은 profile은 자동 변환하지 않는다. 구버전 parser의 새 문법 하위 호환은 제공하지 않는다. 정의와 항목의 최초 지원 경계는 [종류 정의 검증](VALIDATION_V666_INFORMATION_ENUM.md)에 기록한다.

속성은 `field Mood single enum Example.App::Mood;`로 종류 owner를 명시하고, `data Mood = "stable-item-id";`로 해당 항목 ID 문자열을 저장한다. `multiple`은 항목 ID 문자열 배열이다. 정보 기본값은 기존 `editorInformationDefaults="typed-json-v1"`와 `editorFieldDefault_Mood="\"stable-item-id\""`를 사용한다. 빈 문자열은 미선택 상태다. 다른 표시명·숫자를 항목 ID로 추정하지 않으며 없는 ID는 schema 검증에서 거절한다. 항목 이름/순서를 바꾸어도 저장된 선택 ID는 유지된다. 사용 중 ID를 제거해 값/기본값이 무효가 되는 후보는 전체 미적용한다. 함수/C# ABI 및 실행용 property 노드의 종류 표현은 아직 연결하지 않았고 CLR 타입을 추정하지 않는다. [속성 값/기본값 지원 경계](VALIDATION_V666_INFORMATION_ENUM_VALUES.md)를 참조한다.
