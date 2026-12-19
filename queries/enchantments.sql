-- name: enchantments
-- answers: The enchantments of a plugin (object effects) with their effects: what each one does, how strong, how wide and for how long.
-- An enchantment is what a weapon, a suit or a modification carries (xEdit: "Object Effect", ENCH). To find the
-- records that carry one, ask links-to with it as the target.
-- One row per effect. An enchantment with no effect has one row with the effect columns empty.
-- An effect can take its strength from a global value in place of the number written in it: MagnitudeFrom names it.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | optional | One enchantment, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the enchantments' EditorIDs (* stands for any text).
-- param: effect | pattern | optional | A part of a magic effect's EditorID: only the enchantments that have such an effect.
-- scope: plugins
-- column: FormKey | The enchantment.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: CastType | How it works: ConstantEffect (worn or carried), FireAndForget (on a hit), Concentration.
-- column: TargetType | What it works on: Self, Touch, Aimed and so on.
-- column: Cost | Its enchantment cost.
-- column: Amount | Its charge amount.
-- column: BaseEnchantment | The enchantment it is a version of, by EditorID.
-- column: WornRestrictions | The form list of keywords an item must have to take it, by EditorID.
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
-- example: plugin=Starfield.esm pattern=Clothing
SELECT s.FormKey, s.EditorID, display(s.Name) AS Name, s.CastType, s.TargetType, s.EnchantmentCost AS Cost, s.EnchantmentAmount AS Amount,
       edid(s.BaseEnchantment) AS BaseEnchantment, edid(s.WornRestrictions) AS WornRestrictions,
       e.Idx, coalesce(edid(e.BaseEffect), e.BaseEffect) AS Effect, name(e.BaseEffect) AS EffectName,
       e.Data_Magnitude AS Magnitude, edid(e.Magnitude) AS MagnitudeFrom, e.Data_Area AS Area, e.Data_Duration AS Duration, edid(e.Duration) AS DurationFrom,
       s.IsOverride, s.Plugin
FROM ObjectEffect s LEFT JOIN ObjectEffect_Effects e ON e.FormKey = s.FormKey AND e.Plugin = s.Plugin
WHERE (:record IS NULL OR s.FormKey = :record OR s.EditorID = :record)
  AND (:pattern IS NULL OR s.EditorID LIKE :pattern ESCAPE '\')
  AND (:effect IS NULL OR EXISTS (SELECT 1 FROM ObjectEffect_Effects x WHERE x.FormKey = s.FormKey AND x.Plugin = s.Plugin AND edid(x.BaseEffect) LIKE :effect ESCAPE '\'))
ORDER BY s.Plugin, s.EditorID, s.FormKey, e.Idx;
