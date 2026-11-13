# T37 punch list (lead-written)

Apply fixes in builders and scripts, never by hand-editing generated prefabs or scenes. Rebuild in this order: materials → kit prefabs → puzzle prefabs → player → chambers → scene. For each fix, save a before and after screenshot to `Screenshots/WingA/T37/<id>_before|after.png` (gameplay camera, Wing_A). The full PlayMode suite must stay green.

## T37a: camera, readability and visuals

| ID | Object | Problem | Change |
|---|---|---|---|
| P1 | Previous chamber's BlastDoor + DoorHeadLamps | At every chamber spawn (C2–C6) the previous door frame and the mint lamp discs draw over the player. They are on the Puzzle layer, so `CameraOccluderFade` ignores them. | Add a marker component (`FadeWithEnvironment`) that `CameraOccluderFade` also fades, using the same rules and alpha. Put it on BlastDoor (frame and panel) and DoorHeadLamps. Shrink the lamp discs about 40 % and lower their emission so they read as indicators, not orbs. |
| P2 | `CeilingFan` (C3, C5) | The C3 lever is hidden behind `Fan_3` at spawn and at the lever. In C5 the player is hidden behind the fan housing at (0, −57). | Put `FadeWithEnvironment` on the fan Housing and Blades. Include them in the observation casts as well as the player cast. |
| P3 | `CeilingFan` running vs off | A still shows no difference between on and off. Streaks render as blocky grey rectangles. | Streaks: `M_Particle_Streak` (additive, `T_Streak`), violet `#B07CFF`, thin (width ≤ 0.06), stretched-billboard downward, rate about 30. Housing accent band: emission on (×1.5) while running, off when stopped. |
| P4 | HUD inactive chips | LIQUID/GAS are nearly unreadable on bright walls. | Inactive alpha 0.35 → 0.55. Light text (#E6EBF0) with a 1 px dark outline/shadow. Add a subtle dark backplate (#0C1016 at 60 %) behind the chip row. |
| P5 | Colour audit | Lamps 5A/5C read yellow/pink, not orange/violet (emission saturates). Exit-door chevrons are orange, which is the Solid accent, so the door reads as a Solid object. | Lamps: lower the emission multiplier until the hue holds, and check in a screenshot. Blast-door chevrons: yellow/black `M_Hazard`, not `M_AccentSolid`. Rebuild the door material in the builder (FBX remap or override). |
| P6 | Void below / around rooms | Large black void at the sides of the frame with visible concentric banding. | Enable camera Dithering (URP camera data). Make sure the LightingRig void plane is under the whole wing (scale to cover z 0…−70) and uses `M_Void` #0C1016, which matches the clear colour and fog. |

## T37b: player and animation

| ID | Object | Problem | Change |
|---|---|---|---|
| P7 | PickUp clip | The pickup plays for about 3.8 s and feels sluggish. | Trim the clip (importer first/last frame) so the bend-grab-rise reads in ≤ 1.0 s at the controller's speed. Transition out at about 0.9 normalised. |
| P8 | Push pose | Hands are not on the crate in the push shots. | Make the Push state show both hands on the crate face: check clip timing/loop, and use hand IK to the crate face points while pushing if needed. Capture a side shot. |
| P9 | Solid idle | Odd mid-stride pose about 1 s after spawn. | Make sure Locomotion at Speed 0 blends fully to Idle (threshold, damping and blend tree child at 0 = Idle01). Capture an idle shot 1.5 s after spawn. |
| P10 | Gas puffs | Hard "soap bubble" sphere edges. | Fade puff alpha at the silhouette (fresnel-style: an unlit transparent shader or Shader Graph with rim-to-transparent). Simpler alternative: shrink the puff meshes and let the soft `Mist` particles carry the volume. Pick whichever looks better in a close and a gameplay shot. |
| P11 | Player readability | The robot is not the brightest non-emissive object, and the contact shadow is faint. | Add a soft blob-shadow quad under the player (`T_SoftCircle`, dark, alpha about 0.45, projected to the floor by raycast, in all states). Add slight emission (white ×0.15) to `M_Robot` so it pops against white walls. |
| P12 | State-switch input | Switching is sometimes refused for 1–2 frames (Liquid stopping near a slot, Gas against glass). Real players experience this as eaten input. | In `PlayerStateMachine`, buffer a refused manual switch request and retry each FixedUpdate for up to 0.25 s before raising `SwitchRefused`. Forced switches are unchanged. Add a test. |
