-- name: leveled-list
-- answers: What one leveled list gives: each entry with its level and count, as the game uses the list.
-- It reads the copy of the list that wins in the load order. Name plugins to see one plugin's copy instead.
-- An entry whose type is another leveled list hands on to that list: run the query again on it.
-- param: record | text | needed | The leveled list, by EditorID or FormKey.
-- param: plugin | text | optional | With the plugins scope: the plugin whose copy to read.
-- scope: winners
-- column: List | The leveled list's EditorID.
-- column: ListType | LeveledItem, LeveledNpc or LeveledCreature.
-- column: ListChanceNone | The chance that the list gives nothing, as a part of 1 (0.15 is 15 in 100).
-- column: ListGlobal | The EditorID of the global that gives the list's chance of nothing in place of ListChanceNone, if one does.
-- column: Idx | The entry's place in the list, from 0.
-- column: Level | The player level from which the entry counts.
-- column: Item | The FormKey of what the entry gives.
-- column: ItemEditorID | Its EditorID.
-- column: ItemType | Its record type.
-- column: Count | How many it gives.
-- column: Plugin | The plugin the list was read from: the one that wins it.
-- example: record=VendorMiscItems
SELECT e.EditorID AS List, 'LeveledItem' AS ListType, l.ChanceNone AS ListChanceNone, edid(l.Global) AS ListGlobal, e.Idx, e.Data_Level AS Level, e.Data_Reference AS Item, edid(e.Data_Reference) AS ItemEditorID, type(e.Data_Reference) AS ItemType, e.Data_Count AS Count, e.Plugin
FROM LeveledItem_Entries e JOIN LeveledItem l ON l.FormKey = e.FormKey AND l.Plugin = e.Plugin WHERE e.FormKey = :record OR e.EditorID = :record
UNION ALL
SELECT e.EditorID AS List, 'LeveledNpc' AS ListType, l.ChanceNone AS ListChanceNone, NULL AS ListGlobal, e.Idx, e.Data_Level AS Level, e.Data_Reference AS Item, edid(e.Data_Reference) AS ItemEditorID, type(e.Data_Reference) AS ItemType, e.Data_Count AS Count, e.Plugin
FROM LeveledNpc_Entries e JOIN LeveledNpc l ON l.FormKey = e.FormKey AND l.Plugin = e.Plugin WHERE e.FormKey = :record OR e.EditorID = :record
UNION ALL
SELECT e.EditorID AS List, 'LeveledCreature' AS ListType, l.ChanceNone AS ListChanceNone, NULL AS ListGlobal, e.Idx, e.Data_Level AS Level, e.Data_Reference AS Item, edid(e.Data_Reference) AS ItemEditorID, type(e.Data_Reference) AS ItemType, e.Data_Count AS Count, e.Plugin
FROM LeveledCreature_Entries e JOIN LeveledCreature l ON l.FormKey = e.FormKey AND l.Plugin = e.Plugin WHERE e.FormKey = :record OR e.EditorID = :record
ORDER BY ListType, e.Plugin, e.Idx;
