# Maps

Six maps: Perimeter, Dire Marsh, the same at night (Night Marsh), Outpost, Cryo Archive and Sanctuary. s&box's map picker lists them as scenes
(`mount://marathon/maps/<id>.scene`). The scene only holds a sun, a sky, fog, places to spawn and a `MarathonMap`
component. That component reads the packages itself when the scene runs, on every player's computer.

All positions in the files are metres with Z up, on the same axes as s&box. Multiply by 39.37.

## From a map to its contents

| Class | What it is |
| --- | --- |
| `8080A7BB` | A map. `Code/Resources/MapCatalog.cs` holds the tag of each |
| `8080A7BD`, `8080A7C1` | Containers under it. The second lists its tables at `0x28` |
| `8080B1A7` | A table. Its rows are class `8080B3F5`, `0x90` bytes: rotation, position, scale, entity, and a data pointer at `+0x78`. The class of the data is in the 4 bytes before where it points |

What a row is depends on the class of its data: scenery, terrain, collision, lights (`80808335`) or something else.
`MapLayout.Read` sorts them. Everything it doesn't know ends up in `MapLayout.Things`.

## What is seen

- **Scenery** (`MapData.cs`, `MapModels.Scenery`): an area (`8080A7F1`) lists meshes (`80808635`, `80808620`) and the
  places of each. A large map has some 12,000 different meshes. All copies of a mesh are one
  `SceneModelInstances`. Beyond the game's last level of detail comes an empty one, so the graphics card hides each copy by
  itself. Markings and glass are separate blended meshes in the same model.
- **Streaming** (`MarathonMap.Survey`, `Show`, `Wish`): a piece is only made when the camera is within its reach, first without
  its finest level, and again with it close by. It goes when far. An object only gets the copies in reach. Switching is done at most every 6 s,
  once the camera has gone 25 m or stands still; after a jump of more than 25 m it doesn't wait. Some pieces lack parts without their finest level.
- **Ground** (`80808567`, `MapModels.Ground`): tiles with up to four tiling layers. A blend map per tile group says which
  layer shows; all of them share one atlas. `GroundBake` learns the layers of a material by running its shader with test
  colours, and `marathon_ground.shader` draws them. Cliffs use a second projection from the side.
- **Plants, moss and litter** (`808085AA`, `PlantPatch.cs`, `MarathonMap.WishPlants`): a patch (`8080857D`) names one model whose parts are
  different plants, up to 112 of them, and a buffer of up to half a million places. The layout is below. Each plant is one `SceneModelInstances`, with its places
  sorted into squares of 16 m; those within its reach are shown, and change together with the pieces. They cast no shadows and aren't solid.
- **Materials** are baked as for props (see [materials.md](materials.md)). Bakes are stored, so only the first visit to
  a map is slow: it gets quick 64-pixel materials first, which are replaced by proper ones in the background. Pictures with
  lettering or stripes get 512 pixels instead of 256.

### A patch of plants

| Where | What |
| --- | --- |
| `+0x08` | Holder. Its `+0x08` is the model (`8080881C`), `+0x30` the distances |
| `+0x18` | For each plant, its first place; one more at the end |
| `+0x48` | Places: `+0x0C` a tag with scale and offset (4 floats each, x, y, z and size), `+0x10` a vertex buffer of 16 bytes a place |
| `+0x70`, `+0x80` | Bounds |

- **A place**: x, y, z and size as signed 16-bit shares of the scale, a rotation as four unsigned bytes, and an index.
- **Distances** (at `0x18`, four floats for each plant, in metres): to the second level of detail, to the third, and where it starts and ends to fade.
- **The model** has three meshes, one for each level of detail, with one part for each plant in the same order.
- **A vertex** is 24 bytes: position; texture coordinates in the fifth and sixth number; then a rotation as its three smaller parts, 15 bits each. The top bits of the
  first two say which part was left out. Its X axis is the normal. The rest is colour and how much it sways, which isn't used.
- **Their normals** turn towards the ground's the further off a plant is, by a fiftieth a metre up to three quarters (constants 145 and 146 of `80B5E07C`), so far grass is lit like the ground.
  Darker roots and darker patches some 10 m across are the mount's own (`marathon.shader`, `Sways`).
- **Their shaders** take texture coordinates, normal and tangent as inputs 0, 1 and 2, and in input 12 how far a plant has faded in, 257 for fully. At 0 they
  draw nothing. They also read a picture of the whole map's that thins plants out; black leaves them alone.

