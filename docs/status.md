# Where things stand (2026-12-23)

Weapons, enemies, characters and props work and are in `build/Marathon`, and so are maps since 2026-12-22. The user has played maps in the normal game and found them working. The user has also found the spawn menus, icons, robot versions and kill feed working.

New on 2026-12-23, tried in the editor only, not yet by the user:

- **Dead bodies fall to the ground** instead of freezing in the air, checked on Outpost (80 deaths) and a flat map (`enemies.md`, "Bodies fall"). The first version, tried by the user, still stopped a foot or two up; this one hasn't been tried by them yet.
- **Runners as player models:** made to fit the Workshop add-on "Modular Player Model Changer" by its own rules, but not tried in it (`enemies.md`, "As player models").
- **Performance level:** a new, lightest map quality for computers with less memory (`maps.md`, "Quality levels"), and less memory on every level.
- **Looks:** Outpost, Perimeter and Dire Marsh have new skies with clouds and planets, and light and fog matched to pictures by the game's own artists (`maps.md`, "Sun, sky and air"). Tuned with `tools/look.cs`. Sanctuary and Cryo Archive keep the older look.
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

Measured on 2026-12-23 on the weaker computer (i7-14700, RTX 4060 Ti 8 GB, 32 GB), in the editor at 3440x1440, running at 8 m/s for 10 s.
Memory is the editor's private memory; the editor alone takes 7.4 to 8 GB of it.

| Map, on performance | Frames a second | Worst frame | Over 40 ms, in 10 s | Peak memory |
| --- | --- | --- | --- | --- |
| Sanctuary | 101 | 33 ms | 0 | 8.6 GB |
| Perimeter | 103 | 48 ms | 1 | 10.6 GB |
| Dire Marsh | 95 | 128 ms | 4 (15 in 40 s) | 11.2 GB |
| Outpost | 93 | 73 ms | 8 | 11.1 GB |
| Cryo Archive | 86 | 63 ms | 3 | 11.8 GB |

Dire Marsh on low: 85 fps, worst 108 ms, 10 over 40 ms (65 fps before). Jumping between far places in quick succession piles up more: Outpost reached 12.9 GB that way.

Before this, Perimeter took about 3 GB plus garbage on top of the editor, and Outpost and Cryo Archive ran out of memory there. On performance a standing
Perimeter now takes about 1.6 GB, Dire Marsh 2.0 and Outpost 2.15; Outpost on high 4.2. Medium and high haven't been measured again at
full size since, and nothing has been measured on a computer with 16 GB.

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
- Each has its own light, fog and haze (see `maps.md`). Haze costs a quarter of a millisecond.
- Enemies find their way and notice the player on Perimeter, Dire Marsh and Outpost. They hurt the player on Perimeter and Outpost; on Dire Marsh none did in one 16 s test, not looked into. Guns hit walls and kill enemies on Perimeter.
- Weapons, props and enemies looked and behaved as before in a sample (three guns, 48 props, four enemies).

## Maps: left to do

1. Skies: the game's cloud sheets, nebulae and rings (`8080837C`) aren't drawn. Sanctuary and Cryo Archive could be matched to artists' pictures too.
2. Memory when changing maps; Cryo's list above.
3. `tools/map-fight.cs` on Cryo and Sanctuary, and again on Dire Marsh; the map picker in s&box.
4. Nice to have: sharper large rocks, doors and containers.
