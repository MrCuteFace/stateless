# Stateless — character-feel milestone (tickets C01–C19)

Scope: the player character only. Push that reads right, six real state morphs, a real Gas form, eyes in every form, and the T37b punch items P7–P12. Camera, HUD, fans and doors belong to T37a and are not touched here.

Read before any ticket: `Docs/AGENT_NOTES.md` (CLI usage, lanes, gotchas), `Docs/PLAN.md` sections 0 and 2.1, then sections 4–6 of this document and your ticket in section 8.

Conventions used below: times are milliseconds from the frame the gameplay state switches (t = 0). "Strip" means a frame-strip PNG made with the tool in section 7. All new runtime code is in assembly `Stateless.Runtime`, all builders in `Stateless.EditorTools`, all tests in `Stateless.Tests.PlayMode`.

---

## 1. Diagnosis

### 1.1 Why the push looks late

Measured from `Assets/Animations/Generated/HumanM@Push01.fbx` (241 frames at 30 fps = 8.0 s, one clip, `loopTime` on, used whole):

| Frames | Time | What the clip does |
|---|---|---|
| 0–10 | 0.00–0.35 s | Stands upright, arms at the sides |
| 11–40 | 0.35–1.35 s | Raises the arms and leans in (hands go from y 1.03 to 1.20, 0.8 m forward) |
| 41–190 | 1.35–6.35 s | The actual push-walk, three 50-frame cycles (1.67 s each) |
| 191–240 | 6.35–8.0 s | Stands back up, arms drop |

Four separate causes stack up:

1. **The wind-up is inside the looping clip.** Entering `Push` always starts at frame 0, so the robot stands with its arms down for 0.35 s and then takes another second to reach the push pose, all while the crate is already sliding. This is exactly "moving to the pushing position after the push has started". `T14_anim_push.png` shows it: arms at the sides, crate in contact.
2. **The loop includes the stand-up.** Every 8 s of continuous pushing the robot lets go, stands up for 2.5 s and winds up again.
3. **The trigger is reactive.** `Pushing` becomes true only when `PushableCrate.OnCollisionStay` calls `PlayerMotor.NotifyPushing()`, which needs contact plus an approach speed of 0.5 m/s. There is no anticipation, and the flag drops (0.05 s grace) whenever the crate stalls, so the state flickers at rail ends.
4. **Nothing ties the body to the crate.** No hand IK in the push state, cadence is the clip's own (0.65 m/s root speed) regardless of crate speed, and the visual yaw follows velocity rather than squaring up to the face. The `Locomotion → Push` blend is 0.12 s and `Push → Locomotion` 0.15 s, with interruption off.

### 1.2 Why there are no morphs

`PlayerStateMachine.ApplySwitch` calls `SetActive(false)` on the old visual and `SetActive(true)` on the new one in the same frame. `StateTransitionFx` then plays a scale pop (0.6 → 1.12 → 1.0 in 0.22 s) on the new visual, a particle burst and a ring. The two forms are never on screen together, so no morph is possible; PLAN 5.5 says "Shift out / in: none, procedural" and PLAN 5.6 forbids custom shaders, which removed dissolve and vertex effects from the toolbox. That rule is lifted for the player (hand-written HLSL only, no Shader Graph).

### 1.3 Why Gas is "3 circles"

`Visual_Gas` is six opaque-edged `SM_GasPuff` spheres with `M_PlayerGas` (URP Lit, alpha 0.18) bobbing on sines, plus one `Mist` particle system. The sphere silhouettes are hard, and from the gameplay camera three of them overlap into three discs (`Screenshots/WingA/final/t02_c1_gas.png`).

### 1.4 New finding: the robot's rig is broken (this is P9, and more)

Read from `Robot_Base.fbx` in Blender (armature space, model 1.0 units tall):

| Bone | Head position | Problem |
|---|---|---|
| `LeftUpLeg` | (+0.039, 0, 0.380) | fine |
| `RightUpLeg` | (**+0.040**, 0, 0.398) | starts at the **left** hip |
| `RightLeg` | (−0.061, 0, 0.223) | |
| `RightFoot` | (−0.105, 0, **0.325**) | ankle is **above** the knee |
| `LeftLeg` / `LeftFoot` | z 0.136 / 0.109 | knee and ankle 3 cm apart |

The mesh itself is a clean T-pose (one connected island, 15,595 vertices, 31,194 triangles, one material), but the Meshy auto-rig misplaced the leg bones and bled leg weights into the torso (166 torso vertices follow `RightUpLeg`). Unity builds the Humanoid avatar from that pose, so every Solid frame shows the right leg folded up and the egg torso pinched into a cone (`T16_close_solid.png`, `T13_robot_run_close2.png`, `T13_diag_idle_side.png`). The "odd mid-stride idle" in P9 is this, not a blend-tree problem. No animation work can look right on this rig, so ticket C03 re-rigs the same mesh in Blender.

### 1.5 Other findings

- `HumanM@PickUp01.fbx` is 217 frames (7.2 s): bend starts at frame 18, the hand is lowest at frame 45, the body is upright again at frame 72, and the rest is the character inspecting its hand. At state speed 1.6 the whole thing plays 3.8 s (P7).
- The held object teleports to the chest on the frame E is pressed, then the pickup animation plays without it.
- The eyes exist only as cyan pixels in `texture_0.png`. They cannot blink, look, or survive a form change.
- `Tools/FalAnimation` and `Tools/MeshyPipeline` call paid cloud APIs. Not usable (no network). Nothing in this plan depends on them.

### 1.6 What to keep

- `PlayerMotor`, the tuning tables, `PushableCrate`'s scripted push, `PlayerCarry`'s gameplay logic, and all public events. Gameplay state still switches instantly.
- The Kevin Iglesias locomotion set (Idle01/02, Walk, Run, Sprint, Jump, Fall, Land) and the blend-tree thresholds and time scales in `PlayerBuilder`.
- Frames 51–151 of `Push01` (two clean push-walk cycles) and frames 26–72 of `PickUp01`.
- `LiquidVisual`'s spring (it already jiggles well), `Drips`, the `StateTransitionFx` ring, FOV kick, forced-shift vignette, refuse shake, landing squash and dust.
- `SfxPlayer` and its ids, `FollowCamera.KickFov`.
- The robot mesh and texture, the palette of PLAN 2.1, the child names `Visual_Solid`, `Visual_Liquid`, `Visual_Gas`.

---

## 2. Character design spec

### 2.1 Palette (PLAN 2.1, plus three additions)

| Use | Colour | Notes |
|---|---|---|
| Solid accent | `#FF9B2F` | "set" sparks, ring and edge glow when arriving in Solid |
| Liquid accent / body | `#25C8F2` | blob, droplets, melt edge |
| Liquid deep | `#0E6F8F` | blob core colour |
| Gas accent | `#B68CFF` | cloud body, steam |
| Gas light | `#D9CCFF` | cloud highlights, sublimation edge `#E9DCFF` |
| Visor dark | `#0B1020` | eye backing rim |
| Eye, Solid | `#39E6FF` × 3.0 (HDR) | matches the old baked eyes and the VisorGlow light |
| Eye, Liquid (new) | `#D8FBFF` × 2.5 | white-cyan so it reads on a cyan blob |
| Eye, Gas (new) | `#E6F6FF` × 2.5 | white-cyan so it reads on violet |
| Reform (new) | `#9FE8FF` | respawn tint (the existing frost colour) |
| Hazard forced shift | wire `#FFE14A`, heater `#FF3B30`, cooler `#9FE8FF` | replaces the accent on forced shifts |

### 2.2 Screen-size budget

Gameplay camera: 8.3 up, 7.6 back, so 11.25 m from the player, FOV 48° vertical. At 1920 × 1080 that is **108 px per metre** at the player.

| Thing | World size | On screen |
|---|---|---|
| Robot | 1.65 m tall | 178 px |
| Liquid blob | 1.1 m wide | 119 px |
| Gas cloud | 1.0–1.2 m across | 108–130 px |
| One eye, Solid | 0.10 × 0.12 m | 11 × 13 px |
| One eye, Liquid / Gas (× 1.25) | 0.125 × 0.15 m | 13 × 16 px |

Every eye must stay ≥ 10 px wide with a bloom halo. That is why the eyes grow 25 % outside Solid.

### 2.3 The eyes — one object for the whole game

One `PlayerEyes` object (child `Eyes` of the Player root, never under a `Visual_*` root) lives through every form and every morph. It is the thread that makes the three forms one character.

- **Geometry:** two quads `EyeL`, `EyeR` (`MeshRenderer`, shared quad mesh 1 × 1 m, scaled). No shadows. Shader `Stateless/PlayerEyes` (5.6) draws a rounded rectangle with a signed-distance function, so it stays crisp at any size.
- **Shape:** half-size (0.62, 0.78 × open) in quad space, corner radius 0.45 × the smaller half-size. A dark backing (visor colour) 18 % larger sits behind it with alpha `_RimAlpha`; a soft halo extends outside.
- **Baked eyes:** removed from the robot texture by C06 (`texture_0_noeyes.png`), so a blink shows a dark visor.
- **Anchors:** each form supplies an `EyeAnchor` (position, rotation, spacing between eye centres, size multiplier, rim alpha, colour). `PlayerEyes` blends anchors with the weights in `EyesPose.w`.

| Form | Position | Facing | Spacing | Size | Rim |
|---|---|---|---|---|---|
| Solid | bones `EyeL` / `EyeR` under `Head` (C03), 6 mm in front of the visor along the bone's Y axis | bone rotation (follows the head) | from the bones (≈ 0.18 m) | 1.0 (0.10 × 0.12 m) | 0 |
| Liquid | on the blob's top surface: blob-local (0, 0.86 H, 0.28 R) where H and R are the blob's current world height and half-length, sprung (stiffness 120, damping 14) so the eyes ride and jiggle | plane normal = normalize(0.8 up + 0.6 travel direction), then slerped 35 % toward the camera | 0.20 m | 1.25 | 0.75 |
| Gas | cloud centre + 0.12 up + 0.18 along the look direction, with a slow bob (±0.03 m at 0.6 Hz) | toward the camera, yawed up to 25° toward the look direction | 0.22 m | 1.25 | 0.5 |

- **Look direction:** the horizontal input direction if any, else the velocity direction above 0.3 m/s, else the last one. In Solid the body already faces that way, so the eyes only shift inside the visor: up to 0.02 m sideways when the turn rate exceeds 90°/s (they lead the turn) and in idle glances. In Liquid and Gas the whole eye pair slides toward the look direction (table above) and each eye shape is offset 10 % of its width the same way.
- **Blink:** interval random 2.8–5.5 s. Close 60 ms, hold 40 ms, open 90 ms (drive `open` 1 → 0.05 → 1). 15 % of blinks are doubles (120 ms gap). No blink during a morph except the ones the tracks script.
- **Expressions** (all are just `open`, an offset and a glow value): refuse = squint 0.5 for 180 ms with the existing shake; landing harder than 6 m/s = wide 1.3 for 150 ms; Solid idle longer than 3 s = glance left 0.4 s, right 0.4 s, every 4–7 s; Liquid at more than 9 m/s = squint 0.7 (wind); death and reform, see 3.8.
- **Depth:** `ZTest LEqual`, `ZWrite Off`, queue Transparent+20. The blob and the cloud do not write depth, so the eyes always show through their own body, while walls and crates still hide them.

### 2.4 Liquid personality

- Keep `LiquidVisual`'s spring, stretch, teardrop and `Drips`.
- New shader `Stateless/LiquidBlob` (5.6): vertex wobble (three travelling sines, amplitude 0.025 m idle, up to 0.06 m with `_Boil`), a fresnel rim in `#9FE8FF`, a fake specular blob that follows the key light, body `#25C8F2` to deep `#0E6F8F` by view angle, alpha 0.82.
- Idle: breathing (height × (1 ± 0.04) at 0.8 Hz, already there), plus a "blorp" every 5–8 s: one bubble particle rises 0.2 m and pops, the spring gets a +0.6 m/s kick on Y, the eyes blink.
- Stopping from more than 6 m/s: the eyes overshoot forward 0.08 m and spring back (they are sprung, so this is free).
- Falling: teardrop (existing), eyes at the top, wide 1.2.
- Carrying the fuse: unchanged (it floats above the blob); the eyes look up at it for 0.3 s after the switch.

### 2.5 Gas cloud

`Visual_Gas` is rebuilt. `GasPuffVisual` and the sphere meshes are no longer in the Wing A prefab (the script file stays for JunctionRoom).

