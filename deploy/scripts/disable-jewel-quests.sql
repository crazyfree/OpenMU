-- Disables the quests of the Elf Soldier which reward jewels, Chaos weapons or random items:
--   The Beginning of Requests                             level 80-90
--   The mission of reconnaissance troops (4)              level 180-185
--   Clearing a Path to Icarus                             level 220-229
--   Advancement of the Reconnaissance Party (2) and (3)   level 235-244
--   Road to Floating Castle (1) and (3)                   level 245-249, 255-259
--   Random Quest (1), (2) and (3)                         level 260-349
-- The variants of these quests which don't reward an item stay, except for the random quests.
--
-- How: 1000 is added to the required levels, which no character can reach. Nothing gets deleted;
-- enable-jewel-quests.sql subtracts it again. A second run changes nothing.
-- A character which has already started such a quest can still finish it.
--
-- 1. Back up:      pg_dump -Fc -d openmu > openmu-before-quests.dump
-- 2. Stop the game server container (keep Postgres running).
-- 3. Run this, check the list (167 quests on the default data), then COMMIT (or ROLLBACK).
-- 4. Start the game server.
BEGIN;

CREATE TEMP TABLE changed_quests ON COMMIT DROP AS
SELECT q."Id"
FROM config."QuestDefinition" q
WHERE (q."Group" = 19 AND q."MinimumCharacterLevel" IN (260, 290, 320))
   OR (((q."Group" = 15 AND q."MinimumCharacterLevel" IN (80, 180))
        OR (q."Group" = 18 AND q."MinimumCharacterLevel" IN (220, 235, 240, 245, 255)))
       AND EXISTS (SELECT 1 FROM config."QuestReward" r WHERE r."QuestDefinitionId" = q."Id" AND r."ItemRewardId" IS NOT NULL));

UPDATE config."QuestDefinition" q
SET "MinimumCharacterLevel" = q."MinimumCharacterLevel" + 1000,
    "MaximumCharacterLevel" = q."MaximumCharacterLevel" + 1000
FROM changed_quests c
WHERE q."Id" = c."Id";

SELECT q."Group", q."MinimumCharacterLevel" AS min_level, q."MaximumCharacterLevel" AS max_level,
       min(split_part(q."Name"::text, '||', 1)) AS example, count(*) AS quests
FROM config."QuestDefinition" q
JOIN changed_quests c ON c."Id" = q."Id"
GROUP BY 1, 2, 3
ORDER BY 2;

-- Looks right?  COMMIT;    Otherwise:  ROLLBACK;
