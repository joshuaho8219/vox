# Controls

Default bindings (registered in `src/Game/Core/InputSetup.cs`).

| Key | Action | Status |
| --- | --- | --- |
| W A S D | Move | Phase 1 |
| Space | Jump (hold to keep jumping; swim up in water) | Phase 1 |
| Left Ctrl | Toggle sprint (tap to switch on/off; sprints while moving forward) | Phase 1, toggle since 0.3.1 |
| Left Shift (hold) | Crouch — slower, lower, cannot walk off edges | Phase 1, Shift since 0.3.1 |
| Mouse | Look around | Phase 1 |
| V | Cycle camera: first person → third person (behind) → third person (front) | Phase 1 |
| F3 | Debug overlay | Phase 1 |
| F1 | Hide / show HUD | Phase 1 |
| F2 | Screenshot (saved to `user://screenshots/`) | Phase 1 |
| Escape | Pause menu / back | Phase 1 |
| Left Click (hold) | Break the targeted block (Survival: takes hardness × 1.5 s; Creative: instant) | Phase 2 |
| Right Click (hold) | Place the selected hotbar block (repeats while held) | Phase 2 |
| Middle Click | Pick block: Creative puts the targeted block in the hotbar; Survival selects it if you carry it | Phase 2 |
| 1–0 | Select hotbar slot | Phase 2 |
| Mouse Wheel | Cycle hotbar | Phase 2 |
| Space, Space (Creative) | Double-tap to start/stop flying; while flying Space rises, Shift descends, sprint toggle (Ctrl) flies faster; touching the ground ends flight | Phase 2 |
| E | Open / close the inventory (Escape also closes) | Phase 3 |
| Q | Drop one of the selected item (Ctrl+Q: the whole stack) | Phase 3 |
| Right Click on a workbench or furnace | Open its screen (crouch + right click places a block against it instead) | Phase 4 |
| F | Interact | Phase 3 (bound) |

Clicking inside the window recaptures the mouse if it was released (e.g. after Alt+Tab).
Losing window focus pauses the game.

Mouse sensitivity, Y-inversion, field of view and view bobbing are in **Settings → Camera & Controls**.

## Inventory screen

| Input | Action |
| --- | --- |
| Left click | Pick up a stack / put it down / merge / swap |
| Right click | Pick up half a stack / put down one item |
| Shift + click | Move a stack between hotbar and inventory; on the crafting result: craft as many as possible |
| 1–0 over a slot | Swap that slot with the hotbar slot |
| Click outside the panel | Drop the carried stack (right click drops one) |
| Mouse wheel (Creative) | Scroll the item catalogue |
| Shift + click armour | Wear it (or take it off from an armour slot) |
| Shift + click (furnace open) | Ores and logs go to the input, fuel goes to the fuel slot |
| Recipe book: click | Fill the crafting grid with that recipe from your inventory |
| Recipe book: shift + click | Fill as many layers as you can afford |
| Recipe book: wheel | Scroll the list; "Craftable only" hides what you cannot make |

## Hand-crafting recipes (2×2 grid)

| Result | Pattern |
| --- | --- |
| 4 planks | 1 log of the same wood, anywhere |
| 4 sticks | 2 planks stacked vertically (any wood) |
| Flint Pickaxe | flint, flint on top; stick + plant fiber below (either order) |
| Flint Hatchet | flint, flint on top; stick below one of them, the other cell empty |
| Flint Spade | flint above a stick |

## Workbench recipes (3×3 grid)

The recipe book shows each pattern; this table is a summary.

| Result | Ingredients |
| --- | --- |
| Workbench | 4 planks in a 2×2 square (hand grid too) |
| 4 Torches | coal or charcoal above a stick (hand grid too) |
| Stone Furnace | 8 cobblestone around an empty centre |
| Stone / Copper Pickaxe | 3 cobblestone / copper ingots across the top, 2 sticks below the middle |
| Stone / Copper Axe | 3 cobblestone / ingots in an L, 2 sticks (mirrorable) |
| Stone / Copper Shovel | 1 cobblestone / ingot above 2 sticks |
| Helmet / Chest / Leggings / Boots | 5 / 8 / 7 / 4 plant fiber (woven) or copper ingots |
