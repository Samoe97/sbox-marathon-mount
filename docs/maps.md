# Maps

Five maps: Perimeter, Dire Marsh, Outpost, Cryo Archive and Sanctuary. s&box's map picker lists them as scenes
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
  as the renderer takes new buffers each time; after a jump of 60 m or more it doesn't wait. Some pieces lack parts without their finest level.
- **Ground** (`80808567`, `MapModels.Ground`): tiles with up to four tiling layers. A blend map per tile group says which
  layer shows; all of them share one atlas. `GroundBake` learns the layers of a material by running its shader with test
  colours, and `marathon_ground.shader` draws them. Cliffs use a second projection from the side.
- **Materials** are baked as for props (see [materials.md](materials.md)). Bakes are stored, so only the first visit to
  a map is slow: it gets quick 64-pixel materials first, which are replaced by proper ones in the background. Pictures with
  lettering or stripes get 512 pixels instead of 256.

## Sun, sky and air

- **Sun** (`MapLayout.SunOf`): data class `80808346` holds the time the map is played at (`0x18`, a share of the day) and a tag
  (`80808349`) that names four paths of directions over the day. The first is taken for the sun's, because it fits the light in the
  game's pictures: 11 degrees up on Dire Marsh, 37 on Perimeter.
- **Colours are ours** (`MapLook` in `MapCatalog.cs`): sun, shade, distance fog and haze are matched by eye to official pictures. The
  game's atmosphere materials are the same on every map and hold no colours; the running game fills them in.
  For Sanctuary and Cryo there was little to go by.
- Outpost is played at night: a dim blue sun as the moon. Windows Central and the Fandom wiki describe it as dark.
- **Grading** (`MapSceneLoader`, object "Grade"): a global volume with ACES tone mapping, more saturation (`MapLook.Vivid`) and bloom
  (`MapLook.Glow`). It takes the place of the player's own tone mapping. Exposure is fixed, or the night on Outpost would be brightened away,
  so brightness is set by the lights alone. More contrast, or saturation above about 1.2, turns the dark parts black.
- **Motes** (`MapMotes.cs`): specks adrift round the viewer, in the colour of the haze. Ours, after the game's pictures.
- **What was aimed for:** Perimeter cool blue haze over dark ground and bright paint; Dire Marsh milky grey-green air; Outpost deep blue night
  with yellow and white standing out. Sanctuary and Cryo were only made as bright as before under the new tone mapping.
- The sky is s&box's own atmosphere, lit by the sun's colour. A brighter sun makes a brighter sky.
- **Not drawn**: the game's sky models, listed in `8080837C` (data class `80808378`; count at `0x08`, entries of `0x90` bytes from `0x80`: matrix,
  bounds, model at `+0x60`, order at `+0x64`): a cloud dome 18 km wide, something 110 km wide and many cloud cards. They are
  transparent stages (8 and 10) and rely on colours of the running game.
- `tools/look.cs` tries colours on an open map without a restart. `tools/measure/` has `things`, `sky`, `skymodels` and `atmos`, which list the data.

## Lamps

Data class `80808335` names a set of class `8080854B`: lamps at `0x30` (stride `0x130`) and places at `0x40` (stride
`0x20`: rotation, position, scale). In a lamp, the box it lights is on the diagonal at `0x90`, `0xA4` and `0xB8` and its
first material is at `0xF4`. That material's constants hold the rest (`MapLamps.cs`):

- **Colour**, already multiplied by its strength: a register after 45 whose fourth number is its own brightness
  (0.3, 0.59, 0.11). A flickering lamp makes its colour in the material's small program instead, so there it is read from
  the program's constants.
- **Cone**: register 51 (or near it) starts with a scale and an offset that add up to 1. `-offset / scale` is the cosine
  of the outer angle. The light points along the lamp's Y axis.

The strengths differ five hundredfold, for a camera whose exposure adapts. s&box's doesn't, so `MarathonMap` squeezes
them (`LampStrength`, power 0.6). That squeeze is ours, not the game's. The lamps nearest the camera are lit (120, fewer on
lower quality), without shadows.

## Collision

A tag of class `8080A66C` lists Havok shapes at `0x48` and a file of places at `0x58`; ground shapes are listed at
`0x18`. `HavokShape.cs` reads both (Havok tagfiles: compressed mesh trees and convex shapes). The low 18 bits at
`+0x58` of a place are its layer: `0x107FF` is detailed, `0x107C0` is a simpler version for movement. The simple one does
not cover everything, so the detailed one is used.

A large map has some 37 million collision triangles. One body took 19 s and 2 GB, so only the ground is always there. The
rest is made in 12 m squares within 110 m (70 m on Cryo Archive) of players, enemies and the camera, in chunks of up to 4,000 triangles for at most
4 ms a frame, and dropped at half as far again. Squares around the places to spawn are always kept.

The engine measures the world for its navigation mesh before the map is there, and doesn't look again by itself.
`MarathonMap.Navigate` sets the bounds, builds the ground once, and asks for each square within 60 m of players and enemies.

## What costs a frame

The engine keeps a list of all it draws and uses it again as long as no object is added, removed or switched. If one is, it makes
the whole list anew: 50 to 80 ms on a large map, the same for one object as for a thousand. So:

- Finished models wait in `_arrivals` and go into the world together, when pieces are switched anyway (every 6 s at most, unless the camera was moved elsewhere).
- Lamps are never taken out of the world: ones that go out are kept to be used again. Moving and colouring a light costs nothing; removing one does.
- What is taken out leaves its model and materials for another 5 s (`Retire`), as the graphics card may still be drawing them.
- New materials take turns on the main thread, a millisecond or two a frame (`MapModels.Make`).
- Above 12 m/s no finest levels are made. They follow once the player slows down.

`tools/profile.sh` records a flight with the engine's profiler, and `tools/slowframe.py` says what its slowest frames were spent on.

## Places to spawn

The game's own player spawns haven't been identified. The places in `MapCatalog.cs` are ours: `tools/spawns.cs` finds
level, open ground next to the game's own crates and containers.

## Traps

- `Model.Builder.Create()` and `Material.Create()` only work on the main thread. Meshes can be made on any.
- Materials made in code are emptied when nothing managed holds them: `MarathonMount.Holding`, `MapMaterials`.
- Switching `RenderingEnabled` on any piece makes the engine go over everything that is on: 70 to 100 ms on a large map, for one
  piece or a hundred. Changing lights every frame costs too.
- `MapInstance.UnloadMap()` alone makes the map load again. Clear `MapName` too.
- Numbers put into a scene's JSON by code can't be read back as another type. `MapSceneLoader` goes through text.

## Not there yet

See [status.md](status.md) for what is open and untested. Not built: doors, containers and other placed entities; the game's own sky models.
Large rocks are blurry close up, because a whole one gets a single small baked texture.
