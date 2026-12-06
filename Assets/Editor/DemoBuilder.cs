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
        const string CharDir = "Assets/Art/Quaternius/Characters/";
        const string TexDir = "Assets/Art/Quaternius/Textures/";
        const string EnemyFbx = CharDir + "Male_Peasant.fbx";
        const string BodyFbx = CharDir + "Superhero_Male_FullBody.fbx";
        const string GeneratedDir = "Assets/Generated";
        const string ScenePath = "Assets/Scenes/Demo.unity";

        static readonly string[] PlayerActions =
        {
            "Sword_Regular_A", "Sword_Regular_B", "Sword_Regular_C", "Sword_Heavy_A", "Sword_Heavy_B", "Sword_Heavy_C", "Roll",
        };

        [MenuItem("DemoARPG/Rebuild Demo Scene")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(GeneratedDir)) AssetDatabase.CreateFolder("Assets", "Generated");
            if (AssetImporter.GetAtPath("Assets/_Source/UAL1.fbx") != null) AnimationExtractor.Extract();
            foreach (var fbx in new[] { EnemyFbx, BodyFbx }) ConfigureModel(fbx);
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir.TrimEnd('/') }))
                ConfigureTexture(AssetDatabase.GUIDToAssetPath(guid));
            PlayerSettings.colorSpace = ColorSpace.Linear;
            QualitySettings.pixelLightCount = 8;
            QualitySettings.shadowDistance = 60f;

            var playerCtrl = BuildPlayerController(GeneratedDir + "/Player.controller");
            var enemyCtrl = BuildEnemyController(GeneratedDir + "/Enemy.controller");
            BuildScene(playerCtrl, enemyCtrl);
            AssetDatabase.SaveAssets();
            Debug.Log("DemoARPG: demo scene rebuilt at " + ScenePath);
        }

        static void ConfigureModel(string path)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (importer.animationType == ModelImporterAnimationType.Generic && !importer.importAnimation) return;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = false;
            importer.SaveAndReimport();
        }

        static void ConfigureTexture(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var type = path.Contains("_Normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType == type && importer.maxTextureSize == 2048) return;
            importer.textureType = type;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }

        static AnimationClip Clip(string name)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimationExtractor.OutDir + "/" + name + ".anim");
            if (clip == null) throw new System.IO.FileNotFoundException("Missing animation clip " + name);
            return clip;
        }

        static AnimatorController NewController(string path)
        {
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MoveAnimSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("ActionSpeed", AnimatorControllerParameterType.Float);
            var ps = ctrl.parameters;
            ps[1].defaultFloat = 1f;
            ps[2].defaultFloat = 1f;
            ctrl.parameters = ps;
            return ctrl;
        }

        static AnimatorController BuildPlayerController(string path)
        {
            var ctrl = NewController(path);
            var sm = ctrl.layers[0].stateMachine;
            var loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("Sword_Idle"), 0f);
            tree.AddChild(Clip("Jog_Fwd_Loop"), 1f);
            loco.speedParameter = "MoveAnimSpeed";
            loco.speedParameterActive = true;
            sm.defaultState = loco;

            foreach (var name in PlayerActions)
            {
                var swing = AddState(sm, name, Clip(name), true);
                string recPath = AnimationExtractor.OutDir + "/" + name + "_Rec.anim";
                if (AssetDatabase.LoadAssetAtPath<AnimationClip>(recPath) != null)
                    FollowWith(swing, AddState(sm, name + "_Rec", Clip(name + "_Rec"), true), 0.9f, 0.05f);
                if (name == "Sword_Heavy_C")
                    FollowWith(AddState(sm, name + "_Alt", Clip(name), true), AddState(sm, name + "_Alt_Rec", Clip(name + "_Rec"), true), 0.9f, 0.05f);
            }
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static AnimatorController BuildEnemyController(string path)
        {
            var ctrl = NewController(path);
            var sm = ctrl.layers[0].stateMachine;
            var idle = AddState(sm, "Idle", Clip("Zombie_Idle_Loop"), false);
            sm.defaultState = idle;
            // Flinches return to idle on their own.
            FollowWith(AddState(sm, "Hit_A", Clip("Hit_Chest"), false), idle, 0.8f, 0.2f);
            FollowWith(AddState(sm, "Hit_B", Clip("Hit_Stomach"), false), idle, 0.8f, 0.2f);
            AddState(sm, "Death_A", Clip("Death01"), false);
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static AnimatorState AddState(AnimatorStateMachine sm, string name, AnimationClip clip, bool scaled)
        {
            var st = sm.AddState(name);
            st.motion = clip;
            if (scaled)
            {
                st.speedParameter = "ActionSpeed";
                st.speedParameterActive = true;
            }
            return st;
        }

        static void FollowWith(AnimatorState from, AnimatorState to, float exitTime, float duration)
        {
            var tr = from.AddTransition(to);
            tr.hasExitTime = true;
            tr.exitTime = exitTime;
            tr.duration = duration;
            tr.hasFixedDuration = true;
        }

        static Material MakeMaterial(string name, Color color, string shader = "Standard", string albedo = null, string normal = null,
            float gloss = 0.15f, float metallic = 0f)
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
            if (albedo != null) mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(albedo);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
                mat.EnableKeyword("_NORMALMAP");
            }
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", gloss);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Writes a tileable flagstone albedo + normal map pair and returns their asset paths.</summary>
        static (string albedo, string normal) MakeStoneTextures(string name, int cols, int rows, Color tint)
        {
            const int N = 1024;
            string albedoPath = GeneratedDir + "/" + name + "_Albedo.png", normalPath = GeneratedDir + "/" + name + "_Normal.png";
            if (System.IO.File.Exists(albedoPath) && System.IO.File.Exists(normalPath)) return (albedoPath, normalPath);
            var rnd = new System.Random(name.GetHashCode());
            var shade = new float[cols * rows];
            for (int i = 0; i < shade.Length; i++) shade[i] = (float)rnd.NextDouble();
            var height = new float[N * N];
            var cells = new int[N * N];
            float cw = (float)N / cols, ch = (float)N / rows;
            for (int y = 0; y < N; y++)
            {
                int row = (int)(y / ch);
                float fy = y / ch - row;
                for (int x = 0; x < N; x++)
                {
                    float sx = (x / cw + (row % 2) * 0.5f) % cols;
                    int col = (int)sx;
                    float fx = sx - col;
                    float edge = Mathf.Min(Mathf.Min(fx, 1f - fx) * cw, Mathf.Min(fy, 1f - fy) * ch);
                    float u = (float)x / N, v = (float)y / N;
                    float noise = TileNoise(u, v, 6) * 0.55f + TileNoise(u, v, 24) * 0.3f + TileNoise(u, v, 96) * 0.15f;
                    height[y * N + x] = Mathf.SmoothStep(0f, 1f, edge / 7f) * (0.75f + 0.25f * noise) + noise * 0.12f;
                    cells[y * N + x] = row * cols + col;
                }
            }
            var albedo = new Color[N * N];
            var normal = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int i = y * N + x;
                    float h = height[i];
                    float b = Mathf.Lerp(0.3f, 0.6f + 0.3f * shade[cells[i]], Mathf.Clamp01(h * 1.2f));
                    b *= 0.55f + 0.5f * TileNoise((float)x / N, (float)y / N, 12) + 0.4f * TileNoise((float)x / N, (float)y / N, 64);
                    albedo[i] = new Color(tint.r * b, tint.g * b, tint.b * b, 1f);
                    float dx = height[y * N + (x + 1) % N] - height[y * N + (x + N - 1) % N];
                    float dy = height[((y + 1) % N) * N + x] - height[((y + N - 1) % N) * N + x];
                    var n = new Vector3(-dx * 6f, -dy * 6f, 1f).normalized;
                    normal[i] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            WritePng(albedoPath, albedo, N);
            WritePng(normalPath, normal, N);
            AssetDatabase.Refresh();
            var imp = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            imp.textureType = TextureImporterType.NormalMap;
            imp.SaveAndReimport();
            return (albedoPath, normalPath);
        }

        static float TileNoise(float u, float v, int period)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = Mathf.SmoothStep(0f, 1f, x - x0), fy = Mathf.SmoothStep(0f, 1f, y - y0);
            float Hash(int a, int b)
            {
                int h = ((a % period + period) % period) * 374761393 + ((b % period + period) % period) * 668265263 + period * 974711;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
            return Mathf.Lerp(Mathf.Lerp(Hash(x0, y0), Hash(x0 + 1, y0), fx), Mathf.Lerp(Hash(x0, y0 + 1), Hash(x0 + 1, y0 + 1), fx), fy);
        }

        static void WritePng(string path, Color[] pixels, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            tex.SetPixels(pixels);
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat,
            Vector3 euler = default, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static Transform Find(GameObject root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        }

        /// <summary>
        /// The outfits ship without a head, so the head is cut out of the full-body base character
        /// (triangles skinned to the head and neck) and saved as its own mesh.
        /// </summary>
        static Mesh HeadMesh()
        {
            string path = GeneratedDir + "/Head.asset";
            AssetDatabase.DeleteAsset(path);
            var body = AssetDatabase.LoadAssetAtPath<GameObject>(BodyFbx).GetComponentsInChildren<SkinnedMeshRenderer>()
                .First(r => r.name == "SuperHero_Male");
            var src = body.sharedMesh;
            var keepBones = new HashSet<int>();
            for (int i = 0; i < body.bones.Length; i++)
                if (body.bones[i].name == "Head" || body.bones[i].name == "neck_01") keepBones.Add(i);
            var weights = src.boneWeights;
            var tris = src.triangles;
            var kept = new List<int>();
            for (int i = 0; i < tris.Length; i += 3)
                if (keepBones.Contains(weights[tris[i]].boneIndex0) && keepBones.Contains(weights[tris[i + 1]].boneIndex0) &&
                    keepBones.Contains(weights[tris[i + 2]].boneIndex0))
                    kept.AddRange(new[] { tris[i], tris[i + 1], tris[i + 2] });
            var mesh = Object.Instantiate(src);
            mesh.subMeshCount = 1;
            mesh.triangles = kept.ToArray();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>Adds a skinned mesh from the base character to a model that shares its skeleton.</summary>
        static void AttachSkinned(GameObject model, string sourceName, Mesh mesh, Material mat)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(BodyFbx).GetComponentsInChildren<SkinnedMeshRenderer>()
                .First(r => r.name == sourceName);
            var go = new GameObject(sourceName);
            go.transform.SetParent(model.transform, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh != null ? mesh : src.sharedMesh;
            smr.bones = src.bones.Select(b => Find(model, b.name)).ToArray();
            smr.rootBone = Find(model, src.rootBone.name);
            smr.sharedMaterial = mat;
            smr.localBounds = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(2f, 2.4f, 2f));
        }

        static GameObject Character(string fbx, Transform parent, Material outfit, Material skin, Material headSkin, Material eyes,
            Material brows, Mesh head, AnimatorController ctrl, out Animator anim)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            model.name = "Model";
            model.transform.SetParent(parent, false);
            foreach (var r in model.GetComponentsInChildren<Renderer>())
                r.sharedMaterials = r.sharedMaterials.Select(m => m != null && m.name.Contains("Regular") ? skin : outfit).ToArray();
            AttachSkinned(model, "SuperHero_Male", head, headSkin);
            AttachSkinned(model, "Eyes", null, eyes);
            AttachSkinned(model, "Eyebrows", null, brows);
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>()) r.updateWhenOffscreen = true;
            if (!model.TryGetComponent(out anim)) anim = model.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return model;
        }

        /// <summary>The base body without its head, pushed out along its normals so it reads as fitted plate.</summary>
        static Mesh ArmorBodyMesh(SkinnedMeshRenderer body)
        {
            string path = GeneratedDir + "/ArmorBody.asset";
            AssetDatabase.DeleteAsset(path);
            var src = body.sharedMesh;
            int headBone = System.Array.FindIndex(body.bones, b => b.name == "Head");
            var weights = src.boneWeights;
            var tris = src.triangles;
            var kept = new List<int>();
            for (int i = 0; i < tris.Length; i += 3)
                if (weights[tris[i]].boneIndex0 != headBone || weights[tris[i + 1]].boneIndex0 != headBone || weights[tris[i + 2]].boneIndex0 != headBone)
                    kept.AddRange(new[] { tris[i], tris[i + 1], tris[i + 2] });
            var mesh = Object.Instantiate(src);
            var verts = src.vertices;
            var normals = src.normals;
            for (int i = 0; i < verts.Length; i++) verts[i] += normals[i] * 0.012f;
            mesh.vertices = verts;
            mesh.subMeshCount = 1;
            mesh.triangles = kept.ToArray();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static GameObject Plate(PrimitiveType type, Transform bone, Vector3 pos, Quaternion rot, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = "Plate";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = size;
            go.transform.SetParent(bone, true);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>A capsule plate around the part of a limb between two joints.</summary>
        static void LimbPlate(Transform bone, Transform child, float from, float to, float radius, Material mat)
        {
            Vector3 a = Vector3.Lerp(bone.position, child.position, from), b = Vector3.Lerp(bone.position, child.position, to);
            Plate(PrimitiveType.Capsule, bone, (a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a),
                new Vector3(radius * 2f, (b - a).magnitude * 0.5f + radius, radius * 2f), mat);
        }

        /// <summary>
        /// The player: the base body as a fitted steel under-layer, with rigid plates parented to the bones on top.
        /// Plates are placed in world space on the bind pose, so they do not depend on the bones' local axes.
        /// </summary>
        static GameObject ArmoredCharacter(Transform parent, Material under, Material plate, Material trim, Material slit,
            AnimatorController ctrl, out Animator anim)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BodyFbx));
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            model.transform.SetParent(parent, false);
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (r.name != "SuperHero_Male") { Object.DestroyImmediate(r.gameObject); continue; }
                r.sharedMesh = ArmorBodyMesh(r);
                r.sharedMaterial = under;
                r.updateWhenOffscreen = true;
            }
            if (!model.TryGetComponent(out anim)) anim = model.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            Transform B(string name) { return Find(model, name); }
            Vector3 up = Vector3.up;
            Vector3 fwd = B("ball_l").position - B("foot_l").position;
            fwd.y = 0f;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(up, fwd);
            var facing = Quaternion.LookRotation(fwd, up);
            Vector3 At(Transform t, float r, float u, float f) { return t.position + right * r + up * u + fwd * f; }

            // Helm
            var head = B("Head");
            Plate(PrimitiveType.Sphere, head, At(head, 0f, 0.115f, 0.02f), facing, new Vector3(0.25f, 0.3f, 0.28f), plate);
            Plate(PrimitiveType.Sphere, head, At(head, 0f, 0.075f, 0.075f), facing, new Vector3(0.19f, 0.21f, 0.2f), plate);
            Plate(PrimitiveType.Cube, head, At(head, 0f, 0.115f, 0.168f), facing, new Vector3(0.15f, 0.016f, 0.02f), slit);
            Plate(PrimitiveType.Cube, head, At(head, 0f, 0.245f, 0.01f), facing, new Vector3(0.024f, 0.05f, 0.2f), trim);
            var neck = B("neck_01");
            Plate(PrimitiveType.Cylinder, neck, At(neck, 0f, 0.03f, 0f), facing, new Vector3(0.17f, 0.045f, 0.19f), plate);

            // Torso
            var chest = B("spine_03");
            Plate(PrimitiveType.Sphere, chest, At(chest, 0f, 0.07f, 0.03f), facing, new Vector3(0.41f, 0.35f, 0.31f), plate);
            Plate(PrimitiveType.Cube, chest, At(chest, 0f, 0.07f, 0.17f), facing, new Vector3(0.02f, 0.24f, 0.03f), trim);
            Plate(PrimitiveType.Cylinder, B("spine_02"), At(B("spine_02"), 0f, 0f, 0.01f), facing, new Vector3(0.34f, 0.07f, 0.26f), plate);
            Plate(PrimitiveType.Cylinder, B("spine_01"), At(B("spine_01"), 0f, 0f, 0.01f), facing, new Vector3(0.32f, 0.06f, 0.245f), plate);
            var pelvis = B("pelvis");
            Plate(PrimitiveType.Cylinder, pelvis, At(pelvis, 0f, 0.02f, 0f), facing, new Vector3(0.37f, 0.07f, 0.28f), plate);
            Plate(PrimitiveType.Cylinder, pelvis, At(pelvis, 0f, 0.085f, 0f), facing, new Vector3(0.355f, 0.018f, 0.27f), trim);

            foreach (string side in new[] { "_l", "_r" })
            {
                Transform upperArm = B("upperarm" + side), lowerArm = B("lowerarm" + side), hand = B("hand" + side);
                Transform thigh = B("thigh" + side), calf = B("calf" + side), foot = B("foot" + side), ball = B("ball" + side);
                float s = Mathf.Sign(Vector3.Dot(upperArm.position - chest.position, right));
                Vector3 arm = (lowerArm.position - upperArm.position).normalized;
                var armRot = Quaternion.FromToRotation(up, arm);

                // Arm: layered pauldron, rerebrace, couter, vambrace, gauntlet
                Plate(PrimitiveType.Sphere, upperArm, At(upperArm, s * 0.01f, 0.03f, 0f), facing, new Vector3(0.21f, 0.14f, 0.22f), plate);
                Plate(PrimitiveType.Sphere, upperArm, At(upperArm, s * 0.08f, 0.005f, 0f), facing, new Vector3(0.17f, 0.13f, 0.18f), plate);
                Plate(PrimitiveType.Cylinder, upperArm, At(upperArm, s * 0.15f, 0f, 0f), armRot, new Vector3(0.14f, 0.008f, 0.14f), trim);
                LimbPlate(upperArm, lowerArm, 0.3f, 0.88f, 0.058f, plate);
                Plate(PrimitiveType.Sphere, lowerArm, lowerArm.position, facing, new Vector3(0.14f, 0.14f, 0.15f), plate);
                LimbPlate(lowerArm, hand, 0.14f, 0.95f, 0.053f, plate);
                Plate(PrimitiveType.Cylinder, lowerArm, Vector3.Lerp(lowerArm.position, hand.position, 0.93f), armRot, new Vector3(0.125f, 0.012f, 0.125f), trim);
                Plate(PrimitiveType.Sphere, hand, hand.position + arm * 0.06f, armRot, new Vector3(0.065f, 0.16f, 0.12f), plate);

                // Leg: tassets, cuisse, poleyn, greave, sabaton
                Plate(PrimitiveType.Cube, thigh, At(thigh, s * 0.015f, -0.13f, 0.095f), facing, new Vector3(0.15f, 0.25f, 0.022f), plate);
                Plate(PrimitiveType.Cube, thigh, At(thigh, s * 0.1f, -0.12f, 0f), facing, new Vector3(0.022f, 0.23f, 0.16f), plate);
                LimbPlate(thigh, calf, 0.12f, 0.9f, 0.092f, plate);
                Plate(PrimitiveType.Sphere, calf, At(calf, 0f, 0f, 0.03f), facing, new Vector3(0.16f, 0.17f, 0.17f), plate);
                LimbPlate(calf, foot, 0.1f, 0.95f, 0.07f, plate);
                Vector3 mid = (foot.position + ball.position) * 0.5f;
                Plate(PrimitiveType.Sphere, foot, new Vector3(mid.x, 0.055f, mid.z) + fwd * 0.03f, facing, new Vector3(0.115f, 0.11f, 0.3f), plate);
            }
            return model;
        }

        /// <summary>A sky gradient cubemap, so metal has something to reflect in a scene without a skybox.</summary>
        static Cubemap ReflectionCubemap()
        {
            const int N = 32;
            string path = GeneratedDir + "/Reflection.cubemap";
            AssetDatabase.DeleteAsset(path);
            var cube = new Cubemap(N, TextureFormat.RGBA32, true);
            Color sky = new Color(0.2f, 0.26f, 0.4f), horizon = new Color(0.5f, 0.33f, 0.2f), ground = new Color(0.05f, 0.045f, 0.045f);
            foreach (CubemapFace face in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        // Height of the texel's direction: 1 straight up, -1 straight down. Row 0 of a side face is its top.
                        float a = (x + 0.5f) / N * 2f - 1f, b = (y + 0.5f) / N * 2f - 1f;
                        float h = face == CubemapFace.PositiveY ? 1f : face == CubemapFace.NegativeY ? -1f : -b;
                        h /= Mathf.Sqrt(1f + a * a + b * b);
                        cube.SetPixel(face, x, y, h > 0f ? Color.Lerp(horizon, sky, Mathf.Sqrt(h)) : Color.Lerp(horizon, ground, Mathf.Sqrt(-h) * 2f));
                    }
            cube.Apply(true);
            AssetDatabase.CreateAsset(cube, path);
            return cube;
        }

        static void Brazier(Transform parent, Vector3 pos, Material iron, Material ember, Material flame)
        {
            var root = new GameObject("Brazier");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            Prim(PrimitiveType.Cylinder, root.transform, "Stand", new Vector3(0f, 0.5f, 0f), new Vector3(0.12f, 0.5f, 0.12f), iron);
            Prim(PrimitiveType.Cylinder, root.transform, "Bowl", new Vector3(0f, 1.05f, 0f), new Vector3(0.7f, 0.08f, 0.7f), iron, default, false);
            Prim(PrimitiveType.Sphere, root.transform, "Embers", new Vector3(0f, 1.12f, 0f), new Vector3(0.5f, 0.18f, 0.5f), ember, default, false)
                .GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var lightGo = new GameObject("Fire Light");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.9f, 0f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.5f, 0.2f);
            l.intensity = 1.5f;
            l.range = 10f;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.8f;
            lightGo.AddComponent<TorchFlicker>();

            var fireGo = new GameObject("Flames");
            fireGo.transform.SetParent(root.transform, false);
            fireGo.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            fireGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var ps = fireGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.2f, 0.9f), new Color(1f, 0.3f, 0.08f, 0.9f));
            var emission = ps.emission;
            emission.rateOverTime = 28f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8f;
            shape.radius = 0.2f;
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.4f, 0.2f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            fade.color = grad;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            fireGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = flame;
        }

        static TrailRenderer Sword(Transform hand, Material steel, Material leather, Material trailMat)
        {
            var sword = new GameObject("Sword");
            sword.transform.SetParent(hand, false);
            sword.transform.localScale = Vector3.one / hand.lossyScale.x;
            sword.transform.localRotation = Quaternion.Euler(SwordEuler);
            sword.transform.localPosition = SwordOffset / hand.lossyScale.x;
            Prim(PrimitiveType.Cube, sword.transform, "Blade", new Vector3(0f, 0f, 0.6f), new Vector3(0.065f, 0.014f, 0.95f), steel, default, false);
            Prim(PrimitiveType.Cube, sword.transform, "Tip", new Vector3(0f, 0f, 1.09f), new Vector3(0.046f, 0.014f, 0.046f), steel, new Vector3(0f, 45f, 0f), false);
            Prim(PrimitiveType.Cube, sword.transform, "Guard", new Vector3(0f, 0f, 0.11f), new Vector3(0.24f, 0.03f, 0.035f), steel, default, false);
            Prim(PrimitiveType.Cylinder, sword.transform, "Grip", Vector3.zero, new Vector3(0.032f, 0.1f, 0.032f), leather, new Vector3(90f, 0f, 0f), false);
            Prim(PrimitiveType.Sphere, sword.transform, "Pommel", new Vector3(0f, 0f, -0.115f), Vector3.one * 0.05f, steel, default, false);

            var trailGo = new GameObject("Trail");
            trailGo.transform.SetParent(sword.transform, false);
            trailGo.transform.localPosition = new Vector3(0f, 0f, 0.85f);
            var trail = trailGo.AddComponent<TrailRenderer>();
            trail.time = 0.14f;
            trail.minVertexDistance = 0.01f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(1f, 0.03f));
            trail.sharedMaterial = trailMat;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.9f, 0.92f, 1f), 0f), new GradientColorKey(new Color(0.6f, 0.7f, 0.9f), 1f) },
                new[] { new GradientAlphaKey(0.22f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = grad;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.emitting = false;
            return trail;
        }

        // Grip pose relative to the right hand bone.
        static readonly Vector3 SwordEuler = new Vector3(0f, 0f, 0f);
        static readonly Vector3 SwordOffset = new Vector3(0f, 0f, 0f);

        static void BuildScene(AnimatorController playerCtrl, AnimatorController enemyCtrl)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var dark = new Color(0.018f, 0.02f, 0.028f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.1f, 0.13f, 0.2f);
            RenderSettings.ambientEquatorColor = new Color(0.07f, 0.075f, 0.1f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.04f, 0.035f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = dark;
            RenderSettings.fogStartDistance = 16f;
            RenderSettings.fogEndDistance = 42f;
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = ReflectionCubemap();

            var lightGo = new GameObject("Moon");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.55f, 0.66f, 0.9f);
            light.intensity = 0.55f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.9f;
            lightGo.transform.rotation = Quaternion.Euler(52f, -40f, 0f);

            // Materials
            var floorTex = MakeStoneTextures("Flagstone", 5, 8, new Color(0.3f, 0.3f, 0.31f));
            var wallTex = MakeStoneTextures("Masonry", 3, 6, new Color(0.34f, 0.32f, 0.3f));
            var groundMat = MakeMaterial("Ground", Color.white, "Standard", floorTex.albedo, floorTex.normal, 0.38f);
            groundMat.mainTextureScale = new Vector2(12f, 12f);
            var stoneMat = MakeMaterial("Stone", new Color(0.8f, 0.78f, 0.75f), "Standard", wallTex.albedo, wallTex.normal, 0.2f);
            var ironMat = MakeMaterial("Iron", new Color(0.12f, 0.11f, 0.1f), "Standard", null, null, 0.45f, 0.8f);
            var steelMat = MakeMaterial("Steel", new Color(0.62f, 0.64f, 0.68f), "Standard", null, null, 0.7f, 0.95f);
            var leatherMat = MakeMaterial("Leather", new Color(0.16f, 0.09f, 0.05f));
            var emberMat = MakeMaterial("Ember", new Color(0.2f, 0.05f, 0.02f));
            emberMat.EnableKeyword("_EMISSION");
            emberMat.SetColor("_EmissionColor", new Color(1.6f, 0.35f, 0.05f));
            var flameMat = MakeMaterial("Flame", Color.white, "Legacy Shaders/Particles/Additive");
            flameMat.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            flameMat.mainTexture = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            var alloyMat = MakeMaterial("Alloy", new Color(0.6f, 0.63f, 0.68f), "Standard", null, null, 0.55f, 1f);
            var alloyDarkMat = MakeMaterial("AlloyDark", new Color(0.42f, 0.44f, 0.48f), "Standard", null, null, 0.42f, 1f);
            var alloyTrimMat = MakeMaterial("AlloyTrim", new Color(0.78f, 0.6f, 0.3f), "Standard", null, null, 0.7f, 1f);
            var slitMat = MakeMaterial("VisorSlit", new Color(0.01f, 0.01f, 0.012f));
            var trailMat = MakeMaterial("Trail", Color.white, "Sprites/Default");
            var peasantMat = MakeMaterial("Peasant", Color.white, "Standard", TexDir + "T_Peasant_BaseColor.png", TexDir + "T_Peasant_Normal.png", 0.15f);
            var skinMat = MakeMaterial("Skin", Color.white, "Standard", TexDir + "T_Regular_Male_Dark_BaseColor.png", TexDir + "T_Regular_Male_Normal.png", 0.3f);
            var headMat = MakeMaterial("HeadSkin", Color.white, "Standard", TexDir + "T_Superhero_Male_Dark.png", TexDir + "T_Superhero_Male_Normal.png", 0.3f);
            var eyeMat = MakeMaterial("Eyes", Color.white, "Standard", TexDir + "T_Eye_Brown.png", null, 0.6f);
            var browMat = MakeMaterial("Brows", new Color(0.25f, 0.2f, 0.16f), "Standard", TexDir + "T_Hair_1_BaseColor.png");
            var head = HeadMesh();

            // Environment: a ruined courtyard lit by braziers.
            var env = new GameObject("Environment");
            env.AddComponent<NavMeshBootstrap>();
            Prim(PrimitiveType.Cube, env.transform, "Ground", new Vector3(0f, -0.5f, 0f), new Vector3(70f, 1f, 70f), groundMat);
            Vector3[] pillars =
            {
                new Vector3(-7f, 0f, 5f), new Vector3(7f, 0f, 5f), new Vector3(-7f, 0f, -6f), new Vector3(7f, 0f, -6f),
                new Vector3(-15f, 0f, 0f), new Vector3(15f, 0f, 0f),
            };
            var rnd = new System.Random(7);
            float R(float a, float b) { return a + (float)rnd.NextDouble() * (b - a); }
            foreach (var p in pillars)
            {
                float h = R(1.6f, 4.2f);
                Prim(PrimitiveType.Cube, env.transform, "Plinth", p + Vector3.up * 0.2f, new Vector3(1.9f, 0.4f, 1.9f), stoneMat);
                Prim(PrimitiveType.Cylinder, env.transform, "Pillar", p + Vector3.up * (0.4f + h * 0.5f), new Vector3(1.2f, h * 0.5f, 1.2f), stoneMat,
                    new Vector3(R(-2f, 2f), R(0f, 360f), R(-2f, 2f)));
                for (int i = 0; i < 3; i++)
                    Prim(PrimitiveType.Cube, env.transform, "Rubble", p + new Vector3(R(-1.8f, 1.8f), 0.12f, R(-1.8f, 1.8f)),
                        new Vector3(R(0.25f, 0.6f), R(0.2f, 0.4f), R(0.25f, 0.6f)), stoneMat, new Vector3(R(-20f, 20f), R(0f, 360f), R(-20f, 20f)), false);
            }
            (Vector3 pos, float len, float yaw)[] walls =
            {
                (new Vector3(0f, 0f, 14f), 12f, 0f), (new Vector3(-12f, 0f, -12f), 8f, 35f), (new Vector3(12f, 0f, -12f), 8f, -35f),
            };
            foreach (var w in walls)
            {
                var wall = new GameObject("Wall");
                wall.transform.SetParent(env.transform, false);
                wall.transform.SetPositionAndRotation(w.pos, Quaternion.Euler(0f, w.yaw, 0f));
                // Uneven top edge so the wall reads as a ruin.
                int segs = Mathf.RoundToInt(w.len / 1.5f);
                for (int i = 0; i < segs; i++)
                {
                    float h = R(1.3f, 3f);
                    Prim(PrimitiveType.Cube, wall.transform, "Segment", new Vector3((i + 0.5f) * 1.5f - w.len * 0.5f, h * 0.5f, 0f),
                        new Vector3(1.5f, h, 1.1f), stoneMat);
                }
            }
            Vector3[] braziers =
            {
                new Vector3(-3.5f, 0f, 2.5f), new Vector3(3.5f, 0f, 2.5f), new Vector3(-10f, 0f, -6f), new Vector3(10f, 0f, -6f),
                new Vector3(0f, 0f, 11.5f), new Vector3(0f, 0f, -12f),
            };
            foreach (var b in braziers) Brazier(env.transform, b, ironMat, emberMat, flameMat);

            // Player
            var player = new GameObject("Player");
            var model = ArmoredCharacter(player.transform, alloyDarkMat, alloyMat, alloyTrimMat, slitMat, playerCtrl, out Animator anim);
            var agent = player.AddComponent<NavMeshAgent>();
            agent.enabled = false;
            agent.radius = 0.35f;
            agent.height = 1.9f;
            agent.speed = 0f;
            agent.angularSpeed = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
            var pc = player.AddComponent<PlayerController>();
            pc.animator = anim;
            pc.weaponTrail = Sword(Find(model, "hand_r"), steelMat, leatherMat, trailMat);

            // Click marker
            var marker = new GameObject("ClickMarker");
            var ring = Prim(PrimitiveType.Cylinder, marker.transform, "Ring", Vector3.zero, new Vector3(0.8f, 0.005f, 0.8f),
                MakeMaterial("ClickMarker", new Color(1f, 0.8f, 0.4f, 0.4f), "Sprites/Default"), default, false);
            ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pc.clickMarker = marker.AddComponent<ClickMarker>();

            // Enemies
            var enemies = new GameObject("Enemies");
            Vector3[] spawns =
            {
                new Vector3(0f, 0f, 6f), new Vector3(-2.2f, 0f, 7.2f), new Vector3(2.2f, 0f, 7.2f),
                new Vector3(-10f, 0f, -2f), new Vector3(10f, 0f, -2f), new Vector3(9f, 0f, -3.5f), new Vector3(11.3f, 0f, -3.3f),
                new Vector3(0f, 0f, -9f),
            };
            foreach (var p in spawns)
            {
                var e = new GameObject("Enemy");
                e.transform.SetParent(enemies.transform);
                e.transform.SetPositionAndRotation(p, Quaternion.LookRotation(-p.normalized, Vector3.up));
                Character(EnemyFbx, e.transform, peasantMat, skinMat, headMat, eyeMat, browMat, head, enemyCtrl, out Animator ea);
                var col = e.AddComponent<CapsuleCollider>();
                col.center = new Vector3(0f, 0.95f, 0f);
                col.height = 1.9f;
                col.radius = 0.45f;
                var d = e.AddComponent<Damageable>();
                d.animator = ea;
                d.baseColor = new Color(0.5f, 0.62f, 0.52f);
            }

            // Camera + HUD
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 36f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = dark;
            cam.farClipPlane = 120f;
            cam.allowHDR = true;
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
