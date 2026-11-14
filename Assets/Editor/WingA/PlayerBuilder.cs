using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Stateless.Player;
using Stateless.FX;

namespace Stateless.EditorTools
{
    public static class PlayerBuilder
    {
        public const string RobotFbx = "Assets/Art/Models/Robot/Robot_Rigged.fbx";   // C10: 23-bone re-rig (CHARACTER_PLAN 6.1)
        public const string RobotTex = "Assets/Art/Models/Robot/Textures/texture_0.png";
        public const string RobotMat = "Assets/Art/Materials/M_Robot.mat";
        public const string VisualPrefab = "Assets/Prefabs/Player/Visual_Solid_Robot.prefab";
        const float TargetHeight = 1.65f;
        public const string RobotNoEyesTex = "Assets/Art/Models/Robot/Textures/texture_0_noeyes.png";
        public const bool UseNoEyesTexture = true;   // C10 visor decision (see AGENT_NOTES C10)
        public const string ControllerPath = "Assets/Animators/PlayerRobot_Wing.controller";
        const string KI = "Assets/Kevin Iglesias/Human Animations/Animations/Male/";
        const string PickUpFbx = "Assets/Animations/Generated/HumanM@PickUp01.fbx";
        const string PushFbx = "Assets/Animations/Generated/HumanM@Push01.fbx";

        static AnimationClip Clip(string fbx)
        {
            return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
                .First(c => !c.name.StartsWith("__preview__"));
        }

        static AnimationClip Clip(string fbx, string name)
        {
            return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().First(c => c.name == name);
        }

        const string ArmsMaskPath = "Assets/Animators/Mask_Arms.mask";

        /// <summary>Splits HumanM@Push01.fbx into Push01_Brace (frames 22-24) and Push01_Drive (51-151), both looping (CHARACTER_PLAN 4.1).</summary>
        static void ConfigurePushImport()
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(PushFbx);
            var def = imp.defaultClipAnimations[0];
            ModelImporterClipAnimation Make(string name, float a, float b)
            {
                return new ModelImporterClipAnimation
                {
                    name = name, takeName = def.takeName, firstFrame = a, lastFrame = b,
                    loopTime = true, loopPose = true,
                    lockRootRotation = true, lockRootHeightY = true, lockRootPositionXZ = false,
                    keepOriginalOrientation = def.keepOriginalOrientation, keepOriginalPositionY = def.keepOriginalPositionY,
                    keepOriginalPositionXZ = def.keepOriginalPositionXZ,
                    rotationOffset = def.rotationOffset, heightOffset = def.heightOffset,
                    wrapMode = WrapMode.Loop
                };
            }
            imp.clipAnimations = new[] { Make("Push01_Brace", 22, 24), Make("Push01_Drive", 51, 151) };
            imp.SaveAndReimport();
        }

        static AvatarMask BuildArmsMask()
        {
            AssetDatabase.DeleteAsset(ArmsMaskPath);
            var m = new AvatarMask();
            foreach (AvatarMaskBodyPart part in System.Enum.GetValues(typeof(AvatarMaskBodyPart)))
            {
                if (part == AvatarMaskBodyPart.LastBodyPart) continue;
                bool on = part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                          || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers
                          || part == AvatarMaskBodyPart.LeftHandIK || part == AvatarMaskBodyPart.RightHandIK;
                m.SetHumanoidBodyPartActive(part, on);
            }
            AssetDatabase.CreateAsset(m, ArmsMaskPath);
            return m;
        }

