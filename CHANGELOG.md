# Changelog

## [0.4.0] — Phase 4: crafting stations, smelting, equipment, torches

### Added
- **Workbench** (4 planks): right click opens a 3×3 crafting grid. Crouch + right click still places
  blocks against it.
- **Recipe book** on the inventory, workbench and furnace screens. It lists every recipe that fits
  the current grid, with a "Craftable only" filter and a mouse-wheel scroll. Click a recipe to fill the
  grid from your inventory; shift-click fills as many layers as you can afford. Damaged tools are
  never used as ingredients.
- **Stone furnace** (8 cobblestone): it faces the player when placed and keeps burning while closed.
  It has input, fuel and output slots, a flame gauge, a progress arrow, a status line and a lit front
  with flickering light.
  - Recipes and fuels are data in `data/smelting.json`:
    - copper ore → copper ingot, cobblestone → stone and any log → charcoal, 10 s each;
    - fuels: coal and charcoal 80 s, logs, planks and workbench 15 s, stick 5 s, plant fiber 2 s.
  - Fuel only lights when something can be smelted, and progress cools down when the fire goes out.
  - Breaking a furnace drops its contents.
  - Shift-click sends ores and logs to the input and fuel to the fuel slot.
- **Stone tools** (tier 1, 128 uses, speed 3.0) and **copper tools** (tier 2, 192 uses, speed 4.0),
  both crafted at the workbench. Charcoal can stand in for coal (`#coals` tag).
- **Equipment**: four armour slots (head, body, legs, feet) beside the inventory. Shift-click armour
  to wear it (or shift-click an armour slot to take it off); the panel shows total defense.
  - Woven fiber armour (40 uses, defense 1/2/1.5/1) and copper armour (160 uses, defense 2/5/4/2).
  - Defense is stored now and starts reducing damage in Phase 5.
- **Torches** (coal or charcoal + stick → 4): cross-shaped, non-solid and instantly breakable, with a
  flickering light of radius ~8 m. Up to 16 pooled lights are given to the nearest emitters.
- Blocks with `"placement": "facing"` get four rotated variants with a `front` texture; blocks with
  `"station"` open a station screen.
- New procedural textures and icons: workbench, furnace front/top, torch, ingot, helmet, chestplate,
  leggings, boots.
- Tests:
  - 19 new unit tests: 3×3 matching, mirrored stone axe, smelting timing and fuel use, fuel tags,
    armour rules and persistence, and recipe-book filling.
  - 17 new autotest checks drive the whole loop in the engine: book → workbench → place → furnace
    faces the player → load → smelt → save → collect ingot → torches → light → break and spill.
  - The menu test checks that furnace contents and worn armour survive a save and reopen.

### Changed
- Copper ore needs a tier 1 pickaxe (it was tier 2), so it can be mined with flint or stone before
  copper tools exist.
- World format 4 stores furnaces and armour (inventory slots 40–43). Older worlds load unchanged.
- The F3 overlay shows defense, furnaces (burning, items smelted) and light emitters.

## [0.3.1] — Feedback fixes

### Changed
- Block-breaking cracks now start as a small star in the middle of the face and spread outward,
  reaching the edges only at the last stage (cracks radiate instead of being drawn one at a time).
- Controls: **Left Ctrl toggles sprint** (tap on/off) and **holding Left Shift crouches**; while
  flying, Shift descends and the sprint toggle flies faster. Ctrl+Q (drop stack) does not toggle sprint.

### Fixed
- Tree tops with bare logs: oak trunks and branch ends, birch tops and the tips of pines are now
  always covered by leaves (previously ~13% of trees showed a log sticking out of the canopy).
- Oak roots no longer float over a drop in the terrain.
- Unit test `TreeTopsAreCoveredByLeaves` checks every tree around the spawn for four seeds; the
  menu test checks the sprint toggle through the real input path.
- Unmodified terrain in existing worlds regenerates with the fixed trees; edited (saved) areas keep
  what was saved.

## [0.3.0] — Phase 3: inventory, items, tools, resource drops

### Added
- Item system in the core library: `ItemRegistry` (one item per placeable block plus `data/items.json`),
  item tags (`planks`, `logs`), stack limits, tools with type, tier, mining speed and durability.
- Procedural pixel-art item icons (`ItemIconGenerator`: pickaxe, axe, shovel, stick, shard, fiber, lump),
  overridable with PNGs in `user://mods/items/`.
- New items: stick, flint, plant fiber, coal, flint pickaxe/hatchet/spade (tier 1), copper
  pickaxe/axe/shovel (tier 2, Creative until smelting arrives). New blocks: birch and pine planks.
