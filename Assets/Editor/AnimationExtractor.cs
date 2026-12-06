using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DemoARPG.EditorTools
{
    /// <summary>
    /// Copies the clips the demo uses out of the Quaternius Universal Animation Library FBX files
    /// (placed in the git-ignored Assets/_Source folder) into standalone .anim assets.
    /// </summary>
    public static class AnimationExtractor
    {
        public const string OutDir = "Assets/Art/Quaternius/Animations";
        static readonly string[] Sources = { "Assets/_Source/UAL1.fbx", "Assets/_Source/UAL2.fbx" };
        static readonly string[] Wanted =
        {
            "Sword_Idle", "Idle_Loop", "Jog_Fwd_Loop", "Jog_Fwd_L_Loop", "Jog_Fwd_R_Loop", "Jog_Left_Loop", "Jog_Right_Loop",
            "Jog_Bwd_Loop", "Jog_Bwd_L_Loop", "Jog_Bwd_R_Loop", "Roll",
            "Sword_Regular_A", "Sword_Regular_A_Rec", "Sword_Regular_B", "Sword_Regular_B_Rec",
            "Sword_Heavy_A", "Sword_Heavy_A_Rec", "Sword_Heavy_C", "Sword_Heavy_C_Rec", "Sword_Heavy_D",
            "Sword_Light_A", "Sword_Light_A_Rec", "Sword_Light_D",
            "Spell_Simple_Enter", "Spell_Simple_Shoot", "Spell_Simple_Exit",
            "Spell_Double_Enter", "Spell_Double_Shoot_Loop", "Spell_Double_Exit",
            "Hit_Chest", "Hit_Head", "Hit_Stomach", "Hit_Knockback", "Death01", "Death02", "Zombie_Idle_Loop",
        };

        [MenuItem("DemoARPG/Extract Animation Clips")]
        public static void Extract()
        {
            System.IO.Directory.CreateDirectory(OutDir);
            foreach (var fbx in Sources)
            {
                var importer = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (importer == null) { Debug.LogWarning("DemoARPG: missing " + fbx); continue; }
                if (importer.animationType != ModelImporterAnimationType.Generic)
                {
                    importer.animationType = ModelImporterAnimationType.Generic;
                    importer.SaveAndReimport();
                }
                foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>())
                {
                    // The importer also exposes editor-only preview copies, which do not exist in builds.
                    if (clip.name.StartsWith("__preview__")) continue;
                    string name = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
                    if (!Wanted.Contains(name)) continue;
                    var copy = Object.Instantiate(clip);
                    copy.name = name;
                    var settings = AnimationUtility.GetAnimationClipSettings(copy);
                    settings.loopTime = name.EndsWith("_Loop") || name == "Sword_Idle";
                    AnimationUtility.SetAnimationClipSettings(copy, settings);
                    string path = OutDir + "/" + name + ".anim";
                    // Overwrite in place so controllers that reference the clip keep working.
                    var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (existing == null) { AssetDatabase.CreateAsset(copy, path); continue; }
                    EditorUtility.CopySerialized(copy, existing);
                    EditorUtility.SetDirty(existing);
                    Object.DestroyImmediate(copy);
                }
            }
            AssetDatabase.SaveAssets();
        }
    }
}
