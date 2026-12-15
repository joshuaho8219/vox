# Roadmap

Living document. Each phase must ship a playable build that keeps all previous functionality.

| Phase | Focus | Status |
| --- | --- | --- |
| 1 | Project setup, voxel engine, terrain, player movement | **Done (v0.1.0)** |
| 2 | Block destruction & placement, hotbar, block outline, terrain saving (compressed region files) | **Done (v0.2.0)** |
| 3 | Inventory, items, tools, resource drops | Next |
| 4 | Crafting, workstations, equipment | Planned |
| 5 | Health, stamina, hunger, thirst, temperature | Planned |
| 6 | Advanced world generation: full biome roster, rivers, caves, aquifers, structures groundwork | Planned |
| 7 | Lighting (sky/block light), shaders, water, weather, seasons | Planned |
| 8 | Creature framework, pathfinding, basic wildlife | Planned |
| 9 | Predator AI, ecosystems, combat | Planned |
| 10 | Taming, riding, creature commands | Planned |
| 11 | Breeding, genetics, creature development | Planned |
| 12 | Modular building: slabs, stairs, slopes, fences, creative tools | Planned |
| 13 | Farming, cooking, food preservation | Planned |
| 14 | Skills, research, technology eras | Planned |
| 15 | Automation, machinery, electricity | Planned |
| 16 | Structures, dungeons, exploration | Planned |
| 17 | Bosses, lore, endgame | Planned |
| 18 | Multiplayer and dedicated servers | Planned |
| 19 | Audio, animations, UI and visual polish | Planned |
| 20 | Optimisation, testing, balancing, release builds | Planned |

## Phase 2 outcome
Delivered: targeting + outline, timed breaking with crack stages and particles, placement (face,
replaceable blocks, never inside the player, held repeat, axis-aware logs), 10-slot hotbar with
isometric icons, Survival/Creative modes (Creative: infinite blocks, instant break, flight, pick
block), falling sand/gravel, plants that need support, bounded water infill, region-file persistence
of edited columns (name palette, RLE, Deflate, atomic writes), hotbar/mode persistence.

Moved out of Phase 2:
- **Palette-compressed in-memory chunks** (cut the ~210 KB/column cost) → Phase 6, where caves make
  underground chunks non-uniform and memory matters most. The on-disk format is already palette based.
- Dropped item entities in the world (drops go straight to the hotbar) → Phase 3 with the item system.

## Phase 3 plan (next)
1. Item registry (`data/items.json`): block items, materials (flint, sticks, plant fiber), tools.
2. Full inventory screen (E): 36 slots + hotbar, drag and drop, split stacks, shift-click.
3. Dropped item entities with pickup, merging and despawn; drops from blocks with chances.
4. Tools with tiers and durability; harvest-tool rules from `harvestTool`/`harvestTier`; break speed
   multipliers; correct drops only with the right tool.
5. Persist the full inventory and dropped items; unit tests for stacking, tools and drop tables.

## Technical debt to schedule
- Distance-based LOD meshes for far chunks (Phase 7 or 20).
- Occlusion culling for cave-heavy worlds once caves exist (Phase 6/20).
- Hardware GPU profiling against the target table (needs real hardware).
