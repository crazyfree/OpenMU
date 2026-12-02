-- Removes all accounts except the ones listed in kept_accounts, and everything belonging to them
-- (characters, items, vaults, guilds, friends, letters, rankings, gens, castle siege registrations).
-- Keeps the game configuration: maps, monsters, NPC shops, quest rewards, drops, plugins, admin
-- users, news.
--
-- 1. Back up:      pg_dump -Fc -d openmu > openmu-before-wipe.dump
-- 2. Stop the game server container (keep Postgres running).
-- 3. Run this, check the counts, then COMMIT (or ROLLBACK).
-- 4. Start the game server. Bots (if enabled) are generated again.
BEGIN;

-- The accounts to keep, by login name.
CREATE TEMP TABLE kept_accounts ON COMMIT DROP AS
SELECT "Id" FROM data."Account" WHERE "LoginName" IN ('leogm');

CREATE TEMP TABLE kept_characters ON COMMIT DROP AS
SELECT "Id" FROM data."Character" WHERE "AccountId" IN (SELECT "Id" FROM kept_accounts);

-- Letters: the body must go before its header. Letters to kept characters stay.
DELETE FROM data."LetterBody" b
USING data."LetterHeader" h
WHERE h."Id" = b."HeaderId" AND h."ReceiverId" NOT IN (SELECT "Id" FROM kept_characters);
DELETE FROM data."LetterHeader" WHERE "ReceiverId" NOT IN (SELECT "Id" FROM kept_characters);

-- Friend entries (no foreign keys): only the ones between kept characters stay.
DELETE FROM friend."Friend"
WHERE "CharacterId" NOT IN (SELECT "Id" FROM kept_characters)
   OR "FriendId" NOT IN (SELECT "Id" FROM kept_characters);

-- Guilds without a kept member (members, chat bindings and siege registrations cascade;
-- the castle owner is set to none).
DELETE FROM guild."Guild" g
WHERE NOT EXISTS (
  SELECT 1 FROM guild."GuildMember" m
  WHERE m."GuildId" = g."Id" AND m."Id" IN (SELECT "Id" FROM kept_characters));

-- Item storages of the deleted players: account vaults and character inventories. Deleting them
-- deletes their items, and cascades to the owning accounts and characters. NPC shop storages are
-- never touched.
CREATE TEMP TABLE player_storages ON COMMIT DROP AS
SELECT "VaultId" AS id FROM data."Account"
WHERE "VaultId" IS NOT NULL AND "Id" NOT IN (SELECT "Id" FROM kept_accounts)
UNION
SELECT "InventoryId" FROM data."Character"
WHERE "InventoryId" IS NOT NULL AND "Id" NOT IN (SELECT "Id" FROM kept_characters);
DELETE FROM player_storages
WHERE id IN (SELECT "MerchantStoreId" FROM config."MonsterDefinition" WHERE "MerchantStoreId" IS NOT NULL);
DELETE FROM data."ItemStorage" WHERE "Id" IN (SELECT id FROM player_storages);

-- Accounts without a vault, and anything left of them (characters, skills, stats, quests,
-- rankings ... cascade).
DELETE FROM data."Account" WHERE "Id" NOT IN (SELECT "Id" FROM kept_accounts);

-- Sender appearances of the deleted letters.
DELETE FROM data."AppearanceData" a
WHERE NOT EXISTS (SELECT 1 FROM data."LetterBody" b WHERE b."SenderAppearanceId" = a."Id");

-- Check: only the kept accounts are left, configuration is still there.
SELECT 'accounts left: ' || coalesce(string_agg("LoginName", ', '), '-') AS what, count(*) FROM data."Account"
UNION ALL SELECT 'characters left', count(*) FROM data."Character"
UNION ALL SELECT 'guilds left', count(*) FROM guild."Guild"
UNION ALL SELECT 'player items left (kept accounts)', count(*) FROM data."Item" i
  WHERE i."ItemStorageId" IS NOT NULL
    AND i."ItemStorageId" NOT IN (SELECT "MerchantStoreId" FROM config."MonsterDefinition" WHERE "MerchantStoreId" IS NOT NULL)
UNION ALL SELECT 'NPC shop items (kept)', count(*) FROM data."Item" i
  WHERE i."ItemStorageId" IN (SELECT "MerchantStoreId" FROM config."MonsterDefinition" WHERE "MerchantStoreId" IS NOT NULL)
UNION ALL SELECT 'quest reward items (kept)', count(*) FROM config."QuestReward" q JOIN data."Item" i ON i."Id" = q."ItemRewardId"
UNION ALL SELECT 'maps (kept)', count(*) FROM config."GameMapDefinition";

-- Looks right?  COMMIT;    Otherwise:  ROLLBACK;
