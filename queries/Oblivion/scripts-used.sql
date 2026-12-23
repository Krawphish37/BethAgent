-- name: scripts-used
-- answers: Every script a plugin's records name, with how many records name it, and the records that name a script no plugin has.
-- In this game a record names its script by a link to a script record (SCPT); the script's text is in that record.
-- The first table is the list to hold against a plugin's script records: a script that isn't in it is named by no
-- record of the plugin (it may still be run by a quest stage, a line of dialogue or another script).
-- Scripts written straight into a quest stage or a dialogue line are not links and are not counted here:
-- the scripts report reads those.
-- A magic effect's script counts too: the script effects of spells, enchantments, potions, ingredients and sigil stones.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: type | text | optional | One record type (Weapon) or signature (WEAP): only it is read.
-- param: script | pattern | optional | A part of the script's EditorID.
-- scope: plugins
-- reads: every type with Script or Effects
-- column: Script | The script's EditorID.
-- column: ScriptKey | The script's FormKey.
-- column: Records | How many records name the script.
-- column: Types | The record types of those records, with the number of each.
-- column: Example | One record that names it, as EditorID (FormKey).
-- column: FormKey | The record.
-- column: Type | Its record type.
-- column: EditorID | Its EditorID.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Oblivion.esm type=Weapon
CREATE TEMP TABLE named AS
SELECT r.Json ->> '$.Script' AS S, r.Type, r.FormKey, r.EditorID, r.Plugin
FROM Records r
WHERE json_type(r.Json, '$.Script') = 'text' AND r.Json ->> '$.Script' <> 'Null' AND (:type IS NULL OR r.Sig = :type)
UNION ALL
SELECT r.Json ->> (e.fullkey || '.ScriptEffect.Data.Script'), r.Type, r.FormKey, r.EditorID, r.Plugin
FROM Records r JOIN json_each(r.Json, '$.Effects') e
WHERE coalesce(r.Json ->> (e.fullkey || '.ScriptEffect.Data.Script'), 'Null') <> 'Null' AND (:type IS NULL OR r.Sig = :type);
CREATE INDEX named_script ON named(S COLLATE NOCASE);
-- table: Scripts and the records that name them
SELECT edid(u.S) AS Script, u.S AS ScriptKey, count(DISTINCT u.FormKey) AS Records,
       (SELECT group_concat(t.Type || ' ' || t.N, ', ' ORDER BY t.N DESC, t.Type) FROM (SELECT x.Type, count(DISTINCT x.FormKey) AS N FROM named x WHERE x.S = u.S COLLATE NOCASE GROUP BY x.Type) t) AS Types,
       coalesce(min(CASE WHEN u.EditorID IS NOT NULL THEN u.EditorID || ' (' || u.FormKey || ')' END), '(no EditorID) (' || min(u.FormKey) || ')') AS Example
FROM named u
WHERE (:script IS NULL OR edid(u.S) LIKE :script ESCAPE '\')
GROUP BY u.S COLLATE NOCASE
ORDER BY Records DESC, Script;
-- table: Records that name a script no plugin in Data has
SELECT u.FormKey, u.Type, u.EditorID, u.S AS ScriptKey, u.Plugin
FROM named u WHERE versions(u.S) IS NULL
ORDER BY u.Type, u.EditorID, u.FormKey;
