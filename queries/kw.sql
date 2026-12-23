-- name: kw
-- answers: The keywords on records, one row per keyword, in the record's own order.
-- A Starfield record that keeps its keywords in a component (a GenericBaseForm, a Static, a planet) is read there too.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | optional | One record, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the records' EditorIDs (* stands for any text).
-- param: type | text | optional | One record type (Weapon, Armor) or signature (WEAP): only it is read.
-- scope: plugins
-- reads: every type with Keywords or Components
-- column: FormKey | The record that carries the keyword.
-- column: Type | That record's type.
-- column: EditorID | That record's EditorID.
-- column: Idx | The keyword's place in the record's list, from 0.
-- column: Keyword | The keyword's FormKey.
-- column: KeywordEditorID | The keyword's EditorID.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Starfield.esm record=Eon
SELECT r.FormKey AS FormKey, r.Type AS Type, r.EditorID AS EditorID, k.key AS Idx, k.value AS Keyword, edid(k.value) AS KeywordEditorID, r.Plugin
FROM Records r JOIN json_each(r.Json, '$.Keywords') k
WHERE (:record IS NULL OR r.FormKey = :record OR r.EditorID = :record)
  AND (:pattern IS NULL OR r.EditorID LIKE :pattern ESCAPE '\')
  AND (:type IS NULL OR r.Sig = :type)
UNION ALL
SELECT r.FormKey, r.Type, r.EditorID, k.key, k.value, edid(k.value), r.Plugin
FROM Records r JOIN json_each(r.Json, '$.Components') c JOIN json_each(r.Json, c.fullkey || '.Keywords') k
WHERE json_extract(r.Json, c.fullkey || '.MutagenObjectType') = 'KeywordFormComponent'
  AND (:record IS NULL OR r.FormKey = :record OR r.EditorID = :record)
  AND (:pattern IS NULL OR r.EditorID LIKE :pattern ESCAPE '\')
  AND (:type IS NULL OR r.Sig = :type)
ORDER BY Plugin, Type, EditorID, FormKey, Idx;
