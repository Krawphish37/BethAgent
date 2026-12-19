-- name: recipes-by-workbench
-- answers: The recipes of a plugin counted by category (the bench or kind they show under), or the recipes of one category.
-- New Vegas has no workbench keyword: a recipe names a category record (RCCT), which is the bench it shows at
-- (the workbench, the reloading bench, the campfire) or the kind of thing it makes.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: workbench | pattern | optional | A part of a category's EditorID: its recipes are listed. Without it, the categories are counted.
-- scope: plugins
-- column: Category | The category's EditorID. "(none)" for recipes that name none.
-- column: CategoryName | The category's name in the game.
-- column: Recipes | How many recipes the plugin has in it.
-- column: FormKey | The recipe.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: SubCategory | The EditorID of its second category.
-- column: Makes | What it gives, each as "count EditorID".
-- column: Needs | What it costs, each as "count EditorID".
-- column: Skill | The skill it asks for, and how much.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=FalloutNV.esm
-- example: plugin=FalloutNV.esm workbench=Reload
-- table: Recipes by category
SELECT coalesce(edid(r.Category), '(none)') AS Category, name(r.Category) AS CategoryName, count(*) AS Recipes, r.Plugin
FROM Recipe r
WHERE :workbench IS NULL
GROUP BY r.Category, r.Plugin
ORDER BY r.Plugin, Recipes DESC, Category;
-- table: Recipes of the category
SELECT edid(r.Category) AS Category, r.FormKey, r.EditorID, display(r.Name) AS Name, edid(r.SubCategory) AS SubCategory,
       (SELECT group_concat(o.Quantity || ' ' || coalesce(edid(o.Item), o.Item), ', ' ORDER BY o.Idx) FROM Recipe_Outputs o WHERE o.FormKey = r.FormKey AND o.Plugin = r.Plugin) AS Makes,
       (SELECT group_concat(i.Quantity || ' ' || coalesce(edid(i.Item), i.Item), ', ' ORDER BY i.Idx) FROM Recipe_Ingredients i WHERE i.FormKey = r.FormKey AND i.Plugin = r.Plugin) AS Needs,
       r.Skill || ' ' || r.Level AS Skill, r.Plugin
FROM Recipe r
WHERE :workbench IS NOT NULL AND edid(r.Category) LIKE :workbench ESCAPE '\'
ORDER BY r.Plugin, Category, r.EditorID, r.FormKey;
