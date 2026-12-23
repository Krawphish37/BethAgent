-- name: placed
-- answers: Where a plugin places an object, an NPC, a hazard or a trap in the world: each placed copy with the cell it stands in.
-- Give the thing that is placed (a container, an activator, a weapon, an NPC): the answer lists every placed
-- reference to it in the plugin. In a big plugin the placed objects are many (Starfield.esm has 3.3 million), and
-- the answer takes some 10 to 20 seconds.
-- param: plugin | text | needed | The plugin to read, by file name. Several with commas.
-- param: record | text | needed | The thing placed, by EditorID or FormKey.
-- scope: plugins
-- column: Ref | The placed reference's FormKey.
-- column: RefEditorID | The placed reference's EditorID. Most have none.
-- column: Kind | PlacedObject, PlacedNpc, PlacedHazard, PlacedTrap or another placed kind.
-- column: Base | The EditorID of the thing placed.
-- column: Cell | The EditorID of the cell it stands in.
-- column: CellKey | That cell's FormKey.
-- column: IsOverride | 1 when the plugin changes a placed reference of one of its masters.
-- column: Plugin | The plugin the row was read from.
-- example: plugin=SFBGS003.esm record=MacKitLgBase09
SELECT p.FormKey AS Ref, p.EditorID AS RefEditorID, 'PlacedObject' AS Kind, edid(p.Base) AS Base, edid(f.Parent) AS Cell, f.Parent AS CellKey, p.IsOverride, p.Plugin
FROM PlacedObject p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Base = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedNpc', edid(p.Base), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedNpc p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Base = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedHazard', edid(p.Hazard), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedHazard p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Hazard = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedArrow', edid(p.Projectile), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedArrow p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Projectile = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedBarrier', edid(p.Projectile), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedBarrier p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Projectile = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedBeam', edid(p.Projectile), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedBeam p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Projectile = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedCone', edid(p.Projectile), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedCone p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Projectile = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedFlame', edid(p.Projectile), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedFlame p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Projectile = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedMissile', edid(p.Projectile), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedMissile p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Projectile = formkey(:record)
UNION ALL
SELECT p.FormKey, p.EditorID, 'PlacedTrap', edid(p.Projectile), edid(f.Parent), f.Parent, p.IsOverride, p.Plugin
FROM PlacedTrap p LEFT JOIN Forms f ON f.FormKey = p.FormKey AND f.Plugin = p.Plugin
WHERE p.Projectile = formkey(:record)
ORDER BY Kind, Cell, Ref;
