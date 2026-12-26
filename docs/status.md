# Status

Weapons, enemies, characters, props and all six maps work in the normal game. What is known to be missing or wrong is below.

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
- **Pictures with a second camera** (`tools/map-shot.cs`) close the editor on Cryo Archive after a few places, without an error in the log. Jumping between the same places without pictures works.
- **Changing from one large map to another** doesn't free the first one's memory quickly: Cryo Archive to Perimeter reached 20 GB, Perimeter to Dire Marsh 18.6 GB.
- **Cryo Archive:** its smaller pieces disappear at half the game's distance (walls and floors only on performance) and only 70 m around is solid (`MapCatalog.cs`), to save memory.
- **About twenty runner skins** are called "Unlisted NN", because their names aren't known.

## Maps: speed and memory

Measured with an i7-14700, an RTX 4060 Ti 8 GB and 32 GB of memory, in the editor (game view 2738x922), on performance, with all add-ons switched off, running at 8 m/s
for 24 s (`tools/measure/hitches.cs`). Memory is what the whole editor takes, most of it its own.

| Map | Frames a second | 99 of 100 frames under | Worst frame | Over 25 ms | Memory |
| --- | --- | --- | --- | --- | --- |
| Dire Marsh | 130 | 12.7 ms | 18 ms | 0 | 9 GB |
| Night Marsh | 136 | 13.7 ms | 19 ms | 0 | 8.8 GB |
| Cryo Archive | 157 | 11.6 ms | 27 ms | 1 | 10 GB |
| Outpost | 138 | 13.3 ms | 35 ms | 1 | 9.5 GB |
| Perimeter | 128 | 12.8 ms | 22 ms | 0 | 9.7 GB |
| Sanctuary | 185 | 9.2 ms | 19 ms | 0 | 5.8 GB |

No frame took more than 40 ms. What is left shows in frames in which the mount does nothing: one of 20 to 28 ms about once a second while Steam records the game in the background.
Add-ons count too: with many of them on, Cryo Archive ran at half the speed.

Jumping between far places in quick succession piles up more: Outpost reached 12.9 GB that way.
On performance a standing Perimeter takes about 1.6 GB, Dire Marsh 2.0 and Outpost 2.15; Outpost on high 4.2.

What slows a map down is the engine setting up everything it draws anew. See "What costs a frame" in `maps.md`.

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
