# Confectory.Language

Optional content definitions for a linked project. This pack does not change the editor locale. The example in `examples/widget-screens` registers one local Settings object and local Sentence and Noun objects as explicit `always` roots. The caption editor can also select local definitions created against the same admitted schemas in the confirmed journal. Projects using direct captions alone have no dependency on this pack.

Settings.DefaultContentLanguage is the initial requested language. Each definition owns its DefaultLocale and ten ordinary string fields Ko, En, Es, Fr, De, It, Pt, Ru, Ja and Zh. The supported caption profile uses a plain sentence and a single noun form per locale, each up to 128 UTF-16 units. An empty or whitespace-only field is missing. Each field has its own existing object revision and draft. The project retains stable namespace-qualified object IDs as references, even when two translations coincide.

Resolve takes one object from the built public linkage, the expected kind (Sentence or Noun) and a requested locale. It checks the schema origin and scalar contract. The lookup order follows v923 language-content.js for these ten base locales. It tries the requested language, its base, the definition's default, Korean, English, then the remaining declared fields in order. An entirely empty sentence gives empty text and an empty noun gives ⟦단어 표기 없음⟧. The caller selects a definition by ID before resolution. A wrong kind or missing object fails rather than falling back to an unrelated ID.

This is a plain-text subset. No language service, noun inflection, embedded sentence tokens, object-variable lookup or automatic translation runs here.

## Named project definitions in 0.2.0

Sentence and Noun each add a string Name. A name is a search label, independent of the text used for playback. It is trimmed, nonempty, at most 60 UTF-16 units and excludes slash and control characters. Labels are unique across the admitted project sentences and nouns using ordinal case-insensitive comparison. The previous 0.1.0 contract retains ID-based selection when used with its matching schemas. There is no in-place schema upgrade.

In the linked UIOrder caption profile the Home owner can create a project object using either of the two fixed schemas through the existing managed object form. Settings remains a single linked root. Each creation commits the object identity, schema association and initial fields together. Only confirmed objects can be referenced. Editors with access to a definition edit its individual fields through the ordinary object view. The caption browser and binding operation remain owner-scoped.

The deletion check includes the single cue and all segments in both caption tracks, including inactive entries. It explains confirmed links without writing a revision. A negative result cannot prove arbitrary code is free of references. Fixed-schema removal and Undo of object creation remain unavailable. Explicit grouped edits to existing definition fields and caption bindings support grouped Undo.
