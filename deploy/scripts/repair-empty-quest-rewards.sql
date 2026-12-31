-- Repairs the items which quests rewarded with a quantity of 0, e.g. the Jewel of Chaos of the
-- quest "The Beginning of Requests", and the configured quest rewards they were copied from.
--
-- Changed: the quantity ("Durability") from 0 to 1, of
--   1. the configured quest rewards which aren't equipment, and
--   2. the items of players which only exist as a single piece (e.g. jewels) and are such a reward.
-- Not changed: broken equipment, stackable items like potions, items of NPC shops, all other values.
-- It can be run again: a second run changes nothing, unless a quest rewarded such an item in between.
--
-- 1. Back up:      pg_dump -Fc -d openmu > openmu-before-repair.dump
-- 2. Stop the game server container (keep Postgres running). A running server would overwrite the change.
-- 3. Run this, check the counts, then COMMIT (or ROLLBACK).
-- 4. Start the game server.
BEGIN;

-- The definitions of all items which are rewarded by quests and aren't equipment.
CREATE TEMP TABLE reward_definitions ON COMMIT DROP AS
SELECT DISTINCT d."Id", d."Durability" AS maximum_pieces
FROM config."QuestReward" r
JOIN data."Item" i ON i."Id" = r."ItemRewardId"
JOIN config."ItemDefinition" d ON d."Id" = i."DefinitionId"
WHERE d."ItemSlotId" IS NULL;

-- The items of the players which get repaired.
CREATE TEMP TABLE empty_player_items ON COMMIT DROP AS
SELECT i."Id", i."DefinitionId"
FROM data."Item" i
JOIN reward_definitions d ON d."Id" = i."DefinitionId"
WHERE i."Durability" = 0
  AND d.maximum_pieces = 1
  AND i."ItemStorageId" IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM config."MonsterDefinition" m WHERE m."MerchantStoreId" = i."ItemStorageId");

-- Overview: what gets repaired.
SELECT split_part(d."Name"::text, '||', 1) AS item, count(*) AS repaired_player_items
FROM empty_player_items e
JOIN config."ItemDefinition" d ON d."Id" = e."DefinitionId"
GROUP BY 1
ORDER BY 1;

UPDATE data."Item" i
SET "Durability" = 1
FROM empty_player_items e
WHERE i."Id" = e."Id";

UPDATE data."Item" i
SET "Durability" = 1
FROM config."QuestReward" r, reward_definitions d
WHERE i."Id" = r."ItemRewardId"
  AND d."Id" = i."DefinitionId"
  AND i."Durability" = 0;

-- Check: both must be 0.
SELECT 'empty quest rewards left' AS what, count(*)
FROM config."QuestReward" r
JOIN data."Item" i ON i."Id" = r."ItemRewardId"
JOIN reward_definitions d ON d."Id" = i."DefinitionId"
WHERE i."Durability" = 0
UNION ALL
SELECT 'empty player items left', count(*)
FROM data."Item" i
JOIN empty_player_items e ON e."Id" = i."Id"
WHERE i."Durability" = 0;

-- Looks right?  COMMIT;    Otherwise:  ROLLBACK;
