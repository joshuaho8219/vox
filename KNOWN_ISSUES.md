# Known Issues and Limitations

## Phase 1 scope limits (planned work, not bugs)
- Block breaking/placing, hotbar and terrain persistence arrive in Phase 2. Only world metadata
  (player position, time) is saved today; terrain is regenerated from the seed.
- No caves, rivers or full biome roster yet (Phase 6). Deep underground chunks are stored as uniform
  stone, so ores currently appear only near the surface.
- No block light / sky light propagation yet (Phase 7); underground areas are lit like the surface
  (shadows partly compensate). No level-of-detail meshes for distant chunks yet.
- No audio (Phase 19). Key rebinding UI is not implemented (bindings live in `InputSetup.cs`).
- Only Survival exists as a game-mode label; survival stats arrive in Phase 5.

## Known issues
- **Memory:** each surface chunk stores a 64 KB `ushort` array (~210 KB per column on average).
  Render distance 32 can use several hundred MB of voxel data. Palette compression is planned with the
  Phase 2 region-file work.
- **Compatibility renderer:** water depth fade and shoreline foam are not available (no depth texture
  in that renderer), so water looks flatter. SSAO and volumetric fog are Forward+ only.
- **Shutdown crash on Mesa lavapipe (software Vulkan):** with the Forward+ and Mobile renderers the
  engine intermittently crashes (SIGSEGV/SIGABRT, in most runs in the latest measurements) *after* quitting, once the
  test report is written. The Compatibility (OpenGL) renderer exits cleanly 3/3 with identical game
  code, so this points at Vulkan driver teardown, but it is not proven. Ruled out so far: the cached UI theme (fixed an
  earlier `rc_owner` abort), un-disposed mesh/image wrappers, the FSR renderer detection and the quit
  sequence. No symbolised backtrace is available from the release engine binary. Not yet tested on hardware GPUs.
  `tools/run_tests.sh` takes the verdict from `report.json` rather than the exit code.
- Mesh results for chunks edited during meshing are discarded and rebuilt (by design); with Phase 2
  editing this may cause a one-frame delay before an edit appears.
- Very fast travel (e.g. future flight) can outrun generation; the player then freezes in place until
  terrain exists (intentional safety), which is visible as a brief stop.
- Greedy-meshed faces can show tiny sub-pixel sparkles at T-junctions on some GPUs; vertex-displaced
  water waves were removed for this reason.

## Performance measurement caveat
All engine measurements so far were taken in a cloud container **without a GPU** (Mesa llvmpipe
software rendering, 4 CPU cores), where rendering runs at ~7–8 FPS regardless of settings. GPU frame
rate targets in the design brief have not been validated on real hardware yet.
