-- name: spells
-- answers: The spells of a plugin with their effects: what each one does, how strong, how wide and for how long.
-- Starfield uses a spell record for abilities, powers, hazards, afflictions and what food and aid do: Type says which.
-- One row per effect. A spell with no effect has one row with the effect columns empty.
-- An effect can take its strength from a global value in place of the number written in it: MagnitudeFrom names it.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | optional | One spell, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the spells' EditorIDs (* stands for any text).
-- param: effect | pattern | optional | A part of a magic effect's EditorID: only the spells that have such an effect.
-- scope: plugins
-- column: FormKey | The spell.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Type | What kind it is: Spell, Ability, Power, Disease, Poison and so on.
-- column: CastType | How it is cast: ConstantEffect, FireAndForget, Concentration.
-- column: TargetType | What it is cast at: Self, Touch, Aimed, TargetActor, TargetLocation.
-- column: BaseCost | Its cost.
-- column: Perk | The perk that goes with it (CastingPerk), by EditorID.
-- column: Idx | The effect's place in the list, from 0.
-- column: Effect | The magic effect's EditorID.
-- column: EffectName | The magic effect's name in the game.
-- column: Magnitude | How strong the effect is.
-- column: MagnitudeFrom | The global value the strength is taken from in the game, by EditorID, when the effect names one. It then replaces Magnitude.
-- column: Area | How wide it reaches.
-- column: Duration | How long it lasts, in seconds.
-- column: DurationFrom | The global value the duration is taken from, by EditorID, when the effect names one.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Starfield.esm pattern=Legendary_Armor
SELECT s.FormKey, s.EditorID, display(s.Name) AS Name, s.Type, s.CastType, s.TargetType, s.BaseCost, edid(s.CastingPerk) AS Perk,
       e.Idx, coalesce(edid(e.BaseEffect), e.BaseEffect) AS Effect, name(e.BaseEffect) AS EffectName,
       e.Data_Magnitude AS Magnitude, edid(e.Magnitude) AS MagnitudeFrom, e.Data_Area AS Area, e.Data_Duration AS Duration, edid(e.Duration) AS DurationFrom,
       s.IsOverride, s.Plugin
FROM Spell s LEFT JOIN Spell_Effects e ON e.FormKey = s.FormKey AND e.Plugin = s.Plugin
WHERE (:record IS NULL OR s.FormKey = :record OR s.EditorID = :record)
  AND (:pattern IS NULL OR s.EditorID LIKE :pattern ESCAPE '\')
  AND (:effect IS NULL OR EXISTS (SELECT 1 FROM Spell_Effects x WHERE x.FormKey = s.FormKey AND x.Plugin = s.Plugin AND edid(x.BaseEffect) LIKE :effect ESCAPE '\'))
ORDER BY s.Plugin, s.EditorID, s.FormKey, e.Idx;
