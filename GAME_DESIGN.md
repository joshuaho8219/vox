# Game Design — Primal Frontier (working title)

## Pitch
Begin with nothing in a vast, living prehistoric wilderness. Build anything one block at a time,
befriend and raise ancient creatures, push your settlement from stone tools to relic technology, and
uncover the vanished civilisation that once shaped the world's ecosystems.

## Pillars
1. **Total building freedom** — 1 m voxels, no foundations or structural rules, every block placeable.
2. **A living ecosystem** — creatures with needs, herds, packs, predators and prey that act without the player.
3. **Bonds, not bars** — taming through trust, rescue, feeding and raising, each species with a purpose.
4. **Earned progression** — technology unlocked by exploration and discovery, not arbitrary levels.
5. **Atmosphere** — readable voxel terrain with sophisticated light, weather and sky.

## Core loop
Explore → gather → craft → build → survive → discover & domesticate creatures → farm & breed →
advance technology → defeat bosses → uncover lore → (repeat at a larger scale).

## World
- Blocks 1×1×1 m; chunks 32³; world height 512; effectively infinite horizontally; seeded.
- Sea level y = 96. Terrain layers: continentalness (ocean ↔ inland), erosion (flat ↔ rugged),
  ridged peaks (mountain ranges), hills, detail; temperature/humidity for surfaces.
- Phase 1 surface types: Ocean, Beach, Grassland, Temperate Forest, Pale Birch Forest, Boreal Forest,
  Desert, Mountains, Snowy Peaks. The full 17-biome roster (jungle, redwood, savanna, swamp, mangrove,
  alpine, tundra, volcanic highlands, Mediterranean coast, coral reef, deep ocean, crystal caverns,
  underground jungle, ashlands) arrives in Phase 6 using the same climate inputs plus rainfall,
  geology and fertility, with transition rules so incompatible biomes never touch.

## Visual identity
Stylised realism on a voxel grid: 32×32 pixel-art block textures with consistent pixel density and
natural, slightly desaturated palettes; low-poly creatures and props; soft directional shadows; depth
fog for atmospheric perspective; filmic tonemapping; restrained bloom. Earthy UI: translucent dark
panels, rounded corners, warm amber accent. All art is original and generated in code.

## Original content introduced so far
- Flora: *Amberbell* (amber wildflower), *Duskpetal* (violet wildflower), Pale Birch.
- Planned original creatures: Emberhorn, Mossback, Stormwing, Gloomstalker, Tidewalker, Frostmane.
- Planned bosses: Verdant Colossus, Hollow Queen, Ashen Sovereign, Abyssal Leviathan, Frozen Monarch,
  Tempest Herald, Last Warden.

## Movement (Phase 1 values)
Walk 4.3 m/s, sprint 6.8 m/s, crouch 1.7 m/s, swim 3.0 m/s; gravity 28 m/s²; jump height 1.25 m;
coyote time 0.12 s; jump buffer 0.15 s; player box 0.6 × 1.8 m (1.5 m crouched), eye 1.62 m.

## Building and modes (Phase 2 values)
- Reach 5 blocks. Survival break time = hardness × 1.5 s by hand (dirt 0.75 s, stone 2.25 s,
  logs 3 s, plants instant); bedrock is unbreakable. Tools that speed this up arrive in Phase 3.
- Placement repeats every 0.22 s while held; never inside the player; plants need a solid block below.
- Hotbar: 10 slots, stacks of 64. Survival starts empty — everything comes from the world.
- Creative: infinite prefilled hotbar, instant breaking (0.2 s repeat), pick block, flight
  10.9 m/s (21.6 m/s sprinting, 7.5 m/s vertical).
- Sand and gravel fall; water floods dug holes below sea level that touch water.

## Items and tools (Phase 3 values)
- Tiers: 0 hand, 1 flint, 2 copper (later: bronze, iron, …). Stone, cobblestone and coal need a tier 1
  pickaxe to drop; copper ore needs tier 2.
- Break time = hardness × 1.5 s ÷ tool speed when the tool type matches; × 10/3 when the block's
  tier requirement is not met (and nothing drops). Flint tools: speed 2.5, 64 uses. Copper: 4.0, 192 uses.
- First-pickaxe loop: punch trees → planks → sticks; dig gravel for flint; cut tall grass for fiber.
- Dropped items: 0.4 s pickup delay (1.5 s when thrown), 2.2 m magnet, despawn after 5 minutes.

## Time
Day = 40 real minutes by default (configurable in later world settings); 8-phase moon cycle.
Seasons, weather and biome-specific skies arrive in Phase 7.

## Later systems (see ROADMAP.md)
Survival stats, crafting, creatures and taming, genetics, farming, skills/eras, automation,
structures, bosses, multiplayer — specified in the original design brief and scheduled by phase.
