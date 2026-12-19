-- name: weapon-ammo
-- answers: The weapons of a plugin with what they fire: ammunition, magazine size, projectile, and their damage.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: pattern | pattern | optional | A part of the weapons' EditorIDs (* stands for any text).
-- param: ammo | pattern | optional | A part of the ammunition's EditorID.
-- scope: plugins
-- column: FormKey | The weapon.
-- column: EditorID | Its EditorID.
-- column: Name | Its name in the game.
-- column: Ammo | The EditorID of its ammunition. Empty for a melee weapon.
-- column: AmmoKey | The ammunition's FormKey.
-- column: Capacity | How many rounds the magazine holds.
-- column: Projectile | The EditorID of the projectile the weapon fires.
-- column: Projectiles | How many projectiles one shot fires.
-- column: Damage | The damage of one hit.
-- column: IsOverride | 1 when the plugin changes a record of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=Fallout3.esm ammo=10mm
SELECT w.FormKey, w.EditorID, display(w.Name) AS Name, edid(w.Ammo) AS Ammo, w.Ammo AS AmmoKey, w.ClipSize AS Capacity,
       edid(w.Projectile) AS Projectile, w.ProjectileCount AS Projectiles, w.BaseDamage AS Damage, w.IsOverride, w.Plugin
FROM Weapon w
WHERE (:pattern IS NULL OR w.EditorID LIKE :pattern ESCAPE '\')
  AND (:ammo IS NULL OR edid(w.Ammo) LIKE :ammo ESCAPE '\')
ORDER BY w.Plugin, w.EditorID, w.FormKey;
