# Stateless — Wing A build plan

Goal (from the user, must be met): **"Have the assets and one scene with decent puzzles playable, using clean assets, clean animations, good environment."**

This document is the single source of truth for the implementation agents. Each ticket in section 7 is written to be executed cold. If a ticket and a contract in sections 3–6 disagree, the contract wins; tell the lead.

Decisions in one screen:

| Topic | Decision |
|---|---|
| Scene | New scene `Assets/Scenes/Wing_A.unity`. `JunctionRoom.unity` is kept untouched as a regression scene. |
| Structure | 5 puzzle chambers + exit corridor in a straight line running north (−Z). Each chamber is its own prefab, built by its own Editor builder script. |
| Player character | The existing `Assets/Art/Models/Robot/Robot_Base.fbx` (already Humanoid), driven by Kevin Iglesias clips. A procedural rigid-part Blender robot is the specified fallback (ticket T15b). |
| Lighting | Realtime only, no baking. Open-top "diorama" rooms (invisible ceiling collider), one shadowed key light from the camera side, Forward+ point lights, SSAO + bloom. |
| Art | Flat-colour, bevelled, texture-free procedural Blender kit. Colour = which matter state interacts with the object. |
| Level authoring | No hand-placing through hundreds of CLI calls. Editor builder scripts (`Assets/Editor/WingA/*.cs`) generate prefabs and the scene deterministically and can be re-run. |
| Reset | `R` re-instantiates the current chamber prefab and respawns the player at its checkpoint. Hazard deaths only respawn the player. |
| Verification | PlayMode tests drive the real `PlayerMotor` through a `PlayerBot` (input override), one test per chamber plus a full run. |
| Concurrency | Two lanes only: **Lane U** (the one live Unity Editor) and **Lane B** (the one live Blender). One ticket at a time per lane. |

---

## 0. Conventions every ticket relies on

### 0.1 Axes (read twice)

- World: +Y up. The follow camera has a fixed yaw and looks toward **−Z ("north")**.
- Keys: W = −Z, S = +Z, **A = +X, D = −X**. On screen, up is −Z and **right is −X**. (`PlayerMotor.Update` already does this.)
- All top-down maps in this document are drawn **as seen on screen**: north (−Z) at the top, **+X on the left**. One cell = 1 m × 1 m (two characters).
- Position tables are canon. Maps are illustrations.
- Chamber prefab local frame = world axes. Chamber origin = centre of the chamber's **south** edge, at floor top (y = 0). Interior is x ∈ [−6, +6], z ∈ [0, −D] where D is the chamber depth.

### 0.2 World placement of chambers

| Index | Prefab | Name | Depth D | World origin |
|---|---|---|---|---|
| 0 | `Chamber_01_Intake` | Solid tutorial | 10 | (0, 0, 0) |
| 1 | `Chamber_02_Seepage` | Liquid tutorial | 12 | (0, 0, −10) |
| 2 | `Chamber_03_Updraft` | Gas tutorial | 12 | (0, 0, −22) |
| 3 | `Chamber_04_Relay` | Carry + heater combination | 12 | (0, 0, −34) |
| 4 | `Chamber_05_Junction` | Three-state finale | 16 | (0, 0, −46) |
| 5 | `Chamber_06_Exit` | Exit corridor | 6 | (0, 0, −62) |

### 0.3 Shell rules (identical for every chamber)

- Walls are 0.5 m thick and 4.0 m high, centred on the boundary lines x = ±6 and z = −D. Inner faces are therefore at x = ±5.75 and z = −D + 0.25.
- Each chamber owns its two side walls and its **north** wall. Chamber 1 also owns the south wall at z = 0. The north wall of chamber k is the south wall of chamber k+1.
- North wall layout: `Wall_4m` centred x = +4, `Wall_Door_4m` centred x = 0 (opening x ∈ [−1, +1], 3.0 m high), `Wall_4m` centred x = −4.
- One floor collider per chamber: a single `BoxCollider` 12 × 0.5 × D with its top at y = 0. Floor tiles are visual only (no colliders), so crates never snag on seams.
- One invisible ceiling collider per chamber: 12.5 × 0.5 × D, underside at y = 4.0. No renderer. This is what keeps Gas inside; never remove it.
- Any divider that must stop Gas is full height (4 m). Any ledge that must stop Solid is ≥ 2.5 m (Solid jump apex is 1.28 m).
- Liquid slot: 1.6 m wide × 0.70 m high at floor level. Gas vent: 1.6 m wide × 1.2 m high, y ∈ [2.6, 3.8].

### 0.4 Player dimensions used by the level design

| State | Capsule radius / height | Passes slot (0.70 high) | Passes vent (y ≥ 2.6) | Notes |
|---|---|---|---|---|
| Solid | 0.35 / 1.70 | no | no | jump apex 1.28 m, mass 80 |
| Liquid | **0.30 / 0.60** (changed from 0.55 / 1.10, set on the new Player prefab only) | yes | no (cannot climb) | cannot jump |
| Gas | 0.40 / 0.80 | no (0.80 > 0.70) | yes | rises while Space is held |

Measured-speed warning: `PlayerMotor`'s soft cap is weaker than its acceleration, so held-direction speed settles at the hard cap (1.6 × maxSpeed): **Solid ≈ 9.6 m/s, Liquid ≈ 14.4 m/s asymptotically (measured after 2 s: Solid 8.98, Liquid 13.58 — use ~9.0 and ~13.6 for timing)**. The web prototype behaves the same way, so this is the validated feel. Do not "fix" it. Liquid coasts about speed ÷ 3.5 ≈ 4 m after input is released.

### 0.5 Hard engine constraints inherited from existing code

- The **Player must be a scene root object**. `PlayerMotor.CheckGrounded`, `PlayerStateMachine.FitsAt` and `CameraOccluderFade` all use `transform.root` to ignore the player.
- `CameraOccluderFade` fades a wall only if the hit collider and its `Renderer` are on the **same GameObject**. Kit wall prefabs must be one GameObject with `MeshFilter + MeshRenderer + BoxCollider(s)`.
- `PlayerCarry` finds the Solid visual with `transform.Find("Visual_Solid")`. Keep the child names `Visual_Solid`, `Visual_Liquid`, `Visual_Gas`.
- `SolidVisualController` requires an `Animator` on the same GameObject (`Visual_Solid`).
- Serialized private fields are set from Editor code with `SerializedObject` (helper `WingAKit.SetRef`, section 4.9).

### 0.6 Lanes and locks

- **Lane U** = anything that touches the Unity project (scripts, assets, Editor commands, play mode, tests). One ticket at a time, because a recompile or play-mode switch by one agent breaks another agent's run.
- **Lane B** = anything that runs in Blender. One ticket at a time (one live Blender session).
- A Lane B ticket may run at the same time as a Lane U ticket. Lane B writes only under `Tools/BlenderKit/` and `Assets/Art/Kit/` (FBX files; no scripts, so no domain reload).
- Unity CLI: every call is `unity command <group> <name> ... --caller plugin --skill unity-cli`. Agents load the `unity:unity-cli` skill first and discover exact arguments with `unity command --query <term>`. "Eval" in a Done-when check means `script eval` of the given C# expression.
- Everything lives on D:. Never write to C:.

---

## 1. Audit

### 1.1 Scripts (`Assets/Scripts/`)

| File / class | Verdict | Detail |
|---|---|---|
| `Player/PlayerMotor.cs` | Reuse, extend | Solid ground movement, slopes, Gas rise-on-Space all work. Add: external acceleration (fans), input override (tests/bot), `Teleport`, `Landed` event. Do not change tuning or the soft-cap behaviour. |
| `Player/PlayerStateMachine.cs` | Reuse, extend | `TrySwitch` (fit-checked) and `ForceSwitch` (hazards) already exist. Add `SwitchRefused` event and `InputEnabled`. Liquid collider size changes on the new Player prefab only. |
| `Player/StateTuning.cs`, `MatterState.cs` | Reuse as is | |
| `Player/PlayerCarry.cs` | Reuse, extend | E/Q, Solid-only pickup, drop on Gas all work. `TryPickup/TryApply/Drop` are private; make them public and add events. |
| `Player/SolidVisualController.cs` | Reuse, extend | Drives `Speed`, `Jump`, `Pushing`. Add `Grounded`, `VerticalSpeed`, `Carrying`, `PickUp` and hand IK for carrying. |
| `Player/GasPuffVisual.cs` | Reuse as is | Bobbing puffs. A particle layer is added next to it. |
| `Camera/FollowCamera.cs` | Reuse as is | Values (up 8.3, back 7.6, FOV 48, damping 4.5) are the validated framing. Only add an optional FOV-kick hook. |
| `Camera/CameraOccluderFade.cs` | Reuse, configure | Works and already tolerates destroyed renderers. Set `occluderMask` to the `Environment` layer so puzzle objects never fade. |
| `World/SignalSource.cs` | Reuse as is | Base of every trigger. `latching` is a private serialized field. |
| `World/SignalGate.cs` | Reuse, extend | AND/OR over sources, drives one `SlidingDoor`. Add a `consumers` array so gates can drive fans, heaters and lamps. Keep the `door` field (JunctionRoom wiring). |
| `World/SlidingDoor.cs` | Reuse, extend | Slides along local Y; a negative `slideDistance` already works (door sinks). Implement `ISignalConsumer`, expose `IsOpen`, `Progress`. |
| `World/PressurePlate.cs` | Reuse as is | Solid or `PushableCrate` weight, resting-contact check, pad sink. |
| `World/PushableCrate.cs` | Reuse as is | Cardinal-snapped scripted push. A new `CrateRail` sits beside it. |
| `World/LiquidSocket.cs` | Reuse as is | Liquid-only, latching by serialized flag. Its comment mentions a `LiveWire` class that does not exist in the project; the new `HazardZone` fills that role. |
| `World/ReleaseLever.cs` | Reuse as is | Any state, latches when its `latching` flag is set. |
| `World/DoorSocket.cs` | Change | Currently opens a door directly and is not a `SignalSource`. Make it derive from `SignalSource` so the fuse socket can feed a gate. |
| `World/Carryable.cs` | Reuse as is | |
| `World/LevelExit.cs` | Reuse, extend | Add an `Escaped` event for the end card. |
| `World/LevelReset.cs` | Keep for JunctionRoom only | Reloading the whole scene is wrong for a five-chamber scene. `ChamberManager` replaces it in Wing_A. |
| `PlayerTest/*.cs` | Leave, do not use | These are MonoBehaviour copies used for retuning in `ArtTest.unity`, not tests. `PlayerMotorTest` contains a speed-cap "fix" that would change the validated feel. Do not port it. |
| No asmdef for runtime code | Must change | Scripts compile into `Assembly-CSharp`, which test assemblies cannot reference. Add `Stateless.Runtime.asmdef`. |
| No automated tests | Must add | Test Framework 1.5.1 is installed but there are zero NUnit tests. |

### 1.2 Scenes, prefabs, materials

| Asset | Verdict |
|---|---|
| `Scenes/JunctionRoom.unity` | Keep unchanged as regression. It is gray-box primitives with flat URP Lit materials, one directional light, no Volume, no live wire object. Its puzzle logic is rebuilt (and extended) as Chamber 5. |
| `Scenes/ArtTest.unity`, `TestRoom.unity`, `SampleScene.unity` | Ignore. Remove `SampleScene` from Build Settings in T27. |
| `Prefabs/Crate.prefab` | Reuse the component setup (mass 100, 1.95 m box, rotation frozen, `CrateFriction` material). New prefab `Crate_Rail` copies those values and swaps the mesh. |
| `Materials/Mat_*.mat` | Keep for JunctionRoom. Wing_A uses the new library in `Assets/Art/Materials/`. |
| `Settings/PC_RPAsset` + `PC_Renderer` | Reuse. Already Forward+ with an SSAO feature (intensity 0.4, radius 0.3), HDR on, MSAA off, 4 cascades, shadow distance 50. T08 retunes them. |
| `Assets/Screenshots/`, `Screenshots/` | Reference only. New captures go to `Screenshots/WingA/` (outside `Assets`, no import cost). |

### 1.3 Character and animation assets

| Asset | Finding | Verdict |
|---|---|---|
| `Art/Models/Robot/Robot_Base.fbx` | Meshy-generated, white/lavender EVE-style robot matching `Concept_Robot_EVEstyle_v2.png`. Its `.meta` has `animationType: 3` (Humanoid), avatar created from the model. `Robot_Walking/Running.fbx.meta` show a complete human bone map (Hips, legs, feet, toes, Spine02→Spine, Spine01→Chest, Spine→UpperChest, neck, Head, shoulders, arms, hands; no fingers) and reference Robot_Base's avatar. `Animators/PlayerRobot.controller` already plays the Kevin Iglesias `HumanM@Idle01` and `Jump01` clips on it. | **Player character.** Humanoid-retargetable on paper; T12 asserts `avatar.isValid && avatar.isHuman` in the Editor before anything else builds on it. |
| `Art/Models/Kid/*` | Same pipeline, also Humanoid. | Not used. A human child contradicts nothing in the GDD, but the robot's glowing visor gives a free colour hook for the state language and its hard surfaces match the procedural kit. |
| `Kevin Iglesias/Human Character Dummy` | Clean but generic mannequin; currently `Visual_Solid` in JunctionRoom. | Not used in Wing_A. Emergency fallback only. |
| `Kevin Iglesias/Human Animations` (free Basic Motions 2.4) | Humanoid clips: Idle01/02, Walk01, Run01, Sprint01 (8 directions, in-place and root-motion variants), Jump01 Begin / Fall01 / Land, Turn, Talk, two hand poses. | Source of idle, walk, run, sprint, jump, fall, land. |
| `Animations/Generated/HumanM@Push01.fbx` | Humanoid, clip `Push01`, loop on. | Use for push. |
| `Animations/Generated/HumanM@PickUp01.fbx` | Humanoid import, clip not configured (default meta). | Configure in T13 and use for pickup. |
| `Tools/FalAnimation`, `Tools/MeshyPipeline` | Node scripts that call fal.ai / Meshy cloud APIs (rig + animation ids 261 push, 276 pickup; remesh + rig + walk/run). They need API keys and internet. | Not used by this plan. |
| `Tools/*/.env.local`, `Tools/FalAnimation/node_modules` | **Tracked in git**, and `.env.local` holds API keys. | Flag to the user. T01 untracks them and ignores them; rotating the keys is the user's call. |
| `Art/Concept/*.png` | Robot and kid concepts. | Reference for the robot's materials. |

Why not a new procedural character as the primary: the existing robot already matches the approved concept, already has a valid Humanoid rig, and costs zero modelling time. The risk is retarget quality on an egg-shaped torso (arms clipping the body in idle). T12 has an explicit pass/fail gate, and T15b specifies the fallback in full.

Only the Solid form is rigged. Liquid and Gas are a mesh blob plus particles driven by script (section 5.6).

---

## 2. Art direction

**One paragraph.** A clean, slightly toy-like research lab seen as an open-top diorama: off-white bevelled wall panels on dark trim, cool blue-grey floor tiles, and almost no texture, so that the only saturated colour in any frame is something the player can act on. Shapes are chunky with visible 2–4 cm bevels; light is soft and cool with warm practical strips; emissive accents bloom gently. Everything is built from flat-colour materials on procedurally modelled meshes, so it stays consistent no matter which agent built which piece.

### 2.1 Palette

| Role | Material name | Hex | Metallic / Smoothness | Emission |
|---|---|---|---|---|
| Wall panel | `M_Wall` | `#D9DEE4` | 0 / 0.35 | – |
| Trim, frames, skirting | `M_Trim` | `#2B3440` | 0.3 / 0.45 | – |
| Floor tile | `M_Floor` | `#3A4553` | 0.1 / 0.40 | – |
| Floor tile alternate | `M_FloorAlt` | `#445062` | 0.1 / 0.40 | – |
| Bare metal | `M_Metal` | `#8A94A3` | 0.9 / 0.55 | – |
| Door slab | `M_Door` | `#56616F` | 0.6 / 0.50 | – |
| Glass | `M_Glass` | `#BFE9F5`, alpha 0.18 | 0 / 0.95 | – (Transparent) |
| Hazard stripe yellow | `M_Hazard` | `#F2C230` | 0 / 0.30 | – |
| **Solid** accent (plates, crates, rails, fuse) | `M_AccentSolid` | `#FF9B2F` | 0 / 0.40 | enabled, black by default |
| Crate body | `M_Crate` | `#E88A2A` | 0.1 / 0.35 | – |
| **Liquid** accent (slots, basins, drains) | `M_AccentLiquid` | `#25C8F2` | 0 / 0.50 | enabled, black by default |
| **Gas** accent (vents, levers, fans) | `M_AccentGas` | `#B68CFF` | 0 / 0.45 | enabled, black by default |
| Heater coil | `M_Heater` | `#FF3B30` | 0.5 / 0.4 | `#FF3B30` × 3.0 |
| Cooling grate | `M_Cooler` | `#9FE8FF` | 0.3 / 0.6 | `#9FE8FF` × 2.0 |
| Live wire | `M_Electric` | `#FFE14A` | 0 / 0.5 | `#FFE14A` × 4.0 |
| Signal off | `M_SignalOff` | `#3B4350` | 0 / 0.4 | enabled, black |
| Signal on (emission colour written by script) | – | `#4DFF9A` | – | × 3.0 |
| Practical light strip | `M_LightWarm` | `#FFF2D6` | 0 / 0.5 | `#FFF2D6` × 4.0 |
| Console screen | `M_Screen` | `#0F2A33` | 0 / 0.8 | `#25C8F2` × 1.5 |
| Robot shell / joints / visor | `M_RobotShell`, `M_RobotJoint`, `M_RobotVisor` | `#F2F2F7`, `#3A3560`, `#0B1020` | 0.1/0.7, 0.4/0.5, 0/0.9 | visor `#39E6FF` × 3.0 (fallback robot only) |
| Liquid form | `M_PlayerLiquid` | `#25C8F2`, alpha 0.78 | 0 / 0.95 | `#0E6F8F` × 0.6 (Transparent) |
| Gas form | `M_PlayerGas` | `#D9CCFF`, alpha 0.35 | 0 / 0.2 | `#B68CFF` × 0.8 (Transparent) |
| Void / backdrop | `M_Void` | `#0C1016` | Unlit | – |

