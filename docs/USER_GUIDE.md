# User guide

The window has a list of sections on the left. At the top right, **Editing server** picks the server that the
settings sections change.

Settings take effect only when the server's cfg is saved (**Preview and save cfg**) or when the server is
started; starting always shows the preview first.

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
The duplicate gets the next free port and its own cfg name.

A server counts as *Running* only once it answers the standard status query. Starting a process is not enough.
*Failed to start* and *Crashed* show the reason when the console gave one. *Recent activity* lists what the
program did.

## Server Instances

The server list, with **New server (wizard)**. The wizard asks for:
1. the installation;
2. LAN or Internet;
3. names and passwords;
4. maximum players and game type;
5. the start map.

For the selected server:

| Field | Meaning |
|---|---|
| Game installation | Which game and build runs it. |
| Hosting | LAN (`dedicated 1`) or Internet (`dedicated 2`). |
| UDP port | `net_port`. The program warns when another server uses the same port or the port is taken. |
| Start map | The map when there is no rotation. |
| Bot list file | A bot list cfg run after the map loads (`exec`). |
| Cfg file name / folder | Where the server cfg is written: the mod folder, `base`, or **home** (the server's own home folder, so nothing goes into the game folder). |
| Own home folder | Runs the server with its own `fs_homepath`. Recommended: archived settings, logs and ban lists stay with this server, and its console can be shown on Windows. |
| Console commands | Send commands and the stop request over RCON (needs an rcon password). |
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

## General Server Settings

Hosting mode and port, plus **Check network**, which shows:
- whether the port is free;
- the computer's addresses;
- firewall and port-forwarding advice.

Below that: identity, access (passwords are stored encrypted), players, game rules, and network and performance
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

The live console of the selected server, with search, an errors-only filter, follow, clear and save. Commands go
over RCON when the server has an rcon password. On Linux they can also go to the server's standard input.

On Windows the dedicated server writes its console into its own window, so the program reads it from the
engine's log in the server's own home folder. Leave **Own home folder** on to see it.

## Profiles and Presets

- Save the selected server as a profile, or create a server from a profile.
- Rename, duplicate or delete profiles.
- Import and export profiles. Exporting asks whether to include passwords; the default is no.

## Settings and Diagnostics

- Theme.
- Version information and the metadata versions.
- Data folder and logs.
- The list of backups, with **Restore**. A restore backs up the current file first.
