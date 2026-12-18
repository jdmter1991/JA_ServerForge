# Map cycles

## Installed maps

The left list shows every map the selected installation has: `maps/*.bsp` in the base and mod folders, loose or
in pk3 files. When several copies exist, the one the game would use is shown.

Names and game types come from the maps' `scripts/*.arena` entries. **Only multiplayer maps** (on by default)
hides maps without an arena entry, such as the single-player levels in `assets0.pk3`. The type box filters by
arena type (`ffa`, `duel`, `ctf`...).

## How a rotation works

The program writes the rotation with the console's own commands, as id Tech 3 servers have always done:

```
set sf_rot1 "set g_gametype 0; map mp/ffa1; set nextmap vstr sf_rot2"
set sf_rot2 "map mp/ffa3; set nextmap vstr sf_rot1"
vstr sf_rot1
```

When a match ends, the game runs `vstr nextmap` (`codemp/game/g_main.c`, `ExitLevel`). Each step loads its map
and points `nextmap` at the next step. This needs nothing beyond `set`, `vstr` and `map`, so it works for any mod.

**Random order is not offered:** the engine has no command for it.

## Building one

- **Add to rotation**: adds the selected map after the selected step, or double-click it.
- **Drag** steps, or use ↑ and ↓, to reorder. **Duplicate** a step to play a map twice.
- Per step, an optional **game type**: `g_gametype` is set before that map, using the values from the game's own
  `gametype_t` enum. Leave it blank to keep the current one.
- **After the last map**: *Loop* back to the first, or *StayOnLast*.
- **Start here** sets the step the server starts on.
- **Step cvar prefix** names the step cvars. Each server's rotation gets its own prefix, so rotations can't clash.

The checks list:
- steps whose map isn't installed;
- invalid names;
- an active `g_autoMapCycle`, which picks the next map from arena files and can take over from the rotation.

## Saving and reusing

The rotation belongs to the selected server and is written into its cfg when the cfg is saved.

- **Save this rotation...** keeps a named copy; **Load into this server** applies one.
- **Import from cfg...** reads a `set ... "map ...; set nextmap vstr ..."` rotation from any cfg, such as your
  existing server cfgs. Nothing in the file is run.
- **Export cfg...** writes the rotation alone into a cfg file.
