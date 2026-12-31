# Maintenance scripts

SQL scripts for server operators. Run them against the OpenMU database
(PostgreSQL) with the game server stopped, and back up the database first.

## Wipe the characters, keep the accounts and the configuration

[wipe-players.sql](wipe-players.sql) gives every player a fresh start, for example
before the open beta of a server:

* **Deleted:** all characters with everything which belongs to them (items,
  skills, quests, …), the items and Zen in the account vaults, the character classes the
  accounts unlocked, guilds, friends, letters, rankings, gens and castle siege
  registrations. Bot accounts are deleted completely; the bot feature generates
  them again at the next start.
* **Kept:** the accounts — login, password, e-mail, state, language, cash shop
  coins and storage — so the players log in as before and create new characters.
  The game configuration stays as it is, too: maps, monsters, NPC shops, quest
  rewards, drops, plugin settings, the admin panel users and the news.

Unlike the `-reinit` startup parameter or the reset on the setup page of the admin
panel, it doesn't recreate the configuration from the default data, so your
changes to it are kept.

Accounts which keep their characters, vault items and vault Zen, e.g. the one of a game
master, are listed by login name at the top of the script:

```sql
SELECT "Id" FROM data."Account" WHERE "LoginName" IN ('leogm');
```

Steps, with the all-in-one deployment as example:

```bash
# 1. Back up
docker exec database pg_dump -Fc -U postgres -d openmu > openmu-before-wipe.dump

# 2. Stop the game server, keep the database running
docker stop openmu-startup

# 3. Run the script in psql, check the counts it prints, then type COMMIT; (or ROLLBACK;)
docker cp wipe-players.sql database:/tmp/wipe-players.sql
docker exec -it database psql -U postgres -d openmu
#    in psql:  \i /tmp/wipe-players.sql
#    check the counts, then:  COMMIT;   (or ROLLBACK;)   and  \q

# 4. Start the game server again
docker start openmu-startup
```

If the bot feature is enabled, it generates the bot population again at the next
start.

Some items look like player data but belong to the configuration: the items of the
NPC shops (the item storages of the merchants) and the item rewards of quests are
stored in the same tables as the player items. The script never deletes them, and
its final check shows their counts.

What the script doesn't reset: the state of the castle siege cycle and of Crywolf
(e.g. the health of the castle gates and statues). The owner guild of the castle is
removed with the guilds.

## Repair quest rewards with a quantity of 0

[repair-empty-quest-rewards.sql](repair-empty-quest-rewards.sql) sets the quantity of
items to 1 which quests rewarded with a quantity of 0, e.g. the Jewel of Chaos of "The
Beginning of Requests". It also repairs the configured quest rewards they were copied
from. Broken equipment, stackable items like potions and the items of NPC shops stay as
they are.

The steps are the same as above: back up, stop the game server, run the script in
psql, check the counts, `COMMIT;` and start the game server again. The two counts at
the end must be 0. A game server without the fix for the quest rewards stops rewarding
empty items after the repair, too, because the configured rewards are repaired as well.
