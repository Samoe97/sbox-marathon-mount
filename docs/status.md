# Where things stand (2026-12-23)

Weapons, enemies, characters, props and all five maps work in the normal game. What is known to be missing or wrong is below.

## Setting up to work on it

1. Install s&box and Marathon through Steam.
2. Clone anywhere. The scripts in `tools` find their own folder, but expect s&box in `C:\Program Files (x86)\Steam\steamapps\common\sbox`. They need Git Bash; the picture scripts also need Python with Pillow.
3. See `docs/testing.md` for running, testing and building.
4. The first start and the first visit to each map are slower, because the index and the materials are worked out and stored then.

## Rules for this project

- Only the game's own data: no homemade animations, sounds, reticles or effects. What had to be guessed is listed in `weapon-tuning.md` and `enemies.md`.
- Never run or touch the game itself (BattlEye); only read its package files.
- Load time, memory and video memory matter: the mount is played in normal s&box.

## Not tested

- Multiplayer.
- A computer with less than 32 GB of memory, or without an NVIDIA card.
- Runners as player models in the Workshop add-on "Modular Player Model Changer"; they were made to fit its rules (`enemies.md`, "As player models").

## Known problems

- **Changing maps many times in one session can crash the graphics driver** ("GPU Crash"), after anything from two to eight changes. The logs name
  the same invalid address each time, `0x1801B8000`, read by drawing that hadn't begun, which points at the engine rather than at something freed too
  early. Keeping models and materials 5 s longer (`MarathonMap.Retire`) may put it off but doesn't cure it. Next step: start the editor with
  `-borealisvulkan-bufferaddresses`, as the log suggests. Until then, restart s&box after a few maps.
- **Changing from one large map to another** doesn't free the first one's memory quickly: Cryo Archive to Perimeter reached 20 GB, Perimeter to Dire Marsh 18.6 GB.
- **Cryo Archive:** its smaller pieces disappear at half the game's distance and only 70 m around is solid (`MapCatalog.cs`), to save memory. Metal
  gratings show rainbow-coloured blocks: one family of materials that share texture `80A5EB87` (80A82D37, 80A82CD6, 80A83517, 80A82E70 and
  others); `tools/measure/bakehash.body` helps to look into it. A second lap of teleports ended 0.7 to 1.7 GB above the first.
- **Dire Marsh:** no enemy hurt the player in one 16 s test; not looked into.
- **About twenty runner skins** are called "Unlisted NN": their names weren't found.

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

Dire Marsh on low: 85 fps, worst 108 ms, 10 over 40 ms. Jumping between far places in quick succession piles up more: Outpost reached 12.9 GB that way.
On performance a standing Perimeter takes about 1.6 GB, Dire Marsh 2.0 and Outpost 2.15; Outpost on high 4.2.

What slows a map down is the engine setting up everything it draws anew, 50 to 80 ms each time. See "What costs a frame" in `maps.md`.

What takes the memory: the engine keeps a copy of every mesh in ordinary memory (715 MB on Dire Marsh) besides the one on the
graphics card, and the mount can't make it let go. Collision and garbage from making things come next. Textures are only half a gigabyte.
So `MapQuality.cs` changes how much is there, not how sharp it is.

## Left to do

1. Skies: the game's cloud sheets, nebulae and rings (`8080837C`) aren't drawn. Sanctuary and Cryo Archive could be matched to artists' pictures, as the other three are.
2. The known problems above.
3. `tools/map-fight.cs` on Cryo Archive and Sanctuary, and again on Dire Marsh.
4. Weapons: audio filters and reverb; three materials whose shaders the mount can't run; the end of the Outland's stock, which shows just before the scope view.
5. Sharper large rocks, doors and containers.
