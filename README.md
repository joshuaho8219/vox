# Primal Frontier

An original open-world voxel survival sandbox: block-by-block building freedom combined with
prehistoric-creature taming, survival systems and technological progression. Built with
**Godot 4.3 (.NET) and C#**.

> Current state: **Phase 4 — crafting stations, smelting, equipment, torches** (see [ROADMAP.md](ROADMAP.md)).

![Phase 1 overview](docs/screenshots/phase1_overview.png)

| Breaking a block (Survival) | Creative hotbar |
| --- | --- |
| ![Breaking](docs/screenshots/phase2_breaking.png) | ![Creative hotbar](docs/screenshots/phase2_creative_hotbar.png) |
| ![Hand crafting](docs/screenshots/phase3_crafting.png) | ![Creative inventory](docs/screenshots/phase3_creative_inventory.png) |
| ![Workbench and recipe book](docs/screenshots/phase4_workbench.png) | ![Furnace](docs/screenshots/phase4_furnace_screen.png) |
| ![Lit furnace](docs/screenshots/phase4_furnace_lit.png) | ![Torches at night](docs/screenshots/phase4_torch_night.png) |

## What you can do in this build

- Create seeded Survival or Creative worlds from the title screen (numbers or any text as the seed)
  and reopen them later — every block you change is saved.
- Break blocks (timed by hardness, with cracks and particles) and collect them in a 10-slot hotbar;
  place them back (logs orient to the face you click). Sand and gravel fall, plants pop off when
  their support is removed, and holes dug next to the sea flood.
- Collect drops as items in the world, manage a 40-slot inventory (E), hand-craft planks, sticks and
  flint tools, and use tools: the right tool is faster, stone needs a pickaxe, and tools wear out.
- Build a workbench (3×3 recipes) and a stone furnace. Smelt copper ore into ingots using coal or
  charcoal, then craft stone and copper tools, woven fiber or copper armour and torches. The recipe
  book fills the grid for you; furnaces keep burning while closed and are saved with the world.
- Creative mode: item catalogue, unlimited blocks, instant breaking, pick block (middle click) and flight
  (double-tap Space).
- Explore an effectively infinite, deterministic procedural landscape: hills, valleys, mountains,
  snowy peaks, beaches, oceans and lakes; oak, birch and pine forests, grasslands and deserts.
- Walk, toggle-sprint (Ctrl), crouch (hold Shift, with edge protection), jump (coyote time + jump buffering) and swim.
- Toggle first-person / third-person (back and front) views.
- Watch a full day/night cycle (40 real minutes per day) with sunsets, stars, moon phases and clouds.
- Tune graphics (Low→Ultra presets, render distance 2–32 chunks, shadows, SSAO, bloom, volumetric
  fog, AA, resolution scale, dynamic resolution, FPS cap) and camera settings live.
- Press **F3** for the debug overlay (FPS, frame times, coordinates, chunk/streaming stats, memory).

## Requirements

| Tool | Version |
| --- | --- |
| Godot Engine **.NET edition** | 4.3-stable (`Godot_v4.3-stable_mono_*`) |
| .NET SDK | 8.0 or newer |
| GPU | Vulkan-capable for Forward+ (Mobile / Compatibility renderers also work) |

Primary platform is Windows; Linux and macOS work the same way.

## Launching the game

1. Install the .NET 8 SDK and download **Godot 4.3 .NET** from
   <https://godotengine.org/download/archive/4.3-stable/>.
2. Open Godot, choose **Import**, and select `project.godot` in this folder.
3. Press **Build** (hammer icon, top right) once, then **Run Project** (F5).

From a terminal instead:

```bash
dotnet build PrimalFrontier.csproj
```

```bash
godot --path .
```

(`godot` = the path to your Godot .NET executable, e.g. `Godot_v4.3-stable_mono_win64.exe`.)

Alternative renderers for weaker hardware:

```bash
godot --path . --rendering-method mobile
```

```bash
godot --path . --rendering-method gl_compatibility
```

## Exporting a Windows build

Install the 4.3 .NET export templates (Editor → Manage Export Templates), add a *Windows Desktop*
preset in Project → Export, and export. `data/*.json` and `shaders/*` are resources and are included
automatically.

## Tests

```bash
dotnet test tests/PrimalFrontier.Tests
```

runs the engine-independent unit tests (determinism, meshing, physics, registries, textures).

```bash
tools/run_tests.sh /path/to/godot
```

runs the unit tests plus two in-engine acceptance tests and writes screenshots and a `report.json`
to `autotest_output/`:

- `-- --autotest [--seed=TEXT] [--duration=S] [--render-distance=N] [--preset=low|medium|high|ultra] [--out=DIR]`
  creates a seeded world, runs a scripted scenario on a floating test platform (hand vs pickaxe break
  timing and drops, item pickup, crafting through the inventory screen, tool wear, placement rules,
  log orientation, Q drop, falling sand, recipe book, workbench, armour, furnace placement/smelting/saving, torches and light, creative pick/instant break/flight, region-file round-trip), then sprints the player across the terrain, checks the player never falls through
  terrain, re-generates the spawn column to verify determinism, records frame times and streaming
  statistics, and exits 0/1.
- `-- --menutest [--out=DIR]` presses the real menu buttons: title → settings → world list → create a
  Creative world → in-game (hotbar key, block edit, inventory screen via E, catalogue, dropped item) → pause → settings → save & quit → reopen the world
  and verify the edited block, game mode, hotbar selection, inventory and dropped item persisted → save & quit → delete it.

CPU benchmark of generation and meshing:

```bash
dotnet run -c Release --project tools/Benchmark
```

## Project layout

```
data/            Data-driven content: blocks, textures, items, recipes, smelting (JSON)
shaders/         Terrain, foliage, water, sky and menu shaders
scenes/Main.tscn Entry scene (GameRoot)
src/Voxel/       Engine-independent core (no Godot types): noise, generation, chunk storage,
                 greedy meshing, voxel physics/raycasts, procedural textures, save format
                 (Storage/), items, recipes and harvest rules (Items/), inventory, item physics
                 and block-update rules (Gameplay/)
src/Game/        Godot layer: streaming, editing, interaction, rendering, player, environment, UI,
                 test harnesses
tests/           xUnit tests for src/Voxel
tools/           Benchmark and test runner
```

See [ARCHITECTURE.md](ARCHITECTURE.md), [GAME_DESIGN.md](GAME_DESIGN.md), [CONTROLS.md](CONTROLS.md),
[CHANGELOG.md](CHANGELOG.md), [KNOWN_ISSUES.md](KNOWN_ISSUES.md) and [AGENTS.md](AGENTS.md).

## Modding hooks (early)

- Blocks are defined in `data/blocks.json`; textures in `data/textures.json` (procedural recipes).
- Items are defined in `data/items.json`, recipes in `data/recipes.json`, smelting recipes and fuels in
  `data/smelting.json`; item icons can be replaced
  with 32×32 PNGs in `user://mods/items/<item>.png`.
- Any block texture can be replaced by dropping a 32×32 PNG named after the texture into
  `user://mods/textures/` (e.g. `%APPDATA%/Godot/app_userdata/Primal Frontier/mods/textures/stone.png`).

## Assets and licensing

All textures are generated procedurally by the game's own code from the palettes in
`data/textures.json`; models are built in code. No third-party art, audio or code is included.