A mesh record of a model (`GearModel`) is `0x88` bytes long.

## Light of rooms

Data class `80807F46` names a set of class `80807F4B` (`RoomLight.cs`): boxes, each with a picture of the light in it, `0x1E0` bytes from `0x60`.

| Where | What |
| --- | --- |
| `+0x00` | Half its size |
| `+0x10` | Where the picture was taken |
| `+0x20` | Strength; 0 for none |
| `+0xE0` | Its middle |
| `+0x110` | Its axes, as rows |
| `+0x1B0` | The picture: a cube texture of 64 pixels, BC6H, seven levels |

Perimeter has 406, Dire Marsh 369, Outpost 313, Cryo Archive 499 and Sanctuary 33. Each becomes a `SceneCubemap`, which gives both the soft light and the reflections.

- The pictures are along the world's axes, but the engine reads them along the box's. For turned boxes `RoomLight.Remake` turns the picture.
- The sky is black in them, as the game has its light from elsewhere. Where more than 6% of the upper half is black, the mount fills in the light of the open air.
- What is in no room gets that light too: `MapLook.Shade` from above, `Bounce` from below, and a little of the sun's.
- The engine takes 256 cubemaps at once and drops any beyond that, wherever they are. So only the 160 nearest are on.
- Dark rooms are brightened and bright ones dimmed (`RoomRange`), because the game's exposure adapts and the mount's doesn't.
- The scene has no `AmbientLight`: one lays a single colour over all of this.

## Sun, sky and air

- **Sun** (`MapLayout.SunOf`): data class `80808346` holds the time the map is played at (`0x18`, a share of the day) and a tag
  (`80808349`) that names four paths of directions over the day. The first is used for the sun:
  11 degrees up on Dire Marsh, 37 on Perimeter.
- **Colours are the mount's** (`MapLook` in `MapCatalog.cs`). The game's
  atmosphere and sky materials come out black when their shaders are run: the running game fills their colours in. Target colours (sRGB):

  | Level | Sky | Rest |
  | --- | --- | --- |
  | Outpost | (70,90,101) high up, (55,63,82) low | dark teal overcast, thick fog, dark rooms with strongly coloured lamps |
  | Perimeter | (150,130,180) in the haze | lavender air over red ground, small pale sun |
  | Dire Marsh | (215,222,205) by the sun, (65-85,85-105,103-120) high up | milky green-white air, purple planet |
  | Night Marsh | dark blue-green, a little lighter low down | almost black ground, lamps, dim purple planet |

  Sanctuary and Cryo Archive have a plain sky in the colour of their haze.
- **Sky** (`MapSky.cs`, `marathon_sky.shader`): an overcast from top to horizon, brighter round the sun. The cloud pattern is the game's own noise
  (`80A5EC07`), and planets have the game's own textures, places and sizes. Colours, how thick the clouds are and how they are put
  together are the mount's. The map's air isn't laid over the sky: that hid the clouds.
- Values meant for a material must be declared as material inputs in the shader. With `Attribute( "..." )` they are ignored without a word.
- **Air** (`Sandbox.Fog`, object "Grade"): everything fades to the sky's colour low down (`MapLook.Far`), two thirds of the way after `MapLook.Air` metres: 130 to 170
  on the two marshes and Outpost, 380 on Perimeter. Towards the sun it takes the sun's colour (`MapLook.Warm`). The colour has to match the sky's horizon, or far things stand out against it.
- **Mist** (`MapMist.cs`, `MapLook.Mist`): banks 84 m wide that lie where the ground is lower than 45 m around it, outside of rooms. The 16 to 40 nearest are there, by quality.
  The game's data has no shapes for its fog, so their places and thickness are the mount's.
- **Haze** (`MapLook.Thickness`), which shows shafts of light, is weak (0.015 to 0.03; 0.06 to 0.08 on Cryo Archive and Sanctuary): strong haze swallows the light of the sky and of everything far away.
- **Grading** (`MapSceneLoader`, object "Grade"): a global volume with ACES tone mapping, more saturation (`MapLook.Vivid`) and bloom
  (`MapLook.Glow`). It takes the place of the player's own tone mapping. Exposure is fixed, or dark Outpost would be brightened away,
  so brightness is set by the lights alone. More contrast, or saturation above about 1.2, turns the dark parts black.