| Layer | Spec |
|---|---|
| `Body` (ParticleSystem, **local** space) | rate 20/s, lifetime 1.2–1.5 s (≈ 27 alive, max 40), start size 0.55–0.85 m, sphere shape r = 0.28 at local y 0.45, start speed 0, orbital velocity Y 0.9 rad/s × `swirl`, radial −0.05, noise strength 0.18 / frequency 0.5 / scroll 0.4, rotation over lifetime ±25°/s, random start rotation, size over lifetime 0.8 → 1.1, colour over lifetime `#D9CCFF` → `#B68CFF`, alpha 0 → 0.5 (at 20 %) → 0.5 (70 %) → 0, texture-sheet 2 × 2 with a random fixed frame, material `M_GasCloud` |
| `Wisps` (ParticleSystem, **world** space) | 6/s plus 5 per metre travelled, lifetime 0.6–0.9 s, size 0.30–0.50 m, start speed 0.1, velocity over lifetime y +0.25, alpha peak 0.30, max 40, same material. Gives the trail. |
| `Core` (quad, additive) | `M_GasCore` (URP Particles/Unlit, additive, `T_SoftCircle`), 0.5 m, colour `#E9DCFF` × 2.2, billboarded in `LateUpdate`, pulse ±12 % at 1.3 Hz, at the cloud centre |
| `Motes` (ParticleSystem, local) | 8/s, lifetime 1.0 s, size 0.05–0.08 m, orbital Y 3 rad/s at radius 0.22 m, `M_Particle_Spark` additive, `#FFFFFF` |
| `CoreLight` | Point light `#B68CFF`, intensity 1.4, range 2.6, no shadows |

- `T_CloudPuff.png`: 512 × 512 atlas of four 256 × 256 puffs, generated in `VfxTextureBuilder`: white RGB, alpha = softcircle(r)^1.5 × (0.55 + 0.45 × fbm(uv × 3 + seed)), four seeds.
- Motion: the `Body` shape position trails the velocity by −v × 0.04 (clamped to 0.2 m); `Visual_Gas` scale stretches 12 % along the velocity at 4.6 m/s; rising with Space adds 15 % Y scale and doubles `Wisps` emission (a tail below). Idle breath: scale ± 4 % at 0.5 Hz.
- Budget: ≤ 90 particles alive, ≤ 0.2 megapixels of blended overdraw at 1080p, one unshadowed light. No depth-texture soft particles.
- Read at gameplay distance: one soft violet mass 108–130 px across with a brighter centre, no discernible discs or quads, two eye glints in the upper front third, a faint violet pool of light on the floor under it.

---

## 3. The six morphs

Rules for all of them:

- Gameplay (collider, mass, tuning, events) switches at t = 0 exactly as today. Only visuals overlap.
- Every morph lasts **300 ms**. Both forms are on screen in between. The eyes never disappear.
- Sound at t = 0 always (responsiveness), a second sound on the "arrival" beat.
- Camera uses only `FollowCamera.KickFov`: +1.5° to Liquid, +2.5° to Gas, −2.0° to Solid (on the set beat), duration 0.25 s.
- On a forced (hazard) shift the edge, tint and burst colour become the hazard colour (2.1), and `StateTransitionFx` adds its vignette pulse as today.
- Interpolation between keys is linear unless marked: `eo` ease-out quadratic, `ei` ease-in quadratic, `ss` smoothstep. Before a channel's first key it holds the rest value of the form it leaves; after the last key it holds that key.
- Robot shader channels: `dissolve` 0 = whole, 1 = gone; `axis` −1 = dissolves from the top down (and so re-forms from the feet up), +1 = from the feet up, 0 = noise only; `sag` = melts into a low mound; `puff` = inflates along normals.

### 3.1 Solid → Liquid, "Melt"

| ms | Robot | Blob | Eyes | Particles / sound / camera |
|---|---|---|---|---|
| 0 | clip `Morph_Melt` starts (0.04 s crossfade); scale (1, 1, 1) | hidden | on the visor, open 1 | `shift_liquid`; FOV +1.5° |
| 50 | scale (1.14, 0.84, 1.14) (squash anticipation); tint cyan 0.4 | hidden | squeezed, open 0.25 | |
| 60 | sag starts (`ei`); dissolve starts, axis −1, edge `#25C8F2` × 4, width 0.10 | appears: scale (0.45, 0.20, 0.45), alpha 0 | leave the visor, start falling (`ei`, like gravity) | 10 cyan droplets flung outward from chest height, 2–3 m/s, 0.35 s |
| 120 | scale (1.20, 0.70, 1.20) | growing | open 0.4 | |
| 140 | | alpha 0.8 | | |
| 200 | | **splat**: scale (1.28, 0.62, 1.28), alpha 1 | | `morph_splat`; cyan ring 0.4 → 1.8 m in 0.25 s; 14 droplets radial along the floor |
| 220 | sag 1; scale (1.30, 0.50, 1.30) | | land on the blob; size reaches 1.25 | |
| 230 | | | pop wide, open 1.3 | |
| 240 | dissolve 1 (gone); tint 1 | | | |
| 250 | | rebound: scale (0.92, 1.12, 0.92) | | |
| 300 | root off | scale (1, 1, 1); `LiquidVisual`'s spring takes over with Y velocity −1.5 (one more jiggle) | open 1.0 | |

### 3.2 Solid → Gas, "Sublimate"

| ms | Robot | Cloud | Eyes | Particles / sound / camera |
|---|---|---|---|---|
| 0 | clip `Morph_Puff`; scale 1 | hidden | visor, open 1 | `shift_gas`; FOV +2.5° |
| 40 | | starts: density 0, radius 0.45, lift +0.55 m (chest height), core 2.0 | open 1.3 (surprised) | |
| 50 | scale (0.90, 1.12, 0.90) (inhale); puff starts (`eo`); dissolve starts, axis +1, edge `#E9DCFF` × 4, width 0.12 | | | |
| 60 / 120 / 180 | tint violet 0.5 at 60 | | | steam: 8 soft violet particles each time at heights 0.3 / 0.8 / 1.3 m, rising 1.5–3 m/s, 0.4–0.6 s, size 0.25–0.40 |
| 180 | only the head is left (feet-up dissolve) | | start drifting from the head to the cloud (`ss`) | |
| 220 | | density 1 (`eo`), radius 1.18 (overshoot) | | |
| 230 | puff 1; scale (1.15, 1.20, 1.15) | | | |
| 240 | dissolve 1; tint 1 | | open 1.3 | |
| 262 | | | blink (open 0.1) | |
| 300 | root off | radius 1.0, lift 0, core 1.0 | in the cloud, open 1.0, size 1.25 | |

### 3.3 Liquid → Solid, "Rise and set"

| ms | Blob | Robot | Eyes | Particles / sound / camera |
|---|---|---|---|---|
| 0 | scale 1 | hidden (root on, dissolve 1) | on the blob | `morph_rise` |
| 70 | **column**: scale (0.62, 1.90, 0.62) (`eo`) | clip `Morph_Rise` starts from its crouch; dissolve 1 → …, axis −1 (re-forms feet first), edge `#FF9B2F` × 4, width 0.08; sag 0.35; scale (0.85, 1.15, 0.85); tint cyan 0.8 | ride the top of the column upward (the Liquid anchor rises with it) | |
| 150 | scale (0.55, 2.60, 0.55), alpha 1 | half formed | | |
| 200 | draining | sag 0 | reach the visor (`eo`), open 0.7 | |
| 215 | | | **set**: open 1.35 | `shift_solid`; FOV −2.0°; 12 orange sparks from the chest; orange ring 0.4 → 1.6 m |
| 220 | | dissolve 0; tint 0.15 | | |
| 240 | | scale (1.07, 0.94, 1.07) (settle squash) | | |
| 260 | alpha 0, scale (0.40, 0.30, 0.40); root off | | | |
| 300 | | scale 1; tint 0; → `Locomotion` | open 1.0, size 1.0 | |

### 3.4 Liquid → Gas, "Boil off"

| ms | Blob | Cloud | Eyes | Particles / sound / camera |
|---|---|---|---|---|
| 0 | boil starts | hidden | on the blob | `shift_gas`; FOV +2.5° |
| 20 / 60 | | | open 1.3 by 50 | 4 bubbles each time (white-cyan, 0.10–0.18 m, rise 0.3 m, pop); `hiss` at 40 (volume 0.35) |
| 80 | boil 1; scale (1.18, 0.78, 1.18) (spreads flat); evaporation starts (dissolves from the rim inward); tint toward violet | starts: density 0, radius 0.40, lift −0.28 m (at the puddle), core 1.8 | | |
| 100 | | | lift off the blob (`eo`) | |
| 100 / 150 / 200 | | | | steam: 6 particles each, colour cyan → violet over life, rising 1.5–2.5 m/s |
| 240 | evap 1, alpha 0, scale (0.55, 0.35, 0.55) | radius 1.12 | | |
| 260 | root off | density 1 (`eo`) | arrive in the cloud | |
| 300 | | radius 1.0, lift 0, core 1.0 | open 1.0 | |

### 3.5 Gas → Solid, "Condense and set"

| ms | Cloud | Robot | Eyes | Particles / sound / camera |
|---|---|---|---|---|
| 0 | starts imploding: radius 1 → 0.38 at 120 (`ei`), swirl 1 → 3.5, core 1 → 3.0, density → 1.35 at 100, lift → +0.45 at 120 (gathers at chest height) | hidden (root on, dissolve 1) | in the cloud | `morph_condense` |
| 60 | | | start toward the visor (`ss`) | |
| 90 | | clip `Morph_Condense` starts from its tuck; dissolve 1 → …, axis 0 (crystallises in patches), edge `#EDE6FF` × 5, width 0.10; puff 0.7 → 0 (`eo`); scale 1.12; tint violet 0.9 | | |
| 120 | tight bright knot | | open 1.2 | |
| 200 | radius 0.25 | | at the visor | |
| 215 | | scale (0.93, 1.06, 0.93) | **set**: open 0.55 (impact squint) | `shift_solid`; FOV −2.0°; 12 orange sparks; orange ring; 8 dust particles if grounded |
| 220 | density 0, core 0; root off | | | |
| 230 | | dissolve 0; puff 0; tint 0.2 | | |
| 240 | | scale (1.06, 0.95, 1.06) | | |
| 260 | | | open 1.1 | |
| 300 | | scale 1; tint 0; → `Locomotion`, or `Fall` if airborne | open 1.0, size 1.0 | |

### 3.6 Gas → Liquid, "Rain down"

| ms | Cloud | Blob | Eyes | Particles / sound / camera |
|---|---|---|---|---|
| 0 | condensing: radius 1 → 0.5 at 110, density → 1.2, tint toward cyan (0.8 at 110), lift → −0.10 | hidden | in the cloud | `shift_liquid`; FOV +1.5° |
| 90 / 140 / 190 | | | open 1.25 by 100 | rain: 5 stretched cyan droplets each time, falling 6 m/s from the cloud |
| 110 | core 1.5 → 0 | appears as a hanging drop: scale (0.45, 1.30, 0.45), lift +0.40 m, alpha 0 → 1 at 150 | hop from the cloud into the drop by 150 | |
| 220 | | scale (0.60, 1.50, 0.60), falling (`ei`) | falling with it | |
| 230 | density 0, radius 0.3; root off | lift 0 | | |
| 235 | | **splat**: scale (1.25, 0.60, 1.25) | open 0.5 | `morph_splat`; cyan ring 0.4 → 1.8 m; 12 droplets along the floor |
| 260 | | | open 1.25 | |
| 270 | | scale (0.93, 1.10, 0.93) | | |
| 300 | | scale 1; spring takes over | open 1.0 | |

### 3.7 Interruption (a new switch during a morph)

The rule that makes this pop-free: **the visuals have no state of their own.** Every frame `PlayerMorph` computes one `MorphFrame` (four plain structs of floats, vectors and colours, section 5.2) and each visual applies it. Nothing in a visual runs a coroutine or tween.

When a switch arrives while a morph is running (or within the same frame as another switch):

1. `snapshot = AppliedFrame` (what is on screen now).
2. `id` = the track from the **new previous gameplay state** to the new target (the state machine's `prev`, which is the old morph's target).
3. Start time `u0`: sample `MorphTracks.Evaluate(id, u)` at u = 0, 1/32, …, 0.6 and take the u that minimises |presence of the target form − the snapshot's presence of that form| + |presence of the leaving form − the snapshot's|. If the snapshot's target presence is below 0.02, `u0 = 0`. A reversal (S → L interrupted back to S at 150 ms) therefore starts the L → S track part-way: the half-melted robot rises again from where it was instead of restarting.
4. For the next **60 ms**, `applied = MorphFrame.Lerp(snapshot, Evaluate(id, u), smoothstep(τ / 0.06))`, afterwards `applied = Evaluate(id, u)`. Every field is continuous, so nothing pops: a third form that was still visible (A in A → B → C) is simply lerped to its rest "absent" pose within those 60 ms, the eyes glide from wherever they were, and colours cross-fade.
5. The robot's Animator is retargeted with `CrossFadeInFixedTime(newClipState, 0.06f, 0, startNormalized)`, where `startNormalized` maps u0 into the clip, so the skeleton blends too.
6. Events of the abandoned track that have not fired are dropped. Events of the new track before `u0` are skipped, except those marked `always` (the t = 0 sound and FOV kick).
7. A root GameObject is active when its form's presence > 0.001 or it is the current target.