- 40-slot inventory (hotbar + 3 rows) and an inventory screen (E): left click take/put/merge/swap,
  right click half/one, shift-click quick-move, number keys over a slot swap with the hotbar, click
  outside the panel to drop, tooltips with tool stats and harvest requirements.
- 2×2 hand crafting with shaped (mirrorable, tag-aware) and shapeless recipes from `data/recipes.json`:
  logs → planks, planks → sticks, flint tools. Shift-click the result to craft as many as possible.
- Creative inventory: scrollable catalogue of every item; shift-click to add a stack, drop a stack on
  the catalogue to delete it.
- Harvest rules: matching tools divide break time by their speed; blocks with a harvest tier (stone,
  cobblestone, coal seam, copper ore) need a tool of that type and tier to drop anything and take
  10/3 longer otherwise. Tools lose one durability per block and break when worn out; durability bars
  on icons.
- Dropped item entities: blocks pop their drops into the world; items fall, slide, float in water,
  merge with nearby identical stacks, are pulled to the player and collected, despawn after 5 minutes,
  and are saved with the world. Q drops one item, Ctrl+Q the whole stack.
- First-person held item with swing animation.
- Debug overlay: break time with the held item, whether it drops, dropped item counts.
- Tests: 50 unit tests (items, icons, inventory operations, crafting, harvest rules, item physics,
  persistence). Autotest editing scenario extended (hand vs pickaxe timing and drops, pickup,
  crafting through the inventory screen, tool wear, Q drop); the menu test opens the Creative
  inventory with E, takes a tool from the catalogue and verifies inventory and dropped items persist.

### Changed
- Breaking stone by hand no longer yields cobblestone: craft a flint pickaxe first (flint comes from
  gravel, plant fiber from tall grass, sticks from planks).
- Coal seams drop coal. Drops are world items instead of going straight to the hotbar.
- world.json format 3: `Inventory` (40 slots, with tool wear) and `DroppedItems`; format 2 hotbars
  are migrated on load.

## [0.2.0] — Phase 2: breaking, placing, hotbar, terrain saving

### Added
- Block targeting (5-block reach) with an outline; cross plants get a smaller selection box.
- Breaking: hold left click; Survival time = hardness × 1.5 s with a 10-stage procedural crack
  overlay; unbreakable blocks (hardness < 0) stay; particles tinted with the block's average colour.
- Placing: right click on a face (or into a replaceable block such as tall grass or water), held to
  repeat every 0.22 s, refused inside the player or without support for plants. Logs orient to the
  clicked face (new `[x]`/`[z]` variants generated from `"placement": "axis"`, with rotated bark).
- 10-slot hotbar (keys 1–0, mouse wheel) with stacks of 64, isometric icons rendered from the block
  textures, item name pop-up. Drops go to the hotbar (non-block items wait for Phase 3).
- Game modes chosen at world creation. Creative: prefilled infinite hotbar, instant breaking,
  middle-click pick block, double-tap Space to fly (Space/Ctrl for up/down, Shift for speed).
- Block updates (budgeted queue in the core library): sand and gravel fall as entities and land;
  plants break when their support is removed; water fills dug cells below sea level next to water
  and falls down columns (no sideways spreading above sea level).
- `WorldEditor`: single path for runtime edits — height map and edit counters stay current, every
  chunk whose padded mesh volume contains the block is re-meshed with priority (urgent worker queue).
- Persistence: edited columns are stored in region files (`regions/r.X.Z.pfr`, 32×32 columns) with a
  per-column block-name palette, run-length encoding and Deflate (~3.6 KB per edited column);
  unknown block names load as air; corrupt regions regenerate with a warning; atomic writes via
  temporary file. Saved on unload, autosave (60 s), Save & Quit and window close.
- world.json format 2: game mode, hotbar contents (by block name), selected slot, flight state.
- Debug overlay: targeted block and face, break progress/time, edit/fall/update counters, save stats.
- Tests: serializer round-trip, name remapping and unknown blocks, region store persistence and
  corruption handling, inventory, axis variants and rotated textures, gravity/plant/water rules,
  height map tracking (34 unit tests). The autotest now runs a scripted editing scenario (break timing,
  drops, placement, refusal inside the player, log axis, falling sand, creative pick/instant break,
  save round-trip); the menu test creates a Creative world, edits it, reopens it and verifies the
  edit, mode and hotbar selection persisted.

### Changed
- `VoxelWorldData.SetBlock` ignores no-op edits and maintains the height map.
- Stale mesh results are uploaded and immediately rebuilt instead of discarded (no invisible frames).
- `MarkDirty` covers diagonal neighbours (ambient occlusion at chunk corners).
- Worlds whose folder starts with `_` (test worlds) are hidden from the world list.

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