- **Motes** (`MapMotes.cs`): specks adrift round the viewer, in the colour of the haze. Their number and drift are the mount's.
- **Not drawn**: the game's sky models themselves, listed in `8080837C` (data class `80808378`; count at `0x08`, entries of `0x90` bytes from
  `0x80`: matrix, bounds, model at `+0x60`, order at `+0x64`): cloud sheets and cards, nebulae, stars, rings.
- `tools/look.cs` tries colours on an open map without a restart. `tools/measure/` has `things`, `sky`, `skymodels` and `atmos`, which list the data.

## Lamps

Larger lamps have a row of their own, data class `80808544`, with a tag of class `80808557` at `+0x10` (164 on Dire Marsh). They shine along their X axis, from the place and
rotation of the row. The matrix at `0x90` holds the cotangent of half the angle (`0x94`) and how far behind the place the light comes from (`0xCC`); the reach is at `0xE0` and the material at `0x104`.
They cast shadows in the game, but not in the mount.

Data class `80808335` names a set of class `8080854B`: lamps at `0x30` (stride `0x130`) and places at `0x40` (stride
`0x20`: rotation, position, scale). In a lamp, the box it lights is on the diagonal at `0x90`, `0xA4` and `0xB8` and its
first material is at `0xF4`. That material's constants hold the rest (`MapLamps.cs`):

- **Colour**, already multiplied by its strength: a register after 45 whose fourth number is its own brightness
  (0.3, 0.59, 0.11). A flickering lamp makes its colour in the material's small program instead, so there it is read from
  the program's constants.
- **Cone**: register 51 (or near it) starts with a scale and an offset that add up to 1. `-offset / scale` is the cosine
  of the outer angle. The light points along the lamp's Y axis.

The strengths differ five hundredfold, for a camera whose exposure adapts. s&box's doesn't, so `MarathonMap` squeezes
them (`MapLook.Lamps`, power 0.6). That squeeze is the mount's, not the game's. The lamps nearest the camera are lit (32 to 120, by
quality), without shadows.

## Collision

A tag of class `8080A66C` lists Havok shapes at `0x48` and a file of places at `0x58`; ground shapes are listed at
`0x18`. `HavokShape.cs` reads both (Havok tagfiles: compressed mesh trees and convex shapes). The low 18 bits at
`+0x58` of a place are its layer: `0x107FF` is detailed, `0x107C0` is a simpler version for movement. The simple one does
not cover everything, so the detailed one is used.

A large map has some 37 million collision triangles. As one body they take 19 s and 2 GB to make, so only the ground is always there. The
rest is made in 12 m squares within 110 m (70 m on Cryo Archive) of players, enemies and the camera, in chunks of up to 4,000 triangles for at most
4 ms a frame, and dropped at half as far again. Squares around the places to spawn are always kept.

**A shape's origin says little about where it is.** Some floors reach hundreds of metres from it (up to 515 m on Dire Marsh). So a
shape that reaches further than the squares next to its origin's is put in every square it covers, each with the triangles that touch it.

Kinds of convex part in a shape file: `542` polytope, `592` rounded, `611` a single triangle that patches a gap. All name their points and faces alike.

The engine measures the world for its navigation mesh before the map is there, and doesn't look again by itself.
`MarathonMap` sets the bounds with an empty grid and makes squares one by one near enemies only. Without enemies there is no navigation mesh,
which saves over a gigabyte. Far squares are dropped again.

## Quality levels

`MapQuality.cs`: `marathon_map_quality` 0 by itself, 1 performance, 2 low, 3 medium, 4 high. It holds from the next map on. By itself it takes performance
below 24 GB of memory or 7.5 GB of video memory, low below 40 or 9.5, medium below 60 or 14, else high.

- Lower levels show small pieces and plants less far, keep only coarse versions of far pieces and ground, solid ground nearer the player, fewer lamps, and a shorter shadow distance.
- All levels: map vertices are 32 bytes, without tangents (the shader works them out from the picture; at most 0.07 of 255 off). Unpacked blocks and
  pictures of the packages are let go once a map stands (`KeepBlocks`, `Images.Trim`).
- s&box doesn't let mounts call the garbage collector, so what loading leaves behind goes when .NET sees fit.

## What costs a frame

The engine keeps lists of all still objects and uses them again as long as none of them changes. If one does, it makes them anew, which slows
the next two or three frames down, the same for one object as for thousands. Measured on Dire Marsh:

