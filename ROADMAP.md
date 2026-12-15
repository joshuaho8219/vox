# Roadmap

Living document. Each phase must ship a playable build that keeps all previous functionality.

| Phase | Focus | Status |
| --- | --- | --- |
| 1 | Project setup, voxel engine, terrain, player movement | **Done (v0.1.0)** |
| 2 | Block destruction & placement, hotbar, block outline, terrain saving (compressed region files) | **Done (v0.2.0)** |
| 3 | Inventory, items, tools, resource drops | **Done (v0.3.0)** |
| 4 | Crafting, workstations, equipment | **Done (v0.4.0)** |
| 5 | Health, stamina, hunger, thirst, temperature | Next |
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

## Phase 3 outcome
Delivered: item registry (`data/items.json`, block items generated automatically, tags), procedural
item icons, 40-slot inventory with the inventory screen (click/right-click/shift-click/number-key
swap, drop outside), Creative catalogue, dropped item entities (physics, magnet pickup, merging,
despawn, persistence), Q / Ctrl+Q dropping, tools with type, tier, speed and durability, harvest
rules (wrong tool = slower and no drops for tiered blocks), first-person held item.

Pulled forward from Phase 4: **2×2 hand crafting** with shaped (mirrorable, tag-aware) and
shapeless recipes in `data/recipes.json`. Without it, stone (now needing a pickaxe) would have been
unobtainable in Survival. Copper tools exist (Creative) but get their recipe with smelting in Phase 4.

## Phase 4 outcome
Delivered:
- workbench with a 3×3 grid;
- recipe book with a craftable filter and auto-fill;
- stone tools;
- stone furnace with fuel, smelting (copper ore → ingot, cobblestone → stone, logs → charcoal) and
  persistence;
- copper tools and armour;
- fiber armour and four armour slots with defense;
- torches with pooled dynamic lights;
- facing placement for blocks.

Deferred:
- The **off-hand slot** moved to Phase 9 (combat), where shields and dual-wielding give it a purpose.
- **Real light propagation** remains Phase 7; torches use pooled point lights until then.

## Phase 5 plan (next)
1. Health with damage sources (fall damage, drowning, starvation) and death/respawn that keeps the world.
2. Hunger and thirst that drain with activity; drinking from water; the first food items (berries
   from bushes, raw/cooked meat placeholders cooked in the furnace).
3. Stamina for sprinting, jumping and swimming.
4. Body temperature from biome, altitude, time of day, water and torches/furnaces nearby; armour
   insulation values.
5. Armour defense reduces damage and armour loses durability.
6. HUD bars and a death screen; F3 shows the raw values.
7. Tests: damage maths, drain rates, temperature model, persistence of stats.

## Technical debt to schedule
- Distance-based LOD meshes for far chunks (Phase 7 or 20).
- Occlusion culling for cave-heavy worlds once caves exist (Phase 6/20).
- Hardware GPU profiling against the target table (needs real hardware).
