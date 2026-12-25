# Marathon mount for s&box

Play with Marathon's weapons, enemies, characters, props and maps in [s&box](https://sbox.game), read straight from your own copy of the game.

**You need** s&box and [Marathon](https://store.steampowered.com/app/3065800), both installed through Steam. No game files are included, copied or changed.

## Install

1. Close s&box.
2. Download `marathon-mount-….zip` from [Releases](https://github.com/Samoe97/sbox-marathon-mount/releases/latest) and extract it.
3. Double-click **`Install.bat`**. It finds s&box by itself, on any drive.

If Windows shows "Windows protected your PC", choose *More info*, then *Run anyway*. It does that for scripts from the internet.

**To update,** do the same with the newer zip. **To remove it,** double-click `Uninstall.bat`.

<details>
<summary>Install by hand</summary>

Copy the `Marathon` folder from the zip into s&box's `mounts` folder, usually `C:\Program Files (x86)\Steam\steamapps\common\sbox\mounts`. To remove the mount, delete that folder.
</details>

## Use

Start **Sandbox** in s&box and open the spawn menu (Q). Choose **Marathon** under weapons, NPCs or props.

To play a **map**, choose it in the map picker when you start a game.

The first start after installing, or after a Marathon update, takes some seconds longer. Things also load slower the first time you see them, maps above all.

## What's in it

- **31 weapons** with the game's own models, animations, sounds, crosshairs and sights. In first person they are held by the hands of your player model.
- **21 enemies** that patrol, notice you and fight, the robots in three ranks.
- **162 runners:** the nine shells and their skins, as NPCs.
- **6 maps:** Perimeter, Dire Marsh, Night Marsh, Outpost, Sanctuary and Cryo Archive.
- **About 2,270 props.**

## If something is wrong

| Problem | Try |
|---|---|
| Marathon isn't in the spawn menu | Check that Marathon is installed through Steam on this computer, then restart s&box |
| `Install.bat` can't find s&box | Start s&box once. If that doesn't help, install by hand (above) |
| Maps stutter or run out of memory | Enter `marathon_map_quality 1` in the console, then load the map again. 1 is lightest, 4 is best looking, 0 chooses for your computer |
| You want Marathon's own hands on the guns | Enter `marathon_hands 1` in the console. 0 goes back to your player model's |
| The runners aren't in a player model add-on's list | Choose "Scan mounted game", then Marathon, in the add-on |
| s&box crashes after several maps | Restart s&box after every few maps. This is a known problem |
| Things are missing or broken after a Marathon update | The mount probably needs an update too: look for a new release |

For anything else, open an [issue](https://github.com/Samoe97/sbox-marathon-mount/issues) and attach `logs\sbox.log` from the s&box folder. Look through it first: it can hold your Windows user name.

**Known gaps:** multiplayer hasn't been tested. Some gun and enemy numbers are estimates, as they aren't in the game's files. More in [docs/status.md](docs/status.md).

## For developers

Start with [docs/status.md](docs/status.md) and [docs/testing.md](docs/testing.md). The other pages in `docs` describe the game's formats. `Install.bat` also works from a clone: it installs `build/Marathon`.

| Folder | Holds |
|---|---|
| `Code/Tiger` | packages: AES, Kraken, entries, block cache |
| `Code/Formats` | game formats: meshes, textures, skeletons, clips, markers, bone order |
| `Code/Resources` | loaders for models, bodies, materials, maps and prefabs, and the tables of weapons and enemies |
| `Code/Game` | weapons (view model, rigs, sights, reticles), enemies and maps |
| `Code/Audio` | Wwise banks and Vorbis |
| `Assets/shaders` | the mount's shaders |
| `build/Marathon` | the built mount |
| `tools` | scripts for testing in the editor, and `release.sh`, which makes the zip |

Game updates can move tags. Everything found by number (`GunRecords`, `GunSounds`, `GunRigOrder`, `WeaponCatalog`, `EnemyCatalog`, `MapCatalog`) would then need finding again.

## Licence

[MIT](LICENSE). The package reader is based on [tiger-pkg](https://github.com/v4nguard/tiger-pkg) by cohaereo and nblock, and the sound decoder on [ww2ogg](https://github.com/hcs64/ww2ogg) by Adam Gashlin: see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

Marathon is a trademark of Bungie, Inc. This is a fan project, not made, endorsed or supported by Bungie, Sony Interactive Entertainment or Facepunch Studios.
