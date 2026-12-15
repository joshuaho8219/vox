# Controls

Default bindings (registered in `src/Game/Core/InputSetup.cs`).

| Key | Action | Status |
| --- | --- | --- |
| W A S D | Move | Phase 1 |
| Space | Jump (hold to keep jumping; swim up in water) | Phase 1 |
| Left Shift | Sprint (forward only) | Phase 1 |
| Left Ctrl | Crouch — slower, lower, cannot walk off edges | Phase 1 |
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
| Space, Space (Creative) | Double-tap to start/stop flying; while flying Space rises, Ctrl descends, Shift flies faster; touching the ground ends flight | Phase 2 |
| E | Inventory | Phase 3 (bound) |
| F | Interact | Phase 3 (bound) |

Clicking inside the window recaptures the mouse if it was released (e.g. after Alt+Tab).
Losing window focus pauses the game.

Mouse sensitivity, Y-inversion, field of view and view bobbing are in **Settings → Camera & Controls**.
