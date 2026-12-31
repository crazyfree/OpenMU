---
title: Plugins
sidebar_position: 8
description: Activate, deactivate and configure the plugins which implement the game features.
---

# Plugins

**Navigation:** *Configuration → Plugins* — route `/plugins`

Large parts of OpenMU are implemented as plugins: packet handlers, view plugins,
chat commands, periodic tasks, item crafting, quest logic, and much more. Each
plugin implements an **extension point** (a plugin interface), and the server
picks the plugins which are active for the client version it is serving.

This page lists every plugin the server knows and lets you turn it on and off.

## The list

| Column | Meaning |
|---|---|
| Extension point | The interface this plugin implements. Hover for its description. |
| Plugin name / Help | The display name. Hover over the name or expand Help to read the description. |
| Plugin type | The .NET type. Hover for its type id (a GUID). |
| Action | Activate/Deactivate and, if the plugin has one, its configuration |

Above the list you can filter by extension point, by name or description, and by
type. The name search highlights matching words in the expanded help text.

## Activating and deactivating

**Deactivate** disables a plugin, **Activate** enables it again. This is how you

* switch off a feature you do not want on your server,
* replace a built-in behaviour by your own plugin: deactivate the original,
  activate your extended or modified version.

:::warning[Deactivate carefully]
Many plugins are not optional features but the implementation of a game
mechanic — a packet handler or a view plugin. Deactivating one can make the
client behave strangely or disconnect. If in doubt, note the type name before you
change anything, so you can turn it back on.
:::

## Plugin configuration

Plugins with their own configuration have a ⚙ button which opens it. The
configuration is stored per plugin and, where applicable, per client version, so
the same plugin can behave differently for different clients.

The custom plugin configuration can also contain a *custom plugin source*, which
is how a plugin can be adapted without rebuilding the server.

## Periodic event server scope

Periodic tasks — invasions, Happy Hour, Blood Castle, Devil Square and the
like — run on every game server by default, each with its own copy of the
event. Their configuration has an **Active on servers** list: leave it empty
to keep the default, or tick selected servers to run the event only there.
Restricting an open-world event to selected servers keeps it contested —
players can't clear it on one server and farm it again on another, and a
no-PvP server doesn't become a risk-free farm.

A few semantics worth knowing:

* A forced start (game master command or admin action) starts the event on the
  server where it was requested — every game server runs its own copy, so a
  force never crosses servers. A game master on an excluded server only gets a
  note that the event isn't available there; nothing starts.
* Removing a server from the list stops new runs there, but a running event
  always finishes and cleans up. Open mini-game lobbies stay joinable until
  they end.
* An explicit selection pins today's servers: servers added later don't run
  the event until ticked. Leave the list empty to include future servers.
  Make sure the event server has headroom (`MaximumPlayers`) for players
  coming over from other servers.

## When do changes take effect?

Activation state is stored in the configuration. Depending on the extension
point, the change is picked up by the running server or requires a reload — use
**Reload configuration and restart all game servers** on the
[Servers page](servers.md) if you don't see an effect.

## Feature plugins

Some plugins are not a single mechanic but a whole feature with its own
configuration, grouped in the *Feature Plugins* extension point. They are
documented separately:

* [Server-side AI bots](../server-features/bots.md)

## Experience bonus for new players

The **New player experience bonus** plugin multiplies the experience of recently
registered accounts on the game servers without PvP. It's disabled by default,
and its default multiplier of 1 doesn't change anything either: activate it *and*
set the multiplier to use it.

| Setting | Meaning |
|---|---|
| Experience Multiplier | 1 = no bonus. It multiplies the experience rate of the server: 1.5 on a server with a rate of 0.8 results in 1.2. |
| Duration In Days | How long the bonus applies after the registration of the account |
| Registered Since (UTC) | Accounts which registered before get no bonus, e.g. the release date of the server |

The bonus applies to all characters of the account, to solo and party kills and to
master experience, but never to bots. Changes of these settings take effect at the
next kill, without a restart. The **Experience Rate** and the PvP setting of a game
server, in contrast, are loaded when the [game server](servers.md) starts.

## Game event publisher

The *Game Event Publisher* plugin publishes notable events of the game to the
whole server, so that external systems can react on them, for example a Discord
integration (see [Discord](../server-features/discord.md)). It's
disabled by default; activate it when such a system is connected.

It publishes:

* the opening, start and end of mini games, like Blood Castle, with the winner,
* the start and end of invasions, with the invaded maps,
* the state changes of the castle siege, with the owner of the castle,
* excellent and ancient items which are dropped by monsters,
* the kills of boss monsters,
* characters which reach a level or master level milestone,
* global notices which game masters send with the `!` chat prefix.

Each kind of event can be switched off in the plugin configuration. There you
also define which monsters are bosses, by their monster numbers (e.g. 275 for
Kundun), and which levels and master levels are milestones (by default, level
400).

## Discord integration of the client

