# Troubleshooting

## The server shows "Failed to start" or "Crashed"

- Open **Server Console**: the last lines usually say why. Common causes:
  - a missing map (`Can't find map`);
  - a cfg that isn't found (`couldn't exec`);
  - a mod folder that doesn't exist.
- Check **Game Installations**: the executable and mod folder must exist (problems are listed in red).
- The server's own log is in the data folder, under `logs/`. With an own home folder, the engine's
  `qconsole.log` is in `instances/<id>/home/<mod>/`.

## It stays on "Starting"

A server counts as running once it answers the standard status query on its port. If it doesn't:

- another program may be holding the port: **General Server Settings, Check network**;
- a firewall may block local UDP on that port;
- the map may be loading very slowly. Large maps can take a while.

## The console is empty

On Windows the dedicated server writes its console into its own window, which can't be captured. JA_ServerForge
reads the engine's `qconsole.log` instead, which needs **Own home folder** on (Server Instances). Without it, the
server's state still comes from status queries.

## Commands from the console do nothing

Wait for the server to report a running map. Try `status` in the **Dedicated server console** next to **All settings**.
Leave **Own home folder** enabled for the Windows log and local startup check. When launching on
Windows, open ServerForge directly without redirecting its standard streams. If using the optional
RCON fallback, check the password and restart after changing it.

## An option I know about isn't listed

- The build may not have it. Run **Discover options**: options a build lacks are hidden.
- Debug, cheat and client-side cvars are hidden in Advanced Cvars until you tick them.
- If the build really has it but no list knows it, run **Discover options**, or add it in **Advanced Cvars, Add
  a custom setting**.

## A setting doesn't take effect

- Settings marked **map change** take effect at the next map.
- **start-up only** settings take effect when the server starts.
- **Restart** applies everything.
- Use **Save cfg** before restarting to apply edits. **Start** reuses the saved file.
- A NicJK saber system profile (jka_jk2_1.02) overrides some saber settings while it is on. They are marked on
  the Saber Combat page.

## Players outside my network can't join

See [Server setup, LAN or Internet](SERVER_SETUP.md#lan-or-internet): UDP port forwarding and the firewall are
needed, and the server must be in Internet mode to appear in the public list.

## Bots don't appear

- The bot list must be in the game's base or mod folder, or the server's home folder, so the server can `exec` it.
- Bot names must match the bots of this installation; the Bot Manager's checks list unknown names.
- `sv_maxclients` must leave room.

## Restoring a file

**Settings and Diagnostics, Backups** lists every file JA_ServerForge replaced. **Restore** puts it back, after
backing up the current version.
