# Core requirements and current evidence

Source baseline: e1a1fa48. The main specifications used for this slice are
[FORMAT](../docs/FORMAT.md), [requirement/test map](../docs/REQUIREMENT_TEST_MAP.md),
[pack DLL boundaries](../docs/PACK_DLL_BOUNDARIES.md),
[information structs](../docs/V666_INFORMATION_STRUCTS.md),
[module CLR contracts](../docs/V666_MODULE_NOMINAL.md),
[mod extension boundary](../docs/MOD_EXTENSION_BOUNDARY.md), and the recently
clarified separation of owner Save, explicit compile and execution.

| Requirement | Implemented and exercised in the new core | Pending |
| --- | --- | --- |
| CORE01, DECL01 | Persisted pack declarations, version, project selection, entry, explicit provider/target. | The independent format remains JSON; optional LegacyFormat adapter reads actual structure syntax, project/pack distinction and registration paths. Only direct existing scalar source write-back on Linux is supported; full native-source write-back is deferred. Entry uses the fixed data/argument ABI instead of legacy `() -> int/void`. |
| ID01, LINK01 | Qualified element IDs, namespace uniqueness, duplicate ID rejection, direct dependency/version checks, provider-function identity and target checks. Same local function ID in two namespaces runs independently. | Complete resolver, all legacy kinds, locator/path validation, version-compatibility warnings (this slice requires exact version or `*`). |
| CONTRACT01/02, nominal types | Separate selected nominal/function contract DLL per owning pack in the compiled closure. Distinct information structs for equal shapes, long-based kind enum, module interface accepting nominal input, function-specific interface extends fixed typed ABI. Actual compiled implementation invokes the module interface. | Full general parameter/return/ref/out/array contracts, contract-only check without provider, automatic info value transport from typed named objects, compound information, general generated imports, reference DLLs. |
| MODULE01/02, INHERIT01, CYCLE01 | Nominal module interface with typed methods; explicit provider selection. Cross-pack contract-generation dependency cycles rejected. | Legacy module require/include/default precedence, scoped overrides, inheritance, containment, reference cycles and runtime object references. Category/navigation independent from inheritance remains a requirement. |
| TARGET01, TOOL01 | Target-specific body wins, missing target body falls back to common, missing both rejected, invalid selected body never falls back. Real Roslyn compiler with fingerprint and diagnostics. | General build-target role protocol, packaging/link launcher, native runtime targets. Windows-labelled selection is metadata only until native validation. |
| GRAPH01, VERSION01 | Walk explicit nominal uses and their method-signature closure. Registered namespace without dependency is rejected. | Full entry usage/call graph, always-include, version conflict/warning model and general provider resolution. Raw C# is trusted; compiler refs include transitive contract closure and do not enforce direct dependency policy against arbitrary C# type references. |
| LOCAL01–03, CACHE01 | Exact source/body target/contract pack/build-tool keys and integrity checks. Warm compile 0, data edit 0, provider body edit rebuilds one implementation, changed information shape rebuilds its contract pack, dependent module contract pack and implementation. Corrupt implementation is rejected before load and rebuilt on explicit compile. | Coalescing all selected providers per physical implementation pack as specified in PACK_DLL_BOUNDARIES, complete dependency-sensitive closure, whole project build/link and reference assembly ABI compatibility. |
| Owner Save, reopen | Typed shared and instance-private fields, per-owner same-name different-type values; ordinary value/definition/source Save zero compiler and dynamic artifact loads. CAS revision and single writer, persisted data and receipts reopened without load. | LegacyFormat verifies ownership and existing direct scalar values and preserves byte-exact candidate declarations in an explicit separate overlay. Separate Linux direct single-literal Save uses exact revision, cooperative source lock, validated atomic replacement and reopen. Noncooperative writers and Windows direct Save are unsupported. Schema/object creation and migration, general multi-file source transactions, Undo and power-loss recovery remain deferred. |
| SCOPE01 | Separate GUI/network-free API library; precompiled behavior pack is independent and consumes two instance snapshots. Both compile and execution explicit. | Existing editor migration and production adapter. |
| META01/MOD01–06 | Versioned per-artifact catalog lists function/provider IDs, generated contract type/assembly maps, selected target and body, `CoreProvidesRuntimeModLoader=false`. | Mod-enabled/disabled package mode, object-specific external-mod inheritance permission, optional main-game DLL references, loader ABI, security, conflict and activation mechanics. No runtime mod loader implemented. |

See [LEGACY_FORMAT.md](LEGACY_FORMAT.md) for the separately scoped existing-format adapter and its tested limits. Run the executable tests using the commands in README. `smoke` verifies the
original prototype's save/compile/execute separation, failure retention,
reopen and context release. `composition-smoke` verifies the composed path,
actual CLR nominal contracts, explicit entry, local owner fields, dependency
rejection, target fallback, cache invalidation/reuse and corrupted artifact
handling. These are Linux tests; Windows execution is unverified.
