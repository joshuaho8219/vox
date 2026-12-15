# Roadmap

Living document. Each phase must ship a playable build that keeps all previous functionality.

| Phase | Focus | Status |
| --- | --- | --- |
| 1 | Project setup, voxel engine, terrain, player movement | **Done (v0.1.0)** |
| 2 | Block destruction & placement, hotbar, block outline, terrain saving (compressed region files) | Next |
| 3 | Inventory, items, tools, resource drops | Planned |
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

## Phase 2 plan (next)

1. Block targeting: voxel raycast from the camera, thin outline mesh on the targeted block, 5-block reach.
2. Breaking: hold left click, progress from hardness, crack overlay, particles; instant in creative.
3. Placing: right click on the targeted face, refuse placement inside the player, continuous placement
   while held, axis-aware placement for logs.
4. Hotbar (10 slots, keys 1–0, wheel) with placeholder block stacks until Phase 3 inventory.
5. Gravity blocks (sand, gravel) fall when unsupported.
6. Persistence: region files (32×32 columns) with palette-compressed, deflate-compressed chunks and a
   block-name palette; only modified chunks are written; autosave + save on quit.
7. Palette-compressed in-memory chunk storage to cut the ~210 KB/column cost.
8. Tests: edit → re-mesh only affected chunks, save/load round-trip, backwards-compatible format header.

## Technical debt to schedule
- Distance-based LOD meshes for far chunks (Phase 7 or 20).
- Occlusion culling for cave-heavy worlds once caves exist (Phase 6/20).
- Hardware GPU profiling against the target table (needs real hardware).
