# Bot Manager

## Where bots come from

The left list shows every bot the selected installation can add, found the way the game finds them
(`codemp/game/g_bot.c`, `G_LoadBots`):

- `botfiles/bots.txt`, when `g_botsFile` is empty;
- every `scripts/*.bot` file;
- in the base folder and the mod folder, loose or inside pk3 files. pk3 files are only read, never unpacked.

Each bot shows its model and the pk3 it comes from.

When two definitions share a name, the game uses the first one it loads. The later ones are marked as duplicates
and hidden while **Hide duplicates** is on.

## Bot list files

A bot list is a cfg file of `addbot` commands, which a server cfg runs with `exec`, for example your
`bots_tested.cfg`. The syntax is the game's (`Svcmd_AddBot_f`):

```
addbot <botname> [skill 1-5] [team] [msec delay] [altname]
```

The arguments are positional: a team needs a skill before it, and a delay or alternative name needs a team before
it. The editor checks this.

The **Bot list file** drop-down lists the cfg files in the base and mod folders that contain `addbot` lines.
**Open other file...** opens any file. **New list** starts an empty one.

## Editing

- **Add to list**: adds the selected bot, or double-click it. The skill box sets the new bot's skill.
- Each row:
  - **On** (unticked bots stay in the file as `//addbot` lines, so you can turn them back on later);
  - name;
  - skill;
  - team (red, blue, free, spectator, or empty to let the game choose);
  - delay in milliseconds;
  - other name.
- **Drag** a row, or use ↑ and ↓, to reorder. **Duplicate** and **Remove** act on the selected row.
- Comments and other lines in the file stay where they are; only edited rows are rewritten.

The checks below the list show problems:
- a bad skill;
- a missing positional argument;
- a bot name that isn't in this installation;
- more bots than the server's player slots.

## Saving

- **Save** writes the file, backing up the old version first. It asks before replacing a file.
- **Save as...** writes a new file. Save it into the game's base or mod folder, so the server can `exec` it.
- **Use for this server** makes the selected server run this list after its map loads.

Each server can use its own list.

## Bot settings

The bot cvars of the build (for example `bot_minplayers`, `bot_honorableduelacceptance`) are in **Advanced
Cvars**, area *Bots*.
