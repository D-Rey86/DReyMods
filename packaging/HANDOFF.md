# Package a mod with D-Rey Mods v1.2.0

Use this procedure when preparing a mod release with the universal launcher. Keep your project's own release instructions, standalone installer, source, notices and genuine manual installation path. This handoff does not authorize publication or changing any live release.

## Adding a new game

For any Steam mod outside the five built-in games, follow [NEW-GAMES.md](NEW-GAMES.md) first. Register the standard ZIP with register_game.py and pass --catalog to bundle.py. The named game rules below only apply to built-in games. The release checks apply to every project.

## What to ship

For each player variant prepare **two player assets** on the same release. The standard ZIP remains the exact file the launcher downloads for updates. The second download contains the launcher and that untouched ZIP. Players choose just one download. Keep the mod project's normal source and checksum assets too.

| GitHub repository under D-Rey86 | Example tag | Exact standard ZIP filename |
|---|---|---|
| Metro2033ReduxVR | v0.1.0-beta.9 | Metro2033ReduxVR-v0.1.0-beta.9.zip |
| SupermarketSimulatorVR | v0.1.0 | SupermarketSimulatorVR-0.1.0.zip |
| CulticVR | v1.1.0 | CulticVR-1.1.0-windows-x64.zip |
| IKnowAGuyVR | v1.0.1 | IKnowAGuyVR-VR-1.0.1.zip |
| IKnowAGuyVR | v1.0.1 | IKnowAGuyVR-Companion-1.0.1.zip |
| PlanetCoaster2VR | v0.1.0-beta.1 | PC2VR-v0.1.0-beta.1.zip |

Substitute your actual version. Use a new, higher vMAJOR.MINOR.PATCH tag for new bytes. Metro and Planet Coaster 2 also support numbered -beta.N tags. Use stable non-prerelease releases for the others. Keep each ZIP under 1 GiB. Never reuse a released version for changed bytes. Preserve capitalization and internal paths.

## Optional bHaptics Vest label

When a VR mod gains bHaptics support, include the following standalone line in the GitHub release notes and the player ZIP's README.md. Keep it in later supported releases for fresh offline installs and long release histories.

`bHaptics: yes`

Use the plain line without backticks. Only use it for working vest support. Omit it for Companion, planned features and controller vibration. The launcher reads the latest 100 releases per repository and remembers the first matching version in that list. Metro Beta 1 and CULTIC v1.1.0 are built in. If support is ever withdrawn, the launcher logic will need an update.

## Produce the bundle

1. Finish the mod's normal build and test procedure first. Include redistributable dependencies, licenses, exact manual setup and removal steps, backup instructions and the current README.md. No dependency downloads on install or first launch. Check your project's open-source obligations. Preserve reversibility and the tested game files.
2. Use the **clean kit** containing this file, NEW-GAMES.md, register_game.py, bundle.py, SHA256SUMS.txt and D-Rey-Mods-v1.2.0-win-x64.zip. The kit is under Releases\v1.2.0 in a local launcher build or in the [packaging kit download](https://github.com/D-Rey86/DReyMods/releases/tag/v1.2.0). Keep LauncherFiles.json intact. The launcher can update itself without replacing Included or Data. Never use a Local Preview, installed launcher folder, Data folder, game directory or previous bundle as input.
3. Run the example below from the kit directory with Python 3.11+ on Windows. Replace both paths with your actual paths in your authorized workspace. Use a short build directory. This is a maintainer command, never a manual installation instruction for players.

~~~powershell
python -B .\bundle.py "D:\Example\Dist\CulticVR-1.1.0-windows-x64.zip" "D:\Example\Bundles"
~~~

4. The script checks the launcher ZIP against the kit checksum, identifies the repository and variant, computes the package manifest, builds the combined ZIP and extracts it into an isolated temporary folder. The included launcher's headless verification checks the package identity, digest, layout and primary binary. No game installer runs during that step. It refuses an existing output. If verification fails, diagnose the layout or version. Never weaken verification, add a launcher to the game payload or change the original ZIP after bundling.
5. Expect the original filename stem followed by **-with-D-Rey-Mods-v1.2.0.zip** and a .sha256 file. Include the final bundle hash in the mod release checksums. For I Know a Guy run the tool twice, once per variant. Keep the two downloads clearly labeled.

## Per-project checks

- **Metro** keeps its standalone launcher, original PowerShell scripts, StoreDiscovery.ps1, payload-manifest.json, Payload tree and all required source ZIPs. Check Steam and GOG Legacy copies separately. Verify Play via Metro, settings, calibration and rollback. Check any changed payload paths against src/Metro/DRey-Metro.ps1 before release.
- **Supermarket Simulator** keeps its root BepInEx, dotnet, runtime, loader, plugin and notice layout. Test with and without other plugins. Do not include generated player configurations.
- **CULTIC** keeps Install CulticVR.exe and payload with its offline manager, DLL, dependency manifest and complete BepInEx and UUVR ZIPs. Verify manual and managed copies.
- **I Know a Guy** keeps the inner folder named exactly like the standard ZIP stem, including Manage-Mod.ps1, package.json, dependencies.json, payload, README.md and MANUAL-INSTALL.md. Validate matching Version, Role and Plugin. Test VR and Companion independently, including boot.config cleanup.
- **Planet Coaster 2** keeps version.dll, dxgi.dll, launch.ps1, PC2VR, CheekyFoveatedDLSS, licenses and source. Preserve both INIs. Verify the optional session script against the launcher before changing it. Test standard play independently.

## Before publication

- Verify the inner ZIP matches the standard asset byte for byte. Downloading the combined ZIP alone must be sufficient for a first install. Do not put the outer archive or launcher in the game directory.
- Test a fresh extraction of the final bundle with no existing Data or download cache. Check the correct game and variant open, install from Included with networking unavailable, confirm the installed version, repair, uninstall and compare the game files. Test upgrade from a previous public install, including a manual copy. Ensure settings, saves and unrelated files survive. Exercise the mod's own standalone and manual paths. Perform the project's normal gameplay and headset checks under the project’s desktop rules. Packaging preflight cannot establish runtime compatibility.
- If the mod layout, installer API, plugin name, supported stores or dependencies changed, check compatibility with this launcher before publication. A higher tag by itself cannot guarantee compatibility.
- Report paths, SHA-256 values, tests and outstanding gaps. Obtain explicit publication authorization. Once authorized and published, verify the GitHub release exposes the original ZIP under its exact name with a matching SHA-256 and that Check for updates selects it. The companion bundle is never the automatic update payload.

## Suggested release text

Download **with D-Rey Mods** for the launcher and the complete mod together. Extract the outer ZIP to a writable folder outside your game, open D-Rey Mods, run DReyMods.exe and choose the highlighted included install option. Leave the ZIP inside Included intact. Already have the launcher? Use Check for updates. Prefer the original installer or manual setup? Download the standard player ZIP and follow its guide. You only need one player download.
