-- name: perks
-- answers: The perks of a plugin (skills, traits, backgrounds and hidden perks) rank by rank, with what each rank does.
-- In Starfield a skill is a perk with ranks. A rank has its own description and its own entries: an ability it
-- gives, a quest stage it sets, or an entry point, which changes one of the game's own calculations (the damage of
-- a weapon, the price at a shop). One row per entry of a rank. A rank with no entry has one row with the entry
-- columns empty.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | optional | One perk, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the perks' EditorIDs (* stands for any text).
-- param: entrypoint | pattern | optional | A part of an entry point's name (ModWeaponAttackDamage): only the perks that use it.
-- scope: plugins
-- column: FormKey | The perk.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Category | The skill tree it is in: Physical, Social, Combat, Science, Tech, or None.
-- column: SkillGroup | Its tier in the tree: Basic, Advanced, Expert, Master.
-- column: Flags | Its flags: PcPlayable, Trait, Background and so on.
-- column: Restriction | The perk that rules it out, by EditorID.
-- column: Rank | The rank, from 0.
-- column: RankText | What the game says the rank does.
-- column: Idx | The entry's place in the rank, from 0.
-- column: Kind | What the entry is: an ability, a quest stage, or the kind of entry point.
-- column: EntryPoint | The calculation an entry point changes.
-- column: Gives | The ability, spell, leveled item or quest (with its stage) the entry names, by EditorID.
-- column: Change | How an entry point changes the value: Set, Add, Multiply and so on.
-- column: ActorValue | The actor value an entry point works with.
-- column: Value | The number of the change, or the first of a range.
-- column: Value2 | The second number of the change, or the end of a range.
-- column: Text | The text or button label of an entry that shows one.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Starfield.esm record=Skill_Ballistics
-- example: plugin=Starfield.esm entrypoint=ModGunRangeMult
SELECT s.FormKey, s.EditorID, display(s.Name) AS Name, s.Categroy AS Category, s.SkillGroup,
       replace(replace(replace(replace(s.Flags, '["', ''), '"]', ''), '","', ', '), '[]', '') AS Flags, edid(s.Restriction) AS Restriction,
       r.Idx AS Rank, display(r.Description) AS RankText,
       e.Idx2 AS Idx, replace(replace(e.ObjectType, 'PerkEntryPoint', ''), 'Perk', '') AS Kind, e.EntryPoint,
       coalesce(edid(e.Ability), edid(e.Spell), edid(e.Item), CASE WHEN e.Quest IS NOT NULL THEN coalesce(edid(e.Quest), e.Quest) || ' stage ' || e.Stage END) AS Gives,
       e.Modification AS Change, e.ActorValue, coalesce(e.Value, e."From") AS Value, coalesce(e.Value2, e."To") AS Value2,
       coalesce(display(e.Text), display(e.ButtonLabel)) AS Text, s.IsOverride, s.Plugin
FROM Perk s
LEFT JOIN Perk_Ranks r ON r.FormKey = s.FormKey AND r.Plugin = s.Plugin
LEFT JOIN Perk_Ranks_Effects e ON e.FormKey = r.FormKey AND e.Plugin = r.Plugin AND e.Idx = r.Idx
WHERE (:record IS NULL OR s.FormKey = :record OR s.EditorID = :record)
  AND (:pattern IS NULL OR s.EditorID LIKE :pattern ESCAPE '\')
  AND (:entrypoint IS NULL OR EXISTS (SELECT 1 FROM Perk_Ranks_Effects x WHERE x.FormKey = s.FormKey AND x.Plugin = s.Plugin AND x.EntryPoint LIKE :entrypoint ESCAPE '\'))
ORDER BY s.Plugin, s.EditorID, s.FormKey, r.Idx, e.Idx2;
