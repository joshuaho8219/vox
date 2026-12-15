# Changelog

## [0.1.0] — Phase 1: voxel engine, terrain, player movement

### Added
- Godot 4.3 .NET project (`PrimalFrontier.csproj`), solution, entry scene and in-code input map.
- Engine-independent voxel core (`src/Voxel`):
  - Data-driven block registry (`data/blocks.json`) with hardness, durability, harvest tool/tier,
    light emission, flammability, gravity, collision, material, conductivity and drops.
  - 32×32×32 chunks in 16-chunk (512-block) columns; uniform chunks store no array.
  - Seeded simplex/fBm noise with per-octave offsets and deterministic hashing; text seeds hashed with FNV-1a.
  - Terrain from continentalness, erosion, ridged peaks, hills and domain warping; temperature and
    humidity choose surface types (ocean, beach, grassland, temperate/birch/boreal forest, desert,
    mountains, snowy peaks). Sea level 96, bedrock floor, coal and copper veins near the surface.
  - Procedural oak (with branches and roots), birch and pine trees that cross column borders
    deterministically; tall grass, ferns, two original flowers and dry shrubs.
  - Greedy mesher with hidden-face culling, chunk-border culling, per-vertex ambient occlusion
    (merges only AO-compatible faces, anisotropy-corrected), separate opaque/leaf/plant/water surfaces.
  - Swept AABB voxel collision (unloaded terrain is solid) and Amanatides–Woo voxel raycasts.
  - Procedural 32×32 pixel-art texture generator (19 styles) driven by `data/textures.json`.
- Godot layer (`src/Game`):
  - Multithreaded asynchronous column generation and chunk meshing on dedicated worker threads,
    nearest-first priority biased toward the travel direction, per-frame mesh upload budget,
    unload hysteresis, pooled `MeshInstance3D`s, stale-mesh detection via chunk versions.
  - Texture-array terrain shaders (nearest-mip anisotropic, per-block variation, baked AO), wind-animated
    foliage, depth-faded water with shoreline foam and normal-mapped waves.
  - Custom sky shader (gradient, sunset glow, sun disc, moon with phases, stars, clouds); 40-minute
    day/night cycle with sun/moon lights, ambient and depth-fog colours following the sky.
  - First/third-person controller: acceleration, sprint, crouch with edge guard, coyote time, jump
    buffering, swimming, view bobbing, sprint FOV kick, animated low-poly avatar.
  - Title screen, world list (play/delete), world creation with seed input, pause menu, settings
    (Low/Medium/High/Ultra presets + individual options, applied live and saved), loading screen,
    HUD (crosshair, underwater tint, FPS, messages), F3 debug overlay.
  - World metadata saving (player position/orientation, time of day, play time) in `user://worlds/`.
  - `--autotest` and `--menutest` in-engine acceptance tests, xUnit test suite, CPU benchmark.
