-- name: recipes-needing
-- answers: The recipes that need a given item, across the load order, with how many each takes.
-- param: item | pattern | needed | A part of the item's EditorID (* stands for any text).
-- scope: winners
-- column: Needs | The item the recipe takes, by EditorID.
-- column: NeedsKey | Its FormKey.
-- column: Count | How many the recipe takes.
-- column: Recipe | The recipe's EditorID.
-- column: FormKey | The recipe.
-- column: Name | The recipe's name in the game.
-- column: Makes | What it gives, each as "count EditorID".
-- column: Category | The EditorID of its category: the bench it shows at, or the kind of thing.
-- column: Skill | The skill it asks for, and how much.
-- column: Plugin | The plugin the recipe was read from: the one that wins it.
-- example: item=Lead
CREATE TEMP TABLE costs AS
SELECT k.FormKey, k.Plugin, k.Item, edid(k.Item) AS Needs, k.Quantity
FROM Recipe_Ingredients k
WHERE edid(k.Item) LIKE :item ESCAPE '\';
CREATE INDEX costs_key ON costs(FormKey, Plugin);
SELECT k.Needs, k.Item AS NeedsKey, k.Quantity AS Count, r.EditorID AS Recipe, r.FormKey, display(r.Name) AS Name,
       (SELECT group_concat(o.Quantity || ' ' || coalesce(edid(o.Item), o.Item), ', ' ORDER BY o.Idx) FROM Recipe_Outputs o WHERE o.FormKey = r.FormKey AND o.Plugin = r.Plugin) AS Makes,
       edid(r.Category) AS Category, r.Skill || ' ' || r.Level AS Skill, r.Plugin
FROM Recipe r JOIN costs k ON k.FormKey = r.FormKey AND k.Plugin = r.Plugin
ORDER BY k.Needs, Category, r.EditorID, r.FormKey;
