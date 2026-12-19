-- name: arma
-- answers: The armors of a plugin with their meshes and body slots, and the armor addons each one's list names.
-- In these games an armor holds its own meshes. An armor addon (ARMA) is a second set of meshes, and an armor names
-- its addons through a form list (xEdit: "Biped Model List"). The first table has one row per armor; the second one
-- row per addon in an armor's list. The list and the addon are read from the plugin itself when it has them,
-- otherwise from the plugin that made them, which is why the plugin's masters are read too.
-- param: plugin | text | needed | The plugin to read, by file name. One plugin: its masters are read with it.
-- param: record | text | optional | One armor, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the armors' EditorIDs (* stands for any text).
-- scope: plugins with masters
-- column: Armor | The armor's FormKey.
-- column: EditorID | The armor's EditorID.
-- column: Name | The armor's name in the game.
-- column: MaleMesh | The path of the male model worn on the body.
-- column: FemaleMesh | The path of the female model worn on the body.
-- column: WorldMesh | The path of the model lying in the world.
-- column: Slots | The body slots it covers (xEdit: "Biped Flags").
-- column: AddonList | The form list of its armor addons, by EditorID. Empty when it names none.
-- column: Idx | The addon's place in the list, from 0.
-- column: Addon | The armor addon's FormKey.
-- column: AddonEditorID | The armor addon's EditorID.
-- column: AddonSlots | The body slots the addon covers.
-- column: AddonFrom | The plugin the addon was read from. Empty when neither the plugin nor its masters have the addon.
-- example: plugin=Fallout3.esm pattern=PowerArmor
CREATE TEMP TABLE addons AS
SELECT FormKey, Plugin, IsOverride, MaleBipedModel_File AS Male, FemaleBipedModel_File AS Female, BipedData_BipedFlags AS Slots FROM ArmorAddon;
CREATE INDEX addons_key ON addons(FormKey COLLATE NOCASE);
CREATE TEMP TABLE lists AS
SELECT i.FormKey, i.Plugin, f.IsOverride, i.Idx, i.Value FROM FormList_Items i JOIN FormList f ON f.FormKey = i.FormKey AND f.Plugin = i.Plugin;
CREATE INDEX lists_key ON lists(FormKey COLLATE NOCASE);
-- table: The armors
SELECT a.FormKey AS Armor, a.EditorID, display(a.Name) AS Name, a.MaleBipedModel_File AS MaleMesh, a.FemaleBipedModel_File AS FemaleMesh,
       a.MaleWorldModel_File AS WorldMesh, replace(replace(replace(replace(a.BipedData_BipedFlags, '["', ''), '"]', ''), '","', ', '), '[]', '') AS Slots, edid(a.BipedModelList) AS AddonList
FROM Armor a
WHERE a.Plugin = :plugin
  AND (:record IS NULL OR a.FormKey = :record OR a.EditorID = :record)
  AND (:pattern IS NULL OR a.EditorID LIKE :pattern ESCAPE '\')
ORDER BY a.EditorID, a.FormKey;
-- table: The armor addons in their lists
SELECT a.FormKey AS Armor, a.EditorID, edid(a.BipedModelList) AS AddonList, l.Idx, l.Value AS Addon, edid(l.Value) AS AddonEditorID,
       d.Male AS MaleMesh, d.Female AS FemaleMesh, replace(replace(replace(replace(d.Slots, '["', ''), '"]', ''), '","', ', '), '[]', '') AS AddonSlots, d.Plugin AS AddonFrom
FROM Armor a
JOIN lists l ON l.FormKey = a.BipedModelList COLLATE NOCASE
     AND l.Plugin = (SELECT x.Plugin FROM lists x WHERE x.FormKey = a.BipedModelList COLLATE NOCASE ORDER BY (x.Plugin = :plugin COLLATE NOCASE) DESC, x.IsOverride LIMIT 1)
LEFT JOIN addons d ON d.rowid = (SELECT x.rowid FROM addons x WHERE x.FormKey = l.Value COLLATE NOCASE ORDER BY (x.Plugin = :plugin COLLATE NOCASE) DESC, x.IsOverride LIMIT 1)
WHERE a.Plugin = :plugin AND a.BipedModelList IS NOT NULL
  AND (:record IS NULL OR a.FormKey = :record OR a.EditorID = :record)
  AND (:pattern IS NULL OR a.EditorID LIKE :pattern ESCAPE '\')
ORDER BY a.EditorID, a.FormKey, l.Idx;
