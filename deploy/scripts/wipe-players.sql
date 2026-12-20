-- Removes all characters and keeps the accounts, e.g. before the open beta of a server.
--
-- Deleted: the characters with everything which belongs to them (items, skills, quests, ...), the
-- items and Zen in the account vaults, the unlocked character classes, guilds, friends, letters, rankings,
-- gens and castle siege registrations. Bot accounts are deleted completely - the bot feature
-- generates them again.
-- Kept: the accounts (login, password, e-mail, state, language, cash shop coins and storage), the
-- characters of the accounts listed in kept_accounts (e.g. a game master), and the game
-- configuration: maps, monsters, NPC shops, quest rewards, drops, plugins, admin users, news.
--
-- 1. Back up:      pg_dump -Fc -d openmu > openmu-before-wipe.dump
-- 2. Stop the game server container (keep Postgres running).
-- 3. Run this, check the counts, then COMMIT (or ROLLBACK).
-- 4. Start the game server. Bots (if enabled) are generated again.
BEGIN;

-- The accounts which keep their characters, vault items and vault Zen, by login name.
CREATE TEMP TABLE kept_accounts ON COMMIT DROP AS
SELECT "Id" FROM data."Account" WHERE "LoginName" IN ('leogm');

CREATE TEMP TABLE kept_characters ON COMMIT DROP AS
SELECT "Id" FROM data."Character" WHERE "AccountId" IN (SELECT "Id" FROM kept_accounts);

-- The item storages of the NPC shops, which must never be touched.
CREATE TEMP TABLE merchant_storages ON COMMIT DROP AS
SELECT "MerchantStoreId" AS id FROM config."MonsterDefinition" WHERE "MerchantStoreId" IS NOT NULL;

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

-- Bot accounts: deleted completely, with their vaults and characters. Deleting an item storage
-- deletes its items and cascades to the owning account or character.
DELETE FROM data."ItemStorage"
WHERE "Id" IN (
    SELECT "VaultId" FROM data."Account" WHERE "IsBot" AND "VaultId" IS NOT NULL
    UNION
    SELECT c."InventoryId" FROM data."Character" c JOIN data."Account" a ON a."Id" = c."AccountId"
    WHERE a."IsBot" AND c."InventoryId" IS NOT NULL)
  AND "Id" NOT IN (SELECT id FROM merchant_storages);
DELETE FROM data."Account" WHERE "IsBot" AND "Id" NOT IN (SELECT "Id" FROM kept_accounts);

-- Characters: their inventories (with the items, cascading to the characters), then the ones
-- without an inventory (skills, stats, quests, rankings, gens ... cascade).
DELETE FROM data."ItemStorage"
WHERE "Id" IN (
    SELECT "InventoryId" FROM data."Character"
    WHERE "InventoryId" IS NOT NULL AND "Id" NOT IN (SELECT "Id" FROM kept_characters))
  AND "Id" NOT IN (SELECT id FROM merchant_storages);
DELETE FROM data."Character" WHERE "Id" NOT IN (SELECT "Id" FROM kept_characters);

-- Clear vault items and Zen while keeping the vaults themselves.
DELETE FROM data."Item"
WHERE "ItemStorageId" IN (
    SELECT "VaultId" FROM data."Account"
    WHERE "VaultId" IS NOT NULL AND "Id" NOT IN (SELECT "Id" FROM kept_accounts))
  AND "ItemStorageId" NOT IN (SELECT id FROM merchant_storages);

UPDATE data."ItemStorage" v
SET "Money" = 0
FROM data."Account" a
WHERE v."Id" = a."VaultId"
  AND a."Id" NOT IN (SELECT "Id" FROM kept_accounts)
  AND v."Id" NOT IN (SELECT id FROM merchant_storages)
  AND v."Money" <> 0;

-- The character classes which the accounts unlocked by the progress of their characters.
DELETE FROM data."AccountCharacterClass" WHERE "AccountId" NOT IN (SELECT "Id" FROM kept_accounts);

-- Sender appearances of the deleted letters.
DELETE FROM data."AppearanceData" a
WHERE NOT EXISTS (SELECT 1 FROM data."LetterBody" b WHERE b."SenderAppearanceId" = a."Id");

-- Check: the accounts are still there, only the kept characters are left, the configuration too.
SELECT 'accounts (kept)' AS what, count(*) FROM data."Account"
UNION ALL SELECT 'bot accounts left', count(*) FROM data."Account" WHERE "IsBot"
UNION ALL SELECT 'characters left: ' || coalesce(string_agg("Name", ', '), '-'), count(*) FROM data."Character"
UNION ALL SELECT 'guilds left', count(*) FROM guild."Guild"
UNION ALL SELECT 'player items left (kept accounts)', count(*) FROM data."Item" i
  WHERE i."ItemStorageId" IS NOT NULL AND i."ItemStorageId" NOT IN (SELECT id FROM merchant_storages)
UNION ALL SELECT 'vaults with Zen left (accounts subject to wipe)', count(*)
  FROM data."ItemStorage" v JOIN data."Account" a ON a."VaultId" = v."Id"
  WHERE a."Id" NOT IN (SELECT "Id" FROM kept_accounts)
    AND v."Id" NOT IN (SELECT id FROM merchant_storages) AND v."Money" <> 0
UNION ALL SELECT 'NPC shop items (kept)', count(*) FROM data."Item" i
  WHERE i."ItemStorageId" IN (SELECT id FROM merchant_storages)
UNION ALL SELECT 'quest reward items (kept)', count(*) FROM config."QuestReward" q JOIN data."Item" i ON i."Id" = q."ItemRewardId"
UNION ALL SELECT 'maps (kept)', count(*) FROM config."GameMapDefinition";

-- Looks right?  COMMIT;    Otherwise:  ROLLBACK;
