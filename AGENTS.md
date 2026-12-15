# Notes for AI coding agents and contributors

## Ground rules
- Build a real, playable game. Never claim a feature works without running it.
- Keep `src/Voxel` free of Godot references. Anything testable without the engine goes there.
- Content is data: add blocks in `data/blocks.json`, textures in `data/textures.json`, items in
  `data/items.json`, recipes in `data/recipes.json`, smelting in `data/smelting.json`. Do not hardcode
  per-block behaviour in core systems; add a property to `BlockDefinition` instead.
- World generation must stay deterministic: use `Hashing`/`DeterministicRandom` seeded from the world
  seed and positions. Never use `System.Random`, `string.GetHashCode` or thread-dependent state.
- `VoxelWorldData` is mutated only on the main thread. Worker jobs receive column references.
- All runtime block changes go through `WorldEditor.SetBlock` (re-meshing, block updates, save
  tracking). Calling `VoxelWorldData.SetBlock` directly skips all of that.
- Saves reference blocks and items by **name**, never by numeric id.
- Never instantiate a node per block. Terrain = one pooled `MeshInstance3D` per chunk.
- Do not silently remove features; update CHANGELOG.md, ROADMAP.md and KNOWN_ISSUES.md per phase.

## Verify before committing
```bash
dotnet test tests/PrimalFrontier.Tests
```
```bash
dotnet build PrimalFrontier.csproj
```
```bash
tools/run_tests.sh /path/to/godot-mono
```
The last command runs the in-engine `--autotest` and `--menutest` harnesses (they work headless
under `xvfb-run` with Mesa lavapipe). Inspect the screenshots they write — visual regressions do not
fail the exit code.

## Gotchas found so far
- Controls under a `CanvasLayer` need `SetAnchorsAndOffsetsPreset(FullRect)`, not `SetAnchorsPreset`.
- Static references to Godot `RefCounted` objects (e.g. a cached `Theme`) crash the C# teardown;
  release them in `GameRoot._ExitTree`.
- Simplex noise is zero at lattice points: keep the per-octave offsets in `FractalNoise`.
- Vertex-displacing greedy-meshed surfaces opens cracks at T-junctions; use normal mapping instead.
- FSR scaling is Forward+-only; use `GameSettings.UpscaleMode`.
- Godot front faces are clockwise; `ChunkMesher.CrossSign` encodes the winding per axis.
- An edit at a chunk border changes neighbour meshes without changing their version: bump the
  neighbour's stamp (`ChunkStreamer.MarkDirty` does this), or the neighbour keeps a stale mesh.
- `ScriptedInput` one-frame flags are cleared in `PlayerController` `EndFrame`; anything reading them
  must process earlier (`BlockInteraction` uses `ProcessPriority = -10`).
- Test worlds live in folders starting with `_` and are hidden from the world list.
- Every block automatically has an item of the same name; never add a block's item to items.json.
- Slot clicks go through `SlotOps.Click` (`ClickFiltered` for restricted slots and `ClickTakeOnly` for
  outputs). Inventory UI code should not re-implement stack logic.
- Workstations are blocks with a `"station"` property; `BlockInteraction.StationUsed` opens them.
  Station logic (e.g. `FurnaceState.Tick`) lives in the core and is unit tested.
- `"placement": "facing"` creates `name`, `name[e]`, `name[s]`, `name[w]`. Use
  `BlockRegistry.OrientFacing` and keep the `front` texture on the north face of the base block.
  Icons use the south-facing variant (`BlockArt.ShownBlock`).
- Smelting recipes and fuels live in `data/smelting.json`; tags (`#logs`) work for inputs and fuels.
- Armour slots are saved as inventory indices 40–43 (`PlayerInventory.SetSaved`/`GetSaved`).
