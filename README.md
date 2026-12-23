# Marathon mount for s&box

Reads Marathon (Steam app 3065800) from the player's own install and offers its weapons, characters and props in s&box. No game files are shipped, copied or changed: everything is read from `packages/*.pkg` while s&box runs.

## What works

- **31 playable weapons** with the game's own models, attachments, dyes, hands, animations (idle, ready, fire, reloads, sprint, jump, land, walk, crouch, aim), sounds, crosshairs and sight reticles. Stats are the published ones. Rounds fly at the game's own speeds, and the Biotoxic Disinjector has its beam and its grenade (aim button).
- **21 enemies**, the robots in the game's three ranks, that patrol, notice you and fight, with the game's bodies, clips, faces and looks (`docs/enemies.md` says what is the game's and what is ours).
- **162 runners**: the nine player shells and their skins, as NPCs sorted by shell.
- **Characters:** 379 skinned models are listed as plain models.
- **Props:** about 2,270 are listed, coloured by the game's own shaders.

- **Maps (in progress):** Perimeter, Dire Marsh, Outpost, Sanctuary and Cryo Archive are listed in the map picker. How much of a map is there at once goes by the computer's memory; the console variable `marathon_map_quality` (1 performance, 2 low, 3 medium, 4 high, 0 by itself) overrides it from the next map on. s&box is best restarted before changing from one to another. **Where things stand and what is next: [docs/status.md](docs/status.md).**

## Install in the normal game

Close s&box, then run this from this folder (`-Uninstall` takes it out again):

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

It copies `build/Marathon` into s&box's `mounts` folder.

The first start after installing, or after a game update, searches every package (about 6 s). Later starts take about 0.1 s. A prop's colours are worked out the first time it is loaded (0.3 to 1 s for each new material) and then kept.

## Known gaps

- **Guessed gun values:** mainly the damage added by charging, overheating, and the Disinjector grenade's damage and fuse (list in `docs/weapon-tuning.md`).
- **Guessed enemy values:** loadouts, timings, and the anomalies' health (`docs/enemies.md`).
- **Not built:** audio filters and reverb.
- **Three materials** have shaders the mount can't run and use a plain fallback.
- **Outland:** the end of its stock shows along the bottom of the screen just before the scope view.
- **Game updates** can move tags. Everything found by number (`GunRecords`, `GunSounds`, `GunRigOrder`, `WeaponCatalog`) would then need finding again.

## Where things are

| Folder | Holds |
|---|---|
| `Code/Tiger` | packages: AES, Kraken, entries, block cache |
| `Code/Formats` | game formats: meshes, textures, skeletons, clips, markers, bone order |
| `Code/Resources` | loaders for models, bodies, materials and weapon prefabs, and the weapon tables |
| `Code/Game` | the weapons (view model, rigs, sights, reticles) and the enemies |
| `Code/Audio` | Wwise banks and Vorbis |
| `Assets/shaders` | the mount's shaders |
| `docs` | `status` (start here), and format notes: `maps`, `packages-and-loading`, `materials`, `effects`, `weapon-tuning`, `enemies`, `animation-format`, `reticles`, `audio-format` |
| `tools` | scripts for testing in the editor (`docs/testing.md`) |

`Code/Tiger/Kraken.cs` is a port of GPL-3.0 code, so publishing the mount means publishing its source under GPL-3.0.