All are `Universal Render Pipeline/Lit` unless noted. "Enabled, black by default" means the `_EMISSION` keyword is on and `_EmissionColor` is black, so a `MaterialPropertyBlock` can light a single renderer.

### 2.2 Lighting (realtime, no bake)

Baking is rejected: agents cannot review a lightmap bake reliably, and chambers are re-instantiated at runtime on reset, which would drop their lightmaps.

- **Key**: Directional, rotation (52, 205, 0) (points north and down, slightly toward −X, so the wall faces the camera sees are lit). Colour `#FFF1DE`, intensity 1.3, soft shadows, strength 0.75.
- **Fill**: Directional, rotation (35, 20, 0), colour `#7FA6FF`, intensity 0.25, no shadows.
- **Ambient**: Gradient. Sky `#6B7A94`, equator `#474F60`, ground `#23262E`.
- **Fog**: Linear, colour `#0C1016`, start 28, end 70. Camera clear: solid colour `#0C1016`.
- **Void plane**: one 200 × 200 quad at y = −0.6 with `M_Void`, so nothing looks like it floats over a skybox.
- **Practicals**: every `WallLight` prop carries a Point light, colour `#FFF2D6`, intensity 2.5, range 7, no shadows. 4–6 per chamber.
- **Accent lights**: every active puzzle element carries a small Point light in its accent colour, intensity 2.0, range 3, no shadows, enabled only while the element is "on".
- **URP asset** (`PC_RPAsset`): MSAA 4x, HDR on, main-light shadow resolution 4096, shadow distance 45, 2 cascades, soft shadows on, additional lights per pixel (Forward+ is already set on `PC_Renderer`).
- **SSAO** (existing renderer feature on `PC_Renderer`): intensity 1.0, radius 0.4, direct lighting strength 0.35, downsample off, after-opaque off.

### 2.3 Post-processing

One global Volume, profile `Assets/Settings/WingA_PostFX.asset`, on the `LightingRig` prefab. Camera: Post Processing on, anti-aliasing None (MSAA does the work).

| Override | Values |
|---|---|
| Tonemapping | Neutral (ACES desaturates the accent hexes too much) |
| Bloom | threshold 0.95, intensity 0.8, scatter 0.6, high quality filtering on |
| Color Adjustments | post exposure +0.15, contrast +10, saturation +6 |
| Vignette | intensity 0.25, smoothness 0.45, colour black |
| Everything else | off (no motion blur, depth of field, film grain, chromatic aberration) |

### 2.4 Material rules

1. No textures on environment or puzzle meshes. Detail comes from bevels, inset seams and separate material slots.
2. A mesh uses only material names from the table in 2.1. Blender material slot name = Unity material asset name.
3. Bevel every hard edge that the camera can see: 0.02 m on structure, 0.03–0.04 m on puzzle objects, 2 segments, then weighted normals.
4. Emission above × 1.0 is reserved for things that carry gameplay meaning or are light fixtures.

### 2.5 Readability rules

1. **Walls and floors are neutral.** Only `M_Wall`, `M_Trim`, `M_Floor*`, `M_Metal`, `M_Glass` may cover large areas.
2. **Colour = which state acts on it.** Orange = Solid (weight, push, carry). Cyan = Liquid (flow under, fill). Violet = Gas (float through, reach).
3. **Hazards add red or a yellow/dark chevron border** on top of the state colour of the state they threaten: drain = cyan grate inside a chevron border; heater = red coils; live wire = yellow arcs; fan draft = white streaks with a violet housing.
4. **Signals are visible.** Every source is connected to what it drives by a floor cable strip (`CableStrip`) that is dark when off and green `#4DFF9A` when on. Every exit door has one indicator lamp per condition above it.
5. **Doors**: yellow/dark hazard chevrons on the slab, so every exit reads the same from across a room.
6. **Player always pops**: white robot / cyan blob / violet cloud against the dark floor. Never place cyan or violet floor decoration larger than 0.3 m.
7. Signage is modelled geometry (Blender text converted to mesh): the numerals 1, 2, 3 with a state icon next to the first object that needs that state, plus `SPACE`, `E`, `Q`, `R`.

Optional reference images the user could generate with Higgsfield (not required by any ticket): (a) a 3/4 top-down "clean sci-fi lab diorama, off-white panels, dark blue-grey floor, orange/cyan/violet accents" mood shot; (b) orthographic sheet of the robot front/side/back; (c) close-ups of a pressure plate, a liquid basin and a vent in the three accent colours.

---

## 3. The scene — puzzle design

One scene, `Assets/Scenes/Wing_A.unity`. Arc: chambers 1–3 teach one state each (onboarding), chamber 4 combines all three around a carried object, chamber 5 is the Junction Room finale with an ordering trap. Mechanics deliberately left out of this scene: fragile glass floor, fall damage, Liquid freezing on cooling vents, the fan's Liquid "shortcut" (the GDD itself flags it as unconfirmed; here fans affect Gas only).

Interaction rules used in this scene (GDD section 3, with the deviations above):

| Element | Solid | Liquid | Gas |
|---|---|---|---|
| Pressure plate | presses (also a crate) | nothing | nothing |
| Crate | pushes it | nothing | nothing |
| Liquid slot | blocked | passes, carries a held object | blocked |
| Gas vent | blocked | blocked | passes |
| Liquid socket | nothing | fills it (latches) | nothing |
| Fuse + fuse socket | E picks up, Q seats | carries, Q seats | cannot carry (drops on shift) |
| Lever | any state that can reach it | same | same |
| Fan draft | nothing | nothing | pushed at 46 m/s² |
| Heater coil | death → respawn | forced → Gas | nothing |
| Cooling grate | nothing | nothing | forced → Liquid |
| Live wire | nothing | forced → Gas | nothing |
| Floor drain | nothing | death → respawn | nothing |

Common to every chamber: `Checkpoint` trigger centre (0, 1.5, −1.25), size (4, 3, 1.5); spawn point local (0, 0.1, −1.5). Exit door in the north wall at x = 0, a `SlidingDoor` with `slideDistance = −3.05` (sinks into the floor). `R` resets the chamber.

Map legend: `##` wall, `GG` glass wall, `DD` exit door, `SL` liquid slot, `VV` gas vent, `. ` floor, `CK` checkpoint.

### 3.1 Chamber 1 — Intake (Solid: weight and push), D = 10

```
x: +6                      -6
   ########DDDDDDDD########   z = -10
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . CCCC==========PPPPPP|   z -5..-4   (rail row)
   |. . CCCC==========PPPPPP|   z -4..-3
   |. . . . . . . . . . . . |
   |. . . . . CK. . . . . . |
   |. . . . . . . . . . . . |
   ##########################   z = 0
   CC crate   == rail   PP plate
```

| Object | Prefab | Local position | Notes |
|---|---|---|---|
| `Plate_1` | `PressurePlate` | (−4.2, 0, −4) | trigger 2.4 × 1.0 × 2.4, spans x ∈ [−5.4, −3.0] |
| `Crate_1` | `Crate_Rail` | (3.0, 0.975, −4) | `CrateRail` axis (−1, 0, 0), min 0, max 7.7 → centre x ∈ [−4.7, 3.0] |
| Rail visuals | `Rail_2m` × 4 | x = 2, 0, −2, −4 at z = −4 | no colliders |
| `Gate_Exit_1` | `SignalGate` (All) | (0, 0, −9) | sources [`Plate_1`], consumers [`Door_1`, `Lamp_1A`] |
| `Cable_1` | `CableStrip` | from (−4.2, −5.3) north to (−4.2, −9.2), then to (−1.5, −9.2) | source `Plate_1` |
| Sign "1" + weight icon | `Sign_1` | (4.5, 2.2, −9.74), facing south | |

- **Solution**: stand on the +X side (screen-left) of the crate and walk −X (screen-right) into it; it slides along the rail and stops at the wall, fully on the plate. Plate on → door opens → walk through.
- **Teaches**: plates need weight; you are weight; a crate can replace you.
- **Why a cold player gets it**: the plate is the only orange floor object and the cable from it runs to the door. Standing on it opens the door (visible, audible) and stepping off closes it before the door can be reached (nearest plate point to the door is 5.7 m; the door collider is back 0.33 s after release). The crate is the only other orange object and sits on a rail that ends on the plate.
- **Failure states**: none that need a reset. The rail removes diagonal and corner traps; pushing the crate back is possible from its −X face until it reaches the wall end, where it is already on the plate.
- **Design note**: intentionally a one-idea room. It is the tutorial for the verb that chamber 5 turns into a trap.

### 3.2 Chamber 2 — Seepage (Liquid: slot, socket, drain), D = 12

```
x: +6                      -6
   ########DDDDDDDD########   z = -12
   |. . . . . . . . . . . . |   -12..-11  (open passage north of the gutter)
   |. . . . . . . . . . . . |   -11..-10
   |. . . . . DR. . . . . . |   -10..-9
   |. . . . . DR. . . OOOO. |   -9..-8
   |. . . . . DR. . . OOOO. |   -8..-7
   |. . . . . DR. . . . . . |   -7..-6
   GGGGSLSL########GGGGGGGG   z = -6  divider (full height)
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . CK. . . . . . |
   |. . . . . . . . . . . . |
   (south wall belongs to chamber 1)
   DR drain gutter   OO liquid socket
```

| Object | Prefab | Local position | Notes |
|---|---|---|---|
| Divider at z = −6 | modules, listed from screen-left to screen-right: `Wall_Glass_2m` x = 5, `Wall_Slot_2m` x = 3, `Wall_2m` x = 1, `Wall_2m` x = −1, `Wall_Glass_2m` x = −3, `Wall_Glass_2m` x = −5 | z = −6 | slot opening x ∈ [2.2, 3.8] |
| `Drain_2` | `FloorDrain` | centre (0.5, 0, −8.125) | trigger 1.0 × 0.4 × 3.75 → x ∈ [0, 1], z ∈ [−10, −6.25]; three `Drain` grate meshes end to end |
| `Socket_2` | `LiquidSocket` | (−4, 0, −8) | trigger 1.8 × 0.6 × 1.8, latching |
| `Gate_Exit_2` | `SignalGate` (All) | (0, 0, −11) | sources [`Socket_2`], consumers [`Door_2`, `Lamp_2A`] |
| `Cable_2` | `CableStrip` | (−4, −9.1) → (−4, −11.2) → (−1.5, −11.2) | source `Socket_2` |
| Sign "2" + droplet | `Sign_2` | (3, 1.6, −5.74), facing south, above the slot | |

- **Solution A (liquid only)**: 2 → flow under the slot at x = 3 → go north past z = −10 → toward −X → back south into the basin. Socket latches → door opens.
- **Solution B (reasoned)**: 2 → under the slot → 1 (there is headroom north of the divider) → walk straight across the drain as Solid → 2 on the basin.
- **Teaches**: Liquid fits where Solid cannot; Liquid fills cyan basins; drains kill Liquid only; you cannot re-solidify inside a slot (the fit check refuses, with feedback).
- **Why a cold player gets it**: the basin and its cable to the door are visible through the glass before anything is attempted; the slot is the only opening and carries the "2" sign and cyan chevrons; the drain has a chevron border and a visible suction swirl.
- **Failure states**: Liquid on the drain → death message "DOWN THE DRAIN", respawn at the checkpoint as Solid (objects untouched). Nothing can soft-lock.

### 3.3 Chamber 3 — Updraft (Gas: rise, vent, draft, condensation), D = 12

```
x: +6                      -6
   ########DDDDDDDD########   z = -12
   |. LVLV. . . . . . . . . |   -12..-11   LV = pedestal (top y 2.5) with lever
   |. LVLV. . . . . . . . . |   -11..-10
   |. . . . . . . . . . . . |   -10..-9
   |. . FFFFFF. . . . . . . |   -9..-8     FF = fan draft column over cooling grate
   |. . FFFFFF. . . . . . . |   -8..-7
   |. . FFFFFF. . . . . . . |   -7..-6
   |. . . . . . . . . . . . |   -6..-5
   ########VVVV############   z = -5  divider (full height, vent high up)
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . CK. . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
```

| Object | Prefab | Local position | Notes |
|---|---|---|---|
| Divider at z = −5 | `Wall_2m` at x = 5, 3, −1, −3, −5 and `Wall_Vent_2m` at x = 1 | z = −5 | vent opening x ∈ [0.2, 1.8], y ∈ [2.6, 3.8]; no floor-level opening |
| `Pedestal_3` | `Pedestal_2` | (4, 0, −10.75) | 2 × 2.5 × 2 block, BoxCollider |
| `Lever_3` | `Lever` | (4, 2.5, −10.75) | trigger centre local (0, 0.7, 0), size 1.6 × 1.4 × 1.6, latching |
| `Fan_3` | `CeilingFan` | (3, 4.0, −8) | `DraftZone` box centre (3, 2, −8), size 3 × 4 × 3 → x ∈ [1.5, 4.5], z ∈ [−9.5, −6.5]; direction down, always running |
| `Cooler_3` | `CoolingGrate` | (3, 0, −8) | trigger 3 × 0.6 × 3 |
| `Gate_Exit_3` | `SignalGate` (All) | (0, 0, −11) | sources [`Lever_3`], consumers [`Door_3`, `Lamp_3A`] |
| `Cable_3` | `CableStrip` | (2.9, −10.75) → (2.9, −11.4) → (1.5, −11.4) | source `Lever_3` |
| Signs "3" + cloud, "SPACE ▲" | `Sign_3`, `Sign_Space` | (1, 1.6, −4.74) and (−1, 1.6, −4.74), facing south | |

- **Solution**: 3 → hold Space → drift through the vent → go around the draft column (north of z = −9.9, or through the gap between the column and the +X wall) → touch the lever on the pedestal → door opens → sink and leave.
- **Teaches**: Gas rises only while Space is held; vents are Gas doors; a draft overpowers Gas; a cooling grate condenses Gas to Liquid.
- **Why a cold player gets it**: the south half is a sealed box whose only opening is the violet-framed vent with "3" and "SPACE ▲" under it. In the north half the straight line from the vent to the lever passes through the draft, so most players blunder into it once: they are slammed onto the frosty grate and become a puddle, unharmed, one metre from where they can try again.
- **Failure states**: none. Condensed Liquid just slides off the grate and shifts again.

### 3.4 Chamber 4 — Relay (carry + heater: all three states), D = 12

```
x: +6                      -6
   ########DDDDDDDD########   z = -12
   |. . FSFS. . . . G. . LE. |  -12..-11   FS fuse socket (wall box), LE lever
   |. . . . . . . . G. FU. . |  -11..-10   FU fuse on plinth
   |. . . . . . . . G. . . . |  -10..-9    cage interior x -5.75..-2.25
   |. . . . . . . . G. . . . |  -9..-8
   |. . . . . . . . VVVVSLSL|   z = -8  cage south wall: vent (x -4..-2), slot (x -6..-4)
   |. . . . . . . . . HHHHHH|   -8..-7     HH heater strip
   |. . . . . . . . . HHHHHH|   -7..-6
   |. . . . . . . . . HHHHHH|   -6..-5 (to z -5.35)
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . CK. . . . . . |
   |. . . . . . . . . . . . |
   G = glass cage wall at x = -2
```

