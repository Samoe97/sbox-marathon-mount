# Testing in the editor

The scripts in `tools` drive an open s&box editor. Run them in Git Bash from the mount's folder; output goes to `tools/out`.

Start the editor without a window (keep it running in the background), then run `ready.sh`:

```bash
bash tools/editor.sh
```

| Script | Does |
|---|---|
| `ready.sh` | waits for the mount, enters play mode, waits for the player |
| `errors.sh` | prints the project's compile errors |
| `style.sh` | checks the code against s&box's formatting rules (`.editorconfig`, the same file its other mounts have) and for unused code; needs no editor. Fix the formatting with `dotnet format whitespace Code --folder` |
| `cw.sh` | after an edit: waits for the hot compile and prints errors |
| `run.sh x.cs` | runs C# in the editor. A `.body` file also gets the mount's internals (`pre.inc`: `mount`, `ReadTag`, `packages`, ...) |
| `film.sh from to out.png` | both reloads of some guns, twelve frames each (line numbers in `guns.txt`, 1 to 31) |
| `film-some.sh "15 5" out.png` | the same for chosen guns; says whether each reload started (FAIL on an empty one often means the test player ran out of spare ammo) |
| `check.sh from to out.png` | aim, walk, crouch, sprint and jump views of some guns |
| `props.sh offset regex out.png` | 48 props on one picture |
| `run.sh bench.cs` | load times |
| `run.sh keep.cs` | whether models keep their materials through a memory clean-up |
| `run.sh trigger.cs` | trigger behaviour of the charging guns |
| `run.sh flight.cs` | flying rounds: time to arrive, damage, ammo and kick at 40 m, then the Disinjector's two modes. `out/flight.txt`: guns to test, one a line (none: all). Pictures in `out/gel_<n>.png` |
| `run.sh guns-shot.cs` | close pictures of the gun models listed in `out/guns-shot.txt` |
| `run.sh looks-shot.cs` | every look of the guns named in `out/looks.txt` |
| `run.sh npcs.cs` | spawns the enemies named in `out/npcs.txt` in a row |
| `run.sh npcs-shot.cs` | photographs that row; `out/npcs-shot.txt`: name, speed, direction, aim pitch (or x), aim yaw, view yaw |
| `npcs-clips.sh kind out.png tag...` | an enemy playing given clips |
| `run.sh fight.cs` | a fight on a flat arena; `out/fight.txt`: seconds, damage per hit to the enemies (0 for none), kinds |
| `run.sh ceiling.cs` | a turret under a ceiling (run `fight.cs` first) |
| `run.sh turret-shot.cs` | a turret on the floor and one under a ceiling, from the side and above; `out/turret.png` |
| `run.sh runners-shot.cs` | one shell's skins side by side with their names; `out/shell.txt`: shell and the first to show; `out/runners.png` |
| `bursts.sh` | film strips of every hit and death effect; `out/bursts.png` |
| `run.sh hits-view.cs` | a recruit, a runner and a husk hit, then killed, as the player sees it; `out/hits-view.png` |
| `run.sh refs.body` | which of the game's files name a tag, several steps up; `out/refs.txt`, see the script |
| `run.sh turret.cs` | whether a turret notices and hits the player from every way it can be placed |
| `jets.sh out.png "kind yaw distance sideways [clip seconds]" ...` | pictures of robots in the air, or in a clip, and what each jet is doing |
| `run.sh jets-play.cs` | drops, hurts and kills robots and logs their jets |
| `run.sh sounds.cs` | plays every gun sound, a beam and a fight, then lists anything still playing 9 s later (should be none) |
| `run.sh shield.cs` | shoots the assault trooper's shield from every side, on its weak point and until it breaks; pictures in `out/shield_<n>.png` |
| `shader.sh [name]` | compiles a shader of the mount (`marathon`, `marathon_jet`, `marathon_shield`, `marathon_gel`, `marathon_ground`, `marathon_rift` or `marathon_sky`); the editor must be closed |
| `run.sh hud.cs` | the held gun's crosshair or reticle, into `out/hud.png` |
| `run.sh clip-groups.body` | gun clips grouped by the rig they were made on |
| `uiw.py` | dumps the game's UI widget graphs |
| `run.sh map.cs` | opens the map named in `out/map.txt`: `perimeter`, `dire_marsh`, `night_marsh`, `outpost`, `cryo_archive` or `sanctuary`. Flies the player there, then puts them on the ground |
| `run.sh map-shot.cs` | pictures of the open map; `out/map-shot.txt`: name x y z yaw pitch [fov], in metres. `python tools/sheet.py name...` puts them on one sheet |
| `run.sh look.cs` | tries sun, sky, planets, lamps, fog and haze on the open map; `out/look.txt`, see the script |
| `try.sh look.txt name` | tries a look (file in `out/`, keys as in `look.cs`) and takes the `map-shot.txt` pictures with it, `out/<name>_*.png` |
| `try-window.sh look.txt name` | the same in the player's real window, from the place in `out/window-shot.txt` (x y z yaw pitch); `out/w_<name>.png` |
| `run.sh measure/switch.cs` | does each part of switching pieces on its own and lists the frames that follow; `warmup.cs` puts unseen models into the map with and without showing them to the renderer first, `create.cs` only makes them, `gaps.cs` looks for things missing from the picture while pieces are replaced |
| `run.sh glass-shoot.cs` | shoots the nearest pane of glass with the gun in `out/map-shoot.txt`, `out/glass-shoot.png` |
| `run.sh panes.cs` | whether every pane of glass on the open map that can break can also be hit |
| `run.sh measure/hitches.cs` | runs over the open map for 40 s and says what the frames that stick out were spent on |
| `run.sh map-fight.cs` | enemies on the open map; `out/map-fight.txt`: x y z, then kinds |
| `run.sh map-shoot.cs` | shoots a wall and an enemy on Perimeter with the gun named in `out/map-shoot.txt` |
| `run.sh spawns.cs` | finds places to spawn on the open map |
| `measure/` | frame times, memory and material timings on maps; `walk.cs` and `growlog.cs` are the main ones |
| `run.sh menu.cs` | what the spawn menu lists for Marathon, and whether its order holds |
| `run.sh menu-open.cs` | opens the real spawn menu; `out/menu-open.txt`: page and option (`WeaponsPage Marathon`, `NpcsPage Marathon`, `PropsPage Marathon Weapons`). `sbox-cli --call ui_screenshot` then takes a picture |
| `run.sh hands.cs` | every gun in `out/chk.txt` (from, to) held and reloaded by the hands of the player's model; pictures in `out/hands`, and how many frames showed the runner's |
| `run.sh toolbar.body` | picks up one of every gun and collects their toolbar icons in `out/toolbar.png`, then leaves six in the opened toolbar for a `ui_screenshot` |
| `run.sh deaths.cs` | follows the deaths of the kinds in `out/kills.txt` on an open map, ten times a second, and lists bodies that rest on nothing |
| `run.sh stand.cs` | puts the player on the floors listed in `out/spots_<map>.txt` and says which are not solid |
| `run.sh fall.cs` | kills the kinds in `out/kills.txt` and says how the bodies come to rest; pictures in `out/map_c<n>.png` |
| `run.sh kills.cs` | kills the kinds in `out/kills.txt` and says how soon and how often the kill feed shows each, and when the bodies go |
| `profile.sh [seconds]` | flies over the open map with the engine's profiler on; `out/fly.txt`: x y z yaw speed (metres) |
| `slowframe.py [from] [to] [count]` | what the slowest frames of that recording were spent on |
| `measure/where.cs` | frame rate at a runner's speed and faster, by the engine's stages; also reads `out/fly.txt` |
| `measure/memory.cs`, `measure/alive.cs` | what the graphics card's and the ordinary memory is filled with |
| `measure/hits.cs` | hits a recruit, a runner and a husk and says which effects appeared |
| `editor.watch.ps1` | logs the editor's memory and closes it above 18 GB (`-Most`) or when the computer has less than 3 GB free (`-Left`). Run it next to the editor whenever a map is opened |
| `build.sh` | writes `build/Marathon` from the open editor's code |
| `release.sh version` | packs the build and the installer into `release/marathon-mount-<version>.zip`, ready to attach to a GitHub release |

**Pitfalls**

- The mount's console variables don't exist when it runs from the project's folder, only when it is installed. Set the property instead (`HandSettings.Hands`, `MapSettings.Quality`).
- Changing maps several times in one session can crash the graphics driver (see `status.md`). Restart the editor every three or four maps.
- Pictures from a second camera lack post-processing unless it is copied; `map-shot.cs` does that.
- A hot compile unmounts the mount. Restart the editor before testing, and don't edit code while a test runs.
- `map-shoot.cs` only holds the trigger briefly: charging guns such as the Ares RG don't fire in it.
- Editor screenshots never show the crosshair layer. Use `hud.cs`.
- Hold the jump key until the player leaves the ground; a short press is missed.
- Logs: `sbox/logs/sbox-dev.log` (editor) and `sbox/logs/sbox.log` (normal game).
- Enemies left over from `fight.cs` go on to kill the player, and then scripts find no player. Restart play mode.
