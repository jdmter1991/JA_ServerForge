# Configuration discovery

JA_ServerForge never guesses an option. Every setting shows where its information came from:

| Badge | Source |
|---|---|
| verified | Checked by hand against the source, in `tools/metadata/*.curated.json` |
| source | Read automatically from the game's source code |
| runtime | Reported by the running build (`cvarlist`) |
| imported | Found in a cfg file you imported |
| custom | Added by you |
| unverified | Nothing confirms it (generic mode) |

## 1. Packaged option lists (from source)

`tools/JA_ServerForge.ManifestGen` reads an OpenJK-family source tree and writes a versioned JSON manifest
(`src/JA_ServerForge.Core/Metadata/Packaged/*.manifest.json`). It reads:

- **Game cvars:** every `XCVAR_DEF(name, default, update, flags, announce)` in `codemp/game/g_xcvar.h` (or a
  classic `cvarTable` in `g_main.c`), and every `trap->Cvar_Register(&var, "name", "default", flags)` in the game
  code.
- **Engine cvars:** every `Cvar_Get("name", "default", flags[, "description"])` in `codemp/server` and
  `codemp/qcommon`.
- **Flags**, giving restart requirements: `CVAR_LATCH` means the change applies at the next map, `CVAR_INIT`
  means start-up only, `CVAR_ROM` means read-only.
- **Enums:** `gametype_t`, `forcePowers_t`, `weapon_t`.
- **Types, from how the code uses each cvar:**
  - `.value` means a decimal number.
  - `.string` only means text.
  - `.integer` used only as a true/false test, with a default of 0 or 1, means on/off.
  - Compared with an enum's names (for example `g_gametype.integer < GT_TEAM`) means a choice from that enum.
  - Tested bit by bit against an enum means a bit list. The generator follows a direct
    `cvar & (1 << FP_PUSH)`, a loop to `NUM_FORCE_POWERS`, a local copy, or a function parameter. Each bit's
    position is the enum value.
  - Anything else stays a plain value.
- **Descriptions:** the source's own comments next to the cvar, without author tags.
- **Commands:** `Cmd_AddCommand` in the engine and the game's server command table.
- **The NicJK-only tag:** an option whose name upstream OpenJK doesn't have.

The curated file adds the saber systems, blocking modes, display names, and cvars of older NicJK builds. Each
entry cites its source.

## 2. Checking the selected build

### Option discovery (runtime)

**Game Installations, Discover options** asks you first, then starts the dedicated server once:

- in LAN mode (`dedicated 1`), so it never registers with a master server;
- on a free port;
- with a temporary `fs_homepath`, so it writes nothing into the game folder;
- loading one map (so the game module registers its cvars), running `cvarlist` and `cmdlist`, then `quit`.

The output is kept in the data folder's `discovery/` folder. You can also **Import a cvar list...** from any saved
console log containing `cvarlist` output. To make one, type `cvarlist` in a server console with `logfile 2` set,
and use the `qconsole.log`.

### Binary check

Without discovery, each option's name is looked for in the executable and game module. This is weaker evidence,
labelled as such.

## 3. Existing cfg files

Importing a cfg (Server Instances, Advanced Cvars, Map Cycles, Bot Manager) only **parses** it, the way the
engine would split it into commands. Nothing in it runs.

Settings the metadata doesn't know about are kept and marked *imported*. When saving into an existing cfg, lines
the program doesn't manage (comments, unknown commands, cvars it didn't change) are written back unchanged.

## Safe values

The engine has no escape character, so a double quote, a semicolon or a line break inside a value would end it
and start a new command. JA_ServerForge refuses those characters in every value it writes. It also refuses a
backslash in values that go into the server info string, and values longer than the engine's 255-character limit.
So a server name, password or bot name can never add console commands to a cfg.
