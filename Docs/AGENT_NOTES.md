# Lead notes for implementation agents (read before your ticket)

- You execute exactly ONE ticket from `Docs/PLAN.md`. Read PLAN section 0, your ticket in section 7, and every section your ticket references. Don't do other tickets' work, don't touch files outside your ticket. Don't `git commit` (the lead commits).
- **Unity lane:** load the `unity:unity-cli` skill first. The Editor is open on this project (PID 22628 (was 39628 before restart)). Every call: `unity command <group> <name> ... --caller plugin --skill unity-cli --no-banner`, run from `D:\Unity\Unity Code\Stateless`. Run C# with `unity command script eval --code "..."`. After writing C#: `unity command script recompile`, then poll its status.
- **Throttled Editor:** if `unity status --format json` isn't "ready" (Compiling/Importing dialog), the Editor is unfocused: run PowerShell `(New-Object -ComObject WScript.Shell).AppActivate(22628)` and poll every ~5 s. New files may need `AssetDatabase.Refresh()` via eval.
- Tests: `unity command test ...` (discover args with `unity command test`). Play mode: `unity command editor.playmode start|stop`.
- Never hand-edit `.unity` / `.prefab` / `.asset` YAML. Generated content comes from Editor builder scripts in `Assets/Editor/WingA/`.
- Colour space is **Linear**: compare material colours via `.gamma` (T05).
- Emissive materials use `globalIlluminationFlags = RealtimeEmissive` (T05); re-check `_EMISSION` if things look unlit.
- **Blender lane:** Blender MCP tools (`mcp__blender__*`, load via ToolSearch). Scripts live as files in `Tools/BlenderKit/` and are run via `exec(open(path).read())`; use `kit_common.py` (T04). `to_blender((x,y,z)) = (-x,-z,y)`. Don't use the Unity CLI from the Blender lane.
- Everything on D:. Never write to C: except temp.
- Final reply: under 300 words: files changed, evidence for each "Done when" check, deviations/problems, and anything the next ticket must know.

