-- name: perks
-- answers: The perks of a plugin with what each one does, entry by entry.
-- A perk does its work through entries: an ability it gives, a quest stage it sets, or an entry point, which changes
-- one of the game's own calculations (the damage of a weapon, the price at a shop). One row per entry. A perk with
-- no entry has one row with the entry columns empty.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | optional | One perk, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the perks' EditorIDs (* stands for any text).
-- param: entrypoint | pattern | optional | A part of an entry point's name (ModWeaponAttackDamage): only the perks that use it.
-- scope: plugins
-- column: FormKey | The perk.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Level | The level a character needs.
-- column: Ranks | How many ranks it has.
-- column: Playable | 1 when the player can take it.
-- column: Hidden | 1 when the game doesn't show it.
-- column: NextPerk | The perk that follows it, by EditorID.
-- column: Idx | The entry's place in the perk, from 0.
-- column: Kind | What the entry is: an ability, a quest stage, or the kind of entry point.
-- column: Rank | The rank of the perk the entry belongs to.
-- column: EntryPoint | The calculation an entry point changes.
-- column: Gives | The ability, spell, leveled item or quest (with its stage) the entry names, by EditorID.
-- column: Change | How an entry point changes the value: Set, Add, Multiply and so on.
-- column: ActorValue | The actor value an entry point works with.
-- column: Value | The number of the change, or the first of a range.
-- column: Value2 | The second number of the change, or the end of a range.
-- column: Text | The text or button label of an entry that shows one.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Fallout4.esm pattern=Gunslinger
SELECT s.FormKey, s.EditorID, display(s.Name) AS Name, s.Level, s.NumRanks AS Ranks, s.Playable, s.Hidden, edid(s.NextPerk) AS NextPerk,
       e.Idx, replace(replace(e.ObjectType, 'PerkEntryPoint', ''), 'Perk', '') AS Kind, e.Rank, e.EntryPoint,
       coalesce(edid(e.Ability), edid(e.Spell), edid(e.Item), CASE WHEN e.Quest IS NOT NULL THEN coalesce(edid(e.Quest), e.Quest) || ' stage ' || e.Stage END) AS Gives,
       e.Modification AS Change, e.ActorValue, coalesce(e.Value, e."From") AS Value, coalesce(e.Value2, e."To") AS Value2,
       coalesce(display(e.Text), display(e.ButtonLabel)) AS Text, s.IsOverride, s.Plugin
FROM Perk s LEFT JOIN Perk_Effects e ON e.FormKey = s.FormKey AND e.Plugin = s.Plugin
WHERE (:record IS NULL OR s.FormKey = :record OR s.EditorID = :record)
  AND (:pattern IS NULL OR s.EditorID LIKE :pattern ESCAPE '\')
  AND (:entrypoint IS NULL OR EXISTS (SELECT 1 FROM Perk_Effects x WHERE x.FormKey = s.FormKey AND x.Plugin = s.Plugin AND x.EntryPoint LIKE :entrypoint ESCAPE '\'))
ORDER BY s.Plugin, s.EditorID, s.FormKey, e.Idx;