| Object | Prefab | Local position | Notes |
|---|---|---|---|
| Cage south wall z = −8 | `Wall_Slot_2m` at x = −5, `Wall_Vent_2m` at x = −3 | | slot x ∈ [−5.8, −4.2]; vent x ∈ [−3.8, −2.2], y ∈ [2.6, 3.8] |
| Cage inner wall x = −2 | `Wall_Glass_2m` at z = −9 and z = −11, yaw 90° | | `Pillar` at (−2, 0, −8) |
| `Heater_4` | `HeaterCoil` | centre (−4.675, 0, −6.55) | trigger 2.15 × 0.5 × 2.4 → x ∈ [−5.75, −3.6], z ∈ [−7.75, −5.35]; starts active |
| `Lever_4` | `Lever` | (−4.5, 0, −11.2) | trigger centre local (0, 1, 0), size 1.2 × 2 × 1.0, latching |
| `Gate_Heater_4` | `SignalGate` (All) | (−4.5, 0, −11.6) | sources [`Lever_4`], consumers [`Heater_4`]; `Heater_4.invertPower = true` (powered = off) |
| `Plinth_4` | `Plinth` | (−3.6, 0, −10.2) | 0.6 × 0.5 × 0.6, BoxCollider. Deliberately ≥ 1.9 m from every spot outside the cage: `PlayerCarry` pickup range is 1.8 m and ignores walls |
| `Fuse_4` | `Fuse` | (−3.6, 0.75, −10.2) | `Carryable` |
| `FuseSocket_4` | `FuseSocket` | (3, 0, −11.0) | trigger centre local (0, 1, 0), size 2 × 2 × 1.5; wall box at local (0, 0, −0.74); latching |
| `Gate_Exit_4` | `SignalGate` (All) | (0, 0, −11) | sources [`FuseSocket_4`], consumers [`Door_4`, `Lamp_4A`] |
| `Cable_4A` | `CableStrip` | (−4.5, −11.5) → (−5.5, −11.5) → (−5.5, −8.3) (inside the cage, ends at the slot) | source `Lever_4`; shows lever → heater |
| `Cable_4B` | `CableStrip` | (2.0, −11.5) → (1.5, −11.5) | source `FuseSocket_4` |
| Signs "E", "Q" | `Sign_E`, `Sign_Q` | (−3.6, 1.6, −11.74) inside the cage on the north wall behind the plinth, facing south; (3, 2.4, −11.74) above the fuse box | |

- **Intended solution**: 3 → rise → through the cage vent → touch the lever (heater off, latched) → 1 inside the cage → E on the fuse → 2 (fuse floats on the puddle) → out under the slot → 1 → walk to the fuse socket → Q → door opens.
- **Why it has to be reasoned**: the fuse is visible behind glass with two ways in. The slot is the obvious Liquid route, but the heater at its mouth evaporates Liquid (and the resulting Gas cannot fit the slot). The vent lets Gas in, but Gas cannot pick up or carry. So the player must find what Gas can do inside (the lever), then come back to the Solid and Liquid verbs. No single state solves it and standing still cycling 1/2/3 achieves nothing.
- **Valid alternatives**: after the lever, leave as Gas and re-enter as Liquid, then go Solid inside. Or skip the lever: enter as Gas, pick the fuse up as Solid, exit as Liquid, get evaporated on the heater, which drops the fuse in the slot mouth; it can be reached again from inside the cage. Both are acceptable.
- **Teaches**: only Solid picks up; Liquid carries under slots; Gas drops things; hazards can be switched; heaters kill Solid and evaporate Liquid.
- **Failure states**: Solid on the live heater → death, respawn at the checkpoint (lever state kept). Fuse dropped on a live heater strip → still recoverable by pulling the lever, then walking over the cold strip. `R` resets everything.
- **Why a cold player gets it**: orange fuse and orange-lit empty fuse box by the door (same shape); "E" sign at the fuse; red glowing coil across the cyan slot; violet vent directly beside it; the cable from the lever runs to the slot/heater.

### 3.5 Chamber 5 — Junction (finale: order matters), D = 16

```
x: +6                      -6
   ########DDDDDDDD########   z = -16   blast door, three lamps above it
   |. . . . . . . . . . . . |   antechamber
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |   -11..-10
   ########. . . . ########   z = -10
   |LFLFLFLFVSFAFAFAG WWWWWW|   -10..-9    WW live wire strip (z -9.7..-9.2)
   |LFLFLVLFVSFAFAFAG . OO. |   -9..-8     VS vent + shutter in the loft's corridor-side wall
   |LFLFLFLF# FAFAFAG . OO. |   -8..-7     FA fan draft column, OO liquid socket
   |LFLFLFLF# . . . G . . . |   -7..-6     LF loft (floor y 2.5), LV lever
   GGGGGGGG. . . . SLSL####   z = -6
   |. . . . . . . . . . . . |
   |. . . . . . . . . . . . |
   |. . PPPPPP======CCCC. . |   -4..-2    rail at z = -3: plate at +X (screen-left), crate starts at -X
   |. . . . . . . . . . . . |
   |. . . . . CK. . . . . . |
   |. . . . . . . . . . . . |
```

Rooms: yard z ∈ [0, −6]; circuit room x ∈ [−6, −2], z ∈ [−6, −10]; loft x ∈ [2, 6], z ∈ [−6, −10]; corridor x ∈ [−2, 2], z ∈ [−6, −10]; antechamber z ∈ [−10, −16].

| Object | Prefab | Local position | Notes |
|---|---|---|---|
| Wall line z = −6 | `Wall_2m` x = −5, `Wall_Slot_2m` x = −3, `Wall_Glass_2m` x = 3 and x = 5 | | slot x ∈ [−3.8, −2.2]. Corridor mouth x ∈ [−2, 2] open |
| Circuit room corridor-side wall x = −2 | `Wall_Glass_2m` at z = −7 and −9, yaw 90° | | pillars at (−2, 0, −6), (−2, 0, −10) |
| Loft corridor-side wall x = 2 | `Wall_2m` at z = −7, `Wall_Vent_2m` at z = −9, yaw 90° | | vent opening z ∈ [−9.8, −8.2], y ∈ [2.6, 3.8]; pillars at (2, 0, −6), (2, 0, −10) |
| Wall line z = −10 | `Wall_4m` centred x = −4 and x = 4 | | corridor mouth x ∈ [−2, 2] open |
| `LoftBlock_5` | `Loft_35` | (4, 0, −8) | 3.5 × 2.5 × 3.5 block, BoxCollider |
| `Plate_5` | `PressurePlate` | (2.3, 0, −3) | trigger 2.4 × 1.0 × 2.4 → x ∈ [1.1, 3.5] |
| `Crate_5` | `Crate_Rail` | (−2.5, 0.975, −3) | `CrateRail` axis (+1, 0, 0), min 0, max 5.0 → centre x ∈ [−2.5, 2.5]; on the plate once centre x > 0.13 |
| Rail visuals | `Rail_2m` × 3 | x = −2, 0, 2 at z = −3 | |
| `Socket_5` | `LiquidSocket` | (−4, 0, −7.9) | trigger 1.8 × 0.6 × 1.8 → z ∈ [−8.8, −7.0]; latching |
| `Wire_5` | `LiveWire` | (−4, 0, −9.45) | trigger 3.5 × 0.6 × 0.5 → z ∈ [−9.7, −9.2] (0.4 m beyond the socket, so the socket always latches first) |
| `Shutter_5` | `VentShutter` | (1.65, 3.2, −9), yaw 90° | `SlidingDoor`, `slideDistance = −1.3`; covers the loft vent on the corridor side |
| `Fan_5` | `CeilingFan` | (0, 4.0, −8.6) | `DraftZone` box centre (0, 2, −8.6), size 3.5 × 4 × 2.8, direction down; **not running at start** |
| `Lever_5` | `Lever` | (4, 2.5, −8) | trigger centre local (0, 0.7, 0), size 1.6 × 1.4 × 1.6, latching |
| `Gate_Vent_5` | `SignalGate` (All) | | sources [`Socket_5`], consumers [`Shutter_5`] |
| `Gate_Fan_5` | `SignalGate` (All) | | sources [`Plate_5`], consumers [`Fan_5`] (powered = running) |
| `Gate_Blast_5` | `SignalGate` (All) | | sources [`Plate_5`, `Socket_5`, `Lever_5`], consumers [`Door_5`] |
| `Lamp_5A/B/C` | `IndicatorLamp` | (1, 3.4, −15.7), (0, 3.4, −15.7), (−1, 3.4, −15.7) | sources `Plate_5`, `Socket_5`, `Lever_5` (orange / cyan / violet tinted bases) |
| `Cable_5A` | `CableStrip` | (2.3, −4.3) → (2.3, −5.5) → (0.5, −5.5) → (0.5, −8.6) (ends under the fan) | source `Plate_5` |
| `Cable_5B` | `CableStrip` | (0.5, −5.5) → (0.5, −15.5) (continues to the blast door) | source `Plate_5` |
| `Cable_5C` | `CableStrip` | (−1.6, −7.9) → (−1.6, −9.0) (glass side of the corridor, toward the shutter) | source `Socket_5` |

- **Intended solution** (one valid order):
  1. 2 → under the slot at x = −3 → into the basin (circuit latches, shutter opens, lamp B) → slide on into the wire (forced to Gas) → 2 → back out under the slot.
  2. With the crate **off** the plate: 3 → rise in the corridor → through the open shutter into the loft → lever (latches, lamp C) → back out.
  3. 1 → push the crate toward +X (screen-left) along the rail onto the plate (lamp A; the fan starts, which no longer matters) → blast door opens → exit.
- **The trap**: chamber 1 taught "crate on plate first". Here the plate also powers the fan (the cable visibly forks), and the fan's draft pins Gas to the corridor floor below the shutter. A player who places the crate first must notice why the fan started, push the crate back off (the rail allows both directions; both crate faces stay reachable), do the lever, then replace the crate. Either order works; neither works without understanding the wiring.
- **Why it sits between "too sequenced" and "too flexible"**: three conditions, three states, one shared dependency. Nothing is solved by matching one state to one obstacle, and nothing is found by chance because every dependency is drawn on the floor.
- **Bypass checks**: the loft is sealed except for the shutter; the circuit room is sealed except for the slot; the lever is 2.5 m up; Gas cannot press the plate or fill the socket; the plate must stay held, so the crate is required.
- **Failure states**: none that soft-lock. Gas trapped in the circuit room leaves by shifting to Liquid. `R` resets.

### 3.6 Chamber 6 — Exit corridor, D = 6

Side walls at x = ±2 (corridor 4 m wide; the rest of the 12 m width is closed by `Wall_4m` pieces at z = 0 on both sides, which are the north wall of chamber 5 already). `LevelExit` trigger centre (0, 1.5, −3), size 3.5 × 3 × 1. End wall at z = −6 with a `Sign_WingB` and two `WallLight`s. Reaching the trigger shows the end card (section 6.5).

---

## 4. Architecture and contracts

Namespaces: `Stateless.Player`, `Stateless.World`, `Stateless.Cameras` (existing), `Stateless.FX` (new), `Stateless.UI` (new), `Stateless.EditorTools` (Editor), `Stateless.Tests` (tests).

### 4.1 Assemblies, folders, layers

| Path | Purpose |
|---|---|
| `Assets/Scripts/Stateless.Runtime.asmdef` | name `Stateless.Runtime`; references `Unity.InputSystem`, `Unity.RenderPipelines.Core.Runtime`, `Unity.RenderPipelines.Universal.Runtime`, `UnityEngine.UI`; auto-referenced |
| `Assets/Scripts/FX/`, `Assets/Scripts/UI/` | new runtime folders (same asmdef) |
| `Assets/Editor/Stateless.EditorTools.asmdef` | add references `Stateless.Runtime`, `Unity.InputSystem`, `Unity.RenderPipelines.Core.Runtime`, `Unity.RenderPipelines.Universal.Runtime` |
| `Assets/Editor/WingA/` | all builder scripts |
| `Assets/Tests/PlayMode/Stateless.Tests.PlayMode.asmdef` | references `Stateless.Runtime`, `Unity.InputSystem`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner`; `overrideReferences: true` with `nunit.framework.dll`; define constraint `UNITY_INCLUDE_TESTS` |
| `Assets/Art/Materials/` | material library (section 2.1) |
| `Assets/Art/Kit/Structure/`, `Puzzle/`, `Props/`, `VFX/` | FBX from Blender |
| `Assets/Art/Textures/` | procedurally generated VFX textures |
| `Assets/Prefabs/Kit/`, `Puzzle/`, `Chambers/`, `Player/`, `Systems/` | prefabs |
| `Tools/BlenderKit/` | bpy scripts (`kit_common.py`, `build_*.py`), re-runnable |
| `Screenshots/WingA/` | verification captures |

Layers (TagManager): 6 `Player`, 7 `Environment` (walls, floors, blocks: the only layer `CameraOccluderFade` may fade), 8 `Puzzle` (crates, doors, plates, fuse, lever meshes), 9 `Trigger` (every trigger volume). The physics collision matrix is left at default (everything collides). Tag `Player` on the Player root.

### 4.2 Changes to existing classes (additive; JunctionRoom must keep working)

**`Stateless.World.ISignalConsumer`** — new file `Assets/Scripts/World/ISignalConsumer.cs`

```csharp
public interface ISignalConsumer { void SetPowered(bool powered); }
```

**`SignalGate`**
- New field `[SerializeField] private MonoBehaviour[] consumers;` Each element must implement `ISignalConsumer`; others are ignored with one warning.
- `Evaluate` calls `door.SetOpen(result)` as today (if `door != null`) and then `SetPowered(result)` on every consumer. On `OnEnable` (force) consumers are also driven.
- New `public event System.Action<bool> PoweredChanged;`

**`SlidingDoor`** implements `ISignalConsumer` (`SetPowered(b)` → `SetOpen(b)`). New `public bool IsOpen`, `public float Progress` (0–1), `public event System.Action<bool> OpenChanged` (fired when the target changes).

**`DoorSocket`** now `: SignalSource`. `door` becomes optional (null-checked). `Insert` seats the object as today, then calls `SetActive(true)` and, if `door != null`, `door.Open()`. New `public event System.Action Inserted`. The prefab sets `latching = true`.

**`PlayerMotor`** additions
```csharp
public void AddExternalAcceleration(Vector3 worldAccel);   // accumulate; consumed and cleared once per FixedUpdate
public void SetInputOverride(Vector2 worldDirXZ, bool rise); // replaces keyboard move/rise until cleared; worldDirXZ = (world x, world z), normalised or zero
public void ClearInputOverride();
public void QueueJump();
public void Teleport(Vector3 worldPosition);                // rb.position + transform.position, zero velocity
public Vector3 Velocity { get; }                            // rb.linearVelocity
public event System.Action<float> Landed;                   // downward speed (positive) on the tick IsGrounded becomes true
public bool InputEnabled { get; set; } = true;              // false: move input reads as zero, jump/rise ignored
```
External acceleration applies **in the Gas branch only**: after drag, `v += ext * dt`; the speed clamp becomes `maxSpeed * 2.5` on any tick where `ext != 0`, otherwise `maxSpeed` as today. Solid and Liquid ignore it.

**`PlayerStateMachine`** additions: `public event System.Action<MatterState> SwitchRefused;` (fired where the "Not enough room" log is), `public bool InputEnabled { get; set; } = true;` (keyboard 1/2/3 ignored when false; `TrySwitch`/`ForceSwitch` still work), `public event System.Action<MatterState, MatterState, bool> StateChangedDetailed;` (prev, next, forced).

**`PlayerCarry`**: `TryPickup()`, `TryApply()`, `Drop()` become public and return `bool`. New `public Carryable Held`, events `PickedUp(Carryable)`, `Dropped(Carryable)`, `Applied(Carryable, DoorSocket)`, and `public bool InputEnabled { get; set; } = true;`.

**`SolidVisualController`**: also sets Animator `Grounded` (bool), `VerticalSpeed` (float), `Carrying` (bool), fires trigger `PickUp` on `PlayerCarry.PickedUp`, trigger `Land` on `PlayerMotor.Landed`. Implements `OnAnimatorIK`: while carrying, both hand IK targets = held object position ± `transform.right * 0.14`, weight eased to 1 at rate 10; eased to 0 otherwise.

**`LevelExit`**: `public event System.Action Reached;` fired once; log text becomes "[WingA] ESCAPED".

### 4.3 `PlayerTriggerZone` (abstract) — `Assets/Scripts/World/PlayerTriggerZone.cs`

Base for zones that act on the player continuously. Requires a trigger `Collider`. Tracks the `PlayerStateMachine` inside using `OnTriggerEnter/Exit` plus the same `bounds.Intersects` guard as `LiquidSocket` (a missed exit event must not leave it stuck). Calls `protected abstract void TickPlayer(PlayerStateMachine player, float dt)` every `FixedUpdate` while the player is inside. Exposes `protected PlayerStateMachine Player`.

### 4.4 `HazardZone : PlayerTriggerZone, ISignalConsumer` — `Assets/Scripts/World/HazardZone.cs`

One class, four prefabs (heater, cooling grate, live wire, drain).

| Serialized field | Type | Meaning |
|---|---|---|
| `convert` | bool | if true, a player in `convertFrom` is `ForceSwitch`ed to `convertTo` |
| `convertFrom`, `convertTo` | MatterState | |
| `killSolid`, `killLiquid`, `killGas` | bool | matching state → `PlayerRespawn.Kill(deathMessage)` |
| `deathMessage` | string | shown on the HUD |
| `startActive` | bool | default true |
| `invertPower` | bool | if true, `SetPowered(true)` turns the zone **off** |

Public: `bool IsActive`, `event Action<bool> ActiveChanged`, `event Action<MatterState, MatterState> Converted`, `event Action Killed`, `void SetPowered(bool)`. Kill takes priority over convert. Inactive zones do nothing.

| Prefab | convert | kill | message |
|---|---|---|---|
| `HeaterCoil` | Liquid → Gas | Solid | "INCINERATED" |
| `CoolingGrate` | Gas → Liquid | – | – |
| `LiveWire` | Liquid → Gas | – | – |
| `FloorDrain` | – | Liquid | "DOWN THE DRAIN" |

### 4.5 `DraftZone : PlayerTriggerZone, ISignalConsumer` — `Assets/Scripts/World/DraftZone.cs`

Fields: `Vector3 localDirection = (0, −1, 0)`, `float gasAcceleration = 46`, `bool startRunning = true`, `bool invertPower = false`. Public: `bool IsRunning`, `event Action<bool> RunningChanged`, `SetPowered(bool)`. `TickPlayer`: if running and the player is Gas, `motor.AddExternalAcceleration(transform.TransformDirection(localDirection).normalized * gasAcceleration)`.

### 4.6 `CrateRail` — `Assets/Scripts/World/CrateRail.cs`

On the crate, next to `PushableCrate`. Fields: `Vector3 worldAxis` (unit, cardinal), `float minOffset`, `float maxOffset` (metres along the axis from the start position). `Awake`: stores the start position, sets Rigidbody constraints to freeze rotation plus the horizontal position axis perpendicular to `worldAxis`. `FixedUpdate`: if the offset is outside [min, max], clamp `rb.position` and zero the velocity component along the axis. No physical end stops, so both crate faces always stay reachable.

### 4.7 `SignalLamp` — `Assets/Scripts/World/SignalLamp.cs` (implements `ISignalConsumer`)

Fields: `SignalSource source` (optional; if set, the lamp follows it directly), `Renderer[] renderers`, `Color offEmission = black`, `Color onEmission = #4DFF9A × 3`, `Light accentLight` (optional), `float rate = 10`. Eases `_EmissionColor` via `MaterialPropertyBlock` and toggles the light. Used by `IndicatorLamp`, `CableStrip` (one `SignalLamp` on the strip root listing all segment renderers), plate pads, basins.

