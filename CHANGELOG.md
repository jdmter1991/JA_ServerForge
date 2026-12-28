# Changelog

## 0.2.0 (2026-12-29)

- Updated seven NicJK setups with explicit ROTS and SWTOR switches and local bot list fallback.
- Added a preset picker and a preview of the full CFG replacement for **Reset to defaults**.
  Saving backs up the old file and retains the server identity, network settings and credentials.
- New and duplicated instances use a shared UDP port, initially 29071. **Use for all servers**
  applies it to existing profiles. Starting a second server on an occupied port is blocked.
- Detect the SWTOR effects included in the unified NicJK assets package.

- Three NicJK presets: Revenge of the Sith FFA (only the fighters of that game), Revenge of the Sith + SWTOR Force
  powers FFA, and Base JKA Expanded + SWTOR Force powers FFA. The matching server cfgs and bot lists are in
  `server-configs/nicjk`. New map rotation "NicJK Prequels FFA".
- Server Setup has two new sections: **ROTS saber fighting** and **SWTOR Force powers**, each with a drop-down and its own settings.
- Without the packs that `NicJK_Pack_Builder.bat` (in `nicjk/tools`) makes from your own copies of Revenge of the Sith and The Old Republic,
  these two sections and the presets that need them are grey and say what is missing.
- Option list from NicJK with the Revenge of the Sith fighters and the expanded Force powers.
- NicJK FFA now runs `ninpib_classic` between `mustafar_duel` and `kor2` in slot 21.

- Select a dedicated server from the main setup page. Build-specific options follow the selected game.
- Show a collapsible local console inside ServerForge after successful startup. The main window keeps
  its size and position. Tools → Server Console remains available for full-height logs.
- Add the NicJK section, expose the Force sides selector and update the option list from NicJK afb559084.
- Add NicJK Base JKA Expanded FFA with tuned blocking, the 26-map rotation and expanded game settings.

- NicJK option list from NicJK 14f7baed0 (campaign bosses, player persistence, the `use` command). The curated
  metadata can now list `internalCvars` - values the game sets for itself, such as a campaign level change's
  `g_campaignSpawnTarget` - which are left out of the option list, and set a cvar's `category`.
- **Force sides** rule choice (NicJK b5cfce6e0): one side as in base JKA, or light and dark powers together as in
  single player (`g_forceBothSides`; the campaign game mode always works this way). Settings whose name contains
  "Both" are no longer filed under Bots, and the weapon list for `g_weaponDisable` stops at the player weapons (NicJK
  now has single player's NPC-only weapons after them).
- NicJK option list from NicJK 0e735576e, with the new optional settings (all off by default): bots show a
  believable ping (`g_botSimPing`, range `g_botSimPingMin`/`g_botSimPingMax`), the server list counts bots as
  players (`g_botsAsPlayers`), and kills earn Force rank, a bot's as a human's (`g_forceExp`, starting rank
  `g_minForceRank`, `g_forceExpPerKill`).
- **One page:** the sidebar of separate pages is gone. The window is one long page for the selected server,
  with a top bar (server picker, New/Duplicate/Delete, Save cfg/Start/Stop, Tools menu) and a jump menu. Each
  section holds its choice drop-down and, when opened, its full editor.
- The rule choices: the whole server on one page, with one drop-down per rule (game mode and limits, saber
  system, blocking, force powers, weapons, gameplay rules, server behaviour) and the bot list and map rotation as
  separate add-ons. The rule choices come from real server cfgs (base JKA, JK2 1.02, jka_jk2_1.02, ESL Duel, FFA
  and Team FFA). The other pages moved under *Detailed editors*.
- **Game mode** is its own choice (the build's game types); **Limits** are a separate choice.
- The start map follows the selected rotation (pick one of its maps to start there); without a rotation the
  server uses its start map, and mp/ffa1 when none is set.
- **Lightning blocking** is its own choice.
- Map rotation: **Automatic** (g_autoMapCycle: every installed map for the game mode). Rotation maps that aren't
  installed are skipped; with none left, a base map for the game mode is used.
- **Built-in presets** (presets.json): the three NicJK presets, offered only when NicJK is installed, and ESL Duel,
  FFA and Team FFA. NicJK-only choices and sections are hidden for other games.
- **GitHub** menu with the NicJK Unlimited and JA_ServerForge project pages.
- Weapons: **Sabers and melee** (the sabers-only value with the Melee bit cleared).
- **Edit in Notepad** on every section (rule choices, bot lists, rotations) and **Open cfg in Notepad**.
- **New server** on the Dashboard creates a server with base JKA's settings and opens it in Server Setup.
- Map rotations keep settings a step sets before its map (for example `set timelimit 10` on ESL duel maps).
- MB2 blocking is removed (NicJK replaced it with the Manual Block Button).

- First start creates a **Vanilla Base JKA** server with base JKA's own default settings (from the OpenJK
  source); on NicJK it sets NicJK's changed defaults (fraglimit) back to the base values.
- The program opens on the server used last, and the new-server wizard can start from Vanilla Base JKA, the last
  used server or any profile.
- Profiles: **Make a profile from a server cfg** turns an existing cfg into an optional profile.
- The default server picks an installation that has a dedicated server program.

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
  Block Button, block tuning), NicJK Configuration.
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
