-- name: spells
-- answers: The spells of a plugin with their effects: what each one does, how strong, how wide and for how long.
-- The game uses a spell record for powers, abilities, diseases and poisons too: Type says which.
-- One row per effect. A spell with no effect has one row with the effect columns empty.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | optional | One spell, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the spells' EditorIDs (* stands for any text).
-- param: effect | pattern | optional | A part of a magic effect's four-letter code (FIDG is fire damage): only the spells that have such an effect.
-- scope: plugins
-- column: FormKey | The spell.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Type | What kind it is: Spell, Disease, Power, LesserPower, Ability, Poison.
-- column: Cost | Its magicka cost.
-- column: Level | The mastery it asks for: Novice to Master.
-- column: Flags | Its flags.
-- column: Idx | The effect's place in the list, from 0.
-- column: Effect | The magic effect's four-letter code, which is its EditorID.
-- column: EffectName | The magic effect's name in the game.
-- column: Magnitude | How strong the effect is.
-- column: Area | How wide it reaches.
-- column: Duration | How long it lasts, in seconds.
-- column: Range | Where the effect works: Self, Touch or Target.
-- column: ActorValue | The attribute or skill the effect works on, when it names one.
-- column: ScriptEffect | The name of a scripted effect, when the effect is one.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Oblivion.esm pattern=StandardFireDamageTarget
SELECT s.FormKey, s.EditorID, display(s.Name) AS Name, s.Data_Type AS Type, s.Data_Cost AS Cost, s.Data_Level AS Level,
       replace(replace(replace(replace(s.Data_Flag, '["', ''), '"]', ''), '","', ', '), '[]', '') AS Flags,
       e.Idx, e.Data_MagicEffect AS Effect, name(formkey(e.Data_MagicEffect)) AS EffectName,
       e.Data_Magnitude AS Magnitude, e.Data_Area AS Area, e.Data_Duration AS Duration, e.Data_Type AS Range, e.Data_ActorValue AS ActorValue,
       display(e.ScriptEffect_Name) AS ScriptEffect, s.IsOverride, s.Plugin
FROM Spell s LEFT JOIN Spell_Effects e ON e.FormKey = s.FormKey AND e.Plugin = s.Plugin
WHERE (:record IS NULL OR s.FormKey = :record OR s.EditorID = :record)
  AND (:pattern IS NULL OR s.EditorID LIKE :pattern ESCAPE '\')
  AND (:effect IS NULL OR EXISTS (SELECT 1 FROM Spell_Effects x WHERE x.FormKey = s.FormKey AND x.Plugin = s.Plugin AND x.Data_MagicEffect LIKE :effect ESCAPE '\'))
ORDER BY s.Plugin, s.EditorID, s.FormKey, e.Idx;
