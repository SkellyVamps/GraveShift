# Editing the Hike map (and any other station map)

This guide covers how to open a station map in the in-game map editor, change it, save it and
put the result back into the repository. It was written for the Hike bridge, where the
NT Representative and Blueshield lockers currently stand in an awkward spot, but the steps are
the same for every map.

The steps below are the standard Space Station 14 mapping workflow. They were not run in the
cloud session that wrote this guide (it has no display), so check each command's console
output as you go.

## What is wrong on Hike right now

Hike is an official map with no office for Goob's NT Representative or Blueshield. The current
placements were made by editing the map file by hand:

| Entity | Prototype | Tile (x, y) | Note |
|---|---|---|---|
| NT Representative spawn | `SpawnPointNanotrasenRepresentative` | 30.5, 22.5 | Bridge floor, fine |
| Blueshield spawn | `SpawnPointBlueshieldOfficer` | 30.5, 23.5 | Bridge floor, fine |
| NT Representative locker | `LockerNanorepFilled` | 27.5, 22.5 | In the plated aisle, in front of the crew monitoring server |
| Blueshield locker | `LockerBlueshieldOfficerFilled` | 27.5, 23.5 | In the plated aisle, in front of the camera router |
| Brigmedic spawn | `SpawnPointBrigmedic` | 6.5, -9.5 | Security office, fine |
| Brigmedic locker | `LockerBrigmedicFilled` | 4.5, -9.5 | Against the west wall, fine |

The bridge has no free wall tile, so the two bridge lockers block direct access to the crew
monitoring server at (26, 22) and the camera router at (26, 23). The proper fix is to give
those two jobs wall space or a small office.

## 1. Build and start a local server and client

From the repository root:

```bash
python RUN_THIS.py
```

```bash
dotnet build --configuration Release
```

```bash
./runserver.sh
```

```bash
./runclient.sh
```

On Windows use `runserver.bat` and `runclient.bat`. In the client choose "Direct Connect" and
connect to `localhost`. A local server gives you host (full admin) rights.

## 2. Open the map in the editor

Open the console with the `~` key and run:

```
mapping 10 /Maps/hike.yml
```

- `10` is a map id. Any unused number above 1 works; the command refuses an id already in use.
- The map loads **uninitialized and paused**. This matters: spawners have not fired, lockers
  have not been filled and nothing is running. Keep it that way. Never save a map that has been
  initialized (after `mapinit`, or a map taken from a running round), because the saved file
  would then contain the spawned mobs, filled lockers and running machinery.
- The command moves you to the map as an admin ghost. If mapping tools do not appear, run
  `mappingclientsidesetup`.

## 3. Find the place to edit

- `tp 30 22` teleports you to grid coordinates (here, the Hike bridge).
- `showpos` (or the debug overlay, F3) shows your current coordinates so you can match the
  table above.
- `showmarkers` makes spawn points and other marker entities visible. Turn it on before you
  move spawn points.
- `showsubfloor` shows pipes and cables under the floor, so you do not cut them when you
  change tiles.

## 4. Make the change

- **Place entities:** F5 opens the entity spawn panel. Search by prototype id (for example
  `LockerNanorepFilled`), pick a placement mode (`SnapgridCenter` for anything that sits on a
  tile) and click the tile. Scroll or middle-click rotates before placing.
- **Place tiles and walls:** F6 opens the tile panel. Walls, windows and airlocks are entities
  (F5), floors are tiles (F6).
- **Delete:** right-click an entity and choose Delete, or use the eraser mode in the entity
  spawn panel.
- **Move:** delete and place again, or right-click, "View Variables", and edit the transform.
- **Check an entity:** right-click it; the prototype id is in the examine/verb menu, which is
  how you find what currently occupies a tile.

Suggestions for the Hike bridge, from easiest to most work:

1. Move the two lockers to any spot you prefer and delete the old ones.
2. Free a wall tile by moving a piece of bridge furniture, then put the lockers there.
3. Build a small NT Representative / Blueshield office off the bridge: floor tiles, walls, an
   airlock with the right access (copy the access of the same airlock on Bagel or Box), power
   (an APC and cable), air (a vent and a scrubber on the existing pipe nets), a light, the two
   lockers and the two spawn points. Then move `SpawnPointNanotrasenRepresentative` and
   `SpawnPointBlueshieldOfficer` into it.

Rules that the automated map tests check, so keep to them:

- Exactly the job spawn points the map prototype lists must exist; do not delete one without
  removing the job from `Resources/Prototypes/Maps/hike.yml`.
- Do not place entities that the map tests forbid on station maps (debug items, admin-only
  items). If the test names an entity, remove it.
- New rooms need power and atmosphere, or the room will be dark and airless in play.
- Do not leave anything on the map that only exists after a round starts.

## 5. Save

In the console, with the same map id you used to load:

```
savemap 10 /Maps/hike.yml
```

The file is written to the game's **user data folder**, not into the repository:

- Windows: `%APPDATA%\Space Station 14\data\Maps\hike.yml`
- Linux: `~/.local/share/Space Station 14/data/Maps/hike.yml`
- macOS: `~/Library/Application Support/Space Station 14/data/Maps/hike.yml`

Copy that file over `Resources/Maps/hike.yml` in the repository.

## 6. Check before committing

- Look at the diff. It should contain only your change: the entities you added, removed or
  moved, and possibly a changed entity count in the header. A diff of many thousands of lines
  usually means the map was initialized before saving; discard it and redo the edit on a
  freshly loaded copy.
- Keep the licence header comment at the top of the map file if the saved copy dropped it.
- Run the map tests:

```bash
dotnet test Content.IntegrationTests --configuration Release -- NUnit.Where="test =~ PostMapInitTest"
```

- Start a real round on the map to see the result in play. In the server console:

```
forcemap Hike
```

```
restartroundnow
```

  Join as NT Representative and as Blueshield and confirm you spawn where intended and can
  open your locker.

## Where things are

| What | File |
|---|---|
| Hike map | `Resources/Maps/hike.yml` |
| Hike job list and slot counts | `Resources/Prototypes/Maps/hike.yml` |
| Map rotation pools | `Resources/Prototypes/_Goobstation/Maps/Pools/default.yml`, `Resources/Prototypes/Maps/Pools/default.yml` |
| Renamed or removed entity ids (applied when old maps load) | `Resources/migration.yml` |
| Map tests | `Content.IntegrationTests/Tests/PostMapInitTest.cs` |

The same Goob-only jobs are also missing on Sushi, Tram2, Exo and Snowball. To add them there,
add the job to that map's prototype file with `[0, 1]` and place its spawn point and locker
with the steps above.
