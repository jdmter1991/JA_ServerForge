# Release

## Packages

```sh
build/publish.sh <version> win-x64 linux-x64
```

For each platform, this runs the tests and publishes a **self-contained single-file** build (it carries its own
.NET runtime, so users install nothing). It writes `artifacts/JA_ServerForge-<version>-<rid>.zip`, which contains
the program, `README.md`, `LICENSE`, `THIRD_PARTY_NOTICES.md`, `CHANGELOG.md` and `docs/`.

For the Windows installer, install Inno Setup 6, then run:

```sh
iscc /DAppVersion=<version> installer/JA_ServerForge.iss
```

This writes `artifacts/JA_ServerForge-<version>-setup.exe`. The installer:
- installs for the current user without administrator rights;
- adds a Start menu entry;
- leaves the data folder alone on uninstall.

`.github/workflows/build.yml` does all of this on GitHub: tests on Windows and Linux, both zips, and the
installer. Successful builds of the current main branch update the **latest-build** release and its stable download links. When a `v*` tag is pushed it attaches them to a release.

## Before publishing

1. Regenerate the option lists from the current NicJK source, if it changed (see [Development](DEVELOPMENT.md)).
2. Update `CHANGELOG.md` and the `Version` in `Directory.Build.props`.
3. Run the tests, the screenshot tool and the live check against a real installation.
4. Check that the packages contain no game files. JA_ServerForge must never ship Jedi Academy executables,
   assets or NicJK binaries.

## Licensing

JA_ServerForge is GPL-2.0-or-later. Its packaged option lists include descriptions taken from comments in the
GPL-2.0 OpenJK and NicJK source. Dependencies (Avalonia, CommunityToolkit.Mvvm, SkiaSharp, HarfBuzzSharp,
.NET) are MIT-licensed; see `THIRD_PARTY_NOTICES.md`.

Code signing is not set up. Unsigned Windows builds show a SmartScreen warning the first time.
