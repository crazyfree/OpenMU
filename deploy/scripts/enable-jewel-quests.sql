-- Enables the quests again which disable-jewel-quests.sql disabled. The steps are the same as there.
BEGIN;

UPDATE config."QuestDefinition"
SET "MinimumCharacterLevel" = "MinimumCharacterLevel" - 1000,
    "MaximumCharacterLevel" = "MaximumCharacterLevel" - 1000
WHERE "Group" IN (15, 18, 19)
  AND "MinimumCharacterLevel" > 1000
  AND "MaximumCharacterLevel" > 1000;

-- Check: must be 0.
SELECT count(*) AS disabled_quests_left
FROM config."QuestDefinition"
WHERE "MinimumCharacterLevel" > 1000;

-- Looks right?  COMMIT;    Otherwise:  ROLLBACK;
