# Installation

## Requirements

- Windows 10 or 11 (x64), or a 64-bit Linux desktop with X11 or Wayland (XWayland).
- A Jedi Academy installation with a multiplayer dedicated server executable. Examples:
  - `nicjkded.x86_64.exe` (NicJK);
  - `openjkded.x86_64.exe` (OpenJK);
  - `jampDed.exe` (original game);
  - a mod's own, such as `mbiided.x86.exe`.

No .NET installation is needed: the packages carry their own runtime.

## Windows

- **Portable**: unpack `JA_ServerForge-<version>-win-x64.zip` anywhere and run `JA_ServerForge.exe`.
- **Installer** (when the release has one): run `JA_ServerForge-<version>-setup.exe`. It installs for the
  current user, needs no administrator rights, and adds a Start menu entry.

Windows SmartScreen may warn about an unsigned program the first time. Choose *More info*, then *Run anyway*.

## Linux

```sh
unzip JA_ServerForge-<version>-linux-x64.zip
./JA_ServerForge/JA_ServerForge
```

## Where JA_ServerForge keeps its data

The default is the writable `Data` folder beside the executable. Copy the whole JA_ServerForge folder to move it. If the game path changes, select its installation again. Windows passwords remain tied to your user account.

When upgrading, close the program and copy your existing data from `%APPDATA%\JA_ServerForge` or `~/.config/JA_ServerForge` into an empty `Data` folder. Existing profiles keep their saved folder choices. New servers use **Own home folder** and **Cfg folder → home**.

To keep the data somewhere else, for example on a USB stick, set the environment variable `JA_SERVERFORGE_HOME`
to a folder before starting the program.

The folder holds:

- `state.json`: installations, servers and saved rotations. `state.json.bak` is the previous version.
- `settings.json`: theme.
- `secrets.dat`: server passwords. On Windows it is encrypted for your user account (DPAPI). On Linux it can only
  be read by your user.
- `profiles/`: saved profiles.
- `backups/`: a copy of every file the program replaced, with `index.json`.
- `logs/`: one console log per server per day.
- `instances/<id>/home/`: each server's own home folder (see [Server setup](SERVER_SETUP.md)).
- `discovery/`: cvar lists captured from your builds.

## Uninstalling

Delete the program folder (or use *Apps* on Windows for the installer version). Delete the data folder above
too if you don't want to keep your servers and backups.

Cfg files you saved into the game folder stay there.
