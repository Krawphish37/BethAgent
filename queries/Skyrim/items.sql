-- name: items
-- answers: The weapons and armor of a plugin that a player can use, with their group, damage or protection, value and weight.
-- An item counts as usable when it has a name, isn't marked non-playable, and (a weapon) does damage.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: pattern | pattern | optional | A part of the items' EditorIDs (* stands for any text).
-- scope: plugins
-- column: FormKey | The item.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Group | For a weapon: its weapon-type keywords (Bow, Sword, Dagger, ...). For an armor: the body slots it covers.
-- column: Damage | A weapon's damage.
-- column: Protection | An armor's armor rating.
-- column: Value | Its price.
-- column: Weight | Its weight.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Skyrim.esm
-- table: Weapons
SELECT w.FormKey, w.EditorID, display(w.Name) AS Name, (SELECT group_concat(substr(edid(k.Value), 9), ', ' ORDER BY k.Idx) FROM Weapon_Keywords k WHERE k.FormKey = w.FormKey AND k.Plugin = w.Plugin AND edid(k.Value) LIKE 'WeapType%') AS "Group", w.BasicStats_Damage AS Damage,
       w.BasicStats_Value AS Value, w.BasicStats_Weight AS Weight, w.IsOverride, w.Plugin
FROM Weapon w
WHERE w.SkyrimMajorRecordFlags || w.Data_Flags NOT LIKE '%"N__Playable"%' AND coalesce(w.Name, '') <> ''
  AND w.BasicStats_Damage > 0
  AND (:pattern IS NULL OR w.EditorID LIKE :pattern ESCAPE '\')
ORDER BY w.Plugin, w.EditorID, w.FormKey;
-- table: Armor
SELECT a.FormKey, a.EditorID, display(a.Name) AS Name, replace(replace(replace(replace(a.BodyTemplate_FirstPersonFlags, '["', ''), '"]', ''), '","', ', '), '[]', '') AS "Group",
       a.ArmorRating AS Protection, a.Value AS Value, a.Weight AS Weight, a.IsOverride, a.Plugin
FROM Armor a
WHERE a.SkyrimMajorRecordFlags NOT LIKE '%"N__Playable"%' AND coalesce(a.Name, '') <> ''
  AND (:pattern IS NULL OR a.EditorID LIKE :pattern ESCAPE '\')
ORDER BY a.Plugin, a.EditorID, a.FormKey;
