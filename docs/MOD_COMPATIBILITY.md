# Mod compatibility

JA_ServerForge separates what every Jedi Academy server has from what one game or mod adds. Each game is
described by an **adapter**; a generic adapter handles everything else.

| Adapter | Recognised by | Option list it starts from |
|---|---|---|
| **NicJK** | executable named `nicjk*`, the text "NicJK" in the binaries, a `nicjk` mod folder, NicJK cvars in the game module | NicJK source (packaged) plus the hand-checked saber systems and blocking modes |
| **OpenJK** | executable named `openjk*`, the text "OpenJK" in the executable | upstream OpenJK source (packaged) |
| **Base Jedi Academy** | the original `jampDed.exe` / `linuxjampded` | OpenJK's list, which keeps base JKA's cvars; marked as such |
| **Generic** | always available | OpenJK's list with every entry marked *unverified*, kept only where the build is shown to have it |

Recognition shows its evidence and confidence (**Game Installations, Recognition**). If it gets it wrong, pick the
adapter by hand under **Game support**.

## What is checked against your build

Whatever the adapter, the option list is checked against the selected build:

- **Option discovery** (the build's own cvar list). This is the most reliable check: an option is offered only
  if the build listed it, and options the build has that no list knew about are added.
- Without discovery, the program looks for each option's name in the dedicated executable and the game module
  (`jampgamex86_64.dll`, `jampgamex86.dll`, `jampgame*.so`).
- If neither can be checked, options are offered with a note that they couldn't be checked, except options kept
  only for older builds, which stay hidden.

NicJK-only sections (NicJK Configuration, Saber Combat, Manual Blocking) appear only when the selected
installation has those options. They never appear for base JKA, OpenJK or other mods. Settings are only written
when the build has them, apart from settings you add yourself in Advanced Cvars, which are written as entered and
flagged.

## Tested

| Game | What was tested |
|---|---|
| NicJK (Steam install, `nicjkded.x86_64.exe`, mod `nicjk`) | Recognition; discovery (883 cvars, 86 commands). Start in LAN mode with a generated cfg in the server's own home folder; status query; RCON; bots from a bot list; a two-map rotation moving on; switching to jka_jk2_1.02 (the game confirms it); two servers at once; clean stop. Nothing was written to the game folder. |
| Movie Battles II folder layout, other mods | Recognition falls back to generic with the mod folder detected, in automated tests. Not run live. |
| OpenJK, base JKA | Covered by the packaged OpenJK list and the automated tests. **Not tested live** against an OpenJK or original server. |

Compatibility that hasn't been tested live is not claimed: run **Discover options** for your build.

## Adding support for another mod

See [Development](DEVELOPMENT.md#adding-a-game-adapter). Until a mod has its own adapter, the generic mode with
option discovery gives:
- its real cvar list;
- the Advanced Cvars editor;
- bot lists;
- rotations;
- running and watching the server.
