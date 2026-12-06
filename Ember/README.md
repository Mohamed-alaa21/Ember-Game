# Ember — Zone 1: The Gray Edge (Unity 6 · Universal 2D)

Clean Unity 6 (`6000.6.9f1`) Universal 2D (URP 2D + `Light2D`) implementation of **Zone 1: The Gray Edge** built strictly against `Ember Software Requirements Specification.pdf`.

## How to Open & Play

1. Open **Unity Hub** → **Add project from disk** → select `d:\Documents\Ember-Game\Ember`.
2. Open either:
   - `Assets/Ember/Scenes/Boot.unity` for the full flow (Title Screen, Settings, Credits, Pause Menu, End Screen), **or**
   - `Assets/Ember/Scenes/Zone1_GrayEdge.unity` to jump straight into Zone 1 (the persistent `GameFlow` UI auto-bootstraps).
3. Press **Play**.
4. Optional menu commands:
   - **Ember > Rebuild Complete Project (Boot + Zone 1)** — regenerates layers, materials, ScriptableObjects, prefabs, and both scenes from scratch.
   - **Ember > Validate Zone 1 SRS Budget & Setup** — verifies entity counts, physics collision matrix, and the SRS §4.1 Flame budget.

## Controls (SRS §3.1)

| Action | Keyboard | Gamepad | Flame |
|---|---|---|---|
| Move | `A` / `D`, Left / Right | Left stick / D-pad | 0 |
| Jump (hold for higher) | `Space`, `W`, Up | South (`A` / Cross) | 0 |
| Dash (4 u in 0.2 s, invincible) | `Left Shift` | Right bumper (`RB`) | -1 |
| Fireball (unlocked at Dead Spirit 1) | `F` or `J` (+ `W`/`S` in air for aim) | West (`X` / Square) | -1 (needs Flame ≥ 2) |
| Light Burst (Zone 2 unlock; `F2` in playtests) | `Q` | Left bumper (`LB`) | -1 |
| Give a Spark (hold 1 s within 1 u) | `E` | North (`Y` / Triangle) | -2 |
| Pause / Settings | `Esc` | Start | 0 |
| Playtest Debug Counter (`FR-FLM-06`) | `F1` | — | — |
| Playtest Unlock All Abilities | `F2` | — | — |

## 3D Model Integration (`forest.glb` & `flame_princess.glb`)

- **`forest.glb`** (`SourceModels/forest.glb` → `Assets/Ember/Models/Forest/`) — Converted into real 3D Y-up Unity meshes (`forest_floor.obj`, `forest_trees.obj`, `forest_undergrowth.obj`) with all 7 original embedded textures (`Floor`, spruce `Green_Elka`, pine `Green_sosna`, bushes `Kust_1/2`, ferns `Paporotnik`, bark `Wood_tree_1/2`). Rendered in URP 2D via `Ember/URP2D/Mesh-Lit-ColorRestore` with Z-buffer depth, `Light2D` lighting, atmospheric depth fog, wind sway, and expanding world-space grayscale-to-color circles. The playable 64×64 tilemap ground and floating platforms are also textured directly from `forest.glb`'s own `Floor` and bark textures for crisp 1:1 jump/Dash gap readability.
- **`flame_princess.glb`** (`SourceModels/flame_princess.glb` → `Assets/Ember/Models/FlamePrincess/flame_princess.obj`) — Converted into a normalized 3D character mesh (ultra-dense belt trim welded from 173.6k down to 36.5k tris for smooth 60 fps while preserving full face, ruby gem, eyes, arms, hair, and dress detail) with 10 `Ember/URP2D/FlamePrincess-Lit` materials, fiery Fresnel rim glow scaled by Flame, smooth 3/4 left/right turning, and expressive bob/lean/squash-and-stretch animation.
  - **SRS §2.1 / NFR-09 reminder:** Flame Princess is an external character model; if you submit this project for the course build, swap the visual back to the included original 8-frame teardrop fire Spirit (`Assets/Ember/Art/Characters/spirit_sheet.png`).
- **`obsidian_warden_shadow_hunter.glb`** (~954k tris) → `warden.png` + `warden_normal.png`, rendered with `Ember/URP2D/Warden-Lit` (silhouette rim light inside the Flame light radius, volcanic amber stagger cracks, and angular glass dissolve releasing a rising Freed Spirit on dispel).

> Remember to check the original Sketchfab download pages for `forest.glb` and `obsidian_warden_shadow_hunter.glb` and insert their CC BY attributions in the Credits screen (`EmberRuntimeUI.cs`) before submission (SRS §6.5).

## Zone 1 Flame Budget Check (SRS §4.1)

- **Start:** `3` Flame + **Embers:** `10` = **13 available**
- **Required spends:** `3 × 2` (Dead Spirits) + `1` (Dash gap) + `1` (Fireball on Thorn Barrier) = **8 required** (**8 of 13 — PASS**)

## Architecture & Tuning (`Assets/Ember/Configs/`)

All tuning values live in ScriptableObjects (SRS §5.2, NFR-06):
- `FlameConfig.asset` — max 10, start 3, respawn 3, radius `Flame × 0.5 u` eased over `0.3 s`
- `MovementConfig.asset` — `7 u/s`, `2.5 u` jump, `0.1 s` coyote time, `0.12 s` jump buffer
- `AbilityConfig.asset` — Dash, Light Burst, Fireball, and Give a Spark costs/cooldowns/ranges
- `WardenConfig_Standard.asset` & `WardenConfig_Heavy.asset` — patrol, `3 u` detection, `2.5×` charge, 2-hit (or 3-hit heavy) dispel
- `Zone1_GrayEdge_Config.asset` — objectives, budget validator, atmosphere, story lines, and optional randomized Ember/Warden spawn pools (`FR-OBJ-04`, `FR-EN-05`)
- `Assets/Ember/Configs/Story/` — `StoryLine` assets linked to replaceable voice clips in `Assets/Ember/Audio/Zone1/voice_*.wav`
