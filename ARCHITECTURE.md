# Architecture

## Layers

```
┌──────────────────────────── src/Game (Godot, main thread) ─────────────────────────────┐
│ Core/       GameRoot (app state), GameSettings, WorldStorage, InputSetup, GameContent │
│ World/      WorldSession ─ ChunkStreamer ─ WorkerPool        ChunkRenderer (pooled)   │
│ Player/     PlayerController (voxel AABB physics), PlayerAvatar, IPlayerInput          │
│ Rendering/  BlockMaterials (texture array + materials), EnvironmentController (sky)   │
│ UI/         MainMenu, SettingsPanel, PauseMenu, Hud, DebugOverlay, LoadingScreen       │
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
└────────────────────────────────────────────────────────────────────────────────────────┘
```

`src/Voxel` never references Godot. It is compiled directly into the xUnit tests and the benchmark,
and is the code a dedicated server (Phase 18) will share. Simulation (data, physics) is separated
from rendering (meshes, materials) and from presentation (UI).

## World data

- Block = `ushort` id. Ids are assigned from `blocks.json` order at load; air is always 0. Saves
  (Phase 2) will store a name palette per region so reordering content never corrupts worlds.
- `ChunkData`: 32³ blocks, index `x | z<<5 | y<<10`. Uniform chunks (all air / all stone) keep only a
  single id. `Version` increments on edits.
- `ChunkColumn`: 16 chunks (512 blocks) + heightmap + biome map. Columns are the unit of generation,
  loading and unloading.
- `VoxelWorldData`: dictionary of loaded columns; owned and mutated by the main thread only.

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
  Edits (Phase 2) call `MarkDirty`, which rebuilds only the touched chunk and border neighbours.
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

- `data/blocks.json`, `data/textures.json`: content (data-driven, moddable).
- `user://settings.json`: player settings. `user://worlds/<folder>/world.json`: world metadata.
- `user://mods/textures/*.png`: texture overrides.

## Multiplayer readiness

The simulation core is engine-independent and deterministic, world mutation is centralised on one
thread, and input reaches the player through `IPlayerInput` — the seams needed for a
server-authoritative model (Phase 18) where the server owns `VoxelWorldData` and clients send inputs.
