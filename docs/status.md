# Where things stand (2026-12-23)

Weapons, enemies, characters and props work and are in `build/Marathon`, and so are maps since 2026-12-22. The user has played maps in the normal game and found them working. The user has also found the spawn menus, icons, robot versions and kill feed working.

New on 2026-12-23, tried in the editor only, not yet by the user:

- **Looks:** new light, colour grading, bloom and drifting specks on every map (`maps.md`, "Sun, sky and air"). Matched by eye; the user may want them tuned (`MapLook` in `MapCatalog.cs`, tried out with `tools/look.cs`).
- **Hits and deaths** made from the game's own pictures (`effects.md`, "Hits and deaths").
- **162 runners** as NPCs, with their own headings in the spawn menu (`enemies.md`, "Runners"). About twenty skins are called "Unlisted NN": their names weren't found.
- **Turrets** stand where they are put and face the right way.
- **Hitches on Perimeter:** at a runner's pace 227 fps; over 40 ms 9 times in 30 s, worst 72 ms (before: 85 fps, 21 times, worst 117 ms). What is left comes every 6 s, when pieces are switched and the engine lists everything it draws anew.

## Setting up on another computer

1. Install s&box and Marathon through Steam (the mount reads Marathon's own packages; nothing of the game is in this repository).
2. Clone anywhere. The scripts in `tools` find their own folder, but expect s&box in `C:\Program Files (x86)\Steam\steamapps\common\sbox`. They need Git Bash; the picture scripts also need Python with Pillow.
3. To play what works: run `install.ps1`. To work on it: see `docs/testing.md`.
4. The first start and the first visit to each map are slow there, because the stored index and materials are on the old computer.

## Rules for this project

- Only the game's own data: no homemade animations, sounds, reticles or effects. What had to be guessed is listed in `weapon-tuning.md` and `enemies.md`.
- Never run or touch the game itself (BattlEye); only read its package files.
- Load time, memory and video memory matter: the mount is played in normal s&box.

## Maps: speed and memory

Measured in the editor on a 32 GB computer. Private memory; an editor without a map takes 6 to 6.5 GB of it.

| Map | Once loaded | After flying about |
| --- | --- | --- |
| Outpost, high | 11 GB | 16.3 GB |
| Outpost, low | 9.4 GB | 12.1 GB |
| Dire Marsh, high | 10.6 GB | 12.7 GB (14.9 GB before) |

Perimeter takes 13 GB after a 40 s run. Cryo Archive takes 15 to 16 GB, and went past 21 GB while its materials were being prepared on a first visit, with other tests running. Sanctuary took 9 GB. Low and medium have only been tried on Outpost (low).
On Dire Marsh the same flight went from 23 to 158 fps at a runner's speed and from 16 to 131-144 fps at 25 m/s. Outpost does 37 to 75 fps on high.

What slows a map down is the engine setting up everything it draws anew, 50 to 80 ms each time. See "What costs a frame" in `maps.md`.

What takes the memory: the engine keeps a copy of every mesh in ordinary memory (715 MB on Dire Marsh) besides the one on the
graphics card, and the mount can't make it let go. Collision and garbage from making things come next. Textures are only half a gigabyte.
So `MapQuality.cs` changes how much is there, not how sharp it is.

Still open:

- **Changing maps many times in one session can crash the graphics driver** ("GPU Crash"). Seen on the second change once and on the fifth
  another time; reloading one map did it on the 8th go, and on the 4th with the code of `cb02e96`, so it is older than the latest work. Keeping
  models and materials 5 s longer (`MarathonMap.Retire`) may put it off but doesn't cure it. Both logs name the same invalid address,
  `0x1801B8000`, read by drawing that hadn't begun, which points at the engine rather than at something freed too early. Next step: start
  the editor with `-borealisvulkan-bufferaddresses`, as the log suggests. Until then restart s&box after a few maps.

- **Changing from one large map to another** in the same session doesn't free the first one's memory quickly: Cryo to Perimeter reached
  20 GB, Perimeter to Dire Marsh 18.6 GB. Restart in between when working on them.
- Cryo's second lap of teleports ended 0.7 to 1.7 GB above the first; whether it goes on rising isn't known.

## Maps: Cryo Archive, set aside for now

Playable, by the user's choice not finished. Its smaller pieces disappear at half the game's distance and only 70 m around is solid
(`MapCatalog.cs`), to save memory. Frame rate dropped to 10 to 30 while running fast into new areas; not measured since that was improved on the other maps. Metal gratings show rainbow-coloured
blocks: one family of materials that share texture `80A5EB87` (80A82D37, 80A82CD6, 80A83517, 80A82E70 and others). Probably older than the memory
work; `tools/measure/bakehash.body` can compare the two. The walls are all there: earlier pictures were taken while it was filling in.

## Maps: what works

- All five open and show everything in sight. After a teleport everything is there within 2.5 s.
- Each has its own light, sky, fog and haze (see `maps.md`). Fog and haze cost next to nothing on Perimeter (220 to 255 fps with or without).
- Enemies find their way and notice the player on Perimeter, Dire Marsh and Outpost. They hurt the player on Perimeter and Outpost; on Dire Marsh none did in one 16 s test, not looked into. Guns hit walls and kill enemies on Perimeter.
- Weapons, props and enemies looked and behaved as before in a sample (three guns, 48 props, four enemies).

## Maps: left to do

1. The game's own sky: clouds, planet and rings (`8080837C`, below), and better colours for the light if a source is found.
2. Memory when changing maps; Cryo's list above.
3. `tools/map-fight.cs` on Cryo and Sanctuary, and again on Dire Marsh; the map picker in s&box.
4. Nice to have: sharper large rocks, doors and containers.