### 4.8 Systems

**`ChamberManager`** — `Assets/Scripts/World/ChamberManager.cs`, one instance on `Systems`.
```csharp
[System.Serializable] public class Slot { public GameObject prefab; public GameObject instance; public Vector3 spawnLocal = new Vector3(0, 0.1f, -1.5f); }
[SerializeField] Slot[] chambers; [SerializeField] PlayerStateMachine player; [SerializeField] Key resetKey = Key.R;
public static ChamberManager Instance { get; }
public int CurrentIndex { get; }
public void SetCurrent(int index);            // called by Checkpoint
public Vector3 CurrentSpawnWorld { get; }
public void RespawnPlayer();                  // PlayerCarry.Drop(); ForceSwitch(Solid); motor.Teleport(spawn)
public void ResetCurrentChamber();            // Drop(); record instance pos/rot; Destroy(instance); Instantiate(prefab, pos, rot); then RespawnPlayer()
public event System.Action<int> ChamberChanged; public event System.Action<int> ChamberReset;
```
`R` calls `ResetCurrentChamber()`. Chambers must not reference objects outside their own prefab.

**`Checkpoint`** — trigger, field `int chamberIndex`; on player enter calls `ChamberManager.Instance.SetCurrent(chamberIndex)`.

**`PlayerRespawn`** — `Assets/Scripts/Player/PlayerRespawn.cs` on the Player. `public void Kill(string message)`: ignored if already dying; sets `InputEnabled = false` on motor, state machine and carry; fires `Died(message)`; after 0.8 s calls `ChamberManager.Instance.RespawnPlayer()`, re-enables input, fires `Respawned`. `public bool IsDying`.

### 4.9 Editor builder API — `Assets/Editor/WingA/WingAKit.cs`

```csharp
public static class WingAKit {
  public static GameObject Place(string prefabName, Transform parent, Vector3 localPos, float yaw = 0f, string name = null); // loads Assets/Prefabs/{Kit|Puzzle}/<prefabName>.prefab, PrefabUtility.InstantiatePrefab
  public static T Place<T>(string prefabName, Transform parent, Vector3 localPos, float yaw = 0f, string name = null) where T : Component;
  public static void SetRef(Object target, string field, Object value);
  public static void SetRefs(Object target, string arrayField, params Object[] values);
  public static void SetValue(Object target, string field, object value);       // bool, int, float, Vector3, Color, enum
  public static GameObject Trigger(string name, Transform parent, Vector3 localCenter, Vector3 size); // BoxCollider isTrigger, layer Trigger
  public static GameObject Shell(Transform root, float depth, bool includeSouthWall);  // floor tiles + collider, side walls, north wall with door frame, pillars, ceiling collider, Checkpoint
  public static SlidingDoor ExitDoor(Transform root, float depth);                     // BlastDoor in the north frame, slideDistance -3.05
  public static SignalGate Gate(Transform root, string name, SignalGate.Mode mode, SignalSource[] sources, params MonoBehaviour[] consumers);
  public static GameObject Cable(Transform root, string name, SignalSource source, params Vector2[] xzPoints); // CableStrip along axis-aligned polyline
  public static void SavePrefab(GameObject root, string path);                          // SaveAsPrefabAsset then DestroyImmediate
}
```
Every chamber builder is `public static class ChamberNBuilder { [MenuItem("Stateless/Build/Chamber N")] public static void Build(); }` and writes `Assets/Prefabs/Chambers/<name>.prefab`. Agents run it with `script eval` → `Stateless.EditorTools.ChamberNBuilder.Build()`.

### 4.10 Puzzle prefab contracts (`Assets/Prefabs/Puzzle/`)

Root pivot is on the floor at the element's centre unless stated. Trigger colliders are on layer `Trigger`; solid parts on `Puzzle`.

| Prefab | Root components | Children | Defaults |
|---|---|---|---|
| `PressurePlate` | `PressurePlate` (not latching), BoxCollider trigger centre (0, 0.5, 0) size (2.4, 1.0, 2.4), `SignalLamp` (source = self) | `Base` mesh, `Pad` mesh (field `pad`), accent Light | `padDepression` 0.09 |
| `Crate_Rail` | Rigidbody (mass 100), BoxCollider 1.95³ with `CrateFriction`, `PushableCrate`, `CrateRail` | `Mesh` | pivot at cube centre |
| `LiquidSocket` | `LiquidSocket` (latching), BoxCollider trigger centre (0, 0.3, 0) size (1.8, 0.6, 1.8) | `Basin` mesh, `Fill` mesh (field `fillRenderer`), accent Light | filled colour `#25C8F2` |
| `Fuse` | Rigidbody (mass 2, linear damping 1), CapsuleCollider, `Carryable` | `Mesh` | layer `Puzzle` |
| `FuseSocket` | `DoorSocket` (latching), BoxCollider trigger centre (0, 1, 0) size (2, 2, 1.5) | `Box` mesh at local (0, 0, −0.74) | `seatOffset` (0, 1.2, −0.62) |
| `Lever` | `ReleaseLever` (latching), BoxCollider trigger (set per instance) | `Base` mesh, `HandlePivot/Handle` (field `handle`) | `pulledEuler` (55, 0, 0) |
| `CeilingFan` | `DraftZone`, BoxCollider trigger (set per instance, in root-local space with the root at ceiling height), `FanSpinner` | `Housing`, `Blades`, `Streaks` particle system | |
| `HeaterCoil`, `CoolingGrate`, `LiveWire`, `FloorDrain` | `HazardZone` per 4.4, BoxCollider trigger (size set per instance) | mesh, particle systems, accent Light | |
| `BlastDoor` | `SlidingDoor` (`slideDistance` −3.05, `openDuration` 1.1), BoxCollider 1.96 × 3.0 × 0.3 | `Mesh` | pivot at slab centre; placed at y = 1.5 |
| `VentShutter` | `SlidingDoor` (`slideDistance` −1.3, `openDuration` 0.6), BoxCollider 1.7 × 1.3 × 0.2 | `Mesh` | pivot at centre |
| `IndicatorLamp` | `SignalLamp` | `Base`, `Dome`, Light | |
| `CableStrip` | `SignalLamp` | generated `Cable_1m` segments | built by `WingAKit.Cable` |
| `Checkpoint` | `Checkpoint`, BoxCollider trigger | – | |

### 4.11 Player prefab — `Assets/Prefabs/Player/Player.prefab`

