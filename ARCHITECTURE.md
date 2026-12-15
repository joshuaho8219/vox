# Architecture

## Layers

```
┌──────────────────────────── src/Game (Godot, main thread) ─────────────────────────────┐
│ Core/       GameRoot (app state), GameSettings, WorldStorage, InputSetup, GameContent │
│ World/      WorldSession ─ ChunkStreamer ─ WorkerPool        ChunkRenderer (pooled)   │
│             WorldEditor (all runtime edits, block updates, falling blocks)            │
│             ItemEntityManager (dropped items: visuals, pickup, merge, despawn)        │
│ Interaction/ BlockInteraction (target/break/place/pick), SelectionVisuals              │
│ Player/     PlayerController (voxel AABB physics, flight), PlayerAvatar, HeldItem      │
│ Rendering/  BlockMaterials (texture array + materials), BlockArt (icons, block meshes),│
│             EnvironmentController (sky)                                               │
│ UI/         MainMenu, SettingsPanel, PauseMenu, Hud, HotbarUi, InventoryScreen,        │
│             ItemSlotPainter, DebugOverlay, LoadingScreen                              │
│ Testing/    AutoTest, MenuTest                                                         │
└───────────────────────────────────────┬───────────────────────────────────────────────┘
                                        │ plain C# types only
┌──────────────────────────── src/Voxel (engine independent) ────────────────────────────┐
│ Blocks/     BlockDefinition, BlockRegistry  ← data/blocks.json                         │
│ Noise/      Hashing, DeterministicRandom, SimplexNoise, FractalNoise                    │
│ Generation/ TerrainShaper (climate + shape), WorldGenerator (fill, ores, plants, trees)│
│ World/      ChunkData, ChunkColumn, VoxelWorldData, IBlockAccess                       │
│ Meshing/    ChunkMesher (greedy + AO), MeshBuffers                                     │
│ Physics/    VoxelPhysics (swept AABB), VoxelRaycast (DDA)                              │
│ Textures/   TextureGenerator  ← data/textures.json                                     │
│ Storage/    ColumnSerializer (name palette + RLE + Deflate), RegionStore (32×32 files) │
│ Items/      ItemRegistry ← data/items.json, ItemStack + SlotOps, RecipeRegistry +      │
│             CraftingGrid ← data/recipes.json, HarvestRules, InventoryPersistence,      │
│             SmeltingRegistry + FurnaceState ← data/smelting.json, RecipeBook           │
│ Gameplay/   PlayerInventory (40 slots + 4 armour), ItemEntityPhysics, BlockUpdateQueue │
│ Textures/   ItemIconGenerator (procedural item icons)                                 │
└────────────────────────────────────────────────────────────────────────────────────────┘
```

`src/Voxel` never references Godot. It is compiled directly into the xUnit tests and the benchmark,
and is the code a dedicated server (Phase 18) will share. Simulation (data, physics) is separated
from rendering (meshes, materials) and from presentation (UI).

## World data

- Block = `ushort` id. Ids are assigned from `blocks.json` order at load; air is always 0. Blocks with
  `"placement": "axis"` get generated `name[x]` / `name[z]` variants (rotated textures) that drop and
  are picked as the base item (`ItemBlock`). Blocks with `"placement": "facing"` get `name[e]`,
  `name[s]` and `name[w]` (horizontal faces rotated; the `front` texture is the north face of the
  base block). `BlockRegistry.OrientFacing(block, 0..3)` picks a variant. Saves store block names, never ids.
- `ChunkData`: 32³ blocks, index `x | z<<5 | y<<10`. Uniform chunks (all air / all stone) keep only a
  single id. `Version` increments on edits.
- `ChunkColumn`: 16 chunks (512 blocks) + heightmap + biome map. Columns are the unit of generation,
  loading and unloading.
- `VoxelWorldData`: dictionary of loaded columns; owned and mutated by the main thread only.
  `SetBlock` keeps the height map and top chunk current and counts edits per column
  (`Edits` / `SavedEdits` decide what must be saved).

## Editing and block updates

```
BlockInteraction (raycast, break/place) ─► WorldEditor.SetBlock ─► VoxelWorldData.SetBlock
                                                   ├─► ChunkStreamer.MarkDirty (urgent re-mesh)
                                                   └─► BlockUpdateQueue.ScheduleAround
WorldEditor._Process ─► BlockUpdateQueue.Process (≤ 384 per frame) ─► gravity / support / water
                     └─► falling-block entities (mesh from BlockArt) ─► land via SetBlock
```

`MarkDirty` marks every chunk whose padded 34³ meshing volume contains the edited block (up to 8 at a
corner). Neighbour chunks get a *stamp* bump because their own version does not change; a chunk is
current when both its version and stamp match the last uploaded mesh. Dirty chunks go to an urgent
worker queue that runs before queued streaming jobs.

## Items

- Item ids are assigned at load: 0 = nothing, then one item per placeable non-variant block (same
  name as the block; `ItemOfBlock` maps variants such as `oak_log[x]` to `oak_log`), then
  `data/items.json`. Saves store item names.
- `ItemStack` = item id + count + damage (tool wear). Worn stacks never merge.
- `SlotOps.Click` implements every slot click; the inventory screen, crafting grid (and later chests)
  share it, and it is unit tested without the engine.
- `HarvestRules.Evaluate(block, heldItem)` gives break time and whether anything drops; the
  interaction layer applies it, spawns drops through `ItemEntityManager` and wears the tool.
- Dropped items use `ItemEntityPhysics` (core) for motion; the manager adds visuals, magnet pickup,
  merging and despawn, and freezes entities whose column is not loaded.

## Stations, smelting and equipment