### 3.8 Death and respawn

- **Death** (`PlayerRespawn.Died`), 250 ms, track `Death`, applied to whichever form is present: robot dissolve 0 → 1 over 0–220 with axis 0, edge `#FFFFFF` × 5, puff 0 → 0.5; blob evap 0 → 1, scale → (1.4, 0.3, 1.4); cloud radius 1 → 1.8, density → 0. Eyes: open 1.3 at 40, glow flickers 1 → 0.2 → 1 → 0.2 at 60 / 100 / 140 / 180, open 0 and glow 0 at 220. The existing 40-particle burst and `death` sound stay.
- While `PlayerRespawn.IsDying`, state changes do not start morphs; `PlayerMorph` snaps its target and keeps everything hidden.
- **Reform** (`PlayerRespawn.Respawned`), 350 ms, track `Reform`: **the eyes come back first** (glow 0 → 1, open 0 → 1.2 over 0–90 at the Solid anchor), then the body forms around them: dissolve 1 → 0 over 70–300 with axis −1 (feet first), edge and tint `#9FE8FF` (0.6 → 0), scale (0.90, 1.10, 0.90) → (1.05, 0.96, 1.05) at 300 → 1 at 350, clip `Morph_Rise` from normalised time 0.3. Sound `morph_rise` at 0. The existing reversed ring stays.
- If a respawn ever lands in Liquid or Gas, `Reform` uses that form's presence 0 → 1 over 70–300 with the same eye beat.

---

## 4. Push, pickup, carry, idle

### 4.1 Push

New component `Stateless.Player.PushAssist` on `Visual_Solid` senses the crate before contact; `SolidVisualController` turns that into pose, IK and cadence. The base-layer `Push` state is deleted.

**Sensing (every `Update`, only in Solid, grounded, not carrying):**

- `dir` = `PlayerMotor.MoveInput` as a world XZ direction (new public getter). No input → no target.
- `Physics.SphereCast` from feet + 0.9 m up, radius 0.30, along `dir`, 2.8 m, all layers, triggers ignored, skip own root. The hit must have a `PushableCrate` in its parents.
- `n` = hit normal snapped to the nearest cardinal axis (same rule as `PushableCrate.SnapToCardinal`). Require dot(`dir`, −`n`) ≥ 0.8.
- `gap` = hit distance − 0.05 (distance from the capsule surface to the face). `closing` = max(0, dot(velocity, −`n`)). `ttc` = `gap` / max(`closing`, 0.5).
- `braceTarget` = 1 if `gap` < 0.9 m or `ttc` < 0.30 s, else 0. At full run speed (9 m/s) the arms start 2.7 m out, at walking speed 0.9 m out.
- `pressing` = `gap` < 0.06 and the dot test passes, or `PlayerMotor.IsPushing`.
- After the target is lost, hold the last values for 0.08 s (no flicker), then release.

**Blend timing:**

| Value | Rises | Falls | Drives |
|---|---|---|---|
| `Brace` (0–1) | 0.12 s linear | 0.10 s linear | weight of Animator layer `Arms`; spine lean 6°; visual yaw squares to −`n` once above 0.5 (rate 14 instead of 10) |
| `Effort` (0–1), target = `pressing` | SmoothDamp 0.08 s | SmoothDamp 0.08 s | Animator float `PushEffort` (blend from brace pose to drive pose); extra spine lean 14° (total 20°, half on Spine and half on Chest) |
| `Reach` = `Brace` × smoothstep(0.60 → 0.25 m, `gap`) | rate 12/s | rate 12/s | hand IK position and rotation weight |

**Hand IK targets** (in `OnAnimatorIK`, base layer):