Root `Player` (layer `Player`, tag `Player`): Rigidbody, CapsuleCollider, `PlayerMotor`, `PlayerStateMachine` (liquid `colliderRadius` 0.30, `colliderHeight` 0.60; other tuning identical to JunctionRoom's serialized values), `PlayerCarry` (`liquidHeightOffset` 0.35), `PlayerRespawn`, `StateTransitionFx`, `PlayerAudio`.
Children: `Visual_Solid` (robot, `Animator`, `SolidVisualController`), `Visual_Liquid` (`LiquidVisual`), `Visual_Gas` (`GasPuffVisual` + particles), `FX` (transition particle systems).

### 4.12 Scene root layout of `Wing_A.unity`

```
Player                     (prefab instance, world (0, 0.1, -1.5))
Main Camera                (Camera, AudioListener, FollowCamera, CameraOccluderFade, URP camera data)
LightingRig                (prefab: Key, Fill, Global Volume, Void plane)
Systems                    (ChamberManager, SfxPlayer)
HUD                        (prefab: Canvas, StateHud, ScreenFader)
Chamber_01_Intake ... Chamber_06_Exit   (six prefab instances as scene roots)
```

---

## 5. Asset list and Blender procedures

### 5.1 Pipeline rules (Lane B)

- All models are built by re-runnable Python scripts in `Tools/BlenderKit/` executed through the Blender MCP (`execute_blender_code`), then inspected with `look`. No asset libraries, no AI generators, no downloads.
- `Tools/BlenderKit/kit_common.py` (written in T04) is imported by every build script. **Build scripts author in Unity coordinates** (X right, Y up, Z depth, metres); the helper converts.

```python
# kit_common.py — required API
PALETTE = {...}                      # material name -> hex, exactly the names in section 2.1
def to_blender(unity_xyz)            # the single place that knows the axis mapping
def reset_scene()                    # delete all objects/meshes, metric units, scale 1.0
def mat(name)                        # get-or-create material; Principled base colour from PALETTE (set on the node input)
def box(name, size, center, material)            # size=(w,h,d), center=(x,y,z) in Unity space
def cyl(name, radius, length, axis, center, material, segments=24)   # axis 'X'|'Y'|'Z' in Unity space
def cut(target, cutter)              # boolean DIFFERENCE (exact solver), apply, delete cutter
def bevel(obj, width, segments=2)    # bevel modifier (angle limit 30 deg) + WeightedNormal, apply both, shade smooth by angle
def join(name, objs)                 # join into one object with origin at Unity (0,0,0); keeps material slots
def set_origin(obj, unity_xyz)
def text_mesh(name, text, height, depth, material)  # font object -> mesh, centred on its origin, readable from the Unity +Z side
def tri_count(obj)
def export(objs, rel_path)           # rel to D:/Unity/Unity Code/Stateless/Assets/Art/Kit/
```

- Axis mapping to verify in T04/T06: with the export call below, Blender (x, y, z) is expected to arrive in Unity as (−x, z, −y). If T06 measures a different mapping, only `to_blender` changes.
- Export call (one FBX per asset, selected objects only):

```python
bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
    apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', global_scale=1.0,
    axis_forward='-Z', axis_up='Y', bake_space_transform=True,
    use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)
```

- One FBX = one asset. Multi-part assets (plate base + pad, lever base + handle, fan housing + blades) are separate objects inside one FBX, each with its own origin at the stated pivot, named exactly as in the tables.
- Pivot: bottom centre of the footprint unless stated. Walls: length along X, thickness along Z (centred), height along Y.
- Poly budget is in triangles after modifiers. Every script prints `tri_count` and asserts the bounding box against the table (±1 cm).
- Unity import (enforced by `KitModelPostprocessor`, T06) for everything under `Assets/Art/Kit/`: scale factor 1, use file scale on, no cameras/lights/blend shapes, animation type None, import normals, no mesh compression, read/write off, material creation mode "Import via MaterialDescription" followed by `SearchAndRemapMaterials(BasedOnMaterialName, Everywhere)` so slots bind to `Assets/Art/Materials/<name>.mat`. No materials or textures may be extracted into the kit folders.
- Colliders are never imported. Prefab builders add `BoxCollider`s from the tables.

### 5.2 Structural kit — `Assets/Art/Kit/Structure/` (T07)

Common wall recipe: `box` body (`M_Wall`) → `box` skirting 0.40 high, 0.54 thick (`M_Trim`) → `box` cap 0.12 high, 0.56 thick on top (`M_Trim`) → horizontal seam: `cut` a 0.02 × 0.02 groove at y = 2.2 on both faces → `bevel` 0.02 → `join`.

| Asset | Size W × H × D (m) | Tris ≤ | Materials | Build steps beyond the common recipe | BoxColliders (local centre; size) |
|---|---|---|---|---|---|
| `SM_Wall_2m` | 2.0 × 4.0 × 0.5 | 300 | Wall, Trim | common recipe | (0, 2, 0); (2, 4, 0.5) |
| `SM_Wall_4m` | 4.0 × 4.0 × 0.5 | 400 | Wall, Trim | common recipe, plus a vertical seam groove at x = 0 | (0, 2, 0); (4, 4, 0.5) |
| `SM_Wall_Door_4m` | 4.0 × 4.0 × 0.5 | 900 | Wall, Trim, Hazard | common recipe; `cut` opening 2.0 × 3.0 at x = 0 from y = 0; add frame: three `box`es 0.18 thick, 0.62 deep around the opening (`M_Trim`); hazard band: eight alternating 0.25 m blocks (`M_Hazard` / `M_Trim`) along the top inner edge of the frame; three lamp sockets (short `cyl`, Ø 0.3) on the south face at y = 3.4, x = −1, 0, 1 | (−1.5, 2, 0); (1, 4, 0.5) · (1.5, 2, 0); (1, 4, 0.5) · (0, 3.5, 0); (2, 1, 0.5) |
| `SM_Wall_Slot_2m` | 2.0 × 4.0 × 0.5 | 600 | Wall, Trim, AccentLiquid | common recipe; `cut` opening 1.6 × 0.70 at floor; frame the opening with a 0.06 `M_AccentLiquid` lip; three chevron wedges (`M_AccentLiquid`, 0.25 m) above the slot on both faces | (−0.9, 2, 0); (0.2, 4, 0.5) · (0.9, 2, 0); (0.2, 4, 0.5) · (0, 2.35, 0); (1.6, 3.3, 0.5) |
| `SM_Wall_Vent_2m` | 2.0 × 4.0 × 0.5 | 700 | Wall, Trim, AccentGas | common recipe; `cut` opening 1.6 × 1.2 at y ∈ [2.6, 3.8]; `M_AccentGas` frame lip 0.06; two thin louvre fins (0.03 thick) in the top 0.25 m of the opening only | (−0.9, 2, 0); (0.2, 4, 0.5) · (0.9, 2, 0); (0.2, 4, 0.5) · (0, 1.3, 0); (1.6, 2.6, 0.5) · (0, 3.9, 0); (1.6, 0.2, 0.5) |
| `SM_Wall_Glass_2m` | 2.0 × 4.0 × 0.5 | 400 | Trim, Glass | sill `box` 0.4 high (`M_Trim`), two posts 0.12 wide, top rail 0.12, mid rail at y = 2.2; pane `box` 1.76 × 3.48 × 0.06 (`M_Glass`); bevel the frame only | (0, 2, 0); (2, 4, 0.5) |
| `SM_Pillar` | 0.6 × 4.05 × 0.6 | 150 | Trim | `box`, bevel 0.04, cap plate | (0, 2, 0); (0.6, 4, 0.6) |
| `SM_Floor_Tile_A` | 2.0 × 0.1 × 2.0, top at y = 0 | 60 | Floor | `box` 1.98 × 0.1 × 1.98 (the 1 cm gap each side is the seam), bevel 0.015 | none |
| `SM_Floor_Tile_B` | same | 120 | FloorAlt | as A plus a 0.02 cross groove | none |
| `SM_Pedestal_2` | 2.0 × 2.5 × 2.0 | 300 | Trim, Wall, Hazard | `box` body (`M_Trim`), top slab 0.1 (`M_Wall`), hazard edge blocks on the top rim, bevel 0.03 | (0, 1.25, 0); (2, 2.5, 2) |
| `SM_Loft_35` | 3.5 × 2.5 × 3.5 | 300 | Trim, Wall, Hazard | as pedestal | (0, 1.25, 0); (3.5, 2.5, 3.5) |
| `SM_Plinth` | 0.6 × 0.5 × 0.6 | 100 | Trim, AccentSolid | `box`, bevel, 0.03 orange top inlay | (0, 0.25, 0); (0.6, 0.5, 0.6) |

### 5.3 Puzzle kit — `Assets/Art/Kit/Puzzle/` and `Assets/Art/Kit/VFX/` (T11)

| Asset (objects) | Size (m) | Pivot | Tris ≤ | Materials | Build steps |
|---|---|---|---|---|---|
| `SM_Plate` (`Base`, `Pad`) | Base 2.6 × 0.06 × 2.6; Pad 2.4 × 0.12 × 2.4 | floor centre; Pad origin at its own bottom centre, placed at y = 0.06 | 400 | Trim, Hazard, AccentSolid | Base: `box`, `cut` a 2.42 square hole, four corner hazard blocks. Pad: `box` (`M_Trim`), inset top panel 2.1 × 0.02 (`M_AccentSolid`), raised weight glyph (a 0.5 m trapezoid, `M_Trim`), bevel 0.03 |
| `SM_Crate` | 1.95³ | cube centre | 500 | Crate, Trim, AccentSolid | `box` (`M_Crate`); `cut` 0.03 deep panels on all six faces leaving a 0.2 m rim; eight corner brackets (`M_Trim` boxes 0.3); two `M_AccentSolid` stripes on the side faces; bevel 0.04 |
| `SM_Rail_2m` | 2.0 × 0.03 × 1.6 | floor centre | 80 | Metal, Trim | two `box` rails 2.0 × 0.03 × 0.08 at z = ±0.7, four sleepers 0.1 wide (`M_Trim`) |
| `SM_SocketBasin` (`Basin`, `Fill`) | Basin 2.0 × 0.14 × 2.0; Fill 1.7 × 0.02 × 1.7 | floor centre; Fill at y = 0.06 | 500 | Trim, AccentLiquid, SignalOff | Basin: `box`, `cut` a 1.72 square × 0.1 deep recess with rounded corners (bevelled cutter), `M_AccentLiquid` rim lip, droplet glyph on the rim. Fill: flat `box` (`M_SignalOff`; the script recolours it) |
| `SM_Fuse` | Ø 0.22 × 0.45, long axis Y | centre | 250 | Metal, AccentSolid | `cyl` body Ø 0.18 (`M_AccentSolid`), two `cyl` caps Ø 0.22 × 0.08 (`M_Metal`), bevel 0.01 |
| `SM_FuseBox` | 0.8 × 1.0 × 0.3 | back centre, box centre at y = 1.2 above the origin | 400 | Trim, Metal, AccentSolid | `box` housing, `cut` a 0.3 × 0.55 cradle recess, two clip prongs (`M_Metal`), orange outline lip, conduit `cyl` down to the floor |
| `SM_Lever` (`Base`, `Handle`) | Base 0.5 × 1.0 × 0.5; Handle 0.9 long | floor centre; Handle origin at the hinge (0, 1.0, 0) | 400 | Trim, Metal, AccentGas | Base: tapered `box` with a slotted top. Handle: `cyl` rod Ø 0.08 × 0.8 along +Y, knob sphere Ø 0.22 (`M_AccentGas`) |
| `SM_Fan` (`Housing`, `Blades`) | Housing Ø 3.0 × 0.5; Blades Ø 2.6 | Housing origin at its top (ceiling plane); Blades origin at hub centre, 0.3 below | 900 | Trim, Metal, AccentGas | Housing: ring from two `cyl`s cut (outer Ø 3.0, inner Ø 2.7), four struts to a hub, `M_AccentGas` ring stripe. Blades: four pitched `box` blades 1.2 × 0.03 × 0.35 around a hub `cyl` |
| `SM_Heater` | 2.15 × 0.1 × 2.4 | floor centre | 500 | Trim, Heater | frame `box` cut to a tray; six `cyl` coils Ø 0.08 along Z (`M_Heater`) |
| `SM_Cooler` | 3.0 × 0.08 × 3.0 | floor centre | 500 | Trim, Cooler | frame; inner plate (`M_Cooler`) with nine slot bars (`M_Trim`) |
| `SM_Drain` | 1.0 × 0.05 × 1.25 | floor centre | 300 | Trim, Metal, AccentLiquid, Hazard | dark pit plane (`M_Trim`), seven grate bars (`M_Metal`), cyan inner lip, hazard blocks on the two long edges |
| `SM_LiveWire` | 3.5 × 0.6 × 0.3 | floor centre | 300 | Trim, Electric | two insulator posts 0.6 high at the ends; a sagging cable (curve → mesh, Ø 0.05, `M_Electric`) between them at 0.35 |
| `SM_BlastDoor` | 1.96 × 3.0 × 0.3 | slab centre | 400 | Door, Hazard, Trim | `box` (`M_Door`), centre seam groove, four diagonal chevron bars per face (alternating `M_Hazard` / `M_Trim`), bevel 0.03 |
| `SM_VentShutter` | 1.7 × 1.3 × 0.12 | centre | 300 | Metal, AccentGas | eight horizontal slats, side rails, violet bottom bar |
| `SM_Lamp` (`Base`, `Dome`) | Ø 0.3 × 0.2 | back centre | 150 | Trim, SignalOff | `cyl` base, half-sphere dome |
| `SM_Cable_1m` | 1.0 × 0.03 × 0.14 | floor, one end at the origin, runs +X | 30 | Trim, SignalOff | `box` conduit (`M_Trim`) with a 0.05 wide centre strip (`M_SignalOff`) raised 2 mm |
| `SM_LiquidBlob` (VFX) | Ø 0.9 × 0.28 | floor centre | 400 | PlayerLiquid | UV sphere 24 × 12, scale height to 0.31, delete the lower half, flatten the base, pull out a soft lip; smooth shading |
| `SM_GasPuff` (VFX) | Ø 1.0 | centre | 320 | PlayerGas | icosphere, 2 subdivisions, smooth |

### 5.4 Props and signage — `Assets/Art/Kit/Props/` (T12)

| Asset | Size (m) | Tris ≤ | Materials | Steps |
|---|---|---|---|---|
| `SM_Pipe_2m` | Ø 0.2 × 2.0 along X | 100 | Metal, Trim | `cyl` 16 segments, two flange rings |
| `SM_Pipe_Elbow` | 0.4 bend radius | 200 | Metal | quarter torus |
| `SM_Pipe_Bracket` | 0.3 × 0.3 × 0.1 | 60 | Trim | wall clamp |
| `SM_CableTray_2m` | 2.0 × 0.08 × 0.3 | 150 | Trim, Metal | U-channel with three cables |
| `SM_WallLight` | 1.2 × 0.15 × 0.08, back at the origin | 80 | Trim, LightWarm | housing + emissive strip |
| `SM_Console` | 1.2 × 1.1 × 0.6 | 400 | Trim, Metal, Screen | wedge body, angled screen, key block |
| `SM_Canister` | Ø 0.5 × 1.0 | 300 | Metal, AccentGas | `cyl` + domed cap + valve; the violet band is ≤ 0.1 m high |
| `SM_Locker` | 0.8 × 2.0 × 0.5 | 250 | Wall, Trim | door seams, vents |
| `SM_Barrier` | 1.5 × 0.9 × 0.1 | 150 | Hazard, Trim | two posts and a striped rail (visual only) |
| `SM_HazardStripe_2m` | 2.0 × 0.005 × 0.2 | 40 | Hazard, Trim | eight alternating blocks; placed 3 mm above the floor |
| `SM_Sign_1`, `_2`, `_3` | 0.8 × 0.8 × 0.05 plate | 500 each | Trim + AccentSolid / AccentLiquid / AccentGas | plate; numeral via `text_mesh` (height 0.45, depth 0.02); icon beside it built from primitives: weight block (1), droplet (2), three-lobe cloud (3) |
| `SM_Sign_Space`, `_E`, `_Q`, `_R`, `_WingB` | 1.2 × 0.4 plate (WingB 2.4 × 0.6) | 600 each | Trim, Wall | text "SPACE" plus a modelled up-triangle, "E  PICK UP", "Q  USE", "R  RESET ROOM", "WING B" |

Text is Blender's built-in font converted to mesh (`bpy.ops.object.convert(target='MESH')`), so Unity needs no font asset. After import, check in Unity that the text reads left-to-right when the sign faces the camera; if it is mirrored, mirror the text object on X in the script before export.

### 5.5 Character

**Primary: existing robot (T13–T14).**

1. `Robot_Base.fbx` importer: keep Humanoid, "Create From This Model"; assert `avatar.isValid && avatar.isHuman`. Do not re-export or remesh.
2. Material `Assets/Art/Materials/M_Robot.mat`: URP Lit, base map `Assets/Art/Models/Robot/Textures/texture_0.png`, smoothness 0.6, metallic 0.
3. Prefab `Assets/Prefabs/Player/Visual_Solid_Robot.prefab`: robot under a root with `Animator` (avatar = Robot_Base avatar, Apply Root Motion off, culling Always Animate) and `SolidVisualController`. Uniform scale so the renderer bounds height is 1.65 m; vertical offset so the lowest bounds point is at local y = 0. Child Point light on the head bone: `#39E6FF`, intensity 1.5, range 1.5 (visor glow).
4. Clips (all Humanoid, all in-place variants; never the `[RM]` files):

| Use | Source file | Import notes |
|---|---|---|
| Idle | `Kevin Iglesias/Human Animations/Animations/Male/Idles/HumanM@Idle01.fbx` | loop |
| Walk | `.../Male/Movement/Walk/HumanM@Walk01_Forward.fbx` | loop |
| Run | `.../Male/Movement/Run/HumanM@Run01_Forward.fbx` | loop |
| Sprint | `.../Male/Movement/Sprint/HumanM@Sprint01_Forward.fbx` | loop |
| Jump start | `.../Male/Movement/Jump/HumanM@Jump01 - Begin.fbx` | no loop |
| Fall | `.../Male/Movement/Jump/HumanM@Fall01.fbx` | loop |
| Land | `.../Male/Movement/Jump/HumanM@Jump01 - Land.fbx` | no loop |
| Push | `Assets/Animations/Generated/HumanM@Push01.fbx` | loop (already set) |
| Pick up | `Assets/Animations/Generated/HumanM@PickUp01.fbx` | configure: Humanoid, clip `PickUp01`, no loop, bake root rotation and Y |
| Carry idle / walk | none: locomotion plays underneath and hand IK holds the object (4.2) | base layer "IK Pass" on |
| Shift out / in | none: procedural (5.6) | |

No clip has to be authored by hand.

5. Controller `Assets/Animators/PlayerRobot_Wing.controller`. Parameters: `Speed` float, `Grounded` bool, `VerticalSpeed` float, `Jump` trigger, `Land` trigger, `Pushing` bool, `Carrying` bool, `PickUp` trigger.

| State | Motion | Transitions out |
|---|---|---|
| `Locomotion` (default) | 1D blend tree on `Speed`: Idle 0, Walk 2.0, Run 5.5, Sprint 9.0 | → `JumpBegin` on `Jump` (no exit time, 0.05 s) · → `Fall` if `Grounded` false and `VerticalSpeed` < −2 (0.10 s) · → `Push` if `Pushing` (0.12 s) |
| `JumpBegin` | Jump01 Begin, speed 1.5 | → `Fall` at exit time 0.9 (0.08 s) · → `Land` if `Grounded` (0.05 s) |
| `Fall` | Fall01 | → `Land` if `Grounded` (0.05 s) |
| `Land` | Jump01 Land, speed 1.4 | → `Locomotion` at exit time 0.7 (0.10 s), or immediately if `Speed` > 0.5 |
| `Push` | Push01 | → `Locomotion` if not `Pushing` (0.15 s) |
| `PickUp` | PickUp01, speed 1.6 | from Any State on `PickUp` (0.08 s) → `Locomotion` at exit time 0.85 |

**Fallback: procedural rigid robot (T15b, only if the T13 gate fails).** Rigid parts, one bone each, no skin deformation, so there is no weight painting to get wrong.

- Blender, T-pose, facing −Y, total height 1.65 m. Armature `Armature` with these bones (head → tail, Blender metres; the right side mirrors X and is named `Right...`):

| Bone | Head | Tail | Parent |
|---|---|---|---|
| `Hips` | (0, 0, 0.80) | (0, 0, 0.92) | – |
| `Spine` | (0, 0, 0.92) | (0, 0, 1.08) | Hips |
| `Chest` | (0, 0, 1.08) | (0, 0, 1.28) | Spine |
| `Neck` | (0, 0, 1.28) | (0, 0, 1.36) | Chest |
| `Head` | (0, 0, 1.36) | (0, 0, 1.65) | Neck |
| `LeftShoulder` | (0.05, 0, 1.24) | (0.17, 0, 1.24) | Chest |
| `LeftUpperArm` | (0.17, 0, 1.24) | (0.42, 0, 1.24) | LeftShoulder |
| `LeftLowerArm` | (0.42, 0, 1.24) | (0.66, 0, 1.24) | LeftUpperArm |
| `LeftHand` | (0.66, 0, 1.24) | (0.76, 0, 1.24) | LeftLowerArm |
| `LeftUpperLeg` | (0.09, 0, 0.80) | (0.09, 0, 0.44) | Hips |
| `LeftLowerLeg` | (0.09, 0, 0.44) | (0.09, 0, 0.08) | LeftUpperLeg |
| `LeftFoot` | (0.09, 0, 0.08) | (0.09, −0.14, 0.0) | LeftLowerLeg |
| `LeftToes` | (0.09, −0.14, 0.0) | (0.09, −0.22, 0.0) | LeftFoot |

- Parts (each built as a separate mesh, then joined into one skinned mesh `Robot`; each part's vertices go in a vertex group named after its bone with weight 1.0): pelvis (rounded box 0.26 × 0.14 × 0.18, `M_RobotJoint`), torso (UV sphere scaled to a 0.36 × 0.30 × 0.42 egg, `M_RobotShell`), neck (`cyl` Ø 0.07, `M_RobotJoint`), head (rounded box 0.34 × 0.28 × 0.27, `M_RobotShell`) with a recessed visor (`cut` a 0.26 × 0.12 pocket, inlay `M_RobotVisor`, two eye capsules with the emissive visor colour), shoulder balls Ø 0.11 (`M_RobotJoint`), upper arms (capsule Ø 0.09 × 0.24), forearms (capsule Ø 0.10 × 0.23, `M_RobotShell`), mitten hands (rounded box 0.09), thighs (capsule Ø 0.11 × 0.34, `M_RobotJoint`), shins (tapered capsule Ø 0.14 × 0.34, `M_RobotShell`), feet (rounded box 0.11 × 0.07 × 0.24). Leave 1 cm gaps at joints so nothing intersects when bent. ≤ 6,000 tris.
- Export: add `'ARMATURE'` to `object_types`, `use_armature_deform_only=True`, `add_leaf_bones=False`, `primary_bone_axis='Y'`, `secondary_bone_axis='X'`, to `Assets/Art/Models/RobotProc/RobotProc.fbx`.
- Unity: animation type Humanoid, Create From This Model; assert `avatar.isHuman`; then the same prefab and controller as the primary path.

### 5.6 Liquid and Gas forms, and the transition effect

**Liquid** — `Visual_Liquid` with child `Blob` (`SM_LiquidBlob`, `M_PlayerLiquid`) and script `Stateless.FX.LiquidVisual`:
- yaw follows horizontal velocity (rate 12);
- with s = clamp01(speed ÷ 14): local scale across = 1 − 0.18 s, along = 1 + 0.45 s, up = 1 − 0.20 s;
- idle wobble: up scale × (1 + 0.04 sin(2π · 0.8 t));
- airborne and falling faster than 1 m/s: up 1.5, across and along 0.7 (teardrop), eased at rate 14;
- particle system `Drips`: emission 6 per metre travelled, lifetime 0.5 s, size 0.16 → 0, colour `#25C8F2` alpha 0.8, world simulation, horizontal billboards with `T_SoftCircle`, shape circle r = 0.25 at y = 0.02.

**Gas** — `Visual_Gas`: six `SM_GasPuff` children at scale 0.20–0.30 with `M_PlayerGas` (existing `GasPuffVisual`, amplitude 0.07), plus particle system `Mist`: rate 24/s, lifetime 1.1–1.6 s, start size 0.45–0.8, start speed 0.15, sphere shape r = 0.3, alpha over lifetime 0 → 0.35 → 0, tint `#D9CCFF`, world simulation, inherit velocity 0.2, noise strength 0.25, material `M_Particle_Soft`.

**Procedural textures** (`Assets/Art/Textures/`, generated by an Editor script with `Texture2D.EncodeToPNG`, 128 × 128, white RGB with alpha): `T_SoftCircle` (alpha = (1 − r)²), `T_Ring` (ring at r = 0.8, width 0.12, soft edges), `T_Streak` (vertical line with soft ends, width 0.15), `T_Spark` (four-point star).

**No Shader Graph** is used anywhere: agents cannot author or review graphs through the CLI. Everything is URP Lit, URP Unlit or URP Particles/Unlit plus script-driven transforms. The transition effect itself is specified in 6.2.

---

## 6. Game feel

### 6.1 Camera

Keep `FollowCamera` at up 8.3, back 7.6, look-ahead −0.6, look-up 0.9, FOV 48, damping 4.5. Add one public method `KickFov(float degrees, float duration)` (additive offset, ease-out). `CameraOccluderFade`: `occluderMask` = `Environment` only, `fadedAlpha` 0.2. The only camera shake is the door thud: 0.05 m for 0.15 s.

### 6.2 State transition (`Stateless.FX.StateTransitionFx` on the Player)

| Moment | Effect |
|---|---|
| Any successful shift | New visual scale 0.6 → 1.12 → 1.0 over 0.22 s (ease-out-back). Burst of 28 particles in the new state's colour (orange `#FF9B2F`, cyan `#25C8F2`, violet `#B68CFF`), speed 2.5–4.5 m/s, lifetime 0.35–0.55 s, size 0.10 → 0. Floor ring (`T_Ring` quad) growing 0.4 → 2.2 m over 0.30 s, alpha 0.7 → 0. FOV kick +2° for 0.25 s. SFX `shift_solid` / `shift_liquid` / `shift_gas`. |
| Forced shift (hazard) | As above with 48 particles in the hazard's colour, vignette pulsed to 0.45 in 0.10 s and back in 0.40 s, SFX `zap` (wire), `hiss` (heater), `frost` (cooler). |
| Refused shift (no room) | Current visual shakes ±0.06 m on X for 0.18 s (3 cycles), the HUD chip of the refused state flashes red for 0.3 s, SFX `deny`. |
| Solid landing | Visual squash to (1.12, 0.85, 1.12) and back over 0.16 s when impact speed > 6 m/s; 10 dust particles; SFX `land`. |
| Death | Burst of 40 particles, visuals hidden, HUD fade to 60 % black in 0.25 s, message for 1.5 s, respawn at 0.8 s with a reversed ring (2.2 → 0.4 m). SFX `death`. |

### 6.3 Feedback per puzzle element

| Element | Off → on | Continuous |
|---|---|---|
| Pressure plate | Pad sinks 0.09 m (existing), pad emission → `#FF9B2F` × 2.5 in 0.1 s, accent light on, SFX `plate_down`; on release SFX `plate_up` | – |
| Crate | Dust puffs at the trailing edge while pushed (8/s), SFX `scrape` loop with volume ∝ speed; clunk when the rail clamp stops it | – |
| Cable strip | Emission black → `#4DFF9A` × 3 at rate 10 | – |
| Indicator lamp | Same, plus Point light intensity 2 | – |
| Exit door | Sinks 3.05 m in 1.1 s, SFX `door_open`, camera thud at the end | – |
| Liquid socket | Fill colour dark → `#25C8F2`, emission × 2, ripple ring 0.3 → 1.6 m in 0.4 s, 16 droplets upward, SFX `fill` | fill shimmer (emission ± 15 % at 1.5 Hz) |
| Live wire | On conversion: 30 sparks (`T_Spark`, `#FFE14A`), light flash intensity 6 for 0.1 s | arc flicker: emission × (3–5), re-rolled every 0.05–0.2 s; 4 sparks/s |
| Lever | Handle swings 55° at rate 9 (existing), knob emission → `#B68CFF` × 3, SFX `lever` | – |
| Fan | Blades spin up to 900°/s in 0.6 s (down in 1.2 s), SFX `fan_loop` fades in | streak particles (`T_Streak`, white, alpha 0.25) falling at 9 m/s through the whole draft box, 40/s; dust ring on the floor |
| Vent shutter | Slides 1.3 m in 0.6 s, SFX `shutter` | – |
| Heater | When switched off: emission × 3 → × 0.15 over 1.0 s, haze stops, SFX `power_down` | heat haze particles rising 0.8 m (orange, alpha 0.15), accent light `#FF3B30` intensity 2.5 flickering ± 10 % |
| Cooling grate | On conversion: 20 frost flakes, SFX `frost` | cold mist hugging the floor (white-blue, alpha 0.2), light `#9FE8FF` intensity 1.5 |
| Drain | On kill: 24 droplets pulled down, SFX `drain` | swirl: 12 small particles orbiting inward at 1 rev/s |
| Fuse | Pickup: pops to the hands in 0.12 s, SFX `pickup`; drop: SFX `drop` | emission pulse × (1–2) at 1 Hz while not seated |
| Fuse socket | On insert: fuse snaps in over 0.12 s, 20 sparks, box outline → green, SFX `socket` | empty box outline pulses orange at 1 Hz |
| Checkpoint | Small floor chevron lights green on first entry, SFX `checkpoint` | – |

Implementation: one component `Stateless.FX.PuzzleFeedback` per prefab that subscribes to the events defined in section 4 (`SignalSource.Changed`, `SlidingDoor.OpenChanged`, `HazardZone.Converted/Killed/ActiveChanged`, `DraftZone.RunningChanged`, `DoorSocket.Inserted`, `PlayerCarry.PickedUp/Dropped`) and drives particle systems, lights and `SfxPlayer`. Gameplay classes never reference FX classes.

### 6.4 Sound placeholders

`Stateless.FX.SfxPlayer` (on `Systems`) synthesises every clip at startup with `AudioClip.Create` (no audio files): sine, square and noise generators with an exponential decay envelope. API: `static void Play(string id, Vector3 position, float volume = 1)`, `static AudioSource Loop(string id, Transform follow)`. Recipes: `shift_solid` 110 Hz square thump 0.15 s; `shift_liquid` sine sweep 600 → 200 Hz 0.2 s; `shift_gas` filtered noise 0.3 s; `deny` two 180 Hz square blips; `plate_down` 90 Hz thud 0.1 s; `plate_up` 140 Hz 0.08 s; `door_open` 55 Hz saw 1.0 s; `fill` rising sine 300 → 900 Hz 0.35 s; `zap` noise gated by a 40 Hz square 0.25 s; `lever` 200 Hz click + 100 Hz thud; `fan_loop` looped low-passed noise 1.0 s; `death` sine 400 → 60 Hz 0.6 s; `checkpoint` 660 then 880 Hz; `socket` 880 then 1320 Hz; `hiss`, `frost`, `drain`, `scrape`, `shutter`, `power_down`, `pickup`, `drop`, `land` are shaped noise bursts of 0.1–0.3 s. Master volume 0.5.

### 6.5 HUD (`Stateless.UI.StateHud`, prefab `Assets/Prefabs/Systems/HUD.prefab`)

Built in code with uGUI and the legacy `Text` component using `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")` (no TextMeshPro import needed). Screen Space Overlay, reference resolution 1920 × 1080.

- Bottom centre: three chips 150 × 64 px, "1 SOLID" orange, "2 LIQUID" cyan, "3 GAS" violet. Current state: full colour, scale 1.15. Others: 35 % alpha.
- Above the chips while holding an object: "E drop   Q use".
- Bottom right: "R  reset room" at 50 % alpha.
- Top centre: toast for death messages, 1.5 s.
- Full-screen fade image for death.
- End card when `LevelExit.Reached` fires: "WING A CLEARED" and the elapsed time.

---

## 7. Tickets

Format: **ID [lane] (tier)** — title. *Deps.* *Touches.* *Steps.* **Done when.**

Lane order is strict inside each lane. Lane B: T04 → T07 → T11 → T12 (→ the Blender half of T15b only if triggered). Lane U: every other ticket in numeric order. A Lane B ticket may run alongside any Lane U ticket once its own dependencies are met. Chamber builders T22–T27 touch disjoint files and prefabs; their `.cs` files may be drafted ahead of time by idle agents, but building and testing them needs the Lane U lock.

Every Lane U ticket also ends with: `script recompile` succeeds, `console` shows zero errors and no new warnings from `Stateless.*`, and all existing PlayMode tests pass. Screenshots go to `D:\Unity\Unity Code\Stateless\Screenshots\WingA\<ticket>_<name>.png`. Recommended: the lead commits after each ticket on a branch `wing-a`.

### M0 — Foundation

**T01 [U] (sonnet) — Project hygiene, folders, asmdefs, layers.**
*Deps:* none. *Touches:* `.gitignore`, `Assets/Scripts/Stateless.Runtime.asmdef`, `Assets/Editor/Stateless.EditorTools.asmdef`, `Assets/Tests/PlayMode/Stateless.Tests.PlayMode.asmdef`, `ProjectSettings/TagManager.asset`, new empty folders from 4.1.
*Steps:* (1) Add `Tools/**/.env.local`, `Tools/**/node_modules/` and `/Screenshots/` to `.gitignore`; run `git rm -r --cached` on the two `.env.local` files and `Tools/FalAnimation/node_modules` (files stay on disk). Report to the lead that API keys are in the git history. (2) Create the asmdefs exactly as in 4.1. (3) Create the folders. (4) Add layers 6–9 (SerializedObject on `ProjectSettings/TagManager.asset` through `script eval`). (5) Open `JunctionRoom.unity`, enter play mode for 3 s, stop.
**Done when:** recompile clean; eval `LayerMask.NameToLayer("Environment") == 7 && LayerMask.NameToLayer("Trigger") == 9` is true; eval `System.AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Stateless.Runtime")` is true; JunctionRoom play mode logs no errors; `git ls-files Tools | grep env.local` prints nothing.

**T02 [U] (sonnet) — Contract changes to existing classes.**
*Deps:* T01. *Touches:* `World/ISignalConsumer.cs` (new), `SignalGate.cs`, `SlidingDoor.cs`, `DoorSocket.cs`, `LevelExit.cs`, `PlayerMotor.cs`, `PlayerStateMachine.cs`, `PlayerCarry.cs`, `FollowCamera.cs` (`KickFov`).
*Steps:* implement section 4.2 exactly, and `KickFov` from 6.1. Do not rename or remove any existing serialized field. Do not touch tuning values or the speed-cap logic. `SolidVisualController` is extended later (T14).
**Done when:** recompile clean; in `JunctionRoom` play mode, eval `TrySwitch(MatterState.Liquid)` on the player then `CurrentState` returns `Liquid`; eval that every `SignalGate` in JunctionRoom still has a non-null `door` (SerializedObject check); reflection eval confirms `PlayerMotor` has `AddExternalAcceleration`, `SetInputOverride`, `Teleport`, and `typeof(SignalSource).IsAssignableFrom(typeof(DoorSocket))`.

**T03 [U] (sonnet) — PlayMode test harness and `PlayerBot`.**
*Deps:* T02. *Touches:* `Assets/Tests/PlayMode/PlayerBot.cs`, `TestRooms.cs`, `PlayerCoreTests.cs`.
*Steps:* (1) `PlayerBot` per section 8.1. (2) `TestRooms.CreateFlatRoom()` builds a 20 × 20 floor from a primitive plus a Player assembled from components in code (no prefab yet). (3) Tests: `Solid_Reaches_Waypoint` (MoveTo 8 m away within 4 s), `Solid_TopSpeed_Is_HardCap` (speed between 9.0 and 9.8 after 2 s of held input), `Liquid_TopSpeed` (13.5–14.6), `Gas_Rises_With_Override` (y > 2 after 2 s), `Gas_ExternalAcceleration_Pushes_Down` (y decreases under −46 m/s² while rising is held), `Switch_Refused_Under_Low_Ceiling` (under a slab 1.0 m above the floor: Liquid → Solid refused, `SwitchRefused` fired).
**Done when:** `unity command test` (PlayMode) reports 6 passed, 0 failed.

### M1 — Environment kit and lighting look

**T04 [B] (sonnet) — Blender bootstrap and axis calibration piece.**
*Deps:* none. *Touches:* `Tools/BlenderKit/kit_common.py`, `Tools/BlenderKit/build_axis_test.py`, `Assets/Art/Kit/Structure/SM_AxisTest.fbx`.
*Steps:* (1) `get_addon_status`, `get_scene_info`. (2) Write `kit_common.py` with the API in 5.1. (3) `build_axis_test.py`, in Unity coordinates: a 1 m `box` centred at (0, 0.5, 0) named `Body`; 0.2 m cubes `MarkX` at (+0.8, 0.5, 0), `MarkY` at (0, 1.3, 0), `MarkZ` at (0, 0.5, +0.8), each with its origin at its own centre. Export as four objects in one FBX. (4) `look` to confirm.
**Done when:** the FBX exists; the script, re-run from an empty scene, reproduces it; the Blender bounding box of `Body` is 1 × 1 × 1 m.

**T05 [U] (haiku) — Material library.**
*Deps:* T01. *Touches:* `Assets/Editor/WingA/MaterialLibraryBuilder.cs`, `Assets/Art/Materials/*.mat`.
*Steps:* one static method `Build()` with a table transcribed from section 2.1 (name, hex, metallic, smoothness, emission colour × intensity, transparent flag, unlit flag). Create or update each `.mat` (URP Lit; transparent ones: Surface Type Transparent, alpha blend, `_ZWrite` 0, render queue 3000; emission ones: enable keyword `_EMISSION`). Also `M_Robot` (white placeholder until T13) and `M_Particle_Soft` (URP Particles/Unlit, transparent).
**Done when:** eval `AssetDatabase.FindAssets("t:Material", new[]{"Assets/Art/Materials"}).Length >= 26`; eval that `M_AccentLiquid` base colour equals `#25C8F2` within 1/255 and `IsKeywordEnabled("_EMISSION")`; `M_Glass.renderQueue == 3000`.

**T06 [U] (sonnet) — Kit import post-processor and axis verification.**
*Deps:* T04, T05. *Touches:* `Assets/Editor/WingA/KitModelPostprocessor.cs`, `Tools/BlenderKit/kit_common.py` (only `to_blender`, only if the mapping is wrong).
*Steps:* (1) `AssetPostprocessor.OnPreprocessModel` for paths under `Assets/Art/Kit/` applying the settings in 5.1. A menu method `Stateless/Kit/Remap Materials` calls `SearchAndRemapMaterials` on every kit model and reimports. (2) Reimport `SM_AxisTest.fbx`; eval the local positions of `MarkX`, `MarkY`, `MarkZ`. Expected (0.8, 0.5, 0), (0, 1.3, 0), (0, 0.5, 0.8), with identity rotation and unit scale on all objects. (3) If not, fix `to_blender` (and the export axis arguments if rotations are not identity), ask the lead to have T04's script re-run, and re-check.
**Done when:** the three marker positions match within 0.001; every transform in the imported model has rotation (0, 0, 0) and scale (1, 1, 1); a comment block at the top of `kit_common.py` records the verified mapping.

**T07 [B] (sonnet) — Structural kit.**
*Deps:* T06. *Touches:* `Tools/BlenderKit/build_structure.py`, `Assets/Art/Kit/Structure/*.fbx`.
*Steps:* build every asset in table 5.2 with the listed steps; one function per asset; `look` at each from a 3/4 angle; assert bounding boxes and tri budgets in the script.
**Done when:** 12 FBX files exist (not counting `SM_AxisTest`); the script's assertions pass on a clean re-run; a contact sheet of all pieces laid out in a row is saved to `Screenshots/WingA/T07_structure_blender.png`; no mesh uses a material name outside section 2.1.

**T08 [U] (sonnet) — URP settings, post-processing profile, lighting rig.**
*Deps:* T05. *Touches:* `Assets/Settings/PC_RPAsset.asset`, `PC_Renderer.asset`, `Assets/Settings/WingA_PostFX.asset`, `Assets/Prefabs/Systems/LightingRig.prefab`, `Assets/Editor/WingA/LightingBuilder.cs`.
*Steps:* (1) Confirm the active pipeline asset with eval `GraphicsSettings.currentRenderPipeline.name` and edit that asset (expected `PC_RPAsset`). (2) Apply the URP and SSAO values of 2.2. (3) Create the Volume profile per 2.3. (4) `LightingBuilder.BuildRig()` creates the `LightingRig` prefab: Key, Fill, Global Volume, Void plane. (5) `LightingBuilder.ApplySceneSettings()` sets ambient gradient and fog; scene builders call it.
**Done when:** eval reads back MSAA 4, shadow distance 45, cascade count 2; the profile contains exactly Tonemapping (Neutral), Bloom (0.95 / 0.8 / 0.6), ColorAdjustments and Vignette with the listed values; the prefab has two Directional lights with the listed rotations.

**T09 [U] (sonnet) — Structure prefabs, `WingAKit`, chamber shell.**
*Deps:* T06, T07. *Touches:* `Assets/Editor/WingA/KitPrefabBuilder.cs`, `WingAKit.cs`, `Assets/Prefabs/Kit/*.prefab`.
*Steps:* (1) Run `Stateless/Kit/Remap Materials`. (2) `KitPrefabBuilder.BuildStructure()`: for each structural FBX create `Assets/Prefabs/Kit/<name without SM_>.prefab` as **one GameObject** holding MeshFilter, MeshRenderer and the BoxColliders from table 5.2, layer `Environment`. Floor tiles: no collider. (3) Implement `WingAKit` (4.9). `Shell(root, depth, includeSouthWall)`: floor tiles in a checker (A where ix + iz is even), `Floor_Collider`, side walls (as many `Wall_4m` as fit, then one `Wall_2m` if depth mod 4 = 2), north wall per 0.3, `Pillar` at the four corners, `Ceiling_Collider`, and a `Checkpoint` trigger object (the component is added in T19).
**Done when:** eval: every prefab in `Assets/Prefabs/Kit` whose name starts with `Wall_` has a `MeshRenderer` and at least one `BoxCollider` on its root, and `sharedMaterials.All(m => m != null && m.name.StartsWith("M_"))`; eval: `WingAKit.Shell` for depth 10 in a temporary scene yields combined renderer bounds of about (12.6, 4.2, 10.6) and exactly one collider named `Floor_Collider`.

**T10 [U] (sonnet) — Look-dev scene and the M1 look gate.**
*Deps:* T08, T09. *Touches:* `Assets/Scenes/LookDev.unity`, `Assets/Editor/WingA/LookDevBuilder.cs`.
*Steps:* build a scene with `LightingRig`, one `Shell` (depth 10, with south wall), and one each of `Wall_Glass_2m`, `Wall_Slot_2m`, `Wall_Vent_2m`, `Wall_2m` × 3 as an inner divider at z = −5; a camera at the gameplay pose (position (0, 8.3, 2.6), looking at (0, 0.9, −5.6), FOV 48, post-processing on). Capture `game_view`.
**Done when:** `Screenshots/WingA/T10_lookdev.png` exists and the agent confirms by reading it: walls read off-white with dark trim, the floor is darker than the walls, shadows are visible and soft, no pink surfaces, the slot shows cyan and the vent violet. **M1 gate:** the lead approves this image before M3 starts.

**T11 [B] (sonnet) — Puzzle object kit and VFX meshes.**
*Deps:* T07. *Touches:* `Tools/BlenderKit/build_puzzle.py`, `Assets/Art/Kit/Puzzle/*.fbx`, `Assets/Art/Kit/VFX/*.fbx`.
*Steps:* table 5.3. Multi-object assets keep their object names and origins.
**Done when:** 18 FBX files exist; script assertions (bounds, tris, object names) pass on re-run; contact sheet `Screenshots/WingA/T11_puzzle_blender.png`.

**T12 [B] (sonnet) — Props and signage kit.**
*Deps:* T11. *Touches:* `Tools/BlenderKit/build_props.py`, `Assets/Art/Kit/Props/*.fbx`.
*Steps:* table 5.4.
**Done when:** 18 FBX files exist; assertions pass; contact sheet `Screenshots/WingA/T12_props_blender.png` in which the sign text is legible.

### M2 — Character and animation

**T13 [U] (sonnet) — Robot audit and `Visual_Solid_Robot` prefab (gate).**
*Deps:* T05, T10. *Touches:* `Assets/Art/Materials/M_Robot.mat`, `Assets/Prefabs/Player/Visual_Solid_Robot.prefab`, `Assets/Editor/WingA/PlayerBuilder.cs` (method `BuildSolidVisual`).
*Steps:* section 5.5 primary, items 1–3. Log the triangle count and bounds. Place the prefab in `LookDev` at (0, 0, −3) with a temporary controller playing `HumanM@Idle01`, enter play mode, capture from the gameplay camera and from a close camera (2.5 m in front, 1.2 m high). Repeat with `Run01_Forward`.
**Done when:** eval `avatar.isValid && avatar.isHuman` is true; bounds height is 1.65 ± 0.02 and min y is 0 ± 0.01; four screenshots `T13_robot_idle_far`, `_idle_close`, `_run_far`, `_run_close` exist. **Gate (the lead decides from the close shots):** pass if the limbs are attached, the pose is upright, and the arms do not pass through the torso by more than a hand's width. On fail, schedule T15b and continue with `HumanDummy_M White` as a stand-in so Lane U is not blocked.

**T14 [U] (sonnet) — Animator controller and `SolidVisualController` extension.**
*Deps:* T13. *Touches:* `Assets/Animators/PlayerRobot_Wing.controller`, `SolidVisualController.cs`, the importer settings of `Assets/Animations/Generated/HumanM@PickUp01.fbx`, `PlayerBuilder.cs`, `Assets/Tests/PlayMode/AnimatorTests.cs`.
*Steps:* build the controller of 5.5 item 5 in Editor code (`UnityEditor.Animations.AnimatorController`), configure the PickUp clip, extend `SolidVisualController` per 4.2, enable IK Pass on the base layer.
**Done when:** eval: the controller has the 8 parameters and 6 states; test `Animator_States_Follow_Motor` passes (moving → state `Locomotion` with `Speed` > 5; after `QueueJump` the state passes through `JumpBegin` or `Fall` and returns to `Locomotion` within 1.5 s); screenshots `T14_anim_run`, `T14_anim_jump`, `T14_anim_push` (bot pushing a primitive crate that has `PushableCrate`).

**T15 [U] (haiku) — Procedural VFX textures and particle materials.**
*Deps:* T05. *Touches:* `Assets/Editor/WingA/VfxTextureBuilder.cs`, `Assets/Art/Textures/T_*.png`, `Assets/Art/Materials/M_Particle_*.mat`.
*Steps:* generate the four textures of 5.6 (import: alpha is transparency, clamp); materials `M_Particle_Soft`, `M_Particle_Ring`, `M_Particle_Streak`, `M_Particle_Spark` (URP Particles/Unlit, transparent; additive blending for Spark and Streak).
**Done when:** four PNGs exist at 128 × 128; eval: the centre pixel alpha of `T_SoftCircle` is > 0.9 and a corner pixel alpha is 0; the four materials reference them.

**T15b [B then U] (sonnet) — CONDITIONAL: procedural fallback robot.**
*Run only if the T13 gate fails.* *Touches:* `Tools/BlenderKit/build_robot.py`, `Assets/Art/Models/RobotProc/RobotProc.fbx`; then `PlayerBuilder.BuildSolidVisual` switches its source model.
*Steps:* section 5.5 fallback.
**Done when:** the T13 checks pass with the new model and the tri count is ≤ 6,000.

**T16 [U] (sonnet) — Liquid and Gas visuals, Player prefab.**
*Deps:* T11, T14, T15. *Touches:* `Assets/Scripts/FX/LiquidVisual.cs`, `Assets/Scripts/Player/PlayerRespawn.cs` (API of 4.8 with a minimal body; completed in T19), `Assets/Prefabs/Player/Player.prefab`, `PlayerBuilder.cs` (method `BuildPlayer`).
*Steps:* sections 5.6 and 4.11. Tuning values are the code defaults of `PlayerStateMachine`, except liquid radius 0.30 and height 0.60. `StateTransitionFx` and `PlayerAudio` are added to the prefab later (T29, T31).
**Done when:** eval on the prefab: root layer `Player`; children named `Visual_Solid`, `Visual_Liquid`, `Visual_Gas`; liquid `colliderHeight` is 0.6 (SerializedObject); screenshots in `LookDev` of each state from the gameplay camera, `T16_state_solid`, `_liquid`, `_gas`, each with a clearly different silhouette and colour.

**T17 [U] (sonnet) — Player prefab regression tests.**
*Deps:* T16, T09. *Touches:* `Assets/Tests/PlayMode/PlayerPrefabTests.cs`, `TestRooms.cs`.
*Steps:* `TestRooms.CreateWithPrefabPlayer()`. Tests using kit prefabs: `Liquid_Passes_Slot` (through a `Wall_Slot_2m`), `Solid_Blocked_By_Slot`, `Gas_Blocked_By_Slot` (pushes for 3 s, stays on the near side), `Gas_Passes_Vent` (through `Wall_Vent_2m`), `Liquid_Cannot_Reach_Vent`, `Solid_Cannot_Jump_Onto_Pedestal` (`Pedestal_2`), `Liquid_Carries_Object_Through_Slot` (a primitive with `Carryable`).
**Done when:** 7 new tests pass.

### M3 — Puzzle chambers built and playable

**T18 [U] (sonnet) — World components.**
*Deps:* T02. *Touches:* `World/PlayerTriggerZone.cs`, `HazardZone.cs`, `DraftZone.cs`, `CrateRail.cs`, `SignalLamp.cs`, `Assets/Tests/PlayMode/WorldComponentTests.cs`.
*Steps:* sections 4.3–4.7. Tests with primitives: heater converts Liquid → Gas and kills Solid (observed through the `Killed` event); a heater with `invertPower` does nothing after `SetPowered(true)`; cooler converts Gas → Liquid; drain kills Liquid only; a draft keeps Gas below 1 m for 3 s and stops when `SetPowered(false)`; conversions also happen when the player switches state while standing still inside a zone; `CrateRail` clamps at max and the crate can be pushed back; one `SignalGate` drives two consumers.
**Done when:** 8 new tests pass.

**T19 [U] (sonnet) — Systems: chambers, checkpoints, respawn.**
*Deps:* T16, T18. *Touches:* `World/ChamberManager.cs`, `World/Checkpoint.cs`, `Player/PlayerRespawn.cs`, `Assets/Tests/PlayMode/SystemsTests.cs`, `WingAKit.Shell` (adds the `Checkpoint` component).
*Steps:* section 4.8. Tests with two dummy chamber prefabs created at test time: entering the second checkpoint changes `CurrentIndex`; `Kill` respawns at the current spawn as Solid within 1.2 s and re-enables input; `ResetCurrentChamber` restores a moved crate to its prefab position and drops a held object first; destroying a chamber raises no exception in `CameraOccluderFade` or `PressurePlate`.
**Done when:** 4 new tests pass.

**T20 [U] (sonnet) — Puzzle and prop prefabs.**
*Deps:* T09, T11, T18, T19. *Touches:* `Assets/Editor/WingA/PuzzlePrefabBuilder.cs`, `Assets/Scripts/FX/FanSpinner.cs`, `Assets/Prefabs/Puzzle/*.prefab`, `Assets/Prefabs/Kit/Rail_2m.prefab`.
*Steps:* remap materials; build every prefab of table 4.10 with the stated components, defaults, child names and layers; set private fields with `WingAKit.SetRef/SetValue` (`latching` on sockets and levers). `FanSpinner` rotates `Blades` at a rate eased toward 900°/s while its `DraftZone` runs. Complete `WingAKit.ExitDoor`, `Gate`, `Cable`.
**Done when:** eval: the 15 prefab assets of table 4.10 exist (`CableStrip` is generated by `WingAKit.Cable` and needs no asset); `LiquidSocket`, `FuseSocket`, `Lever` have `latching == true` and `PressurePlate` has `false` (SerializedObject); every trigger collider is on layer 9; `GameObjectUtility.GetMonoBehavioursWithMissingScriptCount` is 0 for each.

**T21 [U] (sonnet) — Puzzle element tests.**
*Deps:* T20. *Touches:* `Assets/Tests/PlayMode/PuzzleElementTests.cs`.
*Steps:* tests instantiate the real prefabs on a flat room: plate + rail crate + gate + blast door (door `IsOpen` after the bot pushes the crate on; closed again after pushing it off); liquid socket latches; fuse pickup → socket insert → signal on; lever latches from Gas; fan + cooler column condenses Gas; heater toggled by a lever through a gate; vent shutter opens from a gate.
**Done when:** 7 new tests pass; screenshot `T21_bench.png` of all elements in a row under `LightingRig`.

**T22 [U] (sonnet) — Chamber 1 "Intake".**
*Deps:* T21. *Touches:* `Assets/Editor/WingA/Chamber1Builder.cs`, `Assets/Prefabs/Chambers/Chamber_01_Intake.prefab`, `Assets/Tests/PlayMode/Chamber1Tests.cs`.
*Steps:* `Shell(root, 10, includeSouthWall: true)`, then the table in 3.1; `chamberIndex` 0. The test uses the bot script in 8.2 with a `ChamberManager` created by the test.
**Done when:** `Chamber1_Solvable` passes; `Chamber1_Door_Closes_When_Player_Leaves_Plate` passes (the bot stands on the plate, runs for the door and is stopped by it); top-down screenshot `T22_c1_top.png` and gameplay-camera screenshot `T22_c1_game.png`.

**T23 [U] (sonnet) — Chamber 2 "Seepage".** *Deps:* T22. *Touches:* `Chamber2Builder.cs`, `Chamber_02_Seepage.prefab`, `Chamber2Tests.cs`. *Steps:* `Shell(root, 12, false)`, table 3.2, `chamberIndex` 1.
**Done when:** `Chamber2_Solvable` (route B of 8.2) passes; `Chamber2_Drain_Kills_Liquid_Not_Solid` passes; `Chamber2_Solid_And_Gas_Cannot_Cross_Divider` passes; screenshots `T23_c2_top`, `T23_c2_game`.

**T24 [U] (sonnet) — Chamber 3 "Updraft".** *Deps:* T23. *Touches:* `Chamber3Builder.cs`, `Chamber_03_Updraft.prefab`, `Chamber3Tests.cs`. *Steps:* `Shell(root, 12, false)`, table 3.3, `chamberIndex` 2.
**Done when:** `Chamber3_Solvable` passes; `Chamber3_Draft_Condenses_Gas` passes (flying the straight line from the vent to the lever ends as Liquid with y < 0.7); `Chamber3_Lever_Unreachable_As_Solid_Or_Liquid` passes; screenshots `T24_c3_top`, `T24_c3_game`.

**T25 [U] (sonnet) — Chamber 4 "Relay".** *Deps:* T24. *Touches:* `Chamber4Builder.cs`, `Chamber_04_Relay.prefab`, `Chamber4Tests.cs`. *Steps:* `Shell(root, 12, false)`, table 3.4, `chamberIndex` 3.
**Done when:** `Chamber4_Solvable` passes; `Chamber4_Heater_Blocks_Liquid_At_Slot` passes (Liquid aimed at the slot ends as Gas outside the cage); `Chamber4_Gas_Cannot_Carry_Fuse` passes; `Chamber4_Reset_Restores_Fuse_And_Heater` passes; screenshots `T25_c4_top`, `T25_c4_game`.

**T26 [U] (sonnet) — Chamber 5 "Junction".** *Deps:* T25. *Touches:* `Chamber5Builder.cs`, `Chamber_05_Junction.prefab`, `Chamber5Tests.cs`. *Steps:* `Shell(root, 16, false)`, table 3.5, `chamberIndex` 4.
**Done when:** `Chamber5_Solvable_LeverFirst` passes; `Chamber5_Solvable_CrateFirst_ThenUndo` passes; `Chamber5_Loft_Sealed_Until_Circuit` passes; `Chamber5_BlastDoor_Needs_All_Three` passes (each two-of-three combination leaves the door closed); screenshots `T26_c5_top`, `T26_c5_game`.

**T27 [U] (haiku) — Chamber 6 "Exit".** *Deps:* T22. *Touches:* `Chamber6Builder.cs`, `Chamber_06_Exit.prefab`. *Steps:* section 3.6: floor tiles and collider 12 × 6, corridor side walls from `Wall_2m` × 3 per side at x = ±2 (yaw 90°), end wall `Wall_4m` at (0, 0, −6), ceiling collider, `Checkpoint` index 5, `LevelExit` trigger on layer `Trigger`, `Sign_WingB` on the end wall.
**Done when:** eval on the prefab: one `LevelExit`, one `Checkpoint` with index 5; screenshot `T27_c6_game.png`.

**T28 [U] (sonnet) — Scene assembly.**
*Deps:* T08, T26, T27. *Touches:* `Assets/Editor/WingA/WingASceneBuilder.cs`, `Assets/Scenes/Wing_A.unity`, `ProjectSettings/EditorBuildSettings.asset`, `Assets/Tests/PlayMode/WingASceneTests.cs`.
*Steps:* `WingASceneBuilder.Build()` creates the scene of 4.12 from scratch: applies lighting settings, instantiates prefabs at the origins in 0.2, creates the camera (`FollowCamera` target = Player, occluder mask = Environment), wires `ChamberManager.chambers` (prefab + instance for all six), saves. Build Settings: `Wing_A` at index 0, `JunctionRoom` at 1, `SampleScene` removed.
**Done when:** eval after opening the scene: 6 chamber roots at the listed z positions; `ChamberManager` has 6 slots with non-null prefab and instance; the Player is a root object; 5 s of play mode logs no errors; test `WingA_Scene_Loads_And_Player_Spawns_In_Chamber1` passes; screenshot `T28_start.png`.

### M4 — Game feel and polish

**T29 [U] (sonnet) — State transition effects.** *Deps:* T15, T28. *Touches:* `Assets/Scripts/FX/StateTransitionFx.cs`, `PlayerBuilder.cs`, `Assets/Tests/PlayMode/FxTests.cs`. *Steps:* section 6.2. The vignette pulse goes through the global Volume's Vignette override; death visuals hook `PlayerRespawn.Died/Respawned`.
**Done when:** test `TransitionFx_Fires_Burst_On_Switch` passes (particle count > 0 within 0.1 s of a switch; the new visual's scale is back to 1 ± 0.01 after 0.3 s); screenshot `T29_shift_burst.png` captured about 0.08 s after a shift shows the ring and particles.

**T30 [U] (sonnet) — Puzzle element feedback.** *Deps:* T29. *Touches:* `Assets/Scripts/FX/PuzzleFeedback.cs`, `PuzzlePrefabBuilder.cs` (adds particle systems, lights and `PuzzleFeedback` to each prefab); then re-run the chamber builders and the scene builder.
*Steps:* table 6.3, one configuration block per row. Sound calls are added in T31.
**Done when:** all chamber tests still pass; screenshots `T30_plate_on.png` (pad glowing, cable green), `T30_fan_running.png` (streaks visible), `T30_heater_on.png` and `T30_heater_off.png` (clearly different), `T30_socket_filled.png`, `T30_wire.png`.

**T31 [U] (sonnet) — Procedural sound.** *Deps:* T30. *Touches:* `Assets/Scripts/FX/SfxPlayer.cs`, `Assets/Scripts/FX/PlayerAudio.cs`, calls in `PuzzleFeedback` and `StateTransitionFx`, `PlayerBuilder.cs`, `WingASceneBuilder.cs`. *Steps:* section 6.4.
**Done when:** test `Sfx_All_Ids_Resolve` passes (every id listed in 6.4 exists; each clip is longer than 0.05 s and has non-zero samples); no "clip not found" warning appears during the chamber tests.

**T32 [U] (sonnet) — HUD.** *Deps:* T28. *Touches:* `Assets/Scripts/UI/StateHud.cs`, `Assets/Prefabs/Systems/HUD.prefab`, `WingASceneBuilder.cs`. *Steps:* section 6.5.
**Done when:** screenshots `T32_hud_solid`, `_liquid`, `_gas` show the correct chip highlighted; `T32_death_toast.png` shows the message; `T32_end_card.png` after moving the player into the exit trigger by eval.

**T33 [U] (sonnet) — Dressing pass.** *Deps:* T12, T30. *Touches:* `KitPrefabBuilder.BuildProps()`, `Assets/Editor/WingA/ChamberDressing.cs`; chamber builders call `ChamberDressing.Apply(root, index)` as their last step; rebuild all.
*Steps:* per chamber: a `WallLight` every 4 m on the north and side walls at y = 3.0 (with Point lights per 2.2); two pipe runs at y = 3.4 along one side wall with brackets every 2 m; one `CableTray_2m` run on the opposite wall; 3–5 floor props (`Console`, `Canister`, `Locker`) only against walls and at least 1.5 m from any puzzle object, slot, vent, rail or cable; `HazardStripe_2m` in front of every exit door and along heater and drain edges; signs per section 3. Floor-standing props get a BoxCollider on layer `Environment`; wall-mounted props get none.
**Done when:** all chamber tests still pass; eval: no prop collider bounds intersect any trigger bounds or a rail's travel box; screenshots `T33_c1_game.png` … `T33_c6_game.png`.

**T34 [U] (haiku) — Camera framing check.** *Deps:* T33. *Touches:* `WingASceneBuilder.cs` (camera values only, and only if a check fails). *Steps:* for each chamber move the player (eval `Teleport`) to its spawn and to its most enclosed spot (C2 (−4, 0, −8), C4 inside the cage (−4, 0, −10), C5 circuit room (−4, 0, −8) and loft (4, 2.6, −8)), wait 1 s, capture.
**Done when:** 10 screenshots `T34_cam_*.png`; in each the player is visible (not hidden behind an unfaded wall) and inside the middle 60 % of the frame.

### M5 — Full verification

**T35 [U] (sonnet) — Full playthrough and negative tests.** *Deps:* T34. *Touches:* `Assets/Tests/PlayMode/WingAPlaythroughTests.cs`, `WingANegativeTests.cs`. *Steps:* sections 8.3 and 8.4.
**Done when:** `WingA_FullPlaythrough` passes three times in a row; all negative tests pass; the whole PlayMode suite is green.

**T36 [U] (sonnet) — Real-input smoke test and screenshot checklist.** *Deps:* T35. *Steps:* section 8.5 (simulated keys) and the captures for 8.6.
**Done when:** the key-driven sequence produces the expected state changes; all checklist screenshots exist in `Screenshots/WingA/final/`.

**T37 [U] (sonnet, after lead review) — Visual QA punch list.** *Deps:* T36. *Steps:* the lead reviews the final screenshots against 8.6 and writes at most 10 concrete fixes (object, problem, change). The agent applies them in the builders (never by hand-editing generated prefabs or the scene) and rebuilds.
**Done when:** each fix has a before/after screenshot; all tests pass.

**T38 [U] (haiku) — Final gate.** *Deps:* T37. *Steps:* set `logChanges = false` on puzzle prefabs through the builder; rebuild everything from builders in order (materials → kit prefabs → puzzle prefabs → player → chambers → scene); run the full PlayMode suite; play `Wing_A` for 60 s and sample frame time by eval.
**Done when:** suite green; console has zero errors and zero warnings from `Stateless.*`; average frame time < 16.7 ms in the Game view at 1920 × 1080; `git status` shows only intended files.

Ticket count: **38** (T01–T38) plus the conditional **T15b**.

---

## 8. Verification

### 8.1 `PlayerBot` (test assembly)

Drives the real components through `PlayerMotor.SetInputOverride`. It never sets positions, except an explicit `Teleport` in test set-up.

```csharp
public sealed class PlayerBot {
  public PlayerBot(GameObject player);
  public IEnumerator MoveTo(Vector3 world, float tolerance = 0.45f, float timeout = 8f);   // XZ only
  public IEnumerator FlyTo(Vector3 world, float tolerance = 0.5f, float timeout = 10f);    // Gas: XZ steering + rise while y < target.y - 0.1
  public IEnumerator Hold(Vector2 worldDirXZ, System.Func<bool> until, float timeout);     // e.g. pushing a crate
  public IEnumerator Switch(MatterState s);            // TrySwitch, wait one FixedUpdate, assert CurrentState == s
  public IEnumerator WaitFor(System.Func<bool> condition, float timeout, string what);
  public bool LastStepTimedOut { get; }
}
```
Steering rule (needed because Liquid coasts): direction = normalised XZ vector to the target; input is released when the remaining distance ≤ speed ÷ brake + tolerance ÷ 2 (brake: Solid 12, Liquid 3.5; Gas uses drag 1.15), and re-applied if the bot stops short. A step succeeds when within tolerance with speed < 1.5 m/s. By default a timeout fails the test with the step name and the last position; steps that are expected to time out pass `expectTimeout: true`.

### 8.2 Per-chamber solution scripts (chamber-local XZ, or XYZ for `FlyTo`; add the chamber origin)

**Chamber 1**: MoveTo (5.0, −2.0) → MoveTo (5.0, −4.0) → Hold (−1, 0) until `Plate_1.IsActive` (8 s) → WaitFor `Door_1.Progress > 0.8` → MoveTo (0, −8.5) → MoveTo (0, −11.6) → assert `ChamberManager.CurrentIndex == 1`.

**Chamber 2 (route B)**: Switch Liquid → MoveTo (3, −4.5) → MoveTo (3, −7.4) → Switch Solid → MoveTo (−2.5, −8) → MoveTo (−4, −8) → Switch Liquid → WaitFor `Socket_2.IsActive` (2 s) → Switch Solid → MoveTo (−1.5, −11) → MoveTo (0, −11.2) → MoveTo (0, −13.6) → index 2.

**Chamber 3**: Switch Gas → FlyTo (1, 3.2, −3.5) → FlyTo (1, 3.2, −5.7) → FlyTo (−0.5, 3.3, −10.75) → FlyTo (3.0, 3.3, −10.75) → WaitFor `Lever_3.IsActive` → FlyTo (0, 1.0, −10.6) → Switch Solid → MoveTo (0, −13.6) → index 3.

**Chamber 4**: Switch Gas → FlyTo (−3, 3.2, −6.5) → FlyTo (−3, 3.2, −9.0) → FlyTo (−4.5, 1.2, −10.8) → WaitFor `Lever_4.IsActive && !Heater_4.IsActive` → FlyTo (−4.6, 0.7, −9.4) → Switch Solid → MoveTo (−4.5, −9.6) → `carry.TryPickup()` returns true → Switch Liquid → assert `carry.IsHolding` → MoveTo (−5, −9) → MoveTo (−5, −6.4) → MoveTo (−5, −4.5) → Switch Solid → MoveTo (3, −10.5) → `carry.TryApply()` returns true → WaitFor `Door_4.Progress > 0.8` → MoveTo (0, −10.5) → MoveTo (0, −13.6) → index 4.

**Chamber 5 (lever first)**: Switch Liquid → MoveTo (−3, −4.5) → MoveTo (−3, −6.9) → MoveTo (−4, −7.9) → WaitFor `Socket_5.IsActive` → Hold (0, −1) until state == Gas (3 s; the wire) → Switch Liquid → MoveTo (−3, −7.2) → MoveTo (−3, −4.5) → assert `!Fan_5.IsRunning && Shutter_5.IsOpen` → Switch Gas → FlyTo (0.4, 3.2, −7.0) → FlyTo (0.4, 3.2, −9.0) → FlyTo (3.2, 3.2, −9.0) → FlyTo (4, 3.2, −8) → WaitFor `Lever_5.IsActive` → FlyTo (3.2, 3.2, −9.0) → FlyTo (0.4, 3.2, −9.0) → FlyTo (0, 1.0, −5) → Switch Solid → MoveTo (−4.7, −1.5) → MoveTo (−4.7, −3.0) → Hold (+1, 0) until `Plate_5.IsActive` (6 s) → WaitFor `Door_5.Progress > 0.8` → MoveTo (−1.3, −5) → MoveTo (0, −7) → MoveTo (0, −17.6) → index 5 → MoveTo (0, −19.0) → assert `LevelExit` reached.

**Chamber 5 (crate first, then undo)**: push as above until `Plate_5.IsActive`; assert `Fan_5.IsRunning`; do the socket steps; Switch Gas; FlyTo (0.4, 3.2, −9.0) with a 4 s timeout, `expectTimeout: true`, and assert y < 1.5; FlyTo (0, 1.0, −5); Switch Solid; MoveTo (4.6, −1.5) → MoveTo (4.6, −3) → Hold (−1, 0) until `!Plate_5.IsActive` (6 s); then the lever steps; then push the crate back on and exit.

### 8.3 Full playthrough

`WingA_FullPlaythrough` loads `Wing_A`, runs the five scripts back to back with no teleports, and asserts at the end: `LevelExit` reached, no error logs (`LogAssert.NoUnexpectedReceived`), elapsed game time < 240 s. Run at `Time.timeScale = 1` (the movement tuning is validated at real time).

### 8.4 Negative tests (prove the puzzles cannot be skipped)

| Test | Assertion |
|---|---|
| `C1_Gas_And_Liquid_Cannot_Press_Plate` | each rests on the plate for 2 s; `Plate_1.IsActive` stays false |
| `C2_Gas_Cannot_Use_Slot` | Gas pushes at the slot for 3 s; z stays > −5.7 |
| `C2_Gas_Cannot_Fill_Socket` | Gas placed on the basin (set-up teleport); the socket stays off |
| `C3_Solid_And_Liquid_Cannot_Leave_South_Half` | each pushes at every divider module for 2 s; z stays > −4.7 |
| `C4_Liquid_Cannot_Enter_While_Heater_On` | ends as Gas with z > −7.7 |
| `C4_Fuse_Not_Reachable_From_Outside_Cage` | Solid pressed against the glass at (−1.4, −10.2), and (heater off) at (−4, −7.4): `TryPickup` returns false at both |
| `C5_Gas_Cannot_Enter_Loft_Before_Circuit` | FlyTo (3.2, 3.2, −9) times out with x < 1.6 |
| `C5_Gas_Cannot_Enter_Circuit_Room` | Gas pushes at the slot; z stays > −5.7 |
| `C5_Door_Needs_All_Three` | three two-of-three set-ups; `Door_5.IsOpen` is false in each |
| `Reset_Each_Chamber` | for each chamber: move the crate / pull the lever / seat the fuse, call `ResetCurrentChamber`, assert every `SignalSource` in the new instance is inactive and the player is at the spawn |

### 8.5 Real-input smoke test (T36)

With `Wing_A` in play mode, using `runtime simulate_key`: press `2` → eval state == Liquid; press `3` → Gas; hold `Space` 1 s → eval player y > 1.0; release, press `1` → Solid; hold `D` 1 s → eval player x decreased by more than 3; press `R` → eval player within 0.5 m of the chamber 1 spawn. This proves the keyboard path, which the bot bypasses.

### 8.6 Screenshot checklist (the lead reviews; 1920 × 1080, gameplay camera unless stated)

1. Spawn view of each chamber: the exit door is in frame, and the main puzzle object or its cable is visible.
2. Each state in chamber 1: silhouettes distinguishable at a glance; the player is the brightest non-emissive object.
3. Every puzzle element off and on (plate, socket, lever, fan, heater, shutter, fuse socket, the three lamps): the on state is obvious in a still image.
4. Colour audit: no orange, cyan or violet surface larger than 0.3 m that is not interactive.
5. No pink materials, no z-fighting at wall joints or floor seams, no gaps at wall bases, no floating props.
6. Shadows: present under walls, crate and player; no shadow acne; no visible cascade seam.
7. Bloom: emissives glow without white-out; wall panels do not bloom.
8. Occlusion: the player near every south wall and inside every enclosed room is visible through a faded wall.
9. Top-down orthographic capture of the whole wing (`final/overview_top.png`) matches the maps in section 3.
10. HUD legible over the darkest and the brightest floor areas.

### 8.7 Console gate

After every ticket and at the end: zero errors; zero warnings from `Stateless.*`. `[Signal]` and `[Gate]` info logs are allowed during development and are switched off in T38.

---

## 9. Risks and fallbacks

| # | Risk | Likelihood | Mitigation / fallback |
|---|---|---|---|
| 1 | Robot retarget looks wrong (arms through the egg torso, foot slide at 9.6 m/s) | Medium | T13 is an explicit gate with close-up shots. Fallback T15b (rigid procedural robot, fully specified). Stand-in: the Kevin Iglesias mannequin, so nothing else blocks. The Sprint clip at blend threshold 9.0 limits foot slide. |
| 2 | Blender → Unity axis or scale mismatch | Medium | T04 + T06 calibrate with a marker asset before any real asset is built; one function (`to_blender`) holds the mapping. |
| 3 | Boolean cuts give bad shading or non-manifold slots and vents | Medium | Exact solver, bevel after cutting, weighted normals. Fallback: build walls with openings from separate boxes (two posts plus lintel or sill); the collider tables already describe that decomposition. |
| 4 | Liquid at 14 m/s is hard to steer through chamber 2 | Medium | Solution B (walk across the drain as Solid) is intended and is what the automated test uses. If playtests show frustration, shorten the gutter to end at z = −9 (one number in `Chamber2Builder`). Do not change movement tuning. |
| 5 | Chamber 5's ordering trap reads as unfair | Medium | The plate → fan cable is visible, the fan start is loud, and the rail allows undoing. If the lead's playtest shows confusion: add an `IndicatorLamp` on the fan housing fed by `Plate_5` and a hazard stripe at the cable fork. No logic change. |
| 6 | Runtime re-instantiation of a chamber leaves stale references (camera fade, carry, plate occupants) | Low–Medium | `ChamberManager` drops the held object first; the existing classes already null-check; T19 tests it. Fallback: reload the scene and restore the checkpoint index from a static field (changes `ChamberManager` only). |
| 7 | Trigger events missed when the capsule is resized on a state switch | Medium | `PlayerTriggerZone` re-checks bounds every FixedUpdate (the `LiquidSocket` pattern). T18 tests conversions while standing still. |
| 8 | Gas squeezes through the 0.70 m slot (0.80 m sphere) because of contact tolerance | Low | Negative tests in T17 and T35. Fallback: lower the slot to 0.65 m in `SM_Wall_Slot_2m` and its collider row. |
| 9 | Forward+, MSAA and many point lights cost too much on the user's machine | Low | T38 measures frame time. Fallback order: MSAA 2x, accent lights off (emissive only), shadow resolution 2048. |
| 10 | Moving scripts under an asmdef breaks references (Kevin Iglesias demo scripts, the glTF exporter) | Low | T01 verifies a clean compile and JunctionRoom play. Fallback: add the missing assembly reference; never move third-party scripts. |
| 11 | Unity CLI command names or arguments differ from what a ticket assumes | Medium | Tickets state checks as C# expressions and outcomes, not exact CLI strings. Agents discover syntax with `unity command --query`; anything not exposed as a command can be done through `script eval`. |
| 12 | Two agents use the Editor at once | Medium | Lane rule in 0.6. The lead hands out the Lane U lock explicitly. |
| 13 | Hand edits to generated prefabs or the scene get wiped by a rebuild | Medium | Rule: everything under `Prefabs/Kit`, `Puzzle`, `Chambers`, `Player`, `Systems` and the scene `Wing_A` is generated; change the builder, not the output. T38 rebuilds everything from scratch as the final proof. |
| 14 | MaterialPropertyBlock emission does not show (keyword off) | Low | `MaterialLibraryBuilder` enables `_EMISSION` on every signal-driven material; T30 screenshots prove the on/off difference. Fallback: swap `sharedMaterial` between an off and an on material. |
| 15 | API keys are committed in `Tools/*/.env.local` | Already true | T01 untracks them. The user should rotate the fal.ai and Meshy keys; rewriting history is the user's decision. |
| 16 | Legacy UI font or the uGUI assembly reference is missing | Low | Fallback: an IMGUI `OnGUI` HUD with the same content. |
| 17 | Humanoid facts in section 1.3 were read from `.meta` files, not checked in a running Editor | Low | T13's first check is `avatar.isValid && avatar.isHuman`. |

Out of scope for this plan, deliberately: fragile glass floors, fall damage, Liquid freezing, the fan's Liquid shortcut, a transformation budget, narrative, menus, save data, authored audio assets, a standalone build.
