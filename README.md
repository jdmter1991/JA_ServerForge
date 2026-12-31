# JA_ServerForge

A desktop program for setting up, running and watching Jedi Academy multiplayer dedicated servers, without
editing cfg files by hand. It is built first for **NicJK**, with full sections for its saber systems, Manual
Block, Force and weapon rules and its own options. It also works with **base Jedi Academy**, **OpenJK** and any
other multiplayer mod, through a generic mode.

- JA_ServerForge: https://github.com/jdmter1991/JA_ServerForge
- NicJK Unlimited: https://github.com/jdmter1991/NicJK_Unlimited

JA_ServerForge is a standalone program. It doesn't need the NicJK source code, Visual Studio or .NET installed.
Point it at a Jedi Academy installation, set the server up in its windows, save, and start hosting.

## What it does

- **Finds your game**: Steam, GOG and CD installs, or any folder you pick. It lists the dedicated
  executables and mod folders, and recognises NicJK, OpenJK, base JKA or an unknown mod, showing the evidence.
- **Knows the real options of your build**:
  - It ships option lists generated from the NicJK and OpenJK source code.
  - It checks them against the selected build by reading its files, or by starting it once briefly
    ("option discovery").
  - Options your build doesn't have are hidden, and options the program didn't know about appear.
  - Nothing is guessed: controls such as toggles, drop-downs and bit lists only appear where the source
    proves the type.
- **NicJK sections**:
  - **Saber Combat:** pick the saber system. JKA, the direct JK2 1.02 port and jka_jk2_1.02 are listed
    separately, from the build's own list.
  - **Manual Blocking:** the Manual Block Button and block tuning.
  - **NicJK** groups the installed build's custom options, starting with movement, melee and Force powers.
  - **NicJK Base JKA Expanded FFA** combines Base JKA sabers, expanded moves and tuned automatic blocking.
- **Force and weapon rules**: checkbox lists for `g_forcePowerDisable`, `g_weaponDisable` and similar
  settings. The bit positions come from the game's own enums.
- **Bot Manager**:
  - Lists every bot the installation can add (`botfiles/bots.txt`, `scripts/*.bot`, inside pk3s).
  - Builds bot lists visually: add, remove, reorder by dragging, set skill and team, turn bots off and on.
  - Saves them in the game's own `addbot` cfg format, keeping your comments.
- **Map Cycles**: lists installed maps, with names and game types from their `.arena` files, and builds a
  rotation as the standard `map X; set nextmap vstr Y` chain. It also imports the rotations in your existing
  cfgs.
- **Servers**:
  - Switch presets on a shared UDP port (29071 by default). For simultaneous servers, assign distinct ports.
  - **Reset to defaults** previews the selected preset and backs up the old CFG on save. Each server keeps its own name, home folder, passwords and log.
  - Start, stop and restart them, and see when each one is really up and which map it runs.
  - Select the dedicated executable on the setup screen. Start opens a local console inside ServerForge
    once the server is running. Local commands work without an RCON password or Windows elevation.
- **Safe config files**:
  - Every save shows a preview of what changes.
  - The old file is backed up first.
  - Lines the program doesn't manage are kept.
  - Server names, passwords and bot names can't inject console commands.
- **Profiles**: save a whole server set-up as a portable JSON file. Passwords are left out unless you ask.

## Download

[Windows x64 ZIP](https://github.com/jdmter1991/JA_ServerForge/releases/download/latest-build/JA_ServerForge-win-x64.zip) · [Windows installer](https://github.com/jdmter1991/JA_ServerForge/releases/download/latest-build/JA_ServerForge-setup.exe) · [Linux x64 ZIP](https://github.com/jdmter1991/JA_ServerForge/releases/download/latest-build/JA_ServerForge-linux-x64.zip) · [SHA-256 checksums](https://github.com/jdmter1991/JA_ServerForge/releases/download/latest-build/SHA256SUMS.txt)

These links update after a successful build of the current main branch.

Unpack it and run `JA_ServerForge`. See [docs/INSTALLATION.md](docs/INSTALLATION.md).

JA_ServerForge contains no Jedi Academy files: it works with the game you already have.

## Documentation

| | |
|---|---|
| [Installation](docs/INSTALLATION.md) | Download, run, where data is kept |
| [User guide](docs/USER_GUIDE.md) | Every section of the program |
| [Server setup](docs/SERVER_SETUP.md) | From nothing to a running server; LAN and Internet |
| [NicJK features](docs/NICJK_FEATURES.md) | Saber systems, Manual Block, NicJK options |
| [Bot Manager](docs/BOT_MANAGER.md) | Bot lists |
| [Map cycles](docs/MAP_CYCLES.md) | Rotations |
| [Mod compatibility](docs/MOD_COMPATIBILITY.md) | NicJK, base JKA, OpenJK, other mods |
| [Configuration discovery](docs/CONFIGURATION_DISCOVERY.md) | Where option information comes from |
| [Troubleshooting](docs/TROUBLESHOOTING.md) | When a server won't start, and other problems |
| [Development](docs/DEVELOPMENT.md) | Building, tests, regenerating metadata |
| [Release](docs/RELEASE.md) | Packaging and publishing |
| [Changelog](CHANGELOG.md) | |

## License

GPL-2.0-or-later, the same license as OpenJK and NicJK, whose source the packaged option lists are generated
from. See [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