- `p` = `hit.collider.ClosestPoint(feet + 1.0 m up)`, then moved onto the face plane.
- `r` = cross(up, −`n`) (the player's right when facing the crate).
- Left hand = `p` − `r` × 0.19 + `n` × 0.02, right hand = `p` + `r` × 0.19 + `n` × 0.02, both at y = feet + 1.00 (clamped to at least 0.15 m below the crate's top and inside its side edges by 0.12 m).
- Rotation: palms flat on the face, fingers up: `Quaternion.LookRotation(Vector3.up, n)` times a per-hand serialized offset (`handRotOffsetL/R`, tuned in C02 and again after the re-rig in C10).
- Elbow hints: chest ∓ `r` × 0.35 − up × 0.15, hint weight 0.6 × `Reach`.
- Spine lean is applied in the same callback with `Animator.SetBoneLocalRotation` so the IK solve that follows keeps the hands on the face: `world = AngleAxis(deg, transform.right) * bone.rotation; local = Inverse(bone.parent.rotation) * world`.

**Cadence sync:** legs stay on the base-layer `Locomotion` blend tree, so they are never frozen by an arm pose. While `Effort` > 0.5: `Speed` parameter target = 2.0 (pure Walk clip) if the crate's speed along the push axis `v` > 0.15 m/s, else 0 (feet planted, straining); Animator float `LocoRate` = clamp(`v` / 2.0, 0.35, 1.6), which is the `Locomotion` state's speed multiplier. The Walk clip is already calibrated not to slide at 2.0 m/s, so step rate = walk cadence × `v` / 2.0. Otherwise `LocoRate` = 1.

**Release:** input released, turned away, Gas/Liquid, airborne or carrying → `braceTarget` 0 → arms drop in 0.10 s, IK out at 12/s, yaw returns to velocity-following.

**Arm clips** (carved from `Push01` by importer ranges, no new authoring): `Push01_Brace` = frames 22–24 (arms raised, upright), `Push01_Drive` = frames 51–151, loop time and loop pose on.

### 4.2 Pickup (P7)

- Clip `PickUp01` = frames 26–72 (1.53 s), no loop. State speed 2.0 → 0.77 s. Any State → `PickUp` 0.08 s; `PickUp` → `Locomotion` at exit time 0.90 with 0.10 s. Total ≤ 0.9 s.
- The full-body state plays only if horizontal speed < 1.5 m/s at the press. When moving faster, only the IK reach below plays (no foot slide).
- The object no longer teleports: `PlayerCarry` keeps it at its pickup position for 0.22 s, then eases (smoothstep) to the hold pose by 0.50 s. `IsHolding` is still true immediately; this is visual only.
- Right-hand IK goes to the object from 0.10 s (weight 0 → 1 by 0.22 s), left hand joins from 0.22 s. Both stay on it while carrying.

### 4.3 Carry

- Animator layer `Carry` (arms mask, override), weight eased at 10/s to 1 while `Carrying`. Interim clip: `Push01_Brace`. Final clip: `Robot@Carry_Hold` (C11): elbows at about 85°, hands 0.28 m apart at chest height.
- Hold position unchanged (0.45 m forward, 1.0 m up), but followed with an exponential lag of rate 18 so the object swings slightly behind turns.
- Hand IK = object position ± right × 0.14 (existing) with rotation palms inward.
- On Solid → Liquid while carrying, the object eases to the Liquid hold height over the 300 ms morph instead of snapping.

### 4.4 Idle (P9)

- The real fix is the re-rig (C03, C10): two legs on the ground, round torso.
- `SolidVisualController` adds `armSpreadDeg` (default 12): both upper arms rotate that much away from the body in `OnAnimatorIK`, so the Kevin Iglesias arm poses clear the egg torso. Tuned in C10.
- Idle life (C19): after 6–10 s without input play `Robot@Idle_Fidget` (C18) once, with eye glances (2.3).

---

## 5. Architecture and contracts

### 5.1 Ownership of the visuals

- `PlayerStateMachine` gets `public bool ExternalVisualControl { get; set; }`. When true, `ApplySwitch` skips both `SetVisual` calls. `ApplyStateImmediate` (Awake) is unchanged. JunctionRoom, which has no `PlayerMorph`, behaves as before.
- `PlayerMorph` (new, on the Player root, `[DefaultExecutionOrder(90)]`) sets `ExternalVisualControl = true` in `Awake`, subscribes to `StateChangedDetailed`, `PlayerRespawn.Died` and `Respawned` in `OnEnable`, and from then on is the only code that activates or deactivates `Visual_Solid`, `Visual_Liquid`, `Visual_Gas`.
- `StateTransitionFx` keeps: ring, FOV kick for forced shifts only, vignette, refuse shake, landing squash and dust, death burst and sound. When a `PlayerMorph` is on the same object it skips: `Pop`, the shift burst, the shift sound, the FOV kick on normal shifts, and every `SetActive` on visuals in `OnDied` / `OnRespawned`. New `public static Color ShiftColor(MatterState next, bool forced)` holds the hazard-colour rule for both classes.

### 5.2 Data (`Assets/Scripts/FX/Morph/MorphTypes.cs`)

```csharp
namespace Stateless.FX
{
    public enum MorphId { None = -1, SolidToLiquid, SolidToGas, LiquidToSolid, LiquidToGas, GasToSolid, GasToLiquid, Death, Reform }

    public struct RobotPose { public float presence, dissolve, axis, sag, puff, tintAmount, edgeWidth; public Vector3 scale; public Color tint, edge; }
    public struct BlobPose  { public float presence, alpha, lift, boil, evap, tintAmount; public Vector3 scale; public Color tint; }
    public struct CloudPose { public float presence, density, radius, lift, swirl, core, tintAmount; public Color tint; }
    public struct EyesPose  { public Vector3 w; public float open, size, glow; }   // w = anchor weights (Solid, Liquid, Gas), sum 1
    public struct MorphFrame
    {
        public RobotPose robot; public BlobPose blob; public CloudPose cloud; public EyesPose eyes;
        public static MorphFrame Lerp(in MorphFrame a, in MorphFrame b, float t);   // every field, colours included
        public float PresenceOf(MatterState s);
    }
    public enum MorphEventKind { Sfx, FovKick, Ring, Burst, Clip }
    public struct MorphEvent { public float timeMs; public MorphEventKind kind; public string id; public float a, b; public int count; public bool always; }
}
```

Rest values: a present robot is `dissolve 0, sag 0, puff 0, scale 1, tintAmount 0, presence 1`; an absent one `dissolve 1, presence 0`. A present blob is `scale 1, alpha 1, lift 0, boil 0, evap 0`; absent `alpha 0, presence 0, scale 0.3`. A present cloud is `density 1, radius 1, lift 0, swirl 1, core 1`; absent `density 0, presence 0, radius 0.3`. Eyes rest: `w` = the unit vector of the state, `open 1`, `glow 1`, `size` 1 (Solid) or 1.25. `presence` always equals 1 − dissolve (robot), alpha (blob), min(density, 1) (cloud).

### 5.3 Tracks (`Assets/Scripts/FX/Morph/MorphTracks.cs`)

```csharp
public static class MorphTracks
{
    public const float DurationMs = 300f;                       // Death 250, Reform 350: use Duration(id)
    public static float Duration(MorphId id);                   // seconds
    public static MorphId IdFor(MatterState from, MatterState to);
    public static MorphFrame Rest(MatterState s);
    public static MorphFrame Evaluate(MorphId id, float u, Color accent);   // pure function, u in 0..1
    public static IReadOnlyList<MorphEvent> Events(MorphId id);
    public static float FindStart(MorphId id, in MorphFrame snapshot, MatterState from, MatterState to);  // 3.7 step 3
}
```

The key tables are sections 3.1–3.6 and 3.8, transcribed as static arrays. No ScriptableObjects, no AnimationCurve assets: the numbers live in code so agents can diff them.

### 5.4 Orchestrator (`Assets/Scripts/FX/Morph/PlayerMorph.cs`)

```csharp
[DefaultExecutionOrder(90)]
public class PlayerMorph : MonoBehaviour
{
    public bool IsMorphing { get; }
    public MorphId Current { get; }
    public float Progress { get; }                 // 0..1 of the running track
    public MorphFrame AppliedFrame { get; }        // what the visuals received this frame
    public float TimeScale { get; set; } = 1f;     // strips and debugging only
    public event System.Action<MorphId> MorphStarted, MorphFinished;
    public void SnapTo(MatterState s);             // no morph: rest frame, roots set
    public void PlayDeath();
    public void PlayReform();
}
```

- Serialized references (set by `PlayerBuilder`): `RobotFormVisual robot`, `LiquidVisual liquid`, `GasCloudVisual gas`, `PlayerEyes eyes`, `ParticleSystem burst` (the existing FX system), `MorphParticles particles`.
- `Update`: advance time by `Time.deltaTime * TimeScale`, evaluate, apply the snapshot blend (3.7), fire events, set root activity, call `robot.Apply`, `liquid.ApplyMorph`, `gas.Apply`, `eyes.Apply`. On completion apply `Rest(target)` and raise `MorphFinished`.
- Each form visual tolerates being missing (null reference → skipped), so tickets can land one at a time.

### 5.5 Form visuals

| Class | File | Contract |
|---|---|---|
| `RobotFormVisual` (on `Visual_Solid`) | `Assets/Scripts/FX/Morph/RobotFormVisual.cs` | `void Apply(in RobotPose p)`: writes the shader properties of 5.6 through one `MaterialPropertyBlock` on every renderer under the robot, plus `_MorphOrigin` = player feet (world). `void PlayClip(MorphId id, float startNormalized, float fade)`: `CrossFadeInFixedTime` to the state in 5.7 if it exists (`Animator.HasState`), else nothing. `EyeAnchor GetEyeAnchor()`. |
| `LiquidVisual` (existing, on `Visual_Liquid`) | `Assets/Scripts/FX/LiquidVisual.cs` | New `void ApplyMorph(in BlobPose p)`: final blob scale = spring scale × `p.scale`, local y += `p.lift`, shader `_Alpha`, `_Boil`, `_Evap`, `_Tint`, `_TintAmount`. New `void KickSpring(Vector3 velocity)`. `EyeAnchor GetEyeAnchor()`. |
| `GasCloudVisual` (new, on `Visual_Gas`) | `Assets/Scripts/FX/GasCloudVisual.cs` | `void Apply(in CloudPose p)`: emission rates × density, start alpha × min(density, 1.35), `transform.localScale` × radius (on a child pivot `Cloud`), pivot y += lift, orbital speed × swirl, core quad and light intensity × core, start colour lerped to tint. `EyeAnchor GetEyeAnchor()`. |
| `PlayerEyes` (new, on child `Eyes`) | `Assets/Scripts/FX/PlayerEyes.cs` | `void Apply(in EyesPose p)` stores the pose; `LateUpdate` (`[DefaultExecutionOrder(200)]`) blends the three anchors by `p.w`, runs blink, look and expression, writes transforms and shader properties. `void SetAnchors(Func<EyeAnchor> solid, liquid, gas)`. `void Express(EyeExpression e)` (Squint, Wide, GlanceLeft, GlanceRight, Blink). |
| `MorphParticles` (new, on child `FX/Morph`) | `Assets/Scripts/FX/Morph/MorphParticles.cs` | `void Emit(string id, int count, Color c)` for `Droplets`, `SplatDrops`, `Steam`, `Bubbles`, `Sparks`, `Rain`, `Dust`. One pooled world-space ParticleSystem per id, built by `PlayerBuilder`. |

```csharp
public struct EyeAnchor { public Vector3 position; public Quaternion rotation; public float spacing, size, rimAlpha; public Color color; }
```

An anchor must return sensible values while its root is inactive (transforms are still readable).

### 5.6 Shaders (`Assets/Shaders/`, hand-written HLSL, URP 17)

General rule: copy the pass list, `#pragma multi_compile` lines and includes from the installed package (`Library/PackageCache/com.unity.render-pipelines.universal@*/Shaders/Lit.shader` and `Unlit.shader`) instead of typing them from memory; the Forward+ keyword in particular differs between URP versions. One `CBUFFER_START(UnityPerMaterial)` shared by all passes. Noise is procedural (hash-based 3D value noise), no noise textures.

**`Stateless/RobotMorph`** — `RobotMorph.shader`, opaque with alpha-clip, passes `ForwardLit`, `ShadowCaster`, `DepthOnly`, `DepthNormals` (all four apply the same displacement and clip, so the shadow and SSAO melt too). Lighting: `UniversalFragmentPBR`.

| Property | Type / default | Meaning |
|---|---|---|
| `_BaseMap`, `_BaseColor` | 2D, white | albedo |
| `_Smoothness`, `_Metallic` | 0.6, 0 | |
| `_EmissionColor` | white × 0.15 | P11: the robot is the brightest non-emissive thing |
| `_Dissolve` | 0–1, 0 | |
| `_DissolveAxis` | −1…1, 0 | −1 top first, +1 feet first, 0 noise |
| `_EdgeColor` (HDR), `_EdgeWidth` | cyan × 4, 0.10 | glow at the dissolve front |
| `_NoiseScale` | 9 | noise cells per metre |
| `_Sag`, `_Puff` | 0–1 | melt, inflate |
| `_MorphOrigin` | Vector (world feet) | |
| `_MorphHeight` | 1.65 | |
| `_MorphScale` | Vector (1, 1, 1) | squash and stretch about `_MorphOrigin` |
| `_Tint`, `_TintAmount` | colour, 0–1 | lerps albedo toward the tint, adds tint × 0.6 × amount as emission |

```hlsl
// vertex, in world space, after skinning
float3 rel = posWS - _MorphOrigin.xyz;
float h = saturate(rel.y / _MorphHeight);                     // 0 feet, 1 head (before displacement)
rel.y  *= 1.0 - 0.88 * _Sag * smoothstep(0.0, 1.0, h + 0.15);
rel.xz *= 1.0 + 1.7 * _Sag * (1.0 - h) + 0.5 * _Sag;
rel    += normalWS * (_Puff * 0.12) + (noise3(posWS * 4.0 + _Time.y) - 0.5) * (_Puff * 0.10);
rel    *= _MorphScale.xyz;
posWS   = _MorphOrigin.xyz + rel;

// fragment
float n = noise3(posOS * _NoiseScale);                        // object space: the pattern sticks to the body
float g = _DissolveAxis >= 0.0 ? h : 1.0 - h;
float k = lerp(n, g, abs(_DissolveAxis) * 0.8);
float d = k - (_Dissolve * 1.2 - 0.1);
clip(d);
emission += _EdgeColor.rgb * (1.0 - smoothstep(0.0, _EdgeWidth, d)) * step(0.001, _Dissolve);
```

**`Stateless/LiquidBlob`** — `LiquidBlob.shader`, transparent (`Blend SrcAlpha OneMinusSrcAlpha`, `ZWrite Off`), one forward pass, custom lighting (main-light specular + fresnel), no shadow pass.

| Property | Default | Meaning |
|---|---|---|
| `_BaseColor`, `_DeepColor`, `_RimColor` | `#25C8F2`, `#0E6F8F`, `#9FE8FF` | |
| `_Alpha` | 0.82 | multiplied by the pose alpha |
| `_Wobble` | 0.025 | idle vertex wobble, metres |
| `_Boil` | 0 | adds up to 0.06 m of fast noise displacement |
| `_Evap` | 0 | clip by noise + distance from the centre (the rim goes first) |
| `_Tint`, `_TintAmount` | violet, 0 | |

**`Stateless/PlayerEyes`** — `PlayerEyes.shader`, unlit, transparent, `ZWrite Off`, `ZTest LEqual`, `Cull Off`, queue Transparent+20.

| Property | Default | Meaning |
|---|---|---|
| `_EyeColor` (HDR) | `#39E6FF` × 3 | |
| `_RimColor`, `_RimAlpha` | `#0B1020`, 0 | dark backing |
| `_Open` | 1 | vertical openness, 0–1.4 |
| `_Glow` | 1 | multiplies colour and alpha (0 = invisible) |
| `_Offset` | Vector (0, 0) | shape shift inside the quad (look) |

```hlsl
float2 p = (uv * 2.0 - 1.0) - _Offset.xy;
float2 b = float2(0.62, 0.78 * saturate(_Open / 1.4) * 1.4);
float  r = 0.45 * min(b.x, b.y);
float  d = length(max(abs(p) - b + r, 0.0)) - r;              // < 0 inside
float core = smoothstep(0.04, -0.04, d);
float rim  = smoothstep(0.22, 0.14, d) * _RimAlpha;
float halo = exp(-max(d, 0.0) * 6.0) * 0.35;
float3 col = lerp(_RimColor.rgb, _EyeColor.rgb, saturate(core + halo * (1.0 - _RimAlpha)));
float  a   = saturate(max(core + halo, rim)) * _Glow;
```

The gas cloud uses no custom shader: `M_GasCloud` and `M_GasCore` are `Universal Render Pipeline/Particles/Unlit` (alpha-blended and additive).

### 5.7 Animator (`PlayerBuilder.BuildController`, output `Assets/Animators/PlayerRobot_Wing.controller`)

Parameters: existing eight, plus `PushEffort` (float), `LocoRate` (float, default 1). `Pushing` stays (set as today, unused by transitions).

| Layer | Mask | Blend | Content |
|---|---|---|---|
| 0 `Base` (IK pass on) | – | – | `Locomotion` (speed multiplier parameter `LocoRate`), `JumpBegin`, `Fall`, `Land`, `PickUp` as today **minus `Push`**; plus morph states below |
| 1 `Arms` | `Assets/Animators/Mask_Arms.mask` (humanoid: LeftArm, RightArm, LeftFingers, RightFingers) | Override, default weight 0 | one state `PushArms`: 1D blend tree on `PushEffort`, 0 → `Push01_Brace`, 1 → `Push01_Drive` |
| 2 `Carry` | same mask | Override, default weight 0 | one state `CarryHold`: `Push01_Brace` until C12, then `Carry_Hold` |

Layer weights are set from `SolidVisualController` with `SetLayerWeight` (indices looked up by name).

Morph states on the base layer (added by C12; a missing clip means the state is not created and `PlayClip` does nothing):

| State | Clip | Speed | Transitions out |
|---|---|---|---|
| `Morph_Melt` | `Morph_Melt` | 1 | none (the robot is gone at the end) |
| `Morph_Puff` | `Morph_Puff` | 1 | none |
| `Morph_Rise` | `Morph_Rise` | 1 | → `Locomotion` at exit time 1.0, 0.08 s; → `Fall` if not `Grounded`, 0.08 s |
| `Morph_Condense` | `Morph_Condense` | 1 | same as `Morph_Rise` |
| `Idle_Fidget` | `Idle_Fidget` | 1 | → `Locomotion` at exit time 0.95, 0.15 s, or immediately if `Speed` > 0.3 |
| `Refuse` | `Refuse` | 1 | → `Locomotion` at exit time 0.9, 0.08 s |

Morph states are entered only from script (`CrossFadeInFixedTime`), never by parameter transitions, so interruption is always a script decision.

### 5.8 Blender-authored assets

| File | Made by | Content |
|---|---|---|
| `Tools/BlenderKit/robot_rig.blend` | C03 | re-rigged robot, source of truth for all clips |
| `Assets/Art/Models/Robot/Robot_Rigged.fbx` | C03 | mesh `char1` + armature `Armature`, 1.65 m tall, T-pose, metres |
| `Assets/Art/Models/Robot/Textures/texture_0_noeyes.png` | C06 | robot texture with the baked eyes painted out |
| `Assets/Animations/Robot/Robot@Morph_Melt.fbx`, `Robot@Morph_Puff.fbx`, `Robot@Morph_Rise.fbx`, `Robot@Morph_Condense.fbx`, `Robot@Carry_Hold.fbx` | C11 | armature-only FBX, one action each, 30 fps |
| `Assets/Animations/Robot/Robot@Idle_Fidget.fbx`, `Robot@Refuse.fbx` | C18 | same |

Skeleton of `Robot_Rigged.fbx` (bone names are the contract; positions in section 8, C03): `Hips` → `Spine` → `Chest` → `Neck` → `Head` → (`EyeL`, `EyeR`); `Chest` → `LeftShoulder` → `LeftArm` → `LeftForeArm` → `LeftHand`; `Hips` → `LeftUpLeg` → `LeftLeg` → `LeftFoot` → `LeftToeBase`; right side mirrored with `Right…`.

Unity import of the clip FBX files (done by `PlayerBuilder.ConfigureRobotClips`): Humanoid, avatar **copied from `Robot_Rigged.fbx`**, clip renamed to the part after `@`, loop off, root rotation baked (original), root Y baked (original), root XZ baked.

Lane B may write only under `Tools/BlenderKit/`, `Assets/Art/Models/Robot/` and `Assets/Animations/Robot/` (FBX and PNG only, never scripts).

---

## 6. Blender procedures (Lane B)

Blender 5.2 through MCP. Scripts are files under `Tools/BlenderKit/`, run with `exec(open(path).read())`. Scene: 30 fps, metres. In Blender the robot faces **−Y**, its left side is **+X**, up is +Z.

### 6.1 Re-rig (`Tools/BlenderKit/build_robot_rig.py`, ticket C03)

1. New empty scene. `bpy.ops.import_scene.fbx(filepath=".../Assets/Art/Models/Robot/Robot_Base.fbx")`. You get `Armature` (scale 0.01) and its child mesh `char1`.
2. Select `char1`, clear parent keeping the transform, apply location, rotation and scale. Remove its Armature modifier and all vertex groups. Delete the old armature. Check: bounds x ±0.49, y ±0.151, z 0…1.0.
3. Scale `char1` by 1.65 about the world origin and apply. It is now 1.65 m tall with its soles at z = 0. Rename its material to `M_Robot`.
4. Create armature object `Armature` at the origin (rotation 0, scale 1) with these bones (metres; right side = mirror X, named `Right…`; all bone rolls 0; "connected" only where a head equals its parent's tail):

| Bone | Head | Tail | Parent | Deform |
|---|---|---|---|---|
| `Hips` | (0, 0, 0.693) | (0, 0, 0.825) | – | yes |
| `Spine` | (0, 0, 0.825) | (0, 0, 0.957) | Hips | yes |
| `Chest` | (0, 0, 0.957) | (0, 0, 1.213) | Spine | yes |
| `Neck` | (0, 0, 1.213) | (0, 0, 1.279) | Chest | yes |
| `Head` | (0, 0, 1.279) | (0, 0, 1.650) | Neck | yes |
| `EyeL` | (0.091, −0.195, 1.444) | (0.091, −0.277, 1.444) | Head | **no** |
| `EyeR` | (−0.091, −0.195, 1.444) | (−0.091, −0.277, 1.444) | Head | **no** |
| `LeftShoulder` | (0.050, 0, 1.094) | (0.223, 0, 1.094) | Chest | yes |
| `LeftArm` | (0.223, 0, 1.094) | (0.421, 0, 1.094) | LeftShoulder | yes |
| `LeftForeArm` | (0.421, 0, 1.094) | (0.619, 0, 1.094) | LeftArm | yes |
| `LeftHand` | (0.619, 0, 1.094) | (0.743, 0, 1.094) | LeftForeArm | yes |
| `LeftUpLeg` | (0.140, 0, 0.619) | (0.140, −0.013, 0.355) | Hips | yes |
| `LeftLeg` | (0.140, −0.013, 0.355) | (0.140, 0, 0.099) | LeftUpLeg | yes |
| `LeftFoot` | (0.140, 0, 0.099) | (0.140, −0.099, 0.020) | LeftLeg | yes |
| `LeftToeBase` | (0.140, −0.099, 0.020) | (0.140, −0.165, 0.020) | LeftFoot | yes |

   That is 23 bones. The positions come from measuring the mesh (arm centreline z 1.094, wrist disc x 0.59–0.68, leg centres x ±0.14, neck z 1.21–1.28, eye patches centred at x ±0.091, z 1.444 on the visor surface y −0.195). Before weighting, the script must re-measure and move a joint if it is off by more than 0.03 m: arm centreline = mean z and y of vertices with |x| in 0.50–0.90; leg centre = mean x of vertices with z < 0.50 on each side. The slight forward knee (y −0.013) is deliberate: it tells Unity and IK which way the knee bends.
5. Weights. Parent `char1` to `Armature` with automatic weights (`bpy.ops.object.parent_set(type='ARMATURE_AUTO')`). If the operator reports a bone-heat failure or any vertex has no group, compute weights instead as w ∝ 1 / d⁴ to each deform bone's segment. Then post-process every vertex so it belongs to **exactly one chain** (this is what removes the pinched torso):
   - chains: torso {Hips, Spine, Chest}, head {Neck, Head}, arm L / arm R {Shoulder, Arm, ForeArm, Hand}, leg L / leg R {UpLeg, Leg, Foot, ToeBase};
   - chain by position: z ≥ 1.214 → head; |x| ≥ 0.248 → arm of that side; z ≤ 0.569 → leg of that side; otherwise the chain of the vertex's heaviest weight, restricted to torso or the limb chains of the vertex's own side;
   - zero every weight outside the chosen chain and renormalise;
   - rigid overrides: z ≥ 1.280 → `Head` 1.0; 1.214 ≤ z < 1.280 → `Neck` 1.0; |x| ≥ 0.635 → `Hand` 1.0; leg vertices with z ≤ 0.099 → `Foot` 1.0 (`ToeBase` ends with no weights, which is fine);
   - limit to 4 influences, normalise all.
6. Pose tests (render each with `look`, front and side): (a) rest; (b) both arms lowered 75°, left thigh forward 60° with knee bent 70°, chest twisted 25°; (c) deep crouch (hips down 0.35 m with feet held by IK). Pass: no spikes, the torso keeps its egg shape, the legs bend like soft capsules, the head and hands stay rigid. Reset to rest afterwards.
7. Save `Tools/BlenderKit/robot_rig.blend`. Export `Assets/Art/Models/Robot/Robot_Rigged.fbx` with armature and mesh selected:

```python
bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
    apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', global_scale=1.0,
    axis_forward='-Z', axis_up='Y', bake_space_transform=False,
    use_armature_deform_only=False,          # keeps EyeL / EyeR
    add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
    use_mesh_modifiers=False, mesh_smooth_type='FACE', bake_anim=False, path_mode='AUTO', embed_textures=False)
```

8. Re-import the exported FBX into an empty scene and assert: 23 bones, mesh height 1.65 ± 0.01, feet at z 0 ± 0.01, vertex count 15,595.

### 6.2 Clip authoring (`Tools/BlenderKit/build_robot_clips.py`, tickets C11 and C18)

Open `robot_rig.blend`. Never edit the rest pose or bone names. One Action per clip, named exactly as the clip (`Morph_Melt`, …). All clips start at frame 0. Key **every** pose bone (location and `rotation_quaternion`) on every listed frame; interpolation Bezier with auto-clamped handles.

Poses are written with four helpers so they do not depend on bone rolls:

```python
from mathutils import Matrix, Vector
from math import radians
arm = bpy.data.objects['Armature']

def rot(bone, axis, deg):
    """Rotate a pose bone about an ARMATURE-space axis ('X','Y','Z') through its own head. Call parents before children."""
    pb = arm.pose.bones[bone]; m = pb.matrix.copy(); h = m.to_translation()
    pb.matrix = Matrix.Translation(h) @ Matrix.Rotation(radians(deg), 4, axis) @ Matrix.Translation(-h) @ m
    bpy.context.view_layer.update()

def hips(dx, dy, dz):
    pb = arm.pose.bones['Hips']; m = pb.matrix.copy(); m.translation += Vector((dx, dy, dz)); pb.matrix = m
    bpy.context.view_layer.update()

def reach(end_bone, target_xyz):
    """Two-bone IK: put the HEAD of end_bone ('LeftHand', 'RightFoot', ...) at an armature-space point.
    Add an IK constraint (chain_count=2) on end_bone's parent, targeting a temporary empty; for arms first rot() the
    forearm 10 degrees forward so the elbow bends forward; update; pose.visual_transform_apply(); remove the constraint and the empty."""

def key(frame):
    """Insert location + rotation_quaternion keys on all pose bones at this frame."""
```

Sign table for `rot` (armature space):

| Motion | Call |
|---|---|
| Lean or nod forward (spine, chest, head) | `rot(b, 'X', +deg)` |
| Thigh forward | `rot('LeftUpLeg', 'X', -deg)` |
| Knee bend (shin back) | `rot('LeftLeg', 'X', +deg)` |
| Lower the arm from the T-pose | left `rot('LeftArm', 'Y', +deg)`, right `rot('RightArm', 'Y', -deg)` |
| Swing the arm forward | left `rot('LeftArm', 'Z', -deg)`, right `rot('RightArm', 'Z', +deg)` |
| Turn the head to the robot's left | `rot('Head', 'Z', +deg)` |

Build each key from the rest pose (`pose.bones[*].matrix_basis = identity`) in this order: `hips`, spine chain, head, arms (`rot` or `reach`), feet (`reach`), `key`.

**Neutral stand N** (used as the first or last key so clips blend with locomotion): arms lowered 70° (left `Y +70`, right `Y −70`), everything else rest. Rest ankle positions are (±0.140, 0, 0.099); "feet planted" means `reach` both feet to those points after moving the hips.

| Clip | Frames (30 fps) | Keys |
|---|---|---|
| `Morph_Melt` | 0–9 | f0: N. f3: hips dz −0.10; Spine X+10, Chest X+10, Head X+10; arms lowered 78°; feet planted. f9: hips dz −0.38, dy −0.03; Spine X+22, Chest X+22, Head X+25; arms lowered 60° and swung forward 20°; feet planted (knees fold). |
| `Morph_Puff` | 0–9 | f0: N. f2: hips dz +0.03; Spine X−6, Chest X−8, Head X−10; arms lowered 50°; feet reach rest + 0.03 up. f9: hips dz +0.08; Spine X−8, Chest X−12, Head X−18; arms lowered 25° (spread wide); feet reach rest + 0.08 up (lifted off the floor). |
| `Morph_Rise` | 0–9 | f0: hips dz −0.36; Spine X+25, Chest X+20, Head X+15; hands reach (±0.16, −0.22, 0.55); feet planted. f4: hips dz −0.10; Spine X+10, Chest X+6; arms lowered 60°; feet planted. f6: hips dz +0.02; Spine X−4, Chest X−6, Head X−6; arms lowered 45° (flick out); feet planted. f9: N. |
| `Morph_Condense` | 0–9 | f0 (tuck): Spine X+30, Chest X+25, Head X+25; feet reach (±0.10, −0.12, 0.42); hands reach (±0.14, −0.24, 0.80). f4 (unfurl): Spine X+5, Head X−8; arms lowered 35°; feet reach rest + 0.05 up. f6 (land): hips dz −0.08; Spine X+8, Chest X+6, Head X+4; arms lowered 55°; feet planted. f9: N. |
| `Carry_Hold` | 0–1 | both frames: N, then Spine X+3 and hands reach (±0.14, −0.42, 1.02). |
| `Idle_Fidget` (C18) | 0–59 | f0: N. f10 and f24: Head Z+28, Chest Z+8. f34 and f46: Head Z−28, Chest Z−8. f52: head and chest back to 0; shoulders raised 10° (`LeftShoulder` Y−10, `RightShoulder` Y+10). f59: N. |
| `Refuse` (C18) | 0–8 | f0: N. f2: Head Z+20. f4: Head Z−20. f6: Head Z+12. f8: N. Chest X−4 on f2–f6 (a slight recoil). |

Export, once per clip: make the clip's Action the armature's active action (and its slot; Blender 5 uses slotted actions), set the scene frame range to the clip, select **only** the armature, then:

```python
bpy.ops.export_scene.fbx(filepath=".../Assets/Animations/Robot/Robot@" + name + ".fbx", use_selection=True,
    object_types={'ARMATURE'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', global_scale=1.0,
    axis_forward='-Z', axis_up='Y', bake_space_transform=False, use_armature_deform_only=False, add_leaf_bones=False,
    primary_bone_axis='Y', secondary_bone_axis='X',
    bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
    bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
```

The axis, scale and bone-axis options must be identical to the rig export, or Unity's copied avatar will not match.

Blender-side check for every clip: use `look` to sample frames 0, 3, 6, 9 (or 6 evenly spaced frames for longer clips) as a strip from the front-left three-quarter view. Pass: the pose at each key matches the table, feet do not go below z = 0, no limb passes through the torso.

### 6.3 Visor texture (`Tools/BlenderKit/paint_out_eyes.py`, ticket C06)

With numpy on `texture_0.png` (2048 × 2048) and the mesh UVs from `Robot_Base.fbx` (model 1.0 units tall):

1. Visor faces = faces whose centre has y < −0.09, 0.80 < z < 0.95, |x| < 0.12. Rasterise their UV triangles into a mask, dilate 2 px.
2. Eye texels = mask ∧ (min(G, B) − R > 0.20) ∧ (max(G, B) > 0.40). Expect two blobs (about 400 mesh vertices map into each). Dilate 4 px.
3. Fill colour = median of the mask texels that are not eye texels (the dark visor glass). Write it into the eye texels, then Gaussian-blur (σ 2 px) only a 6 px band around the eye region so the edge disappears.
4. Save as `Assets/Art/Models/Robot/Textures/texture_0_noeyes.png`. Never overwrite `texture_0.png`.
5. Write the eye centroids and extents in model space × 1.65 into `Tools/BlenderKit/robot_eye_anchors.json` (a cross-check for C03's `EyeL` / `EyeR`).

---

## 7. Verification

### 7.1 Frame-strip tool (`Assets/Tests/PlayMode/FrameStrip.cs`, built in C01)

```csharp
public static class FrameStrip
{
    // Renders `frames` cells, `everyNthFrame` rendered frames apart, and tiles them into one PNG (row-major, `columns` per row).
    // While capturing, Time.captureDeltaTime = 1/60 so the spacing is exact: interval = everyNthFrame / 60 s.
    public static IEnumerator Capture(string ticket, string name, Camera cam, int frames, int everyNthFrame,
                                      int cellW = 480, int cellH = 360, int columns = 0,
                                      Transform cropAround = null, System.Action<int> onCell = null);
    public static Camera SideCam(Transform player, Vector3 viewDir, float distance = 4.5f, float height = 1.0f, float fov = 30f);
    public static Camera ThreeQuarterCam(Transform player, float yawFromFront = 35f, float pitch = 20f, float distance = 3.8f, float fov = 30f);
    public static Camera GameplayCam(Transform player);   // position = player + (0, 8.3, 7.6), looks at player + (0, 0.9, -0.6), FOV 48
}
```

- Output: `Screenshots/Character/<ticket>/<name>.png`. Each cell has a row of 6 × 6 px white squares in its bottom-left corner, one per cell index + 1, so cells can be counted.
- All cameras: post-processing on (bloom matters for the eyes), anti-aliasing off, clear colour `#0C1016`. Cameras follow the player each cell.
- With `cropAround` set, the camera renders 1920 × 1080 and the cell is the `cellW × cellH` window centred on that transform's screen position. This is the **gameplay crop**: pixels exactly as the player sees them.
- `Time.captureDeltaTime` is reset to 0 in a `finally`.
- Stage: the real `Wing_A` scene (`SceneIsolation.LoadWingA()`), chamber 1, `ChamberManager.SetCurrent(0)`. Morph and idle strips: player teleported to chamber-local (0, 0.1, −2). Push strips: player teleported to (5.35, 0.1, −4), `Crate_1` is at (3.0, 0.975, −4) and slides toward −X, input override (−1, 0); side camera south of the action looking north (`viewDir` = (0, 0, −1)).
- Strip tests live in `Assets/Tests/PlayMode/CharacterStripTests.cs`, each `[UnityTest, Explicit("Strips only")]`, named `Strip_<Ticket>_<Name>`. Run with `--include-explicit true --filter Strip_C07` (see AGENT_NOTES, T23). Every strip test restores an empty scene in teardown.

Standard strips (the same method produces them for any ticket, so before and after are comparable):

| Method | Cells | Spacing | Camera | Covers |
|---|---|---|---|---|
| `MorphStrip(from, to)` | 10 | 2 frames (33 ms), first cell one frame before the switch | three-quarter, 480 × 360, 5 columns | t = −17 … 283 ms |
| `MorphStripGameplay(from, to)` | 10 | same | gameplay crop 320 × 320 around the player | same |
| `PushStrip()` | 12 | 3 frames (50 ms), starts when input starts | side, 480 × 360, 6 columns | approach, contact, first pushing steps |
| `PushReleaseStrip()` | 8 | 2 frames, starts 2 frames before input is released | side | release |
| `PushLoopStrip()` | 8 | 6 frames (100 ms), starts 1 s into the push | side | cadence |
| `PickupStrip()` | 10 | 6 frames (100 ms), starts at E | three-quarter | pickup |
| `IdleStrip(state)` | 6 | 30 frames (0.5 s), starts 1.5 s after spawn or switch | three-quarter | idle, blink |
| `InterruptStrip(a, b, c, atMs)` | 12 | 2 frames | three-quarter | switch a → b, then → c after `atMs` |

### 7.2 What "good" looks like (the lead's acceptance criteria)

**Push**
- `PushStrip`: the hands are visibly raised in front of the chest at least 2 cells before the cell where the crate first moves. In the first cell where the crate has moved, both hands are flat on the crate face (no visible gap, no hand inside the crate) and the torso leans forward. No cell shows the robot upright with arms at its sides while touching the crate.
- `PushLoopStrip`: the hands stay on the same spot of the crate face in all 8 cells; the legs alternate (at least two different leg phases visible); the feet do not skate (a planted foot keeps its floor position between neighbouring cells within about 5 cm).
- `PushReleaseStrip`: arms are back to a walk or idle pose within 3 cells (100 ms) of release; no cell with arms stuck forward while walking away.

**Morphs** (each of the six, three-quarter and gameplay crop)
- In every cell at least one form and the two eyes are visible. There is no empty cell and no cell that is only a particle burst.
- In at least 3 consecutive cells both forms are visible at once, overlapping in space.
- The motion has a direction that matches its name: Melt goes down and outward, Sublimate goes up and outward, Rise goes up, Boil spreads then lifts, Condense pulls inward, Rain drops down then splats.
- The eyes travel along a continuous path from the old anchor to the new one: between neighbouring cells an eye moves less than a third of the robot's height.
- The last cell is indistinguishable from the idle pose of the target form (no leftover tint, scale or particles from the old form apart from fading wisps and drops).
- Gameplay crop: the six strips are distinguishable from each other at a glance, and the colour of the edge glow matches the target state.
- `InterruptStrip`: no cell-to-cell jump in any form's size or opacity that is larger than in an uninterrupted morph; never three forms fully opaque; the eyes never teleport.

**Gas**
- `IdleStrip(Gas)` three-quarter: no circle outline, sphere silhouette or square billboard edge in any cell; the cloud's outline changes between cells (it swirls); a brighter core is visible; both eyes are visible.
- Gameplay crop: a soft violet mass 100–130 px across, eyes at least 10 px wide each and clearly brighter than the cloud.

**Liquid**
- `IdleStrip(Liquid)`: the eyes sit on the upper front of the blob, tilted toward the camera; the surface shape differs between cells (wobble); a 6 s capture shows at least one blink.

**Solid**
- `IdleStrip(Solid)` after the re-rig: both feet on the floor, legs parallel, round egg torso, arms clear of the torso, eyes on the visor. No raised leg, no cone.
- `PickupStrip`: the robot is upright with the object in both hands by cell 9 (≤ 0.9 s); the object leaves the floor only after the hand has reached down to it; it never teleports.

**Death and reform**
- Reform strip: the eyes are visible at least 2 cells before the body is fully formed.

### 7.3 Automated checks

- The full PlayMode suite stays green after every Unity ticket (73 tests today, about 9 minutes). A ticket that changes behaviour an old test encoded updates that test and says so in its report.
- New tests are listed per ticket. All use `PlayerBot` and the prefab player.
- Console gate as PLAN 8.7: no errors or warnings from `Stateless.*` code or from the new shaders (a pink material is a failed ticket).

---

## 8. Tickets

Lane U = Unity (one at a time). Lane B = Blender (one at a time). A U ticket and a B ticket may run together. Tier: all **sonnet**. Every U ticket ends with: recompile clean, full PlayMode suite green, strips saved under `Screenshots/Character/<ticket>/`. Never hand-edit prefabs, scenes or controllers: change `PlayerBuilder` and rebuild (`BuildController` → `BuildSolidVisual` → `BuildPlayer` → `WingASceneBuilder.Build`).

Order in Lane U: C01, C02, C04, C05, C07, C08, C09, C10, C12, C13, C14, C15, C16, C17, C19. Order in Lane B: C03, C06, C11, C18. C01 starts when T37a has been committed.

| # | Lane | Title | Depends on |
|---|---|---|---|
| C01 | U | Frame-strip tool and "before" strips | T37a committed |
| C02 | U | Push: anticipation, hand IK, cadence, release | C01 |
| C03 | B | Re-rig the robot | – |
| C04 | U | Pickup ≤ 0.9 s, carry follow, switch input buffer | C02 |
| C05 | U | Morph framework | C04 |
| C06 | B | Visor texture without baked eyes | C03 |
| C07 | U | Robot morph shader | C05 |
| C08 | U | Liquid shader and personality | C07 |
| C09 | U | Morphs Solid ↔ Liquid, particles and sounds | C08 |
| C10 | U | Bring the re-rigged robot into Unity | C03, C09 |
| C11 | B | Morph clips and carry pose | C03 |
| C12 | U | Wire the morph clips into the Animator | C10, C11 |
| C13 | U | Gas cloud | C12 (C09 is enough if C11 is late; then C12 runs after C13) |
| C14 | U | Morphs Solid ↔ Gas | C13 |
| C15 | U | Morphs Liquid ↔ Gas, interruption pass | C14 |
| C16 | U | Eyes in every form | C15, C06, C10 |
| C17 | U | Death, reform, ground shadow, FX clean-up | C16 |
| C18 | B | Idle fidget and refuse clips | C11 |
| C19 | U | Polish, idle life, full verification | C17, C18 |

### C01 — Frame-strip tool and "before" strips (U)

- **Files:** new `Assets/Tests/PlayMode/FrameStrip.cs`, new `Assets/Tests/PlayMode/CharacterStripTests.cs`.
- **Steps:** implement 7.1 exactly, including all eight standard strip methods (they take a ticket id for the output folder). Add `Strip_C01_*` tests that call: `PushStrip`, `PushLoopStrip`, `PickupStrip` (spawn `Assets/Prefabs/Puzzle/Fuse.prefab` 1 m in front of the player), `MorphStrip` and `MorphStripGameplay` for all six pairs, `IdleStrip` for the three states.
- **Done when:** 18 PNGs exist in `Screenshots/Character/C01/`; each has the right cell count; the push strip shows the known bug (arms down at contact); two consecutive runs of `Strip_C01_Morph_SolidToLiquid` put the switch in the same cell; suite green.

### C02 — Push: anticipation, hand IK, cadence, release (U) — P8

- **Files:** new `Assets/Scripts/Player/PushAssist.cs`; `Assets/Scripts/Player/SolidVisualController.cs`; `Assets/Scripts/Player/PlayerMotor.cs` (add `public Vector2 MoveInput => _moveInput;` only); `Assets/Editor/WingA/PlayerBuilder.cs`; new `Assets/Animators/Mask_Arms.mask` (created by the builder); `Assets/Tests/PlayMode/AnimatorTests.cs`; new `Assets/Tests/PlayMode/PushTests.cs`.
- **Steps:**
  1. `PlayerBuilder`: new `ConfigurePushImport()` splits `HumanM@Push01.fbx` into two importer clips: `Push01_Brace` (first 22, last 24) and `Push01_Drive` (first 51, last 151), both loop time on, loop pose on, root rotation and root Y baked. Add an overload `Clip(path, name)`.
  2. `BuildController`: remove the `Push` state and its transitions; add parameters `PushEffort`, `LocoRate`; set `Locomotion.speedParameter = "LocoRate"` and `speedParameterActive = true`; create `Mask_Arms.mask`; add layers `Arms` and `Carry` as in 5.7.
  3. `PushAssist`: section 4.1 sensing and the three blended values. Public: `Brace`, `Effort`, `Reach`, `HasTarget`, `FaceNormal`, `Gap`, `LeftHandTarget`, `RightHandTarget`, `CrateSpeedAlongAxis`. Serialized tunables with the defaults of 4.1.
  4. `SolidVisualController`: layer weights, `PushEffort`, `LocoRate` and the `Speed` override (4.1 cadence); yaw squares to the face when `Brace` > 0.5; `OnAnimatorIK` adds the push hand targets, rotations, elbow hints and the spine lean. Carry IK keeps priority when carrying. `BuildSolidVisual` adds `PushAssist`.
  5. Rebuild controller, visual, player, scene. Tune `handRotOffsetL/R` until the palms are flat in the strip.
  6. Measure and log the crate's steady speed while pushed and put it in your report.
- **Tests:** `Brace` > 0.9 on the first frame `Crate_1` moves (approach from 1.5 m); while pushing for 1 s both hand bones stay within 0.06 m of their targets; `Brace` < 0.05 within 0.15 s of releasing input; walking past a crate at 90° never raises `Brace` above 0.1; the chamber 1 solution still passes.
- **Done when:** `PushStrip`, `PushLoopStrip`, `PushReleaseStrip` in `Screenshots/Character/C02/` meet the Push criteria of 7.2; tests pass; suite green.

### C03 — Re-rig the robot (B)

- **Files:** new `Tools/BlenderKit/build_robot_rig.py`, `Tools/BlenderKit/robot_rig.blend`, `Assets/Art/Models/Robot/Robot_Rigged.fbx`, evidence `Tools/BlenderKit/C03_pose_a.png`, `C03_pose_b.png`, `C03_pose_c.png`.
- **Steps:** section 6.1, all eight steps.
- **Done when:** the three pose renders pass 6.1 step 6; the re-import assertions of step 8 pass; your report lists any joint you moved from the table and by how much. Do not touch `Robot_Base.fbx`.

### C04 — Pickup ≤ 0.9 s, carry follow, switch input buffer (U) — P7, P12

- **Files:** `PlayerBuilder.cs`, `SolidVisualController.cs`, `Assets/Scripts/Player/PlayerCarry.cs`, `Assets/Scripts/Player/PlayerStateMachine.cs`, `AnimatorTests.cs`, `PlayerCoreTests.cs`.
- **Steps:**
  1. `ConfigurePickUpImport`: first frame 26, last frame 72. `PickUp` state speed 2.0; exit transition at 0.90, duration 0.10.
  2. `PlayerCarry`: record the object's position and rotation at pickup; in `LateUpdate` hold it there for 0.22 s, then smoothstep to the hold pose by 0.50 s, then follow the hold pose with exponential lag (rate 18). Expose `public float TimeSincePickup`. A drop releases the object where it visually is.
  3. `SolidVisualController`: fire the `PickUp` trigger only when horizontal speed < 1.5 m/s; IK weights per 4.2 and 4.3; `Carry` layer weight eased at 10/s.
  4. `PlayerStateMachine`: keyboard switches go through a new `public void RequestSwitch(MatterState target)`: if `FitsAt` fails, remember the target and retry every `FixedUpdate` for 0.25 s; switch as soon as it fits; raise `SwitchRefused` only when the window expires. A newer request replaces the pending one. `TrySwitch` and `ForceSwitch` are unchanged (immediate), so existing tests keep their meaning.
- **Tests:** pickup returns to `Locomotion` within 1.0 s; the object's height is unchanged 0.15 s after pickup and within 0.05 m of the hold height at 0.6 s; `RequestSwitch(Solid)` under a ceiling slab that is destroyed after 0.1 s succeeds without `SwitchRefused`; with the slab left in place `SwitchRefused` fires exactly once, after 0.25 s.
- **Done when:** `PickupStrip` in `Screenshots/Character/C04/` meets 7.2; tests pass; suite green.

### C05 — Morph framework (U)

- **Files:** new `Assets/Scripts/FX/Morph/MorphTypes.cs`, `MorphTracks.cs`, `PlayerMorph.cs`, `RobotFormVisual.cs`; new `Assets/Scripts/FX/GasCloudVisual.cs` (first version); `LiquidVisual.cs`; `PlayerStateMachine.cs` (`ExternalVisualControl`); `StateTransitionFx.cs`; `PlayerBuilder.cs`; `PlayerPrefabTests.cs` and `FxTests.cs` (update); new `Assets/Tests/PlayMode/MorphTests.cs`.
- **Steps:**
  1. Types and tracks exactly as 5.2 and 5.3, with the six key tables of 3.1–3.6 and the Death and Reform tables of 3.8. `Evaluate` is a pure function.
  2. `PlayerMorph` as 5.1, 5.4 and 3.7. Events of kinds `Sfx`, `FovKick` and `Ring` work now (`Ring` calls a new public `StateTransitionFx.PlayRing(Color, from, to, duration)`); `Burst` and `Clip` events go to `MorphParticles` and `RobotFormVisual.PlayClip` when those exist, otherwise they are ignored.
  3. Minimal visuals, so the framework is visible before the shaders exist: `RobotFormVisual.Apply` writes all shader properties of 5.6 through a `MaterialPropertyBlock` (harmless on URP Lit) and, **only while the robot material's shader is not `Stateless/RobotMorph`**, also sets `Visual_Solid.localScale = scale × (1 − 0.7 × dissolve)`. `LiquidVisual.ApplyMorph` applies scale, lift and `_BaseColor` alpha. `GasCloudVisual` (first version) sits next to `GasPuffVisual` on the current `Visual_Gas` and maps `radius` to the root scale and `density` to the `Mist` emission rate.
  4. `StateTransitionFx`: section 5.1.
  5. `PlayerBuilder.BuildPlayer` adds and wires `PlayerMorph`, `RobotFormVisual`, `GasCloudVisual`.
  6. Update old tests that assert a visual is inactive on the frame after a switch: wait `MorphTracks.Duration(id) + 0.05` s, or assert on `PlayerMorph`.
- **Tests (`MorphTests`):** for all six pairs, 0.35 s after the switch only the target root is active and `AppliedFrame` equals `Rest(target)`; during each morph both roots are active for at least 0.1 s; `Evaluate(id, 0)` equals `Rest(from)` and `Evaluate(id, 1)` equals `Rest(to)`; S → L then → S at 150 ms: sampling `AppliedFrame` every frame at 60 fps, no presence value changes by more than 0.25 between consecutive frames, and the end state is right; S → L → G at 100 ms: never three presences above 0.9; 20 switches in 2 s leave exactly one active root; a player without `PlayerMorph` (JunctionRoom style, `TestRooms.CreateFlatRoom`) still toggles visuals instantly.
- **Done when:** tests pass; `MorphStrip` for all six pairs in `Screenshots/Character/C05/` shows two forms overlapping in at least 3 cells (crude is fine at this stage); `InterruptStrip(Solid, Liquid, Solid, 150)` shows no pop; suite green.

### C06 — Visor texture without baked eyes (B)

- **Files:** new `Tools/BlenderKit/paint_out_eyes.py`, `Assets/Art/Models/Robot/Textures/texture_0_noeyes.png`, `Tools/BlenderKit/robot_eye_anchors.json`, evidence `Tools/BlenderKit/C06_visor_before.png`, `C06_visor_after.png`.
- **Steps:** section 6.3. Render the head front-on (workbench, texture colour) with the old and the new texture.
- **Done when:** the after render shows a uniformly dark visor with no cyan and no visible patch edge; the two renders are identical outside the visor; the JSON eye centres are within 0.02 m of C03's `EyeL` / `EyeR` heads (report the difference; if larger, tell the lead so C16 can offset).

### C07 — Robot morph shader (U)

- **Files:** new `Assets/Shaders/RobotMorph.shader`; `PlayerBuilder.cs` (`BuildSolidVisual`: `M_Robot` uses `Stateless/RobotMorph`, `_EmissionColor` white × 0.15, `_MorphHeight` 1.65); `MaterialLibraryBuilder.cs` only if it would reset the shader (it must keep skipping `M_Robot`).
- **Steps:** write the shader per 5.6 (four passes, one shared displacement function, pragmas copied from the package's `Lit.shader`). Check lighting parity first: with all morph properties at rest the robot must look the same as with URP Lit apart from the 0.15 emission. Then verify each property alone with an eval that sets it on the live renderer: `_Dissolve` 0.5 with axis −1, +1 and 0; `_Sag` 0.6; `_Puff` 0.8; `_MorphScale` (1.2, 0.7, 1.2); `_TintAmount` 0.8.
- **Done when:** `Screenshots/Character/C07/props.png` (a 2 × 4 grid: rest, three dissolve modes, sag, puff, scale, tint) shows each effect, the dissolve edge glows, and the robot's shadow on the floor has the same holes and shape as the body; `MorphStrip` for Solid → Liquid and Solid → Gas now shows melt and sublimation on the robot instead of a shrinking scale; no pink, no shader warnings; suite green.

### C08 — Liquid shader and personality (U)

- **Files:** new `Assets/Shaders/LiquidBlob.shader`; `LiquidVisual.cs`; `PlayerBuilder.cs`; `MaterialLibraryBuilder.cs` (`M_PlayerLiquid` → `Stateless/LiquidBlob` with the 5.6 defaults).
- **Steps:** shader per 5.6. `LiquidVisual`: `ApplyMorph` drives `_Alpha`, `_Boil`, `_Evap`, `_Tint`; `KickSpring`; the idle blorp of 2.4 (a one-particle `Bubble` system added by the builder); `GetEyeAnchor()` per 2.3 (measure the blob mesh bounds once in `Awake` for H and R). Keep every existing serialized field and the spring.
- **Done when:** `IdleStrip(Liquid)` in `Screenshots/Character/C08/` shows a rim highlight, a specular spot and a changing outline; a grid `props.png` shows `_Boil` 1, `_Evap` 0.5 and `_TintAmount` 0.7; the gameplay-crop idle still reads as a cyan blob about 119 px wide; suite green.

### C09 — Morphs Solid ↔ Liquid, particles and sounds (U)

- **Files:** new `Assets/Scripts/FX/Morph/MorphParticles.cs`; `PlayerBuilder.cs` (child `FX/Morph` with the seven systems); `Assets/Scripts/FX/SfxPlayer.cs` (three new ids); `MorphTracks.cs` (tuning only); `SfxTests.cs`.
- **Steps:**
  1. `MorphParticles` with `Droplets`, `SplatDrops`, `Steam`, `Bubbles`, `Sparks`, `Rain`, `Dust` (world space, max 60 each, `M_Particle_Soft`, except `Sparks` = `M_Particle_Spark` and `Rain` = `M_Particle_Streak` stretched). Sizes, speeds and lifetimes from the tables in section 3.
  2. `SfxPlayer` ids: `morph_splat` (wet slap: 0.12 s noise burst low-passed at 900 Hz plus a 160 → 90 Hz sine drop, level 0.5), `morph_rise` (sine sweep 220 → 520 Hz over 0.16 s with a soft noise layer, level 0.4), `morph_condense` (noise swell 0.14 s band-passed around 1.2 kHz ending in a 300 Hz tick, level 0.45).
  3. Tune the Solid → Liquid and Liquid → Solid tracks against the strips until 7.2 is met. Keep the total at 300 ms; move keys by at most ± 40 ms and record every change as a comment next to the key.
- **Done when:** `MorphStrip` and `MorphStripGameplay` for S → L and L → S in `Screenshots/Character/C09/` meet the Morph criteria (the eye criteria are exempt until C16); the ring and droplets appear in the splat cell; `InterruptStrip(Solid, Liquid, Solid, 150)` is clean; suite green.

### C10 — Bring the re-rigged robot into Unity (U) — P9

- **Files:** `PlayerBuilder.cs`; `SolidVisualController.cs` (`armSpreadDeg`, hand rotation offsets); `AnimatorTests.cs`; the importer settings of `Robot_Rigged.fbx` (through the `ModelImporter` API only).
- **Steps:**
  1. Import settings by script: Humanoid, avatar created from this model, no animation import, no material import. Assert `avatar.isValid && avatar.isHuman`, and that `Animator.GetBoneTransform` returns the expected bone for Hips, Spine, Chest, Neck, Head, both UpperArm / LowerArm / Hand, both UpperLeg / LowerLeg / Foot.
  2. `PlayerBuilder.RobotFbx` → `Robot_Rigged.fbx`. In `BuildSolidVisual` drop the bounds-based scale and the `IdleCalibration` factor: model scale 1, position (0, 0, 0). Check from a side screenshot that the idle height is 1.65 ± 0.05 m with the soles on the floor; correct with one uniform scale constant if not. `VisorGlow` stays on the head bone.
  3. Rebuild controller, visual, player, scene. Tune `armSpreadDeg` (start at 12) so the arms clear the torso in idle and run, and re-tune `handRotOffsetL/R` for the push.
  4. Re-run the C02 and C04 strips.
- **Done when:** `IdleStrip(Solid)` in `Screenshots/Character/C10/` meets the Solid criteria of 7.2; a run strip (8 cells, 4 frames apart, side camera) shows alternating legs and no limb through the torso; the push and pickup strips still meet 7.2; suite green. If the avatar is not human, or the retarget is clearly worse than before, stop and report (section 9, risk 1).

### C11 — Morph clips and carry pose (B)

- **Files:** new `Tools/BlenderKit/build_robot_clips.py`; `Assets/Animations/Robot/Robot@Morph_Melt.fbx`, `Robot@Morph_Puff.fbx`, `Robot@Morph_Rise.fbx`, `Robot@Morph_Condense.fbx`, `Robot@Carry_Hold.fbx`; evidence strips `Tools/BlenderKit/C11_<clip>.png`; `robot_rig.blend` (actions saved back).
- **Steps:** section 6.2: helpers, the five clips, export, `look` strips.
- **Done when:** five FBX files exist; each re-imports with one action of the right length (10 frames; `Carry_Hold` 2) on the 23-bone skeleton; each evidence strip passes the 6.2 check.

### C12 — Wire the morph clips into the Animator (U)

- **Files:** `PlayerBuilder.cs` (`ConfigureRobotClips`, `BuildController`), `RobotFormVisual.cs`, `MorphTracks.cs` (the `Clip` events), `AnimatorTests.cs`.
- **Steps:** import settings for `Assets/Animations/Robot/*.fbx` per 5.8; add the four morph states and their transitions (5.7); the `Carry` layer uses `Carry_Hold`; `PlayClip` maps `SolidToLiquid` → `Morph_Melt`, `SolidToGas` → `Morph_Puff`, `LiquidToSolid` and `Reform` → `Morph_Rise`, `GasToSolid` → `Morph_Condense`, with the start times of 3.3, 3.5 and 3.8; on interruption use `startNormalized` derived from `u0`.
- **Tests:** after L → S the Animator is in `Locomotion` within 0.45 s; after G → S in mid-air it is in `Fall` within 0.45 s; an out-clip state is never active for more than one frame while the gameplay state is Solid.
- **Done when:** `MorphStrip` for S → L, S → G, L → S, G → S in `Screenshots/Character/C12/` shows the body pose changing (crouch, tuck, arms out) on top of the shader effect, with no T-pose or snap in any cell; `PickupStrip` ends in the carry pose with elbows bent; suite green.

### C13 — Gas cloud (U) — P10

- **Files:** `Assets/Scripts/FX/GasCloudVisual.cs` (final), `PlayerBuilder.cs` (rebuild `Visual_Gas`: child pivot `Cloud` holding `Body`, `Wisps`, `Core`, `Motes`, `CoreLight`; no puff meshes, no `GasPuffVisual`), `VfxTextureBuilder.cs` (`T_CloudPuff`, `M_GasCloud`, `M_GasCore`), `PlayerPrefabTests.cs` (update anything that counts puffs).
- **Steps:** section 2.5 exactly; `Apply(in CloudPose)` per 5.5; `GetEyeAnchor()` per 2.3; the velocity trail, stretch and rise response. Tell the lead that the AGENT_NOTES rule about non-puff children under `Visual_Gas` no longer applies.
- **Tests:** alive particles under `Visual_Gas` ≤ 90 after 3 s of flying; `Apply` with density 0 leaves 0 particles after 1.6 s; Gas still passes the vent and is still blocked by the slot (existing tests).
- **Done when:** `IdleStrip(Gas)` three-quarter and gameplay crop, plus a flying strip (8 cells, 4 frames apart, gameplay crop at full speed), in `Screenshots/Character/C13/` meet the Gas criteria of 7.2 (eyes exempt until C16); suite green.

### C14 — Morphs Solid ↔ Gas (U)

- **Files:** `MorphTracks.cs` (tuning), `MorphParticles.cs` (steam and spark placement), `GasCloudVisual.cs` (implode).
- **Steps:** tune S → G and G → S against 3.2 and 3.5. Steam bursts spawn on the robot at the height of the dissolve front. On G → S the cloud particles are pulled into the chest point: set `velocityOverLifetime.radial` to −3 × (swirl − 1) and shorten remaining lifetimes so none outlives 220 ms.
- **Done when:** `MorphStrip` and `MorphStripGameplay` for both in `Screenshots/Character/C14/` meet the Morph criteria (eyes exempt until C16); in G → S the cloud is visibly smaller in each of the first 4 cells; a mid-air G → S strip ends in the fall pose; suite green.

### C15 — Morphs Liquid ↔ Gas, interruption pass (U)

- **Files:** `MorphTracks.cs`, `MorphParticles.cs`, `LiquidVisual.cs` (evaporation, hanging-drop lift), `MorphTests.cs`.
- **Steps:** tune L → G and G → L against 3.4 and 3.6. Then the interruption pass: capture `InterruptStrip` for (S, L, S, 150), (S, L, G, 100), (L, G, L, 150), (G, S, G, 120), (G, S, L, 200), (L, S, G, 60) and fix anything that pops (usual causes: a field missing from `MorphFrame.Lerp`, or a particle system not scaled by presence).
- **Tests:** extend the C05 interruption test to those six sequences.
- **Done when:** the two morphs (both cameras) and the six interrupt strips in `Screenshots/Character/C15/` meet 7.2; suite green.

### C16 — Eyes in every form (U)

- **Files:** new `Assets/Shaders/PlayerEyes.shader`, new `Assets/Scripts/FX/PlayerEyes.cs`; `PlayerBuilder.cs` (child `Eyes` with `EyeL`, `EyeR`, material `M_PlayerEyes` created by the builder; `M_Robot` base map → `texture_0_noeyes.png`); `RobotFormVisual.cs`, `LiquidVisual.cs`, `GasCloudVisual.cs` (anchors); `PlayerMorph.cs` (wiring); `StateTransitionFx.cs` (refuse → `Express(Squint)`); new `Assets/Tests/PlayMode/EyesTests.cs`.
- **Steps:** shader per 5.6; `PlayerEyes` per 2.3 and 5.5. Solid anchor: find the transforms `EyeL` / `EyeR` under the robot by name; position = bone position + the bone's Y axis × 0.006; if the bones are missing (old rig), fall back to the head bone plus serialized offsets. Look, blink and the expressions of 2.3. During a morph the track's `open`, `size`, `glow` and `w` win over blink and idle behaviour.
- **Tests:** both eye renderers are enabled in all three states and throughout all six morphs; during a morph the eye position moves less than 0.5 m between consecutive 60 fps frames; a blink happens within 6 s of idle; in Liquid moving north the eyes are on the northern half of the blob.
- **Done when:** `IdleStrip` for the three states (both cameras) and `MorphStrip` + `MorphStripGameplay` for all six pairs in `Screenshots/Character/C16/` meet every eye criterion of 7.2; a close-up of the visor mid-blink shows a dark visor with no baked eyes; suite green.

### C17 — Death, reform, ground shadow, FX clean-up (U) — P11

- **Files:** `PlayerMorph.cs` (`PlayDeath`, `PlayReform`), `MorphTracks.cs`, `StateTransitionFx.cs`, new `Assets/Scripts/FX/PlayerGroundShadow.cs`, `PlayerBuilder.cs`, `FxTests.cs`.
- **Steps:** section 3.8. `PlayerGroundShadow` on a child `FX/Shadow`: a quad with `T_SoftCircle`, black, alpha 0.45; raycast down 6 m from the player's centre against the Environment and Puzzle layers; place it 0.02 m above the hit; diameter 0.9 m Solid / 1.3 m Liquid / 1.0 m Gas, blended by the presences in `AppliedFrame`; alpha × saturate(1 − height / 4). Leave the old pop and visual-toggling paths in `StateTransitionFx` guarded (they still serve players without a `PlayerMorph`).
- **Tests:** 0.3 s after `Kill` no player renderer is visible; after a respawn the eyes' `_Glow` is above 0.5 at least 0.1 s before the robot's dissolve reaches 0; the shadow quad is under the player in all three states and follows a Gas player at 2.8 m down to the floor.
- **Done when:** a death strip and a reform strip (10 cells, 2 frames apart) in `Screenshots/Character/C17/` meet 7.2; gameplay-crop stills of the three states show the ground shadow; suite green.

### C18 — Idle fidget and refuse clips (B)

- **Files:** `Tools/BlenderKit/build_robot_clips.py` (extend), `Assets/Animations/Robot/Robot@Idle_Fidget.fbx`, `Robot@Refuse.fbx`, evidence strips `Tools/BlenderKit/C18_<clip>.png`.
- **Steps:** section 6.2, last two table rows, same export.
- **Done when:** both FBX files re-import with 60 and 9 frames; the evidence strips pass the 6.2 check; first and last frames equal the neutral stand.

### C19 — Polish, idle life, full verification (U)

- **Files:** `PlayerBuilder.cs`, `SolidVisualController.cs` (idle fidget timer, refuse clip), `PlayerEyes.cs` and `SfxPlayer.cs` (tuning only), new `Screenshots/Character/final/CHECKLIST.md`.
- **Steps:**
  1. Add the `Idle_Fidget` and `Refuse` states (5.7). Fidget after 6–10 s idle in Solid; `Refuse` on `SwitchRefused` in Solid, together with the existing shake and the eye squint.
  2. Rebuild everything from scratch in the order materials → kit → puzzle → player → chambers → scene and confirm nothing changes visibly (the builders are the source of truth).
  3. Capture the final set: every standard strip of 7.1 for every state and pair, both cameras, into `Screenshots/Character/final/`, and write `CHECKLIST.md` there listing each 7.2 criterion with pass or fail and the file that proves it.
  4. Performance: in Wing_A play mode, log the average frame time over 5 s in each state and during 20 back-to-back morphs, and the same with the player's visuals disabled. Budget: the player's visuals cost under 0.5 ms, and no frame during a morph is more than 2 ms longer than the idle average.
  5. Run the full playthrough test and the real-input smoke test.
- **Done when:** `CHECKLIST.md` has no fails (or each fail is listed with a reason for the lead); the performance numbers are in the report; suite green twice in a row.

---

## 9. Risks and fallbacks

| # | Risk | Likelihood | Fallback |
|---|---|---|---|
| 1 | The re-rig (C03) deforms badly, or Unity will not build a human avatar from it (C10) | Medium | First retry with distance-based weights (6.1 step 5) and fully rigid limbs (no knee or elbow blend). If the avatar mapping fails, set the human bone map explicitly through `ModelImporter.humanDescription` with the names in 5.8. If it still fails: import `Robot_Rigged.fbx` as **Generic** and drive it without retargeting: locomotion becomes a procedural C# walk (leg swing ± 35° at a cadence proportional to speed, arm counter-swing, hip bob) and the Blender clips play natively. Last resort: stay on `Robot_Base.fbx` and accept the leg; C11 then keys its clips on the old skeleton (same helpers; the spine bones are `Spine02`, `Spine01`, `Spine`, `neck`). Nothing else in this plan depends on the skeleton. |
| 2 | Humanoid retargeting distorts the Blender clips (crouch height, hand positions) | Medium | The clips only add pose flavour to shader-driven morphs, so approximate is acceptable. If one looks wrong, drop it: the state is not created and `PlayClip` does nothing. `Carry_Hold` falls back to `Push01_Brace` plus IK. |
| 3 | The hand-written lit shader breaks under Forward+ (pink, no additional lights, no shadows) | Medium | Copy the pragmas from the installed `Lit.shader`. If `UniversalFragmentPBR` cannot be made to work, light manually: main-light Lambert + `SampleSH` ambient + a loop over `GetAdditionalLightsCount()`. If the shadow or depth passes misbehave, leave them undisplaced and turn the robot's shadow casting off while `_Dissolve` > 0.3 (the ground shadow of C17 covers the gap). |
| 4 | The 60 ms snapshot blend still shows a pop in some interruption | Low–Medium | Check the usual causes first (a field missing from `MorphFrame.Lerp`, a particle system not driven by presence, an Animator crossfade shorter than the blend), then raise the blend to 90 ms for that pair. |
| 5 | Hand IK fights the arm layer or the spine lean (hands drift off the crate, arms hyper-extend) | Medium | Reduce the lean to 12° and bring the hand targets 0.04 m toward the player. Minimum acceptable result: arm layer + squared yaw + cadence, without IK. |
| 6 | Old tests assume the visual toggles instantly | High, cheap | C05 updates them to wait for the morph or to query `PlayerMorph`. Gameplay tests are unaffected because the state machine still switches instantly. |
| 7 | The gas cloud reads as noise at gameplay distance, or hides the eyes | Medium | Raise the `Body` alpha peak to 0.6 and the core to × 3. If the eyes are lost, raise their rim alpha to 0.8 and their size to 1.4 in Gas. If the cloud looks like separate quads, use fewer, larger particles (18 alive, 0.7–1.0 m). |
| 8 | Eyes on flat quads look detached from the curved visor at grazing angles | Low–Medium | Fade `_Glow` by the dot product of the eye's facing and the view direction (0 below 0.15). Alternative: export the visor patch as a small mesh from Blender and draw the eyes on it with the same shader. |
| 9 | The visor paint-out leaves a visible patch (C06) | Low | Fill the whole visor mask with the fill colour (the visor is uniformly dark glass anyway). |
| 10 | Blender 5 action slots or FBX bake options behave differently from this text | Medium | The re-import assertion in each B ticket catches it. Fallback: put the action on one NLA strip and export with `bake_anim_use_nla_strips=True`, or export all actions in one FBX and split them by frame range in `ConfigureRobotClips`. |
| 11 | A Lane B export into `Assets/` triggers an import while Lane U is in play mode | Low | Lane B tells the lead before exporting into `Assets/`; the lead lets the running U step finish first. |
| 12 | Morph visuals outlive a teleport, checkpoint or chamber reset | Low | `PlayerMorph.SnapTo` runs on `Respawned` before `PlayReform`, and clears the world-space morph particles. |
| 13 | `Time.captureDeltaTime` changes behaviour in strip tests | Low | Strips are evidence, not assertions. If a strip disagrees with real time, capture in real time with `WaitForSeconds(interval)` and say so. |

Out of scope: new locomotion clips, facial features other than the eyes, authored audio files, changes to movement tuning, camera work beyond `KickFov`, anything in T37a.