The feature plugin *Discord integration of the client* tells game clients which
ask for it how the server is connected to Discord: the invite link, the Discord
application of the Rich Presence, the link of the account and which chats are
mirrored. It also lets players link their account from the client, and sends
them the messages written in Discord as such. See
[Discord](../server-features/discord.md#the-game-client).

## Server announcements

The *Server announcements* plugin shows a list of announcements to all players,
one after another, so that a game master doesn't have to type recurring ones
like rule reminders or a link to the community. It's disabled by default.

Its configuration has:

* the *Interval* between one announcement and the next (at least 10 seconds),
* the *Announcements*, each with its text and its message type, e.g. the golden
  message in the centre of the screen or a blue system message.

The announcements are shown in their order; after the last one, it starts over
with the first one. Each game server has its own rotation. The text can be translated:
players see the translation for their language, if there is one.

## Writing your own plugin

Implementing a plugin is documented next to the code, in the
[MUnique.OpenMU.PlugIns readme](https://github.com/MUnique/OpenMU/blob/master/src/PlugIns/Readme.md).

## Limit of the poison damage

Poison takes a percentage of the current health of a monster every 3 seconds and
ignores its defense, so even weak characters can kill a boss with it. The
**Poison damage limit** plugin caps the damage of each of these ticks. It's disabled
by default.

| Setting | Meaning |
|---|---|
| Maximum Damage Per Tick | Default: 600. At the usual 3 % per tick, this only affects monsters with more than 20000 health. |

The limit applies to poison of players on all monsters, but not to poison between
players or from monsters. Changes take effect at the next tick, without a restart.

## Chaos Machine rates for luck, skill and options

The **Chaos Machine: luck, skill and option rates** plugin configures how often mixes add
luck, the skill or an item option (+4, +8, +12). It's disabled by default, and the
built-in rates apply until you activate it. Its default values are the same rates,
rounded to two decimals, so activating it alone doesn't noticeably change anything.

All values are percentages. An option chance of 5 means that 5 % of all created items
get exactly that option.

| Setting | Default | Applies to |
|---|---|---|
| Chaos weapons: Luck / Skill | 5 / 7 | Chaos weapon mix |
| Chaos weapons: Option +4 / +8 / +12 | 4.33 / 3 / 1.67 | Chaos weapon mix |
| Chaos weapons: Bonus at 100 % success rate | 20 | Chaos weapon mix |
| 1st level wings: Luck | 5 | 1st level wings mix |
| 1st level wings: Option +4 / +8 / +12 | 4.33 / 3 / 1.67 | 1st level wings mix |
| 1st level wings: Bonus at 100 % success rate | 20 | 1st level wings mix |
| 2nd level wings: Option +4 / +8 / +12 | 7 / 3.67 / 1.67 | 2nd level wings and capes |
| 3rd level wings: Option +4 / +8 / +12 | 3.25 / 1.75 / 1 | 3rd level wings |
| Dinorant: Option / Second option | 31 / 21 | Dinorant mix |

The bonus depends on the success rate of the mix. With a bonus of 20, a mix with 50 %
success rate adds 10 percentage points to luck and to the skill, and 10 points in total
to the three option chances. Set it to 0 to get fixed chances.

Changes take effect at the next mix, without a restart.

Luck and the skill of all other mixes, e.g. luck of 2nd and 3rd level wings, are configured
with *Result Item Luck Option Chance* and *Result Item Skill Chance* in the settings of the
mix. The mixes for chaos weapons and 1st level wings ignore these two values.

## Login check for VPNs and emulators

The **Login check: log VPNs and emulators** plugin writes one line to the server log for every
login. It never refuses a login. It's disabled by default.

```
Login check: account [test1], IP 203.0.113.7, network: VPN, app: Android, device: 7K2M9QX4TB, emulator: yes (ComputerProcessor), VPN on device: no, mobile data: yes.
```

| Part | Meaning |
|---|---|
| network | *VPN* or *data center*, if the IP address is on one of the two lists, otherwise *normal*. *unknown* means that a list couldn't be loaded. |
| app | *Android* or *iOS*, if the mobile app sends a report about its device. |
| device | The scrambled ID of the phone. It stays the same when the IP address changes, so it shows which accounts are played on one phone. It survives a reinstall on Android, but not on iOS. |
| emulator | The signs which the Android app found: the name of the device (*EmulatorDevice*), a processor of a computer (*ComputerProcessor*) or files of an emulator (*EmulatorFiles*). |
| VPN on device | Whether a VPN was active on the Android device. |
| mobile data | Whether the Android device was connected over mobile data, like 4G or 5G. A device behind the hotspot of a phone shows *no*. |

The server downloads the two lists once a day from the configured addresses. Any text file with one
IPv4 network per line works. The addresses of the players are only looked up in these lists and
aren't sent anywhere.

Treat the result as a hint. Some VPNs aren't on the lists, and a modified app can hide the signs or send another device ID.
Several windows of an emulator look like different devices. There are also honest reasons for a VPN
or an emulator, and families share devices.