## Ticket log (lead-maintained)
- T01 ✓ asmdefs (Stateless.Runtime, Stateless.EditorTools, Stateless.Tests.PlayMode), layers 6 Player / 7 Environment / 8 Puzzle / 9 Trigger.
- T04 ✓ kit_common.py, SM_AxisTest.fbx.
- T05 ✓ 26 materials in Assets/Art/Materials, `MaterialLibraryBuilder.Build()`.
- T06 ✓ KitModelPostprocessor; axis mapping verified; run menu `Stateless/Kit/Remap Materials` after adding FBX/materials.
- T02 ✓ additive contracts (ISignalConsumer, PlayerMotor AddExternalAcceleration/SetInputOverride/Teleport, StateChangedDetailed, KickFov). Input override beats InputEnabled. New SignalSource 'latching' defaults false — chamber prefabs set it true.
- T03 ✓ PlayerBot/TestRooms/PlayerCoreTests 6/6. Run tests: `unity command test run --mode playmode --async-tests` then poll `unity command test status`. Measured speeds after 2 s: Solid ≈ 9.0, Liquid ≈ 13.6 m/s (plan's 9.6/14.4 are asymptotes).
- T07 ✓ 12 structure FBX. Meshes are deeper than colliders (walls 0.56, door 0.65): size colliders from PLAN tables, not meshes. Floor tiles 1.98 m. Bevel 1 segment.
- T08 ✓ LightingBuilder (BuildAll/ApplySceneSettings), WingA_PostFX, LightingRig prefab. Scene builders must set camera: post-processing on, AA none, clear #0C1016, and call ApplySceneSettings(). Check M_Void shader (plan: Unlit).
- T09 ✓ 12 kit prefabs, WingAKit API (Shell returns child 'Shell'; Checkpoint trigger under root; Place searches Prefabs/Kit then Prefabs/Puzzle; ExitDoor/Cable need T20 prefabs).
- T10 ✓ LookDev scene; M1 gate APPROVED by lead (floor lifted to #4C5868/#566377).
- T11 ✓ 16 puzzle FBX + 2 VFX. FuseBox origin floor/back-centre (box at local z -0.74 in prefab); Fan geometry below origin (place at ceiling); Lamp dome faces +Z.
- T12 ✓ 18 prop/sign FBX. Wall-mounted pivots: back plate z=0 facing +Z. VERIFY in Unity that sign text isn't mirrored (PLAN 5.4). HazardStripe: place 3 mm above floor.
- T13 ✓ GATE PASSED (lead): Robot_Base is the player. Visual_Solid_Robot prefab, model scale 1.50 (≈1.65 m), M_Robot uses texture_0.png. CAUTION: MaterialLibraryBuilder.Build() resets M_Robot to white → re-run PlayerBuilder.BuildSolidVisual() after it (or fix the builder). T15b NOT needed.
- T14 ✓ PlayerRobot_Wing.controller via PlayerBuilder.BuildController() (ALWAYS run BuildSolidVisual() after — new GUID). Visual snaps to real floor on landing. 9/9 tests.
  - LEAD PUNCH LIST (for T37 unless fixed earlier): (a) PickUp plays ~3.8 s → trim clip (start/end frames) so pickup completes in ≤1.0 s; (b) push pose in T14_anim_push doesn't show hands on crate — verify/adjust Push clip timing/IK; (c) carry-hold pose + hand IK untested.
- T15 ✓ T_SoftCircle/Ring/Streak/Spark + M_Particle_* (VfxTextureBuilder.Build()).
- T16 ✓ Player.prefab (PlayerBuilder.BuildPlayer), LiquidVisual, minimal PlayerRespawn (T19 must route to ChamberManager). Don't add non-puff children under Visual_Gas.
  - LEAD PUNCH LIST: (d) Gas puff spheres show hard edges ("soap bubbles") — soften (fresnel-fade / fewer opaque edges / rely more on mist particles); (e) Solid idle shows odd mid-stride pose ~1 s after spawn — check idle blend.
- T17 ✓ PlayerPrefabTests 7/7 (suite 17/17). Player y = FEET. Gas through vent: target feet y≈2.8 (opening 2.6–3.8, gas capsule 0.8). Tests with lone slot/vent walls need flanking walls + ceiling.
- T18 ✓ HazardZone/DraftZone/CrateRail/SignalLamp/PlayerTriggerZone, suite 26/26. Zone fields read in Awake → builders set via SerializedObject before save. KNOWN: some tests leak walls into later tests (PlayerPrefabTests?) — next test-writing ticket should add proper TearDown cleanup.
- T19 ✓ ChamberManager/Checkpoint/PlayerRespawn→manager; TestIsolation assembly action cleans roots per test. Suite 30/30. Chamber builders must set Checkpoint.ChamberIndex; scene builder adds ChamberManager under Systems.
- T20 ✓ 15 puzzle prefabs (PuzzlePrefabBuilder.BuildAll), FanSpinner, Rail_2m, Cable_1m. CeilingFan at y=4. Trigger defaults listed in T20 report; chamber builders override per PLAN 3. Door head's 3 black dots = unlit lamps → T30 should light them by state.
- T21 ✓ PuzzleElementTests 7/7, suite 37/37. Spawn prefabs under inactive holder → set fields → activate (Awake/OnEnable readers). Fuse pickup radius 1.8 m. Gas tests need ceiling slab y≈4.
- T22 ✓ Chamber 1 (Chamber1Builder.Build), suite 39/39. **CHAMBER PATTERN (T23–T26 copy Chamber1Builder.cs + Chamber1Tests.cs):**
  1. root → WingAKit.Shell → set Checkpoint.ChamberIndex → WingAKit.Place<T>(prefab, root, localPos, yaw, PLAN name) → SetValue/SetRef → gates, cables, signs → SavePrefab.
  2. ExitDoor returns "ExitDoor": rename to Door_N. Gate(..., door, lamp) takes ISignalConsumers. Cable points are (x, z).
  3. Signs: no Sign prefab; Chamber1Builder has private PlaceSign(SM_Sign_*.fbx) → promote to WingAKit.PlaceSign when reused.
  4. Tests: CreateWithPrefabPlayer(40f), chamber under _room.Root, ChamberManager on inactive GO with slots via reflection (slot N real + slot N+1 dummy), dummy Checkpoint at next origin, Teleport to CurrentSpawnWorld, wait 0.4 s. Run with --filter ChamberN.
  5. Screenshots: LookDev in play mode, destroy Divider + Shell_Root, hide Shell/Wall_South for gameplay shot; top-down Euler(90,180,0) at y=22.
- T23 ✓ Chamber 2 (Chamber2Builder.Build). WingAKit.PlaceSign is public now. Capture tests: add --include-explicit true --filter Capture_TNN. LEAD NOTE for T33: C2 south half is bare floor — dressing should add interest there (props against walls, floor markings).
- T24 ✓ Chamber 3, suite 45/45. Gas FlyTo feet y 2.8 via vents; lever target x 3.6 (tolerance). LEAD NOTE for T34: from C3 south half, the north-half puzzle (fan/lever) is hidden behind the 4 m divider — check camera/readability; consider glass panels or higher pitch.
- T25 ✓ Chamber 4, suite 49/49. BUGFIX PlayerCarry._pickupHits 8→32 (walls saturated the overlap buffer). ResetCurrentChamber instantiates at scene root → reset tests must destroy it in TearDown. Heater trigger height 0.5.
- T26 ✓ Chamber 5 Junction, suite 53/53, both solution orders + needs-all-three. Lamps tinted per source. Gas pinned under fan → escape = shift to Solid (no soft-lock).
  - LEAD PUNCH LIST: (f) Switch(Gas) sometimes refused 1–2 frames after Liquid stops near slot (fit check grazes floor) — for real players add input buffering (queue the switch for ~0.25 s and retry) in PlayerStateMachine; (g) camera can't see north halves of C3/C5 from the yard (T34).
- T27 ✓ Chamber 6 Exit (Chamber6Builder.Build). End-wall WallLights deferred to T33.
- T28 ✓ Wing_A scene (WingASceneBuilder.Build), Build Settings: Wing_A 0, JunctionRoom 1. Occluder fade works. simulate_key digits unreliable (use Digit1 down/up across frames or eval TrySwitch). M3 COMPLETE.
- T29 ✓ StateTransitionFx (burst, ring, squash, FOV kick, vignette pulse on forced, refuse shake, land dust, death/respawn), suite 56/56. T31 must add SFX hooks to StateTransitionFx; T32 HUD subscribes SwitchRefused/Died.
- T30 ✓ PuzzleFeedback + DoorHeadLamps, suite 58/58. Puzzle FBX materials remapped to library (crate now red-orange — lead accepted). SFX hook point: PuzzleFeedback.Kind switch handlers.
  - LEAD PUNCH LIST: (h) fan Streaks particles read as blocky grey rectangles — use T_Streak additive, thinner, tinted violet; (i) skipped 6.3 items: door camera thud, rail-clamp clunk, checkpoint floor chevron.
- T31 ✓ SfxPlayer (synth, 32 kHz, pooled), PlayerAudio, hooks in StateTransitionFx/PuzzleFeedback, suite 60/60. Sounds untested by ear — user should tune levels in SfxPlayer Finish(...,level).
- T32 ✓ HUD (HudBuilder, StateHud, uGUI overlay), suite 61/61. Overlay UI capture: ScreenCapture.CaptureScreenshotAsTexture. `test status` can return stale "completed" — check duration changes.
  - [RESOLVED in T35] KNOWN TEST ISSUE: loading Wing_A mid-suite breaks later fixtures (order-dependent); currently dodged by naming fixture WingAHudTests to sort last. Proper fix: tests that load Wing_A must unload it / restore an empty scene in TearDown.
  - LEAD PUNCH LIST: (j) HUD inactive chip alpha 0.35 → 0.5 for legibility.
- T33 ✓ Dressing (ChamberDressing.Apply, prop prefabs), suite 62/62. M_Screen dimmed. LEAD: approved — chambers now read as a lived-in lab.
- T34 ✓ Observation fade (6 look-ahead casts) + chamber framing (north bias + FOV boost in south part), ChamberManager.TryGetCurrentFrame. Tests that teleport must call SetCurrent(i) first (framing keys off CurrentIndex). M4 COMPLETE.
  - LEAD PUNCH LIST: (k) at every chamber spawn the PREVIOUS door frame + its door-head lamps (Puzzle layer, not in fade mask) draw over the player — fade the previous door/lamps (add its renderers to the occluder fade, e.g. a "FadeWithEnvironment" marker) and make door-head lamp discs smaller/less bright; (l) C3 lever hidden behind Fan_3 at spawn (fan is Puzzle layer) — consider fading fan housing too.
  - [RESOLVED in T35] FLAKY: SystemsTests.ResetRestoresMovedCrateAndDropsHeldObject (crate pos 0.096 vs tol 0.05) fails in full runs, passes alone.
- T35 ✓ ChamberRig + Routes, WingA_FullPlaythrough (~60 s, no teleports, 3/3), WingANegativeTests 10/10, SceneIsolation; full suite 73/73 ×2 (~9 min). Gas switch refused while pressed against glass (relates to punch item f).
- T36 ✓ Real-input smoke (Keyboard.current; queue events via InputSystem.QueueStateEvent for pressed keys). BUGFIX: slot spawnLocal was (0,0,0) → R/respawn fell through floor; now (0,0.1,-1.5). 55 final screenshots + CHECKLIST.md in Screenshots/WingA/final.
- T37a ✓ (verified after resume: suite 72/73, only the flaky reset test failed) — was PAUSED by lead (user needed the PC). P1–P6 implemented, before/after shots in Screenshots/WingA/T37/, but the final full-suite run was NOT confirmed. On resume: review T37/ shots, run the full PlayMode suite, fix any failures, then mark ✓.
- NEXT after T37a: character-feel milestone per Docs/CHARACTER_PLAN.md (Fable). It replaces T37b P7–P12.
## Character milestone (Docs/CHARACTER_PLAN.md) log
- C03 ✓ Robot_Rigged.fbx (23 bones, 1.65 m, robot_rig.blend is the source). Arm joints at z 1.037. Eye bones EyeL/EyeR non-deform at (±0.091,−0.195,1.444) Blender coords. Keep crouch depth < 0.35 m. LEAD WATCH: shoulder-top slivers when arms lowered — evaluate at gameplay distance in C10; fix weights if visible.
- C06 ✓ texture_0_noeyes.png (dark visor #0E2F50), robot_eye_anchors.json; eye centres within 0.015 m of C03 bones (no offset needed in C16).
- C11 ✓ Robot@Morph_Melt/Puff/Rise/Condense (10 frames) + Carry_Hold (2) in Assets/Animations/Robot; build_robot_clips.py runs twice (2nd with STAGE='export'). Carry hand targets (±0.14,−0.25,0.985). Blender re-import shows 1–10 offset; C12 must check clip length/first frame in Unity. Lead approved strips.
- C18 ✓ Robot@Idle_Fidget (60f) + Robot@Refuse (9f); first/last = neutral. Blender lane DONE for this milestone.
- C01 ✓ FrameStrip.cs + CharacterStripTests (explicit; run with --include-explicit true --filter Strip_C01...). Gameplay crops anchor +0.8 m above feet; push strips side cam at 6.5 m. SystemsTests hardened (leak guard). Suite 73/73 ×2. Punch: a gas-tank prop covers the robot in the first push cells.
- C02 ✓ suite 77/77 - Push. New PushAssist (Visual_Solid): spherecast sensing, Brace/Effort/Reach. Hand IK is NOT Mecanim IK: Mecanim's hand goals would not bring the robot's arms below ~1.4 m, so SolidVisualController.LateUpdate does spine lean + an analytic two-bone arm solve (SolveArm) after the Animator; fingers axis/palm axis per hand are serialized (handFingerL/R = +X, handPalmL/R = +Y). Mask_Arms (arms, fingers, hand-IK flags) + layers Arms/Carry (CarryHold = Push01_Brace until C12; weight 1 while carrying). Controller has PushEffort, LocoRate, no Push state. Cadence: crate speed <= 3.2 m/s -> Walk clip x v/2; faster -> Speed = crate speed (run blend). MEASURED: Crate_1 accelerates 0 -> 4.5 m/s (0.5 s) -> 5.57 (1.0 s) -> steady 5.70 m/s (1.4-1.8 s) then hits the rail end (~1.8 s). Strip cam moved: PushCam now at height 2.6, fov 26 (gas tank no longer hides the robot); extra PushHands strip. Tests: PushTests (4 + 2 explicit diags). T14 AnimatorTests push log no longer reads the Push state. Strips: Screenshots/Character/C02.

- C02 ✓ (lead approved strips) PushAssist + analytic two-bone arm solve in SolidVisualController.LateUpdate (Mecanim hand IK couldn't reach low targets; still used for carry). Push state removed; layers Arms/Carry; Push01_Brace/Drive clips; CarryHold temporarily = Brace clip until C12. Suite 77/77.
  - LEAD ISSUE → C04: crate pushed at 5.7 m/s (near sprint) feels weightless. Cap Solid move speed while PushAssist.Effort > 0.5 to ~2.0 m/s (accel ~6 m/s²), so push reads heavy and the Walk clip cadence matches. Adjust any test waits that assumed fast pushes (chamber routes, PushTests), don't loosen assertions.
