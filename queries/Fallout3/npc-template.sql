-- name: npc-template
-- answers: Which record really supplies a part of an NPC or a creature (its factions, stats, inventory, ...) once its templates are followed.
-- A record can say "take this part from my template". The record's own values for that part then don't count,
-- and the template can pass the question on to its own template, or be a leveled list that picks one of several.
-- The walk, for the part asked: while the record has the part's template flag, go to its Template;
-- a leveled list goes to each of its entries. The record it ends on is the source. A record behind a leveled
-- list has one source per possible pick.
-- It reads the load order, each record as the game uses it, so templates in masters are followed.
-- The second table, with a record or a pattern and part=Factions, lists the factions the sources hold.
-- NPCs and creatures are both read: an NPC's template is an NPC or a leveled NPC list, a creature's a creature or a
-- leveled creature list.
-- param: record | text | optional | One record, by EditorID or FormKey.
-- param: pattern | pattern | optional | A part of the records' EditorIDs (* stands for any text).
-- param: from | text | optional | Only the records whose winning version is in this plugin, by file name.
-- param: part | text | optional, default Factions | Traits, Stats, Factions, ActorEffectList, AIData, AIPackages, ModelAnimation, BaseData, Inventory or Script.
-- scope: winners
-- column: FormKey | The record asked about.
-- column: EditorID | Its EditorID.
-- column: Part | The part asked for.
-- column: Source | The record the part really comes from. The record itself when it uses no template for the part.
-- column: SourceEditorID | That record's EditorID.
-- column: ViaList | The first leveled list the walk went through; empty when it met none.
-- column: Remark | "its own" when the record uses no template for the part; what is wrong when the walk can't end on one; otherwise empty.
-- column: Faction | A faction the source holds.
-- column: FactionEditorID | That faction's EditorID.
-- column: Rank | The rank in it.
-- column: Plugin | The plugin the record's winning version was read from.
-- example: record=LvlMirelurk part=Factions
-- example: pattern=Talon1Gun* part=Inventory
CREATE TEMP TABLE nt_part AS
  SELECT 1 AS bit, 'Traits' AS part, 0 AS slot UNION ALL SELECT 2, 'Stats', 1 UNION ALL
  SELECT 4, 'Factions', 2 UNION ALL SELECT 8, 'ActorEffectList', 3 UNION ALL SELECT 16, 'AIData', 4 UNION ALL
  SELECT 32, 'AIPackages', 5 UNION ALL SELECT 64, 'ModelAnimation', 6 UNION ALL SELECT 128, 'BaseData', 7 UNION ALL
  SELECT 256, 'Inventory', 8 UNION ALL SELECT 512, 'Script', 9;
CREATE TEMP TABLE nt_npc AS
  SELECT n.FormKey AS fk, n.EditorID AS ed, n.Plugin AS pl,
         CASE WHEN (n.Configuration_TemplateFlagsRaw & p.bit) <> 0 THEN 1 ELSE 0 END AS uses, n.Template AS nx
  FROM Npc n JOIN nt_part p ON lower(p.part) = lower(:part)
  UNION ALL
  SELECT c.FormKey, c.EditorID, c.Plugin,
         CASE WHEN (c.Configuration_TemplateFlagsRaw & p.bit) <> 0 THEN 1 ELSE 0 END, c.Template
  FROM Creature c JOIN nt_part p ON lower(p.part) = lower(:part);
CREATE INDEX nt_npc_fk ON nt_npc(fk COLLATE NOCASE);
CREATE TEMP TABLE nt_lvl AS
  SELECT FormKey AS fk, Data_Reference AS ref FROM LeveledNpc_Entries WHERE Data_Reference IS NOT NULL
  UNION ALL
  SELECT FormKey, Data_Reference FROM LeveledCreature_Entries WHERE Data_Reference IS NOT NULL;
CREATE INDEX nt_lvl_fk ON nt_lvl(fk COLLATE NOCASE);
CREATE TEMP TABLE nt_src AS
  WITH RECURSIVE walk(start, cur, via) AS (
    SELECT n.fk, n.nx, NULL FROM nt_npc n
    WHERE n.uses = 1
      AND (:record IS NULL OR n.fk = formkey(:record) COLLATE NOCASE)
      AND (:pattern IS NULL OR n.ed LIKE :pattern ESCAPE '\')
      AND (:from IS NULL OR n.pl = :from COLLATE NOCASE)
    UNION
    SELECT w.start, x.nx, w.via FROM walk w JOIN nt_npc x ON x.fk = w.cur COLLATE NOCASE AND x.uses = 1
    UNION
    SELECT w.start, l.ref, coalesce(w.via, w.cur) FROM walk w JOIN nt_lvl l ON l.fk = w.cur COLLATE NOCASE
  )
  SELECT w.start, w.cur AS src, w.via FROM walk w
  WHERE w.cur IS NULL
     OR (NOT EXISTS (SELECT 1 FROM nt_npc x WHERE x.fk = w.cur COLLATE NOCASE AND x.uses = 1)
         AND NOT EXISTS (SELECT 1 FROM nt_lvl l WHERE l.fk = w.cur COLLATE NOCASE))
  UNION
  SELECT n.fk, n.fk, NULL FROM nt_npc n
  WHERE n.uses = 0
    AND (:record IS NULL OR n.fk = formkey(:record) COLLATE NOCASE)
    AND (:pattern IS NULL OR n.ed LIKE :pattern ESCAPE '\')
    AND (:from IS NULL OR n.pl = :from COLLATE NOCASE);
CREATE INDEX nt_src_start ON nt_src(start COLLATE NOCASE);
-- table: The source of the part
SELECT n.fk AS FormKey, n.ed AS EditorID, (SELECT part FROM nt_part WHERE lower(part) = lower(:part)) AS Part,
       s.src AS Source, edid(s.src) AS SourceEditorID, coalesce(edid(s.via), s.via, '') AS ViaList,
       CASE WHEN s.src = n.fk COLLATE NOCASE AND n.uses = 0 THEN 'its own'
            WHEN s.src IS NULL THEN 'the template flag is set but no template is named'
            WHEN versions(s.src) IS NULL THEN 'no plugin in Data has the template'
            WHEN type(s.src) IN ('LeveledNpc', 'LeveledCreature') THEN 'a leveled list with no entries'
            WHEN type(s.src) NOT IN ('Npc', 'Creature') THEN 'the template is a ' || type(s.src) || ', not an NPC or a creature'
            ELSE '' END AS Remark,
       n.pl AS Plugin
FROM nt_src s JOIN nt_npc n ON n.fk = s.start COLLATE NOCASE
ORDER BY n.ed, n.fk, SourceEditorID, s.src;
-- table: The factions the sources hold
-- when: record, pattern
SELECT n.fk AS FormKey, n.ed AS EditorID, s.src AS Source, edid(s.src) AS SourceEditorID,
       f.Faction, edid(f.Faction) AS FactionEditorID, f.Rank
FROM nt_src s JOIN nt_npc n ON n.fk = s.start COLLATE NOCASE
     JOIN (SELECT FormKey, Idx, Faction, Rank FROM Npc_Factions
           UNION ALL SELECT FormKey, Idx, Faction, Rank FROM Creature_Factions) f ON f.FormKey = s.src
WHERE lower(:part) = 'factions'
ORDER BY n.ed, n.fk, SourceEditorID, s.src, f.Idx;