        static void ConfigurePickUpImport()
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(PickUpFbx);
            var clips = imp.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = "PickUp01";
                c.firstFrame = 26; c.lastFrame = 72;   // CHARACTER_PLAN 4.2: 1.53 s, played at speed 2.0
                c.loopTime = false; c.loopPose = false;
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
            }
            imp.clipAnimations = clips;
            imp.SaveAndReimport();
        }


        public static readonly string[] RobotClipNames = { "Morph_Melt", "Morph_Puff", "Morph_Rise", "Morph_Condense", "Carry_Hold", "Idle_Fidget", "Refuse" };
        public static string RobotClipFbx(string name) { return "Assets/Animations/Robot/Robot@" + name + ".fbx"; }

        /// <summary>C12: import settings of Assets/Animations/Robot/Robot@*.fbx (CHARACTER_PLAN 5.8): Humanoid, avatar copied from Robot_Rigged.fbx, clip named after the part following '@', no loop, root baked.</summary>
        [MenuItem("Stateless/Build/Robot Clip Import Settings")]
        public static void ConfigureRobotClips()
        {
            var avatar = AssetDatabase.LoadAllAssetsAtPath(RobotFbx).OfType<Avatar>().FirstOrDefault();
            if (avatar == null) throw new System.InvalidOperationException("No avatar in " + RobotFbx);
            foreach (var n in RobotClipNames)
            {
                string path = RobotClipFbx(n);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                imp.globalScale = 1f; imp.useFileScale = true;
                imp.animationType = ModelImporterAnimationType.Human;
                // C12 deviation: CopyFromOther from Robot_Rigged fails ("Parent for 'Hips' differs ... 'Robot@X' was found instead of 'Armature'"
                // - the clip FBX has the armature as its root), so each clip builds its own Humanoid avatar (same bone names -> same muscle mapping).
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.importAnimation = true;
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.SaveAndReimport();
                var defs = imp.defaultClipAnimations;
                foreach (var c in defs)
                {
                    c.name = n; c.loopTime = n == "Carry_Hold"; c.loopPose = n == "Carry_Hold";
                    c.lockRootRotation = true; c.lockRootHeightY = true; c.lockRootPositionXZ = true;
                    c.keepOriginalOrientation = true; c.keepOriginalPositionY = true; c.keepOriginalPositionXZ = true;
                    c.wrapMode = WrapMode.Once;
                }
                imp.clipAnimations = defs;
                imp.SaveAndReimport();
            }
        }

        static AnimationClip RobotClip(string name)
        {
            return AssetDatabase.LoadAllAssetsAtPath(RobotClipFbx(name)).OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
        }

        static AnimatorStateTransition T(AnimatorState from, AnimatorState to, float dur, bool exitTime = false, float exitAt = 0f)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = exitTime; t.exitTime = exitAt; t.duration = dur; t.hasFixedDuration = true;
            t.interruptionSource = TransitionInterruptionSource.None;
            return t;
        }

        [MenuItem("Stateless/Build/Robot Animator Controller")]
        public static void BuildController()
        {
            ConfigurePickUpImport();
            ConfigurePushImport();
            ConfigureRobotClips();
            System.IO.Directory.CreateDirectory("Assets/Animators");
            AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("VerticalSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Land", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Pushing", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Carrying", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("PickUp", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("PushEffort", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("LocoRate", AnimatorControllerParameterType.Float);
            { var ps = ctrl.parameters; for (int i = 0; i < ps.Length; i++) if (ps[i].name == "LocoRate") ps[i].defaultFloat = 1f; ctrl.parameters = ps; }

            var sm = ctrl.layers[0].stateMachine;
            foreach (var st in sm.states.ToArray()) sm.RemoveState(st.state);

            // Blend tree. timeScale per child tunes cadence so feet do not slide at the blend thresholds
            // (clips are in-place; natural speeds estimated from stride cycle length / loop duration).
            var loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip(KI + "Idles/HumanM@Idle01.fbx"), 0f);
            tree.AddChild(Clip(KI + "Movement/Walk/HumanM@Walk01_Forward.fbx"), 2.0f);
            tree.AddChild(Clip(KI + "Movement/Run/HumanM@Run01_Forward.fbx"), 5.5f);
            tree.AddChild(Clip(KI + "Movement/Run/HumanM@Run01_Forward.fbx"), 9.0f);   // C12: Run clip (not Sprint) at top speed: Sprint leaned 35-40 deg with very wide strides
            var ch = tree.children;
            ch[1].timeScale = WalkScale; ch[2].timeScale = RunScale; ch[3].timeScale = SprintScale;
            tree.children = ch;
            sm.defaultState = sm.states.First(x => x.state.name == "Locomotion").state;

            var jump = sm.AddState("JumpBegin"); jump.motion = Clip(KI + "Movement/Jump/HumanM@Jump01 - Begin.fbx"); jump.speed = 1.5f;
            var fall = sm.AddState("Fall"); fall.motion = Clip(KI + "Movement/Jump/HumanM@Fall01.fbx");
            var land = sm.AddState("Land"); land.motion = Clip(KI + "Movement/Jump/HumanM@Jump01 - Land.fbx"); land.speed = 1.4f;
            // C12: the squat-and-reach is posed in SolidVisualController.LateUpdate (the KI clip folds the torso past horizontal), so the state plays a
            // standing pose (Idle01 at speed 3 -> exit at 0.72 = 0.65 s) and exists for timing / transitions only.
            var pick = sm.AddState("PickUp"); pick.motion = Clip(KI + "Idles/HumanM@Idle01.fbx"); pick.speed = 3.0f;

            var t = T(loco, jump, 0.05f); t.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            t = T(loco, fall, 0.10f); t.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded"); t.AddCondition(AnimatorConditionMode.Less, -2f, "VerticalSpeed");
            loco.speedParameterActive = true; loco.speedParameter = "LocoRate";

            t = T(jump, fall, 0.08f, true, 0.9f);
            // Grounded can still read true on the frame the jump triggers; require the body to have stopped rising.
            t = T(jump, land, 0.05f); t.AddCondition(AnimatorConditionMode.If, 0, "Grounded"); t.AddCondition(AnimatorConditionMode.Less, 0.5f, "VerticalSpeed");
            t = T(fall, land, 0.05f); t.AddCondition(AnimatorConditionMode.If, 0, "Grounded");

            t = T(land, loco, 0.12f); t.AddCondition(AnimatorConditionMode.Greater, 0.5f, "Speed");
            t = T(land, loco, 0.12f, true, 0.7f);

            t = sm.AddAnyStateTransition(pick);
            t.hasExitTime = false; t.duration = 0.08f; t.hasFixedDuration = true; t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0, "PickUp");
            T(pick, loco, 0.10f, true, 0.72f);

            // Layers 1 (Arms) and 2 (Carry): arms-only override layers, weight driven from SolidVisualController.
            var mask = BuildArmsMask();
            ctrl.AddLayer("Arms");
            ctrl.AddLayer("Carry");
            var layers = ctrl.layers;
            layers[0].iKPass = true;
            for (int li = 1; li <= 2; li++)
            {
                layers[li].avatarMask = mask;
                layers[li].blendingMode = AnimatorLayerBlendingMode.Override;
                layers[li].defaultWeight = 0f;
            }
            ctrl.layers = layers;
            var armsSm = layers[1].stateMachine;
            var pushArms = armsSm.AddState("PushArms");
            var bt = new BlendTree { name = "PushArms", blendType = BlendTreeType.Simple1D, blendParameter = "PushEffort", useAutomaticThresholds = false };
            AssetDatabase.AddObjectToAsset(bt, ctrl);
            bt.AddChild(Clip(PushFbx, "Push01_Brace"), 0f);
            bt.AddChild(Clip(PushFbx, "Push01_Drive"), 1f);
            pushArms.motion = bt;
            armsSm.defaultState = pushArms;
            var carrySm = layers[2].stateMachine;
            var hold = carrySm.AddState("CarryHold");
            hold.motion = RobotClip("Carry_Hold") ?? Clip(PushFbx, "Push01_Brace");   // C12: Carry_Hold (Brace only if the clip is missing)
            carrySm.defaultState = hold;

            // C12: morph / fidget / refuse states on the base layer. Entered only from script (CrossFadeInFixedTime); a missing clip means no state.
            var fallSt = fall;
            foreach (var mn in new[] { "Morph_Melt", "Morph_Puff", "Morph_Rise", "Morph_Condense", "Idle_Fidget", "Refuse" })
            {
                var mc = RobotClip(mn);
                if (mc == null) continue;
                var st = sm.AddState(mn); st.motion = mc;
                if (mn == "Morph_Rise" || mn == "Morph_Condense")
                {
                    // Exit at 0.85 (not 1.0, deviation): the clips start 70/90 ms into the 300 ms morph, so exit 1.0 + 0.08 s would put Locomotion at ~0.45-0.47 s.
                    st.speed = 1.5f;   // C20: knees/arms recover faster, the clip is neutral by ~270 ms so the end of the 300 ms morph reads as idle (exit time is normalised, so Locomotion arrives earlier)
                    var tf = T(st, fall, 0.08f, true, 0.85f); tf.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
                    T(st, loco, 0.08f, true, 0.85f);
                }
                else if (mn == "Idle_Fidget")
                {
                    var ti = T(st, loco, 0.15f); ti.AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
                    T(st, loco, 0.15f, true, 0.95f);
                }
                else if (mn == "Refuse") T(st, loco, 0.08f, true, 0.9f);
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
        }

        public const float ModelScale = 1f;   // one uniform constant, corrected from the side screenshot if idle height is off
        public const float WalkScale = 1.4f, RunScale = 1.6f, SprintScale = 1.6f * 9f / 5.5f;   // Run clip at 9 m/s: cadence scaled with ground speed (stride constant)

        /// <summary>
        /// C10: import settings of Robot_Rigged.fbx, set only through the ModelImporter API so they are reproducible:
        /// Humanoid, avatar created from this model, no animation import, no material import.
        /// </summary>
        [MenuItem("Stateless/Build/Robot Import Settings")]
        public static void ConfigureRobotModel()
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(RobotFbx);
            if (imp == null) throw new System.InvalidOperationException("Missing " + RobotFbx);
            imp.globalScale = 1f;
            imp.useFileScale = true;
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.importAnimation = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.optimizeGameObjects = false;
            imp.SaveAndReimport();
        }

        [MenuItem("Stateless/Build/Robot Visual")]
        public static void BuildSolidVisual()
        {
            // Material
            ConfigureRobotModel();
            var mat = AssetDatabase.LoadAssetAtPath<Material>(RobotMat);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(UseNoEyesTexture ? RobotNoEyesTex : RobotTex);
            var morphShader = Shader.Find("Stateless/RobotMorph");   // C07
            if (morphShader == null) throw new System.InvalidOperationException("Shader Stateless/RobotMorph not found");
            if (mat.shader != morphShader) mat.shader = morphShader;
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.6f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetColor("_EmissionColor", new Color(0.15f, 0.15f, 0.15f, 1f));   // P11: brightest non-emissive thing
            mat.SetFloat("_MorphHeight", 1.65f);
            mat.SetFloat("_Dissolve", 0f); mat.SetFloat("_DissolveAxis", 0f); mat.SetFloat("_Sag", 0f); mat.SetFloat("_Puff", 0f);
            mat.SetVector("_MorphScale", new Vector4(1f, 1f, 1f, 0f)); mat.SetFloat("_TintAmount", 0f);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);

            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(RobotFbx);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(RobotFbx).OfType<Avatar>().First();

            var root = new GameObject("Visual_Solid");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            model.name = "Robot";
            model.transform.SetParent(root.transform, false);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }

            // C10: Robot_Rigged.fbx is authored at 1.65 m with its soles at z = 0 (CHARACTER_PLAN 6.1): scale 1, origin 0.
            model.transform.localScale = Vector3.one * ModelScale;
            model.transform.localPosition = Vector3.zero;

            var anim = root.AddComponent<Animator>();
            anim.avatar = avatar;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            root.AddComponent<SolidVisualController>();
            root.AddComponent<PushAssist>();

            var head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) head = model.transform;
            var lg = new GameObject("VisorGlow");
            lg.transform.SetParent(head, false);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            ColorUtility.TryParseHtmlString("#39E6FF", out var c);
            l.color = c; l.intensity = 1.5f; l.range = 1.5f; l.shadows = LightShadows.None;

            System.IO.Directory.CreateDirectory("Assets/Prefabs/Player");
            PrefabUtility.SaveAsPrefabAsset(root, VisualPrefab);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
        }

        public const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        const string LiquidMesh = "Assets/Art/Kit/VFX/SM_LiquidBlob.fbx";

        public const string LiquidDomePath = "Assets/Art/Models/Generated/LiquidDome.asset";

        /// <summary>
        /// C09: smooth procedural dome for the Liquid blob (48 radial segments x 16 rings). Same footprint (0.9 m), height (0.28 m) and pivot
        /// (bottom centre) as SM_LiquidBlob; analytic ellipsoid normals, UVs = planar from above.
        /// </summary>
        public static Mesh BuildLiquidDome()
        {
            const int seg = 48, rings = 16; const float R = 0.45f, H = 0.28f;
            var verts = new System.Collections.Generic.List<Vector3>();
            var nrms = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            for (int r = 0; r <= rings; r++)
            {
                float th = (r / (float)rings) * Mathf.PI * 0.5f;   // 0 = rim at the floor, 90 deg = apex
                float rr = R * Mathf.Cos(th), y = H * Mathf.Sin(th);
                for (int i = 0; i <= seg; i++)
                {
                    float ph = i / (float)seg * Mathf.PI * 2f;
                    float x = Mathf.Cos(ph) * rr, z = Mathf.Sin(ph) * rr;
                    verts.Add(new Vector3(x, y, z));
                    nrms.Add(new Vector3(x / (R * R), y / (H * H), z / (R * R)).normalized);
                    uvs.Add(new Vector2(0.5f + x / (2f * R), 0.5f + z / (2f * R)));
                }
            }
            var tris = new System.Collections.Generic.List<int>();
            int row = seg + 1;
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < seg; i++)
                {
                    int a = r * row + i, b = a + 1, c = a + row, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);   // verified in the strips: this order faces outward (the other order showed only the far inside wall)
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(LiquidDomePath);
            bool isNew = mesh == null;
            if (isNew) { mesh = new Mesh(); mesh.name = "LiquidDome"; } else mesh.Clear();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetNormals(nrms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            if (isNew)
            {
                System.IO.Directory.CreateDirectory("Assets/Art/Models/Generated");
                AssetDatabase.CreateAsset(mesh, LiquidDomePath);
            }
            else EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        static Mesh LoadMesh(string fbx)
        {
            return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().First();
        }

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        [MenuItem("Stateless/Build/Player Prefab")]
        public static void BuildPlayer()
        {
            System.IO.Directory.CreateDirectory("Assets/Prefabs/Player");
            var root = new GameObject("Player");
            root.layer = 6;
            root.tag = "Player";
            root.AddComponent<Rigidbody>();
            root.AddComponent<CapsuleCollider>();
            var sm = root.AddComponent<PlayerStateMachine>();
            root.AddComponent<PlayerMotor>();
            var carry = root.AddComponent<PlayerCarry>();
            root.AddComponent<PlayerRespawn>();
            root.AddComponent<Stateless.FX.PlayerAudio>();

            // Tuning = PlayerStateMachine code defaults, except liquid radius 0.30 / height 0.60.
            var so = new SerializedObject(sm);
            so.FindProperty("liquid.colliderRadius").floatValue = 0.30f;
            so.FindProperty("liquid.colliderHeight").floatValue = 0.60f;
            so.ApplyModifiedPropertiesWithoutUndo();
            var cso = new SerializedObject(carry);
            cso.FindProperty("liquidHeightOffset").floatValue = 0.35f;
            cso.ApplyModifiedPropertiesWithoutUndo();

            // Solid
            var solid = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VisualPrefab));
            solid.name = "Visual_Solid";
            solid.transform.SetParent(root.transform, false);

            // Liquid
            var liquid = new GameObject("Visual_Liquid");
            liquid.transform.SetParent(root.transform, false);
            var blob = new GameObject("Blob");
            blob.transform.SetParent(liquid.transform, false);
            blob.AddComponent<MeshFilter>().sharedMesh = BuildLiquidDome();   // C09: smooth dome (was SM_LiquidBlob.fbx)
            var br = blob.AddComponent<MeshRenderer>();
            br.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_PlayerLiquid.mat");
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lv = liquid.AddComponent<LiquidVisual>();
            WingAKit.SetRef(lv, "blob", blob.transform);
            SetupDrips(liquid);
            // Idle blorp bubble (C08): a separate child so LiquidVisual can Emit(1) at the blob's top.
            var bubbleGo = new GameObject("Bubble");
            bubbleGo.transform.SetParent(liquid.transform, false);
            WingAKit.SetRef(lv, "bubble", SetupBubble(bubbleGo));

            // Gas
            var gas = new GameObject("Visual_Gas");
            gas.transform.SetParent(root.transform, false);
            BuildGasCloud(gas);   // C13: Cloud pivot with Body / Wisps / Core / Motes / CoreLight (no puff meshes, no GasPuffVisual)

            var eyesComp = BuildEyes(root);   // C16: one Eyes object under the Player root (not under any Visual_*)

            var fx = new GameObject("FX");
            fx.transform.SetParent(root.transform, false);
            SetupTransitionFx(root, fx);
            BuildGroundShadow(fx);   // C17: FX/Shadow contact-shadow quad

            // Morph framework (C05): PlayerMorph owns the visual roots; the form visuals take poses from it.
            var robotForm = solid.AddComponent<RobotFormVisual>();
            var gasCloud = gas.AddComponent<GasCloudVisual>();
            var morph = root.AddComponent<PlayerMorph>();
            WingAKit.SetRef(morph, "robot", robotForm);
            WingAKit.SetRef(morph, "liquid", lv);
            WingAKit.SetRef(morph, "gas", gasCloud);
            WingAKit.SetRef(morph, "burst", fx.GetComponent<ParticleSystem>());
            WingAKit.SetRef(morph, "particles", SetupMorphParticles(fx));
            WingAKit.SetRef(morph, "eyes", eyesComp);

            WingAKit.SetRef(sm, "visualSolid", solid);
            WingAKit.SetRef(sm, "visualLiquid", liquid);
            WingAKit.SetRef(sm, "visualGas", gas);

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
        }

        public const string ShadowMatPath = "Assets/Art/Materials/M_PlayerShadow.mat";

        /// <summary>C17: M_PlayerShadow = URP Particles/Unlit, T_SoftCircle, black, alpha-blended, no ZWrite, double sided.</summary>
        public static Material BuildShadowMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) throw new System.InvalidOperationException("Shader not found: Universal Render Pipeline/Particles/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(ShadowMatPath);
            if (mat == null) { mat = new Material(shader) { name = "M_PlayerShadow" }; AssetDatabase.CreateAsset(mat, ShadowMatPath); }
            else mat.shader = shader;
            if (AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/T_ShadowDisc.png") == null) VfxTextureBuilder.WriteShadowDisc();
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/T_ShadowDisc.png"));   // C17 deviation: plan says T_SoftCircle (too faint, see AGENT_NOTES)
            mat.SetColor("_BaseColor", new Color(0f, 0f, 0f, PlayerGroundShadow.BaseAlpha));
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0f, 0f, 0f, PlayerGroundShadow.BaseAlpha));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        /// <summary>C17: child FX/Shadow, a unit quad with PlayerGroundShadow (sortingOrder -5: drawn before every other transparent player effect).</summary>
        static void BuildGroundShadow(GameObject fx)
        {
            var go = new GameObject("Shadow");
            go.transform.SetParent(fx.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = BuildShadowMaterial();
            mr.sortingOrder = -5;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            var comp = go.AddComponent<PlayerGroundShadow>();
            WingAKit.SetRef(comp, "quad", mr);
        }

        public const string EyesMatPath = "Assets/Art/Materials/M_PlayerEyes.mat";

        /// <summary>C16: M_PlayerEyes (Stateless/PlayerEyes, HDR #39E6FF x 3, dark backing #0B1020).</summary>
        public static Material BuildEyesMaterial()
        {
            var shader = Shader.Find("Stateless/PlayerEyes");
            if (shader == null) throw new System.InvalidOperationException("Shader Stateless/PlayerEyes not found");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(EyesMatPath);
            if (mat == null) { mat = new Material(shader) { name = "M_PlayerEyes" }; AssetDatabase.CreateAsset(mat, EyesMatPath); }
            else mat.shader = shader;
            Color eye = Hex("#39E6FF").linear * 3f; eye.a = 1f;
            mat.SetColor("_EyeColor", eye);
            mat.SetColor("_RimColor", Hex("#0B1020").linear);
            mat.SetFloat("_RimAlpha", 0f);
            mat.SetFloat("_Open", 1f);
            mat.SetFloat("_Glow", 1f);
            mat.SetVector("_Offset", Vector4.zero);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 20;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        /// <summary>C16: child `Eyes` (PlayerEyes) with the quads EyeL / EyeR. sortingOrder 2: the gas core is 1 (GasCloudVisual).</summary>
        static PlayerEyes BuildEyes(GameObject root)
        {
            var mat = BuildEyesMaterial();
            var eyes = new GameObject("Eyes");
            eyes.transform.SetParent(root.transform, false);
            var comp = eyes.AddComponent<PlayerEyes>();
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            Renderer[] r = new Renderer[2];
            string[] names = { "EyeL", "EyeR" };
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject(names[i]);
                go.transform.SetParent(eyes.transform, false);
                go.transform.localPosition = new Vector3(0f, 1.44f, 0.2f);
                go.transform.localScale = Vector3.one * 0.161f;
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingOrder = 2;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                r[i] = mr;
            }
            WingAKit.SetRef(comp, "eyeL", r[0]);
            WingAKit.SetRef(comp, "eyeR", r[1]);
            return comp;
        }

        /// <summary>C09: child FX/Morph with the seven pooled world-space systems (max 60 each).</summary>
        static MorphParticles SetupMorphParticles(GameObject fx)
        {
            var holder = new GameObject("Morph");
            holder.transform.SetParent(fx.transform, false);
            var mp = holder.AddComponent<MorphParticles>();
            const string M = "Assets/Art/Materials/";
            //            id            material            stretch grav  fadeIn  sizeCurve(end)
            MakeMorphSystem(holder, "Droplets",   M + "M_Particle_Soft.mat",   true,  1.3f, 0.02f, 0.15f);
            MakeMorphSystem(holder, "SplatDrops", M + "M_Particle_Soft.mat",   true,  1.6f, 0.02f, 0.15f);
            MakeMorphSystem(holder, "Steam",      M + "M_Particle_Soft.mat",   false, 0f,   0.25f, 1.6f);   // grows as it rises
            MakeMorphSystem(holder, "Bubbles",    M + "M_Particle_Ring.mat",   false, -0.2f, 0.1f, 1.2f);
            MakeMorphSystem(holder, "Sparks",     M + "M_Particle_Spark.mat",  true,  0.7f, 0.02f, 0.1f);
            MakeMorphSystem(holder, "Rain",       M + "M_Particle_Streak.mat", true,  0f,   0.05f, 1f);
            MakeMorphSystem(holder, "Dust",       M + "M_Particle_Soft.mat",   false, 0f,   0.2f, 1.8f);
            return mp;
        }

        static void MakeMorphSystem(GameObject parent, string id, string mat, bool stretch, float gravity, float fadeIn, float endSize)
        {
            var go = new GameObject(id);
            go.transform.SetParent(parent.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var rend = go.GetComponent<ParticleSystemRenderer>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f; main.loop = false; main.playOnAwake = false;
            main.startLifetime = 0.5f; main.startSpeed = 0f; main.startSize = 0.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;
            main.gravityModifier = gravity;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1f), new Keyframe(1, endSize)));
            if (id == "Droplets" || id == "SplatDrops" || id == "Sparks" || id == "Rain")
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1f), new Keyframe(0.6f, 0.8f), new Keyframe(1, 0.1f)));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, Mathf.Max(0.01f, fadeIn)), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            if (stretch)
            {
                rend.renderMode = ParticleSystemRenderMode.Stretch;
                rend.velocityScale = id == "Rain" ? 0.025f : 0.012f;   // C19a R1: rain 0.04 -> 0.025 (shorter)   // C15: rain 0.08 -> 0.04 (long bars read as light pillars)   // droplets: barely stretched so they read as teardrops, not lines
                rend.lengthScale = id == "Rain" ? 3f : 1.1f;   // C19a R1: with size 0.02 the streak is ~0.2 m long   // C15: rain 4 -> 2.5
            }
            else rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(mat);
        }

        static void SetupTransitionFx(GameObject root, GameObject fx)
        {
            var ps = fx.AddComponent<ParticleSystem>();
            var rend = fx.GetComponent<ParticleSystemRenderer>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f; main.loop = false; main.playOnAwake = false;
            main.startLifetime = 0.45f; main.startSpeed = 0f; main.startSize = 0.16f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 300;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0)));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Particle_Soft.mat");
            var fxc = root.AddComponent<Stateless.FX.StateTransitionFx>();
            WingAKit.SetRef(fxc, "burst", ps);
            WingAKit.SetRef(fxc, "ringMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Particle_Ring.mat"));
        }

        static void SetupDrips(GameObject go)
        {
            var ps = go.AddComponent<ParticleSystem>();
            var rend = go.GetComponent<ParticleSystemRenderer>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f; main.loop = true; main.playOnAwake = true;
            main.startLifetime = 0.5f;
            main.startSpeed = 0.15f;
            main.startSize = 0.16f;
            var c = Hex("#25C8F2"); c.a = 0.8f;
            main.startColor = c;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;
            var em = ps.emission; em.rateOverTime = 0f; em.rateOverDistance = 6f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.25f;
            sh.position = new Vector3(0f, 0.02f, 0f); sh.rotation = new Vector3(-90f, 0f, 0f);
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0)));
            rend.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            rend.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Particle_Soft.mat");
        }

        static ParticleSystem SetupBubble(GameObject go)
        {
            var ps = go.AddComponent<ParticleSystem>();
            var rend = go.GetComponent<ParticleSystemRenderer>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f; main.loop = false; main.playOnAwake = false;
            main.startLifetime = 0.5f;               // 0.4 m/s x 0.5 s = 0.2 m rise, then it pops
            main.startSpeed = 0f;
            main.startSize = 0.11f;
            var c = Hex("#D8FBFF"); c.a = 0.9f;
            main.startColor = c;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 4;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            // Grows for the first 85 % then bursts outward and vanishes (the pop).
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.85f, 1f), new Keyframe(0.93f, 1.5f), new Keyframe(1f, 0f)));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.9f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            // Velocity is set per Emit (rises with a slight deceleration).
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Particle_Ring.mat");
            return ps;
        }

        /// <summary>
        /// C13: the Gas cloud (CHARACTER_PLAN 2.5). Visual_Gas > Cloud (pivot at the cloud centre, y 0.5) > Body, Wisps, Core, Motes, CoreLight.
        /// GasCloudVisual finds the children by name.
        /// </summary>
        static void BuildGasCloud(GameObject gas)
        {
            const string M = "Assets/Art/Materials/";
            var cloud = new GameObject("Cloud");
            cloud.transform.SetParent(gas.transform, false);
            cloud.transform.localPosition = new Vector3(0f, GasCloudVisual.CenterY, 0f);

            var cloudMat = AssetDatabase.LoadAssetAtPath<Material>(M + "M_GasCloud.mat");
            var coreMat = AssetDatabase.LoadAssetAtPath<Material>(M + "M_GasCore.mat");
            var sparkMat = AssetDatabase.LoadAssetAtPath<Material>(M + "M_Particle_Spark.mat");
            if (cloudMat == null || coreMat == null) throw new System.InvalidOperationException("M_GasCloud / M_GasCore missing: run VfxTextureBuilder.Build() first");

            // ---- Body: local space, the soft violet mass ----
            {
                var go = new GameObject("Body"); go.transform.SetParent(cloud.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                var rend = go.GetComponent<ParticleSystemRenderer>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.duration = 1f; main.loop = true; main.playOnAwake = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.5f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(1.0f, 1.5f);   // E2: bigger puffs, the cloud must read 100-130 px wide at gameplay distance
                main.startColor = Color.white;
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.maxParticles = 40;
                var em = ps.emission; em.rateOverTime = 20f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.55f; sh.position = new Vector3(0f, 0f, 0f);
                sh.scale = new Vector3(1f, 0.7f, 1f);   // flattened so the lowest puffs do not slice into the floor (hard depth edge)
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = 0f; vel.y = 0f; vel.z = 0f;
                vel.orbitalY = 0.9f; vel.radial = -0.05f;
                var noise = ps.noise; noise.enabled = true; noise.scrollSpeed = 0.4f;
                noise.strength = 0.2f; noise.frequency = 1.1f;   // spec 0.18 / 0.5: at 0.5 the whole cloud drifted off the core as one lump
                var rot = ps.rotationOverLifetime; rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-25f * Mathf.Deg2Rad, 25f * Mathf.Deg2Rad);
                var sz = ps.sizeOverLifetime; sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.1f));
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Hex("#9B78FF"), 0f), new GradientColorKey(Hex("#5A2EC8"), 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.78f, 0.2f), new GradientAlphaKey(0.78f, 0.7f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var tsa = ps.textureSheetAnimation; tsa.enabled = true;
                tsa.numTilesX = 2; tsa.numTilesY = 2; tsa.animation = ParticleSystemAnimationType.WholeSheet;
                tsa.frameOverTime = 0f; tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f); tsa.cycleCount = 1;
                rend.sharedMaterial = cloudMat;
                rend.renderMode = ParticleSystemRenderMode.Billboard;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            // ---- Wisps: world space trail ----
            {
                var go = new GameObject("Wisps"); go.transform.SetParent(cloud.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                var rend = go.GetComponent<ParticleSystemRenderer>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.duration = 1f; main.loop = true; main.playOnAwake = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 0.9f);
                main.startSpeed = 0.1f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.40f, 0.70f);   // spec 0.30-0.50: bigger so the trail smears instead of reading as dots
                main.startColor = Color.white;
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 40;
                var em = ps.emission; em.rateOverTime = 6f; em.rateOverDistance = 8f;   // spec 5 per metre; denser so the puffs overlap
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.25f; sh.position = new Vector3(0f, -0.1f, 0f);
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = 0f; vel.y = 0.25f; vel.z = 0f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Hex("#B396FF"), 0f), new GradientColorKey(Hex("#6D44DD"), 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.38f, 0.25f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var sz = ps.sizeOverLifetime; sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.9f, 1f, 1.7f));
                var tsa = ps.textureSheetAnimation; tsa.enabled = true;
                tsa.numTilesX = 2; tsa.numTilesY = 2; tsa.animation = ParticleSystemAnimationType.WholeSheet;
                tsa.frameOverTime = 0f; tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f); tsa.cycleCount = 1;
                rend.sharedMaterial = cloudMat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            // ---- Core: additive billboard quad (GasCloudVisual billboards it per camera and pulses it) ----
            {
                var go = new GameObject("Core"); go.transform.SetParent(cloud.transform, false);
                go.transform.localScale = Vector3.one * 0.5f;
                go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = coreMat;
                mr.sortingOrder = 1;   // draws after the body puffs (the material queue offset is reset by URP on import); C16 eyes must use sortingOrder >= 2
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            // ---- Motes: tiny orbiting sparks ----
            {
                var go = new GameObject("Motes"); go.transform.SetParent(cloud.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                var rend = go.GetComponent<ParticleSystemRenderer>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.duration = 1f; main.loop = true; main.playOnAwake = true;
                main.startLifetime = 1f; main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.08f);
                main.startColor = Color.white;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.maxParticles = 10;
                var em = ps.emission; em.rateOverTime = 8f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.22f; sh.radiusThickness = 0f;
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = 0f; vel.y = 0f; vel.z = 0f; vel.orbitalY = 3f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                rend.sharedMaterial = sparkMat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }

            // ---- CoreLight ----
            {
                var go = new GameObject("CoreLight"); go.transform.SetParent(cloud.transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point; l.color = Hex("#B68CFF"); l.intensity = 1.4f; l.range = 2.6f; l.shadows = LightShadows.None;
            }
        }

        public static Bounds RendererBounds(GameObject go)
        {
            // True bounds from baked skinned vertices (SkinnedMeshRenderer.bounds is the padded local bounds and lies).
            bool first = true; Bounds b = new Bounds();
            var tmp = new Mesh();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.BakeMesh(tmp, true);
                    var m = smr.transform.localToWorldMatrix;
                    foreach (var v in tmp.vertices)
                    {
                        var w = m.MultiplyPoint3x4(v);
                        if (first) { b = new Bounds(w, Vector3.zero); first = false; } else b.Encapsulate(w);
                    }
                }
                else { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            }
            Object.DestroyImmediate(tmp);
            return b;
        }
    }
}
