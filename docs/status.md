# Where things stand (2026-12-22)

Weapons, enemies, characters and props work and are in `build/Marathon`. Maps are in the code but **not in the build yet**.

## Setting up on another computer

1. Install s&box and Marathon through Steam (the mount reads Marathon's own packages; nothing of the game is in this repository).
2. Clone anywhere. The scripts in `tools` find their own folder, but expect s&box in `C:\Program Files (x86)\Steam\steamapps\common\sbox`. They need Git Bash; the picture scripts also need Python with Pillow.
3. To play what works: copy `build/Marathon` into s&box's `mounts` folder. To work on it: see `docs/testing.md`.
4. The first start and the first visit to each map are slow there, because the stored index and materials are on the old computer.

## Rules for this project

- Only the game's own data: no homemade animations, sounds, reticles or effects. What had to be guessed is listed in `weapon-tuning.md` and `enemies.md`.
- Never run or touch the game itself (BattlEye); only read its package files.
- Load time, memory and video memory matter: the mount is played in normal s&box.

## Maps: open problem, do this first

**Loading Cryo Archive takes far too much memory.** Opened after Perimeter in the same session, the editor reached 34 GB and nearly
used up the 30 GB computer. Opened on its own it passes 21 GB. Run `tools/editor.watch.ps1` next to the editor: it closes the
editor above 18 GB (`-Most` changes that).

Known so far (`tools/measure/growlog.cs` logs it from its own thread):

- An editor without a map already takes 7 to 8 GB.
- While loading Cryo, memory rises by about 0.4 GB a second. About half is managed memory, the rest engine and driver.
- Live managed data is 3 to 7 GB, the rest of the managed part is waste not yet collected (1 to 2 GB/s is allocated while loading).
- Fixed: textures were let go and decoded again for every tile of a material (`MaterialBake.Held`), and scratch arrays of the shader
  runner weren't reused (`DxilRunner.Plan.Reset`). A material now wastes a quarter of what it did, with identical results. That
  wasn't enough.
- Suspected, not proven: every piece of the map is turned into a model at once, and the engine keeps copies of its geometry.
  Perimeter has about 28 million triangles in 60,000 meshes, some 1.4 GB before copies. `tools/measure/geosize.body` measures
  this for four maps and hasn't been run yet.

Ideas: make a piece only when it comes within reach, and drop it when far; fewer than 24 loading workers; a smaller vertex format.
On Cryo almost all pieces are within reach at once (23,079 of 24,334), so distance alone won't help there.

## Maps: what works

- Perimeter: loads in about 17 s once its materials are stored. Running is a steady 90 fps after an area has been seen, was 14.
  The first run through an area still has a few hitches of 0.1 to 0.25 s.
- Enemies walk, notice the player and fight on it. The navigation mesh now follows the collision (`MarathonMap.Navigate`).
- Shooting: rounds leave the gun and an assault trooper's shield takes them. The same test with an enemy without a shield
  stopped with an error in the script or the scene (the player may have been dead); not looked into.
- Dire Marsh, Outpost and Sanctuary opened and looked right earlier the same day, before the latest changes. Not looked at since.
- Cryo Archive: all pieces load, but pictures showed walls missing. They were taken while it was still filling in, so it's not known
  whether anything is really absent.

## Maps: left to do

1. The memory problem above, then Cryo's pictures.
2. `tools/measure/walk.cs` and `tools/map-fight.cs` on the other maps; shooting an enemy without a shield (`tools/map-shoot.cs`).
3. The map picker in s&box; Outpost's bright white room with the dimmed lamps.
4. Weapons, props and enemies once more, as the shader runner they share was changed (`props.sh`, `check.sh`, `fight.cs`).
5. `tools/build.sh` with the editor open, then the README and the other notes.
6. Nice to have: sharper large rocks, doors and containers, the game's own sky and sun.
