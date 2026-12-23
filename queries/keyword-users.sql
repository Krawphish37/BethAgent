-- name: keyword-users
-- answers: The records of a plugin that carry a keyword, by record type.
-- It looks at a record's keyword list (xEdit: KWDA), and at the one a Starfield record keeps in a component (a
-- GenericBaseForm, a Static, a planet). A keyword used in some other field, such as
-- a recipe's workbench or a modification's attach point, is found by "links-to".
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: keyword | text | needed | The keyword, by EditorID or FormKey.
-- param: type | text | optional | One record type (Weapon) or signature (WEAP): only it is read.
-- scope: plugins
-- reads: every type with Keywords or Components
-- column: FormKey | The record that carries the keyword.
-- column: Type | That record's type.
-- column: EditorID | That record's EditorID.
-- column: Name | That record's name in the game, if it has one.
-- column: Idx | The keyword's place in the record's list, from 0.
-- column: Keywords | How many keywords the record carries in all.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=SFBGS003.esm keyword=SpaceshipKeyword
SELECT r.FormKey AS FormKey, r.Type AS Type, r.EditorID AS EditorID, display(r.Name) AS Name, k.key AS Idx, json_array_length(r.Json, '$.Keywords') AS Keywords, r.Plugin
FROM Records r JOIN json_each(r.Json, '$.Keywords') k
WHERE k.value = formkey(:keyword) COLLATE NOCASE
  AND (:type IS NULL OR r.Sig = :type)
UNION ALL
SELECT r.FormKey, r.Type, r.EditorID, display(r.Name), k.key, json_array_length(r.Json, c.fullkey || '.Keywords'), r.Plugin
FROM Records r JOIN json_each(r.Json, '$.Components') c JOIN json_each(r.Json, c.fullkey || '.Keywords') k
WHERE json_extract(r.Json, c.fullkey || '.MutagenObjectType') = 'KeywordFormComponent'
  AND k.value = formkey(:keyword) COLLATE NOCASE
  AND (:type IS NULL OR r.Sig = :type)
ORDER BY Plugin, Type, EditorID, FormKey;