| What | Costs |
| --- | --- |
| Adding an object of many copies, on or off, changing it, switching it, taking it out; 1 or 3,000 in one frame | two or three slow frames, 20 to 50 ms each |
| The same with an ordinary scene object | 10 to 20 ms in that frame. 17,000 of them take no more of every other frame than instances do, 47,000 take 3.5 ms more |
| An object without `Flags.IsStatic` | the lists are made once more when it has been still for 60 frames |
| Adding or deleting any object while the camera moves | up to 20 ms, in every frame in which it happens |
| Giving another model to an object that is there already and moves in every frame | nothing |
| The first use of a model the renderer has not read yet | 0.3 ms on worker threads and about as much on the one that draws, all in the frame of its first use: 0.1 to 0.2 s for several hundred |
| Making models, materials and pictures | nothing beyond the time the call takes |

The lists have an entry for every level of every mesh, and making them takes 2 to 3 µs for each. So:

- A block of a map is three meshes at most (`MapSurfaces.cs`, `marathon_map.shader`): all plain materials are rows of one table, and each point names its row by the length of its normal.
  Dire Marsh has 5,300 meshes that way instead of 14,000. Small pieces that stand near each other are one block (`Join`).
- The engine keeps the finer levels of a texture only while it sees it used, and doesn't see textures that are named in a table. So `MapSurfaces` names them itself (`Texture.MarkUsed`), as
  large as they are at their distance.
- Solid rock that lets light through is a kind of its own (`Through`), seen from both sides. It covers much of Perimeter, so it goes through the table too.
- All that is to change is written down first and done in one frame (`TurnAll`): old objects of many copies go, new ones take their place. `tools/measure/gaps.cs` checks that nothing is missing from the picture meanwhile.
- New models are first shown for four frames by specks right before the camera, two new ones a frame (`ModelWarmer`), so that the renderer has read them before the map uses them.
  The specks are always there and always move; only their models change.
- Better materials are put to use in the same frame as everything else (`Better`).
- Copies of a piece are shown 25 m early and only taken away once they are 50 m too far, as each object that is replaced makes the switch longer.
- Switching less often doesn't help: with 75 m between two switches each took twice as long. Showing all small pieces as single moving objects needs no switch
  for them, but costs 0.3 to 0.7 ms in every frame.
- All scenery is static (`Prepare`).
- For a material whose shader can't be run, the average colours of all its textures are needed. They are worked out on a worker thread (`MarathonMount.Prepare`); on the main one they took 30 ms.
- What is to be seen is worked out over several frames, 1.5 ms of each (`Switch`), as none of it shows before that.
- Finished models wait in `_arrivals` and go into the world when pieces are switched anyway (every 6 s at most, unless the camera was moved elsewhere, and after 10 s at the latest).
- All lights are made while the map loads and never taken out of the world: ones that go out are kept to be used again. Moving and colouring a light costs nothing; removing one does.
- What is taken out leaves its model and materials for another 5 s (`Retire`), as the graphics card may still be drawing them.
- New materials take turns on the main thread, a millisecond or two a frame, with their textures one by one (`MapModels.OnMain`).
- Sounds are rebuilt on worker threads and play when they are ready (`MarathonAudio.Fetch`). The engine unpacks them on the main thread, up to 15 ms each, so those of glass are loaded with the map.
- Above 12 m/s no finest levels are made. They follow once the player slows down.

`tools/measure/cost.cs` stands at chosen places and switches one thing off at a time. On an RTX 4060 Ti at 2738x922, on low, a spot full of grass on Perimeter
takes the graphics card 7.6 ms: plants 1.4, scenery up to 2, light of rooms 0.3; 2.9 are the empty scene.

`tools/profile.sh` records a flight with the engine's profiler, and `tools/slowframe.py` says what its slowest frames were spent on.

## Places to spawn

The game's own player spawns haven't been identified. The places in `MapCatalog.cs` are the mount's: `tools/spawns.cs` finds
level, open ground next to the game's own crates and containers, and on Sanctuary also the direction in which there is the most to see, as much of it is haze.

## Traps

- `Model.Builder.Create()` and `Material.Create()` only work on the main thread. Meshes can be made on any.
- Materials made in code are emptied when nothing managed holds them: `MarathonMount.Holding`, `MapMaterials`.
- An object must be switched off before anything else is done to it, its tags included (`Prepare`).
- Add-ons installed in the sandbox run in the test editor too and can take more of a frame than the map. Compare only runs in fresh editors.
- `MapInstance.UnloadMap()` alone makes the map load again. Clear `MapName` too.
- Numbers put into a scene's JSON by code can't be read back as another type. `MapSceneLoader` goes through text.

