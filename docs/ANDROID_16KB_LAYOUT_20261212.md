# 16 KiB static checks on the ARM64 Android exports

On 2026-12-12 we rechecked the **unchanged** unsigned packages built from
`bfe8301294471c3d2da151c26a9e3fb4da57855c`. The earlier raw end-address
measurements still hold. The current [Android page-size guide, RELRO
example 4](https://developer.android.com/guide/practices/page-sizes#check-relro-security-flag)
also accepts a RELRO interval that ends exactly where its containing LOAD
ends. The earlier interpretation treated every unaligned end as a failure
of Android's layout criteria. This missed that case.

| Original input | SHA-256 | LOAD checks | RELRO ends on 16 KiB boundary | Remaining RELRO intervals ending exactly with LOAD |
|---|---|---:|---:|---:|
| Home revision 1 APK | `2479da18df3dc68a9a0d60384c2daa4129b77323845b6ad86ae7ba233e67629e` | 30/30 | 1/10 | 9/10 |
| EditorHome APK | `91648940ccd66bfdff62ecf3e7d8c00f16f692f2854488c77b22e33f2ab8ab07` | 30/30 | 1/10 | 9/10 |
| EditorHome AAB | `7c219ef82298194eb5878b02c248a045638d3bebd5faa5bd5bb11fab5c6acba9` | 30/30 | 1/10 | 9/10 |

AndroidExport and an independent GNU `readelf -Wl` comparison agree on all
three archives. Each contains ten ARM64 ELF entries. None has writable
LOAD bytes in the interval from the RELRO end to the next 16 KiB boundary.
For example, in `libmonosgen-2.0.so` both ranges start at `0x2f3970`
and end at `0x2fa000`. The next writable LOAD starts at `0x2fd3d0`,
past the rounded end `0x2fc000`. No native library, linker option, or
archive was changed.

## Reading the checker

Use `dotnet Confectory.AndroidExport.dll --inspect-package FILE` from the
exporter's Release output. The original `elf16KiBAligned` field and exit
status remain strict. These three archives still return **exit 1** because
of the raw RELRO end addresses. Read the separate fields even on exit 1.

- `load16KiBAligned` checks every supported ELF LOAD alignment and the
  congruence of its virtual address and file offset.
- `report.relroEnds16KiBAligned` is the raw arithmetic check per library.
  `report.relroCount` distinguishes the absence of RELRO.
- `relroLayout16KiBCompatible` considers an unaligned end safe only if the
  interval fits in a writable LOAD with the same end and no writable LOAD
  overlaps the rest of that page. A single writable byte there fails.
- `androidStatic16KiBCompatible` combines LOAD and RELRO layout results.
  All three packages pass these static checks. Empty coverage fails.

Separate SDK checks passed on Linux with Build Tools 36.0.0
(`zipalign -c -P 16 -v 4` for both APKs) and the installed bundletool
(`validate` and `dump config` with `PAGE_ALIGNMENT_16K` for the AAB).
Bundle configuration alone does not verify the final APKs delivered
by a store. The inspector does not certify archive alignment, runtime
behavior, or store acceptance.

The [Android runtime check](https://developer.android.com/guide/practices/page-sizes)
requires a real 16 KiB environment (`getconf PAGE_SIZE` returns `16384`)
and app testing without relying on compatibility mode. No emulator or
device was used. No signing or submission took place. These results
cover only the three hashes above, not older x86_64 packages.

## What the launcher selects

The exporter runs the Android planner for one selected ProjectPack and
generates `Generated/PackEntry.cs`. The Activity is shared and calls
`PackEntry.Run()`. The two EditorHome formats have identical generated
bindings and entry. The Home test project's entry is distinct.
Both EditorHome reports select the Android capabilities, description,
build and configured launch providers.

A granted Android document or folder can be copied into app-private
storage by `AndroidDocumentImport`. The ProjectEntry inbox passes requests
to the editor. The description adapter reads manifest metadata. This
does not select an executable from the imported files. The common
`Launch` delegates to `LaunchConfigured.android.csbody`, which explicitly
reports failure, and `Capabilities.android.csbody` advertises
`launch:unavailable`. An existing build approval does not enable an
installed Android app to switch to another compiled ProjectPack.
The managed provider and listener tests exercise the boundary. Picker,
Activity and presentation behavior on a device remain unverified.

## Later packaged selection

The separate [bundled launcher](../targets/android-export/README.md#multiple-approved-projectpacks-in-one-android-app)
can now select among ProjectPacks compiled into one APK at host build
time. The existing document import and configured-launch capability
remain unchanged. [ARM64 evidence](ANDROID_BUNDLED_PROJECTS_20261212.md)
covers the new package separately.
