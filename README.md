# D-Rey Mods v1.2.0

A portable, self-contained Windows x64 launcher for D-Rey86 VR mods. It detects known installations, checks GitHub for player releases and offers install, update, reinstall, uninstall and play. Metro keeps its separate launcher for runtime selection and calibration.

[Report Issues](https://tinyurl.com/D-Rey-VR-Mods-Issues) · [Support My Work](https://ko-fi.com/drey813107) · [Patreon](https://www.patreon.com/D_Rey)

## Downloads and setup

**[Download D-Rey Mods for Windows x64](https://github.com/D-Rey86/DReyMods/releases/download/v1.2.0/D-Rey-Mods-v1.2.0-win-x64.zip)** · [All releases](https://github.com/D-Rey86/DReyMods/releases)

- **D-Rey-Mods-v1.2.0-win-x64.zip** includes the launcher, .NET 10 desktop runtime, source and notices. Install downloads the selected mod from its GitHub release.
- A mod asset ending in **-with-D-Rey-Mods-v1.2.0.zip** also includes that mod's original complete player ZIP. Extract the outer archive once and leave the inner ZIP intact. Select the included install option for offline setup.
- **D-Rey-Mods-v1.2.0-source.zip** includes the launcher sources, original fallback illustrations, build scripts and tests.

Right-click the ZIP in File Explorer, choose Extract All and place the complete D-Rey Mods folder in a short, writable location outside game directories. Open DReyMods.exe. Keep the adjacent Data folder private and back it up before replacing the launcher. See [the player guide](docs/START-HERE.txt) for setup, manual installation, backups, removal and rollback.

## Updating the launcher

Choose **Check for updates** and open **Updates**. If a newer stable launcher is available, review the release notes and select **Update and restart**. The portable app downloads the standalone Windows ZIP, verifies GitHub's SHA-256 and the file inventory, and restarts from the same folder. It keeps your Data, Included and game folders intact. Automatic startup checks can be disabled in Settings. Updates always require confirmation.

Self-update is available from v1.1.0. If you have 1.0.x, close it, extract this release into a new folder and copy your old Data and optional Included folders into it. Keep the old folder for rollback. Never mix files from two launcher versions. The executable is unsigned. Only use trusted releases.

## New games

Version 1.2 adds a [shared catalog](catalog/games.json) for additional Steam games. Choose **Check for updates** or enable startup checks. New games appear in the library without reinstalling the launcher. The last valid list is saved for offline use. Each new bundle carries its own game listing. The five built-in games work independently of this feed.

Maintainers can [register a compatible mod](packaging/NEW-GAMES.md) using the packaging kit. Standard packages copy a payload into the game folder. Custom installers, multiple variants and other stores may require launcher changes.

## Coverage and limitations

| Game | Public versions indexed in 1.2.0 |
|---|---|
| Metro 2033 Redux Legacy, Steam or GOG 1.0.0.3 | 0.1.0 tests 1–4 and betas 1–9 |
| Supermarket Simulator | 0.1.0 |
| CULTIC | 1.0.0 and 1.1.0 |
| I Know a Guy | VR and Companion 1.0.0 and 1.0.1 |
| Planet Coaster 2 | 0.1.0 alphas 1–2 and beta 1 |

A recognized manual install can be managed without the original installer record. Modified files, unknown versions, conflicting loaders, missing backups or mixed variants can prevent automatic changes. Keep your original backups. Shared dependencies may remain after removal. Metro test releases have no standalone launcher until updated. Metro manual installs preserve the graphics profile. Set Medium quality, Very High tessellation and VSync off after upgrading a test release. I Know a Guy 1.0.0 repair uses matching dependencies from 1.0.1 and retains the 1.0.0 plugin.

Startup checks the first 100 GitHub releases per repository unless disabled in Settings. **Update Available** requires a recognized older installation and an eligible newer player ZIP. Only Metro and Planet Coaster 2 include numbered betas. Changed game versions may affect compatibility. Steam artwork is read from the player's own library. Cached checks may be stale. Launcher updates use the latest stable release from this repository.

GitHub downloads are checked against repository, asset name, size and SHA-256. The launcher learns package fingerprints when installing new releases. A future version installed independently may need verification or an updated catalog. The bundled checksum detects damage but cannot establish publisher identity. Use trusted releases only. Mod packages can run code.

### bHaptics Vest

The library labels Metro from Beta 1 and CULTIC from v1.1.0. For other VR mods the launcher looks for a standalone **bHaptics: yes** line in eligible GitHub release notes during regular update checks. The saved list also works offline. Include that line in the mod README for new offline bundles. See [packaging instructions](packaging/HANDOFF.md) for details.

## Build from source

Use a Windows x64 PC, the .NET SDK 10.0.405, Windows PowerShell 5.1 and Python 3.11 or newer. With that SDK first on PATH, run the following from the source root. NuGet access is required for the first developer build. Use a fresh output directory.

~~~powershell
python -B packaging/release.py Releases/v1.2.0
~~~

The build publishes only from the source archive's file list. It includes .NET 10.0.16 runtime notices, the launcher source and GPLv3 license. When changing runtime versions, update the matching notices and build checks. See [the mod packaging handoff](packaging/HANDOFF.md) for the optional second release asset and its verification.

## Publishing a launcher update

Use a higher stable three-part version, matching the project version, packaging scripts, guide and release tag. Keep the standalone asset name in the form D-Rey-Mods-vX.Y.Z-win-x64.zip. Build a clean release so LauncherFiles.json is generated and checked. Verify a staged upgrade and rollback before marking the new GitHub release latest. Publish the matching source, SHA-256 checksums and maintainer kit alongside it. Never include player Data, Included, or development folders in the standalone download.

## Tests for maintainers

Run the test executable with an empty fixture directory followed by --feed for an isolated synthetic Steam catalog and lifecycle test. Build the test runner separately from the player app. Use a writable fixture directory with the catalogued public player ZIPs and one saved GitHub releases API response per repository named REPOSITORY.json. Keep fixtures outside the source tree. Some tests require local Steam and GOG Legacy installations. The runner copies needed game files into disposable directories and uses an isolated profile for Metro maintenance. Never distribute game files, caches or test results.

~~~powershell
dotnet build src -c Release -p:DefineConstants=TEST -p:OutputType=Exe -o TestRunner
.\TestRunner\DReyMods.exe Fixtures --live
.\TestRunner\DReyMods.exe Fixtures --metro
.\TestRunner\DReyMods.exe Fixtures --manual 0 1 2 3 4
.\TestRunner\DReyMods.exe Bundles --bundles 0 1 2 3 4
~~~

For updater tests, run the test executable with the fixture directory, --launcher, the new standalone ZIP and an older standalone ZIP, in that order. This checks the file transaction against a simulated failed startup and verifies the new app offscreen. The test supplies the missing inventory only for an older test fixture. Players upgrading from 1.0.x must upgrade manually once.

The bundle tests expect the six catalogued current combined ZIPs. The CULTIC test uses placeholder game files when the actual game is absent and reports this explicitly. Pass a real CULTIC folder immediately after --bundles to override discovery. Tests cover files and offscreen controls. They do not establish headset behavior or real gameplay. To rebuild the historical Metro index, run src/Metro/build_index.py with the fixture directory as its argument.

## License

GNU GPL version 3. See [LICENSE](LICENSE) and [third-party notices](docs/NOTICES.txt). Bundled runtime components and separate mod packages retain their own licenses.
