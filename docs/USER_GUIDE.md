# User guide

The window is one long page for the selected server.

- **Top bar:** the server picker with **New**, **Duplicate** and **Delete**; **Save cfg**, **Start** and **Stop**
  with the server's state; **Tools** (all servers, console, profiles, server list, game installations, settings);
  the theme button.
- **Jump to:** buttons that open a section and scroll to it.
- **Sections:** Server, then one section per rule, then Bots, Map rotation and All settings. Each rule section
  shows its choice drop-down in its header, so the whole server reads as a list of choices; open a section for
  its full editor (Force power and weapon checkboxes, saber system, blocking, every setting of that kind).

**Start** and **Restart** run the selected server’s saved cfg without rewriting it or creating a backup.
Use **Save cfg** first to apply changes to the file. If the file is missing, **Start** opens the save
preview. Canceling the preview cancels startup.

## First start and the last used server

On its first start the program looks for game installations and creates one server, **Vanilla Base JKA**: the
basic settings of a stock Base JKA server (Free For All on mp/ffa1, 8 players, LAN, no bots, no map rotation, no
mod options). Its values are base JKA's own defaults, taken from the OpenJK source; where a mod's build changed a
default (NicJK's fraglimit, for example), the cfg sets the base value back.

The program remembers the server you used last (selected or started) and opens on it next time, with all its
settings. Your own setups stay optional: keep them as profiles (for example with **Make a profile from a server
cfg**) and pick them when you create a server.

## Restoring a built-in setup

Stop the selected server and choose **Reset to defaults** in the top bar. A server created from a preset
returns to that preset. Other servers return to Vanilla Base JKA. Review the changes and choose **Save**
to replace the CFG, including custom commands, and back up the old file. Cancel leaves the server and file
as they were. The server name, hostname, installation, CFG location, hosting mode, port and passwords stay
with the instance. An ordinary **Save cfg** still keeps handwritten lines.

For a separate copy, open **Tools → Profiles and Presets**, select a built-in setup and choose
**Create from preset**. The first five NicJK gameplay presets that use a mixed roster look for
`bots_mixed.cfg` in the game folders and fall back to their original list if installed. ROTS and
ROTS + SWTOR keep their own rosters. Each named mode sets its own combat and Force switches.

## Selecting the dedicated server

Choose **Dedicated server** on the main page or use **Browse** for another executable. The selected
server remembers that choice. Stop a running server before switching. Each executable has a separate
game installation entry with its own mod folder and discovery results. Selecting a different engine
while editing a NicJK-only preset switches to a compatible server and keeps the original preset.

## Sections

The whole server on one page:
- **Server:** name, game, name in the server list, LAN or Internet, max players, UDP port, join and rcon
  passwords.
- **Rules:** one drop-down per kind of rule. Each kind sets its own settings, so any combination works:

  | Rule | Choices |
  |---|---|
  | Game mode | the build's own game types: FFA, Holocron FFA, Jedi Master, Duel, Power Duel, Team FFA, Siege, CTF, CTY |
  | Limits | Base JKA defaults, 200 kills, 200 kills with no capture limit, ESL Duel, ESL FFA, ESL Team FFA |
  | Saber system | the build's systems: JKA, JK2 1.02 (also sets sv_fps 20), jka_jk2_1.02 |
  | Blocking | Base JKA blocking, Manual Block Button, tuned automatic blocking |
  | Lightning blocking | off (base JKA), on (each blocked hit costs 5 force) |
  | Force powers | Base JKA defaults, all powers, all powers with fast regeneration, ESL Duel force, ESL Team FFA force |
  | Force sides | One side or light and dark together, on supported NicJK builds |
  | Weapons | Base JKA defaults, sabers only, sabers and melee |
  | Gameplay rules | game defaults, Vanilla Base JKA enforcement, ESL enforcement, JK2 1.02 server rules |
  | Server behaviour | Base JKA defaults, public NicJK server, public NicJK server with rate 25000 |

  The values come from real server cfgs (each choice names its file). Settings the selected build doesn't have
  are left out. A line whose values were changed in a detailed editor shows *Custom*; picking a choice replaces
  them. **Details** opens the full editor for that line.
- With NicJK installed, the server list includes **NicJK Base JKA FFA**, **NicJK JK2 1.02 FFA**,
  **NicJK jka_jk2_1.02 FFA** and **NicJK Base JKA Expanded FFA**. ESL Duel, ESL FFA and ESL Team FFA
  are also available. ServerForge creates each preset once and uses its bot list if present.
- NicJK-only choices and sections are hidden when the selected game isn't NicJK.
- **Add-ons:** a bot list (or no bots) and a map rotation (or none, or **Automatic**: the game cycles through every
  installed map that supports the game mode, g_autoMapCycle). Rotation maps that aren't installed are skipped
  when the cfg is written; if none is installed, the server starts on a base map for the game mode (mp/ffa1,
  mp/duel1, mp/ctf1 or mp/siege_hoth). With a rotation, the start map box lists
  that rotation's maps and picks the step it starts on; without one, the server loads the start map and stays
  there (mp/ffa1 when none is set). **Import from a cfg**
  reads a rotation out of an existing server cfg, including steps that set their own limits (ESL duel maps).

**Edit in Notepad** is on every section:
- on a rule section it opens the rule choices (`rulesets.json`). The first time, the built-in file is copied to
  the program's data folder, and from then on that copy is used; saving it reloads the choices, and deleting it
  goes back to the built-in ones;
- on Bots it opens the selected bot list file (a backup is made first);
- on Map rotation it writes the rotation to a cfg file in the data folder and reads it back each time it is saved.

**Open cfg in Notepad** in the top bar opens the server's saved cfg. Lines added outside the JA_ServerForge block
are kept when the program saves again.

## Dashboard

A card for each server shows:
- its game and executable;
- its folder;
- its map, which is the live map while it runs;
- LAN or Internet, and its port;
- its maximum players;
- its process ID and uptime;
- its profile.

Buttons: **Start**, **Stop**, **Restart**, **Console**, **Preview cfg**, **Open folder**, **Duplicate**.
The duplicate uses the shared port and gets its own cfg name.

A server counts as *Running* only once it answers the standard status query. Starting a process is not enough.
*Failed to start* and *Crashed* show the reason when the console gave one. *Recent activity* lists what the
program did.

## Server Instances

The server list, with **New server (wizard)**. The wizard asks for:
1. what to start from: **Vanilla Base JKA** (the default), the **last used server** (a copy of all its settings,
   passwords included), or a saved **profile**; the next steps are filled in from it;
2. the installation;
3. LAN or Internet;
4. names and passwords;
5. maximum players and game type;
6. the start map.

For the selected server:

| Field | Meaning |
|---|---|
| Game installation | Which game and build runs it. |
| Hosting | LAN (`dedicated 1`) or Internet (`dedicated 2`). |
| UDP port | `net_port`. New servers use the shared port, initially UDP 29071. Only one server can run on a given port at a time. |
| Start map | The map when there is no rotation. |
| Bot list file | A bot list cfg run after the map loads (`exec`). |
| Cfg file name / folder | Where the server cfg is written: the mod folder, `base`, or **home** (the server's own home folder, so nothing goes into the game folder). |
| Own home folder | Runs the server with its own `fs_homepath`. Recommended: archived settings, logs and ban lists stay with this server, and its console can be shown on Windows. |
| Console commands | Allow RCON as a fallback when a password is configured. Local access works independently. |
| Extra command-line arguments | Added to the command line, for example `+set com_hunkmegs 512`. |

**What will run** shows the exact command line and cfg path.

**Import settings from an existing cfg** reads a cfg's settings, its rotation and its `exec bots...` line into
the server. Reading never runs anything.

## Game Installations

- **Find installations automatically** looks in Steam libraries and the usual GOG and CD folders.
- **Add a game folder...** takes the folder that contains `base`.

For each installation you choose:
- the dedicated executable;
- the mod folder (`fs_game`);
- the game support, which is normally automatic.

You also see:
- how it was recognised, and with what confidence;
- how many options the build has;
- which saber systems it offers.

**Discover options** starts the dedicated server once, briefly, to have it list its own cvars and commands; see
[Configuration discovery](CONFIGURATION_DISCOVERY.md). **Import a cvar list...** does the same from a saved
console log.

To switch between setups on the same address, stop the running server first. In **Server Instances**,
enter the UDP port and choose **Use for all servers**. This changes every saved instance and the default
for future servers. To run two at once, give one a different port. The launcher passes the port before
the game reads the CFG.

## General Server Settings

Hosting mode and port, plus **Check network**, which shows:
- whether the port is free;
- the computer's addresses;
- firewall and port-forwarding advice.

Below that: identity, access (the password store uses Windows account encryption or an owner-only file on Linux), players, game rules, and network and performance
settings. Each is shown only if the build has it.

## Setting rows

Every setting row shows:
- its name and cvar;
- badges:
  - **verified**: checked by hand;
  - **source**: read from the game source;
  - **runtime**: reported by the build;
  - **imported**;
  - **custom**;
  - **unverified**;
  - **map change** or **start-up only**: when the setting takes effect;
  - **NicJK**;
  - **set**: changed on this server;
- the control the metadata allows.

Hover for the full source information. **Default** removes the setting from this server, so the game uses its
own default. An empty text box also means "not set".

## NicJK Configuration, Saber Combat, Manual Blocking

See [NicJK features](NICJK_FEATURES.md).

## Bot Manager

See [Bot Manager](BOT_MANAGER.md).

## Map Cycles

See [Map cycles](MAP_CYCLES.md).

## Force Rules and Weapon Rules

Bitmask settings as checkboxes:
- For "...Disable" settings, a ticked box means *allowed*.
- For other bit lists such as `g_startingWeapons`, a ticked box means *on*.

The value the game reads is shown below. **Tick all**, **Untick all** and **Default** are there for speed. The
other Force and weapon settings follow below the bit lists.

## Advanced Cvars

- **All settings**: everything the build has, filtered by area. Debug, cheat and client-side cvars are hidden
  unless you tick them. You can:
  - add a custom setting;
  - import settings from a cfg (commands in it are never run);
  - compare with a cfg;
  - export the cfg (it asks before writing passwords).
- **Raw cfg (expert)**: the text that saving would write. Edit it and **Apply** to take its settings into the
  server.
- **Commands**: the build's console commands.

## Server Console

Press **Start**. Confirm the preview if the cfg is missing. After the server reports a running map,
its console opens just below the top navigation row. Enter commands such as `status` there.
Click **Dedicated server console** next to **All settings** to collapse it or show it again. The panel follows the selected
running server, and closes when the server stops. Discovery and
configuration previews keep the console closed. The local operator has full game-console control
under the current Windows account. No RCON password is required.

**Tools → Server Console** provides search, filtering, follow and save. It tries local input first
and can fall back to RCON if you have enabled it and supplied the server password.

On Windows the dedicated process runs with a hidden console. ServerForge reads its output from the
engine's log in the server's own home folder. Leave **Own home folder** on to see it.

## Profiles and Presets

- Save the selected server as a profile, or create a server from a profile.
- Rename, duplicate or delete profiles.
- **Make a profile from a server cfg**: reads an existing cfg (settings, map rotation, bot list, start map)
  into a new profile. Nothing in the file is run, and passwords in it are left out.
- Import and export profiles. Exporting asks whether to include passwords; the default is no.

## Settings and Diagnostics

- Theme.
- Version information and the metadata versions.
- Data folder and logs.
- **Restore** lists available backups. Each server keeps its most recent CFG backup. Saving or
  resetting a changed CFG replaces the previous backup after the write succeeds. Restoring a CFG
  keeps the version you just replaced, so you can undo the restore. Each bot list and map rotation CFG also keeps
  one backup per file path. Opening a list or rotation in Notepad takes a snapshot before editing.
  Files in different folders have separate histories even when their names match.
