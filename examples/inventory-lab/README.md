# Optional native inventory lab

This fictional fruit-and-jam sample is an ordinary project using the existing
Inventory, Harvest and Recipe packs. The project supplies two native schema
objects whose confirmed Amount fields drive a finite, explicit run. Each
runtime owns fresh inventory, plant and recipe instances. No runtime state
is written to source, the editor journal or private editor drafts.

The disposable local Home test copies the exact sources and pack closure,
admits that copy, then edits the plant Amount in the browser, explicitly
approves native Build/Run and repeats after Home restart.

From repository root:

```powershell
dotnet run --project headless-core/NativeAcceptance -c Release -- --section=runtime-inventory
```

There is no mandatory inventory or recipe feature in other projects.
