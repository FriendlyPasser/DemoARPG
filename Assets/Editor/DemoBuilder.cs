using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace DemoARPG.EditorTools
{
    /// <summary>Generates the animator controller, prefabs and demo scene from the imported models.</summary>
    public static class DemoBuilder
    {
        const string KnightFbx = "Assets/Art/KayKit/Characters/Knight.fbx";
        const string BarbarianFbx = "Assets/Art/KayKit/Characters/Barbarian.fbx";
        const string GeneratedDir = "Assets/Generated";
        const string ScenePath = "Assets/Scenes/Demo.unity";

        static readonly string[] LoopClips = { "Idle", "Running_A", "Walking_A", "2H_Melee_Idle", "Unarmed_Idle" };
        static readonly string[] ActionClips =
        {
            "1H_Melee_Attack_Chop", "1H_Melee_Attack_Slice_Diagonal", "1H_Melee_Attack_Slice_Horizontal",
            "1H_Melee_Attack_Stab", "2H_Melee_Attack_Spin", "Dodge_Forward", "Hit_A", "Hit_B", "Death_A",
        };
        static readonly string[] AltStates = { "1H_Melee_Attack_Stab", "2H_Melee_Attack_Spin" };

        [MenuItem("DemoARPG/Rebuild Demo Scene")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(GeneratedDir)) AssetDatabase.CreateFolder("Assets", "Generated");
            ConfigureModel(KnightFbx);
            ConfigureModel(BarbarianFbx);

            var playerCtrl = BuildController(KnightFbx, GeneratedDir + "/Player.controller", true);
            var enemyCtrl = BuildController(BarbarianFbx, GeneratedDir + "/Enemy.controller", false);
            BuildScene(playerCtrl, enemyCtrl);
            AssetDatabase.SaveAssets();
            Debug.Log("DemoARPG: demo scene rebuilt at " + ScenePath);
        }

        static string CleanName(string n)
        {
            int i = n.LastIndexOf('|');
            return i >= 0 ? n.Substring(i + 1) : n;
        }

        static void ConfigureModel(string path)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            var clips = importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = CleanName(c.name);
                c.loopTime = LoopClips.Contains(c.name);
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        static Dictionary<string, AnimationClip> LoadClips(string fbx)
        {
            return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
        }

        static AnimatorController BuildController(string fbx, string path, bool player)
        {
            var clips = LoadClips(fbx);
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MoveAnimSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("ActionSpeed", AnimatorControllerParameterType.Float);
            var ps = ctrl.parameters;
            ps[1].defaultFloat = 1f;
            ps[2].defaultFloat = 1f;
            ctrl.parameters = ps;
            var sm = ctrl.layers[0].stateMachine;

            if (player)
            {
                var loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
                tree.blendType = BlendTreeType.Simple1D;
                tree.blendParameter = "Speed";
                tree.useAutomaticThresholds = false;
                tree.AddChild(clips["Idle"], 0f);
                tree.AddChild(clips["Running_A"], 1f);
                loco.speedParameter = "MoveAnimSpeed";
                loco.speedParameterActive = true;
                sm.defaultState = loco;
            }
            else
            {
                var idle = sm.AddState("Idle");
                idle.motion = clips["Idle"];
                sm.defaultState = idle;
            }

            foreach (var name in ActionClips)
            {
                AddAction(sm, name, clips[name], player);
                if (player && AltStates.Contains(name)) AddAction(sm, name + "_Alt", clips[name], true);
            }

            if (!player)
            {
                // Flinches return to idle on their own.
                foreach (var st in sm.states.Select(s => s.state).Where(s => s.name.StartsWith("Hit_")))
                {
                    var tr = st.AddTransition(sm.defaultState);
                    tr.hasExitTime = true;
                    tr.exitTime = 0.8f;
                    tr.duration = 0.15f;
                    tr.hasFixedDuration = true;
                }
            }
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static void AddAction(AnimatorStateMachine sm, string name, AnimationClip clip, bool scaled)
        {
            var st = sm.AddState(name);
            st.motion = clip;
            if (scaled)
            {
                st.speedParameter = "ActionSpeed";
                st.speedParameterActive = true;
            }
        }

        static Material MakeMaterial(string name, Color color, string shader = "Standard")
        {
            string path = GeneratedDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = Shader.Find(shader);
            mat.color = color;
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, float yaw = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        static void KeepOnly(GameObject root, string[] candidates, params string[] keep)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (candidates.Contains(t.name) && !keep.Contains(t.name)) t.gameObject.SetActive(false);
        }

        static Transform Find(GameObject root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        }

        static void BuildScene(AnimatorController playerCtrl, AnimatorController enemyCtrl)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.44f, 0.5f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.07f, 0.08f, 0.1f);
            RenderSettings.fogStartDistance = 28f;
            RenderSettings.fogEndDistance = 60f;

            var lightGo = new GameObject("Sun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.93f, 0.82f);
            light.intensity = 1.25f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.75f;
            lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            // Environment
            var env = new GameObject("Environment");
            env.AddComponent<NavMeshBootstrap>();
            var groundMat = MakeMaterial("Ground", new Color(0.3f, 0.33f, 0.3f));
            var tileMat = MakeMaterial("GroundTile", new Color(0.26f, 0.29f, 0.27f));
            var stoneMat = MakeMaterial("Stone", new Color(0.45f, 0.43f, 0.4f));
            Box(env.transform, "Ground", new Vector3(0f, -0.5f, 0f), new Vector3(70f, 1f, 70f), groundMat);
            for (int x = -5; x <= 5; x++)
                for (int z = -5; z <= 5; z++)
                    if ((x + z) % 2 == 0)
                    {
                        var tile = Box(env.transform, "Tile", new Vector3(x * 6f, -0.495f, z * 6f), new Vector3(6f, 1f, 6f), tileMat);
                        Object.DestroyImmediate(tile.GetComponent<Collider>());
                    }
            Vector3[] pillars =
            {
                new Vector3(-7f, 0f, 5f), new Vector3(7f, 0f, 5f), new Vector3(-7f, 0f, -6f), new Vector3(7f, 0f, -6f),
                new Vector3(-15f, 0f, 0f), new Vector3(15f, 0f, 0f),
            };
            foreach (var p in pillars) Box(env.transform, "Pillar", p + Vector3.up * 1.5f, new Vector3(1.6f, 3f, 1.6f), stoneMat);
            Box(env.transform, "Wall", new Vector3(0f, 0.75f, 14f), new Vector3(12f, 1.5f, 1.2f), stoneMat);
            Box(env.transform, "Wall", new Vector3(-12f, 0.75f, -12f), new Vector3(8f, 1.5f, 1.2f), stoneMat, 35f);
            Box(env.transform, "Wall", new Vector3(12f, 0.75f, -12f), new Vector3(8f, 1.5f, 1.2f), stoneMat, -35f);

            // Player
            var player = new GameObject("Player");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(KnightFbx));
            model.name = "Model";
            model.transform.SetParent(player.transform, false);
            KeepOnly(model, new[] { "1H_Sword_Offhand", "Badge_Shield", "Rectangle_Shield", "Round_Shield", "Spike_Shield", "1H_Sword", "2H_Sword" },
                "1H_Sword", "Round_Shield");
            if (!model.TryGetComponent(out Animator anim)) anim = model.AddComponent<Animator>();
            anim.runtimeAnimatorController = playerCtrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var agent = player.AddComponent<NavMeshAgent>();
            agent.enabled = false;
            agent.radius = 0.45f;
            agent.height = 2f;
            agent.speed = 0f;
            agent.angularSpeed = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
            var pc = player.AddComponent<PlayerController>();
            pc.animator = anim;

            var sword = Find(model, "1H_Sword");
            if (sword != null)
            {
                var trailGo = new GameObject("Trail");
                trailGo.transform.SetParent(sword, false);
                var rend = sword.GetComponentInChildren<Renderer>();
                if (rend != null)
                {
                    // Put the trail at the far end of the blade.
                    var b = rend.localBounds;
                    Vector3 ext = b.extents;
                    Vector3 axis = ext.x > ext.y && ext.x > ext.z ? Vector3.right : (ext.y > ext.z ? Vector3.up : Vector3.forward);
                    float sign = Vector3.Dot(b.center, axis) >= 0f ? 1f : -1f;
                    trailGo.transform.position = rend.transform.TransformPoint(b.center + axis * sign * Vector3.Dot(ext, axis) * 0.9f);
                }
                var trail = trailGo.AddComponent<TrailRenderer>();
                trail.time = 0.16f;
                trail.minVertexDistance = 0.02f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 0.05f));
                trail.sharedMaterial = MakeMaterial("Trail", Color.white, "Sprites/Default");
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0f), new GradientColorKey(new Color(1f, 0.7f, 0.3f), 1f) },
                    new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) });
                trail.colorGradient = grad;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.emitting = false;
                pc.weaponTrail = trail;
            }

            // Click marker
            var marker = new GameObject("ClickMarker");
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            ring.transform.SetParent(marker.transform, false);
            ring.transform.localScale = new Vector3(1f, 0.005f, 1f);
            var ringRend = ring.GetComponent<Renderer>();
            ringRend.sharedMaterial = MakeMaterial("ClickMarker", new Color(1f, 0.85f, 0.35f, 0.55f), "Sprites/Default");
            ringRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pc.clickMarker = marker.AddComponent<ClickMarker>();

            // Enemies
            var enemies = new GameObject("Enemies");
            Vector3[] spawns =
            {
                new Vector3(0f, 0f, 6f), new Vector3(-2.2f, 0f, 7.2f), new Vector3(2.2f, 0f, 7.2f),
                new Vector3(-10f, 0f, -2f), new Vector3(10f, 0f, -2f), new Vector3(9f, 0f, -3.5f), new Vector3(11.3f, 0f, -3.3f),
                new Vector3(0f, 0f, -9f),
            };
            var enemyFbx = AssetDatabase.LoadAssetAtPath<GameObject>(BarbarianFbx);
            foreach (var p in spawns)
            {
                var e = new GameObject("Enemy");
                e.transform.SetParent(enemies.transform);
                e.transform.SetPositionAndRotation(p, Quaternion.LookRotation(-p.normalized, Vector3.up));
                var em = (GameObject)PrefabUtility.InstantiatePrefab(enemyFbx);
                em.name = "Model";
                em.transform.SetParent(e.transform, false);
                KeepOnly(em, new[] { "1H_Axe", "1H_Axe_Offhand", "2H_Axe", "Barbarian_Round_Shield", "Mug" }, "1H_Axe");
                if (!em.TryGetComponent(out Animator ea)) ea = em.AddComponent<Animator>();
                ea.runtimeAnimatorController = enemyCtrl;
                ea.applyRootMotion = false;
                var col = e.AddComponent<CapsuleCollider>();
                col.center = new Vector3(0f, 1.1f, 0f);
                col.height = 2.2f;
                col.radius = 0.6f;
                var d = e.AddComponent<Damageable>();
                d.animator = ea;
            }

            // Camera + HUD
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 38f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.08f, 0.1f);
            cam.farClipPlane = 120f;
            camGo.AddComponent<AudioListener>();
            var iso = camGo.AddComponent<IsoCamera>();
            iso.target = player.transform;
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 14f, -11f), Quaternion.Euler(52f, 0f, 0f));
            var hud = new GameObject("HUD").AddComponent<DemoHud>();
            hud.player = pc;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
