# Dictionary-owned translation overrides

Correcting a shared dictionary currently requires creating a separately selected
variant, so existing users do not see the correction. Each dictionary will instead
own server-local overrides that apply wherever that dictionary is selected, without
changing server, account, or store language selections.

We will remove configurable dictionary fallback rather than retain a second
customization mechanism. Built-in English and plugin defaults remain available for
missing strings; local overrides of English apply only when English is selected.
This favors a simpler model over independently selectable variants that inherit
future changes.

## Editor

- Open on a Translations tab showing complete original strings, including defaults
  but excluding the dictionary's own overrides.
- Provide an Overrides tab containing only corrections and additional strings.
  Both tabs use JSON; administrators find existing keys in Translations.
- Allow editing original strings and language metadata only for Custom
  dictionaries. Language packs, built-in English, and file-loaded dictionaries
  have read-only originals and editable overrides.
- Save both tabs together atomically, preserving unsaved edits when switching tabs.
  Invalid JSON prevents the entire save.
- Remove overrides when their entries are removed, their values are cleared, or
  they equal the current original at save time. Compare against newly saved
  originals when both tabs change.

## Updates and migration

Source updates preserve overrides, even when new originals make them redundant;
redundancy is removed only when the editor saves. Uninstalling a dictionary also
deletes its overrides, with a warning when overrides exist.

Existing fallback-based variants become independent snapshots of their current
inherited translations and resolved language metadata. Preserve their names and
selections, keep implicit defaults dynamic, and do not automatically promote their
corrections into another dictionary's server-wide overrides. Preserve existing
English corrections as English overrides when its originals become read-only.

Snapshots deliberately stop inheriting future changes. New Custom dictionaries
start with no supplied translations over built-in defaults; creation offers
neither fallback selection nor a snapshot-copy option. Translation management
remains restricted to server administrators.
