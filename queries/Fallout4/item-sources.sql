-- name: item-sources
-- answers: Where an item can come from: the leveled lists that give it, and every Recipe, Container, NPC or Outfit that makes or holds it.
-- It follows leveled lists upwards: a list that holds the item, a list that holds that list, and so on.
-- It reads the load order as the game uses it (the winning copy of every record).
-- What the dead drop (an NPC's death item) and what a plant gives is followed the same way.
-- Not covered: items placed by hand in the world (see "placed"), and items a script gives.
-- param: record | text | needed | The item, by EditorID or FormKey.
-- param: plugin | text | optional | With the plugins scope: the plugins to look in, instead of the load order.
-- scope: winners
-- column: Source | Leveled list, Recipe, Container, NPC, Outfit, "Drops when killed" (the NPC whose death item it is) or Plant (what harvesting it gives).
-- column: Steps | How many leveled lists lie between the item and this source. 0: the source holds or makes the item itself.
-- column: EditorID | The source's EditorID.
-- column: FormKey | The source's FormKey.
-- column: Holds | The EditorID of what the source holds directly: the item, or the leveled list that leads to it.
-- column: Level | For a leveled list: the player level from which the entry counts.
-- column: Count | How many: the entry's count, the recipe's amount, or the count in the inventory.
-- column: Plugin | The plugin the source was read from: the one that wins it.
-- example: record=10mm
CREATE TEMP TABLE lists AS
SELECT FormKey AS List, EditorID AS ListEditorID, Plugin, Data_Reference AS Ref, Data_Level AS Level, Data_Count AS Count FROM LeveledItem_Entries WHERE Data_Reference IS NOT NULL;
CREATE INDEX lists_ref ON lists(Ref COLLATE NOCASE);
CREATE TEMP TABLE reach AS
WITH RECURSIVE up(Node, Depth) AS (
    SELECT formkey(:record), 0
    UNION
    SELECT l.List, up.Depth + 1 FROM up JOIN lists l ON l.Ref = up.Node COLLATE NOCASE WHERE up.Depth < 12
)
SELECT Node, min(Depth) AS Depth FROM up WHERE Node IS NOT NULL GROUP BY Node;
CREATE INDEX reach_node ON reach(Node COLLATE NOCASE);
SELECT 'Leveled list' AS Source, r.Depth AS Steps, l.ListEditorID AS EditorID, l.List AS FormKey, edid(l.Ref) AS Holds, l.Level, l.Count, l.Plugin
FROM lists l JOIN reach r ON r.Node = l.Ref COLLATE NOCASE
UNION ALL
SELECT 'Recipe', 0, c.EditorID, c.FormKey, edid(c.CreatedObject), NULL, (SELECT k.Count FROM ConstructibleObject_CreatedObjectCounts k WHERE k.FormKey = c.FormKey AND k.Plugin = c.Plugin ORDER BY k.Idx LIMIT 1), c.Plugin
FROM ConstructibleObject c WHERE c.CreatedObject = formkey(:record)
UNION ALL
SELECT 'Container', r.Depth, i.EditorID, i.FormKey, edid(i.Item_Item), NULL, i.Item_Count, i.Plugin
FROM Container_Items i JOIN reach r ON r.Node = i.Item_Item COLLATE NOCASE
UNION ALL
SELECT 'NPC', r.Depth, i.EditorID, i.FormKey, edid(i.Item_Item), NULL, i.Item_Count, i.Plugin
FROM Npc_Items i JOIN reach r ON r.Node = i.Item_Item COLLATE NOCASE
UNION ALL
SELECT 'Outfit', r.Depth, i.EditorID, i.FormKey, edid(i.Value), NULL, 1, i.Plugin
FROM Outfit_Items i JOIN reach r ON r.Node = i.Value COLLATE NOCASE
UNION ALL
SELECT 'Drops when killed', r.Depth, i.EditorID, i.FormKey, edid(i.DeathItem), NULL, 1, i.Plugin
FROM Npc i JOIN reach r ON r.Node = i.DeathItem COLLATE NOCASE
UNION ALL
SELECT 'Plant', r.Depth, i.EditorID, i.FormKey, edid(i.Ingredient), NULL, 1, i.Plugin
FROM Flora i JOIN reach r ON r.Node = i.Ingredient COLLATE NOCASE
UNION ALL
SELECT 'Plant', r.Depth, i.EditorID, i.FormKey, edid(i.Ingredient), NULL, 1, i.Plugin
FROM Tree i JOIN reach r ON r.Node = i.Ingredient COLLATE NOCASE
ORDER BY Steps, Source, EditorID, FormKey, Level;
