# Known Issues and Limitations

## Scope limits (planned work, not bugs)
- Torches stand only on the floor (no wall torches yet). Their light comes from at most 16 pooled
  point lights near the player, not from light propagation (Phase 7). Distant torches show no light,
  and caves are still lit like the surface.
- Furnaces only tick in loaded game time. A furnace keeps working while the world is open, even far
  away, but does not catch up on time spent with the world closed.
- Armour has no visuals on the player avatar, and defense has no effect until damage exists (Phase 5).
- There is no off-hand slot yet (moved to Phase 9 with combat).
- Flint only comes from gravel (10%) and plant fiber from tall grass (50%); gravel is mostly found on
  ocean floors, steep slopes and lake shores, so the first pickaxe can take some searching.
- Dropped items in unloaded areas are frozen and saved in world.json (not in region files); at most
  400 exist at once (the oldest despawn first).
- Water is a simple bounded infill rule, not a fluid simulation: it fills dug cells at or below sea
  level next to water and falls straight down, but never spreads sideways above sea level, never
  recedes and cannot be targeted or removed. A proper flowing-water model is planned with Phase 7.
- A falling block that lands in a non-replaceable cell is lost instead of dropping as an item.
- At very low frame rates the item magnet homes items straight in and can pull them through a thin wall.
- The held item can clip into walls when standing right against them (no separate view-model pass).
- No caves, rivers or full biome roster yet (Phase 6). Deep underground chunks are stored as uniform
  stone, so ores currently appear only near the surface.
- No block light / sky light propagation yet (Phase 7); underground areas are lit like the surface
  (shadows partly compensate). No level-of-detail meshes for distant chunks yet.
- No audio (Phase 19). Key rebinding UI is not implemented (bindings live in `InputSetup.cs`).
- Survival has no health/hunger yet (Phase 5); falling is harmless.

## Known issues
- **Memory:** each surface chunk stores a 64 KB `ushort` array (~210 KB per column on average).
  Render distance 32 can use several hundred MB of voxel data. In-memory palette compression was moved
  to Phase 6 (the save format is already compact: ~3.6 KB per edited column).
- Worker threads read column data while the main thread edits it. A mesh built during an edit can mix
  old and new blocks for one frame; the version/stamp check rebuilds it immediately.
- Saving encodes edited columns on the main thread (~1 ms per edited column in the benchmark); saving a
  very large number of edited columns at once can cause a short hitch.
- **Compatibility renderer:** water depth fade and shoreline foam are not available (no depth texture
  in that renderer), so water looks flatter. SSAO and volumetric fog are Forward+ only.
- **Shutdown crash on Mesa lavapipe (software Vulkan):** with the Forward+ and Mobile renderers the
  engine intermittently crashes (SIGSEGV/SIGABRT, in most runs in the latest measurements) *after* quitting, once the
  test report is written. The Compatibility (OpenGL) renderer exits cleanly 3/3 with identical game
  code, so this points at Vulkan driver teardown, but it is not proven. Ruled out so far: the cached UI theme (fixed an
  earlier `rc_owner` abort), un-disposed mesh/image wrappers, the FSR renderer detection and the quit
  sequence. No symbolised backtrace is available from the release engine binary. Not yet tested on hardware GPUs.
  `tools/run_tests.sh` takes the verdict from `report.json` rather than the exit code.
- Edits appear after the urgent re-mesh returns from a worker (typically the next frame; at ~7 FPS in
  the software-rendering test container this is visible).
- Very fast travel (Creative flight with sprint, 21.6 m/s) can outrun generation; the player then
  freezes in place until terrain exists (intentional safety), which is visible as a brief stop.
- The block outline is drawn with 1-pixel lines (Godot has no line width); it can be faint at high resolutions.
- Greedy-meshed faces can show tiny sub-pixel sparkles at T-junctions on some GPUs; vertex-displaced
  water waves were removed for this reason.

## Performance measurement caveat
All engine measurements so far were taken in a cloud container **without a GPU** (Mesa llvmpipe
software rendering, 4 CPU cores), where rendering runs at ~7–8 FPS regardless of settings. GPU frame
rate targets in the design brief have not been validated on real hardware yet.
