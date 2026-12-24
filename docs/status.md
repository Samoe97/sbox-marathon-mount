# Status

Weapons, enemies, characters, props and all five maps work in the normal game. What is known to be missing or wrong is below.

## Setting up to work on it

1. Install s&box and Marathon through Steam.
2. Clone anywhere. The scripts in `tools` find their own folder, but expect s&box in `C:\Program Files (x86)\Steam\steamapps\common\sbox`. They need Git Bash; the picture scripts also need Python with Pillow.
3. See `docs/testing.md` for running, testing and building.
4. The first start and the first visit to each map are slower, because the index and the materials are worked out and stored then.

## Principles

- Animations, sounds, reticles and textures come from the game's own files. Values that aren't in them are listed in `weapon-tuning.md`, `enemies.md`, `effects.md` and `maps.md`.
- The mount only reads package files. It never touches the running game.
- Load time, memory and video memory matter, because the mount shares them with s&box and its add-ons.

## Not tested

- Multiplayer, breaking glass included.
- Computers with less than 32 GB of memory.
- The player model's hands with models from the Workshop. They were tried with s&box's human and citizen, runners, a robot and a character from another mount.
- The Modular Player Model add-on's list since all other bodies were moved out of it (see `enemies.md`).

## Known problems

- **Changing maps many times in one session can crash the graphics driver** ("GPU Crash"), after anything from two to eight changes. The logs name
  the same invalid address each time, `0x1801B8000`, read by drawing that hadn't begun, which points at the engine rather than at something freed too
  early. Keeping models and materials 5 s longer (`MarathonMap.Retire`) may put it off but doesn't cure it. Next step: start the editor with
  `-borealisvulkan-bufferaddresses`, as the log suggests. Until then, restart s&box after a few maps.
- **Changing from one large map to another** doesn't free the first one's memory quickly: Cryo Archive to Perimeter reached 20 GB, Perimeter to Dire Marsh 18.6 GB.
- **Cryo Archive:** its smaller pieces disappear at half the game's distance (walls and floors only on performance) and only 70 m around is solid (`MapCatalog.cs`), to save memory. Metal
  gratings show rainbow-coloured blocks: one family of materials that share texture `80A5EB87` (80A82D37, 80A82CD6, 80A83517, 80A82E70 and
  others); `tools/measure/bakehash.body` helps to look into it.
- **About twenty runner skins** are called "Unlisted NN", because their names aren't known.

## Maps: speed and memory

Measured with an i7-14700, an RTX 4060 Ti 8 GB and 32 GB of memory, in the editor at 3440x1440, running at 8 m/s for 10 s.
Memory is the editor's private memory; the editor alone takes 7.4 to 8 GB of it.

| Map, on performance | Frames a second | Worst frame | Over 40 ms, in 10 s | Peak memory |
| --- | --- | --- | --- | --- |
| Sanctuary | 101 | 33 ms | 0 | 8.6 GB |
| Perimeter | 103 | 48 ms | 1 | 10.6 GB |
| Dire Marsh | 95 | 128 ms | 4 (15 in 40 s) | 11.2 GB |
| Outpost | 93 | 73 ms | 8 | 11.1 GB |
| Cryo Archive | 86 | 63 ms | 3 | 11.8 GB |

The table is from before plants and the light of rooms. Since then, with materials stored: Perimeter on performance 106 fps, worst 35 ms, 10.7 GB; on low, Dire Marsh 83 fps,
with six frames over 33 ms, and Cryo Archive 50, with 19.
With water, glass, markings and twins, a run of 35 s over Dire Marsh on performance: 104 fps, 35 frames over 25 ms, 18 over 40, worst 112 ms
(before the twins: 104, 35, 11 and 160). The worst frames are shorter, the number of slow ones is not lower. Cryo Archive, also on performance: 83 fps over 25 s, 10 frames over 40 ms, worst 72.
Open: during a run the engine reads many model files on its worker threads. Models made in code do not cause it; the trigger is not known.

Dire Marsh on low, before: 85 fps, worst 108 ms, 10 over 40 ms. Jumping between far places in quick succession piles up more: Outpost reached 12.9 GB that way.
On performance a standing Perimeter takes about 1.6 GB, Dire Marsh 2.0 and Outpost 2.15; Outpost on high 4.2.

What slows a map down is the engine setting up everything it draws anew, 50 to 80 ms each time. See "What costs a frame" in `maps.md`.

What takes the memory: the engine keeps a copy of every mesh in ordinary memory (715 MB on Dire Marsh) besides the one on the
graphics card, and the mount can't make it let go. Collision and garbage from making things come next. Textures are only half a gigabyte.
So `MapQuality.cs` changes how much is there, not how sharp it is.

## Left to do

1. Skies: the game's cloud sheets, nebulae and rings (`8080837C`) aren't drawn.
2. The known problems above.
3. More testing of enemies on Cryo Archive, Sanctuary and Dire Marsh.
4. Weapons: audio filters and reverb; three materials whose shaders the mount can't run; the end of the Outland's stock, which shows just before the scope view.
5. Sharper large rocks, doors, containers and decals.
6. Water: ripples from rain, scum and foam. Glass: the three kinds with a frame.
