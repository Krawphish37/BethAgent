-- name: recipes
-- answers: The recipes of a plugin: what each makes, from what, and the skill it asks for.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | optional | One recipe, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the recipes' EditorIDs (* stands for any text).
-- scope: plugins
-- column: FormKey | The recipe.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Category | The EditorID of its category: the bench it shows at, or the kind of thing.
-- column: Makes | What it gives, each as "count EditorID".
-- column: Needs | What it costs, each as "count EditorID".
-- column: Skill | The skill it asks for, and how much.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=FalloutNV.esm
SELECT r.FormKey, r.EditorID, display(r.Name) AS Name, edid(r.Category) AS Category,
       (SELECT group_concat(o.Quantity || ' ' || coalesce(edid(o.Item), o.Item), ', ' ORDER BY o.Idx) FROM Recipe_Outputs o WHERE o.FormKey = r.FormKey AND o.Plugin = r.Plugin) AS Makes,
       (SELECT group_concat(i.Quantity || ' ' || coalesce(edid(i.Item), i.Item), ', ' ORDER BY i.Idx) FROM Recipe_Ingredients i WHERE i.FormKey = r.FormKey AND i.Plugin = r.Plugin) AS Needs,
       r.Skill || ' ' || r.Level AS Skill, r.IsOverride, r.Plugin
FROM Recipe r
WHERE (:record IS NULL OR r.FormKey = :record OR r.EditorID = :record)
  AND (:pattern IS NULL OR r.EditorID LIKE :pattern ESCAPE '\')
ORDER BY r.Plugin, r.EditorID, r.FormKey;
