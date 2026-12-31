# Android 16KB submission-risk follow-up

> 2026-12-12 update. The [ARM64 recheck](ANDROID_16KB_LAYOUT_20261212.md)
> distinguishes raw end addresses from Android's isolated RELRO case.
> Earlier package observations below are historical and refer to different hashes.


Environment reconnected successfully on 2026-10-07; repository shell and artifact reads work. This is non-destructive inspection of the exact final unsigned EditorHome artifacts, not a new build, signing or device test. No checker or assertion was relaxed.

**Current package cannot be declared fully 16KB compliant or Play-ready.** The official [Android page-size guide](https://developer.android.com/guide/practices/page-sizes#check-relro-security-flag) separately checks LOAD alignment, APK ZIP alignment and `(GNU_RELRO.VirtAddr + MemSiz) % 0x4000 == 0`. It warns of runtime faults when RELRO rounding protects data that should remain writable. AAB `PAGE_ALIGNMENT_16K` requests ZIP alignment; it does not change ELF contents. Device testing remains required even after static alignment checks pass.

## Fresh exact-artifact results

AAB SHA256 `20a6b69aa839e1c785dc5ea6b186901b5296d55a664e25de46b1181fe710594d`; APK SHA256 `815d58474f2568d18accf931f83d46c64c2fcbbc2db18497e005eba2258e053b`.

- All20 arm64/x86_64 ELF files: LOAD alignment16384 and address/file-offset congruence pass.
- Official build-tools36 `zipalign -c -P 16 -v 4` on exact APK: Verification successful.
- Installed SDK bundletool dump of exact AAB: PAGE_ALIGNMENT_16K. Earlier independent bundletool validation passed.
- Independent Python ELF-header decode:18 RELRO-end failures,2 passes. GNU readelf independently confirms representative failures. No writable LOAD bytes intersect the rounded-up RELRO tail in these files. This reduces evidence for the specific overlap crash described by the guide; it does not satisfy the published raw-boundary rule or establish runtime safety/Play acceptance.
- Twelve packaged libraries byte-match installed Mono10.0.12 runtime prebuilts; ten of those twelve fail RELRO. The remaining generated/SDK-native libraries also include failures. This is not an EditorHome model/entry C# layout issue.

Representative arm64 `libmonosgen-2.0.so`: RELRO address0x2f3970 + memory0x6690 =0x2fa000, remainder0x2000. It exactly matches `Microsoft.NETCore.App.Runtime.Mono.android-arm64/10.0.12/runtimes/android-arm64/native/libmonosgen-2.0.so`. Generated arm64 `libxamarin-app.so`:0xf1bb0+0x11450=0x103000, remainder0x3000. Both LOAD alignments are0x4000. These are distinct properties, not contradictory reports.

Private reproducible ledger: `/tmp/confectory-relro-followup.json`; independent representative readelf files `/tmp/confectory-relro-followup-*.so.readelf.txt`; exact ZIP/config outputs `/tmp/confectory-relro-followup-{zipalign,bundle-config}.txt`. No binary or raw diagnostic artifact added to Git.

```sh
/workspace/toolchains/android-sdk/build-tools/36.0.0/zipalign -c -P 16 -v 4 /tmp/confectory-actual-editor-api36-apk-entry-final/bin/Release/net10.0-android/org.confectory.checkpoint.apk
/workspace/toolchains/jdk-21/bin/java -jar /workspace/toolchains/dotnet-10.0.401/packs/Microsoft.Android.Sdk.Linux/36.1.2/tools/bundletool.jar dump config --bundle=/tmp/confectory-actual-editor-api36-aab-entry-final/bin/Release/net10.0-android/org.confectory.checkpoint.aab
```

## Blocking boundary and next action

No app-only build property or ZIP realignment can repair the already linked runtime prebuilts. A generally correct fix needs compatible upstream runtime/Android SDK native binaries, or an independently validated native-runtime rebuild with suitable linker settings; changing only app-generated linking is insufficient. No native toolchain/source rebuild or new installation was performed. Binary-header patching, disabling RELRO, changing the inspector, suppression and compression workarounds were not used.

The official static RELRO criterion is currently unmet: retain this as an external native-toolchain compatibility blocker. Actual crash on a particular 16KB Android release and the exact Play Console decision cannot be proven here. No emulator/system image is installed and no device run is authorized/performed. Once an upstream compatible toolchain is selected, rerun all native-library checks on the same product AAB/APK, then authorized 16KB runtime acceptance with `adb shell getconf PAGE_SIZE` returning16384. Play validation is a separate later authorized action. Windows wrapper remains unexecuted on Windows; default project format remains APK.

Increment ledger: intended owner is Android submission evidence, no elementID/public contract change. Reads outside exporter: exact installed Mono runtime files and Android official linker/guidance, needed because app contracts cannot describe native ELF layout. Edits only documentation. Rebuild scope none; functional product results unchanged, compatibility gate remains failed.

## Official servicing investigation (2026-10-07)

Installed exact toolchain read again: SDK10.0.401 (e34a38d2ae), MSBuild18.9.11; manifest-based workload10.0.400-manifests.63b36e85, no installed workload set; android manifest36.1.2/10.0.100; `Microsoft.Android.Sdk.Linux`, Ref.36 and Mono.36 runtime packs36.1.2; `Microsoft.NETCore.App.Runtime.Mono.android-{arm64,x64}`10.0.12 (old9.0.20 also preserved); wasm-tools manifest10.0.112; host/runtime10.0.12. Android runtime pack versions file points to source01024bb616e7b80417a2c6d320885bfdb956f20a. JDK21.0.12.1, API36 platform rev2, build-tools36.0.0. Commands: `dotnet --info`, `DOTNET_CLI_HOME=/tmp/confectory-dotnet10 dotnet workload list`, installed WorkloadManifest.json and versions files. CLI_HOME is necessary in this sandbox; default CLI home is read-only.

Microsoft's [support wiki](https://github.com/dotnet/android/wiki/Android-support-for-devices-with-16k-pages) claims runtime/Android 16KB alignment support. Original work is [runtime104577](https://github.com/dotnet/runtime/pull/104577), closing [103360](https://github.com/dotnet/runtime/issues/103360), plus [Android9020](https://github.com/dotnet/android/pull/9020), [9046](https://github.com/dotnet/android/pull/9046) and [9075](https://github.com/dotnet/android/pull/9075). These establish existing support, not a later RELRO-specific fix.

Latest stable on the official Android release listing is [36.1.69](https://github.com/dotnet/android/releases/tag/36.1.69), with documented workload-set10.0.301.1; newer37 releases are previews/RCs and excluded. Read servicing notes [36.1.43](https://github.com/dotnet/android/releases/tag/36.1.43), [36.1.53](https://github.com/dotnet/android/releases/tag/36.1.53),36.1.69: no listed RELRO-end correction. Searched official Android/runtime issues and PRs for RELRO/common-page-size/16KB; no matching confirmed servicing fix identified. [9829](https://github.com/dotnet/android/issues/9829), [10174](https://github.com/dotnet/android/pull/10174)/10175 concern older FastDev utilities; [10477](https://github.com/dotnet/android/issues/10477) confuses ELF flags with segment alignment; [10545](https://github.com/dotnet/android/issues/10545) reports a third-party library LOAD alignment error. None establishes a fix for these exact Mono10.0.12 RELRO remainders. Search is evidence of what was found, not proof no fix exists. GitHub search/API and several guessed Microsoft support URLs were unavailable; the connected GitHub read-only search and official directly opened pages supplied the investigation.

Cross-check: official [check_elf_alignment.sh](https://android.googlesource.com/platform/system/extras/+/refs/heads/main/tools/check_elf_alignment.sh) source blob5c1f723a97efd14defbfb239b59cec0b1686cf97 checks LOAD alignment (first LOAD in its objdump pipeline), not RELRO. Its ALIGNED result therefore cannot clear the separate current guide's RELRO formula. Script source was read through web; local download returned proxy403 and the original script was not executed. Our independent decoder checks every LOAD plus offset congruence and each present GNU_RELRO; ELF header `Flags` is not this criterion. Relevant Android ABIs are64-bit arm64-v8a/x86_64; no32-bit16KB failures are asserted. Files without GNU_RELRO pass that particular formula vacuously. Data-wrapper `.so` files and genuinely loaded runtime `.so` files have different use paths, so wrapper warnings alone would not establish a loader crash; the exact-match Mono libraries also fail, retaining a real unresolved discrepancy.

No official stable RELRO correction has been verified, so the conditional authorization to apply a known resolving update was not exercised. SDK10/runtime10.0.12 are already newer than the runtime10.0.4 mentioned in36.1.43 notes; a blind workload update or older workload-set pin is not a substantiated fix. No downloads/installation, new terms, source changes, native rebuild, runtime switch or artifact mutation were made.

Smallest next step is an upstream clarification/reproducer review of the two representative readelf layouts and exact package versions against the current Android RELRO rule, identifying a specific stable corrected runtime/SDK release or confirming these disjoint-tail layouts are accepted. No issue was posted externally. If a correction is identified, perform the authorized stable update and rebuild the original EditorHome AAB/APK with all unchanged inspection gates. Otherwise authorized16KB device/emulator execution can establish runtime behavior, while separately authorized Play validation establishes submission behavior. Current static formula remains failed; an actual runtime defect or Play rejection is not proven.

## Authorized latest-stable A/B installation attempt

Parent correctly requested empirical comparison rather than treating release-note silence as a result. The known stable36.1.69 comparison was attempted once using its officially documented workload-set10.0.301.1. Existing4.9GB SDK directory was copied with `cp -a --reflink=auto` to `/workspace/toolchains/dotnet-10-android-36.1.69`; original SDK and final artifacts were untouched. This copy is an isolation container, not a successfully installed36.1.69 toolchain.

```sh
DOTNET_CLI_HOME=/tmp/confectory-dotnet10-stable /workspace/toolchains/dotnet-10-android-36.1.69/dotnet workload install android --version 10.0.301.1 --source https://api.nuget.org/v3/index.json
```

An initial invocation combining `--version` and `--skip-manifest-update` was rejected by the official CLI because these options cannot be combined; it installed no successful workload. The corrected command above selected36.1.69 and started normal official pack installation. Workload-set reconciliation also considered the already installed wasm-tools workload in the copied SDK. It failed downloading `microsoft.net.runtime.emscripten.3.1.56.cache.linux-x64` version10.0.9, exited1 and rolled back the newly installed Android36.1.69 packs. Exact private log `/tmp/confectory-android-stable-install.log` ends:

```
Workload installation failed: One or more errors occurred. (Downloading microsoft.net.runtime.emscripten.3.1.56.cache.linux-x64 version 10.0.9 failed)
```

The CLI log does not identify HTTP status or whether the package is missing, network-filtered or unavailable for another reason; no403 or unsupported-SDK diagnosis is inferred from that line. Subsequent workload lists for BOTH original and copied SDK report android36.1.2 and wasm-tools10.0.112, manifest mode10.0.400-manifests.63b36e85. No new license acceptance or device/signing action occurred. No manually injected package, binary patch, preview runtime or alternative version sweep was attempted.

Per the explicit instruction to stop on official download blockage, the comparison stops at installation. **No36.1.69 APK/AAB was built: neither PASS nor identical RELRO FAIL on the latest stable is claimed.** Existing36.1.2 evidence remains unchanged. The smallest remaining prerequisite is completing this single official workload-set installation in an environment where its official dependency feed is available (a clean Android-only SDK could avoid reconciliation of an unrelated existing wasm workload, but was not attempted here). Then use the same unchanged EditorHome entry to produce new unsigned APK/AAB and apply every existing LOAD, raw RELRO, ZIP, BundleConfig, manifest and unsigned-status gate. Runtime/Play validation remains separate. No upstream report was posted or drafted as if latest-stable failure had been reproduced.

This increment changes documentation only; no public contracts, pack bodies, product behavior or checker changed. Latest stable empirical compatibility status is BLOCKED/NOT RUN, distinct from the original installed toolchain's static RELRO failures.
