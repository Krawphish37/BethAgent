-- name: items
-- answers: The weapons and armor of a plugin that a player can use, with their group, damage or protection, value and weight.
-- An item counts as usable when it has a name, isn't marked non-playable, and (a weapon) does damage.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: pattern | pattern | optional | A part of the items' EditorIDs (* stands for any text).
-- scope: plugins
-- column: FormKey | The item.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Group | For a weapon: its weapon type (BladeOneHand, Bow, Staff, ...). For an armor: the body slots it covers.
-- column: Damage | A weapon's damage.
-- column: Protection | An armor's armor rating.
-- column: Value | Its price.
-- column: Weight | Its weight.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Oblivion.esm
-- table: Weapons
SELECT w.FormKey, w.EditorID, display(w.Name) AS Name, w.Data_Type AS "Group", w.Data_Damage AS Damage,
       w.Data_Value AS Value, w.Data_Weight AS Weight, w.IsOverride, w.Plugin
FROM Weapon w
WHERE w.OblivionMajorRecordFlags NOT LIKE '%"N__Playable"%' AND coalesce(w.Name, '') <> ''
  AND w.Data_Damage > 0
  AND (:pattern IS NULL OR w.EditorID LIKE :pattern ESCAPE '\')
ORDER BY w.Plugin, w.EditorID, w.FormKey;
-- table: Armor
SELECT a.FormKey, a.EditorID, display(a.Name) AS Name, replace(replace(replace(replace(a.ClothingFlags_BipedFlags, '["', ''), '"]', ''), '","', ', '), '[]', '') AS "Group",
       a.Data_ArmorValue AS Protection, a.Data_Value AS Value, a.Data_Weight AS Weight, a.IsOverride, a.Plugin
FROM Armor a
WHERE a.OblivionMajorRecordFlags || a.ClothingFlags_GeneralFlags NOT LIKE '%"N__Playable"%' AND coalesce(a.Name, '') <> ''
  AND (:pattern IS NULL OR a.EditorID LIKE :pattern ESCAPE '\')
ORDER BY a.Plugin, a.EditorID, a.FormKey;
