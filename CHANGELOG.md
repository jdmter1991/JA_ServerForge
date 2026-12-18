# Changelog

## 0.1.0 (2026-12-18)

First version.

- **Installations:** automatic discovery (Steam libraries, GOG and CD folders) or any folder; dedicated
  executable and mod folder selection; recognition of NicJK, OpenJK, base JKA and other mods, with evidence and
  confidence; manual override.
- **Option lists:**
  - generated from the NicJK (commit 712d035d2) and OpenJK (e0d2d8e) source, plus hand-checked NicJK saber
    systems and blocking modes;
  - checked against the selected build by option discovery (`cvarlist` and `cmdlist` from a short LAN run with a
    temporary home folder), an imported cvar list, or the strings in its binaries.
- **NicJK:** Saber Combat (JKA, JK2 1.02, jka_jk2_1.02, including its profile values), Manual Blocking (Manual
  Block Button, older builds' MB2 blocking, block tuning), NicJK Configuration.
- **Force and weapon rules** as checkbox lists, with bit positions from the game's enums.
- **Bot Manager:** bot discovery from `bots.txt` and `.bot` files (including inside pk3s); visual bot list editing
  with drag-and-drop; `addbot` files kept with their comments; checks.
- **Map Cycles:** map discovery with arena names and types; rotations as `vstr` chains with an optional game type
  per map; import from existing cfgs; saved rotations.
- **Servers:**
  - a wizard;
  - several instances, each with its own port, cfg, home folder and log;
  - LAN and Internet modes with network checks;
  - start, stop and restart;
  - running state and map from status queries;
  - a live console (the engine's log) with RCON commands.
- **Cfg files:**
  - parsed by the engine's rules;
  - unknown lines kept;
  - injection-safe values;
  - a preview of changes before every save;
  - backups and restore.
- **Profiles:** portable JSON, with passwords left out unless chosen. Passwords are kept in an encrypted store
  on Windows.
- Light and dark themes.