## Pictures in the map picker

They are the game's own, from its zone screen (`MapKind.Picture`, shown by `MapSceneLoader.Thumbnail`). Tag `80A84117`
lists six groups of them (class `80805335`, then `80805350`, which names the textures): Cryo Archive, Dire Marsh, Dire Marsh at night, Outpost,
Perimeter and Sanctuary, two or three places each. The groups have no names.

## Dire Marsh at night

A map of its own (`80B4B89D`) with the ground of Dire Marsh, but its own tables: some other pieces and 264 more lamps. Its sun has the same direction as by day,
and how dark it is can't be read from the files, so that is the mount's (`MapCatalog.cs`). Rain isn't drawn.

## The anomaly on Dire Marsh

Curtains of see-through material (`80B4CDD2`) before a wall (`80B4CDBB`, and `80B4CDB5` for its ragged end), in the pieces `80B4CDD7` and `80B4CDE1`.
Neither can be baked: the curtain takes the picture of what is behind it, and both move. `RiftSurface.cs` knows them by their pixel shaders and gives their numbers and
textures to shaders that do the same. How fast the layers drift comes from running a material's program at two times.

- **Curtain** (`80B4CDCE`, `marathon_rift.shader`): bends what is behind, tints it with two depths of an iridescent texture seen from two sides, adds mist and red streaks, and wears
  away at the top, where the vertex colours (`StaticMesh.Part.Colors`) fade.
- **Wall** (`80B4CDB6`, `80B4CDB1`, `marathon_rift_wall.shader`): almost black, with a faint green light of its own that glitters from point to point; the mount uses the glitter's average. It is brighter in the spots of a texture that
  lies some way behind the surface, and near the ground, whose height `RiftSurface.GroundHeights` reads from the tiles. `80B4CDB5` wears away
  towards the top by the same vertex colours, which the solid parts of a mesh have at `+0x0C` of their group of buffers.

Two things are the mount's own. `MapLook.Rift` makes the curtain's light stronger: the game's exposure adapts to a map, s&box's is fixed. And both are partly hidden by air in the
colours of the sky behind them (`RiftSurface.WallHaze` and `CurtainHaze`), as `Sandbox.Fog` alone doesn't cover them enough; without it they stand out as dark green slabs.

## Water

Rows of class `8080819C` are surfaces of water: 246 on the four large maps. Their data has the model at `+0x10` (vertices of 24 and 4 bytes) and its box at `+0x20` and `+0x30`.
Stage 8 of the model is the surface; 13, 14 and 19 are for other passes. `MapModels.Water` makes them and `marathon_water.shader` draws them.

- The game has a handful of water shaders, each with a table of constants of its own length. `MapModels.WaterColors` lists where each has its colour from above, its
  colour from the side and the height of its waves.
- The waves are texture `80A5A818`. The game fills in their size and speed as it runs, so those are the mount's own.
- The game also draws ripples from rain, scum, swirls and foam. The mount doesn't yet.

## Glass

Some placed entities have a model of nothing but glass (`PaneKind` in `MapGlass.cs`): 48 kinds and 1,307 panes. The groups of its parts are the pane's
condition: 2 whole, 1 cracked, 0 the shards left in the frame. A model with only group 0 is either broken already, if it has parts of stage 9, or can't be broken.
One of the entity's parts names the entities of the pieces that fly off. Three kinds with a frame (`80BB608C`, `80BB5E3C`, `80BB5F87`; 17 panes) number their groups otherwise and stay as they are.

The first hit cracks a pane and 60 points of damage shatter it; both are the mount's own, and so is how the pieces fall. Each client has its own panes and tells the others when one breaks.
Someone who joins later sees them whole. The first pane broken in a session can take one slow frame, as its sounds are unpacked then.

Water, panes and the see-through parts of pieces (`Piece.Clear`) are ordinary scene objects: of a `SceneModelInstances` the engine leaves out every mesh that is blended.

## Not there yet

See [status.md](status.md) for what is open and untested. Not built: doors, containers and other placed entities; the game's own cloud sheets, nebulae and rings;
decals, which are likely the rows of class `8080821E` (22 of them, some hundred materials each).
Large rocks are blurry close up, because a whole one gets a single small baked texture.
