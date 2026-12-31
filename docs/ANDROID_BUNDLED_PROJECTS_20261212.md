# Android ProjectPack selection, 2026-12-12

The host used [the exporter's bundle command](../targets/android-export/README.md#multiple-approved-projectpacks-in-one-android-app)
with two synthetic projects. Each had its own Chromium Home session,
explicit Android source-export approval and recorded receipt digest.
The second editor still contained an unsaved change during export.

| Compiled selection | Confirmed revision | Managed runtime output on Linux |
| --- | ---: | --- |
| Integrated.App::Start | 1 | android-confirmed=77 |
| Second.App::Begin | 2 | second-r2=93 |

The NativeAcceptance section `android-source-export` exercised both jobs,
restart of the first project, source preservation, duplicate project,
wrong digest and changed binding refusals, and selection 0, 1, invalid,
0 in separate managed processes. Each process checked the public linkage
resource of its actual entry assembly. Seven focused tests also passed
for existing generic entry dispatch, ownership, signing argument handling,
provider locality and ELF inspection. Both the exporter and NativeAcceptance
cross-built for win-x64. No Windows runtime was exercised.

## Separate APK build and inspection

The host's isolated .NET 10.0.401 Android workload, JDK 21, API 36
and Build Tools 36 produced the unsigned ARM64 APK with the existing
Package target. The shared binding libraries are portable. The Android
host selects the runtime. The unsigned IDE-mode target must build the
binding references before resolving them because no IDE supplies them.

* APK SHA-256 `241d56f87e582b89071cfd5767a145fc2769af407d03564698f302b8a5e04c27`, 21,116,301 bytes.
* The APK manifest shows only BundledLauncher exported, private P0Activity
  and P1Activity in separate processes, and a Mono provider in each.
  No Internet permission was declared.
* Inspection of the compressed managed assembly store matched ten
  outputs byte-for-byte. They comprise the launcher, two entry libraries,
  Core and six contract/pack DLLs. Each entry library contains its own
  catalog. The launcher contains both pinned identities. A Linux .NET
  driver used the same generated dispatch code and byte-identical entry
  libraries and repeated the results above.
* Android `zipalign -c -P 16 4` passed. All 30 LOAD segments passed.
  Nine of ten RELRO ends coincide with their LOAD end off a page boundary.
  [The strict raw-end check](ANDROID_16KB_LAYOUT_20261212.md) still exits
  1 and the separate static Android comparison passes. Signature verification
  failed as expected for an unsigned APK.

This evidence covers the build and the managed logic. No emulator or
device ran the Activity chooser, Android lifecycle, private storage or
16 KiB runtime. No signing, installation or store publication occurred.
The package is a reproducibility artifact and cannot be installed as-is.
