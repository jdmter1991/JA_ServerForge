# Server setup

## From nothing to a running server

1. **Game Installations, Find installations automatically**, or **Add a game folder...**. Check the dedicated
   executable and the mod folder. For NicJK on Steam that is `nicjkded.x86_64.exe` and `nicjk`.
2. Optional but recommended: **Discover options**. The program then knows exactly which options your build has.
3. **Server Instances, New server (wizard)**: installation, LAN or Internet, names, passwords, players, game type
   and start map.
4. Adjust the rest in the sections on the left: saber system, blocking, Force and weapon rules, bots,
   rotation, and anything else in **Advanced Cvars**.
5. Use **Save cfg** to apply edits. **Dashboard, Start** runs the saved file directly.
   If no cfg exists yet, confirm the save preview to create one and start the server.
6. The card shows *Running* and the map once the server answers status queries. **Console** shows its output.

## What gets written and run

The server cfg contains:
- one `set` line per setting;
- then a block managed by the program: the rotation (or `map <start map>`) and `exec <bot list>`.

Bots are added after the map loads, as the game requires. Lines you add to the file outside that block are kept
on every save.

The program uses `set` rather than `seta`. Archived (`seta`) settings are saved into the server's own config and
come back on the next start, even for another server started from the same folder. With `set`, each server gets
exactly what its own cfg says.

The command line is:

```
<dedicated exe> +set dedicated <1|2> +set net_port <port> [+set fs_homepath <own home> +set logfile 2] [+set fs_game <mod>] [extra arguments] +exec <cfg>
```

`dedicated` is a start-up-only setting in the engine, so it is always passed on the command line. The program
passes arguments directly, never through a shell, so paths with spaces are safe.

## Own home folder

With **Own home folder** on (the default), each server runs with `fs_homepath` set to
`<data folder>/instances/<id>/home`. In that folder:
- the engine writes this server's archived settings, its `qconsole.log`, ban lists and similar files;
- new servers use **Cfg folder → home** and write their CFG under the isolated home in the active mod folder or `base`.

The engine still reads maps, models and the rest from the game folder. Only files you put in your normal home
folder (for example `Documents\My Games\OpenJK`) are not seen by such a server.

## LAN or Internet

| | LAN (`dedicated 1`) | Internet (`dedicated 2`) |
|---|---|---|
| Master servers | not contacted | heartbeats sent, so the server appears in the public list |
| Who can join | your network, by address or the LAN browser | anyone who can reach the port |

The engine sends heartbeats only for `dedicated 2` (`codemp/server/sv_main.cpp`).

Choosing Internet does **not** make the server reachable by itself. For players outside your network:

- forward **UDP** to the server's port (29071 by default) on your router to this computer;
- allow the dedicated executable (or that UDP port) through the computer's firewall.

JA_ServerForge never changes firewall or router settings. **General Server Settings, Check network** shows:
- whether the port is free;
- this computer's addresses;
- what is still needed.

## Several servers

Each server has its own cfg, bot list, rotation, home folder and log. New and duplicated servers use
the same UDP port, initially 29071. Stop one server before starting another on that port. To change
all saved servers and the default for new ones, stop all servers, set the UDP port in **Server Instances**
and choose **Use for all servers**. For simultaneous servers, assign a separate port to each running
instance. The launcher checks the port again after you approve the CFG preview.

## Stopping

**Stop** requests `quit` through the local console or configured RCON. If the server cannot be
reached or does not respond within a few seconds, ServerForge ends its process.

## Passwords

Join, rcon and private passwords are kept in the program's secret store (encrypted on Windows). They are only
written into the server's cfg file, never into profiles, logs or the program's own state. The console view and
logs hide them if the server echoes them.

## Neutral Force powers

Choose **Force → Neutral powers only** to keep Jump, Speed, Push, Pull, Sense and the three saber skills. Both light and dark powers stay disabled even with both sides enabled. Select **All powers** to clear both masks. The fourth NicJK preset starts with all powers available.
