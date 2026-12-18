# Add a Steam game to D-Rey Mods 1.2 or later

Use this guide for a new D-Rey86 mod. Keep the five existing games on their original packaging paths in HANDOFF.md. A compatible game needs a catalog edit and its own GitHub release. No launcher build, new launcher tag, or launcher release is required. This guide grants no publishing permission.

## 1. Check compatibility

- Use a public repository under D-Rey86, one Steam app ID, one Windows EXE in the game root and one stable DLL path that identifies the mod. Verify the ID and EXE against the actual game. Repository names start with a letter and contain 2 to 64 ASCII letters, digits, underscores or hyphens.
- Installation must work by copying new files into a clean game directory. Play uses Steam. Each version needs a unique identifying DLL hash. Keep the repository, ID, EXE and DLL path stable. Use the repository name for the mod's private folder at the root or under BepInEx/plugins. Keep mutable settings and saves outside the shipped payload. Use ASCII file names with letters, digits, spaces, periods, parentheses, plus, underscore or hyphen.
- Stop and report any need for replacing original files, registry or config edits, special launch arguments, EXE or script dependencies inside the payload, other storefronts, prereleases or multiple variants. These require separate integration. Never change a working mod's install procedure just to fit the catalog.

## 2. Prepare the original player ZIP

Example layout for the fictional ExampleVR repository and stable tag v1.0.0

    ExampleVR-v1.0.0.zip
      README.md
      LICENSE
      notices/
      source/
      payload/
        BepInEx/plugins/ExampleVR/ExampleVR.dll
        ...all required loader and runtime files in their exact destinations...

The ZIP name must be Repo-vMAJOR.MINOR.PATCH.zip, case-sensitive. No wrapper folder. Keep it under 1 GiB. Only the contents of payload are copied. Include complete redistributable dependencies, source, licenses and any existing standalone installer outside payload. Preserve the standalone player download. List exact versions, files, installation destinations, prerequisite steps, backups and manual removal in README.md using ordinary File Explorer and text editor steps. Do not require a script, extra dependency download or first-launch setup download. Include a standalone bHaptics: yes line in the README and GitHub notes only for working vest support.

## 3. Register and package locally

Use Python 3.11+ and the clean v1.2.0 kit. Work from its folder. The shared file is D:\Projects\D-Rey Mods Easy Installer\catalog\games.json. On another machine use the current main branch of D-Rey86/DReyMods. Start from the latest shared file, never overwrite another project's pending edits and keep previous releases. The kit does not supply a replacement catalog. Use real project values in place of this example.

    $catalog = 'D:\Projects\D-Rey Mods Easy Installer\catalog\games.json'
    $zip = 'D:\Projects\ExampleVR\Dist\ExampleVR-v1.0.0.zip'
    python -B .\register_game.py $catalog $zip --name "Example VR" --steam 2000000123 --exe "Example.exe" --key "BepInEx/plugins/ExampleVR/ExampleVR.dll" --requirements "Steam / OpenXR" --info "Start OpenXR before playing."
    python -B .\bundle.py $zip 'D:\Projects\ExampleVR\Bundles' --catalog $catalog

Check the exit code after each command. The helper edits the local catalog only. It computes the ZIP size, SHA-256 and DLL fingerprint. Review the diff. For later releases use the new ZIP path and run both commands again, omitting the fields after $zip in the registration command. Ordinary GitHub update detection also works without adding the new fingerprint, but the new fingerprint is needed for fresh manual recognition and making the new offline bundle.

The bundler validates the full catalog and the extracted package with the released launcher. The bundle includes just this game's listing and the untouched original ZIP. The output folder must have no prior bundle with that version. Keep the generated checksum.

## 4. Verify and deliver

- Follow all checks under Before publication in HANDOFF.md. Test from a fresh extracted bundle offline. For a standalone preview put a copy of the candidate games.json in Data in a disposable launcher extraction. Test Steam discovery with a missing drive before the valid drive, no discovery and Browse. Verify the game title, play target, fresh install, manual detection, update, reinstall, removal, rollback, conflicting files and other plugins. A manual install only gives the launcher ownership of matching mod-specific files. Shared files can remain.
- Report the local diff, ZIPs, hashes and test results. Obtain Dustin's explicit authorization for both the mod release and the shared catalog publication. Never publish an example or unpublished mod. After authorization publish the mod first and verify the public ZIP URL, GitHub digest, size and stable tag. Reconcile concurrent catalog edits, rerun validation on the merged file, and publish only catalog/games.json to D-Rey86/DReyMods main. Do not replace shared history, publish a launcher version, or include unrelated working files.
- Verify https://raw.githubusercontent.com/D-Rey86/DReyMods/main/catalog/games.json contains the new game. Check a clean standalone launcher using Check for updates, confirm automatic discovery and test the public download. A cached catalog can take time to refresh. Invalid data leaves the last valid list available. Existing clients retain previously seen games and immutable release records even if omitted later. Fix a broken package with a higher release tag. Report a conflicting identity or a withdrawn release for maintainer review.

