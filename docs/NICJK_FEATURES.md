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
- **MB2-style manual blocking** (`g_mb2manualblock`, `g_mb2bpRegen`, `g_mb2bpRegenTime`, `g_mb2pbZone`):
  - Only shown for older NicJK builds that have it. Later builds replaced it with the Manual Block Button.
  - In those builds, JK2 1.02 makes the game ignore it.
- **Automatic blocking tuning**:
  - The automatic block chance settings (`japp_saber*`, `g_saberAlwaysBlock`, `g_maxSaberDefense`) and lightning
    blocking.
  - jka_jk2_1.02 overrides most of them while it is on.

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
