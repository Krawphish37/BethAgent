-- name: enchantments
-- answers: The object effects of a plugin (what a weapon or a piece of apparel carries) with their effects.
-- xEdit calls the record "Object Effect" (ENCH). To find the items that carry one, ask links-to with it as the target.
-- One row per effect. A record with no effect has one row with the effect columns empty.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | optional | One object effect, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the object effects' EditorIDs (* stands for any text).
-- param: effect | pattern | optional | A part of a magic effect's EditorID: only the object effects that have such an effect.
-- scope: plugins
-- column: FormKey | The object effect.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Type | What kind it is.
-- column: Flags | Its flags.
-- column: Idx | The effect's place in the list, from 0.
-- column: Effect | The magic effect's EditorID.
-- column: EffectName | The magic effect's name in the game.
-- column: Magnitude | How strong the effect is.
-- column: Area | How wide it reaches.
-- column: Duration | How long it lasts, in seconds.
-- column: Range | Where the effect works: Self, Touch or Target.
-- column: ActorValue | The actor value the effect works on, when it names one.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Fallout3.esm pattern=PowerArmor
SELECT s.FormKey, s.EditorID, display(s.Name) AS Name, s.Type, replace(replace(replace(replace(s.Flags, '["', ''), '"]', ''), '","', ', '), '[]', '') AS Flags,
       e.Idx, coalesce(edid(e.BaseEffect), e.BaseEffect) AS Effect, name(e.BaseEffect) AS EffectName,
       e.Data_Magnitude AS Magnitude, e.Data_Area AS Area, e.Data_Duration AS Duration, e.Data_Type AS Range, e.Data_ActorValue AS ActorValue, s.IsOverride, s.Plugin
FROM ObjectEffect s LEFT JOIN ObjectEffect_Effects e ON e.FormKey = s.FormKey AND e.Plugin = s.Plugin
WHERE (:record IS NULL OR s.FormKey = :record OR s.EditorID = :record)
  AND (:pattern IS NULL OR s.EditorID LIKE :pattern ESCAPE '\')
  AND (:effect IS NULL OR EXISTS (SELECT 1 FROM ObjectEffect_Effects x WHERE x.FormKey = s.FormKey AND x.Plugin = s.Plugin AND edid(x.BaseEffect) LIKE :effect ESCAPE '\'))
ORDER BY s.Plugin, s.EditorID, s.FormKey, e.Idx;
