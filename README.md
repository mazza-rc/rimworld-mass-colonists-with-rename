# Mass Colonists with Rename

A RimWorld mod: spawn any number of baseliner colonists at once, all with the nickname you choose.

Enable dev mode, open the debug actions menu, and under **Pawns** choose **Mass spawn colonists...**. Pick:

- **How many** (1–500)
- **Nickname** (optional), with an option to number them: Grunt1, Grunt2, ... Numbering continues from your colony's highest existing number.
- **When attacked**: leave default, attack, flee or ignore
- **Allow self-tending** (applied to colonists who can do doctor work)

Then click on the map where they should appear.

- Supports RimWorld 1.6 and 1.7
- No Harmony required; safe to add to or remove from existing saves
- Works alongside [Mass Rename](https://github.com/mazza-rc/rimworld-mass-rename)
- Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3848562800

## Installing from GitHub

Download or clone this repo into your RimWorld `Mods` folder. The compiled DLL is included, so no build is needed.

## Building

Targets .NET Framework 4.7.2 and references the game's own assemblies (no Harmony). From `Source/`:

```
dotnet build -c Release -p:RimWorldManaged=<RimWorld>/RimWorldLinux_Data/Managed
```

Use `RimWorldWin64_Data/Managed` on Windows or `RimWorldMac.app/Contents/Resources/Data/Managed` on macOS. The DLL is written to `1.6/Assemblies/`, which `loadFolders.xml` loads for both 1.6 and 1.7.

## Forking

Delete `About/PublishedFileId.txt` and change `packageId` in `About/About.xml` before uploading your own version to the Steam Workshop; otherwise the upload will try to update the original item.

## License

MIT, see [LICENSE](LICENSE).
