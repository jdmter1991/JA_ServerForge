# NicJK features

JA_ServerForge ships an option list generated from the NicJK source (`codemp/game/g_xcvar.h`, the game's
`Cvar_Register` calls, and the engine's `Cvar_Get` calls). A small hand-checked file adds the saber systems and
blocking modes on top (`tools/metadata/nicjk.curated.json`). Everything is checked against the build you select;
see [Configuration discovery](CONFIGURATION_DISCOVERY.md).

The packaged list was generated from NicJK commit `712d035d2`. Older or newer builds are handled by the check
against the build: options a build lacks are hidden, and options it has that the list doesn't know about appear.

## Saber Combat

The page lists the saber systems the selected build has. Each one is offered only when the build has the cvars
that switch it on.

| System | How it is selected | Notes from the source |
|---|---|---|
| **JKA** (base Jedi Academy saber) | `g_jk2_102sabersystem 0`, `g_jka_jk2_102sabersystem 0` | What runs when no other system is on. |
| **JK2 1.02** (direct port of JK2's code) | `g_jk2_102sabersystem 1`, `g_jka_jk2_102sabersystem 0` | Ported from mvsdk's 1.02 code paths; a separate code path. Single saber only. Takes priority over jka_jk2_1.02. |
| **jka_jk2_1.02** (JKA saber with JK2 1.02-style tuning) | `g_jka_jk2_102sabersystem 1`, `g_jk2_102sabersystem 0` | JKA's own saber code with the tuning of `serverjk2_1.02jka_EU_bots.cfg`, applied as one server-side profile. While on, the game reads the profile's values instead of those cvars' own; the cvars themselves don't change. Not archived. |

JK2 1.02 and jka_jk2_1.02 are different systems and are never merged.

**Use this system** sets exactly the switches shown, and switches the other systems off, so a value left over from
an earlier server can't carry over. All other settings stay as they are.

**Details** shows the switches. For jka_jk2_1.02 it also shows the profile's values, read from the source's
`saberProfile_jkajk2` table. While that system is on, the settings it overrides are marked in the list below.

The **Saber settings** list below holds every saber cvar of the build, apart from the system switches and the
blocking settings.

## Manual Blocking

Blocking is separate from the saber system. The page shows each blocking mode the build has.

- **Manual Block Button** (`g_manualBlock`): players may block deliberately by holding a key.
  - Each player still turns it on with `cg_manualBlock 1` and binds `+block`.
  - The block-point numbers are fixed in the game code; there are no cvars for them.
  - It needs a NicJK engine that sends 32-bit command buttons (`sv_ucmd32`).
  - The server console command `saberSystemInfo` shows the state.
- **Automatic blocking tuning**:
  - The automatic block chance settings (`japp_saber*`, `g_saberAlwaysBlock`, `g_maxSaberDefense`) and lightning
    blocking.
  - jka_jk2_1.02 overrides most of them while it is on.

## NicJK Base JKA Expanded FFA

Choose this NicJK preset from the Server list. It keeps Base JKA sabers, standard Force regeneration,
sabers and melee, 32 slots, Internet hosting, `bots_tested.cfg` when installed and the 26-map NicJK FFA rotation.
Both JK2 saber switches and manual blocking are off.

- Automatic blocking uses `g_saberAlwaysBlock 1` and `japp_saberTweaks 1`. Minimum and maximum chance
  are 0.95, scale is 1.0 and stance parity is 999.0. Lightning blocking uses cost 5 and reduction 0.7.
- The expanded game options enable ledge grabbing, acrobatics, extended grabs, boss melee, single-player
  attacks and Force powers, Force combos, Grip disarm, full Grip movement, free specials and katas,
  Push and Pull on downed players and double Absorb.
- Light and dark powers can be ranked together. Force experience starts at rank 1 with 5 base points
  per kill. Custom skeletons, per-model animations, smart NPCs and animation fixes are enabled.
- Simulated bot pings use 35–110 ms. The server browser counts bots as players. Turn these features
  off in the NicJK section if you want the browser to report only human players.

## NicJK Configuration

Every option the NicJK source has and upstream OpenJK doesn't, grouped by area. A setting's tooltip shows:
- the source file and line it was read from;
- its flags;
- when a change takes effect.

Descriptions are the source's own comments where it has them. The program doesn't invent descriptions.

## Force and weapon rules

`g_forcePowerDisable` uses the Force power enum (`forcePowers_t`).

`g_weaponDisable`, `g_duelWeaponDisable` and `g_startingWeapons` use the weapon enum (`weapon_t`).

The program found these bit uses in the game code itself (for example
`g_forcePowerDisable.integer & (1 << FP_PUSH)`), so the bit positions match the build.

## Launchers you already have

Your existing launcher `.bat` files and server cfgs keep working. **Server Instances, Import settings from an
existing cfg** reads one into a server:
- its settings;
- its `set mN "map ...; set nextmap vstr ..."` rotation;
- its `exec bots_*.cfg` line.

## NicJK extended rules

Choose **Gameplay rules → NicJK extended rules** for the gameplay settings from NicJK Base JKA Expanded FFA, including ledge grab, expanded melee, Force progression and bot settings. The Force, saber, blocking, lightning and server menus keep their own selections. Bot lists and map rotations stay unchanged.

## Revenge of the Sith and SWTOR Force powers

Three presets switch on what NicJK took from these games:

| Preset | Saber combat | SWTOR Force powers |
|---|---|---|
| NicJK Revenge of the Sith FFA | Fighters by the rules of that game | Off |
| NicJK Revenge of the Sith + SWTOR Force powers FFA | Both: those fighters, and characters with the Base JKA saber | On, for the characters with the Base JKA saber |
| NicJK Base JKA Expanded + SWTOR Force powers FFA | Base JKA | On |

Fighters under the Revenge of the Sith rules have Force powers of their own and cannot use the SWTOR ones. Their bodies and animations are
not included, and neither are the effects of the SWTOR powers: `NicJK_Pack_Builder.bat` in `nicjk/tools` makes the packs from your own
copies of the two games. As long as the packs are missing, the two sections, their choices and the presets that need them are grey, as the
options are in the game. The server cfgs and bot lists are in `server-configs/nicjk`.