```
BlockInteraction (right click, not crouching) ─► StationUsed(block, pos) ─► WorldSession.OpenStation
   "workbench" ─► InventoryScreen(Mode.Workbench): 3×3 CraftingGrid + RecipeBook panel
   "furnace"   ─► FurnaceManager.GetOrCreate(pos) ─► InventoryScreen(Mode.Furnace, FurnaceState)
FurnaceManager._Process ─► FurnaceState.Tick(dt) for every furnace (0.25 s fixed steps)
                        └─► pooled fire quads + OmniLights on the nearest 12 burning furnaces
LightEmitters ─► scans chunks around the player for lightEmission blocks ─► ≤ 16 pooled OmniLights
```

- `FurnaceState` (core): three slots (input, fuel, output), burn time and progress. Fuel is consumed
  only when the input can be smelted into the output. It is unit tested without the engine.
- `RecipeBook` (core) lists the recipes that fit a grid size, checks ingredients and fills a grid
  from the inventory. It returns any old grid contents first and never uses damaged items.
- `PlayerInventory` armour slots accept only items whose `armor.slot` matches. `TotalDefense` sums them.
- Breaking a furnace removes its state and spills the contents through `ItemEntityManager`.

## Persistence

`user://worlds/<folder>/world.json` holds:
- metadata;
- the player;
- 44 inventory slots, saved by item name (indices 40–43 are armour);
- dropped items;
- since format 4, `Furnaces` (position, slots, burn time and progress, for furnaces that are
  non-empty or burning).

Region files are stored alongside it in `regions/r.RX.RZ.pfr`.
A region holds up to 32×32 columns; only columns the player edited are stored — everything else is
regenerated from the seed. A column blob is `PFC1` + block-name palette + height/biome maps +
per-chunk uniform id or run-length runs, Deflate-compressed. Region files are rewritten atomically
(temp file + rename) from an in-memory cache. Generation jobs ask the store first, so saved columns
load on worker threads. Columns are encoded when unloaded and on save (autosave every 60 s,
Save & Quit, window close); unknown block names load as air and corrupt regions regenerate with a warning.

## Generation (deterministic)

Every decision is a pure function of `(seed, world position)`: noise layers are seeded from the world
seed, per-octave offsets avoid lattice artefacts, and features use positional hashes rather than a
shared RNG. Trees are placed on a jittered 5-block grid; each column evaluates every tree whose canopy
could reach it, in a fixed order, so overlapping trees produce identical blocks in every column.
Unit tests verify same-seed equality, order/thread independence and border consistency; the in-engine
autotest re-generates the spawn column and compares it with streamed data.

## Streaming pipeline

```
player moves ─► ChunkStreamer.Update (main thread, every frame)
   1 drain generated columns  → VoxelWorldData + ColumnState
   2 dispatch generation      → WorkerPool  (bounded in-flight, priority order)
   3 dispatch meshing         → WorkerPool  (only when the 3×3 neighbourhood exists)
   4 upload mesh results      → ChunkRenderer (≤ 4 ms per frame)
   5 unload far columns       (render distance + 3, hysteresis)
```

- Priority list: all offsets within radius sorted by distance, biased toward the travel direction.
  Only a bounded number of jobs is queued, so re-prioritisation is instant when the player turns.
- Meshing reads a padded 34³ copy built from the 3×3 column neighbourhood, so faces and AO are correct
  across chunk borders. Results carry the chunk version; stale results are discarded and rebuilt.
  Edits call `MarkDirty` (see *Editing*); stale results are still shown and immediately rebuilt.
- Workers convert mesh buffers into engine arrays; the main thread only creates the `ArrayMesh`.
- Generation radius = render distance + 1 (neighbour data for meshing); simulation/collision needs
  only loaded data, rendering needs meshes — the two distances are independent.

## Rendering

- One `MeshInstance3D` per non-empty chunk (pooled), up to four surfaces: opaque, leaves (alpha
  test), plants (alpha test, double-sided, wind), water (transparent). Godot performs frustum culling.
- All block textures live in one `Texture2DArray`; vertices carry the layer index in `UV2.x` and baked
  AO in `UV2.y`. UVs are in block units and wrapped with `fract` + `textureGrad`, which lets greedy
  quads tile textures without seams.
- Sky, sun, moon, ambient light and depth fog are driven by `EnvironmentController`. Ambient light is
  a colour (not sky radiance) so the animated sky never forces radiance re-baking.

## Player physics

`VoxelPhysics.Move` sweeps the AABB one axis at a time (Y, X, Z) in sub-steps ≤ 0.45 m and clips
against solid blocks; unloaded columns count as solid. The controller additionally freezes itself
until the 5×5-block area around it is loaded. No physics-engine bodies or collision meshes are used
for terrain, so there is nothing to rebuild when chunks change.

## Threading rules

- Main thread: scene tree, `VoxelWorldData` mutation, scheduling, uploads.
- Workers: `WorldGenerator.GenerateColumn`, `ChunkMesher` (one instance per thread via `ThreadLocal`).
- Generated columns become read-only once handed to the main thread; edits happen on the main thread
  and are reconciled through chunk versions.

## Configuration and content

- `data/blocks.json`, `data/textures.json`, `data/items.json`, `data/recipes.json`: content (data-driven, moddable).
- `user://settings.json`: player settings. `user://worlds/<folder>/`: world.json + regions/.
- `user://mods/textures/*.png`: texture overrides.

## Multiplayer readiness

The simulation core is engine-independent and deterministic, world mutation is centralised on one
thread, and input reaches the player through `IPlayerInput` — the seams needed for a
server-authoritative model (Phase 18) where the server owns `VoxelWorldData` and clients send inputs.
