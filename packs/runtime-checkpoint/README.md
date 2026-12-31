# Optional RuntimeCheckpoint

This runtime data pack does not replace Confectory.Save (editor drafts),
the confirmed semantic journal, Stage, ObjectModel or the application save
schema. A trusted authored consumer explicitly chooses the data that is
safe to restore into a new runtime; live handles, epochs, OS resources,
workers and subscriptions are not serialized by this pack.

`Access(operation, slot, contract, expected, payload) -> string[]`

- `read`: expected and payload must be empty. Returns
  `[missing,missing,0,""]` or `[exists,sha256,generation,json-data]`.
- `write`: expected is the exact prior hash or `missing`. Payload must be
  an object/array of at most 32 KiB UTF-8. Returns
  `[applied,sha256,new-generation,json-data]` only after re-reading the
  exact new bytes; returns `[conflict,"","",""]` on stale basis.
- The slot is a bounded lower-case logical ID, not a path. Each slot is
  one version-1 envelope with exact host project identity, slot,
  application contract ID, generation and data. Foreign/malformed or
  incompatible data is refused, never inferred, migrated or overwritten.
- The original FileStream.BoundedSnapshot and Commit contracts perform
  bounded reads and cooperating exact-byte CAS plus atomic single-file
  replacement. The selected local directory must already exist; it is
  separately configured by the host and must be disjoint from the editor
  source/store and runtime export destinations. No directory discovery,
  automatic checkpoint or external service.
- Home adds the project-specific capability only to explicitly approved
  ordinary native Run, after builder environment is cleared; Build,
  exports, context calls, Stage interactive and frame jobs do not receive
  it. The fixed project user must own/control the directory. This is not
  a sandbox for untrusted native code, a malicious same-account writer
  exclusion guarantee, a power-loss transaction guarantee or automatic
  state migration. Native Windows execution remains to be independently
  tested. The old implementation ABI was not recovered; this optional
  bounded data contract uses the surviving existing native IO grammar.

The host additionally binds the observed local directory identity
(Linux owning UID/device/inode; Windows directory volume/file ID) into
the explicit approval and verifies it at build-child startup, including
the child's own capability consumption. Replacement before execution
is refused rather than granting a different directory. The application
still assumes a cooperating local directory owner throughout execution;
it is not a hostile same-account directory-swap sandbox.
